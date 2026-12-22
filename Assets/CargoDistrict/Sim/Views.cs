using System;
using System.Collections.Generic;
using System.Linq;
using static CargoDistrict.Sim.Balance;

namespace CargoDistrict.Sim
{
    // Salt okunur projeksiyonlar ve küçük öğretici kuralları: receipt.ts, deliveryIntro.ts, alerts.ts, narratorNews.ts, journey.ts.
    // Arayüz (Unity UI) aynı kuralları buradan okur; kayda yeni alan yazılmaz.

    public class Receipt { public double Payment, Bonus, Cost, Penalty, Net; }
    public static class ReceiptOps
    {
        /// <summary>Kaydedilmiş tutarlar (yeni tahmin değil). Dönüş yolu actualCost'a hâlâ eklenebilir.</summary>
        public static Receipt Of(Contract c)
        {
            var payment = c.Status == "completed" && c.Internal != true ? Js.Min(c.Payment, c.ActualRevenue) : 0;
            var bonus = c.Status == "completed" && c.Internal != true ? Js.Max(0, c.ActualRevenue - payment) : 0;
            var penalty = c.Status == "failed" ? c.Penalty : 0;
            return new Receipt { Payment = payment, Bonus = bonus, Cost = c.ActualCost, Penalty = penalty, Net = c.ActualRevenue - c.ActualCost - penalty };
        }
    }

    public static class DeliveryIntro
    {
        const string FLAG = "deliveryIntro318";
        public static readonly string[] STEPS = { "openContracts", "accept", "assign", "deliver" };
        public static bool On(GameState s) => s.Chapter.Flags.Contains(FLAG);
        public static void Start(GameState s)
        {
            if (!On(s)) s.Chapter.Flags.Add(FLAG);
            s.Tutorial = new TutorialState { Active = true, Completed = false, Step = 0 };
        }
        /// <summary>Yalnız gerçek teslimatlarla ilerler. Başarısız/iptal iş kurtarılabilir adıma döner.</summary>
        public static bool Tick(GameState s, bool contractsOpen)
        {
            var t = s.Tutorial;
            if (!On(s) || !t.Active || t.Completed) return false;
            var before = t.Step;
            var accepted = s.Contracts.Any(c => c.Internal != true && c.Status == "accepted");
            var moving = s.Contracts.Any(c => c.Internal != true && c.Status == "in_transit");
            if (s.Progress.TotalDeliveries > 0) { t.Completed = true; t.Active = false; return true; }
            if (t.Step == 0 && contractsOpen) t.Step = 1;
            else if (t.Step == 1 && (accepted || moving)) t.Step = moving ? 3 : 2;
            else if (t.Step == 2) t.Step = moving ? 3 : accepted ? 2 : 1;
            else if (t.Step == 3 && !moving) t.Step = accepted ? 2 : 1;
            return t.Step != before;
        }
    }

    public class DockAlert { public string Level, Reason; public double Count; }
    public class DockAlerts { public DockAlert Contracts, Fleet; }
    public static class Alerts
    {
        public const double URGENT_SHARE = 0.25;
        static DockAlert None() => new DockAlert();
        static bool IsLive(Contract c) => (c.Status == "accepted" || c.Status == "in_transit") && c.Internal != true;
        public static bool IsUrgent(Sim sim, Contract c) => IsLive(c) && c.Deadline != null && c.Deadline.Value - sim.State.Time < c.DurationHours * SIM_SECONDS_PER_GAME_HOUR * URGENT_SHARE;
        public static DockAlerts Of(Sim sim)
        {
            var s = sim.State;
            double urgent = s.Contracts.Count(c => IsUrgent(sim, c));
            double unassigned = s.Contracts.Count(c => c.Status == "accepted" && c.Internal != true && c.VehicleId == null);
            double idle = s.Vehicles.Count(v => v.State == "idle");
            var contracts = urgent > 0 ? new DockAlert { Level = "danger", Reason = "deadline", Count = urgent }
                : unassigned > 0 ? new DockAlert { Level = "warn", Reason = "unassigned", Count = unassigned } : None();
            var fleet = idle > 0 && unassigned > 0 ? new DockAlert { Level = "warn", Reason = "idleWithWork", Count = idle } : None();
            return new DockAlerts { Contracts = contracts, Fleet = fleet };
        }
    }

