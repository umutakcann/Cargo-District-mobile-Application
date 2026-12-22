using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using static CargoDistrict.Sim.Balance;

namespace CargoDistrict.Sim
{
    public class Estimate { public double Trips, Tiles, Cost, Profit, Hours, HoursMax; public bool Uncertain, Reachable; }
    public class OfferFlow { public double Pop, MaxOpen, Interval; public double? NextAt; }

    /// <summary>src/sim/contracts.ts — teklif üretimi, kabul, atama, sonuç, ödüllü reklam ödülleri.</summary>
    public static class Contracts
    {
        static ContractTier TierFor(double rep)
        {
            var t = CONTRACTS.tiers[0];
            foreach (var tier in CONTRACTS.tiers) if (rep >= tier.MinRep) t = tier;
            return t;
        }

        public static double PriceFor(double tiles, double qty) => Js.Round(tiles * qty * CONTRACTS.ratePerUnitTile + qty * CONTRACTS.flatPerUnit);

        static double BestCapacity(Sim sim)
        {
            var m = VEHICLE_TYPES["van"].Capacity;
            foreach (var v in sim.State.Vehicles) m = Js.Max(m, VEHICLE_TYPES[v.Type].Capacity);
            return m;
        }

        static double HandlingRate(Building b) => b.Kind == "depot" ? DockInfo(b).Rate : LOADING.businessRate;

        static double DockWaitPerOp(Sim sim, Building b, string selfId)
        {
            if (b.Kind != "depot") return 0;
            var di = DockInfo(b);
            double competitors = 0;
            foreach (var v in sim.State.Vehicles)
            {
                if (v.Id == selfId || string.IsNullOrEmpty(v.ContractId)) continue;
                var vc = sim.Contract(v.ContractId);
                if (vc == null) continue;
                if (vc.SourceId == b.Id || vc.DestId == b.Id || b.DockUsers.Contains(v.Id) || b.DockQueue.Contains(v.Id)) competitors++;
            }
            if (competitors < di.Docks) return 0;
            var avgCap = VEHICLE_TYPES["medium"].Capacity;
            return Math.Ceiling((competitors - di.Docks + 1) / di.Docks) * (LOADING.baseTime + avgCap / di.Rate);
        }

        public static Estimate EstimateFor(Sim sim, Contract c, string typeId, Vehicle vehicle = null)
        {
            var t = VEHICLE_TYPES[typeId];
            var src = sim.Building(c.SourceId);
            var dst = sim.Building(c.DestId);
            var home = vehicle != null ? sim.Building(vehicle.HomeDepotId) : sim.OwnedDepots()[0];
            var start = vehicle != null ? CurrentTile(vehicle) : home.Access;
            var open = c.Status == "open";
            var toLoad = open ? c.Quantity : c.ReservedRemaining;
            var toUnload = open ? c.Quantity : c.Quantity - c.Delivered;
            var loadOps = toLoad > 0 ? Math.Ceiling(toLoad / t.Capacity) : 0;
            var unloadOps = Js.Max(loadOps, toUnload > 0 ? 1 : 0);
            var trips = Js.Max(1, loadOps);
            var approach = sim.RouteTiles(start, src.Access);
            var back = sim.RouteTiles(dst.Access, home.Access);
            var leg = c.RouteTiles;
            var tiles = approach + leg * (2 * trips - 1) + back;
            var cost = tiles * t.CostPerTile;
            var handling = loadOps * LOADING.baseTime + toLoad / HandlingRate(src) + unloadOps * LOADING.baseTime + toUnload / HandlingRate(dst);
            var wait = loadOps * DockWaitPerOp(sim, src, vehicle?.Id) + unloadOps * DockWaitPerOp(sim, dst, vehicle?.Id);
            var approachT = sim.RouteCost(start, src.Access); var legT = sim.RouteCost(src.Access, dst.Access);
            var seconds = (approachT + legT * (2 * trips - 1)) / t.Speed + handling;
            return new Estimate
            {
                Trips = trips, Tiles = tiles, Cost = Js.Round(cost), Profit = Js.Round(c.Payment - cost),
                Hours = seconds / SIM_SECONDS_PER_GAME_HOUR, HoursMax = (seconds + wait) / SIM_SECONDS_PER_GAME_HOUR,
                Uncertain = wait > 0, Reachable = !double.IsInfinity(tiles) && !double.IsNaN(tiles),
            };
        }

