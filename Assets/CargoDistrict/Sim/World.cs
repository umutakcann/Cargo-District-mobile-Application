using System;
using System.Collections.Generic;
using System.Linq;

namespace CargoDistrict.Sim
{
    /// <summary>src/sim/world.ts — aynı tohum her zaman aynı haritayı ve aynı başlangıç işletmelerini üretir.</summary>
    public static class World
    {
        static readonly string[][] ZONES =
        {
            new[] { "industrial", "industrial", "commercial", "commercial" },
            new[] { "industrial", "lots", "commercial", "commercial" },
            new[] { "lots", "residential", "residential", "lots" },
            new[] { "residential", "residential", "residential", "green" },
        };

        class Placement { public string Kind; public int Bi, Bj; public string Side; public Msg Name; public bool Owned; }

        public static (MapData map, List<Building> buildings) Generate(double seed, int layout = 1)
        {
            var rng = new Rng(seed);
            int n = Balance.MAP_SIZE;
            var tiles = Enumerable.Repeat("grass", n * n).ToArray();
            var occ = new byte[n * n];
            double O = Balance.CITY_OFFSET;
            var rows = new[] { 3, 13 + rng.Int(0, 1), 24 + rng.Int(-1, 1), 34 + rng.Int(0, 1), 44 }.Select(v => v + O).ToArray();
            var cols = new[] { 3, 13 + rng.Int(0, 1), 23 + rng.Int(-1, 1), 33 + rng.Int(0, 1), 44 }.Select(v => v + O).ToArray();
            foreach (var y in rows) for (var x = cols[0]; x <= cols[4]; x++) tiles[(int)(y * n + x)] = "road";
            foreach (var x in cols) for (var y = rows[0]; y <= rows[4]; y++) tiles[(int)(y * n + x)] = "road";
            for (var x = 0; x < cols[0]; x++) tiles[(int)(rows[2] * n + x)] = "road";
            for (var x = cols[4] + 1; x < n; x++) tiles[(int)(rows[1] * n + x)] = "road";
            for (var y = rows[4] + 1; y < n; y++) tiles[(int)(y * n + cols[2])] = "road";

            var blocks = new List<Block>();
            Block blockAt(int bi, int bj) => blocks[bj * 4 + bi];
            for (var bj = 0; bj < 4; bj++)
                for (var bi = 0; bi < 4; bi++)
                    blocks.Add(new Block { X0 = cols[bi] + 1, Y0 = rows[bj] + 1, X1 = cols[bi + 1] - 1, Y1 = rows[bj + 1] - 1, Zone = ZONES[bj][bi] });

            var marketBlocks = new[] { (1, 3), (2, 3), (0, 3) };
            var m2 = marketBlocks[(int)rng.Int(0, 1)];
            var placements = new[]
            {
                new Placement { Kind = "farm", Bi = 0, Bj = 0, Side = "top", Name = Msg.Of("place.farm") },
                new Placement { Kind = "processor", Bi = 1, Bj = 0, Side = "bottom", Name = Msg.Of("place.processor") },
                new Placement { Kind = "factory", Bi = 0, Bj = 1, Side = "bottom", Name = Msg.Of("place.factory") },
                new Placement { Kind = "mall", Bi = 2, Bj = 1, Side = "top", Name = Msg.Of("place.mall") },
                new Placement { Kind = "market", Bi = 3, Bj = 1, Side = "bottom", Name = Msg.Of("place.market1") },
                new Placement { Kind = "market", Bi = m2.Item1, Bj = m2.Item2, Side = "top", Name = Msg.Of("place.market2") },
                new Placement { Kind = "hotel", Bi = 2, Bj = 0, Side = "bottom", Name = Msg.Of("place.hotel") },
                new Placement { Kind = "depot", Bi = 1, Bj = 2, Side = "top", Name = Msg.Of("place.depotMain"), Owned = true },
                new Placement { Kind = "materials", Bi = 0, Bj = 1, Side = "top", Name = Msg.Of("place.materials") },
            };

            var buildings = new List<Building>();
            var id = 1;
            foreach (var p in placements)
            {
                var def = Balance.BUSINESS_DEFS[p.Kind];
                var b = blockAt(p.Bi, p.Bj);
                var x = b.X0 + Js.Min(1, b.X1 - b.X0 + 1 - def.W);
                var y = p.Side == "top" ? b.Y0 : b.Y1 - def.H + 1;
                var access = new Point(x + Math.Floor(def.W / 2), p.Side == "top" ? b.Y0 - 1 : b.Y1 + 1);
                for (var yy = y; yy < y + def.H; yy++) for (var xx = x; xx < x + def.W; xx++) occ[(int)(yy * n + xx)] = 1;
                buildings.Add(CreateBuilding("b" + id++, p.Kind, p.Name, x, y, access, p.Owned));
            }

            foreach (var b in buildings)
            {
                if (b.Kind == "farm") b.Stock["raw_food"] = 80;
                if (b.Kind == "processor") { b.Stock["processed_food"] = 60; b.Stock["raw_food"] = 30; }
                if (b.Kind == "factory") b.Stock["goods"] = 70;
                if (b.Kind == "market") b.Stock["processed_food"] = 20;
                if (b.Kind == "mall") b.Stock["goods"] = 40;
                if (b.Kind == "hotel") b.Stock["processed_food"] = 30;
                if (b.Kind == "materials") b.Stock["materials"] = 50;
            }

            var resStyles = new[] { "garden", "slate", "apartments" };
            var ri = (int)rng.Int(0, 2);
            foreach (var b in blocks)
            {
                if (b.Zone == "residential") b.Style = resStyles[ri++ % 3];
                else if (b.Zone == "commercial") b.Style = "downtown";
                else if (b.Zone == "industrial") b.Style = "yards";
                else if (b.Zone == "green") b.Style = "park";
                else b.Style = "lots";
            }
            blockAt(0, 0).Style = "farm";
            if (layout >= 5) foreach (var b in blocks) if (b.Style == "lots" || b.Style == "yards" || b.Style == "downtown") b.Style = "park";

            var canalX = cols[4] + 2;
            for (var y = 0; y < n; y++) if (tiles[(int)(y * n + canalX)] != "road") tiles[(int)(y * n + canalX)] = "water";
            if (layout >= 3) RiverMeander(tiles, n, canalX, rows[1], seed);

            var decor = Decor.Generate(rng, tiles, occ, blocks, n, rows, cols, layout);
            if (layout >= 5)
            {
                var keep = new HashSet<string> { "tree", "field", "crop", "water", "hedge", "path" };
                for (var i = decor.Count - 1; i >= 0; i--) if (!keep.Contains(decor[i].Kind)) decor.RemoveAt(i);
            }

            if (layout >= 3)
            {
                var eX = canalX + 1;
                for (var y = 0; y < n; y++)
                {
                    double rx = -1;
                    for (var x = canalX; x <= canalX + 3; x++) if (tiles[(int)(y * n + x)] == "water") { rx = x; break; }
                    for (var x = eX; x < rx; x++)
                    {
                        if (tiles[(int)(y * n + x)] != "grass") continue;
                        for (var i = decor.Count - 1; i >= 0; i--) if (Math.Floor(decor[i].X) == x && Math.Floor(decor[i].Y) == y) decor.RemoveAt(i);
                        decor.Add(new DecorItem { Kind = "water", X = x + 0.5, Y = y + 0.5, W = 0.92, H = 0.92, Height = 0.03, Color = 0x4a8f7a, Rot = 0, Lod = 0, Variant = 1 });
                        occ[(int)(y * n + x)] = 1;
                    }
                }
            }

            var bridge = new BridgeSite { X = canalX, Y = rows[1], Access = new Point(canalX - 1, rows[1]) };
            tiles[(int)(bridge.Y * n + bridge.X)] = "water";
            var er = new Rng(Js.ToUint32(Js.ToInt32(seed) ^ 0xe457));
            var eastX = canalX + 1;
            var ey = rows[1];
            var eastPlacements = new[] { (kind: "market", x: eastX + 4, w: 2.0, name: Msg.Of("place.eastMarket")), (kind: "hotel", x: eastX + 8, w: 3.0, name: Msg.Of("place.eastHotel")) };
            var eastBuildings = new List<Building>();
            for (var i = 0; i < eastPlacements.Length; i++)
            {
                var p = eastPlacements[i];
                var def = Balance.BUSINESS_DEFS[p.kind];
                var b = CreateBuilding("be" + (i + 1), p.kind, p.name, p.x, ey + 1, new Point(p.x + Math.Floor(def.W / 2), ey), false);
                b.District = "east";
                b.Stock[def.Consumes ?? "processed_food"] = 10;
                eastBuildings.Add(b);
                for (var yy = ey + 1; yy < ey + 1 + def.H; yy++) for (var xx = p.x; xx < p.x + def.W; xx++) occ[(int)(yy * n + xx)] = 1;
            }
            var plaza = CreateBuilding("bpl1", "plaza", Msg.Of("place.plaza"), eastX + 1, ey + 1, new Point(eastX + 2, ey), false);
            plaza.District = "east";
            plaza.Open = false;
            for (var i = decor.Count - 1; i >= 0; i--)
            {
                var d = decor[i];
                if (d.X > plaza.X - 0.5 && d.X < plaza.X + 2.5 && d.Y > plaza.Y - 0.5 && d.Y < plaza.Y + 2.5) decor.RemoveAt(i);
            }
            for (var yy = plaza.Y; yy < plaza.Y + 2; yy++) for (var xx = plaza.X; xx < plaza.X + 2; xx++) occ[(int)(yy * n + xx)] = 1;
            eastBuildings.Add(plaza);
            var walls = new double[] { 0xf1e2c8, 0xe9d3b0, 0xdfe6ea, 0xf3d9c4 };
            var roofs = new double[] { 0xb4553b, 0x8f4a3a, 0x5d6b78 };
            for (var x = eastX + 1; x < n - 1; x += 2)
            {
                var y = ey - 1;
                if (tiles[(int)(y * n + x)] != "grass" || occ[(int)(y * n + x)] != 0) continue;
                var height = 0.5 + er.Next() * 0.25; var color = er.Pick(walls); var variant = er.Int(0, 2); var color2 = er.Pick(roofs);
                decor.Add(new DecorItem { Kind = "house", X = x + 0.5, Y = y + 0.5, W = 0.72, H = 0.62, Height = height, Color = color, Rot = 0, Lod = 0, Variant = variant, Color2 = color2 });
                occ[(int)(y * n + x)] = 1;
            }
            if (layout >= 5)
            {
                var open = new HashSet<string> { "farm", "processor", "market", "materials", "depot" };
                var starts = buildings.Where(b => open.Contains(b.Kind)).Select(b => b.Access).ToList();
                starts.Add(new Point(cols[4], rows[1])); starts.Add(new Point(cols[2], rows[4])); starts.Add(new Point(cols[0], rows[2]));
                var root = buildings.First(b => b.Kind == "depot" && b.Owned).Access;
                var prev = Enumerable.Repeat(-2, n * n).ToArray();
                var q = new List<int> { (int)(root.Y * n + root.X) };
                prev[q[0]] = -1;
                for (var h = 0; h < q.Count; h++)
                {
                    int c = q[h], cx = c % n, cy = (c - cx) / n;
                    foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                    {
                        int nx = cx + dx, ny = cy + dy;
                        if (nx < 0 || ny < 0 || nx >= n || ny >= n) continue;
                        var ni = ny * n + nx;
                        if (prev[ni] != -2 || tiles[ni] != "road") continue;
                        prev[ni] = c; q.Add(ni);
                    }
                }
                var keepRoad = new byte[n * n];
                foreach (var s in starts) { var c = (int)(s.Y * n + s.X); while (c >= 0 && prev[c] != -2) { keepRoad[c] = 1; c = prev[c]; } }
                for (var y = rows[0]; y <= rows[4]; y++) for (var x = cols[0]; x <= cols[4]; x++) if (tiles[(int)(y * n + x)] == "road" && keepRoad[(int)(y * n + x)] == 0) tiles[(int)(y * n + x)] = "grass";
            }
            var city = new Box { X0 = O, Y0 = O, X1 = O + 47, Y1 = O + 47 };
            var (parcels, parcelOf) = MakeParcels(n, city, rows, tiles, blocks, layout == 6);
            if (layout == 6)
            {
                var start = parcels.FirstOrDefault(p => p.Starter);
                if (start != null) for (var y = start.Y0; y <= start.Y1; y++) for (var x = start.X0; x <= start.X1; x++)
                    if (tiles[(int)(y * n + x)] == "road") tiles[(int)(y * n + x)] = "grass";
            }
            var roadKind = new byte[n * n];
            for (var i = 0; i < n * n; i++) if (tiles[i] == "road") roadKind[i] = 1;
            var baseRoad = (byte[])roadKind.Clone();
            var blocked = BlockedTiles(decor, n);

            foreach (var p in parcels) if (p.X0 >= eastX && !p.Corner) p.UnlockLevel = 1;
            var bridgeB = CreateBuilding("bbr1", "bridge", Msg.Of("place.bridge"), bridge.X, bridge.Y, bridge.Access.Clone(), false);
            var map = new MapData
            {
                Seed = seed, Size = n, Tiles = tiles, Decor = decor, Blocks = blocks, RoadKind = roadKind, BaseRoad = baseRoad, BaseTiles = (string[])tiles.Clone(),
                RoadsVersion = 0, Blocked = blocked, Parcels = parcels, ParcelOf = parcelOf, City = city, Bridge = bridge, EastX = eastX, Layout = layout,
            };
            var all = new List<Building>(buildings); all.AddRange(eastBuildings); all.Add(bridgeB);
            return (map, all);
        }

