using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CargoDistrict.Game
{
    /// <summary>
    /// Durağan geometriyi renk başına tek ağda birleştirir (binlerce dekor = birkaç çizim çağrısı).
    /// Kutular, silindirler, koniler ve küreler eklenir; Build() renk başına bir alt nesne üretir.
    /// </summary>
    public class MeshBatch : IShapes
    {
        class Acc { public readonly List<Vector3> V = new List<Vector3>(); public readonly List<Vector3> N = new List<Vector3>(); public readonly List<int> I = new List<int>(); }
        readonly Dictionary<Color32, Acc> parts = new Dictionary<Color32, Acc>();

        Acc Get(Color c) { var k = (Color32)c; if (!parts.TryGetValue(k, out var a)) parts[k] = a = new Acc(); return a; }

        void Quad(Acc a, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 n)
        {
            var i = a.V.Count;
            a.V.Add(p0); a.V.Add(p1); a.V.Add(p2); a.V.Add(p3);
            a.N.Add(n); a.N.Add(n); a.N.Add(n); a.N.Add(n);
            a.I.Add(i); a.I.Add(i + 1); a.I.Add(i + 2); a.I.Add(i); a.I.Add(i + 2); a.I.Add(i + 3);
        }

        /// <summary>Merkez (dünya), boyut ve y ekseni etrafında dönüş (derece).</summary>
        public void Box(Vector3 center, Vector3 size, float yaw, Color c, bool bottom = false)
        {
            var a = Get(c); var q = Quaternion.Euler(0, yaw, 0); var h = size * 0.5f;
            Vector3 P(float x, float y, float z) => center + q * new Vector3(x * h.x, y * h.y, z * h.z);
            Vector3 D(Vector3 v) => q * v;
            Quad(a, P(-1, 1, -1), P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1), D(Vector3.up));
            Quad(a, P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), D(Vector3.forward));
            Quad(a, P(1, -1, -1), P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1), D(Vector3.back));
            Quad(a, P(1, -1, 1), P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), D(Vector3.right));
            Quad(a, P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1), D(Vector3.left));
            if (bottom) Quad(a, P(-1, -1, 1), P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), D(Vector3.down));
        }

        /// <summary>Dikey silindir veya koni (topR=0). y0 tabandır.</summary>
        public void Cyl(Vector3 basePos, float r0, float r1, float height, Color c, int seg = 8)
        {
            var a = Get(c);
            for (var s = 0; s < seg; s++)
            {
                float t0 = s * Mathf.PI * 2 / seg, t1 = (s + 1) * Mathf.PI * 2 / seg;
                var d0 = new Vector3(Mathf.Cos(t0), 0, Mathf.Sin(t0)); var d1 = new Vector3(Mathf.Cos(t1), 0, Mathf.Sin(t1));
                var n = ((d0 + d1) * 0.5f + Vector3.up * ((r0 - r1) / Mathf.Max(0.001f, height))).normalized;
                var i = a.V.Count;
                a.V.Add(basePos + d0 * r0); a.V.Add(basePos + d1 * r0); a.V.Add(basePos + d1 * r1 + Vector3.up * height); a.V.Add(basePos + d0 * r1 + Vector3.up * height);
                a.N.Add(n); a.N.Add(n); a.N.Add(n); a.N.Add(n);
                a.I.Add(i); a.I.Add(i + 3); a.I.Add(i + 2); a.I.Add(i); a.I.Add(i + 2); a.I.Add(i + 1);
                if (r1 > 0)
                {
                    var j = a.V.Count; var top = basePos + Vector3.up * height;
                    a.V.Add(top); a.V.Add(top + d1 * r1); a.V.Add(top + d0 * r1);
                    a.N.Add(Vector3.up); a.N.Add(Vector3.up); a.N.Add(Vector3.up);
                    a.I.Add(j); a.I.Add(j + 1); a.I.Add(j + 2);
                }
            }
        }

        /// <summary>Kaba küre (ağaç tacı).</summary>
        public void Ball(Vector3 center, float r, Color c)
        {
            Cyl(center + Vector3.down * r * 0.75f, r * 0.55f, r, r * 0.75f, c, 7);
            Cyl(center, r, 0, r * 0.95f, c, 7);
        }

        public bool Empty => parts.Count == 0;

        public GameObject Build(string name, Transform parent, bool shadows = true)
        {
            var root = new GameObject(name); root.transform.SetParent(parent, false);
            foreach (var kv in parts)
            {
                var a = kv.Value; if (a.V.Count == 0) continue;
                var mesh = new Mesh { name = name, indexFormat = a.V.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.SetVertices(a.V); mesh.SetNormals(a.N); mesh.SetTriangles(a.I, 0); mesh.RecalculateBounds();
                var go = new GameObject(name + "_" + ColorUtility.ToHtmlStringRGB(kv.Key));
                go.transform.SetParent(root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = Mats.Of(kv.Key);
                mr.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }
            return root;
        }

        /// <summary>Tek ağ, renk başına bir alt ağ (sahne kurulumunda prefab/ağ dosyası üretmek için).</summary>
        public Mesh ToMesh(string name, List<Color> colors)
        {
            var v = new List<Vector3>(); var nr = new List<Vector3>(); var subs = new List<int[]>();
            foreach (var kv in parts)
            {
                var o = v.Count; v.AddRange(kv.Value.V); nr.AddRange(kv.Value.N);
                subs.Add(kv.Value.I.ConvertAll(i => i + o).ToArray()); colors.Add(kv.Key);
            }
            var mesh = new Mesh { name = name, indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(v); mesh.SetNormals(nr); mesh.subMeshCount = subs.Count;
            for (var i = 0; i < subs.Count; i++) mesh.SetTriangles(subs[i], i);
            mesh.RecalculateBounds();
            return mesh;
        }

        public void Clear() => parts.Clear();
    }

    /// <summary>Harita koordinatı (x sağ, y aşağı) ↔ dünya (x sağ, z = −y). Web görünümüyle aynı yönelim.</summary>
    public static class Grid
    {
        public static Vector3 W(double x, double y, float h = 0) => new Vector3((float)x, h, -(float)y);
        public static Vector3 Tile(double x, double y, float h = 0) => W(x + 0.5, y + 0.5, h);
        public static (double x, double y) Map(Vector3 w) => (w.x, -w.z);
        /// <summary>Web'de rotation.y = r → burada yaw = −r (derece).</summary>
        public static float Yaw(double threeRot) => -(float)threeRot * Mathf.Rad2Deg;
        /// <summary>Simülasyon yönü atan2(dy, dx) → model +X ileri.</summary>
        public static float Heading(double h) => (float)h * Mathf.Rad2Deg;
    }
}
