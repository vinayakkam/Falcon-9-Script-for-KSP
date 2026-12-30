// Starship mission: launch, hot staging, booster return, ship to orbit.
// The same script runs on three control units (kOS), the name tag picks the role:
//   upper  the ship: countdown, ascent of the whole stack, hot staging, orbit
//   core   the booster: flip, boostback, descent, landing burn, soft splashdown at the landing point
//   mount  the launch mount: clears the tower after liftoff
// It feeds the same overlay as the Jaguar missions (Ships/Script/falcon: webcast.txt, events.txt, log.txt).
@lazyglobal off.
clearscreen.
set config:ipu to 2000.
local role is core:tag.
local dir is "0:/falcon/".
local nl is char(10).

// ---- settings
local orbitAlt is 120000.
local countFrom is 30.                       // seconds
local seaPoint is latlng(-0.0486, -74.04).   // booster's landing point in the sea off the KSC coast
local brakeShort is 250.                    // m: braking against its motion the booster comes down this much earlier than in a free fall
local checkShort is 4500.                    // m before the goal: here, still aimed at the sea, the booster decides whether it goes to the tower
local towerCatch is true.                    // false: the booster comes down at the sea point instead of the tower's arms
local towerShip is true.                     // false: the ship does its catch over the sea, without a tower
local insertion is 50.                       // m/s left for the single engine after SECO
local liftoffTWR is 1.55.
local qLimit is 0.20.                        // atm
local stagingAlt is 64000.                   // hot staging
local stagingFuel is 0.16.                   // or earlier, when the booster has only this part of a full tank left for its way back

// ---- what differs between Block 2 and Block 3 (parts of the Starship mod's version 26)
local block3 is false.
for p in ship:parts { if p:name:startswith("SEP.26.SHIP") or p:name:startswith("SEP.26.BOOSTER") { set block3 to true. } }
local dropRing is not block3.                // the hot staging ring leaves the booster after the boostback; Block 3 has none
// The grid fins slow the booster down without any engine, Block 2 to 570 m/s and Block 3 to 260 m/s. The landing burn is short.
if block3 { set brakeShort to 120. }
local boosterPins is choose 17.02 if block3 else 15.74.   // m: underside of the catch pins above the middle of the tank
local shipPins is choose 11.51 if block3 else 13.05.
local boosterRaptor is choose 573 if block3 else 535.     // kN of one engine near the ground
local centerRaptor is choose 573 if block3 else 605.      // the same for the three in the middle
local shipRaptor is choose 577 if block3 else 531.
local armsAim is choose 10.7 if block3 else 8.5.          // deg: where the pair of arms points to have the rocket in its middle
local armsWide is choose 92 if block3 else 96.         // deg: the widest they open around that angle

local t0 is time:seconds + countFrom.
local done is lexicon().

function clamp { parameter x, lo, hi. return max(lo, min(hi, x)). }
function unit { parameter vec. return choose vec:normalized if vec:mag > 0.001 else v(0, 0, 0). }
function horiz { parameter vec. return vxcl(up:vector, vec). }
function gravity { return body:mu / (body:radius + altitude) ^ 2. }
function maxAccel { return max(0.001, ship:availablethrust / ship:mass). }
function km { parameter m. return round(m / 1000, 1) + " km". }

function clock {
    local s is round(time:seconds - t0).
    local a is abs(s).
    function two { parameter n. return (choose "0" if n < 10 else "") + n. }
    return (choose "T- " if s < 0 else "T+ ") + two(floor(a / 60)) + ":" + two(mod(a, 60)).
}
function say {
    parameter msg.
    local line is "[" + role + " " + clock() + "] " + msg.
    print line.
    if homeconnection:isconnected { log line to dir + "log.txt". }
}
function mark {
    parameter e.
    if done:haskey(e) { return. }
    done:add(e, time:seconds).
    if homeconnection:isconnected { log e + ";" + time:seconds to dir + "events.txt". }
}
function tagged { parameter t. return ship:partstagged(t). }
function press {
    // fires an event or action of a part, on the first module that offers it
    parameter p, name.
    local i is 0.
    until i >= p:modules:length {
        local m is p:getmodulebyindex(i).
        if m:hasevent(name) { m:doevent(name). return true. }
        if m:hasaction(name) { m:doaction(name, true). return true. }
        set i to i + 1.
    }
    return false.
}
function setModuleField {
    parameter p, moduleName, name, value.
    if p:hasmodule(moduleName) and p:getmodule(moduleName):hasfield(name) { p:getmodule(moduleName):setfield(name, value). }
}
// Sets a field of a part, on the first module that has it.
function setField {
    parameter p, name, value.
    local i is 0.
    until i >= p:modules:length {
        if p:getmodulebyindex(i):hasfield(name) { p:getmodulebyindex(i):setfield(name, value). return. }
        set i to i + 1.
    }
}
function boosterFuel {
    for r in tagged("core")[0]:resources { if r:name = "Oxidizer" { return r:amount / r:capacity. } }
    return 0.
}
// The booster's engine switch goes round: all 33, the inner 13, the center 3. Block 3 has one more step, the inner 5.
function engineMode {
    // the center three, those and the middle ten, or all 33. One group at a time in both directions, never by way of all of them.
    parameter want.
    local m is tagged("booster_engines")[0]:getmodule("ModuleSEPEngineSwitch").
    function count { local now is m:getfield("mode"). return choose 3 if now:contains("Center") else choose 5 if now:contains("Two") else choose 13 if now:contains("Middle") else 33. }
    local target is choose 3 if want = "Center" else choose 13 if want = "Middle" else 33.
    local i is 0.
    until count() = target or i > 5 {
        m:doaction(choose "next engine mode" if count() > target else "previous engine mode", true).
        set i to i + 1.
        wait 0.
    }
    return m:getfield("mode").
}

local nextRow is 0.
local rollError is { return 0. }.     // deg: the booster's catch pins away from the arms' rails
function flightRow {
    parameter miss.
    if time:seconds < nextRow or not homeconnection:isconnected { return. }
    set nextRow to time:seconds + 1.
    local f is dir + "flight_" + role + ".csv".
    if not exists(f) { log "t,alt,vs,hs,lat,lon,miss,q,retro,tilt,thr,availThrust,mass,apo,peri,steer,roll" to f. }
    log list(round(time:seconds - t0, 1), round(altitude), round(verticalspeed, 1), round(groundspeed, 1), round(latitude, 5), round(longitude, 5), round(miss),
        round(ship:q, 3), round(vang(ship:facing:forevector, -ship:velocity:surface), 1), round(vang(ship:facing:forevector, up:vector), 1), round(throttle, 2),
        round(ship:availablethrust), round(ship:mass, 1), round(apoapsis), round(periapsis), round(steeringmanager:angleerror, 1), round(rollError(), 1)):join(",") to f.
}
function longRange {
    // both stages keep flying while the camera is at the other one
    for d in list(kuniverse:defaultloaddistance, ship:loaddistance) {
        for s in list(d:flying, d:suborbital, d:orbit, d:splashed, d:landed) {
            set s:unload to 900000. set s:load to 899000. wait 0.
            set s:pack to 500000. set s:unpack to 498000. wait 0.
        }
    }
}

// ---------------------------------------------------------------- ship
function webcast {
    parameter on.
    if exists(dir + "webcast.txt") { deletepath(dir + "webcast.txt"). }
    log "active=" + (choose "1" if on else "0") + nl + "t0=" + t0 + nl + "title=STARSHIP" + nl + "mission=" + round(orbitAlt / 1000) + " KM ORBIT" + nl
        + "hideui=1" + nl + "views=1" + nl + "hold=0" + nl + "scrub=0" + nl + "final=0" + nl + "holdset=0" + nl + "holdat=0" + nl + "control=0" + nl + "core=recovered" + nl
        + "timeline=STARTUP,LIFTOFF,MAX-Q,MECO,STAGE SEP,BOOSTBACK,SECO,ORBITAL INSERTION,LANDING BURN,CATCH,DEORBIT BURN,REENTRY,LANDING FLIP," + (choose "SHIP CATCH" if towerShip else "SIMULATED CATCH") to dir + "webcast.txt".
}

