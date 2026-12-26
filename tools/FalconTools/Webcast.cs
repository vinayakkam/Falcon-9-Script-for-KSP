// SpaceX-style webcast overlay for the kOS Falcon mission.
//
// The upper stage kOS core writes Ships/Script/falcon/webcast.txt at launch (key=value lines):
//   title=JAGUAR 9   mission=100 KM ORBIT   t0=<UT of liftoff>   hideui=1
//   timeline=STARTUP,LIFTOFF,MAX-Q,...           active=1 (0 ends the webcast)
// All cores append "NAME;UT" lines to events.txt when a timeline event happens.
// Stage 1 / stage 2 vessels are found by their kOS name tags ("core" / "upper").
//
// Drawing: anti-aliased vector shapes with GL in OnGUI (repaint only), text with the OS font Bahnschrift.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using KSP.UI;
using UnityEngine;
using UnityEngine.Rendering;

namespace FalconTools
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class Webcast : MonoBehaviour
    {
        // Seconds after T0 where an event is expected, used to place events that have not happened yet.
        static readonly Dictionary<string, double> Nominal = new Dictionary<string, double>
        {
            { "STARTUP", -3 }, { "LIFTOFF", 0 }, { "MAX-Q", 60 }, { "BECO", 125 }, { "MECO", 140 },
            { "STAGE SEP", 143 }, { "BOOSTBACK", 160 }, { "SES-1", 150 }, { "FAIRING", 190 }, { "SECO-1", 200 },
            { "ENTRY BURN", 290 }, { "LANDING BURN", 340 }, { "LANDING", 355 }, { "CORE ENTRY BURN", 360 }, { "CORE TOUCHDOWN", 365 }, { "SES-2", 380 }, { "SECO", 400 },
            { "SAT DEPLOY", 440 }, { "SAT 2 DEPLOY", 440 }, { "SAT 1 DEPLOY", 470 }, { "DEORBIT BURN", 520 },
        };

        static readonly Dictionary<string, string> Caption = new Dictionary<string, string>
        {
            { "STARTUP", "ENGINE IGNITION SEQUENCE HAS STARTED" },
            { "LIFTOFF", "THE HOLDDOWN CLAMPS HAVE RELEASED AND WE HAVE BEGUN OUR FLIGHT" },
            { "MAX-Q", "THE VEHICLE IS PASSING THROUGH MAXIMUM AERODYNAMIC PRESSURE" },
            { "BECO", "THE BOOSTERS HAVE SHUT DOWN AND SEPARATED" },
            { "MECO", "THE FIRST STAGE ENGINES HAVE SHUT DOWN" },
            { "STAGE SEP", "THE FIRST AND SECOND STAGES HAVE SEPARATED" },
            { "BOOSTBACK", "THE FIRST STAGE IS BURNING BACK TOWARDS THE LANDING ZONE" },
            { "SES-1", "THE SECOND STAGE ENGINE HAS IGNITED" },
            { "FAIRING", "THE PAYLOAD FAIRING HALVES HAVE SEPARATED" },
            { "ENTRY BURN", "THE FIRST STAGE IS SLOWING DOWN FOR ATMOSPHERIC ENTRY" },
            { "LANDING BURN", "THE FIRST STAGE HAS STARTED ITS LANDING BURN" },
            { "LANDING", "THE FIRST STAGE HAS LANDED" },
            { "CORE ENTRY BURN", "THE CENTER CORE IS SLOWING DOWN FOR ATMOSPHERIC ENTRY" },
            { "CORE TOUCHDOWN", "THE CENTER CORE HAS LANDED" },
            { "LANDING ABORT", "LANDING ABORTED, THE BOOSTER IS HEADING FOR THE OCEAN" },
            { "CORE LANDING ABORT", "LANDING ABORTED, THE CENTER CORE IS HEADING FOR THE OCEAN" },
            { "CORE LOST", "THE SECOND STAGE CONTINUES TO ORBIT" },
            { "BOOSTER LOST", "THE SECOND STAGE CONTINUES TO ORBIT" },
            { "SECO-1", "THE SECOND STAGE IS COASTING TO ITS TARGET ALTITUDE" },
            { "SES-2", "THE SECOND STAGE ENGINE HAS RELIT TO CIRCULARIZE THE ORBIT" },
            { "SECO", "THE SECOND STAGE ENGINE HAS SHUT DOWN" },
            { "SAT DEPLOY", "THE SATELLITE HAS SEPARATED FROM THE SECOND STAGE" },
            { "SAT 2 DEPLOY", "THE FIRST SATELLITE HAS SEPARATED FROM THE SECOND STAGE" },
            { "SAT 1 DEPLOY", "THE LAST SATELLITE HAS SEPARATED FROM THE SECOND STAGE" },
            { "DEORBIT BURN", "THE SECOND STAGE IS LEAVING ORBIT TO BURN UP IN THE ATMOSPHERE" },
        };

        // A Heavy lands its side boosters first: their events, the core's and the expected times differ from a single booster's.
        static readonly Dictionary<string, double> HeavyNominal = new Dictionary<string, double>
        {
            { "BECO", 92 }, { "BOOSTBACK", 112 }, { "MECO", 132 }, { "STAGE SEP", 133 }, { "SES-1", 136 }, { "CORE BOOSTBACK", 153 },
            { "FAIRING", 165 }, { "ENTRY BURN", 170 }, { "SECO-1", 197 }, { "LANDING BURN", 218 }, { "LANDING", 270 }, { "CORE ENTRY BURN", 307 },
            { "CORE LANDING BURN", 339 }, { "CORE TOUCHDOWN", 400 }, { "SES-2", 511 }, { "SECO", 541 }, { "SAT 2 DEPLOY", 580 }, { "SAT 1 DEPLOY", 620 }, { "DEORBIT BURN", 680 },
        };

        static readonly Dictionary<string, string> HeavyCaption = new Dictionary<string, string>
        {
            { "MECO", "THE CENTER CORE ENGINES HAVE SHUT DOWN" },
            { "STAGE SEP", "THE CENTER CORE AND THE SECOND STAGE HAVE SEPARATED" },
            { "CORE BOOSTBACK", "THE CENTER CORE IS BURNING BACK TOWARDS ITS LANDING SPOT" },
            { "CORE LANDING BURN", "THE CENTER CORE HAS STARTED ITS LANDING BURN" },
        };

        const float ArcDegPerSecond = 0.11f;   // timeline arc rotation speed
        const float ArcHalfAngle = 34f;        // visible part of the arc, degrees each side of the top
        const float Unlit = 0.3f;              // brightness of the timeline where the events are still to come
        const float MinGapDeg = 7f;            // minimum spacing between markers so labels never overlap
        const double CaptionSeconds = 9;

        bool active, hideUI, weHidUI, playerWantsUI;
        double t0;
        bool scrubbed;     // the launch is off: the telemetry slides down and the picture says so
        float gone;        // 0..1, how far it has slid
        bool finalCount;   // past the hold point, the stations can still say NO GO
        double hold;       // > 0: the clock stands still at this many seconds before liftoff
        double holdAt;     // > 0: the count can still be stopped there
        bool holdSet;
        readonly List<string[]> poll = new List<string[]>(); // go / no-go poll: station, the launch director's answer ("" = none yet), automatic check
        double flight;     // the liftoff time planned first: tells one flight from the next
        string title = "", mission = "";
        string[] timeline = new string[0];
        readonly Dictionary<string, double> happened = new Dictionary<string, double>();
        string lastEvent;
        double lastEventUT;
        Vessel stage1, stage2;
        bool sidesLand;    // Heavy: the side boosters are recovered, the plain booster events are theirs
        Vessel onScreen;   // the booster the camera follows (a Heavy has three), null while it follows the upper stage
        readonly bool[] engines1 = new bool[9];   // octaweb: 0..7 outer ring clockwise from the top, 8 = centre
        bool engine2;

        // Player staging is locked from liftoff until the webcast ends: the script owns the staging sequence.
        const string StagingLock = "FalconToolsStaging";
        bool stagingLocked;
        bool everSeparated;   // the stages have flown apart: a missing booster is lost, not "still attached"

        // Animated display state (eased towards the live values every frame)
        float d1Spd, d1Alt, d2Spd, d2Alt, throttle1, throttle2;
        float s2Slide;   // 0..1, stage 2 block sliding in after separation

        Material mat;
        Font font, fontBold;
        GUIStyle style = new GUIStyle();
        float s; // UI scale, 1 at 1080p

        void Start()
        {
            // Files left over from an earlier flight must never reach a new rocket: a stale "CenterOnly" would launch it
            // on one engine, and old events would show up on the new timeline.
            try
            {
                if (Directory.Exists(Files.Dir))
                    foreach (string pattern in new[] { "enginecmd_*.txt", "enginestate_*.txt", "mjcmd_*.txt", "mjpred_*.txt", "webcast.txt", "events.txt", "poll.txt", "count.txt", "control.txt", "fts_*.txt", "destruct_*.txt", "fc_*.txt", "abort_*.txt", "lost_*.txt" })
                        foreach (string path in Directory.GetFiles(Files.Dir, pattern)) File.Delete(path);
            }
            catch (Exception e) { Debug.LogWarning("[FalconTools] stale requests: " + e.Message); }
            InvokeRepeating("Poll", 0.2f, 0.25f);
        }

        void OnDestroy()
        {
            SetHideUI(false);
            SetStagingLock(false);
            ControlWindow.Close();
        }

        void Update()
        {
            if (!active) return;
            if (weHidUI && GameSettings.TOGGLE_UI.GetKeyDown()) playerWantsUI = !playerWantsUI;
            float dt = Time.unscaledDeltaTime, k = 1 - Mathf.Exp(-dt * 8);
            Vessel s1 = FirstStage();
            bool separated = Separated();
            if (s1 != null)
            {
                d1Spd = Mathf.Lerp(d1Spd, (float)s1.srfSpeed * 3.6f, k);
                d1Alt = Mathf.Lerp(d1Alt, (float)s1.altitude, k);
                throttle1 = Mathf.Lerp(throttle1, s1.ctrlState.mainThrottle, k);
            }
            if (separated)
            {
                d2Spd = Mathf.Lerp(d2Spd, (float)stage2.obt_speed * 3.6f, k);
                d2Alt = Mathf.Lerp(d2Alt, (float)stage2.altitude, k);
                throttle2 = Mathf.Lerp(throttle2, stage2.ctrlState.mainThrottle, k);
            }
            gone = Mathf.MoveTowards(gone, scrubbed ? 1 : 0, dt / 1.4f);
            s2Slide = Mathf.MoveTowards(s2Slide, separated ? 1 : 0, dt * 1.6f);
        }

        void SetStagingLock(bool on)
        {
            if (on == stagingLocked) return;
            if (on) InputLockManager.SetControlLock(ControlTypes.STAGING, StagingLock);
            else InputLockManager.RemoveControlLock(StagingLock);
            stagingLocked = on;
            Debug.Log("[FalconTools] player staging " + (on ? "locked" : "unlocked"));
        }

        // An expended core flies without landing legs and grid fins, like the real one. They go during the countdown, so the
        // same craft still has them when its core is to be recovered. The core's legs sit on its tank, its fins on the
        // interstage (those of the side boosters on their nose cones).
        static void StripCore()
        {
            Vessel v = FlightGlobals.ActiveVessel;
            Part cpu = v == null || !v.LandedOrSplashed ? null : FindTagged(v, "core");
            if (cpu == null || cpu.parent == null) return;
            foreach (Part p in v.parts.ToArray())
            {
                string name = p.partInfo.name;
                bool leg = name.Contains("FalconLeg") && p.parent == cpu.parent;
                bool fin = name.StartsWith("Grid") && p.parent != null && p.parent.partInfo.name.Contains("Interstage");
                if (!leg && !fin || p.children.Count > 0) continue;
                Debug.Log("[FalconTools] expended core: removed " + name);
                p.Die();
            }
        }

        // The stage 1 block shows the whole rocket until separation and disappears when the booster is lost.
        Vessel FirstStage()
        {
            if (onScreen != null) return onScreen;
            if (PayloadPhase) return null;   // the boosters are done, only the second stage matters now
            if (happened.ContainsKey("BOOSTER LOST") || happened.ContainsKey("CORE LOST")) return null;
            if (everSeparated && CoreExpended) return null;
            return stage1 != null ? stage1 : (everSeparated ? null : stage2);
        }

        bool Separated() { return stage2 != null && (everSeparated || happened.ContainsKey("BOOSTER LOST")); }

        // On a Heavy the plain names (BOOSTBACK, LANDING, ...) come from the side boosters if those land, otherwise from the core.
        static bool BoosterEvent(string e) { return e == "BOOSTBACK" || e == "ENTRY BURN" || e == "LANDING BURN" || e == "LANDING"; }

        string EventName(string e) { return IsHeavy && BoosterEvent(e) ? (sidesLand ? "BOOSTER " : "CORE ") + e : e; }

        string EventCaption(string e)
        {
            string text;
            if (FlightTermination.Fired && (e == "BOOSTER LOST" || e == "CORE LOST")) return "THE FLIGHT TERMINATION SYSTEM HAS DESTROYED THE BOOSTER";
            if (IsHeavy && HeavyCaption.TryGetValue(e, out text)) return text;
            if (!Caption.TryGetValue(e, out text)) return "";
            if (!IsHeavy || !BoosterEvent(e)) return text;
            if (!sidesLand) return text.Replace("THE FIRST STAGE", "THE CENTER CORE");
            if (e == "LANDING") return "THE BOOSTERS ARE TOUCHING DOWN";
            return text.Replace("THE FIRST STAGE IS", "THE BOOSTERS ARE").Replace("THE FIRST STAGE HAS", "THE BOOSTERS HAVE")
                .Replace("ITS LANDING BURN", "THEIR LANDING BURNS").Replace("THE LANDING ZONE", "THEIR LANDING ZONES");
        }

        // Whose speed, altitude and engines the left block shows.
        string FirstStageLabel(Vessel v)
        {
            if (!IsHeavy || v == stage2) return "STAGE 1 TELEMETRY";
            if (stage1 != null && v == stage1) return FindTagged(v, "side1") != null ? "STAGE 1 TELEMETRY" : "CENTER CORE TELEMETRY";
            return "BOOSTER TELEMETRY";
        }

        static float Ease(float x) { x = Mathf.Clamp01(x); return 1 - (1 - x) * (1 - x) * (1 - x); }

        // ------------------------------------------------------------------ state from kOS
        void Poll()
        {
            try { EngineCommands(); }
            catch (Exception e) { Debug.LogWarning("[FalconTools] engine modes: " + e.Message); }
            try { PollFiles(); }
            catch (Exception e) { Debug.LogWarning("[FalconTools] webcast poll: " + e.Message); }
        }

        // Engine mode service for kOS. kOS can't see which of Tundra's engine modes is really selected, so it writes
        // enginecmd_<tag>.txt with the wanted engineID (AllEngines / ThreeLanding / CenterOnly). Here the vessel
        // carrying that kOS name tag gets its Tundra switch cycled (one step per poll) until that mode is the
        // enabled engine module, the engine is activated, and enginestate_<tag>.txt reports "<engineID>;ok".
        void EngineCommands()
        {
            if (!Directory.Exists(Files.Dir)) return;
            foreach (string path in Directory.GetFiles(Files.Dir, "enginecmd_*.txt"))
            {
                string tag = Path.GetFileNameWithoutExtension(path).Substring("enginecmd_".Length);
                string wantID = File.ReadAllText(path).Trim();
                Vessel v = FindTagged(tag);
                if (v == null) continue;
                string state = "none";
                foreach (Part p in v.parts)
                {
                    PartModule sw = null;
                    ModuleEngines current = null, target = null;
                    foreach (PartModule pm in p.Modules)
                    {
                        if (pm.moduleName == "ModuleTundraEngineSwitch") sw = pm;
                        ModuleEngines e = pm as ModuleEngines;
                        if (e == null) continue;
                        if (e.isEnabled && current == null) current = e;
                        if (e.engineID == wantID) target = e;
                    }
                    if (sw == null || target == null) continue;
                    // The switch knows its selected engine (private field activeEngine); fall back to "first enabled".
                    System.Reflection.FieldInfo fi = sw.GetType().GetField("activeEngine",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
                    ModuleEngines active = fi != null ? fi.GetValue(sw) as ModuleEngines : null;
                    if (active != null) current = active;
                    if (current != target)
                    {
                        System.Reflection.MethodInfo next = sw.GetType().GetMethod("NextEngineModeEvent");
                        if (next != null) next.Invoke(sw, null);
                        state = (current != null ? current.engineID : "none") + ";switching";
                    }
                    else
                    {
                        // on the pad only the mode is selected; the script's staging lights the engines
                        if (!target.EngineIgnited && v.situation != Vessel.Situations.PRELAUNCH) target.Activate();
                        state = target.engineID + ";ok";
                    }
                }
                File.WriteAllText(Path.Combine(Files.Dir, "enginestate_" + tag + ".txt"), state);
            }
        }

        void PollFiles()
        {
            string cfg = Path.Combine(Files.Dir, "webcast.txt");
            Dictionary<string, string> kv = new Dictionary<string, string>();
            if (File.Exists(cfg))
            {
                foreach (string line in File.ReadAllLines(cfg))
                {
                    int i = line.IndexOf('=');
                    if (i > 0) kv[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
                }
            }
            double now = Planetarium.GetUniversalTime();
            string a;
            double oldT0 = t0;
            bool want = kv.TryGetValue("active", out a) && a == "1"
                        && double.TryParse(Get(kv, "t0", "0"), NumberStyles.Float, CultureInfo.InvariantCulture, out t0)
                        && now - t0 < 3600;
            if (want != active)
                Debug.Log("[FalconTools] webcast " + (want ? "on, T0 in " + (t0 - now).ToString("F1", CultureInfo.InvariantCulture) + " s" : "off"));
            if (want && (!active || t0 != oldT0)) { happened.Clear(); everSeparated = sidesLand = false; lastEvent = null; lastEventUT = 0; d1Spd = d1Alt = d2Spd = d2Alt = 0; s2Slide = 0; }
            if (want && !active) flight = t0;
            active = Active = want;
            CoreExpended = active && Get(kv, "core", "") == "expended";
            if (CoreExpended && (now < t0 || Get(kv, "hold", "0") != "0")) StripCore();
            SetStagingLock(active && Get(kv, "hold", "0") == "0" && now > t0 + 1);
            if (!scrubbed) standingSince = 0;
            if (!active) { scrubbed = false; gone = 0; standingSince = 0; ShowViews = false; SetHideUI(false); ControlWindow.Close(); return; }

            double.TryParse(Get(kv, "hold", "0"), NumberStyles.Float, CultureInfo.InvariantCulture, out hold);
            double.TryParse(Get(kv, "holdat", "0"), NumberStyles.Float, CultureInfo.InvariantCulture, out holdAt);
            holdSet = Get(kv, "holdset", "0") == "1";
            finalCount = Get(kv, "final", "0") == "1";
            scrubbed = Get(kv, "scrub", "0") == "1";
            if (hold > 0) t0 = now + hold;
            Clock = now - t0;
            poll.Clear();
            string pf = Path.Combine(Files.Dir, "poll.txt");
            if (now < t0 && File.Exists(pf))
                foreach (string line in File.ReadAllLines(pf))
                    if (line.IndexOf(';') > 0) poll.Add((line + ";;").Split(';'));

            title = Get(kv, "title", "");
            mission = Get(kv, "mission", "");
            Pads.Clear();
            foreach (KeyValuePair<string, string> k in kv) if (k.Key.StartsWith("pad_")) Pads[k.Key.Substring(4)] = k.Value;
            timeline = Get(kv, "timeline", "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            hideUI = Get(kv, "hideui", "0") == "1";
            ShowViews = Get(kv, "views", "1") == "1";
            IsHeavy = Array.IndexOf(timeline, "BECO") >= 0;
            if (IsHeavy && (CoreExpended || Array.IndexOf(timeline, "CORE TOUCHDOWN") >= 0)) sidesLand = true;   // stays when the core is lost
            SetHideUI(hideUI);

            string ev = Path.Combine(Files.Dir, "events.txt");
            if (File.Exists(ev))
            {
                foreach (string line in File.ReadAllLines(ev))
                {
                    string[] p = line.Split(';');
                    double ut;
                    if (p.Length == 2 && !line.StartsWith("SKIP ") && !happened.ContainsKey(p[0].Trim())
                        && double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out ut))
                    {
                        happened[p[0].Trim()] = ut;
                        if (ut >= lastEventUT && p[0].Trim() != "SEP VIEW") { lastEvent = p[0].Trim(); lastEventUT = ut; }
                    }
                }
            }
            InOrbit = happened.ContainsKey("SECO");
            PayloadPhase = happened.ContainsKey("SAT DEPLOY") || happened.ContainsKey("SAT 2 DEPLOY");
            Deorbiting = happened.ContainsKey("DEORBIT BURN");
            // Interstage camera: from shortly before MECO until the second stage has lit its engine and is on its way.
            double ses, sep;
            SepView = (happened.ContainsKey("SEP VIEW") || happened.ContainsKey("MECO"))
                && (happened.TryGetValue("SES-1", out ses) ? now < ses + 8 : !happened.TryGetValue("STAGE SEP", out sep) || now < sep + 15);
            stage1 = FindTagged("core");
            stage2 = FindTagged("upper");
            Vessel cam = FlightGlobals.ActiveVessel;
            onScreen = cam != null && cam != stage2 && (cam == stage1 || cam == FindTagged("side1") || cam == FindTagged("side2")) ? cam : null;
            if (!everSeparated && stage1 != null && stage2 != null && stage1 != stage2)
            {
                everSeparated = true;
                StagePusher.Push(stage1, stage2);
            }
            ReadEngines();
            if (scrubbed) { ControlWindow.Close(); poll.Clear(); }
            else if (Get(kv, "control", "0") == "1")
            {
                if (now < t0) ControlWindow.Open(flight); else ControlWindow.InFlight();
                if (ControlWindow.Running) ControlWindow.Write(Clock, hold, holdAt, holdSet, finalCount, poll);
                else ControlWindow.Close();
            }
        }

        // Which engines are firing. Tundra's Octopus has one ModuleEnginesFX per mode: AllEngines (9),
        // ThreeLanding (centre + two opposite outer engines) and CenterOnly. Any other engine counts as stage 2.
        void ReadEngines()
        {
            for (int i = 0; i < 9; i++) engines1[i] = false;
            engine2 = false;
            Vessel s1 = FirstStage();
            if (s1 != null) Mark(s1, true);
            if (stage2 != null && stage2 != s1) Mark(stage2, false);
        }

        void Mark(Vessel v, bool isStage1)
        {
            if (v == null) return;
            foreach (Part p in v.parts)
                foreach (PartModule pm in p.Modules)
                {
                    ModuleEngines e = pm as ModuleEngines;
                    if (e == null || !e.EngineIgnited || e.finalThrust <= 0.01f) continue;
                    switch (e.engineID)
                    {
                        case "AllEngines": for (int i = 0; i < 9; i++) engines1[i] = true; break;
                        case "ThreeLanding": engines1[8] = engines1[0] = engines1[4] = true; break;
                        case "CenterOnly": engines1[8] = true; break;
                        default: if (!isStage1 || p.partInfo.name.Contains("S2")) engine2 = true; break;
                    }
                }
        }

        static string Get(Dictionary<string, string> kv, string k, string d)
        {
            string v;
            return kv.TryGetValue(k, out v) ? v : d;
        }

        public static Vessel FindTagged(string tag)
        {
            foreach (Vessel v in FlightGlobals.VesselsLoaded)
                if (FindTagged(v, tag) != null) return v;
            return null;
        }

        public static Part FindTagged(Vessel v, string tag)
        {
            foreach (Part p in v.parts)
                foreach (PartModule m in p.Modules)
                    if (m.moduleName == "KOSNameTag" && (m.Fields.GetValue("nameTag") as string) == tag)
                        return p;
            return null;
        }

        void SetHideUI(bool hide)
        {
            UIMasterController ui = UIMasterController.Instance;
            if (ui == null) return;
            // KSP shows its interface again by itself (vessel switch, crash report): hide it again, unless the player
            // brought it back with F2.
            bool cameBack = hide && weHidUI && !playerWantsUI && ui.mainCanvas != null && ui.mainCanvas.enabled;
            if (hide == weHidUI && !cameBack) return;
            playerWantsUI = false;
            if (hide) { ui.HideUI(); GameEvents.onHideUI.Fire(); }
            else { ui.ShowUI(); GameEvents.onShowUI.Fire(); }
            weHidUI = hide;
            Debug.Log("[FalconTools] KSP UI " + (hide ? "hidden" : "shown") + " for the webcast");
        }

        // ------------------------------------------------------------------ drawing
        // Extra camera views (CameraViews.cs) on the right, under each other, with a thin frame and a label.
        void DrawViews(float W)
        {
            float w = (CameraViews.Views.Count > 2 ? 392 : 520) * s, h = w * 9 / 16, x = W - w - 40 * s, y = 40 * s;
            foreach (CameraViews.View v in CameraViews.Views)
            {
                if (!v.ready) continue;
                float a = Mathf.Clamp01((Time.unscaledTime - v.since) * 1.5f);
                GUI.color = new Color(1, 1, 1, 0.85f * a);
                GUI.DrawTexture(new Rect(x - 2 * s, y - 2 * s, w + 4 * s, h + 4 * s), Texture2D.whiteTexture);
                GUI.color = new Color(1, 1, 1, a);
                GUI.DrawTexture(new Rect(x, y, w, h), v.tex, ScaleMode.StretchToFill, false);
                GUI.color = Color.white;
                Text(x + w / 2, y + h - 18 * s, v.label, 16, true, TextAnchor.MiddleCenter);
                y += h + 14 * s;
            }
        }

        public static bool ShowViews;   // the overlay is on and the mission asks for extra camera views
        public static bool Active;
        public static double Clock;     // s since liftoff, negative during the countdown
        public static bool IsHeavy;
        public static bool CoreExpended;                          // the core is not recovered: no legs, no grid fins, no views of it after separation
        public static readonly Dictionary<string, string> Pads = new Dictionary<string, string>();   // landing spot of each booster (PadCamera.cs)
        public static bool SepView;                               // stage separation is near or under way: show the interstage camera
        public static bool InOrbit, PayloadPhase, Deorbiting;   // mission phase after SECO, for the camera views

        void OnGUI()
        {
            if (!active || !Init()) return;
            s = Screen.height / 1080f;
            double now = Planetarium.GetUniversalTime();
            if (hold > 0) t0 = now + hold;
            if (!scrubbed) CountButtons(now);
            if (Event.current.type != EventType.Repaint) return;
            // After a scrub everything slides down out of the picture, the camera views to the side.
            float slide = gone * gone * (3 - 2 * gone);
            float W = Screen.width, H = Screen.height + 360 * s * slide;
            if (gone >= 1) { StandingDown(); return; }

            // Bottom shade so white text reads over bright scenery.
            GL.PushMatrix();
            mat.SetPass(0);
            GL.LoadPixelMatrix(0, W, H, 0);
            GL.Begin(GL.QUADS);
            Quad(0, H - 300 * s, W, H, new Color(0, 0, 0, 0), new Color(0, 0, 0, 0.55f));
            GL.End();

            bool separated = Separated();
            Vessel s1 = FirstStage();

            // Stage 1 (left) and stage 2 (right, after separation) rings
            float ry = H - 150 * s;
            float dx = (1 - Ease(s2Slide)) * 560 * s;   // stage 2 block slides in from the right
            bool showS2 = stage2 != null && s2Slide > 0.01f;
            if (s1 != null)
            {
                DrawRing(130 * s, ry, d1Spd / 8000);
                DrawRing(300 * s, ry, d1Alt / 120000);
                DrawOctaweb(445 * s, ry);
            }
            if (showS2)
            {
                DrawRing(W - 300 * s + dx, ry, d2Spd / 28000);
                DrawRing(W - 130 * s + dx, ry, d2Alt / 200000);
                DrawEngine(W - 420 * s + dx, ry, 13 * s, engine2, throttle2);
            }

            // Timeline arc
            float R = 1500 * s;
            float cx = W / 2, cy = H - 128 * s + R;
            DrawArcBand(cx, cy, R);
            List<KeyValuePair<string, float>> marks = PlaceEvents(now);
            string next = null;
            foreach (KeyValuePair<string, float> m in marks) if (!happened.ContainsKey(m.Key)) { next = m.Key; break; }
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4f);
            foreach (KeyValuePair<string, float> m in marks)
            {
                float ang = m.Value;
                if (Mathf.Abs(ang) > ArcHalfAngle) continue;
                Vector2 p = OnArc(cx, cy, R, ang);
                bool done = happened.ContainsKey(m.Key);
                if (m.Key == next)  // upcoming event: pulsing halo
                    Strip(p.x, p.y, (13 + 5 * pulse) * s, 2f * s, 0, 360, d => new Color(1, 1, 1, 0.5f * (1 - pulse)));
                Circle(p.x, p.y, 9 * s, 2.2f * s, new Color(1, 1, 1, Lit(done, ang)), Color.black);
                if (done) Disc(p.x, p.y, 4.5f * s, Color.white);
            }
            if (hold > 0 && !scrubbed) Pause(cx - ClockWidth(now) / 2 - 32 * s, H - 82 * s, 0.6f + 0.4f * pulse);
            GL.PopMatrix();

            DrawViews(W + 620 * s * slide);

            // ---- text
            if (s1 != null)
            {
                RingText(130 * s, ry, "SPEED", Grouped(d1Spd), "KM/H");
                RingText(300 * s, ry, "ALTITUDE", (d1Alt / 1000).ToString("F1", CultureInfo.InvariantCulture), "KM");
                Text(215 * s, ry + 92 * s, FirstStageLabel(s1), 17, true, TextAnchor.MiddleCenter);
                Text(445 * s, ry + 62 * s, EngineCount(), 12, false, TextAnchor.MiddleCenter);
            }
            if (showS2)
            {
                RingText(W - 300 * s + dx, ry, "SPEED", Grouped(d2Spd), "KM/H");
                RingText(W - 130 * s + dx, ry, "ALTITUDE", (d2Alt / 1000).ToString("F1", CultureInfo.InvariantCulture), "KM");
                Text(W - 215 * s + dx, ry + 92 * s, "STAGE 2 TELEMETRY", 17, true, TextAnchor.MiddleCenter);
            }
            foreach (KeyValuePair<string, float> m in marks)
            {
                if (Mathf.Abs(m.Value) > ArcHalfAngle) continue;
                Vector2 p = OnArc(cx, cy, R, m.Value);
                Matrix4x4 keep = GUI.matrix;
                GUIUtility.RotateAroundPivot(m.Value, p);
                Text(p.x, p.y - 26 * s, EventName(m.Key), 15, true, TextAnchor.MiddleCenter, 0, Mathf.Max(0.5f, Lit(happened.ContainsKey(m.Key), m.Value)));
                GUI.matrix = keep;
            }
            Text(cx, H - 82 * s, ClockText(now), 54, true, TextAnchor.MiddleCenter);
            Text(cx, H - 40 * s, title + (mission.Length > 0 ? "   ·   " + mission : ""), 17, false, TextAnchor.MiddleCenter);
            DrawPoll(now);

            // Event caption, bottom right (above the stage 2 rings once they are shown)
            double age = now - lastEventUT;
            if (lastEvent != null && age < CaptionSeconds)
            {
                float alpha = Mathf.Clamp01((float)age / 0.4f) * Mathf.Clamp01((float)(CaptionSeconds - age) / 0.8f);
                float y = (separated ? H - 300 * s : H - 120 * s) + (1 - Ease((float)age / 0.4f)) * 24 * s;
                Text(W - 60 * s, y, EventName(lastEvent), 34, true, TextAnchor.LowerRight, 0, alpha);
                Text(W - 60 * s, y + 6 * s, EventCaption(lastEvent), 18, false, TextAnchor.UpperRight, 520, alpha);
            }
        }

        bool Init()
        {
            if (mat == null)
            {
                Shader sh = Shader.Find("Hidden/Internal-Colored");
                if (sh == null) return false;
                mat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
                mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_Cull", (int)CullMode.Off);
                mat.SetInt("_ZWrite", 0);
                mat.SetInt("_ZTest", (int)CompareFunction.Always);
            }
            if (font == null)
            {
                font = Font.CreateDynamicFontFromOSFont(new[] { "Bahnschrift", "Segoe UI", "Arial" }, 32);
                fontBold = Font.CreateDynamicFontFromOSFont(new[] { "Bahnschrift SemiBold", "Bahnschrift", "Segoe UI Semibold", "Arial" }, 32);
            }
            return true;
        }

        // Events in timeline order with their arc angle: actual time if it happened, else the nominal time,
        // kept after "now" and after the previous event so upcoming markers never overlap or go backwards.
        List<KeyValuePair<string, float>> PlaceEvents(double now)
        {
            List<KeyValuePair<string, double>> times = new List<KeyValuePair<string, double>>();
            foreach (string e in timeline)
            {
                // actual time if it happened, so events that come in another order than planned stay in the right order
                double nom, ut;
                if (!happened.TryGetValue(e, out ut))
                    ut = Math.Max(t0 + (IsHeavy && HeavyNominal.TryGetValue(e, out nom) || Nominal.TryGetValue(e, out nom) ? nom : 0), now + 6 + times.Count * 0.001);
                times.Add(new KeyValuePair<string, double>(e, ut));
            }
            times = times.OrderBy(t => t.Value).ToList();   // stable: events of the same moment stay in the planned order
            List<KeyValuePair<string, float>> res = new List<KeyValuePair<string, float>>();
            double prev = double.MinValue;
            foreach (KeyValuePair<string, double> t in times)
            {
                double ut = happened.ContainsKey(t.Key) ? t.Value : Math.Max(t.Value, prev + 12);
                prev = ut;
                res.Add(new KeyValuePair<string, float>(t.Key, (float)(ut - now) * ArcDegPerSecond));
            }
            // Spread markers that are closer than MinGapDeg, anchored on the event nearest to "now" so the
            // current position on the timeline stays honest: earlier events move left, later ones move right.
            int anchor = 0;
            for (int i = 1; i < res.Count; i++)
                if (Mathf.Abs(res[i].Value) < Mathf.Abs(res[anchor].Value)) anchor = i;
            for (int i = anchor + 1; i < res.Count; i++)
                if (res[i].Value < res[i - 1].Value + MinGapDeg)
                    res[i] = new KeyValuePair<string, float>(res[i].Key, res[i - 1].Value + MinGapDeg);
            for (int i = anchor - 1; i >= 0; i--)
                if (res[i].Value > res[i + 1].Value - MinGapDeg)
                    res[i] = new KeyValuePair<string, float>(res[i].Key, res[i + 1].Value - MinGapDeg);
            return res;
        }

        string EngineCount()
        {
            int n = 0;
            foreach (bool b in engines1) if (b) n++;
            return n == 0 ? "ENGINES OFF" : n + (n == 1 ? " ENGINE" : " ENGINES");
        }

        static readonly Color Go = new Color(0.49f, 1f, 0.6f), NoGo = new Color(1f, 0.45f, 0.38f);

        // Small pause symbol in a circle beside the clock while the count is stopped.
        void Pause(float x, float y, float alpha)
        {
            Color c = new Color(1, 1, 1, alpha);
            Circle(x, y, 13 * s, 1.8f * s, c, new Color(0, 0, 0, 0.35f));
            GL.Begin(GL.QUADS);
            foreach (int side in new[] { -1, 1 })
                Quad(x + side * 3.4f * s - 1.4f * s, y - 5.2f * s, x + side * 3.4f * s + 1.4f * s, y + 5.2f * s, c, c);
            GL.End();
        }

        // Shown once the telemetry is gone, until the script switches the webcast off.
        void StandingDown()
        {
            if (standingSince == 0) standingSince = Time.unscaledTime;
            float a = Mathf.Clamp01((Time.unscaledTime - standingSince) / 0.8f), W = Screen.width, H = Screen.height;
            GL.PushMatrix();
            mat.SetPass(0);
            GL.LoadPixelMatrix(0, W, H, 0);
            GL.Begin(GL.QUADS);
            Quad(0, H - 340 * s, W, H, new Color(0, 0, 0, 0), new Color(0, 0, 0, 0.7f * a));
            GL.End();
            GL.PopMatrix();
            Text(W / 2, H - 120 * s + (1 - Ease(a)) * 24 * s, "WE ARE STANDING DOWN FOR TODAY", 46, true, TextAnchor.MiddleCenter, 0, a);
        }

        float standingSince;

        float ClockWidth(double now)
        {
            style.font = fontBold;
            style.fontSize = Mathf.RoundToInt(54 * s);
            style.wordWrap = false;
            return style.CalcSize(new GUIContent(ClockText(now))).x;
        }

        // The poll and the buttons of the countdown belong to the launch control window. They are only drawn into the
        // picture if that window can't be opened.
        bool PollInPicture(double now) { return !ControlWindow.Running && poll.Count > 0 && t0 - now >= (finalCount ? 0 : 30); }

        Rect PollBox() { return new Rect(hideUI ? 40 * s : 400, 40 * s, 470 * s, 62 * s + poll.Count * PollRow); }   // beside the kOS window if that is visible

        float PollRow { get { return 34 * s; } }

        // Go / no-go poll, upper left (the camera views are on the right), until 30 s before liftoff.
        void DrawPoll(double now)
        {
            if (!PollInPicture(now)) return;
            float w = PollBox().width, x = PollBox().x, y = PollBox().y, row = PollRow;
            GUI.color = new Color(0.02f, 0.03f, 0.05f, 0.72f);
            GUI.DrawTexture(new Rect(x, y, w, 62 * s + poll.Count * row), Texture2D.whiteTexture);
            GUI.color = Color.white;
            Text(x + w / 2, y + 28 * s, "GO / NO-GO POLL", 20, true, TextAnchor.MiddleCenter);
            y += 52 * s;
            foreach (string[] st in poll)
            {
                bool go = st[1] == "GO", asked = st[1].Length > 0;
                Label(new Rect(x + 22 * s, y, w, row), st[0], 17, asked, TextAnchor.MiddleLeft, new Color(1, 1, 1, asked ? 1 : 0.45f));
                Label(new Rect(x, y, w - 22 * s, row), PollOpen(now) ? "" : st[1], 17, true, TextAnchor.MiddleRight,
                    go ? Go : asked ? NoGo : new Color(1, 1, 1, 0.45f));
                y += row;
            }
            y += 14 * s;
            foreach (string[] st in poll)  // what is wrong
            {
                if (st[2].Length == 0 || st[2] == "GO" || st[0] == "LAUNCH DIRECTOR") continue;
                Label(new Rect(x + 1.5f * s, y + 1.5f * s, w, row), st[0] + ": " + st[2], 16, true, TextAnchor.MiddleLeft, new Color(0, 0, 0, 0.6f));
                Label(new Rect(x, y, w, row), st[0] + ": " + st[2], 16, true, TextAnchor.MiddleLeft, Color.white);
                y += 26 * s;
            }
        }

        void Label(Rect r, string text, int size, bool bold, TextAnchor anchor, Color color)
        {
            style.font = bold ? fontBold : font;
            style.fontSize = Mathf.RoundToInt(size * s);
            style.alignment = anchor;
            style.wordWrap = false;
            style.normal.textColor = color;
            GUI.Label(r, text, style);
        }

        GUIStyle button;

        bool PollOpen(double now) { return hold > 0 || finalCount || holdAt > 0 && t0 - now > holdAt; }   // the answers still count

        // The mission script reads the clicks from count.txt.
        void CountButtons(double now)
        {
            if (ControlWindow.Running || !PollOpen(now)) return;
            bool before = hold <= 0;
            if (button == null) button = new GUIStyle(GUI.skin.button);
            button.font = fontBold;
            button.fontSize = Mathf.RoundToInt(17 * s);
            float w = 270 * s, h = 44 * s, x = Screen.width / 2f, y = Screen.height - 262 * s;
            Rect box = PollBox();
            for (int i = 0; PollInPicture(now) && i < poll.Count; i++)
            {
                float by = box.y + 54 * s + i * PollRow;
                GUI.color = poll[i][1] == "GO" ? Go : Color.white;
                if (GUI.Button(new Rect(box.xMax - 184 * s, by, 72 * s, PollRow - 4 * s), "GO", button)) Send("go " + poll[i][0]);
                GUI.color = poll[i][1] == "NO GO" ? NoGo : Color.white;
                if (GUI.Button(new Rect(box.xMax - 106 * s, by, 90 * s, PollRow - 4 * s), "NO GO", button)) Send("nogo " + poll[i][0]);
                GUI.color = Color.white;
            }
            if (before && finalCount) return;
            if (before)
            {
                if (GUI.Button(new Rect(x - w / 2, y, w, h), holdSet ? "CANCEL HOLD" : "HOLD AT T-" + holdAt.ToString("F0", CultureInfo.InvariantCulture), button)) Send("hold");
                return;
            }
            bool allGo = poll.TrueForAll(p => p[1] == "GO");
            if (GUI.Button(new Rect(x - w - 8 * s, y, w, h), allGo ? "RESUME COUNT" : "OVERRIDE, RESUME", button)) Send("resume");
            if (GUI.Button(new Rect(x + 8 * s, y, w, h), "SCRUB LAUNCH", button)) Send("scrub");
        }

        static void Send(string word)
        {
            string path = Path.Combine(Files.Dir, "count.txt");
            File.WriteAllText(path + ".tmp", word);
            if (File.Exists(path)) File.Delete(path);
            File.Move(path + ".tmp", path);
            Debug.Log("[FalconTools] countdown: " + word);
        }

        string ClockText(double now)
        {
            double t = now - t0;
            int a = (int)Math.Round(Math.Abs(t));
            return (t < -0.5 ? "T-" : "T+") + string.Format("{0:00}:{1:00}:{2:00}", a / 3600, a / 60 % 60, a % 60);
        }

        static string Grouped(double v)
        {
            return Math.Round(v).ToString("#,0", CultureInfo.InvariantCulture);
        }

        // ---- shapes (pixel coordinates, y down)
        static Vector2 OnArc(float cx, float cy, float r, float deg)
        {
            float a = deg * Mathf.Deg2Rad;
            return new Vector2(cx + r * Mathf.Sin(a), cy - r * Mathf.Cos(a));
        }

        void DrawArcBand(float cx, float cy, float R)
        {
            float span = ArcHalfAngle + 8;
            // dark area under the arc
            GL.Begin(GL.TRIANGLES);
            Color dark = new Color(0, 0, 0, 0.6f);
            for (float a = -span; a < span; a += 1f)
            {
                Vector2 p0 = OnArc(cx, cy, R, a), p1 = OnArc(cx, cy, R, a + 1);
                Tri(p0, p1, new Vector2(p1.x, Screen.height), dark);
                Tri(p0, new Vector2(p1.x, Screen.height), new Vector2(p0.x, Screen.height), dark);
            }
            GL.End();
            // The arc line, faded towards the ends: faint where the events are still to come, solid up to now (0 degrees).
            Func<float, float> ends = deg => Mathf.Clamp01((span - Mathf.Abs(deg)) / 10f);
            Strip(cx, cy, R, 2.4f * s, 0, span, deg => new Color(1, 1, 1, Unlit * ends(deg)));
            Strip(cx, cy, R, 3.4f * s, -span, 0, deg => new Color(1, 1, 1, ends(deg)));
            // its glowing tip, moving towards the next event
            Strip(cx, cy, R, 10 * s, -5, 0, deg => new Color(1, 1, 1, 0.28f * (1 + deg / 5)));
        }

        // How bright an event on the timeline is: solid once it has happened, else faint and brighter as the line gets close.
        static float Lit(bool done, float deg)
        {
            return done ? 1 : Mathf.Lerp(0.85f, Unlit, (deg - 0.7f) / 6);
        }

        // Webcast gauge: 240 degree track open at the bottom, white fill, red zone at the top end.
        void DrawRing(float x, float y, float frac)
        {
            float r = 66 * s, w = 4.5f * s;
            const float start = -120, sweep = 240;           // degrees, 0 = up, clockwise
            float redFrom = start + sweep * 0.9f;
            Strip(x, y, r, w, start, redFrom, d => new Color(1, 1, 1, 0.28f));
            Strip(x, y, r, w, redFrom, start + sweep, d => new Color(0.9f, 0.15f, 0.12f, 0.95f));
            float f = Mathf.Clamp01(frac);
            if (f > 0.002f) Strip(x, y, r, w, start, start + sweep * f, d => Color.white);
            Disc(x, y, r - w, new Color(0, 0, 0, 0.35f));
        }

        // Falcon octaweb: eight engines on a ring around the centre engine; lit engines filled white.
        void DrawOctaweb(float x, float y)
        {
            Disc(x, y, 46 * s, new Color(0, 0, 0, 0.35f));
            Strip(x, y, 46 * s, 1.5f * s, 0, 360, d => new Color(1, 1, 1, 0.45f));
            for (int i = 0; i < 8; i++)
            {
                Vector2 p = OnArc(x, y, 29 * s, i * 45f);
                DrawEngine(p.x, p.y, 9 * s, engines1[i], throttle1);
            }
            DrawEngine(x, y, 9 * s, engines1[8], throttle1);
        }

        // Lit engines glow brighter and wider with throttle.
        void DrawEngine(float x, float y, float r, bool lit, float throttle)
        {
            if (lit)
            {
                Disc(x, y, r * (1.3f + 0.5f * throttle), new Color(1f, 0.7f, 0.35f, 0.15f + 0.35f * throttle));
                Disc(x, y, r, Color.white);
            }
            else Strip(x, y, r - 0.75f * s, 1.5f * s, 0, 360, d => new Color(1, 1, 1, 0.55f));
        }

        void RingText(float x, float y, string label, string value, string unit)
        {
            Text(x, y - 30 * s, label, 13, false, TextAnchor.MiddleCenter);
            Text(x, y + 2 * s, value, 34, true, TextAnchor.MiddleCenter);
            Text(x, y + 32 * s, unit, 12, false, TextAnchor.MiddleCenter);
        }

        // Thick arc between angles a0..a1 (degrees, 0 = up, clockwise) with soft 1 px edges.
        void Strip(float cx, float cy, float r, float w, float a0, float a1, Func<float, Color> col)
        {
            int n = Mathf.Max(2, Mathf.CeilToInt(Mathf.Abs(a1 - a0) * r / 300f * 6));
            float[] radii = { r - w / 2 - 1, r - w / 2, r + w / 2, r + w / 2 + 1 };
            float[] alpha = { 0, 1, 1, 0 };
            GL.Begin(GL.QUADS);
            for (int i = 0; i < n; i++)
            {
                float d0 = Mathf.Lerp(a0, a1, (float)i / n), d1 = Mathf.Lerp(a0, a1, (float)(i + 1) / n);
                Color c0 = col(d0), c1 = col(d1);
                for (int k = 0; k < 3; k++)
                {
                    Vector2 p00 = OnArc(cx, cy, radii[k], d0), p01 = OnArc(cx, cy, radii[k + 1], d0);
                    Vector2 p10 = OnArc(cx, cy, radii[k], d1), p11 = OnArc(cx, cy, radii[k + 1], d1);
                    V(p00, c0, alpha[k]); V(p01, c0, alpha[k + 1]); V(p11, c1, alpha[k + 1]); V(p10, c1, alpha[k]);
                }
            }
            GL.End();
        }

        void Circle(float x, float y, float r, float w, Color line, Color fill)
        {
            Disc(x, y, r, fill);
            Strip(x, y, r, w, 0, 360, d => line);
        }

        void Disc(float x, float y, float r, Color c)
        {
            GL.Begin(GL.TRIANGLES);
            Vector2 center = new Vector2(x, y);
            int n = Mathf.Max(16, (int)(r * 1.5f));
            for (int i = 0; i < n; i++)
                Tri(center, OnArc(x, y, r, 360f * i / n), OnArc(x, y, r, 360f * (i + 1) / n), c);
            GL.End();
        }

        static void V(Vector2 p, Color c, float a)
        {
            GL.Color(new Color(c.r, c.g, c.b, c.a * a));
            GL.Vertex3(p.x, p.y, 0);
        }

        static void Tri(Vector2 a, Vector2 b, Vector2 c, Color col)
        {
            GL.Color(col);
            GL.Vertex3(a.x, a.y, 0); GL.Vertex3(b.x, b.y, 0); GL.Vertex3(c.x, c.y, 0);
        }

        static void Quad(float x0, float y0, float x1, float y1, Color top, Color bottom)
        {
            GL.Color(top); GL.Vertex3(x0, y0, 0); GL.Vertex3(x1, y0, 0);
            GL.Color(bottom); GL.Vertex3(x1, y1, 0); GL.Vertex3(x0, y1, 0);
        }

        // Text with a soft shadow. Size is at 1080p.
        void Text(float x, float y, string text, int size, bool bold, TextAnchor anchor, float width = 0, float alpha = 1)
        {
            style.font = bold ? fontBold : font;
            style.fontSize = Mathf.RoundToInt(size * s);
            style.alignment = anchor;
            style.wordWrap = width > 0;
            float w = width > 0 ? width * s : 2000 * s, h = 400 * s;
            Rect r;
            switch (anchor)
            {
                case TextAnchor.LowerRight: r = new Rect(x - w, y - h, w, h); break;
                case TextAnchor.UpperRight: r = new Rect(x - w, y, w, h); break;
                default: r = new Rect(x - w / 2, y - h / 2, w, h); break;
            }
            style.normal.textColor = new Color(0, 0, 0, 0.6f * alpha);
            GUI.Label(new Rect(r.x + 1.5f * s, r.y + 1.5f * s, r.width, r.height), text, style);
            style.normal.textColor = new Color(1, 1, 1, alpha);
            GUI.Label(r, text, style);
        }
    }
}
