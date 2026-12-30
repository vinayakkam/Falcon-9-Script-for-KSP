// KSP lights the scene around a vehicle in its plasma with a lamp that has no range: it also shines on everything the other
// cameras see, like a ship in orbit while the booster is falling back. Here it is only on for cameras near that vehicle.
using UnityEngine;

namespace FalconTools
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class ReentryLight : MonoBehaviour
    {
        const float Near = 3000;    // m
        AerodynamicsFX effect;
        bool off;
        float nextLook;

        void Awake()
        {
            Camera.onPreCull += Before;
            Camera.onPostRender += After;
        }

        void OnDestroy()
        {
            Camera.onPreCull -= Before;
            Camera.onPostRender -= After;
            Restore();
        }

        void Before(Camera c)
        {
            Restore();
            if (effect == null)
            {
                if (Time.unscaledTime < nextLook) return;
                nextLook = Time.unscaledTime + 2;
                effect = FindObjectOfType<AerodynamicsFX>();
            }
            Vessel v = FlightGlobals.ActiveVessel;
            if (effect == null || effect.fxLight == null || !effect.fxLight.enabled || v == null) return;
            if ((c.transform.position - v.transform.position).sqrMagnitude < Near * Near && !BoosterPlasma.Falling(v)) return;     // the booster only glows faintly: no lamp for it at all
            effect.fxLight.enabled = false;
            off = true;
        }

        void After(Camera c) { Restore(); }

        void Restore()
        {
            if (off && effect != null && effect.fxLight != null) effect.fxLight.enabled = true;
            off = false;
        }
    }
}
