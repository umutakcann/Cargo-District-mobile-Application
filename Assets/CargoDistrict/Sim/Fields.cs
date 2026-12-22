using System;
using System.Collections.Generic;
using System.Linq;

namespace CargoDistrict.Sim
{
    public class CropDef { public double Cost, Seed, StageSec, Yield, UnlockLevel; public bool Perennial; }
    public class FieldHaul { public double Amount; public string DepotId; public double StartedAt, Duration; }
    [Newtonsoft.Json.JsonObject(ItemNullValueHandling = Newtonsoft.Json.NullValueHandling.Include)]
    public class FieldPlot
    {
        public string Id; public double X, Y; public string Crop; public double PlantedAt; public double? HarvestAt; public FieldHaul Haul; public double Harvests;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)] public bool? Sample;
    }

    /// <summary>src/sim/fields.ts — 3.33 oyuncu tarlaları.</summary>
    public static class Fields
    {
        public static readonly string[] CROP_IDS = { "wheat", "corn", "sunflower", "olive" };
        public static readonly Dictionary<string, CropDef> CROPS = new Dictionary<string, CropDef>
        {
            ["wheat"] = new CropDef { Cost = 300, Seed = 40, StageSec = 60, Yield = 24, UnlockLevel = 1 },
            ["corn"] = new CropDef { Cost = 420, Seed = 60, StageSec = 80, Yield = 36, UnlockLevel = 1 },
            ["sunflower"] = new CropDef { Cost = 480, Seed = 60, StageSec = 75, Yield = 32, UnlockLevel = 2 },
            ["olive"] = new CropDef { Cost = 1200, Seed = 0, StageSec = 110, Yield = 40, UnlockLevel = 2, Perennial = true },
        };
        public const int FIELD_SIZE = 3;
        public const double HARVEST_SEC = 18, FIELD_STAGES = 4, HAUL_MIN = 10;
        public const string PLAYER_FIELDS_FLAG = "fields333";

        public static List<FieldPlot> Of(Sim s) => s.State.Fields ?? new List<FieldPlot>();
        public static FieldPlot At(Sim sim, double x, double y) => Of(sim).FirstOrDefault(f => x >= f.X && x < f.X + FIELD_SIZE && y >= f.Y && y < f.Y + FIELD_SIZE);
        public static double Stage(FieldPlot f, double time) => f.HarvestAt != null ? 3 : Js.Max(0, Js.Min(3, Math.Floor((time - f.PlantedAt) / CROPS[f.Crop].StageSec)));
        public static double Eta(FieldPlot f, double time) => Js.Max(0, Math.Ceiling(f.PlantedAt + CROPS[f.Crop].StageSec * 3 - time));
        public static double? HarvestProgress(FieldPlot f, double time) => f.HarvestAt == null ? (double?)null : Js.Min(1, Js.Max(0, (time - f.HarvestAt.Value) / HARVEST_SEC));

        public static Point Access(Sim sim, double fx, double fy)
        {
            var n = sim.Map.Size;
            for (var i = 0; i < FIELD_SIZE; i++)
                foreach (var p in new[] { new Point(fx + i, fy + FIELD_SIZE), new Point(fx + i, fy - 1), new Point(fx - 1, fy + i), new Point(fx + FIELD_SIZE, fy + i) })
                {
                    if (p.X < 0 || p.Y < 0 || p.X >= n || p.Y >= n) continue;
                    if (sim.Map.Tiles[(int)(p.Y * n + p.X)] == "road" && sim.Connected(p)) return p;
                }
            return null;
        }

        public static (Building depot, double tiles)? HarvestDepot(Sim sim, FieldPlot f)
        {
            var a = Access(sim, f.X, f.Y); if (a == null) return null;
            Building bd = null; double bt = 0;
            foreach (var d in sim.OwnedDepots())
            {
                if (!sim.Connected(d.Access)) continue;
                var tiles = sim.RouteTiles(a, d.Access);
                if (double.IsInfinity(tiles) || double.IsNaN(tiles) || (tiles <= 0 && (a.X != d.Access.X || a.Y != d.Access.Y))) continue;
                if (bd == null || tiles < bt) { bd = d; bt = tiles; }
            }
            return bd == null ? ((Building, double)?)null : (bd, bt);
        }
        public static double HaulDuration(double tiles) => Js.Round(12 + tiles * 0.6);

        public static Msg HarvestWait(Sim sim, FieldPlot f)
        {
            if (Access(sim, f.X, f.Y) == null) return Msg.Of("field.noRoad");
            var h = HarvestDepot(sim, f);
            if (h == null) return Msg.Of("field.noDepot");
            if (DepotRoom(sim, h.Value.depot.Id) < Js.Min(HAUL_MIN, CROPS[f.Crop].Yield)) return Msg.Of("field.depotFull");
            return null;
        }
        public static double DepotRoom(Sim sim, string depotId)
        {
            var d = sim.Building(depotId); if (d == null) return 0;
            var onWay = Of(sim).Aggregate(0.0, (a, f) => a + (f.Haul?.DepotId == depotId ? f.Haul.Amount : 0));
            return Js.Max(0, sim.DepotStorage(d) - sim.DepotUsed(d) - onWay);
        }

        public static Msg PlaceReason(Sim sim, string crop, double x, double y, Func<double, double, string> tileReason)
        {
            if (crop == null || !CROPS.ContainsKey(crop)) return Msg.Of("field.unknown");
            if (sim.Level < CROPS[crop].UnlockLevel) return Msg.Of("r.levelRequired", ("level", CROPS[crop].UnlockLevel));
            for (var dy = 0; dy < FIELD_SIZE; dy++) for (var dx = 0; dx < FIELD_SIZE; dx++)
                {
                    if (At(sim, x + dx, y + dy) != null) return Msg.Of("r.overlap");
                    var r = tileReason(x + dx, y + dy); if (r != null) return Msg.Of(r);
                }
            if (!sim.CanAfford(CROPS[crop].Cost)) return Msg.Of("r.noMoney", ("amount", CROPS[crop].Cost));
            return null;
        }
        public static Check Plant(Sim sim, string crop, double x, double y, Func<double, double, string> tileReason)
        {
            var r = PlaceReason(sim, crop, x, y, tileReason);
            if (r != null) return Check.No(r);
            sim.Expense(CROPS[crop].Cost, "depot_build");
            var id = sim.NewId("fld");
            (sim.State.Fields ??= new List<FieldPlot>()).Add(new FieldPlot { Id = id, X = x, Y = y, Crop = crop, PlantedAt = sim.State.Time, HarvestAt = null, Haul = null, Harvests = 0 });
            return new Check { Ok = true, Id = id };
        }
        public static bool Remove(Sim sim, string id)
        {
            var f = Of(sim).FirstOrDefault(q => q.Id == id); if (f == null) return false;
            if (f.Haul != null) { var d = sim.Building(f.Haul.DepotId); if (d != null) d.Stock["raw_food"] = d.Stock.Get("raw_food", 0) + f.Haul.Amount; }
            sim.State.Fields = Of(sim).Where(q => q.Id != id).ToList();
            return true;
        }

        public static void Tick(Sim sim)
        {
            var list = sim.State.Fields; if (list == null || list.Count == 0) return;
            var now = sim.State.Time;
            foreach (var f in list)
            {
                var def = CROPS[f.Crop];
                if (f.Haul != null && now - f.Haul.StartedAt >= f.Haul.Duration)
                {
                    var d = sim.Building(f.Haul.DepotId);
                    if (d != null)
                    {
                        d.Stock["raw_food"] = d.Stock.Get("raw_food", 0) + f.Haul.Amount;
                        sim.AddXp(6);
                        sim.Notify("success", Msg.Of("field.delivered", ("units", f.Haul.Amount)), $"fh-{f.Id}", 5);
                    }
                    f.Haul = null;
                }
                if (f.HarvestAt == null)
                {
                    if (Stage(f, now) < 3 || f.Haul != null) continue;
                    if (HarvestWait(sim, f) == null) f.HarvestAt = now;
                }
                else if (now - f.HarvestAt.Value >= HARVEST_SEC)
                {
                    var h = HarvestDepot(sim, f);
                    if (h == null || HarvestWait(sim, f) != null) continue;
                    f.Haul = new FieldHaul { Amount = Js.Min(def.Yield, DepotRoom(sim, h.Value.depot.Id)), DepotId = h.Value.depot.Id, StartedAt = now, Duration = HaulDuration(h.Value.tiles) };
                    f.Harvests++;
                    f.HarvestAt = null;
                    if (def.Perennial) f.PlantedAt = now - def.StageSec * 2;
                    else { f.PlantedAt = now; if (def.Seed != 0) sim.Expense(def.Seed, "depot_build"); }
                }
            }
        }

        static bool Fin(double x) => !double.IsNaN(x) && !double.IsInfinity(x);
        static bool IsInt(double x) => Fin(x) && x == Math.Floor(x);
        public static void Sanitize(GameState s)
        {
            if (s.Fields == null) return;
            var seen = new HashSet<string>();
            var n = Fin(s.Time) ? s.Time : 0;
            s.Fields = s.Fields.Where(f => f != null && f.Id != null && seen.Add(f.Id) && f.Crop != null && CROPS.ContainsKey(f.Crop)
                && IsInt(f.X) && IsInt(f.Y) && f.X >= 0 && f.Y >= 0 && Fin(f.PlantedAt) && f.PlantedAt <= n + 1).ToList();
            foreach (var f in s.Fields)
            {
                if (f.HarvestAt != null && !(Fin(f.HarvestAt.Value) && f.HarvestAt <= n)) f.HarvestAt = null;
                var h = f.Haul;
                if (h != null && !(IsInt(h.Amount) && h.Amount > 0 && h.Amount <= 100 && h.DepotId != null
                    && s.Buildings.Any(b => b.Id == h.DepotId && b.Kind == "depot" && b.Owned) && Fin(h.StartedAt) && h.StartedAt <= n
                    && Fin(h.Duration) && h.Duration > 0 && h.Duration < 600)) f.Haul = null;
                f.Harvests = IsInt(f.Harvests) && f.Harvests >= 0 ? f.Harvests : 0;
                if (f.Sample != true) f.Sample = null;
            }
        }

        public static FieldPlot PlaceSampleField(Sim sim)
        {
            var m = sim.Map; var n = m.Size; var st = m.Parcels.FirstOrDefault(p => p.Starter);
            if (st == null) return null;
            bool Free(double x, double y) => x >= 0 && y >= 0 && x < n && y < n && m.Tiles[(int)(y * n + x)] == "grass" && m.Blocked[(int)(y * n + x)] == 0
                && !sim.State.Buildings.Any(b => x >= b.X && x < b.X + b.W && y >= b.Y && y < b.Y + b.H) && !sim.OwnsTile(x, y);
            var cx = (st.X0 + st.X1) / 2; var cy = (st.Y0 + st.Y1) / 2;
            double bx = 0, by = 0, bd = 0; var found = false;
            for (var y = 0; y <= n - FIELD_SIZE; y++) for (var x = 0; x <= n - FIELD_SIZE; x++)
                {
                    var ok = true;
                    for (var dy = 0; dy < FIELD_SIZE && ok; dy++) for (var dx = 0; dx < FIELD_SIZE && ok; dx++) ok = Free(x + dx, y + dy);
                    if (!ok) continue;
                    var road = false;
                    for (var i = 0; i < FIELD_SIZE && !road; i++)
                        foreach (var p in new[] { (x + i, y + FIELD_SIZE), (x + i, y - 1), (x - 1, y + i), (x + FIELD_SIZE, y + i) })
                            if (p.Item1 >= 0 && p.Item2 >= 0 && p.Item1 < n && p.Item2 < n && m.Tiles[p.Item2 * n + p.Item1] == "road") road = true;
                    if (!road) continue;
                    var d = Js.Hypot(x + 1.5 - cx, y + 1.5 - cy);
                    if (d < 9) continue;
                    if (!found || d < bd) { bx = x; by = y; bd = d; found = true; }
                }
            if (!found) return null;
            var f = new FieldPlot { Id = sim.NewId("fld"), X = bx, Y = by, Crop = "wheat", PlantedAt = sim.State.Time - CROPS["wheat"].StageSec * 2, HarvestAt = null, Haul = null, Harvests = 0, Sample = true };
            (sim.State.Fields ??= new List<FieldPlot>()).Add(f);
            return f;
        }

        public static void StripAutoFields(GameState state, MapData map)
        {
            if (state.Chapter == null || !state.Chapter.Flags.Contains(PLAYER_FIELDS_FLAG)) return;
            var c = map.City;
            map.Decor = map.Decor.Where(d => d.Kind != "crop" && d.Kind != "field" && !(d.Kind == "hedge" && (d.X < c.X0 || d.X > c.X1 + 1 || d.Y < c.Y0 || d.Y > c.Y1 + 1))).ToList();
        }
    }
}
