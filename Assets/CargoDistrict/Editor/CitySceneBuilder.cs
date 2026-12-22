#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CargoDistrict.Game;
using CargoDistrict.Sim;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Grid = CargoDistrict.Game.Grid;
using SimCore = CargoDistrict.Sim.Sim;

namespace CargoDistrict.EditorTools
{
    /// <summary>
    /// Oyunun çevresini Main sahnesine gerçek, düzenlenebilir nesneler olarak kurar (zemin, deniz, kumsal, tekneler, fener, ağaçlar, dere, hazır binalar,
    /// kamera, güneş, oyun yöneticisi). Sahne bir kez kurulmuştur; bu menü yalnız baştan kurmak içindir ve elle yapılan düzenlemeleri siler.
    /// </summary>
    static class CitySceneBuilder
    {
        const string Root = "Assets/CargoDistrict", Out = Root + "/Sahne", ScenePath = "Assets/Scenes/Main.unity", ThemePath = Root + "/Resources/WorldTheme.asset";

        [MenuItem("Cargo District/Sahneyi baştan kur (düzenlemeler silinir)")]
        static void Menu()
        {
            if (!EditorUtility.DisplayDialog("Sahneyi baştan kur", "Main sahnesinde elle yaptığın bütün düzenlemeler silinir ve özgün çevre yeniden kurulur. Tema dosyası (renkler, prefablar) korunur.", "Baştan kur", "Vazgeç")) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BuildAll();
        }

        [MenuItem("Cargo District/Tema dosyasını seç (renkler, bina ve araç modelleri)")]
        static void SelectTheme() { Selection.activeObject = AssetDatabase.LoadAssetAtPath<WorldTheme>(ThemePath); EditorGUIUtility.PingObject(Selection.activeObject); }

        // ------------------------------------------------------------------ dosyalar
        static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();
        static readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();

