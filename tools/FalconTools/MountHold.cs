// Starship on its launch mount: the rocket stands on a single joint to the mount, which is far too soft for its weight, and Kerbal
// Joint Reinforcement leaves launch clamps alone. So every large part of the rocket is held to the mount until the clamps let go.
using System.Collections.Generic;
using UnityEngine;

namespace FalconTools
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class MountHold : MonoBehaviour
    {
        const string Mount = "SLE.SS.OLM";

        class Hold { public Part mount, part; public FixedJoint joint; }

        readonly List<Hold> holds = new List<Hold>();
        readonly HashSet<Part> done = new HashSet<Part>();   // mounts that hold their rocket, or did

        void FixedUpdate()
        {
            foreach (Vessel v in FlightGlobals.VesselsLoaded)
            {
                if (v.packed) continue;
                foreach (Part p in v.parts)
                    if (p.partInfo != null && p.partInfo.name.StartsWith(Mount) && !done.Contains(p)) { done.Add(p); Tie(v, p); }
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
            foreach (Part p in v.parts)
            {
                if (p.rb == null || p.mass + p.GetResourceMass() < 3 || OnMount(p, mount)) continue;
                FixedJoint j = p.gameObject.AddComponent<FixedJoint>();
                j.connectedBody = mount.rb;
                j.breakForce = j.breakTorque = float.PositiveInfinity;
                j.enableCollision = false;
                holds.Add(new Hold { mount = mount, part = p, joint = j });
            }
            Debug.Log("[FalconTools] launch mount holds " + holds.Count + " parts of " + v.vesselName);
        }

        // The mount itself and what stands on it: tower, arms, plate
        static bool OnMount(Part p, Part mount)
        {
            for (; p != null; p = p.parent) if (p == mount) return true;
            return false;
        }
    }
}