    public class NewsItem { public string Id, Text, Action; }
    /// <summary>3.31 anlatıcı haberleri. Görüldü bilgisi chapter.flags içinde "news:&lt;id&gt;" (şema değişmez).</summary>
    public static class NarratorNews
    {
        static bool Coastal(Sim s) => s.State.Chapter.Flags.Contains("coast324");
        static List<Building> Depots(Sim s) => s.State.Buildings.Where(b => b.Kind == "depot" && b.Owned).ToList();
        static readonly (string id, string action, Func<Sim, bool> when)[] NEWS =
        {
            ("fields", "farm", s => s.State.Chapter.Flags.Contains("fields333")),
            ("port", "port", s => Coastal(s) && s.Level >= 2 && s.State.Port == null && Depots(s).Count > 0),
            ("air", "air", s => s.Level >= 2 && Depots(s).Count > 0 && !Depots(s).Any(b => b.AirLink == true)),
            ("portFirst", "port", s => (s.State.Port?.Voyages ?? 0) >= 1),
            ("airFirst", "air", s => (s.State.Logistics?.Completed ?? 0) >= 1),
        };
        public static bool Seen(Sim sim, string id) => sim.State.Chapter.Flags.Contains("news:" + id);
        public static NewsItem Pending(Sim sim)
        {
            var s = sim.State;
            if (Founding.Phase(sim) != null || (s.Tutorial.Active && !s.Tutorial.Completed)) return null;
            foreach (var n in NEWS) if (!Seen(sim, n.id) && n.when(sim)) return new NewsItem { Id = n.id, Text = "news." + n.id, Action = n.action };
            return null;
        }
        public static void MarkSeen(Sim sim, string id) { if (!Seen(sim, id)) sim.State.Chapter.Flags.Add("news:" + id); }
    }

    public class Journey { public string Stage; public Vehicle Vehicle; public double Delivered, Quantity, Remaining, Onboard; }
    public class TraceStepState { public string Step, State; }
    public class Trace : Journey
    {
        public string Id; public double Cap, Trips, Trip, ThisTrip, SrcStock; public bool StockShort, CargoMoving; public List<TraceStepState> Steps;
    }

    /// <summary>3.25 tek sevkiyat kimliğinin izi. Okuma amaçlı.</summary>
    public static class JourneyOps
    {
        public static readonly string[] TRACE_STEPS = { "stock", "reserve", "vehicle", "load", "travel", "unload" };

        public static Journey Of(Contract c, Vehicle vehicle)
        {
            var active = c.Status == "accepted" || c.Status == "in_transit";
            var v = active && vehicle?.ContractId == c.Id ? vehicle : null;
            var stage = c.Status == "completed" ? "complete"
                : c.Status == "failed" || c.Status == "expired" ? "closed"
                : v?.State == "no_route" ? "blocked"
                : v?.WaitingForDock == true ? "queue"
                : v?.State == "loading" ? "loading"
                : v?.State == "unloading" ? "unloading"
                : v?.State == "to_delivery" ? "travel"
                : v?.State == "to_pickup" || v?.State == "returning" ? "pickup"
                : "assign";
            return new Journey { Stage = stage, Vehicle = v, Delivered = Js.Max(0, c.Delivered), Quantity = c.Quantity, Remaining = Js.Max(0, c.Quantity - c.Delivered),
                Onboard = v != null && v.CargoProduct == c.Product ? v.Cargo : 0 };
        }

        public static Trace TraceOf(Sim sim, Contract c)
        {
            var j = Of(c, !string.IsNullOrEmpty(c.VehicleId) ? sim.Vehicle(c.VehicleId) : null);
            var v = j.Vehicle;
            var type = v?.Type ?? c.Estimate?.VehicleType ?? "van";
            var cap = VEHICLE_TYPES[type].Capacity;
            var trips = Js.Max(1, Math.Ceiling(c.Quantity / cap));
            var trip = j.Stage == "complete" ? trips : Js.Min(trips, Math.Floor(j.Delivered / cap) + 1);
            var thisTrip = j.Onboard > 0 ? j.Onboard : Js.Min(cap, c.ReservedRemaining != 0 && !double.IsNaN(c.ReservedRemaining) ? c.ReservedRemaining : j.Remaining);
            var src = sim.Building(c.SourceId);
            var srcStock = Math.Floor((src?.Stock.Get(c.Product, 0) ?? 0) + 1e-9);
            var needNow = Js.Min(cap, c.ReservedRemaining);
            var stockShort = needNow > 0 && srcStock < needNow && (j.Stage == "assign" || j.Stage == "pickup" || j.Stage == "queue");
            var at = new Dictionary<string, int> { ["assign"] = c.Status == "open" ? 1 : 2, ["pickup"] = 2, ["queue"] = 3, ["blocked"] = 2, ["loading"] = 3, ["travel"] = 4, ["unloading"] = 5, ["complete"] = 6, ["closed"] = 6 };
            var cur = at.TryGetValue(j.Stage, out var a) ? a : 0;
            var steps = TRACE_STEPS.Select((step, i) => new TraceStepState
            {
                Step = step,
                State = step == "stock" && stockShort ? "blocked" : j.Stage == "blocked" && i == 2 ? "blocked" : i < cur ? "done" : i == cur ? "active" : "todo",
            }).ToList();
            return new Trace
            {
                Stage = j.Stage, Vehicle = v, Delivered = j.Delivered, Quantity = j.Quantity, Remaining = j.Remaining, Onboard = j.Onboard,
                Id = c.Id, Cap = cap, Trips = trips, Trip = trip, ThisTrip = thisTrip, SrcStock = srcStock, StockShort = stockShort, Steps = steps,
                CargoMoving = j.Onboard > 0 && j.Stage == "travel",
            };
        }
    }
}
