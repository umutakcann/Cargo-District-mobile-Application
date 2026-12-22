using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CargoDistrict.Sim
{
    // src/sim/types.ts — oyun durumu. Alan adları JSON'da TS ile aynıdır (camelCase); kayıt dosyaları iki sürüm arasında taşınabilir.
    // Birleşim türleri ('farm' | 'market' ...) TS'deki gibi dizgedir. Tüm sayılar double (JS number).

    public class Point
    {
        public double X, Y;
        public Point() { }
        public Point(double x, double y) { X = x; Y = y; }
        public Point Clone() => new Point(X, Y);
    }

    /// <summary>Yerelleştirilebilir mesaj: k anahtarı, p parametreleri (dizge, sayı ya da iç içe Msg).</summary>
    public class Msg
    {
        public string K;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public JsMap<object> P;
        public static Msg Of(string k, params (string key, object value)[] p)
        {
            var m = new Msg { K = k };
            if (p != null && p.Length > 0) { m.P = new JsMap<object>(); foreach (var (key, value) in p) m.P[key] = value; }
            return m;
        }
    }

    public class Parcel
    {
        public double Id, X0, Y0, X1, Y1, Gx, Gy; public bool Corner; public double UnlockLevel;
        public bool Coastal, Industrial, Airport, Starter;
    }

    public class Box { public double X0, Y0, X1, Y1; }

    public class BridgeSite { public double X, Y; public Point Access; }

    /// <summary>Statik, tohumdan yeniden üretilebilen harita (kayda yazılmaz).</summary>
    public class MapData
    {
        public double Seed; public int Size;
        public string[] Tiles;
        public List<DecorItem> Decor = new List<DecorItem>();
        public List<Block> Blocks = new List<Block>();
        public byte[] RoadKind, BaseRoad;
        public string[] BaseTiles;
        public double RoadsVersion;
        public byte[] Blocked;
        public List<Parcel> Parcels = new List<Parcel>();
        public short[] ParcelOf;
        public Box City;
        public BridgeSite Bridge;
        public double EastX;
        public TrafficState Traffic;
        public int Layout;
    }

    public class Construction
    {
        public string Def; public double Required, Delivered; public string Phase; public double PhaseTime, Paid, StartedAt;
        public Construction Clone() => (Construction)MemberwiseClone();
    }

    public class Block { public double X0, Y0, X1, Y1; public string Zone; [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string Style; }

    public class DecorItem
    {
        public string Kind; public double X, Y, W, H, Height, Color, Rot, Lod;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public double? Variant;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public double? Color2;
    }

    public class GrowthState { public string Id; public double Delivered, Stage; }
    public class HouseDev { public double Up, Down; [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public bool? Ready; }
    public class FireState { public string Phase; public double T; public bool Covered; }
    public class SalesState { public double Units, Revenue; }

    [JsonObject(ItemNullValueHandling = NullValueHandling.Ignore)]
    public class Building
    {
        public bool? AirLink; public double? RenovationAt; public DepotWorks DepotWorks;
        public string Id; public string Kind; public Msg Name;
        public double X, Y, W, H; public Point Access; public bool Owned;
        public JsMap<double> Stock = new JsMap<double>(); public JsMap<double> Reserved = new JsMap<double>();
        public double Incoming, CapacityLevel, DockLevel;
        public List<string> DockUsers = new List<string>();
        public GrowthState Growth;
        public List<string> DockQueue = new List<string>();
        public double? Rot; public string BuiltBy; public Construction Construction;
        public double? Residents, Demand; public bool? Served, Supplied; public string District; public bool? Open;
        public double? Service; public SalesState Sales; public double? Level; public HouseDev Dev; public HouseUpgrade Upgrade;
        public double? Sat; public JsMap<string> Svc; public double? Users; public FireState Fire;
        public double? Packaging, PackagingReserved;
        [JsonIgnore] public bool IsOwnedDepot => Kind == "depot" && Owned;
    }

    public class DistrictState
    {
        public double Fresh, Fun, Gastro, Tour; public string Identity; public string Pending; public double Hold; public List<string> Rewarded = new List<string>();
    }

    public class BackLoad { public string Kind = "packaging"; public string FromId; public double Amount; public bool Loaded; public string LineId; }

    public class HouseUpgrade { public double To, Required, Delivered; public string Phase; public double PhaseTime, Paid, StartedAt; }

    [JsonObject(ItemNullValueHandling = NullValueHandling.Ignore)]
    public class DeliveryLine
    {
        public string Id; public double Num; public string SourceId, DestId, Product;
        [JsonProperty(NullValueHandling = NullValueHandling.Include)] public string VehicleId;
        public double MaxLoad, TargetStock, MinLoad; public bool Active; public string Status; public double Trips, Moved;
        public bool? Backhaul; public double? BackTrips, BackUnits, BackIncome; public Msg BackSkip;
        /// <summary>3.44 S2: son 7 günün hat defteri.</summary>
        public List<LineDay> Journal; public double? Unsold;
    }

    /// <summary>types.ts LineDay (3.44): hat başına günlük sefer/bekleme/maliyet/gelir.</summary>
    [JsonObject(ItemNullValueHandling = NullValueHandling.Ignore)]
    public class LineDay { public double? ActiveSeconds; public double Day, Trips, Idle, Cost, Income; }

    public class ChapterState { public string Id; public List<string> Claimed = new List<string>(); public List<string> Flags = new List<string>(); public bool Completed; }

    public class Pose { public double X, Y, Heading; public Pose Clone() => (Pose)MemberwiseClone(); }

    [JsonObject(ItemNullValueHandling = NullValueHandling.Ignore)]
    public class Vehicle
    {
        public string Id; public double Num; public string Type; public string HomeDepotId; public double Cargo;
        [JsonProperty(NullValueHandling = NullValueHandling.Include)] public string CargoProduct;
        [JsonProperty(NullValueHandling = NullValueHandling.Include)] public string ContractId;
        public string State;
        [JsonProperty(NullValueHandling = NullValueHandling.Include)] public string TargetBuildingId;
        public List<Point> Path = new List<Point>(); public double PathIndex, SegProgress;
        public Pose Pos = new Pose(); public Pose PrevPos = new Pose();
        public double ActionTimer, ActionTotal, ActionAmount; public bool WaitingForDock; public double Distance, Income, Expense;
        [JsonProperty(NullValueHandling = NullValueHandling.Include)] public Msg NoRoute;
        [JsonProperty(NullValueHandling = NullValueHandling.Include)] public string LastContractId;
        public string Resume; public string LineId; public BackLoad Back; public double? ReadyAt;
    }

    public class ContractEstimate { public double Cost, Profit, Trips; public string VehicleType; }

    [JsonObject(ItemNullValueHandling = NullValueHandling.Ignore)]
    public class Contract
    {
        public string Id, Kind, SourceId, DestId, Product; public double Quantity, Payment, Penalty, DurationHours, CreatedAt;
        /// <summary>İç sevkiyatlarda +Infinity; JSON'da null (JSON.stringify ile aynı).</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Include)] public double ExpiresAt;
        [JsonProperty(NullValueHandling = NullValueHandling.Include)] public double? AcceptedAt;
        [JsonProperty(NullValueHandling = NullValueHandling.Include)] public double? Deadline;
        public string Status;
        [JsonProperty(NullValueHandling = NullValueHandling.Include)] public string VehicleId;
        public double ReservedRemaining, Loaded, Delivered; public bool Paid; public double RouteTiles;
        [JsonProperty(NullValueHandling = NullValueHandling.Include)] public ContractEstimate Estimate;
        public double ActualCost, ActualRevenue, Liquidated;
        [JsonProperty(NullValueHandling = NullValueHandling.Include)] public double? FinishedAt;
        public bool Warned, Early; public double? ParHours; public bool SponsorClaimed; public double XpGained;
        public bool? Internal, DepotWorkSupply; public string LineId, ResidentId;
        public Contract Clone() => (Contract)MemberwiseClone();
    }

    public class DayStats
    {
        public double Income, Expense; public JsMap<double> ByCategory = new JsMap<double>();
        public double Deliveries, Early, Failed, BusyVehicleTime, TotalVehicleTime;
    }

    public class TopItem { public string Cat; public double Amount; }

    [JsonObject(ItemNullValueHandling = NullValueHandling.Ignore)]
    public class DaySummary
    {
        public double Day, Income, Expense, Net, Deliveries, Early, Failed;
        [JsonProperty(NullValueHandling = NullValueHandling.Include)] public double? Utilization;
        public double Vehicles; public List<TopItem> Top; public string Tip;
    }

    public class GameNotification { public double Id; public string Kind; public Msg Text; public string Key; public double Time; }
    public class MoneyEvent { public double Id, Amount, X, Y; }

    /// <summary>Oyun katmanının tepki verdiği olay. TS'deki ayrışık birleşim: Type + serbest alanlar.</summary>
    public class GameEvent
    {
        public string Type; public JsMap<object> Data = new JsMap<object>();
        public GameEvent(string type, params (string key, object value)[] data) { Type = type; foreach (var (k, v) in data) Data[k] = v; }
        public object this[string k] => Data.Get(k);
    }

    [JsonObject(ItemNullValueHandling = NullValueHandling.Ignore)]
    public class TutorialState { public double Step; public bool Active, Completed; public bool? Offered; }

    [JsonObject(ItemNullValueHandling = NullValueHandling.Ignore)]
    public class Progress
    {
        public double Xp, Level, TotalDeliveries, EarlyDeliveries, FailedContracts, ProfitStreak, BestDayProfit, BestUtilization;
        public List<string> ServedCustomers = new List<string>(); public double UpgradesBought, RefreshesToday;
        public List<string> ClaimedRewards = new List<string>();
        [JsonProperty(NullValueHandling = NullValueHandling.Include)] public double? FirstDeliveryAt;
        public double? FirstRoadAt;
    }

    public class LandState { public List<double> Owned = new List<double>(); [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public JsMap<CitySnap> Since; }
    public class RoadEdit { public double I, K; }
    public class FreePlayState { public List<string> Claimed = new List<string>(); }

    [JsonObject(ItemNullValueHandling = NullValueHandling.Ignore)]
    public class GameState
    {
        public LogisticsState Logistics; public PortState Port; public List<FieldPlot> Fields;
        public double Version, Seed; public double? Layout; public double Time, Day, Cash, Reputation;
        public List<Building> Buildings = new List<Building>(); public List<Vehicle> Vehicles = new List<Vehicle>(); public List<Contract> Contracts = new List<Contract>();
        public double NextId, NextContractGen; public DayStats Today = new DayStats(), Yesterday = new DayStats();
        [JsonProperty(NullValueHandling = NullValueHandling.Include)] public DaySummary LastSummary;
        public double NegativeDays; public bool Bankrupt; public JsMap<bool> Goals = new JsMap<bool>(); public double CompletedContracts;
        public Progress Progress = new Progress(); public TutorialState Tutorial = new TutorialState(); public double RngState;
        public LandState Land = new LandState(); public List<RoadEdit> RoadEdits = new List<RoadEdit>(); public TutorialState BuildTutorial = new TutorialState();
        public bool? SmallStart; public List<DeliveryLine> Lines = new List<DeliveryLine>(); public ChapterState Chapter; public string Bridge = "none";
        public ChapterState Chapter2; public double LastFireAt; public JsMap<DistrictState> Districts = new JsMap<DistrictState>();
        public FreePlayState FreePlay = new FreePlayState(); public VentureState Ventures; public CityLooks Looks = new CityLooks();
        public OfflineState Offline; public OrdersState Orders; public LoanState Loan; public ResidentsState Residents; public CityEdits CityEdits;
        /// <summary>3.44 (v16): 'expert' | 'relaxed' (Rahat mod).</summary>
        public string Difficulty;
        /// <summary>3.44 S3: JSON.stringify([src,dst,product]) → tekrar sayısı (≤3; 4 = öneri gösterildi).</summary>
        public JsMap<double> RouteCounts;
        /// <summary>3.43 peyzaj: işaretli 1 tabanlı hücre dizinleri (+ su ekler, - nehir hücresini doldurur).</summary>
        public List<double> Terrain;
    }

    public class CityLooks
    {
        public JsMap<string> Buildings = new JsMap<string>(); public JsMap<string> Vehicles = new JsMap<string>();
        public List<PlacedDecor> Decor = new List<PlacedDecor>(); public JsMap<string> Defaults = new JsMap<string>();
    }
    public class PlacedDecor { public string Id, Item; public double X, Y, Rot; }

    public class SimEvents
    {
        public List<GameNotification> Notifications = new List<GameNotification>();
        public List<MoneyEvent> Money = new List<MoneyEvent>();
        public List<GameEvent> Game = new List<GameEvent>();
    }
}
