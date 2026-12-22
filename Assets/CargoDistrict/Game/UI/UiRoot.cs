using System;
using System.Collections.Generic;
using System.Linq;
using CargoDistrict.Sim;
using UnityEngine;
using UnityEngine.UI;
using SimCore = CargoDistrict.Sim.Sim;
using static CargoDistrict.Sim.Balance;

namespace CargoDistrict.Game.UI
{
    /// <summary>
    /// Aşama 3 arayüzü — tamamen kodla kurulan UGUI. Web sürümündeki ekranların sade karşılığı:
    /// üst şerit (nakit, gün/saat, seviye, duraklat/hız), alt menü (Sözleşmeler, Filo, İnşa, Şirket + uyarı rozetleri),
    /// alt sayfa paneller, seçim kartı, araç onay çubuğu, rehber kartı, bildirimler ve modal kartlar
    /// (sakin ziyareti, ilk teslimat makbuzu, çevrimdışı gelir, gün sonu, anlatıcı haberi).
    /// Paneller imza değişince yeniden kurulur; düğmeler basılırken yok edilmesin diye her karede kurulmaz.
    /// </summary>
    public partial class UiRoot : MonoBehaviour
    {
        GameController gc; CameraRig rig; ToolController tools;
        SimCore Sim => gc.Sim;
        static string L(string tr, string en) => Loc.Lang == "tr" ? tr : en;

        Canvas canvas; RectTransform safe, safeTop, menuSafe;
        // telefonda düğmeler irileşir, yan yana duran parçalar dar ekrana göre yer değiştirir
        static float HudH => Phone.On ? 52 : 48;
        static float Top => HudH + 8;
        static float Left => Phone.On ? 98 : 90;
        // üst şerit
        Text cashT, dayT, levelT; Image xpFill, pauseIcon; Button pauseB;
        // alt menü
        readonly Dictionary<string, Text> badges = new Dictionary<string, Text>();
        // panel
        RectTransform sheet, sheetContent, sheetTabs; Text sheetTitle; string panel = "none", tab; string panelSig; float sheetTimer;
        // araç çubuğu, rehber, bildirim, modal
        RectTransform toolBar; Text toolText; Button confirmB, rotateB, routeB, undoB; RectTransform brushRow; readonly Dictionary<string, Button> brushB = new Dictionary<string, Button>();
        RectTransform guide; Text guideText;
        RectTransform toastRoot; readonly List<(GameObject go, float until)> toasts = new List<(GameObject, float)>();
        RectTransform modal; readonly Queue<Action> modalQueue = new Queue<Action>(); bool modalOpen;
        string newGameArm; float newGameArmUntil; double lastLevel = -1;

        public void Init(GameController g, CameraRig r, ToolController t)
        {
            gc = g; rig = r; tools = t;
            Loc.Init();
            Build();
            gc.Toast += n => ShowToast(Loc.M(n.Text), n.Kind);
            gc.Resident += OnResident;
            gc.ReceiptReady += id => Enqueue(() => ShowReceipt(id)); gc.ContractCompleted += OfferLine;
            gc.OfflineOffered += amt => Enqueue(ShowOffline);
            gc.DayEnded += d => Enqueue(() => ShowDay(d));
            gc.SimReplaced += _ => { ClosePanel(); modalQueue.Clear(); CloseModal(); };
            tools.Changed += () => { RefreshToolBar(); if (tools.Selection != null && tools.Mode == "select") OpenPanel("info"); else if (panel == "info") ClosePanel(); };
            tools.Failed += m => { ShowToast(m, "warn"); Audio.Sfx.Play("error"); };
            gc.MoneyShown += list => { if (list.Any(m => m.Amount > 0)) Audio.Sfx.Play("cash"); };
            gc.GameEventRaised += e => { if (e.Type == "unloaded") Audio.Sfx.Play("drop"); };
            gc.SimReplaced += sim => { if (firstLoad) { firstLoad = false; ShowMainMenu(); } lastLevel = sim.Level; if (gc.RecoveredFromBackup) ShowToast(L("Ana kayıt açılamadı; en son yedek açıldı.", "Main save could not be opened; the latest backup was loaded."), "warn"); };
            var ads = Platform.TestAds.Instance;
            ads.Presenter = PresentTestAd;
            // ilk yol (kuruluş), ilk sevkiyat (rehber) ve kayıt kurtarma sırasında reklam yok
            ads.Blocked = () => gc.Sim == null || Founding.Phase(gc.Sim) != null || (gc.Sim.State.Tutorial.Active && !gc.Sim.State.Tutorial.Completed) || gc.RecoveredFromBackup;
            Loc.Changed += () => { var p = panel; Destroy(canvas.gameObject); badges.Clear(); toasts.Clear(); modalOpen = false; Build(); if (p != "none") OpenPanel(p); if (menuOpen) ShowMainMenu(); };
        }

        // ================================================================== kurulum
        void Build()
        {
            var cgo = new GameObject("UI Canvas", typeof(RectTransform));
            cgo.transform.SetParent(transform, false);
            canvas = cgo.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 10;
            var sc = cgo.AddComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; FitScale();
            sc.matchWidthOrHeight = 1; // oyun yatay 1920×1080
            cgo.AddComponent<GraphicRaycaster>();
            safe = K.Rect("Safe", cgo.transform).Anchor(Vector2.zero, Vector2.one);
            safeTop = K.Rect("SafeTop", cgo.transform).Anchor(Vector2.zero, Vector2.one);
            ApplySafeArea();

            BuildHud(); BuildDock(); BuildCamera(); BuildGuide(); BuildToolBar(); BuildSheet();
            toastRoot = K.Rect("Toasts", safeTop); PlaceToasts();
            var tv = K.VList(toastRoot, 6, 0); tv.childAlignment = TextAnchor.UpperCenter;
            modal = K.Rect("Modal", cgo.transform).Anchor(Vector2.zero, Vector2.one);
            var dim = modal.gameObject.AddComponent<Image>(); dim.color = new Color(0, 0, 0, 0.45f);
            modal.gameObject.SetActive(false);
        }

        Rect lastSafe;
        void ApplySafeArea()
        {
            lastSafe = Phone.Safe;
            foreach (var r in new[] { safe, safeTop, menuSafe }) if (r) { r.anchorMin = lastSafe.min; r.anchorMax = lastSafe.max; }
        }

        /// <summary>Bildirimler: bilgisayarda üst ortada; telefonda açık paneli ve rehberi örtmeyecek yerde.</summary>
        void PlaceToasts()
        {
            if (!Phone.On) toastRoot.Anchor(new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-210, -300), new Vector2(210, -60));
            else if (panel == "info") toastRoot.Anchor(new Vector2(0, 1), new Vector2(0, 1), new Vector2(Left, -300), new Vector2(Left + 290, -Top));
            else toastRoot.Anchor(Vector2.one, Vector2.one, new Vector2(-308, -300), new Vector2(-62, -Top));
        }

        Text netT, repT, timeT; Image netStrip; readonly List<(float speed, Button b)> speedB = new List<(float, Button)>();
        readonly Dictionary<string, (Image bg, Image ring)> dockB = new Dictionary<string, (Image, Image)>(); RectTransform sheetBody;
        Vector3 home; SimCore homeSim; float turn;

        static void RoundBtn(Button b, float r = 9) => b.GetComponent<Image>().Round(r);

        Text HudGroup(Transform bar, string label, float width, out Text lab)
        {
            var g = K.Rect("Grup", bar); g.Size(minH: 40, prefW: width);
            lab = K.Ui(g, label, Phone.On ? 11 : 10, K.ChromeDim); lab.rectTransform.Anchor(new Vector2(0, 0.5f), Vector2.one, new Vector2(12, 0), new Vector2(-6, -2));
            var v = K.Ui(g, "", 14, K.ChromeText); v.rectTransform.Anchor(Vector2.zero, new Vector2(1, 0.5f), new Vector2(12, 2), new Vector2(-6, 2));
            K.Box("Ayraç", g, K.ChromeLine).rectTransform.Anchor(new Vector2(1, 0.12f), new Vector2(1, 0.88f), new Vector2(-1, 0), Vector2.zero);
            return v;
        }

        /// <summary>Üst çubuğun zemini telefonda çentiğin altına kadar uzanır.</summary>
        static float Bleed => Phone.On ? 160 : 0;

        /// <summary>Üst çubuk (web Hud.tsx): menü, nakit, bugün, seviye, itibar, gün/saat; sağda duraklat ve hızlar.</summary>
        void BuildHud()
        {
            var bar = K.Box("HUD", safe, K.Chrome).rectTransform.Anchor(new Vector2(0, 1), Vector2.one, new Vector2(-Bleed, -HudH), new Vector2(Bleed, Bleed));
            K.Box("Çizgi", bar, K.ChromeLine).rectTransform.Anchor(Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, 1));
            var row = K.Rect("Satır", bar).Anchor(Vector2.zero, Vector2.one, new Vector2(Bleed, 0), new Vector2(-Bleed, -Bleed)); float W(float pc, float phone) => Phone.On ? phone : pc;
            var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(6, 8, 4, 4); h.spacing = 4; h.childControlWidth = h.childControlHeight = true; h.childForceExpandHeight = true; h.childForceExpandWidth = false; h.childAlignment = TextAnchor.MiddleLeft;

            var menuB = K.Button(row, "", () => { gc.SaveNow(); ClosePanel(); menuPanel = null; ShowMainMenu(); }, Color.clear, K.ChromeText); menuB.Size(minH: 40, prefW: W(44, 48));
            K.IconAt(menuB.transform, "ui_Menu", 20, K.ChromeText, new Vector2(0.5f, 0.5f), Vector2.zero);
            cashT = HudGroup(row, Loc.T("hud.cash"), W(112, 98), out _);
            netT = HudGroup(row, Loc.T("hud.today"), W(92, 86), out _);
            var lv = HudGroup(row, "", W(118, 92), out levelT); lv.text = "";
            var xpBg = K.Box("Xp", lv.transform.parent, new Color(1, 1, 1, 0.18f)).Round(3); xpBg.rectTransform.Anchor(new Vector2(0, 0), new Vector2(1, 0), new Vector2(12, 8), new Vector2(-14, 14));
            xpFill = K.Box("Fill", xpBg.transform, K.DockRing).Round(3); xpFill.rectTransform.Anchor(Vector2.zero, new Vector2(0, 1));
            repT = HudGroup(row, Loc.T("hud.rep"), W(78, 88), out _);
            timeT = HudGroup(row, "", W(88, 72), out dayT);
            K.Rect("Boşluk", row).Size(flexW: 1);

