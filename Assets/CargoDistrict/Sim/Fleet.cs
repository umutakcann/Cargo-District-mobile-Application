using System;
using System.Collections.Generic;
using System.Linq;
using static CargoDistrict.Sim.Balance;

namespace CargoDistrict.Sim
{
    /// <summary>src/sim/fleet.ts — araç satın alma/satış, yönlendirme, hareket, yükleme/boşaltma.</summary>
    public static class Fleet
    {
        public static Vehicle CreateVehicle(Sim sim, string type, Building depot)
        {
            var used = new HashSet<double>(sim.State.Vehicles.Where(v => v.Type == type).Select(v => v.Num));
            double num = 1;
            while (used.Contains(num)) num++;
            var p = new Pose { X = depot.Access.X + 0.5, Y = depot.Access.Y + 0.5, Heading = 0 };
            return new Vehicle
            {
                Id = sim.NewId("v"), Num = num, Type = type, HomeDepotId = depot.Id, Cargo = 0, CargoProduct = null, ContractId = null, State = "idle",
                TargetBuildingId = depot.Id, Path = new List<Point> { depot.Access.Clone() }, PathIndex = 0, SegProgress = 0, Pos = p.Clone(), PrevPos = p.Clone(),
                ActionTimer = 0, ActionTotal = 0, ActionAmount = 0, WaitingForDock = false, Distance = 0, Income = 0, Expense = 0, NoRoute = null, LastContractId = null,
            };
        }

        public static Check CanBuy(Sim sim, string type, Building depot)
        {
            if (depot == null || depot.Kind != "depot" || !depot.Owned) return Check.No("r.pickDepot");
            var def = VEHICLE_TYPES[type];
            if (sim.Level < def.UnlockLevel) return Check.No(Msg.Of("r.levelRequired", ("level", def.UnlockLevel)));
            if (sim.VehiclesAt(depot).Count >= sim.DepotFleetSlots(depot)) return Check.No(Msg.Of("r.fleetFull", ("depot", depot.Name), ("n", sim.DepotFleetSlots(depot))));
            if (!sim.CanAfford(def.Price)) return Check.No(Msg.Of("r.noMoney", ("amount", def.Price)));
            return Check.Yes();
        }

        public static Msg VehicleName(Vehicle v) => Msg.Of($"vehicle.{v.Type}.n", ("n", v.Num));

        public static double ArrivalSeconds(Sim sim, Vehicle v) => Js.Max(0, Math.Ceiling((v.ReadyAt ?? sim.State.Time) - sim.State.Time));

        public static Check Buy(Sim sim, string type, string depotId)
        {
            var depot = sim.Building(depotId);
            var chk = CanBuy(sim, type, depot);
            if (!chk.Ok)
            {
                if (chk.Reason.K == "r.noMoney") sim.Notify("error", chk.Reason, "no-money");
                return chk;
            }
            var price = VEHICLE_TYPES[type].Price;
            sim.Expense(price, "vehicle_purchase");
            var v = CreateVehicle(sim, type, depot);
            v.ReadyAt = sim.State.Time + VEHICLE_DELIVERY_SEC[type];
            v.Expense += price;
            sim.State.Vehicles.Add(v);
            sim.Emit(new GameEvent("vehicle_purchased", ("vehicleType", type)));
            sim.Notify("info", Msg.Of("n.vehicleBought", ("v", VehicleName(v)), ("depot", depot.Name)), $"buy-{v.Id}", 0);
            return Check.Yes();
        }

        public static Check CanSell(Sim sim, Vehicle v)
        {
            var s = ArrivalSeconds(sim, v);
            if (s > 0) return Check.No(Msg.Of("r.vehicleArriving", ("s", s)));
            if (!string.IsNullOrEmpty(v.ContractId)) return Check.No("r.sellBusy");
            if (v.State != "idle" && v.State != "no_route") return Check.No("r.sellNotIdle");
            return Check.Yes();
        }

