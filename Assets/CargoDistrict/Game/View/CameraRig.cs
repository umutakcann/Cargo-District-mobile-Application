using System;
using System.Collections.Generic;
using UnityEngine;

namespace CargoDistrict.Game
{
    /// <summary>
    /// Yörünge kamera + jestler. Tek parmak/sol tuş sürükleme: kaydırma (araç etkin bir sürükleme aracıysa ona gider).
    /// İki parmak: sıkıştır = yakınlaş, döndür = yaw. Sağ tuş: döndür, teker: yakınlaş. Dokunup bırakma = seçim (Tapped).
    /// Sınırlar haritaya göre; web src/render/camera.ts mantığına yakın.
    /// </summary>
    public class CameraRig : MonoBehaviour
    {
        public Camera Cam { get; private set; }
        public Vector3 Target;
        public float Yaw = 35, Pitch = 52, Distance = 26;
        public float MinDist = 7, MaxDist = 70;
        public float MapSize = 72;
        [Tooltip("Şehir açılırken kamera uzaklığı: depo varken / henüz yokken")] public float StartDistance = 22, StartDistanceNoDepot = 26;

        /// <summary>Bir araç tek parmak sürüklemeyi alıyorsa (yol çizme) true döner.</summary>
        public Func<bool> ToolCapturesDrag = () => false;
        public event Action<Vector3, Vector2> Tapped;
        public event Action<Vector3> DragBegan, DragMoved, DragEnded;

        const float TapPx = 14;
        readonly Dictionary<int, Vector2> start = new Dictionary<int, Vector2>();
        readonly Dictionary<int, Vector2> last = new Dictionary<int, Vector2>();
        readonly HashSet<int> fromUI = new HashSet<int>();
        bool dragging, toolDrag, multi;
        Vector2 lastMouse;
        Func<Vector3?> followFn;

        void Awake()
        {
            Cam = GetComponent<Camera>();
            if (Cam != null) return; // sahnedeki kameranın ayarları (FOV, uzaklık, arka plan) korunur
            Cam = gameObject.AddComponent<Camera>();
            Cam.fieldOfView = 40; Cam.nearClipPlane = 0.3f; Cam.farClipPlane = 600;
            Cam.clearFlags = CameraClearFlags.SolidColor; Cam.backgroundColor = Mats.Hex(0x9fd3e8);
        }

        public void Frame(Vector3 target, float dist) { Target = target; Distance = dist; Apply(); }
        public void Follow(Func<Vector3?> f) { followFn = f; }
        public bool Following => followFn != null;

        public bool Ground(Vector2 screen, out Vector3 hit)
        {
            var ray = Cam.ScreenPointToRay(screen);
            var plane = new Plane(Vector3.up, Vector3.zero);
            if (plane.Raycast(ray, out var t)) { hit = ray.GetPoint(t); return true; }
            hit = default; return false;
        }

        void Update()
        {
            var pts = PointerInput.Read();
            foreach (var p in pts)
            {
                if (p.Began) { start[p.Id] = p.Pos; last[p.Id] = p.Pos; if (PointerInput.OverUI(p.Pos)) fromUI.Add(p.Id); else fromUI.Remove(p.Id); }
            }
            var active = pts.FindAll(p => !fromUI.Contains(p.Id) && last.ContainsKey(p.Id));
            if (active.Count >= 2)
            {
                multi = true;
                if (toolDrag) { toolDrag = false; DragEnded?.Invoke(Target); }
                followFn = null;
                var a = active[0]; var b = active[1];
                var d = Vector2.Distance(a.Pos, b.Pos); var ang = Mathf.Atan2(b.Pos.y - a.Pos.y, b.Pos.x - a.Pos.x) * Mathf.Rad2Deg;
                var la = last[a.Id]; var lb = last[b.Id];
                var pd = Vector2.Distance(la, lb); var pa = Mathf.Atan2(lb.y - la.y, lb.x - la.x) * Mathf.Rad2Deg;
                if (pd > 1) Distance = Mathf.Clamp(Distance * pd / Mathf.Max(1, d), MinDist, MaxDist);
                Yaw += Mathf.DeltaAngle(pa, ang);
                // iki parmağın ortası da kaydırır
                PanScreen((la + lb) / 2, (a.Pos + b.Pos) / 2);
            }
            else if (active.Count == 1)
            {
                var p = active[0];
                if (!multi)
                {
                    var moved = Vector2.Distance(p.Pos, start[p.Id]) > (UI.Phone.On ? TapPx * Mathf.Max(1, Screen.dpi / 160f) : Mathf.Min(TapPx * Screen.dpi / 160f, TapPx * 2)); // parmak titremesi kaydırma sayılmaz
                    if (!dragging && moved)
                    {
                        dragging = true;
                        if (ToolCapturesDrag() && Ground(start[p.Id], out var g0)) { toolDrag = true; DragBegan?.Invoke(g0); }
                        else followFn = null;
                    }
                    if (dragging)
                    {
                        if (toolDrag) { if (Ground(p.Pos, out var g)) DragMoved?.Invoke(g); }
                        else PanScreen(last[p.Id], p.Pos);
                    }
                    if (p.Ended)
                    {
                        if (toolDrag) { if (Ground(p.Pos, out var g)) DragEnded?.Invoke(g); }
                        else if (!dragging && Ground(p.Pos, out var tap)) Tapped?.Invoke(tap, p.Pos);
                    }
                }
            }
            foreach (var p in pts) last[p.Id] = p.Pos;
            foreach (var p in pts) if (p.Ended) { last.Remove(p.Id); start.Remove(p.Id); fromUI.Remove(p.Id); }
            if (pts.Count == 0 || pts.TrueForAll(p => p.Ended)) { dragging = false; toolDrag = false; if (pts.Count == 0) multi = false; }

            // fare: sağ tuş döndürür, teker yakınlaştırır
            var mp = PointerInput.MousePos;
            if (PointerInput.RightHeld) { var dx = mp.x - lastMouse.x; var dy = mp.y - lastMouse.y; Yaw += dx * 0.3f; Pitch = Mathf.Clamp(Pitch - dy * 0.2f, 30, 80); }
            lastMouse = mp;
            var sc = PointerInput.Scroll;
            if (Mathf.Abs(sc) > 0.01f && !PointerInput.OverUI(mp)) Distance = Mathf.Clamp(Distance * Mathf.Pow(0.88f, sc), MinDist, MaxDist);

            if (followFn != null) { var f = followFn(); if (f.HasValue) Target = Vector3.Lerp(Target, new Vector3(f.Value.x, 0, f.Value.z), 0.15f); else followFn = null; }
            Apply();
        }

        void PanScreen(Vector2 from, Vector2 to)
        {
            if (Ground(from, out var a) && Ground(to, out var b)) Target += a - b;
        }

        void Apply()
        {
            Target.x = Mathf.Clamp(Target.x, -30, MapSize + 12);
            Target.z = Mathf.Clamp(Target.z, -MapSize - 12, 12);
            var rot = Quaternion.Euler(Pitch, Yaw, 0);
            transform.position = Target + rot * new Vector3(0, 0, -Distance);
            transform.rotation = rot;
        }
    }
}
