#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CargoDistrict.Game;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;

namespace CargoDistrict.EditorTools
{
    /// <summary>
    /// Editor/ModelData/Sehir/*.json (web'in ürettiği bina ve araçlar; tools/unity-scene-models.mjs) → Resources/Modeller/*.prefab.
    /// Var olan prefablara dokunmaz: senin düzenlemelerin korunur. Bir modeli özgün haline döndürmek için prefabını silip menüyü çalıştır.
    /// </summary>
    static class CityModelImporter
    {
        const string Root = "Assets/CargoDistrict", Src = Root + "/Editor/ModelData/Sehir", Out = Root + "/Sahne", Dest = Root + "/Resources/Modeller";

        class ModelFile { public string name; public float[] vertices, normals, uvs; public Part[] parts; }
        class Part { public string color, tex, emissive; public bool cutout; public float smooth, metal; public int[] tris; }

        [MenuItem("Cargo District/Eksik bina ve araç modellerini oluştur")]
        static void Menu() { var n = ImportAll(); EditorUtility.DisplayDialog("Modeller", n + " model oluşturuldu.", "Tamam"); }

        static void Folder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path).Replace('\\', '/'); Folder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        public static int ImportAll()
        {
            if (!Directory.Exists(Src)) return 0;
            foreach (var f in new[] { Out + "/Malzemeler", Out + "/Aglar/Sehir", Dest }) Folder(f);
            var todo = Directory.GetFiles(Src, "*.json").Select(Path.GetFileNameWithoutExtension).Where(n => !File.Exists($"{Dest}/{n}.prefab")).ToList();
            if (todo.Count == 0) return 0;
            // dokular Editor klasöründe kalırsa oyun derlemesine girmez
            foreach (var png in Directory.GetFiles(Src, "*.png"))
            {
                var to = $"{Out}/Malzemeler/{Path.GetFileName(png)}";
                if (!File.Exists(to)) { File.Copy(png, to); AssetDatabase.ImportAsset(to); }
            }
            var mats = new Dictionary<string, Material>();
            AssetDatabase.StartAssetEditing();
            try { foreach (var n in todo) Import(n, mats); }
            finally { AssetDatabase.StopAssetEditing(); }
            AssetDatabase.SaveAssets();
            return todo.Count;
        }

        /// <summary>Ağları yeniden üretir; prefablar ve malzemeler olduğu gibi kalır.</summary>
        [MenuItem("Cargo District/Bina modellerini arsaya sığdır")]
        public static void RefitMeshes()
        {
            var n = 0;
            foreach (var name in Directory.GetFiles(Src, "*.json").Select(Path.GetFileNameWithoutExtension))
                if (File.Exists($"{Out}/Aglar/Sehir/{name}.asset")) { BuildMesh(name, out _); n++; }
            AssetDatabase.SaveAssets(); Debug.Log("FIT_OK " + n);
        }

        /// <summary>
        /// Yol kaldırımı komşu kareye 0,09 taşar. Bina, bahçe ve tabelalar arsa kenarından 0,1 içeride biter; yalnız kapı önündeki giriş yolu yola kadar uzanır.
        /// Zemindeki renkli çerçeve olduğu gibi kalır (yol onun üstüne çizilir).
        /// </summary>
        static void Fit(ModelFile f)
        {
            var m = System.Text.RegularExpressions.Regex.Match(f.name, @"_(\d)x(\d)"); if (!m.Success) return;
            const float inset = 0.1f; float hw = int.Parse(m.Groups[1].Value) / 2f, hh = int.Parse(m.Groups[2].Value) / 2f; var v = f.vertices;
            var frame = new HashSet<int>();
            foreach (var p in f.parts) if (p.tris.All(t => v[t * 3 + 1] < 0.0085f) && p.tris.Any(t => Mathf.Abs(v[t * 3]) > hw)) frame.UnionWith(p.tris);
            float x0 = 0, x1 = 0, z0 = 0, z1 = 0;
            for (var i = 0; i < v.Length / 3; i++) { if (frame.Contains(i)) continue; x0 = Mathf.Min(x0, v[i * 3]); x1 = Mathf.Max(x1, v[i * 3]); z0 = Mathf.Min(z0, v[i * 3 + 2]); z1 = Mathf.Max(z1, v[i * 3 + 2]); }
            float tx0 = Mathf.Max(x0, -hw + inset), tx1 = Mathf.Min(x1, hw - inset), tz1 = Mathf.Min(z1, hh - inset), tz0 = z0 < -hh - 0.02f ? -hh : Mathf.Max(z0, -hh + inset);
            float sx = (tx1 - tx0) / (x1 - x0), sz = (tz1 - tz0) / (z1 - z0);
            for (var i = 0; i < v.Length / 3; i++) { if (frame.Contains(i)) continue; v[i * 3] = tx0 + (v[i * 3] - x0) * sx; v[i * 3 + 2] = tz0 + (v[i * 3 + 2] - z0) * sz; }
        }

