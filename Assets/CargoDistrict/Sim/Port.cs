using System;
using System.Collections.Generic;
using System.Linq;
using static CargoDistrict.Sim.Balance;

namespace CargoDistrict.Sim
{
    public class QuayTransfer { public string Id, Product; public double Amount, StartedAt, Duration; }
    public class ShipVoyage { public string Id, Product; public double Amount, DepartAt; public bool Paid; }
    public class PortState
    {
        public string DepotId; public JsMap<double> Quay = new JsMap<double>(); public List<QuayTransfer> Transfers = new List<QuayTransfer>();
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Include)] public ShipVoyage Voyage;
        public bool AutoSail = true; public double Voyages, Revenue;
    }

    /// <summary>src/sim/port.ts — 3.30 liman zinciri (kamyon → rıhtım → gemi → teslim).</summary>
    public static class Port
    {
        public const double PORT_OPEN_COST = 2400, PORT_LEVEL = 2, SHIP_CAP = 60, SHIP_MIN = 20, SHIP_FEE = 90, SHIP_DURATION = 300, SHIP_PRICE_MUL = 1.6, STAGE_QTY = 10, STAGE_BASE = 18, QUAY_CAP = 120;

        public static Building PortDepot(Sim sim) { var id = sim.State.Port?.DepotId; return id != null ? sim.Building(id) : null; }
        public static double QuayTotal(PortState p) => p.Quay.Values.Aggregate(0.0, (a, b) => a + b);
        public static double InTransfer(PortState p) => p.Transfers.Aggregate(0.0, (a, t) => a + t.Amount);
        public static double TransferDuration(Building b) => Js.Round(STAGE_BASE + Js.Max(0, b.Access.X) * 0.8);

        public static string OpenReason(Sim sim, Building b)
        {
            if (!sim.State.Chapter.Flags.Contains("coast324")) return "port.noCoast";
            if (sim.State.Port != null) return "ops.already";
            if (b == null || !b.Owned || b.Kind != "depot") return "ops.notDepot";
            if (sim.Level < PORT_LEVEL) return "ops.needLevel";
            if (!sim.Connected(b.Access)) return "ops.noRoad";
            if (!sim.CanAfford(PORT_OPEN_COST)) return "ops.noCash";
            return null;
        }
        public static bool Open(Sim sim, string depotId)
        {
            var b = sim.Building(depotId); if (OpenReason(sim, b) != null) return false;
            sim.Expense(PORT_OPEN_COST, "depot_upgrade");
            sim.State.Port = new PortState { DepotId = depotId };
            return true;
        }

        public static string StageReason(Sim sim, string p)
        {
            var port = sim.State.Port; var b = PortDepot(sim);
            if (port == null || b == null) return "port.closed";
            if (!sim.Connected(b.Access)) return "ops.noRoad";
            if (port.Transfers.Count >= 2) return "port.busy";
            if (QuayTotal(port) + InTransfer(port) + STAGE_QTY > QUAY_CAP) return "port.quayFull";
            if (sim.Available(b, p) < STAGE_QTY) return "ops.noStock";
            return null;
        }
        public static bool StageToQuay(Sim sim, string p)
        {
            if (p == null || !PRODUCTS.ContainsKey(p) || StageReason(sim, p) != null) return false;
            var port = sim.State.Port; var b = PortDepot(sim);
            b.Stock[p] = b.Stock.Get(p, 0) - STAGE_QTY;
            port.Transfers.Add(new QuayTransfer { Id = sim.NewId("qt"), Product = p, Amount = STAGE_QTY, StartedAt = sim.State.Time, Duration = TransferDuration(b) });
            return true;
        }

        public static (string product, double amount)? BestCargo(PortState port)
        {
            string bp = null; double ba = 0;
            foreach (var kv in port.Quay) if (kv.Value > 0 && (bp == null || kv.Value > ba)) { bp = kv.Key; ba = kv.Value; }
            return bp == null ? ((string, double)?)null : (bp, Js.Min(SHIP_CAP, ba));
        }
        public static string SailReason(Sim sim)
        {
            var port = sim.State.Port; if (port == null) return "port.closed";
            if (port.Voyage != null) return "port.atSea";
            var c = BestCargo(port);
            if (c == null || c.Value.amount < SHIP_MIN) return "port.lowCargo";
            if (!sim.CanAfford(SHIP_FEE)) return "ops.noCash";
            return null;
        }
        public static bool Sail(Sim sim)
        {
            if (SailReason(sim) != null) return false;
            var port = sim.State.Port; var c = BestCargo(port).Value;
            sim.Expense(SHIP_FEE, "distance");
            port.Quay[c.product] = port.Quay.Get(c.product, 0) - c.amount;
            if (port.Quay.Get(c.product, 0) == 0) port.Quay.Delete(c.product);
            port.Voyage = new ShipVoyage { Id = sim.NewId("sv"), Product = c.product, Amount = c.amount, DepartAt = sim.State.Time, Paid = false };
            return true;
        }
        public static double ShipRevenue(string p, double amount) => Js.Round(PRODUCTS[p].UnitValue * amount * SHIP_PRICE_MUL);
        public static (string phase, double t) ShipPhase(Sim sim)
        {
            var v = sim.State.Port?.Voyage; if (v == null) return ("docked", 0);
            var t = Js.Max(0, sim.State.Time - v.DepartAt) / SHIP_DURATION;
            return (t < 0.08 ? "casting" : t < 0.5 ? "sailing" : t < 0.92 ? "returning" : "mooring", Js.Min(1, t));
        }

        public static void Tick(Sim sim)
        {
            var port = sim.State.Port; if (port == null) return;
            var now = sim.State.Time;
            foreach (var t in port.Transfers) if (now - t.StartedAt >= t.Duration) port.Quay[t.Product] = port.Quay.Get(t.Product, 0) + t.Amount;
            port.Transfers = port.Transfers.Where(t => now - t.StartedAt < t.Duration).ToList();
            var v = port.Voyage;
            if (v != null && !v.Paid && now - v.DepartAt >= SHIP_DURATION)
            {
                v.Paid = true;
                var rev = ShipRevenue(v.Product, v.Amount);
                sim.Income(rev, "contract"); sim.AddXp(25); port.Voyages++; port.Revenue += rev;
                sim.Notify("success", Msg.Of("port.voyageDone", ("amount", rev), ("units", v.Amount)), v.Id, 0);
                port.Voyage = null;
            }
            if (port.AutoSail && port.Voyage == null && (BestCargo(port)?.amount ?? 0) >= SHIP_CAP) Sail(sim);
        }

        static bool Fin(double x) => !double.IsNaN(x) && !double.IsInfinity(x);
        public static void Sanitize(GameState s)
        {
            var p = s.Port;
            if (p == null) return;
            var dep = s.Buildings.FirstOrDefault(b => b.Id == p.DepotId && b.Kind == "depot" && b.Owned);
            if (dep == null) { s.Port = null; return; }
            double N(double x) => Fin(x) ? Js.Max(0, Math.Floor(x)) : 0;
            var quay = new JsMap<double>();
            foreach (var kv in p.Quay ?? new JsMap<double>()) if (PRODUCTS.ContainsKey(kv.Key) && N(kv.Value) > 0) quay[kv.Key] = Js.Min(QUAY_CAP, N(kv.Value));
            p.Quay = quay;
            var seen = new HashSet<string>();
            p.Transfers = (p.Transfers ?? new List<QuayTransfer>()).Where(t => t != null && t.Id != null && seen.Add(t.Id) && t.Product != null && PRODUCTS.ContainsKey(t.Product) && t.Amount == STAGE_QTY
                && Fin(t.StartedAt) && t.StartedAt >= 0 && t.StartedAt <= s.Time && Fin(t.Duration) && t.Duration > 0 && t.Duration < 600).Take(2).ToList();
            var v = p.Voyage;
            p.Voyage = v != null && v.Id != null && v.Product != null && PRODUCTS.ContainsKey(v.Product) && v.Amount == Math.Floor(v.Amount) && v.Amount > 0 && v.Amount <= SHIP_CAP
                && Fin(v.DepartAt) && v.DepartAt >= 0 && v.DepartAt <= s.Time && v.Paid == false ? v : null;
            p.Voyages = N(p.Voyages); p.Revenue = Fin(p.Revenue) ? Js.Max(0, p.Revenue) : 0;
        }
    }
}