function flyShip {
    if ship:partstagged("mount"):length = 0 {
        // Loaded from a save after hot staging: the clock goes on and the ship flies home.
        // For tests the ship can also be loaded while it falls towards the tower.
        local falling is ship:partstagged("booster_engines"):length = 0 and altitude > 4000 and altitude < 25000 and verticalspeed < -50.
        if not falling and (ship:partstagged("booster_engines"):length > 0 or periapsis < 0 or altitude < 70000) { say("no launch mount: nothing to do"). return. }
        set t0 to time:seconds - missiontime.
        webcast(true).
        // The overlay goes by what has happened so far, and a save doesn't keep that: the usual times of the way up.
        local past is list("STARTUP", -3, "LIFTOFF", 0, "MAX-Q", 50, "MECO", 171, "STAGE SEP", 173, "BOOSTBACK", 181, "SECO", 366, "LANDING BURN", 415, "CATCH", 510, "ORBITAL INSERTION", 535, "SECO-2", 543).
        if falling { past:add("DEORBIT BURN"). past:add(1900). past:add("REENTRY"). past:add(2140). }
        local k is 0.
        until k >= past:length { log past[k] + ";" + (t0 + past[k + 1]) to dir + "events.txt". set k to k + 2. }
        // it was saved in the attitude for the reentry: that tells which side the heat shield is on
        local n is ship:facing:forevector.
        local windward is vxcl(n, ship:velocity:surface):normalized.
        set shieldTurn to vang(windward, ship:facing:topvector) * (choose 1 if vdot(vcrs(windward, ship:facing:topvector), n) > 0 else -1).
        if vang(angleaxis(shieldTurn, n) * windward, ship:facing:topvector) > 5 { set shieldTurn to -shieldTurn. }
        local seen is shieldTurn.
        set shieldTurn to round(shieldTurn / 90) * 90.      // it floats a few degrees off; taken over, that pushes it to one side all the way down
        if falling {
            say("loaded while falling, " + km(altitude) + ", " + round(ship:mass, 1) + " t, heat shield turned " + shieldTurn + " deg (looks like " + round(seen, 1) + ")").
            sas off.
            rcs on.
            aimForTower().
            set steeringmanager:maxstoppingtime to 3.
            setFlaps(flapFwd, flapAft, 30).
            shipLanding().
            wait 30.
            webcast(false).
            return.
        }
        say("back in orbit " + km(apoapsis) + " x " + km(periapsis) + ", " + round(ship:mass, 1) + " t, heat shield turned " + shieldTurn + " deg (looks like " + round(seen, 1) + ")").
        sas off.
        lock steering to bellyFirst().
        set resumed to true.
        comeHome().
        return.
    }
    for f in list("log.txt", "events.txt", "camera.txt", "flight_upper.csv", "flight_core.csv") { if exists(dir + f) { deletepath(dir + f). } }
    longRange().
    webcast(true).
    say("Starship on the mount, " + round(ship:mass) + " t with the tower, booster fuel " + round(boosterFuel() * 100) + " %").
    local mount is tagged("mount")[0].
    local ground is altitude.
    local flying is ship:mass.
    for t in list("mount", "plate", "tower", "tower_core", "tower_top", "arms", "quick") { for p in tagged(t) { set flying to flying - p:mass. } }
    local thr is 0.
    lock throttle to thr.
    sas off.     // no steering while the clamps hold: the control wheels would rock the rocket on its mount
    say("rocket " + round(flying) + " t, engines: " + engineMode("Outer")).

    // The heat shield faces away from the tower on the pad: remember which side of the ship that is.
    local nose is ship:facing:forevector.
    local shield is vxcl(nose, tagged("mount")[0]:position - tagged("tower_core")[0]:position):normalized.
    set shieldTurn to vang(shield, ship:facing:topvector) * (choose 1 if vdot(vcrs(shield, ship:facing:topvector), nose) > 0 else -1).
    if vang(angleaxis(shieldTurn, nose) * shield, ship:facing:topvector) > 5 { set shieldTurn to -shieldTurn. }
    say("heat shield turned " + round(shieldTurn, 1) + " deg").
    set shieldTurn to round(shieldTurn / 90) * 90.

    // The pair of arms points at the rocket and stands as wide open as fits around that angle.
    local arms is tagged("arms")[0].
    if exists(dir + "arms_alt.txt") { deletepath(dir + "arms_alt.txt"). }
    log round(body:altitudeof(arms:position), 2) to dir + "arms_alt.txt".    // for the way home, hours later
    if exists(dir + "ship_spot.txt") { deletepath(dir + "ship_spot.txt"). }
    local center is body:geopositionof(tagged("core")[0]:position).
    log round(center:lat, 8) + ";" + round(center:lng, 8) + ";" + round(bearing(horiz(mount:position - tagged("tower_core")[0]:position)), 2) to dir + "ship_spot.txt".
    function fieldOf {
        parameter p, name.
        local i is 0.
        until i >= p:modules:length {
            if p:getmodulebyindex(i):hasfield(name) { return p:getmodulebyindex(i):getfield(name). }
            set i to i + 1.
        }
        return -1.
    }
    function armsOpen {   // the button says "close arms" once they are open; "current angle" is where the pair points
        local i is 0.
        until i >= arms:modules:length {
            if arms:getmodulebyindex(i):hasevent("close arms") { return fieldOf(arms, "arms open angle") > 90 and abs(fieldOf(arms, "current angle") - armsAim) < 1.5. }
            set i to i + 1.
        }
        return false.
    }
    setField(arms, "arms open angle", armsWide).
    wait 0.1.
    setField(arms, "target angle", armsAim).
    press(arms, "open arms").
    press(tagged("quick")[0], "full retraction").

    local steps is list(
        list(6, { deluge("activate engine"). })).
    local nextTilt is 0.
    until time:seconds > t0 - 3 {
        if time:seconds > nextTilt { say("tilt on the mount " + round(vang(up:vector, ship:facing:forevector), 2) + " deg, arms " + round(fieldOf(arms, "arms open angle"), 1) + " deg open, pointing at " + round(fieldOf(arms, "current angle"), 1) + " deg"). set nextTilt to time:seconds + 5. }
        if steps:length > 0 and t0 - time:seconds < steps[0][0] { steps[0][1](). steps:remove(0). }
        wait 0.1.
    }
    if not armsOpen() { say("[!] the arms are not open, launch stopped"). webcast(false). return. }
    // The engines light one after another: center 3, middle 5 + 5, outer 10 + 10. The rings are switched here, RaptorStart.cs does the rest.
    engineMode("Center").
    mark("STARTUP").
    set thr to 0.1.
    tagged("booster_engines")[0]:getmodule("ModuleSEPEngineSwitch"):doaction("activate engine", true).
    local groups is list(list(2.6, "Middle"), list(1.45, "Outer")).
    until time:seconds > t0 {
        if groups:length > 0 and t0 - time:seconds < groups[0][0] {
            say("engines: " + engineMode(groups[0][1]) + ", " + round(ship:availablethrust) + " kN").
            groups:remove(0).
        }
        set thr to clamp((time:seconds - t0 + 3) / 2.5, 0.1, 1) * 0.8.
        wait 0.
    }
    local push is ship:availablethrust.
    set thr to clamp(liftoffTWR * flying * gravity() / push, 0.3, 1).
    say("33 engines, " + round(push) + " kN, throttle " + round(thr * 100) + " %").
    wait 0.3.
    for e in list("retract bqds", "retract clamps", "retract clamp arms") { press(mount, e). }     // Pad B
    if not press(mount, "release clamp") { say("[!] the mount does not release"). set thr to 0. return. }
    local top0 is ship:facing:topvector.
    lock steering to lookdirup(up:vector, top0).
    mark("LIFTOFF").
    say("liftoff").
    wait 0.2.
    local mass0 is ship:mass.

    // Straight up past the tower, then over to the east.
    until altitude - ground > 180 { climbTick(). wait 0. }
    local topPitch is 90.
    lock steering to heading(90, topPitch, 0).
    local topQ is 0.
    until altitude > stagingAlt or boosterFuel() < stagingFuel {
        set topPitch to 90 - 48 * clamp((altitude - ground - 180) / 45000, 0, 1) ^ 0.62.
        climbTick().
        if ship:q > topQ { set topQ to ship:q. }
        if ship:q < topQ - 0.01 and topQ > 0.05 { mark("MAX-Q"). }
        wait 0.
    }
    function climbTick {
        local want is clamp(liftoffTWR + (altitude - ground) / 20000, liftoffTWR, 1.6) * ship:mass * gravity() / max(1, ship:availablethrust).
        set thr to clamp(want * clamp(1 - (ship:q - qLimit) * 6, 0.5, 1), 0.3, 1).
        flightRow(0).
    }

    // Hot staging: the booster keeps its three center engines at low thrust, the ship lights its engines, then the ring lets go.
    // The engines go out one after another, from the outside in: outer 10 + 10, middle 5 + 5. The center three stay on.
    mark("MECO").
    function ringOut {
        parameter ring, seconds, left, next.   // left: part of the thrust that stays
        if homeconnection:isconnected { log ring to dir + "engines.txt". }
        local full is thr.
        local from is time:seconds.
        until time:seconds - from > seconds { set thr to full * (1 - (1 - left) * (time:seconds - from) / seconds). flightRow(0). wait 0. }
        engineMode(next).
        set thr to full.
    }
    ringOut("OuterTwenty", 1.45, 0.4, "Middle").
    ringOut("MiddleTen", 0.95, 0.25, "Center").
    say("MECO at " + km(altitude) + ", " + round(ship:velocity:surface:mag) + " m/s, apogee " + km(apoapsis) + ", engines: " + engineMode("Center")).
    local hold is ship:facing.
    lock steering to hold.
    set thr to 0.5.
    wait 0.8.
    if not block3 { press(tagged("hotstage")[0], "activate engine"). }   // the flames that shoot out of the ring's openings
    for e in tagged("ship_vac") { e:activate. }
    mark("SES-1").
    wait 1.2.
    if not press(tagged(choose "core" if block3 else "hotstage")[0], "decouple") { say("[!] the ship does not come off the booster"). }
    wait 0.05.
    mark("STAGE SEP").
    rcs on.
    set thr to 1.
    for e in tagged("ship_sea") { e:activate. }
    set ship:name to "Starship".
    say("hot staging, ship " + round(ship:mass) + " t, " + round(ship:availablethrust) + " kN").
    longRange().
    wait 3.

    // Main burn, all six engines: until the ship is just short of orbit. The throttle is chosen so that gravity takes the climb speed
    // away in the same time as the engines build up the orbital speed, so the nose never has to point far below the horizon.
    local pitch is 90 - vang(up:vector, ship:facing:forevector).
    lock steering to heading(90, pitch, 0).
    set steeringmanager:maxstoppingtime to 3.
    // speed still missing at the highest point of the orbit
    function toGo {
        if apoapsis < 0 or ship:obt:eccentricity >= 1 { return 9999. }
        local ra is body:radius + apoapsis.
        return sqrt(body:mu / ra) - sqrt(max(0, body:mu * (2 / ra - 1 / ship:obt:semimajoraxis))).
    }
    // Climb speed left at the end: the ship coasts up to its highest point for over three minutes, so the booster is caught before the insertion.
    local climbLeft is 60.
    local lastT is time:seconds.
    local least is 9999.
    until toGo() < insertion or (least < 250 and toGo() > least + 3) {
        set least to min(least, toGo()).
        local slope is 90 - vang(up:vector, ship:velocity:surface).
        local dt is time:seconds - lastT.
        set lastT to time:seconds.
        local radius is body:radius + altitude.
        local vh is horiz(ship:velocity:orbit):mag.
        local net is gravity() - vh ^ 2 / radius.
        local left is max(5, sqrt(body:mu / radius) - vh - 35).
        local fall is max(8, (verticalspeed - climbLeft) / (0.5 * max(0.4, net))).
        set thr to clamp(left / fall / maxAccel(), 0.2, 1).
        local acc is thr * maxAccel().
        local wantUp is (climbLeft - verticalspeed) / max(6, left / acc) + net * (choose 0.5 if verticalspeed > climbLeft else 1).
        local want is max(slope - 20, clamp(arcsin(clamp(wantUp / acc, -0.9, 0.9)), -12, 25)).
        set pitch to pitch + clamp(want - pitch, -3 * dt, 3 * dt).
        flightRow(0).
        wait 0.
    }
    set thr to 0.
    mark("SECO").
    say("SECO at " + km(altitude) + ", orbit " + km(apoapsis) + " x " + km(periapsis) + ", " + round(ship:mass) + " t").

    // Orbital insertion around the highest point: one sea level engine swings out and burns alone.
    for e in tagged("ship_vac") { e:shutdown. }
    for e in tagged("ship_sea") { e:shutdown. }
    local one is tagged("ship_sea")[0].
    local aim is horiz(ship:velocity:orbit):normalized.
    lock steering to lookdirup(aim, up:vector).
    local ts is time:seconds.
    local burn is toGo() / (560 / ship:mass).
    say("insertion needs " + round(toGo()) + " m/s, " + round(burn) + " s on one engine, in " + round(eta:apoapsis - burn / 2) + " s").
    until eta:apoapsis < burn / 2 + 5 or verticalspeed < 0 { set aim to horiz(ship:velocity:orbit):normalized. flightRow(0). wait 0.1. }
    // Far from the camera the game does not let engines work: wait until the booster is down and the camera is here.
    until kuniverse:activevessel = ship or time:seconds - ts > 280 { set aim to horiz(ship:velocity:orbit):normalized. flightRow(0). wait 0.1. }
    if not (kuniverse:activevessel = ship) { kuniverse:forceactive(ship). wait 2. }
    press(one, "enable actuate out").
    set ts to time:seconds.
    until time:seconds - ts > 4 { set aim to horiz(ship:velocity:orbit):normalized. flightRow(0). wait 0. }
    one:activate.
    mark("ORBITAL INSERTION").
    set ts to time:seconds.
    local bestE is 9.
    until ship:obt:eccentricity < 0.0015 or ship:obt:eccentricity > bestE + 0.003 or time:seconds - ts > 300 {
        set bestE to min(bestE, ship:obt:eccentricity).
        // holds the height: up when it sinks before the orbital speed is reached, down when it still climbs late in the burn
        local lean is clamp(-verticalspeed / 6, -15, 15).
        set aim to horiz(ship:velocity:orbit):normalized * cos(lean) + up:vector * sin(lean).
        set thr to 1.
        flightRow(0).
        wait 0.
    }
    set thr to 0.
    one:shutdown.
    press(one, "disable actuate out").
    mark("SECO-2").
    say("orbit " + km(apoapsis) + " x " + km(periapsis) + " after " + round(time:seconds - ts) + " s on one engine, " + round(ship:mass) + " t").
    lock steering to lookdirup(ship:velocity:orbit, up:vector).
    comeHome().
    wait 30.        // the overlay stays on to show the catch
    webcast(false).
}

