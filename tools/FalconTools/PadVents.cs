// While the rocket is loaded, cold oxygen boils off: white vapour streams from vents on its tanks and from the lines on the
// strongback and sinks down along them, from the start of the countdown until one minute before liftoff. Each vent opens and
// closes by itself like a relief valve.
using System.Collections.Generic;
using UnityEngine;

namespace FalconTools
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class PadVents : MonoBehaviour
    {
        class Vent { public ParticleSystem smoke; public float change; public bool open; public float strength; }

        const double StopAt = -60;   // s before liftoff

        readonly List<Vent> vents = new List<Vent>();
        Material vapour;
        bool searched;

        void Start() { InvokeRepeating("Tick", 1, 0.5f); }

        void OnDestroy()
        {
            Clear();
            if (vapour != null) { Destroy(vapour.mainTexture); Destroy(vapour); }
        }

        void Clear()
        {
            foreach (Vent v in vents) if (v.smoke != null) Destroy(v.smoke.gameObject);
            vents.Clear();
            searched = false;
        }

        void Tick()
        {
            Vessel ship = FlightGlobals.ActiveVessel;
            bool loading = Webcast.Active && Webcast.Clock < StopAt && ship != null;
            if (!loading)
            {
                foreach (Vent v in vents) if (v.smoke != null) v.smoke.Stop();
                if (!Webcast.Active || Webcast.Clock > StopAt + 15) Clear();
                return;
            }
            if (!searched) { searched = true; Find(ship); }
            // White vapour is as bright as the daylight on it.
            float day = Mathf.Clamp01(Vector3.Dot(ship.upAxis, (Planetarium.fetch.Sun.position - ship.CoMD).normalized) * 3 + 0.25f);
            float light = Mathf.Lerp(0.05f, 0.5f, day);
            if (vapour != null) vapour.SetColor("_TintColor", new Color(light, light, light * 1.02f, 0.5f));
            foreach (Vent v in vents)
            {
                if (v.smoke == null || Time.time < v.change) continue;
                v.open = !v.open;
                v.change = Time.time + (v.open ? Random.Range(8f, 22f) : Random.Range(1f, 4f));
                ParticleSystem.EmissionModule e = v.smoke.emission;
                e.rateOverTime = v.open ? 26 * v.strength * Random.Range(0.7f, 1.2f) : 3;
                if (!v.smoke.isPlaying) v.smoke.Play();
            }
        }

        void Find(Vessel ship)
        {
            Vector3 up = ship.upAxis;
            Part tower = ship.parts.Find(p => p.partInfo.name.Contains("Strongback")), stage1 = null, stage2 = null;
            Part core = Webcast.FindTagged(ship, "core") != null ? Webcast.FindTagged(ship, "core").parent : null;
            foreach (Part p in ship.parts)
            {
                if (p.partInfo.name.Contains("S2.Tank")) stage2 = p;
                if (!p.partInfo.name.Contains("S1.Tank")) continue;
                if (stage1 == null || p == core) stage1 = p;
            }
            if (stage1 == null) return;
            // Away from the rocket towards the strongback; the vents blow to both sides of that.
            Vector3 back = Vector3.ProjectOnPlane((tower != null ? tower.transform.position : stage1.transform.position + stage1.transform.right) - stage1.transform.position, up);
            float gap = back.magnitude;
            back.Normalize();
            Vector3 side = Vector3.Cross(up, back);
            foreach (Part p in ship.parts)
                if (p.partInfo.name.Contains("S1.Tank"))
                {
                    Rocket(p, 0.93f, side - back * 0.5f, up);
                    Rocket(p, 0.42f, -side - back * 0.3f, up);
                }
            if (stage2 != null) Rocket(stage2, 0.6f, -side - back * 0.4f, up);
            if (tower != null)
            {
                Vector3 line = At(stage1, 0.97f, up) + back * gap * 0.85f;
                vents.Add(Make(tower.transform, line, side + back * 0.3f, up, 1.3f));
                line = At(stage1, 0.55f, up) + back * gap * 0.85f;
                vents.Add(Make(tower.transform, line, -side + back * 0.3f, up, 1));
                if (stage2 != null)
                {
                    line = At(stage2, 0.45f, up) + back * gap * 0.85f;
                    vents.Add(Make(tower.transform, line, -side + back * 0.3f, up, 1.3f));
                }
            }
            Debug.Log("[FalconTools] pad vents: " + vents.Count + (tower != null ? ", strongback " + gap.ToString("F1") + " m from the rocket" : ", no strongback"));
        }

        // A point on the axis of a tank, 0 at its lower end and 1 at the upper one.
        static Vector3 At(Part tank, float height, Vector3 up)
        {
            float low = 0, high = 0;
            foreach (AttachNode n in tank.attachNodes)
            {
                if (n.id != "top" && n.id != "bottom") continue;
                float h = Vector3.Dot(tank.transform.TransformPoint(n.position) - tank.transform.position, up);
                low = Mathf.Min(low, h); high = Mathf.Max(high, h);
            }
            return tank.transform.position + up * Mathf.Lerp(low, high, height);
        }

        void Rocket(Part tank, float height, Vector3 direction, Vector3 up)
        {
            direction.Normalize();
            Vector3 axis = At(tank, height, up), skin = axis + direction * 1.1f;
            foreach (RaycastHit hit in Physics.RaycastAll(axis + direction * 8, -direction, 8))
                if (hit.collider.GetComponentInParent<Part>() == tank) { skin = hit.point; break; }
            vents.Add(Make(tank.transform, skin, direction, up, 1));
        }

        Vent Make(Transform parent, Vector3 at, Vector3 direction, Vector3 up, float scale)
        {
            GameObject go = new GameObject("FalconTools vent");
            go.layer = 15;
            go.transform.SetParent(parent, true);
            go.transform.position = at;
            go.transform.rotation = Quaternion.LookRotation(direction, up);   // blows along z
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule m = ps.main;
            m.simulationSpace = ParticleSystemSimulationSpace.Local;
            m.scalingMode = ParticleSystemScalingMode.Shape;
            m.startLifetime = new ParticleSystem.MinMaxCurve(2.5f, 4.5f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(1.2f * scale, 2.6f * scale);
            m.startSize = new ParticleSystem.MinMaxCurve(0.35f * scale, 0.6f * scale);
            m.startRotation = new ParticleSystem.MinMaxCurve(0, 2 * Mathf.PI);
            m.maxParticles = 220;
            m.playOnAwake = false;
            ParticleSystem.ShapeModule s = ps.shape;
            s.shapeType = ParticleSystemShapeType.Cone;
            s.angle = 10;
            s.radius = 0.08f * scale;
            ParticleSystem.VelocityOverLifetimeModule wind = ps.velocityOverLifetime;
            wind.enabled = true;
            wind.space = ParticleSystemSimulationSpace.Local;
            wind.x = new ParticleSystem.MinMaxCurve(0.7f, new AnimationCurve(new Keyframe(0, 0.1f), new Keyframe(1, 1)));
            wind.y = new ParticleSystem.MinMaxCurve(2.2f, new AnimationCurve(new Keyframe(0, 0), new Keyframe(1, -1)));   // cold vapour sinks
            wind.z = new ParticleSystem.MinMaxCurve(1.4f, new AnimationCurve(new Keyframe(0, 0), new Keyframe(1, -1)));     // and slows down
            ParticleSystem.SizeOverLifetimeModule grow = ps.sizeOverLifetime;
            grow.enabled = true;
            grow.size = new ParticleSystem.MinMaxCurve(5, new AnimationCurve(new Keyframe(0, 0.2f), new Keyframe(0.3f, 0.6f), new Keyframe(1, 1)));
            ParticleSystem.ColorOverLifetimeModule fade = ps.colorOverLifetime;
            fade.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(0.55f, 0.06f), new GradientAlphaKey(0.28f, 0.4f), new GradientAlphaKey(0, 1) });
            fade.color = g;
            ParticleSystem.RotationOverLifetimeModule turn = ps.rotationOverLifetime;
            turn.enabled = true;
            turn.z = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);
            ParticleSystemRenderer pr = go.GetComponent<ParticleSystemRenderer>();
            pr.material = Vapour();
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pr.receiveShadows = false;
            pr.maxParticleSize = 2;
            return new Vent { smoke = ps, strength = scale, change = Time.time + Random.Range(0f, 2.5f) };
        }

        // A soft round puff with a cloudy edge, computed once.
        Material Vapour()
        {
            return vapour != null ? vapour : vapour = NewVapour();
        }

        // dense: a thick cloud with a clear edge instead of a thin mist.
        public static Material NewVapour(bool dense = false)
        {
            const int N = 128;
            Texture2D tex = new Texture2D(N, N, TextureFormat.ARGB32, true);
            Color32[] px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = (x + 0.5f) / N * 2 - 1, v = (y + 0.5f) / N * 2 - 1, n = 0, w = 0.5f, f = 2.2f;
                    for (int o = 0; o < 4; o++, w *= 0.55f, f *= 2.1f) n += w * Mathf.PerlinNoise(u * f + 17 + o * 31, v * f + 43 + o * 13);
                    float a = Mathf.Clamp01(1 - Mathf.Sqrt(u * u + v * v)) * 1.25f * Mathf.Clamp01(n * 1.7f - 0.25f);
                    if (dense) a = Mathf.Clamp01((1 - Mathf.Sqrt(u * u + v * v)) * 2.4f) * Mathf.Clamp01(n * 1.9f - 0.05f);
                    a = Mathf.SmoothStep(0, 1, a);
                    byte grey = (byte)(225 + 30 * Mathf.Clamp01(n));
                    px[y * N + x] = new Color32(grey, grey, grey, (byte)(255 * a));
                }
            tex.SetPixels32(px);
            tex.Apply(true);
            tex.wrapMode = TextureWrapMode.Clamp;
            Shader sh = Shader.Find("Legacy Shaders/Particles/Alpha Blended") ?? Shader.Find("KSP/Particles/Alpha Blended");
            Debug.Log("[FalconTools] vapour shader " + (sh != null ? sh.name : "missing"));
            return new Material(sh) { mainTexture = tex };
        }
    }
}
