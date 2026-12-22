using System.Collections.Generic;
using System.Linq;
using System.Text;
using CargoDistrict.Sim;
using UnityEngine;
using SimCore = CargoDistrict.Sim.Sim;

namespace CargoDistrict.Game
{
    /// <summary>
    /// Oyun sırasında değişen şehir: yollar, oyuncunun binaları, tarlalar, oyuncunun suyu ve süsleri. Her katman yalnız imzası değişince kurulur.
    /// Sahnede CityScene varsa ağaçlar, dere, hazır binalar ve zemin oradaki düzenlenebilir nesnelerdir; burada yeniden üretilmez.
    /// Renkler ve bina/araç modelleri: Resources/WorldTheme.asset.
    /// </summary>
    public class WorldView : MonoBehaviour
    {
        SimCore sim;
        GameObject staticRoot, dynRoot, fieldRoot;
        string staticSig, dynSig, fieldSig;
        float fieldTimer, sigTimer;
        const float SigInterval = 0.1f;

        static CityScene Scene => CityScene.I;
        bool SceneMap => Scene != null && Scene.Matches(sim);

        public void Bind(SimCore s)
        {
            sim = s; staticSig = dynSig = fieldSig = null; sigTimer = fieldTimer = 0;
            Rebuild();
        }

        void LateUpdate()
        {
            if (sim == null) return;
            Rebuild();
        }

        void Rebuild()
        {
            sigTimer -= Time.unscaledDeltaTime;
            if (sigTimer <= 0)
            {
                sigTimer = SigInterval;
                var ss = StaticSignature();
                if (ss != staticSig) { staticSig = ss; if (staticRoot) Destroy(staticRoot); staticRoot = BuildStatic(); }
                var ds = DynamicSignature();
                if (ds != dynSig) { dynSig = ds; if (dynRoot) Destroy(dynRoot); dynRoot = BuildDynamic(); }
            }
            fieldTimer -= Time.unscaledDeltaTime;
            if (fieldTimer <= 0)
            {
                fieldTimer = 0.5f;
                var fs = FieldSignature();
                if (fs != fieldSig) { fieldSig = fs; if (fieldRoot) Destroy(fieldRoot); fieldRoot = BuildFields(); }
            }
        }

        // ------------------------------------------------------------------ imzalar
        string StaticSignature()
        {
            var s = sim.State; var e = s.CityEdits; var sb = new StringBuilder();
            sb.Append(sim.Map.Seed).Append('|').Append(s.Layout).Append('|').Append(sim.Map.RoadsVersion).Append('|').Append(s.RoadEdits.Count).Append('|').Append(WorldTheme.Version).Append('|');
            foreach (var id in s.Land.Owned) sb.Append(id).Append(',');
            if (e != null) { sb.Append('|').Append(string.Join(",", e.Removed)).Append(';').Append(string.Join(",", e.Style.Select(kv => kv.Key + kv.Value))); }
            sb.Append('|'); if (s.Terrain != null) foreach (var t in s.Terrain) sb.Append(t).Append(',');
            sb.Append('|'); foreach (var b in s.Buildings) if (b.BuiltBy != null) sb.Append(b.X).Append(',').Append(b.Y).Append(',').Append(b.W).Append(b.H).Append(';');
            sb.Append('|'); foreach (var f in Fields.Of(sim)) sb.Append(f.X).Append(',').Append(f.Y).Append(';');
            sb.Append('|'); foreach (var d in s.Looks.Decor) sb.Append(d.X).Append(',').Append(d.Y).Append(';');
            return sb.ToString();
        }

