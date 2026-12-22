using System;
using System.Collections.Generic;
using System.Linq;
using static CargoDistrict.Sim.CityConfig;

namespace CargoDistrict.Sim
{
    public class ChapterTask { public string Id, Chapter; public double Money, Xp; public string Focus; }
    public class TaskProgress { public double Cur, Target; public bool Done; }

    /// <summary>src/sim/chapter.ts — Bölüm 1 ve 2 görev zincirleri (durumdan hesaplanır, ödül tek sefer).</summary>
    public static class Chapter
    {
        static ChapterTask T(string id, string ch, double money, double xp, string focus) => new ChapterTask { Id = id, Chapter = ch, Money = money, Xp = xp, Focus = focus };
        public static readonly ChapterTask[] CHAPTER1 =
        {
            T("road", "ch1", 300, 20, "roadTool"), T("houseSite", "ch1", 200, 20, "buildHouse"), T("haul", "ch1", 300, 30, "site"), T("houseDone", "ch1", 500, 40, "site"),
            T("needMarket", "ch1", 200, 10, "house"), T("market", "ch1", 600, 50, "buildMarket"), T("line", "ch1", 800, 60, "lines"), T("capacity", "ch1", 500, 40, "depot"),
            T("bridgeSupply", "ch1", 400, 30, "bridge"), T("bridgeDone", "ch1", 1500, 100, "bridge"),
        };
        public static readonly ChapterTask[] CHAPTER2 =
        {
            T("rLand", "ch2", 600, 40, "eastLand"), T("rRoad", "ch2", 400, 40, "eastRoad"), T("rHomes", "ch2", 1000, 80, "eastHouse"), T("rPark", "ch2", 600, 60, "buildPark"),
            T("rSchool", "ch2", 1000, 80, "buildSchool"), T("rLine2", "ch2", 1200, 100, "secondLine"), T("rUpgrade", "ch2", 1200, 100, "upgradeHouse"), T("rFun", "ch2", 800, 80, "buildFun"),
            T("rFunSupply", "ch2", 1000, 100, "funLine"), T("rDepot", "ch2", 1500, 120, "depotChoice"),
        };
        public const double CHAPTER2_REWARD_MONEY = 2500, CHAPTER2_REWARD_XP = 150, RIVER_HOMES = 2;

        static bool Mine(Building b) => b.BuiltBy == "player";
        static List<Building> HouseSites(Sim sim) => sim.State.Buildings.Where(b => Mine(b) && b.Construction?.Def == "house").ToList();
        static List<Building> Houses(Sim sim) => sim.State.Buildings.Where(b => Mine(b) && b.Kind == "house").ToList();
        static List<Building> Markets(Sim sim) => sim.State.Buildings.Where(b => Mine(b) && b.Kind == "market").ToList();
        public static Building BridgeOf(Sim sim) => sim.State.Buildings.FirstOrDefault(b => b.Kind == "bridge" || b.Construction?.Def == "bridge");
        public static bool IsEast(Sim sim, Building b) => b.X >= sim.Map.EastX;
        public static List<Parcel> EastParcels(Sim sim) => sim.Map.Parcels.Where(p => p.X0 >= sim.Map.EastX && sim.State.Land.Owned.Contains(p.Id)).ToList();
        public static List<Building> EastHouses(Sim sim) => Houses(sim).Where(h => IsEast(sim, h)).ToList();
        public static List<Building> RiverMarkets(Sim sim)
        {
            var served = new HashSet<string>(EastHouses(sim).Select(h => h.Svc?.Get("market")).Where(x => !string.IsNullOrEmpty(x)));
            return Markets(sim).Where(m => m.X >= sim.Map.EastX - 1 || served.Contains(m.Id)).ToList();
        }
        public static Building MainDepot(Sim sim) { var d = sim.OwnedDepots(); return d.FirstOrDefault(x => x.Name.K == "place.depotMain") ?? d.FirstOrDefault(); }

        static TaskProgress R(double cur, double target, bool? done = null) => new TaskProgress { Cur = Js.Min(cur, target), Target = target, Done = done ?? cur >= target };
        static bool SvcOk(Building h, string k) { var v = h.Svc?.Get(k); return !string.IsNullOrEmpty(v) && v != "full"; }

