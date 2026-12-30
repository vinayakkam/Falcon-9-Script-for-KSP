// Cameras at the landing spots, like the ones on SpaceX's droneships and landing zones: one for every booster that comes
// back, wherever it lands (droneship, landing zones, VAB roof and helipads, saved pads). The mission script writes the
// targets to webcast.txt ("pad_core=name;latitude;longitude;altitude"). The camera needs no part or scenery: it looks for
// a free place beside the pad with raycasts, with the sun behind it if possible. It follows the booster down with a
// telephoto lens and opens to a wide view of the pad for the touchdown.
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace FalconTools
{
    static class PadCamera
    {
        const float ShowBelow = 6000, ShowWithin = 5000;   // m above and beside the pad
        const int Scenery = 1 << 15;                       // KSP's layer for buildings, statics and terrain

        class Spot { public double lat, lon, alt, padAlt; }
        static readonly Dictionary<string, Spot> Spots = new Dictionary<string, Spot>();

        static bool Target(string tag, out string name, out double lat, out double lon, out double alt)
        {
            name = null; lat = lon = alt = 0;
            string spec;
            if (!Webcast.Pads.TryGetValue(tag, out spec)) return false;
            string[] p = spec.Split(';');
            if (p.Length < 4) return false;
            name = p[0].Replace("Fun:", "").Trim();
            return Number(p[1], out lat) && Number(p[2], out lon) && Number(p[3], out alt);
        }

        static bool Number(string s, out double v)
        {
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
        }

        // Label of the view if the booster is on its own and close to its landing spot, else null.
        public static string Label(string tag, Vessel v)
        {
            string name; double lat, lon, alt;
            if (v == null || !v.loaded || tag != "upper" && Webcast.FindTagged(v, "upper") != null || tag == "upper" && Webcast.FindTagged(v, "core") != null || tag != "core" && Webcast.FindTagged(v, "core") != null) return null;
            if (!Target(tag, out name, out lat, out lon, out alt)) return null;
            Vector3d pad = v.mainBody.GetWorldSurfacePosition(lat, lon, alt);
            Vector3d up = (pad - v.mainBody.position).normalized, to = (Vector3d)v.CoM - pad;
            double h = Vector3d.Dot(to, up);
            if (h > ShowBelow || h < -50 || (to - h * up).magnitude > ShowWithin || v.verticalSpeed > 30) return null;
            return name.ToUpperInvariant() + " CAMERA";
        }

        public static bool Pose(string tag, Vessel v, out Vector3 pos, out Quaternion rot, out float fov)
        {
            pos = Vector3.zero; rot = Quaternion.identity; fov = 60;
            string name; double lat, lon, alt;
            if (!Target(tag, out name, out lat, out lon, out alt)) return false;
            CelestialBody body = v.mainBody;
            double facing;
            string[] spec = Webcast.Pads[tag].Split(';');
            if (spec.Length > 4 && Number(spec[4], out facing)) { Tower(body.GetWorldSurfacePosition(lat, lon, alt), (float)facing, body, v, out pos, out rot, out fov); return true; }
            string key = Webcast.Pads[tag];
            Spot s;
            if (!Spots.TryGetValue(key, out s))
            {
                bool sure;
                s = Find(body, lat, lon, alt, out sure);
                // The scenery may still be loading: search again as long as the booster is high.
                if (sure || v.altitude - alt < 1500)
                {
                    Spots[key] = s;
                    Debug.Log("[FalconTools] camera at " + name + (sure ? "" : " (no free place found, above the ground)"));
                }
            }
            pos = body.GetWorldSurfacePosition(s.lat, s.lon, s.alt);
            Vector3 pad = body.GetWorldSurfacePosition(lat, lon, s.padAlt), up = (pad - (Vector3)body.position).normalized;
            Vector3 ahead = Vector3.ProjectOnPlane(pad - pos, up).normalized;
            Vector3 right = Vector3.Cross(up, ahead);        // the camera only tilts and pans a little, it never rolls
            Vector3 to = v.CoM - pos;
            float height = Vector3.Dot(v.CoM - pad, up);
            float low = Mathf.InverseLerp(70, 25, height);
            float aim = Mathf.Lerp(42, 24, low) * Mathf.Deg2Rad;
            Vector3 wide = ahead * Mathf.Cos(aim) + up * Mathf.Sin(aim);
            float t = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(420, 140, height));
            Vector3 dir = Vector3.Slerp(to.normalized, wide, t);
            float tele = Mathf.Clamp(2 * Mathf.Atan(32 / to.magnitude) * Mathf.Rad2Deg, 1.5f, 60);
            fov = Mathf.Lerp(tele, Mathf.Lerp(84, 66, low), t);
            // The booster never leaves the picture on the way from one to the other.
            float off = Vector3.Angle(dir, to), most = fov * 0.32f;
            if (off > most) dir = Vector3.RotateTowards(dir, to.normalized, (off - most) * Mathf.Deg2Rad, 0);
            rot = Quaternion.LookRotation(dir, Vector3.Cross(dir, right));
            return true;
        }

        // The launch tower: beside the open side of the arms, a little above them, on the side where the sun is behind the camera.
        // It follows the booster down and shows arms and booster together for the catch.
        static void Tower(Vector3 caught, float facing, CelestialBody body, Vessel v, out Vector3 pos, out Quaternion rot, out float fov)
        {
            Vector3 up = (caught - (Vector3)body.position).normalized, north = Vector3.ProjectOnPlane(body.transform.up, up).normalized;
            Vector3 open = Quaternion.AngleAxis(facing, up) * north, side = Vector3.Cross(up, open);
            if (Vector3.Dot(Planetarium.fetch.Sun.position - body.position, side) < 0) side = -side;
            pos = caught + side * 52 + open * 42 + up * 24;
            Vector3 to = v.CoM - pos, arms = caught + up * 4 - pos;
            float near = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(260, 60, (v.CoM - caught).magnitude));
            Vector3 dir = Vector3.Slerp(to.normalized, arms.normalized, near);
            fov = Mathf.Lerp(Mathf.Clamp(2 * Mathf.Atan(34 / to.magnitude) * Mathf.Rad2Deg, 1.5f, 60), 56, near);
            float off = Vector3.Angle(dir, to), most = fov * 0.3f;
            if (off > most) dir = Vector3.RotateTowards(dir, to.normalized, (off - most) * Mathf.Deg2Rad, 0);
            rot = Quaternion.LookRotation(dir, up);
        }

        // Fixed on the front edge of the tower's roof, looking down on the arms. It never turns. It takes the place of the booster's own
        // view as soon as the booster has come into its picture, and stays until the end of the catch.
        public const string Mast = "tower_top";
        const float MastView = 72;      // deg
        const float Roof = 9.7f, Edge = 9.8f, Bracket = 1.6f, BoosterTop = 18;   // m: roof above the origin of the tower's top part, how far out the lens is, just past the front corner and what stands on it, and above the roof; booster above the middle of its tank
        static Part towerTop;
        static bool mastOn;

        public static bool MastWanted(Vessel v)
        {
            Vector3 pos; Quaternion rot; float fov;
            if (!Webcast.TowerCatch || v == null || !v.loaded || !MastPose(v, out pos, out rot, out fov)) return mastOn = false;
            Part tank = Webcast.FindTagged(v, Webcast.TowerTag);
            if (tank == null) return mastOn = false;
            Vector3 top = tank.transform.position + (Vector3)v.upAxis * BoosterTop - pos;
            float off = Vector3.Angle(rot * Vector3.forward, top);
            if (top.magnitude > 120) mastOn = false;
            else if (off < MastView / 2 - 2) mastOn = true;
            return mastOn;
        }

        public static bool MastPose(Vessel v, out Vector3 pos, out Quaternion rot, out float fov)
        {
            pos = Vector3.zero; rot = Quaternion.identity; fov = MastView;
            string name; double lat, lon, alt, facing = 0;
            if (!Target(Webcast.TowerTag, out name, out lat, out lon, out alt)) return false;
            string[] spec = Webcast.Pads[Webcast.TowerTag].Split(';');
            if (spec.Length > 4) Number(spec[4], out facing);
            CelestialBody body = v.mainBody;
            Vector3 caught = body.GetWorldSurfacePosition(lat, lon, alt), up = (caught - (Vector3)body.position).normalized;
            Vector3 open = Quaternion.AngleAxis((float)facing, up) * Vector3.ProjectOnPlane(body.transform.up, up).normalized;
            if (towerTop == null)
                foreach (Vessel o in FlightGlobals.VesselsLoaded)
                    if (towerTop == null) towerTop = o.parts.Find(p => p.partInfo.name.StartsWith("SLE.SS.OLIT.Top") || p.partInfo.name.StartsWith("OLIT.2"));
            pos = towerTop != null ? towerTop.transform.position + up * (Roof + Bracket) + open * Edge : caught - open * 20 + up * 22;
            Vector3 look = caught + up * 15 - pos;       // the catch pins of the caught booster
            rot = Quaternion.LookRotation(look, Vector3.ProjectOnPlane(open, look));
            return true;
        }

        // Under the launch mount, looking up at Super Heavy's engines while they light one group after the other. It is fixed
        // to the inner side of one of the mount's legs, beside the flames, and stays there when the rocket leaves.
        public const string Mount = "mount";
        const float MountFrom = -12, MountTo = 7;       // s of the mission clock
        static Part mountOf;
        static Vector3 mountEye, mountLook;             // in the coordinates of the mount
        static float mountView = 60;                    // deg

        public static bool MountWanted(Vessel v)
        {
            if (Webcast.Clock < MountFrom || Webcast.Clock > MountTo) { mountOf = null; return false; }
            if (mountOf != null) return true;
            Part engines = v.parts.Find(p => p.partInfo.name.EndsWith("BOOSTER.CLUSTER")), mount = null;
            foreach (Vessel o in FlightGlobals.VesselsLoaded)
                if (mount == null) mount = o.parts.Find(p => p.partInfo.name.StartsWith("SLE.SS.OLM") || p.partInfo.name.StartsWith("OLM.B2"));
            if (engines == null || mount == null) return false;
            Vector3 up = v.upAxis, aside = Vector3.ProjectOnPlane(mount.transform.right, up).normalized, at = Vector3.zero;
            List<Vector3> nozzles = new List<Vector3>();
            foreach (PartModule m in engines.Modules)
                if (m is ModuleEngines)
                    foreach (Transform t in ((ModuleEngines)m).thrustTransforms) if (!nozzles.Exists(n => (n - t.position).magnitude < 0.05f)) nozzles.Add(t.position);
            if (nozzles.Count == 0) nozzles.Add(engines.transform.position - up * 2);
            foreach (Vector3 n in nozzles) at += n / nozzles.Count;
            // The mount's collision shapes are rough: for this search it gets exact ones, made from what one sees of it.
            const int Free = 31;
            List<GameObject> exact = new List<GameObject>();
            foreach (Vessel o in FlightGlobals.VesselsLoaded)
                foreach (Part p in o.parts)
                {
                    string part = p.partInfo.name;
                    if (part.StartsWith("SEP") || !part.StartsWith("SLE") && !part.StartsWith("OLM") && !part.StartsWith("OLIT")) continue;
                    foreach (MeshFilter f in p.FindModelComponents<MeshFilter>())
                    {
                        MeshRenderer r = f.GetComponent<MeshRenderer>();
                        if (r == null || !r.enabled || !f.gameObject.activeInHierarchy || f.sharedMesh == null || !f.sharedMesh.isReadable || (r.bounds.ClosestPoint(at) - at).magnitude > 16) continue;
                        GameObject g = new GameObject("FalconTools exact") { layer = Free };
                        g.transform.position = f.transform.position;
                        g.transform.rotation = f.transform.rotation;
                        g.transform.localScale = f.transform.lossyScale;
                        g.AddComponent<MeshCollider>().sharedMesh = f.sharedMesh;
                        exact.Add(g);
                    }
                }
            Physics.SyncTransforms();
            bool behind = Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces = true;
            // Outwards from under the engines until there is a leg: the lens sits on its inner side, as high as it still sees all engines.
            Vector3 best = at - up * 5 + aside * 4;
            float bestScore = float.MinValue, bestDeep = 0;
            int bestSeen = 0;
            RaycastHit hit;
            for (int a = 0; a < 360; a += 4)
                for (float d = 1.5f; d < 8; d += 0.5f)
                {
                    Vector3 way = Quaternion.AngleAxis(a, up) * aside;
                    if (!Physics.Raycast(at - up * d, way, out hit, 9, 1 << Free) || hit.distance < 2.6f) continue;
                    float leg = hit.distance;
                    if (!Physics.Raycast(at - up * (d + 1.2f), way, out hit, 10, 1 << Free) || Mathf.Abs(hit.distance - leg) > 1.5f) continue;      // it goes on downwards: a leg, not the ring
                    Vector3 eye = at - up * d + way * (leg - 0.35f);
                    if (Physics.CheckSphere(eye, 0.2f, 1 << Free)) continue;
                    int seen = 0;
                    foreach (Vector3 n in nozzles) if (!Physics.Linecast(eye, n - up * 0.15f, 1 << Free)) seen++;
                    float score = seen - 0.5f * Mathf.Abs(d - 2.6f);       // near the top of the leg, but not so close that the nearest nozzles fill the picture
                    if (score > bestScore) { bestScore = score; best = eye; bestSeen = seen; bestDeep = d; }
                }
            Physics.queriesHitBackfaces = behind;
            foreach (GameObject g in exact) Object.DestroyImmediate(g);
            // Tilted so that the engines fill the picture.
            Vector3 look = Vector3.zero;
            foreach (Vector3 n in nozzles) look += (n - best).normalized;
            Quaternion turned = Quaternion.LookRotation(look, up);
            for (int pass = 0; pass < 3; pass++)
            {
                float left = 9, right = -9, low = 9, high = -9;
                foreach (Vector3 n in nozzles)
                {
                    Vector3 q = Quaternion.Inverse(turned) * (n - best);
                    left = Mathf.Min(left, q.x / q.z); right = Mathf.Max(right, q.x / q.z);
                    low = Mathf.Min(low, q.y / q.z); high = Mathf.Max(high, q.y / q.z);
                }
                turned = Quaternion.LookRotation(turned * new Vector3((left + right) / 2, (low + high) / 2, 1), up);
                mountView = Mathf.Clamp(2 * Mathf.Atan(Mathf.Max((high - low) / 2, (right - left) / 2 * 9 / 16) * 1.25f) * Mathf.Rad2Deg, 30, 95);
            }
            mountOf = mount;
            mountEye = mount.transform.InverseTransformPoint(best);
            mountLook = mount.transform.InverseTransformPoint(best + turned * Vector3.forward * 10);
            Debug.Log("[FalconTools] camera under the launch mount: on a leg " + bestDeep.ToString("F1") + " m below the nozzles, " + Vector3.ProjectOnPlane(best - at, up).magnitude.ToString("F1") + " m from the middle, sees " + bestSeen + " of " + nozzles.Count + " engines, view " + mountView.ToString("F0") + " deg, " + exact.Count + " pieces of the mount checked");
            return true;
        }

        public static bool MountPose(Vessel v, out Vector3 pos, out Quaternion rot, out float fov)
        {
            pos = Vector3.zero; rot = Quaternion.identity; fov = 46;
            if (mountOf == null) return false;
            pos = mountOf.transform.TransformPoint(mountEye);
            Vector3 look = mountOf.transform.TransformPoint(mountLook) - pos;
            fov = mountView;
            rot = Quaternion.LookRotation(look, v.upAxis);
            return true;
        }

        // A place 14 to 24 m from the pad's center at about the same height, with a clear view of it.
        static Spot Find(CelestialBody body, double lat, double lon, double alt, out bool sure)
        {
            Vector3 pad = body.GetWorldSurfacePosition(lat, lon, alt), up = (pad - (Vector3)body.position).normalized;
            RaycastHit hit;
            bool ground = Physics.Raycast(pad + up * 40, -up, out hit, 70, Scenery, QueryTriggerInteraction.Ignore);
            if (ground) pad = hit.point;
            Vector3 north = Vector3.ProjectOnPlane(body.transform.up, up).normalized, east = Vector3.Cross(up, north);
            Vector3 sun = Vector3.ProjectOnPlane(Planetarium.fetch.Sun.position - body.position, up).normalized;
            Vector3 best = pad + (sun * 0.8f + east * 0.6f).normalized * 18 + up * 4;
            float bestScore = float.MinValue;
            for (int d = 14; ground && d <= 24; d += 2)
                for (int a = 0; a < 360; a += 15)
                {
                    Vector3 dir = Quaternion.AngleAxis(a, up) * north, at = pad + dir * d;
                    if (!Physics.Raycast(at + up * 12, -up, out hit, 14, Scenery, QueryTriggerInteraction.Ignore)) continue;
                    float level = Vector3.Dot(hit.point - pad, up);
                    if (level < -1.5f || level > 2.5f) continue;
                    Vector3 eye = hit.point + up * 1.8f;
                    if (Physics.CheckSphere(eye, 0.8f, Scenery, QueryTriggerInteraction.Ignore)) continue;
                    if (Physics.Linecast(eye, pad + up * 1.5f, Scenery, QueryTriggerInteraction.Ignore)) continue;
                    if (Physics.Linecast(eye, pad + up * 30, Scenery, QueryTriggerInteraction.Ignore)) continue;
                    // Far enough for the whole booster, the sun from behind but not exactly.
                    float score = 0.15f * d - Mathf.Abs(Vector3.Angle(dir, sun) - 40) / 60;
                    if (score > bestScore) { bestScore = score; best = eye; }
                }
            sure = bestScore > float.MinValue;
            Spot s = new Spot();
            body.GetLatLonAlt(best, out s.lat, out s.lon, out s.alt);
            double la, lo;
            body.GetLatLonAlt(pad, out la, out lo, out s.padAlt);
            return s;
        }
    }
}
