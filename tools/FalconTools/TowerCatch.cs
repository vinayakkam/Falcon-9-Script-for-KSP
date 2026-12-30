// The tower catches the Super Heavy booster and the ship: when its two catch pins come to rest on the rails of the closed arms, the arms hold it.
// KSP's own contact between the pins and the moving arms is not steady enough to carry 150 t. The booster still has to bring the pins
// there by itself, slowly, upright and within about a metre: otherwise nothing holds it.
// The landing rails on the arms are up for the catch. Once the engines are off they sink, and the booster with them.
// As soon as the camera has left the caught booster it is recovered, so that the tower is free for the ship.
using UnityEngine;

namespace FalconTools
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class TowerCatch : MonoBehaviour
    {
        const string Booster = "BOOSTER.CORE", Ship = "SHIP.CORE", Block3 = "SEP.26.";
        const float PinHeight = 15.74f, PinHeight3 = 17.02f;            // underside of the pins above the middle of the booster's tank, Block 2 and 3, m
        const float ShipPinHeight = 13.05f, ShipPinHeight3 = 11.51f;    // the same for the ship
        const float RailHeight = 5.70f;     // top of the rails above the arms' origin while they are down, m
        const float RailTravel = 0.64f;     // how far they can be raised, m
        const float Sideways = 1.2f, Above = 0.12f, Below = 1.0f, Speed = 3, Tilt = 4;

        static float railSpeed = 1;     // the setting before the rails were lowered slowly
        // For the overlay: what hangs in the arms stands still, even when a loose part inside it shakes.
        static Vessel caught;
        public static bool Holds(Vessel v) { return v != null && v == caught; }
        ConfigurableJoint joint;
        Vessel held;
        PartModule rails;
        Vector3 pinsAt;         // the pins at the catch, seen from the launch mount
        float drop, gap, since; // m the booster has sunk since; m it was above the rails; time of the catch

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
            if (joint != null && held != null) { Lower(); return; }
            if (joint != null || held != null) return;
            Part arms = null, mount = null, tank = null;
            bool shipHere = false;
            foreach (Vessel v in FlightGlobals.VesselsLoaded)
            {
                if (v.packed) continue;
                Part a = null, m = null, b = null, ship = null;
                foreach (Part p in v.parts)
                {
                    if (p.partInfo == null) continue;
                    string n = p.partInfo.name;
                    if (n.StartsWith("SLE.SS.OLIT.MZ") || n.StartsWith("PadB.Chopsticks")) a = p; else if (n.StartsWith("SLE.SS.OLM") || n.StartsWith("OLM.B2")) m = p; else if (n.EndsWith(Booster)) b = p; else if (n.EndsWith(Ship)) ship = p;
                }
                if (b != null && ship != null) continue;                    // still one rocket
                if (a != null && m != null) { arms = a; mount = m; }
                if (b != null && a == null) tank = b;
                if (ship != null && a == null && tank == null) { tank = ship; shipHere = true; }
            }
            if (arms == null) return;
            // The rails went down with the last one caught: ready for the next.
            PartModule stand = Rails(arms);
            object limit = stand == null ? null : stand.Fields.GetValue("ExtensionLimit");
            if (limit is float && (float)limit < 1) { stand.Fields.SetValue("ExtensionSpeed", railSpeed); stand.Fields.SetValue("ExtensionLimit", 100f); }
            if (tank == null || mount.rb == null || tank.rb == null) return;
            bool newer = tank.partInfo.name.StartsWith(Block3);
            float pinHeight = shipHere ? (newer ? ShipPinHeight3 : ShipPinHeight) : newer ? PinHeight3 : PinHeight;
            Vector3 up = mount.transform.up, pins = tank.transform.position + tank.transform.up * pinHeight;
            float height = Vector3.Dot(pins - arms.transform.position, up) - RailHeight - RailTravel * Raised(Rails(arms));
            Vector3 side = Vector3.ProjectOnPlane(pins - mount.transform.position, up);
            Vector3 speed = tank.rb.velocity - mount.rb.velocity;
            if (Opening(arms) > 40) return;
            // Pad B's arms close tightly around the rocket and would squeeze it towards the tower. So they hold it from the first touch.
            bool touched = newer && Touch(arms, tank.vessel);
            if (height > (touched ? 2.2f : Above) || height < -Below || side.magnitude > (touched ? 2.5f : Sideways) || speed.magnitude > Speed
                || Vector3.Angle(tank.transform.up, up) > (touched ? 5 : Tilt)) return;
            joint = tank.gameObject.AddComponent<ConfigurableJoint>();
            joint.connectedBody = mount.rb;
            joint.autoConfigureConnectedAnchor = false;
            joint.anchor = tank.transform.InverseTransformPoint(pins);
            joint.connectedAnchor = pinsAt = mount.transform.InverseTransformPoint(pins);
            joint.xMotion = joint.yMotion = joint.zMotion = joint.angularXMotion = joint.angularYMotion = joint.angularZMotion = ConfigurableJointMotion.Locked;
            joint.breakForce = joint.breakTorque = float.PositiveInfinity;
            held = caught = tank.vessel;
            // From now on the joint carries it. Its contacts with the arms would only work against that.
            Collider[] tower = Colliders(arms.vessel), booster = Colliders(held);
            foreach (Collider a in tower) foreach (Collider b in booster) Physics.IgnoreCollision(a, b);
            // The booster waits for this before it shuts its engines down.
            System.IO.File.WriteAllText(System.IO.Path.Combine(Files.Dir, "caught.txt"), "caught");
            rails = Rails(arms);
            drop = 0; gap = height; since = Time.time; lowering = false;
            raised = Raised(rails);
            Debug.Log("[FalconTools] tower caught " + held.vesselName + ": " + side.magnitude.ToString("0.00") + " m off, " + (touched ? "at the first touch, " : "") + height.ToString("0.00") + " m above the rails, "
                + speed.magnitude.ToString("0.0") + " m/s, tilt " + Vector3.Angle(tank.transform.up, up).ToString("0.0") + " deg");
        }

        static bool Touch(Part arms, Vessel v)
        {
            foreach (Part p in v.parts)
                foreach (Collider c in p.currentCollisions.Keys)
                    if (c != null && c.GetComponentInParent<Part>() == arms) return true;
            return false;
        }

        static Collider[] Colliders(Vessel v)
        {
            System.Collections.Generic.List<Collider> all = new System.Collections.Generic.List<Collider>();
            foreach (Part p in v.parts)
                foreach (Collider c in p.GetComponentsInChildren<Collider>())
                    if (c.enabled && !c.isTrigger && c.gameObject.activeInHierarchy) all.Add(c);
            return all.ToArray();
        }

        float raised;
        bool lowering;

        // First the pins settle on the rails. When the engines are off the rails give way, slowly.
        void Lower()
        {
            float thrust = 0;
            foreach (Part p in held.parts)
                foreach (PartModule pm in p.Modules)
                {
                    ModuleEngines e = pm as ModuleEngines;
                    if (e != null) thrust += e.finalThrust;
                }
            if (!lowering && rails != null && Time.time - since > 1 && (thrust < 1 || Time.time - since > 12))
            {
                lowering = true;
                object was = rails.Fields.GetValue("ExtensionSpeed");
                if (was is float && (float)was > 0.35f) railSpeed = (float)was;
                rails.Fields.SetValue("ExtensionSpeed", 0.35f);
                rails.Fields.SetValue("ExtensionLimit", 0f);
                Debug.Log("[FalconTools] landing rails going down with " + held.vesselName + ", " + thrust.ToString("0") + " kN, " + (Time.time - since).ToString("0.0") + " s after the catch");
            }
            float want = gap + (lowering ? RailTravel * (raised - Raised(rails)) : 0);
            drop = Mathf.MoveTowards(drop, want, 0.3f * Time.fixedDeltaTime);
            // On the way down the arms bring it over the middle of the mount.
            Vector3 middle = Vector3.MoveTowards(new Vector3(pinsAt.x, 0, pinsAt.z), Vector3.zero, 0.25f * Time.fixedDeltaTime);
            pinsAt = new Vector3(middle.x, pinsAt.y, middle.z);
            joint.connectedAnchor = pinsAt - Vector3.up * drop;
        }

        static PartModule Rails(Part arms)
        {
            foreach (PartModule pm in arms.Modules)
                if (pm.moduleName == "ModuleSLEAnimate" && (pm.Fields.GetValue("AnimationName") as string ?? "").StartsWith("LandingRails")) return pm;
            return null;
        }

        // 0 = down, 1 = up
        static float Raised(PartModule rails)
        {
            object at = rails == null ? null : rails.Fields.GetValue("ExtendedCurrent");
            return at is float ? Mathf.Clamp01((float)at / 100) : 0;
        }

        // How far the arms are open, in degrees: the setting and state of the mod's own controller
        public static float Opening(Part arms)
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
