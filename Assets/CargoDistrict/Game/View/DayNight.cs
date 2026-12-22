using UnityEngine;

namespace CargoDistrict.Game
{
    /// <summary>Güneş açısı ve ışık rengi oyun saatine göre (06:00 başlangıç, sim.Clock()). Gece tamamen kararmaz: oynanabilirlik önce.</summary>
    public class DayNight : MonoBehaviour
    {
        /// <summary>0 gece .. 1 gündüz</summary>
        public static float Day { get; private set; } = 1;

        [Tooltip("Kapalıysa hep gündüz")] public bool Enabled = true;
        [Tooltip("Aydınlanma başlangıcı ve bitişi (saat)")] public Vector2 Dawn = new Vector2(4.5f, 6.5f);
        [Tooltip("Kararma başlangıcı ve bitişi (saat)")] public Vector2 Dusk = new Vector2(19, 21);
        static float Smooth(float x, float a, float b) { var t = Mathf.Clamp01((x - a) / Mathf.Max(0.01f, b - a)); return t * t * (3 - 2 * t); }
        [Header("Güneş")]
        public float NightIntensity = 0.35f; public float DayIntensity = 0.78f;
        public float LowAngle = 12, HighAngle = 62, Direction = -40;
        public Color NightLight = new Color(0.561f, 0.659f, 1f), DawnLight = new Color(1f, 0.773f, 0.541f), DayLight = new Color(1f, 0.957f, 0.878f);
        [Header("Ortam ve gökyüzü")]
        public Color NightAmbient = new Color(0.204f, 0.251f, 0.369f); public Color DayAmbient = new Color(0.44f, 0.47f, 0.5f);
        public Color NightSky = new Color(0.110f, 0.165f, 0.267f), DaySky = new Color(0.624f, 0.827f, 0.910f);

        Light sun;

        void Awake()
        {
            sun = GetComponent<Light>();
            if (sun == null)
            {
                sun = gameObject.AddComponent<Light>();
                sun.type = LightType.Directional; sun.shadows = LightShadows.Soft; sun.shadowStrength = 0.55f;
            }
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        }

        void Update()
        {
            var gc = GameController.I; if (gc == null || gc.Sim == null) return;
            var ck = gc.Sim.Clock();
            var h = (float)(ck.Hour + ck.Minute / 60.0);
            Day = Enabled ? Smooth(h, Dawn.x, Dawn.y) * (1 - Smooth(h, Dusk.x, Dusk.y)) : 1; // web updateDaylight()
            transform.rotation = Quaternion.Euler(Mathf.Lerp(LowAngle, HighAngle, Day), Direction + (h - 12) * 8, 0);
            sun.intensity = Mathf.Lerp(NightIntensity, DayIntensity, Day);
            sun.color = Color.Lerp(NightLight, Color.Lerp(DawnLight, DayLight, Day), Mathf.Clamp01(Day * 2));
            RenderSettings.ambientLight = Color.Lerp(NightAmbient, DayAmbient, Day);
            var cam = Camera.main;
            if (cam) cam.backgroundColor = Color.Lerp(NightSky, DaySky, Day);
        }
    }
}