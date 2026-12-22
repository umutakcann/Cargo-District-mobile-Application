using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using CargoDistrict.Sim;
using Newtonsoft.Json;
using UnityEngine;

namespace CargoDistrict.Game
{
    /// <summary>
    /// Web src/i18n ile aynı metinler ve biçim: {ad} düz, {ad:money} para, {ad:signed} işaretli para, {ad:pct} yüzde.
    /// Sözlükler Resources/i18n/tr.json, en.json (tools/unity-i18n.mjs ile üretilir).
    /// </summary>
    public static class Loc
    {
        static Dictionary<string, string> tr, cur;
        public static string Lang { get; private set; } = "tr";
        public static event System.Action Changed;

        static Dictionary<string, string> LoadDict(string lang)
        {
            var ta = Resources.Load<TextAsset>("i18n/" + lang);
            return ta == null ? new Dictionary<string, string>() : JsonConvert.DeserializeObject<Dictionary<string, string>>(ta.text);
        }

        public static void Init()
        {
            var saved = PlayerPrefs.GetString("cd.lang", "");
            var lang = saved == "tr" || saved == "en" ? saved : Application.systemLanguage == SystemLanguage.Turkish ? "tr" : "en";
            SetLang(lang);
        }

        public static void SetLang(string lang)
        {
            tr ??= LoadDict("tr");
            Lang = lang == "en" ? "en" : "tr";
            cur = Lang == "tr" ? tr : LoadDict("en");
            PlayerPrefs.SetString("cd.lang", Lang);
            Changed?.Invoke();
        }

        static CultureInfo Culture => Lang == "tr" ? CultureInfo.GetCultureInfo("tr-TR") : CultureInfo.GetCultureInfo("en-US");

        public static string Money(double n) { var r = Js.Round(n); return (r < 0 ? "−" : "") + "$" + System.Math.Abs(r).ToString("#,0", Culture); }
        public static string Signed(double n) { var r = Js.Round(n); return (r >= 0 ? "+" : "−") + "$" + System.Math.Abs(r).ToString("#,0", Culture); }
        public static string Num(double n, int digits = 0) => n.ToString(digits == 0 ? "#,0" : "#,0." + new string('#', digits), Culture);
        public static string Pct(double n) => Lang == "tr" ? "%" + Js.Round(n * 100) : Js.Round(n * 100) + "%";

        static string Fmt(object v, string kind)
        {
            switch (v)
            {
                case Msg m: return M(m);
                case double d:
                    if (kind == "money") return Money(d);
                    if (kind == "signed") return Signed(d);
                    if (kind == "pct") return Pct(d);
                    return Num(d, 1);
                case int i: return Fmt((double)i, kind);
                case null: return "";
                default: return v.ToString();
            }
        }

        static readonly Regex Ph = new Regex(@"\{(\w+)(?::(\w+))?\}");
        static string Interpolate(string template, IDictionary<string, object> p)
        {
            if (p == null) return template;
            return Ph.Replace(template, m => p.TryGetValue(m.Groups[1].Value, out var v) ? Fmt(v, m.Groups[2].Success ? m.Groups[2].Value : null) : m.Value);
        }

        static string Lookup(string key)
        {
            if (cur == null) Init();
            return cur.TryGetValue(key, out var s) ? s : tr.TryGetValue(key, out s) ? s : key;
        }

        public static bool Has(string key) { if (cur == null) Init(); return tr.ContainsKey(key); }

        /// <summary>Statik anahtar.</summary>
        public static string T(string key, params (string, object)[] p)
        {
            if (p.Length == 0) return Lookup(key);
            var d = new Dictionary<string, object>(); foreach (var (k, v) in p) d[k] = v;
            return Interpolate(Lookup(key), d);
        }

        /// <summary>Simülasyondan gelen mesaj.</summary>
        public static string M(Msg m)
        {
            if (m == null) return "";
            Dictionary<string, object> d = null;
            if (m.P != null) { d = new Dictionary<string, object>(); foreach (var kv in m.P) d[kv.Key] = kv.Value; }
            return Interpolate(Lookup(m.K), d);
        }

        public static string Duration(double gameSeconds)
        {
            var minutes = Js.Round(gameSeconds / Balance.SIM_SECONDS_PER_GAME_HOUR * 60);
            var h = System.Math.Floor(minutes / 60); var mm = minutes % 60;
            return h <= 0 ? T("time.min", ("m", mm)) : mm == 0 ? T("time.h", ("h", h)) : T("time.hmin", ("h", h), ("m", mm));
        }
    }
}
