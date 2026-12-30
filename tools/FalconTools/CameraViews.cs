// Extra live camera views, like the SpaceX webcasts: while the main camera follows one stage, up to three panels on the
// right show the other stages of the mission. Drawn by Webcast.OnGUI.
//
// At stage separation a camera inside the interstage looks up at the second stage: its nozzle slides out, the gap opens
// and the engine lights (SES-1). It needs no part, it is placed between the nozzle and the wall of Tundra's interstage.
//
// Onboard views use the HullcamVDS cameras on the rocket, found by their kOS name tags: cam_core / cam_side1 / cam_side2
// (booster, looking down), cam_engine (second stage engine) and cam_payload (payload deck, looking up). Position,
// direction and field of view come from the Hullcam part. Without such a part the stage is shown from outside.
//
// KSP draws a frame with three cameras (stars, scaled-down planets, local scenery). Each panel repeats that stack from
// its own viewpoint into a texture. The panels take turns, one per rendered frame at most, so the cost stays small.
// Limit: KSP only builds detailed ground around the active vessel, so far away from it the ground is the coarse planet.
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace FalconTools
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class CameraViews : MonoBehaviour
    {
        public class View { public Vessel vessel; public Part cam; public string pad; public string label; public RenderTexture tex; public float since; public bool ready; }

        const int Width = 640, Height = 360, SplitWidth = 1280, SplitHeight = 720;   // small panel, half of the split picture (cropped: Scatterer's sea gets lines in other shapes than 16:9)
        public static bool Split;              // a landing: two large pictures side by side
        const float FramesPerSecond = 24;      // per panel
        const float LandedSeconds = 12;        // a landed booster stays on screen this long

        public static readonly List<View> Views = new List<View>();
        static readonly string[] Tags = { "sat2", "sat1", "upper", "core", "side1", "side2" };
        static readonly string[] Boosters = { "core", "side1", "side2", "upper" };     // whatever comes in to a landing spot
        const int MaxViews = 3;
        readonly Dictionary<string, float> landedAt = new Dictionary<string, float>();
        Camera stars, planets, local;
        Light lamp;
        float nextPick, nextFrame, nextReport;
        int frames;
        int turn;
        bool failed;

        void Start() { Clear(); StartCoroutine(RenderLoop()); }
        void OnDestroy() { Clear(); foreach (Camera c in new[] { stars, planets, local }) if (c != null) Destroy(c.gameObject); }

        static void Clear()
        {
            foreach (View v in Views) if (v.tex != null) { v.tex.Release(); Destroy(v.tex); }
            Views.Clear();
        }

        // Which stages to show: every mission stage that is flying on its own and is not on the main camera.
        Vessel framed;
        float frameAt;

        // Moves the main camera twice: beside the second stage before it releases the satellites, so that they don't drift
        // through the picture, and back from the satellite in the closing shot until its wings fit. After that it's the player's.
        void FrameMainView()
        {
            Vessel v = FlightGlobals.ActiveVessel;
            if (!Webcast.Active || !Webcast.InOrbit || v == null || MapView.MapIsEnabled) { framed = null; return; }
            bool sat = Webcast.FindTagged(v, "sat1") != null || Webcast.FindTagged(v, "sat2") != null;
            if (v == framed || !sat) return;
            if (frameAt == 0) { frameAt = Time.unscaledTime + 1; return; }   // let KSP finish switching the vessel
            if (Time.unscaledTime < frameAt) return;
            frameAt = 0;
            framed = v;
            // From the sunlit side, a little above, with Kerbin behind, and from where the flight goes to the left:
            // the small views are on the right.
            Vector3 sun = (Planetarium.fetch.Sun.position - v.CoMD).normalized, up = v.upAxis, along = v.transform.up;
            bool stage = Webcast.FindTagged(v, "upper") != null;
            Vector3 side = Vector3.Cross(along, up).normalized;
            float far = stage ? 20 : v.parts.Exists(p => p.partInfo.name == "largeSolarPanel") ? 24 : 13;
            FlightCamera cam = FlightCamera.fetch;
            for (int i = 0; i < 2; i++, side = -side)   // which way is left depends on KSP's camera mode: look, then mirror
            {
                Vector3 dir = stage ? 0.8f * side + 0.6f * Vector3.ProjectOnPlane(sun, along).normalized + 0.2f * up : sun + 0.5f * side + 0.25f * up;
                cam.SetCamCoordsFromPosition(cam.GetPivot().position + dir.normalized * far);
                if (Vector3.Dot(cam.GetPivot().right, along) < 0) break;
            }
            Debug.Log("[FalconTools] main view framed for " + v.vesselName);
        }

        void Pick()
        {
            FrameMainView();
            List<View> want = new List<View>();
            Vessel main = FlightGlobals.ActiveVessel;
            if (Webcast.ShowViews && main != null && !MapView.MapIsEnabled)
            {
                bool heavy = Webcast.IsHeavy, landing;
                Part ring = Webcast.SepView ? Interstage() : null;
                // Only two views at stage separation, so that they are large.
                int max = ring != null ? 2 : MaxViews;
                // The same while a booster comes in to land: the camera at its landing spot, and the other booster's or the onboard one.
                foreach (string tag in Boosters)
                {
                    Vessel v = ring == null && !(tag == "core" && Webcast.CoreExpended) ? Webcast.FindTagged(tag) : null;
                    string label = PadCamera.Label(tag, v);
                    if (label == null) { landedAt.Remove("pad " + tag); continue; }
                    if (v.LandedOrSplashed)
                    {
                        float at;
                        if (!landedAt.TryGetValue("pad " + tag, out at)) landedAt["pad " + tag] = at = Time.time;
                        if (Time.time - at > LandedSeconds) continue;
                    }
                    if (want.Count < 2) want.Add(new View { vessel = v, pad = tag, label = label });
                }
                landing = want.Count > 0;
                if (landing) max = 2;
                // The catch: the camera at the tower on one half, the booster from close by on the other.
                if (Webcast.TowerCatch && want.Count == 1) want.Add(new View { vessel = want[0].vessel, label = Webcast.TowerTag == "upper" ? "STARSHIP" : "SUPER HEAVY" });
                if (!landing && PadCamera.MountWanted(main)) want.Add(new View { vessel = main, pad = PadCamera.Mount, label = "ENGINE CAMERA" });
                if (!landing && TrackingCamera.Wanted(main)) want.Add(new View { vessel = TrackingCamera.Target(main), pad = TrackingCamera.Pad, label = "TRACKING CAMERA" });
                if (ring != null) want.Add(new View { vessel = ring.vessel, cam = ring, label = "INTERSTAGE CAMERA" });
                foreach (string tag in Tags)
                {
                    if (landing || want.Count >= max) break;
                    if (tag == "core" && (Webcast.CoreExpended || ring != null)) continue;
                    Vessel v = Webcast.FindTagged(tag);
                    if (v == null || v == main || v.packed && !v.loaded || want.Exists(w => w.vessel == v && !IsInterstage(w.cam))) continue;
                    if (v.LandedOrSplashed)
                    {
                        float at;
                        if (!landedAt.TryGetValue(tag, out at)) landedAt[tag] = at = Time.time;
                        if (Time.time - at > LandedSeconds) continue;
                    }
                    else landedAt.Remove(tag);
                    // Once the payload is out, the landed or lost boosters are no longer part of the show.
                    bool sat = tag.StartsWith("sat"), upper = tag == "upper";
                    if (sat && Webcast.FindTagged(v, "upper") != null) continue;   // still on the second stage
                    if (Webcast.PayloadPhase && !sat && !upper) continue;
                    View w0 = new View { vessel = v };
                    if (upper) w0.cam = UpperCam(v);
                    w0.label = sat ? v.vesselName.ToUpperInvariant() : upper ? (w0.cam != null ? "SECOND STAGE ONBOARD" : "SECOND STAGE")
                        : tag == "core" ? (heavy ? "CENTER CORE" : "FIRST STAGE") : "BOOSTER";
                    want.Add(w0);
                }
                // Onboard camera of the vessel on the main view.
                Part cam = want.Count < max ? MainCam(main, landing) : null;
                if (cam != null) want.Add(new View { vessel = main, cam = cam, label = "ONBOARD CAMERA" });
            }
            Split = want.Count == 2 && want.Exists(w => w.pad != null && w.pad != TrackingCamera.Pad);
            if (Split && want[1].pad == null) want.Reverse();   // the onboard picture on the left
            if (Split && Webcast.TowerCatch && want[0].pad == null && PadCamera.MastWanted(want[0].vessel)) want[0] = new View { vessel = want[0].vessel, pad = PadCamera.Mast, label = "TOWER TOP CAMERA" };    // for the last metres instead of the close view
            for (int i = Views.Count - 1; i >= 0; i--)
                if (Views[i].vessel == null || !want.Exists(w => Same(w, Views[i])))
                {
                    if (Views[i].tex != null) { Views[i].tex.Release(); Destroy(Views[i].tex); }
                    Views.RemoveAt(i);
                }
            foreach (View w in want)
            {
                View old = Views.Find(x => Same(x, w));
                int width = Split ? SplitWidth : Width, height = Split ? SplitHeight : Height;
                if (old != null)
                {
                    old.label = w.label; old.vessel = w.vessel;
                    if (old.tex.width == width) continue;
                    old.tex.Release(); Destroy(old.tex);
                    old.tex = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
                    old.ready = false;
                    continue;
                }
                w.since = Time.unscaledTime;
                w.tex = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
                Views.Add(w);
            }
            if (Split && Views.Count > 1)
            {
                List<View> order = new List<View>();
                foreach (View w in want) order.Add(Views.Find(x => Same(x, w)));
                Views.Clear();
                Views.AddRange(order);
            }
        }

        // The interstage and the tracking camera get another vessel at the separation: that must not restart their views.
        static bool Same(View a, View b) { return a.pad == b.pad && a.cam == b.cam && (a.vessel == b.vessel || IsInterstage(a.cam) || a.pad == TrackingCamera.Pad || a.pad == PadCamera.Mount); }

        static bool IsInterstage(Part p) { return p != null && p.partInfo.name.Contains("Interstage"); }

        static Part Interstage()
        {
            Vessel v = Webcast.FindTagged("core");
            return v == null ? null : v.parts.Find(IsInterstage);
        }

        // Second stage: the engine while it is flying to orbit and leaving it, the payload in between.
        static Part UpperCam(Vessel v)
        {
            return Webcast.FindTagged(v, Webcast.InOrbit && !Webcast.Deorbiting ? "cam_payload" : "cam_engine");
        }

        static Part MainCam(Vessel v, bool landing)
        {
            if (!landing && v.LandedOrSplashed && v.situation != Vessel.Situations.PRELAUNCH) return null;
            foreach (string tag in new[] { "core", "side1", "side2" })   // the whole rocket on the way up, or a booster
                if (Webcast.FindTagged(v, tag) != null) return Webcast.FindTagged(v, "cam_" + tag);
            return Webcast.FindTagged(v, "upper") != null ? UpperCam(v) : null;
        }

        // Camera of a Hullcam part. A part with two cameras (the booster camera looks up and down) has one module for each:
        // take the one looking down the rocket, on the payload deck the one looking up.
        static bool HullCamera(Part p, out Vector3 pos, out Quaternion rot, out float fov)
        {
            pos = Vector3.zero; rot = Quaternion.identity; fov = 0;
            if (IsInterstage(p))
            {
                // Beside the nozzle, 2.3 m below the upper edge: the nozzle's rim (radius 0.86 m) passes the lens on its way
                // out, the wall is at 1.2 m. The picture zooms in while the second stage moves away, up to 14 m before SES-1.
                Transform t = p.transform;
                pos = t.TransformPoint(new Vector3(1.03f, 1.6f, 0));
                rot = Quaternion.LookRotation(t.TransformPoint(new Vector3(0, 9, 0)) - pos, -t.right);
                Vessel upper = Webcast.FindTagged("upper");
                float gap = 0;
                if (upper != null && upper != p.vessel)
                {
                    Part engine = upper.parts.Find(x => x.partInfo.name.Contains("S2.Engine"));
                    if (engine != null) gap = Vector3.Dot(engine.transform.position - p.transform.position, t.up) - 2.8f;
                }
                fov = Mathf.Lerp(72, 45, gap / 14);
                return true;
            }
            bool lookUp = Webcast.FindTagged(p.vessel, "cam_payload") == p;
            float best = float.MinValue;
            foreach (PartModule m in p.Modules)
            {
                if (!m.moduleName.StartsWith("MuMechModuleHullCamera")) continue;
                Vector3 dir = p.transform.TransformDirection(Field(m, "cameraForward", Vector3.forward));
                float score = Vector3.Dot(dir, p.vessel.ReferenceTransform.up) * (lookUp ? 1 : -1);
                if (score <= best) continue;
                best = score;
                pos = p.transform.TransformPoint(Field(m, "cameraPosition", Vector3.zero)) + p.transform.right * (p.partInfo.name.StartsWith("hc") && !lookUp ? 0.12f : 0);
                rot = Quaternion.LookRotation(dir, p.transform.TransformDirection(Field(m, "cameraUp", Vector3.up)));
                object max = m.Fields.GetValue("cameraFoVMax");
                fov = Mathf.Clamp(max is float ? (float)max : 60, 20, 90);
            }
            return fov > 0;
        }

        static Vector3 Field(PartModule m, string name, Vector3 other)
        {
            object v = m.Fields.GetValue(name);
            return v is Vector3 ? (Vector3)v : other;
        }

        IEnumerator RenderLoop()
        {
            WaitForEndOfFrame end = new WaitForEndOfFrame();
            while (!failed)
            {
                yield return end;
                frames++;
                if (Time.unscaledTime >= nextReport)
                {
                    if (nextReport > 0) Debug.Log("[FalconTools] " + (frames / 15f).ToString("F0") + " frames/s with " + Views.Count + " extra views");
                    frames = 0;
                    nextReport = Time.unscaledTime + 15;
                }
                try
                {
                    if (Time.unscaledTime >= nextPick) { nextPick = Time.unscaledTime + 0.5f; Pick(); }
                    if (Views.Count == 0 || Time.unscaledTime < nextFrame) continue;
                    nextFrame = Time.unscaledTime + 1f / (FramesPerSecond * Views.Count);
                    View v = Views[++turn % Views.Count];
                    if (v.vessel != null) { Render(v); v.ready = true; }
                }
                catch (Exception e)
                {
                    failed = true;   // never let the extra views disturb the flight
                    Clear();
                    Debug.LogError("[FalconTools] camera views switched off: " + e);
                }
            }
        }

        Camera Make(string name, Camera like)
        {
            Camera c = new GameObject("FalconTools " + name).AddComponent<Camera>();
            c.CopyFrom(like);
            c.enabled = false;              // rendered by hand
            c.fieldOfView = 45;
            c.rect = new Rect(0, 0, 1, 1);
            c.allowHDR = false;
            c.allowMSAA = false;
            return c;
        }

        static Material darker;
        static bool darkerSought;

        static bool Darker()
        {
            if (!darkerSought)
            {
                darkerSought = true;
                Shader s = Shader.Find("Hidden/BlitCopy");
                if (s != null) darker = new Material(s) { hideFlags = HideFlags.HideAndDontSave };
                Debug.Log("[FalconTools] engine camera exposure " + (darker != null && darker.HasProperty("_Color") ? "on" : "not available"));
                if (darker != null && !darker.HasProperty("_Color")) darker = null;
            }
            return darker != null;
        }

        float exposed = 1;

        // 1 before the engines start, then darker with their thrust; the lens takes a moment.
        float Exposure(Vessel v)
        {
            float thrust = 0;
            foreach (Part p in v.parts)
                if (p.partInfo.name.EndsWith("BOOSTER.CLUSTER"))
                    foreach (PartModule m in p.Modules)
                        if (m is ModuleEngines && ((ModuleEngines)m).EngineIgnited) thrust += ((ModuleEngines)m).finalThrust;
            float want = Mathf.Lerp(1, 0.3f, Mathf.Sqrt(Mathf.Clamp01(thrust / 12000)));
            return exposed = Mathf.Lerp(exposed, want, 0.25f);
        }

        void Render(View v)
        {
            if (local == null)
            {
                ScaledCamera sc = ScaledCamera.Instance;
                stars = Make("stars", sc.galaxyCamera);
                planets = Make("planets", sc.cam);
                local = Make("local", FlightCamera.fetch.mainCamera);
                stars.clearFlags = CameraClearFlags.SolidColor;
                stars.backgroundColor = Color.black;
                planets.clearFlags = CameraClearFlags.Depth;
                local.clearFlags = CameraClearFlags.Depth;
                Debug.Log("[FalconTools] camera views on, rendering path " + FlightCamera.fetch.mainCamera.actualRenderingPath);
            }
            // Beside the stage, a little above, looking slightly forward along its flight path.
            Vector3 center = v.vessel.CoM;
            Vector3 up = (center - v.vessel.mainBody.position).normalized;
            Vector3 north = Vector3.ProjectOnPlane(v.vessel.mainBody.transform.up, up).normalized;
            Vector3 east = Vector3.Cross(up, north);
            float size = 12;
            bool small = v.vessel.GetTotalMass() < 5;   // a satellite: go closer
            if (small) size = 6.5f;                     // its wings reach 8 m
            foreach (Part p in v.vessel.parts) size = Mathf.Max(size, (p.transform.position - center).magnitude + 3);
            Vector3 pos = center + (-north * 0.9f - east * 0.35f + up * 0.25f).normalized * size * (small ? 1.7f : 3.2f);
            Quaternion rot = Quaternion.LookRotation(center - pos, up);
            float fov = 45;
            bool onboard = false;
            if (v.pad != null)
            {
                Vector3 padPos; Quaternion padRot; float padFov;
                if (v.pad == TrackingCamera.Pad ? TrackingCamera.Pose(v.vessel, out padPos, out padRot, out padFov) : v.pad == PadCamera.Mount ? PadCamera.MountPose(v.vessel, out padPos, out padRot, out padFov) : v.pad == PadCamera.Mast ? PadCamera.MastPose(v.vessel, out padPos, out padRot, out padFov) : PadCamera.Pose(v.pad, v.vessel, out padPos, out padRot, out padFov)) { pos = padPos; rot = padRot; fov = padFov; }
            }
            if (v.cam != null)
            {
                Vector3 hullPos; Quaternion hullRot; float hullFov;
                if (onboard = HullCamera(v.cam, out hullPos, out hullRot, out hullFov)) { pos = hullPos; rot = hullRot; fov = hullFov; }
            }

            stars.transform.position = ScaledCamera.Instance.galaxyCamera.transform.position;
            stars.transform.rotation = rot;
            planets.transform.position = ScaledSpace.LocalToScaledSpace(pos);
            planets.transform.rotation = rot;
            local.transform.position = pos;
            local.transform.rotation = rot;
            local.nearClipPlane = IsInterstage(v.cam) ? 0.02f : onboard ? 0.05f : 0.5f;
            stars.fieldOfView = planets.fieldOfView = local.fieldOfView = fov;

            // KSP hides the scaled planet while the active vessel is low. A stage high above still has to see it.
            ScaledSpaceFader fader = v.vessel.altitude > 30000 && v.vessel.mainBody.scaledBody != null
                ? v.vessel.mainBody.scaledBody.GetComponent<ScaledSpaceFader>() : null;
            Renderer planet = fader != null ? fader.r : null;
            bool wasOn = false;
            float wasFade = 0;
            if (planet != null)
            {
                wasOn = planet.enabled;
                wasFade = planet.material.GetFloat(fader.floatName);
                planet.enabled = true;
                planet.material.SetFloat(fader.floatName, 1);
            }
            // The lens sits inside the camera's housing: leave the housing out of its own picture.
            List<Renderer> housing = new List<Renderer>();
            if (onboard && !IsInterstage(v.cam))
                foreach (Renderer r in v.cam.FindModelComponents<Renderer>())
                    if (r.enabled) { housing.Add(r); r.enabled = false; }
            // It is dark inside the interstage: a lamp beside the lens, only lit while this picture is drawn.
            bool under = v.pad == PadCamera.Mount, lit = IsInterstage(v.cam) || under;
            if (lit && lamp == null)
            {
                lamp = new GameObject("FalconTools lamp").AddComponent<Light>();
                lamp.type = LightType.Point;
                lamp.range = 9;
                lamp.intensity = 1.1f;
                lamp.shadows = LightShadows.None;
                lamp.renderMode = LightRenderMode.ForcePixel;
            }
            if (lit) { lamp.transform.position = under ? pos : pos - v.cam.transform.right * 0.3f; lamp.range = under ? 22 : 9; }
            if (lamp != null) lamp.enabled = lit;
            try
            {
                // Under the mount the flames would only be a white area: this picture keeps how bright they are and is exposed darker then.
                float exposure = under ? Exposure(v.vessel) : 1;
                RenderTexture bright = under && Darker() ? RenderTexture.GetTemporary(v.tex.width, v.tex.height, 24, RenderTextureFormat.ARGBHalf) : null;
                foreach (Camera c in new[] { stars, planets, local }) { c.targetTexture = bright != null ? bright : v.tex; c.aspect = (float)v.tex.width / v.tex.height; c.Render(); c.targetTexture = null; }
                if (bright != null)
                {
                    darker.SetColor("_Color", new Color(exposure, exposure, exposure, 1));
                    Graphics.Blit(bright, v.tex, darker);
                    RenderTexture.ReleaseTemporary(bright);
                }
            }
            finally
            {
                foreach (Renderer r in housing) r.enabled = true;
                if (lamp != null) lamp.enabled = false;
                if (planet != null) { planet.enabled = wasOn; planet.material.SetFloat(fader.floatName, wasFade); }
            }
        }
    }
}