// The way home: coast until the launch site is the right distance ahead, a short burn of one sea level engine, belly first through the air.
local shieldTurn is 0.
local entryAngle is 65.   // deg between the nose and the direction of flight
local padLat is -0.0972.   // launch pad
local padLng is -74.5577.
local landingMass is choose 74.5 if block3 else 80.   // t: it vents down to this before the landing, like the real one it comes in almost empty (48 t dry; Block 2's thrusters use 12 t on the way down)
local flipThrow is 195.    // m: the flip throws it this far towards its nose, so it aims that much short
local bankAngle is 0.
// The way home: high up it banks to one side and then the other. It passes north of the tower, flies out over the sea, turns right
// and comes back. The glide ends at a gate short of the tower and north of it, from there it falls. Tuned in a simulation with
// the drag and lift measured on the flights of 2026-12-29.
local gateEast is -4300.    // m from the point in front of the tower
local gateNorth is 2600.
local gateAlt is 17100.
local lastCourse is 150.    // compass direction of the nose for the flip, after the turn over the sea
local turnBank is 35.       // deg, between turnFrom and turnTill m/s
local turnFrom is 2050.
local turnTill is 950.
local shipPoint is latlng(-0.0972, -74.45).
local shipSpot is latlng(-0.0972, -74.5577).    // where the arms hold it, and the way they open: written down on the pad
local shipAway is 90.
function besideTower {     // m in front of the tower
    parameter far.
    local one is far / (body:radius + 100) * constant:radtodeg.
    return latlng(shipSpot:lat + one * cos(shipAway), shipSpot:lng + one * sin(shipAway)).
}
local rangeFix is 4.       // deg: belly first it comes down this much before the point that Trajectories predicts at the deorbit burn
local flapFwd is 56.       // deg: the flaps for the fall belly first, forward and aft
local flapAft is 62.
local resumed is false.    // loaded from a save in orbit
local orbitMass is landingMass + 3.5.     // t: vented down to this in orbit already, the prediction of the landing point needs the real weight
local leadAngle is 138.   // deg of longitude before the goal where the burn starts
function bellyFirst {
    // nose raised above the direction of flight, heat shield into the wind
    local along is ship:velocity:surface:normalized.
    local lift is vxcl(along, up:vector):normalized.
    set lift to lift * cos(bankAngle) + vcrs(up:vector, along):normalized * sin(bankAngle).
    set lift to vxcl(along, lift):normalized.
    local n is along * cos(entryAngle) + lift * sin(entryAngle).
    return lookdirup(n, angleaxis(shieldTurn, n) * vxcl(n, along):normalized).
}
function setFlaps {   // deg folded (0 spread out, 90 folded away): forward pair, aft pair, and how far they may move from there to steer
    parameter fwd, aft, room.
    for side in list("right", "left") {
        for which in list("fwd", "aft") {
            for p in tagged("flap_" + which + "_" + side) {
                local surface is p:getmodule("ModuleSEPControlSurface").
                surface:setfield("deploy", true).
                surface:setfield("deploy angle", choose fwd if which = "fwd" else aft).
                surface:setfield("authority limiter", room).
                // They follow the steering in all three axes ("true" stands for ignored).
                for axis in list("pitch", "yaw", "roll") { if surface:hasfield(axis) { surface:setfield(axis, false). } }
            }
        }
    }
}
// Where the tower holds the ship, remembered on the pad.
function aimForTower {
    set towerShip to towerShip and exists(dir + "ship_spot.txt") and exists(dir + "arms_alt.txt").
    if towerShip {
        local spot is open(dir + "ship_spot.txt"):readall:string:trim:split(";").
        set shipSpot to latlng(spot[0]:tonumber(shipSpot:lat), spot[1]:tonumber(shipSpot:lng)).
        set shipAway to spot[2]:tonumber(90).
        log "pad_upper=TOWER;" + spot[0] + ";" + spot[1] + ";" + (open(dir + "arms_alt.txt"):readall:string:trim:tonumber(124) - 9.4) + ";" + spot[2] to dir + "webcast.txt".   // for the cameras
    }
    set shipPoint to choose besideTower(45) if towerShip else seaCatchPoint().
}

function comeHome {
    // the booster first: it has the camera until it hangs in the arms or is down
    local ts is time:seconds.
    wait until resumed or time:seconds - ts > 25.
    kuniverse:forceactive(ship).
    set steeringmanager:maxstoppingtime to 0.7.     // turns calmly in space, about 8 deg/s
    aimForTower().
    say("flying home to " + (choose "the launch tower" if towerShip else "the sea in front of the pad")).
    wait 5.
    local ahead is mod(shipPoint:lng - ship:longitude + 720, 360).
    local rate is 360 / ship:obt:period - 360 / body:rotationperiod.
    local pause is mod(ahead - leadAngle + 720, 360) / rate.
    say("coasting " + round(pause / 60, 1) + " min to the deorbit burn, launch site " + round(ahead) + " deg ahead").
    // Propellant that the landing doesn't need goes overboard, like on the real ship.
    for e in tagged("ship_vac") { e:shutdown. }
    for e in ship:engines {
        if e:name:contains("SHIP.CORE") and ship:mass > orbitMass {
            e:activate.
            lock throttle to 1.
            wait until ship:mass < orbitMass or time:seconds - ts > 260.
            lock throttle to 0.
            e:shutdown.
            say("vented down to " + round(ship:mass, 1) + " t").
        }
    }
    set ahead to mod(shipPoint:lng - ship:longitude + 720, 360).
    set pause to mod(ahead - leadAngle + 720, 360) / rate.
    // It comes back in daylight: if the sun is down at the landing point then, it takes more orbits until it has risen.
    function sunHeight {     // deg above the horizon at the landing point, that many seconds from now
        parameter later.
        local hour is mod(shipPoint:lng - body:geopositionof(body("Sun"):position):lng + later * 360 / 21600 + 900, 360) - 180.
        return 90 - abs(hour).
    }
    local more is 0.
    until more = 8 or sunHeight(pause + 1050) > 8 { set more to more + 1. set pause to pause + 360 / rate. }
    say(more + " more orbits, sun " + round(sunHeight(pause + 1050)) + " deg high at the landing in " + round((pause + 1050) / 60) + " min").
    if pause > 90 {
        wait until steeringmanager:angleerror < 2 or time:seconds - ts > 500.
        set kuniverse:timewarp:mode to "RAILS".
        local goOn is time:seconds + pause - 60.
        kuniverse:timewarp:warpto(goOn).
        wait until time:seconds > goOn.
        wait until kuniverse:timewarp:issettled.
    }
    local one is tagged("ship_sea")[0].
    lock steering to lookdirup(-ship:velocity:orbit, up:vector).
    wait until mod(shipPoint:lng - ship:longitude + 720, 360) < leadAngle.
    if addons:tr:available { addons:tr:resetdescentprofile(entryAngle). addons:tr:settarget(shipPoint). }
    press(one, "enable actuate out").
    wait 4.
    one:activate.
    mark("DEORBIT BURN").
    set ts to time:seconds.
    local beyond is 999.
    lock throttle to (choose 0.3 if beyond < 15 else 0.7).
    until beyond < rangeFix or periapsis < -100000 or time:seconds - ts > 90 {
        // The predicted landing point comes back along the orbit until it reaches the goal. As long as the ship would only graze
        // the atmosphere the prediction jumps around the planet and says nothing.
        if addons:tr:hasimpact and periapsis < 45000 { set beyond to mod(addons:tr:impactpos:lng - shipPoint:lng + 900, 360) - 180. }
        flightRow(0).
        wait 0.
    }
    lock throttle to 0.
    one:shutdown.
    press(one, "disable actuate out").
    say("deorbit burn " + round(time:seconds - ts, 1) + " s, periapsis " + km(periapsis) + ", " + round(ship:mass) + " t, landing point " + round(beyond, 2) + " deg from the goal").
    wait 3.
    lock steering to bellyFirst().
    if altitude > 90000 {
        wait until steeringmanager:angleerror < 3 or time:seconds - ts > 90.
        set kuniverse:timewarp:mode to "RAILS".
        set kuniverse:timewarp:rate to 50.
        wait until altitude < 88000.    // time to line up again before the air begins
        kuniverse:timewarp:cancelwarp().
        wait until kuniverse:timewarp:issettled.
    }
    wait until altitude < 70000.
    mark("REENTRY").
    set steeringmanager:maxstoppingtime to 3.
    rcs on.      // the thrusters steer while the air is thin, and help the flaps further down
    setFlaps(flapFwd, flapAft, 30).
    local steering4 is 0.
    for p in ship:parts { if p:hasmodule("ModuleSEPControlSurface") and not p:getmodule("ModuleSEPControlSurface"):getfield("pitch") { set steering4 to steering4 + 1. } }
    say(steering4 + " flaps steer, RCS on").
    say("reentry at " + round(ship:velocity:surface:mag) + " m/s, " + round(-verticalspeed) + " m/s down").
    // time warp until the heating starts
    set kuniverse:timewarp:mode to "PHYSICS".
    set kuniverse:timewarp:rate to 3.
    local warpFrom is time:seconds.
    when altitude < 58000 or time:seconds - warpFrom > 20 and steeringmanager:angleerror > 20 then { kuniverse:timewarp:cancelwarp(). }
    shipLanding().
}

// The place of the ship's simulated catch: in the sea straight in front of the launch pad. The first water deep enough on the way
// east from the pad, and a little further out.
function seaCatchPoint {
    local east is padLng.
    until east > padLng + 0.6 or (latlng(padLat, east):terrainheight < -8 and latlng(padLat, east + 0.03):terrainheight < -8) { set east to east + 0.005. }
    return latlng(padLat, east + 0.03).
}

