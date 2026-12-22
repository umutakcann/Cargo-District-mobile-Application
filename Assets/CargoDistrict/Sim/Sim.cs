using System;
using System.Collections.Generic;
using System.Linq;
using static CargoDistrict.Sim.Balance;

namespace CargoDistrict.Sim
{
    public class LevelProgressInfo { public double Cur; public double? Next; public double Frac; }
    public class GameClock { public double Day, Hour, Minute; }

    /// <summary>
    /// src/sim/sim.ts — simülasyon bağlamı. Görselleştirmeden bağımsızdır (UnityEngine kullanmaz); testlerde başsız çalışır.
    /// </summary>
    /// <summary>sim.ts weekBoost: { product, mul }</summary>
    public class WeekBoost
    {
        public string Product;
        public double Mul = 1;
        public WeekBoost(string product, double mul) { Product = product; Mul = mul; }
    }

    public class Sim
    {
        public const double SAVE_VERSION = 16;

        public GameState State;
        public MapData Map;
        public SimEvents Events = new SimEvents();
        public Rng Rng;
        readonly Dictionary<string, (double tiles, double cost)> pathCache = new Dictionary<string, (double, double)>();
        byte[] reach;
        double notifSeq = 1;
        readonly Dictionary<string, double> lastNotifByKey = new Dictionary<string, double>();
        /// <summary>Son inşa işlemi (geri alma). Kayda yazılmaz.</summary>
        public UndoEntry Undo;
        /// <summary>city.ts accBySim: saniyelik şehir zamanlayıcısı birikimi (kayda yazılmaz).</summary>
        public double CityAcc;
        /// <summary>CANLI-1 (web 3.37.0): haftalık tema çarpanı. Oyun katmanı verir; kayda yazılmaz. null → etkisiz.</summary>
        public WeekBoost WeekBoost;

        public static DayStats EmptyDay() => new DayStats();

        public static (GameState state, MapData map) NewGameState(double seed = DEFAULT_SEED, int layout = 5)
        {
            var (map, buildings) = World.Generate(seed, layout);
            Growth.Ensure(buildings);
            var main = buildings.FirstOrDefault(b => b.Kind == "depot" && b.Owned);
            if (main != null) main.Stock["materials"] = CityConfig.CITY.starterMaterials;
            var starter = map.Parcels.FirstOrDefault(p => p.Starter);
            var goals = new JsMap<bool>(); foreach (var g in GOALS) goals[g.Id] = false;
            var state = new GameState
            {
                Version = SAVE_VERSION, Difficulty = "expert", RouteCounts = new JsMap<double>(), Logistics = Logistics.Empty(), Seed = seed, Layout = layout, Time = 0, Day = 1,
                Cash = ECONOMY.startCash, Reputation = ECONOMY.startReputation, Buildings = buildings,
                NextId = 1, NextContractGen = 0, Today = EmptyDay(), Yesterday = EmptyDay(), LastSummary = null, NegativeDays = 0, Bankrupt = false,
                Goals = goals, CompletedContracts = 0, Progress = new Progress { Level = 1 },
                Tutorial = new TutorialState { Step = 0, Active = false, Completed = true },
                RngState = Js.ToUint32(Js.ToInt32(seed) ^ unchecked((int)0x9e3779b9)),
                Land = new LandState { Owned = starter != null ? new List<double> { starter.Id } : new List<double>() },
                BuildTutorial = new TutorialState(),
                Chapter = new ChapterState { Id = "ch1" }, Bridge = "none", Chapter2 = new ChapterState { Id = "ch2" }, LastFireAt = 0,
                Districts = Identity.EmptyDistricts(), FreePlay = new FreePlayState(), Ventures = Ventures.Empty(), Looks = Looks.Empty(),
                Offline = Offline.Empty(), Orders = Orders.Empty(), Loan = Loan.Empty(),
            };
            return (state, map);
        }

        public Sim(GameState state, MapData map)
        {
            State = state;
            Map = map;
            Rng = new Rng(state.RngState);
            Fields.StripAutoFields(state, map);
        }

        public static Sim NewGameClassic(double seed = DEFAULT_SEED)
        {
            var (state, map) = NewGameState(seed, 4);
            var sim = new Sim(state, map);
            var depot = state.Buildings.First(b => b.Kind == "depot" && b.Owned);
            state.Vehicles.Add(Fleet.CreateVehicle(sim, "van", depot));
            state.Vehicles.Add(Fleet.CreateVehicle(sim, "van", depot));
            foreach (var v in state.Vehicles) v.ReadyAt = null;
            sim.SeedStarterContracts();
            return sim;
        }