        public static Check Sell(Sim sim, string id)
        {
            var v = sim.Vehicle(id);
            if (v == null) return Check.No("r.notFound");
            var chk = CanSell(sim, v);
            if (!chk.Ok) return chk;
            var value = Js.Round(VEHICLE_TYPES[v.Type].Price * VEHICLE_RESALE_RATIO);
            sim.Income(value, "vehicle_sale");
            sim.State.Vehicles = sim.State.Vehicles.Where(x => x.Id != id).ToList();
            sim.Emit(new GameEvent("vehicle_sold"));
            sim.Notify("info", Msg.Of("n.vehicleSold", ("v", VehicleName(v)), ("amount", value)), $"sell-{id}", 0);
            return Check.Yes();
        }

        public static bool RouteVehicle(Sim sim, Vehicle v, Building target, string state)
        {
            var moving = v.SegProgress > 0 && v.PathIndex < v.Path.Count - 1;
            var from = moving ? v.Path[(int)v.PathIndex + 1] : Contracts.CurrentTile(v);
            var p = sim.Path(from, target.Access);
            if (p == null)
            {
                if (v.State != "no_route") v.Resume = state;
                v.State = "no_route";
                v.NoRoute = Msg.Of("r.noRouteTo", ("to", target.Name));
                v.TargetBuildingId = target.Id;
                sim.Notify("error", Msg.Of("n.noRoute", ("v", VehicleName(v)), ("to", target.Name)), $"noroute-{v.Id}");
                return false;
            }
            if (moving)
            {
                var np = new List<Point> { v.Path[(int)v.PathIndex] }; np.AddRange(p);
                v.Path = np; v.PathIndex = 0;
            }
            else { v.Path = new List<Point>(p); v.PathIndex = 0; v.SegProgress = 0; }
            v.State = state;
            v.TargetBuildingId = target.Id;
            v.NoRoute = null;
            v.Resume = null;
            return true;
        }

        public static Check SendHome(Sim sim, string id)
        {
            var v = sim.Vehicle(id);
            if (v == null) return Check.No("r.notFound");
            var s = ArrivalSeconds(sim, v);
            if (s > 0) return Check.No(Msg.Of("r.vehicleArriving", ("s", s)));
            if (!string.IsNullOrEmpty(v.ContractId)) return Check.No("r.vehicleBusy");
            var home = sim.Building(v.HomeDepotId);
            if (!RouteVehicle(sim, v, home, "returning")) return Check.No(v.NoRoute ?? Msg.Of("r.noRoute"));
            return Check.Yes();
        }

        static void UpdatePos(Vehicle v)
        {
            var pi = (int)v.PathIndex;
            if (pi >= v.Path.Count) return;
            var a = v.Path[pi];
            var b = v.Path[Math.Min(pi + 1, v.Path.Count - 1)];
            var x = a.X + (b.X - a.X) * v.SegProgress + 0.5;
            var y = a.Y + (b.Y - a.Y) * v.SegProgress + 0.5;
            var heading = v.Pos.Heading;
            if (b.X != a.X || b.Y != a.Y) heading = Math.Atan2(b.Y - a.Y, b.X - a.X);
            v.Pos = new Pose { X = x, Y = y, Heading = heading };
        }

        static void StartAction(Sim sim, Vehicle v, string kind, Building b)
        {
            var c = sim.Contract(v.ContractId);
            var cap = VEHICLE_TYPES[v.Type].Capacity;
            var amount = kind == "loading" ? Js.Min(cap - v.Cargo, c.ReservedRemaining) : Js.Min(v.Cargo, c.Quantity - c.Delivered);
            var rate = b.Kind == "depot" ? Contracts.DockInfo(b).Rate : LOADING.businessRate;
            v.State = kind;
            v.ActionAmount = amount;
            v.ActionTotal = Ventures.HandlingDuration(sim.State, LOADING.baseTime + amount / rate);
            v.ActionTimer = v.ActionTotal;
            v.WaitingForDock = false;
            if (b.Kind == "depot")
            {
                if (b.DockUsers.Count < Contracts.DockInfo(b).Docks) b.DockUsers.Add(v.Id);
                else
                {
                    v.WaitingForDock = true;
                    if (!b.DockQueue.Contains(v.Id)) b.DockQueue.Add(v.Id);
                }
            }
        }

