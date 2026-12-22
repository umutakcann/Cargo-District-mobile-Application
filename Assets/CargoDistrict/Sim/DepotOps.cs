using System;
using System.Collections.Generic;
using System.Linq;
using static CargoDistrict.Sim.Balance;

namespace CargoDistrict.Sim
{
    public class DepotPlacementCheck { public bool Ok; public Msg Reason; public Point Access; public double Cost; }
    public class DepotUpgradeInfo { public bool Ok; public Msg Reason; public double Cost, Level, Max; }
    public class CargoAction { public string Phase, Product; public double Units, Progress; }

    /// <summary>src/sim/build.ts (depo yerleştirme/yükseltme) ve src/sim/depotControl.ts (depodan sevk, rampa önceliği).</summary>
    public static class DepotOps
    {
        public static DepotPlacementCheck CheckPlacement(Sim sim, double x, double y)
        {
            var (w, h) = DEPOT.footprint;
            var n = sim.Map.Size;
            var cost = DEPOT.buildCost;
            DepotPlacementCheck Bad(string k, params (string, object)[] p) => new DepotPlacementCheck { Reason = Msg.Of(k, p), Cost = cost };
            if (sim.Level < DEPOT.buildUnlockLevel) return Bad("r.levelRequired", ("level", DEPOT.buildUnlockLevel));
            if (x < 0 || y < 0 || x + w > n || y + h > n) return Bad("r.outOfBounds");
            for (var yy = y; yy < y + h; yy++)
                for (var xx = x; xx < x + w; xx++)
                {
                    var t = sim.Map.Tiles[(int)(yy * n + xx)];
                    if (t == "road") return Bad("r.onRoad");
                    if (sim.State.Buildings.Any(b => xx >= b.X && xx < b.X + b.W && yy >= b.Y && yy < b.Y + b.H)) return Bad("r.overlap");
                    if (t != "lot") return Bad("r.notLot");
                }
            var cands = new List<Point>();
            for (var xx = x; xx < x + w; xx++) { cands.Add(new Point(xx, y - 1)); cands.Add(new Point(xx, y + h)); }
            for (var yy = y; yy < y + h; yy++) { cands.Add(new Point(x - 1, yy)); cands.Add(new Point(x + w, yy)); }
            var access = cands.FirstOrDefault(p => p.X >= 0 && p.Y >= 0 && p.X < n && p.Y < n && sim.Map.Tiles[(int)(p.Y * n + p.X)] == "road");
            if (access == null) return Bad("r.noRoadAccess");
            var home = sim.OwnedDepots().FirstOrDefault();
            if (home != null && double.IsInfinity(sim.RouteTiles(access, home.Access))) return Bad("r.disconnected");
            if (!sim.CanAfford(cost)) return new DepotPlacementCheck { Reason = Msg.Of("r.noMoney", ("amount", cost)), Access = access, Cost = cost };
            return new DepotPlacementCheck { Ok = true, Access = access, Cost = cost };
        }

        public static Check PlaceDepot(Sim sim, double x, double y)
        {
            var chk = CheckPlacement(sim, x, y);
            if (!chk.Ok || chk.Access == null)
            {
                if (chk.Reason?.K == "r.noMoney") sim.Notify("error", chk.Reason, "no-money");
                return Check.No(chk.Reason ?? Msg.Of("r.cannotPlace"));
            }
            sim.Expense(chk.Cost, "depot_build");
            var count = sim.OwnedDepots().Count + 1;
            var b = World.CreateBuilding(sim.NewId("pb"), "depot", Msg.Of("place.depotN", ("n", (double)count)), x, y, chk.Access, true);
            sim.State.Buildings.Add(b);
            sim.Emit(new GameEvent("depot_built"));
            sim.Notify("success", Msg.Of("n.depotBuilt", ("depot", b.Name)), $"build-{b.Id}", 0);
            return Check.Yes();
        }

        public static DepotUpgradeInfo UpgradeInfo(Sim sim, string depotId, string kind)
        {
            var b = sim.Building(depotId);
            if (b == null || b.Kind != "depot" || !b.Owned) return new DepotUpgradeInfo { Reason = Msg.Of("r.notFound") };
            var level = kind == "capacity" ? b.CapacityLevel : b.DockLevel;
            var costs = kind == "capacity" ? DEPOT.capacityUpgradeCost : DEPOT.dockUpgradeCost;
            double max = costs.Length - 1;
            if (b.DepotWorks != null) return new DepotUpgradeInfo { Reason = Msg.Of("works.running"), Level = level, Max = max };
            if (level >= max) return new DepotUpgradeInfo { Reason = Msg.Of("r.maxLevel"), Level = level, Max = max };
            var cost = costs[(int)level + 1];
            var need = DEPOT.upgradeUnlockLevel[(int)level + 1];
            if (sim.Level < need) return new DepotUpgradeInfo { Reason = Msg.Of("r.levelRequired", ("level", need)), Cost = cost, Level = level, Max = max };
            if (!sim.CanAfford(cost)) return new DepotUpgradeInfo { Reason = Msg.Of("r.noMoney", ("amount", cost)), Cost = cost, Level = level, Max = max };
            return new DepotUpgradeInfo { Ok = true, Cost = cost, Level = level, Max = max };
        }

