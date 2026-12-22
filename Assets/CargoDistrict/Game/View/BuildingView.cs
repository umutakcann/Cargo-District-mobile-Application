using CargoDistrict.Sim;
using UnityEngine;
using SimCore = CargoDistrict.Sim.Sim;

namespace CargoDistrict.Game
{
    /// <summary>Bina gövdeleri (kutu dili). Kilitli binalar soluk, şantiye aşamaları ve yangın görünür.</summary>
    public static class BuildingView
    {
        public static void Add(IShapes mb, SimCore sim, Building b)
        {
            var (body, roof, h) = Pal.Building(b.Kind);
            var unlocked = sim.IsUnlocked(b);
            if (!unlocked && sim.State.SmallStart != true) { body = Color.Lerp(body, Color.gray, 0.55f); roof = Color.Lerp(roof, Color.gray, 0.55f); }
            var cx = b.X + b.W / 2; var cy = b.Y + b.H / 2;
            var w = (float)b.W - 0.24f; var d = (float)b.H - 0.24f;
            var c = Grid.W(cx, cy);
            // parsel zemini (avlu)
            mb.Box(c + Vector3.up * 0.012f, new Vector3((float)b.W - 0.2f, 0.02f, (float)b.H - 0.2f), 0, Color.Lerp(Pal.Sidewalk, body, 0.12f));

            if (b.Construction != null) { Site(mb, b, c, w, d); return; }
            switch (b.Kind)
            {
                case "park":
                    mb.Box(c + Vector3.up * 0.03f, new Vector3(w, 0.03f, d), 0, body);
                    for (var i = 0; i < 3; i++) Tree(mb, c + new Vector3(-w / 3 + i * w / 3, 0.03f, (i % 2 == 0 ? 1 : -1) * d / 4), 0.28f);
                    return;
                case "plaza":
                    mb.Box(c + Vector3.up * 0.03f, new Vector3(w, 0.03f, d), 0, body);
                    mb.Cyl(c + Vector3.up * 0.04f, 0.35f, 0.32f, 0.12f, Mats.Hex(0x9ac7d8), 10);
                    return;
                case "bridge":
                    mb.Box(c + Vector3.up * 0.12f, new Vector3((float)b.W, 0.12f, (float)b.H), 0, b.Open == true ? Pal.Curb : Color.Lerp(body, Color.black, 0.3f));
                    return;
            }
            var lvl = (float)(b.Level ?? 1);
            if (b.Kind == "house") h *= 0.85f + 0.45f * (lvl - 1);
            if (b.Kind == "depot") h += 0.25f * (float)(b.CapacityLevel);
            mb.Box(c + Vector3.up * (h / 2 + 0.02f), new Vector3(w, h, d), 0, body);
            // çatı: konutlarda beşik, diğerlerinde düz saçak
            if (b.Kind == "house")
            {
                mb.Box(c + Vector3.up * (h + 0.1f), new Vector3(w + 0.08f, 0.16f, d * 0.55f), 0, roof);
                mb.Box(c + Vector3.up * (h + 0.22f), new Vector3(w + 0.04f, 0.1f, d * 0.25f), 0, roof);
            }
            else mb.Box(c + Vector3.up * (h + 0.05f), new Vector3(w + 0.06f, 0.1f, d + 0.06f), 0, roof);

            // tür işaretleri
            if (b.Kind == "factory" || b.Kind == "processor") mb.Cyl(c + new Vector3(w / 3, h, -d / 4), 0.14f, 0.11f, 0.9f, Mats.Hex(0x6e777d));
            if (b.Kind == "farm") { mb.Cyl(c + new Vector3(-w / 3, 0, d / 4), 0.3f, 0.3f, h + 0.5f, Mats.Hex(0xd9d6cc)); mb.Cyl(c + new Vector3(-w / 3, h + 0.5f, d / 4), 0.32f, 0, 0.3f, roof); }
            if (b.Kind == "hotel" || b.Kind == "mall") for (var f = 1; f < h / 0.4f; f++) mb.Box(c + Vector3.up * (f * 0.4f), new Vector3(w + 0.02f, 0.04f, d + 0.02f), 0, Color.Lerp(body, Color.black, 0.18f));
            if (b.Kind == "depot")
            {
                // rampa: erişim karesi tarafında koyu kapılar
                var acc = Grid.Tile(b.Access.X, b.Access.Y);
                var dir = (acc - c); dir.y = 0; dir = dir.normalized;
                var docks = Mathf.Max(1, (int)b.DockLevel + 1);
                for (var k = 0; k < docks && k < 4; k++)
                {
                    var side = Vector3.Cross(Vector3.up, dir) * ((k - (docks - 1) / 2f) * 0.38f);
                    mb.Box(c + dir * (Mathf.Abs(dir.x) > 0.5f ? w : d) * 0.5f + side + Vector3.up * 0.25f, new Vector3(0.3f, 0.45f, 0.3f), 0, Mats.Hex(0x1b2a33));
                }
            }
            if (b.Upgrade != null) Scaffold(mb, c, w, d, h);
            if (b.Fire != null)
            {
                var hot = b.Fire.Phase == "burning" ? Mats.Hex(0xff6a2a) : Mats.Hex(0x4a4a4a);
                mb.Cyl(c + Vector3.up * (h + 0.1f), 0.3f, 0, 0.6f, hot, 6);
            }
            if (b.AirLink == true) mb.Box(c + new Vector3(0, h + 0.15f, 0), new Vector3(0.12f, 0.3f, 0.12f), 0, Mats.Hex(0xe0e0e0));
        }

