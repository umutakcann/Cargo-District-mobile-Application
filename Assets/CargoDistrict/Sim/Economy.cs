using System;
using System.Collections.Generic;
using System.Linq;
using static CargoDistrict.Sim.Balance;
using static CargoDistrict.Sim.CityConfig;

namespace CargoDistrict.Sim
{
    /// <summary>src/sim/economy.ts — üretim/tüketim, gün sonu, gün raporu.</summary>
    public static class Economy
    {
        static double Sk(Building b, string k) => b.Stock.Get(k, 0);

        public static void TickProduction(Sim sim, double dt)
        {
            var hours = dt / SIM_SECONDS_PER_GAME_HOUR;
            foreach (var b in sim.State.Buildings)
            {
                BUSINESS_DEFS.TryGetValue(b.Kind, out var def);
                if (b.Kind == "farm" || b.Kind == "factory" || b.Kind == "materials")
                {
                    var p = def.Produces;
                    b.Stock[p] = Js.Min(Growth.MaxStockOf(b), Sk(b, p) + def.ProductionPerHour.Value * Growth.RateMulOf(b) * hours);
                }
                else if (b.Kind == "processor")
                {
                    var raw = Sk(b, "raw_food"); var reservedRaw = b.Reserved.Get("raw_food", 0); var output = Sk(b, "processed_food");
                    var room = Js.Max(0, Growth.MaxStockOf(b) - output);
                    var convert = Js.Min(Js.Min(Js.Max(0, raw - reservedRaw), def.ProductionPerHour.Value * Growth.RateMulOf(b) * hours), room);
                    b.Stock["raw_food"] = raw - convert;
                    b.Stock["processed_food"] = output + convert;
                }
                else if (b.Kind == "market" && b.BuiltBy == "player")
                {
                    var mod = Identity.Mods(sim, b);
                    var cur = Sk(b, "processed_food");
                    var want = (RETAIL.baseDemandPerHour + (b.Demand ?? 0)) * mod.FoodDemand * hours;
                    var sold = Js.Min(cur, want);
                    var k = Js.Min(1, hours);
                    b.Service = (b.Service ?? 0) * (1 - k) + (want > 0 ? sold / want : 1) * k;
                    double soldAll = 0;
                    if (sold > 0)
                    {
                        b.Stock["processed_food"] = cur - sold;
                        var revenue = Ventures.RetailRevenue(sim.State, sold * PRODUCTS["processed_food"].UnitValue * RETAIL.priceMul * mod.FoodPrice);
                        LineJournal.CreditSale(sim.State, b.Id, "processed_food", cur, sold, revenue);
                        sim.Income(revenue, "market_sales");
                        Orders.Count(sim, "sales", revenue);
                        b.Sales = new SalesState { Units = (b.Sales?.Units ?? 0) + sold, Revenue = (b.Sales?.Revenue ?? 0) + revenue };
                        soldAll += sold;
                    }
                    var fcur = Sk(b, FRESH.product);
                    if (fcur > 0)
                    {
                        var residents = (b.Demand ?? 0) / CITY.demandPerResident;
                        var fwant = (FRESH.baseDemandPerHour + residents * FRESH.demandPerResidentHour) * mod.FoodDemand * hours;
                        var fsold = Js.Min(fcur, fwant);
                        if (fsold > 0)
                        {
                            b.Stock[FRESH.product] = fcur - fsold;
                            var revenue = Ventures.RetailRevenue(sim.State, fsold * PRODUCTS[FRESH.product].UnitValue * FRESH.priceMul * mod.FoodPrice);
                            LineJournal.CreditSale(sim.State, b.Id, FRESH.product, fcur, fsold, revenue);
                            sim.Income(revenue, "market_sales");
                            Orders.Count(sim, "sales", revenue);
                            b.Sales = new SalesState { Units = (b.Sales?.Units ?? 0) + fsold, Revenue = (b.Sales?.Revenue ?? 0) + revenue };
                            soldAll += fsold;
                        }
                    }
                    if (soldAll > 0) AddPackaging(b, soldAll * PACKAGING.perFoodSold * mod.Packaging);
                }
                else if (b.Kind == "fun")
                {
                    var mod = Identity.Mods(sim, b);
                    var cur = Sk(b, FUN.product);
                    var want = Js.Min(FUN.visitorsPerHour * mod.Visitors, (b.Demand ?? FUN.baseVisitorsPerHour) * mod.Visitors) * hours;
                    var served = Js.Min(want, cur / FUN.goodsPerVisitor);
                    var k = Js.Min(1, hours);
                    b.Service = (b.Service ?? 0) * (1 - k) + (want > 0 ? served / want : 1) * k;
                    if (served > 0)
                    {
                        b.Stock[FUN.product] = Js.Max(0, cur - served * FUN.goodsPerVisitor);
                        var revenue = served * FUN.ticket * mod.Ticket;
                        LineJournal.CreditSale(sim.State, b.Id, FUN.product, cur, served * FUN.goodsPerVisitor, revenue);
                        sim.Income(revenue, "fun_tickets");
                        Orders.Count(sim, "sales", revenue);
                        if (!string.IsNullOrEmpty(b.BuiltBy)) AddPackaging(b, served * PACKAGING.perVisitor);
                        b.Sales = new SalesState { Units = (b.Sales?.Units ?? 0) + served, Revenue = (b.Sales?.Revenue ?? 0) + revenue };
                    }
                }
                else if (b.Kind == "market" || b.Kind == "mall" || b.Kind == "hotel")
                {
                    var p = def.Consumes;
                    var cur = Sk(b, p);
                    b.Stock[p] = Js.Max(0, cur - (def.ConsumptionPerHour.Value * Growth.RateMulOf(b) + (b.Demand ?? 0)) * hours);
                }
            }
        }