        string DynamicSignature()
        {
            var sb = new StringBuilder(); sb.Append(Founding.Phase(sim)).Append(WorldTheme.Version).Append('|');
            foreach (var b in sim.State.Buildings)
            {
                sb.Append(b.Id).Append(b.Kind).Append(b.X).Append(',').Append(b.Y).Append(b.W).Append(b.H).Append(b.Level ?? 0);
                if (b.Kind == "depot") sb.Append('d').Append(b.CapacityLevel).Append(b.DockLevel).Append(b.AirLink == true ? 'a' : '-');
                if (b.Construction != null) { var st = City.SiteStage(b); sb.Append('c').Append(st.stage).Append(st.frac >= 0.4 ? '+' : '-'); }
                if (b.Growth != null) sb.Append('g').Append(b.Growth.Stage);
                if (b.Kind == "fun") sb.Append(b.Stock.Get("goods", 0) >= 1 ? 's' : 'e');
                if (b.Upgrade != null) sb.Append('u').Append(b.Upgrade.Phase);
                if (b.Fire != null) sb.Append('f').Append(b.Fire.Phase);
                if (b.Open == true) sb.Append('o');
                if (sim.IsUnlocked(b)) sb.Append('k');
                sb.Append(sim.State.Looks.Buildings.Get(b.Id, ""));
                sb.Append('|');
            }
            foreach (var d in sim.State.Looks.Decor) sb.Append(d.Id).Append(d.Item).Append(d.X).Append(d.Y).Append(d.Rot);
            return sb.ToString();
        }

        string FieldSignature()
        {
            var sb = new StringBuilder();
            foreach (var f in Fields.Of(sim)) sb.Append(f.Id).Append(f.X).Append(f.Y).Append(Fields.Stage(f, sim.State.Time)).Append(f.HarvestAt != null).Append(f.Haul != null).Append('|');
            return sb.ToString();
        }

        /// <summary>Üstüne su, oyuncu yolu, oyuncu binası, tarla ya da süs gelen kareler (web refreshClearings).</summary>
        HashSet<int> Covered()
        {
            var m = sim.Map; var n = m.Size; var set = new HashSet<int>();
            for (var i = 0; i < m.Tiles.Length; i++) if (m.Tiles[i] == "water" || (m.Tiles[i] == "road" && (m.BaseRoad == null || m.BaseRoad[i] == 0))) set.Add(i);
            void Area(double x0, double y0, double w, double h) { for (var y = (int)y0; y < y0 + h; y++) for (var x = (int)x0; x < x0 + w; x++) if (x >= 0 && y >= 0 && x < n && y < n) set.Add(y * n + x); }
            foreach (var b in sim.State.Buildings) if (b.BuiltBy != null) Area(b.X, b.Y, b.W, b.H);
            foreach (var f in Fields.Of(sim)) Area(f.X, f.Y, Fields.FIELD_SIZE, Fields.FIELD_SIZE);
            foreach (var d in sim.State.Looks.Decor) { var sz = Cosmetics.DecorById(d.Item)?.Size ?? 1; Area(d.X, d.Y, sz, sz); }
            return set;
        }