// Flown like the real one: it comes in almost empty, falls belly first and steers with its flaps, flips 500 m above the tower
// on three engines. In front of the tower it hovers, slides in between the arms and shuts down when they
// hold it. Without a GO for the tower it does the same over the sea; there the flight termination system ends the flight.
function shipLanding {
    local sea is tagged("ship_sea").
    local tank is sea[0]:parent.
    local armsAlt is 124.
    if exists(dir + "arms_alt.txt") { set armsAlt to open(dir + "arms_alt.txt"):readall:string:trim:tonumber(124). }
    local holdAlt is armsAlt + 5.7 + 0.64 - shipPins.   // of the middle of the tank when the catch pins sit on the raised rails
    local flipAlt is armsAlt + 25 + 500.             // 500 m above the top of the tower
    local course is bearing(horiz(ship:velocity:surface)).
    local slope is 0.
    local fast is 0.
    local ventEngine is 0.
    for e in ship:engines { if e:name:contains("SHIP.CORE") { set ventEngine to e. } }
    for e in tagged("ship_vac") { e:shutdown. }
    local venting is ventEngine:istype("Engine") and ship:mass > landingMass.
    if venting { ventEngine:activate. lock throttle to 1. }
    say("landing point " + round(shipPoint:lat, 4) + ", " + round(shipPoint:lng, 4) + ", water " + round(-shipPoint:terrainheight) + " m deep; venting " + venting + ", " + round(ship:mass, 1) + " t").
    function offTo { parameter back. return horiz(shipPoint:altitudeposition(altitude) - tank:position) - heading(lastCourse, 0):vector * back. }

    // Gliding: the ship computes its own way to the gate, with the angle to the air stream and the banking it has planned. The angle
    // sets how far it comes. The bank swings it to one side until it points too far past the gate, then to the other.
    local air is list().        // kg/m3, every km
    for i in range(0, 73) { air:add(choose body:atm:altitudepressure(i * 1000) * constant:atmtokpa * 1000 * body:atm:molarmass / constant:idealgas / max(100, body:atm:alttemp(i * 1000)) if i < 70 else 0). }
    local size is choose 1 if block3 else 0.93.      // Block 2 is a little smaller
    local machAt is list(0, 215, 240, 260, 280, 300, 330, 360, 400, 450, 500, 600, 700, 800, 950, 9999).   // m/s
    local machDrag is list(1, 1, 1.12, 1.28, 1.6, 2.1, 2.65, 2.35, 2.05, 1.75, 1.55, 1.27, 1.14, 1.08, 1.03, 1.03).
    function machFix {
        parameter speed.
        local i is 1.
        until speed < machAt[i] or i = 15 { set i to i + 1. }
        return machDrag[i - 1] + (machDrag[i] - machDrag[i - 1]) * (speed - machAt[i - 1]) / (machAt[i] - machAt[i - 1]).
    }
    function bankPlan { parameter speed. return turnBank * clamp((turnFrom - speed) / 150, 0, 1) * clamp((speed - turnTill) / 150, 0, 1). }
    function anglePlan { parameter speed, more. return clamp(min(88, 65 + max(0, 900 - speed) / 30) + more, 45, 88). }
    local gate is latlng(shipPoint:lat + gateNorth / body:radius * constant:radtodeg, shipPoint:lng + gateEast / body:radius * constant:radtodeg).
    local more is 0.            // deg on top of the planned angle
    local bankSide is 0.
    local turns is 0.
    local gap is 0.
    local side is 0.
    // the flight ahead, a few steps at a time: once with the angle as it is, once 4 deg flatter
    local simRun is 0.
    local simAlt is 0.
    local simDown is 0.
    local simFast is 0.
    local simWay is 0.
    local simFrom is list(0, 0, 0, 0, 0).    // altitude, vertical, horizontal speed, distance to the gate, share of the planet's turning
    local simFirst is 0.
    function simStart {
        set simAlt to simFrom[0]. set simDown to simFrom[1]. set simFast to simFrom[2]. set simWay to 0.
    }
    function simSteps {
        parameter many.
        local tilt is more - 4 * simRun.
        local heavy is ship:mass * 1000 / size.
        local spin is 2 * constant:pi / body:rotationperiod.
        for i in range(0, many) {
            if simAlt <= gateAlt { return true. }
            local speed is sqrt(simDown ^ 2 + simFast ^ 2).
            local step is choose 4 if speed > 700 else 2.
            local low is floor(simAlt / 1000).
            local thick is choose 0 if low >= 71 else air[low] + (air[low + 1] - air[low]) * (simAlt / 1000 - low).
            local a is anglePlan(speed, tilt).
            local s is sin(a).
            local c is cos(a).
            local onBelly is choose 151.2 * s if s < 0.906 else 137 - (s - 0.906) * 74.   // m2, measured
            local stream is 0.5 * thick * speed ^ 2 * machFix(speed) / heavy.
            local drag is stream * (onBelly * s + 21 * c * c).
            local lift is stream * (onBelly * c - 21 * c * s) * cos(bankPlan(speed)).
            local far is body:radius + simAlt.
            local ax is (-drag * simFast - lift * simDown) / speed - simFast * simDown / far.
            local ay is (-drag * simDown + lift * simFast) / speed - body:mu / far ^ 2 + (simFast + spin * far * simFrom[4]) ^ 2 / far.
            set simWay to simWay + (simFast + ax * step / 2) * step * body:radius / far.
            set simAlt to simAlt + (simDown + ay * step / 2) * step.
            set simFast to max(1, simFast + ax * step).
            set simDown to simDown + ay * step.
        }
        return false.
    }
    local bankLog is dir + "bank.csv".
    if exists(bankLog) { deletepath(bankLog). }
    log "t,alt,speed,down,east,north,bankTo,bank,bankReal,angleTo,angleReal,gap,side,course,falling,mass,q" to bankLog.
    local nextBank is 0.
    function bankRow {
        parameter wantBank, wantAngle, falling.
        if time:seconds < nextBank { return. }
        set nextBank to time:seconds + 1.
        local along is unit(ship:velocity:surface).
        local nose is vxcl(along, ship:facing:forevector).
        local o is offTo(0).
        local e is vcrs(up:vector, north:vector).
        log list(round(missiontime, 1), round(altitude), round(ship:velocity:surface:mag), round(-verticalspeed), round(-vdot(o, e)), round(-vdot(o, north:vector)), round(wantBank, 1), round(bankAngle, 1),
            round(arctan2(vdot(nose, vcrs(up:vector, along)), vdot(nose, vxcl(along, up:vector))), 1), round(wantAngle, 1), round(vang(along, ship:facing:forevector), 1), round(gap), round(side),
            round(course), falling, round(ship:mass, 1), round(ship:q, 4)):join(",") to bankLog.
    }
    local lastT is time:seconds.
    local fresh is true.
    until altitude < gateAlt {
        local speed is ship:velocity:surface:mag.
        set course to bearing(horiz(ship:velocity:surface)).
        local away is vang(ship:position - body:position, gate:position - body:position) * constant:degtorad * body:radius.
        local turnBy is bearing(horiz(gate:position)) - course.
        set side to away * sin(turnBy).
        if fresh {
            set simFrom to list(altitude, verticalspeed, groundspeed, away * cos(turnBy), sin(course)).
            set simRun to 0.
            simStart().
            set fresh to false.
        } else if simSteps(8) {
            if simRun = 0 { set simFirst to simWay. set simRun to 1. simStart(). }
            else {
                set gap to simFrom[3] - simFirst.
                set more to clamp(more - clamp(gap / max(50, (simWay - simFirst) / 4) * 0.5, -3, 3), -18, 23).
                set fresh to true.
            }
        }
        local dt is time:seconds - lastT.
        set lastT to time:seconds.
        local much is bankPlan(speed).
        local bankTo is 0.
        if much > 1 {
            if bankSide = 0 { set bankSide to choose 1 if side >= 0 else -1. }
            if side * bankSide < 0 and abs(side) > 2500 * clamp((speed - 900) / 900, 0.25, 1) {
                set bankSide to -bankSide.
                set turns to turns + 1.
                say("banks to the " + (choose "right" if bankSide > 0 else "left") + " at " + km(altitude) + ", " + round(speed) + " m/s, " + round(side) + " m to the side").
            }
            set bankTo to much * bankSide.
        } else if speed < turnTill { set bankTo to clamp(side / 1000 * 15, -25, 25). }
        local angleTo is anglePlan(speed, more).
        set entryAngle to entryAngle + clamp(angleTo - entryAngle, -1.5 * dt, 1.5 * dt).
        set bankAngle to bankAngle + clamp(bankTo - bankAngle, -4 * dt, 4 * dt).
        set fast to max(fast, ship:q).
        if venting and ship:mass < landingMass { set venting to false. ventEngine:shutdown. lock throttle to 0. say("vented down to " + round(ship:mass, 1) + " t at " + km(altitude)). }
        bankRow(bankTo, angleTo, 0).
        flightRow(sqrt(gap ^ 2 + side ^ 2) * (choose 1 if gap > 0 else -1)).
        wait 0.
    }
    say("falling at " + km(altitude) + ", " + round(ship:velocity:surface:mag) + " m/s, " + round(horiz(gate:altitudeposition(altitude)):mag) + " m from the gate, " + turns + " bank reversals, " + round(more, 1) + " deg more than planned, " + round(ship:mass, 1) + " t").

    // Falling: the ship is round, rolling it moves it nowhere. What pushes it sideways is its nose above or below square to the air.
    // So the nose turns to where it has to go: right, over the sea, until it points back to the tower.
    set course to bearing(horiz(ship:facing:forevector)).
    local nosy is 90 - vang(ship:facing:forevector, ship:velocity:surface).     // deg from square to the air, + pushes it to where the nose points
    function skydive {
        local along is unit(ship:velocity:surface).
        local n is along * sin(nosy) + unit(vxcl(along, heading(course, 0):vector)) * cos(nosy).
        return lookdirup(n, angleaxis(shieldTurn, n) * vxcl(n, along):normalized).
    }
    lock steering to skydive().
    function flipAt {   // 500 m above the tower, higher only if it could not stop from there
        local acc is max(1, 0.9 * 3 * shipRaptor / ship:mass - gravity()).
        return max(flipAlt, holdAlt + 10 - verticalspeed * 2.1 + verticalspeed ^ 2 / 2 / acc).
    }
    local tankAlt is altitude.
    local checked is false.
    until tankAlt < flipAt() {
        set tankAlt to body:altitudeof(tank:position).
        local off is offTo(flipThrow).
        local hs is horiz(ship:velocity:surface).
        local tgo is max(4, (tankAlt - flipAlt) / max(60, -verticalspeed * 0.85)).
        local ah is off * (6 / tgo ^ 2) - hs * (4 / tgo).
        local dt is min(0.5, time:seconds - lastT).
        set lastT to time:seconds.
        // the share of it, and of the weight, that has to come from the side of the air stream
        local along is unit(ship:velocity:surface).
        local wanted is vxcl(along, up:vector * gravity() + ah).
        local to is horiz(wanted).
        local drag is ship:q * constant:atmtokpa * 1000 * 132 * size * machFix(ship:velocity:surface:mag) / (ship:mass * 1000).
        if towerShip and not checked and tankAlt < 8000 {
            // Still time to turn away: without a GO it comes down over the sea and does the catch without a tower.
            set checked to true.
            set towerShip to ah:mag < 5.2 and vang(ship:facing:forevector, skydive():forevector) < 20 and ship:mass > 58.
            say("check 1: " + (choose "GO for the tower" if towerShip else "NO GO, over the sea instead") + ", " + round(off:mag) + " m from the flip point, needs " + round(ah:mag, 1) + " m/s2, " + round(ship:mass, 1) + " t").
            if not towerShip { set shipPoint to seaCatchPoint(). }
        }
        local goal is choose bearing(to) if tankAlt > 2300 and to:mag > 0.8 else lastCourse.
        local turnBy is mod(goal - course + 540, 360) - 180.
        if tankAlt > 2300 and turnBy < -120 { set turnBy to turnBy + 360. }     // always the way round by the south
        set course to mod(course + clamp(turnBy, -5.8 * dt, 5.8 * dt) + 360, 360).
        local askFor is arcsin(clamp(vdot(wanted, unit(vxcl(along, heading(course, 0):vector))) / max(1, drag) * 1.05, -0.94, 0.94)).
        set nosy to nosy + clamp(clamp(askFor, -27, 27) - nosy, -4 * dt, 4 * dt).
        bankRow(turnBy, 90 - nosy, 1).
        if venting and ship:mass < landingMass { set venting to false. ventEngine:shutdown. lock throttle to 0. say("vented down to " + round(ship:mass, 1) + " t at " + km(altitude)). }
        flightRow(off:mag).
        wait 0.
    }
    if venting { ventEngine:shutdown. }

    mark("LANDING FLIP").
    local flipFrom is time:seconds.
    say("flip " + round(tankAlt - armsAlt - 25) + " m above the tower, " + round(-verticalspeed) + " m/s down, " + round(groundspeed) + " m/s sideways, " + round(offTo(flipThrow):mag) + " m from the flip point, " + round(ship:mass, 1) + " t, highest air pressure " + round(fast, 2) + " atm").
    local thr is 0.3.
    local aim is ship:facing:forevector.
    local roof is ship:facing:topvector.
    lock throttle to thr.
    for e in sea { e:activate. }
    setFlaps(10, 80, 15).    // nose flaps spread, tail flaps folded: the air lifts the nose and lets the tail drop
    rcs on.
    set steeringmanager:maxstoppingtime to 8.
    set steeringmanager:pitchpid:ki to 0.   // it would add up during the long turn and carry the ship past the vertical
    set steeringmanager:yawpid:ki to 0.
    // The steering believes the engines turn the ship 3.5 times harder than they do. Its pushes come out too weak and too late,
    // and the ship sways to and fro every 6 s. Told the real strength it holds still.
    set steeringmanager:pitchtorquefactor to 0.28.
    set steeringmanager:yawtorquefactor to 0.28.
    set steeringmanager:pitchts to 1.
    set steeringmanager:yawts to 1.
    // The steering turns the ship at as many deg/s as it is told to be deg away. The engines can slow the turn only so fast,
    // measured 38 deg/s per second at full thrust and full swivel, so it is never told to turn faster than it can stop again.
    local fastest is 58.        // deg/s
    function turnTo {
        parameter to.
        local nose is ship:facing:forevector.
        local away is vang(nose, to).
        if away < 1 { return to. }
        local braking is max(3, 34 * thr * (choose sea[0]:gimbal:limit / 100 if sea[0]:hasgimbal else 1)).
        local pace is min(fastest, choose away if away < braking else sqrt(2 * braking * away - braking ^ 2)).
        if pace >= away { return to. }
        return nose * cos(pace) + vxcl(nose, to):normalized * sin(pace).
    }
    lock steering to lookdirup(turnTo(aim), roof).
    local upright is false.
    local calm is false.        // the swing of the flip is over
    local lit is 3.
    local done is false.
    local go is true.
    local sliding is false.
    local closing is false.
    local lowering is false.
    local sitting is false.
    local closedAt is 0.
    local stillSince is time:seconds.
    // Ten times a second: how the ship turns, and what it is told, in the plane of the fall (+ is east) and across it.
    local flipLog is dir + "flip.csv".
    if exists(flipLog) { deletepath(flipLog). }
    log "t,z,tiltE,tiltN,rateE,rateN,aimE,aimN,wantP,wantY,thr,vE,vN,vDown,offE,offN,mass,gimbal" to flipLog.
    local nextFlip is 0.
    function flipRow {
        if time:seconds < nextFlip or time:seconds - flipFrom > 40 { return. }
        set nextFlip to time:seconds + 0.09.
        local u is up:vector.
        local n is north:vector.
        local e is vcrs(u, n).
        local f is ship:facing:forevector.
        local w is ship:angularvel * constant:radtodeg.
        local o is offTo(0).
        local vel is ship:velocity:surface.
        log list(round(time:seconds - flipFrom, 2), round(body:altitudeof(tank:position) - holdAlt, 1), round(arctan2(vdot(f, e), vdot(f, u)), 1), round(arctan2(vdot(f, n), vdot(f, u)), 1),
            round(vdot(w, n), 1), round(vdot(w, e), 1), round(arctan2(vdot(aim, e), vdot(aim, u)), 1), round(arctan2(vdot(aim, n), vdot(aim, u)), 1),
            round(steeringmanager:pitchpid:output, 3), round(steeringmanager:yawpid:output, 3), round(thr, 2), round(vdot(vel, e), 1), round(vdot(vel, n), 1), round(-verticalspeed, 1),
            round(vdot(o, e), 1), round(vdot(o, n), 1), round(ship:mass, 1), round(sea[0]:gimbal:limit)):join(",") to flipLog.
    }
    until done or ship:status = "LANDED" and not closing or ship:status = "SPLASHED" or time:seconds - flipFrom > 110 {
        local z is body:altitudeof(tank:position) - holdAlt.
        local off is offTo(0).
        local hs is horiz(ship:velocity:surface).
        local tilt is vang(ship:facing:forevector, up:vector).
        local speed is -verticalspeed.
        if not upright {
            // the engines swing the tail down at full thrust
            set aim to up:vector.
            set thr to choose 0.3 if time:seconds - flipFrom < 0.3 else 1.
            if tilt < 40 {
                set upright to true.
                setFlaps(60, 60, 30).
                say("upright after " + round(time:seconds - flipFrom, 1) + " s, " + round(z) + " m above the catch height, " + round(speed) + " m/s down, " + round(groundspeed) + " m/s sideways, " + round(off:mag) + " m off").
            }
        }
        // Only the flip needs the engines' full 15 deg of swivel. After it a little is enough, more makes them jerk to and fro.
        if upright and not calm and tilt < 20 and ship:angularvel:mag < 0.14 { set calm to true. }
        if calm {
            local part is 70.
            for e in sea { if e:hasgimbal and e:gimbal:limit <> part { set e:gimbal:limit to part. } }
        }
        if upright {
            // Down to a hover in front of the open arms (over the sea: a little above the catch height), then in between them.
            local ready is off:mag < 1.5 and hs:mag < 0.8.
            if towerShip and go and not sliding {
                if z < 14 and off:mag < 4 and hs:mag < 1.5 and abs(speed) < 1.5 and abs(steeringmanager:rollerror) < 6 {
                    set sliding to true.
                    set shipPoint to shipSpot.
                    set off to offTo(0).
                    set slideWay to horiz(off):normalized.
                    say("check 2: GO for the catch, " + round(z, 1) + " m above the rails, " + round(off:mag, 1) + " m to the middle of the arms, " + round(ship:mass, 1) + " t").
                } else if ship:mass < ship:drymass + 5.2 {
                    set go to false.
                    set shipPoint to besideTower(150).
                    set off to offTo(0).
                    mark("CATCH ABORTED").
                    say("check 2: NO GO, down beside the tower, " + round(ship:mass, 1) + " t").
                }
            }
            local stay is choose -0.5 if ready or z < 1.5 else 4.
            if towerShip {
                // it comes from behind the tower: well above it until it is past
                set stay to choose 1.5 + max(0, off:mag - 2) if sliding and off:mag < 8 else choose 10 if sliding else 10 + clamp(3 * (off:mag - 32), 0, 60).
                if closing {
                    if time:seconds - closedAt > 9.5 and (off:mag < closeWithin(3, 1.1, ship:mass < ship:drymass + 2) and hs:mag < calmWithin(time:seconds - closedAt - 9.5) or ship:mass < ship:drymass + 1) { set lowering to true. }
                    if lowering { set stay to -1. }
                }
                if not go { set stay to choose 10 if off:mag > 40 else z - max(0, alt:radar - 25). }
            }
            local av is 0.
            if speed > 5 and z > stay + 1 { set av to gravity() + (speed ^ 2 - 4) / 2 / max(1, z - stay). }
            else { set av to gravity() + (clamp(-0.4 * (z - stay), -3, 6) - verticalspeed) * 1.2. }
            // The ship leans over later than it is told and overshoots: it steers by where it will be, and takes the lean it still has into account.
            local push is horiz(ship:facing:forevector) * gravity() / max(0.7, vdot(ship:facing:forevector, up:vector)).
            local ah is v(0, 0, 0).
            if speed > 10 {
                local tgo is max(6, 2 * z / (speed + 2)).
                set ah to off * (6 / tgo ^ 2) - hs * (4 / tgo).
                set ah to ah - (push * av / gravity() - ah) * 0.1.
            } else {
                local soon is off - hs * 1.2.
                set ah to (unit(soon) * min(min(choose 7 if sliding else 12, 0.3 * soon:mag), sqrt(1.6 * soon:mag)) - hs) * 0.6 + learn(off, 0.02).
            }
            local most is max(6, av) * tan(choose 14 if z > 120 else choose 15 if z > 15 else choose 3 if closing and off:mag < 1.5 else choose 7 if sliding else 12).
            if ah:mag > most { set ah to ah:normalized * most. }
            set aim to (up:vector * max(4, av) + ah):normalized.
            set roof to angleaxis(shieldTurn, aim) * vxcl(aim, heading(shipAway, 0):vector):normalized.    // turned like on the pad: catch pins over the rails
            // To the tower on all three engines until it hangs in the arms: they push through the middle. Two of them sit off center,
            // the ship had to lean 8 deg just to stay in place. Over the sea three, two and one for the last moment.
            if not towerShip and lit = 3 and speed < 35 and av * ship:mass < 2 * shipRaptor * 0.85 { set lit to 2. sea[2]:shutdown. say("2 engines, " + round(z) + " m above the catch height"). }
            if not towerShip and lit = 2 and ready and z < 1.5 and abs(speed) < 1.5 { set lit to 1. sea[1]:shutdown. say("1 engine, " + round(z, 1) + " m above the catch height"). }
            set thr to clamp(av * ship:mass / max(1, ship:availablethrust) / max(0.7, cos(tilt)), 0.05, 1).
            if towerShip {
                if sliding and not closing and z < 12 and inLine(off, 5) {
                    set closing to true.
                    set closedAt to time:seconds.
                    if exists(dir + "caught.txt") { deletepath(dir + "caught.txt"). }
                    log "close" to dir + "tower.txt".
                    say("arms closing, " + round(z, 1) + " m above the rails, " + round(off:mag, 2) + " m off, " + round(ship:mass, 1) + " t").
                }
                // held: no more steering, the weight goes onto the rails, then the engines go out
                if not (closing and z < 2.6 and exists(dir + "caught.txt")) { set stillSince to time:seconds. }
                else { set aim to ship:facing:forevector. set thr to min(thr, 0.4). }
                if time:seconds - stillSince > 0.7 { set sitting to true. }
                if sitting or closing and z < -4 { set done to true. }
            }
            else if z < 0.3 and (ready or z < -4) { set done to true. }
        }
        flipRow().
        flightRow(off:mag).
        wait 0.
    }
    local z is body:altitudeof(tank:position) - holdAlt.
    lock throttle to 0.
    for e in sea { e:shutdown. }
    unlock steering.
    local off is offTo(0).
    // only a catch if the arms could really have held it: over the point and slow (not when it ran out of fuel)
    local caught is sitting or not towerShip and done and off:mag < 3 and abs(verticalspeed) < 3 and groundspeed < 2.
    if caught { mark(choose "SHIP CATCH" if towerShip else "SIMULATED CATCH"). }
    say((choose (choose "caught by the tower" if towerShip else "simulated catch") if caught else "no catch") + ", engines off after " + round(time:seconds - flipFrom, 1) + " s: " + round(z, 1) + " m above the catch height, " + round(off:mag, 1) + " m off, " + round(-verticalspeed, 1) + " m/s down, " + round(groundspeed, 1) + " m/s sideways, tilt " + round(vang(ship:facing:forevector, up:vector), 1) + " deg, " + round(ship:mass, 1) + " t").
    if towerShip { return. }
    wait 1.5.
    say("flight termination, " + round(altitude) + " m above the sea").
    if homeconnection:isconnected { log "1" to dir + "fts_ship.txt". }
}

