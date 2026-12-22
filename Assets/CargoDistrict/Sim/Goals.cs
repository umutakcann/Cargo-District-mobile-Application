using System.Linq;
using static CargoDistrict.Sim.Balance;

namespace CargoDistrict.Sim
{
    /// <summary>src/sim/goals.ts</summary>
    public static class Goals
    {
        public static (double cur, double target) Progress(Sim sim, GoalDef g)
        {
            var s = sim.State; var p = s.Progress;
            switch (g.Id)
            {
                case "first_delivery": return (Js.Min(1, p.TotalDeliveries), 1);
                case "first_upgrade": return (Js.Min(1, p.UpgradesBought), 1);
                case "five_contracts": return (Js.Min(5, s.CompletedContracts), 5);
                case "first_medium": return (s.Vehicles.Any(v => v.Type == "medium") ? 1 : 0, 1);
                case "early_10": return (Js.Min(10, p.EarlyDeliveries), 10);
                case "efficient_day": return (Js.Min(g.Target.Value, p.BestUtilization), g.Target.Value);
                case "profit_day": return (Js.Max(0, Js.Min(g.Target.Value, p.BestDayProfit)), g.Target.Value);
                case "second_depot": return (Js.Min(2, sim.OwnedDepots().Count), 2);
                case "hotel_delivery":
                    {
                        var hotel = s.Buildings.FirstOrDefault(b => b.Kind == "hotel");
                        return (hotel != null && p.ServedCustomers.Contains(hotel.Id) ? 1 : 0, 1);
                    }
                case "serve_region":
                    {
                        var customers = s.Buildings.Where(b => !b.Owned && b.Kind != "farm" && b.Kind != "factory").ToList();
                        return (customers.Count(b => p.ServedCustomers.Contains(b.Id)), customers.Count);
                    }
                case "profit_streak": return (Js.Min(g.Target.Value, p.ProfitStreak), g.Target.Value);
                case "company_value": return (Js.Min(g.Target.Value, sim.CompanyValue()), g.Target.Value);
            }
            return (0, 1);
        }

        public static bool Done(Sim sim, string id)
        {
            var g = GOALS.First(x => x.Id == id);
            var pr = Progress(sim, g);
            return pr.cur >= pr.target;
        }

        public static GoalDef Current(Sim sim) => GOALS.FirstOrDefault(g => !sim.State.Goals.Get(g.Id, false));

        public static void CheckAll(Sim sim)
        {
            var s = sim.State;
            foreach (var g in GOALS)
            {
                if (s.Goals.Get(g.Id, false)) continue;
                if (Done(sim, g.Id))
                {
                    s.Goals[g.Id] = true;
                    sim.Income(g.Reward, "goal");
                    sim.Emit(new GameEvent("goal_completed", ("id", g.Id)));
                    sim.Notify("success", Msg.Of("n.goalDone", ("goal", Msg.Of($"goal.{g.Id}")), ("amount", g.Reward)), $"goal-{g.Id}", 0);
                    sim.AddXp(g.Xp);
                }
            }
        }
    }
}
