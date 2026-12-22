using System;
using System.Collections.Generic;
using UnityEngine;

namespace CargoDistrict.Game
{
    /// <summary>
    /// Oyun sırasında üretilen her şeyin (yol, bina, araç, zemin) görünüşü. Dosya: Resources/WorldTheme.asset.
    /// Inspector'da renk değiştir ya da "Prefab" alanına kendi modelini koy; Play sırasında da anında uygulanır.
    /// </summary>
    [CreateAssetMenu(menuName = "Cargo District/Dünya teması", fileName = "WorldTheme")]
    public class WorldTheme : ScriptableObject
    {
        [Serializable]
        public class BuildingLook
        {
            public string Kind;
            public Color Body = Color.white, Roof = Color.gray;
            [Min(0.02f)] public float Height = 1;
            [Tooltip("Boşsa kutu model kullanılır. Doluysa bu prefab binanın ortasına konur (1 birim = 1 kare).")] public GameObject Prefab;
            public Vector3 PrefabOffset; public float PrefabYaw; public float PrefabScale = 1;
        }

        [Serializable]
        public class VehicleLook
        {
            public string Type;
            public Color Body = Color.white;
            [Tooltip("Boşsa kutu model. Modelin önü +X yönüne bakmalı.")] public GameObject Prefab;
            public float PrefabYaw; public float PrefabScale = 1;
        }

        [Header("Zemin ve yol")]
        public Color Grass = Mats.Hex(0x7db24c);
        public Color Water = Mats.Hex(0x3f8fb8), Sea = Mats.Hex(0x2f7fa8), Asphalt = Mats.Hex(0x3d4247), Highway = Mats.Hex(0x24282c),
            Curb = Mats.Hex(0xc4c1b5), RoadLine = Mats.Hex(0xe9e4cf), RoadLineYellow = Mats.Hex(0xe2b33a), Sidewalk = Mats.Hex(0xd9d6cc);
        [Header("Kavşak donanımı (boşsa konmaz)")]
        public GameObject TrafficLight;
        public GameObject StopSign;
        [Header("Binalar")] public List<BuildingLook> Buildings = new List<BuildingLook>();
        [Header("Araçlar")] public List<VehicleLook> Vehicles = new List<VehicleLook>();

        /// <summary>Her değişiklikte artar; görünümler buna bakıp yeniden kurulur.</summary>
        public static int Version { get; private set; }
        static WorldTheme current;
        public static WorldTheme Current
        {
            get
            {
                if (current) return current;
                current = Resources.Load<WorldTheme>("WorldTheme");
                if (!current) current = CreateInstance<WorldTheme>();
                return current;
            }
        }

        public BuildingLook Look(string kind) => Buildings.Find(b => b.Kind == kind);
        public VehicleLook Vehicle(string type) => Vehicles.Find(v => v.Type == type);

        void OnValidate() { Version++; }
    }
}
