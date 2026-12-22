using System;
using System.Collections.Generic;
using System.Linq;
using static CargoDistrict.Sim.CityConfig;

namespace CargoDistrict.Sim
{
    public class PlacementInfo { public bool Ok; public Msg Reason; public double X, Y, W, H; public int Rot; public Point Access; public double Cost, Materials; }
    public class RoadTile { public double X, Y; public string State, Reason; }
    public class RoadTraffic { public double JamNow, JamPeak, FixedPeak; }
    public class RoadPlan
    {
        public string Mode, Kind; public List<RoadTile> Tiles; public double Cost; public bool Ok; public Msg Reason;
        public List<string> Disconnects = new List<string>(); public bool? Connects; public List<string> Reconnects; public bool? UpgradeOnly; public RoadTraffic Traffic;
    }
    public class UndoTile { public int I; public int Prev; }
    public class UndoFrom { public double X, Y, W, H; public int Rot; public Point Access; }
    /// <summary>Son inşa işlemi (kayda yazılmaz). Kind: road | remove | place | move | land</summary>
    public class UndoEntry { public string Kind; public double At, Claimed, Amount; public List<UndoTile> Tiles; public int Code; public string Id; public UndoFrom From; public double Parcel; }
    public class MoveInfo { public bool Ok; public Msg Reason; public double Cost; }
    public class CancelInfo { public bool Ok; public Msg Reason; public double Refund, Returned; }
    public class DemolishInfo { public bool Ok; public Msg Reason; public double Refund; }
    public class DemolishPreview : DemolishInfo { public double Residents; public List<(string product, double qty)> Stock; public List<double> Lines; public int Coverage; }
    public class ParcelInfo { public Parcel Parcel; public bool Owned; public double Usable, Roads, ConnectedRoads, Price; public Check Can; }
    public class UndoInfo { public bool Ok; public Msg Reason; public UndoEntry Entry; public double Refund; }
    public class Footprint { public double X, Y, W, H; public int Rot; }

    /// <summary>src/sim/city.ts — arazi, yol, yerleştirme, inşaat, geri alma.</summary>
    public static class City
    {
        static int Ix(Sim sim, double x, double y) => (int)(y * sim.Map.Size + x);

        public static (double w, double h) FootprintOf(string def, int rot)
        {
            var d = BUILDS[def];
            return rot % 2 != 0 ? (d.H, d.W) : (d.W, d.H);
        }

        public static Point EntranceFor(double x, double y, double w, double h, int rot)
        {
            if (rot == 0) return new Point(x + Math.Floor(w / 2), y + h);
            if (rot == 1) return new Point(x + w, y + Math.Floor(h / 2));
            if (rot == 2) return new Point(x + Math.Floor(w / 2), y - 1);
            return new Point(x - 1, y + Math.Floor(h / 2));
        }

        static Building CoveredBy(Sim sim, double x, double y, string ignoreId = null) =>
            sim.State.Buildings.FirstOrDefault(b => b.Id != ignoreId && x >= b.X && x < b.X + b.W && y >= b.Y && y < b.Y + b.H);

        public static string TileBlockReason(Sim sim, double x, double y, bool forRoad = false, string ignoreId = null)
        {
            var m = sim.Map; var n = m.Size;
            if (x < 0 || y < 0 || x >= n || y >= n) return "r.outOfBounds";
            var i = Ix(sim, x, y);
            var t = m.Tiles[i];
            if (t == "water") return "r.water";
            if (t == "road" && !forRoad) return "r.onRoad";
            if (m.Blocked[i] != 0) return "r.blockedTile";
            if (CoveredBy(sim, x, y, ignoreId) != null) return "r.overlap";
            if (sim.State.Fields != null && sim.State.Fields.Any(f => x >= f.X && x < f.X + 3 && y >= f.Y && y < f.Y + 3)) return "r.onField";
            var c = m.City;
            var inCity = x >= c.X0 && x <= c.X1 && y >= c.Y0 && y <= c.Y1;
            if (sim.State.Layout == 6 && !sim.OwnsTile(x, y)) return "r.notOwned";
            if (forRoad && inCity) return null;
            if (!sim.OwnsTile(x, y) && t != "lot") return inCity ? "r.cityLotOnly" : "r.notOwned";
            return null;
        }

        public static PlacementInfo CheckPlacement(Sim sim, string def, double x, double y, int rot, string moveId = null)
        {
            var d = BUILDS[def];
            var founding = def == "depot" && Founding.FirstDepotPending(sim);
            var (w, h) = FootprintOf(def, rot);
            var access = EntranceFor(x, y, w, h, rot);
            var mv = moveId != null ? sim.Building(moveId) : null;
            var sameSpot = mv != null && mv.X == x && mv.Y == y;
            var cost = moveId != null ? (sameSpot ? RotateCost(def) : MoveCost(def)) : founding ? 0 : d.Cost;
            PlacementInfo Base(bool ok, Msg reason) => new PlacementInfo { Ok = ok, Reason = reason, X = x, Y = y, W = w, H = h, Rot = rot, Access = access, Cost = cost, Materials = moveId != null || founding ? 0 : d.Materials };
            PlacementInfo Bad(string k, params (string, object)[] p) => Base(false, Msg.Of(k, p));
            if (moveId == null && !founding)
            {
                var lk = Services.BuildLock(sim, def);
                if (!lk.Ok) return Base(false, lk.Reason);
            }
            else if (moveId != null && sameSpot && (mv.Rot ?? 0) == rot) return Bad("r.moveNoChange");
            for (var yy = y; yy < y + h; yy++)
                for (var xx = x; xx < x + w; xx++)
                {
                    var r = TileBlockReason(sim, xx, yy, false, moveId);
                    if (r != null) return Bad(r);
                }
            var n = sim.Map.Size;
            if (founding)
            {
                if (Founding.Meadow(sim) && y == sim.Map.Parcels.First(p => p.Starter).Y0) return Bad("found319.clearEntrance");
                var ep = TileBlockReason(sim, access.X, access.Y, true);
                if (ep != null) return Bad(ep);
                if (sim.Map.Tiles[Ix(sim, access.X, access.Y)] == "road") return Bad("found319.clearEntrance");
                return Base(true, null);
            }
            if (access.X < 0 || access.Y < 0 || access.X >= n || access.Y >= n || sim.Map.Tiles[Ix(sim, access.X, access.Y)] != "road") return Bad("r.entranceNoRoad");
            if (!sim.Connected(access)) return Bad("r.disconnected");
            if (!sim.CanAfford(cost)) return Bad("r.noMoney", ("amount", cost));
            return Base(true, null);
        }

        public static double MoveCost(string def) => Js.Round((BUILDS[def].Cost * MOVE.costShare) / 50) * 50;
        public static double RotateCost(string def) => Js.Max(50, Js.Round(MoveCost(def) / 2 / 50) * 50);

        public static string DefOf(Building b) => b.Kind == "house" || b.Kind == "market" || b.Kind == "depot" || Services.IsService(b.Kind) ? b.Kind : null;

        static bool ActiveC(Contract c) => c.Status == "accepted" || c.Status == "in_transit";