        public static TaskProgress Progress(Sim sim, string id)
        {
            var s = sim.State;
            switch (id)
            {
                case "road":
                    return R(s.RoadEdits.Any(e => e.K > 0 && e.I != sim.Map.Bridge.Y * sim.Map.Size + sim.Map.Bridge.X) || (s.Progress.FirstRoadAt ?? 0) != 0 ? 1 : 0, 1);
                case "houseSite": return R(HouseSites(sim).Count + Houses(sim).Count > 0 ? 1 : 0, 1);
                case "haul":
                    {
                        if (Houses(sim).Count > 0) return R(1, 1);
                        var best = HouseSites(sim).Aggregate(0.0, (a, b) => Js.Max(a, b.Construction.Delivered));
                        return R(best, BUILDS["house"].Materials, best > 0);
                    }
                case "houseDone":
                    {
                        if (Houses(sim).Count > 0) return R(1, 1);
                        var sites = HouseSites(sim); Js.StableSortBy(sites, (a, b) => b.Construction.Delivered - a.Construction.Delivered);
                        var site = sites.FirstOrDefault();
                        return new TaskProgress { Cur = site?.Construction.Delivered ?? 0, Target = BUILDS["house"].Materials, Done = false };
                    }
                case "needMarket":
                    return R(s.Chapter.Flags.Contains("sawNeed") || Markets(sim).Count > 0 || s.Buildings.Any(b => Mine(b) && b.Construction?.Def == "market") ? 1 : 0, 1);
                case "market": return R(Markets(sim).Count, 1);
                case "line":
                    {
                        var ids = new HashSet<string>(Markets(sim).Select(m => m.Id));
                        return R(s.Lines.Where(l => ids.Contains(l.DestId)).Aggregate(0.0, (a, l) => a + l.Trips), 1);
                    }
                case "capacity":
                    {
                        var up = s.Buildings.Any(b => b.Kind == "depot" && b.Owned && (b.CapacityLevel > 0 || b.DockLevel > 0));
                        return R(up || s.Vehicles.Count >= 3 ? 1 : 0, 1);
                    }
                case "bridgeSupply":
                    {
                        if (s.Bridge == "done") return R(1, 1);
                        var b = BridgeOf(sim);
                        return R(b?.Construction?.Delivered ?? 0, BUILDS["bridge"].Materials, (b?.Construction?.Delivered ?? 0) > 0);
                    }
                case "bridgeDone":
                    {
                        if (s.Bridge == "done") return R(1, 1);
                        var b = BridgeOf(sim);
                        return new TaskProgress { Cur = b?.Construction?.Delivered ?? 0, Target = BUILDS["bridge"].Materials, Done = false };
                    }
                case "rLand": return R(EastParcels(sim).Count > 0 ? 1 : 0, 1);
                case "rRoad":
                    {
                        var n = sim.Map.Size;
                        var ps = EastParcels(sim);
                        var ok = s.RoadEdits.Any(e =>
                        {
                            if (e.K == 0) return false;
                            var x = e.I % n; var y = (e.I - x) / n;
                            return ps.Any(p => x >= p.X0 && x <= p.X1 && y >= p.Y0 && y <= p.Y1) && sim.Connected(new Point(x, y));
                        });
                        return R(ok ? 1 : 0, 1);
                    }
                case "rHomes": return R(EastHouses(sim).Count, RIVER_HOMES);
                case "rPark": return R(EastHouses(sim).Any(h => SvcOk(h, "park")) ? 1 : 0, 1);
                case "rSchool": return R(EastHouses(sim).Any(h => SvcOk(h, "school")) ? 1 : 0, 1);
                case "rUpgrade":
                    {
                        if (Houses(sim).Any(h => Services.HouseLevel(h) >= 2)) return R(1, 1);
                        var up = Houses(sim).FirstOrDefault(h => h.Upgrade != null);
                        if (up != null) return new TaskProgress { Cur = up.Upgrade.Delivered, Target = up.Upgrade.Required, Done = false };
                        var best = Houses(sim).Aggregate(0.0, (a, h) => Js.Max(a, h.Dev?.Up ?? 0));
                        return new TaskProgress { Cur = Math.Floor(best), Target = HOUSING.upgradeSec, Done = false };
                    }
                case "rFun": return R(s.Buildings.Any(b => Mine(b) && b.Kind == "fun") ? 1 : 0, 1);
                case "rFunSupply":
                    {
                        var ids = new HashSet<string>(s.Buildings.Where(b => Mine(b) && b.Kind == "fun").Select(b => b.Id));
                        return R(s.Lines.Where(l => ids.Contains(l.DestId)).Aggregate(0.0, (a, l) => a + l.Trips), 2);
                    }
                case "rLine2":
                    {
                        var ids = new HashSet<string>(RiverMarkets(sim).Select(m => m.Id));
                        return R(s.Lines.Any(l => ids.Contains(l.DestId) && l.Trips > 0) ? 1 : 0, 1);
                    }
                case "rDepot":
                    {
                        var east = s.Buildings.Any(b => b.Kind == "depot" && b.Owned && IsEast(sim, b));
                        var main = MainDepot(sim);
                        var expanded = main != null && main.CapacityLevel >= 1 && main.DockLevel >= 1;
                        return R(east || expanded ? 1 : 0, 1);
                    }
            }
            return R(0, 1);
        }