        // ------------------------------------------------------------------ durağan katman
        GameObject BuildStatic()
        {
            var root = new GameObject("World"); root.transform.SetParent(transform, false);
            var m = sim.Map; int n = m.Size;
            var mb = new MeshBatch(); var scene = SceneMap; var covered = Covered();
            if (Scene != null) Scene.Refresh(sim, covered.Contains);
            // dış zemin (sahnede hazır zemin yoksa)
            else mb.Box(Grid.W(n / 2.0, n / 2.0, -0.06f), new Vector3(n + 160, 0.1f, n + 160), 0, Pal.Grass);
            // kent blokları (lot zemin rengi bloğun stiline göre)
            var blockStyle = new string[n * n]; var zone = new byte[n * n];
            foreach (var bl in m.Blocks)
            {
                for (var y = (int)bl.Y0; y <= bl.Y1; y++) for (var x = (int)bl.X0; x <= bl.X1; x++) if (x >= 0 && y >= 0 && x < n && y < n) blockStyle[y * n + x] = bl.Style ?? bl.Zone;
                var r = (byte)(bl.Zone == "industrial" || bl.Style == "farm" ? 3 : bl.Zone == "commercial" ? 2 : 0);
                if (r > 0) for (var y = (int)bl.Y0 - 1; y <= bl.Y1 + 1; y++) for (var x = (int)bl.X0 - 1; x <= bl.X1 + 1; x++) if (x >= 0 && y >= 0 && x < n && y < n && zone[y * n + x] < r) zone[y * n + x] = r;
            }
            var owned = sim.State.Land.Owned;
            for (var y = 0; y < n; y++)
                for (var x = 0; x < n; x++)
                {
                    var i = y * n + x; var t = m.Tiles[i];
                    var p = Grid.Tile(x, y);
                    var parcel = m.ParcelOf != null && m.ParcelOf[i] >= 0 ? m.Parcels.FirstOrDefault(q => q.Id == m.ParcelOf[i]) : null;
                    var locked = parcel != null && !owned.Contains(parcel.Id);
                    Color Tint(Color c) => locked ? Color.Lerp(c, new Color(0.35f, 0.38f, 0.3f), 0.28f) : c;
                    switch (t)
                    {
                        case "road":
                            Road(mb, x, y, m.RoadKind != null ? m.RoadKind[i] : 0, zone[i]);
                            break;
                        case "water":
                            // asıl dere kareleri sahnede hazır nesnedir; oyuncunun kazdığı su burada çizilir
                            if (!scene || m.BaseTiles[i] != "water") mb.Box(p + Vector3.down * 0.015f, new Vector3(1, 0.03f, 1), 0, Pal.Water);
                            break;
                        case "lot":
                            mb.Box(p + Vector3.up * 0.005f, new Vector3(1, 0.01f, 1), 0, Tint(Pal.Ground(blockStyle[i])));
                            break;
                        default:
                            if (locked) mb.Box(p + Vector3.up * 0.002f, new Vector3(1, 0.004f, 1), 0, Tint(Pal.Grass));
                            break;
                    }
                }
            Signals(root.transform);
            // dekor (şehir düzenlemesinde kaldırılanlar gizli; stil değişikliği rengi kaydırır)
            var e = sim.State.CityEdits;
            if (!scene)
                for (var k = 0; k < m.Decor.Count; k++)
                {
                    var key = "d:" + k;
                    if (e != null && e.Removed.Contains(key)) continue;
                    var d = m.Decor[k]; int dx = Mathf.FloorToInt((float)d.X), dy = Mathf.FloorToInt((float)d.Y);
                    if (dx >= 0 && dy >= 0 && dx < n && dy < n && m.Tiles[dy * n + dx] != "water" && covered.Contains(dy * n + dx)) continue;
                    DecorView.Add(mb, d, CityEditsOps.StyleOf(e, key));
                }
            mb.Build("static", root.transform);
            return root;
        }

        // ------------------------------------------------------------------ yollar (web worldRenderer.ts buildRoads)
        bool IsRoad(int x, int y) => Tile(x, y) == "road";

