// While the rocket is loaded, cold oxygen boils off: white vapour shoots out of one vent on the strongback, just above the
// interstage, to the side the wind blows to, from the start of the countdown until one minute before liftoff. The vent opens
// and closes by itself like a relief valve. The cold tanks are covered with frost, and a little cold mist slides down them
// for as long as there is frost.
// When the engines light, the frost breaks off piece by piece and falls down along the rocket.
using System.Collections.Generic;
using UnityEngine;

namespace FalconTools
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class PadVents : MonoBehaviour
    {
        class Vent { public ParticleSystem smoke, jet; public float change; public bool open; public float strength, rate, full; }

        const double StopAt = -60;   // s before liftoff

        readonly List<Vent> vents = new List<Vent>();
        Material vapour, ice, solidIce;
        class Coat { public bool solid; public GameObject skin; public float length, radius; public ParticleSystem chips, powder, mist; }
        readonly List<Coat> frost = new List<Coat>();
        const float BreaksFrom = -2.5f, BreaksFor = 24;    // s before and after liftoff
        const int Stages = 9;
        Texture2D[] stages, solidStages;
        Material chip;
        float thick;                 // of the frost, 0..1
        bool searched;

        const int IceWide = 512, IceHigh = 768;
        byte[][] pictures, solidPictures, restPictures;
        Texture2D[] restStages;
        Vessel looked;               // for the tanks of Starship
        class Cloud { public ParticleSystem smoke; public float rate, phase; }
        readonly List<Cloud> clouds = new List<Cloud>();     // Starship: vapour from the vents of the rocket and the fog on the ground
        byte[] chips;
        System.Threading.Thread painter;

        void Start()
        {
            // takes about a second, so not in the middle of the game
            painter = new System.Threading.Thread(() =>
            {
                pictures = FrostSkin.Pictures(IceWide, IceHigh, 1.3, Stages);
                solidPictures = FrostSkin.Solid(2 * IceWide, 2 * IceHigh, 1.0, 10, 1);
                restPictures = new[] { FrostSkin.Rest(2 * IceWide, 2 * IceHigh, 8.5 / 18) };
                chips = FrostSkin.Chips(128);
            }) { IsBackground = true };
            painter.Start();
            InvokeRepeating("Tick", 1, 0.1f);
        }

        void OnDestroy()
        {
            Clear();
            Thaw();
            if (ice != null) Destroy(ice);
            if (solidIce != null) Destroy(solidIce);
            if (restIce != null) Destroy(restIce);
            if (stages != null) foreach (Texture2D s in stages) Destroy(s);
            if (solidStages != null) foreach (Texture2D s in solidStages) Destroy(s);
            if (restStages != null) foreach (Texture2D s in restStages) Destroy(s);
            if (chip != null) { Destroy(chip.mainTexture); Destroy(chip); }
            if (vapour != null) { Destroy(vapour.mainTexture); Destroy(vapour); }
        }

        void Clear()
        {
            foreach (Vent v in vents)
            {
                if (v.smoke != null) Destroy(v.smoke.gameObject);
                if (v.jet != null) Destroy(v.jet.gameObject);
            }
            vents.Clear();
            searched = false;
        }

        void Tick()
        {
            Vessel ship = FlightGlobals.ActiveVessel;
            if (Webcast.Active && Webcast.Clock < -4 && ship != null && ship != looked) { looked = ship; Starship(ship); }
            Billow(ship);
            FrostUp();
            Returning();
            bool loading = Webcast.Active && Webcast.Clock < StopAt && ship != null;
            if (!loading)
            {
                foreach (Vent v in vents) if (v.smoke != null) { v.smoke.Stop(); if (v.jet != null) v.jet.Stop(); }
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
                if (v.smoke == null) continue;
                if (Time.time >= v.change)
                {
                    v.open = !v.open;
                    v.change = Time.time + (v.open ? Random.Range(10f, 26f) : Random.Range(2f, 5f));
                    v.full = v.open ? Random.Range(0.75f, 1.1f) : 0.08f;
                }
                // The valve opens at once, the pressure falls slowly, and the stream flutters.
                v.rate = Mathf.MoveTowards(v.rate, v.full, v.rate < v.full ? 0.12f : 0.05f);
                ParticleSystem.EmissionModule e = v.smoke.emission;
                e.rateOverTime = 105 * v.strength * v.rate * (0.7f + 0.6f * Mathf.PerlinNoise(Time.time * 1.3f, v.strength * 9 + v.change));
                ParticleSystem.MainModule m = v.smoke.main;
                float speed = 8 * v.strength * (0.35f + 0.65f * v.rate);
                m.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.7f, speed);
                ParticleSystem.MainModule j = v.jet.main;
                j.startSpeed = new ParticleSystem.MinMaxCurve(speed * 1.1f, speed * 1.6f);
                ParticleSystem.EmissionModule je = v.jet.emission;
                je.rateOverTime = v.rate < 0.15f ? 0 : 150 * v.rate;
                if (!v.jet.isPlaying) v.jet.Play();
            }
        }

        // Where the frost sits on Starship, after photos of the loaded rocket. Super Heavy: the oxygen tank from the engine section
        // up, a bare steel ring at the common dome, the methane tank, and a bare top with the grid fins. The ship: its two
        // tanks only, from 2 m below the top of the aft flaps up, not the skirt, the payload bay or the nose, and nothing on the side with the heat shield.
        void Starship(Vessel ship)
        {
            foreach (Part p in ship.parts)
            {
                string n = p.partInfo.name;
                if (n.StartsWith("SEP.25.BOOSTER.CORE")) { Band(p, -23.6f, 1.1f, false, "Oxidizer"); Band(p, 1.6f, 14.9f, false, "LqdMethane"); }
                else if (n.StartsWith("SEP.25.SHIP.CORE")) { Band(p, -4.7f, 3.2f, true, "Oxidizer"); Band(p, 3.7f, 11.6f, true, "LqdMethane"); }
                else if (n.StartsWith("SEP.26.BOOSTER.CORE")) { Band(p, -20.6f, 6.3f, false, "Oxidizer"); Band(p, 6.8f, 19.2f, false, "LqdMethane"); }
                else if (n.StartsWith("SEP.26.SHIP.CORE")) { Band(p, -7.3f, 2.0f, true, "Oxidizer"); Band(p, 2.5f, 8.4f, true, "LqdMethane"); }
            }
            if (frost.Count == 0) return;
            thick = 0.98f;
            Vector3 up = ship.upAxis;
            Part booster = ship.parts.Find(p => p.partInfo.name.EndsWith("BOOSTER.CORE")), upper = ship.parts.Find(p => p.partInfo.name.EndsWith("SHIP.CORE"));
            Part mount = ship.parts.Find(p => p.partInfo.name.StartsWith("SLE.SS.OLM") || p.partInfo.name.StartsWith("OLM.B2")), tower = ship.parts.Find(p => p.partInfo.name.StartsWith("SLE.SS.OLIT.Core") || p.partInfo.name.StartsWith("OLIT.2"));
            if (booster == null || mount == null) return;
            // The oxygen boils off through vents on the side of the tower: thick white vapour that falls along the tank and drifts away.
            Vector3 side = tower != null ? Vector3.ProjectOnPlane(tower.transform.position - booster.transform.position, up).normalized : booster.transform.right;
            Vector3 across = Vector3.Cross(up, side);
            if (Vector3.Dot(across, PadWind.At(ship)) < 0) across = -across;
            Vector3 vent = (side * 0.45f + across).normalized;
            // It belongs to the mount: what is in the air stays behind when the rocket leaves.
            Plume(mount, booster.transform.position + up * -2.2f + vent * 2.9f, vent, up, 1.5f, 52);
            Plume(mount, booster.transform.position + up * 14.5f + vent * 2.9f, vent, up, 0.9f, 32);
            if (upper != null) Plume(mount, upper.transform.position + up * 3.8f + vent * 2.9f, vent, up, 0.7f, 24);
            // Cold fog comes down from the mount and rolls away over the ground.
            RaycastHit hit;
            Vector3 beside = mount.transform.position + vent * 14 + up * 4;
            float ground = Physics.Raycast(beside, -up, out hit, 60, 1 << 15) ? Vector3.Dot(hit.point - mount.transform.position, up) : -7;
            Fog(mount, mount.transform.position + up * (ground + 1.6f), up);
            Debug.Log("[FalconTools] Starship: " + clouds.Count + " clouds of vapour, ground " + ground.ToString("F1") + " m from the mount's origin");
        }

        void Plume(Part from, Vector3 at, Vector3 out_, Vector3 up, float scale, float rate)
        {
            ParticleSystem ps = Stream(from.transform, at, Quaternion.LookRotation(out_, up));
            ParticleSystem.MainModule m = ps.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(7, 13);
            m.startSpeed = new ParticleSystem.MinMaxCurve(2.5f * scale, 5.5f * scale);
            m.startSize = new ParticleSystem.MinMaxCurve(1.6f * scale, 4.6f * scale);
            m.maxParticles = 700;
            ParticleSystem.ShapeModule s = ps.shape;
            s.shapeType = ParticleSystemShapeType.Cone;
            s.angle = 9;
            s.radius = 0.2f * scale;
            ParticleSystem.LimitVelocityOverLifetimeModule brake = ps.limitVelocityOverLifetime;
            brake.enabled = true;
            brake.limit = 0.7f;
            brake.dampen = 0.05f;
            Drift(ps, PadWind.At(FlightGlobals.ActiveVessel) * 0.75f - up * 1.5f);
            Look(ps, 0.12f, 0.32f, 0.17f);
            Begin(ps, rate);
        }

        void Fog(Part mount, Vector3 at, Vector3 up)
        {
            ParticleSystem ps = Stream(mount.transform, at, Quaternion.LookRotation(up, mount.transform.forward));
            ParticleSystem.MainModule m = ps.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(9, 17);
            m.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.6f);      // outwards from the mount
            m.startSize = new ParticleSystem.MinMaxCurve(5, 11);
            m.maxParticles = 520;
            ParticleSystem.ShapeModule s = ps.shape;
            s.shapeType = ParticleSystemShapeType.Circle;
            s.radius = 9;
            s.radiusThickness = 0.8f;
            Drift(ps, PadWind.At(FlightGlobals.ActiveVessel) * 0.55f);
            Look(ps, 0.35f, 0.17f, 0.15f);
            Flat(ps, 8, 17, 2.2f, 4.5f);      // low and wide
            ParticleSystem.NoiseModule swirl = ps.noise;
            swirl.strength = 0.2f;
            Begin(ps, 38);
        }

        void Begin(ParticleSystem ps, float rate)
        {
            ParticleSystem.EmissionModule e = ps.emission;
            e.rateOverTime = rate;
            ps.Simulate(9, true, true);     // it has been venting for a while already
            ps.Play();
            clouds.Add(new Cloud { smoke = ps, rate = rate, phase = Random.Range(0f, 50f) });
        }

        // The vents breathe while the rocket is loaded, close just before the start, and the engines blow the rest away.
        void Billow(Vessel ship)
        {
            if (clouds.Count == 0) return;
            double clock = Webcast.Active ? Webcast.Clock : 999;
            if (clock > 12 || ship == null)
            {
                foreach (Cloud c in clouds) if (c.smoke != null) Destroy(c.smoke.gameObject);
                clouds.Clear();
                return;
            }
            float day = Mathf.Clamp01(Vector3.Dot(ship.upAxis, (Planetarium.fetch.Sun.position - ship.CoMD).normalized) * 3 + 0.25f), light = Mathf.Lerp(0.05f, 0.5f, day);
            vapour.SetColor("_TintColor", new Color(light, light, light * 1.02f, 0.5f));
            foreach (Cloud c in clouds)
            {
                if (c.smoke == null) continue;
                ParticleSystem.EmissionModule e = c.smoke.emission;
                e.rateOverTime = clock > -5 ? 0 : c.rate * (0.55f + 0.9f * Mathf.PerlinNoise(Time.time * 0.22f, c.phase));
            }
        }

        static float Full(Part tank, string what)     // how full it is, 0..1
        {
            PartResource r = tank.Resources.Get(what);
            return r == null || r.maxAmount <= 0 ? 0 : (float)(r.amount / r.maxAmount);
        }

        // The whole tank is white, like on the photos: cold gas chills the wall above the liquid too. An empty tank stays bare.
        // The tiles sit on one half of the ship only: that is where the middle of their mesh lies.
        static Vector3 Tiles(Part tank)
        {
            Vector3 bare = Vector3.zero;
            foreach (MeshFilter f in tank.GetComponentsInChildren<MeshFilter>())
                if ((f.name == "Tiles" || f.name == "NewTiles") && f.sharedMesh != null)      // Block 2, Block 3
                    bare = Vector3.ProjectOnPlane(f.transform.TransformPoint(f.sharedMesh.bounds.center) - tank.transform.position, tank.transform.up);
            return bare;
        }

        void Band(Part tank, float from, float to, bool shield, string what)
        {
            if (Full(tank, what) < 0.2f) return;
            Vector3 up = tank.transform.up, bare = shield ? Tiles(tank) : Vector3.zero;
            Cover(tank, tank.transform.position + up * from, tank.transform.position + up * to, up, 2.853f, bare.normalized, true);     // 2 cm above the hull: right on it the two surfaces flicker
        }

        // Booster and ship from liftoff to the catch: the frost of the pad stays on the steel, but only where there is still cold liquid
        // behind it. So it sinks in each of the two tanks as they empty, down to the narrow bands of the landing propellant.
        // 'skin' is the ragged upper end, 'old' the frost of the pad below it. The ship's melts in its reentry.
        // After the catch the booster's tanks blow off their pressure.
        class Rest { public Part tank; public float atStart = 1; public float from, whole, liquid, level = -1, turn; public string holds; public GameObject skin; public Material ice; public Coat old; public float cut; public Vector3[] shape; public Vector2[] picture; }
        class Tanks { public string part; public readonly List<Rest> rests = new List<Rest>(); public float nextLook, cold, white = 1; }
        readonly Tanks boosterTanks = new Tanks { part = "BOOSTER.CORE" }, shipTanks = new Tanks { part = "SHIP.CORE" };
        Material restIce;
        ParticleSystem relief;

        void Levels(Tanks t)
        {
            if (!Webcast.Active || Webcast.Clock < 20) return;
            bool ship = t == shipTanks;
            if (t.rests.Count == 0)
            {
                if (Time.time < t.nextLook) return;
                t.nextLook = Time.time + 2;
                foreach (Vessel v in FlightGlobals.VesselsLoaded)
                {
                    Part b = v.parts.Find(p => p.partInfo.name.EndsWith(t.part));
                    if (b == null) continue;
                    bool newer = b.partInfo.name.StartsWith("SEP.26");
                    // Two tanks, oxygen below and methane above, each 'liquid' metres high.
                    if (ship)
                    {
                        t.rests.Add(new Rest { tank = b, holds = "Oxidizer", from = newer ? -7.3f : -4.7f, whole = 8.5f, liquid = newer ? 9.3f : 7.9f });
                        t.rests.Add(new Rest { tank = b, holds = "LqdMethane", from = newer ? 2.5f : 3.7f, whole = 8.5f, liquid = newer ? 5.9f : 7.9f, turn = 0.37f });
                    }
                    else
                    {
                        t.rests.Add(new Rest { tank = b, holds = "Oxidizer", from = newer ? -20.6f : -23.6f, whole = 8.5f, liquid = newer ? 26.9f : 24.7f });
                        t.rests.Add(new Rest { tank = b, holds = "LqdMethane", from = newer ? 6.8f : 1.6f, whole = 8.5f, liquid = newer ? 12.4f : 13.3f, turn = 0.37f });
                    }
                    t.cold = 0;
                    t.white = 1;
                    // The ship starts with partly filled tanks, but its frost covers them whole: the level counts from what it had at
                    // liftoff. Loaded later in the flight, it is taken from how our crafts are filled.
                    if (ship)
                        foreach (Rest s in t.rests) s.atStart = Webcast.Clock < 100 ? Mathf.Max(0.05f, Full(b, s.holds)) : newer ? 0.44f : 0.65f;
                    foreach (Rest s in t.rests)
                    {
                        Coat c = frost.Find(k => k.solid && k.skin != null && k.skin.GetComponentInParent<Part>() == b && Mathf.Abs(Vector3.Dot(k.skin.transform.position - b.transform.position, b.transform.up) - s.from) < 0.5f);
                        if (c == null) continue;
                        frost.Remove(c);
                        if (c.mist != null) { c.mist.Stop(); Destroy(c.mist.gameObject, 8); }
                        c.skin.GetComponent<MeshRenderer>().sharedMaterial = new Material(solidIce);
                        s.old = c;
                        s.level = s.cut = s.liquid;
                        Mesh m = c.skin.GetComponent<MeshFilter>().sharedMesh;
                        s.shape = m.vertices;
                        s.picture = m.uv;
                        t.cold = 0.9f;
                    }
                    Debug.Log("[FalconTools] frost of " + b.partInfo.name + " follows its tanks' levels, frost of the pad on " + t.rests.FindAll(s => s.old != null).Count + " of 2");
                    break;
                }
                return;
            }
            Part tank = t.rests[0].tank;
            if (tank == null || tank.vessel == null)     // recovered or lost
            {
                foreach (Rest s in t.rests)
                {
                    Uncover(s);
                    if (s.skin != null) { Destroy(s.skin.GetComponent<MeshFilter>().sharedMesh); Destroy(s.skin); }
                    if (s.ice != null) Destroy(s.ice);
                }
                t.rests.Clear();
                t.nextLook = Time.time + 30;
                return;
            }
            Vessel own = tank.vessel;
            t.cold = Mathf.MoveTowards(t.cold, 0.9f, 0.1f / 30);      // it grows within half a minute
            bool hot = ship && own.verticalSpeed < -20 && own.altitude < 62000 && own.srfSpeed > 1000;
            if (hot) t.white = Mathf.MoveTowards(t.white, 0, 0.1f / 40);
            float shows = t.cold * t.white;
            foreach (Rest s in t.rests)
            {
                if (s.skin != null) continue;
                if (solidIce == null && solidPictures == null) return;
                Vector3 up = s.tank.transform.up;
                float was = thick;
                Cover(s.tank, s.tank.transform.position + up * s.from, s.tank.transform.position + up * (s.from + s.whole), up, 2.868f, ship ? Tiles(s.tank).normalized : Vector3.zero, true);
                thick = was;
                Coat c = frost[frost.Count - 1];    // not one of those that break off at liftoff
                frost.RemoveAt(frost.Count - 1);
                if (c.mist != null) Destroy(c.mist.gameObject);
                s.skin = c.skin;
                if (restIce == null) restIce = NewIce(restPictures, out restStages);
                // its own picture, from the bottom to the top of the coat
                Mesh sheet = s.skin.GetComponent<MeshFilter>().sharedMesh;
                Vector2[] uv = sheet.uv;
                Vector3[] at = sheet.vertices;
                for (int i = 0; i < uv.Length; i++) uv[i].y = Mathf.Clamp(at[i].y / s.whole, 0.001f, 0.999f);
                sheet.uv = uv;
                s.ice = new Material(restIce);
                s.skin.GetComponent<MeshRenderer>().sharedMaterial = s.ice;
            }
            foreach (Rest s in t.rests)
            {
                if (s.ice == null) continue;
                // it sinks with the liquid, a little later than it: ice needs time to melt
                float stands = Mathf.Clamp01(Full(tank, s.holds) / s.atStart) * s.liquid, top = (float)FrostSkin.Level;
                s.level = s.level < 0 ? stands : Mathf.MoveTowards(s.level, stands, Webcast.Clock < 200 ? 0.022f : 0.012f);
                float low = Mathf.Max(0, s.level - 5);         // this piece moves down with the level, the frost under it stays where it is
                s.skin.transform.position = tank.transform.position + tank.transform.up * (s.from + low);
                s.ice.mainTexture.wrapModeV = TextureWrapMode.Clamp;      // nothing above its upper end
                s.ice.mainTextureOffset = new Vector2(s.turn, Mathf.Clamp(top - (s.level - low) / s.whole, -0.2f, 1));
                Tint(s.ice, shows, Day(own));      // dark at night
                Shorten(s, s.level - 2.5f);
                if (s.old != null) Tint(s.old.skin.GetComponent<MeshRenderer>().sharedMaterial, shows / 0.9f, Day(own));
            }
        }

        static void Tint(Material m, float shows, float day)
        {
            m.SetFloat("_Opacity", shows);
            m.SetColor("_Color", new Color(White.r, White.g, White.b, shows));
            Glow(m, day);
        }

        void Uncover(Rest s)
        {
            if (s.old == null) return;
            if (s.old.skin != null)
            {
                Destroy(s.old.skin.GetComponent<MeshRenderer>().sharedMaterial);
                Destroy(s.old.skin.GetComponent<MeshFilter>().sharedMesh);
                Destroy(s.old.skin);
            }
            s.old = null;
        }

        void Returning()
        {
            Levels(boosterTanks);
            Levels(shipTanks);
            Part booster = boosterTanks.rests.Count > 0 ? boosterTanks.rests[0].tank : null;
            if (booster == null || booster.vessel == null || Webcast.Clock < 175) return;
            bool still = booster.vessel.srfSpeed < 3 && booster.vessel.radarAltitude < 200 && booster.vessel.ctrlState.mainThrottle < 0.01f;
            if (still && relief == null)
            {
                Vector3 up = booster.transform.up, aside = Vector3.ProjectOnPlane(PadWind.At(booster.vessel), up).normalized;
                relief = Stream(booster.transform, booster.transform.position + up * -2.2f + aside * 2.9f, Quaternion.LookRotation(aside, up));
                ParticleSystem.MainModule m = relief.main;
                m.startLifetime = new ParticleSystem.MinMaxCurve(4, 8);
                m.startSpeed = new ParticleSystem.MinMaxCurve(5, 9);
                m.startSize = new ParticleSystem.MinMaxCurve(2.5f, 6);
                m.maxParticles = 300;
                ParticleSystem.ShapeModule shape = relief.shape;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 9;
                shape.radius = 0.3f;
                Drift(relief, PadWind.At(booster.vessel) * 0.7f - up * 0.8f);
                Look(relief, 0.1f, 0.28f, 0.14f);
                ParticleSystem.EmissionModule e = relief.emission;
                e.rateOverTime = 32;
                relief.Play();
            }
        }

        // Cuts the frost of the pad off at a height above the bottom of its tank.
        void Shorten(Rest s, float height)
        {
            if (s.old == null || s.old.skin == null) return;
            MeshFilter f = s.old.skin.GetComponent<MeshFilter>();
            if (height < 0.2f) { Uncover(s); return; }
            if (s.cut - height < 0.1f) return;
            s.cut = height;
            Vector3[] at = (Vector3[])s.shape.Clone();
            Vector2[] uv = (Vector2[])s.picture.Clone();
            for (int i = 0; i < at.Length; i++)
                if (at[i].y > height) { uv[i].y = s.picture[0].y + (uv[i].y - s.picture[0].y) * height / at[i].y; at[i].y = height; }
            f.sharedMesh.vertices = at;
            f.sharedMesh.uv = uv;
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
            foreach (Part p in ship.parts)
                if (p.partInfo.name.Contains("S1.Tank")) Frost(p, 0.5f, 0.97f, up);
            if (stage2 != null) Frost(stage2, 0.06f, 0.94f, up);
            if (tower == null) { Debug.Log("[FalconTools] pad vents: no strongback"); return; }
            Vector3 back = Vector3.ProjectOnPlane(tower.transform.position - stage1.transform.position, up);
            Vector3 side = Vector3.Cross(up, back.normalized);
            if (Vector3.Dot(side, PadWind.At(ship)) < 0) side = -side;
            // just above the interstage, where the second stage begins, but never above the strongback
            Vector3 joint = stage2 != null ? At(stage2, 0, up) + up * 2.4f : At(stage1, 1, up) + up * 4;
            float high = Mathf.Min(Vector3.Dot(joint - tower.transform.position, up), Top(tower, up) - 0.8f);
            Vector3 at = stage1.transform.position + back * 0.85f;
            at += up * (Vector3.Dot(tower.transform.position - at, up) + high);
            vents.Add(Make(tower.transform, at, side + back.normalized * 0.25f, up, 1.5f));
            Debug.Log("[FalconTools] pad vent on the strongback, " + high.ToString("F1") + " m up, frost on " + frost.Count + " tanks");
        }

        // Height of the highest visible piece of a part above its own position.
        static float Top(Part p, Vector3 up)
        {
            float top = 0;
            foreach (MeshRenderer m in p.GetComponentsInChildren<MeshRenderer>())
            {
                MeshFilter f = m.GetComponent<MeshFilter>();
                if (!m.enabled || f == null || f.sharedMesh == null || m.GetComponentInParent<Part>() != p) continue;
                Bounds b = f.sharedMesh.bounds;
                for (int q = 0; q < 8; q++)
                {
                    Vector3 c = b.center + Vector3.Scale(b.extents, new Vector3((q & 1) * 2 - 1, (q >> 1 & 1) * 2 - 1, (q >> 2) * 2 - 1));
                    top = Mathf.Max(top, Vector3.Dot(m.transform.TransformPoint(c) - p.transform.position, up));
                }
            }
            return top;
        }

        void FrostUp()
        {
            if (frost.Count == 0) return;
            double clock = Webcast.Active ? Webcast.Clock : 999;
            // On Starship's bare steel it holds: Levels takes it over in flight.
            bool steel = frost[0].solid;
            if (frost.Count == 0) return;
            if (clock > (steel ? 60 : BreaksFor + 5)) { Thaw(); return; }
            thick = Mathf.MoveTowards(thick, 1, 0.1f / 45);
            // most of it goes in the first seconds
            float gone = Mathf.Clamp01(((float)clock - BreaksFrom) / (BreaksFor - BreaksFrom));
            gone = 1 - (1 - gone) * (1 - gone);
            Show(ice, stages, gone, new Color(1.5f, 1.57f, 1.72f));    // this shader makes it darker than the paint of the tank
            if (steel) gone = 0;
            Show(solidIce, solidStages, 0, White);
            Glow(solidIce, ActiveDay());
            foreach (Coat c in frost)
            {
                if (c.mist == null) continue;
                // in flight the air stream carries it off
                Vessel ship = c.mist.GetComponentInParent<Part>().vessel;
                float speed = ship != null && clock > 0 ? (float)ship.srfSpeed : 0;
                Vector3 up = ship != null ? c.skin.transform.up : Vector3.up;
                Drift(c.mist, (ship != null && clock <= 0 ? PadWind.At(ship) * 0.22f : Vector3.zero) - up * (2.6f + 0.8f * speed));
                ParticleSystem.EmissionModule e = c.mist.emission;
                e.rateOverTime = (c.solid ? 5 * c.length : 34) * thick * (steel && clock > 0 ? Mathf.Clamp01(1 - (float)clock / 20) : 1 - gone);
                if (!c.mist.isPlaying && gone < 1) c.mist.Play();
            }
            if (!steel && gone > 0 && gone < 1) foreach (Coat c in frost) if (c.skin != null) Break(c, 1 - gone);
        }

        // Fresh frost scatters the light of the whole sky, so it is bright on the side away from the sun too.
        public static Color White = new Color(1.72f, 1.80f, 1.92f);
        public static float Scatter = 0.33f;

        static float ActiveDay() { return Day(FlightGlobals.ActiveVessel); }

        static float Day(Vessel ship)
        {
            return ship == null ? 0 : Mathf.Clamp01(Vector3.Dot(ship.upAxis, (Planetarium.fetch.Sun.position - ship.CoMD).normalized) * 3 + 0.1f);
        }

        static void Glow(Material m, float day)
        {
            if (m != null) m.SetColor("_EmissiveColor", new Color(0.94f, 0.97f, 1) * Scatter * day);
        }

        void Show(Material m, Texture2D[] row, float gone, Color tint)
        {
            if (m == null) return;
            m.mainTexture = row[Mathf.Min(row.Length - 1, Mathf.FloorToInt(gone * row.Length))];
            m.SetFloat("_Opacity", thick);
            tint.a = thick;
            m.SetColor("_Color", tint);
        }

        // Pieces and ice dust come loose somewhere on the tank. The rocket climbs away from them faster and faster.
        void Break(Coat c, float strength)
        {
            Vessel ship = c.skin.GetComponentInParent<Part>().vessel;
            float speed = ship != null ? (float)ship.srfSpeed : 0, down = 11 + 0.12f * speed;
            float day = ship == null ? 1 : Mathf.Clamp01(Vector3.Dot(ship.upAxis, (Planetarium.fetch.Sun.position - ship.CoMD).normalized) * 3 + 0.25f);
            float light = Mathf.Lerp(0.05f, 0.5f, day);
            chip.SetColor("_TintColor", new Color(light, light, light * 1.02f, 0.5f));
            foreach (ParticleSystem ps in new[] { c.chips, c.powder })
            {
                bool dust = ps == c.powder;
                ParticleSystem.ForceOverLifetimeModule pull = ps.forceOverLifetime;
                pull.enabled = true;
                pull.space = ParticleSystemSimulationSpace.Local;
                pull.y = new ParticleSystem.MinMaxCurve(-down * (dust ? 0.35f : 1.15f), -down * (dust ? 0.2f : 0.75f));
                pull.x = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
                pull.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
                int many = Mathf.RoundToInt(c.length * strength * (dust ? 0.6f : 4) * Random.Range(0.4f, 1.6f));
                for (int i = 0; i < many; i++)
                {
                    float a = Random.Range(0, 2 * Mathf.PI), small = Random.value;
                    Vector3 away = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    ParticleSystem.EmitParams e = new ParticleSystem.EmitParams();
                    e.position = away * (c.radius + 0.05f) + Vector3.up * Random.Range(0.05f, 0.95f) * c.length;
                    e.velocity = away * Random.Range(0.2f, 1.4f) + Vector3.down * Random.Range(0, 1.5f);
                    e.startSize = dust ? Random.Range(0.5f, 1.3f) : 0.07f + 0.42f * small * small * small;
                    e.startLifetime = dust ? Random.Range(1.2f, 2.4f) : Random.Range(1.8f, 3.2f);
                    ps.Emit(e, 1);
                }
            }
        }

        // The ship stays white: its tanks are cold all the way through space, only the heat of its reentry clears the steel.
        void Thaw()
        {
            foreach (Coat c in frost) if (c.skin != null) { if (c.mist != null) Destroy(c.mist.gameObject); Destroy(c.skin.GetComponent<MeshFilter>().sharedMesh); Destroy(c.skin); }
            frost.Clear();
        }

        // A coat of frost: a thin, patchy white skin just outside the tank, between two heights (0 lower end, 1 upper end).
        void Frost(Part tank, float from, float to, Vector3 up)
        {
            Vector3 low = At(tank, from, up), high = At(tank, to, up);
            Cover(tank, low, high, up, Radius(tank, low, up, (high - low).magnitude) + 0.015f, Vector3.zero, false);
        }

        // bare: the side that stays free of frost, zero for none
        void Cover(Part tank, Vector3 low, Vector3 high, Vector3 up, float radius, Vector3 bare, bool solid, float part = 1)
        {
            float length = (high - low).magnitude;
            Quaternion turned = Quaternion.FromToRotation(Vector3.up, up);
            Vector3 free = Quaternion.Inverse(turned) * -bare;
            float arc = bare == Vector3.zero ? 2 * Mathf.PI : 0.96f * Mathf.PI, first = bare == Vector3.zero ? 0 : Mathf.Atan2(free.z, free.x) - arc / 2;
            int Around = 128, Rows = solid ? 72 : 12;
            Vector3[] at = new Vector3[(Around + 1) * (Rows + 1)], normal = new Vector3[at.Length];
            Vector2[] uv = new Vector2[at.Length];
            int[] tri = new int[Around * Rows * 6];
            for (int y = 0, n = 0; y <= Rows; y++)
                for (int x = 0; x <= Around; x++, n++)
                {
                    float a = first + arc * x / Around;
                    normal[n] = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    at[n] = normal[n] * radius + Vector3.up * length * y / Rows;
                    if (solid) normal[n] = Dented(normal[n], length * y / Rows);
                    uv[n] = new Vector2(arc / (2 * Mathf.PI) * x / Around, 1 - part + part * y / Rows);   // cut off at the bottom: the soft frost line stays at the top
                }
            for (int y = 0, k = 0; y < Rows; y++)
                for (int x = 0; x < Around; x++)
                {
                    int n = y * (Around + 1) + x, m = n + Around + 1;
                    tri[k++] = n; tri[k++] = m; tri[k++] = n + 1;
                    tri[k++] = n + 1; tri[k++] = m; tri[k++] = m + 1;
                }
            Mesh skin = new Mesh { vertices = at, normals = normal, uv = uv, triangles = tri };
            skin.RecalculateBounds();
            if (solid) { if (solidIce == null) solidIce = NewIce(solidPictures, out solidStages); }
            else if (ice == null) ice = NewIce(pictures, out stages);
            if (frost.Count == 0) thick = 0.35f;
            GameObject go = new GameObject("FalconTools frost") { layer = tank.gameObject.layer };
            go.transform.position = low;
            go.transform.rotation = turned;
            go.transform.SetParent(tank.transform, true);
            go.AddComponent<MeshFilter>().sharedMesh = skin;
            MeshRenderer r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = solid ? solidIce : ice;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            frost.Add(new Coat { solid = solid, skin = go, length = length, radius = radius, chips = solid ? null : Pieces(go.transform, true), powder = solid ? null : Pieces(go.transform, false), mist = solid ? Sheets(tank, low, up, radius, length) : Mist(tank, low + up * length * 0.85f, up, radius) });
            Debug.Log("[FalconTools] frost on " + tank.partInfo.name + ": radius " + radius.ToString("F2") + " m, " + length.ToString("F1") + " m long");
        }

        // The thin steel rings are a little dented and drawn in at their welds: the light plays on them and the coat does not look flat.
        static Vector3 Dented(Vector3 n, float height)
        {
            // large, soft unevenness; nothing that repeats from ring to ring
            float sideways = 0.10f * (Mathf.PerlinNoise(3 + 2.2f * n.x, 5 + 2.2f * n.z + 0.45f * height) - 0.5f) + 0.05f * (Mathf.PerlinNoise(40 + 6 * n.x + 0.3f * height, 45 + 6 * n.z) - 0.5f);
            float upwards = 0.10f * (Mathf.PerlinNoise(20 + 3 * n.x, height * 0.7f + 3 * n.z) - 0.5f);
            return (n + new Vector3(-n.z, 0, n.x) * sideways + Vector3.up * upwards).normalized;
        }

        ParticleSystem Pieces(Transform skin, bool solid)
        {
            ParticleSystem ps = Stream(skin, skin.position, skin.rotation);
            ParticleSystem.MainModule m = ps.main;
            m.maxParticles = solid ? 1800 : 260;
            if (!solid) { Look(ps, 0.4f, 0.3f, 0.14f); return ps; }
            m.startRotation3D = true;
            m.startRotationX = m.startRotationY = m.startRotationZ = new ParticleSystem.MinMaxCurve(0, 2 * Mathf.PI);
            Look(ps, 1, 1, 1);
            ParticleSystem.NoiseModule none = ps.noise;
            none.enabled = false;
            ParticleSystem.RotationOverLifetimeModule tumble = ps.rotationOverLifetime;
            tumble.separateAxes = true;
            tumble.x = tumble.y = tumble.z = new ParticleSystem.MinMaxCurve(-6, 6);
            if (chip == null)
            {
                painter.Join();
                Texture2D tex = new Texture2D(256, 256, TextureFormat.RGBA32, true);
                tex.LoadRawTextureData(FlameTrench.WithMips(chips, tex));
                tex.Apply(true);
                chip = new Material(vapour.shader) { mainTexture = tex };
            }
            ps.GetComponent<ParticleSystemRenderer>().sharedMaterial = chip;
            return ps;
        }

        // The usual distance of the tank's surface from its axis.
        static float Radius(Part tank, Vector3 low, Vector3 up, float length)
        {
            List<float> all = new List<float>();
            foreach (MeshFilter f in tank.GetComponentsInChildren<MeshFilter>())
            {
                MeshRenderer m = f.GetComponent<MeshRenderer>();
                if (m == null || !m.enabled || f.sharedMesh == null || !f.sharedMesh.isReadable || f.GetComponentInParent<Part>() != tank) continue;
                foreach (Vector3 v in f.sharedMesh.vertices)
                {
                    Vector3 d = f.transform.TransformPoint(v) - low;
                    float h = Vector3.Dot(d, up), away = Vector3.ProjectOnPlane(d, up).magnitude;
                    if (h > -length && h < length * 1.2f && away > 0.6f) all.Add(away);
                }
            }
            if (all.Count < 20) return 1.25f;
            all.Sort();
            return all[all.Count / 2];
        }

        Material NewIce(byte[][] painted, out Texture2D[] stages)
        {
            painter.Join();
            stages = new Texture2D[painted.Length];
            for (int i = 0; i < stages.Length; i++)
            {
                int fine = painted[i].Length > 4 * IceWide * IceHigh ? 2 : 1;
                Texture2D tex = new Texture2D(fine * IceWide, fine * IceHigh, TextureFormat.RGBA32, true) { anisoLevel = 8 };
                tex.LoadRawTextureData(FlameTrench.WithMips(painted[i], tex));
                tex.Apply(true);
                stages[i] = tex;
            }
            Shader sh = Shader.Find("KSP/Alpha/Translucent") ?? Shader.Find("Legacy Shaders/Transparent/Diffuse");
            string known = "";
            for (int i = 0; sh != null && i < sh.GetPropertyCount(); i++) known += " " + sh.GetPropertyName(i);
            Debug.Log("[FalconTools] frost shader " + (sh != null ? sh.name : "missing") + ":" + known);
            return new Material(sh) { mainTexture = stages[0] };
        }

        // A point on the axis of a tank, 0 at its lower end and 1 at the upper one.
        static Vector3 At(Part tank, float height, Vector3 up)
        {
            float low = -Top(tank, -up), high = Top(tank, up);
            return tank.transform.position + up * Mathf.Lerp(low, high, height);
        }

        Vent Make(Transform parent, Vector3 at, Vector3 direction, Vector3 up, float scale)
        {
            ParticleSystem ps = Stream(parent, at, Quaternion.LookRotation(direction, up));   // blows along z
            ParticleSystem.MainModule m = ps.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(4, 10);
            m.startColor = new ParticleSystem.MinMaxGradient(new Color(0.62f, 0.68f, 0.77f), Color.white);
            m.startSpeed = 0;
            m.startSize = new ParticleSystem.MinMaxCurve(0.9f * scale, 3.2f * scale);
            m.maxParticles = 1100;
            ParticleSystem.ShapeModule s = ps.shape;
            s.shapeType = ParticleSystemShapeType.Cone;
            s.angle = 5;
            s.radius = 0.07f * scale;
            ParticleSystem.LimitVelocityOverLifetimeModule brake = ps.limitVelocityOverLifetime;   // the air stops the jet
            brake.enabled = true;
            brake.limit = 0.6f;
            brake.dampen = 0.03f;
            Drift(ps, PadWind.At(FlightGlobals.ActiveVessel) - up * 1.1f);      // cold vapour sinks
            Look(ps, 0.07f, 0.42f, 0.2f);
            ParticleSystem.NoiseModule swirl = ps.noise;    // curls that get finer
            swirl.strength = 1.1f;
            swirl.frequency = 0.45f;
            swirl.octaveCount = 2;
            return new Vent { smoke = ps, jet = Jet(parent, at, direction, up, scale), strength = scale, change = Time.time + Random.Range(0f, 2.5f) };
        }

        // The first few metres out of the nozzle: a tight white jet, drawn out along its way.
        ParticleSystem Jet(Transform parent, Vector3 at, Vector3 direction, Vector3 up, float scale)
        {
            ParticleSystem ps = Stream(parent, at, Quaternion.LookRotation(direction, up));
            ParticleSystem.MainModule m = ps.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.6f);
            m.startSpeed = 0;
            m.startSize = new ParticleSystem.MinMaxCurve(0.5f * scale, 0.9f * scale);
            m.maxParticles = 150;
            ParticleSystem.ShapeModule s = ps.shape;
            s.shapeType = ParticleSystemShapeType.Cone;
            s.angle = 3;
            s.radius = 0.04f * scale;
            Look(ps, 0.15f, 0.8f, 0.45f);
            ParticleSystemRenderer pr = ps.GetComponent<ParticleSystemRenderer>();
            pr.renderMode = ParticleSystemRenderMode.Stretch;
            pr.lengthScale = 1.6f;
            pr.velocityScale = 0.05f;
            return ps;
        }

        // Cold air around a tank, from the upper part downwards.
        ParticleSystem Mist(Part tank, Vector3 at, Vector3 up, float radius)
        {
            ParticleSystem ps = Stream(tank.transform, at, Quaternion.LookRotation(up, tank.transform.forward));
            ParticleSystem.MainModule m = ps.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(4, 7);
            m.startSpeed = 0.15f;
            m.startSize = new ParticleSystem.MinMaxCurve(1.6f, 2.8f);
            m.maxParticles = 260;
            ParticleSystem.ShapeModule s = ps.shape;
            s.shapeType = ParticleSystemShapeType.Circle;
            s.radius = radius + 0.2f;
            s.radiusThickness = 0;
            Look(ps, 0.45f, 0.2f, 0.13f);
            return ps;
        }

        // Starship: cold air comes off the whole wall and slides down along it in tall, thin sheets.
        ParticleSystem Sheets(Part tank, Vector3 low, Vector3 up, float radius, float length)
        {
            ParticleSystem ps = Stream(tank.transform, low, Quaternion.LookRotation(up, tank.transform.forward));
            ParticleSystem.MainModule m = ps.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(3, 6.5f);
            m.startSpeed = 0;
            m.maxParticles = 800;
            ParticleSystem.ShapeModule s = ps.shape;
            s.shapeType = ParticleSystemShapeType.ConeVolume;
            s.radiusThickness = 0;      // on the wall only
            s.angle = 0;
            s.radius = radius + 0.5f;
            s.length = length * 0.95f;
            Look(ps, 0.55f, 0.12f, 0.085f);
            Flat(ps, 2.0f, 3.8f, 2.6f, 4.8f);
            ParticleSystem.NoiseModule swirl = ps.noise;
            swirl.strength = 0.25f;
            return ps;
        }

        // Upright pictures of their own width and height that hardly turn.
        static void Flat(ParticleSystem ps, float narrow, float wide, float low, float high)
        {
            ParticleSystem.MainModule m = ps.main;
            m.startSize3D = true;
            m.startSizeX = new ParticleSystem.MinMaxCurve(narrow, wide);
            m.startSizeY = new ParticleSystem.MinMaxCurve(low, high);
            m.startSizeZ = 1;
            m.startRotation = new ParticleSystem.MinMaxCurve(-0.12f, 0.12f);
            ParticleSystem.RotationOverLifetimeModule turn = ps.rotationOverLifetime;
            turn.enabled = false;
        }

        ParticleSystem Stream(Transform parent, Vector3 at, Quaternion turned)
        {
            GameObject go = new GameObject("FalconTools vent") { layer = 15 };
            go.transform.SetParent(parent, true);
            go.transform.position = at;
            go.transform.rotation = turned;
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule m = ps.main;
            m.simulationSpace = ParticleSystemSimulationSpace.Local;
            m.scalingMode = ParticleSystemScalingMode.Shape;
            m.startRotation = new ParticleSystem.MinMaxCurve(0, 2 * Mathf.PI);
            m.startColor = new ParticleSystem.MinMaxGradient(new Color(0.86f, 0.89f, 0.94f), Color.white);
            m.playOnAwake = false;
            return ps;
        }

        // The wind takes the vapour along, more and more over its life.
        static void Drift(ParticleSystem ps, Vector3 speed)
        {
            speed = ps.transform.InverseTransformDirection(speed);
            ParticleSystem.VelocityOverLifetimeModule wind = ps.velocityOverLifetime;
            wind.enabled = true;
            wind.space = ParticleSystemSimulationSpace.Local;
            AnimationCurve later = new AnimationCurve(new Keyframe(0, 0), new Keyframe(0.25f, 0.6f), new Keyframe(1, 1));
            wind.x = new ParticleSystem.MinMaxCurve(speed.x, later);
            wind.y = new ParticleSystem.MinMaxCurve(speed.y, later);
            wind.z = new ParticleSystem.MinMaxCurve(speed.z, later);
        }

        // first: size at birth compared with the full one; dense, thin: opacity at the start and halfway
        void Look(ParticleSystem ps, float first, float dense, float thin)
        {
            ParticleSystem.SizeOverLifetimeModule grow = ps.sizeOverLifetime;
            grow.enabled = true;
            grow.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, first), new Keyframe(0.25f, Mathf.Max(first, 0.42f)), new Keyframe(1, 1)));
            ParticleSystem.ColorOverLifetimeModule fade = ps.colorOverLifetime;
            fade.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(dense, 0.03f), new GradientAlphaKey(thin, 0.4f), new GradientAlphaKey(thin * 0.35f, 0.75f), new GradientAlphaKey(0, 1) });
            fade.color = g;
            ParticleSystem.RotationOverLifetimeModule turn = ps.rotationOverLifetime;
            turn.enabled = true;
            turn.z = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);
            ParticleSystem.NoiseModule swirl = ps.noise;
            swirl.enabled = true;
            swirl.strength = 0.7f;
            swirl.frequency = 0.22f;
            swirl.scrollSpeed = 0.5f;
            swirl.quality = ParticleSystemNoiseQuality.Medium;
            ParticleSystem.TextureSheetAnimationModule kind = ps.textureSheetAnimation;    // one of the four wisps
            kind.enabled = true;
            kind.numTilesX = kind.numTilesY = 2;
            kind.animation = ParticleSystemAnimationType.WholeSheet;
            kind.frameOverTime = new ParticleSystem.MinMaxCurve(0, 0.999f);
            kind.cycleCount = 1;
            ParticleSystemRenderer pr = ps.GetComponent<ParticleSystemRenderer>();
            if (vapour == null) vapour = FlameTrench.NewCloud(true);
            pr.material = vapour;
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pr.receiveShadows = false;
            pr.maxParticleSize = 2;
            pr.sortMode = ParticleSystemSortMode.Distance;
        }
    }
}
