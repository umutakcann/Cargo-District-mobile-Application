using System;
using System.Collections.Generic;
using System.Linq;
using static CargoDistrict.Sim.Balance;
using static CargoDistrict.Sim.CityConfig;

namespace CargoDistrict.Sim
{
    public class LineDraft { public string SourceId, DestId, Product, VehicleId; public double MaxLoad, TargetStock, MinLoad; public bool? Backhaul; }
    public class LinePlan
    {
        public bool Ok; public Msg Reason; public List<Point> Path = new List<Point>(); public double Tiles; public string VehicleId, VehicleType; public double Cap, CycleSec, TripsDay, CapacityDay;
        public double? DemandDay; public double UnitsDay, RunDay, WholesaleDay;
    }

    /// <summary>src/sim/lines.ts — sürekli dağıtım hatları (iç sevkiyat).</summary>
    public static class Lines
    {
        static bool Active(Contract c) => c.Status == "accepted" || c.Status == "in_transit";
        static readonly string[] ProductIds = PRODUCTS.Keys.ToArray();

        public static bool IsPlayerOwned(Building b) => (b.Kind == "depot" && b.Owned) || b.BuiltBy == "player";

        public static List<Building> Sources(Sim sim, string p) => sim.State.Buildings.Where(b =>
        {
            if (!sim.IsUnlocked(b) || b.Construction != null) return false;
            if (b.Kind == "depot" && b.Owned) return true;
            return BUSINESS_DEFS[b.Kind].Produces == p;
        }).ToList();

        public static List<Building> Dests(Sim sim, string p) => sim.State.Buildings.Where(b =>
        {
            if (b.Construction != null) return false;
            if (b.Kind == "depot" && b.Owned) return true;
            if (b.BuiltBy == "player" && b.Kind == "market" && p == FRESH.product) return true;
            return b.BuiltBy == "player" && BUSINESS_DEFS[b.Kind].Consumes == p;
        }).ToList();

        public static double DestCap(Building dst, string p) => dst.Kind == "market" && dst.BuiltBy == "player" && p == FRESH.product ? FRESH.maxStock : Growth.MaxStockOf(dst);

        public static List<string> Products(Sim sim) => ProductIds.Where(p => Sources(sim, p).Count > 0 && Dests(sim, p).Count > 0).ToList();

        public static Check Validate(Sim sim, LineDraft d, string editingId = null)
        {
            var src = sim.Building(d.SourceId); var dst = sim.Building(d.DestId);
            if (src == null || dst == null) return Check.No("r.linePick");
            if (src.Id == dst.Id) return Check.No("r.lineSame");
            if (!Sources(sim, d.Product).Contains(src)) return Check.No("r.lineBadSource");
            if (!Dests(sim, d.Product).Contains(dst)) return Check.No("r.lineBadDest");
            if (double.IsInfinity(sim.RouteTiles(src.Access, dst.Access))) return Check.No(Msg.Of("r.noRouteBetween", ("a", src.Name), ("b", dst.Name)));
            if (!string.IsNullOrEmpty(d.VehicleId))
            {
                var v = sim.Vehicle(d.VehicleId);
                if (v == null) return Check.No("r.notFound");
                if (!string.IsNullOrEmpty(v.LineId) && v.LineId != editingId) return Check.No("r.vehicleOnLine");
            }
            if (d.MaxLoad < 1 || d.MinLoad < 1 || d.MinLoad > d.MaxLoad) return Check.No("r.lineLoads");
            return Check.Yes();
        }

