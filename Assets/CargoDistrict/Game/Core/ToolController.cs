using System;
using System.Collections.Generic;
using System.Linq;
using CargoDistrict.Sim;
using UnityEngine;
using SimCore = CargoDistrict.Sim.Sim;

namespace CargoDistrict.Game
{
    /// <summary>
    /// Seçim ve inşa araçları. Tüm kurallar simülasyondan okunur (City.CheckPlacement, PlanRoad, Fields.PlaceReason, DemolishInfoOf);
    /// burada yalnız önizleme ve onay akışı vardır: dokun/sürükle → önizleme (yeşil/kırmızı + bedel) → "Onayla".
    /// </summary>
    public class ToolController : MonoBehaviour
    {
        public string Mode { get; private set; } = "select"; // select | build | road | remove | field | terrain
        public string BuildDef { get; private set; }
        public string Crop { get; private set; } = "wheat";
        public int Rot { get; private set; }
        public string RoadKind = "local";
        /// <summary>3.43 peyzaj taslağı (yalnız boş kıyı şehirlerinde).</summary>
        public Landscape.Draft Terrain { get; private set; }

        public (string kind, string id)? Selection { get; private set; }
        public event Action Changed;

        /// <summary>Onay bekleyen işlem (null = yok).</summary>
        public class PendingOp { public string Title; public double Cost; public bool Ok; public string Reason; public Action Apply; }
        public PendingOp Pending { get; private set; }

        GameController gc; CameraRig rig; VehicleView vehicles;
        SimCore Sim => gc.Sim;
        GameObject ghostRoot; readonly List<GameObject> ghosts = new List<GameObject>();
        Material okMat, badMat, selMat, waterMat;
        Point roadA, roadB; bool roadFlip; double tileX = -1, tileY = -1;

        public void Init(GameController g, CameraRig r, VehicleView v)
        {
            gc = g; rig = r; vehicles = v;
            rig.Tapped += OnTap;
            rig.ToolCapturesDrag = () => Mode == "road" || Mode == "remove" || (Mode == "terrain" && Terrain.Brush != "pond");
            rig.DragBegan += p => { if (Mode == "terrain") { AddTerrain(TileAt(p)); return; } roadA = TileAt(p); roadB = roadA; PreviewRoad(); };
            rig.DragMoved += p => { var t = TileAt(p); if (Mode == "terrain") { AddTerrain(t); return; } if (roadB == null || t.X != roadB.X || t.Y != roadB.Y) { roadB = t; PreviewRoad(); } };
            rig.DragEnded += p => { if (Mode == "terrain" || roadA == null) return; roadB = TileAt(p); PreviewRoad(); };
            gc.SimReplaced += _ => { SetMode("select"); };
            okMat = Mats.Ghost(new Color(0.28f, 0.88f, 0.81f, 0.45f));
            badMat = Mats.Ghost(new Color(0.95f, 0.3f, 0.25f, 0.45f));
            selMat = Mats.Ghost(new Color(1f, 0.96f, 0.86f, 0.35f));
            waterMat = Mats.Ghost(new Color(0.13f, 0.8f, 0.93f, 0.55f));
            ghostRoot = new GameObject("Ghosts"); ghostRoot.transform.SetParent(transform, false);
        }

        static Point TileAt(Vector3 w) { var (x, y) = Grid.Map(w); return new Point(Math.Floor(x), Math.Floor(y)); }

        public void SetMode(string mode, string arg = null)
        {
            Mode = mode; Pending = null; ClearGhosts();
            if (mode == "build") BuildDef = arg;
            if (mode == "field" && arg != null) Crop = arg;
            if (mode == "terrain") { var h = Terrain?.History; Terrain = Landscape.NewDraft(arg ?? "stream"); if (h != null) Terrain.History = h; }
            else Terrain = null;
            if (mode != "select") Selection = null;
            tileX = tileY = -1;
            GateMarker();
            Changed?.Invoke();
        }

        /// <summary>Kuruluşta sıradaki bağlantı kapısını haritada gösterir.</summary>
        void GateMarker()
        {
            if (Mode != "road" || Sim == null || Founding.Phase(Sim) != "roads") return;
            var exit = Founding.RoadExit(Sim); if (exit == null) return;
            Ghost(exit.X, exit.Y, 1, 1, true, 0.12); Ghost(exit.X + 0.35, exit.Y + 0.35, 0.3, 0.3, true, 1.6);
        }

