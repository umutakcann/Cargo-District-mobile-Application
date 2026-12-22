using System.Collections.Generic;
using System.Linq;
using CargoDistrict.Sim;
using UnityEngine;
using SimCore = CargoDistrict.Sim.Sim;

namespace CargoDistrict.Game
{
    /// <summary>
    /// Sahnede düzenlenebilen çevre. "Harita" grubu yalnız boş kıyı haritasına (Seed) aittir; "Çevre" (deniz, kumsal, tekneler...) her şehirde görünür.
    /// Oyuncu bunları değiştiremez; oyuncu yalnız kendi kurduğu yol, bina, tarla ve süsleri düzenler.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class CityScene : MonoBehaviour
    {
        public static CityScene I { get; private set; }
        public double Seed = Balance.DEFAULT_SEED;
        public int MapSize = 72;
        [Tooltip("Boş kıyı haritasına ait nesneler: ağaçlar, dere, hazır binalar")] public Transform MapGroup;
        [Tooltip("Her haritada görünen dış çevre")] public Transform Surroundings;

        SceneDecor[] decor = new SceneDecor[0]; SceneWater[] water = new SceneWater[0];
        readonly Dictionary<string, SceneBuilding> buildings = new Dictionary<string, SceneBuilding>();

        void Awake()
        {
            I = this;
            if (!MapGroup) return;
            decor = MapGroup.GetComponentsInChildren<SceneDecor>(); water = MapGroup.GetComponentsInChildren<SceneWater>();
            foreach (var b in MapGroup.GetComponentsInChildren<SceneBuilding>())
                if (!string.IsNullOrEmpty(b.Id) && !buildings.ContainsKey(b.Id)) buildings[b.Id] = b;
                else Debug.LogWarning($"Aynı kimlikli ikinci bina yok sayıldı: {b.name}", b);
            World.SceneLayout = ReadLayout();
        }

        void OnDestroy() { if (I == this) { I = null; World.SceneLayout = null; } }

        /// <summary>Sahnedeki konumları oyun karelerine çevirir. Geçersiz yerleşimde uyarır ve o binanın özgün yerini korur.</summary>
        World.SceneOverride ReadLayout()
        {
            var n = MapSize; var set = new HashSet<int>();
            foreach (var w in water) { var i = TileOf(w.transform.position); if (i >= 0) set.Add(i); }
            var moved = new Dictionary<string, Point>(); var used = new HashSet<int>();
            foreach (var b in buildings.Values)
            {
                if (b.Kind == "bridge") continue; // köprü su üstündedir ve yeri haritaya bağlıdır
                var t = b.TopLeft; var tiles = new List<int>(); var ok = true;
                for (var y = t.y; y < t.y + b.Size.y; y++) for (var x = t.x; x < t.x + b.Size.x; x++)
                {
                    if (x < 0 || y < 0 || x >= n || y >= n || set.Contains(y * n + x) || used.Contains(y * n + x)) ok = false;
                    tiles.Add(y * n + x);
                }
                if (!ok) { Debug.LogWarning($"{b.name}: su üstünde, harita dışında ya da başka binayla çakışıyor. Oyun bu binanın özgün yerini kullanacak.", b); continue; }
                foreach (var i in tiles) used.Add(i);
                moved[b.Id] = new Point(t.x, t.y);
            }
            return new World.SceneOverride { Seed = Seed, Water = set, Buildings = moved };
        }

        public int TileOf(Vector3 w)
        {
            int x = Mathf.FloorToInt(w.x), y = Mathf.FloorToInt(-w.z);
            return x < 0 || y < 0 || x >= MapSize || y >= MapSize ? -1 : y * MapSize + x;
        }

        public bool Matches(SimCore sim) => MapGroup && sim != null && Founding.Meadow(sim) && sim.Map.Seed == Seed && sim.Map.Size == MapSize;
        public SceneBuilding Building(string id) => buildings.TryGetValue(id, out var b) ? b : null;

        /// <summary>Oyun durumuna göre görünürlük: üstüne yapı kurulan ağaç, doldurulan dere karesi.</summary>
        public void Refresh(SimCore sim, System.Func<int, bool> covered)
        {
            var on = Matches(sim);
            if (MapGroup && MapGroup.gameObject.activeSelf != on) MapGroup.gameObject.SetActive(on);
            if (!on) return;
            foreach (var d in decor) if (d) { var i = d.HideWhenBuiltOver ? TileOf(d.transform.position) : -1; d.gameObject.SetActive(i < 0 || !covered(i)); }
            foreach (var w in water) if (w) { var i = TileOf(w.transform.position); w.gameObject.SetActive(i < 0 || sim.Map.Tiles[i] == "water"); }
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireCube(Grid.W(MapSize / 2.0, MapSize / 2.0), new Vector3(MapSize, 0.1f, MapSize));
        }
    }
}
