// KSP keeps a tank's fuel in the middle of the part, however little is left. In the Super Heavy booster the fuel for the way back lies at
// the bottom, on top of the engines: that is what makes it fall engines first. Only after the ship is gone, the climb stays as it is.
using UnityEngine;

namespace FalconTools
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class SettledFuel : MonoBehaviour
    {
        const string Tank = "SEP.25.BOOSTER.CORE", Ship = "SHIP.CORE";
        const float Bottom = -22, Height = 38;   // of the tank inside the part, m

        void FixedUpdate()
        {
            foreach (Vessel v in FlightGlobals.VesselsLoaded)
            {
                if (v.packed) continue;
                Part tank = null;
                bool ship = false;
                foreach (Part p in v.parts)
                {
                    if (p.partInfo == null) continue;
                    if (p.partInfo.name.StartsWith(Tank)) tank = p;
                    else if (p.partInfo.name.Contains(Ship)) ship = true;
                }
                if (tank == null || ship) continue;
                float fuel = tank.GetResourceMass(), full = 0;
                foreach (PartResource r in tank.Resources) full += (float)(r.maxAmount * r.info.density);
                if (full <= 0) continue;
                float y = (Bottom + Height * fuel / full / 2) * fuel / (fuel + tank.mass);
                tank.CoMOffset = Vector3.MoveTowards(tank.CoMOffset, new Vector3(0, y, 0), 4 * Time.fixedDeltaTime);
            }
        }
    }
}
