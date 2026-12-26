// Holds the rocket upright on the launch pad. KSP carries it on one joint between the center engine and the launch plate.
// Under a Jaguar Heavy (500 t, 50 m) this joint gives way: a lean of 0.2 deg doubled every 6 s, after a minute the rocket
// hung in the strongback. So the launch plate, which is anchored to the ground, also holds every booster and the second
// stage directly, until the pad releases the rocket.
using System.Collections.Generic;
using UnityEngine;

namespace FalconTools
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class PadHold : MonoBehaviour
    {
        readonly List<FixedJoint> joints = new List<FixedJoint>();
        Part plate;
        float ready;

        void Start() { GameEvents.onPartDeCouple.Add(OnDecouple); }

        void OnDestroy()
        {
            GameEvents.onPartDeCouple.Remove(OnDecouple);
            Release();
        }

        static bool IsPlate(Part p) { return p.partInfo != null && p.partInfo.name.StartsWith("AM.MLP.LaunchPlate"); }

        // Fires just before the parts separate.
        void OnDecouple(Part p) { if (plate != null && p == plate) Release(); }

        void Release()
        {
            if (joints.Count > 0) Debug.Log("[FalconTools] pad hold released");
            foreach (FixedJoint j in joints) if (j != null) Destroy(j);
            joints.Clear();
            plate = null;
        }

        void FixedUpdate()
        {
            Vessel v = FlightGlobals.ActiveVessel;
            if (plate != null)
            {
                if (plate.vessel == null || joints.Exists(j => j == null || j.GetComponent<Part>().vessel != plate.vessel)) Release();
                return;
            }
            if (v == null || v.packed || !v.LandedOrSplashed) { ready = 0; return; }
            Part found = v.parts.Find(IsPlate);
            if (found == null || found.rb == null) { ready = 0; return; }
            ready += Time.fixedDeltaTime;
            if (ready < 1) return;    // let the rocket settle first
            ready = 0;
            plate = found;
            foreach (Part p in v.parts)
            {
                if (p.rb == null || !p.partInfo.name.StartsWith("TE.19.F9.S") || !p.partInfo.name.EndsWith(".Tank")) continue;
                FixedJoint j = p.gameObject.AddComponent<FixedJoint>();
                j.connectedBody = plate.rb;
                j.breakForce = j.breakTorque = float.PositiveInfinity;
                joints.Add(j);
            }
            if (joints.Count == 0) { plate = null; enabled = false; return; }
            Debug.Log("[FalconTools] pad hold: launch plate holds " + joints.Count + " tanks, rocket leans "
                + Vector3.Angle(joints[0].transform.up, v.upAxis).ToString("F2") + " deg");
        }
    }
}
