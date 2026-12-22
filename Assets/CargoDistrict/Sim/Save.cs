using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using static CargoDistrict.Sim.Balance;

namespace CargoDistrict.Sim
{
    public class LoadResult
    {
        public bool Ok; public string Error; // parse | unknown | version | checksum | corrupt
        public Sim Sim; public string SavedAt; public int? MigratedFrom; public List<string> Repairs = new List<string>();
        public static LoadResult Fail(string e) => new LoadResult { Error = e };
    }

    /// <summary>
    /// src/sim/save.ts — kayıt zarfı { version, savedAt, checksum, state }. Web ve Unity kayıtları aynı biçimdedir.
    /// Eski sürüm geçişleri (v1→v15) TS'deki gibi biçimlenmemiş JSON üzerinde yapılır, sonra türlü duruma çevrilir.
    /// </summary>
    public static class Save
    {
        /// <summary>FNV-1a 32 bit (UTF-16 kod birimleri üzerinde, JS charCodeAt ile aynı). Güvenlik amaçlı değildir.</summary>
        public static string Checksum(string text)
        {
            uint h = 0x811c9dc5;
            foreach (var ch in text) { h ^= ch; h = unchecked(h * 0x01000193); }
            return h.ToString("x8");
        }

        public static string StateJson(GameState s) => SimJson.Serialize(s);

        public static string Serialize(Sim sim, DateTime? now = null)
        {
            var stateJson = StateJson(sim.State);
            var at = (now ?? DateTime.UtcNow).ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
            return "{\"version\":" + Sim.SAVE_VERSION + ",\"savedAt\":" + JsonConvert.ToString(at) + ",\"checksum\":\"" + Checksum(stateJson) + "\",\"state\":" + stateJson + "}";
        }

        public static string PeekSavedAt(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            try { return (JToken.Parse(json) as JObject)?["savedAt"]?.Value<string>(); } catch { return null; }
        }

        /// <summary>Özet, durumun JSON.stringify çıktısı üzerinden hesaplanır. serialize ile yazılmış dosyada bu, ham "state" metnidir.</summary>
        static string RawStateText(string json, JToken state)
        {
            var i = json.IndexOf("\"checksum\":", StringComparison.Ordinal);
            var j = i < 0 ? -1 : json.IndexOf("\"state\":", i, StringComparison.Ordinal);
            var end = json.LastIndexOf('}');
            if (j >= 0 && end > j)
            {
                var raw = json.Substring(j + 8, end - j - 8);
                try { if (JToken.DeepEquals(JToken.Parse(raw), state)) return raw; } catch { }
            }
            return state.ToString(Formatting.None);
        }

