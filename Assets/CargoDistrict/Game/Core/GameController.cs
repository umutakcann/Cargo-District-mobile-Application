using System;
using System.Collections.Generic;
using System.Linq;
using CargoDistrict.Sim;
using UnityEngine;
using SimCore = CargoDistrict.Sim.Sim;
using static CargoDistrict.Sim.Balance;

namespace CargoDistrict.Game
{
    /// <summary>
    /// Oyun döngüsü (web src/game/game.ts frame): sabit SIM_DT adımları, hız/duraklatma, olaylar, otomatik kayıt,
    /// günlük siparişler, çevrimdışı gelir, sakin ziyaretleri, kuruluş → ilk teslimat öğreticisi.
    /// Simülasyon kuralları CargoDistrict.Sim'dedir; burada yalnız çağırma sırası ve zamanlama vardır.
    /// </summary>
    public class GameController : MonoBehaviour
    {
        public static GameController I { get; private set; }
        public SimCore Sim { get; private set; }
        public float Speed = 1;
        public bool Paused;
        public readonly HashSet<string> PauseReasons = new HashSet<string>();
        public float Alpha { get; private set; }
        public bool Dirty;
        /// <summary>Ana kayıt açılamadı, yedekten açıldı: bir sonraki başarılı kayda kadar reklam önerilmez.</summary>
        public bool RecoveredFromBackup;
        public string PanelOpen = "none"; // arayüzün açtığı panel (öğretici "Sözleşmeler açıldı" adımı için)

        public event Action<SimCore> SimReplaced;
        public event Action<GameNotification> Toast;
        public event Action<GameEvent> GameEventRaised;
        public event Action<List<MoneyEvent>> MoneyShown;
        public event Action<WelcomeStep> Resident;
        public event Action<DaySummary> DayEnded;
        public event Action<string> ReceiptReady; // ilk teslimat makbuzu (sözleşme kimliği)
        public event Action<double> OfflineOffered;
        /// <summary>Dış sözleşme tamamlandı (3.44 düzenli hat önerisi için).</summary>
        public event Action<string> ContractCompleted;
        readonly HashSet<string> doneSeen = new HashSet<string>();

        float acc, autosaveTimer, orderTimer;
        string pendingReceipt;
        double lastDay;

        public bool SimRunning => Sim != null && !Paused && PauseReasons.Count == 0 && !Sim.State.Bankrupt;

        void Awake()
        {
            if (I != null && I != this) { Destroy(gameObject); return; }
            I = this;
            Loc.Init();
            Application.targetFrameRate = 60;
        }

        void Start()
        {
            if (!TryLoad()) NewGame("meadow", DEFAULT_SEED);
        }

        // ------------------------------------------------------------------ oyun kurma / kayıt
        /// <summary>mode: meadow (3.42 boş kıyı, varsayılan) | founding | classic | small. relaxed: 3.44 rahat mod.</summary>
        public void NewGame(string mode, double seed, bool relaxed = false)
        {
            Sim = mode == "classic" ? SimCore.NewGameClassic(seed) : mode == "small" ? SimCore.NewGame(seed)
                : mode == "founding" ? SimCore.NewGameFounding(seed) : SimCore.NewMeadow(seed);
            Sim.State.Difficulty = relaxed ? "relaxed" : "expert";
            OnSimReady();
            Dirty = true;
            SaveNow();
        }

        public bool TryLoad()
        {
            var texts = new[] { SaveStore.ReadMain(), SaveStore.ReadBackup() };
            for (var i = 0; i < texts.Length; i++)
            {
                var text = texts[i];
                if (string.IsNullOrEmpty(text)) continue;
                var r = Save.Deserialize(text);
                if (!r.Ok) { Debug.LogWarning("Kayıt açılamadı: " + r.Error); continue; }
                Sim = r.Sim;
                RecoveredFromBackup = i == 1;
                if (r.Repairs.Count > 0) Debug.Log("Kayıt onarıldı: " + string.Join(", ", r.Repairs));
                LoadedExisting = true;
                OnSimReady();
                CheckReturn();
                return true;
            }
            return false;
        }