        public static string RecommendVehicleType(Sim sim, Contract c)
        {
            var types = sim.State.Vehicles.Select(v => v.Type).Distinct().ToList();
            var hours = c.Status == "open" ? c.DurationHours : ((c.Deadline ?? 0) - sim.State.Time) / SIM_SECONDS_PER_GAME_HOUR;
            string bestT = null; double bestProfit = 0; var bestSafe = false;
            foreach (var t in types)
            {
                var e = EstimateFor(sim, c, t);
                if (!e.Reachable || e.Hours > hours) continue;
                var safe = e.HoursMax <= hours * 0.9;
                if (bestT == null || (safe && !bestSafe) || (safe == bestSafe && e.Profit > bestProfit)) { bestT = t; bestProfit = e.Profit; bestSafe = safe; }
            }
            return bestT;
        }

        public static Point CurrentTile(Vehicle v)
        {
            var idx = (int)Math.Min(v.PathIndex + (v.SegProgress > 0 ? 1 : 0), v.Path.Count - 1);
            var p = idx >= 0 && idx < v.Path.Count ? v.Path[idx] : null;
            return p != null ? new Point(p.X, p.Y) : new Point(Js.Round(v.Pos.X - 0.5), Js.Round(v.Pos.Y - 0.5));
        }

        class Candidate { public Building Src, Dst; public string Product; public double MaxQty, Weight; }

        static string PickKind(Sim sim)
        {
            var lvl = sim.Level;
            var r = sim.Rng.Next();
            var k = CONTRACTS.kinds;
            if (lvl >= k["bulk"].UnlockLevel && r < k["bulk"].Chance) return "bulk";
            if (lvl >= k["express"].UnlockLevel && r < k["bulk"].Chance + k["express"].Chance) return "express";
            return "standard";
        }

        public static OfferFlow Flow(Sim sim)
        {
            var pop = sim.Population();
            var maxOpen = Js.Min(CITY_DEMAND.maxOpen, CITY_DEMAND.baseOpen + Math.Floor(pop / CITY_DEMAND.residentsPerOpen));
            var interval = Js.Max(CITY_DEMAND.minInterval, CITY_DEMAND.baseInterval - pop * CITY_DEMAND.intervalPerResident);
            double? nextAt = maxOpen < CITY_DEMAND.maxOpen ? (maxOpen - CITY_DEMAND.baseOpen + 1) * CITY_DEMAND.residentsPerOpen : (double?)null;
            return new OfferFlow { Pop = pop, MaxOpen = maxOpen, Interval = interval, NextAt = nextAt };
        }

