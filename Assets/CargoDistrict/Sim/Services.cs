using System;
using System.Collections.Generic;
using System.Linq;
using static CargoDistrict.Sim.CityConfig;

namespace CargoDistrict.Sim
{
    /// <summary>src/sim/services.ts — şehir hizmetleri, konut gelişimi, vergi, yangın.</summary>
    public static class Services
    {
        public static bool IsService(string k) => Array.IndexOf(SERVICE_IDS, k) >= 0;

        public static Check BuildLock(Sim sim, string id)
        {
            if (id == "depot" && Founding.FirstDepotPending(sim)) return Check.Yes();
            var d = BUILDS[id];
            if (d.AfterBridge && sim.State.Bridge != "done") return Check.No("r.unlockBridge");
            if (sim.Level < d.UnlockLevel) return Check.No(Msg.Of("r.levelRequired", ("level", d.UnlockLevel)));
            return Check.Yes();
        }

        static (double x, double y) Center(Building b) => (b.X + b.W / 2, b.Y + b.H / 2);

        /// <summary>from: hizmet binası ya da yerleştirme önizlemesi (Access, X, Y, W, H dolu bir Building).</summary>
        public static double ServiceDistance(Sim sim, ServiceDef svc, Building from, Building h)
        {
            if (svc.Access == "walk")
            {
                var a = Center(from); var b = Center(h);
                var d = Js.Hypot(a.x - b.x, a.y - b.y);
                return d <= svc.Range ? d : double.PositiveInfinity;
            }
            var r = sim.RouteTiles(from.Access, h.Access);
            return r <= svc.Range ? r : double.PositiveInfinity;
        }

        public static List<Building> HousesOf(Sim sim) => sim.State.Buildings.Where(b => b.Kind == "house").ToList();

        public class Coverage { public double Range; public string Access; public List<string> Houses; }
        public static Coverage PreviewCoverage(Sim sim, string def, Building spot)
        {
            var svc = BUILDS[def].Service ?? (def == "market" ? new ServiceDef { Access = "road", Range = CITY.marketRangeTiles } : null);
            if (svc == null) return null;
            var houses = HousesOf(sim).Where(h => !double.IsInfinity(ServiceDistance(sim, svc, spot, h)));
            return new Coverage { Range = svc.Range, Access = svc.Access, Houses = houses.Select(h => h.Id).ToList() };
        }

        static readonly int[][] Dirs = { new[] { 1, 0 }, new[] { -1, 0 }, new[] { 0, 1 }, new[] { 0, -1 } };
        public static List<Point> RoadReach(Sim sim, Point from, double range)
        {
            var m = sim.Map; var n = m.Size;
            var start = (int)(from.Y * n + from.X);
            var output = new List<Point>();
            if (m.Tiles[start] != "road") return output;
            var dist = new short[n * n]; for (var i = 0; i < dist.Length; i++) dist[i] = -1;
            dist[start] = 0;
            var q = new List<int> { start };
            for (var h = 0; h < q.Count; h++)
            {
                var i = q[h]; var x = i % n; var y = (i - x) / n;
                output.Add(new Point(x, y));
                if (dist[i] >= range) continue;
                foreach (var dd in Dirs)
                {
                    int nx = x + dd[0], ny = y + dd[1];
                    if (nx < 0 || ny < 0 || nx >= n || ny >= n) continue;
                    var j = ny * n + nx;
                    if (dist[j] < 0 && m.Tiles[j] == "road") { dist[j] = (short)(dist[i] + 1); q.Add(j); }
                }
            }
            return output;
        }

        public static double ServiceOf(Building m)
        {
            if (m.BuiltBy == "player") return m.Service ?? 0;
            return m.Stock.Get("processed_food", 0) >= 1 ? 1 : 0;
        }

        public static readonly Dictionary<int, string[]> LEVEL_NEEDS = new Dictionary<int, string[]>
        {
            [2] = new[] { "market", "park", "school" },
            [3] = new[] { "market", "park", "school", "clinic", "fire", "police" },
        };

