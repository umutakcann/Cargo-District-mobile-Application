using System;
using System.Collections.Generic;
using System.Linq;

namespace CargoDistrict.Sim
{
    /// <summary>
    /// src/sim/decor.ts — şehir dekoru (yalnızca görsel). Aynı tohum aynı dekoru üretir; rastgele çağrı sırası TS ile birebir aynıdır.
    /// </summary>
    public static class Decor
    {
        const double PI = Math.PI;

        public static List<DecorItem> Generate(Rng rng, string[] tiles, byte[] occ, List<Block> blocks, int n, double[] rows, double[] cols, int layout = 1)
        {
            var decor = new List<DecorItem>();
            bool v2 = layout >= 2, v3 = layout >= 3, v4 = layout >= 4;
            double car(double p) => v3 ? p * 0.4 : p;
            Block blockOf(double x, double y) => blocks.FirstOrDefault(bb => x >= bb.X0 && x <= bb.X1 && y >= bb.Y0 && y <= bb.Y1);
            string T(double x, double y) => x < 0 || y < 0 || x >= n || y >= n ? "out" : tiles[(int)(y * n + x)];
            bool free(double x, double y) => T(x, y) == "grass" && occ[(int)(y * n + x)] == 0;
            bool freeRect(double x, double y, double w, double h)
            {
                for (var yy = y; yy < y + h; yy++) for (var xx = x; xx < x + w; xx++) if (!free(xx, yy)) return false;
                return true;
            }
            void mark(double x, double y, double w = 1, double h = 1)
            {
                for (var yy = y; yy < y + h; yy++) for (var xx = x; xx < x + w; xx++) if (xx >= 0 && yy >= 0 && xx < n && yy < n) occ[(int)(yy * n + xx)] = 1;
            }
            void add(string kind, double x, double y, double w, double h, double height, double color, double rot = 0, double? variant = null, double? color2 = null) =>
                decor.Add(new DecorItem { Kind = kind, X = x, Y = y, W = w, H = h, Height = height, Color = color, Rot = rot, Lod = 0, Variant = variant, Color2 = color2 });
            double? roadRot(double x, double y)
            {
                if (T(x, y + 1) == "road") return 0;
                if (T(x + 1, y) == "road") return PI / 2;
                if (T(x, y - 1) == "road") return PI;
                if (T(x - 1, y) == "road") return -PI / 2;
                return null;
            }
            (double dx, double dy) fwd(double rot) => (Math.Sin(rot), Math.Cos(rot));

            void trees(double x, double y, string kind = "mix", double autumn = 0)
            {
                var v = kind == "mix" ? rng.Pick(new double[] { 0, 0, 1, 2 }) : kind == "round" ? 0 : kind == "cone" ? 1 : 2;
                var greens = v == 1 ? new double[] { 0x2f6b3a, 0x3a7a43, 0x2b5f35 } : new double[] { 0x4f8a3c, 0x5c9a45, 0x3f7a35, 0x6aa84f, 0x78b45a };
                var color = autumn != 0 && rng.Chance(autumn) ? rng.Pick(new double[] { 0xd08a2e, 0xc9622f, 0xe0b040 }) : rng.Pick(greens);
                var height = v == 2 ? rng.Range(0.3, 0.45) : v == 1 ? rng.Range(0.9, 1.5) : rng.Range(0.6, 1.1);
                add("tree", x, y, 1, 1, height, color, rng.Range(0, PI), v);
            }

            var WALLS = new Dictionary<string, double[]>
            {
                ["garden"] = new double[] { 0xf3e3cc, 0xf1d9bf, 0xe9e2c8, 0xf6e9d6, 0xeed3c0, 0xdfe5cc },
                ["slate"] = new double[] { 0xf4f2ec, 0xe3e8ea, 0xdfe7ef, 0xece6dc, 0xd7e1dc },
                ["apartments"] = new double[] { 0xe8d9c4, 0xd9cfc0, 0xc9d3d6, 0xe4c9b4, 0xd0d8c4 },
            };
            var ROOFS = new Dictionary<string, double[]>
            {
                ["garden"] = new double[] { 0xb4553b, 0xa84a35, 0xc0623f, 0x9a4a36, 0xc8714a },
                ["slate"] = new double[] { 0x4f6f8f, 0x416f6b, 0x5b6f88, 0x7a4b3c, 0x48607a },
                ["apartments"] = new double[] { 0xb3a68e, 0x7d9a6a },
            };

            if (v3)
            {
                double avenueRow = rows[2], avenueCol = cols[2];
                foreach (var b in blocks)
                {
                    if (b.Style == "lots" || b.Style == "farm") continue;
                    for (var y = b.Y0; y <= b.Y1; y++)
                        for (var x = b.X0; x <= b.X1; x++)
                        {
                            var onAve = y == avenueRow - 1 || y == avenueRow + 1 || x == avenueCol - 1 || x == avenueCol + 1;
                            if (!onAve || !free(x, y) || (x + y) % 2 != 0) continue;
                            var shift = v4 ? 0 : 0.3;
                            var toward = y == avenueRow - 1 ? shift : y == avenueRow + 1 ? -shift : 0;
                            var towardX = x == avenueCol - 1 ? shift : x == avenueCol + 1 ? -shift : 0;
                            add("tree", x + 0.5 + towardX, y + 0.5 + toward, 1, 1, 0.95 + ((x * 31 + y * 17) % 5) * 0.06, new double[] { 0x4f8a3c, 0x5c9a45, 0x3f7a35 }[(int)((x + y) % 3)], 0, 0);
                            mark(x, y);
                        }
                }
            }

            foreach (var b in blocks)
            {
                var style = b.Style ?? "lots";
                double dist(double x, double y) => Js.Min(x - b.X0, b.X1 - x, y - b.Y0, b.Y1 - y);
                double cx = (b.X0 + b.X1 + 1) / 2, cy = (b.Y0 + b.Y1 + 1) / 2;

                if (style == "lots")
                {
                    for (var y = b.Y0; y <= b.Y1; y++) for (var x = b.X0; x <= b.X1; x++) if (occ[(int)(y * n + x)] == 0) tiles[(int)(y * n + x)] = "lot";
                    foreach (var (fx, fy) in new[] { (b.X0, b.Y0), (b.X1, b.Y1) }) add("flag", fx + 0.5, fy + 0.5, 0.1, 0.1, 0.45, 0xe2b33a);
                    continue;
                }

                if (style == "farm")
                {
                    for (var y = b.Y0; y <= b.Y1; y++)
                        for (var x = b.X0; x <= b.X1; x++)
                        {
                            if (!free(x, y)) continue;
                            if (x + 1 <= b.X1 && y + 1 <= b.Y1 && freeRect(x, y, 2, 2))
                            {
                                add("field", x + 1, y + 1, 2, 2, 0.05, rng.Pick(new double[] { 0x9fbf4a, 0xc9b25a, 0x7da343, 0xb7c464, 0xd6b85a }), (x + y) % 4 == 0 ? PI / 2 : 0);
                                mark(x, y, 2, 2);
                            }
                            else
                            {
                                add("hedge", x + 0.5, y + 0.5, 0.9, 0.25, 0.22, 0x3f7a35, rng.Chance(0.5) ? 0 : PI / 2);
                                mark(x, y);
                            }
                        }
                    continue;
                }

                if (style == "park")
                {
                    double midX = Math.Floor(cx), midY = Math.Floor(cy);
                    add("path", cx, midY + 0.5, b.X1 - b.X0 + 1, 0.42, 0.012, 0xd9cfb2);
                    add("path", midX + 0.5, cy, 0.42, b.Y1 - b.Y0 + 1, 0.012, 0xd9cfb2);
                    for (var x = b.X0; x <= b.X1; x++) mark(x, midY);
                    for (var y = b.Y0; y <= b.Y1; y++) mark(midX, y);
                    double px = b.X0 + 1, py = b.Y0 + 1;
                    if (freeRect(px, py, 3, 2)) { add("water", px + 1.5, py + 1, 2.8, 1.8, 0.03, 0x3d8fbf); mark(px, py, 3, 2); }
                    if (freeRect(midX + 2, midY + 2, 2, 2))
                    {
                        add("plaza", midX + 3, midY + 3, 1.8, 1.8, 0.015, 0xd98c5a);
                        add("fountain", midX + 3, midY + 3, 0.5, 0.5, 0.22, 0xe2b33a, 0, 1);
                        mark(midX + 2, midY + 2, 2, 2);
                    }
                    foreach (var (bx, by, r) in new[] { (midX + 0.5, midY - 1 + 0.5, PI / 2), (midX - 1 + 0.5, midY + 0.5, 0.0), (midX + 1.5, midY + 0.5, PI) })
                        add("bench", bx + (r == PI / 2 ? 0.32 : 0), by, 0.36, 0.12, 0.1, 0x8a6a4a, r);
                    for (var y = b.Y0; y <= b.Y1; y++)
                        for (var x = b.X0; x <= b.X1; x++)
                        {
                            if (!free(x, y)) continue;
                            if (rng.Chance(0.62)) { trees(x + rng.Range(0.25, 0.75), y + rng.Range(0.25, 0.75), "mix", 0.15); mark(x, y); }
                        }
                    continue;
                }

                if (style == "garden" || style == "slate")
                {
                    var walls = WALLS[style]; var roofs = ROOFS[style];
                    for (var y = b.Y0; y <= b.Y1; y++)
                        for (var x = b.X0; x <= b.X1; x++)
                        {
                            if (!free(x, y)) continue;
                            var d = dist(x, y);
                            var rot = roadRot(x, y);
                            var corner = (x == b.X0 || x == b.X1) && (y == b.Y0 || y == b.Y1);
                            if (v2 && rot != null && !corner && (x * 7 + y * 13) % 6 == 0)
                            {
                                var r = rot.Value; var f = fwd(r);
                                add("plaza", x + 0.5, y + 0.5, 0.98, 0.98, 0.014, style == "garden" ? 0xe0d4ba : 0xd4d0c6);
                                add("bench", x + 0.5 - f.dx * 0.28, y + 0.5 - f.dy * 0.28, 0.34, 0.12, 0.1, 0x8a6a4a, r);
                                trees(x + 0.5 + Math.Cos(r) * 0.3, y + 0.5 - Math.Sin(r) * 0.3, "round");
                                add("lamp", x + 0.5 - Math.Cos(r) * 0.34, y + 0.5 + Math.Sin(r) * 0.34, 0.06, 0.06, 0.5, 0x4a4f54, r);
                                var len = Js.Max(0, Math.Abs(f.dx) * Math.Abs(cx - (x + 0.5)) + Math.Abs(f.dy) * Math.Abs(cy - (y + 0.5)) - 0.5);
                                var vert = Math.Abs(f.dy) > 0.5;
                                if (len > 0.5) add("path", x + 0.5 - f.dx * (0.5 + len / 2), y + 0.5 - f.dy * (0.5 + len / 2), vert ? 0.28 : len, vert ? len : 0.28, 0.01, 0xd9cfb2);
                                mark(x, y);
                            }
                            else if (rot != null)
                            {
                                var r = rot.Value;
                                if (rng.Chance(0.9))
                                {
                                    var f = fwd(r);
                                    double roof = style == "garden" ? (rng.Chance(0.7) ? 0 : 1) : rng.Pick(new double[] { 0, 1, 1, 2 });
                                    var height = rng.Range(0.5, 0.82) * (rng.Chance(0.2) ? 1.35 : 1);
                                    add("house", x + 0.5 - f.dx * 0.07, y + 0.5 - f.dy * 0.07, 0.72, 0.62, height, rng.Pick(walls), r, roof, rng.Pick(roofs));
                                    if (rng.Chance(car(0.3)))
                                    {
                                        double lx = Math.Cos(r) * 0.24, ly = -Math.Sin(r) * 0.24;
                                        add("parked", x + 0.5 + f.dx * 0.34 + lx, y + 0.5 + f.dy * 0.34 + ly, 0.24, 0.13, 0.1, rng.Pick(new double[] { 0xc0392b, 0x2e86c1, 0xf2f2f2, 0x2c3e50, 0x7f8c8d, 0xe2b33a }), r + PI / 2);
                                    }
                                }
                                else trees(x + 0.5, y + 0.5, "round");
                                mark(x, y);
                            }
                            else if (d == 1)
                            {
                                var r = rng.Next();
                                if (r < 0.12) add("pool", x + 0.5, y + 0.5, 0.55, 0.38, 0.03, 0x5ec4e6, rng.Chance(0.5) ? 0 : PI / 2);
                                else if (r < 0.62) trees(x + rng.Range(0.3, 0.7), y + rng.Range(0.3, 0.7), style == "slate" ? "mix" : "round", 0.08);
                                else if (r < 0.75) trees(x + 0.5, y + 0.5, "bush");
                                double fc = style == "garden" ? 0xf4f0e6 : 0xb08d68;
                                if (x == b.X0 + 1) add("fence", x, y + 0.5, 0.04, 1, 0.12, fc);
                                if (x == b.X1 - 1) add("fence", x + 1, y + 0.5, 0.04, 1, 0.12, fc);
                                if (y == b.Y0 + 1) add("fence", x + 0.5, y, 1, 0.04, 0.12, fc);
                                if (y == b.Y1 - 1) add("fence", x + 0.5, y + 1, 1, 0.04, 0.12, fc);
                                mark(x, y);
                            }
                            else
                            {
                                if (rng.Chance(0.55)) trees(x + rng.Range(0.25, 0.75), y + rng.Range(0.25, 0.75), "mix", 0.1);
                                else if (rng.Chance(0.12)) add("bench", x + 0.5, y + 0.5, 0.36, 0.12, 0.1, 0x8a6a4a, rng.Chance(0.5) ? 0 : PI / 2);
                                mark(x, y);
                            }
                        }
                    add("path", cx, cy, 0.3, Js.Max(1, b.Y1 - b.Y0 - 3), 0.01, 0xd9cfb2);
                    continue;
                }

                if (style == "apartments")
                {
                    var walls = WALLS["apartments"]; var roofs = ROOFS["apartments"];
                    int plazas = 0, playground = 0;
                    for (var y = b.Y0; y <= b.Y1; y++)
                        for (var x = b.X0; x <= b.X1; x++)
                        {
                            if (!free(x, y)) continue;
                            var rot = roadRot(x, y);
                            if (rot != null)
                            {
                                var r = rot.Value;
                                var horiz = Math.Abs(Math.Sin(r)) < 0.5;
                                var w2 = horiz ? (x + 1 <= b.X1 && free(x + 1, y) && roadRot(x + 1, y) == r) : (y + 1 <= b.Y1 && free(x, y + 1) && roadRot(x, y + 1) == r);
                                var f = fwd(r);
                                var height = rng.Range(1.3, 2.3);
                                if (w2 && rng.Chance(0.7))
                                {
                                    double ox = horiz ? 1 : 0.5, oy = horiz ? 0.5 : 1;
                                    add("apartment", x + ox - f.dx * 0.06, y + oy - f.dy * 0.06, horiz ? 1.82 : 0.78, horiz ? 0.78 : 1.82, height, rng.Pick(walls), r, rng.Int(0, 2), rng.Pick(roofs));
                                    mark(x, y, horiz ? 2 : 1, horiz ? 1 : 2);
                                }
                                else
                                {
                                    add("apartment", x + 0.5 - f.dx * 0.06, y + 0.5 - f.dy * 0.06, 0.82, 0.78, height * 0.85, rng.Pick(walls), r, rng.Int(0, 2), rng.Pick(roofs));
                                    mark(x, y);
                                }
                            }
                            else if (dist(x, y) >= 2 && freeRect(x, y, 2, 2) && x + 1 <= b.X1 - 1 && y + 1 <= b.Y1 - 1 && (plazas + playground) < 2 && ((v2 && plazas == 0) || rng.Chance(0.4)))
                            {
                                if (plazas == 0)
                                {
                                    plazas++;
                                    add("plaza", x + 1, y + 1, 1.9, 1.9, 0.015, 0xcfc6b0);
                                    add("fountain", x + 1, y + 1, 0.45, 0.45, 0.2, 0xb9c7d2, 0, 0);
                                    add("bench", x + 0.4, y + 1, 0.34, 0.12, 0.1, 0x8a6a4a, PI / 2);
                                }
                                else
                                {
                                    playground++;
                                    add("plaza", x + 1, y + 1, 1.7, 1.7, 0.015, 0xd98c5a);
                                    add("fountain", x + 1, y + 1, 0.5, 0.5, 0.22, 0xe2b33a, 0, 1);
                                }
                                mark(x, y, 2, 2);
                            }
                            else
                            {
                                if (rng.Chance(0.55)) trees(x + rng.Range(0.3, 0.7), y + rng.Range(0.3, 0.7), "mix", 0.12);
                                else if (rng.Chance(car(0.35))) add("parked", x + 0.5, y + 0.5, 0.24, 0.13, 0.1, rng.Pick(new double[] { 0xc0392b, 0x2e86c1, 0xf2f2f2, 0x2c3e50, 0x7f8c8d }), rng.Chance(0.5) ? 0 : PI / 2);
                                mark(x, y);
                            }
                        }
                    continue;
                }

                if (style == "downtown")
                {
                    int landmarks = 0, fountains = 0, parkings = 0;
                    var AWN = new double[] { 0xd94f3d, 0x2e8b6e, 0x2f6f9f, 0xe2b33a, 0x8e44ad, 0xe67e22 };
                    var STONE = new double[] { 0xb9c7d2, 0xa9b8c4, 0xcfd6db, 0x9fb1bf, 0xd8cfc2, 0xc2b8a8, 0xc98b6b, 0xe3d3b0, 0xa7c4b5, 0xd6b5a0 };
                    for (var y = b.Y0; y <= b.Y1 - 1; y++)
                        for (var x = b.X0; x <= b.X1 - 1; x++)
                        {
                            if (!freeRect(x, y, 2, 2)) continue;
                            var corner = (x == b.X0 || x == b.X1 - 1) && (y == b.Y0 || y == b.Y1 - 1);
                            if (!corner || !rng.Chance(0.75)) continue;
                            var lm = landmarks < 1 && rng.Chance(0.6);
                            if (lm) landmarks++;
                            var rot = roadRot(x, y) ?? roadRot(x + 1, y + 1) ?? 0;
                            var h = lm ? rng.Range(5.0, 6.2) : rng.Range(2.2, 3.8);
                            var col = rng.Pick(STONE);
                            var variant = lm ? rng.Int(1, 2) : 0;
                            add("tower", x + 1, y + 1, 1.62, 1.62, h, col, rot, variant, lm ? 0x2a4d6e : new double[] { 0x7d9a6a, 0xb3a68e, 0x5b7f9a }[(int)((x * 7 + y * 13) % 3)]);
                            mark(x, y, 2, 2);
                        }
                    for (var y = b.Y0; y <= b.Y1; y++)
                        for (var x = b.X0; x <= b.X1; x++)
                        {
                            if (!free(x, y)) continue;
                            var rot = roadRot(x, y);
                            if (rot != null)
                            {
                                var r = rot.Value; var f = fwd(r);
                                if (rng.Chance(0.28))
                                {
                                    var hh = rng.Range(0.5, 0.7); var c = rng.Pick(new double[] { 0xf1e4d0, 0xe8d3b8, 0xf4ece0 });
                                    add("cafe", x + 0.5 - f.dx * 0.12, y + 0.5 - f.dy * 0.12, 0.8, 0.56, hh, c, r, 0, rng.Pick(AWN));
                                }
                                else
                                {
                                    var hh = rng.Range(0.7, 1.35); var c = rng.Pick(STONE); var vv = rng.Int(0, 2);
                                    add("shop", x + 0.5 - f.dx * 0.06, y + 0.5 - f.dy * 0.06, 0.86, 0.74, hh, c, r, vv, rng.Pick(AWN));
                                }
                                mark(x, y);
                            }
                            else if (freeRect(x, y, 2, 2) && x + 1 <= b.X1 && y + 1 <= b.Y1 && rng.Chance(0.45))
                            {
                                var hh = rng.Range(1.4, 2.6); var c = rng.Pick(STONE);
                                add("tower", x + 1, y + 1, 1.7, 1.7, hh, c, 0, 0, rng.Pick(new double[] { 0x7d9a6a, 0x5d7f5a, 0x9c6a52, 0x5b7f9a }));
                                mark(x, y, 2, 2);
                            }
                            else if (freeRect(x, y, 2, 2) && x + 1 <= b.X1 && y + 1 <= b.Y1 && (fountains < 1 || parkings < 1))
                            {
                                if (fountains < 1)
                                {
                                    fountains++;
                                    add("plaza", x + 1, y + 1, 1.96, 1.96, 0.014, 0xd8d2c2);
                                    add("fountain", x + 1, y + 1, 0.55, 0.55, 0.24, 0xbfc9cf, 0, 0);
                                    add("bench", x + 0.35, y + 1, 0.34, 0.12, 0.1, 0x6e5a48, PI / 2);
                                    add("bench", x + 1.65, y + 1, 0.34, 0.12, 0.1, 0x6e5a48, -PI / 2);
                                }
                                else
                                {
                                    parkings++;
                                    add("plaza", x + 1, y + 1, 1.96, 1.96, 0.014, 0x5a6066, 0, 1);
                                    for (var k = 0; k < 4; k++) if (rng.Chance(car(0.75))) add("parked", x + 0.45 + (k % 2) * 1.1, y + 0.55 + Math.Floor(k / 2.0) * 0.9, 0.26, 0.14, 0.1, rng.Pick(new double[] { 0xc0392b, 0x2e86c1, 0xf2f2f2, 0x2c3e50, 0x7f8c8d, 0x16a085 }), 0);
                                }
                                mark(x, y, 2, 2);
                            }
                            else
                            {
                                add("plaza", x + 0.5, y + 0.5, 0.98, 0.98, 0.012, 0xd8d2c2);
                                if (rng.Chance(0.4)) trees(x + 0.5, y + 0.5, "round");
                                mark(x, y);
                            }
                        }
                    continue;
                }

                if (style == "yards")
                {
                    var CONT = new double[] { 0x2f6f9f, 0xc0533a, 0x3f8a5a, 0xd9a43a, 0x7a4f8a, 0x8a9396 };
                    for (var y = b.Y0; y <= b.Y1; y++)
                        for (var x = b.X0; x <= b.X1; x++)
                        {
                            if (!free(x, y)) continue;
                            var rot = roadRot(x, y);
                            if (v2 && rot != null)
                            {
                                var f = fwd(rot.Value);
                                var across = blockOf(Math.Floor(x + 0.5 + f.dx * 2), Math.Floor(y + 0.5 + f.dy * 2));
                                if (across != null && (across.Zone == "residential" || across.Style == "park"))
                                {
                                    trees(x + 0.5, y + 0.5, "round");
                                    add("hedge", x + 0.5 + f.dx * 0.36, y + 0.5 + f.dy * 0.36, Math.Abs(f.dy) > 0.5 ? 0.9 : 0.2, Math.Abs(f.dy) > 0.5 ? 0.2 : 0.9, 0.2, 0x3f7a35, 0);
                                    mark(x, y);
                                    continue;
                                }
                            }
                            if (freeRect(x, y, 2, 2) && x + 1 <= b.X1 && y + 1 <= b.Y1 && rng.Chance(rot != null ? 0.55 : 0.3))
                            {
                                var r2 = rot ?? roadRot(x + 1, y + 1) ?? 0;
                                var hh = rng.Range(0.75, 1.25); var c = rng.Pick(new double[] { 0xd8dcdc, 0xc8ccc8, 0xe0ddd2, 0xc9c2b0 }); var vv = rng.Int(0, 1);
                                add("shed", x + 1, y + 1, 1.72, 1.5, hh, c, r2, vv, rng.Pick(new double[] { 0x8b9397, 0x6f7b85, 0x9c5a44 }));
                                var f = fwd(r2);
                                add("dock", x + 1 + f.dx * 0.86, y + 1 + f.dy * 0.86, 1.2, 0.2, 0.08, 0x4a4f54, r2);
                                mark(x, y, 2, 2);
                            }
                            else if (rng.Chance(0.42))
                            {
                                var stack = rng.Int(1, 3);
                                for (var k = 0; k < stack; k++) { var c = rng.Pick(CONT); add("container", x + 0.5, y + 0.5, 0.8, 0.32, 0.3, c, rng.Chance(0.5) ? 0 : PI / 2, k); }
                                mark(x, y);
                            }
                            else if (rng.Chance(0.3))
                            {
                                var c = rng.Int(1, 3);
                                for (var k = 0; k < c; k++) { var hh = rng.Range(0.5, 0.95); add("tank", x + 0.3 + (k % 2) * 0.4, y + 0.3 + Math.Floor(k / 2.0) * 0.4, 0.32, 0.32, hh, rng.Pick(new double[] { 0xf0efe8, 0xd8dcdc, 0xb7c2c8 })); }
                                mark(x, y);
                            }
                            else if (rng.Chance(0.45))
                            {
                                for (var k = 0; k < 3; k++) { var hh = rng.Range(0.08, 0.2); add("pallet", x + 0.25 + (k % 2) * 0.45, y + 0.3 + Math.Floor(k / 2.0) * 0.4, 0.22, 0.22, hh, rng.Pick(new double[] { 0xd8c39a, 0xc9a66b, 0x9fb1bf })); }
                                mark(x, y);
                            }
                            else if (rot != null && rng.Chance(0.4)) { trees(x + 0.5, y + 0.5, "round"); mark(x, y); }
                        }
                    continue;
                }
            }

            var cityMin = (x: cols[0], y: rows[0]); var cityMax = (x: cols[cols.Length - 1], y: rows[rows.Length - 1]);
            if (v3) Countryside(rng, tiles, n, cityMin, cityMax, add, mark, free, trees);
            else
            {
                var centers = new List<(double x, double y, double r, bool cone)>();
                for (var i = 0; i < 9; i++)
                {
                    var side = rng.Int(0, 3);
                    var along = rng.Range(0, n);
                    var depth = rng.Range(0, 2.6);
                    var p = side == 0 ? (along, depth) : side == 1 ? (along, n - 1 - depth) : side == 2 ? (depth, along) : (n - 1 - depth, along);
                    var rr = rng.Range(2.5, 5); var cone = rng.Chance(0.5);
                    centers.Add((p.Item1, p.Item2, rr, cone));
                }
                for (var y = 0; y < n; y++)
                    for (var x = 0; x < n; x++)
                    {
                        var outside = x < cityMin.x || x > cityMax.x || y < cityMin.y || y > cityMax.y;
                        if (!outside || !free(x, y)) continue;
                        var p = 0.08; var cone = false;
                        foreach (var c in centers)
                        {
                            var d = Js.Hypot(c.x - x, c.y - y);
                            if (d < c.r) { p = Js.Max(p, 0.85 - (d / c.r) * 0.5); cone = c.cone; }
                        }
                        if (rng.Chance(p))
                        {
                            var tx = x + rng.Range(0.3, 0.7); var ty = y + rng.Range(0.3, 0.7);
                            trees(tx, ty, cone ? (rng.Chance(0.75) ? "cone" : "round") : "mix", 0.12);
                            mark(x, y);
                        }
                    }
            }

            for (var y = cityMin.y; y <= cityMax.y; y++)
                for (var x = cityMin.x; x <= cityMax.x; x++)
                {
                    if (T(x, y) != "road" || (x + y) % 3 != 0) continue;
                    var h = T(x - 1, y) == "road" && T(x + 1, y) == "road" && T(x, y - 1) != "road" && T(x, y + 1) != "road";
                    var v = T(x, y - 1) == "road" && T(x, y + 1) == "road" && T(x - 1, y) != "road" && T(x + 1, y) != "road";
                    if (!h && !v) continue;
                    var s = (x * 7 + y * 3) % 2 != 0 ? 1 : -1;
                    if (h) add("lamp", x + 0.5, y + 0.5 + s * 0.56, 0.06, 0.06, 0.55, 0x4a4f54, s > 0 ? PI : 0);
                    else add("lamp", x + 0.5 + s * 0.56, y + 0.5, 0.06, 0.06, 0.55, 0x4a4f54, s > 0 ? -PI / 2 : PI / 2);
                }

            foreach (var d in decor) d.Lod = rng.Next();
            return decor;
        }