        public static MoveInfo MoveInfoOf(Sim sim, Building b)
        {
            if (Logistics.ActiveFlight(sim, b.Id) != null) return new MoveInfo { Reason = Msg.Of("ops.busy") };
            var def = b.BuiltBy == "player" && b.Construction == null ? DefOf(b) : null;
            if (def == null) return new MoveInfo { Reason = Msg.Of("r.cannotMove") };
            var cost = MoveCost(def);
            MoveInfo No(string k) => new MoveInfo { Reason = Msg.Of(k), Cost = cost };
            if (b.Upgrade != null || b.DepotWorks != null) return No("r.moveUpgrading");
            if (sim.State.Contracts.Any(c => ActiveC(c) && (c.SourceId == b.Id || c.DestId == b.Id))) return No("r.moveActive");
            if (b.Kind == "depot" && sim.VehiclesAt(b).Any(v => v.State != "idle")) return No("r.moveVehiclesOut");
            if (sim.State.Vehicles.Any(v => v.Back != null && !v.Back.Loaded && v.Back.FromId == b.Id)) return No("r.moveBackhaul");
            return new MoveInfo { Ok = true, Cost = cost };
        }

        static void ParkAt(Sim sim, Building b)
        {
            foreach (var v in sim.VehiclesAt(b))
            {
                v.Pos = new Pose { X = b.Access.X + 0.5, Y = b.Access.Y + 0.5, Heading = 0 }; v.PrevPos = v.Pos.Clone();
                v.Path = new List<Point> { b.Access.Clone() }; v.PathIndex = 0; v.SegProgress = 0;
            }
        }

        public static Check MoveBuilding(Sim sim, string id, double x, double y, int rot)
        {
            var b = sim.Building(id);
            if (b == null) return Check.No("r.notFound");
            var info = MoveInfoOf(sim, b);
            if (!info.Ok) return Check.No(info.Reason);
            var p = CheckPlacement(sim, DefOf(b), x, y, rot, id);
            if (!p.Ok) return Check.No(p.Reason);
            var rotated = b.X == p.X && b.Y == p.Y;
            sim.Expense(p.Cost, "move");
            RecordUndo(sim, new UndoEntry { Kind = "move", Id = b.Id, From = new UndoFrom { X = b.X, Y = b.Y, W = b.W, H = b.H, Rot = (int)(b.Rot ?? 0), Access = b.Access.Clone() }, Amount = p.Cost });
            b.X = p.X; b.Y = p.Y; b.W = p.W; b.H = p.H; b.Rot = rot; b.Access = p.Access;
            sim.Emit(new GameEvent("building_moved", ("id", b.Id), ("rotated", rotated)));
            if (b.Kind == "depot") foreach (var v in sim.VehiclesAt(b)) v.TargetBuildingId = b.Id;
            if (b.Kind == "depot") ParkAt(sim, b);
            sim.InvalidateRoutes();
            sim.Notify("success", Msg.Of(rotated ? "n.rotated" : "n.moved", ("name", b.Name), ("amount", p.Cost)), $"move-{b.Id}", 0);
            foreach (var l in sim.State.Lines)
            {
                if (l.SourceId != b.Id && l.DestId != b.Id) continue;
                var a = sim.Building(l.SourceId); var d = sim.Building(l.DestId);
                var ok = a != null && d != null && !double.IsInfinity(sim.RouteTiles(a.Access, d.Access));
                sim.Notify(ok ? "info" : "warning", Msg.Of(ok ? "n.lineRerouted" : "n.lineNoRoute", ("n", l.Num)), $"line-mv-{l.Id}", 0);
            }
            return Check.Yes();
        }

        public static Check PlaceBuilding(Sim sim, string def, double x, double y, int rot)
        {
            var p = CheckPlacement(sim, def, x, y, rot);
            if (!p.Ok)
            {
                if (p.Reason?.K == "r.noMoney") sim.Notify("error", p.Reason, "no-money");
                return Check.No(p.Reason ?? Msg.Of("r.cannotPlace"));
            }
            var d = BUILDS[def];
            if (def == "depot" && Founding.FirstDepotPending(sim))
            {
                var db = World.CreateBuilding(sim.NewId("pb"), "depot", Msg.Of("place.depotMain"), x, y, p.Access, true);
                db.W = p.W; db.H = p.H; db.Rot = rot; db.BuiltBy = "player";
                db.Stock["materials"] = CITY.starterMaterials;
                sim.State.Chapter.Flags.Add("foundingDepotPlaced");
                sim.State.Buildings.Add(db);
                sim.State.Vehicles.Add(Fleet.CreateVehicle(sim, "van", db));
                sim.InvalidateRoutes();
                if (!Founding.Meadow(sim)) sim.SeedStarterContracts();
                sim.Emit(new GameEvent("depot_built"));
                return new Check { Ok = true, Id = db.Id };
            }
            sim.Expense(d.Cost, "construction");
            var b = World.CreateBuilding(sim.NewId("pb"), "site", Msg.Of("site.name", ("what", Msg.Of($"build.{def}"))), x, y, p.Access, false);
            b.W = p.W; b.H = p.H; b.Rot = rot; b.BuiltBy = "player";
            b.Construction = new Construction { Def = def, Required = d.Materials, Delivered = 0, Phase = "materials", PhaseTime = 0, Paid = d.Cost, StartedAt = sim.State.Time };
            sim.State.Buildings.Add(b);
            sim.InvalidateRoutes();
            PlanSupply(sim, b);
            RecordUndo(sim, new UndoEntry { Kind = "place", Id = b.Id, Amount = d.Cost });
            sim.Emit(new GameEvent("construction_started", ("id", b.Id)));
            sim.Notify("info", Msg.Of("n.siteStarted", ("what", Msg.Of($"build.{def}")), ("n", d.Materials)), $"site-{b.Id}", 0);
            return new Check { Ok = true, Id = b.Id };
        }

        public static (List<Contract> contracts, double inbound, double need) SiteSupply(Sim sim, Building site)
        {
            var cs = sim.State.Contracts.Where(c => c.Internal == true && c.DestId == site.Id && ActiveC(c)).ToList();
            var inbound = cs.Aggregate(0.0, (a, c) => a + (c.Quantity - c.Delivered));
            var con = site.Construction;
            return (cs, inbound, Js.Max(0, con.Required - con.Delivered - inbound));
        }

        public class MaterialSource { public Building B; public double Avail, Tiles; }
        public static List<MaterialSource> MaterialSources(Sim sim, Building site)
        {
            var list = sim.State.Buildings.Where(b => (b.Kind == "depot" && b.Owned) || b.Kind == "materials")
                .Select(b => new MaterialSource { B = b, Avail = sim.Available(b, "materials"), Tiles = sim.RouteTiles(b.Access, site.Access) })
                .Where(s => s.Avail > 0 && !double.IsInfinity(s.Tiles) && !double.IsNaN(s.Tiles)).ToList();
            Js.StableSortBy(list, (a, b) => { var c = (a.B.Kind == "depot" ? 0 : 1) - (b.B.Kind == "depot" ? 0 : 1); return c != 0 ? c : a.Tiles - b.Tiles; });
            return list;
        }

