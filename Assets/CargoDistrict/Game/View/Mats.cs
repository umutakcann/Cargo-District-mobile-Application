using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CargoDistrict.Game
{
    /// <summary>
    /// Renk başına paylaşılan malzeme. URP etkinse "Universal Render Pipeline/Lit" (_BaseColor), değilse yerleşik "Standard" (_Color).
    /// Cihaz derlemesinde gölgelendiricinin pakete girmesi için Project Settings → Graphics → Always Included Shaders'a eklenmeli
    /// (bkz. unity/UNITY_KURULUM.md).
    /// </summary>
    public static class Mats
    {
        static readonly Dictionary<int, Material> cache = new Dictionary<int, Material>();
        static Shader lit, unlit;
        public static bool Urp => GraphicsSettings.currentRenderPipeline != null;

        static Shader Lit => lit ??= Urp ? Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") : Shader.Find("Standard");
        static Shader Unlit => unlit ??= Urp ? Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default") : Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color"); // Sprites/Default her derlemede vardır ve saydamlığı destekler

        public static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);
        public static Color Hex(string s)
        {
            if (s != null && ColorUtility.TryParseHtmlString(s, out var c)) return c;
            return Color.magenta;
        }

        static void SetColor(Material m, Color c)
        {
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }

        public static Material Of(Color c, float smooth = 0.1f)
        {
            var key = ((Color32)c).GetHashCode() * 31 + (int)(smooth * 100);
            if (cache.TryGetValue(key, out var m) && m != null) return m;
            m = new Material(Lit) { name = "cd_" + ColorUtility.ToHtmlStringRGB(c), enableInstancing = true };
            SetColor(m, c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smooth);
            cache[key] = m;
            return m;
        }

        /// <summary>Saydam, ışıksız (seçim / yerleştirme önizlemesi).</summary>
        public static Material Ghost(Color c)
        {
            var m = new Material(Unlit) { name = "cd_ghost" };
            SetColor(m, c);
            if (Urp && m.HasProperty("_Surface"))
            {
                m.SetFloat("_Surface", 1); m.SetFloat("_Blend", 0);
                m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha); m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha); m.SetInt("_ZWrite", 0);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = (int)RenderQueue.Transparent;
            }
            return m;
        }
    }

    /// <summary>Oyun paleti (web worldRenderer.ts renkleri).</summary>
    public static class Pal
    {
        // renkler Resources/WorldTheme.asset dosyasından gelir (Inspector'da değiştirilebilir)
        static WorldTheme T => WorldTheme.Current;
        public static Color Grass => T.Grass; public static Color Water => T.Water; public static Color Sea => T.Sea;
        public static Color Asphalt => T.Asphalt; public static Color Highway => T.Highway; public static Color Curb => T.Curb;
        public static Color Dash => T.RoadLine; public static Color Yellow => T.RoadLineYellow; public static Color Sidewalk => T.Sidewalk;
        public static readonly Color Panel = Mats.Hex(0x102C40), Text = Mats.Hex(0xFFF5DC), Action = Mats.Hex(0x48E0CE);

        public static Color Ground(string style) => style switch
        {
            "garden" => Mats.Hex(0x8cc35a), "slate" => Mats.Hex(0x80b955), "apartments" => Mats.Hex(0x86ba5c), "downtown" => Mats.Hex(0xd9d3c4),
            "yards" => Mats.Hex(0xbab4a4), "farm" => Mats.Hex(0x93b955), "park" => Mats.Hex(0x80b452), _ => Mats.Hex(0xbcac82),
        };

        /// <summary>Bina türü → (gövde, çatı, yükseklik). Görünüş web'den uyarlanmış basit kutu dili; model dosyası kullanılmaz.</summary>
        public static (Color body, Color roof, float h) Building(string kind) { var l = T.Look(kind); return l != null ? (l.Body, l.Roof, l.Height) : DefaultBuilding(kind); }
        public static (Color body, Color roof, float h) DefaultBuilding(string kind) => kind switch
        {
            "farm" => (Mats.Hex(0xc8553d), Mats.Hex(0x8f3a2a), 0.9f),
            "processor" => (Mats.Hex(0xe4d6b8), Mats.Hex(0x5e8c80), 1.2f),
            "factory" => (Mats.Hex(0x9aa3ab), Mats.Hex(0x56636e), 1.6f),
            "market" => (Mats.Hex(0xf2e2c4), Mats.Hex(0xd0613f), 0.8f),
            "mall" => (Mats.Hex(0xe8e4dc), Mats.Hex(0x4f8fd6), 1.4f),
            "hotel" => (Mats.Hex(0xf0ead8), Mats.Hex(0x2e7d6b), 2.2f),
            "depot" => (Mats.Hex(0x2e7d6b), Mats.Hex(0x1f5a4d), 1.0f),
            "materials" => (Mats.Hex(0xb9a27a), Mats.Hex(0x6e777d), 1.1f),
            "house" => (Mats.Hex(0xf3e7d0), Mats.Hex(0xb4553b), 0.9f),
            "school" => (Mats.Hex(0xe9c46a), Mats.Hex(0x8f4a3a), 1.0f),
            "clinic" => (Mats.Hex(0xf7f7f2), Mats.Hex(0xd64545), 1.0f),
            "fire" => (Mats.Hex(0xd64545), Mats.Hex(0x6f2a2a), 1.0f),
            "police" => (Mats.Hex(0x4f6f8f), Mats.Hex(0x2a3f55), 1.0f),
            "fun" => (Mats.Hex(0xb86ad6), Mats.Hex(0x6a3f8f), 1.1f),
            "park" => (Mats.Hex(0x6cae47), Mats.Hex(0x4f8a35), 0.05f),
            "plaza" => (Mats.Hex(0xd9d3c4), Mats.Hex(0xbab4a4), 0.05f),
            "bridge" => (Mats.Hex(0x9a9890), Mats.Hex(0x6e777d), 0.3f),
            "site" => (Mats.Hex(0xc9b48a), Mats.Hex(0xe2b33a), 0.15f),
            _ => (Mats.Hex(0xcccccc), Mats.Hex(0x888888), 1f),
        };

        public static Color Vehicle(string type) => T.Vehicle(type)?.Body ?? DefaultVehicle(type);
        public static Color DefaultVehicle(string type) => type switch { "van" => Mats.Hex(0xf2f2ee), "medium" => Mats.Hex(0x48a0d8), "truck" => Mats.Hex(0xe0a23a), _ => Color.white };
    }
}
