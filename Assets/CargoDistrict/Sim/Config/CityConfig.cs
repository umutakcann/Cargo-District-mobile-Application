using System.Collections.Generic;

namespace CargoDistrict.Sim
{
    // src/config/city.ts — şehir kurma dengesi.
    public class ServiceDef { public string Access; public double Range; public double? Capacity; public double Upkeep, Satisfaction; }
    public class BuildDef
    {
        public string Id, Kind, Category; public bool AfterBridge; public ServiceDef Service;
        public double W, H, Cost, Materials, UnlockLevel, FoundationSec, FrameSec; public double? Residents; public double RefundRatio;
    }
    public class HouseUpgradeDef { public double Cost, Materials, WorkSec; }
    public class RushDef { public double From, To, Mul; }
    public class RoadKindDef { public int Code; public double CostPerTile, Speed, UnlockLevel, RefundRatio; }

    public static class CityConfig
    {
        public static readonly string[] SERVICE_IDS = { "park", "school", "clinic", "fire", "police", "fun" };

        static ServiceDef Svc(string access, double range, double upkeep, double sat, double? cap = null) => new ServiceDef { Access = access, Range = range, Upkeep = upkeep, Satisfaction = sat, Capacity = cap };

        public static readonly Dictionary<string, BuildDef> BUILDS = new Dictionary<string, BuildDef>
        {
            ["house"] = new BuildDef { Id = "house", Kind = "house", Category = "homes", W = 2, H = 2, Cost = 900, Materials = 16, UnlockLevel = 1, FoundationSec = 10, FrameSec = 8, Residents = 14, RefundRatio = 0.3 },
            ["market"] = new BuildDef { Id = "market", Kind = "market", Category = "homes", W = 2, H = 2, Cost = 2000, Materials = 20, UnlockLevel = 1, FoundationSec = 14, FrameSec = 10, RefundRatio = 0.3 },
            ["depot"] = new BuildDef { Id = "depot", Kind = "depot", Category = "logistics", W = 2, H = 2, Cost = Js.Round(Balance.DEPOT.buildCost * 0.7), Materials = 30, UnlockLevel = Balance.DEPOT.buildUnlockLevel, FoundationSec = 16, FrameSec = 12, RefundRatio = 0.3 },
            ["bridge"] = new BuildDef { Id = "bridge", Kind = "bridge", W = 1, H = 1, Cost = 5500, Materials = 100, UnlockLevel = 1, FoundationSec = 0, FrameSec = 15, RefundRatio = 0 },
            ["park"] = new BuildDef { Id = "park", Kind = "park", Category = "services", AfterBridge = true, W = 2, H = 2, Cost = 700, Materials = 8, UnlockLevel = 1, FoundationSec = 0, FrameSec = 6, RefundRatio = 0.3, Service = Svc("walk", 5, 30, 10) },
            ["school"] = new BuildDef { Id = "school", Kind = "school", Category = "services", AfterBridge = true, W = 3, H = 2, Cost = 2600, Materials = 24, UnlockLevel = 1, FoundationSec = 0, FrameSec = 10, RefundRatio = 0.3, Service = Svc("road", 20, 180, 10, 100) },
            ["fun"] = new BuildDef { Id = "fun", Kind = "fun", Category = "services", AfterBridge = true, W = 3, H = 2, Cost = 3200, Materials = 28, UnlockLevel = 1, FoundationSec = 0, FrameSec = 10, RefundRatio = 0.3, Service = Svc("road", 24, 220, 10) },
            ["fire"] = new BuildDef { Id = "fire", Kind = "fire", Category = "services", AfterBridge = true, W = 2, H = 2, Cost = 2200, Materials = 20, UnlockLevel = 3, FoundationSec = 0, FrameSec = 10, RefundRatio = 0.3, Service = Svc("road", 22, 150, 5) },
            ["clinic"] = new BuildDef { Id = "clinic", Kind = "clinic", Category = "services", AfterBridge = true, W = 2, H = 2, Cost = 2800, Materials = 24, UnlockLevel = 3, FoundationSec = 0, FrameSec = 10, RefundRatio = 0.3, Service = Svc("road", 22, 200, 10, 140) },
            ["police"] = new BuildDef { Id = "police", Kind = "police", Category = "services", AfterBridge = true, W = 2, H = 2, Cost = 2200, Materials = 20, UnlockLevel = 4, FoundationSec = 0, FrameSec = 10, RefundRatio = 0.3, Service = Svc("road", 22, 150, 10) },
        };

        public static readonly Dictionary<string, string[]> CATALOG = new Dictionary<string, string[]>
        {
            ["homes"] = new[] { "house", "market" }, ["services"] = new[] { "park", "school", "fun", "fire", "clinic", "police" }, ["logistics"] = new[] { "depot" },
        };

