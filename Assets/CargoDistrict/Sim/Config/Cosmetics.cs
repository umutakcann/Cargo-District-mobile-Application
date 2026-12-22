using System.Collections.Generic;
using System.Linq;

namespace CargoDistrict.Sim
{
    // src/config/cosmetics.ts — yalnız görünüm; hiçbir oyun değerini değiştirmez. Requires == null: ücretsiz.
    public class LiveryColors { public int? Body, Cab, Accent; }
    public class Livery
    {
        public string Id, Requires; public int Body, Cab, Accent, Trim; public string Pattern; public string Model; public bool AccentFromCompany;
        public Dictionary<string, LiveryColors> PerType;
    }
    public class DepotFacade { public string Id, Requires; public int Wall, Roof, Sign, Door, Trim; }
    public class CompanyLogo { public string Id, Requires, Shape; }
    public class Appearance { public string Livery = "standard", Facade = "standard", Logo = "box"; public bool ShowFounderBadge = true; public double? CompanyColor = 0; }
    public class BuildingTheme { public string Id, Requires; public string[] Kinds; }
    public class DecorDef { public string Id, Requires; public int Size; }

    public static class Cosmetics
    {
        public static readonly Livery[] LIVERIES =
        {
            new Livery { Id = "standard", Body = 0xf2f2ec, Cab = 0xf2f2ec, Accent = 0x2e7d6b, Trim = 0x4b5258, Pattern = "stripe",
                PerType = new Dictionary<string, LiveryColors> { ["medium"] = new LiveryColors { Cab = 0xe6b422, Body = 0xeeeeea, Accent = 0xe6b422 }, ["truck"] = new LiveryColors { Cab = 0xc8493a, Body = 0xb3b9bd, Accent = 0x2f5f8f } } },
            new Livery { Id = "citrus", Body = 0xf4f6ee, Cab = 0x8cc63f, Accent = 0x3b7d23, Trim = 0x3e4448, Pattern = "band" },
            new Livery { Id = "harbor", Body = 0xe9eef2, Cab = 0x2f5f8f, Accent = 0x2f5f8f, Trim = 0x3a4046, Pattern = "stripe" },
            new Livery { Id = "founder_navy", Requires = "founder", Body = 0x1d2b45, Cab = 0x1d2b45, Accent = 0xd4a72c, Trim = 0x101828, Pattern = "split" },
            new Livery { Id = "founder_ivory", Requires = "founder", Body = 0xf3ead8, Cab = 0x7a1f2b, Accent = 0xb8892f, Trim = 0x3a2a24, Pattern = "band" },
            new Livery { Id = "industrial_safety", Requires = "fleet_industrial", Body = 0x8d969b, Cab = 0xf2b705, Accent = 0x1b1b1b, Trim = 0x2a2d30, Pattern = "chevron" },
            new Livery { Id = "industrial_oxide", Requires = "fleet_industrial", Body = 0x5a5f63, Cab = 0xc4572a, Accent = 0xe9e4d4, Trim = 0x2a2d30, Pattern = "chevron" },
            new Livery { Id = "modern_graphite", Requires = "fleet_modern", Body = 0xeef1f3, Cab = 0x2b3036, Accent = 0x2e7d6b, Trim = 0x1b1e22, Pattern = "split", Model = "modern", AccentFromCompany = true },
            new Livery { Id = "modern_arctic", Requires = "fleet_modern", Body = 0xf7f8f8, Cab = 0xf7f8f8, Accent = 0x2e7d6b, Trim = 0x30363c, Pattern = "band", Model = "modern", AccentFromCompany = true },
        };
        public static readonly DepotFacade[] FACADES =
        {
            new DepotFacade { Id = "standard", Wall = 0xd9d6cc, Roof = 0x9aa3a8, Sign = 0xe2b33a, Door = 0x3b4146, Trim = 0xe2b33a },
            new DepotFacade { Id = "founder_brick", Requires = "founder", Wall = 0x9c4a36, Roof = 0x2b3442, Sign = 0xd4a72c, Door = 0x1d2b45, Trim = 0xf3ead8 },
        };
        public static readonly CompanyLogo[] LOGOS =
        {
            new CompanyLogo { Id = "box", Shape = "box" }, new CompanyLogo { Id = "compass", Requires = "founder", Shape = "compass" },
            new CompanyLogo { Id = "hex", Requires = "founder", Shape = "hex" }, new CompanyLogo { Id = "arrow", Requires = "founder", Shape = "arrow" },
        };
        public static Appearance DEFAULT_APPEARANCE => new Appearance();

        public static Appearance EffectiveAppearance(Appearance a, System.Func<string, bool> has)
        {
            bool Ok(string req) => req == null || has(req);
            var liv = LIVERIES.FirstOrDefault(l => l.Id == a.Livery);
            var fac = FACADES.FirstOrDefault(f => f.Id == a.Facade);
            var logo = LOGOS.FirstOrDefault(l => l.Id == a.Logo);
            var cc = a.CompanyColor;
            return new Appearance
            {
                Livery = liv != null && Ok(liv.Requires) ? liv.Id : "standard",
                Facade = fac != null && Ok(fac.Requires) ? fac.Id : "standard",
                Logo = logo != null && Ok(logo.Requires) ? logo.Id : "box",
                ShowFounderBadge = a.ShowFounderBadge && has("founder"),
                CompanyColor = cc != null && cc == System.Math.Floor(cc.Value) && cc >= 0 && cc < 6 ? cc : 0,
            };
        }
        public static Livery LiveryById(string id) => LIVERIES.FirstOrDefault(l => l.Id == id) ?? LIVERIES[0];
        public static DepotFacade FacadeById(string id) => FACADES.FirstOrDefault(f => f.Id == id) ?? FACADES[0];
        public static CompanyLogo LogoById(string id) => LOGOS.FirstOrDefault(l => l.Id == id) ?? LOGOS[0];

        public static readonly int[] COMPANY_COLORS = { 0x2e7d6b, 0x2f6f9f, 0xd94f3d, 0xe2a400, 0x7a4f8a, 0x1d2b45 };
        public static readonly BuildingTheme[] BUILDING_THEMES =
        {
            new BuildingTheme { Id = "med", Requires = "theme_mediterranean", Kinds = new[] { "house", "market" } },
            new BuildingTheme { Id = "modern", Requires = "fleet_modern", Kinds = new[] { "depot" } },
        };
        public static BuildingTheme ThemeById(string id) => BUILDING_THEMES.FirstOrDefault(t => t.Id == id);
        public static readonly DecorDef[] DECOR_ITEMS =
        {
            new DecorDef { Id = "tree", Size = 1 }, new DecorDef { Id = "bench", Size = 1 },
            new DecorDef { Id = "med_pots", Requires = "theme_mediterranean", Size = 1 }, new DecorDef { Id = "med_olive", Requires = "theme_mediterranean", Size = 1 },
            new DecorDef { Id = "med_bench", Requires = "theme_mediterranean", Size = 1 }, new DecorDef { Id = "med_lamp", Requires = "theme_mediterranean", Size = 1 },
            new DecorDef { Id = "med_plaza", Requires = "theme_mediterranean", Size = 2 },
        };
        public static DecorDef DecorById(string id) => DECOR_ITEMS.FirstOrDefault(d => d.Id == id);
        public const int MAX_DECOR = 160;
    }
}
