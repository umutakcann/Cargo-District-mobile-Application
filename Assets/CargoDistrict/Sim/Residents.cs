using System;
using System.Collections.Generic;
using System.Linq;
using static CargoDistrict.Sim.Balance;

namespace CargoDistrict.Sim
{
    public class ResidentLook { public string Skin, Hair, Shirt, Accessory; }
    public class ResidentDef { public string Id; public string HomeKind; public int HomeIndex; public ResidentLook Look; public string WantsProduct; public double WantsQty; }
    public class ResidentsState
    {
        public string Welcome = "idle"; public List<string> Met = new List<string>();
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Include)] public double? NextVisitAt;
        public bool Rewarded; public JsMap<double> Friendship = new JsMap<double>();
    }
    public class WelcomeStep { public string Kind, Resident, ContractId; public double Reward; }

    /// <summary>
    /// src/sim/residents.ts — 3.10 isimli sakinler ve "Mahalleye hoş geldin". Simülasyon adımına GİRMEZ; oyun katmanı çağırır.
    /// </summary>
    public static class Residents
    {
        public static readonly ResidentDef[] RESIDENTS =
        {
            new ResidentDef { Id = "ayse", HomeKind = "market", HomeIndex = 0, Look = new ResidentLook { Skin = "#e8bf98", Hair = "#8a8a8a", Shirt = "#b0614f", Accessory = "bun" }, WantsProduct = "processed_food", WantsQty = 10 },
            new ResidentDef { Id = "kemal", HomeKind = "processor", HomeIndex = 0, Look = new ResidentLook { Skin = "#c99670", Hair = "#3b2a20", Shirt = "#5e8c80", Accessory = "cap" }, WantsProduct = "raw_food", WantsQty = 15 },
            new ResidentDef { Id = "zeynep", HomeKind = "mall", HomeIndex = 0, Look = new ResidentLook { Skin = "#f0cfae", Hair = "#2f2620", Shirt = "#4f8fd6", Accessory = "glasses" }, WantsProduct = "goods", WantsQty = 10 },
        };
        public static class RULES { public const double firstVisitAfterHours = 0.5, visitGapHours = 1, payMul = 1.25, extraHours = 4, openHours = 24, welcomeReward = 400; }

        public static ResidentsState Empty() => new ResidentsState();
        public static ResidentsState Of(Sim sim) => sim.State.Residents ??= Empty();

        public static ResidentsState Sanitize(ResidentsState r)
        {
            if (r == null) return null;
            var ids = new HashSet<string>(RESIDENTS.Select(d => d.Id));
            var output = Empty();
            if (r.Welcome == "running" || r.Welcome == "done") output.Welcome = r.Welcome;
            output.Met = (r.Met ?? new List<string>()).Where(m => m != null && ids.Contains(m)).Distinct().ToList();
            output.NextVisitAt = r.NextVisitAt != null && !double.IsNaN(r.NextVisitAt.Value) && !double.IsInfinity(r.NextVisitAt.Value) ? r.NextVisitAt : null;
            output.Rewarded = r.Rewarded;
            foreach (var d in RESIDENTS) { if (r.Friendship != null && r.Friendship.TryGetValue(d.Id, out var f) && f >= 0 && f < 1000) output.Friendship[d.Id] = Math.Floor(f); }
            return output;
        }

        public static ResidentDef Def(string id) => RESIDENTS.FirstOrDefault(d => d.Id == id);

        public static Building HomeOf(Sim sim, ResidentDef def)
        {
            var list = sim.State.Buildings.Where(b => b.Kind == def.HomeKind && string.IsNullOrEmpty(b.BuiltBy)).ToList();
            Js.StableSort(list, (a, b) => string.CompareOrdinal(a.Id, b.Id) < 0 ? -1 : 1);
            return def.HomeIndex < list.Count ? list[def.HomeIndex] : null;
        }

        static Building SupplierFor(Sim sim, string product, Building dst)
        {
            var producers = sim.State.Buildings.Where(b => sim.IsUnlocked(b) && BUSINESS_DEFS[b.Kind].Produces == product && b.Id != dst.Id).ToList();
            var cands = producers.Count > 0 ? producers : sim.OwnedDepots();
            Building best = null; var bestT = double.PositiveInfinity;
            foreach (var b in cands)
            {
                var t = sim.RouteTiles(b.Access, dst.Access);
                if (!double.IsInfinity(t) && !double.IsNaN(t) && t < bestT) { bestT = t; best = b; }
            }
            return best;
        }

        public static Contract MakeRequest(Sim sim, ResidentDef def)
        {
            var s = sim.State;
            var dst = HomeOf(sim, def);
            if (dst == null || !sim.IsUnlocked(dst)) return null;
            var src = SupplierFor(sim, def.WantsProduct, dst);
            if (src == null) return null;
            var tiles = sim.RouteTiles(src.Access, dst.Access);
            if (double.IsInfinity(tiles) || double.IsNaN(tiles)) return null;
            var qty = def.WantsQty;
            var payment = Js.Round(Contracts.PriceFor(tiles, qty) * RULES.payMul);
            var c = Sim.BlankContract(sim.NewId("c"), src.Id, dst.Id, def.WantsProduct, qty, payment, Js.Round(payment * CONTRACTS.penaltyRatio), CONTRACTS.minHours + RULES.extraHours, s.Time,
                s.Time + RULES.openHours * SIM_SECONDS_PER_GAME_HOUR, tiles);
            c.ResidentId = def.Id;
            s.Contracts.Add(c);
            return c;
        }

        public static WelcomeStep TickWelcome(Sim sim)
        {
            var r = Of(sim); var s = sim.State; var H = SIM_SECONDS_PER_GAME_HOUR;
            if (r.Welcome == "done") return null;
            if (r.Welcome == "idle")
            {
                if (s.Progress.FirstDeliveryAt == null) return null;
                r.Welcome = "running";
                r.NextVisitAt = s.Time + RULES.firstVisitAfterHours * H;
                return null;
            }
            if (r.NextVisitAt != null && s.Time < r.NextVisitAt) return null;
            var next = RESIDENTS.FirstOrDefault(d => !r.Met.Contains(d.Id) && HomeOf(sim, d) != null);
            if (next != null)
            {
                r.Met.Add(next.Id);
                r.Friendship[next.Id] = Js.Max(1, r.Friendship.Get(next.Id, 0));
                r.NextVisitAt = s.Time + RULES.visitGapHours * H;
                var c = MakeRequest(sim, next);
                return new WelcomeStep { Kind = "visit", Resident = next.Id, ContractId = c?.Id };
            }
            r.Welcome = "done";
            r.NextVisitAt = null;
            if (!r.Rewarded)
            {
                r.Rewarded = true;
                sim.Income(RULES.welcomeReward, "goal");
                return new WelcomeStep { Kind = "done", Reward = RULES.welcomeReward };
            }
            return null;
        }

        public static void OnDelivered(Sim sim, Contract c)
        {
            var def = !string.IsNullOrEmpty(c.ResidentId) ? Def(c.ResidentId) : null;
            if (def == null) return;
            var r = Of(sim);
            r.Friendship[def.Id] = r.Friendship.Get(def.Id, 0) + 1;
            sim.Emit(new GameEvent("resident_thanks", ("resident", def.Id), ("contractId", c.Id)));
        }
    }
}
