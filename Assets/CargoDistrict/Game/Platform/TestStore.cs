using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CargoDistrict.Game.Platform
{
    /// <summary>src/config/products.json karşılığı. FİYAT İÇERMEZ (fiyat mağazadan okunur; test mağazasında "TEST").</summary>
    public class CatalogProduct { public string Id, Entitlement, Android, Ios; public bool Available; public string[] Grants; }

    public static class ProductCatalog
    {
        public static readonly CatalogProduct[] ALL =
        {
            P("remove_ads", "no_ads", true), P("founder_pack", "founder", true), P("fleet_industrial", "fleet_industrial", true),
            P("theme_mediterranean", "theme_mediterranean", true), P("fleet_modern", "fleet_modern", true),
            P("fleet_retro", "fleet_retro", false), P("region_harbor", "region_harbor", false),
        };
        static CatalogProduct P(string id, string ent, bool avail) => new CatalogProduct { Id = id, Entitlement = ent, Android = "cd_" + id, Ios = "cd." + id, Available = avail, Grants = new[] { ent } };
        public static IEnumerable<CatalogProduct> Sellable => ALL.Where(p => p.Available);
        public static CatalogProduct ById(string id) => ALL.First(p => p.Id == id);
    }

    /// <summary>
    /// TEST MAĞAZASI (MockPurchaseService karşılığı). Gerçek ödeme almaz; gerçek mağazaya bağlı değildir (IsRealStore=false).
    /// Haklar YALNIZCA bu defterden (PlayerPrefs "cd.mockstore.ledger") gelir; oyun kaydından asla türemez.
    /// Senaryolar: success, cancel, pending, network_error, already_owned. İşlem kimliği bazında idempotent.
    /// </summary>
    public class TestStore
    {
        [Serializable] class Ledger { public List<string> owned = new List<string>(); public List<string> pending = new List<string>(); public List<string> transactions = new List<string>(); }
        public static readonly TestStore Instance = new TestStore();
        public const bool IsRealStore = false;
        public string Scenario = "success";
        public bool Online = true;
        public event Action Changed;
        Ledger ledger;
        const string KEY = "cd.mockstore.ledger";

        TestStore()
        {
            try { ledger = JsonUtility.FromJson<Ledger>(PlayerPrefs.GetString(KEY, "")); } catch { }
            ledger ??= new Ledger();
        }
        void Persist() { PlayerPrefs.SetString(KEY, JsonUtility.ToJson(ledger)); PlayerPrefs.Save(); Changed?.Invoke(); }

        public bool Has(string entitlement) => ledger.owned.Contains(entitlement);
        public bool HasPending => ledger.pending.Count > 0;
        public string PriceString(string id) => Online ? "TEST" : null; // gerçek fiyat uydurulmaz

        /// <summary>success | cancelled | pending | already_owned | error:network</summary>
        public string Purchase(string id)
        {
            if (!Online || Scenario == "network_error") return "error:network";
            var p = ProductCatalog.ById(id);
            if (Scenario == "already_owned" || p.Grants.All(Has)) return "already_owned";
            if (Scenario == "cancel") return "cancelled";
            if (Scenario == "pending") { ledger.pending.Add(id); Persist(); return "pending"; }
            Grant(id, $"tx-{id}-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}");
            return "success";
        }

        public bool Grant(string id, string tx)
        {
            if (ledger.transactions.Contains(tx)) return false;
            ledger.transactions.Add(tx);
            foreach (var g in ProductCatalog.ById(id).Grants) if (!ledger.owned.Contains(g)) ledger.owned.Add(g);
            Persist(); return true;
        }

        public void CompletePending() { var l = ledger.pending.ToList(); ledger.pending.Clear(); foreach (var id in l) Grant(id, "tx-pending-" + id); Persist(); }
        public void Refund(string ent) { ledger.owned.Remove(ent); Persist(); }
        public void ResetAll() { ledger = new Ledger(); Persist(); }
        public bool Restore() { if (!Online) return false; Changed?.Invoke(); return true; }
    }
}