        static void RiverMeander(string[] tiles, int n, double canalX, double bridgeY, double seed)
        {
            var r = new Rng(Js.ToUint32(Js.ToInt32(seed) ^ 0x51ae));
            var ph = r.Range(0, Math.PI * 2); var k = r.Pick(new double[] { 2, 3 });
            double off(double y)
            {
                if (Math.Abs(y - bridgeY) <= 4) return 0;
                var edge = Js.Min(1, y / 6, (n - 1 - y) / 6);
                var band = Js.Min(1, (Math.Abs(y - bridgeY) - 4) / 5);
                var s = 1.5 * (1 + Math.Sin(ph + (y / (n - 1)) * Math.PI * k)) * edge * band;
                return Js.Max(0, Js.Min(3, Js.Round(s)));
            }
            for (var y = 0; y < n; y++)
            {
                double a = off(y), b = y + 1 < n ? off(y + 1) : a;
                for (var x = canalX; x <= canalX + 3; x++)
                {
                    var i = (int)(y * n + x);
                    if (tiles[i] == "road") continue;
                    var wet = x == canalX + a || (x > canalX + Js.Min(a, b) - 1 && x <= canalX + Js.Max(a, b) && x >= canalX + Js.Min(a, b));
                    tiles[i] = wet ? "water" : "grass";
                }
                if (a == 3 && tiles[(int)(y * n + canalX + 2)] != "road") tiles[(int)(y * n + canalX + 2)] = "water";
            }
        }

