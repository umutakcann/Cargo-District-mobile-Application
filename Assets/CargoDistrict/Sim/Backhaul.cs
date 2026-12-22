using System;
using System.Linq;
using static CargoDistrict.Sim.Balance;
using static CargoDistrict.Sim.CityConfig;

namespace CargoDistrict.Sim
{
    public class BackPlan { public bool Ok; public Msg Reason; public double Amount, Income, Detour, DetourCost, ExtraSec; public string Risk = "low"; public double EmptyIn = double.PositiveInfinity; public Msg Home; }

    /// <summary>src/sim/backhaul.ts — v1.8 boş dönüş yükü (ambalaj → depo → geri dönüşüm).</summary>
    public static class Backhaul
    {
        public static string RiskOf(double emptyIn, double cycle, double extraSec)
        {
            if (emptyIn >= cycle + extraSec + 10) return "low";
            if (emptyIn >= cycle && emptyIn < cycle + extraSec) return "high";
            return "mid";
        }

        public static bool HoldsPackaging(Building b) => b != null && b.BuiltBy == "player" && b.Construction == null && (b.Kind == "market" || b.Kind == "fun");
        public static double PackagingFree(Building b) => Js.Max(0, Math.Floor((b.Packaging ?? 0) - (b.PackagingReserved ?? 0) + 1e-9));

        public static double ConsumptionRate(Sim sim, Building b, string product)
        {
            var mod = Identity.Mods(sim, b);
            var perHour = b.Kind == "market" && b.BuiltBy == "player"
                ? product == FRESH.product
                    ? (FRESH.baseDemandPerHour + ((b.Demand ?? 0) / CITY.demandPerResident) * FRESH.demandPerResidentHour) * mod.FoodDemand
                    : (RETAIL.baseDemandPerHour + (b.Demand ?? 0)) * mod.FoodDemand
                : b.Kind == "fun" ? Js.Min(FUN.visitorsPerHour * mod.Visitors, (b.Demand ?? FUN.baseVisitorsPerHour) * mod.Visitors) * FUN.goodsPerVisitor
                : 0;
            return perHour / SIM_SECONDS_PER_GAME_HOUR;
        }

        static double Fin(double x, double alt) => double.IsInfinity(x) || double.IsNaN(x) ? alt : x;

        public static BackPlan Plan(Sim sim, DeliveryLine line, Vehicle vehicle = null)
        {
            var v = vehicle ?? sim.Vehicle(line.VehicleId);
            var dst = sim.Building(line.DestId); var src = sim.Building(line.SourceId);
            if (!HoldsPackaging(dst)) return new BackPlan { Reason = Msg.Of("r.backNoPackaging") };
            if (v == null || src == null) return new BackPlan { Reason = Msg.Of("r.backNoVehicle") };
            var home = sim.Building(v.HomeDepotId);
            if (home == null) return new BackPlan { Reason = Msg.Of("r.backNoVehicle") };
            var T = VEHICLE_TYPES[v.Type];
            var amount = Js.Min(T.Capacity, PackagingFree(dst));
            var toHome = sim.RouteTiles(dst.Access, home.Access);
            var direct = sim.RouteTiles(dst.Access, src.Access);
            var homeSrc = src.Id == home.Id ? 0 : sim.RouteTiles(home.Access, src.Access);
            if (double.IsInfinity(toHome) || double.IsNaN(toHome)) return new BackPlan { Reason = Msg.Of("r.backNoRoute", ("to", home.Name)) };
            var detour = Js.Max(0, Js.Round(toHome + Fin(homeSrc, 0) - Fin(direct, toHome)));
            var extraSec = 2 * (LOADING.baseTime + Js.Max(amount, PACKAGING.minLoad) / LOADING.businessRate) + detour / T.Speed;
            var rate = ConsumptionRate(sim, dst, line.Product);
            var level = dst.Stock.Get(line.Product, 0);
            var emptyIn = rate > 0 ? level / rate : double.PositiveInfinity;
            var cycle = (2 * Fin(direct, toHome)) / T.Speed + 2 * (LOADING.baseTime + line.MaxLoad / LOADING.businessRate);
            var risk = RiskOf(emptyIn, cycle, extraSec);
            var p = new BackPlan { Amount = amount, Income = amount * PACKAGING.price, Detour = detour, DetourCost = detour * T.CostPerTile, ExtraSec = extraSec, Risk = risk, EmptyIn = emptyIn };
            if (amount < PACKAGING.minLoad) { p.Reason = Msg.Of("r.backTooLittle", ("n", PackagingFree(dst)), ("min", PACKAGING.minLoad)); return p; }
            if (risk == "high") { p.Reason = Msg.Of("r.backPriority"); return p; }
            p.Ok = true;
            return p;
        }