        public static Contract Generate(Sim sim, string onlyDest = null)
        {
            var s = sim.State;
            var B = s.Buildings.Where(b => sim.IsUnlocked(b)).ToList();
            var cands = new List<Candidate>();
            bool HasOpen(Building src, Building dst) => s.Contracts.Any(c => c.SourceId == src.Id && c.DestId == dst.Id && c.Status == "open");
            double Room(Building b, string p) => Growth.MaxStockOf(b) - b.Stock.Get(p, 0);
            List<Building> Of(string k) => B.Where(b => b.Kind == k).ToList();
            List<Building> ConsumersOf(string p) => B.Where(b => BUSINESS_DEFS[b.Kind].Consumes == p && b.Kind != "processor" && string.IsNullOrEmpty(b.BuiltBy)).ToList();
            void Add(Building src, Building dst, string product, double maxQty, double w) => cands.Add(new Candidate { Src = src, Dst = dst, Product = product, MaxQty = maxQty, Weight = w });
            foreach (var f in Of("farm")) foreach (var p in Of("processor")) Add(f, p, "raw_food", Js.Min(sim.Available(f, "raw_food"), Room(p, "raw_food")), 3);
            foreach (var p in Of("processor")) foreach (var m in ConsumersOf("processed_food")) Add(p, m, "processed_food", Js.Min(sim.Available(p, "processed_food"), Room(m, "processed_food")), m.Kind == "hotel" ? 3 : 2.5);
            foreach (var f in Of("factory")) foreach (var m in ConsumersOf("goods")) Add(f, m, "goods", Js.Min(sim.Available(f, "goods"), Room(m, "goods")), 2.5);
            foreach (var d in sim.OwnedDepots())
            {
                var free = sim.DepotStorage(d) - sim.DepotUsed(d);
                foreach (var f in Of("factory")) Add(f, d, "goods", Js.Min(sim.Available(f, "goods"), free), 1.2);
                foreach (var p in Of("processor")) Add(p, d, "processed_food", Js.Min(sim.Available(p, "processed_food"), free), 1);
                foreach (var m in ConsumersOf("goods")) Add(d, m, "goods", Js.Min(sim.Available(d, "goods"), Room(m, "goods")), 3);
                foreach (var m in ConsumersOf("processed_food")) Add(d, m, "processed_food", Js.Min(sim.Available(d, "processed_food"), Room(m, "processed_food")), 3);
            }
            if (onlyDest != null) cands = cands.Where(c => c.Dst.Id == onlyDest).ToList();
            var kind = onlyDest != null ? "standard" : PickKind(sim);
            var minQty = kind == "bulk" ? CONTRACTS.bulkMinQty : 10;
            foreach (var c in cands) c.Weight *= Js.Max(Growth.Grown(c.Src)?.WeightMul ?? 1, Growth.Grown(c.Dst)?.WeightMul ?? 1);
            var valid = cands.Where(c => c.MaxQty >= minQty && !HasOpen(c.Src, c.Dst)).ToList();
            if (valid.Count == 0 && kind == "bulk")
            {
                kind = "standard";
                valid = cands.Where(c => c.MaxQty >= 10 && !HasOpen(c.Src, c.Dst)).ToList();
            }
            if (valid.Count == 0) return null;
            var total = valid.Aggregate(0.0, (a, c) => a + c.Weight);
            var r = sim.Rng.Next() * total;
            var pick = valid[0];
            foreach (var c in valid) { r -= c.Weight; if (r <= 0) { pick = c; break; } }
            var tier = TierFor(s.Reputation);
            var kdef = CONTRACTS.kinds[kind];
            var raw = sim.Rng.Int(tier.Qty[0], tier.Qty[1]);
            if (kind == "bulk") raw = Js.Max(CONTRACTS.bulkMinQty, Js.Round(tier.Qty[1] * 2.5));
            if (kind == "express") raw = Js.Max(10, Js.Round(raw * 0.6));
            raw = Js.Round(raw * Js.Max(Growth.Grown(pick.Src)?.QtyMul ?? 1, Growth.Grown(pick.Dst)?.QtyMul ?? 1));
            var qty = Js.Max(10, Math.Floor(Js.Min(raw, pick.MaxQty) / 5) * 5);
            var tiles = sim.RouteTiles(pick.Src.Access, pick.Dst.Access);
            if (double.IsInfinity(tiles) || double.IsNaN(tiles)) return null;
            var premium = BUSINESS_DEFS[pick.Dst.Kind].Premium ? CONTRACTS.premiumCustomerMul : 1;
            var haggle = 1 + (sim.Rng.Next() * 2 - 1) * CONTRACTS.payVariance;
            var repMul = 1 + ((s.Reputation - 50) / 50) * CONTRACTS.repPayRange;
            var payment = Js.Round(PriceFor(tiles, qty) * kdef.PayMul * premium * (Growth.Grown(pick.Dst)?.PayMul ?? 1) * (onlyDest != null ? 1 : haggle * repMul) * (sim.WeekBoost != null && sim.WeekBoost.Product == pick.Product ? sim.WeekBoost.Mul : 1));
            var cap = BestCapacity(sim);
            var trips = Math.Ceiling(qty / cap);
            var tripSeconds = (2 * sim.RouteCost(pick.Src.Access, pick.Dst.Access)) / VEHICLE_TYPES["medium"].Speed + 2 * (LOADING.baseTime + cap / LOADING.businessRate);
            var bse = (kdef.TimeMul * trips * tripSeconds + 30) / SIM_SECONDS_PER_GAME_HOUR;
            var hours = kind == "express" ? Js.Max(3, Math.Ceiling(bse + 1)) : Js.Max(CONTRACTS.minHours, Math.Ceiling(bse + 1));
            var ct = Sim.BlankContract(sim.NewId("c"), pick.Src.Id, pick.Dst.Id, pick.Product, qty, payment, Js.Round(payment * kdef.PenaltyRatio), hours, s.Time,
                s.Time + CONTRACTS.openLifetimeHours * SIM_SECONDS_PER_GAME_HOUR, tiles, kind);
            var parTrip = (2 * sim.RouteCost(pick.Src.Access, pick.Dst.Access)) / VEHICLE_TYPES["van"].Speed + 2 * (LOADING.baseTime + Js.Min(cap, qty) / LOADING.businessRate);
            ct.ParHours = (trips * parTrip) / SIM_SECONDS_PER_GAME_HOUR;
            s.Contracts.Add(ct);
            return ct;
        }

