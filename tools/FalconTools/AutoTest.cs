// Automated test launches for the Falcon mission (development aid).
//
// Put Ships/Script/falcon/autotest.txt (key=value lines) in place and start KSP:
//   save=default   craft=Jaguar 9   site=LaunchPad
//   crew=Jebediah Kerman   puts a Kerbal in the first seat
//   plus mission settings for the kOS setup window, e.g. coreMode=KSC pad, corePad=Landing Zone 1, reserve=30, orbit=100
// At the main menu the save is loaded; in the Space Center the craft is launched from that site. The file is then
// renamed to autotest.active, which the kOS setup window reads to fill in the settings and press LAUNCH by itself.
// Several tests in one KSP session: during a flight, write one of these words to Ships/Script/falcon/autotest.cmd:
//   next              load the save again and go to the Space Center, where a new autotest.txt is picked up
//   shot <file.png>   screenshot to that path
//   lose <tag>        blow up the control unit of that booster (core, side1, side2) to test the lost-booster handling
//   sound <file.wav>  record the game sound (SoundRecorder.cs), "sound stop" ends it
//   soot              toggle the soot of every booster part
//   cam <distance> <pitch> <heading>  place the camera (metres, degrees)
//   quit              close KSP
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace FalconTools
{
    static class AutoTestConfig
    {
        public static string Path { get { return System.IO.Path.Combine(Files.Dir, "autotest.txt"); } }

        public static Dictionary<string, string> Read()
        {
            Dictionary<string, string> kv = new Dictionary<string, string>();
            if (!File.Exists(Path)) return null;
            foreach (string line in File.ReadAllLines(Path))
            {
                int i = line.IndexOf('=');
                if (i > 0) kv[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
            }
            return kv;
        }

        public static string Get(Dictionary<string, string> kv, string k, string d)
        {
            string v;
            return kv.TryGetValue(k, out v) && v.Length > 0 ? v : d;
        }
    }

    [KSPAddon(KSPAddon.Startup.MainMenu, false)]
    public class AutoTestLoad : MonoBehaviour
    {
        void Start()
        {
            Invoke("Load", 0.3f);
        }

        void Load()
        {
            Dictionary<string, string> kv = AutoTestConfig.Read();
            if (kv == null) return;
            string state = AutoTestConfig.Get(kv, "resume", "");
            if (state.Length > 0)      // fly on from a quicksave instead of launching
            {
                File.Delete(AutoTestConfig.Path);
                Resume(AutoTestConfig.Get(kv, "save", "default"), state);
                return;
            }
            LoadSave(AutoTestConfig.Get(kv, "save", "default"));
        }

        public static void Resume(string save, string state)
        {
            Game game = GamePersistence.LoadGame(state, save, true, false);
            if (game == null || game.flightState == null) { Debug.LogWarning("[FalconTools] autotest: cannot load " + save + "/" + state); return; }
            Debug.Log("[FalconTools] autotest: flying on from " + save + "/" + state);
            HighLogic.CurrentGame = game;
            HighLogic.SaveFolder = save;
            FlightDriver.StartAndFocusVessel(game, game.flightState.activeVesselIdx);
        }

        public static void LoadSave(string save)
        {
            Game game = GamePersistence.LoadGame("persistent", save, true, false);
            if (game == null) { Debug.LogWarning("[FalconTools] autotest: cannot load save " + save); return; }
            Debug.Log("[FalconTools] autotest: loading save " + save);
            HighLogic.CurrentGame = game;
            HighLogic.SaveFolder = save;
            game.Start();
        }
    }

    [KSPAddon(KSPAddon.Startup.SpaceCentre, false)]
    public class AutoTestLaunch : MonoBehaviour
    {
        void Start()
        {
            InvokeRepeating("Check", 8f, 2f); // after the launch site export
        }

        void Check()
        {
            if (!File.Exists(AutoTestConfig.Path)) return;
            CancelInvoke("Check");
            Launch();
        }

        void Launch()
        {
            Dictionary<string, string> kv = AutoTestConfig.Read();
            if (kv == null) return;
            string state = AutoTestConfig.Get(kv, "resume", "");
            if (state.Length > 0)
            {
                File.Delete(AutoTestConfig.Path);
                AutoTestLoad.Resume(HighLogic.SaveFolder, state);
                return;
            }
            string craft = System.IO.Path.Combine(KSPUtil.ApplicationRootPath,
                "saves/" + HighLogic.SaveFolder + "/Ships/VAB/" + AutoTestConfig.Get(kv, "craft", "Jaguar 9") + ".craft");
            if (!File.Exists(craft)) { Debug.LogWarning("[FalconTools] autotest: no craft " + craft); return; }
            string active = System.IO.Path.Combine(Files.Dir, "autotest.active");
            if (File.Exists(active)) File.Delete(active);
            File.Move(AutoTestConfig.Path, active);
            ConfigNode node = ConfigNode.Load(craft);
            VesselCrewManifest manifest = VesselCrewManifest.FromConfigNode(node);
            ProtoCrewMember pilot = HighLogic.CurrentGame.CrewRoster[AutoTestConfig.Get(kv, "crew", "")];
            PartCrewManifest seat = pilot != null ? manifest.PartManifests.Find(p => p.PartInfo != null && p.PartInfo.partPrefab.CrewCapacity > 0) : null;
            if (seat != null) seat.AddCrewToSeat(pilot, 0);
            string flag = node.GetValue("missionFlag");
            if (string.IsNullOrEmpty(flag)) flag = HighLogic.CurrentGame.flagURL;
            Debug.Log("[FalconTools] autotest: launching " + craft);
            FlightDriver.StartWithNewLaunch(craft, flag, AutoTestConfig.Get(kv, "site", "LaunchPad"), manifest);
        }
    }

    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class AutoTestCommands : MonoBehaviour
    {
        void Start()
        {
            InvokeRepeating("Check", 1f, 1f);
        }

        void OnDestroy() { SoundRecorder.End(); }

        void Check()
        {
            SoundRecorder.Attach();
            string path = System.IO.Path.Combine(Files.Dir, "autotest.cmd");
            if (!File.Exists(path)) return;
            string cmd = File.ReadAllText(path).Trim();
            File.Delete(path);
            Debug.Log("[FalconTools] autotest command: " + cmd);
            if (cmd == "next") AutoTestLoad.LoadSave(HighLogic.SaveFolder);
            else if (cmd == "quit") Application.Quit();
            else if (cmd == "save") GamePersistence.SaveGame(HighLogic.CurrentGame.Updated(), "quicksave", HighLogic.SaveFolder, SaveMode.OVERWRITE);
            else if (cmd.StartsWith("frost "))      // brightness and scattered light, to tune it on the pad
            {
                string[] w = cmd.Split(' ');
                System.Globalization.CultureInfo inv = System.Globalization.CultureInfo.InvariantCulture;
                float b = float.Parse(w[1], inv);
                PadVents.White = new Color(b, b * 1.02f, b * 1.05f);
                if (w.Length > 2) PadVents.Scatter = float.Parse(w[2], inv);
            }
            else if (cmd == "resume") AutoTestLoad.Resume(HighLogic.SaveFolder, "quicksave");
            else if (cmd.StartsWith("lose "))
            {
                Vessel v = Webcast.FindTagged(cmd.Substring(5).Trim());
                Part top = v != null ? v.parts.Find(p => p.FindModuleImplementing<ModuleCommand>() != null) : null;
                if (top != null) top.explode();
            }
            else if (cmd == "sound stop") SoundRecorder.End();
            else if (cmd.StartsWith("sound ")) SoundRecorder.Begin(cmd.Substring(6).Trim());
            else if (cmd.StartsWith("shot ")) ScreenCapture.CaptureScreenshot(cmd.Substring(5).Trim());
            else if (cmd.StartsWith("globe "))      // globe ship|booster <file> [catch]
            {
                bool booster = cmd.StartsWith("globe booster");
                string tank = booster ? "BOOSTER.CORE" : "SHIP.CORE";
                Vessel of = FlightGlobals.VesselsLoaded.Find(x => x.parts.Exists(p => p.partInfo.name.EndsWith(tank)));
                string to = cmd.Substring(booster ? 14 : 11).Trim();
                bool pretend = to.EndsWith(" catch");
                if (of != null) AttitudeGlobe.Save(of, booster, pretend ? to.Substring(0, to.Length - 6) : to, pretend);
            }
            else if (cmd == "soot")
            {
                foreach (Part p in FlightGlobals.ActiveVessel.parts)
                    foreach (PartModule m in p.Modules)
                        if (m.moduleName == "ModuleTundraSoot")
                            m.Actions["ToggleSootyAction"].Invoke(new KSPActionParam(KSPActionGroup.None, KSPActionType.Toggle));
            }
            else if (cmd.StartsWith("cam "))
            {
                string[] v = cmd.Substring(4).Split(' ');
                System.Globalization.CultureInfo c = System.Globalization.CultureInfo.InvariantCulture;
                FlightCamera cam = FlightCamera.fetch;
                cam.SetDistance(float.Parse(v[0], c));
                cam.camPitch = float.Parse(v[1], c) * Mathf.Deg2Rad;
                cam.camHdg = float.Parse(v[2], c) * Mathf.Deg2Rad;
            }
        }
    }
}
