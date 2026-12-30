// The attitude globe on the overlay: the vehicle itself, small, inside a globe with the horizon as a disc and a mark for north.
// It is a copy of the game's own parts, so flaps, grid fins and engines are where they really are. The copy is lit by its own lamp
// and only exists for the moment in which its own camera takes the picture. Seen from a little above, looking north-northeast.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FalconTools
{
    public class AttitudeGlobe
    {
        const int Layer = 29;                       // KSP's layer for measuring drag: no camera in flight shows it
        const float Above = 17, Heading = 25;       // deg: where it is seen from
        readonly float middle, radius;              // m: middle of the vehicle above its tank's origin, radius of the globe
        readonly string tankName;

        public RenderTexture Picture { get; private set; }
        public bool Ready { get; private set; }

        GameObject root, body, ground, course, rim;
        Camera eye;
        Light lampLight, edgeLight;
        Vessel of;
        int parts;
        Part tank;
        float builtAt;
        struct Copy { public Transform from, to; public Renderer seen; public GameObject shown; }
        readonly List<Copy> copies = new List<Copy>();
        readonly List<Object> made = new List<Object>();

        public AttitudeGlobe(string tankName, float middle, float radius)
        {
            this.tankName = tankName;
            this.middle = middle;
            this.radius = radius;
        }

        // Where north is on the picture, in radii of the globe from its middle, y upwards.
        public static Vector2 North
        {
            get
            {
                Vector3 p = Quaternion.Inverse(Quaternion.Euler(Above, Heading, 0)) * Vector3.forward;
                return new Vector2(p.x, p.y);
            }
        }

        public void Render(Vessel v, int size)
        {
            if (v == null || !v.loaded) return;
            if (root == null) Scene();
            if (Picture == null || Picture.width != size)
            {
                if (Picture != null) Picture.Release();
                // without an alpha channel: whatever a part's shader writes there does not matter
                RenderTextureFormat f = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGB111110Float) ? RenderTextureFormat.RGB111110Float : RenderTextureFormat.ARGB32;
                Picture = new RenderTexture(size, size, 24, f) { antiAliasing = 8, hideFlags = HideFlags.HideAndDontSave };
            }
            // again after parts have gone, and once more a little later when the mods have set up their looks
            if (v != of || v.parts.Count != parts || tank == null) { Build(v); builtAt = Time.unscaledTime; }
            else if (builtAt > 0 && Time.unscaledTime > builtAt + 4) { Build(v); builtAt = 0; }
            if (tank == null) return;

            Vector3 up = (v.CoMD - v.mainBody.position).normalized;
            Vector3 north = Vector3.ProjectOnPlane(v.mainBody.transform.up, up).normalized;
            Quaternion toGlobe = Quaternion.Inverse(Quaternion.LookRotation(north, up));       // x east, y up, z north
            Vector3 center = tank.transform.position + tank.transform.up * middle;
            Tower(v, up);
            Place(copies, toGlobe, center);
            Place(tower, toGlobe, center - up * lift);
            Together(toGlobe, center);
            Vector3 way = toGlobe * (Vector3)v.srf_velocity;
            way.y = 0;
            course.SetActive(way.magnitude > 5);
            if (way.magnitude > 5) course.transform.localRotation = Quaternion.LookRotation(way, Vector3.up);

            root.transform.position = up * 5000;       // far from the pad, whose hidden pieces on the same layer would get into the picture
            root.SetActive(true);
            // only its own lamp and the same soft light by day and night: no sun, no plasma
            List<Light> others = new List<Light>();
            foreach (Light l in Light.GetLights(LightType.Directional, Layer)) if (l != lampLight && l != edgeLight && l.enabled) { others.Add(l); l.enabled = false; }
            AmbientMode mode = RenderSettings.ambientMode;
            Color ambient = RenderSettings.ambientLight;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.32f, 0.33f, 0.36f);
            eye.targetTexture = Picture;
            eye.Render();
            eye.targetTexture = null;
            RenderSettings.ambientMode = mode;
            RenderSettings.ambientLight = ambient;
            foreach (Light l in others) l.enabled = true;
            root.SetActive(false);
            Ready = true;
        }

        // Writes a large picture of it, for looking at it closely.
        public static void Save(Vessel v, bool booster, string file, bool pretend = false)
        {
            AttitudeGlobe g = booster ? new AttitudeGlobe("BOOSTER.CORE", -3.8f, 24f) : new AttitudeGlobe("SHIP.CORE", 6.2f, 18.6f);
            g.pretend = pretend;
            g.Render(v, 900);
            if (g.Ready)
            {
                RenderTexture was = RenderTexture.active;
                RenderTexture.active = g.Picture;
                Texture2D t = new Texture2D(900, 900, TextureFormat.RGB24, false);
                t.ReadPixels(new Rect(0, 0, 900, 900), 0, 0);
                RenderTexture.active = was;
                System.IO.File.WriteAllBytes(file, ImageConversion.EncodeToPNG(t));
                Object.Destroy(t);
            }
            g.Close();
        }

        public void Forget() { Ready = false; }

        public void Close()
        {
            if (Picture != null) Picture.Release();
            foreach (Object o in made) Object.Destroy(o);
            foreach (Object o in towerMade) Object.Destroy(o);
            if (root != null) Object.Destroy(root);
            Ready = false;
        }

        void Build(Vessel v)
        {
            of = v;
            parts = v.parts.Count;
            tank = v.parts.Find(p => p.partInfo != null && p.partInfo.name.EndsWith(tankName));
            foreach (Copy c in copies) Object.Destroy(c.shown);
            copies.Clear();
            foreach (Object o in made) Object.Destroy(o);
            made.Clear();
            Dictionary<Material, Material> looks = new Dictionary<Material, Material>();
            string own = tankName.Substring(0, tankName.IndexOf('.') + 1), other = own == "SHIP." ? "BOOSTER." : "SHIP.";
            foreach (Part p in v.parts)
            {
                // on the pad and at the tower only its own parts
                string n = p.partInfo.name;
                if (IsTower(p) || n.Contains(other) || own == "BOOSTER." && n.Contains("RAPTOR")) continue;
                Take(p, copies, made, looks, 1);
            }
            Debug.Log("[FalconTools] attitude globe: " + copies.Count + " pieces of " + v.vesselName + (tank == null ? ", no tank" : ""));
        }

        // Only the column and its arms: no mount, no plate under it, no fuel arm
        static bool IsColumn(Part p) { return IsArm(p) || p.partInfo.name.Contains("OLIT") && !p.partInfo.name.Contains("SQD") && !p.partInfo.name.Contains("Base"); }

        static bool IsArm(Part p) { return p.partInfo.name.Contains("OLIT.MZ") || p.partInfo.name.Contains("Chopsticks"); }

        // The parts of the launch towers, of both mods
        static bool IsTower(Part p)
        {
            string n = p.partInfo.name;
            return n.StartsWith("SLE") || n.StartsWith("OLIT") || n.StartsWith("OLM") || n.StartsWith("PadB") || n.StartsWith("Sqd");
        }

        // When the vehicle comes to the tower for its catch, the real tower comes into the globe, with its arms as they close.
        // Vehicle and tower side by side: as they come together both get smaller and move over, so that the glass holds them both.
        void Together(Quaternion toGlobe, Vector3 center)
        {
            float near = 0;
            Vector3 aside = Vector3.zero;
            if (tower.Count > 0 && trunk != null)
            {
                aside = toGlobe * (trunk.position - center);
                aside.y = 0;
                near = Mathf.SmoothStep(0, 1, (75 - aside.magnitude) / 40);
            }
            body.transform.localScale = Vector3.one * Mathf.Lerp(1, 0.74f, near);
            body.transform.localPosition = -aside.normalized * 4.4f * near;
        }

        // Only the upper end of the tower: triangles outside of these heights are left out.
        static Mesh Cut(Mesh from, Transform at, Vector3 up, float low, float high)
        {
            if (!from.isReadable) return null;
            Vector3[] p = from.vertices;
            float[] h = new float[p.Length];
            for (int i = 0; i < p.Length; i++) h[i] = Vector3.Dot(at.TransformPoint(p[i]), up);
            Mesh m = Object.Instantiate(from);
            for (int s = 0; s < from.subMeshCount; s++)
            {
                int[] all = from.GetTriangles(s);
                List<int> keep = new List<int>();
                for (int i = 0; i < all.Length; i += 3)
                {
                    float a = h[all[i]], b = h[all[i + 1]], c = h[all[i + 2]];
                    // long struts that begin inside stay, but nothing that reaches far out
                    if (Mathf.Min(a, Mathf.Min(b, c)) > low - 3 && Mathf.Max(a, Mathf.Max(b, c)) < high + 3 && (a + b + c) / 3 > low && (a + b + c) / 3 < high) { keep.Add(all[i]); keep.Add(all[i + 1]); keep.Add(all[i + 2]); }
                }
                m.SetTriangles(keep, s);
            }
            return m;
        }

        Transform trunk;             // a part of the tower itself, for where it stands
        bool pretend;                // on the pad: as it will look in the catch
        float lift;

        void Tower(Vessel v, Vector3 up)
        {
            const float Near = 90;       // m
            Vector3 at = tank.transform.position;
            if (Time.unscaledTime > towerLook)
            {
                towerLook = Time.unscaledTime + 1;
                List<Part> found = new List<Part>();
                foreach (Vessel o in FlightGlobals.VesselsLoaded)
                    foreach (Part p in o.parts)
                        if (p.partInfo != null && IsColumn(p) && (p.transform.position - at).magnitude < Near + 60) found.Add(p);
                if (!pretend && v.missionTime < 60 && v.situation != Vessel.Situations.LANDED) found.Clear();      // not while it is leaving
                if (found.Count != towerParts)
                {
                    foreach (Copy c in tower) Object.Destroy(c.shown);
                    tower.Clear();
                    foreach (Object o in towerMade) Object.Destroy(o);
                    towerMade.Clear();
                    Dictionary<Material, Material> looks = new Dictionary<Material, Material>();
                    trunk = null;
                    // how high the arms are: the tower is shown from below the vehicle's end to just above them
                    float arms = 0;
                    int pieces = 0, locked = 0;
                    foreach (Part p in found)
                        if (IsArm(p))
                            foreach (MeshRenderer r in p.GetComponentsInChildren<MeshRenderer>())
                                if (r.enabled && r.GetComponentInParent<Part>() == p) { arms += Vector3.Dot(r.bounds.center, up); pieces++; }
                    if (pieces > 0) arms /= pieces;
                    if (pretend) lift = 0.33f * radius + (radius > 20 ? 6 : 0) + Vector3.Dot(tank.transform.position + tank.transform.up * middle, up) - arms;
                    foreach (Part p in found)
                    {
                        // the arms are painted black: lighter here, or they vanish in front of the dark glass
                        bool arm = IsArm(p);
                        int first = tower.Count;
                        Take(p, tower, towerMade, arm ? new Dictionary<Material, Material>() : looks, arm ? 3.5f : 0.8f);
                        if (arm || pieces == 0) continue;
                        trunk = p.transform;
                        for (int i = tower.Count - 1; i >= first; i--)
                        {
                            MeshFilter shape = tower[i].shown.GetComponent<MeshFilter>();
                            Mesh cut = Cut(shape.sharedMesh, tower[i].from, up, arms - 1.35f * radius, arms + 11);
                            if (cut == null) { locked++; continue; }
                            towerMade.Add(cut);
                            if (cut.triangles.Length > 0) { shape.sharedMesh = cut; continue; }
                            Object.Destroy(tower[i].shown);
                            tower.RemoveAt(i);
                        }
                    }
                    towerParts = found.Count;
                    if (towerParts > 0) Debug.Log("[FalconTools] attitude globe: the tower, " + tower.Count + " pieces of " + towerParts + " parts, " + locked + " could not be cut, arms " + (arms - Vector3.Dot(tank.transform.position, up)).ToString("F1") + " m above the tank's origin");
                }
            }
        }

        readonly List<Copy> tower = new List<Copy>();
        readonly List<Object> towerMade = new List<Object>();
        int towerParts;
        float towerLook;

        void Take(Part p, List<Copy> into, List<Object> owned, Dictionary<Material, Material> looks, float bright)
        {
            Shader plain = Shader.Find("KSP/Diffuse");
            foreach (MeshRenderer r in p.GetComponentsInChildren<MeshRenderer>(true))
            {
                MeshFilter f = r.GetComponent<MeshFilter>();
                Material m = r.sharedMaterial;
                if (f == null || f.sharedMesh == null || m == null || r.GetComponentInParent<Part>() != p) continue;
                if (r.name.StartsWith("FalconTools") || m.renderQueue >= 2900) continue;       // frost, flames and glass
                string shader = m.shader.name;
                if (shader.Contains("Waterfall") || shader.Contains("Particle") || shader.Contains("Additive")) continue;
                Material look;
                if (!looks.TryGetValue(m, out look))
                {
                    look = new Material(plain);
                    if (m.HasProperty("_MainTex"))
                    {
                        look.mainTexture = m.mainTexture;
                        look.mainTextureScale = m.mainTextureScale;
                        look.mainTextureOffset = m.mainTextureOffset;
                    }
                    if (bright != 1) look.SetColor("_Color", new Color(bright, bright, bright));
                    looks[m] = look;
                    owned.Add(look);
                }
                GameObject go = new GameObject("part") { layer = Layer };
                go.transform.SetParent(body.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = f.sharedMesh;
                MeshRenderer to = go.AddComponent<MeshRenderer>();
                Material[] all = new Material[Mathf.Max(1, r.sharedMaterials.Length)];
                for (int i = 0; i < all.Length; i++) all[i] = look;
                to.sharedMaterials = all;
                to.shadowCastingMode = ShadowCastingMode.Off;
                to.receiveShadows = false;
                into.Add(new Copy { from = r.transform, to = go.transform, seen = r, shown = go });
            }
        }

        static void Place(List<Copy> list, Quaternion toGlobe, Vector3 center)
        {
            foreach (Copy c in list)
            {
                bool there = c.from != null && c.seen != null && c.seen.enabled && c.from.gameObject.activeInHierarchy;
                if (c.shown.activeSelf != there) c.shown.SetActive(there);
                if (!there) continue;
                c.to.localPosition = toGlobe * (c.from.position - center);
                c.to.localRotation = toGlobe * c.from.rotation;
                c.to.localScale = c.from.lossyScale;
            }
        }

        void Scene()
        {
            root = new GameObject("FalconTools globe") { layer = Layer };
            root.SetActive(false);
            body = Child("vehicle");
            Quaternion view = Quaternion.Euler(Above, Heading, 0);

            GameObject lamp = Child("lamp");
            lamp.transform.localRotation = view * Quaternion.Euler(38, 42, 0);      // over the left shoulder
            Light light = lamp.AddComponent<Light>();
            lampLight = light;
            light.type = LightType.Directional;
            light.cullingMask = 1 << Layer;
            light.intensity = 1.2f;
            light.shadows = LightShadows.None;
            light.renderMode = LightRenderMode.ForcePixel;

            // a cooler, weaker one from behind on the other side draws the edge
            GameObject behind = Child("edge lamp");
            behind.transform.localRotation = view * Quaternion.Euler(-12, 215, 0);
            edgeLight = behind.AddComponent<Light>();
            edgeLight.type = LightType.Directional;
            edgeLight.cullingMask = 1 << Layer;
            edgeLight.color = new Color(0.7f, 0.82f, 1);
            edgeLight.intensity = 0.75f;
            edgeLight.shadows = LightShadows.None;
            edgeLight.renderMode = LightRenderMode.ForcePixel;

            GameObject cam = Child("camera");
            cam.transform.localRotation = view;
            cam.transform.localPosition = view * Vector3.back * 200;
            eye = cam.AddComponent<Camera>();
            eye.enabled = false;
            eye.orthographic = true;
            eye.orthographicSize = radius * 1.02f;
            eye.aspect = 1;
            eye.nearClipPlane = 1;
            eye.farClipPlane = 400;
            eye.cullingMask = 1 << Layer;
            eye.clearFlags = CameraClearFlags.SolidColor;
            eye.backgroundColor = new Color(0.03f, 0.032f, 0.037f, 1);
            eye.renderingPath = RenderingPath.Forward;
            eye.allowHDR = false;
            eye.allowMSAA = true;
            eye.useOcclusionCulling = false;

            Material glass = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 3000 };
            glass.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            glass.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            glass.SetInt("_Cull", (int)CullMode.Off);
            glass.SetInt("_ZWrite", 0);
            glass.SetInt("_ZTest", (int)CompareFunction.LessEqual);     // the vehicle above the horizon hides the disc, the disc covers what is below

            Shape disc = new Shape(), way = new Shape(), ring = new Shape(), back = new Shape(), glow = new Shape();
            const int n = 144;
            Color faint = new Color(1, 1, 1, 0.15f), edge = new Color(1, 1, 1, 0.45f);
            for (int i = 0; i < n; i++) disc.Triangle(Vector3.zero, On(i, n), On(i + 1, n), new Color(0.75f, 0.77f, 0.8f, 0.13f));
            disc.Bar(Vector3.back, Vector3.forward, Vector3.right, 0.012f, faint);
            disc.Bar(Vector3.left, Vector3.right, Vector3.forward, 0.012f, faint);
            // a compass rose: a mark every 30 degrees, longer ones at north, east, south and west
            for (int i = 0; i < 12; i++)
            {
                Vector3 o = On(i, 12);
                disc.Bar(o * (i % 3 == 0 ? 0.86f : 0.92f), o * 0.985f, Vector3.Cross(Vector3.up, o), i % 3 == 0 ? 0.028f : 0.016f, new Color(1, 1, 1, i % 3 == 0 ? 0.7f : 0.4f));
            }
            // the globe's lines through north and south, east and west, brighter on the near side
            for (int k = 0; k < 2; k++)
                for (int i = 0; i < n; i++)
                {
                    Vector3 a = Up(i, n), b = Up(i + 1, n);
                    if (k == 1) { a = new Vector3(0, a.y, a.x); b = new Vector3(0, b.y, b.x); }
                    float near = Mathf.Clamp01(0.5f - 0.5f * Vector3.Dot(a, view * Vector3.forward));
                    disc.Quad(a * 0.99f, b * 0.99f, b, a, new Color(1, 1, 1, 0.04f + 0.12f * near));
                }
            for (int i = 0; i < n; i++) disc.Quad(On(i, n) * 0.985f, On(i + 1, n) * 0.985f, On(i + 1, n), On(i, n), edge);
            // where it is flying to: a line with an arrowhead
            way.Bar(Vector3.zero, Vector3.forward * 0.8f, Vector3.right, 0.022f, new Color(1, 1, 1, 0.85f));
            way.Triangle(new Vector3(-0.055f, 0, 0.77f), new Vector3(0.055f, 0, 0.77f), Vector3.forward * 0.95f, new Color(1, 1, 1, 0.95f));
            for (int i = 0; i < n; i++)
            {
                Vector3 a = view * Up(i, n), b = view * Up(i + 1, n), front = view * Vector3.back * 3;
                ring.Quad(a * 0.984f + front, b * 0.984f + front, b + front, a + front, edge);
            }
            // The glass: darker in the middle, lighter towards the edge, behind everything; a soft light on it at the upper left, in front.
            Vector3 far = view * Vector3.forward * 1.5f, close = view * Vector3.back * 1.5f;
            const int rings = 16;
            for (int j = 0; j < rings; j++)
                for (int i = 0; i < n; i++)
                {
                    float u = (float)j / rings, w = (j + 1f) / rings;
                    Vector3 a = view * Up(i, n), b = view * Up(i + 1, n);
                    back.Quad(a * u + far, b * u + far, b * w + far, a * w + far, Glass(u), Glass(u), Glass(w), Glass(w));
                    float turn = Mathf.DeltaAngle(360f * i / n, 128), next = Mathf.DeltaAngle(360f * (i + 1) / n, 128);
                    glow.Quad(a * u + close, b * u + close, b * w + close, a * w + close, Shine(u, turn), Shine(u, next), Shine(w, next), Shine(w, turn));
                }
            GameObject behindAll = Child("glass"), inFront = Child("shine");
            back.Give(behindAll, new Material(glass) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 2990 }, Layer);
            glow.Give(inFront, new Material(glass) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 3010 }, Layer);
            behindAll.transform.localScale = inFront.transform.localScale = Vector3.one * radius;
            ground = Child("horizon");
            disc.Give(ground, glass, Layer);
            course = Child("course");
            way.Give(course, glass, Layer);
            rim = Child("rim");
            ring.Give(rim, glass, Layer);
            foreach (GameObject g in new[] { ground, course, rim }) g.transform.localScale = Vector3.one * radius;
        }

        GameObject Child(string name)
        {
            GameObject g = new GameObject(name) { layer = Layer };
            g.transform.SetParent(root.transform, false);
            return g;
        }

        static Color Glass(float r) { return Color.Lerp(new Color(0.045f, 0.05f, 0.06f, 1), new Color(0.17f, 0.19f, 0.225f, 1), r * r * r * r); }
        static Color Shine(float r, float turn) { return new Color(0.9f, 0.95f, 1, 0.17f * Mathf.Exp(-turn * turn / 1500) * Mathf.Exp(-(r - 0.86f) * (r - 0.86f) / 0.008f)); }

        static Vector3 On(int i, int n) { float a = 2 * Mathf.PI * i / n; return new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)); }
        static Vector3 Up(int i, int n) { float a = 2 * Mathf.PI * i / n; return new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0); }

        class Shape
        {
            readonly List<Vector3> at = new List<Vector3>();
            readonly List<Color> color = new List<Color>();
            readonly List<int> index = new List<int>();

            public void Triangle(Vector3 a, Vector3 b, Vector3 c, Color col)
            {
                foreach (Vector3 p in new[] { a, b, c }) { index.Add(at.Count); at.Add(p); color.Add(col); }
            }

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color ca, Color cb, Color cc, Color cd)
            {
                Vector3[] p = { a, b, c, a, c, d };
                Color[] q = { ca, cb, cc, ca, cc, cd };
                for (int i = 0; i < 6; i++) { index.Add(at.Count); at.Add(p[i]); color.Add(q[i]); }
            }

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col) { Triangle(a, b, c, col); Triangle(a, c, d, col); }

            public void Bar(Vector3 a, Vector3 b, Vector3 side, float wide, Color col)
            {
                side *= wide / 2;
                Quad(a - side, b - side, b + side, a + side, col);
            }

            public void Give(GameObject to, Material m, int layer)
            {
                Mesh mesh = new Mesh();
                mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(at);
                mesh.SetColors(color);
                mesh.SetTriangles(index, 0);
                mesh.RecalculateBounds();
                to.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer r = to.AddComponent<MeshRenderer>();
                r.sharedMaterial = m;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
        }
    }
}