// ---------------------------------------------------------------- booster
local impactGeo is ship:geoposition.
function updateImpact {
    if addons:tr:available and kuniverse:activevessel = ship and addons:tr:hasimpact { set impactGeo to addons:tr:impactpos. return. }
    // without the Trajectories mod: a free fall over the turning planet
    local g is gravity().
    local tf is max(0, (verticalspeed + sqrt(verticalspeed ^ 2 + 2 * g * max(0, altitude))) / g).
    set impactGeo to body:geopositionof(ship:position + horiz(ship:velocity:surface) * tf).
}
local goal is seaPoint.
function missVec { updateImpact(). return horiz(goal:position - impactGeo:position). }
function bearing { parameter vec. return mod(360 + arctan2(vdot(vec, vcrs(up:vector, north:vector)), vdot(vec, north:vector)), 360). }

// The thrust never pushes exactly through the middle: without this the vehicle hangs beside its goal for good, half a metre and more.
// In the hover it learns slowly how much it has to push against that.
local learned is v(0, 0, 0).
local learnedAt is 0.
function learn {
    parameter off, gain.
    local dt is time:seconds - learnedAt.
    set learnedAt to time:seconds.
    // only once it has arrived: what is left of the way in is no push
    if dt < 0.5 and off:mag < 1.5 and groundspeed < 0.5 { set learned to horiz(learned + off * gain * dt). }
    if learned:mag > 0.35 { set learned to learned:normalized * 0.35. }
    return learned.
}
// How far off the middle the arms may close: 0.3 m, and more the longer it has been waiting or when the propellant runs out.
local lineUpFrom is 0.
local slideWay is v(1, 0, 0).      // from the front of the arms to their middle
// The arms need almost 10 s to close, so they start while the vehicle is still coming in: as soon as it is in line between them.
function inLine {
    parameter off, near.
    return off:mag < near and vxcl(slideWay, off):mag < 0.8 and vxcl(slideWay, horiz(ship:velocity:surface)):mag < 0.5.
}
// How fast it may still swing when it lowers itself: closed arms push at it, so it never stands quite still. Waiting only costs propellant.
function calmWithin {
    parameter waited.
    return min(1.3, 0.5 + 0.2 * max(0, waited)).
}
function closeWithin {
    parameter patience, most, hurry.
    if hurry { return most. }
    if lineUpFrom = 0 { set lineUpFrom to time:seconds. }
    return min(most, 0.3 + 0.15 * max(0, time:seconds - lineUpFrom - patience)).
}