        static ChapterState StateOf(Sim sim, string ch) => ch == "ch1" ? sim.State.Chapter : sim.State.Chapter2;
        public static bool Chapter2Open(Sim sim) => sim.State.Bridge == "done";

        public static ChapterTask Current(Sim sim)
        {
            var t1 = CHAPTER1.FirstOrDefault(t => !sim.State.Chapter.Claimed.Contains(t.Id));
            if (t1 != null) return t1;
            if (!Chapter2Open(sim)) return null;
            return CHAPTER2.FirstOrDefault(t => !sim.State.Chapter2.Claimed.Contains(t.Id));
        }
        public static int TaskIndex(ChapterTask t) => Array.IndexOf(t.Chapter == "ch1" ? CHAPTER1 : CHAPTER2, t);

        public static void Tick(Sim sim)
        {
            foreach (var ch in new[] { "ch1", "ch2" })
            {
                var st = StateOf(sim, ch);
                if (st == null || st.Completed) continue;
                if (ch == "ch2" && !Chapter2Open(sim)) continue;
                var list = ch == "ch1" ? CHAPTER1 : CHAPTER2;
                foreach (var t in list)
                {
                    if (st.Claimed.Contains(t.Id)) continue;
                    if (!Progress(sim, t.Id).Done) continue;
                    st.Claimed.Add(t.Id);
                    if (t.Id == "rDepot")
                    {
                        var east = sim.State.Buildings.Any(b => b.Kind == "depot" && b.Owned && IsEast(sim, b));
                        st.Flags.Add(east ? "depotEast" : "depotExpand");
                    }
                    sim.Income(t.Money, "chapter");
                    sim.AddXp(t.Xp);
                    sim.Emit(new GameEvent("chapter_task", ("id", t.Id)));
                    sim.Notify("success", Msg.Of("n.taskDone", ("task", Msg.Of($"{ch}.{t.Id}.title")), ("amount", t.Money)), $"task-{t.Id}", 0);
                }
                if (list.All(t => st.Claimed.Contains(t.Id)))
                {
                    st.Completed = true;
                    if (ch == "ch2") CompleteChapter2(sim);
                    else sim.Notify("success", Msg.Of("n.chapterDone"), "chapter-done", 0);
                    sim.Emit(new GameEvent("chapter_done", ("id", ch)));
                }
            }
        }

        static void CompleteChapter2(Sim sim)
        {
            var plaza = sim.State.Buildings.FirstOrDefault(b => b.Kind == "plaza");
            if (plaza != null) plaza.Open = true;
            sim.Income(CHAPTER2_REWARD_MONEY, "chapter");
            sim.AddXp(CHAPTER2_REWARD_XP);
            sim.Notify("success", Msg.Of("n.chapter2Done", ("amount", CHAPTER2_REWARD_MONEY)), "chapter2-done", 0);
        }

        public static void Flag(Sim sim, string flag) { if (!sim.State.Chapter.Flags.Contains(flag)) sim.State.Chapter.Flags.Add(flag); }
        public static IEnumerable<ChapterTask> AllTasks() => CHAPTER1.Concat(CHAPTER2);
    }
}