        public static Check CanAccept(Sim sim, Contract c)
        {
            if (c.Status != "open") return Check.No("r.notOpen");
            var src = sim.Building(c.SourceId);
            var dst = sim.Building(c.DestId);
            if (sim.Available(src, c.Product) < c.Quantity) return Check.No(Msg.Of("r.sourceShort", ("src", src.Name), ("free", sim.Available(src, c.Product))));
            if (dst.Kind == "depot")
            {
                var free = sim.DepotStorage(dst) - sim.DepotUsed(dst);
                if (free < c.Quantity) return Check.No(Msg.Of("r.depotFull", ("depot", dst.Name), ("free", Math.Floor(free))));
            }
            if (double.IsInfinity(c.RouteTiles) || double.IsNaN(c.RouteTiles)) return Check.No("r.noRoad");
            return Check.Yes();
        }

        public static Check Accept(Sim sim, string id)
        {
            var c = sim.Contract(id);
            if (c == null) return Check.No("r.notFound");
            var chk = CanAccept(sim, c);
            if (!chk.Ok)
            {
                if (chk.Reason.K == "r.depotFull") sim.Notify("warning", chk.Reason, "depot-full");
                return chk;
            }
            var src = sim.Building(c.SourceId);
            var dst = sim.Building(c.DestId);
            src.Reserved[c.Product] = src.Reserved.Get(c.Product, 0) + c.Quantity;
            c.ReservedRemaining = c.Quantity;
            if (dst.Kind == "depot" && !DepotWorksOps.IsDepotSupply(dst, c)) dst.Incoming += c.Quantity;
            c.Status = "accepted";
            c.AcceptedAt = sim.State.Time;
            c.Deadline = sim.State.Time + c.DurationHours * SIM_SECONDS_PER_GAME_HOUR;
            sim.Emit(new GameEvent("contract_accepted", ("id", c.Id)));
            return Check.Yes();
        }

        static string F1(double x) => x.ToString("F1", CultureInfo.InvariantCulture);

        public static Check CanAssign(Sim sim, Contract c, Vehicle v)
        {
            if (c.Status != "accepted") return Check.No("r.acceptFirst");
            if (!string.IsNullOrEmpty(c.VehicleId)) return Check.No("r.alreadyAssigned");
            if (!string.IsNullOrEmpty(v.ContractId)) return Check.No("r.vehicleBusy");
            if (v.Back != null) return Check.No("r.vehicleBackhaul");
            if (!string.IsNullOrEmpty(v.LineId) && c.LineId != v.LineId) return Check.No("r.vehicleOnLine");
            if (v.ReadyAt != null && sim.State.Time < v.ReadyAt) return Check.No(Msg.Of("r.vehicleArriving", ("s", Math.Ceiling(v.ReadyAt.Value - sim.State.Time))));
            if (v.State != "idle" && v.State != "returning" && v.State != "no_route") return Check.No("r.vehicleUnavailable");
            if (v.Cargo > 0) return Check.No("r.vehicleNotEmpty");
            var src = sim.Building(c.SourceId);
            var dst = sim.Building(c.DestId);
            var start = CurrentTile(v);
            if (double.IsInfinity(sim.RouteTiles(start, src.Access))) return Check.No(Msg.Of("r.noRouteTo", ("to", src.Name)));
            if (double.IsInfinity(sim.RouteTiles(src.Access, dst.Access))) return Check.No(Msg.Of("r.noRouteBetween", ("a", src.Name), ("b", dst.Name)));
            var est = EstimateFor(sim, c, v.Type, v);
            var remainingHours = c.Deadline == null ? double.PositiveInfinity : (c.Deadline.Value - sim.State.Time) / SIM_SECONDS_PER_GAME_HOUR;
            if (est.Hours > remainingHours) return Check.No(Msg.Of("r.notEnoughTime", ("need", F1(est.Hours)), ("left", F1(Js.Max(0, remainingHours)))));
            return Check.Yes();
        }