        public static Check UpgradeDepot(Sim sim, string depotId, string kind)
        {
            var b = sim.Building(depotId);
            if (b == null || b.Kind != "depot" || !b.Owned) return Check.No("r.notFound");
            var info = UpgradeInfo(sim, depotId, kind);
            if (!info.Ok) return Check.No(info.Reason);
            sim.Expense(info.Cost, "depot_upgrade");
            var to = info.Level + 1; var spec = DepotWorksOps.Spec(kind, to);
            b.DepotWorks = new DepotWorks { Kind = kind, To = to, Required = spec.materials, Delivered = 0, Phase = "materials", Elapsed = 0, Duration = spec.seconds, Paid = info.Cost };
            DepotWorksOps.PlanSupply(sim, b);
            sim.State.Progress.UpgradesBought += 1;
            sim.Notify("info", Msg.Of("works.started", ("n", spec.materials), ("s", spec.seconds)), $"up-start-{b.Id}", 0);
            return Check.Yes();
        }

        // ---------------------------------------------------------------- depotControl.ts

        public static List<Contract> Jobs(Sim sim, Building depot) => sim.State.Contracts.Where(c => string.IsNullOrEmpty(c.LineId) && (c.SourceId == depot.Id || c.DestId == depot.Id)
            && (c.Status == "open" || (c.Status == "accepted" && string.IsNullOrEmpty(c.VehicleId)))).ToList();

        public static Check DispatchCheck(Sim sim, Building depot, Contract c, Vehicle v)
        {
            if (depot.Kind != "depot" || !depot.Owned || (c.SourceId != depot.Id && c.DestId != depot.Id) || v.HomeDepotId != depot.Id || !string.IsNullOrEmpty(c.LineId)) return Check.No("r.notFound");
            if (c.Status == "open")
            {
                var check = Contracts.CanAccept(sim, c);
                if (!check.Ok) return check;
                var copy = c.Clone(); copy.Status = "accepted"; copy.ReservedRemaining = c.Quantity; copy.Deadline = sim.State.Time + c.DurationHours * SIM_SECONDS_PER_GAME_HOUR;
                return Contracts.CanAssign(sim, copy, v);
            }
            return Contracts.CanAssign(sim, c, v);
        }

        public static Check DispatchFromDepot(Sim sim, string depotId, string contractId, string vehicleId)
        {
            var depot = sim.Building(depotId); var job = sim.Contract(contractId); var vehicle = sim.Vehicle(vehicleId);
            if (depot == null || job == null || vehicle == null) return Check.No("r.notFound");
            var check = DispatchCheck(sim, depot, job, vehicle);
            if (!check.Ok) return check;
            if (job.Status == "open") { var accepted = Contracts.Accept(sim, job.Id); if (!accepted.Ok) return accepted; }
            return Contracts.Assign(sim, job.Id, vehicle.Id);
        }

        public static Check PrioritizeVehicle(Sim sim, string depotId, string vehicleId)
        {
            var depot = sim.Building(depotId); var v = sim.Vehicle(vehicleId);
            var slot = depot?.DockQueue.IndexOf(vehicleId) ?? -1;
            if (depot == null || !depot.Owned || depot.Kind != "depot" || v == null || !v.WaitingForDock || v.TargetBuildingId != depot.Id || slot < 0) return Check.No("r.notFound");
            if (slot > 0) { depot.DockQueue.RemoveAt(slot); depot.DockQueue.Insert(0, vehicleId); }
            return Check.Yes();
        }

        public static List<Vehicle> ActiveHandling(Sim sim, Building depot) => depot.DockUsers.Select(id => sim.Vehicle(id))
            .Where(v => v != null && v.TargetBuildingId == depot.Id && !v.WaitingForDock && (v.State == "loading" || v.State == "unloading")).ToList();

        public static CargoAction CargoActionOf(Sim sim, Vehicle v)
        {
            var c = sim.Contract(v.ContractId);
            if (c == null || v.WaitingForDock || (v.State != "loading" && v.State != "unloading")) return null;
            var source = sim.Building(c.SourceId);
            var limit = v.State == "loading" ? Js.Min(c.ReservedRemaining, Math.Floor((source?.Stock.Get(c.Product, 0) ?? 0) + 1e-9)) : Js.Min(v.Cargo, c.Quantity - c.Delivered);
            return new CargoAction { Phase = v.State, Product = c.Product, Units = Js.Max(0, Js.Min(v.ActionAmount, limit)), Progress = Js.Max(0, Js.Min(1, 1 - v.ActionTimer / Js.Max(.01, v.ActionTotal))) };
        }
    }
}