        public static LineDraft Defaults(Sim sim, string destId, string product = "processed_food")
        {
            var dst = destId != null ? sim.Building(destId) : null;
            var p = dst != null && BUSINESS_DEFS[dst.Kind].Consumes != null ? BUSINESS_DEFS[dst.Kind].Consumes : product;
            var dests = Dests(sim, p);
            var d = dst != null && dests.Contains(dst) ? dst : dests.FirstOrDefault();
            var srcs = Sources(sim, p).Where(s => s.Id != d?.Id).ToList();
            Building src;
            if (d != null)
            {
                Js.StableSortBy(srcs, (a, b) => { var c = (sim.Available(b, p) > 0 ? 1 : 0) - (sim.Available(a, p) > 0 ? 1 : 0); return c != 0 ? c : sim.RouteTiles(a.Access, d.Access) - sim.RouteTiles(b.Access, d.Access); });
                src = srcs.FirstOrDefault();
            }
            else src = srcs.FirstOrDefault();
            var free = sim.State.Vehicles.FirstOrDefault(v => string.IsNullOrEmpty(v.LineId) && string.IsNullOrEmpty(v.ContractId)) ?? sim.State.Vehicles.FirstOrDefault(v => string.IsNullOrEmpty(v.LineId));
            var cap = free != null ? VEHICLE_TYPES[free.Type].Capacity : 10;
            return new LineDraft
            {
                SourceId = src?.Id ?? "", DestId = d?.Id ?? "", Product = p, VehicleId = free?.Id,
                MaxLoad = cap, TargetStock = Js.Min(LINES.defaultTarget, d != null ? DestCap(d, p) : LINES.defaultTarget), MinLoad = Js.Min(LINES.defaultMinLoad, cap),
            };
        }

        public static Check Create(Sim sim, LineDraft d)
        {
            var chk = Validate(sim, d);
            if (!chk.Ok) return chk;
            var s = sim.State;
            var num = s.Lines.Aggregate(0.0, (a, l) => Js.Max(a, l.Num)) + 1;
            var line = new DeliveryLine
            {
                Id = sim.NewId("ln"), Num = num, SourceId = d.SourceId, DestId = d.DestId, Product = d.Product, VehicleId = d.VehicleId, MaxLoad = d.MaxLoad, TargetStock = d.TargetStock, MinLoad = d.MinLoad,
                Active = true, Status = "running", Trips = 0, Moved = 0, Backhaul = d.Backhaul == true, BackTrips = 0, BackUnits = 0, BackIncome = 0, BackSkip = null,
            };
            s.Lines.Add(line);
            if (!string.IsNullOrEmpty(d.VehicleId)) sim.Vehicle(d.VehicleId).LineId = line.Id;
            TickLine(sim, line);
            sim.Notify("success", Msg.Of("n.lineCreated", ("n", num)), $"line-{line.Id}", 0);
            return new Check { Ok = true, Id = line.Id };
        }

        public static Check Update(Sim sim, string id, LineDraft d)
        {
            var line = sim.State.Lines.FirstOrDefault(l => l.Id == id);
            if (line == null) return Check.No("r.notFound");
            var chk = Validate(sim, d, id);
            if (!chk.Ok) return chk;
            if (line.VehicleId != d.VehicleId)
            {
                var old = sim.Vehicle(line.VehicleId);
                if (old != null && old.LineId == id) old.LineId = null;
                if (!string.IsNullOrEmpty(d.VehicleId)) sim.Vehicle(d.VehicleId).LineId = id;
            }
            if (line.DestId != d.DestId || line.Product != d.Product) line.Unsold = 0;
            line.SourceId = d.SourceId; line.DestId = d.DestId; line.Product = d.Product; line.VehicleId = d.VehicleId;
            line.MaxLoad = d.MaxLoad; line.TargetStock = d.TargetStock; line.MinLoad = d.MinLoad;
            if (d.Backhaul != null) line.Backhaul = d.Backhaul;
            TickLine(sim, line);
            return Check.Yes();
        }

        public static void SetActive(Sim sim, string id, bool on)
        {
            var line = sim.State.Lines.FirstOrDefault(l => l.Id == id);
            if (line == null) return;
            line.Active = on;
            if (!on) { ReleasePending(sim, line); line.Status = "paused"; }
            else TickLine(sim, line);
        }

        public static void Delete(Sim sim, string id)
        {
            var s = sim.State;
            var line = s.Lines.FirstOrDefault(l => l.Id == id);
            if (line == null) return;
            ReleasePending(sim, line);
            foreach (var c in s.Contracts) if (c.LineId == id) c.LineId = null;
            var v = sim.Vehicle(line.VehicleId);
            if (v != null && v.LineId == id) v.LineId = null;
            s.Lines = s.Lines.Where(l => l.Id != id).ToList();
        }