        public static Sim NewGame(double seed = DEFAULT_SEED)
        {
            var (state, map) = NewGameState(seed);
            var sim = new Sim(state, map);
            var depot = state.Buildings.First(b => b.Kind == "depot" && b.Owned);
            state.SmallStart = true;
            state.Vehicles.Add(Fleet.CreateVehicle(sim, "van", depot));
            sim.SeedStarterContracts();
            return sim;
        }

        public static Sim NewGameFounding(double seed = DEFAULT_SEED, bool meadow = false)
        {
            var (state, map) = NewGameState(seed, 6);
            state.Buildings = state.Buildings.Where(b => !(b.Kind == "depot" && b.Owned)).ToList();
            state.SmallStart = true;
            state.Chapter.Flags.Add("founding319");
            state.Chapter.Flags.Add("coast324");
            state.Chapter.Flags.Add(Fields.PLAYER_FIELDS_FLAG);
            var sim = new Sim(state, map);
            if (!meadow) Fields.PlaceSampleField(sim);
            return sim;
        }

        /// <summary>3.42 boş kıyı: asfalt, hazır blok ve süs yok; ilk depo ve yollar oyuncunun.</summary>
        public static Sim NewMeadow(double seed = DEFAULT_SEED)
        {
            var sim = NewGameFounding(seed, true);
            sim.State.Chapter.Flags.Add("meadow342");
            sim.State.Fields = new List<FieldPlot>();
            World.OpenMeadow(sim.Map, sim.State.Buildings);
            return sim;
        }

        // ---------- zaman ----------
        public void Step(double dt = SIM_DT)
        {
            var s = State;
            if (s.Chapter.Flags.Contains("meadow342") && !s.Chapter.Flags.Contains("meadowDispatch")) return;
            if (s.Bankrupt || (s.Layout == 6 && !s.Chapter.Flags.Contains("foundingDepotPlaced"))) return;
            var prevDay = Math.Floor(s.Time / SIM_SECONDS_PER_DAY);
            s.Time += dt;
            Traffic.Update(Map, s.Buildings, s.Time);
            Economy.TickProduction(this, dt);
            Fleet.Tick(this, dt);
            Contracts.Tick(this, dt);
            City.Tick(this, dt);
            DepotWorksOps.Tick(this, dt);
            Logistics.Tick(this);
            Port.Tick(this);
            Fields.Tick(this);
            var curDay = Math.Floor(s.Time / SIM_SECONDS_PER_DAY);
            if (curDay > prevDay) Economy.DailyRollover(this);
            Goals.CheckAll(this);
            s.RngState = Rng.State;
        }

        public string NewId(string prefix) => $"{prefix}{State.NextId++}";

        // ---------- para ----------
        void Cat(string cat, double d) => State.Today.ByCategory[cat] = State.Today.ByCategory.Get(cat, 0) + d;
        public void Income(double amount, string cat) { if (!(amount > 0)) return; State.Cash += amount; State.Today.Income += amount; Cat(cat, amount); }
        public void Expense(double amount, string cat) { if (!(amount > 0)) return; State.Cash -= amount; State.Today.Expense += amount; Cat(cat, -amount); }
        public void RevertExpense(double amount, string cat) { if (!(amount > 0)) return; State.Cash += amount; State.Today.Expense -= amount; Cat(cat, amount); }
        public void RevertIncome(double amount, string cat) { if (!(amount > 0)) return; State.Cash -= amount; State.Today.Income -= amount; Cat(cat, -amount); }
        public bool CanAfford(double amount) => State.Cash >= amount;
        public void MoneyPop(double amount, Point at) => Events.Money.Add(new MoneyEvent { Id = notifSeq++, Amount = Js.Round(amount), X = at.X, Y = at.Y });

        // ---------- ilerleme ----------
        public double Level => State.Progress.Level;
        public void AddXp(double amount)
        {
            var p = State.Progress;
            p.Xp += Js.Round(amount);
            while (p.Level < MAX_LEVEL && p.Xp >= LEVEL_XP[(int)p.Level])
            {
                p.Level++;
                Emit(new GameEvent("level_up", ("level", p.Level)));
                Notify("success", Msg.Of("n.levelUp", ("level", p.Level)), $"lvl-{p.Level}", 0);
            }
        }
        public LevelProgressInfo LevelProgress()
        {
            var p = State.Progress;
            if (p.Level >= MAX_LEVEL) return new LevelProgressInfo { Cur = p.Xp, Next = null, Frac = 1 };
            var bse = LEVEL_XP[(int)p.Level - 1]; var next = LEVEL_XP[(int)p.Level];
            return new LevelProgressInfo { Cur = p.Xp, Next = next, Frac = Js.Max(0, Js.Min(1, (p.Xp - bse) / (next - bse))) };
        }