        static readonly HashSet<string> CLEARABLE = new HashSet<string> { "tree", "fence", "hedge", "bench", "lamp", "parked", "flag", "path", "crop" };
        public static byte[] BlockedTiles(List<DecorItem> decor, int n)
        {
            var output = new byte[n * n];
            foreach (var d in decor)
            {
                if (CLEARABLE.Contains(d.Kind)) continue;
                double x0 = Math.Floor(d.X - d.W / 2 + 0.05), x1 = Math.Floor(d.X + d.W / 2 - 0.05);
                double y0 = Math.Floor(d.Y - d.H / 2 + 0.05), y1 = Math.Floor(d.Y + d.H / 2 - 0.05);
                for (var y = y0; y <= y1; y++) for (var x = x0; x <= x1; x++) if (x >= 0 && y >= 0 && x < n && y < n) output[(int)(y * n + x)] = 1;
            }
            return output;
        }

        static (List<Parcel>, short[]) MakeParcels(int n, Box city, double[] rows, string[] tiles, List<Block> blocks, bool includeCity)
        {
            var S = CityConfig.LAND.parcelSize;
            var G = (int)Math.Ceiling(n / S);
            var parcelOf = Enumerable.Repeat((short)-1, n * n).ToArray();
            var parcels = new List<Parcel>();
            var starterGy = Math.Floor(rows[2] / S);
            var indBlocks = blocks.Where(b => b.Zone == "industrial" || b.Style == "farm").ToList();
            for (var gy = 0; gy < G; gy++)
                for (var gx = 0; gx < G; gx++)
                {
                    double x0 = gx * S, y0 = gy * S, x1 = Js.Min(n - 1, x0 + S - 1), y1 = Js.Min(n - 1, y0 + S - 1);
                    var inCity = x0 >= city.X0 && x1 <= city.X1 && y0 >= city.Y0 && y1 <= city.Y1;
                    if (inCity && !includeCity) continue;
                    var id = gy * G + gx;
                    var corner = (gx == 0 || gx == G - 1) && (gy == 0 || gy == G - 1);
                    var water = false;
                    for (var y = y0; y <= y1 && !water; y++) for (var x = Js.Max(0, x0 - 2); x <= Js.Min(n - 1, x1 + 2) && !water; x++) if (tiles[(int)(y * n + x)] == "water") water = true;
                    bool near(Block b) => b.X0 <= x1 + S / 2 && b.X1 >= x0 - S / 2 && b.Y0 <= y1 + S / 2 && b.Y1 >= y0 - S / 2;
                    var starter = gx == 0 && gy == starterGy;
                    parcels.Add(new Parcel
                    {
                        Id = id, X0 = x0, Y0 = y0, X1 = x1, Y1 = y1, Gx = gx, Gy = gy, Corner = corner, Starter = starter,
                        UnlockLevel = starter ? 1 : gx == G - 1 || corner ? 3 : 2,
                        Coastal = water || gx == G - 1,
                        Industrial = indBlocks.Any(near),
                        Airport = gy == G - 1 && !corner && x1 - x0 >= S - 1,
                    });
                    for (var y = y0; y <= y1; y++) for (var x = x0; x <= x1; x++) parcelOf[(int)(y * n + x)] = (short)id;
                }
            var st = parcels.FirstOrDefault(p => p.Starter);
            if (st != null) foreach (var p in parcels) if (!p.Starter && Math.Abs(p.Gx - st.Gx) + Math.Abs(p.Gy - st.Gy) == 1) p.UnlockLevel = 1;
            return (parcels, parcelOf);
        }

