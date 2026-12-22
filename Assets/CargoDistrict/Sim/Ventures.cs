using System;
using System.Collections.Generic;
using System.Linq;

namespace CargoDistrict.Sim
{
    public class AirRoute { public string DepotId, Product; public double Reserve, CashBuffer; }
    public class VentureActive { public string Path, Pace; public double Deliveries, Early, Flights; }
    public class VentureState
    {
        public List<AirRoute> Routes = new List<AirRoute>();
        public JsMap<double> Ranks = new JsMap<double>(); public JsMap<double> Research = new JsMap<double>();
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Include)] public VentureActive Active;
    }
    public class Objective { public string Id; public double Cur, Target; }

    /// <summary>src/sim/ventures.ts — girişimler (projeler) ve araştırma.</summary>
    public static class Ventures
    {
        public static readonly string[] PATHS = { "freight", "neighborhood", "aviation" };
        public static readonly string[] TECHS = { "routing", "handling", "retail" };

        public static VentureState Empty()
        {
            var v = new VentureState();
            v.Ranks["freight"] = 0; v.Ranks["neighborhood"] = 0; v.Ranks["aviation"] = 0;
            v.Research["routing"] = 0; v.Research["handling"] = 0; v.Research["retail"] = 0;
            return v;
        }

        static bool IsInt(double x) => !double.IsNaN(x) && !double.IsInfinity(x) && Math.Floor(x) == x;
        public static bool Valid(VentureState v)
        {
            if (v == null || v.Ranks == null || v.Research == null) return false;
            if (!PATHS.All(k => v.Ranks.Has(k) && IsInt(v.Ranks[k]) && v.Ranks[k] >= 0 && v.Ranks[k] <= 8)) return false;
            if (!TECHS.All(k => v.Research.Has(k) && IsInt(v.Research[k]) && v.Research[k] >= 0 && v.Research[k] <= 3)) return false;
            if (Points(v) < 0) return false;
            if (v.Routes == null || v.Routes.Count > 100 || v.Routes.Select(r => r?.DepotId).Distinct().Count() != v.Routes.Count
                || !v.Routes.All(r => r != null && r.DepotId != null && Balance.PRODUCTS.ContainsKey(r.Product ?? "") && new double[] { 0, 20, 40, 80 }.Contains(r.Reserve) && new double[] { 500, 1000, 2000 }.Contains(r.CashBuffer))) return false;
            var a = v.Active;
            return a == null || PATHS.Contains(a.Path) && v.Ranks[a.Path] < 8 && (a.Pace == "relaxed" || a.Pace == "standard")
                && new[] { a.Deliveries, a.Early, a.Flights }.All(n => IsInt(n) && n >= 0);
        }
        public static double Completed(VentureState v) => PATHS.Sum(k => v.Ranks[k]);
        public static double Points(VentureState v) => Completed(v) * 2 - TECHS.Sum(k => v.Research[k] * (v.Research[k] + 1));
        public static double ResearchFactor(GameState s, string k) => (s.Ventures?.Research.Get(k, 0) ?? 0) * (k == "handling" ? .1 : .05);
        public static double RoadTravelCost(GameState s, double b) => b * (1 - ResearchFactor(s, "routing"));
        public static double HandlingDuration(GameState s, double b) => b * (1 - ResearchFactor(s, "handling"));
        public static double RetailRevenue(GameState s, double b) => b * (1 + ResearchFactor(s, "retail"));

        public static string Lock(Sim sim, string path)
        {
            if (sim.State.Ventures.Ranks[path] >= 8) return "lab.finished";
            if (path == "aviation" && !sim.OwnedDepots().Any(b => b.AirLink == true)) return "lab.needAir";
            return null;
        }
        public static bool Start(Sim sim, string path, string pace)
        {
            if (!PATHS.Contains(path) || (pace != "relaxed" && pace != "standard") || sim.State.Ventures.Active != null || Lock(sim, path) != null) return false;
            var s = sim.State;
            s.Ventures.Active = new VentureActive { Path = path, Pace = pace, Deliveries = s.Progress.TotalDeliveries, Early = s.Progress.EarlyDeliveries, Flights = s.Logistics?.Completed ?? 0 };
            return true;
        }
        static double At(double[] a, double rank, double fallback) => rank >= 0 && rank < a.Length && Math.Floor(rank) == rank ? a[(int)rank] : fallback;
        public static List<Objective> Objectives(Sim sim, string path, string pace)
        {
            var s = sim.State; var rank = s.Ventures.Ranks[path]; var a = s.Ventures.Active?.Path == path ? s.Ventures.Active : null;
            var scale = pace == "relaxed" ? .65 : 1;
            double target(double n) => Js.Max(1, Math.Ceiling(n * scale));
            var deliveries = Js.Max(0, s.Progress.TotalDeliveries - (a?.Deliveries ?? s.Progress.TotalDeliveries));
            if (path == "freight") return new List<Objective>
            {
                new Objective { Id = "deliveries", Cur = deliveries, Target = target(At(new double[] { 4, 8, 14, 22, 32, 44, 60, 80 }, rank, 80)) },
                new Objective { Id = "early", Cur = Js.Max(0, s.Progress.EarlyDeliveries - (a?.Early ?? s.Progress.EarlyDeliveries)), Target = target(rank + 1) },
            };
            var done = s.Logistics?.Completed ?? 0;
            if (path == "aviation") return new List<Objective>
            {
                new Objective { Id = "flights", Cur = Js.Max(0, done - (a?.Flights ?? done)), Target = target(At(new double[] { 1, 2, 3, 5, 7, 10, 14, 20 }, rank, 20)) },
                new Objective { Id = "deliveries", Cur = deliveries, Target = target(3 + rank * 3) },
            };
            var homes = s.Buildings.Where(b => b.Kind == "house" && b.BuiltBy == "player").ToList();
            return new List<Objective>
            {
                new Objective { Id = "population", Cur = homes.Sum(h => Math.Floor(h.Residents ?? 0)), Target = target(At(new double[] { 8, 20, 40, 65, 95, 135, 190, 260 }, rank, 260)) },
                new Objective { Id = "parks", Cur = homes.Count(h => Services.HasService(h, "park")), Target = target(At(new double[] { 1, 2, 3, 4, 5, 6, 8, 10 }, rank, 10)) },
                new Objective { Id = "deliveries", Cur = deliveries, Target = target(2 + rank * 2) },
            };
        }
        public static double Reward(double rank, string pace) => Js.Round((450 + rank * 200) * (pace == "relaxed" ? .75 : 1));
        public static bool Claim(Sim sim)
        {
            var v = sim.State.Ventures; var a = v.Active;
            if (a == null || Objectives(sim, a.Path, a.Pace).Any(o => o.Cur < o.Target)) return false;
            var reward = Reward(v.Ranks[a.Path], a.Pace);
            v.Ranks[a.Path] = v.Ranks[a.Path] + 1; v.Active = null;
            sim.Income(reward, "chapter"); sim.AddXp(40);
            return true;
        }
        public static (double points, double cash) ResearchCost(VentureState v, string k) { var n = v.Research[k] + 1; return (n * 2, n * 600); }
        public static string ResearchReason(Sim sim, string k)
        {
            var v = sim.State.Ventures; var c = ResearchCost(v, k);
            if (v.Research[k] >= 3) return "lab.max";
            if (Points(v) < c.points) return "lab.pointsNeeded";
            if (!sim.CanAfford(c.cash)) return "ops.noCash";
            return null;
        }
        public static bool BuyResearch(Sim sim, string k)
        {
            if (!TECHS.Contains(k) || ResearchReason(sim, k) != null) return false;
            sim.Expense(ResearchCost(sim.State.Ventures, k).cash, "depot_upgrade");
            sim.State.Ventures.Research[k] = sim.State.Ventures.Research[k] + 1;
            return true;
        }
        public static string CityAdvice(Sim sim)
        {
            var s = sim.State;
            if (s.Buildings.Any(b => b.Owned && !sim.Connected(b.Access))) return "roads";
            if (s.Buildings.Any(b => b.Kind == "market" && b.BuiltBy == "player" && b.Stock.Get("processed_food", 0) < 1)) return "stock";
            if (s.Contracts.Any(c => c.Status == "accepted" && c.VehicleId == null)) return "fleet";
            if (!s.Buildings.Any(b => b.Kind == "house" && b.BuiltBy == "player")) return "homes";
            if (sim.Level >= 2 && !sim.OwnedDepots().Any(b => b.AirLink == true)) return "air";
            return "projects";
        }
    }
}
