// Picture of the frost on a cold tank, to be wrapped around it: a thin rime that is thick in some places and thin in others, runs
// out raggedly at both ends, has slid off in streaks and broken off in flakes. At liftoff more and more of it breaks off, so
// there is a row of pictures. Also the pieces that fall. Plain mathematics without Unity.
using System;

namespace FalconTools
{
    public static class FrostSkin
    {
        // RGBA, rows from the bottom up, seamless from left to right. tall: length of the tank / its circumference
        // The first picture is the whole frost, in the last one nearly all of it has come off.
        public static byte[][] Pictures(int w, int h, double tall, int count)
        {
            float[] all = new float[w * h], crack = new float[w * h], ice = new float[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    double a = 2 * Math.PI * x / w, cx = Math.Cos(a), cz = Math.Sin(a), v = (y + 0.5) / h, up = v * tall * 2 * Math.PI;
                    // thick and thin areas, with a warped, cloudy edge
                    double warp = Fbm(cx * 2.5, up * 2.5, cz * 2.5, 11, 3) - 0.5;
                    double area = Fbm(cx * 1.3 + warp, up * 0.9 + warp, cz * 1.3, 23, 4);
                    // the frost line at both ends: tongues of different length
                    double tongue = 0.10 * Fbm(cx * 5, up * 0.3, cz * 5, 37, 3) + 0.03 * Noise(cx * 22, up * 1.5, cz * 22, 41);
                    double line = Math.Min(Step((v - tongue) / 0.09), Step((1 - v - 0.6 * tongue) / 0.07));
                    // streaks where it has slid down
                    double slid = Step((Fbm(cx * 11, up * 0.55, cz * 11, 53, 3) - 0.57) / 0.08) * Step((area - 0.3) / 0.25);
                    // flakes that have broken off, with a sharp edge
                    crack[y * w + x] = (float)Fbm(cx * 7, up * 7, cz * 7, 67, 3);
                    double grain = 0.6 * Noise(cx * 60, up * 60, cz * 60, 71) + 0.4 * Noise(x * 0.9, y * 0.9, 0, 73);
                    double much = line * (0.3 + 0.75 * Step((area - 0.3) / 0.4)) * (1 - 0.55 * slid);
                    all[y * w + x] = (float)(much * (0.72 + 0.5 * grain));
                }
            byte[][] pictures = new byte[count][];
            for (int k = 0; k < count; k++)
            {
                double edge = 0.64 - 0.42 * k / Math.Max(1, count - 1), gone = k == 0 ? 0.7 : 0.93;
                for (int i = 0; i < ice.Length; i++) ice[i] = (float)(all[i] * (1 - gone * Step((crack[i] - edge) / 0.015)));
                pictures[k] = Paint(ice, w, h);
            }
            return pictures;
        }

        // Starship's frost: a thin coat of rime on bare steel, so the metal shows through. It is densest low down, where the wall has
        // been cold the longest, and thins out upwards into streaks around the level of the liquid. Meltwater and falling cold air
        // draw fine vertical runs, every steel ring takes it a little differently, and the welds stay darker.
        // The top of the picture is always the level of the liquid.
        public static byte[][] Solid(int w, int h, double tall, int rings, int count)
        {
            float[] all = new float[w * h], crack = new float[w * h], ice = new float[w * h];
            System.Threading.Tasks.Parallel.For(0, h, y =>
            {
                for (int x = 0; x < w; x++)
                {
                    double a = 2 * Math.PI * x / w, cx = Math.Cos(a), cz = Math.Sin(a), v = (y + 0.5) / h, up = v * tall * 2 * Math.PI;
                    double cloud = Fbm(cx * 1.7, up * 1.1, cz * 1.7, 123, 5), patch = Fbm(cx * 6, up * 3.2, cz * 6, 211, 4);
                    // runs that wander a little and end somewhere, not ruled lines
                    double bend = 0.10 * (Fbm(cx * 2, up * 1.7, cz * 2, 301, 3) - 0.5), bx = cx + bend, bz = cz - bend;
                    double wide = Fbm(bx * 8, up * 0.5, bz * 8, 153, 4), fine = Fbm(bx * 17, up * 1.1, bz * 17, 157, 3), grain = Fbm(cx * 70, up * 70, cz * 70, 171, 2);
                    double runs = Step((Fbm(cx * 4, up * 1.8, cz * 4, 317, 3) - 0.38) / 0.3);
                    // crystals: fine grains, clumped together into a crust where the frost is thick
                    double clump = Fbm(cx * 26, up * 22, cz * 26, 331, 3), crystal = 1 - Math.Abs(2 * Fbm(cx * 95, up * 95, cz * 95, 347, 2) - 1);
                    // the frost line: ragged and soft, drawn out into tongues, with loose specks above it
                    double level = -0.01 + 0.17 * wide + 0.09 * (fine - 0.5) + 0.07 * (patch - 0.5) + 0.05 * (clump - 0.5);
                    double line = Step((1 - v - level) / 0.10) * Step((v - 0.006 * fine) / 0.02);
                    double at = v * rings, ring = Math.Floor(at), weld = Math.Abs(at - Math.Round(at)) / rings * h;
                    double thick = 0.80 - 0.20 * v + 0.95 * (cloud - 0.5) + 0.55 * (patch - 0.5) + 0.42 * (clump - 0.5) + 0.05 * (Hash((int)ring, 3, 0, 199) - 0.5);
                    thick -= runs * (0.30 * Step((wide - 0.48) / 0.34) * (0.4 + 0.6 * v) + 0.18 * Step((fine - 0.5) / 0.35));
                    thick += 0.16 * (grain - 0.5) + 0.34 * (crystal - 0.72) - 0.09 * Step((patch - 0.35) / 0.3) * Step(1 - weld / 1.8);
                    all[y * w + x] = (float)(line * Math.Max(0.06, 0.97 * (1 - Math.Exp(-1.9 * Math.Max(0, thick) * Math.Max(0, thick) * 1.35))));
                    crack[y * w + x] = (float)(0.6 * Fbm(cx * 6, up * 5, cz * 6, 61, 4) + 0.4 * Fbm(cx * 2, up * 1.6, cz * 2, 67, 3));
                }
            });
            byte[][] pictures = new byte[count][];
            for (int k = 0; k < count; k++)
            {
                double edge = 0.72 - 0.50 * k / Math.Max(1, count - 1);
                for (int i = 0; i < ice.Length; i++) ice[i] = (float)(all[i] * (k == 0 ? 1 : 1 - 0.93 * Step((crack[i] - edge) / 0.09)));
                pictures[k] = Paint(ice, w, h, 0.97, 0.55);
            }
            return pictures;
        }

