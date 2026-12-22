using System;
using System.Collections.Generic;
using System.Linq;
using static CargoDistrict.Sim.Balance;

namespace CargoDistrict.Sim
{
    public class AirFlight { public string Id, DepotId, Product; public double Amount, StartedAt; public bool Paid; }
    public class LogisticsState { public List<AirFlight> Flights = new List<AirFlight>(); public double Completed, Revenue; }

    /// <summary>src/sim/logistics.ts — hava kargo bağlantısı ve otomatik hava hatları.</summary>
    public static class Logistics
    {
        public const double AIR_LINK_COST = 1800, AIR_DURATION = 150, AIR_FEE = 60, AIR_QTY = 20;
        public static LogisticsState Empty() => new LogisticsState();

        public static string FlightPhase(AirFlight f, double time)
        {
            var t = Js.Max(0, time - f.StartedAt);
            return t < 12 ? "loading" : t < 22 ? "taxi" : t < 32 ? "takeoff" : t < 118 ? "flight" : t < 130 ? "landing" : t < AIR_DURATION ? "unloading" : "done";
        }
        public static AirFlight ActiveFlight(Sim sim, string id) => sim.State.Logistics?.Flights.FirstOrDefault(f => f.DepotId == id && !f.Paid);

        public static string AirLinkReason(Sim sim, Building b)
        {
            if (!b.Owned || b.Kind != "depot") return "ops.notDepot";
            if (b.AirLink == true) return "ops.already";
            if (sim.Level < 2) return "ops.needLevel";
            if (!sim.CanAfford(AIR_LINK_COST)) return "ops.noCash";
            if (!sim.Connected(b.Access)) return "ops.noRoad";
            return null;
        }
        public static bool OpenAirLink(Sim sim, string id)
        {
            var b = sim.Building(id); if (b == null || AirLinkReason(sim, b) != null) return false;
            sim.Expense(AIR_LINK_COST, "depot_upgrade"); b.AirLink = true; return true;
        }
        public static string DispatchReason(Sim sim, Building b, string p)
        {
            if (!b.Owned || b.Kind != "depot" || b.AirLink != true) return "ops.needLink";
            if (ActiveFlight(sim, b.Id) != null) return "ops.busy";
            if (!sim.Connected(b.Access)) return "ops.noRoad";
            if (sim.Available(b, p) < AIR_QTY) return "ops.noStock";
            if (!sim.CanAfford(AIR_FEE)) return "ops.noCash";
            return null;
        }
        public static bool DispatchAir(Sim sim, string id, string p)
        {
            var b = sim.Building(id);
            if (p == null || !PRODUCTS.ContainsKey(p) || b == null || DispatchReason(sim, b, p) != null) return false;
            var l = sim.State.Logistics ??= Empty();
            sim.Expense(AIR_FEE, "distance"); b.Stock[p] = b.Stock.Get(p, 0) - AIR_QTY;
            l.Flights.Add(new AirFlight { Id = sim.NewId("air"), DepotId = id, Product = p, Amount = AIR_QTY, StartedAt = sim.State.Time, Paid = false });
            return true;
        }
        public static double AirRevenue(string p) => Js.Round(PRODUCTS[p].UnitValue * AIR_QTY * 2.2);

        public static void Tick(Sim sim)
        {
            var l = sim.State.Logistics; if (l == null) return;
            foreach (var f in l.Flights)
            {
                if (f.Paid || sim.State.Time - f.StartedAt < AIR_DURATION) continue;
                f.Paid = true;
                var revenue = AirRevenue(f.Product);
                sim.Income(revenue, "contract"); sim.AddXp(15); l.Completed++; l.Revenue += revenue;
                sim.Notify("success", Msg.Of("ops.flightDone", ("amount", revenue)), f.Id, 0);
            }
            l.Flights = l.Flights.Where(f => !f.Paid || sim.State.Time - f.StartedAt < AIR_DURATION + 30).ToList();
            TickAirRoutes(sim);
        }

        static bool Fin(double x) => !double.IsNaN(x) && !double.IsInfinity(x);
        public static void Normalize(GameState s)
        {
            var l = s.Logistics ?? Empty();
            var seen = new HashSet<string>();
            l.Flights = (l.Flights ?? new List<AirFlight>()).Where(f =>
            {
                if (f == null || f.Id == null || seen.Contains(f.Id) || !s.Buildings.Any(b => b.Id == f.DepotId && b.Kind == "depot" && b.Owned) || f.Product == null || !PRODUCTS.ContainsKey(f.Product)
                    || f.Amount != AIR_QTY || !Fin(f.StartedAt) || f.StartedAt < 0 || f.StartedAt > s.Time) return false;
                seen.Add(f.Id); return true;
            }).ToList();
            l.Completed = Fin(l.Completed) ? Js.Max(0, Math.Floor(l.Completed)) : 0;
            l.Revenue = Fin(l.Revenue) ? Js.Max(0, l.Revenue) : 0;
            s.Logistics = l;
        }

