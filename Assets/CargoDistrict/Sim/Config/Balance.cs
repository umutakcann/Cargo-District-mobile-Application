using System.Collections.Generic;

namespace CargoDistrict.Sim
{
    // src/config/balance.ts — tüm denge değerleri tek yerde. Simülasyon süresi saniye cinsindendir (sim-saniye).
    // 1× hızda 1 gerçek saniye = 1 sim-saniye = 2 oyun dakikası. Kimlikler TS ile aynı dizgeler (kayıt uyumu).

    public class ProductDef { public double UnitValue; public string Color; }
    public class VehicleTypeDef { public string Id; public double Capacity, Speed, Price, CostPerTile, DailyCost, UnlockLevel; }
    public class DepotLevel { public double Storage, FleetSlots; }
    public class DepotDockLevel { public double Docks, Rate; }
    public class ContractTier { public double MinRep; public double[] Qty; }
    public class ContractKindDef { public double PayMul, PenaltyRatio, TimeMul, Chance, UnlockLevel, XpMul; }
    public class BusinessDef
    {
        public string Kind; public double W, H; public string Produces; public double? ProductionPerHour; public string Consumes; public double? ConsumptionPerHour;
        public double MaxStock; public double? UnlockLevel; public bool Premium;
    }
    public class GoalDef { public string Id; public double Reward, Xp; public string Category; public double? Target; }
    public class GrowthDef
    {
        public string Id; public string Product; public double Target, RateMul, StockMul, QtyMul, PayMul, WeightMul; public double? DepotStorage, FleetSlots;
    }
    public class OrderKindDef { public double[] Target; public double Money, Xp, UnlockLevel; }

    public static class Products
    {
        public const string RawFood = "raw_food", ProcessedFood = "processed_food", Goods = "goods", Materials = "materials";
        public static readonly string[] All = { RawFood, ProcessedFood, Goods, Materials };
    }

    public static class Balance
    {
        public const double SIM_DT = 0.1;
        public const double GAME_MINUTES_PER_SIM_SECOND = 2;
        public const double SIM_SECONDS_PER_GAME_HOUR = 60 / GAME_MINUTES_PER_SIM_SECOND; // 30
        public const double SIM_SECONDS_PER_DAY = 24 * SIM_SECONDS_PER_GAME_HOUR; // 720
        public const double START_HOUR = 6;
        public const int MAP_SIZE = 72;
        public const int CITY_SIZE = 48;
        public const int CITY_OFFSET = 12;
        public const double DEFAULT_SEED = 20261008;

        public static readonly Dictionary<string, ProductDef> PRODUCTS = new Dictionary<string, ProductDef>
        {
            ["raw_food"] = new ProductDef { UnitValue = 6, Color = "#7fb04a" },
            ["processed_food"] = new ProductDef { UnitValue = 10, Color = "#e0a23a" },
            ["goods"] = new ProductDef { UnitValue = 14, Color = "#4f8fd6" },
            ["materials"] = new ProductDef { UnitValue = 12, Color = "#c08a55" },
        };

        public static readonly Dictionary<string, double> VEHICLE_DELIVERY_SEC = new Dictionary<string, double> { ["van"] = 15, ["medium"] = 40, ["truck"] = 90 };

        public static readonly Dictionary<string, VehicleTypeDef> VEHICLE_TYPES = new Dictionary<string, VehicleTypeDef>
        {
            ["van"] = new VehicleTypeDef { Id = "van", Capacity = 10, Speed = 2.4, Price = 4000, CostPerTile = 0.6, DailyCost = 150, UnlockLevel = 1 },
            ["medium"] = new VehicleTypeDef { Id = "medium", Capacity = 25, Speed = 1.8, Price = 9500, CostPerTile = 1.8, DailyCost = 280, UnlockLevel = 2 },
            ["truck"] = new VehicleTypeDef { Id = "truck", Capacity = 50, Speed = 1.35, Price = 19000, CostPerTile = 3.4, DailyCost = 500, UnlockLevel = 5 },
        };
        public static readonly string[] VEHICLE_IDS = { "van", "medium", "truck" };

        public const double VEHICLE_RESALE_RATIO = 0.6;

        public static class LOADING { public const double baseTime = 1.5, businessRate = 3; }

        public static class DEPOT
        {
            public const double buildCost = 7000, buildUnlockLevel = 3, dailyCost = 200, value = 5000;
            public static readonly (double w, double h) footprint = (2, 2);
            public static readonly DepotLevel[] capacityLevels = { new DepotLevel { Storage = 60, FleetSlots = 4 }, new DepotLevel { Storage = 120, FleetSlots = 6 }, new DepotLevel { Storage = 200, FleetSlots = 9 } };
            public static readonly double[] capacityUpgradeCost = { 0, 5000, 9000 };
            public static readonly DepotDockLevel[] dockLevels = { new DepotDockLevel { Docks = 1, Rate = 2.5 }, new DepotDockLevel { Docks = 2, Rate = 3.5 }, new DepotDockLevel { Docks = 3, Rate = 5 } };
            public static readonly double[] dockUpgradeCost = { 0, 3500, 7500 };
            public static readonly double[] upgradeUnlockLevel = { 1, 1, 4 };
        }