function flyBooster {
    // Still on the pad: remember where the tower's arms will hold the booster. It hangs over the mount it started from, higher up,
    // turned the same way, so that the two pins under the grid fins come to rest on the rails of the arms.
    local tank is tagged("core")[0].
    local fin is tagged("gridfin")[0].
    local catching is towerCatch and tagged("arms"):length > 0.
    local spot is body:geopositionof(tank:position).
    local finTo is 0.
    local catchAlt is 0.
    local beside is spot.
    local gate is spot.
    local fallTo is spot.
    local towerPad is "".
    if catching {
        set catchAlt to body:altitudeof(tagged("arms")[0]:position) + 5.7 + 0.64 - boosterPins.   // of the middle of the tank, pins on the raised rails
        set finTo to bearing(horiz(fin:position - tank:position)).
        // It falls towards a point well in front of the tower, on the open side of the arms, and only goes to the tower while the
        // landing burn works. Without a GO it comes down beside the tower.
        local away is horiz(tagged("mount")[0]:position - tagged("tower_core")[0]:position):normalized.
        set beside to body:geopositionof(tank:position + away * 130).
        set fallTo to body:geopositionof(tank:position + away * 90).
        // In front of the open arms: here it comes straight down, waits with its engines just above them, sinks between them,
        // steadies itself and only then moves over into the arms.
        set gate to body:geopositionof(tank:position + away * 30).
        set towerPad to "pad_core=TOWER;" + spot:lat + ";" + spot:lng + ";" + catchAlt + ";" + bearing(away).   // for the camera at the tower
    }
    wait until tagged("upper"):length = 0 and tagged("mount"):length = 0.
    if exists(dir + "webcast.txt") { for line in open(dir + "webcast.txt"):readall:string:split(nl) { if line:startswith("t0=") { set t0 to line:substring(3, line:length - 3):tonumber(t0). } } }
    set ship:name to "Super Heavy".
    local thr is 0.3.   // the center three have been burning since MECO and go on through the flip into the boostback
    lock throttle to thr.
    sas off. rcs on.
    lock steering to lookdirup(ship:velocity:surface, ship:facing:topvector).
    say("separated at " + km(altitude) + ", " + round(ship:mass) + " t, fuel " + round(boosterFuel() * 100) + " %, " + tagged("booster_engines")[0]:getmodule("ModuleSEPEngineSwitch"):getfield("mode")).
    set goal to seaPoint.
    // braking against its motion brings the booster down before the point where it would fall
    function aimFor { parameter p. return body:geopositionof(p:position + unit(horiz(p:position)) * brakeShort). }
    set goal to aimFor(choose fallTo if catching else seaPoint).
    // turn around the long axis that brings the fins back to where they were on the pad
    local finDir is vxcl(ship:facing:forevector, fin:position - tank:position):normalized.
    local offTurn is vang(finDir, ship:facing:topvector) * (choose 1 if vdot(vcrs(finDir, ship:facing:topvector), ship:facing:forevector) > 0 else -1).
    if vang(angleaxis(offTurn, ship:facing:forevector) * finDir, ship:facing:topvector) > 5 { set offTurn to -offTurn. }
    function rolled {   // direction for the booster's top, for the nose direction n
        parameter n.
        return angleaxis(offTurn, n) * vxcl(n, heading(finTo, 0):forevector):normalized.
    }
    // Flip at once: the three center engines swing it over the top while it still climbs, the boostback follows without a pause.
    set steeringmanager:maxstoppingtime to 10.
    local m is missVec().
    local home is unit(horiz(goal:position)).
    local flipDir is ship:facing:forevector.
    lock steering to lookdirup(flipDir, ship:facing:topvector).
    local ts is time:seconds.
    local lastT is ts.
    local ang is vang(flipDir, home).
    local rate is 0.
    local seen is false.
    local aimed is false.
    until vang(ship:facing:forevector, home) < 25 or time:seconds - ts > 45 {
        local dt is time:seconds - lastT.
        set lastT to time:seconds.
        if vang(ship:facing:forevector, flipDir) < 25 { set rate to min(20, rate + 12 * dt). } else { set rate to 0. }
        set ang to max(4, ang - rate * dt).
        set flipDir to home * cos(ang) + up:vector * sin(ang).
        set thr to choose 0.3 if time:seconds - ts < 0.7 else 1.
        if not seen and time:seconds - ts > 1 {
            kuniverse:forceactive(ship).
            set seen to true.
        }
        if seen and not aimed and kuniverse:activevessel = ship {   // Trajectories only listens to the active vessel
            set aimed to true.
            if addons:tr:available { addons:tr:settarget(goal). set addons:tr:retrograde to true. }
        }
        flightRow(missVec():mag).
        wait 0.
    }
    say("flip took " + round(time:seconds - ts, 1) + " s, " + km(altitude) + ", engines: " + engineMode("Middle")).
    set steeringmanager:maxstoppingtime to 4.
    mark("BOOSTBACK").
    longRange().
    local checked is not catching.
    function firstCheck {
        // Up to here the booster would come down in the ocean, and that is where it goes if anything is wrong.
        set checked to true.
        local trouble is "".
        if boosterFuel() < (choose 0.06 if block3 else 0.1) { set trouble to trouble + " fuel " + round(boosterFuel() * 100, 1) + " %,". }
        if ship:availablethrust < (choose 1500 if block3 else 5000) { set trouble to trouble + " engines " + round(ship:availablethrust) + " kN,". }
        if vang(ship:facing:forevector, flipDir) > 30 { set trouble to trouble + " attitude,". }
        if trouble = "" {
            say("check 1: GO for the tower, fuel " + round(boosterFuel() * 100, 1) + " %, " + km(missVec():mag) + " to go").
            mark("GO FOR CATCH").
        } else { toOcean(trouble). }
    }
    // Block 3 burns back on all 33 engines, then the 13 inner ones, then the center three. Each ring goes out engine by engine (RaptorStart.cs).
    local rings is 0.       // steps still to go, 0 = no change of engines
    local ringOff is 0.
    local ringFrom is time:seconds.
    function stepDown {
        parameter toGo.
        if rings = 3 { if time:seconds - ringFrom > 0.95 { say("boostback on 33 engines: " + engineMode("Outer")). set rings to 2. } return. }
        if rings = 0 { return. }
        if ringOff = 0 {
            if toGo < (choose 60000 if rings = 2 else 14000) {
                set ringOff to time:seconds.
                if homeconnection:isconnected { log (choose "OuterTwenty" if rings = 2 else "MiddleTen") to dir + "engines.txt". }
            }
        } else if time:seconds - ringOff > (choose 1.45 if rings = 2 else 0.95) {
            set rings to rings - 1.
            set ringOff to 0.
            say("boostback, " + km(toGo) + " to go: " + engineMode(choose "Middle" if rings = 1 else "Center")).
        }
    }
    function burnBack {   // until the booster would come down within this distance of the goal
        parameter stopAt, climb.
        set m to missVec().
        local best is m:mag.
        until m:mag < stopAt or (m:mag > best + 250 and best < 6000) or boosterFuel() < 0.04 {
            set m to missVec().
            if not checked and m:mag < checkShort { firstCheck(). set m to missVec(). set best to m:mag. }
            set best to min(best, m:mag).
            stepDown(m:mag).
            if m:mag > 800 { set flipDir to unit(m) + up:vector * climb. }
            // never quite off while it turns: the engines would go out and light again
            local bend is vang(ship:facing:forevector, flipDir).
            set thr to (choose 0 if bend > 60 else clamp((30 - bend) / 20, 0.3, 1)) * clamp(min(50, (m:mag - stopAt + 60) / 240) / maxAccel(), 0.05, 1).
            flightRow(m:mag).
            wait 0.
        }
        set thr to 0.
    }
    function toOcean {   // the booster gives up the tower
        parameter why.
        say("check 1: NO GO," + why + " landing in the ocean").
        mark("OCEAN LANDING").
        set catching to false.
        set goal to aimFor(seaPoint).
    }
    if block3 { set rings to 3. set ringFrom to time:seconds. }
    burnBack(120, 0.05).
    set rings to 0.
    // Still off: up to three short corrections with the center engines, straight towards the goal.
    engineMode("Center").
    local tries is 0.
    until missVec():mag < 200 or tries = 3 or boosterFuel() < (choose 0.05 if block3 else 0.09) {
        set tries to tries + 1.
        set flipDir to unit(missVec()) + up:vector * 0.35.
        local t1 is time:seconds.
        until vang(ship:facing:forevector, flipDir) < 8 or time:seconds - t1 > 15 { set flipDir to unit(missVec()) + up:vector * 0.35. flightRow(missVec():mag). wait 0. }
        burnBack(100, 0.35).
        say("aim corrected to " + round(missVec():mag) + " m").
    }
    if catching and (missVec():mag > 500 or boosterFuel() < (choose 0.045 if block3 else 0.08)) {
        toOcean(" " + round(missVec():mag) + " m off after the boostback, fuel " + round(boosterFuel() * 100, 1) + " %,").
        engineMode("Middle").
        burnBack(300, 0.35).
    }
    say("boostback done, impact " + round(missVec():mag) + " m from the landing point, " + round(ship:mass) + " t, fuel " + round(boosterFuel() * 100) + " %").
    if dropRing {
        // Only now, with the engines off until the landing burn, the hot staging ring leaves: the booster stands up, the ring goes
        // off upwards and, light as it is, stays behind in the air and falls short of the coast.
        local ts is time:seconds.
        until vang(ship:facing:forevector, up:vector) < 20 or time:seconds - ts > 25 { set flipDir to up:vector. flightRow(missVec():mag). wait 0. }
        local before is missVec():mag.
        tank:getmodule("ModuleDecouple"):doevent("decouple").
        wait 0.2.
        set ship:name to "Super Heavy".
        set ship:type to "Ship".
        kuniverse:forceactive(ship).
        mark("RING SEP").
        wait 3.
        say("hot staging ring dropped at " + km(altitude) + ", engines off, impact " + round(before) + " m off before, " + round(missVec():mag) + " m now, " + round(ship:mass) + " t").
    }
    engineMode("Center").   // the landing burn starts with these three
    if catching { if homeconnection:isconnected { log towerPad to dir + "webcast.txt". } }
    else {
        // the same landing, over the water: the engines end up just above the surface
        set beside to seaPoint.
        set catchAlt to 28.
    }

    // Fall engines first. In the air its top leans to the point it should move to: the grid fins pull it there.
    set steeringmanager:maxstoppingtime to 6.
    // From here the grid fins steer it. The mod has them switched off for all three axes ("true" stands for ignored).
    local fins is 0.
    for f in tagged("gridfin") {
        local surface is f:getmodule("ModuleControlSurface").
        for axis in list("pitch", "yaw", "roll") { if surface:hasfield(axis) { surface:setfield(axis, false). } }
        if surface:hasfield("pitch") and not surface:getfield("pitch") { set fins to fins + 1. }
    }
    say(fins + " grid fins steer").
    // It also rolls to the way it stood on the pad, so that the catch pins point at the rails of the arms.
    function rollOff { return choose vang(vxcl(ship:facing:forevector, ship:facing:topvector), vxcl(ship:facing:forevector, rolled(ship:facing:forevector))) if finTo > 0 else 0. }
    local turned is rollOff().
    set rollError to rollOff@.
    lock steering to lookdirup(up:vector, rolled(up:vector)).
    until verticalspeed < -60 { flightRow(missVec():mag). wait 0.1. }
    say("rolled for the catch pins: " + round(turned) + " deg off before, " + round(rollOff(), 1) + " deg now").
    say("falling, tilt " + round(vang(ship:facing:forevector, up:vector)) + " deg, " + km(altitude) + ", " + round(missVec():mag) + " m off").
    local aim is up:vector.
    lock steering to lookdirup(aim, rolled(aim)).
    local slowAt is 400.    // m above the rails, about 500 m above the ground: end of the hard braking, straight above the point in front of the arms
    local waitAt is 50.     // m above the rails: its engines are just above the arms
    local holdAt is 9.      // m above the rails: height for sliding in between the arms, engines and exhaust far below them
    local closeAt is 2.5.   // m above the rails: the arms start to close, so that the rails come in just below the pins
    local armsTime is 9.5.  // s that the arms need to close
    local slow is 20.       // m/s there
    function over { return body:altitudeof(tank:position) - catchAlt. }
    function landInArms {
        local push13 is 10 * boosterRaptor + 3 * centerRaptor.
        lock steering to lookdirup(aim, rolled(aim)).
        // Drag area in m2, measured on the way down: what slows the booster more than gravity speeds it up.
        local dragArea is 25.
        local lastV is ship:velocity:surface.
        local lastT is time:seconds.
        function stopHeight {
            // m above the rails where a burn from now on would have slowed it down, the falling air pressure and mass included
            local z is over().
            local speed is ship:velocity:surface:mag.
            local down is -verticalspeed / max(1, speed).
            local tons is ship:mass.
            local air is ship:q / max(1, speed ^ 2).
            local n is 0.
            until speed <= slow or z < -3000 or n > 100 {
                local acc is 0.9 * push13 / tons + 0.85 * dragArea * air * speed ^ 2 * 101.325 / tons - 9.75.
                set z to z - (speed - acc / 2) * down.
                set air to air * constant:e ^ ((speed - acc / 2) * down / 5600).
                set speed to speed - acc.
                set tons to tons - 0.9 * push13 / 3240.
                set n to n + 1.
            }
            return z.
        }
        until altitude < 30000 and stopHeight() < slowAt + 60 {
            if time:seconds - lastT > 1 {
                if ship:q > 0.01 {
                    local pull is (ship:velocity:surface - lastV) / (time:seconds - lastT) + up:vector * gravity().
                    local found is clamp(vdot(pull, -ship:velocity:surface:normalized) * ship:mass / (ship:q * 101.325), 8, 80).
                    set dragArea to dragArea * 0.7 + found * 0.3.
                }
                set lastV to ship:velocity:surface.
                set lastT to time:seconds.
            }
            set m to missVec().
            // Without engines the grid fins at its top push harder than the body: it moves to the side its top leans to. Measured in two
            // flights: 147 kN for each degree and atmosphere of dynamic pressure.
            local tgo is max(6, max(0, over()) / max(100, -verticalspeed)).
            local lean is clamp(2 * m:mag / tgo ^ 2 * ship:mass / (147 * max(0.02, ship:q)), 0, 8) * clamp(ship:q * 12, 0, 1).
            set aim to -ship:velocity:surface:normalized * cos(lean) + unit(m) * sin(lean).
            flightRow(m:mag).
            wait 0.
        }
        set m to missVec().
        // Only a booster that is where it should be goes to the tower. Otherwise it stays beside it.
        local go is m:mag < 400 and boosterFuel() > 0.02 and vang(ship:facing:forevector, up:vector) < 25.
        set goal to choose gate if go and catching else beside.
        mark("LANDING BURN").
        say("landing burn " + round(over()) + " m above the arms, " + round(ship:velocity:surface:mag) + " m/s, " + round(m:mag) + " m from its aim in front of the tower, " + round(ship:mass) + " t, fuel " + round(boosterFuel() * 100, 1) + " %, drag area " + round(dragArea) + " m2").
        local braking is true.
        local tenOn is false.
        local tenOut is 0.
        local decided is false.
        local closing is false.
        local sliding is false.
        local between is false.
        local closedAt is 0.
        local lowering is false.
        local sitting is false.
        local stillSince is time:seconds.
        local ts is time:seconds.
        set steeringmanager:maxstoppingtime to 3.
        until (ship:status = "LANDED" and not closing) or ship:status = "SPLASHED" or (go and over() < -3) or time:seconds - ts > 160 {
            local z is over().
            local off is horiz(goal:altitudeposition(body:altitudeof(tank:position)) - tank:position).
            local hs is horiz(ship:velocity:surface).
            if not decided and z < slowAt + 30 {
                set decided to true.
                set go to catching and off:mag < 250 and boosterFuel() > 0.02 and vang(ship:facing:forevector, up:vector) < 25 and rollOff() < 8.
                set goal to choose gate if go else beside.
                if catching and not go { mark("CATCH ABORTED"). }
                set off to horiz(goal:altitudeposition(body:altitudeof(tank:position)) - tank:position).
                say((choose "check 2: GO for catch" if go else choose "check 2: NO GO, landing beside the tower" if catching else "ocean landing") + ": " + round(z) + " m above the arms, " + round(off:mag) + " m from the front of the arms, " + round(-verticalspeed) + " m/s, fuel " + round(boosterFuel() * 100, 1) + " %, pins " + round(rollOff(), 1) + " deg off").
            }
            // Center three, then five and five of the middle ten (RaptorStart.cs), and out again the same way.
            if not tenOn and time:seconds - ts > 0.5 { engineMode("Middle"). set tenOn to true. }
            if braking and tenOut = 0 and z < slowAt + 40 and verticalspeed > -26 and 3 * centerRaptor / ship:mass > 10.6 {     // as soon as it is slow and three can carry it
                set tenOut to time:seconds.
                if homeconnection:isconnected { log "MiddleTen" to dir + "engines.txt". }
            }
            if braking and tenOut > 0 and time:seconds - tenOut > 0.95 {
                engineMode("Center").
                set braking to false.
                set steeringmanager:pitchts to 1.5.
                set steeringmanager:yawts to 1.5.
                say("3 engines, " + round(z) + " m above the arms, " + round(off:mag, 1) + " m off").
            }
            local av is 0.
            local ah is v(0, 0, 0).
            if z > slowAt and verticalspeed < -slow - 1 {
                // even braking to the slow descent, the air does its part; sideways to a stop over the goal in the same time
                local drag is 0.85 * dragArea * ship:q * 101.325 / ship:mass.
                set av to gravity() + (verticalspeed ^ 2 - slow ^ 2) / 2 / max(8, z - slowAt) - drag.
                local tgo is max(3.5, 2 * (z - slowAt) / (slow - verticalspeed)).
                set ah to off * (6 / tgo ^ 2) - hs * (4 / tgo).
            } else {
                // Slow part: straight down over the goal, and stay above the arms until everything is lined up.
                // The booster leans over about two seconds later than it is told, so it steers by where it will be: without that it sways.
                local push is horiz(ship:facing:forevector) * gravity() / max(0.8, vdot(ship:facing:forevector, up:vector)).
                local far is off:mag.
                local fast is choose 4 if sliding else 15.
                local short is boosterFuel() < 0.015.      // no time left for waiting
                if go and not between and z < waitAt + 5 and (far < 3 and hs:mag < 1 or short and far < 8) {
                    set between to true.
                    say("engines just above the arms, " + round(z, 1) + " m above the rails, " + round(far, 1) + " m off, " + round(hs:mag, 1) + " m/s sideways: sinking between them").
                }
                if go and not sliding and between and z < holdAt + 2.5 and (far < 2 and hs:mag < 0.7 or short and far < 5 and hs:mag < 2) {
                    set sliding to true.
                    set goal to spot.
                    set off to horiz(goal:altitudeposition(body:altitudeof(tank:position)) - tank:position).
                    set far to off:mag.
                    set slideWay to off:normalized.
                    say("sliding in, " + round(z, 1) + " m above the rails, " + round(far, 1) + " m to the middle of the arms").
                    // no air to steer in any more: the grid fins lock straight, two of them will carry it
                    for f in tagged("gridfin") {
                        local surface is f:getmodule("ModuleControlSurface").
                        for axis in list("pitch", "yaw", "roll") { if surface:hasfield(axis) { surface:setfield(axis, true). } }
                    }
                    say("grid fins locked").
                }
                local offSoon is off - hs * 0.4.
                set ah to (unit(offSoon) * min(fast, min(0.2 * offSoon:mag, sqrt(1.4 * offSoon:mag))) - hs - push * 0.8) * 0.5 + learn(off, 0.015).
                local stay is holdAt.
                if not sliding { set stay to (choose holdAt if between else waitAt) + 1.2 * max(0, far - 12). }
                else if closing {
                    // Down as soon as the arms are closed: they touch the booster, waiting between them makes it sway. Once it goes, it goes.
                    if time:seconds - closedAt > armsTime and (far < closeWithin(3, 1.1, boosterFuel() < 0.012) and hs:mag < calmWithin(time:seconds - closedAt - armsTime) or boosterFuel() < 0.008) { set lowering to true. }
                    set stay to choose -1 if lowering else closeAt - 1 + max(0, far - 2).
                }
                else if far < 8 { set stay to closeAt - 1 + max(0, far - 2). }     // down on the way in, until the pins are just above the height of the rails
                if not go { set stay to z - max(0, alt:radar - (choose 22 if block3 else 28)). }   // beside the tower down to the ground
                local down is max(-2, min(slow, min(0.35 * (z - stay), sqrt(1.7 * max(0, z - stay))))).    // three engines hardly brake more than they carry
                if stay < 0 or not go { set down to min(down, 0.6 + 0.12 * max(0, z - min(0, stay))). }
                set av to gravity() - down - verticalspeed.
            }
            set av to clamp(av, 1, 60).
            local most is max(6, av) * tan(choose 28 if z > 3000 else choose 16 if z > slowAt else choose 9 if not sliding else choose 5 if not closing or off:mag > 1.5 else 3).
            if ah:mag > most { set ah to ah:normalized * most. }
            set aim to (up:vector * max(4, av) + ah):normalized.
            if ship:velocity:surface:mag > 40 {
                // Fast air holds the booster in line with its motion: against it only as much as the engines can win.
                local back is -ship:velocity:surface:normalized.
                local free is choose 0 if ship:q > 0.45 else min(16, 1.2 / max(0.01, ship:q)).
                local lean is vang(aim, back).
                if lean > free { set aim to (back * cos(free) + vxcl(back, aim):normalized * sin(free)):normalized. }
            }
            set thr to clamp(av / max(0.9, vdot(ship:facing:forevector, up:vector)) * ship:mass / max(1, ship:availablethrust), 0.02, 1).
            if sliding and not closing and z < holdAt + 3 and inLine(off, 6) {
                set closing to true.
                set closedAt to time:seconds.
                if exists(dir + "caught.txt") { deletepath(dir + "caught.txt"). }
                log "close" to dir + "tower.txt".
                say("arms closing, " + round(z, 1) + " m above the rails, " + round(off:mag, 2) + " m off, " + round(-verticalspeed, 1) + " m/s").
            }
            // The engines burn until the booster really sits on the rails (TowerCatch.cs says so), and a moment longer.
            if not (closing and z < 2.6 and exists(dir + "caught.txt")) { set stillSince to time:seconds. }
            else { set aim to ship:facing:forevector. set thr to min(thr, 0.4). }   // held: no more steering, the weight goes onto the rails
            if time:seconds - stillSince > 0.7 { set sitting to true. break. }
            flightRow(off:mag).
            wait 0.
        }
        set thr to 0.
        tagged("booster_engines")[0]:getmodule("ModuleSEPEngineSwitch"):doaction("shutdown engine", true).
        if sitting { say("sitting on the rails, engines off: " + round(over(), 2) + " m above them, " + round(boosterFuel() * 100, 1) + " % fuel"). }
        local off is horiz(goal:altitudeposition(body:altitudeof(tank:position)) - tank:position).
        wait 1.5.
        local held is sitting and abs(over()) < 3.
        mark(choose "CATCH" if held else "LANDING").
        say((choose "caught" if held else choose "not caught" if catching else "down in the ocean") + ": " + round(over(), 2) + " m above the rails, " + round(off:mag, 2) + " m off, tilt " + round(vang(ship:facing:forevector, up:vector), 1) + " deg, " + round(ship:mass) + " t, fuel " + round(boosterFuel() * 100, 1) + " %").
        unlock steering.
        wait (choose 7 if held else 3).   // the rails sink under its weight
        for t in shiplist() { if t:name = "Starship" { kuniverse:forceactive(t). } }
    }
    landInArms().
}
function shiplist { local all is list(). list targets in all. return all. }

