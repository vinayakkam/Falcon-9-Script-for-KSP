// Ground tracking camera: a tripod a few hundred metres from the launch pad that follows the rocket with a telephoto lens
// from shortly before liftoff until stage separation, Starship's booster until its boostback is over. No part or scenery is needed: it looks for a place with a clear view of
// the rocket, with the sun behind it if possible.
using System.Collections.Generic;
using UnityEngine;

namespace FalconTools
{
    static class TrackingCamera
    {
        public const string Pad = "tracking";       // View.pad of its view
        const double From = -12;                    // s before liftoff
        const float Farthest = 2500;                // m
        const float Near = 480;                     // m, trees farther away than this don't matter
        const int Scenery = 1 << 15;                // KSP's layer for buildings, statics and terrain

        static double lat, lon, alt;
        static bool placed;
        static System.Guid rocket;

        public static bool Wanted(Vessel v)
        {
            if (v == null) return false;
            if (Webcast.FindTagged(v, "upper") == null || Webcast.FindTagged(v, "core") == null) return placed && Webcast.Boostback;
            if (v.id != rocket) { rocket = v.id; placed = false; }
            return Webcast.Clock >= From;
        }

        // After the separation it follows the booster, whatever the main view shows.
        public static Vessel Target(Vessel main) { return Webcast.Boostback ? Webcast.FindTagged("core") ?? main : main; }

        static Vessel last;             // what it looked at in the last picture,
        static Vector3 lastAim, shift;  // where, seen from there, and what is left of the turn to the next one
        static float side;              // degrees that the camera has moved round to the side
        static float shown;             // length of the picture's subject

        public static bool Pose(Vessel v, out Vector3 pos, out Quaternion rot, out float fov)
        {
            CelestialBody body = v.mainBody;
            Vector3 axis = v.ReferenceTransform.up, center = v.CoM, up = v.upAxis;
            float top = 5, low = -5;
            foreach (Part p in v.parts)
            {
                string name = p.partInfo.name;
                if (name.StartsWith("AM.MLP") || name.StartsWith("launchClamp") || name.Contains("Erector")) continue;
                float at = Vector3.Dot(p.transform.position - center, axis);
                top = Mathf.Max(top, at); low = Mathf.Min(low, at);
            }
            float length = top - low + 4;
            if (!placed && !Place(v, body, up)) { pos = Vector3.zero; rot = Quaternion.identity; fov = 0; return false; }
            pos = body.GetWorldSurfacePosition(lat, lon, alt);
            // A little below the middle, so that the flame is in the picture.
            bool flying = Webcast.Clock > 0;
            Vector3 aim = center + axis * ((top + low) / 2 - (flying ? 0.22f : 0.04f) * length);
            // From the whole rocket to the booster alone the camera turns and zooms in within a few seconds.
            if (last != v)
            {
                bool same = last != null && Webcast.Boostback;
                shift = same ? last.transform.position + lastAim - aim : Vector3.zero;
                if (!same || shift.magnitude > 300) { shift = Vector3.zero; shown = length; }
                last = v;
            }
            lastAim = aim - v.transform.position;
            shift *= Mathf.Exp(-Time.deltaTime / 1.5f);
            shown = Webcast.Boostback ? Mathf.Lerp(length, shown, Mathf.Exp(-Time.deltaTime / 1.5f)) : length;
            length = shown;
            aim += shift;
            // At stage separation the rocket is more than 40 km away. The same picture is taken from closer by on the line of
            // sight: neither a lens of 0.05 degrees nor KSP's scenery that far out would work.
            float distance = (aim - pos).magnitude;
            if (distance > Farthest)
            {
                // Far out the rocket flies straight away from the pad and only its engines would be seen. The picture then moves
                // round to the side, and stays there when the stages separate and the booster turns.
                if (!Webcast.Boostback)
                    side = 70 * Mathf.SmoothStep(0, 1, (65 - Vector3.Angle(axis, aim - pos)) / 35) * Mathf.Clamp01((distance - Farthest) / 8000);
                pos = aim + Quaternion.AngleAxis(side, up) * (pos - aim) * (Farthest / distance);
                distance = Farthest;
            }
            else side = 0;
            // Seen from behind the rocket looks shorter: zoom in to match.
            float seen = Mathf.Max(0.4f, Vector3.Cross(axis, (aim - pos).normalized).magnitude);
            fov = Mathf.Clamp(2 * Mathf.Atan((flying ? 0.8f : 0.72f) * seen * length / distance) * Mathf.Rad2Deg, 0.8f, 50);
            // The operator's hands: a slow sway of a few percent of the picture.
            float t = Time.time * 0.35f;
            Vector3 dir = Quaternion.AngleAxis((Mathf.PerlinNoise(t, 0) - 0.5f) * 0.07f * fov, up)
                * Quaternion.AngleAxis((Mathf.PerlinNoise(0, t) - 0.5f) * 0.07f * fov, Vector3.Cross(up, aim - pos)) * (aim - pos);
            rot = Quaternion.LookRotation(dir, up);
            return true;
        }