        public static LoadResult Deserialize(string json)
        {
            JToken root;
            try { root = JToken.Parse(json ?? ""); } catch { return LoadResult.Fail("parse"); }
            if (!(root is JObject file) || file["version"] == null || (file["version"].Type != JTokenType.Integer && file["version"].Type != JTokenType.Float)) return LoadResult.Fail("unknown");
            var vd = file["version"].Value<double>();
            if (vd != Math.Floor(vd) || vd > Sim.SAVE_VERSION || vd < 1) return LoadResult.Fail("version");
            var version = (int)vd;
            var stateTok = file["state"];
            if (file.ContainsKey("checksum"))
            {
                var sum = file["checksum"].Type == JTokenType.String ? (string)file["checksum"] : null;
                var text = stateTok == null ? "undefined" : RawStateText(json, stateTok);
                if (Checksum(text) != sum) return LoadResult.Fail("checksum");
            }
            if (!IsStateShape(stateTok)) return LoadResult.Fail("corrupt");
            var st = (JObject)stateTok;
            if (version == 13 && Num(st["layout"]) == 5) return LoadResult.Fail("version");
            int? migratedFrom = null;
            if (version < Sim.SAVE_VERSION)
            {
                migratedFrom = version;
                try { Migrate(st, version); } catch { return LoadResult.Fail("corrupt"); }
            }
            // 3.44 routeCounts: yalnız 1…4 arası tam sayılar, son 512 kayıt (TS: Object.entries(...).filter(...).slice(-512))
            if (version < 16) { st["version"] = 16; st["difficulty"] = "expert"; st["routeCounts"] = new JObject(); }
            {
                var rc = new JObject();
                if (st["routeCounts"] is JObject src)
                {
                    var keep = src.Properties().Where(p => (p.Value.Type == JTokenType.Integer || p.Value.Type == JTokenType.Float) && p.Value.Value<double>() == Math.Floor(p.Value.Value<double>()) && p.Value.Value<double>() > 0 && p.Value.Value<double>() <= 4).ToList();
                    foreach (var p in keep.Skip(Math.Max(0, keep.Count - 512))) rc[p.Name] = p.Value;
                }
                st["routeCounts"] = rc;
            }
            GameState state;
            try { state = st.ToObject<GameState>(SimJson.Serializer); } catch { return LoadResult.Fail("corrupt"); }
            foreach (var v in state.Vehicles) if (v.Path == null || v.Path.Count == 0) return LoadResult.Fail("corrupt");

            var lay = state.Layout ?? 0;
            state.Layout = lay == 6 ? 6 : lay == 5 ? 5 : lay == 4 ? 4 : lay == 3 ? 3 : lay == 2 ? 2 : 1;
            var (map, _) = World.Generate(state.Seed, (int)state.Layout.Value);
            state.Land ??= new LandState();
            state.Land.Owned ??= new List<double>();
            state.Land.Since = Neighborhood.SanitizeSince(state.Land.Since);
            state.RoadEdits = (state.RoadEdits ?? new List<RoadEdit>()).Where(e => e != null && e.I == Math.Floor(e.I) && (e.K == 0 || e.K == 1 || e.K == 2)).ToList();
            state.BuildTutorial ??= new TutorialState();
            state.Lines ??= new List<DeliveryLine>();
            if (state.Difficulty != "relaxed") state.Difficulty = "expert";
            foreach (var l in state.Lines)
            {
                if (l.Unsold == null || double.IsNaN(l.Unsold.Value) || double.IsInfinity(l.Unsold.Value) || l.Unsold < 0) l.Unsold = 0;
                bool ok(double x) => !double.IsNaN(x) && !double.IsInfinity(x) && x >= 0;
                var j = (l.Journal ?? new List<LineDay>()).Where(r => r != null && r.Day == Math.Floor(r.Day) && !double.IsInfinity(r.Day) && r.Day <= state.Day && r.Day > state.Day - 7
                    && ok(r.Cost) && ok(r.Income) && ok(r.Trips) && ok(r.Idle) && ok(r.ActiveSeconds ?? 0)).ToList();
                l.Journal = j.Count > 7 ? j.GetRange(j.Count - 7, 7) : j;
            }
            state.Chapter ??= new ChapterState { Id = "ch1" };
            state.Bridge ??= "none";
            state.Chapter2 ??= new ChapterState { Id = "ch2" };
            if (double.IsNaN(state.LastFireAt) || double.IsInfinity(state.LastFireAt)) state.LastFireAt = 0;
            var districts = Identity.EmptyDistricts();
            if (state.Districts != null) foreach (var kv in state.Districts) districts[kv.Key] = kv.Value;
            foreach (var k in new[] { "west", "east" }) if (districts.Get(k, null) == null) districts[k] = Identity.EmptyDistrict();
            state.Districts = districts;
            foreach (var b in state.Buildings) if (b.Kind == "house") { b.Level ??= 1; b.Dev ??= new HouseDev(); }
            state.FreePlay = new FreePlayState { Claimed = (state.FreePlay?.Claimed ?? new List<string>()).Where(x => x != null).Distinct().ToList() };
            if (!Ventures.Valid(state.Ventures)) return LoadResult.Fail("corrupt");
            state.Looks = Looks.Sanitize(state.Looks, state);
            if (state.Progress != null && !double.IsNaN(state.Progress.Level) && !double.IsInfinity(state.Progress.Level))
            {
                var lv = Math.Max(1, Math.Min(MAX_LEVEL, Math.Floor(state.Progress.Level)));
                state.Progress.Level = lv;
                var xp = double.IsNaN(state.Progress.Xp) || double.IsInfinity(state.Progress.Xp) ? 0 : state.Progress.Xp;
                state.Progress.Xp = Math.Max(xp, LEVEL_XP[(int)lv - 1]);
            }
            state.Offline = Offline.Sanitize(state.Offline);
            state.Orders = Orders.Sanitize(state.Orders);
            state.Loan = Loan.Sanitize(state.Loan);
            state.Residents = Residents.Sanitize(state.Residents);
            state.CityEdits = CityEditsOps.Sanitize(state.CityEdits);
            if (state.Chapter.Flags.Contains("meadow342")) World.OpenMeadow(map, state.Buildings);
            World.ApplyRoadEdits(map, state.RoadEdits);
            if (!state.Buildings.All(DepotWorksOps.Valid)) return LoadResult.Fail("corrupt");
            var repairs = Repair(state);
            Logistics.Normalize(state);
            Port.Sanitize(state);
            Fields.Sanitize(state);
            Growth.Ensure(state.Buildings);
            var sim = new Sim(state, map);
            if (state.Terrain != null)
            {
                var saved = state.Terrain; state.Terrain = null;
                if (!Landscape.RestoreTerrain(sim, saved))
                {
                    if (World.SceneLayout == null) return LoadResult.Fail("corrupt");
                    repairs.Add("terrain: scene layout changed"); // Unity: dere sahnede değiştirildi, eski peyzaj artık uymuyor
                }
            }
            return new LoadResult { Ok = true, Sim = sim, SavedAt = file["savedAt"]?.Type == JTokenType.String ? (string)file["savedAt"] : "", MigratedFrom = migratedFrom, Repairs = repairs };
        }

