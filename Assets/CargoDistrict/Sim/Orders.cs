using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace CargoDistrict.Sim
{
    public class DailyOrder { public string Id, Kind; public double Target, Base, Money, Xp; public bool Claimed; }
    public class OrderTotals { public double LineTrips, Sales, Express; }
    public class OrdersState
    {
        [JsonProperty(NullValueHandling = NullValueHandling.Include)] public string Date;
        public List<DailyOrder> List = new List<DailyOrder>(); public bool BonusClaimed; public double Streak;
        [JsonProperty(NullValueHandling = NullValueHandling.Include)] public string LastFullDate;
        public OrderTotals Totals = new OrderTotals();
    }

    /// <summary>src/sim/orders.ts — günlük sipariş panosu. Gün anahtarı (YYYY-MM-DD) oyun katmanından gelir.</summary>
    public static class Orders
    {
        public static OrdersState Empty() => new OrdersState();

        public static void Count(Sim sim, string k, double n = 1)
        {
            var t = sim.State.Orders?.Totals;
            if (t == null || !(n > 0)) return;
            if (k == "lineTrips") t.LineTrips += n; else if (k == "sales") t.Sales += n; else if (k == "express") t.Express += n;
        }

        public static double Counter(Sim sim, string kind)
        {
            var s = sim.State;
            switch (kind)
            {
                case "deliver": return s.Progress.TotalDeliveries;
                case "early": return s.Progress.EarlyDeliveries;
                case "line_trips": return s.Orders.Totals.LineTrips;
                case "sales": return Math.Floor(s.Orders.Totals.Sales);
                case "express": return s.Orders.Totals.Express;
            }
            return double.NaN;
        }

        public static List<string> AvailableKinds(Sim sim)
        {
            var s = sim.State;
            var output = new List<string> { "deliver", "early" };
            if (s.Lines.Count > 0) output.Add("line_trips");
            if (s.Buildings.Any(b => b.BuiltBy == "player" && (b.Kind == "market" || b.Kind == "fun") && b.Construction == null)) output.Add("sales");
            if (s.Progress.Level >= Balance.ORDERS.kinds["express"].UnlockLevel) output.Add("express");
            return output;
        }

        static uint HashKey(string text)
        {
            unchecked
            {
                var h = (int)0x811c9dc5;
                foreach (var ch in text) { h ^= ch; h = Js.Imul(h, 0x01000193); }
                return (uint)h;
            }
        }

        public static string PrevDateKey(string key)
        {
            var p = key.Split('-').Select(int.Parse).ToArray();
            var dt = new DateTime(p[0], 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(p[1] - 1).AddDays(p[2] - 1).AddDays(-1);
            return dt.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        }

        static readonly Regex DateRe = new Regex(@"^\d{4}-\d{2}-\d{2}$");
        public static bool ValidDateKey(string k) => k != null && DateRe.IsMatch(k);

        static List<DailyOrder> Make(Sim sim, string date)
        {
            var rng = new Rng(HashKey(date) ^ Js.ToUint32(sim.State.Seed));
            var kinds = AvailableKinds(sim);
            var pick = new List<string>();
            while (pick.Count < Balance.ORDERS.perDay && kinds.Count > 0)
            {
                var i = (int)Math.Floor(rng.Next() * kinds.Count);
                pick.Add(kinds[i]); kinds.RemoveAt(i);
            }
            var lvlMul = 1 + Balance.ORDERS.levelMul * (sim.State.Progress.Level - 1);
            return pick.Select((kind, i) =>
            {
                var def = Balance.ORDERS.kinds[kind];
                double target;
                if (kind == "sales")
                {
                    var avg = sim.State.Offline?.AvgPassive ?? 0;
                    target = Js.Max(def.Target[0], Js.Round((avg * 0.6) / 100) * 100);
                }
                else
                {
                    var lvlStep = Js.Min(1, (sim.State.Progress.Level - 1) / 6);
                    double lo = def.Target[0], hi = def.Target[1];
                    target = Js.Round(lo + (hi - lo) * Js.Min(1, lvlStep * 0.7 + rng.Next() * 0.3));
                }
                return new DailyOrder { Id = $"{date}:{i}", Kind = kind, Target = target, Base = Counter(sim, kind), Money = Js.Round((def.Money * lvlMul) / 50) * 50, Xp = Js.Round(def.Xp * lvlMul), Claimed = false };
            }).ToList();
        }

        public static (double cur, double target, bool done) Progress(Sim sim, DailyOrder o)
        {
            var cur = Js.Max(0, Js.Min(o.Target, Counter(sim, o.Kind) - o.Base));
            return (cur, o.Target, cur >= o.Target);
        }

        public static double StreakBonus(double streak) => Balance.ORDERS.allBonus + Balance.ORDERS.streakStep * Js.Min(Balance.ORDERS.streakMax, Js.Max(0, streak));

        public static double CurrentStreak(Sim sim)
        {
            var o = sim.State.Orders;
            if (o.LastFullDate == null || o.Date == null) return 0;
            return o.LastFullDate == o.Date || o.LastFullDate == PrevDateKey(o.Date) ? o.Streak : 0;
        }

        public static bool Refresh(Sim sim, string date)
        {
            if (!ValidDateKey(date)) return false;
            var o = sim.State.Orders;
            if (o.Date == date) return false;
            if (o.Date != null && string.CompareOrdinal(date, o.Date) < 0) return false;
            if (o.Date != null)
            {
                double auto = 0;
                foreach (var x in o.List) if (!x.Claimed && Progress(sim, x).done) auto += Grant(sim, x);
                if (o.List.Count > 0 && o.List.All(x => x.Claimed) && !o.BonusClaimed) auto += GrantBonus(sim);
                if (auto > 0) sim.Notify("success", Msg.Of("n.ordersAuto", ("amount", auto)), "orders-auto", 0);
            }
            o.Date = date;
            o.List = Make(sim, date);
            o.BonusClaimed = false;
            return true;
        }

        static double Grant(Sim sim, DailyOrder x)
        {
            x.Claimed = true;
            sim.Income(x.Money, "orders");
            sim.AddXp(x.Xp);
            sim.Emit(new GameEvent("order_done", ("id", x.Id)));
            return x.Money;
        }

        static double GrantBonus(Sim sim)
        {
            var o = sim.State.Orders;
            var date = o.Date;
            o.Streak = o.LastFullDate == PrevDateKey(date) ? o.Streak + 1 : o.LastFullDate == date ? o.Streak : 1;
            o.LastFullDate = date;
            o.BonusClaimed = true;
            var amount = StreakBonus(o.Streak);
            sim.Income(amount, "orders");
            return amount;
        }

        public static Check CanClaim(Sim sim, string id)
        {
            var x = sim.State.Orders.List.FirstOrDefault(o => o.Id == id);
            if (x == null) return Check.No("r.notFound");
            if (x.Claimed) return Check.No("r.orderClaimed");
            if (!Progress(sim, x).done) return Check.No("r.orderNotDone");
            return Check.Yes();
        }

        public static Check Claim(Sim sim, string id)
        {
            var chk = CanClaim(sim, id);
            if (!chk.Ok) return chk;
            var o = sim.State.Orders;
            var x = o.List.First(y => y.Id == id);
            var amount = Grant(sim, x);
            double bonus = 0;
            if (o.List.All(y => y.Claimed) && !o.BonusClaimed) bonus = GrantBonus(sim);
            sim.Notify("success", Msg.Of(bonus != 0 ? "n.ordersAll" : "n.orderClaimed", ("amount", amount), ("bonus", bonus), ("n", o.Streak)), $"order-{id}", 0);
            return new Check { Ok = true, Bonus = bonus };
        }

        public static int Claimable(Sim sim) => sim.State.Orders.List.Count(x => !x.Claimed && Progress(sim, x).done);

        static double N(double v) => !double.IsNaN(v) && !double.IsInfinity(v) && v >= 0 ? v : 0;
        public static OrdersState Sanitize(OrdersState o)
        {
            o ??= new OrdersState();
            var kinds = Balance.ORDERS.kinds.Keys.ToList();
            return new OrdersState
            {
                Date = ValidDateKey(o.Date) ? o.Date : null,
                List = o.List == null ? new List<DailyOrder>() : o.List.Where(d => d != null && d.Id != null && kinds.Contains(d.Kind) && N(d.Target) > 0)
                    .Select(d => new DailyOrder { Id = d.Id, Kind = d.Kind, Target = Js.Round(d.Target), Base = N(d.Base), Money = N(d.Money), Xp = N(d.Xp), Claimed = d.Claimed })
                    .Take((int)Balance.ORDERS.perDay).ToList(),
                BonusClaimed = o.BonusClaimed,
                Streak = Math.Floor(N(o.Streak)),
                LastFullDate = ValidDateKey(o.LastFullDate) ? o.LastFullDate : null,
                Totals = new OrderTotals { LineTrips = N(o.Totals?.LineTrips ?? 0), Sales = N(o.Totals?.Sales ?? 0), Express = N(o.Totals?.Express ?? 0) },
            };
        }
    }
}