        /// <summary>Kayıttaki yol düzenlemelerini haritaya uygular.</summary>
        public static void ApplyRoadEdits(MapData map, List<RoadEdit> edits)
        {
            foreach (var e in edits)
            {
                if (e.I < 0 || e.I >= map.Tiles.Length) continue;
                var i = (int)e.I;
                if (e.K == 0)
                {
                    var bs = map.BaseTiles[i];
                    if (map.Tiles[i] == "road") map.Tiles[i] = bs == "road" ? "grass" : bs;
                    map.RoadKind[i] = 0;
                }
                else { map.Tiles[i] = "road"; map.RoadKind[i] = (byte)e.K; }
            }
            if (edits.Count > 0) map.RoadsVersion++;
        }

        static readonly double[] MeadowTreeColors = { 0x488b49, 0x356d43, 0x73a747, 0x548f38 };

        /// <summary>
        /// Yalnız Unity: geliştiricinin sahnede düzenlediği boş kıyı yerleşimi (su kareleri ve bölge binalarının yeri).
        /// Boşsa web ile birebir aynı harita kurulur. Yeni oyunda ve kayıt açılırken aynı şekilde uygulanır.
        /// </summary>
        public class SceneOverride { public double Seed; public HashSet<int> Water; public Dictionary<string, Point> Buildings; }
        public static SceneOverride SceneLayout;
        /// <summary>
        /// world.ts openMeadow (3.42): oyuncu yol düzenlemelerinden önce yeniden kurulur. Arazi kimlikleri, nehir ve köprü korunur;
        /// asfalt, bloklar ve süsler kaldırılır, bölge üreticileri oyuncu kıyısına bakan kapılara taşınır, korular yeniden dikilir.
        /// </summary>
        public static void OpenMeadow(MapData map, List<Building> buildings)
        {
            var plot = map.Parcels.First(p => p.Starter);
            Array.Clear(map.BaseRoad, 0, map.BaseRoad.Length);
            Array.Clear(map.RoadKind, 0, map.RoadKind.Length);
            for (var i = 0; i < map.Tiles.Length; i++) if (map.Tiles[i] != "water") map.Tiles[i] = "grass";
            if (SceneLayout?.Water != null && SceneLayout.Seed == map.Seed)
                for (var i = 0; i < map.Tiles.Length; i++) map.Tiles[i] = SceneLayout.Water.Contains(i) ? "water" : "grass";
            map.BaseTiles = (string[])map.Tiles.Clone();
            map.Blocks = new List<Block>();
            Array.Clear(map.Blocked, 0, map.Blocked.Length);
            var gates = new (string kind, double x)[] { ("materials", 1), ("market", 4), ("processor", 7), ("farm", 11) };
            foreach (var (kind, x) in gates)
            {
                var b = buildings.First(q => q.Kind == kind && q.BuiltBy != "player" && q.District != "east");
                b.Access = new Point(x, plot.Y0);
                b.X = x - Math.Floor(b.W / 2); b.Y = plot.Y0 - b.H;
            }
            if (SceneLayout?.Buildings != null && SceneLayout.Seed == map.Seed)
                foreach (var b in buildings)
                    if (b.BuiltBy != "player" && SceneLayout.Buildings.TryGetValue(b.Id, out var to))
                    {
                        b.Access = new Point(b.Access.X + to.X - b.X, b.Access.Y + to.Y - b.Y);
                        b.X = to.X; b.Y = to.Y;
                    }
            var rng = new Rng(Js.ToUint32(Js.ToInt32(map.Seed) ^ 0x342));
            map.Decor = new List<DecorItem>();
            var n = map.Size;
            for (var y = 0; y < n; y++) for (var x = 0; x < n; x++)
                {
                    if (map.Tiles[y * n + x] == "water" || buildings.Any(b => b.BuiltBy != "player" && x >= b.X && x < b.X + b.W && y >= b.Y && y < b.Y + b.H)) continue;
                    var shore = x <= plot.X1 && y >= plot.Y0 && y <= plot.Y1;
                    var grove = Math.Sin(x * .46 + y * .23) + Math.Cos(y * .52 - x * .14) + Math.Sin((x - y) * .21);
                    if (rng.Next() > (shore ? .05 : .06 + .14 * Js.Max(0, grove))) continue;
                    var tx = x + rng.Range(.28, .72); var ty = y + rng.Range(.28, .72);
                    var height = rng.Range(.52, 1.08); var color = rng.Pick(MeadowTreeColors); var rot = rng.Range(0, 6); var lod = rng.Next(); var variant = rng.Int(0, 2);
                    map.Decor.Add(new DecorItem { Kind = "tree", X = tx, Y = ty, W = .52, H = .52, Height = height, Color = color, Rot = rot, Lod = lod, Variant = variant });
                }
        }

        public static Building CreateBuilding(string id, string kind, Msg name, double x, double y, Point access, bool owned)
        {
            var def = Balance.BUSINESS_DEFS[kind];
            return new Building { Id = id, Kind = kind, Name = name, X = x, Y = y, W = def.W, H = def.H, Access = access, Owned = owned };
        }
    }
}