        public static double HouseLevel(Building h) => h.Level ?? 1;
        public static double HouseCap(Building h)
        {
            var cap = HOUSING.capacity[(int)HouseLevel(h)];
            return h.Fire?.Phase == "damaged" ? Math.Floor(cap / 2) : cap;
        }
        public static bool HasService(Building h, string k)
        {
            if (k == "market") return h.Supplied == true;
            var v = h.Svc?.Get(k);
            return !string.IsNullOrEmpty(v) && v != "full";
        }
        public static List<string> MissingFor(Building h, int level) => LEVEL_NEEDS[level].Where(k => !HasService(h, k)).ToList();

        static readonly string[] ServiceOrder = { "park", "fire", "police", "fun", "school", "clinic" };
        static readonly string[] SatKinds = { "park", "school", "clinic", "fire", "police" };

        public static void Update(Sim sim, double dt = 1)
        {
            var all = sim.State.Buildings;
            var markets = all.Where(b => b.Kind == "market" && sim.IsUnlocked(b)).ToList();
            var houses = all.Where(b => b.Kind == "house").ToList();
            foreach (var m in markets) m.Demand = 0;
            var services = all.Where(b => IsService(b.Kind) && b.Construction == null).ToList();
            foreach (var s in services) { s.Users = 0; if (s.Kind == "fun") s.Demand = FUN.baseVisitorsPerHour; }
            var plaza = all.FirstOrDefault(b => b.Kind == "plaza" && b.Open == true);

            var mktOf = new Dictionary<string, Building>();
            foreach (var h in houses)
            {
                h.Svc = new JsMap<string>();
                Building bestM = null; double bestD = 0;
                foreach (var m in markets)
                {
                    var d = sim.RouteTiles(h.Access, m.Access);
                    if (d <= CITY.marketRangeTiles && (bestM == null || ServiceOf(m) > ServiceOf(bestM) + 0.05 || (Math.Abs(ServiceOf(m) - ServiceOf(bestM)) <= 0.05 && d < bestD))) { bestM = m; bestD = d; }
                }
                h.Served = bestM != null;
                h.Supplied = (bestM != null ? ServiceOf(bestM) : 0) >= 0.5;
                h.Svc["market"] = bestM?.Id;
                if (bestM != null) mktOf[h.Id] = bestM;
            }

            foreach (var kind in ServiceOrder)
            {
                var def = BUILDS[kind].Service;
                var list = services.Where(s => s.Kind == kind).ToList();
                if (list.Count == 0) { foreach (var h in houses) h.Svc[kind] = null; continue; }
                if (def.Capacity == null || def.Capacity == 0)
                {
                    foreach (var h in houses)
                    {
                        Building bestS = null; var bestD = double.PositiveInfinity;
                        foreach (var s in list) { var d = ServiceDistance(sim, def, s, h); if (d < bestD) { bestD = d; bestS = s; } }
                        h.Svc[kind] = bestS?.Id;
                        if (bestS != null) bestS.Users = (bestS.Users ?? 0) + Math.Floor(h.Residents ?? 0);
                    }
                    continue;
                }
                var pairs = new List<(Building s, Building h, double d)>();
                foreach (var s in list) foreach (var h in houses)
                    {
                        var d = ServiceDistance(sim, def, s, h);
                        if (!double.IsInfinity(d) && !double.IsNaN(d)) pairs.Add((s, h, d));
                    }
                Js.StableSortBy(pairs, (a, b) => { var c = a.d - b.d; return c != 0 ? c : (string.CompareOrdinal(a.h.Id, b.h.Id) < 0 ? -1 : 1); });
                var seats = new Dictionary<string, double>();
                foreach (var s in list) seats[s.Id] = def.Capacity.Value;
                foreach (var p in pairs)
                {
                    if (HasService(p.h, kind)) continue;
                    var need = HOUSING.capacity[(int)HouseLevel(p.h)];
                    var left = seats[p.s.Id];
                    if (left >= need)
                    {
                        seats[p.s.Id] = left - need;
                        p.h.Svc[kind] = p.s.Id;
                        p.s.Users = (p.s.Users ?? 0) + Math.Floor(p.h.Residents ?? 0);
                    }
                    else if (string.IsNullOrEmpty(p.h.Svc.Get(kind))) p.h.Svc[kind] = "full";
                }
                foreach (var h in houses) if (!h.Svc.Has(kind)) h.Svc[kind] = null;
            }
            if (plaza != null) foreach (var h in houses)
                {
                    var a = Center(plaza); var b = Center(h);
                    h.Svc["plaza"] = Js.Hypot(a.x - b.x, a.y - b.y) <= 8 ? plaza.Id : null;
                }

            bool FunOk(string id)
            {
                var f = !string.IsNullOrEmpty(id) && id != "full" ? sim.Building(id) : null;
                return f != null && (f.Service ?? 0) >= 0.5;
            }
            foreach (var h in houses)
            {
                mktOf.TryGetValue(h.Id, out var mk);
                var mService = mk != null ? ServiceOf(mk) : 0;
                var sat = HOUSING.baseSatisfaction + HOUSING.marketSatisfaction * mService;
                foreach (var k in SatKinds) if (HasService(h, k)) sat += BUILDS[k].Service.Satisfaction;
                if (FunOk(h.Svc.Get("fun"))) sat += BUILDS["fun"].Service.Satisfaction;
                if (HasService(h, "plaza")) sat += 10;
                if (h.Fire != null) sat -= 30;
                if (h.BuiltBy != null) sat += Identity.Mods(sim, h).Satisfaction;
                if (mk != null && (mk.Packaging ?? 0) >= PACKAGING.nuisanceAt) sat += PACKAGING.nuisanceSat;
                h.Sat = Js.Max(0, Js.Min(100, Js.Round(sat)));

                var lvl = HouseLevel(h);
                h.Dev ??= new HouseDev();
                var blocked = h.Fire != null || h.Upgrade != null;
                if (h.Upgrade != null) h.Sat = Js.Max(0, h.Sat.Value - HOUSING.upgradeSatPenalty);
                if (lvl < 3 && !blocked && MissingFor(h, (int)lvl + 1).Count == 0)
                {
                    h.Dev.Up = Js.Min(HOUSING.upgradeSec, h.Dev.Up + dt);
                    if (h.Dev.Up >= HOUSING.upgradeSec && h.Dev.Ready != true)
                    {
                        h.Dev.Ready = true;
                        if (h.BuiltBy == "player")
                        {
                            sim.Emit(new GameEvent("upgrade_ready", ("id", h.Id), ("to", lvl + 1)));
                            sim.Notify("info", Msg.Of("n.upgradeReady", ("name", h.Name), ("level", Msg.Of($"house.level{lvl + 1}"))), $"hr-{h.Id}-{lvl + 1}", 0);
                        }
                    }
                }
                else if (h.Upgrade == null) { h.Dev.Up = 0; h.Dev.Ready = false; }
                if (lvl >= 2 && h.Upgrade == null && MissingFor(h, (int)lvl).Count > 0)
                {
                    h.Dev.Down += dt;
                    if (h.Dev.Down >= HOUSING.downgradeSec)
                    {
                        h.Level = lvl - 1;
                        h.Dev.Down = 0;
                        h.Dev.Ready = false;
                        sim.Emit(new GameEvent("house_level", ("id", h.Id), ("level", h.Level), ("up", false)));
                        sim.Notify("warning", Msg.Of("n.houseDown", ("name", h.Name)), $"hd-{h.Id}", 0);
                    }
                }
                else h.Dev.Down = 0;

                var cap = HouseCap(h);
                var target = Js.Round(cap * (POPULATION.unservedShare + (1 - POPULATION.unservedShare) * mService));
                var cur = h.Residents ?? 0;
                var step = dt / POPULATION.stepSec;
                h.Residents = cur < target ? Js.Min(target, cur + step) : Js.Max(target, cur - step * (h.Fire?.Phase == "burning" ? 3 : 1));
                if (mk != null) mk.Demand = (mk.Demand ?? 0) + h.Residents.Value * CITY.demandPerResident;
                var funId = h.Svc.Get("fun");
                var fun = !string.IsNullOrEmpty(funId) && funId != "full" ? sim.Building(funId) : null;
                if (fun != null) fun.Demand = (fun.Demand ?? 0) + h.Residents.Value * FUN.visitsPerResident;
            }
        }