        void Road(MeshBatch mb, int x, int y, int kind, int zone)
        {
            var p = Grid.Tile(x, y);
            var bridge = (Tile(x, y - 1) == "water" && Tile(x, y + 1) == "water") || (Tile(x - 1, y) == "water" && Tile(x + 1, y) == "water");
            var cw = zone == 2 ? 1.26f : 1.18f;
            mb.Box(p + Vector3.up * (bridge ? -0.02f : 0.008f), new Vector3(cw, bridge ? 0.1f : 0.02f, cw), 0, zone == 2 ? Color.Lerp(Pal.Curb, Color.white, 0.3f) : zone == 3 ? Color.Lerp(Pal.Curb, Color.black, 0.25f) : Pal.Curb);
            mb.Box(p + Vector3.up * 0.03f, new Vector3(1, 0.022f, 1), 0, kind == 2 ? Pal.Highway : zone == 3 ? Color.Lerp(Pal.Asphalt, Pal.Highway, 0.6f) : Pal.Asphalt);

            const float top = 0.044f;
            var axis = RoadMarks.Axis(IsRoad, x, y); var main = kind == 2;
            if (axis == 'h' || axis == 'v')
            {
                var h = axis == 'h';
                // off: hattın enine uzaklığı; len: boyu
                void Line(float off, float len, float width, Color c) => mb.Box(p + new Vector3(h ? 0 : off, top, h ? -off : 0), h ? new Vector3(len, 0.006f, width) : new Vector3(width, 0.006f, len), 0, c);
                if (main) { Line(-0.035f, 1, 0.03f, Pal.Yellow); Line(0.035f, 1, 0.03f, Pal.Yellow); Line(-0.43f, 1, 0.025f, Pal.Dash); Line(0.43f, 1, 0.025f, Pal.Dash); }
                else
                {
                    Line(0, 0.42f, 0.05f, Pal.Dash);
                    if (zone == 3) { Line(-0.4f, 1, 0.03f, Pal.Yellow); Line(0.4f, 1, 0.03f, Pal.Yellow); }
                }
                // yan yana iki yol: ortak kenarda ince ayırma çizgisi
                int nx = h ? x : x + 1, ny = h ? y + 1 : y;
                if (IsRoad(nx, ny) && RoadMarks.Axis(IsRoad, nx, ny) == axis) Line(0.5f, 1, 0.03f, Pal.Dash);
            }
            else if (axis == 'x')
                foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    int nx = x + dx, ny = y + dy;
                    if (!IsRoad(nx, ny) || RoadMarks.Axis(IsRoad, nx, ny) != (dx != 0 ? 'h' : 'v')) continue;
                    var q = Grid.Tile(nx, ny);
                    for (var k = -2; k <= 2; k++)
                        mb.Box(q + new Vector3(dy != 0 ? k * 0.17f : -dx * 0.32f, top, dx != 0 ? k * 0.17f : dy * 0.32f), dx != 0 ? new Vector3(0.22f, 0.006f, 0.08f) : new Vector3(0.08f, 0.006f, 0.22f), 0, Pal.Dash);
                }
        }

        /// <summary>Dört yollu kavşak köşelerine trafik lambası, üç yolluya bir dur levhası (web junctions.ts).</summary>
        void Signals(Transform root)
        {
            var th = WorldTheme.Current; if (!th.TrafficLight && !th.StopSign) return;
            var n = sim.Map.Size; const float kerb = 0.545f;
            for (var y = 0; y < n; y++) for (var x = 0; x < n; x++)
            {
                if (!IsRoad(x, y) || RoadMarks.Axis(IsRoad, x, y) != 'x') continue;
                var four = IsRoad(x - 1, y) && IsRoad(x + 1, y) && IsRoad(x, y - 1) && IsRoad(x, y + 1);
                var prefab = four ? th.TrafficLight : th.StopSign; if (!prefab) continue;
                foreach (var (dx, dy) in new[] { (1, 1), (-1, 1), (-1, -1), (1, -1) })
                {
                    if (!IsRoad(x + dx, y) || !IsRoad(x, y + dy) || IsRoad(x + dx, y + dy)) continue;
                    var go = Instantiate(prefab, Grid.W(x + 0.5 + dx * kerb, y + 0.5 + dy * kerb), Quaternion.Euler(0, Grid.Yaw(Mathf.Atan2(-dx, -dy)), 0), root);
                    go.transform.localScale = prefab.transform.localScale * (four ? 0.42f : 0.32f);
                    if (!four) break;
                }
            }
        }

        string Tile(int x, int y) { var n = sim.Map.Size; return x < 0 || y < 0 || x >= n || y >= n ? "grass" : sim.Map.Tiles[y * n + x]; }

        // ------------------------------------------------------------------ binalar
        /// <summary>Küçük başlangıçta kilidi açılmamış işletme görünmez; kuruluşta yalnız ticaret ortakları görünür (web renderer).</summary>
        bool Visible(Building b) => sim.State.SmallStart != true || (sim.IsUnlocked(b) && (Founding.Phase(sim) == null || Founding.VisibleDuringFounding(sim, b)));