        public static Check Assign(Sim sim, string contractId, string vehicleId)
        {
            var c = sim.Contract(contractId);
            var v = sim.Vehicle(vehicleId);
            if (c == null || v == null) return Check.No("r.notFound");
            var chk = CanAssign(sim, c, v);
            if (!chk.Ok) return chk;
            var est = EstimateFor(sim, c, v.Type, v);
            c.Estimate = new ContractEstimate { Cost = est.Cost, Profit = est.Profit, Trips = est.Trips, VehicleType = v.Type };
            c.VehicleId = v.Id;
            c.Status = "in_transit";
            v.ContractId = c.Id;
            v.LastContractId = null;
            v.NoRoute = null;
            var src = sim.Building(c.SourceId);
            if (!Fleet.RouteVehicle(sim, v, src, "to_pickup"))
            {
                c.VehicleId = null;
                c.Status = "accepted";
                v.ContractId = null;
                return Check.No(v.NoRoute ?? Msg.Of("r.noRoute"));
            }
            sim.Emit(new GameEvent("contract_assigned", ("id", c.Id)));
            return Check.Yes();
        }

        /// <summary>JSON.stringify([src, dst, product]) ile aynı anahtar (3.44 routeCounts).</summary>
        public static string RouteKey(string src, string dst, string product) => Newtonsoft.Json.JsonConvert.SerializeObject(new[] { src, dst, product });

        public static void Complete(Sim sim, Contract c, Vehicle v)
        {
            if (c.Paid) return;
            if (c.Internal == true)
            {
                c.Paid = true;
                c.Status = "completed";
                c.FinishedAt = sim.State.Time;
                var d0 = sim.Building(c.DestId);
                if (!string.IsNullOrEmpty(c.LineId)) Lines.OnDelivered(sim, c);
                else if (d0 != null) sim.Notify("success", Msg.Of("n.materialsDelivered", ("n", c.Quantity), ("dst", d0.Name)), $"mat-{c.Id}", 0);
                return;
            }
            c.Paid = true;
            c.Status = "completed";
            c.FinishedAt = sim.State.Time;
            var s = sim.State;
            var elapsed = c.FinishedAt.Value - (c.AcceptedAt ?? c.FinishedAt.Value);
            var parLimit = c.ParHours != null ? c.ParHours.Value * CONTRACTS.earlyParMul * SIM_SECONDS_PER_GAME_HOUR : c.DurationHours * SIM_SECONDS_PER_GAME_HOUR * CONTRACTS.earlyRatio;
            var early = elapsed <= Js.Max(0.1 * SIM_SECONDS_PER_GAME_HOUR, Js.Min(parLimit, c.DurationHours * SIM_SECONDS_PER_GAME_HOUR * 0.5));
            c.Early = early;
            var bonus = early ? Js.Round(c.Payment * CONTRACTS.onTimeBonusRatio) : 0;
            sim.Income(c.Payment, "contract");
            if (bonus != 0) sim.Income(bonus, "bonus");
            var counts = sim.State.RouteCounts ??= new JsMap<double>();
            var route = RouteKey(c.SourceId, c.DestId, c.Product);
            if (counts.Get(route, double.NaN) != 4) counts[route] = Js.Min(3, counts.Get(route, 0) + 1);
            c.ActualRevenue = c.Payment + bonus;
            if (v != null) v.Income += c.ActualRevenue;
            s.Reputation = Js.Min(100, s.Reputation + CONTRACTS.repGain);
            s.CompletedContracts += 1;
            CoastChallenge.Advance(sim, early);
            var p = s.Progress;
            p.TotalDeliveries += 1;
            s.Today.Deliveries += 1;
            if (early) { p.EarlyDeliveries += 1; s.Today.Early += 1; }
            if (c.Kind == "express") Orders.Count(sim, "express");
            if (p.FirstDeliveryAt == null) p.FirstDeliveryAt = s.Time;
            var dst = sim.Building(c.DestId);
            if (dst.Kind != "depot" && !p.ServedCustomers.Contains(dst.Id)) p.ServedCustomers.Add(dst.Id);
            var xp = (XP.deliveryBase + c.Quantity * XP.perUnit) * (early ? XP.earlyMul : 1) * CONTRACTS.kinds[c.Kind].XpMul;
            c.XpGained = Js.Round(xp);
            sim.AddXp(xp);
            var at = new Point(dst.X + dst.W / 2, dst.Y + dst.H / 2);
            sim.MoneyPop(c.ActualRevenue, at);
            sim.Emit(new GameEvent("contract_completed", ("id", c.Id), ("x", at.X), ("y", at.Y), ("early", early)));
            sim.Notify("success", Msg.Of(bonus != 0 ? "n.deliveredEarly" : "n.delivered", ("dst", dst.Name), ("amount", c.ActualRevenue)), $"done-{c.Id}", 0);
            if (!string.IsNullOrEmpty(c.ResidentId)) Residents.OnDelivered(sim, c);
        }

