// Companion plugin for the kOS Falcon mission scripts. Talks to kOS through files in the archive:
//  - LaunchSiteExport: writes landing pad candidates to Ships/Script/falcon/launchsites.txt
//    (name;body;latitude;longitude;altitude per line): stock launch sites, Kerbal Konstructs sites such as
//    KSC Extended's Landing Zones (read by reflection, no KK dependency), and "Fun:" pads on KSC buildings.
//  - Webcast (Webcast.cs): SpaceX-style telemetry overlay driven by webcast.txt / events.txt.
using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using KSP.Localization;
using UnityEngine;

namespace FalconTools
{
    static class Files
    {
        public static string Dir { get { return Path.Combine(KSPUtil.ApplicationRootPath, "Ships/Script/falcon"); } }
    }

    [KSPAddon(KSPAddon.Startup.SpaceCentre, false)]
    public class LaunchSiteExport : MonoBehaviour
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        StringBuilder sb;
        int count;

        void Start()
        {
            Debug.Log("[FalconTools] launch site export in 5 s");
            Invoke("Export", 5f); // give Kerbal Konstructs time to place its statics
        }

        void Export()
        {
            sb = new StringBuilder();
            count = 0;
            CelestialBody home = FlightGlobals.GetHomeBody();
            try { ExportStock(home); } catch (Exception e) { Debug.LogWarning("[FalconTools] stock sites: " + e.Message); }
            try { ExportKerbalKonstructs(home); } catch (Exception e) { Debug.LogWarning("[FalconTools] Kerbal Konstructs sites: " + e.Message); }
            try { ExportLandingZones(home); } catch (Exception e) { Debug.LogWarning("[FalconTools] landing zones: " + e.Message); }
            try { ExportRoofs(home); } catch (Exception e) { Debug.LogWarning("[FalconTools] roofs: " + e.Message); }
            Directory.CreateDirectory(Files.Dir);
            File.WriteAllText(Path.Combine(Files.Dir, "launchsites.txt"), sb.ToString());
            Debug.Log("[FalconTools] wrote " + count + " launch sites to Ships/Script/falcon/launchsites.txt");
        }

        void Line(string name, CelestialBody body, double lat, double lon, double alt)
        {
            if (body == null || (lat == 0 && lon == 0)) return;
            sb.Append(name.Replace(";", ",").Replace("\n", " ")).Append(';').Append(body.bodyName).Append(';')
              .Append(lat.ToString("R", Inv)).Append(';').Append(lon.ToString("R", Inv)).Append(';')
              .Append(alt.ToString("R", Inv)).Append('\n');
            count++;
        }

        void LineAt(string name, CelestialBody body, Vector3 world)
        {
            Line(name, body, body.GetLatitude(world), body.GetLongitude(world), body.GetAltitude(world));
        }

        void ExportStock(CelestialBody home)
        {
            if (PSystemSetup.Instance == null) return;
            foreach (LaunchSite site in PSystemSetup.Instance.LaunchSites)
            {
                if (site == null || site.spawnPoints == null) continue;
                CelestialBody body = site.Body != null ? site.Body : home;
                string name = Localizer.Format(string.IsNullOrEmpty(site.launchSiteName) ? site.name : site.launchSiteName);
                foreach (LaunchSite.SpawnPoint sp in site.spawnPoints)
                {
                    Transform t = null;
                    try { t = sp.GetSpawnPointTransform(); } catch { }
                    if (t != null) LineAt(name, body, t.position);
                    else Line(name, body, sp.latitude, sp.longitude, sp.altitude);
                }
            }
        }

        // KerbalKonstructs.Core.LaunchSiteManager.allLaunchSites -> KKLaunchSite { LaunchSiteName, LaunchPadTransform,
        // refLat, refLon, refAlt, staticInstance { gameObject } }. Prefer the pad transform's real position.
        void ExportKerbalKonstructs(CelestialBody home)
        {
            Type mgr = null;
            foreach (AssemblyLoader.LoadedAssembly la in AssemblyLoader.loadedAssemblies)
                if (la.name == "KerbalKonstructs") mgr = la.assembly.GetType("KerbalKonstructs.Core.LaunchSiteManager");
            if (mgr == null) return;
            IEnumerable sites = Member(mgr, null, "allLaunchSites") as IEnumerable ?? Member(mgr, null, "AllLaunchSites") as IEnumerable;
            if (sites == null) return;
            foreach (object site in sites)
            {
                if (site == null) continue;
                Type st = site.GetType();
                string name = Member(st, site, "LaunchSiteName") as string;
                if (string.IsNullOrEmpty(name)) continue;
                Transform pad = null;
                object inst = Member(st, site, "staticInstance");
                string padName = Member(st, site, "LaunchPadTransform") as string;
                GameObject go = inst != null ? Member(inst.GetType(), inst, "gameObject") as GameObject : null;
                if (go != null && !string.IsNullOrEmpty(padName))
                    foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
                        if (t.name == padName) { pad = t; break; }
                if (pad != null) LineAt(name, home, pad.position);
                else Line(name, home, Convert.ToDouble(Member(st, site, "refLat")),
                          Convert.ToDouble(Member(st, site, "refLon")), Convert.ToDouble(Member(st, site, "refAlt")));
            }
        }

