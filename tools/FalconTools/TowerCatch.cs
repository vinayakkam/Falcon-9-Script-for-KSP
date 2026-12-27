// The tower catches the Super Heavy booster: when its two catch pins come to rest on the rails of the closed arms, the arms hold it.
// KSP's own contact between the pins and the moving arms is not steady enough to carry 150 t. The booster still has to bring the pins
// there by itself, slowly, upright and within about a metre: otherwise nothing holds it.
// As soon as the camera has left the caught booster it is recovered, so that the tower is free for the ship.
using UnityEngine;

namespace FalconTools
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class TowerCatch : MonoBehaviour
    {
        const string Arms = "SLE.SS.OLIT.MZ", Mount = "SLE.SS.OLM", Booster = "SEP.25.BOOSTER.CORE", Ship = "SHIP.CORE";
        const float PinHeight = 15.74f;     // underside of the pins above the middle of the booster's tank, m
        const float RailHeight = 5.70f;     // top of the rails above the arms' origin, m
        const float Sideways = 1.2f, Above = 0.6f, Below = 1.0f, Speed = 3, Tilt = 4;

        FixedJoint joint;
        Vessel held;

        void Update()
        {
            if (held == null || !FlightGlobals.ready || FlightGlobals.ActiveVessel == null || FlightGlobals.ActiveVessel == held) return;
            Vessel v = held;
            held = null;
            if (joint != null) Destroy(joint);
            joint = null;
            v.Landed = true;
            v.landedAt = "LaunchPad";
            string name = v.vesselName;
            ShipConstruction.RecoverVesselFromFlight(v.BackupVessel(), HighLogic.CurrentGame.flightState, true);
            Debug.Log("[FalconTools] recovered " + name + " from the tower");
        }

        void FixedUpdate()
        {
            if (joint != null || held != null) return;
            Part arms = null, mount = null, tank = null;
            foreach (Vessel v in FlightGlobals.VesselsLoaded)
            {
                if (v.packed) continue;
                bool ship = false;
                Part a = null, m = null, b = null;
                foreach (Part p in v.parts)
                {
                    if (p.partInfo == null) continue;
                    string n = p.partInfo.name;
                    if (n.StartsWith(Arms)) a = p; else if (n.StartsWith(Mount)) m = p; else if (n.StartsWith(Booster)) b = p; else if (n.Contains(Ship)) ship = true;
                }
                if (ship) continue;
                if (a != null && m != null) { arms = a; mount = m; }
                if (b != null && a == null) tank = b;
            }
            if (arms == null || tank == null || mount.rb == null || tank.rb == null) return;
            Vector3 up = mount.transform.up, pins = tank.transform.position + tank.transform.up * PinHeight;
            float height = Vector3.Dot(pins - arms.transform.position, up) - RailHeight;
            Vector3 side = Vector3.ProjectOnPlane(pins - mount.transform.position, up);
            Vector3 speed = tank.rb.velocity - mount.rb.velocity;
            if (height > Above || height < -Below || side.magnitude > Sideways || speed.magnitude > Speed || Vector3.Angle(tank.transform.up, up) > Tilt) return;
            if (Opening(arms) > 40) return;
            joint = tank.gameObject.AddComponent<FixedJoint>();
            joint.connectedBody = mount.rb;
            joint.breakForce = joint.breakTorque = float.PositiveInfinity;
            held = tank.vessel;
            Debug.Log("[FalconTools] tower caught " + held.vesselName + ": " + side.magnitude.ToString("0.00") + " m off, " + height.ToString("0.00") + " m above the rails, "
                + speed.magnitude.ToString("0.0") + " m/s, tilt " + Vector3.Angle(tank.transform.up, up).ToString("0.0") + " deg");
        }

        // How far the arms are open, in degrees: the setting and state of the mod's own controller
        static float Opening(Part arms)
        {
            foreach (PartModule pm in arms.Modules)
            {
                if (pm.moduleName != "ModuleSLEController") continue;
                object open = pm.Fields.GetValue("OpenClose"), limit = pm.Fields.GetValue("OpenCloseLimit");
                return open is bool && !(bool)open ? 0 : limit is float ? (float)limit : 999;
            }
            return 999;
        }
    }
}
