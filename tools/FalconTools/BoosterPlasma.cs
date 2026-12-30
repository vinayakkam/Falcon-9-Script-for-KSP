// Super Heavy comes back at less than half of the ship's speed: a faint glow around its engines, no plasma around the whole
// vehicle. Firefly draws the same strength for every vehicle, but lets other mods set it for one of them.
using System;
using System.Reflection;
using UnityEngine;

namespace FalconTools
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class BoosterPlasma : MonoBehaviour
    {
        public static float Share = 0.13f;      // of the strength that Firefly would show
        const float Strongest = 2800;           // Firefly's strength_base

        Vessel booster;
        VesselModule plasma;
        AerodynamicsFX air;
        PropertyInfo on, by, way, strength, state, angle, body;
        float nextLook;
        bool failed, set;

        // The falling booster, without the ship.
        public static bool Falling(Vessel v)
        {
            return v != null && v.loaded && v.parts.Exists(p => p.partInfo.name.EndsWith("BOOSTER.CORE")) && !v.parts.Exists(p => p.partInfo.name.EndsWith("SHIP.CORE"));
        }

        void LateUpdate()
        {
            if (failed) return;
            try
            {
                if (Time.unscaledTime > nextLook)
                {
                    nextLook = Time.unscaledTime + 1;
                    Vessel now = FlightGlobals.VesselsLoaded.Find(Falling);
                    if (now != booster) { booster = now; plasma = null; set = false; }
                    if (booster != null && plasma == null) Look();
                    if (air == null) air = FindObjectOfType<AerodynamicsFX>();
                }
                if (booster == null || plasma == null || air == null) return;
                bool wanted = booster.altitude < booster.mainBody.atmosphereDepth && booster.srfSpeed > 200;
                if (!wanted) { if (set) { on.SetValue(plasma, false, null); set = false; } return; }
                if (!set)
                {
                    by.SetValue(plasma, "FalconTools", null);
                    body.SetValue(plasma, booster.mainBody.bodyName, null);
                    on.SetValue(plasma, true, null);
                    set = true;
                }
                float hot = air.state, full = Mathf.Min(air.FxScalar * Mathf.Lerp(0.13f, 1, hot) + Mathf.Min((float)booster.dynamicPressurekPa * 10, 0.2f) * hot, 1);
                way.SetValue(plasma, (Vector3)booster.srf_velocity.normalized, null);
                strength.SetValue(plasma, full * Strongest * Share, null);
                state.SetValue(plasma, hot, null);
                angle.SetValue(plasma, 0f, null);
            }
            catch (Exception e)
            {
                failed = true;
                Debug.LogWarning("[FalconTools] the booster keeps Firefly's own plasma: " + e.Message);
            }
        }

        void Look()
        {
            plasma = booster.vesselModules.Find(m => m.GetType().FullName == "Firefly.AtmoFxModule");
            if (plasma == null) return;
            Type t = plasma.GetType();
            on = t.GetProperty("OverridePhysics"); by = t.GetProperty("OverridenBy"); way = t.GetProperty("OverrideEntryDirection");
            strength = t.GetProperty("OverrideEffectStrength"); state = t.GetProperty("OverrideEffectState"); angle = t.GetProperty("OverrideAngleOfAttack");
            body = t.GetProperty("OverrideBodyConfigName");
            Debug.Log("[FalconTools] weaker reentry plasma for " + booster.vesselName);
        }
    }
}
