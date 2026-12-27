// A booster that comes down on its engines: from about 50 m up the exhaust hits the pad, the droneship or the sea and spreads
// out as smoke and dust, some fire licks over the deck in the last metres, and the flame lights up everything around. The same
// cloud as at launch (FlameTrench.cs), only smaller. What it does follows the thrust and the height.
using System.Collections.Generic;
using UnityEngine;

namespace FalconTools
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class LandingBlast : MonoBehaviour
    {
        const string Engine = "TE.19.F9.S1.Engine";
        const float Reach = 52;           // m, height at which the exhaust gets to the ground

        class Site
        {
            public Vessel ship;
            public readonly List<ModuleEngines> engines = new List<ModuleEngines>();
            public ParticleSystem smoke, fire;
            public Light glow;
            public readonly List<ParticleSystem> clouds = new List<ParticleSystem>();
            public readonly CloudLight shading = new CloudLight();
            public float strength, quiet;
        }

        readonly List<Site> sites = new List<Site>();
        Material cloud, blaze;
        float look;

        void OnDestroy()
        {
            foreach (Site s in sites) Clear(s);
            if (cloud != null) { Destroy(cloud.mainTexture); Destroy(cloud); }
            if (blaze != null) { Destroy(blaze.mainTexture); Destroy(blaze); }
        }

        static void Clear(Site s)
        {
            if (s.smoke != null) Destroy(s.smoke.gameObject);
            if (s.fire != null) Destroy(s.fire.gameObject);
            if (s.glow != null) Destroy(s.glow.gameObject);
            s.smoke = s.fire = null;
            s.glow = null;
            s.clouds.Clear();
        }

        void Update()
        {
            if (!Webcast.Active || Webcast.Clock < 100) return;
            if (Time.time > look) { look = Time.time + 1; Search(); }
            for (int i = sites.Count - 1; i >= 0; i--)
            {
                Site s = sites[i];
                if (s.ship == null || !s.ship.loaded) { Clear(s); sites.RemoveAt(i); continue; }
                Tick(s);
            }
        }

        // Boosters that fly on their own
        void Search()
        {
            foreach (Vessel v in FlightGlobals.VesselsLoaded)
            {
                if (v == null || v.packed || sites.Exists(s => s.ship == v)) continue;
                Site site = new Site { ship = v };
                foreach (Part p in v.parts)
                    if (p.partInfo != null && p.partInfo.name.StartsWith(Engine)) site.engines.AddRange(p.FindModulesImplementing<ModuleEngines>());
                if (site.engines.Count > 0) sites.Add(site);
            }
        }

        void Tick(Site s)
        {
            Vector3 up = s.ship.upAxis, nozzle = Vector3.zero;
            float thrust = 0, height = float.MaxValue;
            foreach (ModuleEngines e in s.engines)
            {
                if (e == null || e.part == null || e.part.vessel != s.ship) continue;
                nozzle = e.part.transform.position;
                if (e.EngineIgnited) thrust += e.finalThrust;
            }
            Vector3 ground = Vector3.zero;
            Transform on = null;
            if (thrust > 1 && s.ship.radarAltitude < 400) on = Below(s.ship, nozzle, up, out ground, out height);
            if (s.smoke == null)
            {
                if (on == null || height > Reach) return;
                Build(s, on, ground, up);
            }
            // One engine is about 690 kN. The closer, the harder it hits.
            float want = on == null ? 0 : Mathf.Clamp(thrust / 700, 0, 1.4f) * Mathf.InverseLerp(Reach, 8, height);
            s.strength = Mathf.MoveTowards(s.strength, want, Time.deltaTime * 3);
            float gust = 0.75f + 0.5f * Mathf.PerlinNoise(Time.time * 2.1f, 5);
            if (on != null)
            {
                Move(s.smoke, ground + up * 0.8f);
                Move(s.fire, ground + up * 0.6f);
            }
            Blow(s.smoke, 95 * s.strength * gust, 30 * (0.4f + 0.6f * s.strength), 15 * (0.6f + 0.4f * s.strength));
            float licks = s.strength * Mathf.InverseLerp(16, 5, height);
            Blow(s.fire, 75 * licks * gust, 20, 4.5f);
            s.glow.enabled = s.strength > 0.02f;
            s.glow.transform.position = nozzle - up * Mathf.Min(4, Mathf.Max(1, height / 2));
            s.glow.intensity = 1.9f * s.strength * (0.8f + 0.4f * Mathf.PerlinNoise(Time.time * 12, 2));
            if (Time.frameCount % 2 == 0)
            {
                float day = Mathf.Clamp01(Vector3.Dot(up, (Planetarium.fetch.Sun.position - s.ship.CoMD).normalized) * 3 + 0.25f);
                Vector3 flames = nozzle - up * 3;
                s.shading.Shade(s.clouds, s.smoke.transform.position, up, (Planetarium.fetch.Sun.position - s.ship.CoMD).normalized, day, flames, flames, 0, 0.45f * s.strength);
            }
            s.quiet = s.strength > 0 ? 0 : s.quiet + Time.deltaTime;
            if (s.quiet > 10) { Clear(s); s.quiet = 0; }
        }

        // What the exhaust hits: scenery (pads, the droneship, the ground) or else the sea.
        static Transform Below(Vessel ship, Vector3 nozzle, Vector3 up, out Vector3 at, out float height)
        {
            RaycastHit hit;
            double sea = FlightGlobals.getAltitudeAtPos((Vector3d)nozzle, ship.mainBody);
            if (Physics.Raycast(nozzle, -up, out hit, 120, 1 << 15) && (!ship.mainBody.ocean || hit.distance < sea))
            {
                at = hit.point;
                height = hit.distance;
                return hit.collider.transform;
            }
            at = nozzle - up * (float)sea;
            height = (float)sea;
            return ship.mainBody.ocean && sea > 0 && sea < 120 && ship.mainBody.pqsController != null ? ship.mainBody.pqsController.transform : null;
        }

        void Build(Site s, Transform on, Vector3 ground, Vector3 up)
        {
            if (cloud == null) cloud = FlameTrench.NewCloud();
            Vector3 north = Vector3.ProjectOnPlane(s.ship.mainBody.bodyTransform.up, up).normalized;
            s.smoke = Ring("landing smoke", on, ground + up * 0.8f, up, north, 2.5f);
            FlameTrench.Setup(s.smoke, 2, 4.5f, 420, PadWind.At(s.ship) + up * 0.8f);
            FlameTrench.Bump(s.smoke);
            ParticleSystem.CollisionModule hits = s.smoke.collision;
            hits.collidesWith = 1 << 15;      // the ground only: off the legs, single clouds would bounce high up
            hits.bounce = 0;
            s.fire = Ring("landing fire", on, ground + up * 0.6f, up, north, 1.2f);
            FlameTrench.Setup(s.fire, 0.15f, 0.4f, 60, up * 3);
            FlameTrench.Burn(s.fire, false);
            if (blaze == null) blaze = FlameTrench.NewBlaze();
            s.fire.GetComponent<ParticleSystemRenderer>().material = blaze;
            s.clouds.Add(s.smoke);
            s.glow = new GameObject("FalconTools landing light").AddComponent<Light>();
            s.glow.type = LightType.Point;
            s.glow.color = new Color(1, 0.64f, 0.32f);
            s.glow.range = 45;
            s.glow.shadows = LightShadows.None;
            s.glow.renderMode = LightRenderMode.ForcePixel;
            Debug.Log("[FalconTools] landing exhaust on " + on.name);
        }

        // Outwards in all directions, flat over the ground
        ParticleSystem Ring(string name, Transform on, Vector3 at, Vector3 up, Vector3 north, float radius)
        {
            ParticleSystem ps = FlameTrench.Make(name, on, at, up, north, Vector3.one, cloud);
            ParticleSystem.ShapeModule ring = ps.shape;
            ring.shapeType = ParticleSystemShapeType.Circle;
            ring.radius = radius;
            return ps;
        }

        // Only the source follows the booster, the smoke that is there already stays where it is.
        static void Move(ParticleSystem ps, Vector3 to)
        {
            ParticleSystem.ShapeModule ring = ps.shape;
            ring.position = Quaternion.Inverse(ps.transform.rotation) * (to - ps.transform.position);
        }

        static void Blow(ParticleSystem ps, float rate, float speed, float size)
        {
            ParticleSystem.EmissionModule e = ps.emission;
            e.rateOverTime = rate;
            ParticleSystem.MainModule m = ps.main;
            m.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.5f, speed);
            m.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size);
            if (rate > 0.5f && !ps.isPlaying) ps.Play();
        }
    }
}
