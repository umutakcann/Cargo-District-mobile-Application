using System.Linq;

namespace CargoDistrict.Sim
{
    /// <summary>src/sim/coastChallenge.ts (3.41) — kıyı hedefi: iki erken (express) veya dört dış teslimat (regular); bitince bir kez 450.</summary>
    public static class CoastChallenge
    {
        public static double Target(string kind) => kind == "express" ? 2 : kind == "regular" ? 4 : 0;

        public class Info { public string Kind; public double Count; public bool Done; public double Goal; }

        public static Info Charter(Sim sim)
        {
            var flags = sim.State.Chapter.Flags;
            var kind = flags.Contains("bay:express") ? "express" : flags.Contains("bay:regular") ? "regular" : null;
            return new Info { Kind = kind, Count = flags.Count(f => f.StartsWith("bay:step:")), Done = flags.Contains("bay:paid"), Goal = Target(kind) };
        }

        public static bool Join(Sim sim, string kind)
        {
            var c = Charter(sim);
            if (sim.State.CompletedContracts == 0 || c.Kind != null || c.Done) return false;
            sim.State.Chapter.Flags.Add("bay:" + kind);
            return true;
        }

        /// <summary>Dış sözleşme ödendikten sonra tam bir kez çağrılır.</summary>
        public static void Advance(Sim sim, bool early)
        {
            var c = Charter(sim);
            if (c.Kind == null || c.Done || (c.Kind == "express" && !early)) return;
            var flags = sim.State.Chapter.Flags;
            flags.Add("bay:step:" + Js.NumberToString(c.Count));
            if (c.Count + 1 == c.Goal)
            {
                flags.Add("bay:paid");
                sim.Income(450, "bonus");
                sim.Notify("success", Msg.Of("bay.paid"), "bay-paid", 0);
            }
        }
    }
}
