using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace CargoDistrict.Game.UI
{
    /// <summary>
    /// Web 3.44.0 görünümü (src/ui/coast.css, toy.css): lacivert üst çubuk ve menü, açık renkli paneller, yuvarlak köşeler, giriş ekranı parçaları.
    /// Bütün renkler buradadır; birini değiştirince arayüzün her yerinde değişir.
    /// </summary>
    public static partial class K
    {
        // lacivert çerçeve (üst çubuk, sol menü, panel başlığı)
        public static readonly Color Chrome = Mats.Hex(0x081C2C), ChromeHead = Mats.Hex(0x0D2639), ChromeText = Mats.Hex(0xEEF6FF), ChromeDim = Mats.Hex(0xBFD8DB), ChromeLine = Mats.Hex(0x294154);
        public static readonly Color DockOn = Mats.Hex(0x17535B), DockRing = Mats.Hex(0x65CDBD), Mint = Mats.Hex(0x98F4DB);
        // açık panel
        public static readonly Color SheetBg = Mats.Hex(0xF1F6FC), CardBg = Color.white, Line = new Color(23 / 255f, 48 / 255f, 79 / 255f, 0.16f);
        public static readonly Color Primary = Mats.Hex(0x48D6C6), PrimaryText = Mats.Hex(0x082C34);

        // ------------------------------------------------------------------ yazı tipleri (web: system-ui ve Georgia; yoksa paketteki Nunito / Baloo 2)
        static string[] osFonts; static readonly Dictionary<string, Font> os = new Dictionary<string, Font>();
        static Font Os(string name, Font fallback)
        {
            if (os.TryGetValue(name, out var f) && f) return f;
            osFonts ??= UnityEngine.Font.GetOSInstalledFontNames();
            return os[name] = osFonts.Contains(name) ? UnityEngine.Font.CreateDynamicFontFromOSFont(name, 32) : fallback;
        }
        /// <summary>Projeyle gelen yazı tipleri: Windows ve telefonda aynı görünür.</summary>
        public static Font UiFont => FontBold ? FontBold : Font;
        public static Font UiBlack => FontTitle ? FontTitle : UiFont;
        public static Font Serif => Os("Georgia Bold", Os("Georgia", FontTitle ? FontTitle : UiFont));

        public static Text Ui(Transform parent, string text, float size, Color c, TextAnchor align = TextAnchor.MiddleLeft, Font font = null)
        {
            var t = Label(parent, text, Mathf.RoundToInt(size), c, align); t.font = font ? font : UiFont; t.fontStyle = FontStyle.Normal; return t;
        }

        // ------------------------------------------------------------------ yuvarlak köşe (9 parça; dosya gerektirmez)
        const int R = 32;
        static Sprite rounded, ring;
        static Sprite Make(bool hollow)
        {
            const int n = R * 2 + 2; var px = new Color32[n * n];
            for (var y = 0; y < n; y++) for (var x = 0; x < n; x++)
            {
                float cx = Mathf.Clamp(x + 0.5f, R, n - R), cy = Mathf.Clamp(y + 0.5f, R, n - R);
                var d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                var a = Mathf.Clamp01(R - d + 0.5f); if (hollow) a -= Mathf.Clamp01(R - 4 - d + 0.5f);
                px[y * n + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01(a)));
            }
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = hollow ? "cerceve" : "yuvarlak", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            t.SetPixels32(px); t.Apply();
            var s = Sprite.Create(t, new UnityEngine.Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, new Vector4(R, R, R, R)); s.hideFlags = HideFlags.HideAndDontSave; return s;
        }

        public static Image Round(this Image img, float radius = 9)
        {
            if (!rounded) rounded = Make(false);
            img.sprite = rounded; img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = R / radius; return img;
        }

        /// <summary>İnce çerçeve (düzeni etkilemez).</summary>
        public static Image Ring(Transform parent, float radius, Color c)
        {
            if (!ring) ring = Make(true);
            var img = Box("Ring", parent, c); img.sprite = ring; img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = R / radius; img.raycastTarget = false;
            img.rectTransform.Anchor(Vector2.zero, Vector2.one); img.gameObject.AddComponent<LayoutElement>().ignoreLayout = true; return img;
        }

        /// <summary>Tek renkli saydamlık geçişi: (konum 0..1, saydamlık) durakları.</summary>
        public static RawImage Fade(Transform parent, Color c, bool vertical, params (float at, float a)[] stops)
        {
            const int n = 256; var t = new Texture2D(vertical ? 1 : n, vertical ? n : 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "gecis" };
            for (var i = 0; i < n; i++)
            {
                var x = i / (n - 1f); var a = stops[stops.Length - 1].a;
                for (var k = 0; k < stops.Length - 1; k++) if (x <= stops[k + 1].at) { a = Mathf.Lerp(stops[k].a, stops[k + 1].a, Mathf.InverseLerp(stops[k].at, stops[k + 1].at, x)); break; }
                t.SetPixel(vertical ? 0 : i, vertical ? i : 0, new Color(c.r, c.g, c.b, a));
            }
            t.Apply();
            var img = Rect("Fade", parent).gameObject.AddComponent<RawImage>(); img.texture = t; img.raycastTarget = false;
            img.rectTransform.Anchor(Vector2.zero, Vector2.one); img.gameObject.AddComponent<DestroyTexture>().Tex = t; return img;
        }

        /// <summary>Konumu elle verilen ikon.</summary>
        public static Image IconAt(Transform parent, string name, float size, Color c, Vector2 anchor, Vector2 pos)
        {
            var ic = Icon(parent, "Icons/" + name, size, c); if (!ic) return null;
            Object.Destroy(ic.GetComponent<LayoutElement>());
            var r = ic.rectTransform; r.anchorMin = r.anchorMax = anchor; r.sizeDelta = new Vector2(size, size); r.anchoredPosition = pos; return ic;
        }

        public static void Gap(Transform parent, float h) { var le = Rect("Gap", parent).gameObject.AddComponent<LayoutElement>(); le.minHeight = le.preferredHeight = h; }

        /// <summary>Giriş ekranı düğmesi (web .mm-btn).</summary>
        public static Button MenuButton(Transform parent, string icon, string text, string sub, UnityAction onClick, bool primary = false, bool selected = false)
        {
            var bg = primary ? Mats.Hex(0x71EAD2) : new Color(0x0b / 255f, 0x20 / 255f, 0x32 / 255f, selected ? 0.97f : 0.87f); var fg = primary ? Mats.Hex(0x072928) : ChromeText;
            var b = Button(parent, "", onClick, bg, fg, 14); b.GetComponent<Image>().Round(7.5f);
            b.Size(minH: sub != null ? 48 : 44); b.GetComponent<LayoutElement>().preferredHeight = sub != null ? 48 : 44;
            Ring(b.transform, 7.5f, primary ? Mats.Hex(0x98FAE4) : selected ? Mint : new Color(0xb5 / 255f, 0xd9 / 255f, 0xee / 255f, 0.26f));
            IconAt(b.transform, icon, 17, primary ? fg : Mats.Hex(0xA7C4D5), new Vector2(0, 0.5f), new Vector2(23, 0));
            Object.Destroy(b.GetComponentInChildren<Text>().gameObject);
            Ui(b.transform, text, 14, fg).rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(43, sub != null ? 16 : 0), new Vector2(primary ? -34 : -6, 0));
            if (sub != null) Ui(b.transform, sub, 10.5f, primary ? new Color(fg.r, fg.g, fg.b, 0.8f) : ChromeDim).rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(43, 0), new Vector2(-34, -24));
            if (primary) IconAt(b.transform, "ui_ArrowRight", 17, fg, new Vector2(1, 0.5f), new Vector2(-22, 0));
            return b;
        }
    }

    /// <summary>Kodla üretilen dokuyu nesneyle birlikte siler.</summary>
    public class DestroyTexture : MonoBehaviour { public Texture2D Tex; void OnDestroy() { if (Tex) Destroy(Tex); } }

    /// <summary>Tek satırlı, sola yaslı yazıda harf aralığı (web letter-spacing; em cinsinden).</summary>
    public class Tracking : BaseMeshEffect
    {
        public float Em;
        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive() || Em == 0) return;
            var list = new List<UIVertex>(); vh.GetUIVertexStream(list); var step = Em * GetComponent<Text>().fontSize;
            for (var i = 0; i < list.Count; i++) { var v = list[i]; v.position.x += i / 6 * step; list[i] = v; }
            vh.Clear(); vh.AddUIVertexTriangleStream(list);
        }
    }

    /// <summary>Kartın yüksekliğini içeriğe uydurur; ekrana sığmazsa içerik kayar.</summary>
    public class FitHeight : MonoBehaviour
    {
        public RectTransform Content; public float Extra = 16, MaxRatio = 0.86f;
        void LateUpdate()
        {
            if (!Content) return;
            var r = (RectTransform)transform; var max = ((RectTransform)r.parent).rect.height * MaxRatio; var h = Mathf.Min(max, Content.rect.height + Extra);
            if (Mathf.Abs(r.sizeDelta.y - h) > 0.5f) r.sizeDelta = new Vector2(r.sizeDelta.x, h);
        }
    }
}
