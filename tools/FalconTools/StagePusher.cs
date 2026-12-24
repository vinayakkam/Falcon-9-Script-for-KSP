// Stage separation pusher for the Falcon mission.
//
// The interstage decoupler kicks for one physics frame only, which leaves the stages drifting apart at about 1 m/s: the
// second stage engine then lights close to the booster and destroys its interstage. Like the pneumatic pushers of the
// real rocket, this pushes the stages apart along the second stage's axis: equal and opposite force, spread over all
// parts by mass, so no joint is loaded. At 20 km the wide fairing brakes the second stage more than the booster behind
// it, and a single kick lets it drift back onto the booster, so the speed is held until the stages are well apart.
using UnityEngine;

namespace FalconTools
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class StagePusher : MonoBehaviour
    {
        const float SeparationSpeed = 8f;   // m/s between the stages, held while pushing
        const float MaxAcceleration = 12f;  // m/s^2 between the stages
        const float SafeDistance = 40f;     // m of opened gap after which the push ends
        const float MaxSeconds = 12f;

        static Vessel booster, upper;
        static float pushed, startDistance, nextLog;

        // Called by the webcast poll at the moment the tagged stages become two vessels.
        public static void Push(Vessel boosterStage, Vessel upperStage)
        {
            if ((boosterStage.CoM - upperStage.CoM).magnitude > 100) return;
            booster = boosterStage;
            upper = upperStage;
            pushed = nextLog = 0;
            startDistance = (boosterStage.CoM - upperStage.CoM).magnitude;
            Debug.Log("[FalconTools] stage pusher on, stages " + startDistance.ToString("F1") + " m apart (centers of mass)");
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
            if (booster.packed || upper.packed) return;
            float gap = (float)(booster.CoM - upper.CoM).magnitude - startDistance;
            Vector3 axis = upper.ReferenceTransform.up;
            float speed = (float)Vector3d.Dot(upper.obt_velocity - booster.obt_velocity, axis);
            if (pushed >= nextLog || gap > SafeDistance)
            {
                nextLog += 0.5f;
                Debug.Log("[FalconTools] stage gap " + gap.ToString("F1") + " m, " + speed.ToString("F1") + " m/s");
            }
            if (gap > SafeDistance || pushed > MaxSeconds) { booster = upper = null; return; }
            pushed += Time.fixedDeltaTime;
            float mb = booster.GetTotalMass(), mu = upper.GetTotalMass();
            float relative = Mathf.Clamp((SeparationSpeed - speed) / 0.1f, 0, MaxAcceleration);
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