        public void Select(string kind, string id) { Selection = id == null ? ((string, string)?)null : (kind, id); Mode = "select"; Pending = null; ClearGhosts(); Changed?.Invoke(); ShowSelection(); }

        public void RotateBuild() { Rot = (Rot + 1) % 4; if (tileX >= 0) PreviewBuild(tileX, tileY); }

        public void Confirm()
        {
            var p = Pending; if (p == null || !p.Ok) return;
            p.Apply();
            gc.Touched();
            Pending = null; ClearGhosts();
            if (Mode == "build" && BuildDef == "depot" && Founding.Phase(Sim) == "roads") SetMode("road"); // kuruluş: depodan sonra yol
            GateMarker();
            Changed?.Invoke();
        }

        // ------------------------------------------------------------------ 3.41 rota önerisi
        /// <summary>Kuruluşta depo ile sıradaki kapı arasındaki yolu önizler ("Rotayı öner"); yapmak oyuncunun onayına bağlıdır.</summary>
        public void SuggestRoute()
        {
            var depot = Sim.OwnedDepots().FirstOrDefault(); var exit = Founding.RoadExit(Sim);
            if (depot == null || exit == null || Founding.Phase(Sim) != "roads") return;
            if (Mode != "road") SetMode("road");
            // en ucuz rota; binaların dibinden geçen her kare bir kare ücreti kadar cezalıdır, böylece yol mümkünse araya boşluk bırakır
            var n = Sim.Map.Size; double best = double.MaxValue; var from = depot.Access; var flip = Founding.Meadow(Sim);
            void Try(Point a, bool f)
            {
                var plan = City.PlanRoad(Sim, a, exit, RoadKind, f); if (!plan.Ok) return;
                var score = plan.Cost + CityConfig.ROADS[RoadKind].CostPerTile * plan.Tiles.Count(t => HugsBuilding(t.X, t.Y, depot.Access, exit));
                if (score < best) { best = score; from = a; flip = f; }
            }
            Try(depot.Access, flip); Try(depot.Access, !flip);
            if (Sim.Connected(depot.Access))
                for (var i = 0; i < Sim.Map.Tiles.Length; i++)
                    if (Sim.Map.Tiles[i] == "road" && Sim.Connected(new Point(i % n, i / n))) { Try(new Point(i % n, i / n), false); Try(new Point(i % n, i / n), true); }
            roadA = from; roadB = exit; PreviewRoad(flip);
            rig.Frame(Grid.W((roadA.X + exit.X + 1) / 2, (roadA.Y + exit.Y + 1) / 2), rig.Distance);
        }

        /// <summary>Var olan yol değilse ve bir binaya bitişikse doğru; kapı kareleri sayılmaz.</summary>
        bool HugsBuilding(double x, double y, Point a, Point b)
        {
            if ((x == a.X && y == a.Y) || (x == b.X && y == b.Y) || Sim.Map.Tiles[(int)(y * Sim.Map.Size + x)] == "road") return false;
            return Sim.State.Buildings.Any(q => x >= q.X - 1 && x <= q.X + q.W && y >= q.Y - 1 && y <= q.Y + q.H);
        }

        // ------------------------------------------------------------------ 3.43 peyzaj
        void AddTerrain(Point t)
        {
            var p = Terrain.Points; if (p.Count > 0 && p[p.Count - 1].X == t.X && p[p.Count - 1].Y == t.Y) return;
            p.Add(t); PreviewTerrain();
        }

        void PreviewTerrain()
        {
            ClearGhosts(); Pending = null;
            var d = Terrain;
            if (d.Points.Count > 0)
            {
                var plan = Landscape.Propose(Sim, d); var n = Sim.Map.Size;
                foreach (var i in plan.Indices)
                {
                    var bad = plan.Split || plan.Blocked.Contains(i);
                    Ghost(i % n, i / n, 1, 1, !bad, 0.065);
                    if (!bad && d.Brush != "fill") ghosts[ghosts.Count - 1].GetComponent<Renderer>().sharedMaterial = waterMat;
                }
                Pending = new PendingOp
                {
                    Title = Loc.T("terrain." + d.Brush) + " · " + Loc.T("terrain.ready", ("n", plan.Indices.Count)), Ok = plan.Ok,
                    Reason = plan.Ok ? null : Loc.T(plan.Blocked.Count > 0 ? "terrain.block" : plan.Split ? "terrain.split" : "terrain.same"),
                    Apply = () => { Landscape.Paint(Sim, d); },
                };
            }
            Changed?.Invoke();
        }