        static Mesh BuildMesh(string name, out ModelFile f)
        {
            f = JsonConvert.DeserializeObject<ModelFile>(File.ReadAllText($"{Src}/{name}.json")); Fit(f);
            // aynı köşeleri birleştir (dosya boyutu)
            var hasUv = f.uvs != null && f.uvs.Length > 0; var n = f.vertices.Length / 3;
            var map = new int[n]; var seen = new Dictionary<(Vector3, Vector3, Vector2), int>();
            var V = new List<Vector3>(); var N = new List<Vector3>(); var U = new List<Vector2>();
            for (var i = 0; i < n; i++)
            {
                var v = new Vector3(f.vertices[i * 3], f.vertices[i * 3 + 1], f.vertices[i * 3 + 2]); var nn = new Vector3(f.normals[i * 3], f.normals[i * 3 + 1], f.normals[i * 3 + 2]);
                var u = hasUv ? new Vector2(f.uvs[i * 2], f.uvs[i * 2 + 1]) : Vector2.zero; var key = (v, nn, u);
                if (!seen.TryGetValue(key, out map[i])) { seen[key] = map[i] = V.Count; V.Add(v); N.Add(nn); U.Add(u); }
            }
            var mesh = new Mesh { name = name }; if (V.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(V); mesh.SetNormals(N); if (hasUv) mesh.SetUVs(0, U);
            mesh.subMeshCount = f.parts.Length;
            for (var i = 0; i < f.parts.Length; i++) mesh.SetTriangles(f.parts[i].tris.Select(t => map[t]).ToArray(), i);
            mesh.RecalculateBounds(); MeshUtility.Optimize(mesh);
            var path = $"{Out}/Aglar/Sehir/{name}.asset"; var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (old) { EditorUtility.CopySerialized(mesh, old); mesh = old; } else AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        static void Import(string name, Dictionary<string, Material> mats)
        {
            var mesh = BuildMesh(name, out var f);
            var go = new GameObject(name); go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = f.parts.Select(p => Mat(p, mats)).ToArray();
            PrefabUtility.SaveAsPrefabAsset(go, $"{Dest}/{name}.prefab"); Object.DestroyImmediate(go);
        }

        static Material Mat(Part p, Dictionary<string, Material> mats)
        {
            var name = $"m_{p.color.TrimStart('#')}_{Mathf.RoundToInt(p.smooth * 100)}{(p.metal > 0 ? "_metal" + Mathf.RoundToInt(p.metal * 100) : "")}{(p.emissive != null ? "_isik" + p.emissive.TrimStart('#') : "")}{(p.tex != null ? "_" + p.tex : "")}";
            if (mats.TryGetValue(name, out var m) && m) return m;
            var path = $"{Out}/Malzemeler/{name}.mat"; m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m) return mats[name] = m;
            m = new Material(Shader.Find(Mats.Urp ? "Universal Render Pipeline/Lit" : "Standard")) { enableInstancing = true };
            var c = Mats.Hex(p.color);
            foreach (var k in new[] { "_BaseColor", "_Color" }) if (m.HasProperty(k)) m.SetColor(k, c);
            foreach (var k in new[] { "_Smoothness", "_Glossiness" }) if (m.HasProperty(k)) m.SetFloat(k, Mathf.Min(0.45f, p.smooth));
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", p.metal * 0.5f);
            if (p.tex != null)
            {
                var t = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Out}/Malzemeler/{p.tex}.png");
                foreach (var k in new[] { "_BaseMap", "_MainTex" }) if (m.HasProperty(k)) m.SetTexture(k, t);
                if (p.cutout)
                {
                    m.SetFloat(Mats.Urp ? "_AlphaClip" : "_Mode", 1); m.SetFloat("_Cutoff", 0.5f);
                    m.EnableKeyword("_ALPHATEST_ON"); m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
                }
            }
            if (p.emissive != null) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Mats.Hex(p.emissive)); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; }
            AssetDatabase.CreateAsset(m, path); return mats[name] = m;
        }
    }
}
#endif