        /// <summary>Konuma bağlı pürüzsüz gürültü (0–1). TS valueNoise ile bit düzeyinde aynı (Math.imul / >>> kuralları).</summary>
        static Func<double, double, double> ValueNoise(double seed)
        {
            int si = Js.ToInt32(seed);
            double h(double x, double y)
            {
                unchecked
                {
                    int t = Js.ToInt32((double)Js.Imul(Js.ToInt32(x), 374761393) + Js.Imul(Js.ToInt32(y), 668265263) + Js.Imul(si, 2147483647));
                    t = Js.Imul(t ^ (int)((uint)t >> 13), 1274126177);
                    return (uint)(t ^ (int)((uint)t >> 16)) / 4294967296.0;
                }
            }
            double sm(double t) => t * t * (3 - 2 * t);
            return (x, y) =>
            {
                double x0 = Math.Floor(x), y0 = Math.Floor(y), fx = sm(x - x0), fy = sm(y - y0);
                double a = h(x0, y0), b = h(x0 + 1, y0), c = h(x0, y0 + 1), d = h(x0 + 1, y0 + 1);
                return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
            };
        }

        static void Countryside(Rng rng, string[] tiles, int n, (double x, double y) cityMin, (double x, double y) cityMax,
            Action<string, double, double, double, double, double, double, double, double?, double?> add,
            Action<double, double, double, double> mark, Func<double, double, bool> free, Action<double, double, string, double> trees)
        {
            var seed = rng.Int(1, 1 << 30);
            var forest = ValueNoise(seed); var farm = ValueNoise(Js.ToInt32(seed) ^ 0x9e37); var conif = ValueNoise(Js.ToInt32(seed) ^ 0x51f1);
            var CROPS = new double[] { 0xd8c46a, 0x9fbf4a, 0x7da343, 0xc9a65a, 0xe3cf58, 0xa8835a, 0xb7c464 };
            bool nearRoad(int x, int y)
            {
                foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    int xx = x + dx, yy = y + dy;
                    if (xx >= 0 && yy >= 0 && xx < n && yy < n && tiles[yy * n + xx] == "road") return true;
                }
                return false;
            }
            uint fieldHash(double fx, double fy) => (uint)(Js.ToInt32(fx * 73856093) ^ Js.ToInt32(fy * 19349663) ^ Js.ToInt32(seed));
            for (var y = 0; y < n; y++)
                for (var x = 0; x < n; x++)
                {
                    var outside = x < cityMin.x || x > cityMax.x || y < cityMin.y || y > cityMax.y;
                    if (!outside || !free(x, y)) continue;
                    var edge = Js.Max(cityMin.x - x, x - cityMax.x, cityMin.y - y, y - cityMax.y);
                    var f = forest(x / 7.0, y / 7.0) + (edge > 7 ? 0.12 : 0) - (edge < 3 ? 0.2 : 0);
                    if (nearRoad(x, y))
                    {
                        if (rng.Chance(0.06)) { trees(x + 0.5, y + 0.5, "round", 0); mark(x, y, 1, 1); }
                        continue;
                    }
                    if (f > 0.6)
                    {
                        if (rng.Chance(Js.Min(0.92, 0.45 + (f - 0.6) * 3)))
                        {
                            var tx = x + rng.Range(0.25, 0.75); var ty = y + rng.Range(0.25, 0.75);
                            trees(tx, ty, conif(x / 5.0, y / 5.0) > 0.55 ? (rng.Chance(0.8) ? "cone" : "round") : "mix", 0.1);
                            mark(x, y, 1, 1);
                        }
                        continue;
                    }
                    if (edge <= 11 && farm(x / 9.0, y / 9.0) > 0.42)
                    {
                        double fx = Math.Floor(x / 4.0), fy = Math.Floor(y / 3.0); var hsh = fieldHash(fx, fy);
                        bool bx = x % 4 == 3, by = y % 3 == 2;
                        if ((bx || by) && hsh % 3 == 0 && rng.Chance(0.55))
                        {
                            if (rng.Chance(0.4)) trees(x + 0.5, y + 0.5, "round", 0);
                            else add("hedge", x + 0.5, y + 0.5, bx ? 0.25 : 0.95, bx ? 0.95 : 0.25, 0.2, 0x3f7a35, 0, null, null);
                            mark(x, y, 1, 1);
                            continue;
                        }
                        add("crop", x + 0.5, y + 0.5, 1, 1, 0.04, CROPS[hsh % (uint)CROPS.Length], (((int)hsh >> 4) % 2) != 0 ? PI / 2 : 0, null, null);
                        mark(x, y, 1, 1);
                        continue;
                    }
                    if (rng.Chance(0.045))
                    {
                        var tx = x + rng.Range(0.3, 0.7); var ty = y + rng.Range(0.3, 0.7);
                        trees(tx, ty, rng.Chance(0.3) ? "bush" : "mix", 0.12);
                        mark(x, y, 1, 1);
                    }
                }
        }
    }
}
