// Super Heavy's engines light one after another: the center three, five of the middle ten, the other five, ten of the outer twenty,
// the other ten. The mod can only switch whole rings, so each ring is lit by the script at the right moment and this shows the flames
// of its engines one by one. At MECO the same from the outside in: the script names a ring in engines.txt, its flames go out one by
// one, and then the script cuts the ring. The webcast's engine diagram uses the same state.
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace FalconTools
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class RaptorStart : MonoBehaviour
    {
        const float Step = 0.05f, StepCenter = 0.1f, Pause = 0.4f;     // s from one engine to the next, and between two halves of a ring

        class Ring
        {
            public ModuleEngines engine;
            public Transform[] nozzles;     // in the order around the ring
            public int[] place;             // which engine of the whole ring each one is
            public int count;               // engines in the whole ring
            public bool[] shown;
            public float since = -1;        // time of the ignition, -1 = off
            public float burning;           // last time it gave thrust
            public float stop = -1;         // time its shutdown began

            public bool Lit(int i)
            {
                float after = Delay(place[i], count);
                return since >= 0 && Time.time - since >= after && (stop < 0 || Time.time - stop < after);
            }
        }

        static readonly List<Ring> rings = new List<Ring>();
        float nextSearch;

        void Start() { rings.Clear(); }

        // Is engine i of the ring with that many engines burning, as far as one can see?
        public static bool Lit(int count, int i)
        {
            foreach (Ring r in rings)
                if (r.count == count)
                {
                    int n = System.Array.IndexOf(r.place, i);
                    if (n >= 0) return r.Lit(n);
                }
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
            string order = System.IO.Path.Combine(Files.Dir, "engines.txt");
            if (System.IO.File.Exists(order))
            {
                try
                {
                    string ring = System.IO.File.ReadAllText(order);
                    System.IO.File.Delete(order);
                    foreach (Ring r in rings) if (ring.Contains(r.engine.engineID) || ring.Contains("MiddleTen") && r.count == 10) r.stop = Time.time;
                }
                catch (System.IO.IOException) { }   // still being written: next frame
            }
            foreach (Ring r in rings)
            {
                bool on = r.engine.EngineIgnited && r.engine.finalThrust > 0.01f;

                // A gap of a moment is no shutdown: at the separation nobody holds the throttle for a few frames.
                if (on) { r.burning = Time.time; if (r.since < 0) r.since = Time.time; }
                else if (r.engine.EngineIgnited && r.since >= 0 && Time.time - r.burning < 0.4f) { }
                else r.since = r.stop = -1;
                for (int i = 0; i < r.nozzles.Length; i++)
                {
                    bool show = r.Lit(i);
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
                        if (e == null || e.engineID != "OuterTwenty" && e.engineID != "MiddleTen" && e.engineID != "MiddleEight" && e.engineID != "MiddleTwo" && e.engineID != "CenterThree") continue;
                        Transform t = p.transform;
                        System.Func<Transform, float> angle = x =>
                        {
                            Vector3 at = t.InverseTransformPoint(x.position);
                            return Mathf.Repeat(Mathf.Atan2(at.x, at.z) * Mathf.Rad2Deg, 360);
                        };
                        Transform[] around = e.thrustTransforms.Where(x => x != null).OrderBy(angle).ToArray();
                        Transform[] whole = around;
                        // Block 3 switches the middle ten in two groups, eight and two: together they are one ring.
                        if (e.engineID == "MiddleEight" || e.engineID == "MiddleTwo")
                            whole = p.Modules.OfType<ModuleEngines>().Where(x => x.engineID == "MiddleEight" || x.engineID == "MiddleTwo")
                                .SelectMany(x => x.thrustTransforms).Where(x => x != null).OrderBy(angle).ToArray();
                        rings.Add(new Ring { engine = e, nozzles = around, shown = new bool[around.Length], count = whole.Length, place = around.Select(x => System.Array.IndexOf(whole, x)).ToArray() });
                        Debug.Log("[FalconTools] " + e.engineID + ": " + around.Length + " nozzles, " + (around.Length > 0 ? around[0].childCount : 0) + " flames each");
                    }
        }
    }
}
