// Extra live camera views, like the SpaceX webcasts: while the main camera follows one stage, up to three panels on the
// right show the other stages of the mission. Drawn by Webcast.OnGUI.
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
        public class View { public Vessel vessel; public string label; public RenderTexture tex; public float since; public bool ready; }

        const int Width = 640, Height = 360;
        const float FramesPerSecond = 24;      // per panel
        const float LandedSeconds = 12;        // a landed booster stays on screen this long

        public static readonly List<View> Views = new List<View>();
        static readonly string[] Tags = { "upper", "core", "side1", "side2" };
        readonly Dictionary<string, float> landedAt = new Dictionary<string, float>();
        Camera stars, planets, local;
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
        void Pick()
        {
            List<KeyValuePair<Vessel, string>> want = new List<KeyValuePair<Vessel, string>>();
            Vessel main = FlightGlobals.ActiveVessel;
            if (Webcast.ShowViews && main != null && !MapView.MapIsEnabled)
            {
                bool heavy = Webcast.IsHeavy;
                foreach (string tag in Tags)
                {
                    Vessel v = Webcast.FindTagged(tag);
                    if (v == null || v == main || v.packed && !v.loaded || want.Exists(w => w.Key == v)) continue;
                    if (v.LandedOrSplashed)
                    {
                        float at;
                        if (!landedAt.TryGetValue(tag, out at)) landedAt[tag] = at = Time.time;
                        if (Time.time - at > LandedSeconds) continue;
                    }
                    else landedAt.Remove(tag);
                    want.Add(new KeyValuePair<Vessel, string>(v,
                        tag == "upper" ? "SECOND STAGE" : tag == "core" ? (heavy ? "CENTER CORE" : "FIRST STAGE") : "SIDE BOOSTER"));
                    if (want.Count == 3) break;
                }
            }
            for (int i = Views.Count - 1; i >= 0; i--)
                if (Views[i].vessel == null || !want.Exists(w => w.Key == Views[i].vessel))
                {
                    if (Views[i].tex != null) { Views[i].tex.Release(); Destroy(Views[i].tex); }
                    Views.RemoveAt(i);
                }
            foreach (KeyValuePair<Vessel, string> w in want)
                if (!Views.Exists(x => x.vessel == w.Key))
                    Views.Add(new View { vessel = w.Key, label = w.Value, since = Time.unscaledTime,
                                         tex = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) });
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
            foreach (Part p in v.vessel.parts) size = Mathf.Max(size, (p.transform.position - center).magnitude + 3);
            Vector3 pos = center + (-north * 0.9f - east * 0.35f + up * 0.25f).normalized * size * 3.2f;
            Quaternion rot = Quaternion.LookRotation(center - pos, up);

            stars.transform.position = ScaledCamera.Instance.galaxyCamera.transform.position;
            stars.transform.rotation = rot;
            planets.transform.position = ScaledSpace.LocalToScaledSpace(pos);
            planets.transform.rotation = rot;
            local.transform.position = pos;
            local.transform.rotation = rot;
            local.nearClipPlane = 0.5f;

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
            try
            {
                foreach (Camera c in new[] { stars, planets, local }) { c.targetTexture = v.tex; c.Render(); c.targetTexture = null; }
            }
            finally
            {
                if (planet != null) { planet.enabled = wasOn; planet.material.SetFloat(fader.floatName, wasFade); }
            }
        }
    }
}
