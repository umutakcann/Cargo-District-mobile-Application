using UnityEngine;

namespace CargoDistrict.Game.UI
{
    /// <summary>
    /// Telefon ve tablet düzeni: arayüz büyüklüğü, çentik payı. Bilgisayarda hiçbir şeyi değiştirmez.
    /// Unity'de denemek için: Cargo District → Mobil → Telefon görünümünü dene.
    /// </summary>
    public static class Phone
    {
        /// <summary>Unity editöründe telefon düzenini açar (oyuna etkisi yok).</summary>
        public static bool Force;
        /// <summary>Editörde denenecek güvenli alan (0-1) ve arayüz yüksekliği.</summary>
        public static Rect ForcedSafe = new Rect(0, 0, 1, 1); public static float ForcedHeight = 450;

        public static bool On => Application.isMobilePlatform || Force;

        /// <summary>Çentik ve alt çizgi dışında kalan alan; ekranın 0-1 oranı olarak.</summary>
        public static Rect Safe
        {
            get
            {
                if (!Application.isMobilePlatform) return Force ? ForcedSafe : new Rect(0, 0, 1, 1);
                float w = Screen.width, h = Screen.height; if (w <= 0 || h <= 0) return new Rect(0, 0, 1, 1);
                var s = Screen.safeArea; return new Rect(s.x / w, s.y / h, s.width / w, s.height / h);
            }
        }

        /// <summary>Arayüzün birim yüksekliği. Ekranın gerçek boyundan hesaplanır: düğmeler her telefonda parmak büyüklüğünde kalır, tablette fazla irileşmez.</summary>
        public static float Height
        {
            get
            {
                if (!Application.isMobilePlatform) return ForcedHeight;
                var dpi = Screen.dpi; return dpi < 100 ? 450 : Mathf.Clamp(Screen.height * 160f / dpi * 1.1f, 440, 640);
            }
        }
    }
}
