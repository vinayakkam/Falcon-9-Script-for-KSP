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
            { "STARTUP", -3 }, { "LIFTOFF", 0 }, { "MAX-Q", 50 }, { "MECO", 90 }, { "STAGE SEP", 91 }, { "SES-1", 94 }, { "BOOSTBACK", 107 },
            { "ENTRY BURN", 180 }, { "SECO-1", 191 }, { "FAIRING", 194 }, { "LANDING BURN", 209 }, { "LANDING", 259 }, { "SES-2", 320 }, { "SECO", 345 },
            { "SAT DEPLOY", 385 }, { "DEORBIT BURN", 465 },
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
        const float ArcHalfAngle = 23f, HeavyHalfAngle = 18f;        // visible part of the arc, degrees each side of the top
        const float Unlit = 0.3f;              // brightness of the timeline where the events are still to come
        const float MinGapDeg = 4.6f;          // minimum spacing between markers; labels alternate above and below the line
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
        class Octaweb { public readonly bool[] on = new bool[9]; public float fuel, shown, seen; public bool there; }
        static readonly string[] HeavyBoosters = { "side1", "core", "side2" };
        readonly Octaweb[] webs = { new Octaweb(), new Octaweb(), new Octaweb() };   // the Heavy's three boosters, left to right
        readonly bool[] engines1 = new bool[9];   // octaweb: 0..7 outer ring clockwise from the top, 8 = centre

        // Player staging is locked from liftoff until the webcast ends: the script owns the staging sequence.
        const string StagingLock = "FalconToolsStaging";
        bool stagingLocked;
        bool everSeparated;   // the stages have flown apart: a missing booster is lost, not "still attached"

        // Animated display state (eased towards the live values every frame)
        float d1Spd, d1Alt, d2Spd, d2Alt;
        float d1Fuel, fuel1, gees;
        float split;   // 0..1, fading to the two large pictures of a landing
        float apart;   // 0..1, from the single rocket's layout (straight timeline) to the two stages' (arc)
        float fade = 1;   // opacity of what is being drawn
        float shipTurn;   // 0..1, from the booster's gauges to the ship's altitude
        int shipSea, shipVac;   // the ship's burning engines, 3 of each kind
        float shipFuel;
        int cluster;   // Super Heavy: how many of its 33 engines are burning, -1 = another booster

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
            foreach (Globe g in new[] { shipGlobe, boosterGlobe }) if (g.picture != null) g.picture.Release();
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
                d1Spd = Mathf.Lerp(d1Spd, (float)(global::FalconTools.TowerCatch.Holds(s1) ? 0 : s1.srfSpeed) * 3.6f, k);
                d1Alt = Mathf.Lerp(d1Alt, (float)s1.altitude, k);
            }
            // The right block flies with the second stage from the start: until separation it shows the whole rocket.
            if (stage2 != null)
            {
                d2Spd = Mathf.Lerp(d2Spd, (float)(global::FalconTools.TowerCatch.Holds(stage2) ? 0 : separated && stage2.altitude > 70000 ? stage2.obt_speed : stage2.srfSpeed) * 3.6f, k);
                d2Alt = Mathf.Lerp(d2Alt, (float)stage2.altitude, k);
            }
            Vessel felt = separated && s1 != null ? s1 : stage2;
            if (felt != null) gees = Mathf.Lerp(gees, (float)felt.geeForce, k);
            d1Fuel = Mathf.Lerp(d1Fuel, fuel1, k);
            bool whole = webs[0].there && webs[2].there;   // a Heavy shows its engines only until the side boosters separate
            foreach (Octaweb w in webs)
            {
                w.shown = Mathf.Lerp(w.shown, w.fuel, k);
                w.seen = Mathf.MoveTowards(w.seen, whole && w.there ? 1 : 0, dt / 0.6f);
            }
            apart = Mathf.MoveTowards(apart, separated ? 1 : 0, dt / 2.4f);
            // Starship: once the booster is caught, down or lost, the ship's engines take the place of the booster's
            shipTurn = Mathf.MoveTowards(shipTurn, IsStarship && apart >= 1 && (happened.ContainsKey("CATCH") && Planetarium.GetUniversalTime() > happened["CATCH"] + 7 || happened.ContainsKey("LANDING") || FirstStage() == null && !happened.ContainsKey("CATCH")) ? 1 : 0, dt / 2.4f);
            gone = Mathf.MoveTowards(gone, scrubbed ? 1 : 0, dt / 1.4f);
            split = Mathf.MoveTowards(split, SplitReady() ? 1 : 0, dt * 2.5f);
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

        static readonly Dictionary<string, double> ShipNominal = new Dictionary<string, double>
        {
            { "MAX-Q", 62 }, { "MECO", 166 }, { "SES-1", 167 }, { "STAGE SEP", 168 }, { "BOOSTBACK", 174 }, { "SECO", 360 },
            { "LANDING BURN", 420 }, { "CATCH", 505 }, { "LANDING", 505 }, { "ORBITAL INSERTION", 565 }, { "SECO-2", 577 }, { "DEORBIT BURN", 2600 }, { "REENTRY", 3100 }, { "LANDING FLIP", 3500 }, { "SHIP CATCH", 3525 }, { "SIMULATED CATCH", 3525 },
        };

        static readonly Dictionary<string, string> ShipCaption = new Dictionary<string, string>
        {
            { "STARTUP", "ALL 33 RAPTOR ENGINES ARE IGNITING" }, { "MECO", "MOST BOOSTER ENGINES HAVE SHUT DOWN" },
            { "SES-1", "STARSHIP HAS IGNITED ITS ENGINES FOR HOT STAGING" }, { "STAGE SEP", "STARSHIP HAS SEPARATED FROM SUPER HEAVY" },
            { "BOOSTBACK", "SUPER HEAVY IS FLYING BACK TOWARDS THE COAST" }, { "LANDING BURN", "SUPER HEAVY HAS STARTED ITS LANDING BURN" },
            { "GO FOR CATCH", "SUPER HEAVY IS COMING BACK TO THE LAUNCH TOWER" }, { "OCEAN LANDING", "NO GO FOR THE CATCH, SUPER HEAVY LANDS IN THE OCEAN" },
            { "CATCH ABORTED", "NO GO, SUPER HEAVY COMES DOWN BESIDE THE TOWER" }, { "LANDING", "SUPER HEAVY IS DOWN" }, { "SECO-1", "STARSHIP HAS SHUT DOWN ITS ENGINES" },
            { "SECO", "STARSHIP HAS SHUT DOWN ITS ENGINES JUST SHORT OF ORBIT" },
            { "ORBITAL INSERTION", "ONE RAPTOR IS BURNING TO PUT STARSHIP INTO ORBIT" }, { "SECO-2", "STARSHIP IS IN ORBIT" },
            { "RING SEP", "SUPER HEAVY HAS DROPPED THE HOT STAGING RING" }, { "CATCH", "THE TOWER HAS CAUGHT SUPER HEAVY" }, { "DEORBIT BURN", "ONE RAPTOR IS BURNING TO BRING STARSHIP BACK TO THE LAUNCH SITE" },
            { "REENTRY", "STARSHIP IS ENTERING THE ATMOSPHERE BELLY FIRST" }, { "LANDING FLIP", "THREE RAPTORS ARE TURNING STARSHIP UPRIGHT" }, { "SHIP CATCH", "THE TOWER HAS CAUGHT STARSHIP" }, { "SIMULATED CATCH", "ENGINES OFF WHERE THE ARMS WOULD HOLD STARSHIP" },
        };

        string EventCaption(string e)
        {
            string text;
            if (IsStarship && ShipCaption.TryGetValue(e, out text)) return text;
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
        bool IsStarship { get { return title.StartsWith("STARSHIP"); } }
        // The stage that the tower is to catch: the booster, and hours later the ship.
        public static string TowerTag { get { return Pads.ContainsKey("upper") && Pads["upper"].StartsWith("TOWER") ? "upper" : "core"; } }
        public static bool TowerCatch { get { return Pads.ContainsKey(TowerTag) && Pads[TowerTag].StartsWith("TOWER"); } }   // its booster is on the way to the tower

        string FirstStageLabel(Vessel v)
        {
            if (IsStarship) return "SUPER HEAVY";
            if (!IsHeavy || v == stage2) return "STAGE 1";
            if (stage1 != null && v == stage1) return FindTagged(v, "side1") != null ? "STAGE 1" : "CENTER CORE";
            return "BOOSTER";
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
                        && now - t0 < 36000;   // a flight home from orbit takes more than an hour
            if (want != active)
                Debug.Log("[FalconTools] webcast " + (want ? "on, T0 in " + (t0 - now).ToString("F1", CultureInfo.InvariantCulture) + " s" : "off"));
            if (want && (!active || t0 != oldT0)) { happened.Clear(); fullTank.Clear(); places.Clear(); sides.Clear(); learnedFor = null; everSeparated = sidesLand = false; lastEvent = null; lastEventUT = 0; d1Spd = d1Alt = d2Spd = d2Alt = 0; split = apart = 0; }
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
                        if (Math.Abs(ut - Planetarium.GetUniversalTime()) < 5) Learn(p[0].Trim(), ut - t0);
                        if (ut >= lastEventUT && p[0].Trim() != "SEP VIEW") { lastEvent = p[0].Trim(); lastEventUT = ut; }
                    }
                }
            }
            InOrbit = happened.ContainsKey(IsStarship ? "SECO-2" : "SECO");
            PayloadPhase = happened.ContainsKey("SAT DEPLOY") || happened.ContainsKey("SAT 2 DEPLOY");
            Deorbiting = happened.ContainsKey("DEORBIT BURN");
            // Interstage camera: from shortly before MECO until the second stage has lit its engine and is on its way.
            double ses, sep;
            SepView = (happened.ContainsKey("SEP VIEW") || happened.ContainsKey("MECO"))
                && (happened.TryGetValue("SES-1", out ses) ? now < ses + 8 : !happened.TryGetValue("STAGE SEP", out sep) || now < sep + 15);
            stage1 = FindTagged("core");
            stage2 = FindTagged("upper");
            double ringSep;
            Boostback = IsStarship && stage1 != null && stage1 != stage2 && happened.ContainsKey("MECO") && !happened.ContainsKey("LANDING BURN")
                && (!happened.TryGetValue("RING SEP", out ringSep) || now < ringSep + 5);
            Vessel cam = FlightGlobals.ActiveVessel;
            onScreen = cam != null && cam != stage2 && (cam == stage1 || cam == FindTagged("side1") || cam == FindTagged("side2")) ? cam : null;
            if (IsStarship && stage1 == null && happened.ContainsKey("CATCH")) everSeparated = true;    // flown on from a save: nobody saw them part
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

        // Which first stage engines are firing. Tundra's Octopus has one ModuleEnginesFX per mode: AllEngines (9),
        // ThreeLanding (centre + two opposite outer engines) and CenterOnly.
        void ReadEngines()
        {
            for (int i = 0; i < 9; i++) engines1[i] = false;
            cluster = -1;
            shipSea = shipVac = 0;
            if (IsStarship && stage2 != null)
            {
                shipFuel = Fuel(stage2, "upper");
                foreach (Part p in stage2.parts)
                {
                    bool sea = p.partInfo.name.Contains("RAPTOR2.SL") || p.partInfo.name.Contains(".R3.SL"), vac = p.partInfo.name.Contains("RAPTOR.VAC") || p.partInfo.name.Contains(".R3.VAC");
                    ModuleEngines e = sea || vac ? p.FindModuleImplementing<ModuleEngines>() : null;
                    if (e == null || !e.EngineIgnited || e.finalThrust <= 0.01f) continue;
                    if (sea) shipSea++; else shipVac++;
                }
            }
            Vessel s1 = FirstStage();
            if (s1 != null) Mark(s1);
            if (s1 != null && FindTagged(s1, "core") != null) fuel1 = Fuel(s1, "core");
            if (IsHeavy) for (int i = 0; i < 3; i++) Mark(webs[i], HeavyBoosters[i]);
        }

        // The engines of one of the Heavy's boosters, attached or not: those nearest to the tank that carries its control unit.
        void Mark(Octaweb web, string tag)
        {
            for (int i = 0; i < 9; i++) web.on[i] = false;
            Vessel v = FindTagged(tag);
            web.there = v != null && v == stage2 && FindTagged(v, tag).parent != null;   // gone once it has separated
            if (!web.there) return;
            web.fuel = Fuel(v, tag);
            foreach (Part p in v.parts)
                foreach (PartModule pm in p.Modules)
                {
                    ModuleEngines e = pm as ModuleEngines;
                    if (e == null || !e.EngineIgnited || e.finalThrust <= 0.01f || Nearest(v, p) != tag) continue;
                    int[] lit = e.engineID == "AllEngines" ? new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8 } : e.engineID == "ThreeLanding" ? new[] { 0, 4, 8 } : e.engineID == "CenterOnly" ? new[] { 8 } : new int[0];
                    foreach (int i in lit) web.on[i] = true;
                }
        }

        // Fuel left in a booster, 1 = what it had on the pad. Its control unit sits on the tank or is part of it.
        float Fuel(Vessel v, string tag)
        {
            Part tank = FindTagged(v, tag);
            if (tank == null) return 0;
            double amount = Propellant(tank), full;
            if (amount < 0 && tank.parent != null) amount = Propellant(tank.parent);
            if (amount < 0) return 0;
            if (!fullTank.TryGetValue(tag, out full) || amount > full) fullTank[tag] = full = amount;
            return full > 0 ? (float)(amount / full) : 0;
        }

        readonly Dictionary<string, double> fullTank = new Dictionary<string, double>();

        static double Propellant(Part p)
        {
            foreach (PartResource res in p.Resources)
                if (res.resourceName == "LiquidFuel" || res.resourceName == "LqdMethane") return res.amount;
            return -1;
        }

        static string Nearest(Vessel v, Part engine)
        {
            string best = null;
            float least = float.MaxValue;
            foreach (string tag in HeavyBoosters)
            {
                Part unit = FindTagged(v, tag);
                if (unit == null || unit.parent == null) continue;
                float d = Vector3.ProjectOnPlane(engine.transform.position - unit.parent.transform.position, unit.parent.transform.up).sqrMagnitude;
                if (d < least) { least = d; best = tag; }
            }
            return best;
        }

        void Mark(Vessel v)
        {
            foreach (Part p in v.parts)
                foreach (PartModule pm in p.Modules)
                {
                    ModuleEngines e = pm as ModuleEngines;
                    bool heavy = e != null && (e.engineID == "OuterTwenty" || e.engineID == "MiddleTen" || e.engineID == "MiddleEight" || e.engineID == "MiddleTwo" || e.engineID == "CenterThree");
                    if (heavy) cluster = Mathf.Max(cluster, 0);
                    if (e == null || !e.EngineIgnited || e.finalThrust <= 0.01f) continue;
                    switch (e.engineID)
                    {
                        case "OuterTwenty": cluster += 20; break;
                        case "MiddleTen": cluster += 10; break;
                        case "MiddleEight": cluster += 8; break;
                        case "MiddleTwo": cluster += 2; break;
                        case "CenterThree": cluster += 3; break;
                        case "AllEngines": for (int i = 0; i < 9; i++) engines1[i] = true; break;
                        case "ThreeLanding": engines1[8] = engines1[0] = engines1[4] = true; break;
                        case "CenterOnly": engines1[8] = true; break;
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
        // Extra camera views (CameraViews.cs) on the right, under each other, with a thin dark frame and a label.
        void DrawViews(float W)
        {
            float w = (CameraViews.Views.Count > 2 ? 392 : 520) * s, h = w * 9 / 16, x = W - w - 40 * s, y = 40 * s;
            foreach (CameraViews.View v in CameraViews.Views)
            {
                if (!v.ready) continue;
                float a = Mathf.Clamp01((Time.unscaledTime - v.since) * 1.5f) * (1 - split);
                Picture(v, new Rect(x, y, w, h), a);
                Text(x + w / 2, y + h - 18 * s, v.label, 15, true, TextAnchor.MiddleCenter, 0, a);
                y += h + 14 * s;
            }
        }

        // A booster comes in to land: its onboard camera and the one at its landing spot (or both landing spots) fill the picture.
        static bool SplitReady()
        {
            return CameraViews.Split && CameraViews.Views.Count == 2 && (CameraViews.Views[0].ready || CameraViews.Views[1].ready);     // one may just be changing
        }

        void DrawSplit()
        {
            float c = Screen.width / 2f, w = 926 * s, h = 672 * s, y = 168 * s;
            for (int i = 0; i < CameraViews.Views.Count && i < 2; i++)
                if (CameraViews.Views[i].ready)
                    Picture(CameraViews.Views[i], new Rect(i == 0 ? c - w - 6 * s : c + 6 * s, y, w, h), split);
        }

        void Picture(CameraViews.View v, Rect r, float alpha)
        {
            GUI.color = new Color(0.16f, 0.2f, 0.22f, alpha);
            GUI.DrawTexture(new Rect(r.x - 2 * s, r.y - 2 * s, r.width + 4 * s, r.height + 4 * s), Texture2D.whiteTexture);
            GUI.color = new Color(1, 1, 1, alpha);
            GUI.DrawTexture(r, v.tex, ScaleMode.ScaleAndCrop, false);
            GUI.color = Color.white;
        }

        // Dark backdrop with a fine grid behind the two pictures.
        void Backdrop(float W, float H)
        {
            Color top = new Color(0.045f, 0.05f, 0.048f, split), bottom = new Color(0.015f, 0.018f, 0.018f, split), line = new Color(1, 1, 1, 0.045f * split);
            GL.Begin(GL.QUADS);
            Quad(0, 0, W, H, top, bottom);
            float step = 101 * s, c = W / 2;
            for (float x = c % step; x < W; x += step) Quad(x, 0, x + s, H, line, line);
            for (float y = 26 * s; y < H; y += step) Quad(0, y, W, y + s, line, line);
            GL.End();
        }

        public static bool ShowViews;   // the overlay is on and the mission asks for extra camera views
        public static bool Active;
        public static double Clock;     // s since liftoff, negative during the countdown
        public static bool IsHeavy;
        public static bool CoreExpended;                          // the core is not recovered: no legs, no grid fins, no views of it after separation
        public static readonly Dictionary<string, string> Pads = new Dictionary<string, string>();   // landing spot of each booster (PadCamera.cs)
        public static bool Boostback;                             // Starship's booster is on its own, up to the drop of the hot staging ring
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

            bool globeOn = shipTurn > 0.5f && stage2 != null && stage2.ReferenceTransform != null;
            if (globeOn) DrawGlobe(shipGlobe, stage2, false, shipSea + shipVac > 0);
            if (globeOn && !shipGlobe.ready) globeOn = false;
            Vessel b = IsStarship && apart > 0 ? FirstStage() : null;
            if (b != null && b != stage2 && shipTurn < 0.5f) DrawGlobe(boosterGlobe, b, true, BoosterBurns());
            if (apart <= 0) boosterGlobe.ready = false;
            bool boosterOn = IsStarship && apart > 0 && boosterGlobe.ready && shipTurn < 0.5f;     // stays for a moment after the caught booster is recovered

            GL.PushMatrix();
            mat.SetPass(0);
            GL.LoadPixelMatrix(0, W, H, 0);
            if (split > 0) Backdrop(W, H);
            // Bottom shade so white text reads over bright scenery.
            GL.Begin(GL.QUADS);
            Color none = new Color(0, 0, 0, 0), shade = new Color(0, 0, 0, 0.28f), deep = new Color(0, 0, 0, 0.72f);
            Quad(0, H - 290 * s, W, H - 150 * s, none, shade);
            Quad(0, H - 150 * s, W, H, shade, deep);
            GL.End();

            // Up to separation: speed and altitude of the rocket on the left, G-force and engines on the right. Then the engines move
            // over to the left, into the place of the altitude, and the gauges of stage 2 come up on the right.
            // A Heavy shows the engines of its three boosters, so all numbers are on the left; the diagrams go when the side boosters do.
            Vessel s1 = FirstStage();
            bool three = IsHeavy, left = apart <= 0 || s1 != null || boosterOn;
            float ry = H - 94 * s, one = Mathf.Clamp01(1 - apart / 0.3f), two = Mathf.Clamp01((apart - 0.6f) / 0.4f);
            float move = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.15f, 0.65f, apart)), up = ry + (1 - Ease(two)) * 70 * s;
            float a1 = (three ? Mathf.Lerp(114, 149, move) : 149) * s, a2 = (three ? Mathf.Lerp(270, 315, move) : 315) * s;
            float a3 = three ? 426 * s : W - 315 * s;
            float boosterFade = Mathf.Clamp01(1 - shipTurn * 2), shipFade = Mathf.Clamp01(shipTurn * 2 - 1), heightFade = boosterFade * (three ? 1 : one);
            float third = IsStarship ? two * boosterFade * (boosterOn ? 1 : 0) : 0;
            wide = Mathf.MoveTowards(wide, third > 0 ? 1 : 0, Time.unscaledDeltaTime / 1.2f);
            fade = 1;
            float inner = (three ? Mathf.Lerp(426, 315, move) : 315) * s;
            Panel(Mathf.Lerp(inner, 481 * s, Mathf.SmoothStep(0, 1, wide)), ry, H, 0, 1);
            Panel(inner, ry, H, W, -1);
            float speed = apart > 0 ? d1Spd : d2Spd, height = apart > 0 ? d1Alt : d2Alt;
            if (left)
            {
                fade = boosterFade;
                DrawRing(a1, ry, speed / 8000);
                fade = heightFade;
                DrawRing(a2, ry, height / 120000);
                if (!three)
                {
                    float x = Mathf.Lerp(W - 149 * s, 315 * s, move);
                    fade = boosterFade * Mathf.Lerp(0.12f, 1, Mathf.Clamp01((Mathf.Abs(x - W / 2) - 300 * s) / (260 * s)));   // faint while it passes the clock
                    DrawRing(x, ry, d1Fuel);   // the ring around the engines is the fuel left
                    DrawEngines(x, ry, engines1);
                }
            }
            if (shipFade > 0)
            {
                fade = shipFade;
                DrawRing(149 * s, ry, d2Alt / 200000);
            }
            fade = one;
            DrawRing(a3, ry, gees / 5);
            if (three)
                for (int i = 0; i < 3; i++)
                {
                    fade = one * webs[i].seen;
                    if (fade <= 0) continue;
                    float x = W - (426 - 156 * i) * s;
                    DrawRing(x, ry, webs[i].shown);
                    DrawEngines(x, ry, webs[i].on);
                }
            fade = two;
            if (stage2 != null)
            {
                DrawRing(W - 315 * s, up, d2Spd / 28000);
                DrawRing(W - 149 * s, up, IsStarship ? shipFuel : d2Alt / 200000);   // Starship shows its engines there, its fuel around them
                if (IsStarship) DrawShipEngines(W - 149 * s, up);
            }
            fade = 1;

            // Timeline: straight at liftoff, slowly bending into an arc as the flight goes on
            float cx = W / 2, top = H - 152 * s;
            bend = Mathf.Max(0.001f, Mathf.SmoothStep(0, 1, (float)(now - t0) / BendSeconds));
            lineHalf = three ? Mathf.Lerp(HeavyHalfAngle, ArcHalfAngle, apart) : Mathf.Lerp(ArcHalfAngle, 15, Mathf.SmoothStep(0, 1, wide));   // makes room for the booster's globe
            DrawTimeline(cx, top);
            List<KeyValuePair<string, float>> marks = PlaceEvents(now);
            string next = null;
            foreach (KeyValuePair<string, float> m in marks) if (!happened.ContainsKey(m.Key)) { next = m.Key; break; }
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4f);
            foreach (KeyValuePair<string, float> m in marks)
            {
                float ang = m.Value;
                if (Mathf.Abs(ang) > lineHalf) continue;
                Vector2 p = OnLine(cx, top, ang, 0);
                bool done = happened.ContainsKey(m.Key);
                Circle(p.x, p.y, 6.2f * s, 1.6f * s, new Color(1, 1, 1, Lit(done, ang)), new Color(0.02f, 0.02f, 0.02f));
                if (done) Disc(p.x, p.y, 2.2f * s, Color.white);
            }
            if (hold > 0 && !scrubbed) Pause(cx - ClockWidth(now) / 2 - 30 * s, H - 96 * s, 0.6f + 0.4f * pulse);
            GL.PopMatrix();

            if (split < 1) DrawViews(W + 620 * s * slide);
            if (split > 0) DrawSplit();

            // ---- text
            if (left)
            {
                fade = boosterFade;
                RingText(a1, ry, "SPEED", KmH(speed), "KM/H");
                fade = heightFade;
                RingText(a2, ry, "ALTITUDE", Kilometers(height), "KM");
            }
            fade = one;
            RingText(a3, ry, "G-FORCE", gees.ToString("F1", CultureInfo.InvariantCulture), "G");
            fade = shipFade;
            if (shipFade > 0)
            {
                RingText(149 * s, ry, "ALTITUDE", Kilometers(d2Alt), "KM");
                if (globeOn) ShowGlobe(shipGlobe, 315 * s, ry, shipFade);
                Text((globeOn ? 232 : 149) * s, H - 27 * s, globeOn && shipGlobe.caught ? "STARSHIP  \u00b7  CAUGHT" : "STARSHIP", 15, true, TextAnchor.MiddleCenter);
            }
            fade = two * boosterFade;
            if (boosterOn)
            {
                ShowGlobe(boosterGlobe, 481 * s, ry, fade);
                Text(315 * s, H - 27 * s, boosterGlobe.caught ? "SUPER HEAVY  \u00b7  CAUGHT" : "SUPER HEAVY", 15, true, TextAnchor.MiddleCenter);
            }
            else if (s1 != null) Text(232 * s, H - 27 * s, FirstStageLabel(s1), 15, true, TextAnchor.MiddleCenter);
            fade = two;
            if (stage2 != null)
            {
                RingText(W - 315 * s, up, "SPEED", KmH(d2Spd), "KM/H");
                if (!IsStarship) RingText(W - 149 * s, up, "ALTITUDE", Kilometers(d2Alt), "KM");
                Text(W - 232 * s, up + 67 * s, IsStarship ? "STARSHIP" : "STAGE 2", 15, true, TextAnchor.MiddleCenter);
            }
            fade = 1;
            for (int i = 0; i < marks.Count; i++)
            {
                KeyValuePair<string, float> m = marks[i];
                float a = LabelAlpha(happened.ContainsKey(m.Key), m.Key == next, m.Value);
                if (Mathf.Abs(m.Value) > lineHalf || a <= 0) continue;
                Vector2 p = OnLine(cx, top, m.Value, 0);
                Matrix4x4 keep = GUI.matrix;
                GUIUtility.RotateAroundPivot(m.Value * bend, p);
                Text(p.x, p.y + 19 * Mathf.Sign(sides[m.Key]) * s, EventName(m.Key), 14, true, TextAnchor.MiddleCenter, 0, a * Mathf.Abs(sides[m.Key]));
                GUI.matrix = keep;
            }
            DrawClock(now, cx, H - 96 * s);
            Text(cx, H - 60 * s, title + (mission.Length > 0 ? "   ·   " + mission : ""), 14, true, TextAnchor.MiddleCenter, 0, 0.8f);
            DrawPoll(now);

            // Event caption, bottom right above the stage 2 gauges
            double age = now - lastEventUT;
            if (lastEvent != null && age < CaptionSeconds && split < 1)
            {
                float alpha = Mathf.Clamp01((float)age / 0.4f) * Mathf.Clamp01((float)(CaptionSeconds - age) / 0.8f) * (1 - split);
                float y = H - 270 * s + (1 - Ease((float)age / 0.4f)) * 24 * s;
                Text(W - 60 * s, y, EventName(lastEvent), 30, true, TextAnchor.LowerRight, 0, alpha);
                Text(W - 60 * s, y + 6 * s, EventCaption(lastEvent), 16, false, TextAnchor.UpperRight, 520, alpha);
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
            // If the flight runs early or late, the rest of the plan moves along with the latest event.
            double shift = 0, latest = double.MinValue, nom;
            foreach (KeyValuePair<string, double> h in happened)
                if (h.Value > latest && Array.IndexOf(timeline, h.Key) >= 0 && Planned(h.Key, out nom)) { latest = h.Value; shift = h.Value - t0 - nom; }
            shift = Math.Max(-60, Math.Min(60, shift));
            List<KeyValuePair<string, double>> times = new List<KeyValuePair<string, double>>();
            foreach (string e in timeline)
            {
                // actual time if it happened, so events that come in another order than planned stay in the right order
                double ut;
                if (!happened.TryGetValue(e, out ut)) ut = Math.Max(now + 0.001 * (times.Count + 1), t0 + (Planned(e, out nom) ? nom : 0) + shift);
                times.Add(new KeyValuePair<string, double>(e, ut));
            }
            times = times.OrderBy(t => t.Value).ToList();   // stable: events of the same moment stay in the planned order
            int n = times.Count;
            List<KeyValuePair<string, float>> res = new List<KeyValuePair<string, float>>();
            if (n == 0) return res;
            double[] at = new double[n];
            float[] wide = new float[n], pos = new float[n];   // label widths and marker places in degrees along the line
            for (int i = 0; i < n; i++)
            {
                at[i] = happened.ContainsKey(times[i].Key) || i == 0 ? times[i].Value : Math.Max(times[i].Value, at[i - 1] + 12);
                wide[i] = (LabelWidth(times[i].Key) + 22 * s) / (LineRadius * s) * Mathf.Rad2Deg;
            }
            // Labels alternate above and below, so every second one shares a side: each gap takes half of the room those two need.
            for (int i = 1; i < n; i++)
            {
                float gap = Mathf.Max(MinGapDeg, (float)(at[i] - at[i - 1]) * ArcDegPerSecond);
                if (i >= 2) gap = Mathf.Max(gap, (wide[i - 2] + wide[i]) / 4);
                if (i + 1 < n) gap = Mathf.Max(gap, (wide[i - 1] + wide[i + 1]) / 4);
                pos[i] = pos[i - 1] + gap;
            }
            // "Now" moves evenly from one marker to the next, however far apart they are drawn. That way nothing ever jumps.
            // An event that is late is approached ever more slowly, so the mark arrives exactly when it happens.
            float here;
            int k = -1;
            while (k < n - 1 && happened.ContainsKey(times[k + 1].Key)) k++;
            if (k < 0) here = (float)(now - at[0]) * ArcDegPerSecond;
            else if (k == n - 1) here = pos[k] + (float)(now - at[k]) * ArcDegPerSecond;
            else
            {
                double due = t0 + (Planned(times[k + 1].Key, out nom) ? nom : 0) + shift, all = Math.Max(3, due - at[k]);
                float x = (float)((now - at[k]) / all);
                if (x > 0.85f) x = 1 - 0.15f * Mathf.Exp(-(x - 0.85f) / 0.15f);
                here = Mathf.Lerp(pos[k], pos[k + 1], x);
            }
            // Changes of plan (an event comes early, late or in another order) glide into place; a label that changes sides fades over.
            float ease = 1 - Mathf.Exp(-Time.unscaledDeltaTime * 2);
            for (int i = 0; i < n; i++)
            {
                string e = times[i].Key;
                float target = pos[i] - here, side = i % 2 == 0 ? -1 : 1, was;
                places[e] = places.TryGetValue(e, out was) ? Mathf.Lerp(was, target, ease) : target;
                sides[e] = sides.TryGetValue(e, out was) ? Mathf.MoveTowards(was, side, Time.unscaledDeltaTime * 4) : side;
                res.Add(new KeyValuePair<string, float>(e, places[e]));
            }
            return res;
        }

        // When events are due, seconds after liftoff: as they came on the last flight of this rocket to this orbit and these landing
        // spots, else a typical flight. Every flight updates its times, so the mark on the timeline runs right.
        readonly Dictionary<string, double> learned = new Dictionary<string, double>();
        string learnedFor;

        static string TimesFile { get { return Path.Combine(Files.Dir, "eventtimes.txt"); } }

        string Flight { get { return title + "/" + mission + "/" + string.Join("/", Pads.OrderBy(p => p.Key).Select(p => p.Value).ToArray()); } }

        void LoadTimes()
        {
            if (learnedFor == Flight) return;
            learnedFor = Flight;
            learned.Clear();
            try
            {
                if (!File.Exists(TimesFile)) return;
                foreach (string line in File.ReadAllLines(TimesFile))
                {
                    string[] p = line.Split(';');
                    double v;
                    if (p.Length == 3 && p[0] == learnedFor && double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out v)) learned[p[1]] = v;
                }
            }
            catch (IOException) { }
        }

        void Learn(string e, double after)
        {
            LoadTimes();
            try
            {
                List<string> lines = File.Exists(TimesFile) ? File.ReadAllLines(TimesFile).ToList() : new List<string>();
                string head = learnedFor + ";" + e + ";";
                lines.RemoveAll(l => l.StartsWith(head));
                lines.Add(head + after.ToString("F1", CultureInfo.InvariantCulture));
                File.WriteAllLines(TimesFile, lines.ToArray());
            }
            catch (IOException) { }
        }

        bool Planned(string e, out double after)
        {
            LoadTimes();
            return learned.TryGetValue(e, out after) || IsHeavy && HeavyNominal.TryGetValue(e, out after) || IsStarship && ShipNominal.TryGetValue(e, out after) || Nominal.TryGetValue(e, out after);
        }

        readonly Dictionary<string, float> places = new Dictionary<string, float>(), sides = new Dictionary<string, float>();

        float LabelWidth(string e)
        {
            style.font = fontBold;
            style.fontSize = Mathf.RoundToInt(14 * s);
            style.wordWrap = false;
            return style.CalcSize(new GUIContent(EventName(e))).x;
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

        const int ClockSize = 50, SignSize = 30;

        float Width(string text, int size)
        {
            style.font = fontBold;
            style.fontSize = Mathf.RoundToInt(size * s);
            style.wordWrap = false;
            return style.CalcSize(new GUIContent(text)).x;
        }

        float ClockWidth(double now)
        {
            string c = ClockText(now);
            return Width(c.Substring(0, 2), SignSize) + 7 * s + Width(c.Substring(2), ClockSize);
        }

        // Small grey T+ in front of the time.
        void DrawClock(double now, float x, float y)
        {
            string c = ClockText(now);
            float all = ClockWidth(now), sign = Width(c.Substring(0, 2), SignSize);
            Text(x - all / 2 + sign / 2, y, c.Substring(0, 2), SignSize, true, TextAnchor.MiddleCenter, 0, 0.65f);
            Text(x + (sign + 7 * s) / 2, y, c.Substring(2), ClockSize, true, TextAnchor.MiddleCenter);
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

        static string KmH(float v) { return Math.Round(v).ToString("F0", CultureInfo.InvariantCulture); }

        static string Kilometers(float m)
        {
            return (m / 1000).ToString(m < 9950 ? "F1" : "F0", CultureInfo.InvariantCulture);
        }

        // ---- shapes (pixel coordinates, y down)
        static Vector2 OnArc(float cx, float cy, float r, float deg)
        {
            float a = deg * Mathf.Deg2Rad;
            return new Vector2(cx + r * Mathf.Sin(a), cy - r * Mathf.Cos(a));
        }

        const float LineRadius = 1235, BendSeconds = 220;   // the arc is complete this long after liftoff
        float lineHalf = ArcHalfAngle;   // degrees of the timeline shown to each side
        float bend;    // 0 = the timeline is straight, 1 = an arc of that radius

        // Point of the timeline, `deg` from now measured along the arc, `below` pixels under the line.
        Vector2 OnLine(float cx, float top, float deg, float below)
        {
            float r = LineRadius * s / bend, a = deg * Mathf.Deg2Rad * bend, half = Mathf.Sin(a / 2);
            return new Vector2(cx + (r - below) * Mathf.Sin(a), top + r * 2 * half * half + below * Mathf.Cos(a));
        }

        void Line(float cx, float top, float below, float w, float from, float to, Func<float, Color> col)
        {
            float[] edge = { -w / 2 - 1, -w / 2, w / 2, w / 2 + 1 };
            float[] alpha = { 0, 1, 1, 0 };
            GL.Begin(GL.QUADS);
            const int n = 48;
            for (int i = 0; i < n; i++)
            {
                float d0 = Mathf.Lerp(from, to, (float)i / n), d1 = Mathf.Lerp(from, to, (float)(i + 1) / n);
                Color c0 = col(d0), c1 = col(d1);
                for (int k = 0; k < 3; k++)
                {
                    V(OnLine(cx, top, d0, below + edge[k]), c0, alpha[k]); V(OnLine(cx, top, d0, below + edge[k + 1]), c0, alpha[k + 1]);
                    V(OnLine(cx, top, d1, below + edge[k + 1]), c1, alpha[k + 1]); V(OnLine(cx, top, d1, below + edge[k]), c1, alpha[k]);
                }
            }
            GL.End();
        }

        void DrawTimeline(float cx, float top)
        {
            float span = lineHalf + 4 * bend;
            // Faded towards the ends: faint where the events are still to come, solid up to now (0 degrees).
            Func<float, float> ends = deg => Mathf.Clamp01((span - Mathf.Abs(deg)) / 12f);
            if (bend > 0.01f) Line(cx, top, 31 * s, 1.2f * s, -span, span, deg => new Color(1, 1, 1, 0.16f * bend * ends(deg)));
            Line(cx, top, 0, 1.8f * s, 0, span, deg => new Color(1, 1, 1, Unlit * ends(deg)));
            Line(cx, top, 0, 2.4f * s, -span, 0, deg => new Color(1, 1, 1, ends(deg)));
            GL.Begin(GL.QUADS);   // now
            Quad(cx - s, top - 6 * s, cx + s, top + 6 * s, Color.white, Color.white);
            GL.End();
        }

        // How bright an event on the timeline is: solid once it has happened, else faint and brighter as the line gets close.
        static float Lit(bool done, float deg)
        {
            return done ? 1 : Mathf.Lerp(0.85f, Unlit, (deg - 0.7f) / 6);
        }

        // Its name: white while it is current or the next one, fading out once it lies behind.
        static float LabelAlpha(bool done, bool next, float deg)
        {
            return done ? Mathf.Clamp01(1.1f + deg / 17) : next ? 1 : Mathf.Max(0.4f, Lit(false, deg));
        }

        // Gauge: 240 degree track open at the bottom, a tick at each end, white fill.
        // The dark panel behind the gauges in each lower corner: flat on top, a rounded corner and a slanted side towards the middle.
        // inner: distance of its innermost gauge from the edge of the screen; side: 1 = left corner, -1 = right corner
        void Panel(float inner, float y, float H, float edge, int side)
        {
            float top = y - 90 * s, corner = inner + 50 * s, back = 36 * s;
            const float slope = 1.18f;      // sideways for each step down
            Vector2 tip = new Vector2(corner, top), flat = new Vector2(corner - back, top), down = tip + new Vector2(slope, 1).normalized * back;
            List<Vector2> line = new List<Vector2> { new Vector2(0, top) };
            for (int i = 0; i <= 12; i++)
            {
                float u = i / 12f;
                line.Add((1 - u) * (1 - u) * flat + 2 * u * (1 - u) * tip + u * u * down);
            }
            line.Add(new Vector2(corner + slope * (H - top), H));
            Color high = new Color(0.02f, 0.035f, 0.06f, 0.42f), low = new Color(0.01f, 0.015f, 0.025f, 0.6f);
            GL.Begin(GL.QUADS);
            for (int i = 0; i + 1 < line.Count; i++)
            {
                Vector2 a = line[i], b = line[i + 1];
                V(new Vector2(edge + side * a.x, a.y), Color.Lerp(high, low, (a.y - top) / (H - top)), 1);
                V(new Vector2(edge + side * b.x, b.y), Color.Lerp(high, low, (b.y - top) / (H - top)), 1);
                V(new Vector2(edge + side * b.x, H), low, 1);
                V(new Vector2(edge + side * a.x, H), low, 1);
                // a soft edge of one pixel
                Vector2 along = (b - a).normalized, away = new Vector2(along.y, -along.x) * 1.2f;
                V(new Vector2(edge + side * a.x, a.y), Color.Lerp(high, low, (a.y - top) / (H - top)), 1);
                V(new Vector2(edge + side * b.x, b.y), Color.Lerp(high, low, (b.y - top) / (H - top)), 1);
                V(new Vector2(edge + side * (b.x + away.x), b.y + away.y), high, 0);
                V(new Vector2(edge + side * (a.x + away.x), a.y + away.y), high, 0);
            }
            GL.End();
        }

        void DrawRing(float x, float y, float frac)
        {
            float r = 69 * s, w = 3 * s;
            const float start = -120, sweep = 240;           // degrees, 0 = up, clockwise
            Color track = new Color(1, 1, 1, 0.3f);
            Disc(x, y, 1.1f * r, new Color(0, 0.01f, 0.03f, 0.45f));
            Strip(x, y, r, w, start, start + sweep, d => track);
            float f = Mathf.Clamp01(frac);
            if (f > 0.002f) Strip(x, y, r, w + s, start, start + sweep * f, d => Color.white);
            Tick(x, y, r, start, Color.white);
            Tick(x, y, r, start + sweep, f > 0.995f ? Color.white : track);
        }

        void Tick(float x, float y, float r, float deg, Color c)
        {
            Strip(x, y, r - 3.5f * s, 7 * s, deg - 1.2f, deg + 1.2f, d => c);
        }

        // The attitude globes of the ship and the booster: each is drawn into its own smooth picture first, then set beside the gauges.
        // The vehicle is in the middle. When it comes to the tower, the arms rise into the globe where they really are, and close.
        class Globe
        {
            public readonly ShipModel model = new ShipModel();
            public RenderTexture picture;
            public Vessel of;
            public Part tank;
            public readonly Part[] flaps = new Part[2];
            public readonly float[] folded = new float[2];
            public float open = 96;
            public bool ready, caught;
        }
        readonly Globe shipGlobe = new Globe(), boosterGlobe = new Globe();
        Material flat;
        Part arms;
        float armsSought;
        float wide;     // 0..1: the left panel has made room for the booster's globe
        const float GlobeRoom = 1.25f;      // the picture is this much larger than the globe

        void DrawGlobe(Globe g, Vessel v, bool booster, bool burning)
        {
            int size = Mathf.CeilToInt(2 * 69 * s * GlobeRoom);
            if (g.picture == null || g.picture.width != size)
            {
                if (g.picture != null) g.picture.Release();
                g.picture = new RenderTexture(size, size, 0, RenderTextureFormat.ARGB32) { antiAliasing = 8, hideFlags = HideFlags.HideAndDontSave };
                g.ready = false;
            }
            if (flat == null)
            {
                flat = new Material(mat) { hideFlags = HideFlags.HideAndDontSave };
                flat.SetInt("_SrcBlend", (int)BlendMode.One);
            }
            if (g.of != v || g.tank == null)
            {
                g.of = v;
                g.tank = v.parts.Find(p => p.partInfo != null && p.partInfo.name.EndsWith(booster ? "BOOSTER.CORE" : "SHIP.CORE"));
                g.flaps[0] = booster ? null : FindTagged(v, "flap_fwd_left");
                g.flaps[1] = booster ? null : FindTagged(v, "flap_aft_left");
                g.open = 96;
                g.caught = false;
            }
            if (g.tank == null) return;
            for (int i = 0; i < 2; i++)
            {
                ModuleControlSurface m = g.flaps[i] == null ? null : g.flaps[i].FindModuleImplementing<ModuleControlSurface>();
                float to = m == null || !m.deploy || float.IsNaN(m.deployAngle) ? 0 : m.deployAngle;
                g.folded[i] = Mathf.MoveTowards(g.folded[i], to, 40 * Time.unscaledDeltaTime);
            }
            Vector3 up = (v.CoMD - v.mainBody.position).normalized;
            Vector3 north = Vector3.ProjectOnPlane(v.mainBody.transform.up, up).normalized, east = Vector3.Cross(up, north);
            Func<Vector3, Vector3> map = d => new Vector3(Vector3.Dot(d, east), Vector3.Dot(d, up), Vector3.Dot(d, north));
            Vector3 way = map(v.srf_velocity);
            way.y = 0;
            Transform t = booster ? g.tank.transform : v.ReferenceTransform;     // the ship's heat shield is on the forward side

            ShipModel.Arms a = new ShipModel.Arms();
            if (arms == null && Time.unscaledTime > armsSought + 2)
            {
                armsSought = Time.unscaledTime;
                foreach (Vessel w in FlightGlobals.VesselsLoaded)
                    foreach (Part p in w.parts)
                        if (p.partInfo != null && (p.partInfo.name.StartsWith("SLE.SS.OLIT.MZ") || p.partInfo.name.StartsWith("PadB.Chopsticks"))) arms = p;
            }
            string pad;
            string[] spot = Pads.TryGetValue(booster ? "core" : "upper", out pad) ? pad.Split(';') : null;
            double lat, lng;
            if (arms != null && spot != null && spot.Length > 2 && spot[0] == "TOWER"
                && double.TryParse(spot[1], NumberStyles.Float, CultureInfo.InvariantCulture, out lat) && double.TryParse(spot[2], NumberStyles.Float, CultureInfo.InvariantCulture, out lng))
            {
                Vector3 middle = g.tank.transform.position + g.tank.transform.up * (booster ? -3.8f : 6.2f), root = arms.transform.position;
                Vector3 to = (Vector3)v.mainBody.GetWorldSurfacePosition(lat, lng, v.altitude) - root;
                a.there = (root - middle).magnitude < 400;
                a.root = map(root - middle) + Vector3.up * 4.6f;
                a.toward = map(to);
                g.open = Mathf.MoveTowards(g.open, Mathf.Clamp(FalconTools.TowerCatch.Opening(arms), 0, 96), 10 * Time.deltaTime);
                a.open = g.open;
            }
            g.caught = FalconTools.TowerCatch.Holds(v);
            g.model.booster = booster;
            g.model.BuildGlobe(map(t.up), map(-t.forward), way.magnitude > 5 ? way : Vector3.zero, g.folded[0], g.folded[1], burning ? 0.5f : 0, a, g.caught);

            RenderTexture globe = g.picture;
            ShipModel model = g.model;
            g.ready = true;
            RenderTexture before = RenderTexture.active;
            RenderTexture.active = globe;
            GL.PushMatrix();
            GL.LoadPixelMatrix(0, size, size, 0);
            GL.Clear(false, true, Color.clear);
            flat.SetPass(0);
            GL.Begin(GL.TRIANGLES);
            float k = 69 * s / ShipModel.Globe, mid = size / 2f;
            foreach (ShipModel.Face p in model.faces)
            {
                Corner(p.a, p.ca, mid, k);
                Corner(p.b, p.cb, mid, k);
                Corner(p.c, p.cc, mid, k);
            }
            GL.End();
            GL.PopMatrix();
            RenderTexture.active = before;
        }

        void ShowGlobe(Globe g, float x, float y, float alpha)
        {
            float half = 69 * s * GlobeRoom, k = 69 * s / ShipModel.Globe;
            GUI.color = new Color(1, 1, 1, alpha);
            GUI.DrawTexture(new Rect(x - half, y - half, 2 * half, 2 * half), g.picture);
            GUI.color = Color.white;
            Text(x + g.model.north.x * k, y - g.model.north.y * k - 11 * s, "N", 15, true, TextAnchor.MiddleCenter, 0, 0.85f);
        }

        static void Corner(Vector2 p, Color c, float mid, float k)
        {
            GL.Color(new Color(c.r * c.a, c.g * c.a, c.b * c.a, c.a));
            GL.Vertex3(mid + p.x * k, mid - p.y * k, 0);
        }

        // The first stage's engines, firing ones white: nine around the center engine, on Super Heavy rings of 20, 10 and 3.
        void DrawEngines(float x, float y, bool[] on)
        {
            Color off = new Color(0.36f, 0.36f, 0.36f);
            Strip(x, y, 59 * s, 1.2f * s, 0, 360, d => new Color(1, 1, 1, 0.22f));
            if (cluster >= 0)
            {
                Engines(x, y, 20, 49, 6.2f, off);
                Engines(x, y, 10, 31, 6.2f, off);
                Engines(x, y, 3, 11, 6.2f, off);
                return;
            }
            for (int i = 0; i < 9; i++)
            {
                Vector2 p = i == 8 ? new Vector2(x, y) : OnArc(x, y, 34 * s, 22.5f + i * 45f);
                Disc(p.x, p.y, 10.5f * s, on[i] ? Color.white : off);
            }
        }

        static bool BoosterBurns()
        {
            for (int i = 0; i < 3; i++) if (RaptorStart.Lit(3, i)) return true;
            return false;
        }

        // Starship: three sea level engines in the middle, three large vacuum engines around them
        void DrawShipEngines(float x, float y)
        {
            Color off = new Color(0.36f, 0.36f, 0.36f);
            Strip(x, y, 59 * s, 1.2f * s, 0, 360, d => new Color(1, 1, 1, 0.22f));
            for (int i = 0; i < 3; i++)
            {
                Vector2 v = OnArc(x, y, 31 * s, 60 + 120f * i), c = OnArc(x, y, 9.5f * s, 120f * i);
                Disc(v.x, v.y, 14.3f * s, i < shipVac ? Color.white : off);
                Disc(c.x, c.y, 5.8f * s, i < shipSea ? Color.white : off);
            }
        }

        void Engines(float x, float y, int count, float ring, float size, Color off)
        {
            for (int i = 0; i < count; i++)
            {
                Vector2 p = OnArc(x, y, ring * s, 360f * i / count);
                Disc(p.x, p.y, size * s, RaptorStart.Lit(count, i) ? Color.white : off);
            }
        }

        void RingText(float x, float y, string label, string value, string unit)
        {
            Text(x, y - 32 * s, label, 14, true, TextAnchor.MiddleCenter, 0, 0.8f);
            Text(x, y, value, 35, true, TextAnchor.MiddleCenter);
            Text(x, y + 29 * s, unit, 13, true, TextAnchor.MiddleCenter, 0, 0.8f);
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

        void V(Vector2 p, Color c, float a)
        {
            GL.Color(new Color(c.r, c.g, c.b, c.a * a * fade));
            GL.Vertex3(p.x, p.y, 0);
        }

        void Tri(Vector2 a, Vector2 b, Vector2 c, Color col)
        {
            GL.Color(new Color(col.r, col.g, col.b, col.a * fade));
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
            alpha *= fade;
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
