// Stage separation pusher for the Falcon mission.
//
// The interstage decoupler kicks for one physics frame only, which leaves the stages drifting apart at about 1 m/s: the
// second stage engine then lights close to the booster and destroys its interstage. Like the pneumatic pushers of the
// real rocket, this pushes the stages apart along the second stage's axis for a short time: equal and opposite force,
// spread over all parts by mass, so no joint is loaded.
using UnityEngine;

namespace FalconTools
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class StagePusher : MonoBehaviour
    {
        const float SeparationSpeed = 6f;   // m/s between the stages when the push ends
        const float PushSeconds = 0.8f;

        static Vessel booster, upper;
        static float pushed;

        // Called by the webcast poll at the moment the tagged stages become two vessels.
        public static void Push(Vessel boosterStage, Vessel upperStage)
        {
            if ((boosterStage.CoM - upperStage.CoM).magnitude > 100) return;
            booster = boosterStage;
            upper = upperStage;
            pushed = 0;
            Debug.Log("[FalconTools] stage pusher: " + SeparationSpeed + " m/s over " + PushSeconds + " s");
        }

        void Start()
        {
            booster = upper = null;
            GameEvents.onPartExplode.Add(OnExplode);
        }

        void OnDestroy()
        {
            GameEvents.onPartExplode.Remove(OnExplode);
        }

        void FixedUpdate()
        {
            if (booster == null || upper == null) return;
            if (booster.packed || upper.packed || pushed >= PushSeconds) { booster = upper = null; return; }
            pushed += Time.fixedDeltaTime;
            float mb = booster.GetTotalMass(), mu = upper.GetTotalMass();
            float relative = SeparationSpeed / PushSeconds;             // relative acceleration
            Vector3 axis = upper.ReferenceTransform.up;
            Accelerate(upper, axis * relative * mb / (mb + mu));
            Accelerate(booster, -axis * relative * mu / (mb + mu));
        }

        static void Accelerate(Vessel v, Vector3 acceleration)
        {
            foreach (Part p in v.parts)
                if (p.rb != null) p.rb.AddForce(acceleration, ForceMode.Acceleration);
        }

        // Why a part of the rocket was lost: temperatures and the calling code, for the flight analysis.
        void OnExplode(GameEvents.ExplosionReaction r)
        {
            Vessel v = Webcast.FindTagged("core");
            Vessel u = Webcast.FindTagged("upper");
            if (v == null) return;
            string s = "[FalconTools] explosion:";
            foreach (Part p in v.parts)
                if (p.skinTemperature > p.skinMaxTemp * 0.5 || p.temperature > p.maxTemp * 0.5)
                    s += " " + p.partInfo.name + " skin " + p.skinTemperature.ToString("F0") + "/" + p.skinMaxTemp.ToString("F0") + " K;";
            if (u != null && u != v) s += " stages " + (u.CoM - v.CoM).magnitude.ToString("F1") + " m apart";
            Debug.Log(s + "\n" + new System.Diagnostics.StackTrace());
        }
    }
}