        public bool CanUndoTerrain => Terrain != null && (Terrain.Points.Count > 0 || Terrain.History.Count > 0);
        public void UndoTerrain()
        {
            if (!CanUndoTerrain) return;
            var d = Terrain;
            if (d.Points.Count > 0) d.Points.RemoveAt(d.Points.Count - 1);
            else if (Landscape.RestoreTerrain(Sim, d.History[d.History.Count - 1])) { d.History.RemoveAt(d.History.Count - 1); gc.Touched(); }
            PreviewTerrain();
        }

        /// <summary>Geri tuşu bu karede bir aracı kapattıysa arayüz ayrıca bir şey kapatmaz.</summary>
        public int CancelFrame { get; private set; } = -1;
        public void Cancel() { if (Pending != null) { Pending = null; if (Terrain != null) Terrain.Points.Clear(); ClearGhosts(); Changed?.Invoke(); } else SetMode("select"); }

        void OnTap(Vector3 ground, Vector2 screen)
        {
            var t = TileAt(ground);
            switch (Mode)
            {
                case "build": PreviewBuild(t.X, t.Y); return;
                case "field": PreviewField(t.X, t.Y); return;
                case "terrain": AddTerrain(t); return;
                case "road": roadA = roadB = t; PreviewRoad(); return;
                case "remove":
                {
                    var b = BuildingAt(t);
                    if (b != null) PreviewDemolish(b); else { roadA = roadB = t; PreviewRoad(); }
                    return;
                }
            }
            // seçim: önce nesne çarpıştırıcıları (araçlar binaların önünde)
            var ray = rig.Cam.ScreenPointToRay(screen);
            var hits = Physics.RaycastAll(ray, 500);
            var pick = hits.OrderBy(h => h.collider.GetComponent<Pickable>()?.Kind == "vehicle" ? 0 : 1).ThenBy(h => h.distance)
                .Select(h => h.collider.GetComponent<Pickable>()).FirstOrDefault(pk => pk != null);
            if (pick != null) { Select(pick.Kind, pick.Id); return; }
            var n = Sim.Map.Size;
            if (t.X >= 0 && t.Y >= 0 && t.X < n && t.Y < n && Sim.Map.ParcelOf != null)
            {
                var pid = Sim.Map.ParcelOf[(int)(t.Y * n + t.X)];
                if (pid >= 0 && !Sim.State.Land.Owned.Contains(pid)) { Select("parcel", pid.ToString()); return; }
            }
            Select(null, null);
        }

        Building BuildingAt(Point t) => Sim.State.Buildings.FirstOrDefault(b => t.X >= b.X && t.X < b.X + b.W && t.Y >= b.Y && t.Y < b.Y + b.H);

        // ------------------------------------------------------------------ önizlemeler
        void PreviewBuild(double x, double y)
        {
            tileX = x; tileY = y;
            var def = CityConfig.BUILDS[BuildDef];
            var (w, h) = City.FootprintOf(BuildDef, Rot);
            // dokunulan kare ayak izinin ortası olsun
            var px = x - Math.Floor((w - 1) / 2); var py = y - Math.Floor((h - 1) / 2);
            var info = City.CheckPlacement(Sim, BuildDef, px, py, Rot);
            ClearGhosts();
            Ghost(px, py, w, h, info.Ok);
            var d = BuildDef; var r = Rot;
            Pending = new PendingOp
            {
                Title = Loc.T("build." + d) != "build." + d ? Loc.T("build." + d) : Loc.T("bkind." + def.Kind), Cost = info.Cost, Ok = info.Ok, Reason = info.Ok ? null : Loc.M(info.Reason),
                Apply = () => { var res = City.PlaceBuilding(Sim, d, px, py, r); if (!res.Ok) Toast(res); },
            };
            Changed?.Invoke();
        }

