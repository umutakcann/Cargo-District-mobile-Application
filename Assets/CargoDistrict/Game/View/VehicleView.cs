using System.Collections.Generic;
using CargoDistrict.Sim;
using UnityEngine;
using SimCore = CargoDistrict.Sim.Sim;

namespace CargoDistrict.Game
{
    /// <summary>
    /// Araçlar: simülasyon adımları arasında prevPos → pos ara değeri (GameController.Alpha). Boştaki araçlar depo önüne park eder.
    /// Model: kasa + kabin + tekerlek kutuları; yük varsa ürün renginde yük kutusu.
    /// </summary>
    public class VehicleView : MonoBehaviour
    {
        class View { public GameObject Go; public string Type; public Transform Cargo; public Renderer CargoR; public Vector3 Shown; public float Yaw; }
        readonly Dictionary<string, View> views = new Dictionary<string, View>();
        SimCore sim; int themeV;

        public void Bind(SimCore s)
        {
            foreach (var v in views.Values) Destroy(v.Go);
            views.Clear(); sim = s;
        }

        public Vector3? PositionOf(string id) => views.TryGetValue(id, out var v) ? v.Go.transform.position : (Vector3?)null;

        static GameObject Part(Transform parent, Vector3 pos, Vector3 size, Color c)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos; go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = Mats.Of(c, 0.4f);
            return go;
        }

        View Create(Vehicle v)
        {
            var root = new GameObject("veh_" + v.Id); root.transform.SetParent(transform, false);
            var len = v.Type == "truck" ? 0.9f : v.Type == "medium" ? 0.72f : 0.56f;
            var body = Pal.Vehicle(v.Type); var top = 0.33f; var look = WorldTheme.Current.Vehicle(v.Type);
            if (look != null && look.Prefab)
            {
                var m = Instantiate(look.Prefab, root.transform, false);
                m.transform.localRotation = Quaternion.Euler(0, look.PrefabYaw, 0); m.transform.localScale *= look.PrefabScale;
                foreach (var c in m.GetComponentsInChildren<Collider>()) Destroy(c);
                foreach (var r in m.GetComponentsInChildren<Renderer>()) top = Mathf.Max(top, r.bounds.max.y - root.transform.position.y);
            }
            else
            {
            Part(root.transform, new Vector3(-len * 0.12f, 0.2f, 0), new Vector3(len * 0.72f, 0.26f, 0.32f), body);
            Part(root.transform, new Vector3(len * 0.33f, 0.17f, 0), new Vector3(len * 0.26f, 0.2f, 0.3f), Mats.Hex(0x2e7d6b));
            Part(root.transform, new Vector3(len * 0.42f, 0.2f, 0), new Vector3(0.02f, 0.1f, 0.24f), Mats.Hex(0x9ac7d8));
            foreach (var sx in new[] { -0.3f, 0.3f }) foreach (var sz in new[] { -0.16f, 0.16f })
                Part(root.transform, new Vector3(sx * len, 0.06f, sz), new Vector3(0.12f, 0.12f, 0.04f), Mats.Hex(0x222222));
            }
            var cargo = Part(root.transform, new Vector3(-len * 0.12f, top + 0.05f, 0), new Vector3(len * 0.5f, 0.1f, 0.24f), Color.white);
            var col = root.AddComponent<BoxCollider>(); col.center = new Vector3(0, 0.2f, 0); col.size = new Vector3(len + 0.2f, 0.5f, 0.5f);
            root.AddComponent<Pickable>().Set("vehicle", v.Id);
            return new View { Go = root, Type = v.Type, Cargo = cargo.transform, CargoR = cargo.GetComponent<Renderer>(), Shown = Grid.W(v.Pos.X, v.Pos.Y) };
        }

        void LateUpdate()
        {
            if (sim == null) return;
            if (themeV != WorldTheme.Version) { themeV = WorldTheme.Version; Bind(sim); }
            var alpha = GameController.I ? GameController.I.Alpha : 1f;
            var seen = new HashSet<string>(); var idleSlot = new Dictionary<string, int>();
            foreach (var v in sim.State.Vehicles)
            {
                seen.Add(v.Id);
                if (!views.TryGetValue(v.Id, out var view) || view.Type != v.Type)
                {
                    if (view != null) Destroy(view.Go);
                    views[v.Id] = view = Create(v);
                }
                Vector3 pos; float yaw;
                if (v.State == "idle" && sim.Building(v.HomeDepotId) is Building d)
                {
                    var slot = idleSlot.TryGetValue(d.Id, out var k) ? k : 0; idleSlot[d.Id] = slot + 1;
                    int col = slot % 3, row = (slot / 3) % 3;
                    pos = Grid.W(d.X + 0.45 + col * 0.55, d.Y + 0.5 + row * 0.5, 0.02f); yaw = 0;
                }
                else
                {
                    var a = v.PrevPos; var b = v.Pos;
                    var dh = b.Heading - a.Heading;
                    while (dh > Mathf.PI) dh -= Mathf.PI * 2;
                    while (dh < -Mathf.PI) dh += Mathf.PI * 2;
                    pos = Grid.W(a.X + (b.X - a.X) * alpha, a.Y + (b.Y - a.Y) * alpha);
                    yaw = Grid.Heading(a.Heading + dh * alpha);
                    // sağ şerit: yön vektörüne göre hafif kaydırma
                    var fwd = Quaternion.Euler(0, yaw, 0) * Vector3.right;
                    pos += Vector3.Cross(Vector3.up, fwd) * -0.18f;
                }
                // ışınlanma yok: büyük sıçramada doğrudan geç, küçük farkta yumuşat
                view.Shown = (pos - view.Shown).sqrMagnitude > 4 ? pos : Vector3.Lerp(view.Shown, pos, 0.6f);
                view.Yaw = Mathf.LerpAngle(view.Yaw, yaw, 0.5f);
                view.Go.transform.SetPositionAndRotation(view.Shown, Quaternion.Euler(0, view.Yaw, 0));
                var loaded = v.Cargo > 0 && v.CargoProduct != null;
                view.Cargo.gameObject.SetActive(loaded);
                if (loaded) view.CargoR.sharedMaterial = Mats.Of(Mats.Hex(Balance.PRODUCTS[v.CargoProduct].Color), 0.2f);
            }
            var gone = new List<string>();
            foreach (var kv in views) if (!seen.Contains(kv.Key)) { Destroy(kv.Value.Go); gone.Add(kv.Key); }
            foreach (var id in gone) views.Remove(id);
        }
    }
}
