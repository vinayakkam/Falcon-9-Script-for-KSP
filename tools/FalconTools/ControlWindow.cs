// Runs the launch control window (tools/LaunchControl), a program of its own beside KSP that screen sharing doesn't show,
// and gives it the state of the countdown and live data of every stage four times a second (control.txt).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Debug = UnityEngine.Debug;

namespace FalconTools
{
    static class ControlWindow
    {
        static Process window;
        static double startedFor;     // liftoff time of the flight it was last started for
        static int starts;
        static readonly Dictionary<string, Part> Tanks = new Dictionary<string, Part>();

        static string DataFile { get { return Path.Combine(Files.Dir, "control.txt"); } }

        public static bool Running
        {
            get
            {
                try { return window != null && !window.HasExited; }
                catch (InvalidOperationException) { return false; }
            }
        }

        // flight: any number that stays the same during one flight
        public static void Open(double flight)
        {
            if (flight != startedFor) { startedFor = flight; starts = 0; Tanks.Clear(); }
            if (Running || starts >= 2) return;   // closed by the player, or it doesn't work here
            starts++;
            string exe = Path.GetFullPath(Path.Combine(KSPUtil.ApplicationRootPath, "GameData/FalconTools/LaunchControl/LaunchControl.exe"));
            if (!File.Exists(exe)) { starts = 2; return; }
            try
            {
                window = Process.Start(new ProcessStartInfo(exe, "\"" + Path.GetFullPath(Files.Dir).TrimEnd('\\', '/') + "\" " + Process.GetCurrentProcess().Id) { UseShellExecute = false });
                Debug.Log("[FalconTools] launch control window opened");
            }
            catch (Exception e) { starts = 2; Debug.LogWarning("[FalconTools] launch control window: " + e.Message); }
        }

        public static void Close()
        {
            Tanks.Clear();
            try { if (File.Exists(DataFile)) File.Delete(DataFile); } catch (IOException) { }
        }

        // In flight the player can close the window for good, during the countdown it is needed.
        public static void InFlight() { if (!Running) starts = 2; }

        public static void Write(double clock, double hold, double holdAt, bool holdSet, bool final, List<string[]> stations)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("clock=").Append(N(clock)).Append("\nhold=").Append(N(hold)).Append("\nholdat=").Append(N(holdAt))
              .Append("\nholdset=").Append(holdSet ? 1 : 0).Append("\nfinal=").Append(final ? 1 : 0).Append('\n');
            foreach (string[] st in stations) sb.Append("station=").Append(string.Join(";", st)).Append('\n');
            List<Vessel> done = new List<Vessel>();
            foreach (string tag in new[] { "upper", "core", "side1", "side2" })
            {
                Vessel v = Webcast.FindTagged(tag);
                if (v == null || done.Contains(v)) continue;
                done.Add(v);
                bool whole = tag == "upper" && Webcast.FindTagged(v, "core") != null;
                string label = whole ? "ROCKET" : tag == "upper" ? "STAGE 2" : tag == "core" ? (Webcast.IsHeavy ? "CORE" : "BOOSTER")
                    : tag == "side1" ? "BSTR 1" : "BSTR 2";
                // before the separation the propellant is that of the first stage, which is the one being used
                Craft(sb, v, tag, label, whole ? "core" : tag);
            }
            sb.Append("end");
            try { File.WriteAllText(DataFile, sb.ToString()); } catch (IOException) { }
        }

        static void Craft(StringBuilder sb, Vessel v, string tag, string label, string tankOf)
        {
            double thrust = 0, charge = 0, room = 0;
            foreach (Part p in v.parts)
            {
                foreach (PartModule m in p.Modules)
                {
                    ModuleEngines e = m as ModuleEngines;
                    if (e != null && e.EngineIgnited) thrust += e.finalThrust;
                }
                PartResource ec = p.Resources.Get("ElectricCharge");
                if (ec != null) { charge += ec.amount; room += ec.maxAmount; }
            }
            double mass = v.GetTotalMass(), weight = mass * v.mainBody.GeeASL * PhysicsGlobals.GravitationalAcceleration;
            double distance = double.NaN;
            string spec;
            if (tag != "upper" && Webcast.Pads.TryGetValue(tag, out spec))
            {
                string[] q = spec.Split(';');
                double la, lo, al;
                if (q.Length > 3 && P(q[1], out la) && P(q[2], out lo) && P(q[3], out al))
                {
                    Vector3d pad = v.mainBody.GetWorldSurfacePosition(la, lo, al), to = pad - (Vector3d)v.CoM;
                    distance = Vector3d.Exclude(v.upAxis, to).magnitude;
                }
            }
            double[] values =
            {
                v.altitude, v.srfSpeed, v.verticalSpeed, v.geeForce, v.dynamicPressurekPa, thrust > 0.1 ? v.ctrlState.mainThrottle * 100 : 0,
                thrust, weight > 0 ? thrust / weight : double.NaN, Propellant(v, tankOf), room > 0 ? 100 * charge / room : double.NaN,
                mass, Vector3d.Angle(v.ReferenceTransform.up, v.upAxis), distance, v.orbit.ApA, v.orbit.PeA > -v.mainBody.Radius * 0.99 ? v.orbit.PeA : double.NaN,
            };
            sb.Append("craft=").Append(tag).Append(';').Append(label);
            foreach (double x in values) sb.Append(';').Append(double.IsNaN(x) || double.IsInfinity(x) ? "" : N(x));
            sb.Append('\n');
        }

        // The computer with the name tag sits on the stage's tank.
        static double Propellant(Vessel v, string tag)
        {
            Part tank;
            if (!Tanks.TryGetValue(tag, out tank) || tank == null)
            {
                Part cpu = Webcast.FindTagged(v, tag);
                tank = cpu != null ? cpu.parent : null;
                if (tank == null) return double.NaN;
                Tanks[tag] = tank;
            }
            double have = 0, room = 0;
            foreach (PartResource r in tank.Resources)
                if (r.info.density > 0 && r.resourceName != "MonoPropellant") { have += r.amount * r.info.density; room += r.maxAmount * r.info.density; }
            return room > 0 ? 100 * have / room : double.NaN;
        }

        static bool P(string s, out double v) { return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v); }

        static string N(double v) { return v.ToString("0.###", CultureInfo.InvariantCulture); }
    }
}