        public static void DailyRollover(Sim sim)
        {
            var s = sim.State;
            Services.CityDaily(sim);
            foreach (var b in s.Buildings) if (b.Sales != null) b.Sales = new SalesState();
            foreach (var v in s.Vehicles)
            {
                var c = VEHICLE_TYPES[v.Type].DailyCost;
                sim.Expense(c, "daily_vehicle");
                v.Expense += c;
            }
            foreach (var _ in sim.OwnedDepots()) sim.Expense(DEPOT.dailyCost, "daily_depot");
            Loan.Daily(sim);
            var t = s.Today;
            Offline.Daily(sim, t);
            var net = t.Income - t.Expense;
            double? utilization = t.TotalVehicleTime > 0 ? t.BusyVehicleTime / t.TotalVehicleTime : (double?)null;
            var summary = new DaySummary
            {
                Day = s.Day, Income = Js.Round(t.Income), Expense = Js.Round(t.Expense), Net = Js.Round(net),
                Deliveries = t.Deliveries, Early = t.Early, Failed = t.Failed, Utilization = utilization, Vehicles = s.Vehicles.Count,
            };
            var rep = DayReport(t, summary);
            summary.Top = rep.top; summary.Tip = rep.tip;
            var p = s.Progress;
            p.ProfitStreak = net > 0 ? p.ProfitStreak + 1 : 0;
            p.BestDayProfit = Js.Max(p.BestDayProfit, net);
            if (utilization != null && s.Vehicles.Count >= 2 && t.Deliveries > 0) p.BestUtilization = Js.Max(p.BestUtilization, utilization.Value);
            p.RefreshesToday = 0;
            s.LastSummary = summary;
            s.Yesterday = t;
            s.Today = Sim.EmptyDay();
            s.Day += 1;
            sim.Emit(new GameEvent("day_end", ("summary", summary)));
            if (s.Cash < 0)
            {
                s.NegativeDays += 1;
                if (s.NegativeDays >= ECONOMY.bankruptDaysAllowed && Loan.Rescue(sim)) s.NegativeDays = 0;
                else if (s.NegativeDays >= ECONOMY.bankruptDaysAllowed)
                {
                    s.Bankrupt = true;
                    sim.Emit(new GameEvent("bankrupt"));
                    sim.Notify("error", Msg.Of("n.bankrupt"), "bankrupt", 0);
                }
                else sim.Notify("error", Msg.Of("n.negativeCash"), "neg-cash", 0);
            }
            else s.NegativeDays = 0;
        }

        static void AddPackaging(Building b, double amount) => b.Packaging = Js.Min(PACKAGING.max, (b.Packaging ?? 0) + amount);

        static readonly HashSet<string> INVEST = new HashSet<string> { "vehicle_purchase", "depot_build", "depot_upgrade", "construction", "materials", "land", "roads", "bridge", "move" };

        public static (List<TopItem> top, string tip) DayReport(DayStats t, DaySummary s)
        {
            var rows = t.ByCategory.Select(kv => new TopItem { Cat = kv.Key, Amount = Js.Round(double.IsNaN(kv.Value) ? 0 : kv.Value) }).Where(r => r.Amount != 0).ToList();
            var inc = rows.Where(r => r.Amount > 0).ToList(); Js.StableSortBy(inc, (a, b) => b.Amount - a.Amount);
            var exp = rows.Where(r => r.Amount < 0).ToList(); Js.StableSortBy(exp, (a, b) => a.Amount - b.Amount);
            double Sum(Func<string, bool> f) => rows.Where(r => r.Amount < 0 && f(r.Cat)).Aggregate(0.0, (n, r) => n - r.Amount);
            var invest = Sum(c => INVEST.Contains(c));
            var fix = Sum(c => c == "daily_vehicle" || c == "daily_depot" || c == "upkeep" || c == "loan_interest");
            var opIncome = rows.Where(r => r.Amount > 0 && r.Cat != "loan").Aggregate(0.0, (n, r) => n + r.Amount);
            var tip = "good";
            if (s.Failed > 0) tip = "failed";
            else if (s.Deliveries == 0) tip = "noJobs";
            else if (s.Net < 0 && invest > 0 && s.Net + invest >= 0) tip = "invest";
            else if (s.Net < 0 && fix > opIncome * 0.5) tip = "fixed";
            else if (s.Vehicles >= 2 && s.Utilization != null && s.Utilization < 0.3) tip = "idle";
            else if (s.Early == 0) tip = "early";
            return (inc.Take(2).Concat(exp.Take(2)).ToList(), tip);
        }
    }
}
