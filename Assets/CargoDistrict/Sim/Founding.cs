using System;
using System.Linq;

namespace CargoDistrict.Sim
{
    /// <summary>src/sim/founding.ts — 3.19/3.24 kuruluş başlangıcı (yerleşim 6).</summary>
    public static class Founding
    {
        public static bool FirstDepotPending(Sim sim) => sim.State.Layout == 6 && !sim.State.Chapter.Flags.Contains("foundingDepotPlaced");
        public static string Phase(Sim sim)
        {
            if (sim.State.Layout != 6) return null;
            if (FirstDepotPending(sim)) return "depot";
            return sim.State.Chapter.Flags.Contains("foundingConnected") ? null : "roads";
        }
        public static bool Meadow(Sim sim) => sim.State.Chapter.Flags.Contains("meadow342");
        public static bool Connected(Sim sim)
        {
            if (Meadow(sim))
            {
                var depot = sim.OwnedDepots().FirstOrDefault();
                return depot != null && sim.Connected(depot.Access) && new[] { "farm", "processor", "market" }.All(kind =>
                {
                    var b = sim.State.Buildings.FirstOrDefault(q => q.Kind == kind);
                    return b != null && sim.Connected(b.Access);
                });
            }
            var farm = sim.State.Buildings.FirstOrDefault(b => b.Kind == "farm");
            return !FirstDepotPending(sim) && farm != null && sim.Connected(farm.Access);
        }
        /// <summary>Kıyının kenarındaki mevcut bölge yolu (boş kıyıda: henüz bağlanmamış ilk kapı). Oyuncu için yol yapılmaz.</summary>
        public static Point RoadExit(Sim sim)
        {
            var p = sim.Map.Parcels.First(q => q.Starter);
            if (Meadow(sim))
            {
                // web: x = 11, 4, 7 (çiftlik, market, işleme). Kapı konumu binadan okunur; sahnede bina taşınırsa kapı da taşınır.
                var gates = new[] { "farm", "market", "processor" }.Select(k => sim.State.Buildings.First(b => b.Kind == k && b.BuiltBy != "player" && b.District != "east").Access).ToList();
                return gates.FirstOrDefault(g => !sim.Connected(g)) ?? gates[0];
            }
            var n = sim.Map.Size;
            for (var y = p.Y0; y <= p.Y1; y++) foreach (var x in new[] { p.X0 - 1, p.X1 + 1 })
                    if (x >= 0 && x < n && sim.Map.Tiles[(int)(y * n + x)] == "road") return new Point(x, y);
            for (var x = p.X0; x <= p.X1; x++) foreach (var y in new[] { p.Y0 - 1, p.Y1 + 1 })
                    if (y >= 0 && y < n && sim.Map.Tiles[(int)(y * n + x)] == "road") return new Point(x, y);
            return null;
        }

        public class Suggestion { public double X, Y, W, H; public int Rot; }

        public static Suggestion SuggestDepot(Sim sim, Func<Sim, string, double, double, int, PlacementInfo> checkPlacement, Func<double, double, bool> blocked)
        {
            var exit = RoadExit(sim);
            var p = sim.Map.Parcels.FirstOrDefault(q => q.Starter);
            if (exit == null || p == null) return null;
            Suggestion best = null; double bestScore = 0;
            for (var y = p.Y0; y <= p.Y1; y++) for (var x = p.X0; x <= p.X1; x++) for (var rot = 0; rot < 4; rot++)
                    {
                        var c = checkPlacement(sim, "depot", x, y, rot);
                        if (!c.Ok) continue;
                        var a = c.Access;
                        var straight = a.Y == exit.Y ? 'h' : a.X == exit.X ? 'v' : '\0';
                        if (straight == '\0') continue;
                        var len = straight == 'h' ? Math.Abs(exit.X - a.X) : Math.Abs(exit.Y - a.Y);
                        if (len < 3) continue;
                        var clear = true;
                        for (var k = 0; k < len && clear; k++)
                        {
                            var tx = straight == 'h' ? a.X + Js.Sign(exit.X - a.X) * k : a.X;
                            var ty = straight == 'v' ? a.Y + Js.Sign(exit.Y - a.Y) * k : a.Y;
                            if (tx >= c.X && tx < c.X + c.W && ty >= c.Y && ty < c.Y + c.H) clear = false;
                            else if (blocked(tx, ty)) clear = false;
                        }
                        if (!clear) continue;
                        var score = Math.Abs(len - 7);
                        if (best == null || score < bestScore) { best = new Suggestion { X = c.X, Y = c.Y, Rot = rot, W = c.W, H = c.H }; bestScore = score; }
                    }
            return best;
        }

        /// <summary>Kuruluş sırasında ticaret ortakları baştan görünür; bölge ağının geri kalanı gizli kalır.</summary>
        public static bool VisibleDuringFounding(Sim sim, Building b)
        {
            if (b.BuiltBy == "player") return true;
            if (!Meadow(sim)) return false;
            return (b.Kind == "farm" || b.Kind == "processor" || b.Kind == "market") && sim.OwnsTile(b.Access.X, b.Access.Y) && b.District != "east";
        }
    }
}
