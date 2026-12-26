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
                    double d = Noise(u * 2.6 * curl + 2.6 * bu, v * 2.6 * curl + 2.6 * bv, seed + 2, fine ? 4 : 5);
                    double edge = Clamp(1 - Math.Sqrt(u * u + v * v) - (fine ? 0.9 : 0.35) * (d - 0.5));
                    double a = Smooth(Clamp(edge * 1.9)) * (fine ? Clamp(3.4 * (d - 0.3)) : Clamp(0.35 + 1.5 * (d - 0.25)));
                    if (Math.Max(Math.Abs(u), Math.Abs(v)) > 0.97) a = 0;
                    int o = 4 * ((bottom + y) * 2 * n + left + x);
                    sheet[o] = sheet[o + 1] = sheet[o + 2] = (byte)(255 * Clamp(0.8 + 0.4 * (d - 0.3)));
                    sheet[o + 3] = (byte)(255 * Clamp(a));
                }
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
