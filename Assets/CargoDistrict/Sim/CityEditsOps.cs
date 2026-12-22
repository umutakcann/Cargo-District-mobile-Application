using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace CargoDistrict.Sim
{
    /// <summary>Şehrin kendi dekorunda görünüm düzenlemeleri (yalnız görüntü). Anahtarlar: "d:&lt;decor sırası&gt;", "g:&lt;kare&gt;".</summary>
    public class CityEdits { public List<string> Removed = new List<string>(); public JsMap<double> Style = new JsMap<double>(); }

    /// <summary>src/sim/cityEdits.ts</summary>
    public static class CityEditsOps
    {
        public const double CITY_EDIT_STYLES = 6;
        static readonly Regex KEY = new Regex(@"^[dg]:\d{1,6}$");

        public static CityEdits Of(Sim sim) => sim.State.CityEdits ??= new CityEdits();
        public static double StyleOf(CityEdits e, string key) => e?.Style.Get(key, 0) ?? 0;
        public static bool IsEdited(CityEdits e, string key) => e != null && (e.Removed.Contains(key) || StyleOf(e, key) != 0);

        public static double Restyle(Sim sim, string key)
        {
            if (!KEY.IsMatch(key)) return 0;
            var e = Of(sim);
            var s = (StyleOf(e, key) + 1) % CITY_EDIT_STYLES;
            if (s == 0) e.Style.Delete(key); else e.Style[key] = s;
            return s;
        }
        public static void Remove(Sim sim, string key) { if (!KEY.IsMatch(key)) return; var e = Of(sim); if (!e.Removed.Contains(key)) e.Removed.Add(key); }
        public static void Restore(Sim sim, string key) { var e = Of(sim); e.Removed = e.Removed.Where(k => k != key).ToList(); e.Style.Delete(key); }

        public static CityEdits Sanitize(CityEdits r)
        {
            if (r == null) return null;
            var removed = (r.Removed ?? new List<string>()).Where(k => k != null && KEY.IsMatch(k)).Distinct().Take(20000).ToList();
            var style = new JsMap<double>();
            if (r.Style != null) foreach (var kv in r.Style) if (KEY.IsMatch(kv.Key) && kv.Value == System.Math.Floor(kv.Value) && kv.Value > 0 && kv.Value < CITY_EDIT_STYLES) style[kv.Key] = kv.Value;
            if (removed.Count == 0 && style.Count == 0) return null;
            return new CityEdits { Removed = removed, Style = style };
        }
    }
}
