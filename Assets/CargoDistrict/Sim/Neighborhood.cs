using System;
using System.Collections.Generic;
using System.Linq;

namespace CargoDistrict.Sim
{
    public class CitySnap { public double T, Pop, Houses, Served, Tax, Cars; }
    public class ParcelMetrics { public double Houses, Residents, Sites, Linked, Roads, Connected; }

    /// <summary>src/sim/cityLife.ts — sivil trafik yoğunluğu (yalnız görsel; maliyet/nüfus değişmez).</summary>
    public static class CityLife
    {
        public static HashSet<int> Roads(Sim sim)
        {
            if (sim.State.Layout != 6) return null;
            var output = new HashSet<int>(); var n = sim.Map.Size;
            for (var i = 0; i < n * n; i++) if (sim.Map.Tiles[i] == "road")
                {
                    var x = i % n; var y = i / n;
                    if (sim.OwnsTile(x, y) && sim.Connected(new Point(x, y))) output.Add(i);
                }
            return output;
        }
        public static double Demand(Sim sim, double carCap)
        {
            var roads = Roads(sim);
            if (roads == null) return carCap;
            var homes = sim.State.Buildings.Where(b => b.Kind == "house" && b.BuiltBy == "player" && sim.Connected(b.Access)).ToList();
            var population = homes.Aggregate(0.0, (sum, b) => sum + (b.Residents ?? 0));
            double businesses = sim.State.Buildings.Count(b => b.BuiltBy == "player" && (b.Kind == "market" || b.Kind == "fun") && sim.Connected(b.Access));
            return Js.Min(Js.Min(carCap, Math.Floor(roads.Count / 4.0)), Math.Floor(population / 6) + businesses);
        }
    }

    /// <summary>src/sim/neighborhood.ts — 3.26 mahalle "önce / şimdi" ölçümü.</summary>
    public static class Neighborhood
    {
        public const double CAR_CAP = 28;

        public static CitySnap CityMetrics(Sim sim)
        {
            double pop = 0, houses = 0, served = 0, tax = 0;
            foreach (var b in sim.State.Buildings) if (b.Kind == "house")
                {
                    houses++; pop += Math.Floor(b.Residents ?? 0); if (b.Supplied == true) served++; tax += Services.TaxFor(b);
                }
            return new CitySnap { T = sim.State.Time, Pop = pop, Houses = houses, Served = served, Tax = Js.Round(tax), Cars = CityLife.Demand(sim, CAR_CAP) };
        }

        public static ParcelMetrics Parcel(Sim sim, double id)
        {
            var m = sim.Map; var p = m.Parcels.First(q => q.Id == id);
            bool Inside(double x, double y) => x >= p.X0 && x <= p.X1 && y >= p.Y0 && y <= p.Y1;
            var r = new ParcelMetrics();
            foreach (var b in sim.State.Buildings) if (Inside(b.X, b.Y))
                {
                    if (b.Kind == "house") { r.Houses++; r.Residents += Math.Floor(b.Residents ?? 0); if (sim.Connected(b.Access)) r.Linked++; }
                    if (b.Kind == "site") r.Sites++;
                }
            for (var y = p.Y0; y <= p.Y1; y++) for (var x = p.X0; x <= p.X1; x++)
                    if (m.Tiles[(int)(y * m.Size + x)] == "road") { r.Roads++; if (sim.Connected(new Point(x, y))) r.Connected++; }
            return r;
        }

        static string Key(double id) => id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        public static void SnapshotParcel(Sim sim, double id) { var land = sim.State.Land; (land.Since ??= new JsMap<CitySnap>())[Key(id)] = CityMetrics(sim); }
        public static void DropParcelSnapshot(Sim sim, double id) { sim.State.Land.Since?.Delete(Key(id)); }
        public static (CitySnap before, CitySnap now, ParcelMetrics here) Impact(Sim sim, double id) => (sim.State.Land.Since?.Get(Key(id)), CityMetrics(sim), Parcel(sim, id));

        static bool Fin(double x) => !double.IsNaN(x) && !double.IsInfinity(x);
        public static JsMap<CitySnap> SanitizeSince(JsMap<CitySnap> x)
        {
            if (x == null) return null;
            var output = new JsMap<CitySnap>();
            foreach (var kv in x)
            {
                var o = kv.Value;
                if (o == null || !double.TryParse(kv.Key, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var k) || !Fin(k)) continue;
                if (Fin(o.T) && Fin(o.Pop) && Fin(o.Houses) && Fin(o.Served) && Fin(o.Tax) && Fin(o.Cars)) output[Key(k)] = new CitySnap { T = o.T, Pop = o.Pop, Houses = o.Houses, Served = o.Served, Tax = o.Tax, Cars = o.Cars };
            }
            return output;
        }
    }
}
