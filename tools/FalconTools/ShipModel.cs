// The attitude globe on the overlay: a small solid Starship inside a glass globe with the horizon as a disc and a mark for north.
// The ship is turned like the real one and its flaps stand like the real ones. Seen from a little above, looking north-northeast.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace FalconTools
{
    public class ShipModel
    {
        public struct Face { public Vector2 a, b, c; public Color ca, cb, cc; public float depth; }
        public readonly List<Face> faces = new List<Face>();

        // Model axes: x to the right side, y away from the heat shield, z to the nose. In radii of the ship.
        const float Tail = -5.6f, Shoulder = 2.3f, Tip = 5.6f;
        const int Around = 40;
        public const float Globe = 6.5f;              // radius of the globe
        const float Above = 17, Heading = 25;         // deg: where it is seen from
        public Vector2 north;                         // place of the N
        static readonly Vector3 Sun = new Vector3(-0.45f, 0.75f, -0.5f).normalized;     // on the screen: from the upper left, a little from the front
        static readonly Vector3 Glance = (Sun + new Vector3(0, 0, -1)).normalized;

        Vector3 right, away, nose;

        // The arms of the tower as the vehicle sees them: metres from its middle, x east, y up, z north.
        public struct Arms { public bool there; public Vector3 root, toward; public float open; }
        const float Hull = 2.835f;                      // m, one radius
        public bool booster;                            // Super Heavy instead of the ship
        float Zoom { get { return booster ? 0.8f : 1; } }

        // Two beams that swing in from both sides. What reaches out of the globe is left out, so they rise into it from below.
        void AddArms(Arms t)
        {
            Vector3 way = new Vector3(t.toward.x, 0, t.toward.z).normalized, side = Vector3.Cross(Vector3.up, way);
            float scale = Zoom / Hull;
            for (int s = -1; s <= 1; s += 2)
            {
                float turn = s * t.open / 2 * Mathf.Deg2Rad;
                Vector3 along = way * Mathf.Cos(turn) + side * Mathf.Sin(turn), across = Vector3.Cross(Vector3.up, along);
                Vector3 start = t.root + side * s * 3.75f;
                for (int i = 0; i < 40; i++)
                {
                    Vector3 mid = start + along * (i * 0.5f + 0.25f);
                    if ((mid * scale).magnitude > Globe - 0.15f) continue;
                    float g = i / 2 % 2 == 0 ? 0.62f : 0.44f;       // light and dark like a truss
                    Box(mid * scale, along * 0.26f * scale, across * 0.6f * scale, Vector3.up * 0.95f * scale, new Color(g, g, g));
                }
            }
        }

        void Box(Vector3 mid, Vector3 a, Vector3 b, Vector3 c, Color col)
        {
            Vector3[] h = { a, b, c };
            for (int k = 0; k < 3; k++)
                for (int s = -1; s <= 1; s += 2)
                {
                    Vector3 n = h[k] * s, u = h[(k + 1) % 3], v = h[(k + 2) % 3];
                    if (See(n).z > 0) continue;
                    float light = k == 2 ? 1.25f : k == 1 ? 1 : 0.8f;
                    Color d = new Color(col.r * light, col.g * light, col.b * light);
                    Vector3 p0 = See(mid + n - u - v), p1 = See(mid + n + u - v), p2 = See(mid + n + u + v), p3 = See(mid + n - u + v);
                    Raw(p0, p1, p2, d);
                    Raw(p0, p2, p3, d);
                }
        }

        void Raw(Vector3 a, Vector3 b, Vector3 c, Color col) { faces.Add(new Face { a = a, b = b, c = c, ca = col, cb = col, cc = col, depth = (a.z + b.z + c.z) / 3 }); }

        // Directions given as x east, y up, z north. Everything ends up in 'faces' in the order for drawing.
        public void BuildGlobe(Vector3 noseDir, Vector3 awayDir, Vector3 course, float flapFore, float flapAft, float flame, Arms arms, bool caught)
        {
            Build(See(noseDir), See(awayDir), flapFore, flapAft, flame);
            if (arms.there)
            {
                AddArms(arms);
                faces.Sort((p, q) => q.depth.CompareTo(p.depth));
            }
            List<Face> ship = new List<Face>(faces);
            faces.Clear();
            Color glass = new Color(0.035f, 0.037f, 0.042f, 0.8f), plane = new Color(0.75f, 0.77f, 0.8f, 0.13f);
            Color rim = new Color(1, 1, 1, 0.42f), faint = new Color(1, 1, 1, 0.16f);
            const int n = 72;
            for (int i = 0; i < n; i++) Flat(Vector2.zero, Round(i, n), Round(i + 1, n), glass);
            foreach (Face p in ship) if (Height(p) < 0) faces.Add(p);
            for (int i = 0; i < n; i++) Flat(Vector2.zero, Ground(i, n), Ground(i + 1, n), plane);
            Line(See(Vector3.forward * Globe), See(Vector3.back * Globe), 0.09f, faint);
            Line(See(Vector3.right * Globe), See(Vector3.left * Globe), 0.09f, faint);
            if (course != Vector3.zero) Line(Vector3.zero, See(course.normalized * Globe), 0.16f, new Color(1, 1, 1, 0.8f));     // where it is flying to
            foreach (Face p in ship) if (Height(p) >= 0) faces.Add(p);
            for (int i = 0; i < n; i++) Line(Ground(i, n), Ground(i + 1, n), 0.12f, rim);
            for (int i = 0; i < n; i++) Line(Round(i, n), Round(i + 1, n), caught ? 0.34f : 0.14f, caught ? Color.white : rim);
            north = See(Vector3.forward * Globe);
        }

        static Vector3 See(Vector3 d)
        {
            float h = Heading * Mathf.Deg2Rad, t = Above * Mathf.Deg2Rad;
            float x = d.x * Mathf.Cos(h) - d.z * Mathf.Sin(h), into = d.x * Mathf.Sin(h) + d.z * Mathf.Cos(h);
            return new Vector3(x, d.y * Mathf.Cos(t) + into * Mathf.Sin(t), into * Mathf.Cos(t) - d.y * Mathf.Sin(t));
        }

        static float Height(Face p)     // above the plane of the horizon
        {
            return (p.a.y + p.b.y + p.c.y) / 3 * Mathf.Cos(Above * Mathf.Deg2Rad) - p.depth * Mathf.Sin(Above * Mathf.Deg2Rad);
        }

        static Vector2 Round(int i, int n) { float a = 2 * Mathf.PI * i / n; return new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Globe; }

        static Vector2 Ground(int i, int n) { Vector2 p = Round(i, n); return See(new Vector3(p.x, 0, p.y)); }

        void Flat(Vector2 a, Vector2 b, Vector2 c, Color col) { faces.Add(new Face { a = a, b = b, c = c, ca = col, cb = col, cc = col }); }

        void Line(Vector2 a, Vector2 b, float w, Color col)
        {
            Vector2 d = (b - a).normalized * w / 2, q = new Vector2(-d.y, d.x);
            Flat(a + q, a - q, b - q, col);
            Flat(a + q, b - q, b + q, col);
        }

        // The three axes of the ship on the screen: x right, y up, z into it.
        void Build(Vector3 noseDir, Vector3 awayDir, float flapFore, float flapAft, float flame)
        {
            nose = noseDir.normalized;
            away = Vector3.ProjectOnPlane(awayDir, nose).normalized;
            right = Vector3.Cross(away, nose);
            faces.Clear();

            // rings from the tail to the tip of the nose
            const int body = 20, tip = 14;
            for (int i = 0; i < body + tip; i++)
            {
                float z0 = Z(i, body, tip), z1 = Z(i + 1, body, tip), r0 = Radius(z0), r1 = Radius(z1);
                if (booster) { z0 = Mathf.Lerp(-7.7f, 7.7f, i / (float)(body + tip)); z1 = Mathf.Lerp(-7.7f, 7.7f, (i + 1f) / (body + tip)); r0 = r1 = 1; }
                for (int k = 0; k < Around; k++)
                {
                    float a0 = 2 * Mathf.PI * k / Around, a1 = 2 * Mathf.PI * (k + 1) / Around;
                    Vector3 p00 = At(a0, r0, z0), p01 = At(a1, r0, z0), p10 = At(a0, r1, z1), p11 = At(a1, r1, z1);
                    Vector3 n0 = Turn(Normal(a0, z0, z1, r0, r1)), n1 = Turn(Normal(a1, z0, z1, r0, r1));
                    if (n0.z + n1.z > 0.02f) continue;                         // the far side
                    bool shield = !booster && Mathf.Sin((a0 + a1) / 2) < 0.1f;
                    Color c0 = Shade(n0, shield), c1 = Shade(n1, shield);
                    if (!shield && i < body && i % 4 > 1) { c0 *= 0.93f; c1 *= 0.93f; c0.a = c1.a = 1; }     // weld rings
                    Add(p00, p01, p11, c0, c1, c1);
                    Add(p00, p11, p10, c0, c1, c0);
                }
            }
            // engine bay, or the top of the booster
            float tail = booster ? -7.7f : Tail, cap = nose.z > 0 ? tail : 7.7f;
            if (nose.z > 0 || booster)
                for (int k = 0; k < Around; k++)
                {
                    Color dark = nose.z > 0 ? new Color(0.22f, 0.22f, 0.23f) : new Color(0.36f, 0.36f, 0.37f);
                    Add(new Vector3(0, 0, cap), At(2 * Mathf.PI * k / Around, 1, cap), At(2 * Mathf.PI * (k + 1) / Around, 1, cap), dark, dark, dark);
                }
            if (booster) for (int i = 0; i < 4; i++) GridFin(Mathf.Deg2Rad * (i < 2 ? 30 + 120 * i : 90 + 120 * (i - 1)));
            else for (int side = -1; side <= 1; side += 2)
            {
                Flap(side, 0.05f, flapAft, new[] { new Vector2(0, -5.5f), new Vector2(1.55f, -5.35f), new Vector2(1.55f, -3.7f), new Vector2(0, -1.7f) });
                Flap(side, 0.42f, flapFore, new[] { new Vector2(-0.12f, 2.3f), new Vector2(1.0f, 2.45f), new Vector2(0.95f, 3.2f), new Vector2(-0.42f, 4.5f) });
            }
            if (flame > 0)
            {
                Color hot = new Color(1, 0.93f, 0.85f, 0.95f), gone = new Color(0.75f, 0.55f, 1, 0);
                Vector3 end = new Vector3(0, 0, tail - 1.2f - 2.6f * flame);
                for (int k = 0; k < 12; k++) Add(At(2 * Mathf.PI * k / 12, 0.5f, tail), At(2 * Mathf.PI * (k + 1) / 12, 0.5f, tail), end, hot, hot, gone);
            }
            faces.Sort((p, q) => q.depth.CompareTo(p.depth));     // the far ones first
        }

        static float Z(int i, int body, int tip)
        {
            if (i <= body) return Mathf.Lerp(Tail, Shoulder, i / (float)body);
            return Mathf.Lerp(Shoulder, Tip, Mathf.Sin(0.5f * Mathf.PI * (i - body) / tip));
        }

        static float Radius(float z)
        {
            if (z <= Shoulder) return 1;
            float t = (z - Shoulder) / (Tip - Shoulder);
            return Mathf.Sqrt(Mathf.Max(0, 1 - Mathf.Pow(t, 2.1f)));
        }

        static Vector3 At(float a, float r, float z) { return new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, z); }

        static Vector3 Normal(float a, float z0, float z1, float r0, float r1)
        {
            float slope = (r0 - r1) / Mathf.Max(0.001f, z1 - z0);
            return new Vector3(Mathf.Cos(a), Mathf.Sin(a), slope).normalized;
        }

        // A lattice that stands out from the hull near the top, flat across the direction of flight.
        void GridFin(float a)
        {
            Vector3 radial = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0), across = new Vector3(-radial.y, radial.x, 0);
            const float wide = 0.75f, reach = 1.5f, z = 7.1f, half = 0.14f;
            const int cut = 5;
            Color top = new Color(0.34f, 0.34f, 0.35f), hole = new Color(0.12f, 0.12f, 0.13f), edge = new Color(0.26f, 0.26f, 0.27f);
            for (int i = 0; i < cut; i++)
                for (int k = 0; k < cut; k++)
                    for (int s = -1; s <= 1; s += 2)
                    {
                        if (Turn(new Vector3(0, 0, s)).z > 0) continue;
                        Vector3 p = radial * (0.95f + reach * i / cut) + across * wide * (2f * k / cut - 1) + new Vector3(0, 0, z + s * half), u = radial * reach / cut, v = across * 2 * wide / cut;
                        Color c = (i + k) % 2 == 0 ? top : hole;
                        Add(p, p + u, p + u + v, c, c, c);
                        Add(p, p + u + v, p + v, c, c, c);
                    }
            Vector3 h = new Vector3(0, 0, half);
            Vector3[] rim = { radial * 0.95f - across * wide, radial * (0.95f + reach) - across * wide, radial * (0.95f + reach) + across * wide, radial * 0.95f + across * wide };
            for (int i = 0; i < 3; i++)
            {
                Vector3 a0 = rim[i] + new Vector3(0, 0, z), a1 = rim[i + 1] + new Vector3(0, 0, z);
                Add(a0 - h, a1 - h, a1 + h, edge, edge, edge);
                Add(a0 - h, a1 + h, a0 + h, edge, edge, edge);
            }
        }

        // A plate on a hinge along the hull, folded so many degrees away from the heat shield.
        void Flap(int side, float hinge, float folded, Vector2[] shape)
        {
            Vector3 root = new Vector3(side * Mathf.Cos(hinge), Mathf.Sin(hinge), 0) * 0.97f;
            float f = Mathf.Deg2Rad * Mathf.Clamp(folded, 0, 90);
            Vector3 along = new Vector3(side * Mathf.Cos(f), Mathf.Sin(f), 0), up = new Vector3(-side * Mathf.Sin(f), Mathf.Cos(f), 0);
            const float half = 0.06f;
            Vector3[] top = new Vector3[4], low = new Vector3[4];
            for (int i = 0; i < 4; i++)
            {
                Vector3 p = root + along * shape[i].x + new Vector3(0, 0, shape[i].y);
                top[i] = p + up * half; low[i] = p - up * half;
            }
            Plate(top, Turn(up), false);
            Plate(low, Turn(-up), true);
            for (int i = 0; i < 3; i++)
            {
                Color edge = new Color(0.42f, 0.43f, 0.45f);
                Add(top[i], low[i], low[i + 1], edge, edge, edge);
                Add(top[i], low[i + 1], top[i + 1], edge, edge, edge);
            }
        }

        void Plate(Vector3[] p, Vector3 n, bool shield)
        {
            if (n.z > 0) return;
            Color c = Shade(n, shield);
            const int cut = 6;      // small pieces, so that they sort properly against the hull
            for (int i = 0; i < cut; i++)
                for (int k = 0; k < cut; k++)
                {
                    Vector3 a = On(p, i, k, cut), b = On(p, i + 1, k, cut), d = On(p, i + 1, k + 1, cut), e = On(p, i, k + 1, cut);
                    Add(a, b, d, c, c, c);
                    Add(a, d, e, c, c, c);
                }
        }

        static Vector3 On(Vector3[] p, int i, int k, int cut)
        {
            float u = i / (float)cut, v = k / (float)cut;
            return Vector3.Lerp(Vector3.Lerp(p[0], p[1], u), Vector3.Lerp(p[3], p[2], u), v);
        }

        Vector3 Turn(Vector3 m) { return right * m.x + away * m.y + nose * m.z; }

        static Color Shade(Vector3 n, bool shield)
        {
            float light = Mathf.Clamp01(Vector3.Dot(n, Sun)), shine = Mathf.Pow(Mathf.Clamp01(Vector3.Dot(n, Glance)), 24);
            float g = shield ? 0.15f + 0.16f * light + 0.08f * shine : 0.34f + 0.36f * light + 0.3f * shine;
            return new Color(Mathf.Min(1, g), Mathf.Min(1, g * 1.005f), Mathf.Min(1, g * 1.03f), 1);
        }

        void Add(Vector3 a, Vector3 b, Vector3 c, Color ca, Color cb, Color cc)
        {
            a = Turn(a) * Zoom; b = Turn(b) * Zoom; c = Turn(c) * Zoom;
            faces.Add(new Face { a = a, b = b, c = c, ca = ca, cb = cb, cc = cc, depth = (a.z + b.z + c.z) / 3 });
        }
    }
}