        public static void PlanSupply(Sim sim, Building site)
        {
            if (site.Construction == null || site.Construction.Phase != "materials") return;
            var (contracts, _, need) = SiteSupply(sim, site);
            if (need <= 0 || contracts.Count >= 4) return;
            foreach (var src in MaterialSources(sim, site))
            {
                if (need <= 0) break;
                var qty = Js.Min(need, src.Avail);
                if (qty < Js.Min(need, 4)) continue;
                var c = Sim.BlankContract(sim.NewId("c"), src.B.Id, site.Id, "materials", qty, 0, 0, 0, sim.State.Time, double.PositiveInfinity, src.Tiles);
                c.Internal = true;
                c.Status = "accepted";
                c.AcceptedAt = sim.State.Time;
                c.Deadline = null;
                c.ReservedRemaining = qty;
                src.B.Reserved["materials"] = src.B.Reserved.Get("materials", 0) + qty;
                sim.State.Contracts.Add(c);
                need -= qty;
            }
        }

        public static void OnSiteUnload(Sim sim, Building site, double amount)
        {
            var con = site.Construction;
            if (con == null) return;
            con.Delivered = Js.Min(con.Required, con.Delivered + amount);
            if (con.Delivered >= con.Required && con.Phase == "materials")
            {
                con.Phase = "frame";
                con.PhaseTime = 0;
                sim.Notify("info", Msg.Of("n.siteMaterialsDone", ("what", Msg.Of($"build.{con.Def}"))), $"site-mat-{site.Id}", 0);
            }
        }

        static void ExpireSupply(Sim sim, Contract c)
        {
            var src = sim.Building(c.SourceId);
            if (src != null) src.Reserved[c.Product] = Js.Max(0, src.Reserved.Get(c.Product, 0) - c.ReservedRemaining);
            c.ReservedRemaining = 0;
            c.Status = "expired";
            c.FinishedAt = sim.State.Time;
        }

        static void ReleaseSiteSupply(Sim sim, Building b)
        {
            foreach (var c in sim.State.Contracts)
            {
                if (c.Internal != true || c.DestId != b.Id || c.Status != "accepted" || !string.IsNullOrEmpty(c.VehicleId)) continue;
                ExpireSupply(sim, c);
            }
        }

        static void CompleteSite(Sim sim, Building b)
        {
            ReleaseSiteSupply(sim, b);
            var con = b.Construction;
            var d = BUILDS[con.Def];
            if (con.Def == "bridge") { OpenBridge(sim, b); return; }
            var count = sim.State.Buildings.Count(x => x.Kind == d.Kind && x.BuiltBy == "player") + 1;
            b.Kind = d.Kind;
            b.Construction = null;
            b.Stock = new JsMap<double>();
            b.Reserved = new JsMap<double>();
            if (d.Kind == "house")
            {
                b.Residents = 0;
                b.Name = Msg.Of("place.house", ("n", count));
                b.Level = 1;
                b.Dev = new HouseDev();
            }
            else if (d.Kind == "market")
            {
                b.Name = Msg.Of("place.playerMarket", ("n", count));
                b.Stock["processed_food"] = 0;
                b.Sales = new SalesState();
            }
            else if (Services.IsService(d.Kind))
            {
                b.Name = Msg.Of($"place.{d.Kind}", ("n", count));
                if (d.Kind == "fun") { b.Stock[FUN.product] = 0; b.Sales = new SalesState(); b.Service = 0; }
            }
            else
            {
                b.Owned = true;
                b.Name = Msg.Of("place.depotN", ("n", sim.OwnedDepots().Count + 1));
            }
            sim.InvalidateRoutes();
            sim.Emit(new GameEvent("construction_completed", ("id", b.Id), ("kind", b.Kind)));
            if (d.Kind == "depot") sim.Emit(new GameEvent("depot_built"));
            sim.Notify("success", Msg.Of("n.siteDone", ("name", b.Name)), $"site-done-{b.Id}", 0);
        }

        // ---------------------------------------------------------------- köprü

        public static Building BridgeBuilding(Sim sim) => sim.State.Buildings.FirstOrDefault(b => b.Kind == "bridge" || b.Construction?.Def == "bridge");

        public static Check BridgeStartInfo(Sim sim)
        {
            var d = BUILDS["bridge"];
            Check R(bool ok, Msg reason = null) => new Check { Ok = ok, Reason = reason, Amount = d.Cost };
            if (sim.State.Bridge != "none") return R(false, Msg.Of("r.bridgeStarted"));
            var b = BridgeBuilding(sim);
            if (b == null) return R(false, Msg.Of("r.notFound"));
            if (!sim.Connected(b.Access)) return R(false, Msg.Of("r.disconnected"));
            if (!sim.CanAfford(d.Cost)) return R(false, Msg.Of("r.noMoney", ("amount", d.Cost)));
            return R(true);
        }

        public static Check StartBridge(Sim sim)
        {
            var info = BridgeStartInfo(sim);
            if (!info.Ok) return info;
            var b = BridgeBuilding(sim);
            var d = BUILDS["bridge"];
            sim.Expense(d.Cost, "bridge");
            sim.Undo = null;
            b.Kind = "site";
            b.BuiltBy = null;
            b.Construction = new Construction { Def = "bridge", Required = d.Materials, Delivered = 0, Phase = "materials", PhaseTime = 0, Paid = d.Cost, StartedAt = sim.State.Time };
            sim.State.Bridge = "building";
            PlanSupply(sim, b);
            sim.Emit(new GameEvent("construction_started", ("id", b.Id)));
            sim.Notify("info", Msg.Of("n.bridgeStarted", ("n", d.Materials)), "bridge-start", 0);
            return Check.Yes();
        }

        static void OpenBridge(Sim sim, Building b)
        {
            var br = sim.Map.Bridge;
            b.Kind = "bridge";
            b.Construction = null;
            b.Open = true;
            b.Stock = new JsMap<double>();
            b.Reserved = new JsMap<double>();
            sim.State.Bridge = "done";
            SetRoadEdit(sim, Ix(sim, br.X, br.Y), 1);
            OnRoadsChanged(sim, new List<int>());
            sim.Emit(new GameEvent("construction_completed", ("id", b.Id), ("kind", "bridge")));
            sim.Emit(new GameEvent("bridge_opened"));
            sim.Notify("success", Msg.Of("n.bridgeOpened"), "bridge-open", 0);
        }

        // ---------------------------------------------------------------- iptal ve yıkım

        public static CancelInfo CancelInfoOf(Sim sim, Building b)
        {
            var con = b.Construction;
            if (con == null) return new CancelInfo { Reason = Msg.Of("r.notFound") };
            if (con.Def == "bridge") return new CancelInfo { Reason = Msg.Of("r.bridgeNoCancel"), Returned = con.Delivered };
            var moving = sim.State.Contracts.Any(c => c.Internal == true && c.DestId == b.Id && !string.IsNullOrEmpty(c.VehicleId) && ActiveC(c));
            var refund = Js.Round(con.Paid * BUILDS[con.Def].RefundRatio);
            if (moving) return new CancelInfo { Reason = Msg.Of("r.siteVehicleEnRoute"), Refund = refund, Returned = con.Delivered };
            return new CancelInfo { Ok = true, Refund = refund, Returned = con.Delivered };
        }