        // Landing zones that are only scenery: KSC Extended registers "Landing Zone 1" as a launch site, but not the second
        // pad next to it. KerbalKonstructs.Core.StaticDatabase.allStaticInstances -> StaticInstance { model.title,
        // launchSite, CelestialBody, gameObject }.
        void ExportLandingZones(CelestialBody home)
        {
            Type db = null;
            foreach (AssemblyLoader.LoadedAssembly la in AssemblyLoader.loadedAssemblies)
                if (la.name == "KerbalKonstructs") db = la.assembly.GetType("KerbalKonstructs.Core.StaticDatabase");
            IEnumerable all = db != null ? Member(db, null, "allStaticInstances") as IEnumerable : null;
            if (all == null) return;
            foreach (object inst in all)
            {
                if (inst == null || Member(inst.GetType(), inst, "launchSite") != null) continue;
                object model = Member(inst.GetType(), inst, "model");
                string title = model != null ? Member(model.GetType(), model, "title") as string : null;
                GameObject go = Member(inst.GetType(), inst, "gameObject") as GameObject;
                if (title == null || go == null) continue;
                if (Member(inst.GetType(), inst, "CelestialBody") as CelestialBody != home) continue;
                // The barge that DroneShip.cfg puts in the sea: its deck is 1.05 m above the model's origin.
                if (title.Contains("Droneship") && Member(inst.GetType(), inst, "Group") as string == "FalconDroneship")
                {
                    LineAt("Droneship", home, go.transform.position + 1.05f * (Vector3)(go.transform.position - home.position).normalized);
                    continue;
                }
                if (!title.Contains("Landing Zone")) continue;
                string name = title;
                for (int n = 2; ("\n" + sb).Contains("\n" + name + ";"); n++) name = title + " (" + n + ")";
                foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
                    if (t.name == "LaunchTransform") { LineAt(name, home, t.position); break; }
            }
        }

        static object Member(Type t, object o, string name)
        {
            const BindingFlags f = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
            FieldInfo fi = t.GetField(name, f);
            if (fi != null) return fi.GetValue(o);
            PropertyInfo pi = t.GetProperty(name, f);
            return pi != null ? pi.GetValue(o, null) : null;
        }

        // "Fun" landing pads on KSC buildings: the top surface above each building's centre, found by a raycast
        // straight down from 500 m above it.
        static string FunName(string facility)
        {
            string f = facility.ToLowerInvariant();
            if (f.Contains("vehicleassembly") || f == "vab") return "VAB roof";
            if (f.Contains("spaceplane") || f == "sph") return "SPH roof";
            if (f.Contains("runway")) return "Runway";
            if (f.Contains("launchpad")) return "Launch pad";
            if (f.Contains("trackingstation")) return "Tracking Station";
            if (f.Contains("administration")) return "Admin roof";
            if (f.Contains("missioncontrol")) return "Mission Control roof";
            if (f.Contains("astronaut")) return "Astronaut Complex roof";
            if (f.Contains("research")) return "R&D roof";
            return null;
        }

        void Helipad(CelestialBody home, string name, double lat, double lon)
        {
            RaycastHit hit;
            Vector3 from = home.GetWorldSurfacePosition(lat, lon, 500);
            if (!Physics.Raycast(from, (home.position - from).normalized, out hit, 480f, ~0, QueryTriggerInteraction.Ignore)) return;
            double alt = home.GetAltitude(hit.point);
            if (alt < 130) return;   // no VAB roof here (other KSC layout)
            Line(name, home, lat, lon, alt);
            // How flat the roof is around it: heights on a grid 4 m apart, for the log.
            StringBuilder grid = new StringBuilder();
            for (int n = 3; n >= -3; n--)
            {
                for (int e = -5; e <= 5; e++)
                {
                    Vector3 p = home.GetWorldSurfacePosition(lat + n * 4 / 10472.0, lon + e * 4 / 10472.0, 500);
                    grid.Append(Physics.Raycast(p, (home.position - p).normalized, out hit, 480f, ~0, QueryTriggerInteraction.Ignore)
                        ? (home.GetAltitude(hit.point) - alt).ToString("F1") + " " : "- ");
                }
                grid.Append("| ");
            }
            Debug.Log("[FalconTools] " + name + " roof heights, north to south: " + grid);
        }

        void ExportRoofs(CelestialBody home)
        {
            StringBuilder seen = new StringBuilder();
            foreach (SpaceCenterBuilding b in FindObjectsOfType<SpaceCenterBuilding>())
            {
                seen.Append(b.facilityName).Append(", ");
                string label = FunName(b.facilityName ?? "");
                if (label == null || sb.ToString().Contains("Fun: " + label + ";")) continue;
                Bounds bounds = new Bounds(b.transform.position, Vector3.zero);
                bool any = false;
                if (b.buildingRenderers != null)
                    foreach (MeshRenderer r in b.buildingRenderers)
                        if (r != null) { if (any) bounds.Encapsulate(r.bounds); else bounds = r.bounds; any = true; }
                Vector3 up = (bounds.center - home.position).normalized;
                RaycastHit hit;
                if (Physics.Raycast(bounds.center + up * 500f, -up, out hit, 1000f, ~0, QueryTriggerInteraction.Ignore))
                    LineAt("Fun: " + label, home, hit.point);
            }
            // The two helipads on the VAB roof, height measured from above.
            Helipad(home, "Fun: VAB helipad East", -0.0967980, -74.6173909);
            Helipad(home, "Fun: VAB helipad West", -0.0967779, -74.6200865);
            Debug.Log("[FalconTools] KSC buildings: " + seen);
        }
    }
}
