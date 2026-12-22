using System;
using System.Collections.Generic;
using System.Linq;
using static CargoDistrict.Sim.CityConfig;

namespace CargoDistrict.Sim
{
    public class UpgradeStatus
    {
        public bool Ok; public Msg Reason; public double? To; public double Cost, Materials, WorkSec, CapFrom, CapTo; public List<string> Missing = new List<string>(); public double WaitSec;
    }

    /// <summary>src/sim/upgrade.ts — v2.0 oyuncunun başlattığı konut yükseltmesi.</summary>
    public static class Upgrade
    {
        static bool ActiveC(Contract c) => c.Status == "accepted" || c.Status == "in_transit";

        public static UpgradeStatus Status(Sim sim, Building h)
        {
            var lvl = Services.HouseLevel(h);
            double? to = lvl < 3 ? lvl + 1 : (double?)null;
            var spec = to != null ? HOUSING.upgrade[(int)to.Value] : null;
            UpgradeStatus Base() => new UpgradeStatus
            {
                To = to, Cost = spec?.Cost ?? 0, Materials = spec?.Materials ?? 0, WorkSec = spec?.WorkSec ?? 0,
                CapFrom = HOUSING.capacity[(int)lvl], CapTo = to != null ? HOUSING.capacity[(int)to.Value] : HOUSING.capacity[(int)lvl],
            };
            UpgradeStatus No(Msg m) { var b = Base(); b.Reason = m; return b; }
            if (h.Kind != "house") return No(Msg.Of("r.upgradeNotHouse"));
            if (h.BuiltBy != "player") return No(Msg.Of("r.upgradeNotOwned"));
            if (to == null) return No(Msg.Of("r.upgradeMax"));
            if (h.Upgrade != null) return No(Msg.Of("r.upgradeRunning"));
            if (h.Fire != null) return No(Msg.Of("r.upgradeFire"));
            var missing = Services.MissingFor(h, (int)to.Value);
            if (missing.Count > 0)
            {
                var r = No(Msg.Of(missing.Count == 1 ? "r.upgradeMissing1" : "r.upgradeMissingN", ("svc", Msg.Of($"svc.{missing[0]}")), ("n", (double)(missing.Count - 1))));
                r.Missing = missing; return r;
            }
            var up = h.Dev?.Up ?? 0;
            if (up < HOUSING.upgradeSec)
            {
                var r = No(Msg.Of("r.upgradeWait", ("s", Math.Ceiling(HOUSING.upgradeSec - up))));
                r.WaitSec = Math.Ceiling(HOUSING.upgradeSec - up); return r;
            }
            if (!sim.Connected(h.Access)) return No(Msg.Of("r.disconnected"));
            var bse = Base();
            if (!sim.CanAfford(bse.Cost)) return No(Msg.Of("r.noMoney", ("amount", bse.Cost)));
            bse.Ok = true;
            return bse;
        }

        public static bool Ready(Building h) => h.Kind == "house" && h.BuiltBy == "player" && h.Upgrade == null && h.Fire == null && Services.HouseLevel(h) < 3 && h.Dev?.Ready == true;

        public static Check Start(Sim sim, string id)
        {
            var h = sim.Building(id);
            if (h == null) return Check.No("r.notFound");
            var st = Status(sim, h);
            if (!st.Ok || st.To == null) return Check.No(st.Reason ?? Msg.Of("r.upgradeMax"));
            sim.Expense(st.Cost, "construction");
            h.Upgrade = new HouseUpgrade { To = st.To.Value, Required = st.Materials, Delivered = 0, Phase = "materials", PhaseTime = 0, Paid = st.Cost, StartedAt = sim.State.Time };
            h.Dev = new HouseDev { Up = 0, Down = 0, Ready = false };
            PlanSupply(sim, h);
            sim.Undo = null;
            sim.Emit(new GameEvent("upgrade_started", ("id", h.Id), ("to", st.To.Value)));
            sim.Notify("info", Msg.Of("n.upgradeStarted", ("name", h.Name), ("level", Msg.Of($"house.level{st.To}")), ("n", st.Materials)), $"up-{h.Id}", 0);
            return Check.Yes();
        }

        public static (List<Contract> contracts, double inbound, double need) Supply(Sim sim, Building h)
        {
            var cs = sim.State.Contracts.Where(c => c.Internal == true && c.DestId == h.Id && ActiveC(c)).ToList();
            var inbound = cs.Aggregate(0.0, (a, c) => a + (c.Quantity - c.Delivered));
            var u = h.Upgrade;
            return (cs, inbound, u != null ? Js.Max(0, u.Required - u.Delivered - inbound) : 0);
        }

        public static void PlanSupply(Sim sim, Building h)
        {
            if (h.Upgrade == null || h.Upgrade.Phase != "materials") return;
            var (contracts, _, need) = Supply(sim, h);
            if (need <= 0 || contracts.Count >= 3) return;
            foreach (var src in City.MaterialSources(sim, h))
            {
                if (need <= 0) break;
                var qty = Js.Min(need, src.Avail);
                if (qty < Js.Min(need, 4)) continue;
                var c = Sim.BlankContract(sim.NewId("c"), src.B.Id, h.Id, "materials", qty, 0, 0, 0, sim.State.Time, double.PositiveInfinity, src.Tiles);
                c.Internal = true; c.Status = "accepted"; c.AcceptedAt = sim.State.Time; c.Deadline = null; c.ReservedRemaining = qty;
                src.B.Reserved["materials"] = src.B.Reserved.Get("materials", 0) + qty;
                sim.State.Contracts.Add(c);
                need -= qty;
            }
        }

