# Falcon Mission (kOS)

Falcon 9 / Falcon Heavy style missions for KSP 1.12 with [kOS](https://github.com/KSP-KOS/KOS) and [Tundra Exploration](https://github.com/TundraMods/TundraExploration)'s Ghidorah rockets: a mission setup window, T-15 countdown, ascent, staging, second stage to orbit, booster recovery (droneship, ocean landing or return to a landing pad), satellite deployment and second stage deorbit, and a SpaceX-webcast-style telemetry overlay.

## Screenshots
Both side boosters of a Jaguar Heavy standing on their landing zones:

![Both side boosters landed](docs/screenshots/heavy-side-boosters-landed.jpg)

Two Jaguar Heavy side boosters in the webcast, with a camera at each landing zone:

![Both side boosters on their landing zones, seen by the landing zone cameras](docs/screenshots/heavy-side-boosters-cameras.jpg)

Center core of a Jaguar Heavy on the droneship, with the deck camera's view at the top right:

![Heavy core on the droneship](docs/screenshots/heavy-core-droneship.jpg)

Jaguar 9 booster on its landing pad:

![Booster on the landing pad](docs/screenshots/booster-landed.jpg)

Jaguar 9 booster on the VAB roof helipad:

![Booster on the VAB roof](docs/screenshots/vab-roof-landing.jpg)

Jaguar 9 booster on the droneship, 3 km off the KSC coast:

![Booster on the droneship](docs/screenshots/droneship-landing.jpg)

The communications satellite on station in a 100 km orbit:

![Satellite with its solar wings open](docs/screenshots/satellite-deployed.jpg)

## Requirements
- kOS, Tundra Exploration and its dependencies (Kerbal Reusability Expansion, B9PartSwitch, ModuleManager, SmokeScreen, KSPCommunityPartModules, Harmony 2). Waterfall recommended.
- [HullcamVDS Continued](https://github.com/linuxgurugamer/HullcamVDSContinued) for the onboard cameras on all crafts.
- Optional: [KSC Extended](https://github.com/JadeOfMaar/KSC_Extended) for Landing Zone pads, [Kerbal Konstructs](https://github.com/KSP-RO/Kerbal-Konstructs) with Tundra Space Center for the droneship, [Trajectories](https://github.com/linuxgurugamer/KSPTrajectories) for drag-aware impact prediction, [RocketFailure](https://github.com/vinayakkam/tipover-mod) for the booster tip-over test.
- `FalconTools` plugin (this repo): telemetry overlay, landing pad coordinates.

## Install
| From | To |
|---|---|
| `Script/*` | `<KSP>/Ships/Script/` (kOS archive `0:/`) |
| `GameData/FalconTools/StrongParts.cfg` | `<KSP>/GameData/FalconTools/` (ModuleManager patch: Ghidorah parts survive the second stage exhaust, landing legs are stronger, tanks carry 2000 units of battery so long coasts do not run flat; delete it for the original limits) |
| `GameData/FalconTools/DroneShip.cfg` | `<KSP>/GameData/FalconTools/` (Kerbal Konstructs places Tundra Space Center's barge at a fixed spot in the sea; change its latitude/longitude here to move it) |
| `GameData/FalconTools/Skins/`, `GameData/FalconTools/Flags/` | `<KSP>/GameData/FalconTools/` (the Jaguar skin and mission flag) |
| `craft/*.craft` | `<KSP>/saves/<save>/Ships/VAB/` |
| `tools/FalconTools/bin/Release/FalconTools.dll` | `<KSP>/GameData/FalconTools/Plugins/` |

Build the plugin: `dotnet build -c Release -p:KSPDIR="<KSP install>"` in `tools/FalconTools`.

## Flying
Load one of these in the VAB and launch. Do not press Space; the script stages.

| Craft | Payload |
|---|---|
| **Jaguar 9** | none |
| **Jaguar Heavy** | none |
| **Jaguar 9 ComSat** | one communications satellite of 19 parts: ion engine, propulsion module, payload module with a pointing dish, 2 m relay dish, two 7 m solar wings, two folding antennas, magnetometer boom, gold foil tanks, radiators, batteries, sensors and lights |
| **Jaguar Heavy ComSat** | two of these satellites stacked, the relay dish on the upper one |

The boosters carry the Jaguar skin: JAGUAR down the side of the tank and the full name on the interstage. Tundra's soot shader draws it, so *Booster soot* in the setup window and *Toggle Soot* in a part's right-click menu darken it together with the paint. `tools/make_skins.py` draws the textures. Give it your own logo (dark on a transparent background) and it also goes on the top of the tanks, the interstage and the flag: `python make_skins.py <KSP>/GameData/FalconTools logo.png`. Only the Jaguar crafts point to these textures; Tundra's own files and every other ship stay unchanged.

The setup window opens on the pad:
- **Orbit**: target circular orbit (>= 71 km).
- **Booster recovery**: fuel kept for landing (Ocean ~10-15 %, RTLS ~25-35 %); per booster *Droneship* (fly back to the barge 3 km off the KSC coast), *Ocean*, *KSC pad* (RTLS to a pad) or *Expend*. Pads: KSC Extended Landing Zones plus "Fun:" pads on KSC buildings (the two VAB helipads, VAB roof, SPH roof, Runway, Launch pad, Tracking Station, Admin roof) exported by FalconTools; when the booster turns sooty; RocketFailure tip test after ocean splashdown.
- **Payload** (ComSat crafts): deorbit the second stage after the deployment, on by default.
- **Display**: camera follows the booster after separation (and returns to the upper stage 5 s after the landing; on a Heavy, once both side boosters are down), extra camera views, text size, webcast mode (hides the KSP interface like F2; press F2 to bring it back).

LAUNCH starts the countdown. Engines light at T-3, the erector releases at T-0. If the thrust is below 1.15 times the weight at T-0, the engines shut down and the launch is scrubbed. The FalconTools overlay shows Stage 1 speed/altitude gauges (Stage 2 on the right after separation), the mission clock under a curved timeline that scrolls in real time (startup, liftoff, Max-Q, [BECO], MECO, stage sep, [boostback], SES-1, fairing, entry burn, landing burn, landing, SECO) and a caption for each event. Up to three small live camera views on the right show the stages that the main view is not following. A small kOS control window shows the phase, recent events and an ABORT button; Backspace (the Abort action group) also aborts.

While the mission runs, FalconTools locks player staging from liftoff until the webcast ends, so Space cannot fire a stage behind the script (the script stages through part events, which the lock does not block). The overlay animates: gauges and readouts ease to new values, the next timeline event pulses, captions fade and slide in, the Stage 2 block slides in at separation, and an octaweb shows which engines are firing (9, 3 or 1), glowing with throttle.

## Flight profile
- Ascent: gravity turn pitch = 90 - 90 (alt / 45 km)^0.6, throttle 75 % above 0.25 atm dynamic pressure. Heavy: steeper (60 km instead of 45 km), center core at 40 % until the side boosters are clear. The side engines shut down before the release, and FalconTools pushes both boosters straight outwards.
- Satellites: once the boosters are down and the orbit is reached, the second stage points along its flight path and releases the satellites one by one, topmost first. Each satellite has its own kOS core: it holds the direction it was released in, opens its wings, antennas and boom from 20 s on, and only 50 s after the release turns its dish slowly to Kerbin. The second stage backs away on its RCS thrusters (they are off for the 20 s around a release, and also settle the propellant before the second ignition), waits until the nearest satellite is 150 m off (90 s at most) and burns until its periapsis is 20 km, so it burns up in the atmosphere. The last shot is the satellite.
- MECO when the booster tank reaches the reserve, then stage separation. Tundra's decoupler only gives about 1 m/s, so FalconTools pushes the stages apart at 8 m/s until 40 m of gap has opened. The second stage lights at a gap of 14 m.
- Second stage: burns until the apoapsis is at the target (SECO-1), coasts, then circularizes there (SES-2, SECO). Fairing above 55 km.
- Heavy: target orbit 200 km by default (kept apart from the Falcon 9 setting). The side boosters land on Landing Zones 2 and 1; the core is expended by default: it then flies without landing legs and grid fins (FalconTools takes them off during the countdown) and is not shown after separation. *Droneship* works for the core as well; *KSC pad* (the small pad next to them) is experimental for it. A core that returns shuts down early, when it has just enough fuel left to fly back plus a reserve. The main view follows a side booster until both stand, then a returning core, then the second stage; the others are in the small views.
- Booster: flip, [boostback on 3 engines until the predicted impact is on the pad], grid fins, entry burn on 3 engines from 32.5 km when the booster peaked above 45 km and is faster than 600 m/s (ends when the predicted landing point is back at the pad, or at 500 m/s; a flight that skips it drops it from the timeline), landing burn.
- Range trim: turning engine first after the boostback costs 0.5 to 2 km of range, different on every flight. The boostback therefore aims well past the pad, and once the booster has settled (about 21 km) a short burn pulls the predicted landing point back to 250 m past it and takes out the error to the side. Falling short cannot be corrected: tilting to stretch the glide only brakes more.
- Landing burn: it starts as late as is safe, at about 3 to 4 km (about 7 km for the faster core of a Heavy). Three engines slow the booster to 40 m/s at about 200 m, the center engine does the final stop (the three come back if one is not enough). If the booster is not over the pad yet, it stops at about 50 m, moves over (up to 25 m/s when far away), stops there and then goes down. Its tilt is limited to 8 deg near the ground and 3 deg below 20 m; below 8 m it is locked vertical and touches down at 1 m/s. The thrust then fades out over 2 s so all legs settle together. While falling, the booster aims past the pad (220 m high up, 90 m at the end; the core of a Heavy 100 m more), because the burn can always fall a bit shorter but hardly fly further. Legs at 1 km.
- Stage separation is shown by a camera inside the interstage: it switches on about 10 s before MECO and looks up at the second stage while the nozzle slides out, the gap opens and the engine lights (SES-1). It needs no part on the craft and closes 8 s after SES-1.
- Every landing spot has its own camera (droneship, landing zones, VAB roof and helipads, saved pads): it follows the booster down from 6 km and widens to show the pad at touchdown. No part or scenery is needed. Two side boosters that land together each get one. An ocean landing has no spot to put a camera on.
- The timeline is faint where events are still to come. The line lights up towards the next event, and its marker brightens and fills when it happens.
- A booster that separates below 2 km is not recovered. If a booster is lost, its remaining events and gauges leave the overlay and the camera returns to the second stage.
- The script raises the physics load distance to 500 km (900 km on rails) (the defaults and each vessel's own copy) so all stages stay simulated while the camera follows the booster.
- RTLS guidance with Trajectories (the booster is the active vessel): the pad is set as Trajectories target with an engine-first (retrograde) descent profile. Boostback steers along the drag-aware miss, thrusts only within 30 deg of that direction (full within 10 deg), throttles down as the miss shrinks and stops at the smallest miss or at 10 % fuel. Above the air the booster falls without tilt and only uses its thrusters when needed, because they push it off course. Lower down the grid fins tilt the booster up to 10 deg from retrograde (5 deg above 750 m/s) to move the predicted impact, slowly: sharp corrections made it swing until it flipped over. Without Trajectories a flat-earth ballistic estimate is used.
- The script raises kOS's instructions-per-update setting to 2000 if it is lower; the landing guidance needs it. kOS keeps that setting.
- Engine modes are set through FalconTools, which reads Tundra's selected engine directly, so a burn never starts on the wrong number of engines.

## Roles
Every kOS core boots `0:/falcon/mission.ks`; its name tag picks the role: `upper` (S2 tank), `core` (center booster tank), `side1`/`side2` (Heavy side boosters), `sat1`/`sat2` (satellites). Hullcam cameras are found by the tags `cam_core`, `cam_side1`, `cam_side2`, `cam_engine` and `cam_payload`. To fly another rocket, add kOS cores with these tags. `upper` expects stages in this order: ignition, release, [side booster separation], stage separation, S2 ignition, fairing.

## Files (archive `0:/falcon/`)
| File | Written by | Use |
|---|---|---|
| `config.json` | setup window | last settings |
| `pads.json` | "Save pad" | landing pads saved from a vessel standing on them |
| `launchsites.txt` | FalconTools | all launch sites incl. Kerbal Konstructs pads plus landing zones that are only scenery, like Landing Zone 2, and the droneship (`name;body;lat;lon;alt`) |
| `webcast.txt` | upper core | overlay settings: active, T0, title, timeline, hide UI |
| `events.txt` | all cores | `EVENT;UT` lines for the overlay timeline and captions |
| `enginecmd_<tag>.txt` | booster core | wanted Tundra engine mode (`AllEngines`, `ThreeLanding`, `CenterOnly`) |
| `enginestate_<tag>.txt` | FalconTools | `<engineID>;ok` once that mode is selected and lit |
| `log.txt` | all cores | mission log |
| `flight_<tag>.csv` | all cores | flight data once per second, for tuning |
| `autotest.txt`, `autotest.cmd` | you | unattended test flights, see `tools/FalconTools/AutoTest.cs` |

## Tools
- `tools/make_falcon_crafts.py <Tundra Ships/VAB> <stock Ships/VAB> <out>`: builds the RF crafts from Tundra's example crafts: adds kOS cores, adds the onboard cameras and the satellites, pins Tundra's erector platform to the ground with four stock launch clamps hidden in its base (on its own it can settle and let the rocket lean). Tundra's own joints and struts are kept: autostrutting to the heaviest part re-strutted mid-flight as S1 emptied and split the stack.
- `tools/make_gfx.py <out>`: draws the setup window images (Pillow).
- `tools/FalconTools`: KSP plugin. `CameraViews.cs` renders the small camera views, from the onboard Hullcam cameras where a stage has them; `Webcast.cs` draws the overlay (vector gauges and timeline with GL, Bahnschrift text) from `webcast.txt`/`events.txt` and the vessels tagged `core`/`upper`; `PadCamera.cs` places the cameras at the landing spots; `StagePusher.cs` pushes the stages apart; `DebrisRange.cs` lets launch clamps, fairing halves, wreckage and landed boosters unload at KSP's normal distances: kept loaded, they stop KSP's coordinate origin from following the rocket, and the picture shakes; `SoundRecorder.cs` writes the game sound to a WAV file for videos; `BlackBox.cs` logs part motion and why a joint broke; `AutoTest.cs` runs test flights; `FalconTools.cs` exports launch sites and building-roof pads in the Space Center.

## License
[MIT](LICENSE), copyright (c) 2026 Vinayak Kamath. The files in `craft/` are based on Tundra Exploration's example crafts; [Tundra's own license](https://github.com/TundraMods/TundraExploration#license) applies to its content.