        static readonly Dictionary<string, double> BUSINESS_UNLOCK = BUSINESS_DEFS.Values.GroupBy(d => d.Kind).ToDictionary(g => g.Key, g => g.Last().UnlockLevel ?? 1);
        public bool IsUnlocked(Building b)
        {
            if (b.District == "east" && State.Bridge != "done") return false;
            if (b.Kind == "plaza") return b.Open == true;
            var lvl = BUSINESS_UNLOCK.TryGetValue(b.Kind, out var l) ? l : 1;
            return Level >= lvl;
        }

        // ---------- olaylar ----------
        public void Emit(GameEvent e) => Events.Game.Add(e);
        public void Notify(string kind, Msg text, string key = null, double cooldown = 20)
        {
            key ??= text.K;
            if (lastNotifByKey.TryGetValue(key, out var last) && State.Time - last < cooldown) return;
            lastNotifByKey[key] = State.Time;
            Events.Notifications.Add(new GameNotification { Id = notifSeq++, Kind = kind, Text = text, Key = key, Time = State.Time });
        }
        public SimEvents DrainEvents() { var e = Events; Events = new SimEvents(); return e; }

        // ---------- sorgular ----------
        public Building Building(string id) => string.IsNullOrEmpty(id) ? null : State.Buildings.FirstOrDefault(b => b.Id == id);
        public Vehicle Vehicle(string id) => string.IsNullOrEmpty(id) ? null : State.Vehicles.FirstOrDefault(v => v.Id == id);
        public Contract Contract(string id) => string.IsNullOrEmpty(id) ? null : State.Contracts.FirstOrDefault(c => c.Id == id);
        public List<Building> OwnedDepots() => State.Buildings.Where(b => b.Kind == "depot" && b.Owned).ToList();
        public double Population() => State.Buildings.Aggregate(0.0, (a, b) => a + (b.Kind == "house" ? Math.Floor(b.Residents ?? 0) : 0));
        public double Available(Building b, string p) => Js.Max(0, Math.Floor(b.Stock.Get(p, 0) - b.Reserved.Get(p, 0) + 1e-9));
        public double DepotUsed(Building b) => b.Stock.Values.Aggregate(0.0, (a, v) => a + v) + b.Incoming;
        public double DepotStorage(Building b) => DEPOT.capacityLevels[(int)b.CapacityLevel].Storage + (Growth.Grown(b)?.DepotStorage ?? 0);
        public double DepotFleetSlots(Building b) => DEPOT.capacityLevels[(int)b.CapacityLevel].FleetSlots + (Growth.Grown(b)?.FleetSlots ?? 0);
        public List<Vehicle> VehiclesAt(Building b) => State.Vehicles.Where(v => v.HomeDepotId == b.Id).ToList();

        static string K(double v) => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        (double tiles, double cost) Route(Point a, Point b)
        {
            var key = $"{K(a.X)},{K(a.Y)}|{K(b.X)},{K(b.Y)}";
            if (!pathCache.TryGetValue(key, out var d))
            {
                var p = Pathfinding.FindPath(Map, a, b);
                d = (Pathfinding.PathLength(p), Pathfinding.PathCost(Map, p));
                pathCache[key] = d;
            }
            return d;
        }
        public double RouteTiles(Point a, Point b) => Route(a, b).tiles;
        public double RouteCost(Point a, Point b) => Route(a, b).cost;
        public void InvalidateRoutes() { pathCache.Clear(); reach = null; }

