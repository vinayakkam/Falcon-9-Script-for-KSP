// Picture of a wisp of smoke: soft, torn cloud without an outline or light of its own, so that many of them on top of each other
// melt into one body. Four different ones in a 2 x 2 sheet. Plain mathematics without Unity.
using System;

namespace FalconTools
{
    public static class SmokePuff
    {
        // RGBA, rows from the bottom up; n is the width of one wisp; fine: torn into small curls,
        // for a cloud seen from close by
        public static byte[] Sheet(int n, bool fine = false)
        {
            byte[] sheet = new byte[4 * 4 * n * n];
            for (int k = 0; k < 4; k++) Draw(sheet, n, k % 2 * n, k / 2 * n, 17 * k + 5, fine);
            return sheet;
        }

        static void Draw(byte[] sheet, int n, int left, int bottom, int seed, bool fine)
        {
            double curl = fine ? 2 : 1;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    double u = (x + 0.5) / n * 2 - 1, v = (y + 0.5) / n * 2 - 1;
                    // the noise is bent by other noise: curls instead of blots
                    double bu = Noise(u * 1.6 * curl + 9, v * 1.6 * curl, seed, 3) - 0.5, bv = Noise(u * 1.6 * curl, v * 1.6 * curl + 7, seed + 1, 3) - 0.5;
                    double d = Noise(u * 2.6 * curl + 2.6 * bu, v * 2.6 * curl + 2.6 * bv, seed + 2, fine ? 4 : 6);
                    // Billows for the big cloud: rounded lumps of three sizes, each darker where it meets the next.
                    double lump = 0;
                    if (!fine)
                        for (int o1 = 0; o1 < 3; o1++)
                        {
                            double f = 3.1 * (1 << o1), w = 2 * Noise(u * f + 2.2 * bu, v * f + 2.2 * bv, seed + 3 + o1, 2) - 1;
                            lump += Math.Sqrt(w * w + 0.02) / (1.5 * (1 << o1));
                        }
                    double edge = Clamp(1 - Math.Sqrt(u * u + v * v) - (fine ? 0.9 : 0.35) * (d - 0.5));
                    double a = Smooth(Clamp(edge * 1.9)) * (fine ? Clamp(3.4 * (d - 0.3)) : Clamp(0.35 + 1.5 * (d - 0.25)));
                    if (Math.Max(Math.Abs(u), Math.Abs(v)) > 0.97) a = 0;
                    int o = 4 * ((bottom + y) * 2 * n + left + x);
                    sheet[o] = sheet[o + 1] = sheet[o + 2] = (byte)(255 * Clamp(fine ? 0.8 + 0.4 * (d - 0.3) : 0.52 + 0.5 * (d - 0.4) + 0.95 * lump));
                    sheet[o + 3] = (byte)(255 * Clamp(a));
                }
        }

        // Four tongues of fire that fly to the right: bright threads that wind around each other, wide behind, torn at the tip.
        public static byte[] Flames(int n)
        {
            byte[] sheet = new byte[4 * 4 * n * n];
            for (int k = 0; k < 4; k++)
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        int seed = 23 * k + 101;
                        double u = (x + 0.5) / n, v = (y + 0.5) / n * 2 - 1;
                        double bend = (Noise(u * 3.2, v * 1.3, seed, 3) - 0.5) * (0.35 + 0.9 * u);
                        double w = v + bend;
                        double wide = 0.72 * Math.Pow(Clamp(u * 5), 0.5) * (1 - 0.72 * Math.Pow(u, 1.4));
                        double body = Smooth(Clamp(1.35 * (1 - Math.Abs(w) / Math.Max(0.02, wide))));
                        double thread = 1 - Math.Abs(2 * Noise(u * 2.6 + 4, w * 6.5, seed + 5, 4) - 1);     // ridges along the flight
                        double torn = Clamp(1.6 - 1.5 * u + 2.4 * (Noise(u * 5, w * 5, seed + 9, 4) - 0.5));
                        double ends = Smooth(Clamp(u / 0.22)) * Smooth(Clamp((1 - u) / 0.2));
                        double heat = ends * body * torn * (0.22 + 1.1 * Math.Pow(Clamp(thread), 5));
                        if (u > 0.98 || u < 0.01 || Math.Abs(v) > 0.97) heat = 0;
                        int o = 4 * ((k / 2 * n + y) * 2 * n + k % 2 * n + x);
                        double white = Clamp(heat * 1.1);
                        sheet[o] = 255; sheet[o + 1] = (byte)(255 * (0.72 + 0.28 * white)); sheet[o + 2] = (byte)(255 * (0.42 + 0.58 * white * white));
                        sheet[o + 3] = (byte)(255 * Clamp(heat * 1.25));
                    }
            return sheet;
        }

        static double Noise(double x, double y, int seed, int octaves)
        {
            double sum = 0, all = 0, part = 1;
            for (int i = 0; i < octaves; i++, x *= 2.03, y *= 2.03, part *= 0.5) { sum += part * Value(x, y, seed + 31 * i); all += part; }
            return sum / all;
        }

        static double Value(double x, double y, int seed)
        {
            int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y);
            double fx = Smooth(x - ix), fy = Smooth(y - iy);
            double a = Hash(ix, iy, seed) * (1 - fx) + Hash(ix + 1, iy, seed) * fx;
            double b = Hash(ix, iy + 1, seed) * (1 - fx) + Hash(ix + 1, iy + 1, seed) * fx;
            return a * (1 - fy) + b * fy;
        }

        static double Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1274126177);
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0xffff) / 65535.0;
            }
        }

        static double Smooth(double t) { return t * t * (3 - 2 * t); }
        static double Clamp(double v) { return v < 0 ? 0 : v > 1 ? 1 : v; }
    }
}