        public class CityPop { public double Population, Capacity, Supplied, Happiness, Jobs, Workforce, Employed, Tax; }
        public static CityPop CityPopulation(Sim sim)
        {
            var homes = sim.State.Buildings.Where(b => b.Kind == "house").ToList();
            var population = sim.Population();
            var capacity = homes.Aggregate(0.0, (a, b) => a + Services.HouseCap(b));
            var supplied = homes.Aggregate(0.0, (a, b) => a + (b.Supplied == true ? Math.Floor(b.Residents ?? 0) : 0));
            var happiness = population != 0 ? Js.Round(homes.Aggregate(0.0, (a, b) => a + (b.Sat ?? 50) * Math.Floor(b.Residents ?? 0)) / population) : 0;
            var jobs = sim.State.Buildings.Aggregate(0.0, (a, b) => a + (b.Kind == "depot" && b.Owned ? 8 + b.CapacityLevel * 4 : b.Kind == "market" && b.BuiltBy == "player" ? 6 : 0));
            var workforce = Math.Floor(population * 0.6);
            return new CityPop { Population = population, Capacity = capacity, Supplied = supplied, Happiness = happiness, Jobs = jobs, Workforce = workforce, Employed = Js.Min(jobs, workforce), Tax = Js.Round(homes.Aggregate(0.0, (a, b) => a + Services.TaxFor(b))) };
        }

        public static string AirRouteReason(Sim sim, AirRoute route)
        {
            if (sim.State.Ventures.Ranks.Get("aviation", 0) < 1) return "auto.locked";
            var b = sim.Building(route.DepotId);
            if (b == null) return "ops.notDepot";
            var reason = DispatchReason(sim, b, route.Product);
            if (reason != null) return reason;
            if (sim.Available(b, route.Product) - AIR_QTY < route.Reserve) return "auto.reserveWait";
            if (sim.State.Cash - AIR_FEE < route.CashBuffer) return "auto.cashWait";
            return null;
        }
        public static bool ConfigureAirRoute(Sim sim, AirRoute route)
        {
            var b = sim.Building(route.DepotId);
            if (sim.State.Ventures.Ranks.Get("aviation", 0) < 1 || b == null || !b.Owned || b.Kind != "depot" || b.AirLink != true || route.Product == null || !PRODUCTS.ContainsKey(route.Product)
                || !new double[] { 0, 20, 40, 80 }.Contains(route.Reserve) || !new double[] { 500, 1000, 2000 }.Contains(route.CashBuffer)) return false;
            sim.State.Ventures.Routes = sim.State.Ventures.Routes.Where(r => r.DepotId != route.DepotId).ToList();
            sim.State.Ventures.Routes.Add(new AirRoute { DepotId = route.DepotId, Product = route.Product, Reserve = route.Reserve, CashBuffer = route.CashBuffer });
            return true;
        }
        public static void StopAirRoute(Sim sim, string id) => sim.State.Ventures.Routes = sim.State.Ventures.Routes.Where(r => r.DepotId != id).ToList();
        public static void TickAirRoutes(Sim sim)
        {
            foreach (var route in (sim.State.Ventures?.Routes ?? new List<AirRoute>()).ToList()) if (AirRouteReason(sim, route) == null) DispatchAir(sim, route.DepotId, route.Product);
        }

        public class AirOption { public double Units, Net, PerUnit, Hours; public string Reason; }
        public class LandOption { public string Id; public double Units, Net, PerUnit, Hours; public string Vehicle; }
        public static (AirOption air, LandOption land) AirVsLand(Sim sim, Building depot, string p)
        {
            var hour = SIM_SECONDS_PER_GAME_HOUR;
            var air = new AirOption { Units = AIR_QTY, Net = AirRevenue(p) - AIR_FEE, PerUnit = (AirRevenue(p) - AIR_FEE) / AIR_QTY, Hours = AIR_DURATION / hour, Reason = DispatchReason(sim, depot, p) };
            LandOption land = null;
            var types = sim.State.Vehicles.Where(v => v.HomeDepotId == depot.Id).Select(v => v.Type).Distinct().ToList();
            foreach (var c in sim.State.Contracts)
            {
                if (c.Internal == true || !string.IsNullOrEmpty(c.LineId) || c.Status != "open" || c.SourceId != depot.Id || c.Product != p) continue;
                foreach (var ty in types)
                {
                    var e = Contracts.EstimateFor(sim, c, ty); if (!e.Reachable) continue;
                    var net = c.Payment - e.Cost;
                    if (land == null || net / c.Quantity > land.PerUnit) land = new LandOption { Id = c.Id, Units = c.Quantity, Net = net, PerUnit = net / c.Quantity, Hours = e.Hours, Vehicle = ty };
                }
            }
            return (air, land);
        }
    }
}