        static void ReleasePending(Sim sim, DeliveryLine line)
        {
            foreach (var c in sim.State.Contracts)
            {
                if (c.LineId != line.Id || !Active(c) || c.Loaded > 0) continue;
                var src = sim.Building(c.SourceId);
                if (src != null) src.Reserved[c.Product] = Js.Max(0, src.Reserved.Get(c.Product, 0) - c.ReservedRemaining);
                var dst = sim.Building(c.DestId);
                if (dst?.Kind == "depot") dst.Incoming = Js.Max(0, dst.Incoming - (c.Quantity - c.Delivered));
                c.ReservedRemaining = 0;
                c.Status = "expired";
                c.FinishedAt = sim.State.Time;
                var v = sim.Vehicle(c.VehicleId);
                if (v != null && v.ContractId == c.Id)
                {
                    v.ContractId = null;
                    var home = sim.Building(v.HomeDepotId);
                    if (home != null) Fleet.RouteVehicle(sim, v, home, "returning");
                }
                c.VehicleId = null;
            }
        }

        static double DestLevel(Sim sim, DeliveryLine line, Building dst)
        {
            var inbound = sim.State.Contracts.Where(c => c.DestId == dst.Id && c.Product == line.Product && Active(c)).Aggregate(0.0, (a, c) => a + (c.Quantity - c.Delivered));
            return dst.Stock.Get(line.Product, 0) + inbound;
        }

        static double RoomAt(Sim sim, Building dst) => dst.Kind == "depot" ? Js.Max(0, sim.DepotStorage(dst) - sim.DepotUsed(dst)) : double.PositiveInfinity;

        public static void TickLine(Sim sim, DeliveryLine line)
        {
            if (!line.Active) { line.Status = "paused"; return; }
            var src = sim.Building(line.SourceId); var dst = sim.Building(line.DestId);
            if (src == null || dst == null || dst.Construction != null) { line.Status = "missing"; return; }
            var v = sim.Vehicle(line.VehicleId);
            if (v == null) { line.Status = "noVehicle"; return; }
            if (v.Back != null) { line.Status = v.State == "no_route" || double.IsInfinity(sim.RouteTiles(src.Access, dst.Access)) ? "noRoute" : "backhaul"; return; }
            var mine = sim.State.Contracts.FirstOrDefault(c => c.LineId == line.Id && Active(c));
            if (mine != null) { line.Status = "running"; return; }
            if (!string.IsNullOrEmpty(v.ContractId)) { line.Status = "vehicleBusy"; return; }
            if (v.ReadyAt != null && sim.State.Time < v.ReadyAt) { line.Status = "vehicleBusy"; return; }
            if (v.State != "idle" && v.State != "returning" && v.State != "no_route") { line.Status = "vehicleBusy"; return; }
            if (v.Cargo > 0) { line.Status = "vehicleBusy"; return; }
            var level = DestLevel(sim, line, dst);
            var cap = VEHICLE_TYPES[v.Type].Capacity;
            var need = Js.Min(Js.Min(line.TargetStock - level, RoomAt(sim, dst)), dst.Kind == "depot" ? double.PositiveInfinity : DestCap(dst, line.Product) - level);
            if (need < line.MinLoad) { line.Status = "destFull"; return; }
            var avail = sim.Available(src, line.Product);
            var qty = Math.Floor(Js.Min(Js.Min(line.MaxLoad, cap), Js.Min(avail, need)));
            if (qty < line.MinLoad) { line.Status = "waitingStock"; return; }
            if (double.IsInfinity(sim.RouteTiles(src.Access, dst.Access))) { line.Status = "noRoute"; return; }
            var c = Sim.BlankContract(sim.NewId("c"), src.Id, dst.Id, line.Product, qty, 0, 0, 0, sim.State.Time, double.PositiveInfinity, sim.RouteTiles(src.Access, dst.Access));
            c.Internal = true;
            c.LineId = line.Id;
            c.Status = "accepted";
            c.AcceptedAt = sim.State.Time;
            c.Deadline = null;
            c.ReservedRemaining = qty;
            src.Reserved[line.Product] = src.Reserved.Get(line.Product, 0) + qty;
            if (dst.Kind == "depot") dst.Incoming += qty;
            sim.State.Contracts.Add(c);
            var r = Contracts.Assign(sim, c.Id, v.Id);
            if (!r.Ok)
            {
                src.Reserved[line.Product] = Js.Max(0, src.Reserved.Get(line.Product, 0) - qty);
                if (dst.Kind == "depot") dst.Incoming = Js.Max(0, dst.Incoming - qty);
                sim.State.Contracts = sim.State.Contracts.Where(x => x.Id != c.Id).ToList();
                line.Status = "noRoute"; return;
            }
            line.Status = "running";
        }