// ---------------------------------------------------------------- launch mount
function deluge {   // the water of mount and plate: the first engine on each is the jet, the others are vents
    parameter what.
    local done is 0.
    if tagged("plate"):length = 0 {
        // Pad B has it all in the mount: every engine on it is a jet of water or steam.
        local p is tagged("mount")[0].
        local i is 0.
        until i >= p:modules:length {
            local m is p:getmodulebyindex(i).
            if m:name:contains("ModuleEngines") and m:hasevent(what) { m:doevent(what). set done to done + 1. }
            set i to i + 1.
        }
        return done.
    }
    for p in list(tagged("mount")[0], tagged("plate")[0]) {
        local i is 0.
        until i >= p:modules:length {
            local m is p:getmodulebyindex(i).
            if m:name = "ModuleEnginesFX" { if m:hasevent(what) { m:doevent(what). set done to done + 1. } break. }
            set i to i + 1.
        }
    }
    return done.
}
function comingBack {   // on its way back to the tower; at liftoff the booster is still part of "Starship", and the tower part of it too
    for t in shiplist() { if (t:name = "Super Heavy" or t:name = "Starship" and ship:name = "Launch tower" and t:verticalspeed < -5) and t:distance < 2500 { return true. } }
    return false.
}
function flyMount {
    if tagged("upper"):length = 0 and tagged("core"):length = 0 and (ship:name = "Launch tower" or comingBack()) { return. }   // woken up by the returning booster or ship
    wait until tagged("upper"):length = 0 and tagged("core"):length = 0.
    set ship:name to "Launch tower".
    set ship:type to "Base".
    press(tagged("mount")[0], "close clamps + qd").
    if exists(dir + "tower.txt") { deletepath(dir + "tower.txt"). }
    wait 12.
    for t in list("mount", "plate", "tower_core") {
        for p in tagged(t) {
            local i is 0.
            until i >= p:modules:length {
                local m is p:getmodulebyindex(i).
                if m:name:contains("ModuleEngines") and m:hasevent("shutdown engine") { m:doevent("shutdown engine"). }
                set i to i + 1.
            }
        }
    }
}