        public static Check CancelConstruction(Sim sim, string id)
        {
            var b = sim.Building(id);
            if (b == null || b.Construction == null) return Check.No("r.notFound");
            var info = CancelInfoOf(sim, b);
            if (!info.Ok) return Check.No(info.Reason);
            foreach (var c in sim.State.Contracts)
            {
                if (c.Internal != true || c.DestId != b.Id || !ActiveC(c)) continue;
                var src = sim.Building(c.SourceId);
                if (src != null) src.Reserved["materials"] = Js.Max(0, src.Reserved.Get("materials", 0) - c.ReservedRemaining);
                c.ReservedRemaining = 0; c.Status = "expired"; c.FinishedAt = sim.State.Time;
            }
            ReturnMaterials(sim, b.Construction.Delivered);
            sim.Income(info.Refund, "refund");
            if (sim.Undo?.Kind == "place" && sim.Undo.Id == b.Id) sim.Undo = null;
            sim.State.Buildings = sim.State.Buildings.Where(x => x.Id != b.Id).ToList();
            sim.InvalidateRoutes();
            sim.Notify("info", Msg.Of("n.siteCancelled", ("amount", info.Refund), ("n", info.Returned)), $"site-cancel-{b.Id}", 0);
            return Check.Yes();
        }

        static void ReturnMaterials(Sim sim, double amount)
        {
            if (amount <= 0) return;
            var main = sim.OwnedDepots().FirstOrDefault();
            var left = amount;
            if (main != null)
            {
                var room = Js.Max(0, Math.Floor(sim.DepotStorage(main) - sim.DepotUsed(main)));
                var put = Js.Min(room, left);
                main.Stock["materials"] = main.Stock.Get("materials", 0) + put;
                left -= put;
            }
            if (left > 0) sim.Income(left * Balance.PRODUCTS["materials"].UnitValue, "refund");
        }

        public static DemolishInfo DemolishInfoOf(Sim sim, Building b)
        {
            if (Logistics.ActiveFlight(sim, b.Id) != null) return new DemolishInfo { Reason = Msg.Of("ops.busy") };
            if (b.BuiltBy != "player" || b.Construction != null) return new DemolishInfo { Reason = Msg.Of("r.cannotDemolish") };
            var id = DefOf(b);
            if (id == null) return new DemolishInfo { Reason = Msg.Of("r.cannotDemolish") };
            var def = BUILDS[id];
            var refund = Js.Round(def.Cost * def.RefundRatio);
            DemolishInfo No(string k) => new DemolishInfo { Reason = Msg.Of(k), Refund = refund };
            if (b.Upgrade != null || b.DepotWorks != null) return No("r.demolishUpgrading");
            var touching = sim.State.Contracts.Any(c => ActiveC(c) && (c.SourceId == b.Id || c.DestId == b.Id) && !(!string.IsNullOrEmpty(c.LineId) && string.IsNullOrEmpty(c.VehicleId) && c.Loaded == 0));
            if (touching) return No("r.demolishActive");
            if (sim.State.Vehicles.Any(v => v.Back != null && !v.Back.Loaded && v.Back.FromId == b.Id)) return No("r.moveBackhaul");
            if (b.Kind == "depot")
            {
                if (sim.VehiclesAt(b).Count > 0) return No("r.demolishVehicles");
                if (sim.DepotUsed(b) > 0) return No("r.demolishStock");
            }
            return new DemolishInfo { Ok = true, Refund = refund };
        }

        public static DemolishPreview DemolishPreviewOf(Sim sim, Building b)
        {
            var info = DemolishInfoOf(sim, b);
            var stock = new List<(string, double)>();
            if (b.Kind != "depot") foreach (var kv in b.Stock) if (kv.Value >= 1) stock.Add((kv.Key, Math.Floor(kv.Value)));
            var lines = sim.State.Lines.Where(l => l.SourceId == b.Id || l.DestId == b.Id).Select(l => l.Num).ToList();
            var coverage = sim.State.Buildings.Count(h => h.Kind == "house" && h.Id != b.Id && (h.Svc?.Get("market") == b.Id || (h.Svc != null && h.Svc.Values.Contains(b.Id))));
            return new DemolishPreview { Ok = info.Ok, Reason = info.Reason, Refund = info.Refund, Residents = b.Kind == "house" ? Math.Floor(b.Residents ?? 0) : 0, Stock = stock, Lines = lines, Coverage = coverage };
        }

        public static Check Demolish(Sim sim, string id)
        {
            var b = sim.Building(id);
            if (b == null) return Check.No("r.notFound");
            var info = DemolishInfoOf(sim, b);
            if (!info.Ok) return Check.No(info.Reason);
            foreach (var c in sim.State.Contracts) if (c.Status == "open" && (c.SourceId == b.Id || c.DestId == b.Id)) c.Status = "expired";
            foreach (var l in sim.State.Lines.Where(x => x.SourceId == b.Id || x.DestId == b.Id).ToList())
            {
                Lines.Delete(sim, l.Id);
                sim.Notify("info", Msg.Of("n.lineRemovedDemolish", ("n", l.Num)), $"line-rm-{l.Id}", 0);
            }
            sim.Income(info.Refund, "refund");
            if (sim.Undo != null && sim.Undo.Id != null && sim.Undo.Id == b.Id) sim.Undo = null;
            sim.State.Buildings = sim.State.Buildings.Where(x => x.Id != b.Id).ToList();
            sim.InvalidateRoutes();
            sim.Emit(new GameEvent("building_demolished", ("id", b.Id), ("kind", b.Kind)));
            sim.Notify("info", Msg.Of("n.demolished", ("name", b.Name), ("amount", info.Refund)), $"demolish-{b.Id}", 0);
            return Check.Yes();
        }

        // ---------------------------------------------------------------- arazi

        public static double ParcelPrice(Sim sim, double id)
        {
            var p = sim.Map.Parcels.FirstOrDefault(x => x.Id == id);
            if (p == null) return double.PositiveInfinity;
            var bought = Js.Max(0, sim.State.Land.Owned.Count - 1);
            return Js.Round(((LAND.basePrice + LAND.stepPrice * bought) * (p.Corner ? LAND.cornerMul : 1)) / 50) * 50;
        }

        public static ParcelInfo ParcelInfoOf(Sim sim, double id)
        {
            var m = sim.Map;
            var p = m.Parcels.First(x => x.Id == id);
            double usable = 0, roads = 0, connectedRoads = 0;
            for (var y = p.Y0; y <= p.Y1; y++)
                for (var x = p.X0; x <= p.X1; x++)
                {
                    var i = Ix(sim, x, y);
                    if (m.Tiles[i] == "road") { roads++; if (sim.Connected(new Point(x, y))) connectedRoads++; }
                    else if (m.Tiles[i] != "water" && m.Blocked[i] == 0 && CoveredBy(sim, x, y) == null) usable++;
                }
            var owned = sim.State.Land.Owned.Contains(id);
            var city = m.City;
            var touchesCity = p.X1 + 1 >= city.X0 && p.X0 - 1 <= city.X1 && p.Y1 + 1 >= city.Y0 && p.Y0 - 1 <= city.Y1 && !p.Corner;
            var touchesOwned = m.Parcels.Any(q => sim.State.Land.Owned.Contains(q.Id) && Math.Abs(q.Gx - p.Gx) + Math.Abs(q.Gy - p.Gy) == 1);
            var price = ParcelPrice(sim, id);
            var can = Check.Yes();
            if (owned) can = Check.No("r.parcelOwned");
            else if (p.X0 >= m.EastX && sim.State.Bridge != "done") can = Check.No("r.needBridge");
            else if (sim.Level < p.UnlockLevel) can = Check.No(Msg.Of("r.levelRequired", ("level", p.UnlockLevel)));
            else if (!touchesOwned && (sim.State.Layout == 6 || !touchesCity)) can = Check.No("r.parcelNotAdjacent");
            else if (!sim.CanAfford(price)) can = Check.No(Msg.Of("r.noMoney", ("amount", price)));
            return new ParcelInfo { Parcel = p, Owned = owned, Usable = usable, Roads = roads, ConnectedRoads = connectedRoads, Price = price, Can = can };
        }

