using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace CargoDistrict.Sim
{
    /// <summary>src/sim/traffic.ts — trafik yükü. TS Float32Array kullanır: her yazımda 32 bit yuvarlama birebir uygulanır.</summary>
    public class TrafficState { public string Key; public double Hour; public float[] Load; public float[] Factor; public double Jammed; }

    public static class Traffic
    {
        public static double GameHour(double time) => Math.Floor(Balance.START_HOUR + time / Balance.SIM_SECONDS_PER_GAME_HOUR) % 24;

        public static double RushMul(double hour)
        {
            foreach (var r in CityConfig.TRAFFIC.rush) if (hour >= r.From && hour < r.To) return r.Mul;
            return 1;
        }

        static double Attraction(Building b, double hour)
        {
            if (b.Kind == "site") return 0.6;
            if (b.Kind == "house") return b.BuiltBy != null ? 0.5 + 0.35 * (b.Level ?? 1) : 0.6;
            if (b.Kind == "school") return hour >= 7 && hour < 9 ? 3.2 : 1;
            if (b.Kind == "fun") return hour >= 17 && hour < 23 ? 3 : 1.4;
            if (b.Kind == "park" || b.Kind == "plaza" || b.Kind == "bridge") return 0;
            return CityConfig.TRAFFIC.attraction.TryGetValue(b.Kind, out var a) ? a : 0.8;
        }

        static byte[] ZoneMap(MapData map)
        {
            var n = map.Size;
            var z = new byte[n * n]; for (var i = 0; i < z.Length; i++) z[i] = 1;
            foreach (var b in map.Blocks)
            {
                int r = b.Zone == "industrial" ? 3 : b.Zone == "commercial" ? 2 : (b.Style == "farm" ? 3 : 0);
                if (r == 0) continue;
                for (var y = b.Y0 - 1; y <= b.Y1 + 1; y++)
                    for (var x = b.X0 - 1; x <= b.X1 + 1; x++) if (x >= 0 && y >= 0 && x < n && y < n) { var i = (int)(y * n + x); z[i] = (byte)Math.Max(z[i], r); }
            }
            return z;
        }
        static readonly ConditionalWeakTable<MapData, byte[]> zoneCache = new ConditionalWeakTable<MapData, byte[]>();

        public static double CapacityOf(int code) => code == CityConfig.ROADS["main"].Code ? CityConfig.TRAFFIC.capacity["main"] : CityConfig.TRAFFIC.capacity["local"];

        public static TrafficState Compute(MapData map, List<Building> buildings, double hour)
        {
            var n = map.Size;
            var zones = zoneCache.GetValue(map, ZoneMap);
            var load = new float[n * n];
            var factor = new float[n * n]; for (var i = 0; i < factor.Length; i++) factor[i] = 1;
            var rush = RushMul(hour);
            double[] bas = { 0, CityConfig.TRAFFIC.zoneBase["residential"], CityConfig.TRAFFIC.zoneBase["commercial"], CityConfig.TRAFFIC.zoneBase["industrial"] };
            for (var i = 0; i < n * n; i++) if (map.Tiles[i] == "road") load[i] = (float)(bas[zones[i]] * rush);
            var seen = new int[n * n]; for (var i = 0; i < seen.Length; i++) seen[i] = -1;
            var stamp = 0;
            var q = new List<int>(); var qd = new List<int>();
            foreach (var b in buildings)
            {
                var a = Attraction(b, hour) * rush;
                if (a <= 0) continue;
                var s0 = (int)(b.Access.Y * n + b.Access.X);
                if (map.Tiles[s0] != "road") continue;
                stamp++;
                q.Clear(); qd.Clear();
                q.Add(s0); qd.Add(0); seen[s0] = stamp;
                for (var h = 0; h < q.Count; h++)
                {
                    int i = q[h], d = qd[h];
                    load[i] = (float)((double)load[i] + a * Math.Pow(CityConfig.TRAFFIC.decay, d));
                    if (d >= CityConfig.TRAFFIC.spread) continue;
                    int x = i % n, y = (i - x) / n;
                    foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                    {
                        int nx = x + dx, ny = y + dy;
                        if (nx < 0 || ny < 0 || nx >= n || ny >= n) continue;
                        var j = ny * n + nx;
                        if (seen[j] == stamp || map.Tiles[j] != "road") continue;
                        seen[j] = stamp;
                        q.Add(j); qd.Add(d + 1);
                    }
                }
            }
            var jammed = 0;
            for (var i = 0; i < n * n; i++)
            {
                if (map.Tiles[i] != "road") continue;
                var cap = CapacityOf(map.RoadKind[i]);
                if (load[i] > cap)
                {
                    jammed++;
                    factor[i] = (float)Js.Max(CityConfig.TRAFFIC.minFactor, Math.Pow(cap / load[i], CityConfig.TRAFFIC.exponent));
                }
            }
            return new TrafficState { Key = "", Hour = hour, Load = load, Factor = factor, Jammed = jammed };
        }

        static string KeyOf(MapData map, List<Building> buildings, double hour)
        {
            var h = 0;
            foreach (var b in buildings)
            {
                var s = b.Id + b.Kind + JsStr(b.Level ?? 0) + JsStr(b.Access.X) + "," + JsStr(b.Access.Y);
                unchecked { foreach (var ch in s) h = h * 31 + ch; }
            }
            return $"{JsStr(hour)}|{JsStr(map.RoadsVersion)}|{buildings.Count}|{h}";
        }
        static string JsStr(double v) => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture);

        public static TrafficState Update(MapData map, List<Building> buildings, double time)
        {
            var hour = GameHour(time);
            var key = KeyOf(map, buildings, hour);
            if (map.Traffic != null && map.Traffic.Key == key) return map.Traffic;
            var t = Compute(map, buildings, hour);
            t.Key = key;
            map.Traffic = t;
            return t;
        }

        public static double CongestionAt(MapData map, int i) => map.Traffic != null ? map.Traffic.Factor[i] : 1;

        public static (double jammed, double worst) PathTraffic(MapData map, List<Point> path, int from = 0)
        {
            double jammed = 0, worst = 1;
            for (var k = from; k < path.Count; k++)
            {
                var f = CongestionAt(map, (int)(path[k].Y * map.Size + path[k].X));
                if (f < 0.999) { jammed++; worst = Js.Min(worst, f); }
            }
            return (jammed, worst);
        }
    }
}
