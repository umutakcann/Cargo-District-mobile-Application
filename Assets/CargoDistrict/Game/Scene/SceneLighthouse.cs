using UnityEngine;

namespace CargoDistrict.Game
{
    /// <summary>Deniz feneri ışığı: gece yanar ve döner. Işığın rengi ve gücü alt nesnedeki Light bileşenindedir.</summary>
    public class SceneLighthouse : MonoBehaviour
    {
        public Light Beam;
        public float DegreesPerSecond = 50;
        void Update()
        {
            if (!Beam) return;
            Beam.enabled = DayNight.Day < 0.35f;
            Beam.transform.Rotate(0, DegreesPerSecond * Time.deltaTime, 0, Space.World);
        }
    }
}