        void PreviewRoad(bool flip = false)
        {
            ClearGhosts();
            var removing = Mode == "remove";
            // köşeli hatta seçili yön geçersizse geçerli olan diğer yön kullanılır (web 3.24)
            roadFlip = !removing && City.PreferredRoadFlip(Sim, roadA, roadB, RoadKind, flip);
            var plan = removing ? City.PlanRoadRemoval(Sim, roadA, roadB) : City.PlanRoad(Sim, roadA, roadB, RoadKind, roadFlip);
            foreach (var t in plan.Tiles) Ghost(t.X, t.Y, 1, 1, t.State != "invalid" && t.Reason == null, 0.08f);
            var a = roadA; var b = roadB; var kind = RoadKind; var fl = roadFlip;
            Pending = new PendingOp
            {
                Title = Loc.T(removing ? "build.road.remove" : "build.road." + kind) + $" · {plan.Tiles.Count}",
                Cost = plan.Cost, Ok = plan.Ok, Reason = plan.Ok ? null : Loc.M(plan.Reason),
                Apply = () => { var res = removing ? City.ApplyRoadRemoval(Sim, a, b) : City.ApplyRoad(Sim, a, b, kind, fl); if (!res.Ok) Toast(res); },
            };
            Changed?.Invoke();
        }

        void PreviewField(double x, double y)
        {
            var sz = Fields.FIELD_SIZE;
            var fx = x - 1; var fy = y - 1;
            Func<double, double, string> tb = (tx, ty) => City.TileBlockReason(Sim, tx, ty);
            var reason = Fields.PlaceReason(Sim, Crop, fx, fy, tb);
            ClearGhosts(); Ghost(fx, fy, sz, sz, reason == null);
            var crop = Crop;
            Pending = new PendingOp
            {
                Title = Loc.T("crop." + crop), Cost = Fields.CROPS[crop].Cost, Ok = reason == null, Reason = reason == null ? null : Loc.M(reason),
                Apply = () => { var res = Fields.Plant(Sim, crop, fx, fy, tb); if (!res.Ok) Toast(res); },
            };
            Changed?.Invoke();
        }

        void PreviewDemolish(Building b)
        {
            var info = City.DemolishInfoOf(Sim, b);
            ClearGhosts(); Ghost(b.X, b.Y, b.W, b.H, info.Ok, 1.2);
            var id = b.Id;
            Pending = new PendingOp
            {
                Title = Loc.T("info.demolish", ("amount", Loc.Num(info.Refund))) + " · " + Loc.M(b.Name), Cost = -info.Refund, Ok = info.Ok, Reason = info.Ok ? null : Loc.M(info.Reason),
                Apply = () => { var res = City.Demolish(Sim, id); if (!res.Ok) Toast(res); else Select(null, null); },
            };
            Changed?.Invoke();
        }

        /// <summary>Başarısız işlem; arayüz bildirim olarak gösterir.</summary>
        public event Action<string> Failed;
        void Toast(Check c) { var m = Loc.M(c.Reason); if (Failed != null) Failed(m); else Debug.Log(m); }

        // ------------------------------------------------------------------ hayalet kutular
        void Ghost(double x, double y, double w, double h, bool ok, double height = 0.6)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(ghostRoot.transform, false);
            go.transform.position = Grid.W(x + w / 2, y + h / 2, (float)height / 2 + 0.02f);
            go.transform.localScale = new Vector3((float)w - 0.06f, (float)height, (float)h - 0.06f);
            go.GetComponent<Renderer>().sharedMaterial = ok ? okMat : badMat;
            ghosts.Add(go);
        }

        void ClearGhosts() { foreach (var g in ghosts) Destroy(g); ghosts.Clear(); }

        void ShowSelection()
        {
            if (Selection == null) return;
            var (k, id) = Selection.Value;
            if (k == "building" && Sim.Building(id) is Building b) { Ghost(b.X, b.Y, b.W, b.H, true, 0.05); ghosts[ghosts.Count - 1].GetComponent<Renderer>().sharedMaterial = selMat; }
            if (k == "vehicle") rig.Follow(() => vehicles.PositionOf(id));
        }

        void Update()
        {
            if (PointerInput.KeyDown("escape")) { if (Mode != "select") CancelFrame = Time.frameCount; Cancel(); }
            if (PointerInput.KeyDown("r") && Mode == "build") RotateBuild();
            if (PointerInput.KeyDown("space")) gc.TogglePause();
            // seçili bina silinmiş olabilir
            if (Selection is (string k, string id) && k == "building" && Sim != null && Sim.Building(id) == null) Select(null, null);
        }
    }
}
