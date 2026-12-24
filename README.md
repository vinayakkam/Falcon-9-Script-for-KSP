# Falcon Mission (kOS)

Falcon 9 / Falcon Heavy style missions for KSP 1.12 with [kOS](https://github.com/KSP-KOS/KOS) and [Tundra Exploration](https://github.com/TundraMods/TundraExploration)'s Ghidorah rockets: a mission setup window, T-15 countdown, ascent, staging, second stage to orbit, booster recovery (ocean landing or return to a landing pad), and a SpaceX-webcast-style telemetry overlay.

## Requirements
- kOS, Tundra Exploration and its dependencies (Kerbal Reusability Expansion, B9PartSwitch, ModuleManager, SmokeScreen, KSPCommunityPartModules, Harmony 2). Waterfall recommended.
- Optional: [KSC Extended](https://github.com/JadeOfMaar/KSC_Extended) for Landing Zone pads, [Trajectories](https://github.com/linuxgurugamer/KSPTrajectories) for drag-aware impact prediction, [RocketFailure](../tipover-mod) for the booster tip-over test.
- `FalconTools` plugin (this repo): telemetry overlay, landing pad coordinates.

## Install
| From | To |
|---|---|
| `Script/*` | `<KSP>/Ships/Script/` (kOS archive `0:/`) |
| `craft/*.craft` | `<KSP>/saves/<save>/Ships/VAB/` |
| `tools/FalconTools/bin/Release/FalconTools.dll` | `<KSP>/GameData/FalconTools/Plugins/` |

Build the plugin: `dotnet build -c Release -p:KSPDIR="<KSP install>"` in `tools/FalconTools`.

## Flying
Load **RF Ghidorah 9** or **RF Ghidorah Heavy** in the VAB and launch. Do not press Space; the script stages.

The setup window opens on the pad:
- **Orbit**: target circular orbit (>= 71 km).
- **Booster recovery**: fuel kept for landing (Ocean ~10-15 %, RTLS ~25-35 %); per booster *Ocean*, *KSC pad* (RTLS to a pad) or *Expend*. Pads: KSC Extended Landing Zones plus "Fun:" pads on KSC buildings (VAB roof, SPH roof, Runway, Launch pad, Tracking Station, Admin roof) exported by FalconTools; when the booster turns sooty; RocketFailure tip test after ocean splashdown.
- **Display**: camera follows the booster after separation (and returns to the upper stage 6 s after the booster is down), text size, webcast mode (hides the KSP interface like F2; press F2 to bring it back).

LAUNCH starts the countdown. Engines light at T-3, the erector releases at T-0. The FalconTools overlay shows Stage 1 speed/altitude gauges (Stage 2 on the right after separation), the mission clock under a curved timeline that scrolls in real time (startup, liftoff, Max-Q, [BECO], MECO, stage sep, [boostback], SES-1, fairing, entry burn, landing burn, landing, SECO) and a caption for each event. A small kOS control window shows the phase, recent events and an ABORT button; Backspace (the Abort action group) also aborts.

While the mission runs, FalconTools locks player staging from liftoff until the webcast ends, so Space cannot fire a stage behind the script (the script stages through part events, which the lock does not block). The overlay animates: gauges and readouts ease to new values, the next timeline event pulses, captions fade and slide in, the Stage 2 block slides in at separation, and an octaweb shows which engines are firing (9, 3 or 1), glowing with throttle.

## Flight profile
- Ascent: gravity turn pitch = 90 - 90 (alt / 45 km)^0.6, throttle 75 % above 0.25 atm dynamic pressure. Heavy: center core at 55 % until the side boosters separate.
- MECO when the booster tank reaches the reserve, stage separation, S2 burns until periapsis is within 3 km of the target, fairing above 55 km.
- Booster: flip, [boostback on 3 engines until the predicted impact is on the pad], grid fins, entry burn on 3 engines from 40 km when the booster peaked above 45 km and is faster than 450 m/s (down to 400 m/s), landing burn starting on 3 engines and finishing on the center engine, legs at 1.5 km.
- The script raises the physics load distance to 500 km (the defaults and each vessel's own copy) so all stages stay simulated while the camera follows the booster.
- RTLS guidance with Trajectories (the booster is the active vessel): the pad is set as Trajectories target with an engine-first (retrograde) descent profile. Boostback steers along the drag-aware miss, thrusts only within 25 deg of that direction (full within 10 deg), throttles down as the miss shrinks and stops at the smallest miss or at 10 % fuel. During the fall the grid fins follow Trajectories' corrected vector (max 12 deg from retrograde); the entry burn and the fast part of the landing burn also steer the predicted impact onto the pad. Without Trajectories a flat-earth ballistic estimate is used.
- Engine modes are set through FalconTools, which reads Tundra's selected engine directly, so a burn never starts on the wrong number of engines.

## Roles
Every kOS core boots `0:/falcon/mission.ks`; its name tag picks the role: `upper` (S2 tank), `core` (center booster tank), `side1`/`side2` (Heavy side boosters). To fly another rocket, add kOS cores with these tags. `upper` expects stages in this order: ignition, release, [side booster separation], stage separation, S2 ignition, fairing.

## Files (archive `0:/falcon/`)
| File | Written by | Use |
|---|---|---|
| `config.json` | setup window | last settings |
| `pads.json` | "Save pad" | landing pads saved from a vessel standing on them |
| `launchsites.txt` | FalconTools | all launch sites incl. Kerbal Konstructs pads (`name;body;lat;lon;alt`) |
| `webcast.txt` | upper core | overlay settings: active, T0, title, timeline, hide UI |
| `events.txt` | all cores | `EVENT;UT` lines for the overlay timeline and captions |
| `enginecmd_<tag>.txt` | booster core | wanted Tundra engine mode (`AllEngines`, `ThreeLanding`, `CenterOnly`) |
| `enginestate_<tag>.txt` | FalconTools | `<engineID>;ok` once that mode is selected and lit |
| `log.txt` | all cores | mission log |

## Tools
- `tools/make_falcon_crafts.py <Tundra Ships/VAB> <stock Ships/VAB> <out>`: builds the RF crafts from Tundra's example crafts: adds kOS cores, pins Tundra's erector platform to the ground with four stock launch clamps hidden in its base (on its own it can settle and let the rocket lean). Tundra's own joints and struts are kept: autostrutting to the heaviest part re-strutted mid-flight as S1 emptied and split the stack.
- `tools/make_gfx.py <out>`: draws the setup window images (Pillow).
- `tools/FalconTools`: KSP plugin. `Webcast.cs` draws the overlay (vector gauges and timeline with GL, Bahnschrift text) from `webcast.txt`/`events.txt` and the vessels tagged `core`/`upper`; `FalconTools.cs` exports launch sites and building-roof pads in the Space Center.
