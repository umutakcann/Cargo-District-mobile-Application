using System;
using System.Linq;

namespace CargoDistrict.Sim
{
    public class FreeTier { public double Target, Money, Xp; }
    public class FreeTrackDef { public string Id, Unit; public FreeTier[] Tiers; public double? Min; }

    /// <summary>src/sim/freeplay.ts — v1.9 serbest oyun hedefleri (kademe ödülü tek sefer).</summary>
    public static class FreePlay
    {
        static FreeTier Ti(double t, double m, double x) => new FreeTier { Target = t, Money = m, Xp = x };
        public static readonly FreeTrackDef[] FREEPLAY =
        {
            new FreeTrackDef { Id = "population", Unit = "n", Tiers = new[] { Ti(80, 1500, 80), Ti(200, 3000, 150), Ti(400, 6000, 250) } },
            new FreeTrackDef { Id = "coverage", Unit = "%", Min = 6, Tiers = new[] { Ti(60, 2000, 100), Ti(80, 4000, 180) } },
            new FreeTrackDef { Id = "deliveries", Unit = "n", Tiers = new[] { Ti(50, 1500, 80), Ti(150, 3000, 150), Ti(400, 6000, 250) } },
            new FreeTrackDef { Id = "specialization", Unit = "n", Tiers = new[] { Ti(1, 2000, 100), Ti(2, 4000, 200) } },
            new FreeTrackDef { Id = "efficiency", Unit = "%", Min = 30, Tiers = new[] { Ti(85, 2500, 120), Ti(93, 5000, 220) } },
        };
        public static readonly string[] COVERAGE_SERVICES = { "market", "park", "school", "clinic", "fire", "police" };

        public static bool Open(Sim sim) => sim.State.Chapter2?.Completed == true;
        static System.Collections.Generic.List<Building> PlayerHouses(Sim sim) => sim.State.Buildings.Where(b => b.Kind == "house" && b.BuiltBy == "player").ToList();

        public static (double cur, bool eligible, double bse) TrackValue(Sim sim, string id)
        {
            var s = sim.State;
            switch (id)
            {
                case "population": { var n = PlayerHouses(sim).Aggregate(0.0, (a, h) => a + Math.Floor(h.Residents ?? 0)); return (n, true, n); }
                case "coverage":
                    {
                        var hs = PlayerHouses(sim);
                        if (hs.Count == 0) return (0, false, 0);
                        double ok = 0;
                        foreach (var h in hs) foreach (var k in COVERAGE_SERVICES) if (Services.HasService(h, k)) ok++;
                        return (Math.Floor((100 * ok) / (hs.Count * COVERAGE_SERVICES.Length)), hs.Count >= 6, hs.Count);
                    }
                case "deliveries": return (s.Progress.TotalDeliveries, true, s.Progress.TotalDeliveries);
                case "specialization":
                    {
                        double n = Identity.DISTRICTS.Count(d => Identity.Houses(sim, d).Count > 0 && !string.IsNullOrEmpty(s.Districts?.Get(d)?.Identity));
                        return (n, true, n);
                    }
                case "efficiency":
                    {
                        var done = s.Progress.TotalDeliveries; var failed = s.Progress.FailedContracts; var total = done + failed;
                        return (total != 0 ? Math.Floor((100 * done) / total) : 0, total >= 30, total);
                    }
            }
            return (0, false, 0);
        }

        public static string TierKey(string id, int i) => $"{id}:{i}";
        public static int ClaimedTiers(Sim sim, string id)
        {
            var c = sim.State.FreePlay?.Claimed ?? new System.Collections.Generic.List<string>();
            var def = FREEPLAY.First(t => t.Id == id);
            return def.Tiers.Where((_, i) => c.Contains(TierKey(id, i))).Count();
        }
        public static (int index, FreeTier tier)? NextTier(Sim sim, string id)
        {
            var def = FREEPLAY.First(t => t.Id == id);
            var c = sim.State.FreePlay?.Claimed ?? new System.Collections.Generic.List<string>();
            for (var i = 0; i < def.Tiers.Length; i++) if (!c.Contains(TierKey(id, i))) return (i, def.Tiers[i]);
            return null;
        }

        public static void Tick(Sim sim)
        {
            if (!Open(sim)) return;
            sim.State.FreePlay ??= new FreePlayState();
            foreach (var def in FREEPLAY)
            {
                var nx = NextTier(sim, def.Id);
                if (nx == null) continue;
                var v = TrackValue(sim, def.Id);
                if (!v.eligible || v.cur < nx.Value.tier.Target) continue;
                var key = TierKey(def.Id, nx.Value.index);
                if (sim.State.FreePlay.Claimed.Contains(key)) continue;
                sim.State.FreePlay.Claimed.Add(key);
                sim.Income(nx.Value.tier.Money, "chapter");
                sim.AddXp(nx.Value.tier.Xp);
                sim.Emit(new GameEvent("freeplay_tier", ("id", key)));
                sim.Notify("success", Msg.Of("n.freeTier", ("goal", Msg.Of($"free.{def.Id}.title")), ("tier", (double)(nx.Value.index + 1)), ("amount", nx.Value.tier.Money)), $"free-{key}", 0);
            }
        }
    }
}