        public static class ECONOMY { public const double startCash = 8000, startReputation = 50, bankruptDaysAllowed = 2, companyValueGoal = 45000; }

        public static class CITY_DEMAND { public const double baseOpen = 2, residentsPerOpen = 30, maxOpen = 10, baseInterval = 60, intervalPerResident = 0.16, minInterval = 14; }

        public static class CONTRACTS
        {
            public const double maxOpen = 6, generateInterval = 25, openLifetimeHours = 8, ratePerUnitTile = 0.42, flatPerUnit = 3, payVariance = 0.3, repPayRange = 0.25,
                lowRepGenMul = 2, lowRep = 30, penaltyRatio = 0.6, repGain = 2, repLoss = 12, onTimeBonusRatio = 0.15, earlyParMul = 0.95, earlyRatio = 0.4,
                hoursPerTrip = 1.4, minHours = 3, bulkMinQty = 50, premiumCustomerMul = 1.25;
            public static readonly ContractTier[] tiers =
            {
                new ContractTier { MinRep = 0, Qty = new double[] { 10, 20 } }, new ContractTier { MinRep = 55, Qty = new double[] { 20, 45 } },
                new ContractTier { MinRep = 65, Qty = new double[] { 40, 90 } }, new ContractTier { MinRep = 78, Qty = new double[] { 80, 160 } },
            };
            public static readonly Dictionary<string, ContractKindDef> kinds = new Dictionary<string, ContractKindDef>
            {
                ["standard"] = new ContractKindDef { PayMul = 1, PenaltyRatio = 0.6, TimeMul = 1.5, Chance = 1, UnlockLevel = 1, XpMul = 1 },
                ["express"] = new ContractKindDef { PayMul = 1.7, PenaltyRatio = 0.85, TimeMul = 1.05, Chance = 0.25, UnlockLevel = 3, XpMul = 1.5 },
                ["bulk"] = new ContractKindDef { PayMul = 0.9, PenaltyRatio = 0.5, TimeMul = 1.8, Chance = 0.18, UnlockLevel = 5, XpMul = 1.3 },
            };
        }

        public static class REWARDS { public const double sponsorRatio = 0.4, sponsorCap = 2500, sponsorWindowHours = 12, refreshPerDay = 3; }

        public static readonly Dictionary<string, BusinessDef> BUSINESS_DEFS = new Dictionary<string, BusinessDef>
        {
            ["farm"] = new BusinessDef { Kind = "farm", W = 4, H = 4, Produces = "raw_food", ProductionPerHour = 14, MaxStock = 140 },
            ["processor"] = new BusinessDef { Kind = "processor", W = 3, H = 3, Produces = "processed_food", ProductionPerHour = 12, Consumes = "raw_food", ConsumptionPerHour = 12, MaxStock = 120 },
            ["factory"] = new BusinessDef { Kind = "factory", W = 3, H = 3, Produces = "goods", ProductionPerHour = 12, MaxStock = 140, UnlockLevel = 2 },
            ["market"] = new BusinessDef { Kind = "market", W = 2, H = 2, Consumes = "processed_food", ConsumptionPerHour = 4, MaxStock = 80 },
            ["mall"] = new BusinessDef { Kind = "mall", W = 4, H = 3, Consumes = "goods", ConsumptionPerHour = 6, MaxStock = 160, UnlockLevel = 3 },
            ["hotel"] = new BusinessDef { Kind = "hotel", W = 3, H = 2, Consumes = "processed_food", ConsumptionPerHour = 6, MaxStock = 90, UnlockLevel = 4, Premium = true },
            ["depot"] = new BusinessDef { Kind = "depot", W = 2, H = 2, MaxStock = 60 },
            ["materials"] = new BusinessDef { Kind = "materials", W = 3, H = 3, Produces = "materials", ProductionPerHour = 10, MaxStock = 140 },
            ["house"] = new BusinessDef { Kind = "house", W = 2, H = 2, MaxStock = 0 },
            ["site"] = new BusinessDef { Kind = "site", W = 2, H = 2, MaxStock = 999 },
            ["bridge"] = new BusinessDef { Kind = "bridge", W = 1, H = 1, MaxStock = 0 },
            ["park"] = new BusinessDef { Kind = "park", W = 2, H = 2, MaxStock = 0 },
            ["school"] = new BusinessDef { Kind = "school", W = 3, H = 2, MaxStock = 0 },
            ["clinic"] = new BusinessDef { Kind = "clinic", W = 2, H = 2, MaxStock = 0 },
            ["fire"] = new BusinessDef { Kind = "fire", W = 2, H = 2, MaxStock = 0 },
            ["police"] = new BusinessDef { Kind = "police", W = 2, H = 2, MaxStock = 0 },
            ["fun"] = new BusinessDef { Kind = "fun", W = 3, H = 2, Consumes = "goods", MaxStock = 60 },
            ["plaza"] = new BusinessDef { Kind = "plaza", W = 2, H = 2, MaxStock = 0 },
        };