        public static void Fail(Sim sim, Contract c)
        {
            if (c.Status != "accepted" && c.Status != "in_transit") return;
            var s = sim.State;
            var src = sim.Building(c.SourceId);
            var dst = sim.Building(c.DestId);
            src.Reserved[c.Product] = Js.Max(0, src.Reserved.Get(c.Product, 0) - c.ReservedRemaining);
            c.ReservedRemaining = 0;
            if (dst.Kind == "depot" && !DepotWorksOps.IsDepotSupply(dst, c)) dst.Incoming = Js.Max(0, dst.Incoming - (c.Quantity - c.Delivered));
            if (s.Difficulty == "relaxed") c.Penalty = 0;
            sim.Expense(c.Penalty, "penalty");
            if (s.Difficulty != "relaxed") s.Reputation = Js.Max(0, s.Reputation - CONTRACTS.repLoss);
            s.Progress.FailedContracts += 1;
            s.Today.Failed += 1;
            c.Status = "failed";
            c.FinishedAt = s.Time;
            var v = sim.Vehicle(c.VehicleId);
            if (v != null)
            {
                if (v.Cargo > 0) { c.Liquidated += v.Cargo; v.Cargo = 0; v.CargoProduct = null; }
                ReleaseDock(sim, v);
                v.ContractId = null;
                v.LastContractId = c.Id;
                var home = sim.Building(v.HomeDepotId);
                Fleet.RouteVehicle(sim, v, home, "returning");
            }
            sim.Emit(new GameEvent("contract_failed", ("id", c.Id)));
            sim.Notify("error", Msg.Of("n.failed", ("src", src.Name), ("dst", dst.Name), ("amount", c.Penalty)), $"fail-{c.Id}", 0);
        }

        public static void ReleaseDock(Sim sim, Vehicle v)
        {
            foreach (var b in sim.State.Buildings)
            {
                if (b.Kind != "depot") continue;
                b.DockUsers = b.DockUsers.Where(id => id != v.Id).ToList();
                b.DockQueue = b.DockQueue.Where(id => id != v.Id).ToList();
            }
            v.WaitingForDock = false;
        }

        public static DepotDockLevel DockInfo(Building b) => DEPOT.dockLevels[(int)b.DockLevel];

        public static double SponsorAmount(Contract c) => Js.Min(REWARDS.sponsorCap, Js.Round(c.Payment * REWARDS.sponsorRatio));

