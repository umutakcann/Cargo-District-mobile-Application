using System;

namespace CargoDistrict.Game
{
    /// <summary>
    /// Yol hücresinin çizgi yönü (web src/render/junctions.ts roadAxis ile aynı): 'h' yatay, 'v' dikey, 'x' kavşak, '\0' köşe/uç/meydan.
    /// Yan yana çizilen paralel yollar kavşak sayılmaz; iki yol da kendi çizgisini korur.
    /// </summary>
    public static class RoadMarks
    {
        const int MaxBand = 3, Scan = 12;

        public static char Axis(Func<int, int, bool> road, int x, int y)
        {
            bool l = road(x - 1, y), r = road(x + 1, y), u = road(x, y - 1), d = road(x, y + 1);
            if ((l || r) && !u && !d) return 'h';
            if ((u || d) && !l && !r) return 'v';
            var k = (l ? 1 : 0) + (r ? 1 : 0) + (u ? 1 : 0) + (d ? 1 : 0);
            var cross = k >= 3 ? 'x' : '\0';
            var block = (l && u && road(x - 1, y - 1)) || (r && u && road(x + 1, y - 1)) || (l && d && road(x - 1, y + 1)) || (r && d && road(x + 1, y + 1));
            if (!block) return cross;
            int Run(int dx, int dy) { var n = 0; while (n < Scan && road(x + dx * (n + 1), y + dy * (n + 1))) n++; return n; }
            int hr = 1 + Run(1, 0) + Run(-1, 0), vr = 1 + Run(0, 1) + Run(0, -1);
            if (hr > vr && vr <= MaxBand) return 'h';
            if (vr > hr && hr <= MaxBand) return 'v';
            return cross;
        }
    }
}