        public static readonly double[] LEVEL_XP = { 0, 300, 850, 1650, 2800, 4400, 6500, 9100, 12300, 16000 };
        public static readonly int MAX_LEVEL = LEVEL_XP.Length;
        public static class XP { public const double deliveryBase = 10, perUnit = 0.5, earlyMul = 1.5; }

        public static readonly Dictionary<int, string[]> LEVEL_UNLOCKS = new Dictionary<int, string[]>
        {
            [2] = new[] { "vehicle.medium" }, [3] = new[] { "depot.build", "contract.express" }, [4] = new[] { "customer.hotel", "upgrade.level3" }, [5] = new[] { "vehicle.truck", "contract.bulk" },
        };

        public static readonly string[] GOAL_IDS = { "first_delivery", "first_upgrade", "five_contracts", "first_medium", "early_10", "efficient_day", "profit_day", "second_depot", "hotel_delivery", "serve_region", "profit_streak", "company_value" };
        public static readonly GoalDef[] GOALS =
        {
            new GoalDef { Id = "first_delivery", Reward = 500, Xp = 50, Category = "start" },
            new GoalDef { Id = "first_upgrade", Reward = 800, Xp = 40, Category = "start" },
            new GoalDef { Id = "five_contracts", Reward = 1500, Xp = 80, Category = "delivery", Target = 5 },
            new GoalDef { Id = "first_medium", Reward = 1000, Xp = 60, Category = "fleet" },
            new GoalDef { Id = "early_10", Reward = 2000, Xp = 120, Category = "delivery", Target = 10 },
            new GoalDef { Id = "efficient_day", Reward = 1500, Xp = 100, Category = "fleet", Target = 0.6 },
            new GoalDef { Id = "profit_day", Reward = 1500, Xp = 100, Category = "profit", Target = 3000 },
            new GoalDef { Id = "second_depot", Reward = 2000, Xp = 120, Category = "growth" },
            new GoalDef { Id = "hotel_delivery", Reward = 1500, Xp = 100, Category = "region" },
            new GoalDef { Id = "serve_region", Reward = 3000, Xp = 200, Category = "region" },
            new GoalDef { Id = "profit_streak", Reward = 3000, Xp = 200, Category = "profit", Target = 3 },
            new GoalDef { Id = "company_value", Reward = 5000, Xp = 300, Category = "growth", Target = ECONOMY.companyValueGoal },
        };

        public static readonly Dictionary<string, GrowthDef> GROWTH = new Dictionary<string, GrowthDef>
        {
            ["market"] = new GrowthDef { Id = "market", Product = "processed_food", Target = 50, RateMul = 1.8, StockMul = 1.6, QtyMul = 1.5, PayMul = 1.12, WeightMul = 1.5 },
            ["workshop"] = new GrowthDef { Id = "workshop", Product = "raw_food", Target = 80, RateMul = 1.6, StockMul = 1.5, QtyMul = 1.4, PayMul = 1.05, WeightMul = 1.3 },
            ["hub"] = new GrowthDef { Id = "hub", Product = "any", Target = 200, RateMul = 1, StockMul = 1, QtyMul = 1, PayMul = 1, WeightMul = 1, DepotStorage = 80, FleetSlots = 2 },
        };

        public static class OFFLINE { public const double minMinutes = 10, capHours = 8, dayShare = 0.25, emaWeight = 0.5, adMul = 2; }

        public static class ORDERS
        {
            public const double perDay = 3, levelMul = 0.15, allBonus = 800, streakStep = 200, streakMax = 7;
            public static readonly string[] kindIds = { "deliver", "early", "line_trips", "sales", "express" };
            public static readonly Dictionary<string, OrderKindDef> kinds = new Dictionary<string, OrderKindDef>
            {
                ["deliver"] = new OrderKindDef { Target = new double[] { 3, 6 }, Money = 600, Xp = 40, UnlockLevel = 1 },
                ["early"] = new OrderKindDef { Target = new double[] { 2, 3 }, Money = 700, Xp = 50, UnlockLevel = 1 },
                ["line_trips"] = new OrderKindDef { Target = new double[] { 4, 8 }, Money = 600, Xp = 40, UnlockLevel = 1 },
                ["sales"] = new OrderKindDef { Target = new double[] { 800, 0 }, Money = 700, Xp = 50, UnlockLevel = 1 },
                ["express"] = new OrderKindDef { Target = new double[] { 1, 2 }, Money = 900, Xp = 60, UnlockLevel = 3 },
            };
        }

        public static class LOAN
        {
            public const double minLimit = 5000, assetRatio = 0.5, maxLimit = 40000, feeRatio = 0.1, installmentDays = 8, rescueBuffer = 2000, rescueFee = 0.2, hardCapMul = 1.5;
            public static readonly double[] options = { 0.25, 0.5, 1 };
        }
    }
}