        static void Arrive(Sim sim, Vehicle v)
        {
            var target = sim.Building(v.TargetBuildingId);
            var c = sim.Contract(v.ContractId);
            if (v.State == "returning")
            {
                if (v.Back != null && v.Back.Loaded && target?.Id == v.HomeDepotId && Backhaul.TryStartDrop(sim, v)) return;
                v.State = "idle";
                v.LastContractId = null;
                sim.Notify("info", Msg.Of("n.vehicleIdle", ("v", VehicleName(v))), $"idle-{v.Id}", 60);
                return;
            }
            if (c == null || target == null)
            {
                RouteVehicle(sim, v, sim.Building(v.HomeDepotId), "returning");
                return;
            }
            if (v.State == "to_pickup") StartAction(sim, v, "loading", target);
            else if (v.State == "to_delivery") StartAction(sim, v, "unloading", target);
        }

        static void FinishAction(Sim sim, Vehicle v)
        {
            var c = sim.Contract(v.ContractId);
            var b = sim.Building(v.TargetBuildingId);
            Contracts.ReleaseDock(sim, v);
            if (v.State == "loading")
            {
                var src = b;
                var amount = Js.Max(0, Js.Min(Js.Min(v.ActionAmount, c.ReservedRemaining), Math.Floor(src.Stock.Get(c.Product, 0) + 1e-9)));
                src.Stock[c.Product] = src.Stock.Get(c.Product, 0) - amount;
                if (c.Internal == true && !Lines.IsPlayerOwned(src) && amount > 0)
                {
                    var price = amount * PRODUCTS[c.Product].UnitValue;
                    sim.Expense(price, c.Product == "materials" ? "materials" : "wholesale");
                    c.ActualCost += price; LineJournal.LineCost(sim.State, c.LineId, price);
                }
                src.Reserved[c.Product] = Js.Max(0, src.Reserved.Get(c.Product, 0) - amount);
                c.ReservedRemaining -= amount;
                c.Loaded += amount;
                v.Cargo += amount;
                v.CargoProduct = c.Product;
                RouteVehicle(sim, v, sim.Building(c.DestId), "to_delivery");
            }
            else
            {
                var dst = b;
                var amount = Js.Max(0, Js.Min(Js.Min(v.ActionAmount, v.Cargo), c.Quantity - c.Delivered));
                v.Cargo -= amount;
                if (v.Cargo == 0) v.CargoProduct = null;
                c.Delivered += amount;
                dst.Stock[c.Product] = dst.Stock.Get(c.Product, 0) + amount;
                if (c.Internal != true) Growth.RecordUnload(sim, dst, sim.Building(v.HomeDepotId), c.Product, amount);
                if (DepotWorksOps.IsDepotSupply(dst, c)) DepotWorksOps.UnloadDepotSupply(dst, amount);
                else if (dst.Kind == "site") City.OnSiteUnload(sim, dst, amount);
                else if (dst.Upgrade != null && c.Internal == true && c.Product == "materials") Upgrade.OnUnload(sim, dst, amount);
                Identity.RecordDelivery(sim, dst, c.Product, amount);
                if (amount > 0) sim.Emit(new GameEvent("unloaded", ("vehicleId", v.Id), ("buildingId", dst.Id), ("product", c.Product), ("amount", amount), ("internal", c.Internal == true)));
                if (dst.Kind == "depot" && !DepotWorksOps.IsDepotSupply(dst, c))
                {
                    dst.Incoming = Js.Max(0, dst.Incoming - amount);
                    if (sim.DepotUsed(dst) >= sim.DepotStorage(dst)) sim.Notify("warning", Msg.Of("n.depotFull", ("depot", dst.Name)), $"full-{dst.Id}", 60);
                }
                if (c.Delivered >= c.Quantity)
                {
                    Contracts.Complete(sim, c, v);
                    v.ContractId = null;
                    v.LastContractId = c.Id;
                    if (!string.IsNullOrEmpty(c.LineId) && Backhaul.TryStartBackhaul(sim, v, sim.State.Lines.FirstOrDefault(l => l.Id == c.LineId))) return;
                    RouteVehicle(sim, v, sim.Building(v.HomeDepotId), "returning");
                }
                else if (c.ReservedRemaining > 0) RouteVehicle(sim, v, sim.Building(c.SourceId), "to_pickup");
                else
                {
                    v.ContractId = null;
                    c.VehicleId = null;
                    c.Status = "accepted";
                    RouteVehicle(sim, v, sim.Building(v.HomeDepotId), "returning");
                }
            }
        }

