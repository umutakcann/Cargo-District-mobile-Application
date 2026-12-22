using System;
using System.Collections.Generic;
using System.Globalization;

namespace CargoDistrict.Game
{
    /// <summary>
    /// Web 3.37.0 CANLI-1 haftalık tema (src/game/weekTheme.ts). Takvim haftasına (pazartesi–pazar) bağlı, herkes için aynı.
    /// Temanın ürünü olan yeni sözleşme tekliflerinin ödemesi ×Mul. Kayda yazılmaz: oyun katmanı Sim.WeekBoost'a verir.
    /// Süresi dolan ödül yok: tema yalnızca teklif fiyatını değiştirir.
    /// </summary>
    public sealed class WeekTheme
    {
        public readonly string Id, Product; public readonly double Mul;
        WeekTheme(string id, string product, double mul) { Id = id; Product = product; Mul = mul; }

        public static readonly WeekTheme[] All =
        {
            new WeekTheme("harvest", "raw_food", 1.2),
            new WeekTheme("kitchen", "processed_food", 1.2),
            new WeekTheme("market", "goods", 1.2),
        };

        /// <summary>YYYY-MM-DD → UTC gün numarası (1970-01-01 = 0).</summary>
        public static long DayNum(string key)
        {
            var d = DateTime.ParseExact(key, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
            return (long)Math.Floor((d - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalDays);
        }
        /// <summary>Haftanın kimliği: o haftanın pazartesisi (UTC gün numarası). 1970-01-01 perşembeydi → +3.</summary>
        public static long WeekOf(string key) { var n = DayNum(key); return n - Mod(n + 3, 7); }
        static long Mod(long a, long m) => ((a % m) + m) % m;

        public static WeekTheme For(string key) => All[(int)Mod((long)Math.Floor(WeekOf(key) / 7.0), All.Length)];
        /// <summary>Tema bitimine kalan gün (bugün dahil; pazartesi 7, pazar 1).</summary>
        public static int DaysLeft(string key) => (int)(7 - (DayNum(key) - WeekOf(key)));
        public static string TodayKey(DateTime local) => local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Web 3.37.0 gün serisi + haftalık mola günü (dailyRoute.ts dailyStreakInfo). Günlük meydan okuma ekranı Unity'de
    /// henüz yok; kural burada hazır ve .NET'te test edilir. played: o gün en az bir deneme var mı.
    /// </summary>
    public static class DailyStreak
    {
        public sealed class Info { public int Streak; public bool RestUsedThisWeek; public List<string> RestDays = new List<string>(); }

        public static string PrevKey(string key) =>
            DateTime.ParseExact(key, "yyyy-MM-dd", CultureInfo.InvariantCulture).AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        public static Info Compute(Func<string, bool> played, string today)
        {
            var k = played(today) ? today : PrevKey(today);
            var info = new Info();
            var restWeeks = new HashSet<long>();
            for (var guard = 0; guard < 400; guard++)
            {
                if (played(k)) { info.Streak++; k = PrevKey(k); continue; }
                var before = PrevKey(k);
                if (!restWeeks.Contains(WeekTheme.WeekOf(k)) && played(before)) { restWeeks.Add(WeekTheme.WeekOf(k)); info.RestDays.Add(k); k = before; continue; }
                break;
            }
            info.RestUsedThisWeek = restWeeks.Contains(WeekTheme.WeekOf(today));
            return info;
        }
    }
}
