// Super Heavy's engines light one after another: the center three, five of the middle ten, the other five, ten of the outer twenty,
// the other ten. The mod can only switch whole rings, so each ring is lit by the script at the right moment and this shows the flames
// of its engines one by one. The webcast's engine diagram uses the same state.
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace FalconTools
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class RaptorStart : MonoBehaviour
    {
        const float Step = 0.05f, StepCenter = 0.1f, Pause = 0.15f;    // s from one engine to the next, and between two halves of a ring

        class Ring
        {
            public ModuleEngines engine;
            public Transform[] nozzles;     // in the order around the ring
            public bool[] shown;
            public float since = -1;        // time of the ignition, -1 = off
        }

        static readonly List<Ring> rings = new List<Ring>();
        float nextSearch;

        void Start() { rings.Clear(); }

        // Is engine i of the ring with that many engines burning, as far as one can see?
        public static bool Lit(int count, int i)
        {
            foreach (Ring r in rings)
                if (r.nozzles.Length == count) return r.since >= 0 && Time.time - r.since >= Delay(i, count);
            return false;
        }

        // Every second engine first, going round the ring, then the ones between them. The center three simply in turn.
        static float Delay(int i, int count)
        {
            if (count <= 3) return i * StepCenter;
            int half = count / 2;
            return i % 2 == 0 ? i / 2 * Step : half * Step + Pause + i / 2 * Step;
        }

        void LateUpdate()
        {
            if (!FlightGlobals.ready) return;
            if (rings.Count == 0 || rings.Exists(r => r.engine == null))
            {
                if (Time.time < nextSearch) return;
                nextSearch = Time.time + 1;
                Find();
            }
            foreach (Ring r in rings)
            {
                bool on = r.engine.EngineIgnited && r.engine.finalThrust > 0.01f;

                if (on) { if (r.since < 0) r.since = Time.time; }
                else r.since = -1;
                for (int i = 0; i < r.nozzles.Length; i++)
                {
                    bool show = r.since >= 0 && Time.time - r.since >= Delay(i, r.nozzles.Length);
                    if (r.shown[i] == show && !show) { Flames(r.nozzles[i], false); continue; }   // new flames appear until the mod has made them all
                    if (r.shown[i] == show) continue;
                    r.shown[i] = show;
                    Flames(r.nozzles[i], show);
                }
            }
        }

        static void Flames(Transform nozzle, bool show)
        {
            for (int c = 0; c < nozzle.childCount; c++)
            {
                GameObject flame = nozzle.GetChild(c).gameObject;
                if (flame.activeSelf != show && flame.name != "Collider") flame.SetActive(show);
            }
        }

        static void Find()
        {
            rings.Clear();
            foreach (Vessel v in FlightGlobals.VesselsLoaded)
                foreach (Part p in v.parts)
                    foreach (PartModule pm in p.Modules)
                    {
                        ModuleEngines e = pm as ModuleEngines;
                        if (e == null || e.engineID != "OuterTwenty" && e.engineID != "MiddleTen" && e.engineID != "CenterThree") continue;
                        Transform t = p.transform;
                        Transform[] around = e.thrustTransforms.Where(x => x != null).OrderBy(x =>
                        {
                            Vector3 at = t.InverseTransformPoint(x.position);
                            return Mathf.Repeat(Mathf.Atan2(at.x, at.z) * Mathf.Rad2Deg, 360);
                        }).ToArray();
                        rings.Add(new Ring { engine = e, nozzles = around, shown = new bool[around.Length] });
                        Debug.Log("[FalconTools] " + e.engineID + ": " + around.Length + " nozzles, " + (around.Length > 0 ? around[0].childCount : 0) + " flames each");
                    }
        }
    }
}
