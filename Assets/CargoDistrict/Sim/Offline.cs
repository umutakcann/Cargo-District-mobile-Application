using System;
using System.Linq;

namespace CargoDistrict.Sim
{
    public class OfflineState
    {
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Include)] public double? LastSeen;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Include)] public double? AvgPassive;
        public double Pending, PendingHours;
    }

    /// <summary>src/sim/offline.ts — çevrimdışı hat geliri (gerçek saat oyun katmanından gelir).</summary>
    public static class Offline
    {
        public static OfflineState Empty() => new OfflineState();
        public static readonly string[] PASSIVE_CATEGORIES = { "market_sales", "fun_tickets", "recycling", "city_tax", "wholesale" };
        static readonly string[] WORKING = { "running", "waitingStock", "destFull", "backhaul" };

        public static System.Collections.Generic.List<DeliveryLine> WorkingLines(Sim sim) => sim.State.Lines.Where(l => l.Active && WORKING.Contains(l.Status)).ToList();

        public static double PassiveNet(Sim sim, DayStats day)
        {
            double sum = 0;
            foreach (var k in PASSIVE_CATEGORIES) sum += day.ByCategory.Get(k, 0);
            foreach (var l in sim.State.Lines) { var v = sim.Vehicle(l.VehicleId); if (v != null && l.Active) sum -= Balance.VEHICLE_TYPES[v.Type].DailyCost; }
            return sum;
        }

        public static void Daily(Sim sim, DayStats day)
        {
            var o = sim.State.Offline;
            var x = Js.Max(0, PassiveNet(sim, day));
            o.AvgPassive = o.AvgPassive == null ? x : o.AvgPassive.Value * (1 - Balance.OFFLINE.emaWeight) + x * Balance.OFFLINE.emaWeight;
        }

        public static double RatePerHour(Sim sim)
        {
            var o = sim.State.Offline;
            if (o.AvgPassive == null || o.AvgPassive.Value <= 0 || WorkingLines(sim).Count == 0) return 0;
            return o.AvgPassive.Value * Balance.OFFLINE.dayShare;
        }

        public static void MarkSeen(Sim sim, double nowMs) => sim.State.Offline.LastSeen = nowMs;

        public static double Accrue(Sim sim, double nowMs)
        {
            var o = sim.State.Offline;
            if (sim.State.Bankrupt) { o.LastSeen = nowMs; return 0; }
            if (o.LastSeen == null || double.IsNaN(o.LastSeen.Value) || double.IsInfinity(o.LastSeen.Value)) { o.LastSeen = nowMs; return o.Pending; }
            var elapsedMs = nowMs - o.LastSeen.Value;
            o.LastSeen = nowMs;
            if (!(elapsedMs >= Balance.OFFLINE.minMinutes * 60_000)) return o.Pending;
            var rate = RatePerHour(sim);
            if (rate <= 0) return o.Pending;
            var hours = Js.Min(Balance.OFFLINE.capHours, elapsedMs / 3_600_000);
            var room = Js.Max(0, Balance.OFFLINE.capHours - o.PendingHours);
            var add = Js.Min(hours, room);
            if (add <= 0) return o.Pending;
            o.PendingHours += add;
            o.Pending = Js.Round(rate * o.PendingHours);
            return o.Pending;
        }

        public static Check CanClaim(Sim sim) => sim.State.Offline.Pending <= 0 ? Check.No("r.offlineNone") : Check.Yes();

        public static Check Claim(Sim sim, string rewardId = null)
        {
            var chk = CanClaim(sim);
            if (!chk.Ok) return chk;
            var p = sim.State.Progress;
            if (rewardId != null)
            {
                if (p.ClaimedRewards.Contains(rewardId)) return Check.No("r.rewardDuplicate");
                p.ClaimedRewards.Add(rewardId);
                if (p.ClaimedRewards.Count > 200) p.ClaimedRewards.RemoveRange(0, p.ClaimedRewards.Count - 200);
            }
            var o = sim.State.Offline;
            var amount = Js.Round(o.Pending * (rewardId != null ? Balance.OFFLINE.adMul : 1));
            o.Pending = 0; o.PendingHours = 0;
            sim.Income(amount, "offline");
            sim.Notify("success", Msg.Of("n.offlineClaimed", ("amount", amount)), "offline-claim", 0);
            return new Check { Ok = true, Amount = amount };
        }

        static bool Fin(double? v) => v.HasValue && !double.IsNaN(v.Value) && !double.IsInfinity(v.Value);
        public static OfflineState Sanitize(OfflineState o)
        {
            o ??= new OfflineState();
            var pending = Fin(o.Pending) && o.Pending > 0 ? Js.Round(o.Pending) : 0;
            return new OfflineState
            {
                LastSeen = Fin(o.LastSeen) ? o.LastSeen : null,
                AvgPassive = Fin(o.AvgPassive) && o.AvgPassive >= 0 ? o.AvgPassive : null,
                Pending = pending,
                PendingHours = pending > 0 && Fin(o.PendingHours) ? Js.Max(0, Js.Min(Balance.OFFLINE.capHours, o.PendingHours)) : 0,
            };
        }
    }
}
