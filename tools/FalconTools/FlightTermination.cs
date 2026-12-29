// Flight termination system: blows up a booster in the air. The mission script asks for it with fts_<tag>.txt when a booster
// has tipped over on its way down and does not recover. The charges run along the booster from the engines to the top
// within half a second.
//
// Without its active vessel KSP would end the flight with its own dialog. So as long as the booster has the main view, its
// root part stays, but out of sight. It is taken away without a blast once the view has moved on.
//
// When the view changes to another vessel, KSP moves the origin of its coordinates there, but above 10 km it leaves the
// explosions where they are in numbers. They would then go off next to the vessel now in view, so they are moved here.
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace FalconTools
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class FlightTermination : MonoBehaviour
    {
        public static bool Fired;

        void Start()
        {
            Fired = false;
            InvokeRepeating("Check", 1f, 0.2f);
            GameEvents.onFloatingOriginShift.Add(MoveBlasts);
        }

        void OnDestroy()
        {
            GameEvents.onFloatingOriginShift.Remove(MoveBlasts);
        }

        static void MoveBlasts(Vector3d shift, Vector3d nonFrame)
        {
            Vessel v = FlightGlobals.ActiveVessel;
            if (v == null || shift.magnitude < 500 || v.radarAltitude < 10000) return;    // lower down KSP does it
            FXMonger.OffsetPositions(-shift);
        }

        // The camera hangs on the vessel in view. If that is destroyed just as the view changes, KSP's camera can lose its hold and
        // stays behind for the rest of the flight. So look after it once a booster has been destroyed.
        static void HoldCamera()
        {
            Vessel v = FlightGlobals.ActiveVessel;
            FlightCamera cam = FlightCamera.fetch;
            if (!Fired || v == null || !v.loaded || cam == null || CameraManager.Instance == null
                || CameraManager.Instance.currentCameraMode != CameraManager.CameraMode.Flight) return;
            Transform pivot = cam.GetPivot();
            float off = (pivot.position - (Vector3)v.CoM).magnitude;
            if (pivot.parent == v.transform && cam.targetMode == FlightCamera.TargetMode.Vessel && off < 60 && cam.Distance < 400) return;
            Debug.Log("[FalconTools] camera had lost " + v.vesselName + ": target " + cam.targetMode + ", " + off.ToString("F0") + " m off, distance "
                + cam.Distance.ToString("F0") + " m");
            cam.SetTargetVessel(v);
            if (cam.Distance > 400) cam.SetDistanceImmediate(70);
        }

        void Check()
        {
            HoldCamera();
            if (!Directory.Exists(Files.Dir)) return;
            foreach (string path in Directory.GetFiles(Files.Dir, "fts_*.txt"))
            {
                string tag = Path.GetFileNameWithoutExtension(path).Substring("fts_".Length);
                try { File.Delete(path); } catch (IOException) { continue; }   // still being written
                Vessel v = Webcast.FindTagged(tag == "ship" ? "upper" : tag);
                // Never the whole rocket: only a booster that flies on its own, or Starship once it has left its booster and the tower.
                bool alone = tag == "ship" && v != null && !v.parts.Exists(p => p.partInfo.name.StartsWith("SEP.25.BOOSTER") || p.partInfo.name.StartsWith("SEP.26.BOOSTER") || p.partInfo.name.StartsWith("SLE.") || p.partInfo.name.StartsWith("OLIT.2"));
                if (v == null || !v.loaded || tag == "upper" || !alone && v == Webcast.FindTagged("upper"))
                {
                    Debug.LogWarning("[FalconTools] flight termination: no booster " + tag);
                    continue;
                }
                StartCoroutine(Destroy(v, tag));
            }
        }

        IEnumerator Destroy(Vessel v, string tag)
        {
            Fired = true;
            Debug.Log("[FalconTools] flight termination of " + tag + " at " + v.altitude.ToString("F0") + " m, " + v.parts.Count + " parts");
            File.WriteAllText(Path.Combine(Files.Dir, "lost_" + tag + ".txt"), "1");    // the mission script moves the view on
            Part root = v.rootPart;
            Vector3 along = v.ReferenceTransform.up;
            List<Part> parts = new List<Part>(v.parts);
            parts.Sort((a, b) => Vector3.Dot(a.transform.position, along).CompareTo(Vector3.Dot(b.transform.position, along)));
            float started = Time.time;
            bool keep = true;    // the root part has to outlast the view on it
            for (int i = 0; i < parts.Count; i++)
            {
                while (Time.time - started < 0.5f * i / parts.Count) yield return null;
                if (parts[i] == null) continue;
                if (parts[i] != root) Blow(parts[i]);
                else if (v != FlightGlobals.ActiveVessel) keep = false;
                else
                {
                    FXMonger.Explode(root, root.transform.position, 1);
                    foreach (Renderer r in root.GetComponentsInChildren<Renderer>()) r.enabled = false;
                }
            }
            if (!keep) { if (root != null) Blow(root); yield break; }
            while (root != null && root.vessel != null && root.vessel == FlightGlobals.ActiveVessel) yield return null;
            yield return new WaitForSeconds(2);    // until the camera hangs on the next vessel
            if (root == null || root.vessel == null || root.vessel == FlightGlobals.ActiveVessel) yield break;
            Debug.Log("[FalconTools] flight termination of " + tag + ": view has moved on, last part taken away");
            root.vessel.Die();
        }

        static void Blow(Part p)
        {
            p.explosionPotential = Mathf.Max(p.explosionPotential, p.mass > 0.5f ? 1 : 0.3f);
            p.explode();
        }
    }
}