        static void Folder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path).Replace('\\', '/'); Folder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        static Material Mat(Color c)
        {
            var hex = ColorUtility.ToHtmlStringRGB(c);
            if (mats.TryGetValue(hex, out var m) && m) return m;
            var path = $"{Out}/Malzemeler/renk_{hex}.mat";
            m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m)
            {
                m = NewMat(c, 0.1f);
                AssetDatabase.CreateAsset(m, path);
            }
            return mats[hex] = m;
        }

        static Material NamedMat(string name, Color c, float smooth)
        {
            var path = $"{Out}/Malzemeler/{name}.mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m) return m;
            m = NewMat(c, smooth);
            AssetDatabase.CreateAsset(m, path); return m;
        }

        /// <summary>Projenin kullandığı çizim hattına uygun malzeme (URP atanmışsa Lit, değilse yerleşik Standard).</summary>
        static Material NewMat(Color c, float smooth)
        {
            var m = new Material(Shader.Find(Mats.Urp ? "Universal Render Pipeline/Lit" : "Standard")) { enableInstancing = true };
            foreach (var k in new[] { "_BaseColor", "_Color" }) if (m.HasProperty(k)) m.SetColor(k, c);
            foreach (var k in new[] { "_Smoothness", "_Glossiness" }) if (m.HasProperty(k)) m.SetFloat(k, smooth);
            return m;
        }

        static Mesh SaveMesh(Mesh mesh, string name)
        {
            var path = $"{Out}/Aglar/{name}.asset"; mesh.name = name;
            var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (old) { EditorUtility.CopySerialized(mesh, old); return meshes[name] = old; }
            AssetDatabase.CreateAsset(mesh, path); return meshes[name] = mesh;
        }

        static GameObject Prefab(string name, Mesh mesh, IEnumerable<Color> colors)
        {
            var path = $"{Out}/Modeller/{name}.prefab";
            var go = new GameObject(name); go.AddComponent<MeshFilter>().sharedMesh = SaveMesh(mesh, name);
            go.AddComponent<MeshRenderer>().sharedMaterials = colors.Select(Mat).ToArray();
            var p = PrefabUtility.SaveAsPrefabAsset(go, path); UnityEngine.Object.DestroyImmediate(go); return p;
        }

        class ModelFile { public string name; public float[] vertices; public Part[] parts; public class Part { public string color; public int[] tris; } }

        static GameObject Model(string name)
        {
            var path = $"{Out}/Modeller/{name}.prefab"; var p = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (p) return p;
            var f = JsonConvert.DeserializeObject<ModelFile>(File.ReadAllText($"{Root}/Editor/ModelData/{name}.json"));
            var v = new Vector3[f.vertices.Length / 3]; for (var i = 0; i < v.Length; i++) v[i] = new Vector3(f.vertices[i * 3], f.vertices[i * 3 + 1], f.vertices[i * 3 + 2]);
            var mesh = new Mesh(); mesh.SetVertices(v); mesh.subMeshCount = f.parts.Length;
            for (var i = 0; i < f.parts.Length; i++) mesh.SetTriangles(f.parts[i].tris, i);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return Prefab(name, mesh, f.parts.Select(x => Mats.Hex(x.color)));
        }

        /// <summary>Biçimleri ayrı sahne nesnesi olarak kurar (her parça tek tek düzenlenebilir).</summary>
        class ObjectShapes : IShapes
        {
            readonly Transform parent; int n;
            public ObjectShapes(Transform p) { parent = p; }
            GameObject Part(string name, Mesh mesh, Color c)
            {
                var go = new GameObject($"{name} {++n}"); go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterial = Mat(c); return go;
            }
            public void Box(Vector3 center, Vector3 size, float yaw, Color c, bool bottom = false)
            {
                var go = Part("Kutu", Cube, c); go.transform.SetPositionAndRotation(center, Quaternion.Euler(0, yaw, 0)); go.transform.localScale = size;
            }
            public void Cyl(Vector3 basePos, float r0, float r1, float height, Color c, int seg = 8)
            {
                var ratio = Mathf.Round(r1 / Mathf.Max(0.001f, r0) * 20) / 20; var key = $"silindir_{seg}_{Mathf.RoundToInt(ratio * 100)}";
                if (!meshes.TryGetValue(key, out var m) || !m) { var mb = new MeshBatch(); mb.Cyl(Vector3.zero, 1, ratio, 1, Color.white, seg); m = SaveMesh(mb.ToMesh(key, new List<Color>()), key); }
                var go = Part(r1 <= 0 ? "Koni" : "Silindir", m, c); go.transform.position = basePos; go.transform.localScale = new Vector3(r0, height, r0);
            }
            public void Ball(Vector3 center, float r, Color c)
            {
                Cyl(center + Vector3.down * r * 0.75f, r * 0.55f, r, r * 0.75f, c, 7);
                Cyl(center, r, 0, r * 0.95f, c, 7);
            }
        }
        static Mesh cube; static Mesh Cube => cube ? cube : cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");

        static Transform Group(string name, Transform parent) { var go = new GameObject(name); go.transform.SetParent(parent, false); return go.transform; }

        static GameObject Place(GameObject prefab, Transform parent, string name, Vector3 pos, float yaw, float scale)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.name = name; go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0)); go.transform.localScale = Vector3.one * scale; return go;
        }

        static GameObject MeshObject(string name, Transform parent, Mesh mesh, params Material[] m)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterials = m; return go;
        }

        // ------------------------------------------------------------------ kıyı eğrisi (web src/render/coast.ts; e = −x)
        const float Quay = 6, Sea = 0.022f;
        static readonly (float dx, float y)[] Beach = { (-2.3f, -0.006f), (-1.5f, 0.03f), (-0.75f, 0.05f), (0.1f, -0.02f), (1.4f, -0.12f) };
        static float z0, z1; // rıhtım (harita y'si)
        static float Blend(float z) { var d = z < z0 ? z0 - z : z > z1 ? z - z1 : 0; var t = Mathf.Clamp01(d / 8); return t * t * (3 - 2 * t); }
        static float Offset(float z) => 2.6f * Mathf.Sin(0.081f * z + 1.3f) + 1.25f * Mathf.Sin(0.197f * z + 0.4f) + 0.45f * Mathf.Sin(0.53f * z + 2.1f);
        static float Shore(float z) => Quay + Blend(z) * Offset(z);

        /// <summary>Satır satır şerit ağ; her sütun aralığı ayrı alt ağdır, yüzler yukarı bakar.</summary>
        static Mesh Strip(float from, float to, float step, int cols, Func<float, int, Vector3> at)
        {
            var rows = Mathf.RoundToInt((to - from) / step) + 1; var v = new List<Vector3>(); var subs = Enumerable.Range(0, cols - 1).Select(_ => new List<int>()).ToArray();
            for (var r = 0; r < rows; r++) for (var c = 0; c < cols; c++) v.Add(at(from + r * step, c));
            for (var r = 0; r + 1 < rows; r++) for (var c = 0; c + 1 < cols; c++)
            {
                int a = r * cols + c, b = a + 1, d = a + cols, e = d + 1;
                void Tri(int i, int j, int k) { if (Vector3.Cross(v[j] - v[i], v[k] - v[i]).y < 0) (j, k) = (k, j); subs[c].Add(i); subs[c].Add(j); subs[c].Add(k); }
                Tri(a, b, d); Tri(b, e, d);
            }
            var m = new Mesh { indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 }; m.SetVertices(v); m.subMeshCount = cols - 1;
            for (var i = 0; i < subs.Length; i++) m.SetTriangles(subs[i], i);
            m.RecalculateNormals(); m.RecalculateBounds(); return m;
        }

        // ------------------------------------------------------------------ kurulum
        /// <summary>Komut satırı: -executeMethod CargoDistrict.EditorTools.CitySceneBuilder.BuildAll</summary>
        public static void BuildAll()
        {
            mats.Clear(); meshes.Clear();
            foreach (var f in new[] { Out, Out + "/Malzemeler", Out + "/Aglar", Out + "/Modeller", Root + "/Resources" }) Folder(f);
            World.SceneLayout = null;
            var sim = SimCore.NewMeadow(Balance.DEFAULT_SEED); var n = sim.Map.Size; var plot = sim.Map.Parcels.First(p => p.Starter);
            z0 = (float)plot.Y0 - 1; z1 = (float)plot.Y1 + 2;
            var rng = new System.Random(344);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Debug.Log("MODEL_OK " + CityModelImporter.ImportAll());
            Theme();
            Core();

            var env = new GameObject("ÇEVRE (düzenlenebilir)").transform; var cs = env.gameObject.AddComponent<CityScene>();
            cs.Seed = Balance.DEFAULT_SEED; cs.MapSize = n;
            var map = Group("Harita (boş kıyı)", env); var sur = Group("Dış çevre", env); cs.MapGroup = map; cs.Surroundings = sur;

            // ---- zemin, kumsal, deniz
            const float A = -130; var B = n + 130f;
            var grass = NamedMat("Cimen", Mats.Hex(0x7db24c), 0.05f); var water = NamedMat("Deniz", Mats.Hex(0x2f7fa8), 0.2f); var stream = NamedMat("Dere", Mats.Hex(0x3f8fb8), 0.2f);
            MeshObject("Çayır", sur, SaveMesh(Strip(A, B, 0.5f, 2, (z, c) => new Vector3(c == 0 ? -(Shore(z) + Beach[0].dx * Blend(z)) : n + 90, -0.01f, -z)), "Cayir"), grass);
            var tones = new[] { 0xb7c27a, 0xd9c592, 0xe6d6a6, 0xa99a72, 0x7d8a72 }.Select(h => Mats.Hex(h)).ToArray();
            MeshObject("Kumsal", sur, SaveMesh(Strip(A, B, 0.5f, 5, (z, c) => { var b = Blend(z); return new Vector3(-(Shore(z) + Beach[c].dx * b), b > 0.02f ? Mathf.Lerp(-0.03f, Beach[c].y, Mathf.Clamp01(b * 3)) : -0.03f, -z); }), "Kumsal"),
                Enumerable.Range(0, 4).Select(i => Mat(Color.Lerp(tones[i], tones[i + 1], 0.5f))).ToArray());
            MeshObject("Deniz", sur, SaveMesh(Strip(A, B, 0.5f, 2, (z, c) => new Vector3(c == 0 ? -(Shore(z) - 0.5f * Blend(z)) : -160, Sea, -z)), "Deniz"), water);

            // ---- kayalar ve fener
            var rock = AssetDatabase.LoadAssetAtPath<GameObject>($"{Out}/Modeller/kaya.prefab");
            if (!rock) { var mb = new MeshBatch(); mb.Ball(Vector3.up * 0.1f, 0.5f, Mats.Hex(0x9a978d)); var cl = new List<Color>(); rock = Prefab("kaya", mb.ToMesh("kaya", cl), cl); }
            var rocks = Group("Kayalar", sur); var heads = new List<float>();
            for (var z = A + 3; z < B - 3; z += 0.5f) if (Blend(z) >= 0.9f && Offset(z) > Offset(z - 0.5f) && Offset(z) >= Offset(z + 0.5f) && Offset(z) > 0.6f) heads.Add(z);
            void Rock(float e, float z, float s) { var go = Place(rock, rocks, "Kaya", new Vector3(-e, 0, -z), R(0, 360), s); go.transform.localScale = new Vector3(s, s * 0.62f, s * 0.88f); }
            foreach (var (z, dir) in new[] { (z0 - 0.6f, -1), (z1 + 0.6f, 1) }) for (var k = 0; k < 5; k++) Rock(Quay + 0.15f + k % 2 * 0.35f, z + dir * k * 0.7f, 0.42f + k * 37 % 5 * 0.06f);
            foreach (var h in heads) for (int k = 0, c = 5 + rng.Next(3); k < c; k++) { var z = h + R(-1.3f, 1.3f); Rock(Shore(z) - 0.2f + R(0, 1.1f), z, R(0.3f, 0.75f)); }
            var north = heads.Where(z => z < z0 - 10 && z > z0 - 40).OrderByDescending(Offset).Concat(heads.Where(z => z > z1 + 10).OrderByDescending(Offset)).First();
            var le = Shore(north) - 0.55f;
            var lh = Place(Model("lighthouse"), sur, "Deniz feneri", new Vector3(-le, 0.04f, -north), 0, 2.6f);
            var bm = new GameObject("Fener ışığı"); bm.transform.SetParent(lh.transform, false); bm.transform.localPosition = new Vector3(0, 0.86f, 0); bm.transform.localRotation = Quaternion.Euler(8, 0, 0);
            var bl = bm.AddComponent<Light>(); bl.type = LightType.Spot; bl.range = 28; bl.spotAngle = 22; bl.intensity = 2.5f; bl.color = Mats.Hex(0xfff1c4); bl.enabled = false;
            lh.AddComponent<SceneLighthouse>().Beam = bl;

            // ---- palmiyeler
            var palms = Group("Palmiyeler", sur); var pm = new[] { "palm_a", "palm_b", "palm_c" };
            for (var z = A + 2; z < B - 2; z += 1)
            {
                if (Blend(z) < 0.95f || Mathf.Abs(z - north) < 2.5f || Mathf.Sin(z * 0.23f + 0.7f) + Mathf.Sin(z * 0.071f) < 0.15f || R(0, 1) < 0.35f) continue;
                var pz = z + R(-0.3f, 0.3f); Place(Model(pm[rng.Next(3)]), palms, "Palmiye", new Vector3(-(Shore(pz) - 1.25f - R(0, 0.9f)), 0.03f, -pz), R(0, 360), R(1.1f, 1.7f));
            }

            // ---- rıhtım
            var q = Group("Rıhtım", sur); float cz = (z0 + z1) / 2, H = z1 - z0; var qs = new ObjectShapes(q);
            qs.Box(new Vector3(-(Quay - 0.05f), 0, -cz), new Vector3(0.14f, 0.16f, H), 0, Mats.Hex(0xd2c7ae));
            qs.Box(new Vector3(-(Quay - 0.05f) / 2, 0.006f, -cz), new Vector3(Quay - 0.07f, 0.012f, H), 0, Mats.Hex(0xddd2b8));
            for (var z = z0 + 1; z < z1; z += 2.2f) qs.Cyl(new Vector3(-Quay + 0.3f, 0, -z), 0.07f, 0.06f, 0.16f, Mats.Hex(0x2b3a44), 6);
            for (var z = z0 + 2; z < z1 - 1; z += 4) Place(Model("lamp"), q, "Rıhtım lambası", new Vector3(-Quay + 0.55f, 0.01f, -z), 0, 0.55f);
            var body = new[] { 0xf7f2e6, 0xf3e0c2, 0xf0d2b0, 0xeaf0f2 }; var idx = 0;
            for (var z = z0 + 1.2f; z < z1 - 1; z += 2.1f)
            {
                if (Mathf.Abs(z - cz) < 5) continue;
                var ho = Group("Sahil evi " + ++idx, q); ho.position = new Vector3(-1.25f, 0, -z); var hs = new ObjectShapes(ho); var fl = 1 + idx % 2; var hh = 0.62f * fl; var col = Mats.Hex(body[idx % 4]);
                hs.Box(ho.position + Vector3.up * (hh / 2 + 0.01f), new Vector3(1.3f, hh, 1.4f), 0, col);
                hs.Box(ho.position + Vector3.up * (hh + 0.05f), new Vector3(1.42f, 0.09f, 1.52f), 0, Mats.Hex(0xb4553b));
                hs.Box(ho.position + Vector3.up * (hh + 0.13f), new Vector3(0.9f, 0.09f, 1.3f), 0, Mats.Hex(0xc4623f));
                hs.Box(ho.position + new Vector3(-0.66f, 0.2f, 0), new Vector3(0.03f, 0.36f, 0.22f), 0, Mats.Hex(0x2f6f9f));
                for (var f = 0; f < fl; f++) foreach (var s in new[] { -0.42f, 0.42f }) hs.Box(ho.position + new Vector3(-0.66f, 0.38f + f * 0.62f, s), new Vector3(0.03f, 0.2f, 0.18f), 0, Mats.Hex(0x9ac7d8));
            }
            void Prop(string m, string name, float x, float y, float z, float rot, float s) => Place(Model(m), q, name, new Vector3(x, y + 0.012f, -(cz + z)), Grid.Yaw(rot), s);
            Prop("container_a", "Konteyner", -3.6f, 0, 1.4f, 0, 1.1f); Prop("container_b", "Konteyner", -3.6f, 0, 2.8f, 0, 1.1f); Prop("container_b", "Konteyner (üst)", -3.6f, 0.42f, 2.1f, 0, 1.1f);
            Prop("pallet", "Palet", -2.4f, 0, 0.2f, 0.2f, 0.6f); Prop("pallet", "Palet", -2, 0, 0.9f, 1.3f, 0.6f);
            Prop("crate", "Sandık", -2.4f, 0.08f, 0.2f, 0.2f, 0.35f); Prop("crate", "Sandık", -4.6f, 0, -0.6f, 0.6f, 0.4f); Prop("crate", "Sandık", -4.4f, 0, -1.1f, 0.1f, 0.35f);
            var cr = Group("Vinç", q); cr.position = new Vector3(-Quay + 0.55f, 0, -(cz + 2.1f)); var crs = new ObjectShapes(cr); var yel = Mats.Hex(0xe2b33a);
            foreach (var (lx, lz) in new[] { (-0.35f, -0.35f), (0.35f, -0.35f), (-0.35f, 0.35f), (0.35f, 0.35f) }) crs.Box(cr.position + new Vector3(lx, 1, lz), new Vector3(0.09f, 2, 0.09f), 0, yel);
            crs.Box(cr.position + new Vector3(-1.3f, 2.05f, 0), new Vector3(3.6f, 0.14f, 0.22f), 0, yel);

            // ---- tekneler (web coast.ts rotaları)
            var boats = Group("Tekneler", sur); var span = B - A;
            void Boat(string model, string name, float len, float speed, bool loop, float start, IEnumerable<(float e, float z)> pts)
            {
                var g = Group(name, boats); var y = Sea - len * 0.04f; var list = pts.ToList();
                var route = Group("Rota", g); var k = 0; foreach (var (e, z) in list) { var p = Group("Nokta " + ++k, route); p.position = new Vector3(-e, 0, -z); }
                var at = Mathf.Clamp(Mathf.FloorToInt(start * (loop ? list.Count : list.Count - 1)), 0, list.Count - 1); var nx = list[(at + 1) % list.Count];
                var go = Place(Model(model), g, name + " (model)", new Vector3(-list[at].e, y, -list[at].z), Mathf.Atan2(nx.z - list[at].z, -(nx.e - list[at].e)) * Mathf.Rad2Deg, len);
                var b = go.AddComponent<SceneBoat>(); b.Route = route; b.Speed = speed; b.Loop = loop; b.StartAt = start; b.Bob = 0.006f * len;
            }
            IEnumerable<(float, float)> Line(float e, bool down) { for (var i = 0; i <= 14; i++) { var z = down ? A + span * i / 14 : B - span * i / 14; yield return (e + Mathf.Sin(z * 0.02f) * 1.5f, z); } }
            IEnumerable<(float, float)> Ring(float e, float z, float re, float rz, int dir) { for (var i = 0; i < 12; i++) { var a = dir * i * Mathf.PI * 2 / 12; yield return (e + Mathf.Cos(a) * re, z + Mathf.Sin(a) * rz); } }
            Boat("container_ship", "Konteyner gemisi", 7.5f, 0.55f, false, (cz - 22 - A) / span, Line(Quay + 17, true));
            Boat("ship_cargo", "Kargo gemisi", 4.2f, 0.8f, false, (B - cz - 34) / span, Line(Quay + 25, false));
            Boat("boat_tug", "Römorkör", 0.9f, 0.7f, true, 0.1f, Ring(Quay + 6.5f, cz, 3.2f, H / 2 + 3, 1));
            var sx = Mathf.Max(Quay, Shore(north)) + 9.5f;
            Boat("boat_sail", "Yelkenli", 1.1f, 0.42f, true, 0.2f, Ring(sx, north, 5, 7, -1));
            Boat("boat_fishing", "Balıkçı teknesi", 0.75f, 0.2f, true, 0, Ring(Quay + 7, z1 + 16, 2.5f, 4, 1));
            Place(Model("boat_fishing"), boats, "Demirli balıkçı", new Vector3(-Quay - 0.85f, Sea - 0.02f, -(z0 + 2.5f)), -90, 0.75f);
            Place(Model("boat_fishing"), boats, "Demirli balıkçı", new Vector3(-Quay - 0.85f, Sea - 0.02f, -(z1 - 3)), 90, 0.7f);
            Place(Model("boat_sail"), boats, "Demirli yelkenli", new Vector3(-Quay - 1.35f, Sea - 0.02f, -(cz + 4.5f)), -90, 0.9f);
            Place(Model("ship_cargo"), boats, "Liman gemisi (liman açılınca)", new Vector3(-Quay - 2.05f, Sea - 0.03f, -(cz - 3.2f)), -90, 5.6f).AddComponent<ScenePortShip>();

            // ---- ağaçlar
            var trees = new Dictionary<string, GameObject>();
            GameObject TreeModel(int color, int variant)
            {
                var key = $"agac_{variant}_{color:x6}"; if (trees.TryGetValue(key, out var p)) return p;
                p = AssetDatabase.LoadAssetAtPath<GameObject>($"{Out}/Modeller/{key}.prefab");
                if (!p)
                {
                    var mb = new MeshBatch(); var c = Mats.Hex(color); var trunk = Mats.Hex(0x6f5546); // birim yükseklik 1
                    if (variant == 1) { mb.Cyl(Vector3.zero, 0.05f, 0.045f, 0.25f, trunk, 5); mb.Cyl(Vector3.up * 0.18f, 0.32f, 0.1f, 0.36f, c, 8); mb.Cyl(Vector3.up * 0.42f, 0.25f, 0.06f, 0.32f, c, 8); mb.Cyl(Vector3.up * 0.66f, 0.17f, 0, 0.34f, c, 8); }
                    else if (variant == 2) { mb.Cyl(Vector3.zero, 0.05f, 0.04f, 0.45f, trunk, 5); mb.Ball(Vector3.up * 0.6f, 0.27f, c); mb.Ball(new Vector3(0.05f, 0.8f, 0.03f), 0.2f, c); }
                    else { mb.Cyl(Vector3.zero, 0.055f, 0.045f, 0.4f, trunk, 5); mb.Ball(Vector3.up * 0.6f, 0.36f, c); mb.Ball(new Vector3(0.16f, 0.52f, 0.1f), 0.22f, c); mb.Ball(new Vector3(-0.14f, 0.56f, -0.12f), 0.24f, c); }
                    var cl = new List<Color>(); p = Prefab(key, mb.ToMesh(key, cl), cl);
                }
                return trees[key] = p;
            }
            var tg = Group("Ağaçlar", map); var ti = 0;
            foreach (var d in sim.Map.Decor)
                Place(TreeModel((int)d.Color, (int)(d.Variant ?? 0)), tg, "Ağaç " + ++ti, Grid.W(d.X, d.Y, -0.01f), Grid.Yaw(d.Rot), (float)d.Height * 1.15f).AddComponent<SceneDecor>();
            var og = Group("Dış ağaçlar", sur); var cols = new[] { 0x488b49, 0x356d43, 0x73a747, 0x548f38 };
            var canal = (int)sim.Map.Bridge.X;
            for (var k = 0; k < 520; k++)
            {
                float x = R(-3, n + 38), y = R(-38, n + 38); if (x > -1 && x < n + 1 && y > -1 && y < n + 1) continue;
                if (-x > Shore(y) - 3.2f || (x < 0.5f && y > z0 - 1 && y < z1 + 1) || Mathf.Abs(x - canal - 1) < 4 || Mathf.Sin(x * .16f + y * .11f) + Mathf.Cos(y * .19f - x * .08f) < 0.1f) continue;
                Place(TreeModel(cols[rng.Next(4)], rng.Next(3)), og, "Ağaç", Grid.W(x, y, -0.01f), R(0, 360), R(0.7f, 1.5f));
            }

            // ---- dere: kare kare
            var wg = Group("Dere (kare kare su)", map); var ends = Group("Dere (harita dışı)", map);
            for (var y = 0; y < n; y++) for (var x = 0; x < n; x++)
            {
                if (sim.Map.Tiles[y * n + x] != "water") continue;
                var go = MeshObject($"Su {x},{y}", wg, Cube, stream); go.transform.position = Grid.Tile(x, y, -0.015f); go.transform.localScale = new Vector3(1, 0.03f, 1); go.AddComponent<SceneWater>();
                if (y != 0 && y != n - 1) continue;
                var ex = MeshObject("Dere devamı", ends, Cube, stream); ex.transform.position = Grid.W(x + 0.5, y == 0 ? -65 : n + 65, -0.015f); ex.transform.localScale = new Vector3(1, 0.03f, 130);
            }

            // ---- hazır binalar
            var bg = Group("Hazır binalar", map);
            foreach (var b in sim.State.Buildings)
            {
                var t = Group($"{TrName(b.Kind)} · {b.Id}", bg); t.position = Grid.W(b.X + b.W / 2, b.Y + b.H / 2);
                var sb = t.gameObject.AddComponent<SceneBuilding>(); sb.Id = b.Id; sb.Kind = b.Kind; sb.Size = new Vector2Int((int)b.W, (int)b.H);
                var model = CityModels.Load(CityModels.NameOf(sim.Map, b));
                if (model) { Place(model, t, "Model", t.position, CityModels.Yaw(b), 1); sb.GrownModel = b.Growth != null; }
                else { Debug.LogWarning("Model yok, kutu kullanıldı: " + CityModels.NameOf(sim.Map, b)); BuildingView.Add(new ObjectShapes(t), sim, b); }
            }

            EditorSceneManager.MarkSceneDirty(scene); AssetDatabase.SaveAssets();
            if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new Exception("Sahne kaydedilemedi: " + ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log($"CITY_SCENE_OK ağaç={ti} su={wg.childCount} bina={bg.childCount} dışağaç={og.childCount} palmiye={palms.childCount} kaya={rocks.childCount} tekne={boats.childCount}");
        }

        static string TrName(string kind) => kind switch
        {
            "farm" => "Çiftlik", "processor" => "İşleme tesisi", "factory" => "Fabrika", "market" => "Market", "mall" => "AVM", "hotel" => "Otel", "depot" => "Depo", "materials" => "Malzeme deposu",
            "house" => "Ev", "school" => "Okul", "clinic" => "Klinik", "bridge" => "Köprü", _ => kind,
        };

        static void Theme()
        {
            var th = AssetDatabase.LoadAssetAtPath<WorldTheme>(ThemePath); var isNew = !th;
            if (isNew) th = ScriptableObject.CreateInstance<WorldTheme>();
            foreach (var k in Balance.BUSINESS_DEFS.Keys.Concat(CityConfig.BUILDS.Values.Select(d => d.Kind)).Concat(new[] { "house", "bridge", "site" }).Distinct())
                if (th.Look(k) == null) { var (b, r, h) = Pal.DefaultBuilding(k); th.Buildings.Add(new WorldTheme.BuildingLook { Kind = k, Body = b, Roof = r, Height = h }); }
            foreach (var v in Balance.VEHICLE_IDS) if (th.Vehicle(v) == null) th.Vehicles.Add(new WorldTheme.VehicleLook { Type = v, Body = Pal.DefaultVehicle(v) });
            foreach (var v in th.Vehicles) if (!v.Prefab) v.Prefab = CityModels.Load("arac_" + v.Type);
            if (!th.TrafficLight) th.TrafficLight = Model("traffic_light");
            if (!th.StopSign) th.StopSign = Model("stop_sign");
            if (isNew) AssetDatabase.CreateAsset(th, ThemePath); else EditorUtility.SetDirty(th);
        }

        static void Core()
        {
            var gm = new GameObject("OYUN"); gm.AddComponent<GameController>(); gm.AddComponent<Game.UI.UiRoot>(); gm.AddComponent<ToolController>();
            var cam = new GameObject("Kamera") { tag = "MainCamera" }; var c = cam.AddComponent<Camera>(); cam.AddComponent<AudioListener>(); cam.AddComponent<CameraRig>();
            c.fieldOfView = 40; c.nearClipPlane = 0.3f; c.farClipPlane = 600; c.clearFlags = CameraClearFlags.SolidColor; c.backgroundColor = Mats.Hex(0x9fd3e8);
            cam.transform.SetPositionAndRotation(new Vector3(-8, 26, -58), Quaternion.Euler(48, 35, 0));
            var sun = new GameObject("Güneş"); var l = sun.AddComponent<Light>(); l.type = LightType.Directional; l.shadows = LightShadows.Soft; l.shadowStrength = 0.55f; l.shadowBias = 0.12f; l.shadowNormalBias = 0.8f; l.intensity = 0.78f; l.color = Mats.Hex(0xfff4e0);
            sun.transform.rotation = Quaternion.Euler(50, -40, 0); sun.AddComponent<DayNight>();
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.44f, 0.47f, 0.5f);
            new GameObject("Şehir (oyun sırasında kurulur)").AddComponent<WorldView>();
            new GameObject("Araçlar (oyun sırasında kurulur)").AddComponent<VehicleView>();
        }
    }
}
#endif