            pauseB = K.Button(row, "", () => { gc.TogglePause(); gc.Touched(); }, K.ChromeHead, K.ChromeText); pauseB.Size(minH: 38, prefW: W(44, 48)); RoundBtn(pauseB);
            pauseIcon = K.IconAt(pauseB.transform, "ui_Pause", 17, K.ChromeText, new Vector2(0.5f, 0.5f), Vector2.zero);
            speedB.Clear();
            foreach (var sp in new[] { 1f, 2f, 4f })
            {
                var v = sp; var b = K.Button(row, sp + "×", () => gc.SetSpeed(v), K.ChromeHead, K.ChromeText, 14); b.Size(minH: 38, prefW: W(44, 48)); RoundBtn(b); b.GetComponentInChildren<Text>().font = K.UiFont;
                speedB.Add((sp, b));
            }
        }

        /// <summary>Arayüz büyüklüğü: sayı küçüldükçe düğme ve yazılar büyür. Giriş ekranı oyundan daha iridir.</summary>
        void FitScale()
        {
            var sc = canvas ? canvas.GetComponent<CanvasScaler>() : null; if (!sc) return;
            sc.referenceResolution = Phone.On ? new Vector2(Phone.Height * 16 / 9, Phone.Height) : menuOpen ? new Vector2(1138, 640) : new Vector2(1440, 810);
        }

        /// <summary>Sol menü (web .dock): ikon üstte, ad altta.</summary>
        void BuildDock()
        {
            var dock = K.Box("Dock", safe, K.Chrome).Round(14).rectTransform; dock.pivot = new Vector2(0, 1);
            dock.Anchor(new Vector2(0, 1), new Vector2(0, 1), Phone.On ? new Vector2(6, -Top - 272) : new Vector2(8, -316), new Vector2(Left - 8, -Top));
            var v = K.VList(dock, 4, 5); v.childForceExpandHeight = true; dockB.Clear();
            foreach (var (id, icon) in new[] { ("build", "ui_Hammer"), ("contracts", "ui_FileText"), ("fleet", "ui_Truck"), ("company", "ui_Building2") })
            {
                var key = id; var b = K.Button(dock, Loc.T("dock." + id), () => TogglePanel(key), K.DockOn, K.ChromeText, Phone.On ? 11 : 10); RoundBtn(b, 10);
                var t = b.GetComponentInChildren<Text>(); t.font = K.UiFont; t.horizontalOverflow = HorizontalWrapMode.Overflow; t.rectTransform.Anchor(Vector2.zero, new Vector2(1, 0), new Vector2(0, 6), new Vector2(0, 22));
                K.IconAt(b.transform, icon, 22, id == "build" ? K.Mint : K.ChromeText, new Vector2(0.5f, 1), new Vector2(0, -20));
                dockB[id] = (b.GetComponent<Image>(), K.Ring(b.transform, 10, K.DockRing));
                var badge = K.Box("Badge", b.transform, K.Danger).Round(9); badge.rectTransform.Anchor(Vector2.one, Vector2.one, new Vector2(-21, -20), new Vector2(-3, -2));
                var bt = K.Ui(badge.transform, "", 10, Color.white, TextAnchor.MiddleCenter); bt.rectTransform.Anchor(Vector2.zero, Vector2.one);
                badge.gameObject.SetActive(false); badges[id] = bt;
            }
            RefreshDock();
        }

        void RefreshDock()
        {
            foreach (var kv in dockB) { var on = panel == kv.Key; kv.Value.bg.color = on || kv.Key == "build" ? K.DockOn : Color.clear; kv.Value.ring.enabled = on || kv.Key == "build"; }
        }

        /// <summary>Kamera düğmeleri (web .cam-ctrl): sağ altta.</summary>
        GameObject cameraRow;
        void BuildCamera()
        {
            var row = K.Rect("Kamera", safe).Anchor(new Vector2(1, 0), new Vector2(1, 0), new Vector2(-196, 10), new Vector2(-10, 54)); cameraRow = row.gameObject;
            if (Phone.On) row.Anchor(Vector2.one, Vector2.one, new Vector2(-54, -Top - 196), new Vector2(-8, -Top)); // telefonda sağ kenarda alt alta
            HorizontalOrVerticalLayoutGroup h = Phone.On ? row.gameObject.AddComponent<VerticalLayoutGroup>() : row.gameObject.AddComponent<HorizontalLayoutGroup>(); h.spacing = 4; h.childControlWidth = h.childControlHeight = h.childForceExpandWidth = h.childForceExpandHeight = true;
            void Btn(string icon, UnityEngine.Events.UnityAction a)
            {
                var b = K.Button(row, "", a, Color.white, K.Text); RoundBtn(b, 22); K.Ring(b.transform, 22, new Color(31 / 255f, 116 / 255f, 214 / 255f, 0.35f));
                K.IconAt(b.transform, icon, 19, K.Text, new Vector2(0.5f, 0.5f), Vector2.zero);
            }
            Btn("ui_RotateCcw", () => turn = 45); Btn("ui_RotateCw", () => turn = -45);
            Btn("ui_LocateFixed", () =>
            {
                var d = Sim.OwnedDepots().FirstOrDefault(); rig.Follow(null);
                rig.Frame(d != null ? Grid.W(d.X + d.W / 2, d.Y + d.H / 2) : home, d != null ? rig.StartDistance : rig.StartDistanceNoDepot);
            });
            Btn("ui_Navigation2", () => turn = Mathf.DeltaAngle(rig.Yaw, 0));
        }

        /// <summary>Yan panel: işler solda (menünün yanında), seçim kartı sağda.</summary>
        void PlaceSheet(bool right)
        {
            if (right) sheet.Anchor(new Vector2(1, 0), Vector2.one, Phone.On ? new Vector2(-364, 8) : new Vector2(-388, 66), new Vector2(-10, -Top));
            else sheet.Anchor(Vector2.zero, new Vector2(0, 1), new Vector2(Left, 8), new Vector2(Left + (Phone.On ? 372 : 392), -Top));
        }

        void BuildSheet()
        {
            sheet = K.Box("Sheet", safe, K.SheetBg).Round(14).rectTransform; PlaceSheet(false);
            var hb = K.Box("Başlık", sheet, K.ChromeHead).Round(14).rectTransform.Anchor(new Vector2(0, 1), Vector2.one, new Vector2(0, -50), Vector2.zero);
            K.Box("Alt", hb, K.ChromeHead).rectTransform.Anchor(Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, 16));
            sheetTitle = K.Ui(hb, "", 20, Mats.Hex(0xFFF5DC), TextAnchor.MiddleLeft, K.Serif); sheetTitle.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(16, 0), new Vector2(-54, 0));
            var closeB = K.Button(hb, "", ClosePanel, Color.clear, K.ChromeText); ((RectTransform)closeB.transform).Anchor(new Vector2(1, 0), Vector2.one, new Vector2(-50, 3), new Vector2(-4, -3));
            K.IconAt(closeB.transform, "ui_X", 20, Mats.Hex(0xFFF5DC), new Vector2(0.5f, 0.5f), Vector2.zero);
            var tabs = K.Row(sheet, 6, "Tabs"); tabs.padding = new RectOffset(10, 10, 0, 0);
            sheetTabs = tabs.GetComponent<RectTransform>().Anchor(new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -102), new Vector2(0, -58));
            sheetBody = K.Rect("Body", sheet).Anchor(Vector2.zero, Vector2.one, new Vector2(0, 8), new Vector2(0, -106));
            sheetContent = K.Scroll(sheetBody, out _);
            sheet.gameObject.SetActive(false);
        }

        static void AutoHeight(RectTransform r) { r.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize; }

        void BuildToolBar()
        {
            var img = K.Box("ToolBar", safe, K.CardBg).Round(14); toolBar = img.rectTransform; toolBar.pivot = new Vector2(0.5f, 0);
            toolBar.Anchor(new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(-290, 12), new Vector2(290, 120));
            K.VList(toolBar, 8, 12); AutoHeight(toolBar); K.Ring(toolBar, 14, K.Line);
            toolText = K.Label(toolBar, "", 15, K.Text, TextAnchor.MiddleCenter, FontStyle.Bold); toolText.Size(minH: 24);
            // 3.43 peyzaj fırçaları (yalnız peyzaj aracında görünür)
            brushRow = K.Row(toolBar).GetComponent<RectTransform>(); brushB.Clear();
            foreach (var br in new[] { "stream", "pond", "fill" })
            {
                var bb = br; brushB[br] = K.Button(brushRow, Loc.T("terrain." + br), () => tools.SetMode("terrain", bb), K.PanelHi, K.Text, 13);
            }
            var row = K.Row(toolBar);
            routeB = K.Button(row.transform, Loc.T("bay.plan"), () => tools.SuggestRoute(), Mats.Hex(0x103149), Color.white, 13);
            undoB = K.Button(row.transform, Loc.T("terrain.undo"), () => tools.UndoTerrain(), K.PanelHi, K.Text, 13);
            rotateB = K.Button(row.transform, Loc.T("tool.rotate"), () => tools.RotateBuild(), K.PanelHi, K.Text);
            K.Button(row.transform, Loc.T("tool.cancel"), () => tools.Cancel(), K.PanelHi, K.Text);
            confirmB = K.Button(row.transform, Loc.T("tool.confirm"), () => { var p = tools.Pending; tools.Confirm(); gc.Touched(); if (p != null && p.Ok) Audio.Sfx.Play("build"); });
            toolBar.gameObject.SetActive(false);
        }

        void BuildGuide()
        {
            var img = K.Box("Guide", safe, K.CardBg).Round(14); guide = img.rectTransform; guide.pivot = new Vector2(0, 1);
            guide.Anchor(new Vector2(0, 1), new Vector2(0, 1), new Vector2(Left, -160), new Vector2(Left + (Phone.On ? 326 : 360), -Top));
            K.VList(guide, 8, 12); AutoHeight(guide); K.Ring(guide, 14, K.Line);
            var row = K.Row(guide, 10); row.childForceExpandWidth = false;
            K.Icon(row.transform, "Art/artie_bust", 58); // anlatıcı: Artie Sterling
            guideText = K.Label(row.transform, "", 14); guideText.Size(flexW: 1);
            var skip = K.Button(guide, L("Rehberi kapat", "Hide guide"), () => { Sim.State.Chapter.Flags.Add("guideOff"); Sim.State.Tutorial.Active = false; gc.Touched(); }, K.PanelHi, K.Text, 12);
            var skipH = Phone.On ? 42 : 34; skip.Size(minH: skipH); skip.GetComponent<LayoutElement>().preferredHeight = skipH;
            guide.gameObject.SetActive(false);
        }

        void UpdateHud()
        {
            var s = Sim.State; var c = Sim.Clock(); var lp = Sim.LevelProgress(); var net = s.Today.Income - s.Today.Expense;
            cashT.text = Loc.Money(s.Cash); cashT.color = s.Cash < 0 ? Mats.Hex(0xFFB2A8) : K.ChromeText;
            netT.text = Loc.Signed(net); netT.color = net < 0 ? Mats.Hex(0xFFB2A8) : net > 0 ? Mats.Hex(0x8FE3B0) : K.ChromeText;
            levelT.text = Loc.T("hud.level", ("level", Sim.Level)); repT.text = Js.Round(s.Reputation).ToString();
            dayT.text = Loc.T("hud.day", ("day", s.Day)); timeT.text = $"{c.Hour:00}:{c.Minute:00}";
            xpFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01((float)lp.Frac), 1);
            if (pauseIcon) pauseIcon.sprite = K.LoadSprite(gc.Paused ? "Icons/ui_Play" : "Icons/ui_Pause");
            pauseB.GetComponent<Image>().color = gc.Paused ? K.Action : K.ChromeHead;
            foreach (var (sp, b) in speedB) b.GetComponent<Image>().color = !gc.Paused && Mathf.Approximately(gc.Speed, sp) ? K.Action : K.ChromeHead;

            if (homeSim != Sim) { homeSim = Sim; home = rig.Target; }
            if (turn != 0) { var step = Mathf.MoveTowards(0, turn, 240 * Time.unscaledDeltaTime); rig.Yaw += step; turn -= step; if (Mathf.Abs(turn) < 0.01f) turn = 0; }
        }

        // ================================================================== kare güncellemesi
        void Update()
        {
            if (gc == null || Sim == null || canvas == null) return;
            if (Phone.Safe != lastSafe) { ApplySafeArea(); FitScale(); }
            var s = Sim.State;
            UpdateHud();

            var al = Alerts.Of(Sim);
            SetBadge("contracts", al.Contracts);
            SetBadge("fleet", al.Fleet);

            UpdateGuide();
            if (toolBar.gameObject.activeSelf) RefreshToolBar();
            if (lastLevel >= 0 && Sim.Level > lastLevel) { Audio.Sfx.Play("level"); ShowToast(Loc.T("hud.level", ("level", Sim.Level)), "success"); }
            lastLevel = Sim.Level;
            Platform.TestAds.Instance.Tick(Time.unscaledDeltaTime, gc.SimRunning && !modalOpen);

            sheetTimer -= Time.unscaledDeltaTime;
            if (panel != "none" && sheetTimer <= 0) { sheetTimer = 0.5f; var sig = Signature(); if (sig != panelSig) RebuildPanel(); }

            for (var i = toasts.Count - 1; i >= 0; i--)
                if (Time.unscaledTime > toasts[i].until) { Destroy(toasts[i].go); toasts.RemoveAt(i); }

            if (!modalOpen && modalQueue.Count > 0 && !BlocksModal()) { modalOpen = true; modalQueue.Dequeue()(); }
            if (newGameArm != null && Time.unscaledTime > newGameArmUntil) { newGameArm = null; if (menuOpen || panel == "company") RebuildPanel(); }
        }

        /// <summary>Android geri tuşu: önce açık olanı kapatır, sonra giriş ekranına döner, oradan oyundan çıkar.</summary>
        void LateUpdate()
        {
            if (!Phone.On || gc == null || Sim == null || !PointerInput.KeyDown("escape") || tools.CancelFrame == Time.frameCount) return;
            Back();
        }

        void Back()
        {
            if (modalOpen || gc.PauseReasons.Contains("ad")) return;
            if (menuOpen) { if (menuPanel != null) { menuPanel = null; ShowMainMenu(); } else Application.Quit(); }
            else if (panel != "none") ClosePanel();
            else { gc.SaveNow(); menuPanel = null; ShowMainMenu(); }
        }

        /// <summary>Ekran kurtarma ve ilk yol/ilk sevkiyat sırasında kart açılmaz (reklam/araya girme kuralı ile aynı ilke).</summary>
        bool BlocksModal() => menuOpen || Founding.Phase(Sim) != null || tools.Pending != null;

        void SetBadge(string id, DockAlert a)
        {
            var t = badges[id]; var on = a != null && a.Count > 0 && a.Level != null && a.Level != "none";
            t.transform.parent.gameObject.SetActive(on);
            if (!on) return;
            t.text = Js.Round(a.Count).ToString();
            t.transform.parent.GetComponent<Image>().color = a.Level == "danger" ? K.Danger : Mats.Hex(0xC9861A);
        }

        void UpdateGuide()
        {
            var s = Sim.State; string text = null;
            var phase = Founding.Phase(Sim);
            if (phase == "depot") text = Loc.T("found324.kicker", ("n", 1)) + "\n" + Loc.T("found319.depot");
            else if (phase == "roads") text = Loc.T("found324.kicker", ("n", 2)) + "\n" + Loc.T("found319.roads");
            else if (DeliveryIntro.On(s) && s.Tutorial.Active && !s.Tutorial.Completed)
            {
                var step = (int)s.Tutorial.Step;
                text = step switch
                {
                    0 => L("Sözleşmeler'i aç: ilk müşterinin işi orada.", "Open Contracts: your first customer's job is there."),
                    1 => L("Açık sekmesinde ilk teklifi kabul et.", "Accept the first offer on the Open tab."),
                    2 => L("Aktif sekmesinde minibüsü işe ata.", "Assign the van on the Active tab."),
                    _ => Loc.T("intro318.deliver"),
                };
            }
            if (s.Chapter.Flags.Contains("guideOff") && phase == null) text = null;
            guide.gameObject.SetActive(text != null && (panel == "none" || (panel == "info" && !Phone.On)));
            if (text != null) guideText.text = K.Safe(text);
            if (!menuOpen && phase == "depot" && tools.Mode == "select" && panel == "none" && tools.Pending == null) tools.SetMode("build", "depot");
        }

        // ================================================================== araç çubuğu
        void RefreshToolBar()
        {
            var on = tools.Mode != "select";
            toolBar.gameObject.SetActive(on);
            if (!on) return;
            var p = tools.Pending;
            string hint = tools.Mode switch
            {
                "build" => Loc.T("tool.place.hint"),
                "road" => Loc.T("tool.road.pickStart"),
                "remove" => Loc.T("build.road.removeDesc"),
                "field" => Loc.T("field.pick"),
                "terrain" => Loc.T(tools.Terrain?.Brush == "pond" ? "terrain.tap" : "terrain.draw"),
                _ => "",
            };
            if (p != null)
            {
                var cost = tools.Mode == "terrain" ? "" : " · " + (p.Cost < 0 ? Loc.Signed(-p.Cost) : Loc.Money(p.Cost));
                toolText.text = K.Safe(p.Title + cost + (p.Ok ? "" : "\n" + p.Reason));
                toolText.color = p.Ok ? K.Text : K.Warn;
            }
            else { toolText.text = K.Safe(hint); toolText.color = K.Text; }
            confirmB.interactable = p != null && p.Ok;
            rotateB.gameObject.SetActive(tools.Mode == "build");
            var terrain = tools.Mode == "terrain";
            routeB.gameObject.SetActive(tools.Mode == "road" && Founding.Phase(Sim) == "roads");
            undoB.gameObject.SetActive(terrain); undoB.interactable = tools.CanUndoTerrain;
            brushRow.gameObject.SetActive(terrain);
            if (terrain) foreach (var kv in brushB) kv.Value.GetComponent<Image>().color = kv.Key == tools.Terrain.Brush ? K.Primary : K.PanelHi;
        }

        // ================================================================== bildirim
        void ShowToast(string text, string kind)
        {
            if (string.IsNullOrEmpty(text) || toastRoot == null) return;
            var c = kind == "warn" || kind == "danger" || kind == "error" ? K.Warn : kind == "success" ? K.Ok : K.Action;
            var box = K.Rect("Toast", toastRoot); // zemin ayrı çocuk: görselin kendi boyutu kutuyu uzatmasın
            var back = K.Box("Zemin", box, K.CardBg).Round(10); back.rectTransform.Anchor(Vector2.zero, Vector2.one); K.Ring(back.transform, 10, K.Line);
            back.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var v = K.VList(box.transform, 0, 8); v.padding = new RectOffset(18, 14, 10, 10);
            var strip = K.Box("Strip", box.transform, c); strip.Round(2).rectTransform.Anchor(Vector2.zero, new Vector2(0, 1), new Vector2(7, 8), new Vector2(11, -8));
            strip.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            K.Label(box.transform, text, 14);
            toasts.Add((box.gameObject, Time.unscaledTime + 3.5f));
            while (toasts.Count > 3) { Destroy(toasts[0].go); toasts.RemoveAt(0); }
        }

        void Result(Check c, string okText = null)
        {
            if (c == null) return;
            if (!c.Ok) ShowToast(Loc.M(c.Reason), "warn");
            else { gc.Touched(); if (okText != null) ShowToast(okText, "success"); }
            panelSig = null; sheetTimer = 0;
        }

        // ================================================================== paneller
        void TogglePanel(string id) { if (panel == id) ClosePanel(); else OpenPanel(id); }

        void OpenPanel(string id)
        {
            if (id != "info" && tools.Mode != "select") tools.SetMode("select");
            if (id != "info" && tools.Selection != null) tools.Select(null, null);
            panel = id;
            tab = id switch { "contracts" => "open", "fleet" => "vehicles", "build" => "roads", "company" => "finance", _ => null };
            gc.PanelOpen = id;
            sheet.gameObject.SetActive(true); Audio.Sfx.Play("open");
            // seçim kartı haritayı daha az kaplasın
            PlaceSheet(id == "info"); RefreshDock(); PlaceToasts(); if (Phone.On) cameraRow.SetActive(id != "info");
            RebuildPanel();
        }

        void ClosePanel()
        {
            var was = panel; panel = "none"; gc.PanelOpen = "none";
            if (sheet) { sheet.gameObject.SetActive(false); RefreshDock(); PlaceToasts(); cameraRow.SetActive(true); }
            if (was == "info" && tools.Selection != null) tools.Select(null, null);
        }

        string Signature()
        {
            var s = Sim.State;
            switch (panel)
            {
                case "contracts": return string.Join(",", s.Contracts.Where(c => c.Internal != true).Select(c => c.Id + c.Status + c.VehicleId + c.Delivered)) + "|" + s.Vehicles.Count(v => v.State == "idle") + "|" + Js.Round(s.Cash / 100);
                case "fleet": return string.Join(",", s.Vehicles.Select(v => v.Id + v.State + v.Cargo + v.LineId)) + "|" + Js.Round(s.Cash / 100) + Sim.Level + LinesSig();
                case "build": return Sim.Level + "|" + Js.Round(s.Cash / 100) + "|" + s.Land.Owned.Count;
                case "company": return Js.Round(s.Cash / 100) + "|" + Loan.Debt(Sim) + "|" + Sim.Level + "|" + s.Day + newGameArm + CompanySig();
                case "info":
                {
                    var sel = tools.Selection; if (sel == null) return "";
                    var (k, id) = sel.Value;
                    if (k == "building") { var b = Sim.Building(id); return b == null ? "gone" : id + DepotSig(b) + b.Kind + b.CapacityLevel + b.DockLevel + b.Level + b.Upgrade?.Phase + b.Construction?.Phase + Js.Round(Sim.DepotUsed(b)) + Js.Round(s.Cash / 100); }
                    if (k == "vehicle") { var v = Sim.Vehicle(id); return v == null ? "gone" : id + v.State + v.Cargo; }
                    if (k == "field") { var f = Fields.Of(Sim).FirstOrDefault(x => x.Id == id); return f == null ? "gone" : id + Fields.Stage(f, s.Time) + f.HarvestAt + Js.Round(Fields.Eta(f, s.Time) / 10); }
                    return k + id + Js.Round(s.Cash / 100) + s.Land.Owned.Count;
                }
            }
            return "";
        }

        void RebuildPanel()
        {
            if (menuOpen) { ShowMainMenu(); return; }
            if (panel == "none") return;
            panelSig = Signature();
            K.Clear(sheetContent); K.Clear(sheetTabs);
            sheetTabs.gameObject.SetActive(panel != "info"); sheetBody.offsetMax = new Vector2(0, panel != "info" ? -106 : -54);
            switch (panel)
            {
                case "contracts": sheetTitle.text = Loc.T("contracts.title"); Tabs(("open", "contracts.tab.open"), ("active", "contracts.tab.active")); ContractsBody(); break;
                case "fleet": sheetTitle.text = Loc.T("fleet.title"); Tabs(("vehicles", "fleet.tab.vehicles"), ("buy", "fleet.tab.buy"), ("lines", "lines.tab")); FleetBody(); break;
                case "build": sheetTitle.text = Loc.T("dock.build"); Tabs(("roads", "build.tab.roads"), ("buildings", "build.tab.buildings"), ("land", "build.tab.land")); BuildBody(); break;
                case "company": sheetTitle.text = Loc.T("company.title"); Tabs(("finance", "company.tab.finance"), ("goals", L("Görevler", "Goals")), ("orders", L("Sipariş", "Orders")), ("lab", L("Atölye", "Lab")), ("settings", "settings.title")); CompanyBody(); break;
                case "info": InfoBody(); break;
            }
            sheetContent.anchoredPosition = Vector2.zero;
        }

        void Tabs(params (string id, string key)[] list)
        {
            foreach (var (id, key) in list)
            {
                var k = id; var on = tab == id;
                K.Button(sheetTabs, Loc.Has(key) ? Loc.T(key) : key, () => { tab = k; RebuildPanel(); }, on ? K.Action : K.PanelHi, on ? K.ActionText : K.Text, list.Length >= 4 ? 12 : 14);
            }
        }

        RectTransform Card() => K.Card(cardHost ? cardHost : sheetContent);
        Text Line(Transform t, string s, int size = 14, Color? c = null, FontStyle st = FontStyle.Normal) => K.Label(t, s, size, c, TextAnchor.MiddleLeft, st);
        static string Name(Msg m) => Loc.M(m);
        string BName(string id) { var b = Sim.Building(id); return b == null ? "?" : Name(b.Name); }
        static string Product(string p) => Loc.Has("product." + p) ? Loc.T("product." + p) : p;
        void Empty(string key) => Line(sheetContent, Loc.T(key), 14, K.Dim);

        // ------------------------------------------------------------------ sözleşmeler
        void ContractsBody()
        {
            var s = Sim.State;
            if (tab == "open")
            {
                // telefonda önce teklifler görünsün: süzgeç seçilmemişse tanıtım ve süzgeçler listenin altına iner
                var late = Phone.On && !cFilter.Any;
                if (!late) WeekBanner();
                CharterCard();
                var all = s.Contracts.Where(c => c.Status == "open" && c.Internal != true).ToList();
                if (all.Count > 0 && !late) FilterChips(all);
                var open = CardView.FilterContracts(Sim, all, cFilter);
                if (all.Count == 0) Empty("contracts.empty.open");
                else if (open.Count == 0)
                {
                    Empty("filter.none");
                    K.Button(sheetContent, Loc.T("filter.clear"), () => { cFilter = new CardView.Filter(); RebuildPanel(); }, K.PanelHi, K.Text, 13);
                }
                var th = gc.CurrentWeekTheme;
                foreach (var c in open)
                {
                    var card = Card(); var id = c.Id;
                    // web 3.38 UI-3: başlık + tek net satırı; ayrıntı katlı; kabul sağda
                    var head = K.Row(card, 6); head.childForceExpandWidth = false;
                    K.Item(head.transform, c.Product, 22);
                    Line(head.transform, $"{Product(c.Product)} · {Loc.T("contracts.units", ("n", c.Quantity))}", 15, K.Text, FontStyle.Bold).Size(flexW: 1);
                    if (c.Product == th.Product) Line(head.transform, Loc.T("week.tag", ("pct", Js.Round((th.Mul - 1) * 100))), 12, K.Action, FontStyle.Bold);
                    Line(card, $"{BName(c.SourceId)} → {BName(c.DestId)}", 13, K.Dim);
                    var net = CardView.Net(Sim, c);
                    var len = Loc.T(CardView.IsShort(c) ? "contracts.short" : "contracts.long") + " · " + Loc.Duration(c.DurationHours * SIM_SECONDS_PER_GAME_HOUR);
                    if (net != null) Line(card, $"{Loc.T("contracts.netEst")} {Loc.Signed(net.Value)} · {len}", 14, net.Value > 0 ? K.Ok : K.Warn, FontStyle.Bold);
                    else Line(card, len + " · " + Loc.T("contracts.noFit"), 13, K.Warn);
                    var open1 = expanded.Contains(id);
                    if (open1)
                    {
                        Line(card, $"{Loc.T("contracts.pay")} {Loc.Money(c.Payment)} · {Loc.T("contracts.penalty")} {Loc.Money(Relaxed ? 0 : c.Penalty)}", 13);
                        var type = Contracts.RecommendVehicleType(Sim, c);
                        if (type != null)
                        {
                            var est = Contracts.EstimateFor(Sim, c, type);
                            Line(card, $"{Loc.T("contracts.recommended")}: {Loc.T("vehicle." + type)} · {Loc.T("contracts.tripsN", ("n", est.Trips))}", 13, K.Dim);
                        }
                        Line(card, Loc.T("contracts.expiresIn", ("time", Loc.Duration(Math.Max(0, c.ExpiresAt - s.Time)))), 12, K.Dim);
                    }
                    var chk = Contracts.CanAccept(Sim, c);
                    var row = K.Row(card);
                    K.Button(row.transform, Loc.T("contracts.details") + (open1 ? " –" : " +"), () => { if (!expanded.Remove(id)) expanded.Add(id); RebuildPanel(); }, K.Panel, K.Text, 13);
                    var bt = K.Button(row.transform, Loc.T("contracts.accept"), () => { Result(Contracts.Accept(Sim, id)); tab = "active"; RebuildPanel(); });
                    bt.interactable = chk.Ok;
                    if (!chk.Ok) Line(card, Loc.M(chk.Reason), 12, K.Warn);
                }
                if (late) { if (all.Count > 0) FilterChips(all); WeekBanner(); }
                var rf = Contracts.CanRefreshOffers(Sim);
                // web ile aynı: teklif yenileme ödüllü reklamla (refresh_offers); ödül kimliği tek seferlik
                var ads = Platform.TestAds.Instance;
                if (Relaxed && s.Progress.RefreshesToday == 0)
                {
                    // 3.44 rahat mod: günde bir ücretsiz yenileme
                    K.Button(sheetContent, Loc.T("contracts.refresh") + " · " + Loc.T("terminal.ContractsPanel22"), () => Result(Contracts.RefreshOffers(Sim, "relaxed:" + Js.NumberToString(s.Day))), K.PanelHi, K.Text);
                    return;
                }
                var r = K.Button(sheetContent, Loc.T("contracts.refresh") + " · " + L("test reklamı", "test ad"), () => ads.ShowRewarded("refresh_offers", rid =>
                {
                    if (rid != null) Result(Contracts.RefreshOffers(Sim, rid)); else ShowToast(L("Reklam tamamlanmadı; ödül yok.", "Ad not completed; no reward."), "warn");
                }), K.PanelHi, K.Text);
                r.interactable = rf.Ok && ads.CanOfferReward("refresh_offers");
            }
            else
            {
                var act = s.Contracts.Where(c => (c.Status == "accepted" || c.Status == "in_transit") && c.Internal != true).ToList();
                if (act.Count == 0) Empty("contracts.empty.active");
                foreach (var c in act)
                {
                    var card = Card();
                    var ah = K.Row(card, 6); ah.childForceExpandWidth = false;
                    K.Item(ah.transform, c.Product, 22);
                    Line(ah.transform, $"{Product(c.Product)} · {BName(c.SourceId)} → {BName(c.DestId)}", 15, K.Text, FontStyle.Bold).Size(flexW: 1);
                    var an = CardView.Net(Sim, c);
                    if (an != null) Line(card, $"{Loc.T("contracts.netEst")} {Loc.Signed(an.Value)}", 13, an.Value > 0 ? K.Ok : K.Warn, FontStyle.Bold);
                    Line(card, Loc.T("contracts.deliveredN", ("a", c.Delivered), ("b", c.Quantity)) + $" · {Loc.T("contracts.pay")} {Loc.Money(c.Payment)}", 13);
                    if (c.Deadline != null) Line(card, $"{Loc.T("contracts.timeLeft")}: {Loc.Duration(Math.Max(0, c.Deadline.Value - s.Time))}", 13, Alerts.IsUrgent(Sim, c) ? K.Danger : K.Dim);
                    if (c.VehicleId != null)
                    {
                        var v = Sim.Vehicle(c.VehicleId);
                        if (v != null) Line(card, $"{Loc.M(Fleet.VehicleName(v))} · {Loc.T("veh.state." + v.State)}", 13, K.Action);
                    }
                    else
                    {
                        var rec = Contracts.RecommendVehicleType(Sim, c);
                        var idle = s.Vehicles.Where(v => v.State == "idle" && Contracts.CanAssign(Sim, c, v).Ok)
                            .OrderBy(v => v.Type == rec ? 0 : 1).ThenBy(v => v.Num).ToList();
                        if (idle.Count == 0) Line(card, Loc.T("contracts.noVehicles"), 13, K.Warn);
                        foreach (var v in idle.Take(3))
                        {
                            var cid = c.Id; var vid = v.Id;
                            var label = $"{Loc.T("contracts.assign")} · {Loc.M(Fleet.VehicleName(v))}" + (v.Type == rec ? " ★" : "");
                            K.Button(card, label, () => Result(Contracts.Assign(Sim, cid, vid)));
                        }
                    }
                }
            }
        }

        bool Relaxed => Sim.State.Difficulty == "relaxed";

        /// <summary>3.41 kıyı görevi: ilk teslimattan sonra iki hedeften biri seçilir (kalıcı, bir kez 450).</summary>
        void CharterCard()
        {
            if (Sim.State.CompletedContracts == 0) return;
            var ch = CoastChallenge.Charter(Sim);
            var card = K.Card(sheetContent, K.Panel);
            Line(card, $"{Loc.T("bay.title")} · {Loc.Money(450)}", 15, K.Action, FontStyle.Bold);
            if (ch.Done) { Line(card, Loc.T("bay.paid"), 13, K.Ok); return; }
            if (ch.Kind != null) { Line(card, $"{Loc.T(ch.Kind == "express" ? "bay.fast" : "bay.slow")} · {ch.Count}/{ch.Goal}  {Bar(ch.Count, ch.Goal)}", 13); return; }
            Line(card, Loc.T("bay.hint"), 13, K.Dim);
            var row = K.Row(card);
            foreach (var kind in new[] { "express", "regular" })
            {
                var k = kind;
                K.Button(row.transform, Loc.T(k == "express" ? "bay.fast" : "bay.slow"), () => { if (CoastChallenge.Join(Sim, k)) { gc.Touched(); gc.SaveNow(); RebuildPanel(); } }, K.PanelHi, K.Text, 13);
            }
        }

        /// <summary>3.44: aynı rota üç kez tamamlanınca bir kez hat önerilir (routeCounts 3 → 4).</summary>
        void OfferLine(string contractId)
        {
            var c = Sim.Contract(contractId); var s = Sim.State;
            if (c == null || c.Internal == true || s.RouteCounts == null || s.Tutorial.Active) return;
            var key = Contracts.RouteKey(c.SourceId, c.DestId, c.Product);
            if (s.RouteCounts.Get(key, 0) != 3 || !Lines.ProductsBetween(Sim, c.SourceId, c.DestId).Contains(c.Product)) return;
            if (s.Lines.Any(l => l.SourceId == c.SourceId && l.DestId == c.DestId && l.Product == c.Product)) return;
            s.RouteCounts[key] = 4; gc.Touched();
            Enqueue(() =>
            {
                var m = ModalCard(Loc.T("terminal.ContractsPanel24"));
                K.Label(m, $"{Product(c.Product)} · {BName(c.SourceId)} → {BName(c.DestId)}", 14, K.Dim);
                K.Label(m, Loc.T("terminal.ContractsPanel23"), 15);
                var row = K.Row(m);
                K.Button(row.transform, Loc.T("common.cancel"), CloseModal, K.PanelHi, K.Text);
                K.Button(row.transform, Loc.T("terminal.ContractsPanel24"), () =>
                {
                    CloseModal(); OpenPanel("fleet"); tab = "lines"; editingLine = null;
                    draft = Lines.Defaults(Sim, c.DestId, c.Product); draft.SourceId = c.SourceId; draft.DestId = c.DestId; draft.Product = c.Product;
                    RebuildPanel();
                });
            });
        }

        // web 3.38 UI-3 durumları (kayda yazılmaz)
        CardView.Filter cFilter = new CardView.Filter();
        readonly HashSet<string> expanded = new HashSet<string>();
        CardView.FleetFilter fFilter = CardView.FleetFilter.All;
        readonly HashSet<string> fleetSel = new HashSet<string>(); bool selecting;

        /// <summary>web 3.37 CANLI-1 haftalık tema bandı (ödülsüz; yalnız teklif fiyatı).</summary>
        void WeekBanner()
        {
            var th = gc.CurrentWeekTheme;
            var key = WeekTheme.TodayKey(DateTime.Now);
            var card = K.Card(sheetContent, K.Panel);
            var h = K.Row(card, 6); h.childForceExpandWidth = false;
            K.Item(h.transform, th.Product, 26);
            Line(h.transform, Loc.T("week.title", ("name", Loc.T("week." + th.Id))), 15, K.Action, FontStyle.Bold).Size(flexW: 1);
            Line(card, Loc.T("week.body", ("product", Product(th.Product)), ("pct", Js.Round((th.Mul - 1) * 100)), ("days", WeekTheme.DaysLeft(key))), 13, K.Dim);
        }

        void FilterChips(List<Contract> all)
        {
            Line(sheetContent, Loc.T("filter.label"), 12, K.Dim);
            var r1 = K.Row(sheetContent, 6);
            foreach (var p in CardView.ProductsIn(all))
            {
                var pp = p;
                K.Chip(r1.transform, Product(p), cFilter.Product == p, () => { cFilter.Product = cFilter.Product == pp ? "all" : pp; RebuildPanel(); }, p);
            }
            var r2 = K.Row(sheetContent, 6);
            K.Chip(r2.transform, Loc.T("filter.near"), cFilter.Dist == CardView.Dist.Near, () => { cFilter.Dist = cFilter.Dist == CardView.Dist.Near ? CardView.Dist.All : CardView.Dist.Near; RebuildPanel(); });
            K.Chip(r2.transform, Loc.T("filter.far"), cFilter.Dist == CardView.Dist.Far, () => { cFilter.Dist = cFilter.Dist == CardView.Dist.Far ? CardView.Dist.All : CardView.Dist.Far; RebuildPanel(); });
            K.Chip(r2.transform, Loc.T("filter.gain"), cFilter.GainOnly, () => { cFilter.GainOnly = !cFilter.GainOnly; RebuildPanel(); });
            if (cFilter.Any) K.Chip(r2.transform, Loc.T("filter.clear"), false, () => { cFilter = new CardView.Filter(); RebuildPanel(); });
        }

        void FleetChips()
        {
            var r = K.Row(sheetContent, 6);
            foreach (var f in new[] { CardView.FleetFilter.All, CardView.FleetFilter.Idle, CardView.FleetFilter.Busy, CardView.FleetFilter.Line })
            {
                var ff = f;
                K.Chip(r.transform, Loc.T("fleet.filter." + f.ToString().ToLowerInvariant()), fFilter == f, () => { fFilter = ff; RebuildPanel(); });
            }
            var waiting = Sim.State.Contracts.Count(c => c.Status == "accepted" && string.IsNullOrEmpty(c.VehicleId) && c.Internal != true);
            var r2 = K.Row(sheetContent, 6);
            if (!selecting)
            {
                K.Button(r2.transform, Loc.T("fleet.select"), () => { selecting = true; fleetSel.Clear(); RebuildPanel(); }, K.PanelHi, K.Text, 13);
                if (waiting > 0) Line(r2.transform, Loc.T("fleet.batchHint", ("n", waiting)), 12, K.Dim);
                return;
            }
            K.Button(r2.transform, Loc.T("fleet.selectIdle"), () => { foreach (var v in Sim.State.Vehicles.Where(CardView.Selectable)) fleetSel.Add(v.Id); RebuildPanel(); }, K.PanelHi, K.Text, 13);
            K.Button(r2.transform, Loc.T("fleet.cancelSelect"), () => { selecting = false; fleetSel.Clear(); RebuildPanel(); }, K.PanelHi, K.Text, 13);
            var bar = K.Card(sheetContent, K.Panel);
            Line(bar, Loc.T("fleet.selectN", ("n", fleetSel.Count)) + " · " + Loc.T("fleet.batchHint", ("n", waiting)), 13, K.Dim);
            var go = K.Button(bar, Loc.T("fleet.batchAssign"), () =>
            {
                var n = gc.BatchAssign(fleetSel.ToList());
                if (n > 0) { ShowToast(Loc.T("fleet.batchDone", ("n", n)), "success"); selecting = false; fleetSel.Clear(); }
                else { ShowToast(Loc.T("fleet.batchNone"), "error"); Audio.Sfx.Play("error"); }
                RebuildPanel();
            });
            go.interactable = fleetSel.Count > 0 && waiting > 0;
        }

        // ------------------------------------------------------------------ filo
        void FleetBody()
        {
            var s = Sim.State;
            if (tab == "lines") { LinesBody(); return; }
            if (tab == "vehicles")
            {
                if (s.Vehicles.Count == 0) Empty("fleet.empty");
                else FleetChips();
                foreach (var v in CardView.FilterVehicles(s.Vehicles, fFilter).OrderBy(v => v.HomeDepotId).ThenBy(v => v.Num))
                {
                    var card = Card(); var id = v.Id;
                    if (selecting && CardView.Selectable(v))
                    {
                        var on = fleetSel.Contains(id);
                        K.Chip(card, (on ? "[x] " : "[ ] ") + Loc.M(Fleet.VehicleName(v)), on, () => { if (!fleetSel.Remove(id)) fleetSel.Add(id); RebuildPanel(); });
                    }
                    else Line(card, Loc.M(Fleet.VehicleName(v)), 15, K.Text, FontStyle.Bold);
                    var cargo = v.Cargo > 0 ? $" · {Loc.T("veh.cargo")}: {v.Cargo} {Product(v.CargoProduct)}" : "";
                    Line(card, Loc.T("veh.state." + v.State) + cargo, 13, v.State == "no_route" ? K.Warn : K.Dim);
                    var row = K.Row(card.transform);
                    K.Button(row.transform, Loc.T("veh.follow"), () => { tools.Select("vehicle", id); }, K.PanelHi, K.Text, 13);
                    if (v.State != "idle") K.Button(row.transform, Loc.T("veh.sendHome"), () => Result(Fleet.SendHome(Sim, id)), K.PanelHi, K.Text, 13);
                    var value = Js.Round(VEHICLE_TYPES[v.Type].Price * VEHICLE_RESALE_RATIO);
                    var sell = K.Button(row.transform, Loc.T("veh.sell", ("amount", Loc.Money(value))), () => Result(Fleet.Sell(Sim, id)), K.PanelHi, K.Warn, 13);
                    sell.interactable = Fleet.CanSell(Sim, v).Ok;
                }
            }
            else
            {
                var depot = SelectedDepot() ?? Sim.OwnedDepots().FirstOrDefault();
                if (depot == null) { Line(sheetContent, L("Önce bir depo kur.", "Build a depot first."), 14, K.Warn); return; }
                Line(sheetContent, $"{Loc.T("fleet.homeDepot")}: {Name(depot.Name)} ({Sim.VehiclesAt(depot).Count}/{Sim.DepotFleetSlots(depot)})", 13, K.Dim);
                foreach (var type in VEHICLE_IDS)
                {
                    var def = VEHICLE_TYPES[type]; var card = Card(); var t = type; var did = depot.Id;
                    Line(card, Loc.T("vehicle." + type), 15, K.Text, FontStyle.Bold);
                    Line(card, $"{Loc.T("fleet.capacity")} {def.Capacity} · {Loc.T("fleet.daily")} {Loc.Money(def.DailyCost)}", 13, K.Dim);
                    var chk = Fleet.CanBuy(Sim, type, depot);
                    var b = K.Button(card, $"{Loc.T("fleet.buy")} · {Loc.Money(def.Price)}", () => Result(Fleet.Buy(Sim, t, did)));
                    b.interactable = chk.Ok;
                    if (!chk.Ok) Line(card, Loc.M(chk.Reason), 12, K.Warn);
                }
            }
        }

        Building SelectedDepot()
        {
            var sel = tools.Selection;
            if (sel == null || sel.Value.kind != "building") return null;
            var b = Sim.Building(sel.Value.id);
            return b != null && b.IsOwnedDepot ? b : null;
        }

        // ------------------------------------------------------------------ inşa
        void BuildBody()
        {
            var lvl = Sim.Level;
            if (tab == "roads")
            {
                foreach (var kind in new[] { "local", "main" })
                {
                    var k = kind; var card = Card();
                    Line(card, Loc.T("build.road." + kind), 15, K.Text, FontStyle.Bold);
                    var rd = CityConfig.ROADS[kind]; var roadLocked = lvl < rd.UnlockLevel;
                    Line(card, Loc.T("build.road." + kind + "Desc", ("c", rd.CostPerTile), ("p", Js.Round((rd.Speed - 1) * 100))), 13, K.Dim);
                    K.Button(card, Loc.T("build.place"), () => { tools.RoadKind = k; ClosePanel(); tools.SetMode("road"); }).interactable = !roadLocked;
                    if (roadLocked) Line(card, Loc.T("build.locked", ("level", rd.UnlockLevel)), 12, K.Warn);
                }
                var rc = Card();
                Line(rc, Loc.T("build.road.remove"), 15, K.Text, FontStyle.Bold);
                Line(rc, Loc.T("build.road.removeDesc"), 13, K.Dim);
                K.Button(rc, Loc.T("build.road.remove"), () => { ClosePanel(); tools.SetMode("remove"); }, K.PanelHi, K.Warn);
                if (Founding.Meadow(Sim))
                {
                    var tc = Card();
                    Line(tc, Loc.T("terrain.title"), 15, K.Text, FontStyle.Bold);
                    Line(tc, Loc.T("terrain.stream") + " · " + Loc.T("terrain.pond") + " · " + Loc.T("terrain.fill"), 13, K.Dim);
                    K.Button(tc, Loc.T("terrain.title"), () => { ClosePanel(); tools.SetMode("terrain", "stream"); });
                }
            }
            else if (tab == "buildings")
            {
                foreach (var cat in CityConfig.CATALOG)
                {
                    Line(sheetContent, Loc.T("build.tab." + cat.Key), 13, K.Dim, FontStyle.Bold);
                    foreach (var id in cat.Value)
                    {
                        if (!CityConfig.BUILDS.TryGetValue(id, out var def)) continue;
                        var card = Card(); var d = id;
                        Line(card, Loc.T("build." + id), 15, K.Text, FontStyle.Bold);
                        if (Loc.Has("build." + id + ".desc")) Line(card, Loc.T("build." + id + ".desc"), 13, K.Dim);
                        var locked = lvl < def.UnlockLevel || (def.AfterBridge && Sim.State.Bridge != "done");
                        var b = K.Button(card, $"{Loc.T("build.place")} · {Loc.Money(def.Cost)}", () => { ClosePanel(); tools.SetMode("build", d); });
                        b.interactable = !locked;
                        if (lvl < def.UnlockLevel) Line(card, Loc.T("hud.level", ("level", def.UnlockLevel)), 12, K.Warn);
                    }
                }
            }
            else
            {
                var land = Card();
                Line(land, Loc.T("land.title"), 15, K.Text, FontStyle.Bold);
                Line(land, Loc.T("build.land.desc"), 13, K.Dim);
                Line(land, L("Haritada kilitli (koyu) parsele dokun.", "Tap a locked (dark) parcel on the map."), 13, K.Action);
                var fc = Card();
                Line(fc, Loc.T("field.title"), 15, K.Text, FontStyle.Bold);
                Line(fc, Loc.T("field.hint"), 13, K.Dim);
                foreach (var crop in Fields.CROP_IDS)
                {
                    var cr = crop;
                    var cb = K.Button(fc, $"{Loc.T("crop." + crop)} · {Loc.Money(Fields.CROPS[crop].Cost)}", () => { ClosePanel(); tools.SetMode("field", cr); }, K.PanelHi, K.Text);
                    K.IconOn(cb, "Items/" + crop, 24, false);
                }
            }
        }

        // ------------------------------------------------------------------ şirket
        void CompanyBody()
        {
            var s = Sim.State;
            if (tab == "goals") { GoalsBody(); return; }
            if (tab == "orders") { OrdersBody(); return; }
            if (tab == "lab") { LabBody(); return; }
            if (tab == "finance")
            {
                var lp = Sim.LevelProgress();
                var lc = Card();
                Line(lc, Loc.T("hud.level", ("level", Sim.Level)), 15, K.Text, FontStyle.Bold);
                Line(lc, lp.Next != null ? $"XP {Js.Round(s.Progress.Xp)} / {lp.Next}" : Loc.T("company.maxLevel"), 13, K.Dim);
                var fc = Card();
                Line(fc, Loc.T("hud.today"), 15, K.Text, FontStyle.Bold);
                Line(fc, $"+{Loc.Money(s.Today.Income)} · −{Loc.Money(s.Today.Expense)} · {Loc.T("hud.todayNet")}: {Loc.Signed(s.Today.Income - s.Today.Expense)}", 13);
                if (s.LastSummary != null) Line(fc, L($"Dün: {Loc.Signed(s.LastSummary.Net)} · {s.LastSummary.Deliveries} teslimat", $"Yesterday: {Loc.Signed(s.LastSummary.Net)} · {s.LastSummary.Deliveries} deliveries"), 13, K.Dim);
                var ranked = s.Lines.Where(l => l.Journal != null && l.Journal.Any(x => x.Day == s.Day - 1)).Select(l => (l.Num, sum: LineJournal.Sum(l, s.Day - 1, 1))).OrderByDescending(x => x.sum.Net).ToList();
                if (ranked.Count > 0)
                {
                    var jc = Card();
                    Line(jc, Loc.T("terminal.CompanyPanel18"), 15, K.Text, FontStyle.Bold);
                    void Row(string key, int i) => Line(jc, $"{Loc.T(key)} · {Loc.T("lines.name", ("n", ranked[i].Num))} · {Loc.Signed(ranked[i].sum.Net)}", 13, ranked[i].sum.Net >= 0 ? K.Ok : K.Warn);
                    Row("terminal.CompanyPanel20", 0); if (ranked.Count > 1) Row("terminal.CompanyPanel19", ranked.Count - 1);
                    Line(jc, Loc.T("terminal.CompanyPanel21"), 12, K.Dim);
                }

                var bank = Card();
                Line(bank, Loc.T("loan.title"), 15, K.Text, FontStyle.Bold);
                var debt = Loan.Debt(Sim);
                if (debt > 0)
                {
                    Line(bank, $"{Loc.T("loan.debt")}: {Loc.Money(debt)}", 13);
                    K.Button(bank, Loc.T("loan.payOne", ("amount", Loc.Money(s.Loan.Installment))), () => Result(Loan.Repay(Sim, false)), K.PanelHi, K.Text);
                    K.Button(bank, Loc.T("loan.payoff", ("amount", Loc.Money(debt))), () => Result(Loan.Repay(Sim, true)), K.PanelHi, K.Text);
                }
                else
                {
                    Line(bank, Loc.T("loan.offer", ("limit", Loc.Money(Loan.Limit(Sim))), ("fee", Js.Round((Relaxed ? 0 : LOAN.feeRatio) * 100)), ("d", LOAN.installmentDays)), 13, K.Dim);
                    foreach (var amt in Loan.Options(Sim))
                    {
                        var a = amt;
                        var b = K.Button(bank, Loc.T("loan.take", ("amount", Loc.Money(a)), ("total", Loc.Money(Js.Round(a * (1 + (Relaxed ? 0 : LOAN.feeRatio)))))), () => Result(Loan.Take(Sim, a)), K.PanelHi, K.Text);
                        b.interactable = Loan.CanTake(Sim, a).Ok;
                    }
                }
            }
            else SettingsCards();
        }

        void SettingsCards()
        {
            {
                var lang = Card();
                Line(lang, Loc.T("settings.language"), 15, K.Text, FontStyle.Bold);
                var row = K.Row(lang.transform);
                K.Button(row.transform, "Türkçe", () => Loc.SetLang("tr"), Loc.Lang == "tr" ? K.Action : K.PanelHi, Loc.Lang == "tr" ? K.ActionText : K.Text);
                K.Button(row.transform, "English", () => Loc.SetLang("en"), Loc.Lang == "en" ? K.Action : K.PanelHi, Loc.Lang == "en" ? K.ActionText : K.Text);

                var au = Card();
                Line(au, Loc.T("settings.audio"), 15, K.Text, FontStyle.Bold);
                var ar = K.Row(au.transform);
                K.Button(ar.transform, Loc.T("settings.sfx") + (Audio.Sfx.Muted ? " · " + L("Kapalı", "Off") : " · " + L("Açık", "On")), () => { Audio.Sfx.SetMuted(!Audio.Sfx.Muted); RebuildPanel(); }, K.PanelHi, K.Text);

                StoreCard();
                var sv = Card();
                Line(sv, Loc.T("save.title"), 15, K.Text, FontStyle.Bold);
                Line(sv, Loc.T("save.deviceOnly"), 13, K.Dim);
                SaveTransfer(sv);
                K.Button(sv, L("Şimdi kaydet", "Save now"), () => { if (gc.SaveNow()) ShowToast(L("Kaydedildi.", "Saved."), "success"); else ShowToast(Loc.T("save.err.write"), "warn"); }, K.PanelHi, K.Text);

                var ng = Card();
                Line(ng, Loc.T("menu.new"), 15, K.Text, FontStyle.Bold);
                Line(ng, L("Mevcut şehrin Kayıtlı Şehirler'e kaldırılır. Onay için iki kez dokun.", "Your current city moves to Saved Cities. Tap twice to confirm."), 13, K.Dim);
                RelaxToggle(ng);
                foreach (var (mode, tr, en) in NewGameModes)
                {
                    var m = mode; var armed = newGameArm == mode;
                    K.Button(ng, armed ? L("Emin misin? Tekrar dokun", "Sure? Tap again") : L(tr, en), () =>
                    {
                        if (newGameArm != m) { newGameArm = m; newGameArmUntil = Time.unscaledTime + 4; RebuildPanel(); return; }
                        newGameArm = null; if (StartNew(m) && menuOpen) CloseMenu();
                    }, armed ? K.Danger : K.PanelHi, armed ? K.ActionText : K.Text);
                }
            }
        }

        // ------------------------------------------------------------------ seçim kartı
        void InfoBody()
        {
            var sel = tools.Selection; if (sel == null) { ClosePanel(); return; }
            var (k, id) = sel.Value; var s = Sim.State;
            if (k == "vehicle")
            {
                var v = Sim.Vehicle(id); if (v == null) { tools.Select(null, null); return; }
                sheetTitle.text = Loc.M(Fleet.VehicleName(v));
                var card = Card();
                Line(card, Loc.T("veh.state." + v.State), 14);
                if (v.Cargo > 0) Line(card, $"{Loc.T("veh.cargo")}: {v.Cargo} {Product(v.CargoProduct)}", 13, K.Dim);
                if (v.ContractId != null && Sim.Contract(v.ContractId) is Contract c) Line(card, $"{BName(c.SourceId)} → {BName(c.DestId)}", 13, K.Dim);
                if (v.State != "idle") K.Button(card, Loc.T("veh.sendHome"), () => Result(Fleet.SendHome(Sim, id)), K.PanelHi, K.Text);
                return;
            }
            if (k == "field")
            {
                var f = Fields.Of(Sim).FirstOrDefault(x => x.Id == id); if (f == null) { tools.Select(null, null); return; }
                sheetTitle.text = Loc.T("crop." + f.Crop);
                var card = Card();
                K.Item(card, f.Crop, 40);
                var stage = Fields.Stage(f, s.Time);
                Line(card, stage >= 3 ? Loc.T("field.ready") : Loc.T("field.eta", ("s", Fields.Eta(f, s.Time))), 14);
                Line(card, Loc.T("field.harvests", ("n", f.Harvests)), 13, K.Dim);
                K.Button(card, Loc.T("field.remove"), () => { if (Fields.Remove(Sim, id)) { gc.Touched(); tools.Select(null, null); } }, K.PanelHi, K.Warn);
                return;
            }
            if (k == "parcel")
            {
                var pid = double.Parse(id, System.Globalization.CultureInfo.InvariantCulture);
                var info = City.ParcelInfoOf(Sim, pid);
                sheetTitle.text = Loc.T("land.title");
                var card = Card();
                Line(card, $"{Loc.T("land.price")}: {Loc.Money(info.Price)} · {Loc.T("land.usable")}: {info.Usable}", 14);
                Line(card, $"{Loc.T("land.roads")}: {(info.Roads == 0 ? Loc.T("land.roadsNo") : Loc.T(info.ConnectedRoads > 0 ? "land.roadsYes" : "land.roadsLoose", ("n", info.Roads)))}", 13, K.Dim);
                if (info.Owned) Line(card, Loc.T("land.owned"), 13, K.Ok);
                else
                {
                    var b = K.Button(card, $"{Loc.T("land.buy")} · {Loc.Money(info.Price)}", () => { Result(City.BuyParcel(Sim, pid)); tools.Select(null, null); });
                    b.interactable = info.Can.Ok;
                    if (!info.Can.Ok) Line(card, Loc.M(info.Can.Reason), 12, K.Warn);
                }
                return;
            }
            var bd = Sim.Building(id); if (bd == null) { tools.Select(null, null); return; }
            sheetTitle.text = Name(bd.Name);
            var main = Card();
            if (bd.Construction != null)
            {
                Line(main, L($"İnşaat: {bd.Construction.Phase} · malzeme {bd.Construction.Delivered}/{bd.Construction.Required}", $"Construction: {bd.Construction.Phase} · materials {bd.Construction.Delivered}/{bd.Construction.Required}"), 14);
            }
            else if (bd.Kind == "depot" && bd.Owned)
            {
                Line(main, Loc.T("info.yourDepot"), 13, K.Action);
                Line(main, $"{Loc.T("info.storage")}: {Js.Round(Sim.DepotUsed(bd))}/{Sim.DepotStorage(bd)} · {Loc.T("info.fleet")}: {Sim.VehiclesAt(bd).Count}/{Sim.DepotFleetSlots(bd)}", 13);
                var stock = string.Join(", ", bd.Stock.Where(kv => kv.Value > 0).Select(kv => $"{Product(kv.Key)} {Js.Round(kv.Value)}"));
                if (stock.Length > 0) Line(main, stock, 13, K.Dim);
                foreach (var kind in new[] { "capacity", "dock" })
                {
                    var kk = kind; var ui = DepotOps.UpgradeInfo(Sim, id, kind);
                    var label = Loc.T(kind == "capacity" ? "info.capUpgrade" : "info.dockUpgrade", ("a", ui.Level + 1), ("b", ui.Max + 1));
                    if (ui.Level >= ui.Max) { Line(main, label + " · " + Loc.T("info.max"), 13, K.Dim); continue; }
                    var b = K.Button(main, $"{label} · {Loc.Money(ui.Cost)}", () => Result(DepotOps.UpgradeDepot(Sim, id, kk)), K.PanelHi, K.Text);
                    b.interactable = ui.Ok;
                    if (!ui.Ok) Line(main, Loc.M(ui.Reason), 12, K.Warn);
                }
                DepotLogistics(main, bd);
                K.Button(main, Loc.T("fleet.tab.buy"), () => { var keep = tools.Selection; OpenPanel("fleet"); tab = "buy"; if (keep != null) tools.Select(keep.Value.kind, keep.Value.id); panel = "fleet"; RebuildPanel(); }, K.PanelHi, K.Text);
            }
            else if (bd.Kind == "house")
            {
                Line(main, Loc.T("info.houseDesc", ("n", Math.Floor(bd.Residents ?? 0))), 14);
                if (bd.BuiltBy == "player")
                {
                    var st = Upgrade.Status(Sim, bd);
                    if (bd.Upgrade != null) Line(main, L($"Kat ekleniyor: {bd.Upgrade.Phase} · {bd.Upgrade.Delivered}/{bd.Upgrade.Required}", $"Adding a floor: {bd.Upgrade.Phase} · {bd.Upgrade.Delivered}/{bd.Upgrade.Required}"), 13, K.Action);
                    else if (st.To != null)
                    {
                        var b = K.Button(main, L($"Kat ekle ({st.CapFrom}→{st.CapTo} kişi) · {Loc.Money(st.Cost)}", $"Add a floor ({st.CapFrom}→{st.CapTo} residents) · {Loc.Money(st.Cost)}"), () => Result(Upgrade.Start(Sim, id)), K.PanelHi, K.Text);
                        b.interactable = st.Ok;
                        if (!st.Ok) Line(main, Loc.M(st.Reason), 12, K.Warn);
                    }
                }
            }
            else
            {
                var stock = string.Join(", ", bd.Stock.Where(kv => kv.Value > 0).Select(kv => $"{Product(kv.Key)} {Js.Round(kv.Value)}"));
                if (stock.Length > 0) Line(main, stock, 13, K.Dim);
                if (!Sim.IsUnlocked(bd)) Line(main, Loc.T("info.locked", ("level", L("sonraki", "next"))), 13, K.Warn);
                var open = s.Contracts.Count(c => c.Status == "open" && c.Internal != true && (c.SourceId == id || c.DestId == id));
                if (open > 0) K.Button(main, $"{Loc.T("info.openContracts")} ({open})", () => OpenPanel("contracts"), K.PanelHi, K.Text);
            }
            if (bd.BuiltBy == "player" || (bd.Kind == "depot" && bd.Owned))
            {
                var di = City.DemolishInfoOf(Sim, bd);
                if (di.Ok) K.Button(main, Loc.T("info.demolish", ("amount", Loc.Num(di.Refund))), () => { ClosePanel(); tools.SetMode("remove"); }, K.PanelHi, K.Warn);
            }
        }

        // ================================================================== modal kartlar
        void Enqueue(Action a) => modalQueue.Enqueue(a);

        RectTransform ModalCard(string title)
        {
            K.Clear(modal); modal.gameObject.SetActive(true);
            var img = K.Box("Card", modal, K.SheetBg).Round(16);
            var r = img.rectTransform.Anchor(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-260, -150), new Vector2(260, 150));
            var host = K.Rect("Body", r).Anchor(Vector2.zero, Vector2.one, new Vector2(0, 8), new Vector2(0, -8));
            var content = K.Scroll(host, out _);
            K.Ui(content, title, 21, K.Text, TextAnchor.MiddleLeft, K.Serif).Size(minH: 34); content.GetComponent<VerticalLayoutGroup>().padding = new RectOffset(18, 18, 8, 10);
            r.gameObject.AddComponent<FitHeight>().Content = content;
            return content;
        }

        void CloseModal() { if (modal) { K.Clear(modal); modal.gameObject.SetActive(false); } modalOpen = false; }

        void OnResident(WelcomeStep st)
        {
            if (st.Kind == "visit") Enqueue(() => ShowResidentVisit(st));
            else if (st.Kind == "thanks" || st.Kind == "done")
            {
                var name = Loc.T("resident." + st.Resident + ".name");
                ShowToast(Loc.T("resident.thanks", ("name", name), ("line", Loc.T("resident." + st.Resident + ".thanks"))), "success");
            }
        }

        void ShowResidentVisit(WelcomeStep st)
        {
            var r = st.Resident; var name = Loc.T("resident." + r + ".name");
            var c = ModalCard(Loc.T("resident.requestOf", ("name", name)));
            K.Label(c, Loc.T("resident." + r + ".role"), 13, K.Dim);
            K.Label(c, Loc.T("resident." + r + ".hello"), 15);
            K.Label(c, Loc.T("resident." + r + ".want") + " — " + Loc.T("resident." + r + ".why"), 14, K.Action);
            if (st.ContractId != null && Sim.Contract(st.ContractId) is Contract ct)
                K.Label(c, Loc.T("resident.how", ("src", BName(ct.SourceId)), ("dst", BName(ct.DestId)), ("qty", ct.Quantity), ("product", Product(ct.Product))), 13, K.Dim);
            K.Label(c, Loc.T("resident.reward", ("amount", Loc.Money(st.Reward))), 13, K.Ok);
            var row = K.Row(c);
            K.Button(row.transform, Loc.T("resident.later"), () => { gc.ResumeFrom("resident"); CloseModal(); }, K.PanelHi, K.Text);
            K.Button(row.transform, Loc.T("resident.accept"), () =>
            {
                if (st.ContractId != null && Sim.Contract(st.ContractId)?.Status == "open") Result(Contracts.Accept(Sim, st.ContractId));
                gc.ResumeFrom("resident"); CloseModal(); OpenPanel("contracts"); tab = "active"; RebuildPanel();
            });
        }

        void ShowReceipt(string contractId)
        {
            var ct = Sim.Contract(contractId); if (ct == null) { CloseModal(); return; }
            var r = ReceiptOps.Of(ct);
            var c = ModalCard(Loc.T("receipt324.title"));
            K.Label(c, $"{Product(ct.Product)} · {BName(ct.SourceId)} → {BName(ct.DestId)}", 13, K.Dim);
            K.Label(c, $"{Loc.T("intro318.payment")}: {Loc.Money(r.Payment)}", 15);
            if (r.Bonus > 0) K.Label(c, $"{Loc.T("intro318.bonus")}: {Loc.Signed(r.Bonus)}", 15, K.Ok);
            K.Label(c, $"{Loc.T("receipt324.cost")}: −{Loc.Money(r.Cost)}", 15, K.Warn);
            K.Label(c, $"{Loc.T("receipt324.net")}: {Loc.Signed(r.Net)}", 17, r.Net >= 0 ? K.Ok : K.Danger, TextAnchor.MiddleLeft, FontStyle.Bold);
            K.Label(c, Loc.T("intro318.done"), 13, K.Dim);
            K.Button(c, Loc.T("tool.cancel"), CloseModal);
        }

        void ShowOffline()
        {
            var o = Sim.State.Offline; if (o == null || o.Pending <= 0) { CloseModal(); return; }
            var c = ModalCard(Loc.T("offline.dialogTitle"));
            // web 3.37.0: reklamla ikiye katlama kaldırıldı; tutar + kısa özet + tek "Topla"
            K.Label(c, Loc.Money(o.Pending), 26, K.Action, TextAnchor.MiddleLeft, FontStyle.Bold);
            var h = Math.Floor(o.PendingHours); var m = Js.Round((o.PendingHours - h) * 60);
            K.Label(c, Loc.T("offline.body", ("h", h), ("m", m), ("cap", OFFLINE.capHours)), 14);
            K.Label(c, Loc.T("offline.lines", ("n", Offline.WorkingLines(Sim).Count)), 14);
            K.Label(c, Loc.T("offline.honest"), 12, K.Dim);
            K.Button(c, Loc.T("offline.collect", ("amount", Loc.Money(o.Pending))), () => { Result(Offline.Claim(Sim)); CloseModal(); });
        }

        void ShowDay(DaySummary d)
        {
            if (Founding.Phase(Sim) != null || (Sim.State.Tutorial.Active && !Sim.State.Tutorial.Completed)) { CloseModal(); return; }
            var c = ModalCard(L($"Gün {d.Day} bitti", $"Day {d.Day} complete"));
            K.Label(c, $"+{Loc.Money(d.Income)} · −{Loc.Money(d.Expense)}", 15);
            K.Label(c, $"Net {Loc.Signed(d.Net)}", 18, d.Net >= 0 ? K.Ok : K.Danger, TextAnchor.MiddleLeft, FontStyle.Bold);
            K.Label(c, L($"{d.Deliveries} teslimat · {d.Early} erken · {d.Failed} başarısız", $"{d.Deliveries} deliveries · {d.Early} early · {d.Failed} failed"), 14, K.Dim);
            K.Button(c, Loc.T("tool.cancel"), () =>
            {
                CloseModal();
                var why = Platform.TestAds.Instance.TryInterstitial(false, Platform.TestStore.Instance.Has("no_ads"), tools.Mode != "select" || panel != "none");
                if (why != null) Debug.Log("Geçiş reklamı atlandı: " + why);
            });
            var news = NarratorNews.Pending(Sim);
            if (news != null)
            {
                K.Label(c, Loc.T("news.kicker"), 12, K.Action);
                K.Label(c, Loc.T(news.Text), 14);
                NarratorNews.MarkSeen(Sim, news.Id); gc.Touched();
            }
        }
    
        // ================================================================== test mağazası / test reklamı
        void StoreCard()
        {
            var st = Platform.TestStore.Instance;
            var card = Card();
            Line(card, L("Mağaza — TEST (gerçek ödeme yok)", "Store — TEST (no real payment)"), 15, K.Text, FontStyle.Bold);
            Line(card, L("Fiyatlar mağazadan okunur; burada uydurulmaz. Haklar kayıt dosyasından değil, mağaza defterinden gelir.", "Prices come from the store and are never invented here. Entitlements come from the store ledger, not the save file."), 12, K.Dim);
            foreach (var p in Platform.ProductCatalog.Sellable)
            {
                var id = p.Id; var owned = p.Grants.All(st.Has);
                var label = (Loc.Has("product." + id + ".title") ? Loc.T("product." + id + ".title") : id) + " · " + (owned ? L("sahip", "owned") : st.PriceString(id) ?? L("fiyat yok", "no price"));
                var b = K.Button(card, label, () =>
                {
                    var r = st.Purchase(id);
                    ShowToast(r switch
                    {
                        "success" => L("Test satın alma tamam.", "Test purchase complete."),
                        "cancelled" => L("İptal edildi.", "Cancelled."),
                        "pending" => L("Ödeme onay bekliyor; hak henüz verilmedi.", "Payment pending; not granted yet."),
                        "already_owned" => L("Zaten sahipsin.", "Already owned."),
                        _ => L("Bağlantı hatası; tekrar dene.", "Network error; try again."),
                    }, r == "success" ? "success" : "warn");
                    RebuildPanel();
                }, K.PanelHi, K.Text, 13);
                b.interactable = !owned;
            }
            var row = K.Row(card.transform);
            K.Button(row.transform, L("Geri yükle", "Restore"), () => { ShowToast(st.Restore() ? L("Satın alımlar geri yüklendi.", "Purchases restored.") : L("Bağlantı yok.", "Offline."), "info"); RebuildPanel(); }, K.PanelHi, K.Text, 13);
            if (Debug.isDebugBuild || Application.isEditor)
            {
                // Geliştirici senaryoları (yalnız editör/geliştirme derlemesi) — test kısayolu
                var scen = new[] { "success", "cancel", "pending", "network_error", "already_owned" };
                K.Button(row.transform, "dev: " + st.Scenario, () => { st.Scenario = scen[(Array.IndexOf(scen, st.Scenario) + 1) % scen.Length]; RebuildPanel(); }, K.PanelHi, K.Dim, 12);
                if (st.HasPending) K.Button(row.transform, "dev: pending→ok", () => { st.CompletePending(); RebuildPanel(); }, K.PanelHi, K.Dim, 12);
                K.Button(row.transform, "dev: reset", () => { st.ResetAll(); RebuildPanel(); }, K.PanelHi, K.Dim, 12);
                var ads = Platform.TestAds.Instance; var asc = new[] { "normal", "no_fill", "fail_show", "duplicate_callback" };
                K.Button(card, "dev ad: " + ads.Scenario, () => { ads.Scenario = asc[(Array.IndexOf(asc, ads.Scenario) + 1) % asc.Length]; RebuildPanel(); }, K.PanelHi, K.Dim, 12);
            }
        }

        /// <summary>Tam ekran sahte reklam: açıkça "TEST REKLAMI (simülasyon)". Ödüllüde sayaç bitince "ödülü al", erken kapatma ödülsüz.</summary>
        bool PresentTestAd(string kind, int seconds, Action<bool> done)
        {
            var ov = K.Box("TestAd", canvas.transform, new Color(0.02f, 0.05f, 0.08f, 0.97f));
            ov.rectTransform.Anchor(Vector2.zero, Vector2.one);
            var col = K.Rect("Col", ov.transform).Anchor(new Vector2(0.1f, 0.3f), new Vector2(0.9f, 0.7f));
            K.VList(col, 12, 0);
            K.Label(col, L("TEST REKLAMI (simülasyon)", "TEST AD (simulation)"), 20, Mats.Hex(0xF2B544), TextAnchor.MiddleCenter, FontStyle.Bold);
            K.Label(col, L("Gerçek reklam değildir, gelir üretmez.", "Not a real ad; generates no revenue."), 14, K.ChromeDim, TextAnchor.MiddleCenter);
            var count = K.Label(col, "", 28, K.ChromeText, TextAnchor.MiddleCenter, FontStyle.Bold);
            Button claim = null;
            var finished = false;
            void End(bool ok) { if (finished) return; finished = true; Destroy(ov.gameObject); gc.ResumeFrom("ad"); done(ok); }
            gc.PauseReasons.Add("ad");
            claim = K.Button(col, kind == "rewarded" ? L("Ödülü al", "Claim reward") : L("Kapat", "Close"), () => End(true));
            claim.interactable = false;
            K.Button(col, L("Erken kapat", "Close early"), () => End(false), K.PanelHi, K.Text);
            StartCoroutine(Countdown(seconds, count, claim, () => finished));
            return true;
        }

        System.Collections.IEnumerator Countdown(int seconds, Text count, Button claim, Func<bool> finished)
        {
            for (var t = seconds; t > 0 && !finished(); t--) { if (count) count.text = t.ToString(); yield return new WaitForSecondsRealtime(1); }
            if (!finished() && claim) { count.text = "OK"; claim.interactable = true; }
        }
}
}