        GameObject BuildDynamic()
        {
            var root = new GameObject("Buildings"); root.transform.SetParent(transform, false);
            var mb = new MeshBatch(); var scene = SceneMap;
            foreach (var b in sim.State.Buildings)
            {
                var vis = Visible(b); var busy = b.Construction != null || b.Upgrade != null || b.Fire != null;
                var so = scene && b.BuiltBy == null ? Scene.Building(b.Id) : null;
                if (so && so.GrownModel && (b.Growth?.Stage ?? 0) >= 1) { so.gameObject.SetActive(false); so = null; }
                if (so) so.gameObject.SetActive(vis && !busy);
                if (!vis) continue;
                if (!so || busy)
                {
                    var look = WorldTheme.Current.Look(b.Kind);
                    if (look != null && look.Prefab && b.Construction == null)
                    {
                        var go = Instantiate(look.Prefab, root.transform);
                        go.transform.SetPositionAndRotation(Grid.W(b.X + b.W / 2, b.Y + b.H / 2) + look.PrefabOffset, Quaternion.Euler(0, look.PrefabYaw - (float)(b.Rot ?? 0) * 90, 0));
                        go.transform.localScale = look.Prefab.transform.localScale * look.PrefabScale;
                        foreach (var c in go.GetComponentsInChildren<Collider>()) Destroy(c);
                    }
                    else if (CityModels.Create(sim.Map, b, root.transform) is GameObject model) BuildingView.Extras(mb, b, model, root.transform);
                    else BuildingView.Add(mb, sim, b);
                }
                // seçim için görünmez çarpıştırıcı
                var pick = new GameObject("pick_" + b.Id); pick.transform.SetParent(root.transform, false);
                pick.transform.position = Grid.W(b.X + b.W / 2, b.Y + b.H / 2, 0.5f);
                pick.AddComponent<BoxCollider>().size = new Vector3((float)b.W, 1f, (float)b.H);
                pick.AddComponent<Pickable>().Set("building", b.Id);
            }
            foreach (var d in sim.State.Looks.Decor) DecorView.AddPlaced(mb, d);
            mb.Build("buildings", root.transform);
            return root;
        }

        GameObject BuildFields()
        {
            var root = new GameObject("Fields"); root.transform.SetParent(transform, false);
            var mb = new MeshBatch();
            var t = sim.State.Time;
            foreach (var f in Fields.Of(sim))
            {
                var sz = Fields.FIELD_SIZE; var c = Grid.W(f.X + sz / 2.0, f.Y + sz / 2.0);
                mb.Box(c + Vector3.up * 0.02f, new Vector3(sz - 0.1f, 0.04f, sz - 0.1f), 0, Mats.Hex(0x8a6a44));
                var stage = (float)Fields.Stage(f, t);
                var crop = f.Crop == "corn" ? Mats.Hex(0xd8c040) : f.Crop == "sunflower" ? Mats.Hex(0xf0c419) : Mats.Hex(0xc9b458);
                var col = Color.Lerp(Mats.Hex(0x6f9f3e), crop, stage / 3f);
                var h = 0.05f + stage * 0.09f;
                if (f.HarvestAt != null) h *= 1 - (float)(Fields.HarvestProgress(f, t) ?? 0);
                for (var r = 0; r < sz * 2; r++) mb.Box(Grid.W(f.X + 0.25 + r * 0.5, f.Y + sz / 2.0, 0.04f + h / 2), new Vector3(0.28f, h, sz - 0.3f), 0, col);
                var go = new GameObject("pick_" + f.Id); go.transform.SetParent(root.transform, false);
                go.transform.position = c + Vector3.up * 0.2f;
                go.AddComponent<BoxCollider>().size = new Vector3(sz, 0.4f, sz);
                go.AddComponent<Pickable>().Set("field", f.Id);
            }
            if (!mb.Empty) mb.Build("fields", root.transform);
            return root;
        }
    }

    /// <summary>Seçilebilir nesne etiketi (bina, araç, tarla).</summary>
    public class Pickable : MonoBehaviour
    {
        public string Kind, Id;
        public void Set(string kind, string id) { Kind = kind; Id = id; }
    }
}