        public static Check BuyParcel(Sim sim, double id)
        {
            var info = ParcelInfoOf(sim, id);
            if (!info.Can.Ok) return info.Can;
            sim.Expense(info.Price, "land");
            sim.State.Land.Owned.Add(id);
            Neighborhood.SnapshotParcel(sim, id);
            RecordUndo(sim, new UndoEntry { Kind = "land", Parcel = id, Amount = info.Price });
            sim.Emit(new GameEvent("land_bought", ("parcel", id)));
            sim.Notify("success", Msg.Of("n.landBought", ("amount", info.Price)), $"land-{id}", 0);
            return Check.Yes();
        }

        // ---------------------------------------------------------------- yollar

        public static List<Point> RoadLine(Point a, Point b, bool flip)
        {
            var pts = new List<Point>();
            void Push(double x, double y) { if (!pts.Any(p => p.X == x && p.Y == y)) pts.Add(new Point(x, y)); }
            void RunX(double y, double x0, double x1) { var s = x1 >= x0 ? 1 : -1; for (var x = x0; ; x += s) { Push(x, y); if (x == x1) break; } }
            void RunY(double x, double y0, double y1) { var s = y1 >= y0 ? 1 : -1; for (var y = y0; ; y += s) { Push(x, y); if (y == y1) break; } }
            if (!flip) { RunX(a.Y, a.X, b.X); RunY(b.X, a.Y, b.Y); }
            else { RunY(a.X, a.Y, b.Y); RunX(b.Y, a.X, b.X); }
            return pts;
        }

        public const int MAX_ROAD_TILES = 60;

        public static bool PreferredRoadFlip(Sim sim, Point a, Point b, string kind, bool flip)
        {
            if (a.X == b.X || a.Y == b.Y) return flip;
            if (PlanRoad(sim, a, b, kind, flip).Ok) return flip;
            return PlanRoad(sim, a, b, kind, !flip).Ok ? !flip : flip;
        }

        public static RoadPlan PlanRoad(Sim sim, Point a, Point b, string kind, bool flip = false, bool upgradeOnly = false)
        {
            var R = ROADS[kind];
            var n = sim.Map.Size;
            var line = RoadLine(a, b, flip);
            var tiles = new List<RoadTile>();
            double cost = 0;
            string firstBad = null;
            foreach (var p in line)
            {
                if (p.X < 0 || p.Y < 0 || p.X >= n || p.Y >= n) { tiles.Add(new RoadTile { X = p.X, Y = p.Y, State = "invalid", Reason = "r.outOfBounds" }); firstBad ??= "r.outOfBounds"; continue; }
                var i = Ix(sim, p.X, p.Y);
                if (sim.Map.Tiles[i] == "road")
                {
                    if (R.Code > sim.Map.RoadKind[i] && sim.State.Layout == 6 && !sim.OwnsTile(p.X, p.Y)) { tiles.Add(new RoadTile { X = p.X, Y = p.Y, State = "invalid", Reason = "r.notOwned" }); firstBad ??= "r.notOwned"; continue; }
                    if (R.Code > sim.Map.RoadKind[i]) { tiles.Add(new RoadTile { X = p.X, Y = p.Y, State = "upgrade" }); cost += R.CostPerTile - ROADS["local"].CostPerTile; }
                    else tiles.Add(new RoadTile { X = p.X, Y = p.Y, State = "existing" });
                    continue;
                }
                if (upgradeOnly) { tiles.Add(new RoadTile { X = p.X, Y = p.Y, State = "invalid", Reason = "r.upgradeOnlyRoad" }); firstBad ??= "r.upgradeOnlyRoad"; continue; }
                var r = TileBlockReason(sim, p.X, p.Y, true);
                if (r != null) { tiles.Add(new RoadTile { X = p.X, Y = p.Y, State = "invalid", Reason = r }); firstBad ??= r; continue; }
                tiles.Add(new RoadTile { X = p.X, Y = p.Y, State = "new" });
                cost += R.CostPerTile;
            }
            var added = new HashSet<int>(tiles.Where(t => t.State == "new").Select(t => Ix(sim, t.X, t.Y)));
            var connects = true;
            var reconnects = new List<string>();
            if (added.Count > 0)
            {
                var seen = ReachAfter(sim, added, new HashSet<int>());
                connects = added.Any(i => seen[i] != 0);
                reconnects = sim.State.Buildings.Where(x => !sim.Connected(x.Access) && seen[Ix(sim, x.Access.X, x.Access.Y)] != 0).Select(x => x.Id).ToList();
            }
            var peak = Traffic.Compute(sim.Map, sim.State.Buildings, 18);
            double jamNow = 0, jamPeak = 0, fixedPeak = 0;
            foreach (var t in tiles)
            {
                if (t.State != "upgrade" && t.State != "existing") continue;
                var i = Ix(sim, t.X, t.Y);
                if (Traffic.CongestionAt(sim.Map, i) < 0.999) jamNow++;
                if (peak.Factor[i] < 0.999)
                {
                    jamPeak++;
                    if (t.State == "upgrade" && peak.Load[i] <= TRAFFIC.capacity["main"]) fixedPeak++;
                }
            }
            RoadPlan Base(bool ok, Msg reason) => new RoadPlan { Mode = "build", Kind = kind, Tiles = tiles, Cost = cost, Connects = connects, Reconnects = reconnects, UpgradeOnly = upgradeOnly, Traffic = new RoadTraffic { JamNow = jamNow, JamPeak = jamPeak, FixedPeak = fixedPeak }, Ok = ok, Reason = reason };
            if (sim.Level < R.UnlockLevel) return Base(false, Msg.Of("r.levelRequired", ("level", R.UnlockLevel)));
            if (line.Count > MAX_ROAD_TILES) return Base(false, Msg.Of("r.roadTooLong", ("n", MAX_ROAD_TILES)));
            if (firstBad != null) return Base(false, Msg.Of(firstBad));
            if (!tiles.Any(t => t.State == "new" || t.State == "upgrade")) return Base(false, Msg.Of(upgradeOnly ? "r.upgradeNothing" : "r.roadNothing"));
            if (!sim.CanAfford(cost)) return Base(false, Msg.Of("r.noMoney", ("amount", cost)));
            return Base(true, null);
        }

        static readonly int[][] Dirs = { new[] { 1, 0 }, new[] { -1, 0 }, new[] { 0, 1 }, new[] { 0, -1 } };