        static double Num(JToken t) => t != null && (t.Type == JTokenType.Integer || t.Type == JTokenType.Float) ? t.Value<double>() : double.NaN;
        static bool IsStateShape(JToken t)
        {
            if (!(t is JObject x)) return false;
            var cash = Num(x["cash"]);
            return !double.IsNaN(Num(x["seed"])) && !double.IsNaN(Num(x["time"])) && !double.IsNaN(cash) && !double.IsInfinity(cash)
                && x["buildings"] is JArray && x["vehicles"] is JArray && x["contracts"] is JArray && Truthy(x["goals"]) && Truthy(x["tutorial"]);
        }
        static bool Truthy(JToken t) => t != null && t.Type != JTokenType.Null && t.Type != JTokenType.Undefined && !(t.Type == JTokenType.Boolean && !(bool)t)
            && !(t.Type == JTokenType.String && (string)t == "") && !((t.Type == JTokenType.Integer || t.Type == JTokenType.Float) && (Num(t) == 0 || double.IsNaN(Num(t))));

        // ------------------------------------------------------------------ geçişler

        static readonly Dictionary<string, string> V1_PLACE_NAMES = new Dictionary<string, string>
        {
            ["Yeşilova Çiftliği"] = "place.farm", ["Akdere Gıda İşleme"] = "place.processor", ["Demirhan Fabrikası"] = "place.factory",
            ["Liman AVM"] = "place.mall", ["Köşe Market"] = "place.market1", ["Mahalle Market"] = "place.market2", ["Merkez Depo"] = "place.depotMain",
        };

        static JObject Tok(Building b) => (JObject)SimJson.ToToken(b);
        static JObject MsgTok(string k, string key = null, JToken val = null)
        {
            var o = new JObject { ["k"] = k };
            if (key != null) o["p"] = new JObject { [key] = val };
            return o;
        }
        static IEnumerable<JObject> Objs(JToken arr) => arr is JArray a ? a.OfType<JObject>() : Enumerable.Empty<JObject>();
        static void Shift(JObject b, double d)
        {
            b["x"] = Num(b["x"]) + d; b["y"] = Num(b["y"]) + d;
            var a = (JObject)b["access"]; b["access"] = new JObject { ["x"] = Num(a["x"]) + d, ["y"] = Num(a["y"]) + d };
        }
        static void ShiftPt(JToken p, double d) { if (p is JObject o) { o["x"] = Num(o["x"]) + d; o["y"] = Num(o["y"]) + d; } }
        static void SetDefault(JObject o, string k, JToken v) { if (o[k] == null || o[k].Type == JTokenType.Null) o[k] = v; }