        static byte[] Paint(float[] ice, int w, int h, double cover = 0.82, double relief = 1)
        {
            byte[] px = new byte[4 * w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float here = ice[y * w + x];
                    // the relief catches light from above, thin frost lets the cold blue through
                    float rise = here - ice[Math.Min(h - 1, y + 2) * w + (x + 1) % w];
                    double light = 0.93 + 0.55 * relief * rise, thin = 1 - Math.Min(1, here);
                    int o = 4 * (y * w + x);
                    px[o] = Bright(light - 0.10 * relief * thin);
                    px[o + 1] = Bright(light - 0.045 * relief * thin);
                    px[o + 2] = Bright(light + 0.03 * relief);
                    px[o + 3] = Bright(cover * Math.Min(1, here));
                }
            return px;
        }

        // Four broken pieces of ice in a 2 x 2 sheet, n: width of one
        public static byte[] Chips(int n)
        {
            byte[] px = new byte[16 * n * n];
            for (int k = 0; k < 4; k++)
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        double u = (x + 0.5) / n * 2 - 1, v = (y + 0.5) / n * 2 - 1, far = 1;
                        // cut out by six straight breaks
                        for (int e = 0; e < 6; e++)
                        {
                            double a = (e + 0.8 * Hash(e, k, 0, 5)) * Math.PI / 3, at = 0.3 + 0.55 * Hash(e, k, 1, 5);
                            far = Math.Min(far, at - u * Math.Cos(a) - v * Math.Sin(a));
                        }
                        double relief = Fbm(u * 3 + 9 * k, v * 3, 0, 91, 4), light = 0.72 + 0.5 * (relief - 0.3) + 0.12 * (u + v) - 0.2 * Step(1 - far / 0.12);
                        int o = 4 * ((k / 2 * n + y) * 2 * n + k % 2 * n + x);
                        px[o] = Bright(light); px[o + 1] = Bright(light + 0.03); px[o + 2] = Bright(light + 0.08);
                        px[o + 3] = Bright(Step((far + 0.02) / 0.05) * 0.95);
                    }
            return px;
        }

        static byte Bright(double v) { return (byte)(255 * (v < 0 ? 0 : v > 1 ? 1 : v)); }
        static double Step(double t) { t = t < 0 ? 0 : t > 1 ? 1 : t; return t * t * (3 - 2 * t); }

        static double Fbm(double x, double y, double z, int seed, int octaves)
        {
            double sum = 0, all = 0, part = 1;
            for (int i = 0; i < octaves; i++, x *= 2.03, y *= 2.03, z *= 2.03, part *= 0.5) { sum += part * Noise(x, y, z, seed + 7 * i); all += part; }
            return sum / all;
        }

        static double Noise(double x, double y, double z, int seed)
        {
            int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y), iz = (int)Math.Floor(z);
            double fx = Step(x - ix), fy = Step(y - iy), fz = Step(z - iz), sum = 0;
            for (int q = 0; q < 8; q++)
                sum += Hash(ix + (q & 1), iy + (q >> 1 & 1), iz + (q >> 2), seed)
                    * ((q & 1) == 1 ? fx : 1 - fx) * ((q >> 1 & 1) == 1 ? fy : 1 - fy) * (q >> 2 == 1 ? fz : 1 - fz);
            return sum;
        }

        static double Hash(int x, int y, int z, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + z * 1440662683 + seed * 1274126177);
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0xffff) / 65535.0;
            }
        }
    }
}