        static byte[] ReachAfter(Sim sim, HashSet<int> added, HashSet<int> removed)
        {
            var m = sim.Map; var n = m.Size;
            var depots = sim.OwnedDepots();
            var main = depots.FirstOrDefault(d => d.Name.K == "place.depotMain") ?? depots.FirstOrDefault();
            var seen = new byte[n * n];
            if (main == null) return seen;
            bool IsRoad(int i) => (m.Tiles[i] == "road" || added.Contains(i)) && !removed.Contains(i);
            var s0 = Ix(sim, main.Access.X, main.Access.Y);
            var q = new List<int>();
            if (IsRoad(s0)) { q.Add(s0); seen[s0] = 1; }
            while (q.Count > 0)
            {
                var i = q[q.Count - 1]; q.RemoveAt(q.Count - 1);
                var x = i % n; var y = (i - x) / n;
                foreach (var d in Dirs)
                {
                    int nx = x + d[0], ny = y + d[1];
                    if (nx < 0 || ny < 0 || nx >= n || ny >= n) continue;
                    var j = ny * n + nx;
                    if (seen[j] == 0 && IsRoad(j)) { seen[j] = 1; q.Add(j); }
                }
            }
            return seen;
        }

        static void SetRoadEdit(Sim sim, int i, int k)
        {
            World.ApplyRoadEdits(sim.Map, new List<RoadEdit> { new RoadEdit { I = i, K = k } });
            if (k == 0 && sim.State.Terrain != null && sim.State.Terrain.Contains(-i - 1)) sim.Map.Tiles[i] = "grass";
            var list = sim.State.RoadEdits;
            var ex = list.FirstOrDefault(e => e.I == i);
            if (ex != null) ex.K = k; else list.Add(new RoadEdit { I = i, K = k });
            if (sim.Map.BaseRoad[i] == k) sim.State.RoadEdits = list.Where(e => e.I != i).ToList();
        }

        public static Check ApplyRoad(Sim sim, Point a, Point b, string kind, bool flip = false, bool upgradeOnly = false)
        {
            var plan = PlanRoad(sim, a, b, kind, flip, upgradeOnly);
            if (!plan.Ok) return Check.No(plan.Reason);
            var code = ROADS[kind].Code;
            var built = 0;
            var undo = new List<UndoTile>();
            foreach (var t in plan.Tiles)
            {
                if (t.State != "new" && t.State != "upgrade") continue;
                var i = Ix(sim, t.X, t.Y);
                undo.Add(new UndoTile { I = i, Prev = sim.Map.RoadKind[i] });
                SetRoadEdit(sim, i, code);
                built++;
            }
            sim.Expense(plan.Cost, "roads");
            RecordUndo(sim, new UndoEntry { Kind = "road", Tiles = undo, Amount = plan.Cost, Code = code });
            OnRoadsChanged(sim, new List<int>());
            sim.Emit(new GameEvent("road_built", ("tiles", (double)built)));
            return Check.Yes();
        }

        public static RoadPlan PlanRoadRemoval(Sim sim, Point a, Point b, bool flip = false)
        {
            var n = sim.Map.Size;
            var line = RoadLine(a, b, flip);
            var tiles = new List<RoadTile>();
            double refund = 0;
            string firstBad = null;
            var entrances = new HashSet<int>(sim.State.Buildings.Select(x => Ix(sim, x.Access.X, x.Access.Y)));
            var occupied = new HashSet<int>();
            foreach (var v in sim.State.Vehicles)
            {
                var pi = (int)v.PathIndex;
                if (pi < v.Path.Count) occupied.Add(Ix(sim, v.Path[pi].X, v.Path[pi].Y));
                if (pi + 1 < v.Path.Count && v.SegProgress > 0) occupied.Add(Ix(sim, v.Path[pi + 1].X, v.Path[pi + 1].Y));
                var ct = Contracts.CurrentTile(v);
                occupied.Add(Ix(sim, ct.X, ct.Y));
            }
            foreach (var p in line)
            {
                if (p.X < 0 || p.Y < 0 || p.X >= n || p.Y >= n) continue;
                var i = Ix(sim, p.X, p.Y);
                if (sim.Map.Tiles[i] != "road") continue;
                string reason = null;
                if (sim.Map.BaseRoad[i] != 0) reason = "r.cityRoad";
                else if (CoveredBy(sim, p.X, p.Y) != null) reason = "r.roadIsBridge";
                else if (entrances.Contains(i)) reason = "r.roadIsEntrance";
                else if (occupied.Contains(i)) reason = "r.roadHasVehicle";
                if (reason != null) { tiles.Add(new RoadTile { X = p.X, Y = p.Y, State = "invalid", Reason = reason }); firstBad ??= reason; continue; }
                tiles.Add(new RoadTile { X = p.X, Y = p.Y, State = "remove" });
                var k = sim.Map.RoadKind[i] == 2 ? ROADS["main"] : ROADS["local"];
                refund += Js.Round(k.CostPerTile * k.RefundRatio);
            }
            var removeSet = new HashSet<int>(tiles.Where(t => t.State == "remove").Select(t => Ix(sim, t.X, t.Y)));
            var disconnects = removeSet.Count > 0 ? DisconnectedAfter(sim, removeSet) : new List<string>();
            RoadPlan Base(bool ok, Msg reason) => new RoadPlan { Mode = "remove", Kind = "local", Tiles = tiles, Cost = refund, Disconnects = disconnects, Ok = ok, Reason = reason };
            if (firstBad != null) return Base(false, Msg.Of(firstBad));
            if (removeSet.Count == 0) return Base(false, Msg.Of("r.roadNothingToRemove"));
            return Base(true, null);
        }

        static List<string> DisconnectedAfter(Sim sim, HashSet<int> removed)
        {
            if (sim.OwnedDepots().Count == 0) return new List<string>();
            var seen = ReachAfter(sim, new HashSet<int>(), removed);
            return sim.State.Buildings.Where(b => sim.Connected(b.Access) && seen[Ix(sim, b.Access.X, b.Access.Y)] == 0).Select(b => b.Id).ToList();
        }

        public static Check ApplyRoadRemoval(Sim sim, Point a, Point b, bool flip = false)
        {
            var plan = PlanRoadRemoval(sim, a, b, flip);
            if (!plan.Ok) return Check.No(plan.Reason);
            var removed = new List<int>();
            var undo = new List<UndoTile>();
            foreach (var t in plan.Tiles)
            {
                if (t.State != "remove") continue;
                var i = Ix(sim, t.X, t.Y);
                undo.Add(new UndoTile { I = i, Prev = sim.Map.RoadKind[i] });
                SetRoadEdit(sim, i, 0);
                removed.Add(i);
            }
            sim.Income(plan.Cost, "refund");
            RecordUndo(sim, new UndoEntry { Kind = "remove", Tiles = undo, Amount = plan.Cost });
            OnRoadsChanged(sim, removed);
            sim.Emit(new GameEvent("road_removed", ("tiles", (double)removed.Count)));
            foreach (var id in plan.Disconnects)
            {
                var bb = sim.Building(id);
                if (bb != null) sim.Notify("warning", Msg.Of("n.disconnected", ("name", bb.Name)), $"disc-{id}", 0);
            }
            return Check.Yes();
        }

