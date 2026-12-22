using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CargoDistrict.Game.Platform
{
    /// <summary>
    /// TEST REKLAM SERVİSİ (src/services/ads/MockAdService.ts karşılığı). Gerçek reklam ağına bağlanmaz, gelir üretmez,
    /// ekranda "TEST REKLAMI (simülasyon)" yazar. Reklam kimliği/hesabı YOKTUR. Senaryolar: normal, no_fill, fail_show, duplicate_callback.
    /// Kurallar: ilk yol, ilk sevkiyat (rehber) ve kayıt kurtarma sırasında reklam önerilmez; ödül yalnız tamamlanınca,
    /// tek seferlik rewardId ile verilir (simülasyon aynı kimliği ikinci kez kabul etmez).
    /// </summary>
    public class TestAds
    {
        public static readonly TestAds Instance = new TestAds();
        public string Scenario = "normal";
        /// <summary>Rıza: test sürümünde varsayılan açık; gerçek SDK'da rıza akışı (UMP) sonucuna bağlanmalı.</summary>
        public bool CanRequestAds = true;
        public Func<bool> Blocked = () => false; // oyun katmanı: kuruluş/rehber/kayıt kurtarma
        public Func<string, int, Action<bool>, bool> Presenter; // (tür, saniye, tamamlandı mı) → gösterildi mi
        public readonly AdPolicyState Policy;
        int seq;
        const string KEY = "cd.adPolicy";

        TestAds()
        {
            try { Policy = JsonUtility.FromJson<AdPolicyState>(PlayerPrefs.GetString(KEY, "")); } catch { }
            Policy ??= new AdPolicyState();
        }
        void Persist() { PlayerPrefs.SetString(KEY, JsonUtility.ToJson(Policy)); PlayerPrefs.Save(); }

        public bool RewardedReady => CanRequestAds && Scenario != "no_fill" && Presenter != null;

        public bool CanOfferReward(string placement) => RewardedReady && !Blocked() && AdPolicy.CanOfferRewarded(Policy, DateTime.Now);

        string NewRewardId(string placement) => $"{placement}:{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds():x}:{++seq}:{UnityEngine.Random.Range(0, int.MaxValue):x}";

        /// <summary>done(rewardId) — rewardId null ise ödül yok (kapatıldı/başarısız/hazır değil). Geri çağrı en çok bir kez.</summary>
        public void ShowRewarded(string placement, Action<string> done)
        {
            var finished = false;
            void Finish(string rid) { if (finished) return; finished = true; done(rid); }
            if (!CanOfferReward(placement)) { Finish(null); return; }
            if (Scenario == "fail_show") { Finish(null); return; }
            var rid0 = NewRewardId(placement);
            Presenter("rewarded", 5, completed =>
            {
                if (completed) { AdPolicy.RecordRewarded(Policy, DateTime.Now); Persist(); }
                Finish(completed ? rid0 : null);
                if (Scenario == "duplicate_callback") Finish(completed ? rid0 : null); // ikinci geri çağrı etkisiz
            });
        }

        /// <summary>Doğal ara (gün özeti kapandı vb.). Karar politikadan; atlanırsa biriktirilmez.</summary>
        public string TryInterstitial(bool tutorialActive, bool hasNoAds, bool playerBusy)
        {
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var why = AdPolicy.DecideInterstitial(Policy, tutorialActive || Blocked(), hasNoAds, CanRequestAds, RewardedReady && Scenario != "fail_show", playerBusy, now);
            if (why != null) return why;
            AdPolicy.RecordInterstitial(Policy, now); Persist();
            Presenter("interstitial", 3, _ => { });
            return null;
        }

        public void Tick(float dt, bool active) { if (active) AdPolicy.AddActive(Policy, dt); }
    }
}
