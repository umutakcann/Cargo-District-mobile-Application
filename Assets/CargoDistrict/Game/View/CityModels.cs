using System.Collections.Generic;
using CargoDistrict.Sim;
using UnityEngine;

namespace CargoDistrict.Game
{
    /// <summary>
    /// Oyunun ayrıntılı bina ve araç modelleri: Resources/Modeller/&lt;ad&gt;.prefab (web 3.44.0 ile aynı biçimler).
    /// Bir prefabı düzenlersen o modeli kullanan bütün binalar değişir. Tümden kendi modelini koymak için WorldTheme → Prefab alanı.
    /// Adlar: tür_GENxDER_..., ev ve markette mahalle (coast/canal/garden), seviye ve çeşit.
    /// </summary>
    public static class CityModels
    {
        static readonly Dictionary<string, GameObject> cache = new Dictionary<string, GameObject>();

        public static GameObject Load(string name)
        {
            if (name == null) return null;
            if (cache.TryGetValue(name, out var p) && p) return p;
            return cache[name] = Resources.Load<GameObject>("Modeller/" + name);
        }

        static uint Hash(string s) { unchecked { var h = 0x811c9dc5u; foreach (var c in s) h = (h ^ c) * 0x01000193u; return h; } }

        /// <summary>Mahalle ailesi (web families.ts familyAt).</summary>
        static string Family(MapData map, double x, double y)
        {
            if (x >= map.EastX) return "canal";
            var c = map.City;
            if (c != null && x >= c.X0 && x <= c.X1 && y >= c.Y0 && y <= c.Y1) return "garden";
            var i = (int)y * map.Size + (int)x;
            if (c != null && map.ParcelOf != null && i >= 0 && i < map.ParcelOf.Length)
            {
                var id = map.ParcelOf[i]; var p = id >= 0 ? map.Parcels.Find(q => q.Id == id) : null;
                if (p != null && !p.Starter && !p.Coastal && p.Y0 > c.Y1) return "garden";
            }
            return "coast";
        }

        /// <summary>Kapı yönüne göre dönüş (model önü −Z).</summary>
        public static float Yaw(Building b)
        {
            if (b.Access == null) return 0;
            if (b.Access.Y < b.Y) return 180;
            if (b.Access.X < b.X) return 90;
            if (b.Access.X >= b.X + b.W) return -90;
            return 0;
        }

        static string Footprint(Building b) { var side = Mathf.Abs(Yaw(b)) == 90; return side ? $"{(int)b.H}x{(int)b.W}" : $"{(int)b.W}x{(int)b.H}"; }

        public static string NameOf(MapData map, Building b)
        {
            var fp = Footprint(b); var v = Hash(b.Id) % 3; var grown = (b.Growth?.Stage ?? 0) >= 1 ? 1 : 0; var mine = b.BuiltBy != null;
            if (b.Construction != null)
            {
                var (stage, frac) = City.SiteStage(b); stage = Mathf.Clamp(stage, 1, 4);
                return $"site_{(b.Construction.Def == "bridge" ? "bridge" : fp)}_{stage}_{(stage > 1 && frac >= 0.4 ? 1 : 0)}";
            }
            switch (b.Kind)
            {
                case "house": return $"house_{fp}_{Family(map, b.X, b.Y)}_L{Mathf.Clamp((int)(b.Level ?? 1), 1, 3)}_{v}";
                case "market": return mine ? $"market_{fp}_{Family(map, b.X, b.Y)}_s{grown}_{v}" : $"market_{fp}_s{grown}";
                case "depot": return $"depot_{fp}_L{Mathf.Clamp((int)b.CapacityLevel, 0, 2)}_s{grown}";
                case "park": return $"park_{fp}_{v}";
                case "school": case "clinic": case "fire": case "police": return $"{b.Kind}_{fp}";
                case "fun": return $"fun_{fp}_{(b.Stock.Get("goods", 0) >= 1 ? 1 : 0)}";
                case "bridge": return b.Open == true ? "bridge_1" : "bridge_0";
                case "plaza": return b.Open == true ? "plaza_1" : "plaza_0";
                default: return $"{b.Kind}_{fp}_s{grown}";
            }
        }

        /// <summary>Binanın modelini kurar; model yoksa null (kutu model kullanılır).</summary>
        public static GameObject Create(MapData map, Building b, Transform parent)
        {
            var p = Load(NameOf(map, b)); if (!p) return null;
            var go = Object.Instantiate(p, parent); go.name = p.name;
            go.transform.SetPositionAndRotation(Grid.W(b.X + b.W / 2, b.Y + b.H / 2), Quaternion.Euler(0, Yaw(b), 0));
            return go;
        }
    }
}