// Then it waits for the booster and closes the arms around it.
function flyTower {
    // The landing rails on the arms stand up to meet the catch pins, the booster's weight lowers them later (TowerCatch.cs). They go up
    // right away: the tower sleeps while the booster is far away and wakes up only a few seconds before it slides in.
    if press(tagged("arms")[0], "raise landing rails") { say("landing rails up"). }
    // Caught the booster before: the arms open again for the ship.
    if press(tagged("arms")[0], "open arms") { say("arms open"). }
    if exists(dir + "tower.txt") { deletepath(dir + "tower.txt"). }
    wait until comingBack() or exists(dir + "tower.txt").
    // Water on the mount and the plate under the hovering booster, refilled while it runs.
    local jets is deluge("activate engine").
    for p in list("mount", "plate") { for q in tagged(p) { press(q, "reload water"). } }
    say("deluge on for the catch, " + jets + " jets").
    wait until exists(dir + "tower.txt").
    say("closing the arms").
    press(tagged("arms")[0], "close arms").
    local since is time:seconds.
    wait until exists(dir + "caught.txt") or time:seconds - since > 60.
    wait 3.
    deluge("shutdown engine").
    say("deluge off").
}

if role = "upper" { flyShip(). } else if role = "core" { flyBooster(). } else if role = "mount" { flyMount(). flyTower(). }
