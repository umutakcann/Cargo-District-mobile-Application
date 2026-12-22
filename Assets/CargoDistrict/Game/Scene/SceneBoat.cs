using UnityEngine;

namespace CargoDistrict.Game
{
    /// <summary>
    /// Rotasında yüzen tekne. Rota, "Rota" nesnesinin alt noktalarıdır: noktaları sahnede taşı, çoğalt ya da sil.
    /// Tekne her zaman gittiği yöne bakar (model önü +X); geri geri gitmez.
    /// </summary>
    public class SceneBoat : MonoBehaviour
    {
        [Tooltip("Alt nesneleri rota noktalarıdır.")] public Transform Route;
        [Tooltip("Birim/saniye")] public float Speed = 0.6f;
        [Tooltip("Açık: son noktadan ilk noktaya döner (tur). Kapalı: sona varınca baştan başlar (uzak gemiler).")] public bool Loop = true;
        [Tooltip("Başlangıç yeri: rotanın 0..1 oranı")] [Range(0, 1)] public float StartAt;
        [Tooltip("Modelin önü +X değilse düzeltme açısı")] public float ModelYaw;
        public float Bob = 0.006f;

        float dist, length, baseY; bool ready;

        void Start() { baseY = transform.position.y; length = Length(); dist = StartAt * length; ready = length > 0.01f; Place(0); }

        void Update()
        {
            if (!ready) return;
            var gc = GameController.I;
            if (gc == null || gc.SimRunning || gc.PauseReasons.Contains("menu")) dist = Mathf.Repeat(dist + Speed * Time.deltaTime, length);
            Place(Time.deltaTime);
        }

        int Count => Route ? Route.childCount : 0;
        int Segments => Count < 2 ? 0 : Loop ? Count : Count - 1;
        Vector3 P(int i) => Loop ? Route.GetChild((i % Count + Count) % Count).position : Route.GetChild(Mathf.Clamp(i, 0, Count - 1)).position;

        /// <summary>Noktalardan yumuşak geçen eğri (Catmull-Rom).</summary>
        Vector3 Eval(int s, float t)
        {
            Vector3 a = P(s - 1), b = P(s), c = P(s + 1), d = P(s + 2);
            return 0.5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t);
        }

        const int Sub = 12;
        float Length()
        {
            float L = 0; var n = Segments * Sub; if (n == 0) return 0;
            var p = Eval(0, 0);
            for (var i = 1; i <= n; i++) { var q = At(i); L += Vector3.Distance(p, q); p = q; }
            return L;
        }
        Vector3 At(int i) => i >= Segments * Sub ? Eval(Segments - 1, 1) : Eval(i / Sub, i % Sub / (float)Sub);

        void Place(float dt)
        {
            if (!ready) return;
            float left = dist; var p = At(0); Vector3 q = p;
            for (var i = 1; i <= Segments * Sub; i++)
            {
                q = At(i); var d = Vector3.Distance(p, q);
                if (left <= d || i == Segments * Sub) { var dir = q - p; Set(Vector3.Lerp(p, q, d > 0 ? left / d : 0), dir, dt); return; }
                left -= d; p = q;
            }
        }

        void Set(Vector3 pos, Vector3 dir, float dt)
        {
            var t = Time.time; pos.y = baseY + Mathf.Sin(t * 1.3f + pos.x) * Bob;
            transform.position = pos;
            if (dir.sqrMagnitude < 1e-8f) return;
            // +X ekseni gidiş yönüne: yaw = atan2(-z, x)
            var yaw = Mathf.Atan2(-dir.z, dir.x) * Mathf.Rad2Deg + ModelYaw;
            var want = Quaternion.Euler(Mathf.Sin(t * 0.9f + pos.z) * 2f, yaw, Mathf.Sin(t * 1.1f + pos.x) * 1.1f);
            transform.rotation = dt <= 0 ? want : Quaternion.Slerp(transform.rotation, want, 1 - Mathf.Exp(-6 * dt));
        }

        void OnDrawGizmosSelected()
        {
            if (Segments == 0) return;
            Gizmos.color = Color.cyan; var p = At(0);
            for (var i = 1; i <= Segments * Sub; i++) { var q = At(i); Gizmos.DrawLine(p, q); p = q; }
            foreach (Transform c in Route) Gizmos.DrawSphere(c.position, 0.25f);
        }
    }
}