        void OnSimReady()
        {
            acc = 0; pendingReceipt = null; Paused = false; PauseReasons.Clear();
            lastDay = Sim.State.Day;
            doneSeen.Clear(); foreach (var c in Sim.State.Contracts) if (c.Status == "completed") doneSeen.Add(c.Id);
            ApplyWeekTheme();
            SimReplaced?.Invoke(Sim);
        }

        /// <summary>Açılışta kayıtlı şehir açıldıysa true (ana menüde "Devam Et").</summary>
        public bool LoadedExisting { get; private set; }

        /// <summary>Dışa aktarma: güncel kayıt metni (web ile aynı biçim, sağlama toplamlı).</summary>
        public string ExportText() => Sim == null ? null : Save.Serialize(Sim);

        /// <summary>İçe aktarma: önce doğrulanmış sonuç verilir; onaylanınca mevcut şehir ayrı yuvaya yedeklenir.</summary>
        public bool ImportSave(LoadResult r, out string error)
        {
            error = null;
            if (r == null || !r.Ok) { error = "corrupt"; return false; }
            var cur = ExportText();
            if (cur != null && !SaveStore.WriteRaw(SaveStore.PreImportPath, cur, out var e1)) { error = "write"; Debug.LogError(e1); return false; }
            Sim = r.Sim; RecoveredFromBackup = false;
            OnSimReady();
            if (!SaveNow()) { error = "write"; return false; }
            return true;
        }

        /// <summary>Kayıtlı Şehirler'den açma (web continueGame). Yazılamazsa false.</summary>
        public bool OpenCity(LoadResult r)
        {
            if (r == null || !r.Ok) return false;
            Sim = r.Sim; RecoveredFromBackup = false; LoadedExisting = true;
            OnSimReady(); return SaveNow();
        }

        public bool CanUndoImport => System.IO.File.Exists(SaveStore.PreImportPath);
        public bool UndoImport()
        {
            var r = Save.Deserialize(SaveStore.ReadRaw(SaveStore.PreImportPath));
            if (!r.Ok) return false;
            Sim = r.Sim; OnSimReady(); SaveNow();
            SaveStore.DeleteRaw(SaveStore.PreImportPath);
            return true;
        }

        public bool SaveNow()
        {
            if (Sim == null) return false;
            Offline.MarkSeen(Sim, NowMs());
            var ok = SaveStore.Write(Save.Serialize(Sim), out var err);
            if (!ok) Debug.LogError("Kayıt yazılamadı: " + err);
            else { Dirty = false; RecoveredFromBackup = false; }
            return ok;
        }

        // ------------------------------------------------------------------ web 3.37.0 CANLI-1 haftalık tema
        /// <summary>Bu haftanın teması (Unity'de Günün Rotası yok; web'de orada null).</summary>
        public WeekTheme CurrentWeekTheme => WeekTheme.For(TodayKey());
        void ApplyWeekTheme()
        {
            if (Sim == null) return;
            var th = CurrentWeekTheme;
            Sim.WeekBoost = new WeekBoost(th.Product, th.Mul);
        }

        // ------------------------------------------------------------------ web 3.38.0 UI-3 toplu atama
        /// <summary>Seçili araçları kabul edilmiş araçsız işlere dağıtır; atanan iş sayısı döner.</summary>
        public int BatchAssign(IEnumerable<string> vehicleIds)
        {
            var n = 0;
            foreach (var p in CardView.PlanBatchAssign(Sim, vehicleIds))
                if (Contracts.Assign(Sim, p.contractId, p.vehicleId).Ok) n++;
            Dirty = true;
            return n;
        }

        static double NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        static string TodayKey() { var d = DateTime.Now; return $"{d.Year:0000}-{d.Month:00}-{d.Day:00}"; }

        /// <summary>Kayıt açıldı / uygulama ön plana geldi: günün siparişleri ve çevrimdışı gelir teklifi.</summary>
        void CheckReturn()
        {
            ApplyWeekTheme();
            if (Orders.Refresh(Sim, TodayKey())) Dirty = true;
            var pending = Offline.Accrue(Sim, NowMs());
            if (pending > 0 && !Sim.State.Bankrupt) OfflineOffered?.Invoke(pending);
        }