        /// <summary>v1…v14 → v15. Girdi nesnesini yerinde değiştirir (TS migrate ile aynı adımlar).</summary>
        public static void Migrate(JObject s, int from)
        {
            var buildings = (JArray)s["buildings"]; var vehicles = (JArray)s["vehicles"]; var contracts = (JArray)s["contracts"];
            var seed = Num(s["seed"]);
            if (from < 2)
            {
                foreach (var b in Objs(buildings))
                {
                    if (b["name"]?.Type == JTokenType.String)
                    {
                        var name = (string)b["name"];
                        var m = Regex.Match(name, @"^Depo (\d+)$");
                        b["name"] = V1_PLACE_NAMES.TryGetValue(name, out var known) ? MsgTok(known)
                            : m.Success ? MsgTok("place.depotN", "n", double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)) : MsgTok("place.custom", "name", name);
                    }
                }
                if (!Objs(buildings).Any(b => (string)b["kind"] == "hotel"))
                {
                    var fresh = World.Generate(seed).buildings.FirstOrDefault(b => b.Kind == "hotel");
                    if (fresh != null) { var t = Tok(fresh); t["id"] = "bh1"; Shift(t, -CITY_OFFSET); buildings.Add(t); }
                }
                foreach (var v in Objs(vehicles))
                {
                    if (v["num"] == null || (v["num"].Type != JTokenType.Integer && v["num"].Type != JTokenType.Float))
                    {
                        var m = Regex.Match(v["name"]?.Type == JTokenType.String ? (string)v["name"] : v["name"] == null || v["name"].Type == JTokenType.Null ? "" : v["name"].ToString(), @"(\d+)\s*$");
                        v["num"] = m.Success ? double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 1;
                    }
                    v.Remove("name"); v["noRoute"] = null; v.Remove("noRouteReason");
                    SetDefault(v, "lastContractId", JValue.CreateNull());
                }
                foreach (var c in Objs(contracts))
                {
                    SetDefault(c, "kind", "standard"); SetDefault(c, "early", false); SetDefault(c, "sponsorClaimed", false); SetDefault(c, "xpGained", 0); SetDefault(c, "warned", false);
                }
                foreach (var key in new[] { "today", "yesterday" })
                {
                    var d = (JObject)SimJson.ToToken(Sim.EmptyDay());
                    if (s[key] is JObject old) foreach (var p in old.Properties()) d[p.Name] = p.Value;
                    s[key] = d;
                }
                SetDefault(s, "lastSummary", JValue.CreateNull());
                var goals = new JObject(); var g0 = s["goals"] as JObject;
                foreach (var g in GOALS) goals[g.Id] = g0 != null && Truthy(g0[g.Id]);
                s["goals"] = goals;
                var done = Num(s["completedContracts"]); if (double.IsNaN(done)) done = 0;
                var xp = done * 20 + GOALS.Where(g => (bool)goals[g.Id]).Sum(g => g.Xp);
                var level = 1; while (level < MAX_LEVEL && xp >= LEVEL_XP[level]) level++;
                var upgrades = Objs(buildings).Where(b => Truthy(b["owned"])).Sum(b => Num(b["capacityLevel"]) + Num(b["dockLevel"]));
                s["progress"] = JObject.FromObject(new
                {
                    xp, level, totalDeliveries = done, earlyDeliveries = 0, failedContracts = 0, profitStreak = 0, bestDayProfit = 0, bestUtilization = 0,
                    servedCustomers = new string[0], upgradesBought = upgrades, refreshesToday = 0, claimedRewards = new string[0], firstDeliveryAt = done > 0 ? (double?)0 : null,
                });
                s["version"] = 2;
            }
            if (from < 3)
            {
                double O = CITY_OFFSET;
                foreach (var b in Objs(buildings)) Shift(b, O);
                foreach (var v in Objs(vehicles))
                {
                    ShiftPt(v["pos"], O); ShiftPt(v["prevPos"], O);
                    if (v["path"] is JArray path) v["path"] = new JArray(path.Select(p => (JToken)new JObject { ["x"] = Num(p["x"]) + O, ["y"] = Num(p["y"]) + O }));
                }
                var world = World.Generate(seed);
                if (!Objs(buildings).Any(b => (string)b["kind"] == "materials"))
                {
                    var plant = world.buildings.FirstOrDefault(b => b.Kind == "materials");
                    if (plant != null) { var t = Tok(plant); t["id"] = "bmat1"; buildings.Add(t); }
                }
                var main = Objs(buildings).FirstOrDefault(b => (string)b["kind"] == "depot" && Truthy(b["owned"]) && (b["name"] as JObject)?["k"]?.ToString() == "place.depotMain");
                if (main != null)
                {
                    var stock = main["stock"] as JObject ?? new JObject(); main["stock"] = stock;
                    var cur = Num(stock["materials"]); stock["materials"] = (double.IsNaN(cur) ? 0 : cur) + CityConfig.CITY.starterMaterials;
                }
                var starter = world.map.Parcels.FirstOrDefault(p => p.Starter);
                s["land"] = new JObject { ["owned"] = starter != null ? new JArray(starter.Id) : new JArray() };
                s["roadEdits"] = new JArray();
                s["buildTutorial"] = new JObject { ["step"] = 0, ["active"] = false, ["completed"] = false };
                s["version"] = 3;
            }
            if (from < 4)
            {
                var world = World.Generate(seed);
                var n = world.map.Size; var br = world.map.Bridge;
                if (!(s["roadEdits"] is JArray)) s["roadEdits"] = new JArray();
                var edits = (JArray)s["roadEdits"]; var bi = br.Y * n + br.X;
                if (!edits.OfType<JObject>().Any(e => Num(e["i"]) == bi)) edits.Add(new JObject { ["i"] = bi, ["k"] = 1 });
                foreach (var wb in world.buildings)
                {
                    if ((wb.Kind == "bridge" || wb.District == "east") && !Objs(buildings).Any(b => (string)b["id"] == wb.Id))
                    {
                        var copy = Tok(wb);
                        if (wb.Kind == "bridge") copy["open"] = true;
                        buildings.Add(copy);
                    }
                }
                s["bridge"] = "done";
                s["lines"] = new JArray();
                s["chapter"] = new JObject { ["id"] = "ch1", ["claimed"] = new JArray("bridgeSupply", "bridgeDone"), ["flags"] = new JArray("legacy"), ["completed"] = false };
                s["version"] = 4;
            }
            if (from < 5)
            {
                var world = World.Generate(seed);
                foreach (var wb in world.buildings)
                    if (wb.Kind == "plaza" && !Objs(buildings).Any(b => (string)b["id"] == wb.Id)) { var t = Tok(wb); t["stock"] = new JObject(); buildings.Add(t); }
                foreach (var b in Objs(buildings)) if ((string)b["kind"] == "house") { b["level"] = 1; b["dev"] = new JObject { ["up"] = 0, ["down"] = 0 }; }
                s["chapter2"] = new JObject { ["id"] = "ch2", ["claimed"] = new JArray(), ["flags"] = new JArray(), ["completed"] = false };
                var t0 = Num(s["time"]); s["lastFireAt"] = double.IsNaN(t0) ? 0 : t0;
                s["version"] = 5;
            }
            if (from < 6)
            {
                s["districts"] = SimJson.ToToken(Identity.EmptyDistricts());
                foreach (var l in Objs(s["lines"])) { l["backhaul"] = false; l["backTrips"] = 0; l["backUnits"] = 0; l["backIncome"] = 0; l["backSkip"] = null; }
                foreach (var b in Objs(buildings)) { b["packaging"] = 0; b["packagingReserved"] = 0; }
                foreach (var v in Objs(vehicles)) v["back"] = null;
                s["version"] = 6;
            }
            if (from < 7)
            {
                s["freePlay"] = new JObject { ["claimed"] = new JArray() };
                s["looks"] = SimJson.ToToken(Looks.Empty());
                s["version"] = 7;
            }
            if (from < 8) { s["layout"] = 1; s["version"] = 8; }
            if (from < 9) { s["logistics"] = SimJson.ToToken(Logistics.Empty()); s["version"] = 9; }
            if (from < 10) { foreach (var b in Objs(buildings)) b.Remove("depotWorks"); s["version"] = 10; }
            if (from < 11) { s["ventures"] = SimJson.ToToken(Ventures.Empty()); s["version"] = 11; }
            if (from < 12) s["version"] = 12;
            if (from == 13)
            {
                foreach (var c in Objs(contracts))
                {
                    var dh = Num(c["durationHours"]);
                    if (!Truthy(c["internal"]) && c["parHours"] == null && dh > 0) c["parHours"] = dh / (2 * CONTRACTS.earlyParMul);
                }
            }
            if (from < 14) s["version"] = 14;
            if (from < 15) s["version"] = 15;
        }

