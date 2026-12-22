using System.Collections.Generic;

namespace CargoDistrict.Sim
{
    /// <summary>Durumlu, kaydedilebilir deterministik rastgele sayı üreteci (mulberry32). src/sim/rng.ts ile bit düzeyinde aynı.</summary>
    public class Rng
    {
        public uint State;
        public Rng(double state) { State = Js.ToUint32(state); }
        public double Next()
        {
            unchecked
            {
                State = State + 0x6d2b79f5u;
                uint t = State;
                t = (uint)Js.Imul((int)(t ^ (t >> 15)), (int)(t | 1));
                t ^= t + (uint)Js.Imul((int)(t ^ (t >> 7)), (int)(t | 61));
                return (t ^ (t >> 14)) / 4294967296.0;
            }
        }
        public double Int(double min, double max) => Js.Floor(Next() * (max - min + 1)) + min;
        public double Range(double min, double max) => min + Next() * (max - min);
        public T Pick<T>(IReadOnlyList<T> arr) => arr[(int)Js.Floor(Next() * arr.Count)];
        public bool Chance(double p) => Next() < p;
    }
}