        public static class HOUSING
        {
            public static readonly double[] capacity = { 0, 14, 22, 30 };
            public const double upgradeSec = 25, upgradeSatPenalty = 5, upgradeRefund = 0.5, downgradeSec = 90, baseSatisfaction = 40, marketSatisfaction = 20;
            public static readonly Dictionary<int, HouseUpgradeDef> upgrade = new Dictionary<int, HouseUpgradeDef>
            {
                [2] = new HouseUpgradeDef { Cost = 600, Materials = 10, WorkSec = 12 }, [3] = new HouseUpgradeDef { Cost = 1400, Materials = 18, WorkSec = 16 },
            };
        }

        public static class FIRE { public const double minHouses = 3, cooldownSec = 1440, chancePerSec = 1.0 / 900, extinguishSec = 12, burnSec = 20, repairCost = 400; }

        public static class FUN { public const string product = "goods"; public const double maxStock = 60, visitorsPerHour = 24, visitsPerResident = 0.12, baseVisitorsPerHour = 2, goodsPerVisitor = 0.25, ticket = 30; }

        public static class UNDO { public const double windowSec = 90; }

        public static readonly Dictionary<string, RoadKindDef> ROADS = new Dictionary<string, RoadKindDef>
        {
            ["local"] = new RoadKindDef { Code = 1, CostPerTile = 40, Speed = 1, UnlockLevel = 1, RefundRatio = 0.3 },
            ["main"] = new RoadKindDef { Code = 2, CostPerTile = 120, Speed = 1.6, UnlockLevel = 3, RefundRatio = 0.3 },
        };

        public static class TRAFFIC
        {
            public static readonly Dictionary<string, double> capacity = new Dictionary<string, double> { ["local"] = 6, ["main"] = 16 };
            public static readonly Dictionary<string, double> zoneBase = new Dictionary<string, double> { ["residential"] = 1.2, ["commercial"] = 3, ["industrial"] = 2.2 };
            public static readonly RushDef[] rush = { new RushDef { From = 7, To = 9, Mul = 1.45 }, new RushDef { From = 17, To = 19, Mul = 1.55 }, new RushDef { From = 23, To = 24, Mul = 0.5 }, new RushDef { From = 0, To = 6, Mul = 0.5 } };
            public static readonly Dictionary<string, double> attraction = new Dictionary<string, double>
            {
                ["farm"] = 1.2, ["processor"] = 1.8, ["factory"] = 1.8, ["market"] = 1.6, ["mall"] = 2.6, ["hotel"] = 1.6, ["depot"] = 1.8, ["materials"] = 1.6, ["clinic"] = 1.4, ["fire"] = 0.6, ["police"] = 0.6,
            };
            public const double spread = 3, decay = 0.65, exponent = 1.2, minFactor = 0.5;
        }

        public static class LAND { public const double parcelSize = 12, basePrice = 2500, stepPrice = 1500, cornerMul = 1.3; }
        public static class STAGES { public const double foundationShare = 0.4; }
        public static readonly string[] PLACEABLE = { "house", "market", "depot", "park", "school", "fun", "fire", "clinic", "police" };
        public static class RETAIL { public const double priceMul = 2.5, baseDemandPerHour = 2; }
        public static class POPULATION { public const double stepSec = 4, unservedShare = 0.5; }
        public static class MOVE { public const double costShare = 0.25; }
        public static class LINES { public const double defaultTarget = 40, defaultMinLoad = 5; }
        public static class CITY { public const double taxPerResidentPerDay = 20, marketRangeTiles = 16, noMarketTaxMul = 0.5, demandPerResident = 0.3, starterMaterials = 40; }

        public static class IDENTITY
        {
            public const double tauSec = 720, minHouses = 2, freshPerResidentDay = 2.4, parkShare = 0.3, funShare = 0.7, formAt = 60, lead = 15, loseAt = 40, holdSec = 240, firstReward = 1500;
            public static class gastro { public const double foodDemandMul = 1.25, priceMul = 1.15, packagingMul = 1.5, satisfaction = 5; }
            public static class tour { public const double visitorsMul = 1.4, ticketMul = 1.2, satisfaction = 8; }
        }

        public static class FRESH { public const string product = "raw_food"; public const double demandPerResidentHour = 0.1, baseDemandPerHour = 0.5, priceMul = 2.2, maxStock = 40; }
        public static class PACKAGING { public const double perFoodSold = 0.25, perVisitor = 0.15, max = 40, nuisanceAt = 25, nuisanceSat = -6, price = 8, minLoad = 2; }

        public static readonly int[] LINE_COLORS = { 0xe8a33c, 0x3c8ce0, 0xd0507a, 0x2fb36a, 0x9a6ad8, 0x22b0b8, 0xe0603c, 0xa8b030 };
        public static int LineColor(double num) => LINE_COLORS[(int)((Js.Max(1, num) - 1) % LINE_COLORS.Length)];
    }
}
