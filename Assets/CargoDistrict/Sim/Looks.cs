using System;
using System.Collections.Generic;
using System.Linq;
using static CargoDistrict.Sim.Cosmetics;

namespace CargoDistrict.Sim
{
    /// <summary>
    /// src/sim/looks.ts — görünüm seçimleri. SAHİPLİK DEĞİLDİR: haklar yalnız doğrulanmış hak servisindedir;
    /// kayıt düzenlenip ücretli tema seçilse bile hak yoksa çizim ücretsiz görünüme döner.
    /// </summary>
    public static class Looks
    {
        public static CityLooks Empty() => new CityLooks();

        public static CityLooks Sanitize(CityLooks r, GameState state)
        {
            var output = Empty();
            r ??= new CityLooks();
            var bIds = new HashSet<string>(state.Buildings.Select(b => b.Id)); var vIds = new HashSet<string>(state.Vehicles.Select(v => v.Id));
            foreach (var kv in r.Buildings ?? new JsMap<string>())
            {
                var b = state.Buildings.FirstOrDefault(x => x.Id == kv.Key);
                var t = ThemeById(kv.Value);
                if (bIds.Contains(kv.Key) && t != null && b != null && t.Kinds.Contains(b.Kind)) output.Buildings[kv.Key] = t.Id;
            }
            foreach (var kv in r.Vehicles ?? new JsMap<string>()) if (vIds.Contains(kv.Key) && kv.Value != null && LIVERIES.Any(l => l.Id == kv.Value)) output.Vehicles[kv.Key] = kv.Value;
            foreach (var kv in r.Defaults ?? new JsMap<string>()) { var t = ThemeById(kv.Value); if (t != null && t.Kinds.Contains(kv.Key)) output.Defaults[kv.Key] = t.Id; }
            var seen = new HashSet<string>();
            foreach (var x in r.Decor ?? new List<PlacedDecor>())
            {
                if (output.Decor.Count >= MAX_DECOR) break;
                if (x == null || x.Id == null || seen.Contains(x.Id) || DecorById(x.Item) == null) continue;
                if (x.X != Math.Floor(x.X) || x.Y != Math.Floor(x.Y) || x.X < 0 || x.Y < 0 || x.X > 400 || x.Y > 400) continue;
                seen.Add(x.Id);
                output.Decor.Add(new PlacedDecor { Id = x.Id, Item = x.Item, X = x.X, Y = x.Y, Rot = ((Js.Round(x.Rot) % 4) + 4) % 4 });
            }
            return output;
        }

        public static string EffectiveBuildingLook(CityLooks looks, Building b, Func<string, bool> has)
        {
            var t = ThemeById(looks?.Buildings.Get(b.Id));
            if (t == null || !t.Kinds.Contains(b.Kind) || !has(t.Requires)) return null;
            return t.Id;
        }
        public static string EffectiveVehicleLivery(CityLooks looks, string vehicleId, string globalLivery, Func<string, bool> has)
        {
            var id = looks?.Vehicles.Get(vehicleId);
            var l = id != null ? LIVERIES.FirstOrDefault(x => x.Id == id) : null;
            return l != null && (l.Requires == null || has(l.Requires)) ? l.Id : globalLivery;
        }
        public static bool DecorAllowed(string item, Func<string, bool> has) { var d = DecorById(item); return d != null && (d.Requires == null || has(d.Requires)); }

        public static List<Point> DecorTiles(string item, double x, double y)
        {
            var size = DecorById(item)?.Size ?? 1;
            var output = new List<Point>();
            for (var dy = 0; dy < size; dy++) for (var dx = 0; dx < size; dx++) output.Add(new Point(x + dx, y + dy));
            return output;
        }
        public static string DecorBlockReason(Sim sim, string item, double x, double y, string ignoreId = null)
        {
            var looks = sim.State.Looks;
            if (DecorById(item) == null) return "r.decorUnknown";
            if (looks.Decor.Count >= MAX_DECOR && ignoreId == null) return "r.decorLimit";
            foreach (var t in DecorTiles(item, x, y))
            {
                var r = City.TileBlockReason(sim, t.X, t.Y);
                if (r != null) return r;
                if (!sim.OwnsTile(t.X, t.Y)) return "r.notOwned";
                foreach (var d in looks.Decor) if (d.Id != ignoreId && DecorTiles(d.Item, d.X, d.Y).Any(q => q.X == t.X && q.Y == t.Y)) return "r.decorOverlap";
            }
            return null;
        }
        public static PlacedDecor DecorAt(Sim sim, double x, double y) => sim.State.Looks.Decor.FirstOrDefault(d => DecorTiles(d.Item, d.X, d.Y).Any(q => q.X == x && q.Y == y));
        public static int PruneDecor(Sim sim)
        {
            var before = sim.State.Looks.Decor.Count;
            sim.State.Looks.Decor = sim.State.Looks.Decor.Where(d => DecorTiles(d.Item, d.X, d.Y).All(t => City.TileBlockReason(sim, t.X, t.Y) == null && sim.OwnsTile(t.X, t.Y))).ToList();
            return before - sim.State.Looks.Decor.Count;
        }
    }
}
