using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace CargoDistrict.Sim
{
    /// <summary>
    /// TypeScript sürümüyle birebir aynı sonuç için JS sayı kuralları. Tüm oyun sayıları double'dır (JS number).
    /// Dikkat: C# Math.Round "banker's rounding" yapar; JS Math.round .5'i +∞ yönüne yuvarlar → Js.Round kullan.
    /// </summary>
    public static class Js
    {
        /// <summary>JS Math.round: floor(x + 0.5), -0 ve NaN dahil JS ile aynı.</summary>
        public static double Round(double x)
        {
            if (double.IsNaN(x) || double.IsInfinity(x)) return x;
            var f = Math.Floor(x);
            return x - f >= 0.5 ? f + 1 : f;
        }
        public static double Floor(double x) => Math.Floor(x);
        public static double Ceil(double x) => Math.Ceiling(x);
        public static double Abs(double x) => Math.Abs(x);
        public static double Sign(double x) => double.IsNaN(x) ? double.NaN : x > 0 ? 1 : x < 0 ? -1 : x;
        public static double Trunc(double x) => Math.Truncate(x);
        public static double Max(params double[] v) { if (v.Length == 0) return double.NegativeInfinity; var m = v[0]; foreach (var x in v) { if (double.IsNaN(x)) return double.NaN; if (x > m) m = x; } return m; }
        public static double Min(params double[] v) { if (v.Length == 0) return double.PositiveInfinity; var m = v[0]; foreach (var x in v) { if (double.IsNaN(x)) return double.NaN; if (x < m) m = x; } return m; }
        public static double Max(double a, double b) => double.IsNaN(a) || double.IsNaN(b) ? double.NaN : a > b ? a : b;
        public static double Min(double a, double b) => double.IsNaN(a) || double.IsNaN(b) ? double.NaN : a < b ? a : b;
        public static double Hypot(double a, double b) => Math.Sqrt(a * a + b * b);
        /// <summary>JS ToInt32 (x | 0)</summary>
        public static int ToInt32(double x)
        {
            if (double.IsNaN(x) || double.IsInfinity(x)) return 0;
            var t = Math.Truncate(x);
            var m = t % 4294967296.0; if (m < 0) m += 4294967296.0;
            return unchecked((int)(uint)m);
        }
        /// <summary>JS ToUint32 (x >>> 0)</summary>
        public static uint ToUint32(double x) => unchecked((uint)ToInt32(x));
        public static int Imul(int a, int b) => unchecked(a * b);
        /// <summary>JS Number(x).toFixed(n) sonucu sayı olarak (+x.toFixed(n)).</summary>
        public static double Fixed(double x, int n) => double.Parse(x.ToString("F" + n, System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.InvariantCulture);
        /// <summary>Array.prototype.sort ile aynı: kararlı sıralama (TimSort kararlıdır; List.Sort kararlı değildir).</summary>
        public static void StableSort<T>(List<T> list, Comparison<T> cmp)
        {
            var sorted = list.Select((v, i) => (v, i)).OrderBy(p => p, Comparer<(T v, int i)>.Create((a, b) => { var c = Math.Sign(cmpD(cmp, a.v, b.v)); return c != 0 ? c : a.i.CompareTo(b.i); })).Select(p => p.v).ToList();
            list.Clear(); list.AddRange(sorted);
        }
        static double cmpD<T>(Comparison<T> c, T a, T b) => c(a, b);
        /// <summary>Sayısal karşılaştırıcıyla kararlı sıralama (JS: arr.sort((a,b) => f(a) - f(b)) ). NaN → 0 sayılır.</summary>
        public static void StableSortBy<T>(List<T> list, Func<T, T, double> cmp)
        {
            var arr = list.Select((v, i) => (v, i)).ToList();
            arr.Sort((a, b) => { var d = cmp(a.v, b.v); var c = double.IsNaN(d) || d == 0 ? 0 : d < 0 ? -1 : 1; return c != 0 ? c : a.i.CompareTo(b.i); });
            list.Clear(); foreach (var p in arr) list.Add(p.v);
        }
        /// <summary>JS Number.prototype.toString (onluk taban) — en kısa geri dönüşlü basamaklar, JS üs kuralları.</summary>
        public static string NumberToString(double d)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (double.IsNaN(d)) return "NaN";
            if (double.IsPositiveInfinity(d)) return "Infinity";
            if (double.IsNegativeInfinity(d)) return "-Infinity";
            if (d == 0) return "0";
            string e = null;
            for (var p = 15; p <= 17; p++) { e = d.ToString("E" + (p - 1), inv); if (double.Parse(e, inv) == d) break; }
            var neg = e[0] == '-'; if (neg) e = e.Substring(1);
            var ei = e.IndexOf('E');
            var digits = (e.Substring(0, 1) + e.Substring(2, ei - 2)).TrimEnd('0');
            if (digits.Length == 0) digits = "0";
            var exp = int.Parse(e.Substring(ei + 1), inv);
            var k = digits.Length; var n = exp + 1;
            string r;
            if (k <= n && n <= 21) r = digits + new string('0', n - k);
            else if (0 < n && n <= 21) r = digits.Substring(0, n) + "." + digits.Substring(n);
            else if (-6 < n && n <= 0) r = "0." + new string('0', -n) + digits;
            else
            {
                var es = (n - 1 >= 0 ? "+" : "-") + Math.Abs(n - 1).ToString(inv);
                r = k == 1 ? digits + "e" + es : digits.Substring(0, 1) + "." + digits.Substring(1) + "e" + es;
            }
            return neg ? "-" + r : r;
        }
    }

    /// <summary>
    /// JS nesnesi gibi ekleme sırasını koruyan sözlük (Object.keys / Object.entries sırası). Silinen anahtar yeniden eklenince sona gider.
    /// Not: JS'de tamsayı görünümlü anahtarlar önce artan sırada gelir; bu sınıf onları da JS gibi sıralar.
    /// </summary>
    public class JsMap<TValue> : IEnumerable<KeyValuePair<string, TValue>>
    {
        readonly Dictionary<string, TValue> map = new Dictionary<string, TValue>();
        readonly List<string> order = new List<string>();
        public int Count => map.Count;
        public bool Has(string k) => map.ContainsKey(k);
        public bool ContainsKey(string k) => map.ContainsKey(k);
        public bool TryGetValue(string k, out TValue v) => map.TryGetValue(k, out v);
        public TValue Get(string k, TValue fallback = default) => map.TryGetValue(k, out var v) ? v : fallback;
        public TValue this[string k]
        {
            get => map[k];
            set { if (!map.ContainsKey(k)) order.Add(k); map[k] = value; }
        }
        public void Set(string k, TValue v) => this[k] = v;
        public bool Delete(string k) { if (!map.Remove(k)) return false; order.Remove(k); return true; }
        public void Clear() { map.Clear(); order.Clear(); }
        public IEnumerable<string> Keys => SortedKeys();
        public IEnumerable<TValue> Values => SortedKeys().Select(k => map[k]);
        IEnumerable<string> SortedKeys()
        {
            var ints = order.Where(IsIndex).OrderBy(k => ulong.Parse(k)).ToList();
            return ints.Count == 0 ? (IEnumerable<string>)order.ToList() : ints.Concat(order.Where(k => !IsIndex(k))).ToList();
        }
        static bool IsIndex(string k) => k.Length > 0 && k.Length < 10 && k.All(char.IsDigit) && (k == "0" || k[0] != '0');
        public IEnumerator<KeyValuePair<string, TValue>> GetEnumerator() { foreach (var k in SortedKeys()) yield return new KeyValuePair<string, TValue>(k, map[k]); }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        public JsMap<TValue> Clone() { var c = new JsMap<TValue>(); foreach (var kv in this) c[kv.Key] = kv.Value; return c; }
    
}
}
