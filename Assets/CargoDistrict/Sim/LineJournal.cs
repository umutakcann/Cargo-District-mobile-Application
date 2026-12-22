using System.Collections.Generic;
using System.Linq;

namespace CargoDistrict.Sim
{
    /// <summary>src/sim/lineJournal.ts (3.44 S2) — hat başına 7 günlük defter. Para veya stok değiştirmez.</summary>
    public static class LineJournal
    {
        public static LineDay Entry(DeliveryLine l, double day)
        {
            var log = l.Journal ??= new List<LineDay>();
            var last = log.Count > 0 ? log[log.Count - 1] : null;
            if (last != null && last.Day == day) return last;
            var r = new LineDay { Day = day, Trips = 0, Idle = 0, Cost = 0, Income = 0 };
            var keep = log.Where(x => x.Day > day - 7 && x.Day < day).ToList();
            if (keep.Count > 6) keep = keep.GetRange(keep.Count - 6, 6);
            keep.Add(r);
            l.Journal = keep;
            return r;
        }

        public static void LineCost(GameState s, string id, double cost)
        {
            if (string.IsNullOrEmpty(id)) return;
            var line = s.Lines.FirstOrDefault(l => l.Id == id);
            if (line != null) Entry(line, s.Day).Cost += cost;
        }

        /// <summary>Yalnız gerçekleşen satışlar, hattın taşıdığı stok payına göre dağıtılır. Diğer kaynaklardan satış atanmaz.</summary>
        public static void CreditSale(GameState s, string id, string p, double before, double sold, double revenue)
        {
            if (before <= 0 || sold <= 0) return;
            var eligible = s.Lines.Where(l => l.DestId == id && l.Product == p && (l.Unsold ?? 0) > 0).ToList();
            var baseAmt = Js.Max(before, eligible.Aggregate(0.0, (n, l) => n + l.Unsold.Value));
            foreach (var l in eligible)
            {
                var share = l.Unsold.Value / baseAmt;
                Entry(l, s.Day).Income += share * revenue;
                l.Unsold = share * Js.Max(0, before - sold);
            }
        }

        public class Summary { public double Trips, Idle, Net; }
        public static Summary Sum(DeliveryLine l, double day, double days = 7)
        {
            var a = new Summary();
            foreach (var x in l.Journal ?? new List<LineDay>())
                if (x.Day > day - days && x.Day <= day) { a.Trips += x.Trips; a.Idle += x.Idle; a.Net = a.Net + x.Income - x.Cost; }
            return a;
        }
    }
}
