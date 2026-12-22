using System;
using System.Collections.Generic;
using System.Linq;
using static CargoDistrict.Sim.Balance;

namespace CargoDistrict.Sim
{
    /// <summary>Depo yükseltmesi şantiyesi (kind: capacity | dock; phase: materials | work).</summary>
    public class DepotWorks { public string Kind; public double To, Required, Delivered; public string Phase; public double Elapsed, Duration, Paid; }

    /// <summary>src/sim/depotWorks.ts</summary>
    public static class DepotWorksOps
    {
        public static (double materials, double seconds) Spec(string kind, double to) => ((kind == "capacity" ? 16 : 8) * to, (kind == "capacity" ? 35 : 25) * to);

        public static bool IsDepotSupply(Building b, Contract c) => b.DepotWorks != null && c.Internal == true && c.DepotWorkSupply == true && string.IsNullOrEmpty(c.LineId) && c.Product == "materials" && c.DestId == b.Id;

        public static void PlanSupply(Sim sim, Building b)
        {
            var w = b.DepotWorks; if (w == null || w.Phase != "materials") return;
            var active = sim.State.Contracts.Where(c => IsDepotSupply(b, c) && (c.Status == "accepted" || c.Status == "in_transit")).ToList();
            var need = Js.Max(0, w.Required - w.Delivered - active.Aggregate(0.0, (sum, c) => sum + c.Quantity - c.Delivered));
            var local = Js.Min(need, Math.Floor(sim.Available(b, "materials")));
            if (local > 0) { b.Stock["materials"] = b.Stock.Get("materials", 0) - local; w.Delivered += local; need -= local; }
            if (w.Delivered >= w.Required) { w.Phase = "work"; return; }
            if (need <= 0) return;
            var count = active.Count;
            foreach (var src in City.MaterialSources(sim, b))
            {
                if (src.B.Id == b.Id || need <= 0 || count >= 3) continue;
                var qty = Js.Min(need, Math.Floor(src.Avail)); if (qty <= 0) continue;
                var c = Sim.BlankContract(sim.NewId("c"), src.B.Id, b.Id, "materials", qty, 0, 0, 0, sim.State.Time, double.PositiveInfinity, src.Tiles);
                c.Internal = true; c.DepotWorkSupply = true; c.Status = "accepted"; c.AcceptedAt = sim.State.Time; c.Deadline = null; c.ReservedRemaining = qty;
                src.B.Reserved["materials"] = src.B.Reserved.Get("materials", 0) + qty; sim.State.Contracts.Add(c); need -= qty; count++;
            }
        }

        public static void UnloadDepotSupply(Building b, double amount)
        {
            var w = b.DepotWorks; if (w == null) return;
            b.Stock["materials"] = Js.Max(0, b.Stock.Get("materials", 0) - amount);
            w.Delivered = Js.Min(w.Required, w.Delivered + amount);
            if (w.Delivered == w.Required) w.Phase = "work";
        }

        public static void Tick(Sim sim, double dt)
        {
            if (dt <= 0 || double.IsInfinity(dt) || double.IsNaN(dt)) return;
            foreach (var b in sim.State.Buildings)
            {
                var w = b.DepotWorks; if (w == null) continue;
                if (w.Phase == "materials") { PlanSupply(sim, b); continue; }
                w.Elapsed = Js.Min(w.Duration, w.Elapsed + dt);
                if (w.Elapsed < w.Duration) continue;
                if (w.Kind == "capacity") b.CapacityLevel = w.To; else b.DockLevel = w.To;
                b.DepotWorks = null; b.RenovationAt = null;
                sim.Emit(new GameEvent("depot_upgraded", ("kind", w.Kind)));
                sim.Notify("success", Msg.Of("n.upgraded", ("depot", b.Name)), $"up-{b.Id}-{w.Kind}", 0);
            }
        }

        public static double Progress(Building b) { var w = b.DepotWorks; return w == null ? 1 : w.Phase == "materials" ? .55 * w.Delivered / w.Required : .55 + .45 * w.Elapsed / w.Duration; }

        static bool Fin(double x) => !double.IsNaN(x) && !double.IsInfinity(x);
        public static bool Valid(Building b)
        {
            var w = b.DepotWorks; if (w == null) return true;
            if (b.Kind != "depot" || !b.Owned || (w.Kind != "capacity" && w.Kind != "dock")) return false;
            var len = w.Kind == "capacity" ? DEPOT.capacityLevels.Length : DEPOT.dockLevels.Length;
            var current = w.Kind == "capacity" ? b.CapacityLevel : b.DockLevel;
            if (w.To != Math.Floor(w.To) || w.To != current + 1 || w.To >= len) return false;
            var spec = Spec(w.Kind, w.To);
            return w.Required == spec.materials && w.Duration == spec.seconds && Fin(w.Paid) && w.Paid >= 0 && Fin(w.Delivered) && w.Delivered >= 0 && w.Delivered <= w.Required
                && Fin(w.Elapsed) && w.Elapsed >= 0 && w.Elapsed <= w.Duration && (w.Phase == "materials" || w.Phase == "work") && (w.Phase != "work" || w.Delivered == w.Required);
        }

        public class ManifestRow { public Contract Contract; public Vehicle Vehicle; public double Remaining, Aboard; }
        public static (List<ManifestRow> rows, double missing) Manifest(Sim sim, Building b)
        {
            var w = b.DepotWorks;
            var orders = w?.Phase == "materials" ? sim.State.Contracts.Where(c => IsDepotSupply(b, c) && (c.Status == "accepted" || c.Status == "in_transit")).ToList() : new List<Contract>();
            var rows = orders.Select(c =>
            {
                var v = sim.Vehicle(c.VehicleId);
                var vehicle = v?.ContractId == c.Id ? v : null;
                var remaining = Js.Max(0, c.Quantity - c.Delivered);
                return new ManifestRow { Contract = c, Vehicle = vehicle, Remaining = remaining, Aboard = Js.Min(remaining, Js.Max(0, vehicle?.Cargo ?? 0)) };
            }).ToList();
            var missing = Js.Max(0, (w?.Required ?? 0) - (w?.Delivered ?? 0) - rows.Aggregate(0.0, (n, r) => n + r.Remaining));
            return (rows, missing);
        }
    }
}
