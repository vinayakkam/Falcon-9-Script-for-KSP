# Falcon Mission (kOS)

Falcon 9 / Falcon Heavy style missions for KSP 1.12 with [kOS](https://github.com/KSP-KOS/KOS) and [Tundra Exploration](https://github.com/TundraMods/TundraExploration)'s Ghidorah rockets: a mission setup window, T-15 or T-2:00 countdown with a go / no-go poll, ascent, staging, second stage to orbit, booster recovery (droneship, ocean landing or return to a landing pad), satellite deployment and second stage deorbit, and a SpaceX-webcast-style telemetry overlay.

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

Super Heavy in the arms of the launch tower, seen from close by and by the tower camera:

![Super Heavy caught by the launch tower](docs/screenshots/starship-booster-catch.jpg)

The ship in the same arms after its flight home from orbit:

![Starship caught by the launch tower](docs/screenshots/starship-ship-catch.jpg)

Block 3's Super Heavy caught by the tower of Pad B, hanging on two of its three grid fins:

![Block 3 Super Heavy caught by the tower of Pad B](docs/screenshots/starship-block3-booster-catch.jpg)

Block 3's ship in the same tower after its flight home from orbit:

![Block 3 Starship caught by the tower of Pad B](docs/screenshots/starship-block3-ship-catch.jpg)

On the way there, 10 km up, in its right turn over the sea:

![Block 3 Starship turning back to the tower](docs/screenshots/starship-ship-turn.jpg)

## Requirements
- kOS, Tundra Exploration and its dependencies (Kerbal Reusability Expansion, B9PartSwitch, ModuleManager, SmokeScreen, KSPCommunityPartModules, Harmony 2). Waterfall recommended.
- [Modular Launch Pads](https://github.com/AlphaMensae/Modular-Launch-Pads) with its StagedAnimation plugin and Community Category Kit, for the launch pad on all crafts.
- [HullcamVDS Continued](https://github.com/linuxgurugamer/HullcamVDSContinued) for the onboard cameras on all crafts.
- Optional: [Waterfall](https://github.com/post-kerbin-mining-corporation/Waterfall) for engine flames that follow the throttle and the air pressure (without it the engines keep Tundra's), [KSC Extended](https://github.com/JadeOfMaar/KSC_Extended) for the Landing Zone pads and Launch Complex 39A, [Kerbal Konstructs](https://github.com/KSP-RO/Kerbal-Konstructs) with Tundra Space Center for the droneship, [Trajectories](https://github.com/linuxgurugamer/KSPTrajectories) for drag-aware impact prediction, [RocketFailure](https://github.com/vinayakkam/tipover-mod) for the booster tip-over test.
- `FalconTools` plugin (this repo): telemetry overlay, landing pad coordinates.

## Install
1. Get the mods: in [CKAN](https://github.com/KSP-CKAN/CKAN) choose *File > Install from .ckan* and open `Jaguar-mods.ckan`. It brings every needed mod and offers the optional ones.
2. Unpack `Jaguar-<version>.zip` from the [releases](https://github.com/vinayakkam/Falcon-9-Script-for-KSP/releases) into a folder of its own.
3. Close KSP and double-click `Install.cmd`. It finds KSP (Steam, Epic, GOG, or it asks for the folder), copies everything, puts the rockets into all your saves and tells you which mods are missing. A rocket of the same name that you have changed is kept under another name.

`Uninstall.cmd` takes it all out again, except for the rockets. On Linux and macOS copy `GameData` and `Ships` from the zip into the KSP folder.

To pack the zip yourself: `tools/make_release.ps1 -Version 1.0 -Ksp "<KSP install>"`, result in `dist/`.

### By hand, from this repository
| From | To |
|---|---|
| `Script/*` | `<KSP>/Ships/Script/` (kOS archive `0:/`) |
| `GameData/FalconTools/StrongParts.cfg` | `<KSP>/GameData/FalconTools/` (ModuleManager patch: Ghidorah parts survive the second stage exhaust, landing legs are stronger, tanks carry 2000 units of battery so long coasts do not run flat; delete it for the original limits) |
| `GameData/FalconTools/DroneShip.cfg` | `<KSP>/GameData/FalconTools/` (Kerbal Konstructs places Tundra Space Center's barge at a fixed spot in the sea; change its latitude/longitude here to move it) |
| `GameData/FalconTools/BoosterPlume.cfg` | `<KSP>/GameData/FalconTools/` (engine flames of the boosters, only used with Waterfall) |
| `GameData/FalconTools/Skins/`, `GameData/FalconTools/Flags/` | `<KSP>/GameData/FalconTools/` (the Jaguar skin and mission flag) |
| `GameData/FalconTools/Starship.cfg` | `<KSP>/GameData/FalconTools/` (Starship only: control units, heat limits of the parts under the engines, grid fin drag) |
| `craft/*.craft` | `<KSP>/saves/<save>/Ships/VAB/` |
| `tools/FalconTools/bin/Release/FalconTools.dll` | `<KSP>/GameData/FalconTools/Plugins/` |
| `tools/LaunchControl/bin/Release/LaunchControl.exe` | `<KSP>/GameData/FalconTools/LaunchControl/` (Windows; optional, without it the poll is part of the webcast picture) |

Build the plugin: `dotnet build -c Release -p:KSPDIR="<KSP install>"` in `tools/FalconTools`, and the launch control window: `dotnet build -c Release` in `tools/LaunchControl`.

## Flying
Load one of these in the VAB and launch, best from **TSC 39A** (KSC Extended's Launch Complex 39A, in the launch site list of the VAB). Do not press Space; the script stages.

| Craft | Payload |
|---|---|
| **Jaguar 9** | none |
| **Jaguar Heavy** | none |
| **Jaguar 9 ComSat** | one communications satellite of 19 parts: ion engine, propulsion module, payload module with a pointing dish, 2 m relay dish, two 7 m solar wings, two folding antennas, magnetometer boom, gold foil tanks, radiators, batteries, sensors and lights |
| **Jaguar Heavy ComSat** | two of these satellites stacked, the relay dish on the upper one |

The boosters carry the Jaguar skin: JAGUAR down the side of the tank and the full name on the interstage. Tundra's soot shader draws it, so *Booster soot* in the setup window and *Toggle Soot* in a part's right-click menu darken it together with the paint. `tools/make_skins.py` draws the textures. Give it your own logo (dark on a transparent background) and it also goes on the top of the tanks, the interstage and the flag: `python make_skins.py <KSP>/GameData/FalconTools logo.png`. Only the Jaguar crafts point to these textures; Tundra's own files and every other ship stay unchanged.

Every rocket stands on the Falcon pad of Modular Launch Pads: launch plate, hold-downs and a strongback that opens its clamp and leans back at T-40 (after a hold, when the count goes on), stands up again if the count is recycled or scrubbed, and falls back at liftoff, and beside it the service tower with its lightning mast. The plate bridges the flame trench of 39A.

The setup window opens on the pad:
- **Orbit**: target circular orbit (>= 71 km).
- **Booster recovery**: fuel kept for landing (Ocean ~10-15 %, RTLS ~25-35 %); per booster *Droneship* (fly back to the barge 3 km off the KSC coast), *Ocean*, *KSC pad* (RTLS to a pad) or *Expend*. Pads: KSC Extended Landing Zones plus "Fun:" pads on KSC buildings (the two VAB helipads, VAB roof, SPH roof, Runway, Launch pad, Tracking Station, Admin roof) exported by FalconTools; flight termination, on by default: a booster that tips over on its way down and does not recover within 1.5 s is blown up in the air; when the booster turns sooty; RocketFailure tip test after ocean splashdown.
- **Payload** (ComSat crafts): deorbit the second stage after the deployment, on by default.
- **Display**: camera follows the booster after separation (and returns to the upper stage 5 s after the landing; on a Heavy, once both side boosters are down), extra camera views, text size, webcast mode (hides the KSP interface like F2; press F2 to bring it back).
- **Countdown**: *Go / no-go poll* starts the count at T-2:00 instead of T-0:15, and you are the launch director. *Hold at T-40* also stops the clock there if every station is GO, until you resume it (without the poll the count then starts at T-1:00). *Launch control window* puts the poll into a window of its own.

LAUNCH starts the countdown. With the poll, you answer GO or NO GO for every station: booster, propulsion, second stage, guidance, telemetry, power, recovery, payload, range and the launch director. The script checks the same things (tanks full, thrust, upright, pads known and free, nobody at the pad, ...) every 2 s and shows its finding under each station as advice; the answer is yours. If a station is NO GO or not answered at T-40, the clock stops there, with a pause symbol beside it, until you press RESUME COUNT (OVERRIDE, RESUME while not every station is GO) or SCRUB. You can ask for a hold at any time before T-40.

Past T-40 the stations can still say NO GO. If one that was GO turns NO GO, by your click or because its check fails, the count recycles to T-40 and holds there. From T-15 on it scrubs the launch instead, also with the engines already running. After a scrub the telemetry slides out of the picture and the webcast says "We are standing down for today"; a minute later the KSP interface comes back.

Without the launch control window these buttons are in the webcast picture.

After stage separation the launch control window has two buttons for every booster that flies on its own. Both need a second click within 4 s.
- **ABORT RTLS**: the booster gives up its pad or the droneship and comes down in the sea east of it. Possible until 15 km on the way down; later it is committed to its landing.
- **FTS**: flight termination, blows the booster up. Also after an aborted landing, while it stands in the water; without it the RocketFailure mod lets it tip over and break up.

If the booster in view is lost while the other one still flies, the view goes on to that one after 4 s, then to the core and the second stage.

**Launch control window** (`tools/LaunchControl`): a slim strip at the left edge of the screen, outside KSP. It is excluded from screen capture (Windows 10 2004 or newer), so people who watch your shared screen, stream or recording see the webcast without it. It is see-through until the mouse is on it, never takes the keyboard from KSP, can be dragged, folds into a small tab with the arrow, and opens on a second screen if you have one. After liftoff it shows live data of every stage (altitude, speed, thrust, propellant, battery, distance to the pad, orbit, ...) and graphs of altitude, speed, acceleration, air pressure, throttle and propellant.

From the start of the countdown until T-1:00 white vapour shoots out of a vent on the strongback, just above the interstage, and drifts away with the wind, which is a different one on every launch. The cold tanks are covered with frost, and mist slides down them. When the engines light, it breaks off piece by piece and falls down along the rocket. The exhaust shoots out of the open end of the flame trench of 39A as one flowing cloud with light and shadow: flames run from the engines along the trench, lick up through the grating and turn into smoke, steam rises at the other end, and above the pad the exhaust spreads over the deck. How much of it there is follows the thrust. At night the flames light up the smoke, the pad and the tower. Landing boosters blow up a smaller cloud of their own when they come down on a pad, the droneship or the sea. From T-12 s a ground tracking camera, a few hundred metres away with a telephoto lens, follows the rocket in a small view until stage separation.

Engines light at T-3, the pad releases the rocket at T-0. If the thrust is below 1.15 times the weight at T-0, the engines shut down and the launch is scrubbed. The FalconTools overlay shows Stage 1 speed/altitude gauges (Stage 2 on the right after separation), the mission clock under a curved timeline that scrolls in real time (startup, liftoff, Max-Q, [BECO], MECO, stage sep, [boostback], SES-1, fairing, entry burn, landing burn, landing, SECO) and a caption for each event. Up to three small live camera views on the right show the stages that the main view is not following. A small kOS control window shows the phase, recent events and an ABORT button; Backspace (the Abort action group) also aborts.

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
- A landed booster stays exactly where it stands: its physics stay off when another vessel comes close, so its legs do not creep on a pad or roof. Do not switch to it (`[` / `]`), that turns its physics on again.
- Every landing spot has its own camera (droneship, landing zones, VAB roof and helipads, saved pads): it follows the booster down from 6 km and widens to show the pad at touchdown. No part or scenery is needed. Two side boosters that land together each get one. An ocean landing has no spot to put a camera on.
- The timeline is faint where events are still to come. The line lights up towards the next event, and its marker brightens and fills when it happens.
- A booster that separates below 2 km is not recovered. If a booster is lost, its remaining events and gauges leave the overlay and the camera returns to the second stage.
- The script raises the physics load distance to 500 km (900 km on rails) (the defaults and each vessel's own copy) so all stages stay simulated while the camera follows the booster.
- RTLS guidance with Trajectories (the booster is the active vessel): the pad is set as Trajectories target with an engine-first (retrograde) descent profile. Boostback steers along the drag-aware miss, thrusts only within 30 deg of that direction (full within 10 deg), throttles down as the miss shrinks and stops at the smallest miss or at 10 % fuel. Above the air the booster falls without tilt and only uses its thrusters when needed, because they push it off course. Lower down the grid fins tilt the booster up to 10 deg from retrograde (5 deg above 750 m/s) to move the predicted impact, slowly: sharp corrections made it swing until it flipped over. Without Trajectories a flat-earth ballistic estimate is used.
- The script raises kOS's instructions-per-update setting to 2000 if it is lower; the landing guidance needs it. kOS keeps that setting.
- Engine modes are set through FalconTools, which reads Tundra's selected engine directly, so a burn never starts on the wrong number of engines.

## Starship
`craft/Starship.craft` (Block 2, built by `tools/make_starship.py`) flies with `Script/starship/starship.ks`. It launches from its own mount and tower and needs a few more mods: Starship Expansion Project, Starship Launch Expansion, Kerbal Joint Reinforcement Next, Trajectories and Textures Unlimited. The countdown starts by itself, 30 s, as soon as the rocket stands on the pad.

1. **Climb and hot staging**: 33 Raptors that light one after another, from the center outwards (3, then 5 + 5, then 10 + 10), at 64 km they go out the same way from the outside in, the center three stay on, and the ship separates with its engines already burning. The ground tracking camera follows the booster until the boostback is over.
2. **Booster return**: flip and boostback right after separation. When the boostback is over and the engines are off, the hot staging ring drops. The next time the engines burn is for the landing: 3, then 5 + 5, and back to 3 for the last 400 m. On the way down the grid fins steer.
3. **Check 1**, during the boostback: up to here the booster is aimed at the sea. Only with enough fuel, working engines and the right attitude does it burn the rest of the way to the tower, otherwise it lands in the ocean.
4. **Check 2**: about 500 m up, straight in front of the arms. NO GO means a landing next to the tower. GO means that it sinks until its engines are just above the arms, steadies itself, sinks on between them and slides in along the middle, its exhaust below them. The arms start to close while it is still coming in, just below its pins.
5. **Catch**: the landing rails on the arms are up. The engines burn until the tower holds the booster (`TowerCatch.cs` reports it), then they shut down and the rails sink under its weight.
6. **Ship**: the main burn ends just short of orbit, one sea level Raptor adds the last 50 m/s at the highest point.

The ship flies home to the tower as well: one Raptor brakes it out of orbit, and it falls belly first, steered by its four flaps and the thrusters. Between 38 and 25 km it banks up to 35° to one side and then the other, while it keeps computing where it will come down. It passes north of the tower, flies out over the sea, turns right with its nose and comes back. 8 km up it checks itself: too far off or not steady means NO GO, and it comes down over the sea instead. About 650 m above the tower it swings upright on its three sea level engines, or lower when it falls slower, but not below 500 m. It stops 45 m in front of the open arms. With a second GO it slides in between them, the arms close just below its pins, and the engines go out once the tower holds it. A NO GO this late means coming down beside the tower. In its first catch it hung 0.3 m from the middle, after a flip that started 14 m from its aim.

The cold tanks are white with frost, like the real ones: on the booster from the engines up to just below the hot staging ring, with a bare ring between its two tanks, and on the steel side of the ship from where the aft flaps begin up to the end of the raceway. The heat shield stays free of it. In flight the frost sinks with the propellant, in each of the two tanks on its own. The ship keeps the rest of it in space until its reentry heats it.

The overlay shows Starship's telemetry on dark panels in both lower corners. After separation the booster's speed gives way to a globe with a small live model of it, and the ship gets the same once it flies on alone: the horizon, north, and flaps and grid fins as they really stand, and the tower with its arms at the catch. During the engine start a camera on a leg of the launch mount looks up at the 33 engines as they light group by group. The deluge of the mount and the plate comes on again as the booster arrives and stops once it hangs in the arms. In one flight from launch the tower caught both, the booster 0.15 m and the ship 0.12 m from the middle.

### Block 3
`craft/Starship Block 3.craft` flies with the same script, which recognizes it by its parts. It needs Starship Expansion Project 3.4.0 or newer, F3's GSE for its launch pad (Pad B) and Resurfaced for the textures. What is different:
- The hot staging ring is part of the booster and stays on.
- The boostback starts on all 33 engines, goes on with 13 and ends with 3.
- The landing goes on with 3 engines as soon as the booster is slow. Its three grid fins lock before the catch, and it hangs on two of them.
- The arms of Pad B close tightly around the rocket. They hold it from the first touch, and the engines shut down a second later.

Two aids to know about, because KSP's physics and the parts do not do it alone:
- `GameData/FalconTools/Starship.cfg` gives the grid fins more drag than the mod does, to slow the falling booster more like the real one.
- `TowerCatch.cs` locks the booster to the tower once its pins are on the rails: slower than 3 m/s, tilted less than 4 degrees and within 1.2 m of the middle. After that the booster is recovered.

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
| `poll.txt` | upper core | stations of the go / no-go poll: `NAME;answer;check` |
| `control.txt` | FalconTools | clock, poll and live data for the launch control window |
| `count.txt` | launch control window or overlay | a click: `go NAME`, `nogo NAME`, `hold`, `resume` or `scrub` |
| `enginecmd_<tag>.txt` | booster core | wanted Tundra engine mode (`AllEngines`, `ThreeLanding`, `CenterOnly`) |
| `enginestate_<tag>.txt` | FalconTools | `<engineID>;ok` once that mode is selected and lit |
| `log.txt` | all cores | mission log |
| `flight_<tag>.csv` | all cores | flight data once per second, for tuning |
| `autotest.txt`, `autotest.cmd` | you | unattended test flights, see `tools/FalconTools/AutoTest.cs` |

## Tools
- `tools/make_falcon_crafts.py <Tundra Ships/VAB> <Modular Launch Pads "Craft Files/Bare Assemblies"> <out>`: builds the Jaguar crafts from Tundra's example crafts: adds kOS cores, the onboard cameras and the satellites, and puts the rocket on the Falcon pad of Modular Launch Pads instead of Tundra's erector. Tundra's own joints and struts are kept: autostrutting to the heaviest part re-strutted mid-flight as S1 emptied and split the stack.
- `tools/LaunchControl`: the launch control window, a small Windows program of its own.
- `tools/make_gfx.py <out>`: draws the setup window images (Pillow).
- `tools/FalconTools`: KSP plugin. `CameraViews.cs` renders the small camera views, from the onboard Hullcam cameras where a stage has them; `Webcast.cs` draws the overlay (vector gauges and timeline with GL, Bahnschrift text) from `webcast.txt`/`events.txt` and the vessels tagged `core`/`upper`; `PadCamera.cs` places the cameras at the landing spots; `TrackingCamera.cs` finds a place with a clear view of the launch pad and follows the rocket from there; `PadVents.cs` lets the rocket and the strongback vent; `FlameTrench.cs` makes the flames and the exhaust cloud of the flame trench, `SmokePuff.cs` draws their pictures, `CloudLight.cs` lights them and `LandingBlast.cs` makes the cloud of a landing booster; `FlightTermination.cs` blows up a booster that is out of control; `ControlWindow.cs` runs the launch control window and feeds it; `StagePusher.cs` pushes the stages apart; `DebrisRange.cs` lets launch clamps, fairing halves, wreckage and landed boosters unload at KSP's normal distances: kept loaded, they stop KSP's coordinate origin from following the rocket, and the picture shakes; `SoundRecorder.cs` writes the game sound to a WAV file for videos; `BlackBox.cs` logs part motion and why a joint broke; `AutoTest.cs` runs test flights; `FalconTools.cs` exports launch sites and building-roof pads in the Space Center.

## License
[MIT](LICENSE), copyright (c) 2026 Vinayak Kamath. The files in `craft/` are based on Tundra Exploration's example crafts; [Tundra's own license](https://github.com/TundraMods/TundraExploration#license) applies to its content. Their launch pads come from the example assemblies of Modular Launch Pads by AlphaMensae ([CC BY-NC-SA 4.0](https://creativecommons.org/licenses/by-nc-sa/4.0/)).