        public static void Tick(Sim sim, double dt)
        {
            var s = sim.State;
            foreach (var b in s.Buildings)
            {
                if (b.Kind != "depot") continue;
                var docks = Contracts.DockInfo(b).Docks;
                while (b.DockQueue.Count > 0 && b.DockUsers.Count < docks)
                {
                    var id = b.DockQueue[0]; b.DockQueue.RemoveAt(0);
                    var v = sim.Vehicle(id);
                    if (v != null && v.WaitingForDock) { v.WaitingForDock = false; b.DockUsers.Add(id); }
                }
            }
            s.Today.TotalVehicleTime += dt * s.Vehicles.Count;
            foreach (var v in s.Vehicles.ToList())
            {
                if (v.State != "idle") s.Today.BusyVehicleTime += dt;
                v.PrevPos = v.Pos.Clone();
                var t = VEHICLE_TYPES[v.Type];
                if (v.State == "to_pickup" || v.State == "to_delivery" || v.State == "returning")
                {
                    var time = dt;
                    double traveled = 0;
                    while (time > 1e-9 && v.PathIndex < v.Path.Count - 1)
                    {
                        var nxt = v.Path[(int)v.PathIndex + 1];
                        var sp = t.Speed * Pathfinding.RoadSpeedAt(sim.Map, nxt.X, nxt.Y);
                        var rem = 1 - v.SegProgress;
                        var need = rem / sp;
                        if (time >= need) { time -= need; traveled += rem; v.PathIndex++; v.SegProgress = 0; }
                        else { v.SegProgress += time * sp; traveled += time * sp; time = 0; }
                    }
                    if (traveled > 0)
                    {
                        var cost = Ventures.RoadTravelCost(sim.State, traveled * t.CostPerTile);
                        v.Distance += traveled;
                        v.Expense += cost;
                        sim.Expense(cost, "distance");
                        var c = sim.Contract(v.ContractId ?? (v.State == "returning" ? v.LastContractId : null));
                        if (c != null) c.ActualCost += cost;
                        LineJournal.LineCost(sim.State, v.Back?.LineId ?? c?.LineId, cost);
                    }
                    UpdatePos(v);
                    if (v.PathIndex >= v.Path.Count - 1) Arrive(sim, v);
                }
                else if (v.State == "loading" || v.State == "unloading")
                {
                    if (v.WaitingForDock) continue;
                    v.ActionTimer -= dt;
                    if (v.ActionTimer <= 0) FinishAction(sim, v);
                }
                else if (v.State == "collecting")
                {
                    v.ActionTimer -= dt;
                    if (v.ActionTimer <= 0)
                    {
                        if (Backhaul.FinishCollect(sim, v) == "idle") v.State = "idle";
                        else RouteVehicle(sim, v, sim.Building(v.HomeDepotId), "returning");
                    }
                }
            }
        }
    }
}