        // ------------------------------------------------------------------ onarım

        /// <summary>Tutarlılık kuralları: yükleme para, ürün veya teslimat çoğaltmaz (TS repair ile aynı sıra).</summary>
        public static List<string> Repair(GameState s)
        {
            var output = new List<string>();
            bool Active(Contract c) => c.Status == "accepted" || c.Status == "in_transit";
            foreach (var c in s.Contracts)
            {
                if (c.Delivered > c.Quantity) { c.Delivered = c.Quantity; output.Add($"delivered:{c.Id}"); }
                if (c.Paid && c.Status != "completed") { c.Status = "completed"; output.Add($"paid:{c.Id}"); }
                if (c.Status == "completed" && !c.Paid) { c.Paid = true; output.Add($"unpaid:{c.Id}"); }
                if (c.ReservedRemaining < 0 || !Active(c)) c.ReservedRemaining = Active(c) ? Math.Max(0, c.ReservedRemaining) : 0;
            }
            var ids = new HashSet<string>(s.Vehicles.Select(v => v.Id));
            foreach (var b in s.Buildings)
            {
                b.Stock ??= new JsMap<double>();
                foreach (var k in b.Stock.Keys.ToList())
                {
                    var v = b.Stock[k];
                    if (double.IsNaN(v) || double.IsInfinity(v) || v < 0) { b.Stock[k] = 0; output.Add($"stock:{b.Id}"); }
                }
                var reserved = new JsMap<double>();
                foreach (var c in s.Contracts) if (Active(c) && c.SourceId == b.Id) reserved[c.Product] = reserved.Get(c.Product, 0) + c.ReservedRemaining;
                b.Reserved = reserved;
                if (b.Kind == "depot")
                    b.Incoming = s.Contracts.Where(c => Active(c) && c.DestId == b.Id && !DepotWorksOps.IsDepotSupply(b, c)).Aggregate(0.0, (a, c) => a + (c.Quantity - c.Delivered));
                b.DockUsers = (b.DockUsers ?? new List<string>()).Where(ids.Contains).ToList();
                b.DockQueue = (b.DockQueue ?? new List<string>()).Where(ids.Contains).ToList();
            }
            foreach (var v in s.Vehicles)
            {
                var cap = VEHICLE_TYPES[v.Type].Capacity;
                if (v.Cargo < 0 || v.Cargo > cap) { v.Cargo = Math.Max(0, Math.Min(cap, v.Cargo)); output.Add($"cargo:{v.Id}"); }
                if (v.Cargo == 0) v.CargoProduct = null;
                var c = s.Contracts.FirstOrDefault(x => x.Id == v.ContractId);
                if (!string.IsNullOrEmpty(v.ContractId) && (c == null || !Active(c) || c.VehicleId != v.Id)) { v.ContractId = null; output.Add($"orphan:{v.Id}"); }
                if (string.IsNullOrEmpty(v.ContractId) && (v.State == "loading" || v.State == "unloading" || v.State == "to_pickup" || v.State == "to_delivery"))
                {
                    var cur = v.Path[(int)Math.Min(v.PathIndex, v.Path.Count - 1)];
                    v.Path = new List<Point> { cur }; v.PathIndex = 0; v.SegProgress = 0; v.State = "returning"; v.WaitingForDock = false; v.Cargo = 0; v.CargoProduct = null;
                }
                v.PathIndex = Math.Max(0, Math.Min(v.PathIndex, v.Path.Count - 1));
            }
            foreach (var c in s.Contracts)
            {
                if (!string.IsNullOrEmpty(c.VehicleId) && !s.Vehicles.Any(v => v.Id == c.VehicleId && v.ContractId == c.Id))
                {
                    c.VehicleId = null;
                    if (c.Status == "in_transit") c.Status = "accepted";
                    output.Add($"unassigned:{c.Id}");
                }
            }
            foreach (var b in s.Buildings)
            {
                if (b.Packaging != null && (double.IsNaN(b.Packaging.Value) || double.IsInfinity(b.Packaging.Value) || b.Packaging < 0)) { b.Packaging = 0; output.Add($"pack:{b.Id}"); }
                if (b.Packaging != null || b.PackagingReserved != null) b.PackagingReserved = 0;
            }
            foreach (var v in s.Vehicles)
            {
                if (v.Back != null && (double.IsNaN(v.Back.Amount) || double.IsInfinity(v.Back.Amount) || v.Back.Amount <= 0)) { v.Back = null; output.Add($"back:{v.Id}"); }
                if (v.Back != null && !v.Back.Loaded)
                {
                    var b = s.Buildings.FirstOrDefault(x => x.Id == v.Back.FromId);
                    if (v.State == "collecting" && b != null) b.PackagingReserved = (b.PackagingReserved ?? 0) + v.Back.Amount;
                    else { v.Back = null; output.Add($"back:{v.Id}"); }
                }
                if (v.State == "collecting" && v.Back == null) { v.State = "returning"; output.Add($"collect:{v.Id}"); }
            }
            foreach (var b in s.Buildings)
            {
                var u = b.Upgrade;
                if (u == null) continue;
                if ((u.To != 2 && u.To != 3) || b.Kind != "house" || (b.Level ?? 1) >= u.To) { b.Upgrade = null; output.Add($"upgrade:{b.Id}"); continue; }
                u.Delivered = Math.Max(0, Math.Min(u.Required, double.IsNaN(u.Delivered) || double.IsInfinity(u.Delivered) ? 0 : u.Delivered));
                if (u.Phase != "materials" && u.Phase != "work") u.Phase = u.Delivered >= u.Required ? "work" : "materials";
                if (double.IsNaN(u.PhaseTime) || double.IsInfinity(u.PhaseTime) || u.PhaseTime < 0) u.PhaseTime = 0;
            }
            foreach (var c in s.Contracts)
            {
                if (c.Internal != true || !Active(c) || !string.IsNullOrEmpty(c.VehicleId) || !string.IsNullOrEmpty(c.LineId)) continue;
                var d = s.Buildings.FirstOrDefault(b => b.Id == c.DestId);
                if (d != null && d.Kind == "house" && d.Upgrade == null)
                {
                    var src = s.Buildings.FirstOrDefault(b => b.Id == c.SourceId);
                    if (src != null) src.Reserved[c.Product] = Math.Max(0, src.Reserved.Get(c.Product, 0) - c.ReservedRemaining);
                    c.ReservedRemaining = 0; c.Status = "expired";
                    output.Add($"upgradeSupply:{c.Id}");
                }
            }
            if (double.IsNaN(s.Reputation) || double.IsInfinity(s.Reputation)) s.Reputation = 50;
            s.Reputation = Math.Max(0, Math.Min(100, s.Reputation));
            return output;
        }
    }
}