        public static double TaxFor(Building h)
        {
            var sat = h.Sat ?? HOUSING.baseSatisfaction;
            return Math.Floor(h.Residents ?? 0) * CITY.taxPerResidentPerDay * (h.Supplied == true ? 1 : CITY.noMarketTaxMul) * (0.8 + (0.4 * sat) / 100);
        }

        public static void CityDaily(Sim sim)
        {
            double total = 0;
            foreach (var h in sim.State.Buildings) if (h.Kind == "house") total += TaxFor(h);
            sim.Income(Js.Round(total), "city_tax");
            double upkeep = 0;
            foreach (var b in sim.State.Buildings) if (b.BuiltBy == "player" && IsService(b.Kind) && b.Construction == null) upkeep += BUILDS[b.Kind].Service.Upkeep;
            sim.Expense(upkeep, "upkeep");
        }

        public static double DailyUpkeep(Sim sim) => sim.State.Buildings.Where(b => b.BuiltBy == "player" && IsService(b.Kind) && b.Construction == null).Sum(b => BUILDS[b.Kind].Service.Upkeep);

        public static bool FireCovered(Sim sim, Building h)
        {
            var def = BUILDS["fire"].Service;
            return sim.State.Buildings.Any(s => s.Kind == "fire" && s.Construction == null && !double.IsInfinity(ServiceDistance(sim, def, s, h)));
        }

