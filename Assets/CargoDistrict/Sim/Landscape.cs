using System;
using System.Collections.Generic;
using System.Linq;

namespace CargoDistrict.Sim
{
    /// <summary>JS Set gibi ekleme sırasını koruyan küme (silinip yeniden eklenen öğe sona geçer).</summary>
    public class OrderedSet
    {
        readonly List<double> order = new List<double>();
        readonly HashSet<double> set = new HashSet<double>();
        public OrderedSet() { }
        public OrderedSet(IEnumerable<double> items) { foreach (var v in items) Add(v); }
        public void Add(double v) { if (set.Add(v)) order.Add(v); }
        public void Delete(double v) { if (set.Remove(v)) order.Remove(v); }
        public bool Has(double v) => set.Contains(v);
        public int Count => order.Count;
        public List<double> ToList() => new List<double>(order);
        public IEnumerable<double> Items => order;
    }

    /// <summary>src/sim/landscape.ts (3.43) — peyzaj: dere/gölet kazısı ve dolgu. Yalnız boş kıyı (meadow342) şehirlerinde.</summary>
    public static class Landscape
    {
        public class Draft { public string Kind = "terrain"; public string Brush = "stream"; public List<Point> Points = new List<Point>(); public List<List<double>> History = new List<List<double>>(); }
        public static Draft NewDraft(string brush = "stream") => new Draft { Brush = brush };

        public class Proposal { public List<int> Indices; public HashSet<int> Blocked; public bool Split; public List<double> Edits; public bool Ok; }

        public static List<int> Cells(Draft d, int n)
        {
            var order = new List<int>(); var seen = new HashSet<int>();
            void add(double x, double y) { if (x >= 0 && x < n && y >= 0 && y < n) { var i = (int)(y * n + x); if (seen.Add(i)) order.Add(i); } }
            for (var i = 0; i < d.Points.Count; i++)
            {
                double x = d.Points[i].X, y = d.Points[i].Y;
                if (d.Brush == "pond")
                {
                    for (var a = -2; a <= 2; a++) for (var b = -2; b <= 2; b++) if (a * a + b * b <= 5) add(x + a, y + b);
                }
                else if (i == 0) add(x, y);
                else
                {
                    var p = d.Points[i - 1]; double dx = x - p.X, dy = y - p.Y, len = Math.Abs(dx) + Math.Abs(dy);
                    double u = p.X, v = p.Y;
                    for (var k = 1; k <= len; k++)
                    {
                        if (Js.Round(k * Math.Abs(dx) / len) > Math.Abs(u - p.X)) u += Js.Sign(dx); else v += Js.Sign(dy);
                        add(u, v);
                    }
                }
            }
            return order;
        }

        static bool Editable(Sim s, double i)
        {
            var m = s.Map; var n = m.Size; var st = s.State;
            if (i != Math.Floor(i) || i < 0 || i >= n * n) return false;
            var ii = (int)i; double x = ii % n, y = Math.Floor(i / n);
            if (!s.OwnsTile(x, y) || m.Tiles[ii] == "road" || m.Blocked[ii] != 0) return false;
            if (st.Buildings.Any(b => (b.Access.X == x && b.Access.Y == y) || (x >= b.X && x < b.X + b.W && y >= b.Y && y < b.Y + b.H))) return false;
            if ((st.Fields != null && st.Fields.Any(f => x >= f.X && x < f.X + 3 && y >= f.Y && y < f.Y + 3)) || (st.Looks?.Decor != null && st.Looks.Decor.Any(d => d.X == x && d.Y == y))) return false;
            return true;
        }

        /// <summary>İşaretli 1 tabanlı dizinler: + su ekler, - asıl nehir hücresini doldurur. Akarsu ağzından köprüye ve harita kenarına akış kesilmemeli.</summary>
        static bool Intact(Sim s, OrderedSet pool)
        {
            var m = s.Map; var n = m.Size; var a = (int)m.Bridge.X;
            bool wet(int i) => pool.Has(i + 1) || (!pool.Has(-i - 1) && m.BaseTiles[i] == "water");
            var todo = new List<int> { a }; var seen = new HashSet<int>();
            while (todo.Count > 0)
            {
                var i = todo[todo.Count - 1]; todo.RemoveAt(todo.Count - 1);
                if (i < 0 || i >= n * n || seen.Contains(i) || !wet(i)) continue;
                seen.Add(i); todo.Add(i - n); todo.Add(i + n);
                if (i % n != 0) todo.Add(i - 1);
                if (i % n < n - 1) todo.Add(i + 1);
            }
            return seen.Contains(n * (n - 1) + a) && seen.Contains((int)(m.Bridge.Y * n + a));
        }

        public static Proposal Propose(Sim s, Draft d)
        {
            var edits = new OrderedSet(s.State.Terrain ?? new List<double>()); var indices = Cells(d, s.Map.Size);
            var blocked = new HashSet<int>();
            var wet = d.Brush != "fill";
            foreach (var i in indices)
            {
                if (!Editable(s, i)) { blocked.Add(i); continue; }
                edits.Delete(i + 1); edits.Delete(-i - 1);
                if ((s.Map.BaseTiles[i] == "water") != wet) edits.Add(wet ? i + 1 : -i - 1);
            }
            var split = edits.Items.Any(v => v < 0) && !Intact(s, edits);
            var changed = indices.Any(i => (s.Map.Tiles[i] == "water") != wet);
            return new Proposal { Indices = indices, Blocked = blocked, Split = split, Edits = edits.ToList(), Ok = changed && blocked.Count == 0 && !split };
        }

        public static bool RestoreTerrain(Sim s, List<double> next)
        {
            var len = s.Map.Tiles.Length; var n = s.Map.Size;
            if (!s.State.Chapter.Flags.Contains("meadow342") || next == null || next.Count > len) return false;
            var e = new OrderedSet(next);
            foreach (var v in e.Items)
            {
                var i = Math.Abs(v) - 1;
                if (v != Math.Floor(v) || double.IsInfinity(v) || i < 0 || i >= len || !s.OwnsTile(i % n, Math.Floor(i / n)) || (v > 0 && !Editable(s, i)) || (s.Map.BaseTiles[(int)i] == "water") == (v > 0)) return false;
            }
            if (next.Any(v => v < 0) && !Intact(s, e)) return false;
            var old = s.State.Terrain ?? new List<double>();
            foreach (var v in old) { var i = Math.Abs(v) - 1; if (!e.Has(v) && !Editable(s, i)) return false; }
            foreach (var v in old) { var i = (int)(Math.Abs(v) - 1); s.Map.Tiles[i] = s.Map.BaseTiles[i]; }
            foreach (var v in e.Items) { var i = (int)(Math.Abs(v) - 1); if (s.Map.Tiles[i] != "road") s.Map.Tiles[i] = v > 0 ? "water" : "grass"; }
            s.State.Terrain = e.ToList(); s.InvalidateRoutes(); return true;
        }

        public static bool Paint(Sim s, Draft d)
        {
            var plan = Propose(s, d); var before = s.State.Terrain ?? new List<double>();
            if (!plan.Ok || !RestoreTerrain(s, plan.Edits)) return false;
            d.History.Add(before); if (d.History.Count > 20) d.History.RemoveAt(0); d.Points = new List<Point>(); return true;
        }
    }
}