        /// <summary>Ayrıntılı modelin üstüne gelen geçici durumlar: tadilat iskelesi, yangın, hava bağlantısı.</summary>
        public static void Extras(IShapes mb, Building b, GameObject model, Transform root)
        {
            var c = Grid.W(b.X + b.W / 2, b.Y + b.H / 2); var h = 0.6f;
            foreach (var r in model.GetComponentsInChildren<Renderer>()) h = Mathf.Max(h, r.bounds.max.y);
            if (b.Upgrade != null || b.DepotWorks != null) Scaffold(mb, c, (float)b.W - 0.24f, (float)b.H - 0.24f, h);
            if (b.Fire != null && CityModels.Load("fx_fire_" + (b.Fire.Phase == "burning" ? "burning" : "damaged")) is GameObject fx)
                Object.Instantiate(fx, c, Quaternion.Euler(0, CityModels.Yaw(b), 0), root);
            if (b.AirLink == true) mb.Box(c + new Vector3(0, h + 0.15f, 0), new Vector3(0.12f, 0.3f, 0.12f), 0, Mats.Hex(0xe0e0e0));
        }

        static void Site(IShapes mb, Building b, Vector3 c, float w, float d)
        {
            var (stage, frac) = City.SiteStage(b);
            mb.Box(c + Vector3.up * 0.04f, new Vector3(w, 0.06f, d), 0, Mats.Hex(0xc9b48a));
            if (stage >= 1) mb.Box(c + Vector3.up * 0.1f, new Vector3(w * 0.92f, 0.08f, d * 0.92f), 0, Mats.Hex(0xb9b2a2));
            if (stage >= 2)
            {
                var hh = 0.2f + 0.6f * (float)frac;
                foreach (var sx in new[] { -1, 1 }) foreach (var sz in new[] { -1, 1 })
                    mb.Box(c + new Vector3(sx * w * 0.4f, 0.14f + hh / 2, sz * d * 0.4f), new Vector3(0.08f, hh, 0.08f), 0, Mats.Hex(0xe2b33a));
            }
            // vinç
            mb.Box(c + new Vector3(w * 0.42f, 0.7f, d * 0.42f), new Vector3(0.07f, 1.4f, 0.07f), 0, Mats.Hex(0xe2b33a));
            mb.Box(c + new Vector3(w * 0.15f, 1.4f, d * 0.42f), new Vector3(0.65f, 0.06f, 0.06f), 0, Mats.Hex(0xe2b33a));
        }

        static void Scaffold(IShapes mb, Vector3 c, float w, float d, float h)
        {
            var col = Mats.Hex(0xe2b33a);
            foreach (var sx in new[] { -1, 1 }) foreach (var sz in new[] { -1, 1 })
                mb.Box(c + new Vector3(sx * (w / 2 + 0.05f), h / 2 + 0.1f, sz * (d / 2 + 0.05f)), new Vector3(0.04f, h + 0.2f, 0.04f), 0, col);
        }

        public static void Tree(IShapes mb, Vector3 basePos, float r)
        {
            mb.Cyl(basePos, 0.04f, 0.035f, r * 1.2f, Mats.Hex(0x6f5546), 5);
            mb.Ball(basePos + Vector3.up * (r * 1.2f + r * 0.6f), r, Mats.Hex(0x4f8a35));
        }
    }

    /// <summary>Harita dekoru (src/sim/decor.ts türleri) ve oyuncu dekoru.</summary>
    public static class DecorView
    {
        static readonly Color[] StyleTint = { Color.white, Mats.Hex(0xf0c8a0), Mats.Hex(0xa8c8f0), Mats.Hex(0xc8f0a8), Mats.Hex(0xf0a8c8), Mats.Hex(0xd0d0d0) };

