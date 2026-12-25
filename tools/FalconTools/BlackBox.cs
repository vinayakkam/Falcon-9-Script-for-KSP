// Black box for lost stages: writes to KSP.log how the parts of the active vessel moved just before a joint broke.
//
// Every physics tick it keeps a short record: distance from the coordinate origin, Krakensbane frame velocity, fastest
// part relative to the root and the control inputs. When a joint breaks, the last ticks and the joint's force are logged.
// One line every 5 s shows how quietly the active vessel flies.
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace FalconTools
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class BlackBox : MonoBehaviour
    {
        const int Ticks = 12;
        readonly Queue<string> record = new Queue<string>();
        int reported;
        float quietUntil, nextLine, worstSince, nextBlow;
        Vessel lastVessel;
        Vector3 lastSpin;
        int lastParts;

        void Start() { GameEvents.onPartJointBreak.Add(OnBreak); }
        void OnDestroy() { GameEvents.onPartJointBreak.Remove(OnBreak); }

        static string N(double v) { return v.ToString("G4", CultureInfo.InvariantCulture); }

        void FixedUpdate()
        {
            Vessel v = FlightGlobals.ActiveVessel;
            if (!Webcast.Active || v == null || v.packed || v.rootPart == null || v.rootPart.rb == null) { record.Clear(); return; }
            Vector3 root = v.rootPart.rb.velocity, spin = v.rootPart.rb.angularVelocity, at = v.rootPart.rb.worldCenterOfMass;
            float worst = 0; string who = "";
            foreach (Part p in v.parts)
            {
                if (p.rb == null) continue;
                float dv = (p.rb.velocity - root - Vector3.Cross(spin, p.rb.worldCenterOfMass - at)).magnitude;
                if (dv > worst) { worst = dv; who = p.partInfo.name; }
            }
            worstSince = Mathf.Max(worstSince, worst);
            FlightCtrlState c = v.ctrlState;
            record.Enqueue("t " + Planetarium.GetUniversalTime().ToString("F2", CultureInfo.InvariantCulture)
                + " origin " + N(v.transform.position.magnitude) + " m, rb " + N(root.magnitude) + " m/s, frame " + N(Krakensbane.GetFrameVelocityV3f().magnitude)
                + " m/s, spin " + N(spin.magnitude) + ", loosest " + who + " " + N(worst) + " m/s, control " + N(c.pitch) + "/" + N(c.yaw) + "/" + N(c.roll)
                + ", dt " + N(Time.fixedDeltaTime) + ", q " + N(v.dynamicPressurekPa) + " kPa");
            while (record.Count > Ticks) record.Dequeue();
            // A jump of the spin from one tick to the next is a blow, no engine or thruster can do that.
            if (v == lastVessel && v.parts.Count == lastParts && (spin - lastSpin).magnitude > 0.4f && Time.time > nextBlow)
            {
                nextBlow = Time.time + 5;
                Debug.Log("[FalconTools] blow: spin from " + N(lastSpin.magnitude) + " to " + N(spin.magnitude) + " rad/s in one tick" + Around(v)
                    + "\n" + string.Join("\n", record.ToArray()));
            }
            lastVessel = v; lastSpin = spin; lastParts = v.parts.Count;
            if (Time.unscaledTime < nextLine) return;
            nextLine = Time.unscaledTime + 5;
            Debug.Log("[FalconTools] motion of " + v.vesselName + ": origin " + N(v.transform.position.magnitude) + " m, frame "
                + N(Krakensbane.GetFrameVelocityV3f().magnitude) + " m/s, spin " + N(spin.magnitude) + " rad/s, loosest part in 5 s "
                + N(worstSince) + " m/s (now " + who + ")" + Holding(v));
            worstSince = 0;
        }

        // What touches the vessel and what is close to it.
        static string Around(Vessel v)
        {
            string s = "";
            foreach (Part p in v.parts)
                foreach (Collider c in p.currentCollisions.Keys)
                    if (c != null) s += "\n  " + p.partInfo.name + " touches " + c.name + " of " + (c.attachedRigidbody != null ? c.attachedRigidbody.name : "the scenery");
            foreach (Vessel o in FlightGlobals.VesselsLoaded)
                if (o != v) s += "\n  " + o.vesselName + " is " + N((o.CoM - v.CoM).magnitude) + " m away";
            return s;
        }

        // Vessels that keep KSP from moving its origin along (see DebrisRange), if it is far away.
        static string Holding(Vessel active)
        {
            if (active.transform.position.magnitude < 3000) return "";
            string s = ", origin held by";
            foreach (Vessel v in FlightGlobals.VesselsLoaded)
                if (v != active && v.radarAltitude < 200)
                    s += " [" + v.vesselName + ", " + v.rootPart.partInfo.name + ", " + v.situation + ", " + N(v.radarAltitude) + " m up, " + N(v.srfSpeed)
                        + " m/s" + (v.packed ? ", packed" : "") + ", unloads at " + N(v.vesselRanges.GetSituationRanges(v.situation).unload) + " m]";
            return s;
        }

        void OnBreak(PartJoint joint, float force)
        {
            if (!Webcast.Active || joint == null) return;
            if (Time.time > quietUntil) reported = 0;
            quietUntil = Time.time + 5;
            if (reported++ > 6) return;
            Part child = joint.Child, parent = joint.Parent;
            Debug.Log("[FalconTools] joint broke: " + (child != null ? child.partInfo.name : "?") + " - " + (parent != null ? parent.partInfo.name : "?")
                + ", force " + N(force) + (reported == 1 ? "\n" + string.Join("\n", record.ToArray()) : ""));
        }
    }
}
