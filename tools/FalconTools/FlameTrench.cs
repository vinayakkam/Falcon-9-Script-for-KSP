// Launch cloud: from engine start until the rocket has climbed away, steam and smoke shoot out of the open end of the flame
// trench, and some of it rises through the grating over the closed end. For Launch Complex 39 of KSC Extended / Tundra
// Space Center, whose model has a real trench: the two gratings (DrainSRB over the open part, DrainSSME over the closed one)
// tell where it is. Fire runs through the trench from the engines to its mouth and turns into smoke on the way, so flames and
// cloud are one stream. On every pad the exhaust also hits the deck once the rocket has left it, and spreads out over the ground.
//
// Everything follows the engines: thrust sets how much and how fast it blows (a Heavy makes far more than a Jaguar 9), the
// height decides where it goes, and the wind is a different one on every flight. The cloud is thousands of soft wisps that melt
// into one flowing body; CloudLight.cs gives it light and shadow.
using System.Collections.Generic;
using UnityEngine;

namespace FalconTools
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class FlameTrench : MonoBehaviour
    {
        const float Clear = 220;          // m above the pad, where the exhaust no longer reaches the trench
        const int Detail = 512;           // pixels, one wisp of the big cloud
        const float FullThrust = 5600;    // kN, a Jaguar Heavy at liftoff
        ParticleSystem jet, run, steam, blast;
        Vector3 mouthAt;                  // open end of the trench, relative to the jet
        float owed;                       // wisps still to come between the flames and the deck
        Vector3 wind;                     // m/s
        float gust;
        Material cloud;
        Light fire;                       // the flames light up the pad, the tower and the rocket
        static byte[] picture, flameSheet;
        static System.Threading.Thread painter;
        Material blaze;                   // glowing gas, adds its light to the picture
        readonly List<ParticleSystem> tongues = new List<ParticleSystem>();    // flames in the trench, on both sides
        readonly CloudLight shading = new CloudLight();
        readonly List<Renderer> silenced = new List<Renderer>();    // the steam that comes with the pad model
        readonly List<ParticleSystem> clouds = new List<ParticleSystem>();
        Vector3 flames;                   // under the engines
        float glow;
        bool searched;
        double padAlt;
        float power;

        void Start()
        {
            if (picture != null || painter != null) return;
            painter = new System.Threading.Thread(() => { flameSheet = SmokePuff.Flames(256); picture = SmokePuff.Sheet(Detail); }) { IsBackground = true };    // takes a few seconds
            painter.Start();
        }

        void OnDestroy()
        {
            Clean();
            if (cloud != null) { Destroy(cloud.mainTexture); Destroy(cloud); }
            if (blaze != null) { Destroy(blaze.mainTexture); Destroy(blaze); }
        }

        void Clean()
        {
            if (jet != null) Destroy(jet.gameObject);
            if (run != null) Destroy(run.gameObject);
            if (steam != null) Destroy(steam.gameObject);
            if (blast != null) Destroy(blast.gameObject);
            if (fire != null) Destroy(fire.gameObject);
            fire = null;
            jet = run = steam = blast = null;
            foreach (Renderer x in silenced) if (x != null) x.enabled = true;
            silenced.Clear();
            clouds.Clear();
            foreach (ParticleSystem ps in tongues) if (ps != null) Destroy(ps.gameObject);
            tongues.Clear();
            power = glow = 0;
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
            if (jet == null && blast == null) return;
            // How much the engines blow into the trench: all of it on the pad, less and less as the rocket rises.
            float now = 0, height = (float)(ship.altitude - padAlt), force = 0;
            if (Webcast.FindTagged(ship, "core") != null && height < Clear)
            {
                float thrust = 0, low = float.MaxValue;
                foreach (Part p in ship.parts)
                    foreach (ModuleEngines e in p.FindModulesImplementing<ModuleEngines>())
                    {
                        if (!e.EngineIgnited) continue;
                        thrust += e.finalThrust;
                        float at = Vector3.Dot(p.transform.position - ship.CoM, ship.upAxis);
                        if (at < low) { low = at; flames = p.transform.position - (Vector3)ship.upAxis * 9; }
                    }
                force = Mathf.Sqrt(Mathf.Clamp01(thrust / FullThrust));
                if (thrust > 5) force = Mathf.Max(force, 0.6f);    // the ignition itself is a burst of fire, before the thrust is there
                float up = Mathf.Clamp01(1 - height / Clear);
                now = force * up * up;
            }
            power = Mathf.MoveTowards(power, now, Time.deltaTime * 6);
            float day = Mathf.Clamp01(Vector3.Dot(ship.upAxis, (Planetarium.fetch.Sun.position - ship.CoMD).normalized) * 3 + 0.25f);
            glow = Mathf.MoveTowards(glow, force, Time.deltaTime * 6);
            if (clouds.Count == 0) foreach (ParticleSystem ps in new[] { jet, run, steam, blast }) if (ps != null) clouds.Add(ps);
            Vector3 pad = (blast != null ? blast : jet).transform.position;
            if (Time.frameCount % 2 == 0) shading.Shade(clouds, pad, ship.upAxis, (Planetarium.fetch.Sun.position - ship.CoMD).normalized, day, flames,
                jet != null ? jet.transform.position + jet.transform.rotation * mouthAt : flames, power, glow * (0.85f + 0.3f * Mathf.PerlinNoise(Time.time * 9, 1)));
            Shine(flames, ship.upAxis, glow);
            // Combustion is never steady: the cloud comes in gusts.
            gust = 0.75f + 0.5f * Mathf.PerlinNoise(Time.time * 1.7f, 3);
            Blow(jet, 230f * power * gust, power);
            Blow(run, 240f * power, power);
            // The flames reach into the trench until the rocket is 60 m up.
            float reach = power * Mathf.InverseLerp(60, 10, height);
            foreach (ParticleSystem ps in tongues) Blow(ps, (ps.name.EndsWith("core") ? 110f : 150f) * reach * gust, reach);
            Blow(steam, 110f * power * (1.5f - 0.5f * gust), power);
            // On the pad the hold-down plate leads everything into the trench. From 5 m up the exhaust hits the deck, most of it
            // between 15 and 80 m.
            float deck = Mathf.InverseLerp(2, 10, height) * Mathf.InverseLerp(190, 80, height);
            Blow(blast, 190f * force * deck * gust, force * deck);
            Column(height, force * deck, ship.upAxis);
        }

        // Orange light of the flames on everything around, with their flicker.
        void Shine(Vector3 at, Vector3 up, float strength)
        {
            if (fire == null)
            {
                fire = new GameObject("FalconTools fire light").AddComponent<Light>();
                fire.type = LightType.Point;
                fire.color = new Color(1, 0.62f, 0.3f);
                fire.shadows = LightShadows.None;
                fire.renderMode = LightRenderMode.ForcePixel;
            }
            fire.enabled = strength > 0.02f;
            fire.transform.position = at + up * 3;
            fire.range = 60 + 60 * strength;
            fire.intensity = 3.2f * strength * (0.8f + 0.4f * Mathf.PerlinNoise(Time.time * 11, 7));
        }

        // Hot exhaust between the end of the flames and the deck, while the rocket climbs away.
        void Column(float height, float strength, Vector3 up)
        {
            const float Flame = 16;    // m below the point under the engines, about where the bright flame ends
            if (blast == null || strength < 0.02f || height < Flame + 6) { owed = 0; return; }
            Quaternion back = Quaternion.Inverse(blast.transform.rotation);
            for (owed = Mathf.Min(owed + 110f * strength * Time.deltaTime, 12); owed >= 1; owed--)
            {
                Vector3 side = Vector3.ProjectOnPlane(Random.insideUnitSphere, up) * 4;
                Vector3 at = flames - up * (Flame + Random.value * Mathf.Max(1, height - Flame)) + side;
                blast.Emit(new ParticleSystem.EmitParams
                {
                    position = back * (at - blast.transform.position),
                    velocity = back * (side * 1.5f - up * 45),
                    startLifetime = Random.Range(0.8f, 1.6f),
                    startSize = Random.Range(12f, 20f) * (0.6f + 0.4f * strength),
                    rotation = Random.Range(0f, 360f)
                }, 1);
            }
        }

        // strength: 0..1, also makes the smoke faster and the wisps larger
        static void Blow(ParticleSystem ps, float rate, float strength)
        {
            if (ps == null) return;
            ParticleSystem.EmissionModule e = ps.emission;
            e.rateOverTime = rate;
            ParticleSystem.MainModule m = ps.main;
            float speed = Fast(ps) * (0.35f + 0.65f * strength), size = Large(ps) * (0.55f + 0.45f * strength);
            m.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.72f, speed);
            m.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size);
            if (rate > 0.5f && !ps.isPlaying) ps.Play();
        }

        // top speed (m/s) and size (m) of the wisps
        static float Fast(ParticleSystem ps) { return ps.name.EndsWith("jet") ? 82 : ps.name.EndsWith("run") ? 60f : ps.name.EndsWith("body") ? 58f : ps.name.EndsWith("core") ? 66f : ps.name.EndsWith("blast") ? 48 : 27; }
        static float Large(ParticleSystem ps) { return ps.name.EndsWith("jet") ? 38 : ps.name.EndsWith("run") ? 19f : ps.name.EndsWith("body") ? 9f : ps.name.EndsWith("core") ? 8f : ps.name.EndsWith("blast") ? 27 : 20; }

        void Find(Vessel ship)
        {
            Vector3 north = Vector3.ProjectOnPlane(ship.mainBody.bodyTransform.up, ship.upAxis).normalized;
            wind = PadWind.At(ship);
            RaycastHit deck;
            if (Physics.Raycast(ship.CoM, -(Vector3)ship.upAxis, out deck, 200, 1 << 15))
            {
                blast = Make("blast", deck.collider.transform, deck.point + (Vector3)ship.upAxis * 2, ship.upAxis, north, Vector3.one);
                ParticleSystem.ShapeModule ring = blast.shape;
                ring.shapeType = ParticleSystemShapeType.Circle;    // outwards in all directions, flat over the ground
                ring.radius = 7;
                ring.scale = Vector3.one;
                Setup(blast, 3.5f, 7, 1000, 3.5f);
                Bump(blast);
            }
            MeshRenderer open = null, closed = null;
            foreach (MeshRenderer r in FindObjectsOfType<MeshRenderer>())
            {
                if (r.gameObject.layer != 15 || r.bounds.SqrDistance(ship.CoM) > 60 * 60) continue;
                if (r.name.StartsWith("DrainSRB")) open = r;
                else if (r.name.StartsWith("DrainSSME")) closed = r;
            }
            Vector3 up = ship.upAxis, mouth, end, out1, out2;
            if (open == null || !Far(open, ship, up, out mouth, out out1)) { Debug.Log("[FalconTools] no flame trench here, exhaust over the deck: " + (blast != null)); return; }
            Silence(open.transform);
            // 7 m deep, 12 m wide. The cloud starts inside, a little before the mouth.
            jet = Make("jet", open.transform, mouth - out1 * 5 - up * 3.8f, out1, up, new Vector3(9, 5, 3));
            Setup(jet, 7, 13, 2200, 8);
            mouthAt = Quaternion.Inverse(jet.transform.rotation) * (mouth - up * 3 - jet.transform.position);
            // From under the engines to a little outside the mouth, so that nothing is empty in between.
            float length = Vector3.Dot(mouth - ship.CoM, out1) + 8;
            run = Make("run", open.transform, mouth + out1 * (8 - length / 2) - up * 1.6f, out1, up, new Vector3(9, 3, length));
            Setup(run, 0.7f, 1.6f, 900, 14f);      // rises through the grating
            Tongues(open.transform, mouth - out1 * (length - 8), out1, up, length);
            if (closed != null && Far(closed, ship, up, out end, out out2))
            {
                float reach = Mathf.Max(18, Vector3.Dot(end - ship.CoM, out2) - 4);    // the whole grating, up to the rocket
                steam = Make("steam", closed.transform, end - out2 * reach / 2 + up * 0.3f, up, -out2, new Vector3(9, reach, 0.5f));
                Setup(steam, 4, 9, 700, 2);
                Bump(steam);
                Tongues(closed.transform, end - out2 * (reach + 4), out2, up, reach * 0.6f);
            }
            Debug.Log("[FalconTools] flame trench: opens " + (mouth - ship.CoM).magnitude.ToString("F0") + " m from the rocket" + (steam != null ? ", steam through the grating" : "") + ", wind " + wind.magnitude.ToString("F1") + " m/s");
        }

        // Flames that shoot along the trench away from the rocket. They only add light, and they fade out in the steam: bright
        // yellow under the engines, never red like burning fuel. from: under the rocket, at the height of the grating
        void Tongues(Transform parent, Vector3 from, Vector3 along, Vector3 up, float length)
        {
            for (int k = 0; k < 2; k++)
            {
                bool core = k == 1;
                float part = length * (core ? 0.45f : 0.7f);     // they start here and fly on
                ParticleSystem ps = Make(core ? "core" : "body", parent, from + along * (1 + part / 2) + up * 0.6f, along, up, new Vector3(core ? 5 : 8, 2, part));
                Setup(ps, core ? 0.15f : 0.25f, core ? 0.35f : 0.75f, core ? 200 : 400, wind);
                Burn(ps, core);
                ps.GetComponent<ParticleSystemRenderer>().material = Blaze();
                tongues.Add(ps);
            }
        }

        Material Blaze()
        {
            return blaze != null ? blaze : blaze = NewBlaze();
        }

        // Glowing gas: adds its light to what is behind it
        public static Material NewBlaze()
        {
            const int N = 256;
            Texture2D tex = new Texture2D(2 * N, 2 * N, TextureFormat.RGBA32, true);
            if (flameSheet == null) flameSheet = SmokePuff.Flames(N);
            tex.LoadRawTextureData(WithMips(flameSheet, tex));
            tex.Apply(true);
            tex.wrapMode = TextureWrapMode.Clamp;
            Material m = new Material(Shader.Find("Legacy Shaders/Particles/Additive") ?? Shader.Find("KSP/Particles/Additive")) { mainTexture = tex };
            m.SetColor("_TintColor", new Color(0.5f, 0.5f, 0.5f, 0.5f));
            return m;
        }

        // Turns smoke into fire: its colours, a short life at full light, drawn out along the way it flies.
        public static void Burn(ParticleSystem ps, bool core)
        {
            Gradient g = new Gradient();
            g.SetKeys(core
                ? new[] { new GradientColorKey(new Color(1, 0.88f, 0.66f), 0), new GradientColorKey(new Color(1, 0.7f, 0.4f), 0.6f), new GradientColorKey(new Color(0.9f, 0.52f, 0.25f), 1) }
                : new[] { new GradientColorKey(new Color(1, 0.74f, 0.44f), 0), new GradientColorKey(new Color(0.9f, 0.56f, 0.28f), 0.5f), new GradientColorKey(new Color(0.55f, 0.36f, 0.22f), 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(core ? 0.7f : 0.5f, 0.1f), new GradientAlphaKey(core ? 0.7f * 0.5f : 0.5f * 0.5f, 0.55f), new GradientAlphaKey(0, 1) });
            ParticleSystem.ColorOverLifetimeModule c = ps.colorOverLifetime;
            c.color = g;
            ParticleSystem.SizeOverLifetimeModule s = ps.sizeOverLifetime;
            s.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, 0.5f), new Keyframe(0.3f, 0.85f), new Keyframe(1, 1.2f)));
            ParticleSystem.NoiseModule n = ps.noise;
            n.strength = 3.5f;
            n.frequency = 0.12f;
            n.scrollSpeed = 2;
            ParticleSystemRenderer pr = ps.GetComponent<ParticleSystemRenderer>();
            pr.renderMode = ParticleSystemRenderMode.Stretch;
            pr.lengthScale = 2.2f;
            pr.velocityScale = 0.03f;
            pr.sortingFudge = -4;       // among the smoke, a little in front
        }

        // The pad has steam of its own in the trench. It is white even at night, and two clouds in one place are too much.
        void Silence(Transform grating)
        {
            Transform pad = grating;      // up to everything that was placed together with the pad
            while (pad.parent != null && pad.parent.GetComponent<PQS>() == null && pad.parent.GetComponent<CelestialBody>() == null) pad = pad.parent;
            foreach (ParticleSystemRenderer x in pad.GetComponentsInChildren<ParticleSystemRenderer>(true))
            {
                if (x.name.StartsWith("FalconTools") || !x.enabled || (x.transform.position - grating.position).sqrMagnitude > 200 * 200) continue;
                x.enabled = false;
                silenced.Add(x);
            }
            Debug.Log("[FalconTools] steam of the pad model switched off: " + silenced.Count + " in " + pad.name);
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

        // Lifetime in s, rise in m/s
        void Setup(ParticleSystem ps, float shortest, float longest, int most, float rise)
        {
            Setup(ps, shortest, longest, most, wind + (Vector3)FlightGlobals.ActiveVessel.upAxis * rise);
        }

        public static void Setup(ParticleSystem ps, float shortest, float longest, int most, Vector3 drift)
        {
            ParticleSystem.MainModule m = ps.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(shortest, longest);
            m.maxParticles = most;
            Drift(ps, ps.transform.InverseTransformDirection(drift));
        }

        // The smoke flows around the tower and the rocket and along the deck, not through them.
        public static void Bump(ParticleSystem ps)
        {
            ParticleSystem.CollisionModule c = ps.collision;
            c.enabled = true;
            c.type = ParticleSystemCollisionType.World;
            c.mode = ParticleSystemCollisionMode.Collision3D;
            c.quality = ParticleSystemCollisionQuality.High;    // the others remember where things were, and KSP moves its world
            c.collidesWith = 1 << 15 | 1 << 0;                  // scenery and parts
            c.radiusScale = 0.05f;
            c.dampen = 0.15f;
            c.bounce = 0.2f;
            c.lifetimeLoss = 0;
            c.maxCollisionShapes = 48;
            c.colliderForce = 0;
            c.enableDynamicColliders = true;
        }

        // Blows along "forward" out of a box; size is that of the box across, up and along.
        ParticleSystem Make(string name, Transform parent, Vector3 at, Vector3 forward, Vector3 upward, Vector3 size)
        {
            if (cloud == null) cloud = NewCloud();
            return Make(name, parent, at, forward, upward, size, cloud);
        }

        public static ParticleSystem Make(string name, Transform parent, Vector3 at, Vector3 forward, Vector3 upward, Vector3 size, Material look)
        {
            GameObject go = new GameObject("FalconTools exhaust " + name) { layer = 15 };
            go.transform.SetParent(parent, true);    // the scenery moves around the rocket, the cloud stays with it
            go.transform.position = at;
            go.transform.rotation = Quaternion.LookRotation(forward, upward);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule m = ps.main;
            m.simulationSpace = ParticleSystemSimulationSpace.Local;
            m.scalingMode = ParticleSystemScalingMode.Shape;
            m.startRotation = new ParticleSystem.MinMaxCurve(0, 2 * Mathf.PI);
            m.startColor = new ParticleSystem.MinMaxGradient(Color.white);
            m.playOnAwake = false;
            ParticleSystem.EmissionModule e = ps.emission;
            e.rateOverTime = 0;
            ParticleSystem.ShapeModule s = ps.shape;
            s.shapeType = ParticleSystemShapeType.Box;
            s.scale = size;
            s.randomDirectionAmount = 0.07f;
            ParticleSystem.LimitVelocityOverLifetimeModule brake = ps.limitVelocityOverLifetime;   // the air stops the cloud
            brake.enabled = true;
            brake.limit = 5;
            brake.dampen = 0.04f;
            ParticleSystem.SizeOverLifetimeModule grow = ps.sizeOverLifetime;
            grow.enabled = true;
            grow.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, 0.3f), new Keyframe(0.2f, 0.62f), new Keyframe(1, 1.15f)));
            ParticleSystem.ColorOverLifetimeModule fade = ps.colorOverLifetime;
            fade.enabled = true;
            Gradient g = new Gradient();     // thin wisps: only many of them together are thick
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(0.7f, 0.03f), new GradientAlphaKey(0.7f * 0.8f, 0.4f), new GradientAlphaKey(0.2f, 0.75f), new GradientAlphaKey(0, 1) });
            fade.color = g;
            ParticleSystem.RotationOverLifetimeModule turn = ps.rotationOverLifetime;
            turn.enabled = true;
            turn.z = new ParticleSystem.MinMaxCurve(-0.1f, 0.1f);
            ParticleSystem.NoiseModule swirl = ps.noise;      // the cloud boils
            swirl.enabled = true;
            swirl.strength = 5;
            swirl.frequency = 0.035f;
            swirl.scrollSpeed = 0.6f;
            swirl.octaveCount = 2;
            swirl.quality = ParticleSystemNoiseQuality.Medium;
            ParticleSystem.TextureSheetAnimationModule kind = ps.textureSheetAnimation;    // one of the four wisps
            kind.enabled = true;
            kind.numTilesX = kind.numTilesY = 2;
            kind.animation = ParticleSystemAnimationType.WholeSheet;
            kind.frameOverTime = new ParticleSystem.MinMaxCurve(0, 0.999f);
            kind.cycleCount = 1;
            ParticleSystemRenderer pr = go.GetComponent<ParticleSystemRenderer>();
            pr.material = look;
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pr.receiveShadows = false;
            pr.maxParticleSize = 3;
            pr.sortMode = ParticleSystemSortMode.Distance;
            return ps;
        }

        public static Material NewCloud(bool fine = false)
        {
            int N = fine ? 256 : Detail;
            if (!fine && painter != null) { painter.Join(); painter = null; }
            if (!fine && picture == null) picture = SmokePuff.Sheet(N);
            Texture2D tex = new Texture2D(2 * N, 2 * N, TextureFormat.RGBA32, true);
            tex.LoadRawTextureData(WithMips(fine ? SmokePuff.Sheet(N, true) : picture, tex));
            tex.Apply(true);
            tex.wrapMode = TextureWrapMode.Clamp;
            Shader sh = Shader.Find("Legacy Shaders/Particles/Alpha Blended") ?? Shader.Find("KSP/Particles/Alpha Blended");
            Material m = new Material(sh) { mainTexture = tex };
            m.SetColor("_TintColor", new Color(0.5f, 0.5f, 0.5f, 0.5f));    // neutral: the light comes from CloudLight
            return m;
        }

        // The raw data must hold the mip levels too; Apply fills them in.
        public static byte[] WithMips(byte[] picture, Texture2D tex)
        {
            byte[] all = new byte[tex.GetRawTextureData().Length];
            System.Buffer.BlockCopy(picture, 0, all, 0, picture.Length);
            return all;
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