        void OnApplicationPause(bool paused) { if (paused) SaveNow(); else if (Sim != null) CheckReturn(); }
        void OnApplicationQuit() => SaveNow();

        // ------------------------------------------------------------------ kare
        void Update()
        {
            if (Sim == null) return;
            var dt = Mathf.Clamp(Time.unscaledDeltaTime, 0, 0.1f);
            if (SimRunning)
            {
                acc += dt * Speed;
                var steps = 0;
                while (acc >= SIM_DT && steps < 60) { Sim.Step(SIM_DT); acc -= (float)SIM_DT; steps++; }
                if (steps >= 60) acc = 0;
                if (steps > 0) Dirty = true;
            }
            Alpha = Mathf.Clamp01(acc / (float)SIM_DT);

            if (SimRunning) TickResidents();
            var ev = Sim.DrainEvents();
            if (ev.Money.Count > 0) MoneyShown?.Invoke(ev.Money);
            foreach (var n in ev.Notifications) Toast?.Invoke(n);
            foreach (var g in ev.Game) GameEventRaised?.Invoke(g);
            if (Sim.State.Day != lastDay) { lastDay = Sim.State.Day; if (Sim.State.LastSummary != null) DayEnded?.Invoke(Sim.State.LastSummary); }

            foreach (var c in Sim.State.Contracts)
                if (c.Status == "completed" && c.Internal != true && doneSeen.Add(c.Id)) ContractCompleted?.Invoke(c.Id);
            UpdateTutorial();
            orderTimer -= dt;
            if (orderTimer <= 0) { orderTimer = 5; ApplyWeekTheme(); if (Orders.Refresh(Sim, TodayKey())) Dirty = true; }
            autosaveTimer += dt;
            if (autosaveTimer > 45 && (SimRunning || Dirty)) { autosaveTimer = 0; SaveNow(); }
        }

        void TickResidents()
        {
            var st = Residents.TickWelcome(Sim);
            if (st == null) return;
            if (st.Kind == "visit") PauseReasons.Add("resident");
            Dirty = true;
            Resident?.Invoke(st);
        }

        void UpdateTutorial()
        {
            TickReceipt();
            var s = Sim.State;
            if (Founding.Phase(Sim) == "roads" && Founding.Connected(Sim))
            {
                s.Chapter.Flags.Add("foundingConnected");
                if (!s.Chapter.Flags.Contains("guideOff")) DeliveryIntro.Start(s);
                SaveNow();
            }
            var t = s.Tutorial;
            if (!t.Active || t.Completed || !DeliveryIntro.On(s)) return;
            if (DeliveryIntro.Tick(s, PanelOpen == "contracts"))
            {
                if (t.Completed)
                {
                    var done = s.Contracts.Where(c => c.Internal != true && c.Status == "completed").OrderByDescending(c => c.FinishedAt ?? 0).FirstOrDefault();
                    if (done != null) pendingReceipt = done.Id;
                }
                SaveNow();
            }
        }

        /// <summary>İlk teslimat makbuzu: araç depoya dönüp maliyet kesinleşince açılır.</summary>
        void TickReceipt()
        {
            if (pendingReceipt == null) return;
            var busy = Sim.State.Vehicles.Any(v => v.State == "returning" && (v.ContractId == pendingReceipt || v.ContractId == null));
            if (busy) return;
            var id = pendingReceipt; pendingReceipt = null;
            ReceiptReady?.Invoke(id);
        }

        public void ResumeFrom(string reason) { PauseReasons.Remove(reason); }
        public void SetSpeed(float s) { Speed = s; Paused = false; }
        public void TogglePause() { Paused = !Paused; }

        /// <summary>Kullanıcı işlemi sonrası: kayıt kirli, hemen kaydetme gerekmez (45 sn'lik döngü yakalar).</summary>
        public void Touched() { Dirty = true; }
    }
}
