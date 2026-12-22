using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace CargoDistrict.Game.UI
{
    /// <summary>
    /// Kodla UGUI kurulum yardımcıları. Büyüklük UiRoot.FitScale içindedir; dokunma hedefleri 44, telefonda 48 birim.
    /// Renkler web 3.44.0 ile aynıdır; koyu çerçeve renkleri UiStyle.cs içindedir.
    /// </summary>
    public static partial class K
    {
        public static readonly Color Panel = Mats.Hex(0xEAF4FF), PanelHi = Mats.Hex(0xDDEBFA), Text = Mats.Hex(0x17304F), Dim = Mats.Hex(0x4A6690);
        public static readonly Color Action = Mats.Hex(0x1F74D6), ActionText = Color.white, Danger = Mats.Hex(0xC0392B), Warn = Mats.Hex(0x9A5F06), Ok = Mats.Hex(0x23804D);
        public static float Touch => Phone.On ? 48 : 44;
        static Font font, fontBold, fontTitle;
        /// <summary>Gövde yazı tipi: web ile aynı Nunito (Resources/Fonts, OFL). Yoksa Unity'nin yerleşik yazı tipi.</summary>
        public static Font Font
        {
            get
            {
                if (font) return font;
                font = Resources.Load<Font>("Fonts/Nunito-Medium");
                if (!font) try { font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
                if (!font) try { font = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { }
                return font;
            }
        }
        /// <summary>Kalın gövde: Nunito Bold (yoksa gövde + sahte kalın).</summary>
        public static Font FontBold { get { if (!fontBold) fontBold = Resources.Load<Font>("Fonts/Nunito-Bold"); return fontBold; } }
        /// <summary>Başlık: Baloo 2 ExtraBold (web 3.40.2 ana menü başlığı ve toy tema başlıkları).</summary>
        public static Font FontTitle { get { if (!fontTitle) fontTitle = Resources.Load<Font>("Fonts/Baloo2-ExtraBold"); return fontTitle; } }

        /// <summary>Paket yazı tiplerinde olmayan birkaç işaretin karşılığı (kutucuk görünmesin).</summary>
        public static string Safe(string s) => string.IsNullOrEmpty(s) ? s : s.Replace("→", "›").Replace("★", "*").Replace("≈", "~").Replace("✓", "+").Replace("✕", "x").Replace("▶", "›").Replace("📦", "");

        static readonly System.Collections.Generic.Dictionary<string, Sprite> sprites = new System.Collections.Generic.Dictionary<string, Sprite>();
        /// <summary>Resources altındaki PNG'den sprite (Icons/&lt;ad&gt; ya da Items/&lt;ad&gt;). İçe aktarma ayarı gerektirmez.</summary>
        public static Sprite LoadSprite(string path)
        {
            if (sprites.TryGetValue(path, out var sp)) return sp;
            var tex = Resources.Load<Texture2D>(path);
            sp = tex ? UnityEngine.Sprite.Create(tex, new UnityEngine.Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100) : null;
            sprites[path] = sp;
            return sp;
        }
        /// <summary>Sabit boyutlu görsel; sprite yoksa null döner ve hiçbir şey eklenmez.</summary>
        public static Image Icon(Transform parent, string path, float size, Color? tint = null)
        {
            var sp = LoadSprite(path); if (!sp) return null;
            var img = Box("Icon", parent, tint ?? Color.white); img.sprite = sp; img.preserveAspect = true; img.raycastTarget = false;
            var le = img.gameObject.AddComponent<LayoutElement>(); le.minWidth = le.preferredWidth = size; le.minHeight = le.preferredHeight = size; le.flexibleWidth = 0;
            return img;
        }
        /// <summary>Ürün/mahsul görseli (web ProductIcon): Items/&lt;ürün&gt;.</summary>
        public static Image Item(Transform parent, string product, float size = 20) => Icon(parent, "Items/" + product, size);

        /// <summary>Düğmeye görsel ekler: solda (metin sağa kayar) ya da ortada (metin yoksa). tint: ikonlar beyaz PNG, boyanır.</summary>
        public static Image IconOn(Button b, string path, float size, bool tintToText = true)
        {
            var t = b.GetComponentInChildren<Text>();
            var ic = Icon(b.transform, path, size, tintToText && t ? t.color : Color.white);
            if (!ic) return null;
            UnityEngine.Object.Destroy(ic.GetComponent<LayoutElement>());
            var r = ic.rectTransform; r.sizeDelta = new Vector2(size, size);
            if (t && !string.IsNullOrEmpty(t.text))
            {
                r.anchorMin = r.anchorMax = new Vector2(0, 0.5f); r.anchoredPosition = new Vector2(8 + size / 2, 0);
                t.rectTransform.offsetMin = new Vector2(12 + size, 2);
            }
            else { r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f); r.anchoredPosition = Vector2.zero; }
            return ic;
        }

        /// <summary>Süzgeç çipi: açıkken eylem rengi. İsteğe bağlı ürün görseli.</summary>
        public static Button Chip(Transform parent, string text, bool on, UnityAction onClick, string item = null)
        {
            // satırdaki çipler genişliği eşit paylaşır (Unity'de düğme genişliği metinden gelmez); uzun ad iki satıra kırılır
            var b = Button(parent, text, onClick, on ? Action : Panel, on ? ActionText : Text, 12);
            b.GetComponent<LayoutElement>().flexibleWidth = 1;
            if (item != null) IconOn(b, "Items/" + item, 18, false);
            return b;
        }

        public static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        public static RectTransform Anchor(this RectTransform r, Vector2 min, Vector2 max, Vector2 offMin = default, Vector2 offMax = default)
        {
            r.anchorMin = min; r.anchorMax = max; r.offsetMin = offMin; r.offsetMax = offMax; return r;
        }

        public static Image Box(string name, Transform parent, Color c)
        {
            var r = Rect(name, parent); var img = r.gameObject.AddComponent<Image>(); img.color = c; return img;
        }

        public static Text Label(Transform parent, string text, int size = 15, Color? color = null, TextAnchor align = TextAnchor.MiddleLeft, FontStyle style = FontStyle.Normal)
        {
            if (Phone.On) size = Mathf.Max(size, 12); // telefonda okunur alt sınır
            var r = Rect("Text", parent);
            var t = r.gameObject.AddComponent<Text>();
            var bold = style == FontStyle.Bold && FontBold;
            t.font = bold ? FontBold : Font; t.text = Safe(text); t.fontSize = size; t.color = color ?? Text; t.alignment = align; t.fontStyle = bold ? FontStyle.Normal : style;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow; t.raycastTarget = false;
            return t;
        }

        public static Button Button(Transform parent, string text, UnityAction onClick, Color? bg = null, Color? fg = null, int size = 15, float minW = 44)
        {
            var img = Box("Btn", parent, bg ?? Primary).Round(9);
            var b = img.gameObject.AddComponent<Button>();
            var cb = b.colors; cb.pressedColor = new Color(0.8f, 0.8f, 0.8f); cb.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.6f); b.colors = cb;
            b.onClick.AddListener(() => Audio.Sfx.Play("tap"));
            b.onClick.AddListener(onClick);
            var le = img.gameObject.AddComponent<LayoutElement>(); le.minHeight = Touch; le.minWidth = minW; le.preferredHeight = Touch;
            var t = Label(img.transform, text, size, fg ?? PrimaryText, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.rectTransform.Anchor(Vector2.zero, Vector2.one, new Vector2(8, 2), new Vector2(-8, -2));
            return b;
        }

        public static void SetText(this Button b, string s) { var t = b.GetComponentInChildren<Text>(); if (t) t.text = Safe(s); }

        public static VerticalLayoutGroup VList(Transform t, float spacing = 6, int pad = 8)
        {
            var v = t.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = spacing; v.padding = new RectOffset(pad, pad, pad, pad);
            v.childControlWidth = true; v.childControlHeight = true; v.childForceExpandWidth = true; v.childForceExpandHeight = false;
            return v;
        }

        public static HorizontalLayoutGroup Row(Transform parent, float spacing = 6, string name = "Row")
        {
            var r = Rect(name, parent);
            var h = r.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = spacing; h.childControlWidth = true; h.childControlHeight = true; h.childForceExpandWidth = true; h.childForceExpandHeight = false;
            h.childAlignment = TextAnchor.MiddleLeft;
            return h;
        }

        /// <summary>Dikey kaydırılabilir liste; içerik Transform'u döner.</summary>
        public static RectTransform Scroll(Transform parent, out ScrollRect sr)
        {
            var root = Rect("Scroll", parent).Anchor(Vector2.zero, Vector2.one); // üst alana yayılmazsa 100×100 kalır
            sr = root.gameObject.AddComponent<ScrollRect>(); sr.horizontal = false; sr.movementType = ScrollRect.MovementType.Clamped; sr.scrollSensitivity = 30;
            var vp = Rect("Viewport", root).Anchor(Vector2.zero, Vector2.one);
            vp.gameObject.AddComponent<RectMask2D>(); var vimg = vp.gameObject.AddComponent<Image>(); vimg.color = new Color(0, 0, 0, 0.001f);
            var content = Rect("Content", vp);
            content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1); content.pivot = new Vector2(0.5f, 1); content.offsetMin = content.offsetMax = Vector2.zero;
            VList(content, 8, 8);
            var fit = content.gameObject.AddComponent<ContentSizeFitter>(); fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            sr.viewport = vp; sr.content = content;
            return content;
        }

        /// <summary>Kart (beyaz, yuvarlak köşeli, ince çerçeveli) + dikey düzen.</summary>
        public static RectTransform Card(Transform parent, Color? bg = null)
        {
            var img = Box("Card", parent, bg ?? CardBg).Round(12); Ring(img.transform, 12, Line);
            VList(img.transform, 5, 12);
            return img.rectTransform;
        }

        public static void Clear(Transform t) { for (var i = t.childCount - 1; i >= 0; i--) UnityEngine.Object.Destroy(t.GetChild(i).gameObject); }

        public static LayoutElement Size(this Component c, float minH = -1, float flexW = -1, float prefW = -1)
        {
            var le = c.GetComponent<LayoutElement>() ?? c.gameObject.AddComponent<LayoutElement>();
            if (minH >= 0) le.minHeight = minH; if (flexW >= 0) le.flexibleWidth = flexW; if (prefW >= 0) le.preferredWidth = prefW;
            return le;
        }
    }
}
