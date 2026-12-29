// Starship on its launch mount: the rocket stands on a single joint to the mount, which is far too soft for its weight, and Kerbal
// Joint Reinforcement leaves launch clamps alone. So every part of the rocket is put where it belongs and held
// to the mount until the clamps let go.
using System.Collections.Generic;
using UnityEngine;

namespace FalconTools
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class MountHold : MonoBehaviour
    {
        static bool IsMount(string part) { return part.StartsWith("SLE.SS.OLM") || part.StartsWith("OLM.B2"); }

        class Hold { public Part mount, part; public FixedJoint joint; }

        readonly List<Hold> holds = new List<Hold>();
        readonly HashSet<Part> done = new HashSet<Part>();   // mounts that hold their rocket, or did

        void FixedUpdate()
        {
            foreach (Vessel v in FlightGlobals.VesselsLoaded)
            {
                if (v.packed) continue;
                foreach (Part p in v.parts)
                    if (p.partInfo != null && IsMount(p.partInfo.name) && !done.Contains(p)) { done.Add(p); Tie(v, p); }
            }
            for (int i = holds.Count - 1; i >= 0; i--)
            {
                Hold h = holds[i];
                if (h.mount != null && h.part != null && h.part.vessel == h.mount.vessel && !h.part.packed) continue;
                if (h.mount != null && h.part != null && h.part.packed) done.Remove(h.mount);   // tied again when physics comes back
                if (h.joint != null) DestroyImmediate(h.joint);
                holds.RemoveAt(i);
            }
        }

        void Tie(Vessel v, Part mount)
        {
            if (mount.rb == null) return;
            // The joints give way as soon as physics starts: back to the places from the craft file first, so that nothing stands off or leans.
            Quaternion back = mount.transform.rotation * Quaternion.Inverse(mount.orgRot);
            float most = 0;
            string which = "";
            List<Part> rocket = new List<Part>();
            foreach (Part p in v.parts) if (p.rb != null && !OnMount(p, mount)) rocket.Add(p);
            foreach (Part p in rocket)
            {
                Vector3 place = mount.transform.position + back * (p.orgPos - mount.orgPos);
                float off = (p.transform.position - place).magnitude;
                if (off > most) { most = off; which = p.partInfo.name; }
                p.transform.position = place;
                p.transform.rotation = back * p.orgRot;
                p.rb.position = place;
                p.rb.rotation = p.transform.rotation;
                p.rb.velocity = mount.rb.velocity;
                p.rb.angularVelocity = Vector3.zero;
            }
            foreach (Part p in rocket)
            {
                FixedJoint j = p.gameObject.AddComponent<FixedJoint>();
                j.connectedBody = mount.rb;
                j.breakForce = j.breakTorque = float.PositiveInfinity;
                j.enableCollision = false;
                holds.Add(new Hold { mount = mount, part = p, joint = j });
            }
            Debug.Log("[FalconTools] launch mount holds " + holds.Count + " parts of " + v.vesselName + ", up to " + most.ToString("0.000") + " m out of place before (" + which + ")");
        }

        // The mount itself and what stands on it: tower, arms, plate
        static bool OnMount(Part p, Part mount)
        {
            for (; p != null; p = p.parent) if (p == mount) return true;
            return false;
        }
    }
}
