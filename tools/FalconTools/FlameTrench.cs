// Exhaust from the flame trench: from engine start until the rocket has climbed away, a cloud of steam and smoke shoots out of
// the open end of the trench, and some of it rises through the grating over the closed end. For Launch Complex 39 of
// KSC Extended / Tundra Space Center, whose model has a real trench: the two gratings (DrainSRB over the open part,
// DrainSSME over the closed one) tell where it is.
using UnityEngine;

namespace FalconTools
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class FlameTrench : MonoBehaviour
    {
        const float Clear = 220;          // m above the pad, where the exhaust no longer reaches the trench
        ParticleSystem jet, steam;
        Material cloud;
        bool searched;
        double padAlt;
        float power;

        void OnDestroy()
        {
            Clean();
            if (cloud != null) { Destroy(cloud.mainTexture); Destroy(cloud); }
        }

        void Clean()
        {
            if (jet != null) Destroy(jet.gameObject);
            if (steam != null) Destroy(steam.gameObject);
            jet = steam = null;
            searched = false;
        }

        void Update()
        {
            Vessel ship = FlightGlobals.ActiveVessel;
            double clock = Webcast.Clock;
            if (!Webcast.Active || ship == null || clock < -20 || clock > 90) { if (searched) Clean(); return; }
            if (!searched)
            {
                if (clock > 0) return;    // the webcast came on in flight
                searched = true;
                padAlt = ship.altitude;
                Find(ship);
            }
            if (jet == null) return;
            // How much the engines blow into the trench: all of it on the pad, less and less as the rocket rises.
            float now = 0;
            if (Webcast.FindTagged(ship, "core") != null && ship.altitude - padAlt < Clear)
            {
                float thrust = 0, full = 0;
                foreach (Part p in ship.parts)
                    foreach (ModuleEngines e in p.FindModulesImplementing<ModuleEngines>())
                        if (e.EngineIgnited) { thrust += e.finalThrust; full += e.maxThrust; }
                float up = Mathf.Clamp01(1 - (float)(ship.altitude - padAlt) / Clear);
                if (full > 0) now = Mathf.Clamp01(thrust / full) * up * up;
            }
            power = Mathf.MoveTowards(power, now, Time.deltaTime * 2.5f);
            float day = Mathf.Clamp01(Vector3.Dot(ship.upAxis, (Planetarium.fetch.Sun.position - ship.CoMD).normalized) * 3 + 0.25f);
            float light = Mathf.Lerp(0.09f, 0.5f, day);
            cloud.SetColor("_TintColor", new Color(light, light, light, 0.5f));
            Blow(jet, 130 * power);
            Blow(steam, 45 * power);
        }

        static void Blow(ParticleSystem ps, float rate)
        {
            ParticleSystem.EmissionModule e = ps.emission;
            e.rateOverTime = rate;
            if (rate > 0.5f && !ps.isPlaying) ps.Play();
        }

        void Find(Vessel ship)
        {
            MeshRenderer open = null, closed = null;
            foreach (MeshRenderer r in FindObjectsOfType<MeshRenderer>())
            {
                if (r.gameObject.layer != 15 || r.bounds.SqrDistance(ship.CoM) > 60 * 60) continue;
                if (r.name.StartsWith("DrainSRB")) open = r;
                else if (r.name.StartsWith("DrainSSME")) closed = r;
            }
            Vector3 up = ship.upAxis, mouth, end, out1, out2;
            if (open == null || !Far(open, ship, up, out mouth, out out1)) { Debug.Log("[FalconTools] no flame trench here"); return; }
            // 7 m deep, 12 m wide. The cloud starts inside, a little before the mouth.
            jet = Make(open.transform, mouth - out1 * 5 - up * 3.8f, out1, up, new Vector3(9, 5, 3));
            ParticleSystem.MainModule m = jet.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(6, 11);
            m.startSpeed = new ParticleSystem.MinMaxCurve(42, 78);
            m.startSize = new ParticleSystem.MinMaxCurve(24, 44);
            m.maxParticles = 1300;
            Drift(jet, new Vector3(3, 8, 0));
            if (closed != null && Far(closed, ship, up, out end, out out2))
            {
                steam = Make(closed.transform, end - out2 * 11 + up * 0.3f, up, -out2, new Vector3(9, 18, 0.5f));
                m = steam.main;
                m.startLifetime = new ParticleSystem.MinMaxCurve(4, 8);
                m.startSpeed = new ParticleSystem.MinMaxCurve(11, 26);
                m.startSize = new ParticleSystem.MinMaxCurve(11, 21);
                m.maxParticles = 350;
                Drift(steam, new Vector3(2.5f, 0, 2));
            }
            Debug.Log("[FalconTools] flame trench: opens " + (mouth - ship.CoM).magnitude.ToString("F0") + " m from the rocket" + (steam != null ? ", steam through the grating" : ""));
        }

        // The end of a grating that is farther from the rocket, on the middle line, and the direction to it.
        static bool Far(MeshRenderer r, Vessel ship, Vector3 up, out Vector3 at, out Vector3 along)
        {
            at = along = Vector3.zero;
            MeshFilter f = r.GetComponent<MeshFilter>();
            if (f == null || f.sharedMesh == null || !f.sharedMesh.isReadable) return false;
            Vector3 middle = Vector3.zero;
            Vector3[] v = f.sharedMesh.vertices;
            for (int i = 0; i < v.Length; i++) middle += v[i] = r.transform.TransformPoint(v[i]);
            middle /= v.Length;
            // The long axis of the grating: the edge pairs farthest apart along it decide, so take the direction away from the rocket
            // and turn it until the width across is smallest.
            Vector3 rough = Vector3.ProjectOnPlane(middle - ship.CoM, up).normalized;
            float least = float.MaxValue;
            for (int a = -30; a <= 30; a++)
            {
                Vector3 d = Quaternion.AngleAxis(a, up) * rough, side = Vector3.Cross(up, d);
                float lo = float.MaxValue, hi = float.MinValue;
                foreach (Vector3 p in v) { float w = Vector3.Dot(p - middle, side); lo = Mathf.Min(lo, w); hi = Mathf.Max(hi, w); }
                if (hi - lo < least) { least = hi - lo; along = d; }
            }
            float far = float.MinValue, left = float.MaxValue, right = float.MinValue;
            Vector3 across = Vector3.Cross(up, along);
            foreach (Vector3 p in v)
            {
                far = Mathf.Max(far, Vector3.Dot(p - middle, along));
                left = Mathf.Min(left, Vector3.Dot(p - middle, across));
                right = Mathf.Max(right, Vector3.Dot(p - middle, across));
            }
            at = middle + along * far + across * (left + right) / 2;
            return true;
        }

        // Blows along "forward" out of a box; size is that of the box across, up and along.
        ParticleSystem Make(Transform parent, Vector3 at, Vector3 forward, Vector3 upward, Vector3 size)
        {
            GameObject go = new GameObject("FalconTools exhaust") { layer = 15 };
            go.transform.SetParent(parent, true);    // the scenery moves around the rocket, the cloud stays with it
            go.transform.position = at;
            go.transform.rotation = Quaternion.LookRotation(forward, upward);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule m = ps.main;
            m.simulationSpace = ParticleSystemSimulationSpace.Local;
            m.scalingMode = ParticleSystemScalingMode.Shape;
            m.startRotation = new ParticleSystem.MinMaxCurve(0, 2 * Mathf.PI);
            m.startColor = new ParticleSystem.MinMaxGradient(new Color(0.72f, 0.71f, 0.7f), Color.white);
            m.playOnAwake = false;
            ParticleSystem.EmissionModule e = ps.emission;
            e.rateOverTime = 0;
            ParticleSystem.ShapeModule s = ps.shape;
            s.shapeType = ParticleSystemShapeType.Box;
            s.scale = size;
            s.randomDirectionAmount = 0.12f;
            ParticleSystem.LimitVelocityOverLifetimeModule brake = ps.limitVelocityOverLifetime;   // the air stops the cloud
            brake.enabled = true;
            brake.limit = 5;
            brake.dampen = 0.04f;
            ParticleSystem.SizeOverLifetimeModule grow = ps.sizeOverLifetime;
            grow.enabled = true;
            grow.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, 0.3f), new Keyframe(0.25f, 0.65f), new Keyframe(1, 1)));
            ParticleSystem.ColorOverLifetimeModule fade = ps.colorOverLifetime;
            fade.enabled = true;
            Gradient g = new Gradient();     // lit by the flames at first
            g.SetKeys(new[] { new GradientColorKey(new Color(1, 0.72f, 0.42f), 0), new GradientColorKey(new Color(1, 0.93f, 0.84f), 0.08f), new GradientColorKey(Color.white, 0.2f) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(0.95f, 0.03f), new GradientAlphaKey(0.75f, 0.5f), new GradientAlphaKey(0, 1) });
            fade.color = g;
            ParticleSystem.RotationOverLifetimeModule turn = ps.rotationOverLifetime;
            turn.enabled = true;
            turn.z = new ParticleSystem.MinMaxCurve(-0.5f, 0.5f);
            ParticleSystemRenderer pr = go.GetComponent<ParticleSystemRenderer>();
            if (cloud == null) cloud = PadVents.NewVapour(true);
            pr.material = cloud;
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pr.receiveShadows = false;
            pr.maxParticleSize = 3;
            return ps;
        }

        // Hot steam rises and the wind takes it along, more and more over its life.
        static void Drift(ParticleSystem ps, Vector3 speed)
        {
            ParticleSystem.VelocityOverLifetimeModule wind = ps.velocityOverLifetime;
            wind.enabled = true;
            wind.space = ParticleSystemSimulationSpace.Local;
            AnimationCurve later = new AnimationCurve(new Keyframe(0, 0), new Keyframe(0.3f, 0.5f), new Keyframe(1, 1));
            wind.x = new ParticleSystem.MinMaxCurve(speed.x, later);
            wind.y = new ParticleSystem.MinMaxCurve(speed.y, later);
            wind.z = new ParticleSystem.MinMaxCurve(speed.z, later);
        }
    }
}
