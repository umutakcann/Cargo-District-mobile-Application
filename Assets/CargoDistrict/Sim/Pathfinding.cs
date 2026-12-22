using System;
using System.Collections.Generic;

namespace CargoDistrict.Sim
{
    /// <summary>src/sim/pathfinding.ts — yol hücrelerinde 4 yönlü A*. Yığın ve eşitlik kırma TS ile aynı (aynı rota).</summary>
    public static class Pathfinding
    {
        static readonly double[] SPEED_BY_CODE = { 1, CityConfig.ROADS["local"].Speed, CityConfig.ROADS["main"].Speed };
        static readonly double MAX_SPEED = Js.Max(SPEED_BY_CODE);

        static double SpeedOf(byte code) { var s = code < SPEED_BY_CODE.Length ? SPEED_BY_CODE[code] : 0; return s == 0 ? 1 : s; }

        public static double TileCost(MapData map, int i) => 1 / (SpeedOf(map.RoadKind[i]) * (map.Traffic != null ? map.Traffic.Factor[i] : 1));

        public static double RoadSpeedAt(MapData map, double x, double y)
        {
            var n = map.Size;
            if (x < 0 || y < 0 || x >= n || y >= n) return 1;
            var i = (int)(y * n + x);
            return SpeedOf(map.RoadKind[i]) * (map.Traffic != null ? map.Traffic.Factor[i] : 1);
        }

        public static List<Point> FindPath(MapData map, Point from, Point to)
        {
            var n = map.Size;
            bool isRoad(double x, double y) => x >= 0 && y >= 0 && x < n && y < n && map.Tiles[(int)(y * n + x)] == "road";
            if (!isRoad(from.X, from.Y) || !isRoad(to.X, to.Y)) return null;
            if (from.X == to.X && from.Y == to.Y) return new List<Point> { from.Clone() };

            var startIdx = (int)(from.Y * n + from.X);
            var goalIdx = (int)(to.Y * n + to.X);
            var g = new double[n * n]; for (var i = 0; i < g.Length; i++) g[i] = double.PositiveInfinity;
            var came = new int[n * n]; for (var i = 0; i < came.Length; i++) came[i] = -1;
            var closed = new byte[n * n];
            var heap = new List<(double f, int i)>();
            void push(double f, int i)
            {
                heap.Add((f, i));
                var c = heap.Count - 1;
                while (c > 0)
                {
                    var p = (c - 1) >> 1;
                    if (heap[p].f <= heap[c].f) break;
                    (heap[p], heap[c]) = (heap[c], heap[p]);
                    c = p;
                }
            }
            (double f, int i) pop()
            {
                var top = heap[0];
                var last = heap[heap.Count - 1]; heap.RemoveAt(heap.Count - 1);
                if (heap.Count > 0)
                {
                    heap[0] = last;
                    var c = 0;
                    for (; ; )
                    {
                        int l = 2 * c + 1, r = l + 1, m = c;
                        if (l < heap.Count && heap[l].f < heap[m].f) m = l;
                        if (r < heap.Count && heap[r].f < heap[m].f) m = r;
                        if (m == c) break;
                        (heap[m], heap[c]) = (heap[c], heap[m]);
                        c = m;
                    }
                }
                return top;
            }
            double h(int i) => (Math.Abs((i % n) - to.X) + Math.Abs(Math.Floor((double)i / n) - to.Y)) / MAX_SPEED;

            g[startIdx] = 0;
            push(h(startIdx), startIdx);
            int[] dirs = { 1, 0, -1, 0, 0, 1, 0, -1 };
            while (heap.Count > 0)
            {
                var cur = pop().i;
                if (closed[cur] != 0) continue;
                if (cur == goalIdx) break;
                closed[cur] = 1;
                int cx = cur % n, cy = cur / n;
                for (var d = 0; d < 4; d++)
                {
                    int nx = cx + dirs[d * 2], ny = cy + dirs[d * 2 + 1];
                    if (!isRoad(nx, ny)) continue;
                    var ni = ny * n + nx;
                    if (closed[ni] != 0) continue;
                    var cost = TileCost(map, ni);
                    var pi = came[cur];
                    if (pi >= 0)
                    {
                        int px = pi % n, py = pi / n;
                        if (cx - px != nx - cx || cy - py != ny - cy) cost += 0.15;
                    }
                    var ng = g[cur] + cost;
                    if (ng < g[ni]) { g[ni] = ng; came[ni] = cur; push(ng + h(ni), ni); }
                }
            }
            if (came[goalIdx] == -1) return null;
            var path = new List<Point>();
            for (var i = goalIdx; i != -1; i = came[i])
            {
                path.Add(new Point(i % n, i / n));
                if (i == startIdx) break;
            }
            path.Reverse();
            return path;
        }

        public static double PathLength(List<Point> path) => path != null ? Js.Max(0, path.Count - 1) : double.PositiveInfinity;

        public static double PathCost(MapData map, List<Point> path)
        {
            if (path == null) return double.PositiveInfinity;
            double c = 0;
            for (var k = 1; k < path.Count; k++) c += TileCost(map, (int)(path[k].Y * map.Size + path[k].X));
            return c;
        }
    }
}