        static readonly int[][] Dirs = { new[] { 1, 0 }, new[] { -1, 0 }, new[] { 0, 1 }, new[] { 0, -1 } };
        public bool Connected(Point p)
        {
            var n = Map.Size;
            if (reach == null)
            {
                var r = new byte[n * n];
                var depots = OwnedDepots();
                var start = depots.FirstOrDefault(d => d.Name.K == "place.depotMain") ?? depots.FirstOrDefault();
                if (start != null)
                {
                    var s0 = (int)(start.Access.Y * n + start.Access.X);
                    var q = new List<int> { s0 };
                    if (Map.Tiles[s0] == "road") r[s0] = 1;
                    while (q.Count > 0)
                    {
                        var i = q[q.Count - 1]; q.RemoveAt(q.Count - 1);
                        var x = i % n; var y = (i - x) / n;
                        foreach (var d in Dirs)
                        {
                            int nx = x + d[0], ny = y + d[1];
                            if (nx < 0 || ny < 0 || nx >= n || ny >= n) continue;
                            var j = ny * n + nx;
                            if (r[j] == 0 && Map.Tiles[j] == "road") { r[j] = 1; q.Add(j); }
                        }
                    }
                }
                reach = r;
            }
            return p.X >= 0 && p.Y >= 0 && p.X < n && p.Y < n && reach[(int)(p.Y * n + p.X)] == 1;
        }
        public bool OwnsTile(double x, double y)
        {
            var n = Map.Size;
            if (x < 0 || y < 0 || x >= n || y >= n) return false;
            var pid = Map.ParcelOf[(int)(y * n + x)];
            return pid >= 0 && State.Land.Owned.Contains(pid);
        }
        public List<Point> Path(Point a, Point b) => Pathfinding.FindPath(Map, a, b);

        static double SumTo(double[] a, double lvl) { double s = 0; for (var i = 0; i < Math.Min(a.Length, (int)lvl + 1); i++) s += a[i]; return s; }
        public double CompanyValue()
        {
            var s = State;
            var veh = s.Vehicles.Aggregate(0.0, (a, v) => a + VEHICLE_TYPES[v.Type].Price * VEHICLE_RESALE_RATIO);
            var dep = OwnedDepots().Aggregate(0.0, (a, b) => a + DEPOT.value + (SumTo(DEPOT.capacityUpgradeCost, b.CapacityLevel) + SumTo(DEPOT.dockUpgradeCost, b.DockLevel)) * 0.5);
            return Js.Round(s.Cash + veh + dep - Loan.Debt(this));
        }

        public GameClock Clock()
        {
            var totalMin = State.Time * 2 + 6 * 60;
            var day = Math.Floor(totalMin / 1440) + 1;
            var min = Math.Floor(totalMin % 1440);
            return new GameClock { Day = day, Hour = Math.Floor(min / 60), Minute = min % 60 };
        }

        public void SeedStarterContracts()
        {
            var s = State;
            var farm = s.Buildings.First(b => b.Kind == "farm");
            var proc = s.Buildings.First(b => b.Kind == "processor");
            var factory = s.Buildings.First(b => b.Kind == "factory");
            var mall = s.Buildings.First(b => b.Kind == "mall");
            var markets = s.Buildings.Where(b => b.Kind == "market").ToList();
            void Make(Building src, Building dst, string product, double qty, double hours)
            {
                var tiles = RouteTiles(src.Access, dst.Access);
                if (double.IsInfinity(tiles) || double.IsNaN(tiles) || (s.SmallStart == true && (!IsUnlocked(src) || !IsUnlocked(dst)))) return;
                var payment = Contracts.PriceFor(tiles, qty);
                s.Contracts.Add(BlankContract(NewId("c"), src.Id, dst.Id, product, qty, payment, Js.Round(payment * CONTRACTS.penaltyRatio), hours, 0, 60 * 30, tiles));
            }
            Make(farm, proc, "raw_food", 10, 8);
            Make(proc, markets[0], "processed_food", 20, 10);
            Make(factory, mall, "goods", 20, 10);
            s.NextContractGen = 40;
        }

        public static Contract BlankContract(string id, string sourceId, string destId, string product, double quantity, double payment, double penalty,
            double durationHours, double createdAt, double expiresAt, double routeTiles, string kind = "standard") => new Contract
            {
                Kind = kind, AcceptedAt = null, Deadline = null, Status = "open", VehicleId = null, ReservedRemaining = 0, Loaded = 0, Delivered = 0,
                Paid = false, Estimate = null, ActualCost = 0, ActualRevenue = 0, Liquidated = 0, FinishedAt = null, Warned = false, Early = false,
                SponsorClaimed = false, XpGained = 0,
                Id = id, SourceId = sourceId, DestId = destId, Product = product, Quantity = quantity, Payment = payment, Penalty = penalty,
                DurationHours = durationHours, CreatedAt = createdAt, ExpiresAt = expiresAt, RouteTiles = routeTiles,
            };
    }
}
