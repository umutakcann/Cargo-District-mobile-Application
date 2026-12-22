using System;
using System.Collections.Generic;
using System.Linq;

namespace CargoDistrict.Game.Platform
{
    /// <summary>src/services/ads/AdPolicy.ts — saf sıklık politikası (zaman ve durum dışarıdan).</summary>
    [Serializable]
    public class AdPolicyState
    {
        public double activeSeconds; public double lastInterstitialActive = -1; public List<double> interstitialWallTimes = new List<double>();
        public double lastRewardedActive = -1; public string rewardedDay = ""; public int rewardedToday;
    }

    public static class AdPolicy
    {
        public const double MIN_ACTIVE_BEFORE_FIRST = 10 * 60, MIN_ACTIVE_GAP = 8 * 60, COOLDOWN_AFTER_REWARDED = 5 * 60;
        public const int MAX_PER_ROLLING_HOUR = 3, REWARDED_MAX_PER_DAY = 12;

        public static string DecideInterstitial(AdPolicyState st, bool tutorialActive, bool hasNoAds, bool canRequestAds, bool adReady, bool playerBusy, double nowMs)
        {
            if (hasNoAds) return "no_ads_entitlement";
            if (tutorialActive) return "tutorial";
            if (playerBusy) return "player_busy";
            if (!canRequestAds) return "consent";
            if (st.activeSeconds < MIN_ACTIVE_BEFORE_FIRST) return "early_session";
            if (st.lastInterstitialActive >= 0 && st.activeSeconds - st.lastInterstitialActive < MIN_ACTIVE_GAP) return "gap";
            if (st.lastRewardedActive >= 0 && st.activeSeconds - st.lastRewardedActive < COOLDOWN_AFTER_REWARDED) return "after_rewarded";
            if (st.interstitialWallTimes.Count(t => t > nowMs - 3600_000) >= MAX_PER_ROLLING_HOUR) return "hourly_cap";
            if (!adReady) return "not_ready";
            return null; // göster
        }

        public static void RecordInterstitial(AdPolicyState st, double nowMs)
        {
            st.lastInterstitialActive = st.activeSeconds;
            st.interstitialWallTimes = st.interstitialWallTimes.Where(t => t > nowMs - 3600_000).ToList();
            st.interstitialWallTimes.Add(nowMs);
        }

        public static string DayKey(DateTime d) => $"{d.Year:0000}-{d.Month:00}-{d.Day:00}";
        public static bool CanOfferRewarded(AdPolicyState st, DateTime now) => st.rewardedDay != DayKey(now) || st.rewardedToday < REWARDED_MAX_PER_DAY;
        public static void RecordRewarded(AdPolicyState st, DateTime now)
        {
            var today = DayKey(now);
            st.lastRewardedActive = st.activeSeconds;
            st.rewardedToday = st.rewardedDay == today ? st.rewardedToday + 1 : 1;
            st.rewardedDay = today;
        }
        public static void AddActive(AdPolicyState st, double seconds) => st.activeSeconds += Math.Max(0, Math.Min(seconds, 1));
    }
}
