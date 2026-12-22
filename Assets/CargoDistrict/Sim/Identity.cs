using System;
using System.Collections.Generic;
using System.Linq;

namespace CargoDistrict.Sim
{
    public class IdentityMods { public double FoodDemand, FoodPrice, Packaging, Visitors, Ticket, Satisfaction; }
    public class IdentityInputs { public DistrictState St; public double Residents, FreshNeed, FunNeed, Markets, Funs, Parks; }

    /// <summary>src/sim/identity.ts — mahalle kimliği (gastronomi / turizm).</summary>
    public static class Identity
    {
        public static readonly string[] DISTRICTS = { "west", "east" };
        public static DistrictState EmptyDistrict() => new DistrictState();
        public static JsMap<DistrictState> EmptyDistricts() { var m = new JsMap<DistrictState>(); m["west"] = EmptyDistrict(); m["east"] = EmptyDistrict(); return m; }
        public static string DistrictOf(Building b) => b.District ?? "west";

        public static DistrictState State(Sim sim, string id)
        {
            sim.State.Districts ??= EmptyDistricts();
            if (!sim.State.Districts.TryGetValue(id, out var st) || st == null) { st = EmptyDistrict(); sim.State.Districts[id] = st; }
            return st;
        }
        public static List<Building> Houses(Sim sim, string id) => sim.State.Buildings.Where(b => b.Kind == "house" && b.BuiltBy == "player" && DistrictOf(b) == id).ToList();
        public static bool Active(Sim sim, string id) => Houses(sim, id).Count >= CityConfig.IDENTITY.minHouses;
        public static string Of(Sim sim, Building b) { var st = sim.State.Districts?.Get(DistrictOf(b)); return st?.Identity; }

        public static IdentityInputs Inputs(Sim sim, string id)
        {
            var st = State(sim, id);
            var houses = Houses(sim, id);
            var residents = houses.Sum(h => Math.Floor(h.Residents ?? 0));
            var freshNeed = Js.Max(20, residents * CityConfig.IDENTITY.freshPerResidentDay);
            bool inDistrict(Building b) => DistrictOf(b) == id && b.BuiltBy == "player" && b.Construction == null;
            var markets = sim.State.Buildings.Where(b => b.Kind == "market" && inDistrict(b)).ToList();
            var funs = sim.State.Buildings.Where(b => b.Kind == "fun" && inDistrict(b)).ToList();
            var parks = sim.State.Buildings.Count(b => b.Kind == "park" && inDistrict(b));
            double visitorsH = 0; foreach (var f in funs) visitorsH += Js.Min(CityConfig.FUN.visitorsPerHour, f.Demand ?? CityConfig.FUN.baseVisitorsPerHour);
            var funNeed = Js.Max(10, visitorsH * CityConfig.FUN.goodsPerVisitor * 24);
            return new IdentityInputs { St = st, Residents = residents, FreshNeed = freshNeed, FunNeed = funNeed, Markets = markets.Count, Funs = funs.Count, Parks = parks };
        }

        static (double gastro, double tour) Scores(Sim sim, string id)
        {
            var x = Inputs(sim, id);
            var gastro = x.Markets != 0 ? Js.Min(100, Js.Round((100 * x.St.Fresh) / x.FreshNeed)) : 0;
            var tour = Js.Min(100, Js.Round(100 * (CityConfig.IDENTITY.parkShare * (x.Parks > 0 ? 1 : 0) + (x.Funs != 0 ? CityConfig.IDENTITY.funShare * Js.Min(1, x.St.Fun / x.FunNeed) : 0))));
            return (gastro, tour);
        }

        public static void RecordDelivery(Sim sim, Building dst, string product, double amount)
        {
            if (amount <= 0 || dst.BuiltBy != "player") return;
            var st = State(sim, DistrictOf(dst));
            if (dst.Kind == "market" && product == CityConfig.FRESH.product) st.Fresh += amount;
            else if (dst.Kind == "fun" && product == CityConfig.FUN.product) st.Fun += amount;
        }

        public static void Tick(Sim sim, double dt)
        {
            var k = Math.Exp(-dt / CityConfig.IDENTITY.tauSec);
            foreach (var id in DISTRICTS)
            {
                var st = State(sim, id);
                st.Fresh *= k; st.Fun *= k;
                if (st.Fresh < 0.01) st.Fresh = 0;
                if (st.Fun < 0.01) st.Fun = 0;
                if (!Active(sim, id))
                {
                    st.Gastro = st.Tour = 0; st.Pending = null; st.Hold = 0;
                    if (st.Identity != null) Set(sim, id, null);
                    continue;
                }
                var sc = Scores(sim, id);
                st.Gastro = sc.gastro; st.Tour = sc.tour;
                string lead = sc.gastro >= CityConfig.IDENTITY.formAt && sc.gastro - sc.tour >= CityConfig.IDENTITY.lead ? "gastro"
                    : sc.tour >= CityConfig.IDENTITY.formAt && sc.tour - sc.gastro >= CityConfig.IDENTITY.lead ? "tour" : null;
                var cur = st.Identity;
                var curScore = cur == "gastro" ? sc.gastro : cur == "tour" ? sc.tour : 0;
                var want = lead ?? (cur != null && curScore >= CityConfig.IDENTITY.loseAt ? cur : null);
                if (want == cur) { st.Pending = null; st.Hold = 0; continue; }
                if (st.Pending != want) { st.Pending = want; st.Hold = 0; }
                st.Hold += dt;
                if (st.Hold >= CityConfig.IDENTITY.holdSec) Set(sim, id, want);
            }
        }

        static void Set(Sim sim, string id, string to)
        {
            var st = State(sim, id);
            var from = st.Identity;
            st.Identity = to; st.Pending = null; st.Hold = 0;
            var name = Msg.Of($"district.{id}");
            if (to != null)
            {
                sim.Notify("success", Msg.Of("n.identityGained", ("d", name), ("id", Msg.Of($"identity.{to}"))), $"idn-{id}", 0);
                if (!st.Rewarded.Contains(to)) { st.Rewarded.Add(to); sim.Income(CityConfig.IDENTITY.firstReward, "identity"); }
            }
            else if (from != null) sim.Notify("warning", Msg.Of("n.identityLost", ("d", name), ("id", Msg.Of($"identity.{from}"))), $"idn-{id}", 0);
            sim.Emit(new GameEvent("identity", ("district", id), ("identity", to)));
        }

        public static IdentityMods Mods(Sim sim, Building b)
        {
            var idn = Of(sim, b);
            return new IdentityMods
            {
                FoodDemand = idn == "gastro" ? CityConfig.IDENTITY.gastro.foodDemandMul : 1,
                FoodPrice = idn == "gastro" ? CityConfig.IDENTITY.gastro.priceMul : 1,
                Packaging = idn == "gastro" ? CityConfig.IDENTITY.gastro.packagingMul : 1,
                Visitors = idn == "tour" ? CityConfig.IDENTITY.tour.visitorsMul : 1,
                Ticket = idn == "tour" ? CityConfig.IDENTITY.tour.ticketMul : 1,
                Satisfaction = idn == "gastro" ? CityConfig.IDENTITY.gastro.satisfaction : idn == "tour" ? CityConfig.IDENTITY.tour.satisfaction : 0,
            };
        }
    }
}