        public static Check CanClaimSponsor(Sim sim, Contract c)
        {
            if (c.Status != "completed" || !c.Paid) return Check.No("r.sponsorNotCompleted");
            if (c.SponsorClaimed) return Check.No("r.sponsorClaimed");
            if (c.FinishedAt == null || sim.State.Time - c.FinishedAt.Value > REWARDS.sponsorWindowHours * SIM_SECONDS_PER_GAME_HOUR) return Check.No("r.sponsorExpired");
            return Check.Yes();
        }

        public static Check ClaimSponsorBonus(Sim sim, string contractId, string rewardId)
        {
            var p = sim.State.Progress;
            if (p.ClaimedRewards.Contains(rewardId)) return Check.No("r.rewardDuplicate");
            var c = sim.Contract(contractId);
            if (c == null) return Check.No("r.notFound");
            var chk = CanClaimSponsor(sim, c);
            if (!chk.Ok) return chk;
            var amount = SponsorAmount(c);
            c.SponsorClaimed = true;
            RememberReward(sim, rewardId);
            sim.Income(amount, "sponsor");
            var dst = sim.Building(c.DestId);
            sim.MoneyPop(amount, new Point(dst.X + dst.W / 2, dst.Y + dst.H / 2));
            sim.Notify("success", Msg.Of("n.sponsor", ("amount", amount)), $"sponsor-{c.Id}", 0);
            return Check.Yes();
        }

        public static Check CanRefreshOffers(Sim sim) =>
            sim.State.Progress.RefreshesToday >= REWARDS.refreshPerDay ? Check.No(Msg.Of("r.refreshLimit", ("n", REWARDS.refreshPerDay))) : Check.Yes();

        public static Check RefreshOffers(Sim sim, string rewardId)
        {
            var p = sim.State.Progress;
            if (p.ClaimedRewards.Contains(rewardId)) return Check.No("r.rewardDuplicate");
            var chk = CanRefreshOffers(sim);
            if (!chk.Ok) return chk;
            RememberReward(sim, rewardId);
            p.RefreshesToday += 1;
            foreach (var c in sim.State.Contracts) if (c.Status == "open") c.Status = "expired";
            double made = 0;
            var flow = Flow(sim);
            for (var i = 0; i < flow.MaxOpen * 3 && made < flow.MaxOpen; i++) if (Generate(sim) != null) made++;
            sim.State.NextContractGen = sim.State.Time + flow.Interval;
            sim.Notify("info", Msg.Of("n.refreshed", ("n", made)), "refreshed", 0);
            return Check.Yes();
        }

        static void RememberReward(Sim sim, string id)
        {
            var list = sim.State.Progress.ClaimedRewards;
            list.Add(id);
            if (list.Count > 200) list.RemoveRange(0, list.Count - 200);
        }

        public static void Tick(Sim sim, double dt)
        {
            var s = sim.State;
            foreach (var c in s.Contracts.ToList())
            {
                if (c.Status == "open" && s.Time >= c.ExpiresAt) c.Status = "expired";
                if ((c.Status == "accepted" || c.Status == "in_transit") && c.Deadline != null)
                {
                    if (s.Time >= c.Deadline) Fail(sim, c);
                    else if (!c.Warned && c.Deadline.Value - s.Time < c.DurationHours * SIM_SECONDS_PER_GAME_HOUR * 0.25)
                    {
                        c.Warned = true;
                        var dst = sim.Building(c.DestId);
                        sim.Notify("warning", Msg.Of("n.deadlineSoon", ("dst", dst.Name)), $"warn-{c.Id}", 0);
                    }
                }
            }
            var finished = s.Contracts.Where(c => c.Status == "completed" || c.Status == "failed" || c.Status == "expired").ToList();
            if (finished.Count > 40)
            {
                var drop = new HashSet<string>(finished.Take(finished.Count - 40).Select(c => c.Id));
                s.Contracts = s.Contracts.Where(c => !drop.Contains(c.Id)).ToList();
            }
            if (s.Time >= s.NextContractGen)
            {
                var flow = Flow(sim);
                s.NextContractGen = s.Time + flow.Interval * (s.Reputation < CONTRACTS.lowRep ? CONTRACTS.lowRepGenMul : 1);
                var open = s.Contracts.Count(c => c.Status == "open" && c.Internal != true);
                if (open < flow.MaxOpen) Generate(sim);
            }
        }
    }
}