        public static void OnRoadsChanged(Sim sim, List<int> removed)
        {
            sim.InvalidateRoutes();
            var flags = sim.State.Chapter.Flags;
            if (flags.Contains("meadow342") && !flags.Contains("meadowDispatch") && Founding.Connected(sim))
            {
                flags.Add("meadowDispatch");
                sim.SeedStarterContracts();
            }
            var rem = new HashSet<int>(removed);
            foreach (var v in sim.State.Vehicles)
            {
                var moving = v.State == "to_pickup" || v.State == "to_delivery" || v.State == "returning";
                if (!moving) continue;
                var hit = v.Path.Skip((int)v.PathIndex + 1).Any(p => rem.Contains(Ix(sim, p.X, p.Y)));
                var target = sim.Building(v.TargetBuildingId);
                if (target == null) continue;
                if (hit || removed.Count == 0) Fleet.RouteVehicle(sim, v, target, v.State);
            }
            RetryStuck(sim);
        }

        public static void RetryStuck(Sim sim)
        {
            foreach (var v in sim.State.Vehicles)
            {
                if (v.State != "no_route") continue;
                var target = sim.Building(v.TargetBuildingId) ?? sim.Building(v.HomeDepotId);
                if (target == null) continue;
                var st = v.Resume ?? (v.ContractId != null ? (v.Cargo > 0 ? "to_delivery" : "to_pickup") : "returning");
                var p = sim.Path(Contracts.CurrentTile(v), target.Access);
                if (p != null) Fleet.RouteVehicle(sim, v, target, st);
            }
        }

        // ---------------------------------------------------------------- öneri

        public static Footprint SuggestPlacement(Sim sim, string def, List<double> parcelIds = null)
        {
            var m = sim.Map;
            if (def == "depot" && parcelIds == null && Founding.FirstDepotPending(sim))
            {
                var f = Founding.SuggestDepot(sim, (s, d, x, y, rot) => CheckPlacement(s, d, x, y, rot), (x, y) => TileBlockReason(sim, x, y, true) != null);
                if (f != null) return new Footprint { X = f.X, Y = f.Y, Rot = f.Rot, W = f.W, H = f.H };
            }
            var ids = parcelIds ?? sim.State.Land.Owned;
            var cands = new List<Point>();
            foreach (var p in m.Parcels.Where(p => ids.Contains(p.Id)))
                for (var y = p.Y0; y <= p.Y1; y++) for (var x = p.X0; x <= p.X1; x++) cands.Add(new Point(x, y));
            if (parcelIds == null)
            {
                var n = m.Size;
                for (var i = 0; i < n * n; i++) if (m.Tiles[i] == "lot") cands.Add(new Point(i % n, Math.Floor((double)i / n)));
            }
            var svc = BUILDS[def].Service != null || def == "market";
            Footprint best = null; double bestScore = 0;
            foreach (var c in cands)
                for (var rot = 0; rot < 4; rot++)
                {
                    var p = CheckPlacement(sim, def, c.X, c.Y, rot);
                    if (!(p.Ok || p.Reason?.K == "r.noMoney")) continue;
                    if (!svc) return new Footprint { X = p.X, Y = p.Y, Rot = rot, W = p.W, H = p.H };
                    var spot = new Building { X = p.X, Y = p.Y, W = p.W, H = p.H, Access = p.Access };
                    double score = Services.PreviewCoverage(sim, def, spot)?.Houses.Count ?? 0;
                    if (best == null || score > bestScore) { best = new Footprint { X = p.X, Y = p.Y, Rot = rot, W = p.W, H = p.H }; bestScore = score; }
                }
            return best;
        }

        static readonly int[][] RunDirs = { new[] { 0, 1 }, new[] { 0, -1 }, new[] { 1, 0 }, new[] { -1, 0 } };
        public static Point SuggestRoadStart(Sim sim, List<double> parcelIds = null)
        {
            var m = sim.Map; var n = m.Size;
            var ids = parcelIds ?? sim.State.Land.Owned;
            Point best = null; double bestRun = 0;
            foreach (var p in m.Parcels.Where(q => ids.Contains(q.Id)))
            {
                bool InP(double x, double y) => x >= p.X0 && x <= p.X1 && y >= p.Y0 && y <= p.Y1;
                bool Free(double x, double y) => InP(x, y) && m.Tiles[Ix(sim, x, y)] != "road" && TileBlockReason(sim, x, y, true) == null;
                for (var y = p.Y0 - 1; y <= p.Y1 + 1; y++)
                    for (var x = p.X0 - 1; x <= p.X1 + 1; x++)
                    {
                        if (x < 0 || y < 0 || x >= n || y >= n || m.Tiles[Ix(sim, x, y)] != "road" || !sim.Connected(new Point(x, y))) continue;
                        foreach (var d in RunDirs)
                        {
                            var run = 0;
                            while (run < 12 && Free(x + d[0] * (run + 1), y + d[1] * (run + 1))) run++;
                            if (run > 0 && (best == null || run > bestRun)) { best = new Point(x, y); bestRun = run; }
                        }
                    }
            }
            return best;
        }

        // ---------------------------------------------------------------- geri alma

        static double ClaimedCount(Sim sim) => sim.State.Chapter.Claimed.Count + (sim.State.Chapter2?.Claimed.Count ?? 0);

        static void RecordUndo(Sim sim, UndoEntry e)
        {
            e.At = sim.State.Time;
            e.Claimed = ClaimedCount(sim);
            sim.Undo = e;
        }

        public static UndoInfo UndoInfoOf(Sim sim)
        {
            var e = sim.Undo;
            UndoInfo No(string k, JsMap<object> p = null) => new UndoInfo { Reason = new Msg { K = k, P = p }, Entry = e };
            if (e == null) return No("r.undoNothing");
            if (sim.State.Time - e.At > UNDO.windowSec) return No("r.undoExpired");
            if (ClaimedCount(sim) != e.Claimed) return No("r.undoReward");
            var n = sim.Map.Size;
            if (e.Kind == "road")
            {
                var entrances = new HashSet<int>(sim.State.Buildings.Select(x => Ix(sim, x.Access.X, x.Access.Y)));
                var used = VehicleTiles(sim);
                foreach (var t in e.Tiles)
                {
                    if (sim.Map.RoadKind[t.I] != e.Code) return No("r.undoChanged");
                    if (t.Prev == 0 && entrances.Contains(t.I)) return No("r.undoEntrance");
                    if (t.Prev == 0 && used.Contains(t.I)) return No("r.undoVehicle");
                }
                return new UndoInfo { Ok = true, Entry = e, Refund = e.Amount };
            }
            if (e.Kind == "remove")
            {
                foreach (var t in e.Tiles)
                {
                    var x = t.I % n; var y = (t.I - x) / n;
                    if (sim.Map.Tiles[t.I] == "road" || CoveredBy(sim, x, y) != null || sim.Map.Blocked[t.I] != 0) return No("r.undoChanged");
                }
                if (!sim.CanAfford(e.Amount)) return new UndoInfo { Reason = Msg.Of("r.noMoney", ("amount", e.Amount)), Entry = e };
                return new UndoInfo { Ok = true, Entry = e, Refund = -e.Amount };
            }
            if (e.Kind == "place")
            {
                var b = sim.Building(e.Id);
                if (b?.Construction == null) return No("r.undoChanged");
                if (b.Construction.Delivered > 0) return No("r.undoMaterials");
                if (sim.State.Contracts.Any(c => c.DestId == b.Id && ActiveC(c) && (!string.IsNullOrEmpty(c.VehicleId) || c.Loaded > 0))) return No("r.undoHauling");
                return new UndoInfo { Ok = true, Entry = e, Refund = e.Amount };
            }
            if (e.Kind == "move")
            {
                var b = sim.Building(e.Id);
                if (b == null) return No("r.undoChanged");
                var mv = MoveInfoOf(sim, b);
                if (!mv.Ok) return No(mv.Reason.K, mv.Reason.P);
                for (var yy = e.From.Y; yy < e.From.Y + e.From.H; yy++)
                    for (var xx = e.From.X; xx < e.From.X + e.From.W; xx++) if (TileBlockReason(sim, xx, yy, false, b.Id) != null) return No("r.undoChanged");
                if (sim.Map.Tiles[Ix(sim, e.From.Access.X, e.From.Access.Y)] != "road") return No("r.undoChanged");
                return new UndoInfo { Ok = true, Entry = e, Refund = e.Amount };
            }
            var pp = sim.Map.Parcels.First(x => x.Id == e.Parcel);
            bool InP(double x, double y) => x >= pp.X0 && x <= pp.X1 && y >= pp.Y0 && y <= pp.Y1;
            if (sim.State.Buildings.Any(b => b.BuiltBy == "player" && InP(b.X, b.Y))) return No("r.undoLandUsed");
            if (sim.State.Terrain != null && sim.State.Terrain.Any(v => { var ti = Math.Abs(v) - 1; return InP(ti % n, Math.Floor(ti / n)); })) return No("r.undoLandUsed");
            if (sim.State.RoadEdits.Any(r => { var x = r.I % n; return InP(x, (r.I - x) / n); })) return No("r.undoLandUsed");
            return new UndoInfo { Ok = true, Entry = e, Refund = e.Amount };
        }