        public static void TickFires(Sim sim, double dt = 1)
        {
            var s = sim.State;
            var houses = s.Buildings.Where(b => b.Kind == "house" && b.BuiltBy == "player").ToList();
            foreach (var h in houses)
            {
                var f = h.Fire;
                if (f == null || f.Phase != "burning") continue;
                f.Covered = FireCovered(sim, h);
                f.T += dt;
                if (f.Covered && f.T >= FIRE.extinguishSec)
                {
                    h.Fire = null;
                    sim.Notify("success", Msg.Of("n.fireOut", ("name", h.Name)), $"fire-out-{h.Id}", 0);
                }
                else if (!f.Covered && f.T >= FIRE.burnSec)
                {
                    h.Fire = new FireState { Phase = "damaged", T = 0, Covered = false };
                    sim.Notify("error", Msg.Of("n.fireDamage", ("name", h.Name), ("amount", FIRE.repairCost)), $"fire-dmg-{h.Id}", 0);
                }
            }
            if (s.Bridge != "done" || houses.Count < FIRE.minHouses) return;
            if (houses.Any(h => h.Fire?.Phase == "burning")) return;
            if (s.Time - s.LastFireAt < FIRE.cooldownSec) return;
            if (sim.Rng.Next() >= FIRE.chancePerSec * dt) return;
            var cand = houses.Where(h => h.Fire == null && (h.Residents ?? 0) >= 1).ToList();
            if (cand.Count == 0) return;
            var hh = cand[(int)Math.Floor(sim.Rng.Next() * cand.Count)];
            var covered = FireCovered(sim, hh);
            hh.Fire = new FireState { Phase = "burning", T = 0, Covered = covered };
            s.LastFireAt = s.Time;
            sim.Emit(new GameEvent("fire", ("id", hh.Id), ("covered", covered)));
            sim.Notify("warning", Msg.Of(covered ? "n.fireCovered" : "n.fireUncovered", ("name", hh.Name)), $"fire-{hh.Id}", 0);
        }

        public static Check RepairInfo(Sim sim, Building h)
        {
            if (h.Fire?.Phase != "damaged") return new Check { Ok = false, Reason = Msg.Of("r.notDamaged"), Amount = FIRE.repairCost };
            if (!sim.CanAfford(FIRE.repairCost)) return new Check { Ok = false, Reason = Msg.Of("r.noMoney", ("amount", FIRE.repairCost)), Amount = FIRE.repairCost };
            return new Check { Ok = true, Amount = FIRE.repairCost };
        }

        public static Check RepairHouse(Sim sim, string id)
        {
            var h = sim.Building(id);
            if (h == null) return Check.No("r.notFound");
            var info = RepairInfo(sim, h);
            if (!info.Ok) return info;
            sim.Expense(FIRE.repairCost, "repair");
            h.Fire = null;
            sim.Notify("success", Msg.Of("n.repaired", ("name", h.Name)), $"repair-{h.Id}", 0);
            return Check.Yes();
        }
    }
}
