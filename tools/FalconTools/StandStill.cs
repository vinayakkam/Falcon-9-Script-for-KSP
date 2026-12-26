// Landed boosters stay exactly where they stand. Near another vessel KSP switches the physics of a landed booster on again, and
// on a roof its legs grind against the building until it creeps away and breaks. So a booster that rests on the ground keeps
// its physics off (KSP calls that packed): it is still solid, a Kerbal can walk around it, but it does not move. Only the
// vessel you control yourself always has its physics on.
using System.Collections.Generic;
using UnityEngine;

namespace FalconTools
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class StandStill : MonoBehaviour
    {
        static readonly string[] Boosters = { "core", "side1", "side2" };
        const float Settle = 15;        // seconds after a landing, the mission script still checks how the booster stands
        readonly Dictionary<Vessel, float> resting = new Dictionary<Vessel, float>();

        void Awake() { GameEvents.onVesselLoaded.Add(Loaded); }
        void OnDestroy() { GameEvents.onVesselLoaded.Remove(Loaded); }

        // It landed on an earlier flight: hold it before KSP switches its physics on.
        void Loaded(Vessel v)
        {
            if (v != null && v.packed && v.Landed && v != FlightGlobals.ActiveVessel && IsBooster(v)) Hold(v);
        }

        void Update()
        {
            foreach (Vessel v in FlightGlobals.VesselsLoaded)
            {
                if (v == null || v == FlightGlobals.ActiveVessel || v.vesselRanges.landed.unpack <= 0) continue;
                if (!v.Landed || v.srfSpeed > 0.3 || v.ctrlState.mainThrottle > 0 || !IsBooster(v)) { resting.Remove(v); continue; }
                float since;
                if (!resting.TryGetValue(v, out since)) resting[v] = Time.time;
                else if (Time.time - since > Settle) Hold(v);
            }
        }

        static bool IsBooster(Vessel v)
        {
            if (Webcast.FindTagged(v, "upper") != null) return false;       // the whole rocket on the pad
            foreach (string tag in Boosters) if (Webcast.FindTagged(v, tag) != null) return true;
            return false;
        }

        static void Hold(Vessel v)
        {
            VesselRanges.Situation s = new VesselRanges.Situation(2250, 2500, 1, 0);
            VesselRanges.Situation other = new VesselRanges.Situation(2250, 2500, 350, 200);
            v.vesselRanges = new VesselRanges { prelaunch = s, landed = s, splashed = other, flying = other, subOrbital = other, orbit = other, escaping = other };
            Debug.Log("[FalconTools] " + v.vesselName + " stands still where it landed");
        }
    }
}