        public static void OnUnload(Sim sim, Building h, double amount)
        {
            var u = h.Upgrade;
            if (u == null) return;
            h.Stock["materials"] = Js.Max(0, h.Stock.Get("materials", 0) - amount);
            if (h.Stock.Get("materials", 0) == 0) h.Stock.Delete("materials");
            u.Delivered = Js.Min(u.Required, u.Delivered + amount);
            if (u.Delivered >= u.Required && u.Phase == "materials")
            {
                u.Phase = "work";
                u.PhaseTime = 0;
                sim.Emit(new GameEvent("upgrade_materials_done", ("id", h.Id)));
                sim.Notify("info", Msg.Of("n.upgradeMaterialsDone", ("name", h.Name)), $"up-mat-{h.Id}", 0);
            }
        }

        public static (int stage, double frac) Stage(Building h)
        {
            var u = h.Upgrade;
            if (u == null) return (5, 1);
            if (u.Phase == "work") return (5, Js.Min(1, u.PhaseTime / HOUSING.upgrade[(int)u.To].WorkSec));
            var f = u.Delivered / u.Required;
            if (f <= 0) return (1, 0);
            if (f < 0.34) return (2, f / 0.34);
            if (f < 0.67) return (3, (f - 0.34) / 0.33);
            return (4, (f - 0.67) / 0.33);
        }

        public static void Tick(Sim sim, double dt)
        {
            foreach (var h in sim.State.Buildings)
            {
                var u = h.Upgrade;
                if (u == null || u.Phase != "work") continue;
                u.PhaseTime += dt;
                if (u.PhaseTime >= HOUSING.upgrade[(int)u.To].WorkSec) Complete(sim, h);
            }
        }

        static void Complete(Sim sim, Building h)
        {
            var u = h.Upgrade;
            ReleaseSupply(sim, h);
            h.Level = u.To;
            h.Upgrade = null;
            h.Dev = new HouseDev { Up = 0, Down = 0, Ready = false };
            sim.Emit(new GameEvent("house_level", ("id", h.Id), ("level", u.To), ("up", true)));
            sim.Notify("success", Msg.Of("n.houseUp", ("name", h.Name), ("level", Msg.Of($"house.level{u.To}"))), $"hl-{h.Id}-{u.To}", 0);
        }

        static void ReleaseSupply(Sim sim, Building h)
        {
            foreach (var c in sim.State.Contracts)
            {
                if (c.Internal != true || c.DestId != h.Id || c.Status != "accepted" || !string.IsNullOrEmpty(c.VehicleId)) continue;
                var src = sim.Building(c.SourceId);
                if (src != null) src.Reserved[c.Product] = Js.Max(0, src.Reserved.Get(c.Product, 0) - c.ReservedRemaining);
                c.ReservedRemaining = 0; c.Status = "expired"; c.FinishedAt = sim.State.Time;
            }
        }

        public static CancelInfo CancelInfoOf(Sim sim, Building h)
        {
            var u = h.Upgrade;
            if (u == null) return new CancelInfo { Reason = Msg.Of("r.notFound") };
            if (u.Phase == "work") return new CancelInfo { Reason = Msg.Of("r.upgradeWorking") };
            var moving = sim.State.Contracts.Any(c => c.Internal == true && c.DestId == h.Id && !string.IsNullOrEmpty(c.VehicleId) && ActiveC(c));
            var refund = Js.Round(u.Paid * HOUSING.upgradeRefund);
            if (moving) return new CancelInfo { Reason = Msg.Of("r.siteVehicleEnRoute"), Refund = refund, Returned = u.Delivered };
            return new CancelInfo { Ok = true, Refund = refund, Returned = u.Delivered };
        }

        public static Check Cancel(Sim sim, string id)
        {
            var h = sim.Building(id);
            if (h?.Upgrade == null) return Check.No("r.notFound");
            var info = CancelInfoOf(sim, h);
            if (!info.Ok) return Check.No(info.Reason);
            foreach (var c in sim.State.Contracts)
            {
                if (c.Internal != true || c.DestId != h.Id || !ActiveC(c)) continue;
                var src = sim.Building(c.SourceId);
                if (src != null) src.Reserved["materials"] = Js.Max(0, src.Reserved.Get("materials", 0) - c.ReservedRemaining);
                c.ReservedRemaining = 0; c.Status = "expired"; c.FinishedAt = sim.State.Time;
            }
            var back = h.Upgrade.Delivered;
            var main = sim.OwnedDepots().FirstOrDefault();
            var left = back;
            if (main != null && left > 0)
            {
                var room = Js.Max(0, Math.Floor(sim.DepotStorage(main) - sim.DepotUsed(main)));
                var put = Js.Min(room, left);
                main.Stock["materials"] = main.Stock.Get("materials", 0) + put;
                left -= put;
            }
            if (left > 0) sim.Income(left * Balance.PRODUCTS["materials"].UnitValue, "refund");
            sim.Income(info.Refund, "refund");
            h.Upgrade = null;
            h.Dev = new HouseDev { Up = 0, Down = 0, Ready = false };
            sim.Notify("info", Msg.Of("n.upgradeCancelled", ("name", h.Name), ("amount", info.Refund), ("n", back)), $"up-cancel-{h.Id}", 0);
            return Check.Yes();
        }

        public static (double capFrom, double capTo) Gain(Building h, int to) => (Services.HouseCap(h), HOUSING.capacity[to]);
    }
}