        static HashSet<int> VehicleTiles(Sim sim)
        {
            var output = new HashSet<int>();
            foreach (var v in sim.State.Vehicles)
            {
                var ct = Contracts.CurrentTile(v);
                output.Add(Ix(sim, ct.X, ct.Y));
                for (var k = (int)v.PathIndex; k < v.Path.Count; k++) output.Add(Ix(sim, v.Path[k].X, v.Path[k].Y));
            }
            return output;
        }

        public static Check UndoLast(Sim sim)
        {
            var info = UndoInfoOf(sim);
            if (!info.Ok) return Check.No(info.Reason);
            var e = info.Entry;
            sim.Undo = null;
            if (e.Kind == "road" || e.Kind == "remove")
            {
                foreach (var t in e.Tiles) SetRoadEdit(sim, t.I, t.Prev);
                if (e.Kind == "road") sim.RevertExpense(e.Amount, "roads");
                else sim.RevertIncome(e.Amount, "refund");
                OnRoadsChanged(sim, e.Kind == "road" ? e.Tiles.Where(t => t.Prev == 0).Select(t => t.I).ToList() : new List<int>());
            }
            else if (e.Kind == "place")
            {
                var b = sim.Building(e.Id);
                foreach (var c in sim.State.Contracts)
                {
                    if (c.Internal != true || c.DestId != b.Id || !ActiveC(c)) continue;
                    ExpireSupply(sim, c);
                }
                sim.State.Buildings = sim.State.Buildings.Where(x => x.Id != b.Id).ToList();
                sim.RevertExpense(e.Amount, "construction");
                sim.InvalidateRoutes();
            }
            else if (e.Kind == "move")
            {
                var b = sim.Building(e.Id);
                b.X = e.From.X; b.Y = e.From.Y; b.W = e.From.W; b.H = e.From.H; b.Rot = e.From.Rot; b.Access = e.From.Access.Clone();
                if (b.Kind == "depot") ParkAt(sim, b);
                sim.RevertExpense(e.Amount, "move");
                sim.InvalidateRoutes();
            }
            else
            {
                sim.State.Land.Owned = sim.State.Land.Owned.Where(x => x != e.Parcel).ToList();
                Neighborhood.DropParcelSnapshot(sim, e.Parcel);
                sim.RevertExpense(e.Amount, "land");
            }
            sim.Notify("info", Msg.Of("n.undone"), "undo", 0);
            return Check.Yes();
        }

        // ---------------------------------------------------------------- şehir zamanlayıcı

        public static void Tick(Sim sim, double dt)
        {
            foreach (var b in sim.State.Buildings.ToList())
            {
                var con = b.Construction;
                if (con == null || con.Phase == "materials") continue;
                con.PhaseTime += dt;
                var d = BUILDS[con.Def];
                if (con.Phase == "foundation" && con.PhaseTime >= d.FoundationSec) { con.Phase = "frame"; con.PhaseTime = 0; }
                else if (con.Phase == "frame" && con.PhaseTime >= d.FrameSec) CompleteSite(sim, b);
            }
            Upgrade.Tick(sim, dt);
            var acc = sim.CityAcc + dt;
            if (acc < 1) { sim.CityAcc = acc; return; }
            sim.CityAcc = 0;
            foreach (var b in sim.State.Buildings.ToList())
            {
                if (b.Construction?.Phase == "materials") PlanSupply(sim, b);
                else if (b.Upgrade?.Phase == "materials") Upgrade.PlanSupply(sim, b);
            }
            Services.Update(sim, 1);
            Identity.Tick(sim, 1);
            Services.TickFires(sim, 1);
            Lines.Tick(sim);
            Chapter.Tick(sim);
            FreePlay.Tick(sim);
        }

        public static string SiteActivity(Sim sim, Building b)
        {
            var phase = b.Kind == "site" ? b.Construction?.Phase : b.Kind == "house" ? b.Upgrade?.Phase : b.DepotWorks?.Phase;
            if (phase == null) return null;
            if (phase != "materials") return "working";
            var inbound = sim.State.Contracts.Any(c => c.DestId == b.Id && !string.IsNullOrEmpty(c.VehicleId) && (c.Status == "accepted" || c.Status == "in_transit"));
            return inbound ? "working" : "waiting";
        }

        public static (int stage, double frac) SiteStage(Building b)
        {
            var con = b.Construction;
            if (con == null) return (5, 1);
            var d = BUILDS[con.Def];
            if (con.Phase == "materials")
            {
                var f = con.Delivered / con.Required;
                if (f <= 0) return (1, 0);
                if (f < STAGES.foundationShare) return (2, f / STAGES.foundationShare);
                return (3, (f - STAGES.foundationShare) / (1 - STAGES.foundationShare));
            }
            if (con.Phase == "foundation") return (3, 1);
            return (4, Js.Min(1, con.PhaseTime / d.FrameSec));
        }

        public static (double assigned, double onboard) SiteInbound(Sim sim, Building b)
        {
            double assigned = 0, onboard = 0;
            foreach (var c in sim.State.Contracts)
            {
                if (c.DestId != b.Id || string.IsNullOrEmpty(c.VehicleId) || (c.Status != "accepted" && c.Status != "in_transit")) continue;
                assigned++;
                var v = sim.Vehicle(c.VehicleId);
                if (v?.ContractId == c.Id && v.CargoProduct == c.Product) onboard += v.Cargo;
            }
            return (assigned, onboard);
        }
    }
}