        public static void Tick(Sim sim)
        {
            foreach (var line in sim.State.Lines.ToList())
            {
                var before = line.Status;
                TickLine(sim, line);
                if (line.Active)
                {
                    var r = LineJournal.Entry(line, sim.State.Day);
                    r.ActiveSeconds = (r.ActiveSeconds ?? 0) + 1;
                    if (line.Status != "running" && line.Status != "backhaul") r.Idle++;
                }
                if (line.Status == "noRoute" && before != "noRoute") sim.Notify("warning", Msg.Of("n.lineNoRoute", ("n", line.Num)), $"line-nr-{line.Id}", 60);
                if (line.Status == "missing" && before != "missing") sim.Notify("warning", Msg.Of("n.lineMissing", ("n", line.Num)), $"line-ms-{line.Id}", 60);
            }
        }

        public static void OnDelivered(Sim sim, Contract c)
        {
            var line = sim.State.Lines.FirstOrDefault(l => l.Id == c.LineId);
            if (line == null) return;
            LineJournal.Entry(line, sim.State.Day).Trips++;
            if (line.DestId == c.DestId && line.Product == c.Product) line.Unsold = (line.Unsold ?? 0) + c.Delivered;
            line.Trips += 1;
            Orders.Count(sim, "lineTrips");
            line.Moved += c.Delivered;
            sim.Emit(new GameEvent("line_trip", ("id", line.Id)));
        }

        public static List<string> ProductsBetween(Sim sim, string srcId, string dstId)
        {
            var src = sim.Building(srcId); var dst = sim.Building(dstId);
            if (src == null || dst == null || src.Id == dst.Id) return new List<string>();
            return ProductIds.Where(p => Sources(sim, p).Contains(src) && Dests(sim, p).Contains(dst)).ToList();
        }

        public static bool CanBeSource(Sim sim, Building b) => ProductIds.Any(p => Sources(sim, p).Contains(b) && Dests(sim, p).Any(d => d.Id != b.Id));

        public static LinePlan Plan(Sim sim, string srcId, string dstId, string product, string vehicleId)
        {
            var src = sim.Building(srcId); var dst = sim.Building(dstId);
            var v = vehicleId != null ? sim.Vehicle(vehicleId) : null;
            var type = v?.Type ?? "van";
            var T = VEHICLE_TYPES[type];
            var plan = new LinePlan { VehicleId = v?.Id, VehicleType = type, Cap = T.Capacity };
            if (src == null || dst == null) { plan.Reason = Msg.Of("r.linePick"); return plan; }
            var path = sim.Path(src.Access, dst.Access);
            if (path == null) { plan.Reason = Msg.Of("r.noRouteBetween", ("a", src.Name), ("b", dst.Name)); return plan; }
            var tiles = Js.Max(1, path.Count - 1);
            var cycleSec = (2 * tiles) / T.Speed + 2 * (LOADING.baseTime + T.Capacity / LOADING.businessRate);
            var tripsDay = SIM_SECONDS_PER_DAY / cycleSec;
            var capacityDay = tripsDay * T.Capacity;
            double? rate = dst.Kind == "depot" ? (double?)null : Backhaul.ConsumptionRate(sim, dst, product);
            double? demandDay = rate == null ? (double?)null : rate.Value * SIM_SECONDS_PER_DAY;
            var unitsDay = demandDay == null ? capacityDay : Js.Min(capacityDay, demandDay.Value);
            var runDay = (unitsDay / T.Capacity) * 2 * tiles * T.CostPerTile + T.DailyCost;
            var wholesaleDay = IsPlayerOwned(src) ? 0 : unitsDay * PRODUCTS[product].UnitValue;
            var chk = Validate(sim, new LineDraft { SourceId = src.Id, DestId = dst.Id, Product = product, VehicleId = v?.Id, MaxLoad = T.Capacity, TargetStock = 1, MinLoad = 1 });
            plan.Ok = chk.Ok; plan.Reason = chk.Ok ? null : chk.Reason; plan.Path = path; plan.Tiles = tiles; plan.CycleSec = cycleSec; plan.TripsDay = tripsDay;
            plan.CapacityDay = capacityDay; plan.DemandDay = demandDay; plan.UnitsDay = unitsDay; plan.RunDay = runDay; plan.WholesaleDay = wholesaleDay;
            return plan;
        }
    }
}
