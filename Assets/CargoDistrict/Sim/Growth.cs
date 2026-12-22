using System.Collections.Generic;

namespace CargoDistrict.Sim
{
    /// <summary>src/sim/growth.ts — teslimatla büyüyen işletmeler.</summary>
    public static class Growth
    {
        public static void Ensure(List<Building> buildings)
        {
            foreach (var b in buildings)
            {
                if (b.Growth != null) continue;
                var id = b.Kind == "market" && b.Name.K == "place.market2" ? "market"
                    : b.Kind == "processor" ? "workshop"
                    : b.Kind == "depot" && b.Owned && b.Name.K == "place.depotMain" ? "hub"
                    : null;
                if (id != null) b.Growth = new GrowthState { Id = id, Delivered = 0, Stage = 0 };
            }
        }

        public static GrowthDef Def(Building b) => b?.Growth != null ? Balance.GROWTH[b.Growth.Id] : null;
        public static GrowthDef Grown(Building b) { var d = Def(b); return d != null && b.Growth.Stage >= 1 ? d : null; }
        public static double MaxStockOf(Building b) => Js.Round(Balance.BUSINESS_DEFS[b.Kind].MaxStock * (Grown(b)?.StockMul ?? 1));
        public static double RateMulOf(Building b) => Grown(b)?.RateMul ?? 1;

        public class Info { public string Id; public double Delivered, Target, Stage; public bool Done; public double Frac; }
        public static Info Progress(Building b)
        {
            var d = Def(b);
            if (d == null || b.Growth == null) return null;
            var done = b.Growth.Stage >= 1;
            return new Info { Id = d.Id, Delivered = b.Growth.Delivered, Target = d.Target, Stage = b.Growth.Stage, Done = done, Frac = done ? 1 : Js.Min(1, b.Growth.Delivered / d.Target) };
        }

        public static void RecordUnload(Sim sim, Building dst, Building home, string product, double amount)
        {
            if (!(amount > 0)) return;
            var touched = new List<Building>();
            var dd = Def(dst);
            if (dd != null && (dd.Product == "any" || dd.Product == product)) touched.Add(dst);
            var hd = Def(home);
            if (home != null && hd != null && hd.Product == "any" && !touched.Contains(home)) touched.Add(home);
            foreach (var b in touched)
            {
                var g = b.Growth;
                if (g.Stage >= 1) { g.Delivered += amount; continue; }
                g.Delivered += amount;
                if (g.Delivered >= Balance.GROWTH[g.Id].Target)
                {
                    g.Stage = 1;
                    var before = b.Name;
                    b.Name = Msg.Of($"growth.{g.Id}.stage1");
                    sim.Emit(new GameEvent("business_grew", ("id", b.Id), ("growth", g.Id)));
                    sim.Notify("success", Msg.Of("n.grew", ("name", before), ("to", b.Name)), $"grew-{b.Id}", 0);
                }
            }
        }
    }
}