        public static void Add(IShapes mb, DecorItem d, double style)
        {
            var col = Mats.Hex((int)d.Color);
            if (style > 0) col = Color.Lerp(col, StyleTint[(int)style % StyleTint.Length], 0.55f);
            var c = Grid.W(d.X, d.Y); var yaw = Grid.Yaw(d.Rot);
            float w = (float)d.W, dd = (float)d.H, h = (float)d.Height;
            switch (d.Kind)
            {
                case "tree": BuildingView.Tree(mb, c, Mathf.Max(0.18f, w * 0.45f)); break;
                case "bush": case "hedge": mb.Box(c + Vector3.up * (h / 2), new Vector3(w, Mathf.Max(0.1f, h), dd), yaw, col); break;
                case "lamp": mb.Box(c + Vector3.up * 0.3f, new Vector3(0.04f, 0.6f, 0.04f), 0, Mats.Hex(0x56636e)); mb.Box(c + Vector3.up * 0.62f, new Vector3(0.1f, 0.05f, 0.1f), 0, Mats.Hex(0xfff1c4)); break;
                case "bench": mb.Box(c + Vector3.up * 0.06f, new Vector3(w, 0.06f, dd), yaw, col); break;
                case "fence": mb.Box(c + Vector3.up * (h / 2), new Vector3(w, Mathf.Max(0.08f, h), Mathf.Max(0.04f, dd)), yaw, col); break;
                case "path": case "plaza": case "field": case "crop": mb.Box(c + Vector3.up * 0.015f, new Vector3(w, 0.02f, dd), yaw, col); break;
                case "water": case "pool": mb.Box(c + Vector3.up * 0.02f, new Vector3(w, 0.02f, dd), yaw, Pal.Water); break;
                case "fountain": mb.Cyl(c, w * 0.5f, w * 0.45f, 0.1f, Pal.Curb, 10); mb.Cyl(c + Vector3.up * 0.1f, 0.05f, 0.05f, 0.25f, Pal.Water, 6); break;
                case "flag": mb.Box(c + Vector3.up * 0.5f, new Vector3(0.03f, 1f, 0.03f), 0, Mats.Hex(0xdddddd)); mb.Box(c + new Vector3(0.12f, 0.9f, 0), new Vector3(0.22f, 0.14f, 0.01f), yaw, col); break;
                case "tank": mb.Cyl(c, w * 0.45f, w * 0.45f, h, col, 10); break;
                case "parked": mb.Box(c + Vector3.up * 0.1f, new Vector3(w * 0.9f, 0.16f, dd * 0.9f), yaw, col); break;
                case "house": case "apartment": case "tower": case "shop": case "cafe": case "shed":
                    mb.Box(c + Vector3.up * (h / 2), new Vector3(w * 0.9f, h, dd * 0.9f), yaw, col);
                    mb.Box(c + Vector3.up * (h + 0.04f), new Vector3(w * 0.94f, 0.08f, dd * 0.94f), yaw, d.Color2 != null ? Mats.Hex((int)d.Color2.Value) : Color.Lerp(col, Color.black, 0.35f));
                    break;
                default: mb.Box(c + Vector3.up * (Mathf.Max(0.02f, h) / 2), new Vector3(Mathf.Max(0.05f, w), Mathf.Max(0.02f, h), Mathf.Max(0.05f, dd)), yaw, col); break;
            }
        }

        public static void AddPlaced(IShapes mb, PlacedDecor d)
        {
            var size = Cosmetics.DecorById(d.Item)?.Size ?? 1;
            var c = Grid.W(d.X + size / 2.0, d.Y + size / 2.0);
            if (d.Item.Contains("tree") || d.Item.Contains("olive")) BuildingView.Tree(mb, c, 0.3f);
            else if (d.Item.Contains("bench")) mb.Box(c + Vector3.up * 0.06f, new Vector3(0.6f, 0.06f, 0.2f), (float)d.Rot * 90, Mats.Hex(0x9a6b3c));
            else if (d.Item.Contains("lamp")) mb.Box(c + Vector3.up * 0.3f, new Vector3(0.05f, 0.6f, 0.05f), 0, Mats.Hex(0x56636e));
            else if (d.Item.Contains("plaza")) mb.Box(c + Vector3.up * 0.02f, new Vector3(size * 0.95f, 0.03f, size * 0.95f), 0, Mats.Hex(0xe8dcc0));
            else mb.Cyl(c, 0.18f, 0.22f, 0.25f, Mats.Hex(0xc0703a), 8);
        }
    }
}
