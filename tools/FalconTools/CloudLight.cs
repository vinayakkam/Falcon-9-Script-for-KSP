// Light and shadow inside the launch cloud. The smoke is added up in a coarse grid around the pad. Every wisp then gets as much
// sunlight as the smoke between it and the sun lets through, light from the sky from above, and the glow of the flames nearby.
// That makes one solid, shaded body out of thousands of flat pictures.
using System.Collections.Generic;
using UnityEngine;

namespace FalconTools
{
    public class CloudLight
    {
        const int N = 36, H = 16;     // cells across and up
        const float Cell = 11;        // m
        readonly float[] smoke = new float[N * H * N];
        ParticleSystem.Particle[] buffer = new ParticleSystem.Particle[0];
        Vector3 x, y, z, corner;

        // flames: where the exhaust leaves the engines, glow 0..1; mouth: open end of the trench the fire runs through, hot 0..1
        public void Shade(List<ParticleSystem> clouds, Vector3 pad, Vector3 up, Vector3 sun, float day, Vector3 flames, Vector3 mouth, float hot, float glow)
        {
            y = up;
            x = Vector3.Cross(up, Mathf.Abs(up.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            z = Vector3.Cross(x, y);
            corner = pad - (x + z) * (N * Cell / 2) - y * Cell * 2;
            System.Array.Clear(smoke, 0, smoke.Length);
            foreach (ParticleSystem ps in clouds)
            {
                int n = Read(ps);
                for (int i = 0; i < n; i++)
                {
                    float size = buffer[i].GetCurrentSize(ps) / 18;
                    Add(World(ps, buffer[i].position), size * size * buffer[i].GetCurrentColor(ps).a / 255f);
                }
            }
            float sunny = Mathf.Lerp(0, 0.45f, day), sky = Mathf.Lerp(0.07f, 0.6f, day);
            // The fire in the trench starts below the pad, however high the rocket is.
            Vector3 start = flames - up * Vector3.Dot(flames - mouth, up), trench = mouth - start;
            float length2 = Mathf.Max(1, trench.sqrMagnitude);
            foreach (ParticleSystem ps in clouds)
            {
                int n = Read(ps);
                for (int i = 0; i < n; i++)
                {
                    Vector3 p = World(ps, buffer[i].position);
                    float lit = Mathf.Exp(-0.085f * (At(p + sun * 9) + At(p + sun * 20) + At(p + sun * 33)));
                    float open = 0.58f + 0.42f * Mathf.Exp(-0.08f * (At(p + up * 11) + At(p + up * 24)));
                    float s = Mathf.Clamp01(Vector3.Dot(p - start, trench) / length2);
                    float fire = glow * Mathf.Max(Mathf.Exp(-(p - flames).magnitude / 28 - 0.04f * At((p + flames) / 2)),    // dimmed by the smoke between
                        hot * 1.1f * (1 - 0.95f * s) * Mathf.Exp(-(p - start - trench * s).magnitude / 9f));
                    float own = 1 - 0.7f * Mathf.Clamp01(fire);    // burning gas shows its own colour, not the daylight on it
                    buffer[i].startColor = new Color(
                        Mathf.Clamp01((sky * 0.93f * open + sunny * lit) * own + 1f * fire),
                        Mathf.Clamp01((sky * 0.98f * open + sunny * 0.96f * lit) * own + 0.8f * fire),
                        Mathf.Clamp01((sky * 1.08f * open + sunny * 0.9f * lit) * own + 0.56f * fire), 1);
                }
                ps.SetParticles(buffer, n);
            }
        }

        int Read(ParticleSystem ps)
        {
            if (buffer.Length < ps.main.maxParticles) buffer = new ParticleSystem.Particle[ps.main.maxParticles];
            return ps.GetParticles(buffer);
        }

        static Vector3 World(ParticleSystem ps, Vector3 local) { return ps.transform.position + ps.transform.rotation * local; }

        // Both spread over the eight cells around the point, so that no cell shows.
        void Add(Vector3 p, float much)
        {
            int i, j, k; float a, b, c;
            if (!Find(p, out i, out j, out k, out a, out b, out c)) return;
            for (int q = 0; q < 8; q++)
                smoke[Index(i + (q & 1), j + (q >> 1 & 1), k + (q >> 2))] += much * Part(q, a, b, c);
        }

        float At(Vector3 p)
        {
            int i, j, k; float a, b, c, sum = 0;
            if (!Find(p, out i, out j, out k, out a, out b, out c)) return 0;
            for (int q = 0; q < 8; q++)
                sum += smoke[Index(i + (q & 1), j + (q >> 1 & 1), k + (q >> 2))] * Part(q, a, b, c);
            return sum;
        }

        static int Index(int i, int j, int k) { return (k * H + j) * N + i; }
        static float Part(int q, float a, float b, float c)
        {
            return ((q & 1) == 1 ? a : 1 - a) * ((q >> 1 & 1) == 1 ? b : 1 - b) * (q >> 2 == 1 ? c : 1 - c);
        }

        bool Find(Vector3 p, out int i, out int j, out int k, out float a, out float b, out float c)
        {
            p -= corner;
            a = Vector3.Dot(p, x) / Cell; b = Vector3.Dot(p, y) / Cell; c = Vector3.Dot(p, z) / Cell;
            i = Mathf.FloorToInt(a); j = Mathf.FloorToInt(b); k = Mathf.FloorToInt(c);
            a -= i; b -= j; c -= k;
            return i >= 0 && j >= 0 && k >= 0 && i < N - 1 && j < H - 1 && k < N - 1;
        }
    }
}
