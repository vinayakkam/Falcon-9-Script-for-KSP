// MechJeb as a helper for the kOS Falcon mission (reflection only, no MechJeb reference needed). MechJeb never flies:
// it only provides its drag-aware landing prediction as a second impact estimate next to Trajectories.
//
// kOS writes Ships/Script/falcon/mjcmd_<tag>.txt containing "predict" (or "stop"). For the vessel carrying the kOS
// name tag <tag>, MechJeb's landing predictor (reentry simulation with drag) is switched on and its result written
// to mjpred_<tag>.txt as "<outcome>;<latitude>;<longitude>;<age s>", or "nomechjeb" when MechJeb is not installed.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace FalconTools
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class MechJebBridge : MonoBehaviour
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        static MethodInfo getMasterMechJeb;
        static bool searched;
        readonly HashSet<object> registered = new HashSet<object>();

        void Start()
        {
            InvokeRepeating("Poll", 0.5f, 0.25f);
        }

        static MethodInfo GetMasterMechJeb()
        {
            if (!searched)
            {
                searched = true;
                foreach (AssemblyLoader.LoadedAssembly la in AssemblyLoader.loadedAssemblies)
                {
                    Type t = la.assembly.GetType("MuMech.VesselExtensions");
                    if (t != null) getMasterMechJeb = t.GetMethod("GetMasterMechJeb", Any);
                }
            }
            return getMasterMechJeb;
        }

        static object Member(object o, params string[] names)
        {
            if (o == null) return null;
            foreach (string name in names)
                for (Type t = o.GetType(); t != null; t = t.BaseType)
                {
                    FieldInfo f = t.GetField(name, Any);
                    if (f != null) return f.GetValue(o);
                    PropertyInfo p = t.GetProperty(name, Any);
                    if (p != null && p.GetIndexParameters().Length == 0) return p.GetValue(o, null);
                }
            return null;
        }

        static object Call(object o, string name, params object[] args)
        {
            if (o == null) return null;
            foreach (MethodInfo m in o.GetType().GetMethods(Any))
                if (m.Name == name && m.GetParameters().Length == args.Length) return m.Invoke(o, args);
            return null;
        }

        void Poll()
        {
            if (!Directory.Exists(Files.Dir)) return;
            foreach (string path in Directory.GetFiles(Files.Dir, "mjcmd_*.txt"))
            {
                string tag = Path.GetFileNameWithoutExtension(path).Substring("mjcmd_".Length);
                string outPath = Path.Combine(Files.Dir, "mjpred_" + tag + ".txt");
                try
                {
                    string cmd = File.ReadAllText(path).Trim();
                    if (GetMasterMechJeb() == null) { File.WriteAllText(outPath, "nomechjeb"); continue; }
                    Vessel v = Webcast.FindTagged(tag);
                    if (v == null) continue;
                    object core = GetMasterMechJeb().Invoke(null, new object[] { v });
                    object pred = Call(core, "GetComputerModule", "MechJebModuleLandingPredictions");
                    if (pred == null) { File.WriteAllText(outPath, "nopredictor"); continue; }
                    object users = Member(pred, "Users", "users");
                    if (cmd == "stop")
                    {
                        if (registered.Remove(pred)) Call(users, "Remove", this);
                        continue;
                    }
                    if (registered.Add(pred)) Call(users, "Add", this);

                    object result = Member(pred, "Result", "result");
                    if (result == null) { File.WriteAllText(outPath, "pending"); continue; }
                    object end = Member(result, "EndPosition", "endPosition");
                    double lat = Convert.ToDouble(Member(end, "Latitude", "latitude"));
                    double lon = Convert.ToDouble(Member(end, "Longitude", "longitude"));
                    double endUT = Convert.ToDouble(Member(result, "EndUT", "endUT"));
                    string outcome = Convert.ToString(Member(result, "Outcome", "outcome"));
                    File.WriteAllText(outPath, outcome + ";" + lat.ToString("R", CultureInfo.InvariantCulture) + ";"
                        + lon.ToString("R", CultureInfo.InvariantCulture) + ";"
                        + (endUT - Planetarium.GetUniversalTime()).ToString("F1", CultureInfo.InvariantCulture));
                }
                catch (Exception e)
                {
                    File.WriteAllText(outPath, "error;" + e.Message.Replace(";", ","));
                }
            }
        }
    }
}
