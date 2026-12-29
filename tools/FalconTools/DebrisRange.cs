// Lets KSP unload what the mission leaves behind: launch clamps, the erector, fairing halves, wreckage.
//
// The mission keeps its stages loaded over hundreds of kilometres, and new vessels inherit those distances. For debris that
// does harm: KSP does not move its coordinate origin along with the active vessel while any other loaded vessel is less than
// 200 m above the ground, landed or not. The rocket then flies far from the origin,
// where coordinates are only accurate to centimetres, and all its parts jitter. Worse, clamps are fixed to a point in world
// coordinates: when the origin does move while they are loaded, they jump to the active vessel and smash it.
// So everything without a mission tag gets short distances: at once near the ground, higher up as soon as it is well away
// from all stages, so that fairing halves still drift off in the picture. A landed booster gets them as
// soon as the main view goes back to the second stage.
using System.Collections.Generic;
using UnityEngine;

namespace FalconTools
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class DebrisRange : MonoBehaviour
    {
        static readonly string[] Mission = { "upper", "core", "side1", "side2", "sat1", "sat2" };
        const float LandedSeconds = 5;    // a landed side booster stays in its small view while the main view follows the core
        readonly Dictionary<Vessel, float> landedAt = new Dictionary<Vessel, float>();
        float next;

        void Update()
        {
            if (!Webcast.Active || !FlightGlobals.ready || Time.unscaledTime < next) return;
            next = Time.unscaledTime + 0.2f;
            ReleaseOrigin();
            bool onUpper = Webcast.FindTagged(FlightGlobals.ActiveVessel, "upper") != null;
            foreach (Vessel v in FlightGlobals.VesselsLoaded)
            {
                if (v == null || v.vesselRanges.flying.unload < 5000) continue;
                bool mission = IsMission(v);
                // A landed booster is prepared while it still has the main view, so it unloads the moment the view leaves:
                // the scenery below it is switched off then, and it would fall.
                if (v == FlightGlobals.ActiveVessel && !(mission && v.LandedOrSplashed)) continue;
                if (Webcast.FindTagged(v, "upper") != null) continue;   // the whole rocket on the pad
                if (mission)
                {
                    float at;
                    if (!v.LandedOrSplashed) { landedAt.Remove(v); continue; }
                    if (!landedAt.TryGetValue(v, out at)) landedAt[v] = at = Time.unscaledTime;
                    if (Time.unscaledTime - at < LandedSeconds && !onUpper) continue;
                    // The RocketFailure test in the water runs for a minute; the booster switches SAS on when it is done.
                    // Super Heavy has no such test. In the water it would hold the origin back, and the ship, far away in orbit, would shake.
                    if (v.Splashed && !SuperHeavy(v) && !v.ActionGroups[KSPActionGroup.SAS] && Time.unscaledTime - at < 75) continue;
                }
                else if (v.radarAltitude > 1000 && NearStage(v)) continue;
                VesselRanges.Situation s = new VesselRanges.Situation(2250, 2500, 350, 200);   // KSP's own for landed vessels
                v.vesselRanges = new VesselRanges { prelaunch = s, landed = s, splashed = s, flying = s, subOrbital = s, orbit = s, escaping = s };
                Debug.Log("[FalconTools] " + (mission ? "landed " : "debris ") + v.vesselName + " (" + v.rootPart.partInfo.name + ") may unload");
            }
        }

        // Safety net: anything else that rests on the ground far away, like a booster that KSP no longer counts as landed
        // because the scenery below it is switched off.
        readonly Dictionary<Vessel, float> holding = new Dictionary<Vessel, float>();

        void ReleaseOrigin()
        {
            Vessel active = FlightGlobals.ActiveVessel;
            if (active == null || active.LandedOrSplashed) return;
            foreach (Vessel v in FlightGlobals.VesselsLoaded.ToArray())
            {
                bool rests = v != null && v != active && !v.LandedOrSplashed && v.radarAltitude < 200 && v.srfSpeed < 0.5
                    && v.ctrlState.mainThrottle == 0 && (v.CoM - active.CoM).sqrMagnitude > 5000f * 5000f;
                float since;
                if (!rests) { if (v != null) holding.Remove(v); continue; }
                if (!holding.TryGetValue(v, out since)) { holding[v] = Time.unscaledTime; continue; }
                if (Time.unscaledTime - since < (IsMission(v) ? 8 : 2)) continue;
                holding.Remove(v);
                Debug.Log("[FalconTools] " + v.vesselName + " (" + v.rootPart.partInfo.name + ", " + v.situation + ", " + v.radarAltitude.ToString("F0")
                    + " m up" + (v.packed ? ", packed" : "") + ") held the origin back: unloaded where it stands");
                v.Landed = true;                                // it stays there: KSP deletes unloaded vessels that fly in air
                v.situation = Vessel.Situations.LANDED;
                v.Unload();
            }
        }

        static bool NearStage(Vessel debris)
        {
            foreach (Vessel v in FlightGlobals.VesselsLoaded)
                if (v != debris && (v.CoM - debris.CoM).sqrMagnitude < 4000f * 4000f && IsMission(v)) return true;
            return false;
        }

        static bool SuperHeavy(Vessel v)
        {
            foreach (Part p in v.parts) if (p.partInfo != null && p.partInfo.name.StartsWith("SEP.") && p.partInfo.name.EndsWith("BOOSTER.CORE")) return true;
            return false;
        }

        static bool IsMission(Vessel v)
        {
            foreach (string tag in Mission) if (Webcast.FindTagged(v, tag) != null) return true;
            return false;
        }
    }
}