        public static bool TryStartBackhaul(Sim sim, Vehicle v, DeliveryLine line)
        {
            if (line == null || line.Backhaul != true || !line.Active) return false;
            var plan = Plan(sim, line, v);
            line.BackSkip = plan.Ok ? null : plan.Reason;
            if (!plan.Ok) return false;
            var dst = sim.Building(line.DestId);
            dst.PackagingReserved = (dst.PackagingReserved ?? 0) + plan.Amount;
            v.Back = new BackLoad { Kind = "packaging", FromId = dst.Id, Amount = plan.Amount, Loaded = false, LineId = line.Id };
            v.State = "collecting";
            v.TargetBuildingId = dst.Id;
            v.ActionAmount = plan.Amount;
            v.ActionTotal = Ventures.HandlingDuration(sim.State, LOADING.baseTime + plan.Amount / LOADING.businessRate);
            v.ActionTimer = v.ActionTotal;
            return true;
        }

        public static bool TryStartDrop(Sim sim, Vehicle v)
        {
            if (v.Back == null || !v.Back.Loaded) return false;
            v.State = "collecting";
            v.ActionAmount = v.Back.Amount;
            v.ActionTotal = Ventures.HandlingDuration(sim.State, LOADING.baseTime + v.Back.Amount / LOADING.businessRate);
            v.ActionTimer = v.ActionTotal;
            return true;
        }

        public static string FinishCollect(Sim sim, Vehicle v)
        {
            var back = v.Back;
            if (back == null) return "home";
            if (!back.Loaded)
            {
                var src = sim.Building(back.FromId);
                double got = 0;
                if (src != null)
                {
                    got = Js.Max(0, Js.Min(back.Amount, Math.Floor((src.Packaging ?? 0) + 1e-9)));
                    src.Packaging = Js.Max(0, (src.Packaging ?? 0) - got);
                    src.PackagingReserved = Js.Max(0, (src.PackagingReserved ?? 0) - back.Amount);
                }
                if (got <= 0) { sim.Emit(new GameEvent("backhaul_cancelled")); v.Back = null; return "home"; }
                back.Amount = got;
                back.Loaded = true;
                return "home";
            }
            var income = back.Amount * PACKAGING.price;
            sim.Income(income, "recycling");
            v.Income += income;
            var line = sim.State.Lines.FirstOrDefault(l => l.Id == back.LineId);
            if (line != null)
            {
                line.BackTrips = (line.BackTrips ?? 0) + 1;
                line.BackUnits = (line.BackUnits ?? 0) + back.Amount;
                LineJournal.Entry(line, sim.State.Day).Income += income;
                line.BackIncome = (line.BackIncome ?? 0) + income;
            }
            sim.Emit(new GameEvent("backhaul_sold", ("vehicleId", v.Id), ("amount", back.Amount), ("income", income)));
            v.Back = null;
            return "idle";
        }

        public static void ReleaseBack(Sim sim, Vehicle v)
        {
            if (v.Back == null || v.Back.Loaded) return;
            sim.Emit(new GameEvent("backhaul_cancelled"));
            var b = sim.Building(v.Back.FromId);
            if (b != null) b.PackagingReserved = Js.Max(0, (b.PackagingReserved ?? 0) - v.Back.Amount);
            v.Back = null;
        }

        public static BackPlan Preview(Sim sim, string srcId, string dstId, string product, string vehicleId)
        {
            var src = sim.Building(srcId); var dst = sim.Building(dstId);
            if (src == null || !HoldsPackaging(dst)) return null;
            var v = vehicleId != null ? sim.Vehicle(vehicleId) : null;
            var T = VEHICLE_TYPES[v?.Type ?? "van"];
            var home = (v != null ? sim.Building(v.HomeDepotId) : null) ?? sim.OwnedDepots().FirstOrDefault();
            if (home == null) return null;
            var mod = Identity.Mods(sim, dst);
            var perUnit = dst.Kind == "fun" ? PACKAGING.perVisitor / FUN.goodsPerVisitor : PACKAGING.perFoodSold * mod.Packaging;
            var amount = Js.Min(T.Capacity, Math.Floor(T.Capacity * perUnit));
            var toHome = sim.RouteTiles(dst.Access, home.Access);
            var direct = sim.RouteTiles(dst.Access, src.Access);
            var homeSrc = src.Id == home.Id ? 0 : sim.RouteTiles(home.Access, src.Access);
            if (double.IsInfinity(toHome) || double.IsNaN(toHome)) return new BackPlan { Reason = Msg.Of("r.backNoRoute", ("to", home.Name)) };
            var detour = Js.Max(0, Js.Round(toHome + Fin(homeSrc, 0) - Fin(direct, toHome)));
            var extraSec = 2 * (LOADING.baseTime + Js.Max(amount, PACKAGING.minLoad) / LOADING.businessRate) + detour / T.Speed;
            var rate = ConsumptionRate(sim, dst, product);
            var emptyIn = rate > 0 ? (dst.Stock.Get(product, 0) + T.Capacity) / rate : double.PositiveInfinity;
            var cycle = (2 * Fin(direct, toHome)) / T.Speed + 2 * (LOADING.baseTime + T.Capacity / LOADING.businessRate);
            return new BackPlan { Ok = true, Amount = amount, Income = amount * PACKAGING.price, Detour = detour, DetourCost = detour * T.CostPerTile, ExtraSec = extraSec, Risk = RiskOf(emptyIn, cycle, extraSec), Home = home.Name };
        }
    }
}