        // Trees have no colliders, so no ray hits them: points all over their surfaces, one in 3 m. Both KSP's own trees and
        // those that Kerbal Konstructs sites bring along (flat panels with a vertex only at each corner).
        static List<Vector3> Trees(Vector3 center)
        {
            Dictionary<Vector3Int, Vector3> cells = new Dictionary<Vector3Int, Vector3>();
            foreach (PQSMod_LandClassScatterQuad q in Object.FindObjectsOfType<PQSMod_LandClassScatterQuad>())
                if (q.obj != null && q.obj.activeInHierarchy) Surface(q.obj.transform, q.mesh, center, cells);
            foreach (MeshRenderer r in Object.FindObjectsOfType<MeshRenderer>())
            {
                if (!r.enabled || r.gameObject.layer != 15 || r.name.IndexOf("tree", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (r.bounds.SqrDistance(center) > Near * Near) continue;
                MeshFilter f = r.GetComponent<MeshFilter>();
                if (f != null) Surface(r.transform, f.sharedMesh, center, cells);
            }
            return new List<Vector3>(cells.Values);
        }

        static void Surface(Transform tr, Mesh mesh, Vector3 center, Dictionary<Vector3Int, Vector3> cells)
        {
            if (mesh == null) return;
            if (!mesh.isReadable) { Debug.Log("[FalconTools] tree mesh " + mesh.name + " can't be read"); return; }
            Vector3[] v = mesh.vertices;
            int[] t = mesh.triangles;
            for (int i = 0; i < v.Length; i++) v[i] = tr.TransformPoint(v[i]) - center;
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], ab = v[t[i + 1]] - a, ac = v[t[i + 2]] - a;
                if (a.sqrMagnitude > Near * Near) continue;
                int n = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(ab.magnitude, ac.magnitude, (ab - ac).magnitude) / 2.5f), 1, 20);
                for (int j = 0; j <= n; j++)
                    for (int k = 0; j + k <= n; k++)
                    {
                        Vector3 p = a + ab * j / n + ac * k / n;
                        cells[Vector3Int.RoundToInt(p / 3)] = p + center;
                    }
            }
        }

        // How much of the rocket's first 150 m the trees hide from there, 0..1.
        static float Hidden(Vector3 eye, Vector3 center, Vector3 up, List<Vector3> trees)
        {
            int hidden = 0, lines = 0;
            for (float h = -15; h <= 150; h += 15, lines++)
            {
                Vector3 to = center + up * h - eye;
                float length = to.magnitude;
                Vector3 dir = to / length;
                foreach (Vector3 t in trees)
                {
                    Vector3 rel = t - eye;
                    float along = Vector3.Dot(rel, dir);
                    if (along < -3 || along > length || Vector3.Dot(rel, up) < -1) continue;
                    if ((rel - dir * along).sqrMagnitude < 12) { hidden++; break; }
                }
            }
            return hidden / (float)lines;
        }

        static bool Place(Vessel v, CelestialBody body, Vector3 up)
        {
            List<Vector3> trees = Trees(v.CoM);
            Vector3 center = v.CoM, north = Vector3.ProjectOnPlane(body.transform.up, up).normalized, east = Vector3.Cross(up, north);
            Vector3 sun = Vector3.ProjectOnPlane(Planetarium.fetch.Sun.position - body.position, up).normalized;
            float best = float.MinValue;
            Vector3 place = Vector3.zero;
            RaycastHit hit;
            for (int d = 240; d <= 440; d += 50)
                for (int a = 0; a < 360; a += 12)
                {
                    Vector3 dir = Quaternion.AngleAxis(a, up) * north, at = center + dir * d;
                    if (!Physics.Raycast(at + up * 150, -up, out hit, 400, Scenery, QueryTriggerInteraction.Ignore)) continue;
                    if (body.GetAltitude(hit.point) < 2) continue;                         // the sea
                    Vector3 eye = hit.point + up * 2.5f;
                    float level = Vector3.Dot(hit.point - center, up);
                    if (level > 5) continue;                                              // a roof
                    if (Physics.Linecast(eye, center, Scenery, QueryTriggerInteraction.Ignore)) continue;
                    if (Physics.Linecast(eye, center + up * 150, Scenery, QueryTriggerInteraction.Ignore)) continue;
                    bool foot = !Physics.Linecast(eye, center - up * 14, Scenery, QueryTriggerInteraction.Ignore);
                    // The rocket flies east: from the north or south it crosses the picture. The sun from behind.
                    float score = (foot ? 1 : 0) - Mathf.Abs(Vector3.Dot(dir, east)) * 1.2f - Mathf.Abs(Vector3.Angle(dir, sun) - 35) / 70 - Mathf.Abs(d - 340) / 600f;
                    if (score <= best) continue;
                    score -= 4 * Hidden(eye, center, up, trees);
                    if (score > best) { best = score; place = eye; }
                }
            if (best == float.MinValue) return false;
            body.GetLatLonAlt(place, out lat, out lon, out alt);
            placed = true;
            Debug.Log("[FalconTools] tracking camera " + (place - center).magnitude.ToString("F0") + " m from the rocket, score " + best.ToString("F2") + ", " + trees.Count + " tree points");
            return true;
        }
    }
}
