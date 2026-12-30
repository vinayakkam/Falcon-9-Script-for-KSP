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
        Light lampLight;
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
            foreach (Copy c in copies)
            {
                bool there = c.from != null && c.seen != null && c.seen.enabled && c.from.gameObject.activeInHierarchy;
                if (c.shown.activeSelf != there) c.shown.SetActive(there);
                if (!there) continue;
                c.to.localPosition = toGlobe * (c.from.position - center);
                c.to.localRotation = toGlobe * c.from.rotation;
                c.to.localScale = c.from.lossyScale;
            }
            Vector3 way = toGlobe * (Vector3)v.srf_velocity;
            way.y = 0;
            course.SetActive(way.magnitude > 5);
            if (way.magnitude > 5) course.transform.localRotation = Quaternion.LookRotation(way, Vector3.up);

            root.SetActive(true);
            // only its own lamp and the same soft light by day and night: no sun, no plasma
            List<Light> others = new List<Light>();
            foreach (Light l in Light.GetLights(LightType.Directional, Layer)) if (l != lampLight && l.enabled) { others.Add(l); l.enabled = false; }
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

        public void Forget() { Ready = false; }

        public void Close()
        {
            if (Picture != null) Picture.Release();
            foreach (Object o in made) Object.Destroy(o);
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
            Shader plain = Shader.Find("KSP/Diffuse");
            Dictionary<Material, Material> looks = new Dictionary<Material, Material>();
            foreach (Part p in v.parts)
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
                        looks[m] = look;
                        made.Add(look);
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
                    copies.Add(new Copy { from = r.transform, to = go.transform, seen = r, shown = go });
                }
            Debug.Log("[FalconTools] attitude globe: " + copies.Count + " pieces of " + v.vesselName + (tank == null ? ", no tank" : ""));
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
            light.intensity = 1.15f;
            light.shadows = LightShadows.None;
            light.renderMode = LightRenderMode.ForcePixel;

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

            Shape disc = new Shape(), way = new Shape(), ring = new Shape();
            const int n = 96;
            Color faint = new Color(1, 1, 1, 0.15f), edge = new Color(1, 1, 1, 0.45f);
            for (int i = 0; i < n; i++) disc.Triangle(Vector3.zero, On(i, n), On(i + 1, n), new Color(0.75f, 0.77f, 0.8f, 0.13f));
            disc.Bar(Vector3.back, Vector3.forward, Vector3.right, 0.013f, faint);
            disc.Bar(Vector3.left, Vector3.right, Vector3.forward, 0.013f, faint);
            for (int i = 0; i < n; i++) disc.Quad(On(i, n) * 0.985f, On(i + 1, n) * 0.985f, On(i + 1, n), On(i, n), edge);
            way.Bar(Vector3.zero, Vector3.forward, Vector3.right, 0.024f, new Color(1, 1, 1, 0.85f));      // where it is flying to
            for (int i = 0; i < n; i++)
            {
                Vector3 a = view * Up(i, n), b = view * Up(i + 1, n), front = view * Vector3.back * 3;
                ring.Quad(a * 0.975f + front, b * 0.975f + front, b + front, a + front, edge);
            }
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

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col) { Triangle(a, b, c, col); Triangle(a, c, d, col); }

            public void Bar(Vector3 a, Vector3 b, Vector3 side, float wide, Color col)
            {
                side *= wide / 2;
                Quad(a - side, b - side, b + side, a + side, col);
            }

            public void Give(GameObject to, Material m, int layer)
            {
                Mesh mesh = new Mesh();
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
