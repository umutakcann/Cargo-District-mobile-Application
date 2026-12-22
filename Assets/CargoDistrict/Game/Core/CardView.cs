using System;
using System.Collections.Generic;
using System.Linq;
using CargoDistrict.Sim;
using SimCore = CargoDistrict.Sim.Sim;

namespace CargoDistrict.Game
{
    /// <summary>
    /// Web 3.38.0 UI-3 (src/game/cardView.ts): sözleşme/filo kartlarının tek kâr satırı, süzgeç çipleri, toplu atama planı.
    /// Saf işlevler: simülasyonu değiştirmez (atama GameController.Assign ile yapılır).
    /// </summary>
    public static class CardView
    {
        /// <summary>Kısa/uzun iş sınırı (oyun saati)</summary>
        public const double SHORT_JOB_HOURS = 4;
        /// <summary>Yakın iş sınırı (hücre)</summary>
        public const double NEAR_TILES = 24;

        public enum Dist { All, Near, Far }
        public sealed class Filter
        {
            public string Product = "all"; public Dist Dist = Dist.All; public bool GainOnly;
            public bool Any => Product != "all" || Dist != Dist.All || GainOnly;
        }
        public enum FleetFilter { All, Idle, Busy, Line }

        public static bool IsShort(Contract c) => c.DurationHours <= SHORT_JOB_HOURS;

        /// <summary>Net kâr: biten işte gerçekleşen; atanmışta tahmin; açıkta önerilen araçla tahmin; iç sevkiyatta null.</summary>
        public static double? Net(SimCore sim, Contract c)
        {
            if (c.Internal == true) return null;
            if (c.Status == "completed" || c.Status == "failed") return c.ActualRevenue - c.ActualCost - (c.Status == "failed" ? c.Penalty : 0);
            if (c.Estimate != null) return c.Estimate.Profit;
            var rec = Contracts.RecommendVehicleType(sim, c);
            return rec != null ? Contracts.EstimateFor(sim, c, rec).Profit : (double?)null;
        }

        public static List<Contract> FilterContracts(SimCore sim, IEnumerable<Contract> list, Filter f) => list.Where(c =>
        {
            if (f.Product != "all" && c.Product != f.Product) return false;
            if (f.Dist == Dist.Near && c.RouteTiles > NEAR_TILES) return false;
            if (f.Dist == Dist.Far && c.RouteTiles <= NEAR_TILES) return false;
            if (f.GainOnly) { var n = Net(sim, c); if (n == null || n <= 0) return false; }
            return true;
        }).ToList();

        static readonly string[] ProductOrder = { "raw_food", "processed_food", "goods", "materials" };
        /// <summary>Listede geçen ürünler, sabit sırada (çip yalnız varsa gösterilir).</summary>
        public static List<string> ProductsIn(IEnumerable<Contract> list)
        {
            var have = new HashSet<string>(list.Select(c => c.Product));
            return ProductOrder.Where(have.Contains).ToList();
        }

        public static FleetFilter Group(Vehicle v) => !string.IsNullOrEmpty(v.LineId) ? FleetFilter.Line : !string.IsNullOrEmpty(v.ContractId) ? FleetFilter.Busy : FleetFilter.Idle;
        public static List<Vehicle> FilterVehicles(IEnumerable<Vehicle> vs, FleetFilter f) => f == FleetFilter.All ? vs.ToList() : vs.Where(v => Group(v) == f).ToList();
        /// <summary>Toplu atamaya seçilebilir: hatta değil, işi yok.</summary>
        public static bool Selectable(Vehicle v) => string.IsNullOrEmpty(v.LineId) && string.IsNullOrEmpty(v.ContractId);

        /// <summary>
        /// Toplu atama planı: kabul edilmiş araçsız işler en acil önce; her işe seçili araçlardan atanabilen ve
        /// tahmini kârı en yüksek olan verilir. Bir araç tek işe gider. Simülasyonu değiştirmez.
        /// </summary>
        public static List<(string contractId, string vehicleId)> PlanBatchAssign(SimCore sim, IEnumerable<string> vehicleIds)
        {
            var free = new List<string>(vehicleIds.Distinct());
            var jobs = sim.State.Contracts.Where(c => c.Status == "accepted" && string.IsNullOrEmpty(c.VehicleId) && c.Internal != true).ToList();
            Js.StableSort(jobs, (a, b) =>
            {
                var da = a.Deadline ?? double.PositiveInfinity; var db = b.Deadline ?? double.PositiveInfinity;
                if (da < db) return -1; if (da > db) return 1;
                return string.CompareOrdinal(a.Id, b.Id);
            });
            var plan = new List<(string, string)>();
            foreach (var c in jobs)
            {
                string bestId = null; var bestProfit = 0.0;
                foreach (var id in free)
                {
                    var v = sim.Vehicle(id);
                    if (v == null || !Contracts.CanAssign(sim, c, v).Ok) continue;
                    var p = Contracts.EstimateFor(sim, c, v.Type, v).Profit;
                    if (bestId == null || p > bestProfit || (p == bestProfit && string.CompareOrdinal(id, bestId) < 0)) { bestId = id; bestProfit = p; }
                }
                if (bestId != null) { plan.Add((c.Id, bestId)); free.Remove(bestId); }
            }
            return plan;
        }
    }
}
