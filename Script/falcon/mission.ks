// Jaguar 9 / Jaguar Heavy (Tundra Exploration parts) mission: countdown, ascent, staging, S2 to orbit, booster recovery.
// Every kOS core runs this file; the core's name tag picks its role:
//   upper          : S2 core. Mission setup window, countdown, ascent, staging, S2 to orbit, drives the webcast overlay.
//   core/side1/2   : booster cores. Get settings from "upper" at launch, take over after separation and land
//                    in the ocean downrange or back on a landing pad (RTLS), or are expended.
//   sat1/sat2      : satellite cores (ComSat crafts). After the release in orbit: open the solar panels and antennas,
//                    point the dish at Kerbin.
// Files in the archive (0:/falcon/):
//   config.json       last mission settings          pads.json       landing pads saved with "Save pad"
//   launchsites.txt   written by the FalconTools plugin (Kerbal Konstructs pads included)
//   webcast.txt       upper -> FalconTools overlay: T0, title, timeline, hide UI
//   events.txt        all cores -> overlay: "EVENT;UT" lines                log.txt   mission log
@lazyglobal off.
@clobberbuiltins on.  // short local names (r, h, ...) may shadow kOS built-ins

// kOS runs 200 instructions per physics tick by default: far too few for the landing loop (it would steer on data
// several ticks old). This is a kOS game setting, so it stays raised afterwards.
if config:ipu < 2000 { set config:ipu to 2000. }

local dir is "0:/falcon/".
local gfx is "falcon/gfx/".
local kscPad is latlng(-0.0972, -74.5577).
local role is core:tag.
local modes is list("Droneship", "Ocean", "KSC pad", "Expend").
local shipName is "Droneship".  // Kerbal Konstructs barge at a fixed spot in the sea (GameData/FalconTools/DroneShip.cfg)
local sootTimes is list("At entry burn", "At separation", "Off").
local textSizes is lexicon("Normal", 14, "Large", 17, "Extra large", 21).
local engineNames is list("9 engines", "3 engines", "1 engine").
local satNames is lexicon("sat1", "RF ComSat 1", "sat2", "RF ComSat 2").
local countdown is 15.
local holdAt is 40.  // s before liftoff, where the count can be stopped
local scrubAt is 15. // from here on a NO GO scrubs the launch, before that it recycles the count to holdAt
local nl is char(10).

// ---------------------------------------------------------------- helpers
function clamp { parameter x, lo, hi. return max(lo, min(hi, x)). }
function gravity { return body:mu / (body:radius + altitude) ^ 2. }
function maxAccel { return max(0.001, ship:availablethrust / ship:mass). }
function tilt { return vang(ship:facing:forevector, up:vector). }
function horiz { parameter vec. return vxcl(up:vector, vec). }
function unit { parameter vec. return choose vec:normalized if vec:mag > 0.001 else v(0, 0, 0). }
function km { parameter m. return round(m / 1000, 1) + " km". }
function pad2 { parameter n. return (choose "0" if n < 10 else "") + n. }
function pad3 { parameter n. local s is n:tostring. until s:length >= 3 { set s to "0" + s. } return s. }

// 12345 -> "12,345"
function grouped {
    parameter n.
    local s is round(abs(n)):tostring.
    local out is "".
    from { local i is s:length - 1. local k is 0. } until i < 0 step { set i to i - 1. set k to k + 1. } do {
        if k > 0 and mod(k, 3) = 0 { set out to "," + out. }
        set out to s[i] + out.
    }
    return (choose "-" if n < -0.5 else "") + out.
}

// Mission clock. T0 = release from the launch pad; before that the countdown runs (T-).
local t0 is -1.
function clock {
    local t is choose missiontime if t0 < 0 else time:seconds - t0.
    local sign is choose "T- " if t < 0 else "T+ ".
    local a is round(abs(t)).
    return sign + pad2(floor(a / 3600)) + ":" + pad2(floor(mod(a, 3600) / 60)) + ":" + pad2(mod(a, 60)).
}

// Text gauge, readable without colour: [#######---] 70 %
function gauge {
    parameter frac.
    local n is round(clamp(frac, 0, 1) * 10).
    local s is "".
    from { local i is 0. } until i >= 10 step { set i to i + 1. } do { set s to s + (choose "#" if i < n else "-"). }
    return "[" + s + "] " + round(clamp(frac, 0, 1) * 100) + " %".
}

function fuelFrac {
    parameter tank.
    for res in tank:resources { if res:name = "LiquidFuel" { return res:amount / max(1, res:capacity). } }
    return 0.
}

// S1 tank a booster core is mounted on.
function tankOf { parameter tag. return ship:partstagged(tag)[0]:parent. }

function writeFile {
    parameter name, text.
    if not homeconnection:isconnected { return. }
    if exists(dir + name) { deletepath(dir + name). }
    log text to dir + name.
}

local events is list().
local evLbl is 0.
local hasEv is false.

function say {
    parameter msg.
    local line is "[" + role + " " + clock() + "] " + msg.
    print line.
    if homeconnection:isconnected { log line to dir + "log.txt". } else { log line to "1:/falcon_log.txt". }
    events:add(clock() + "   " + msg).
    if events:length > 6 { events:remove(0). }
    if hasEv { set evLbl:text to events:join(nl). }
}

function isPadName {
    parameter n.
    for w in list("Landing", "LZ", "Helip", "Fun:", shipName) { if n:contains(w) { return true. } }
    return false.
}

// Landing pads: saved with "Save pad" plus Kerbal Konstructs landing zones exported by the FalconTools plugin.
function loadPads {
    local pads is lexicon().
    if exists(dir + "pads.json") { set pads to readjson(dir + "pads.json"). }
    if exists(dir + "launchsites.txt") {
        for line in open(dir + "launchsites.txt"):readall:string:split(nl) {
            local p is line:split(";").
            if p:length = 5 and p[1] = body:name and isPadName(p[0]) {
                set pads[p[0]] to list(p[2]:tonumber(0), p[3]:tonumber(0), p[4]:tonumber(0)).
            }
        }
    }
    return pads.
}

function defaults {
    local c is lexicon("orbit", 80, "orbitHeavy", 200, "corePadHeavy", "", "coreModeHeavy", "Expend", "reserve", 12, "tipTest", true, "follow", "Booster",
        "coreMode", "Droneship", "sideMode", "KSC pad", "corePad", "", "side1Pad", "", "side2Pad", "",
        "soot", "At entry burn", "fts", true, "textSize", "Normal", "cleanUI", true, "views", true, "deorbit", true, "poll", false, "hold", false, "control", true).
    if exists(dir + "config.json") {
        local saved is readjson(dir + "config.json").
        for k in saved:keys { if c:haskey(k) { set c[k] to saved[k]. } }
    }
    return c.
}

// ---------------------------------------------------------------- theme
function rect { parameter r, n. set r:left to n. set r:right to n. set r:top to n. set r:bottom to n. }

// Dark glass panels, DIN-style font (Bahnschrift ships with Windows), white text.
function theme {
    parameter g, size.
    local sk is g:skin.
    set sk:font to "Bahnschrift".
    for st in list(sk:window:normal, sk:window:normal_on) { set st:bg to gfx + "panel". }
    rect(sk:window:border, 10).
    rect(sk:window:padding, 14).
    set sk:label:textcolor to rgb(0.92, 0.95, 0.97).
    for b in list(sk:button, sk:popupmenu) {
        set b:normal:bg to gfx + "button". set b:normal_on:bg to gfx + "button".
        set b:hover:bg to gfx + "button_hover". set b:hover_on:bg to gfx + "button_hover".
        set b:active:bg to gfx + "button_active". set b:active_on:bg to gfx + "button_active".
        for st in list(b:normal, b:hover, b:active, b:normal_on, b:hover_on, b:active_on) { set st:textcolor to white. }
        rect(b:border, 8).
    }
    set sk:textfield:normal:bg to gfx + "field".
    set sk:textfield:hover:bg to gfx + "field".
    set sk:textfield:focused:bg to gfx + "field_focus".
    for st in list(sk:textfield:normal, sk:textfield:hover, sk:textfield:focused) { set st:textcolor to white. }
    rect(sk:textfield:border, 8).
    set sk:popupwindow:normal:bg to gfx + "menu".
    rect(sk:popupwindow:border, 8).
    set sk:popupmenuitem:normal:bg to gfx + "clear".
    set sk:popupmenuitem:hover:bg to gfx + "menu_item_hover".
    for st in list(sk:popupmenuitem:normal, sk:popupmenuitem:hover) { set st:textcolor to white. }
    set sk:toggle:textcolor to rgb(0.92, 0.95, 0.97).
    textSize(g, size).
}

function textSize {
    parameter g, size.
    local fs is textSizes[size].
    local sk is g:skin.
    for st in list(sk:label, sk:button, sk:textfield, sk:toggle, sk:popupmenu, sk:popupmenuitem, sk:popupwindow, sk:window) {
        set st:fontsize to fs.
    }
}

function heading2 {
    parameter box, text.
    box:addspacing(6).
    return box:addlabel("<b><color=#5ab8ff>" + text:toupper + "</color></b>").
}

// Automated tests: a station that reports NO GO for the first 8 s of a hold, and seconds until a hold ends by itself.
local testFault is "".
local testResume is -1.

// ---------------------------------------------------------------- mission setup window (upper core, on the pad)
function missionWindow {
    parameter heavy.
    local c is defaults().
    local pads is loadPads().
    local padNames is list().
    for k in pads:keys { if k <> shipName { padNames:add(k). } }
    // The Heavy keeps its own target orbit and core pad. Default pads: the side boosters on Landing Zones 1 and 2 (side
    // booster 1 is the northern one, so their paths do not cross), the core on the small pad next to them.
    local orbit9 is c["orbit"].
    local pad9 is c["corePad"].
    local mode9 is c["coreMode"].
    if heavy {
        set c["orbit"] to c["orbitHeavy"].
        set c["corePad"] to c["corePadHeavy"].
        set c["coreMode"] to c["coreModeHeavy"].
        local bad is c["side1Pad"] = c["side2Pad"] or c["corePad"] = c["side1Pad"] or c["corePad"] = c["side2Pad"].
        for k in list("corePad", "side1Pad", "side2Pad") { if not pads:haskey(c[k]) { set bad to true. } }
        if bad and pads:haskey("Landing Zone 1") and pads:haskey("Landing Zone 2") and pads:haskey("Landing Zone Small") {
            set c["side1Pad"] to "Landing Zone 2".
            set c["side2Pad"] to "Landing Zone 1".
            set c["corePad"] to "Landing Zone Small".
        }
    }
    // A pad that was never chosen (or no longer exists) gets a default; the side boosters get two different pads.
    for k in list("corePad", "side1Pad", "side2Pad") {
        if not pads:haskey(c[k]) and padNames:length > 0 {
            set c[k] to padNames[0].
            for n in padNames { if n:contains("Landing Zone") { set c[k] to n. break. } }
            if k = "side2Pad" and c[k] = c["side1Pad"] {
                for n in padNames { if n <> c["side1Pad"] and not n:startswith("Fun:") { set c[k] to n. break. } }
                for n in padNames { if n <> c["side1Pad"] and n:contains("Landing Zone") { set c[k] to n. break. } }
            }
        }
    }

    local g is gui(430).
    set g:x to 60. set g:y to 80.
    theme(g, c["textSize"]).
    local title is g:addlabel("<b>" + ship:name:toupper + "</b>").
    set title:style:align to "CENTER".
    set title:style:fontsize to textSizes[c["textSize"]] + 8.
    local sub is g:addlabel("<color=#9fb0bc>" + (choose "JAGUAR HEAVY PROFILE  ·  2 SIDE BOOSTERS + CENTER CORE" if heavy else "JAGUAR 9 PROFILE  ·  1 BOOSTER") + "</color>").
    set sub:style:align to "CENTER".

    function popup {
        parameter box, options, value, tip.
        local p is box:addpopupmenu().
        set p:options to options.
        if options:find(value) >= 0 { set p:index to options:find(value). }
        set p:tooltip to tip.
        return p.
    }
    function row {
        parameter text, tip.
        local h is g:addhlayout().
        local l is h:addlabel(text).
        set l:tooltip to tip.
        return h.
    }
    function field {
        parameter text, value, tip.
        local h is row(text, tip).
        local f is h:addtextfield(value:tostring).
        set f:style:width to 90.
        set f:tooltip to tip.
        return f.
    }
    function boosterRow {
        parameter text, modeKey, padKeys, opts.
        local tip is "Droneship: fly back to the barge 3 km off the KSC coast.  Ocean: land in the sea downrange.  KSC pad: fly back and land on a pad (RTLS).  Expend: no recovery.".
        local h is row(text, tip).
        local pm is popup(h, opts, c[modeKey], tip).
        local pp is list().
        for k in padKeys {
            pp:add(popup(h, choose padNames if padNames:length > 0 else list("(no pads)"), c[k], "Landing pad for RTLS.")).
        }
        return list(pm, pp).
    }

    // Not on the KSC launch pad: offer to save this spot as a landing pad.
    if kscPad:distance > 500 {
        heading2(g, "Landing pad").
        g:addlabel("[!] Not on the KSC launch pad. Save this spot as a landing pad:").
        local hp is g:addhlayout().
        local fPad is hp:addtextfield("LZ-" + (pads:length + 1)).
        local bSave is hp:addbutton("SAVE PAD").
        set bSave:onclick to {
            local own is choose readjson(dir + "pads.json") if exists(dir + "pads.json") else lexicon().
            set own[fPad:text] to list(ship:geoposition:lat, ship:geoposition:lng, ship:bounds:bottomalt).
            writejson(own, dir + "pads.json").
            set bSave:text to "[OK] SAVED".
        }.
    }

    heading2(g, "Orbit").
    local fOrbit is field("Target orbit (km)", c["orbit"], "Circular orbit for the upper stage. At least 71 km.").

    local sats is satsOnBoard().
    local cDeorbit is 0.
    if sats:length > 0 {
        heading2(g, "Payload").
        g:addlabel(sats:length + (choose " satellite" if sats:length = 1 else " satellites") + " on board, released in the target orbit.").
        set cDeorbit to g:addcheckbox("Deorbit the second stage afterwards", c["deorbit"]).
        set cDeorbit:tooltip to "Retrograde burn after the last satellite is clear, so the empty stage burns up.".
    }

    heading2(g, "Booster recovery").
    local fReserve is field("Fuel kept for landing (%)", c["reserve"], "MECO when the booster tank is down to this. Ocean ~10-15 %, RTLS ~25-35 %.").
    local rCore is boosterRow(choose "Center core" if heavy else "Booster", "coreMode", list("corePad"), modes).
    local rSide is 0.
    if heavy { set rSide to boosterRow("Side boosters", "sideMode", list("side1Pad", "side2Pad"), modes:sublist(1, 3)). }
    local cFts is g:addcheckbox("Flight termination: destroy a booster that is out of control", c["fts"]).
    set cFts:tooltip to "A booster that tips over on its way down and doesn't recover within 1.5 s is blown up in the air.".
    local pSoot is popup(row("Booster soot", "When the booster turns sooty."), sootTimes, c["soot"], "When the booster turns sooty (Tundra soot effect).").
    local cTip is g:addcheckbox("RocketFailure test: tip boosters over after ocean splashdown", c["tipTest"]).
    set cTip:tooltip to "After an ocean splashdown, push a still-standing booster over with RCS.".

    heading2(g, "Display").
    local pFollow is popup(row("Camera after separation", ""), list("Booster", "Upper stage"), c["follow"], "Switch to the booster after stage separation to watch the landing.").
    local pSize is popup(row("Text size", ""), textSizes:keys, c["textSize"], "Larger text in the mission windows.").
    set pSize:onchange to { parameter val. textSize(g, val). }.
    local cClean is g:addcheckbox("Webcast mode: hide the KSP interface (F2) from the countdown", c["cleanUI"]).
    local cViews is g:addcheckbox("Extra camera views of the other stages", c["views"]).
    set cClean:tooltip to "Needs the FalconTools plugin, which draws the telemetry. Press F2 to get the KSP interface back; Backspace aborts.".

    heading2(g, "Countdown").
    local cPoll is g:addcheckbox("Go / no-go poll: start the countdown at T-2:00", c["poll"]).
    set cPoll:tooltip to "You answer GO or NO GO for every station. A NO GO or a missing answer stops the count at T-" + holdAt + ".".
    local cHold is g:addcheckbox("Hold at T-" + holdAt + " until I resume the count", c["hold"]).
    set cHold:tooltip to "The clock stands still at T-" + holdAt + ". Without the poll the countdown then starts at T-1:00.".
    local cControl is g:addcheckbox("Launch control window: poll, buttons and live graphs, hidden in screen sharing", c["control"]).
    set cControl:tooltip to "A slim window of its own at the left edge of the screen. Without it, the poll and the buttons are part of the webcast picture.".

    g:addspacing(8).
    local statusLbl is g:addlabel("").
    local bLaunch is g:addbutton("<b>LAUNCH</b>").
    set bLaunch:style:height to 44.
    set bLaunch:style:normal:bg to gfx + "go".
    set bLaunch:style:hover:bg to gfx + "go_hover".
    set bLaunch:tooltip to "Starts the countdown (" + countdown + " s without poll and hold). The script does all staging - do not press Space.".
    g:addtipdisplay().
    g:show().

    // Automated test (FalconTools AutoTest): settings from autotest.active, LAUNCH pressed after 3 s.
    local autoAt is -1.
    if exists(dir + "autotest.active") {
        local auto is lexicon().
        for line in open(dir + "autotest.active"):readall:string:split(nl) {
            local kv is line:split("=").
            if kv:length = 2 { set auto[kv[0]:trim] to kv[1]:trim. }
        }
        deletepath(dir + "autotest.active").
        function pick { parameter pm, key. if auto:haskey(key) and pm:options:find(auto[key]) >= 0 { set pm:index to pm:options:find(auto[key]). } }
        if auto:haskey("orbit") { set fOrbit:text to auto["orbit"]. }
        if auto:haskey("reserve") { set fReserve:text to auto["reserve"]. }
        pick(rCore[0], "coreMode"). pick(rCore[1][0], "corePad").
        if heavy { pick(rSide[0], "sideMode"). pick(rSide[1][0], "side1Pad"). pick(rSide[1][1], "side2Pad"). }
        pick(pFollow, "follow"). pick(pSoot, "soot").
        if auto:haskey("tipTest") { set cTip:pressed to auto["tipTest"] = "true". }
        if auto:haskey("poll") { set cPoll:pressed to auto["poll"] = "true". }
        if auto:haskey("hold") { set cHold:pressed to auto["hold"] = "true". }
        if auto:haskey("fault") { set testFault to auto["fault"]. }
        if auto:haskey("resume") { set testResume to auto["resume"]:tonumber(-1). }
        if auto:haskey("wait") { say("autotest: ready, press LAUNCH"). }
        else {
            set autoAt to time:seconds + 3.
            say("autotest: settings loaded, launching in 3 s").
        }
    }
    local lastPad is false.
    until bLaunch:takepress {
        local msg is "".
        // RTLS needs fuel to cancel the downrange speed and fly back: raise a low reserve when a pad is chosen.
        local padNow is rCore[0]:value = "KSC pad" or rCore[0]:value = "Droneship" or (heavy and rSide[0]:value = "KSC pad").
        if padNow and not lastPad and fReserve:text:tonumber(0) < 25 { set fReserve:text to "30". }
        set lastPad to padNow.
        if fOrbit:text:tonumber(-1) < 71 { set msg to "Target orbit must be at least 71 km.". }
        if fReserve:text:tonumber(-1) < 0 or fReserve:text:tonumber(-1) > 60 { set msg to "Fuel reserve must be 0-60 %.". }
        local wantPad is rCore[0]:value = "KSC pad" or (heavy and rSide[0]:value = "KSC pad").
        if padNow and fReserve:text:tonumber(0) < 25 { set msg to "Return to a pad needs at least 25 % fuel reserve (30 % recommended).". }
        if heavy and rSide[0]:value = "KSC pad" and padNames:length > 0 {
            if rSide[1][0]:value = rSide[1][1]:value { set msg to "The side boosters need two different pads.". }
            else if rCore[0]:value = "KSC pad" and (rCore[1][0]:value = rSide[1][0]:value or rCore[1][0]:value = rSide[1][1]:value) { set msg to "The center core needs its own pad.". }
        }
        if rCore[0]:value = "Droneship" and not pads:haskey(shipName) { set msg to "Droneship unknown: install FalconTools (DroneShip.cfg) and visit the Space Center once.". }
        if wantPad and padNames:length = 0 { set msg to "No landing pads known: install FalconTools and visit the Space Center once.". }
        set bLaunch:enabled to msg = "".
        set statusLbl:text to choose "<color=#7dff9a>[OK] Ready for launch</color>" if msg = "" else "<color=#ffcc66>[!] " + msg + "</color>".
        if autoAt > 0 and time:seconds > autoAt {
            if msg = "" { break. }
            say("[!] autotest: cannot launch: " + msg).
            set autoAt to -1.
        }
        wait 0.2.
    }
    set c["orbit"] to fOrbit:text:tonumber(80).
    set c["reserve"] to fReserve:text:tonumber(12).
    set c["coreMode"] to rCore[0]:value.
    set c["corePad"] to rCore[1][0]:value.
    if heavy {
        set c["sideMode"] to rSide[0]:value.
        set c["side1Pad"] to rSide[1][0]:value.
        set c["side2Pad"] to rSide[1][1]:value.
    }
    set c["tipTest"] to cTip:pressed.
    set c["follow"] to pFollow:value.
    set c["soot"] to pSoot:value.
    set c["fts"] to cFts:pressed.
    set c["textSize"] to pSize:value.
    set c["cleanUI"] to cClean:pressed.
    set c["views"] to cViews:pressed.
    set c["poll"] to cPoll:pressed.
    set c["hold"] to cHold:pressed.
    set c["control"] to cControl:pressed.
    if sats:length > 0 { set c["deorbit"] to cDeorbit:pressed. }
    local orbitNow is c["orbit"].
    local padNow9 is c["corePad"].
    local modeNow is c["coreMode"].
    if heavy {
        set c["orbitHeavy"] to orbitNow. set c["corePadHeavy"] to padNow9. set c["coreModeHeavy"] to modeNow.
        set c["orbit"] to orbit9. set c["corePad"] to pad9. set c["coreMode"] to mode9.
    }
    writejson(c, dir + "config.json").
    set c["orbit"] to orbitNow. set c["corePad"] to padNow9. set c["coreMode"] to modeNow.
    set c["pads"] to pads.
    set c["heavy"] to heavy.
    g:dispose().
    return c.
}

// ---------------------------------------------------------------- webcast (drawn by the FalconTools plugin)
local timeline is list().
local done is lexicon().

// Timeline event: tell the webcast overlay (events.txt) once.
function mark {
    parameter e.
    if done:haskey(e) { return. }
    set done[e] to true.
    if homeconnection:isconnected { log e + ";" + time:seconds to dir + "events.txt". }
}

local canHold is false.      // long countdown, still before the hold point
local holdWanted is false.   // setup window or HOLD button
local holding is false.
local finalCount is false.   // past the hold point: a station that turns NO GO recycles or scrubs
local standingDown is false.
local lifted is false.
local resumeWanted is false.
local countBtn is 0.

function webcast {
    parameter c, on.
    local nlist is "".
    for e in timeline { set nlist to nlist + (choose "," if nlist:length > 0 else "") + e. }
    // Where the boosters land: FalconTools puts a camera there.
    local padLines is "".
    for who in list("core", "side1", "side2") {
        local m is choose c["coreMode"] if who = "core" else c["sideMode"].
        local p is choose shipName if m = "Droneship" else c[who + "Pad"].
        if (m = "KSC pad" or m = "Droneship") and (who = "core" or c["heavy"]) and c["pads"]:haskey(p) {
            local g is c["pads"][p].
            set padLines to padLines + nl + "pad_" + who + "=" + p + ";" + g[0] + ";" + g[1] + ";" + g[2].
        }
    }
    writeFile("webcast.txt", "active=" + (choose "1" if on else "0") + nl + "t0=" + t0 + nl
        + "title=" + ship:name:toupper + nl + "mission=" + c["orbit"] + " KM ORBIT" + nl
        + "hideui=" + (choose "1" if c["cleanUI"] else "0") + nl + "views=" + (choose "1" if c["views"] else "0") + nl
        + "hold=" + (choose max(0.1, round(t0 - time:seconds, 1)) if standingDown else (choose holdAt if holding else 0)) + nl
        + "scrub=" + (choose "1" if standingDown else "0") + nl + "final=" + (choose "1" if finalCount else "0") + nl + "holdset=" + (choose "1" if holdWanted else "0") + nl
        + "holdat=" + (choose holdAt if canHold else 0) + nl + "control=" + (choose "1" if c["control"] else "0") + nl
        + "core=" + (choose "expended" if c["coreMode"] = "Expend" else "recovered") + nl + "timeline=" + nlist + padLines).
}

// Control window during flight: phase, recent events, abort.
local phaseLbl is 0.
local hasPhase is false.
local aborted is false.
function controlWindow {
    parameter c.
    local g is gui(360).
    set g:x to 20. set g:y to 20.
    theme(g, c["textSize"]).
    set phaseLbl to g:addlabel("").
    set phaseLbl:style:fontsize to textSizes[c["textSize"]] + 4.
    set evLbl to g:addlabel("").
    set hasEv to true.
    set hasPhase to true.
    set countBtn to g:addbutton("").
    countBtn:hide().
    set countBtn:onclick to { countCommand(choose "resume" if holding else "hold"). }.
    local b is g:addbutton("ABORT").
    set b:tooltip to "Cuts the engines and stops the upper stage computer.".
    set b:onclick to { set aborted to true. }.
    g:show().
}

function phase {
    parameter t.
    if hasPhase { set phaseLbl:text to "<b>" + t:toupper + "</b>". }
    say(t).
}

// One line per second in flight_<tag>.csv: what the guidance saw, for checking a flight afterwards.
local lastData is 0.
local dataNew is true.
function flightData {
    parameter tag, miss, limit.
    if time:seconds - lastData < 1 { return. }
    set lastData to time:seconds.
    if not homeconnection:isconnected { return. }
    local f is dir + "flight_" + tag + ".csv".
    if dataNew {
        set dataNew to false.
        if exists(f) { deletepath(f). }
        log "t,alt,vs,hs,lat,lon,miss,limit,offretro,tilt,throttle,thrust,mass,q,apo,peri,steererr,ec" to f.
    }
    log list(round(time:seconds - t0, 1), round(altitude), round(ship:verticalspeed, 1), round(ship:groundspeed, 1),
        round(ship:geoposition:lat, 4), round(ship:geoposition:lng, 4), round(miss), round(limit, 1),
        round(vang(ship:facing:forevector, -ship:velocity:surface), 1), round(tilt(), 1), round(throttle, 2),
        round(ship:availablethrust), round(ship:mass, 1), round(ship:q, 3), round(apoapsis), round(periapsis),
        round(steeringmanager:angleerror, 1), round(ship:electriccharge)):join(",") to f.
}

// Gap that opened since stage separation: distance to the other stage now minus at the first call. Call it first a
// moment after separation: in the very first tick KSP has not settled the new vessel's center of mass and the start
// distance would be far too small. The other stage is the nearest heavy vessel.
local otherStage is 0.
local otherFound is false.
local otherStart is 0.
function gapOpened {
    if not otherFound {
        local ts is list().
        list targets in ts.
        local best is 200.
        for v1 in ts { if v1:distance < best and v1:mass > 15 { set best to v1:distance. set otherStage to v1. set otherFound to true. } }
        if not otherFound { return 0. }
        set otherStart to best.
    }
    if otherStage:isdead { return 1000. }
    return otherStage:distance - otherStart.
}

// ---------------------------------------------------------------- upper core: ascent and orbit
local coreTank is 0.
local sideTank is 0.
local maxQ is 0.
local lastTick is 0.
local separated is false.   // set at stage separation
local sepTime is 0.
local backToS2 is false.    // camera already returned to the upper stage
local boosterDownAt is -1.
local lastBoosterCheck is 0.

local camera is "core".      // booster the camera follows: side1 on a Heavy that recovers its side boosters
function cameraBooster { parameter c. return choose "side1" if c["heavy"] and c["sideMode"] <> "Expend" else "core". }

local missionCfg is lexicon().
local boosterLost is false.
local viewPassed is false.   // booster 1 was lost, the view went on to booster 2
local coreTurn is false.     // Heavy: the side boosters are down, the camera follows the center core
local coreTurnAt is 0.

// After stage separation: once the booster is down, wait 6 s so the touchdown is visible, then bring the camera back to
// the upper stage. If the booster is lost, drop its remaining events from the timeline and follow the upper stage.
// The booster writes heartbeat_<tag>.txt every second; stale for 5 s = destroyed. (Inspecting other vessels' parts from
// here is not safe: kOS throws on PARTSTAGGED of some of them.)
function dropCore {
    set boosterLost to true.
    set boosterDownAt to time:seconds.
    mark("CORE LOST").
    local seen is choose open(dir + "events.txt"):readall:string if exists(dir + "events.txt") else "".
    for e in list("CORE BOOSTBACK", "CORE ENTRY BURN", "CORE LANDING BURN", "CORE TOUCHDOWN") {
        if timeline:contains(e) and not seen:contains(e + ";") { timeline:remove(timeline:find(e)). }
    }
    webcast(missionCfg, true).
    phase("Core lost, second stage continues").
}

// Is every booster that is landing now finished? Each one reports in 5 s after it stands; one that is lost stops its
// heartbeat (which also pauses 7 s after a touchdown). The core of a Heavy counts only once the view has moved to it.
function boostersDown {
    local tags is list("side1", "side2").
    if coreTurn or not exists(dir + "heartbeat_side1.txt") { set tags to list("core"). }
    for tag in tags {
        local hb is dir + "heartbeat_" + tag + ".txt".
        if exists(hb) and not exists(dir + "down_" + tag + ".txt") and not exists(dir + "lost_" + tag + ".txt") and not (boosterLost and tag = camera) {
            if time:seconds - open(hb):readall:string:tonumber(0) < 10 { return false. }
        }
    }
    return true.
}

function watchBooster {
    if not separated or time:seconds - lastBoosterCheck < 1 { return. }
    set lastBoosterCheck to time:seconds.
    // Far from the active vessel the upper stage coasts on rails (500 km) and is unloaded (900 km), which would stop its
    // program: bring the camera back before that and before the orbit insertion burn.
    local far is choose kuniverse:activevessel:distance if kuniverse:activevessel <> ship else 0.
    if not backToS2 and (far > 850000 or (far > 400000 and eta:apoapsis < 60)) {
        set backToS2 to true.
        kuniverse:forcesetactivevessel(ship).
        say("camera back on the upper stage (needed there now)").
    }
    // The core has the main view and is lost while the side boosters still fly: do not stay on the wreck.
    if not backToS2 and not coreTurn and boosterDownAt < 0 and missionCfg["views"] and timeline:contains("CORE TOUCHDOWN")
        and exists(dir + "events.txt") and open(dir + "events.txt"):readall:string:contains("CORE LOST;")
        and kuniverse:activevessel <> ship {
        kuniverse:forcesetactivevessel(ship).
        say("camera back on the upper stage").
    }
    if exists(dir + "events.txt") {
        local seen is open(dir + "events.txt"):readall:string.
        for pre in list("", "CORE ") {
            if seen:contains(pre + "LANDING ABORT;") and timeline:contains(pre + "BOOSTBACK") and not seen:contains(pre + "BOOSTBACK;") {
                timeline:remove(timeline:find(pre + "BOOSTBACK")).
                webcast(missionCfg, true).
            }
        }
    }
    if coreTurn and boosterDownAt < 0 {
        local seen is open(dir + "events.txt"):readall:string.
        local hb is dir + "heartbeat_core.txt".
        local beat is choose open(hb):readall:string:tonumber(0) if exists(hb) else 0.
        if seen:contains("CORE TOUCHDOWN;") { set boosterDownAt to time:seconds. set boosterLost to false. }
        else if seen:contains("CORE LOST;") or exists(dir + "lost_core.txt") or (time:seconds - coreTurnAt > 12 and time:seconds - beat > 5) { dropCore(). }
    } else if boosterDownAt < 0 and timeline:contains("LANDING") {
        local seen is choose open(dir + "events.txt"):readall:string if exists(dir + "events.txt") else "".
        local hb is dir + "heartbeat_" + camera + ".txt".
        local beat is choose open(hb):readall:string:tonumber(0) if exists(hb) else 0.
        if seen:contains("SKIP ENTRY BURN;") and timeline:contains("ENTRY BURN") {
            timeline:remove(timeline:find("ENTRY BURN")).
            webcast(missionCfg, true).
        }
        if seen:contains("LANDING;") { set boosterDownAt to time:seconds. }
        else if seen:contains("BOOSTER LOST;") or exists(dir + "lost_" + camera + ".txt") or (time:seconds - sepTime > 12 and time:seconds - beat > 5) {
            set boosterLost to true.
            set boosterDownAt to time:seconds.
            if not seen:contains("BOOSTER LOST;") { mark("BOOSTER LOST"). }
            for e in list("BOOSTBACK", "ENTRY BURN", "LANDING BURN", "LANDING") {
                if timeline:contains(e) and not seen:contains(e + ";") { timeline:remove(timeline:find(e)). }
            }
            webcast(missionCfg, true).
            phase("Booster lost, second stage continues").
        }
    }
    // The view stays on the booster for 5 s after its landing. It also must not leave earlier: moving it hundreds of
    // kilometres away takes the ground from under a booster that is still landing. For a Heavy both side boosters count.
    if boosterDownAt >= 0 and not backToS2 and not boostersDown() {
        // The booster in view is gone while the other one still flies: on to that one, not 1 minute of empty sky.
        if boosterLost and not coreTurn and not viewPassed and missionCfg["follow"] = "Booster" and time:seconds - boosterDownAt > 4 {
            set viewPassed to true.
            writeFile("camera.txt", choose "side2" if camera = "side1" else "side1").
        }
        return.
    }
    if viewPassed and not coreTurn and not backToS2 {
        // The other booster is down as well: the usual seconds on it, then the core.
        set viewPassed to false.
        set boosterDownAt to time:seconds.
    }
    if boosterDownAt >= 0 and not backToS2 and not coreTurn and timeline:contains("CORE TOUCHDOWN")
        and time:seconds - boosterDownAt > (choose 4 if boosterLost else 5) {
        // Heavy: the side boosters are down, now the center core (it switches the camera itself, see boosterTick).
        local seen is open(dir + "events.txt"):readall:string.
        if seen:contains("CORE LOST;") { dropCore(). }
        else if not seen:contains("CORE TOUCHDOWN;") {
            set coreTurn to true.
            set coreTurnAt to time:seconds.
            set boosterDownAt to -1.
            writeFile("camera.txt", "core").
            return.
        }
    }
    if boosterDownAt >= 0 and not backToS2 and time:seconds - boosterDownAt > (choose 4 if boosterLost else 5) {
        set backToS2 to true.
        if kuniverse:activevessel <> ship {
            kuniverse:forcesetactivevessel(ship).
            say("camera back on the upper stage").
        }
    }
}

// Staging that also works when the camera is on a booster (kOS can only STAGE the active vessel):
// fire the part modules directly, fall back to STAGE if nothing matched and this vessel is active.
function fire {
    parameter prefix, moduleName.
    local n is 0.
    for p in ship:parts {
        if p:name:startswith(prefix) and p:hasmodule(moduleName) {
            local m is p:getmodule(moduleName).
            if m:hasevent("decouple") { m:doevent("decouple"). set n to n + 1. }
            else if m:hasaction("decouple") { m:doaction("decouple", true). set n to n + 1. }
        }
    }
    if n = 0 and kuniverse:activevessel = ship { wait until stage:ready. stage. }
    return n.
}

function ignite {
    local n is 0.
    for e in ship:engines {
        if not e:ignition and e:name <> "ionEngine" { e:activate(). set n to n + 1. }  // the satellites' own engines stay off
    }
    if n = 0 and kuniverse:activevessel = ship { wait until stage:ready. stage. }
}

function upperTick {
    if aborted {
        if not lifted and not standingDown { standDown("called off by the launch director"). }
        lock throttle to 0. unlock steering.
        phase("Abort").
        writeFile("webcast.txt", "active=0").
        wait 0.5.
        core:deactivate().
    }
    watchBooster().
    flightData("upper", 0, 0).
    if fairingOn and altitude > 55000 { dropFairing(). }
    if ship:q > maxQ { set maxQ to ship:q. }
    else if maxQ > 0.1 and ship:q < maxQ * 0.9 { mark("MAX-Q"). }
}

local fairingOn is false.  // true while the fairing waits to be dropped
function dropFairing {
    set fairingOn to false.
    fire("TE.19.F9.Fairing", "ModuleDecouple").
    mark("FAIRING").
    say("fairing separation").
}

// Duration of the circularization burn at apoapsis (vis-viva).
function circTime {
    local ra is body:radius + apoapsis.
    local va is sqrt(max(0, body:mu * (2 / ra - 1 / ship:obt:semimajoraxis))).
    return (sqrt(body:mu / ra) - va) / maxAccel().
}

// ---------------------------------------------------------------- payload: release the satellites, deorbit the stage
function satsOnBoard {
    local out is list().
    for tag in satNames:keys { if ship:partstagged(tag):length > 0 { out:add(tag). } }
    return out.
}

function satEvent { parameter tag, count. return choose "SAT DEPLOY" if count = 1 else "SAT " + tag[3] + " DEPLOY". }

// Fire the decoupler that holds a satellite: the ring or payload adapter below its bus (the kOS core sits on the bus).
function releaseSat {
    parameter tag.
    // The satellite hangs on the first decoupler below its computer.
    local holder is ship:partstagged(tag)[0].
    until holder:hasmodule("ModuleDecouple") {
        if not holder:hasparent { return false. }
        set holder to holder:parent.
    }
    local m is holder:getmodule("ModuleDecouple").
    if m:hasevent("decouple") { m:doevent("decouple"). } else { m:doaction("decouple", true). }
    return true.
}

// Turn to an attitude and wait until the stage points there and is steady, at most `limit` seconds.
function holdSteady {
    parameter limit.
    local ts is time:seconds.
    wait 0.1.
    until (steeringmanager:angleerror < 1.5 and ship:angularvel:mag < 0.01) or time:seconds - ts > limit { upperTick(). wait 0. }
}

function flyPayload {
    parameter c.
    local sats is satsOnBoard().
    local count is sats:length.
    if count = 0 { return. }
    if periapsis < 70000 { say("[!] orbit too low, satellites stay on board"). return. }
    set backToS2 to true.  // the boosters are done, the camera stays with the payload
    sas off.
    rcs on.
    lock throttle to 0.
    phase("Payload deployment attitude").
    lock steering to lookdirup(ship:velocity:orbit, up:vector).
    holdSteady(60).
    waitTicks(8).  // the webcast camera moves to the side for the deployment
    local lastSat is ship.
    from { local i is count - 1. } until i < 0 step { set i to i - 1. } do {  // topmost satellite first
        local tag is sats[i].
        local before is ship:mass.
        rcs off.  // no thruster firing next to the satellite
        if releaseSat(tag) {
            local ts is time:seconds.
            wait until ship:partstagged(tag):length = 0 or time:seconds - ts > 3.
        }
        if ship:partstagged(tag):length > 0 { say("[!] " + satNames[tag] + " did not separate"). }
        else {
            mark(satEvent(tag, count)).
            phase(satNames[tag] + " deployed").
            say("released " + round((before - ship:mass) * 1000) + " kg in a " + km(apoapsis) + " x " + km(periapsis) + " orbit").
        }
        waitTicks(20).
        rcs on.
        holdSteady(30).
    }
    // The nearest vessel in front is the satellite released last: watch it at the end.
    local ts is list().
    list targets in ts.
    local best is 5000.
    for v1 in ts { if v1:distance < best and v1:name:contains("ComSat") { set best to v1:distance. set lastSat to v1. } }

    if c["deorbit"] {
        phase("Second stage backs away").
        set ship:control:fore to -1.  // on its thrusters, the engine stays off next to the satellite
        waitTicks(12).
        set ship:control:neutralize to true.
        lock steering to lookdirup(-ship:velocity:orbit, up:vector).
        holdSteady(60).
        // The nozzle now points towards the satellites: burn only when they are well away.
        local tw is time:seconds.
        until lastSat = ship or lastSat:isdead or lastSat:distance > 150 or time:seconds - tw > 90 { upperTick(). wait 0. }
        say("closest satellite " + round(choose lastSat:distance if lastSat <> ship and not lastSat:isdead else 0) + " m away").
        ignite().
        mark("DEORBIT BURN").
        phase("Deorbit burn").
        lock throttle to clamp((periapsis - 15000) / 40000, 0.05, 0.6).
        until periapsis < 20000 or ship:availablethrust = 0 { upperTick(). wait 0. }
        lock throttle to 0.
        phase("Deorbit burn complete, periapsis " + km(periapsis)).
        waitTicks(6).
    }
    unlock steering. unlock throttle.
    set ship:control:pilotmainthrottle to 0.
    rcs off.
    // Closing shot: the satellite with its wings open.
    if lastSat <> ship and not lastSat:isdead and kuniverse:activevessel = ship {
        kuniverse:forcesetactivevessel(lastSat).
        say("camera on " + lastSat:name).
    }
    phase("Mission complete").
}

// Satellite core: sleeps on the way up, wakes up when it flies on its own.
// Extends every part of one kind, returns how many.
function openAll {
    parameter kind.
    local n is 0.
    for m in ship:modulesnamed(kind) {
        for e in m:alleventnames { if e:contains("extend") and m:hasevent(e) { m:doevent(e). set n to n + 1. break. } }
    }
    return n.
}
function flySatellite {
    until ship:partstagged("upper"):length = 0 {
        if not core:messages:empty { set t0 to core:messages:pop():content["t0"]. }
        wait 0.5.
    }
    local released is time:seconds.
    local hold is ship:facing.
    sas off.
    lock steering to hold.  // drift away exactly as released
    wait 1.  // let KSP finish creating the new vessel
    set ship:name to satNames[role].
    set ship:type to "Relay".
    if altitude < 70000 { unlock steering. say("[!] separated below space"). return. }
    set ship:control:pilotmainthrottle to 0.
    say("flying on its own, holding the release direction").
    wait until time:seconds > released + 20.  // clear of the second stage before the wings open
    panels on.
    say("solar panels opening").
    wait 6.
    local n is openAll("ModuleDeployableAntenna").
    say(n + " antennas extending").
    wait 6.
    if openAll("ModuleDeployablePart") > 0 { say("magnetometer boom extending"). }
    wait until time:seconds > released + 50.
    // Relay dish to Kerbin, turning slowly. The panels turn about an axis at a right angle to the sun: full light.
    local f0 is hold:forevector.
    local top0 is hold:topvector.
    local turnTime is 45.
    local t1 is time:seconds.
    lock turned to clamp((time:seconds - t1) / turnTime, 0, 1).
    lock eased to turned * turned * (3 - 2 * turned).
    lock wingUp to vcrs(sun:position, body:position):normalized * (choose 1 if vdot(vcrs(sun:position, body:position), top0) >= 0 else -1).
    lock steering to lookdirup(angleaxis(eased * vang(f0, body:position), vcrs(f0, body:position)) * f0, top0 * (1 - eased) + wingUp * eased).
    say("turning the dish to Kerbin").
    wait turnTime + 10.
    say("on station in a " + km(apoapsis) + " x " + km(periapsis) + " orbit, charge " + round(ship:electriccharge)
        + ", solar panels " + (choose "open" if panels else "[!] closed") + ", " + ship:parts:length + " parts").
    wait 120.
    unlock steering.
    sas on.
}

function waitTicks { parameter secs. local ts is time:seconds. until time:seconds - ts > secs { upperTick(). wait 0. } }

// Engine and MechJeb requests of an earlier flight: a stale "CenterOnly" would launch this rocket on one engine.
function clearRequests {
    for tag in list("core", "side1", "side2") {
        for f in list("enginecmd_", "enginestate_", "mjcmd_", "mjpred_") {
            if exists(dir + f + tag + ".txt") { deletepath(dir + f + tag + ".txt"). }
        }
    }
}

// Thrust to weight of the rocket without the launch pad parts that still hold it.
function liftoffTWR {
    parameter thrust is ship:availablethrust.
    local held is 0.
    for p in ship:parts { if p:name:startswith("AM.MLP") or p:name:startswith("AM_MLP") { set held to held + p:mass. } }
    return thrust / ((ship:mass - held) * gravity()).
}

// Speed change (m/s) the center core would have left after flying back to the pad if it shut down now: cancel the
// downrange speed, return within the fall time, on three engines (1706 kN, 3050 m/s exhaust speed, 26.1 t empty).
function returnMargin {
    parameter pad.
    local fuel is 0.
    for res in coreTank:resources { set fuel to fuel + res:amount * res:density. }
    local m is 26.1 + fuel.
    local g is gravity().
    local vh is horiz(ship:velocity:surface):mag.
    local d is horiz(latlng(pad[0], pad[1]):position):mag.
    local fall is (ship:verticalspeed + sqrt(ship:verticalspeed ^ 2 + 2 * g * altitude)) / g.
    local dv is vh.
    from { local i is 0. } until i >= 8 step { set i to i + 1. } do {
        local burn is m * (1 - constant:e ^ (-dv / 3050)) * 3050 / 1706.
        set dv to vh + (d + vh * (15 + burn / 2)) / max(20, fall - 15 - burn).
    }
    return 3050 * ln(m / 26.1) - dv.
}

// ---------------------------------------------------------------- countdown: go / no-go poll and hold
local stations is list().  // list(name, the player's answer: "", "GO" or "NO GO", automatic check: "GO" or what is wrong)

function fullness {
    parameter tank.
    local least is 1.
    for res in tank:resources {
        if (res:name = "LiquidFuel" or res:name = "Oxidizer") and res:capacity > 0 { set least to min(least, res:amount / res:capacity). }
    }
    return least.
}

// Real checks of the rocket on the pad. Returns "GO" or what is wrong.
function askStation {
    parameter name, c, satTags.
    local tags is choose list("core", "side1", "side2") if c["heavy"] else list("core").
    if name = testFault and (not holding or time:seconds < heldSince + 8) { return "TEST FAULT". }
    if name = "BOOSTER" {
        for t in tags { if fullness(tankOf(t)) < 0.98 { return t:toupper + " TANK " + round(fullness(tankOf(t)) * 100) + " % FULL". } }
    } else if name = "PROPULSION" {
        local thrust is 0.
        for t in tags { for p in tankOf(t):children { if p:name:contains("Engine") { set thrust to thrust + p:possiblethrust. } } }
        if liftoffTWR(thrust) < 1.15 { return "THRUST TOO LOW, TWR " + round(liftoffTWR(thrust), 2). }
    } else if name = "SECOND STAGE" {
        if fullness(core:part:parent) < 0.98 { return "TANK " + round(fullness(core:part:parent) * 100) + " % FULL". }
    } else if name = "GUIDANCE" {
        if tilt() > 3 { return "ROCKET LEANS " + round(tilt()) + " DEG". }
        for t in tags { if processor(t):mode <> "READY" { return t:toupper + " COMPUTER " + processor(t):mode. } }
    } else if name = "TELEMETRY" {
        if not homeconnection:isconnected { return "NO LINK TO THE KSC". }
    } else if name = "POWER" {
        for res in ship:resources {
            if res:name = "ElectricCharge" and res:amount < 0.5 * res:capacity { return "BATTERIES " + round(100 * res:amount / res:capacity) + " %". }
        }
    } else if name = "RECOVERY" {
        local others is list(). list targets in others.
        for t in tags {
            local m is choose c["coreMode"] if t = "core" else c["sideMode"].
            if m = "KSC pad" or m = "Droneship" {
                local p is choose shipName if m = "Droneship" else c[t + "Pad"].
                if not c["pads"]:haskey(p) { return "UNKNOWN LANDING PAD". }
                local spot is c["pads"][p].
                local at is latlng(spot[0], spot[1]):altitudeposition(spot[2]).
                for v in others { if v:type <> "Flag" and (v:position - at):mag < 40 { return p:toupper + " IS OCCUPIED". } }
            }
        }
    } else if name = "PAYLOAD" {
        for t in satTags { if processor(t):mode <> "READY" { return satNames[t]:toupper + " COMPUTER " + processor(t):mode. } }
    } else if name = "RANGE" {
        local others is list(). list targets in others.
        for v in others { if v:type <> "Flag" and v:distance < 250 { return v:name:toupper + " AT THE PAD". } }
    } else if name = "LAUNCH DIRECTOR" {
        for s in stations { if s[0] <> name and s[1] <> "GO" { return (choose "WAITING FOR " if s[1] = "" else "NO GO FROM ") + s[0]. } }
    }
    return "GO".
}

function allGo {
    for s in stations { if s[1] <> "GO" { return false. } }
    return true.
}

function showPoll {
    local out is "".
    for s in stations { set out to out + s[0] + ";" + s[1] + ";" + s[2] + nl. }
    writeFile("poll.txt", out).
}

// Asks every station again, reports only what changed.
function checkStations {
    parameter c, satTags.
    local changed is false.
    for s in stations {
        local now is askStation(s[0], c, satTags).
        if now <> s[2] {
            set s[2] to now.
            set changed to true.
            if now <> "GO" and s[0] <> "LAUNCH DIRECTOR" { say("[!] " + s[0] + " check: " + now). }
        }
    }
    if changed { showPoll(). }
}

// From the control window or the overlay's buttons (count.txt).
function countCommand {
    parameter word.
    if word = "resume" and holding { set resumeWanted to true. }
    else if word = "hold" and canHold { set holdWanted to not holdWanted. say(choose "hold at T-" + holdAt + " requested" if holdWanted else "hold cancelled"). webcast(missionCfg, true). }
    else if word = "scrub" { set aborted to true. }
    else if (word:startswith("go ") or word:startswith("nogo ")) and (canHold or holding or finalCount) {
        local answer is choose "GO" if word:startswith("go ") else "NO GO".
        local name is word:substring(word:find(" ") + 1, word:length - word:find(" ") - 1).
        for s in stations {
            if s[0] = name and s[1] <> answer {
                set s[1] to answer.
                say((choose "" if answer = "GO" else "[!] ") + s[0] + ": " + answer).
                showPoll().
            }
        }
    }
}

// Strongback of the launch pad: opens its clamp and leans back a little at T-40, and stands up again when the count is
// recycled or scrubbed. At liftoff it falls back.
local strongbackAt is 0.     // 0 upright, 1 clamp open, 2 leaning back
local strongbackNext is 0.   // time the current movement is over
function moveStrongback {
    parameter event.
    local n is 0.
    for p in ship:parts {
        if p:name:contains("Strongback") {
            from { local i is 0. } until i >= p:modules:length step { set i to i + 1. } do {
                local m is p:getmodulebyindex(i).
                if m:hasevent(event) { m:doevent(event). set n to n + 1. }
            }
        }
    }
    return n.
}
function strongbackTick {
    local want is choose 0 if holding or standingDown or time:seconds < t0 - holdAt else 2.
    if want = strongbackAt or time:seconds < strongbackNext { return. }
    local up is want < strongbackAt.
    local arms is strongbackAt = (choose 1 if up else 0).
    local event is choose (choose "Close Upper Clamp" if up else "Open Upper Clamp") if arms
        else (choose "Raise Tower Step 2" if up else "Partial Retract Tower Step 1").
    if moveStrongback(event) > 0 {
        set strongbackAt to strongbackAt + (choose -1 if up else 1).
        set strongbackNext to time:seconds + (choose 4.4 if arms else 1.9).   // the arms take 4.2 s, the tower 1.7 s
        say("strongback: " + event:tolower).
    } else { set strongbackNext to time:seconds + 1. }
}

// Past the hold point: what has turned NO GO since the count went on, "" if nothing has. A NO GO that was overridden
// at the hold doesn't count again.
local armed is lexicon().
function armPoll {
    armed:clear().
    for s in stations { armed:add(s[0], list(s[1], s[2])). }
    set finalCount to stations:length > 0.
    webcast(missionCfg, true).
}
function turnedNoGo {
    for s in stations {
        local was is armed[s[0]].
        if s[1] = "NO GO" and was[0] <> "NO GO" { return s[0] + " NO GO". }
        if s[0] <> "LAUNCH DIRECTOR" and was[1] = "GO" and s[2] <> "GO" { return s[0] + " NO GO: " + s[2]. }
        // back to GO after an override: from now on it counts again
        if s[1] = "GO" { set was[0] to "GO". }
        if s[2] = "GO" { set was[1] to "GO". }
    }
    return "".
}

// The launch is off: engines out, strongback up, and the webcast says so. Does not return.
function standDown {
    parameter why.
    lock throttle to 0.
    for e in ship:engines { if e:ignition { e:shutdown(). } }
    unlock steering.
    set standingDown to true.
    set canHold to false. set holding to false. set finalCount to false.
    if hasPhase { countBtn:hide(). }
    webcast(missionCfg, true).
    phase("Launch scrubbed").
    say("[!] standing down for today: " + why).
    local over is time:seconds + 60.
    until time:seconds > over { strongbackTick(). wait 0. }
    webcast(missionCfg, false).   // gives the KSP interface back
    wait 0.5.
    core:deactivate().
    wait until false.
}

local heldSince is 0.
function countTick {
    upperTick().
    strongbackTick().
    if exists(dir + "count.txt") {
        local word is open(dir + "count.txt"):readall:string:trim.
        deletepath(dir + "count.txt").
        countCommand(word).
    }
    if (canHold or holding) and not exists(dir + "control.txt") {
        set countBtn:text to choose (choose "RESUME COUNT" if allGo() else "OVERRIDE, RESUME COUNT") if holding
            else (choose "CANCEL HOLD" if holdWanted else "HOLD AT T-" + holdAt).
        countBtn:show().
    } else { countBtn:hide(). }
}

// Counts down to the engine start at T-3.
function runCountdown {
    parameter c, satTags.
    if c["poll"] {
        for n in list("BOOSTER", "PROPULSION", "SECOND STAGE", "GUIDANCE", "TELEMETRY", "POWER", "RECOVERY", "PAYLOAD", "RANGE", "LAUNCH DIRECTOR") {
            if n <> "PAYLOAD" or satTags:length > 0 { stations:add(list(n, "", "")). }
        }
        showPoll().
    }
    local checkAt is 0.
    until time:seconds > t0 - 3 {
        if canHold and time:seconds > checkAt { checkStations(c, satTags). set checkAt to time:seconds + 2. }
        if canHold and time:seconds >= t0 - holdAt {
            set canHold to false.
            if holdWanted or not allGo() { holdCount(c, satTags). }
            armPoll().
        }
        // The automatic checks end at T-5, so that they don't delay the engine start.
        if finalCount and time:seconds > checkAt and time:seconds < t0 - 5 { checkStations(c, satTags). set checkAt to time:seconds + 1. }
        local bad is choose turnedNoGo() if finalCount else "".
        if bad <> "" {
            if time:seconds >= t0 - scrubAt { standDown(bad). }
            say("[!] " + bad + ", recycling to T-" + holdAt).
            set finalCount to false.
            holdCount(c, satTags).
            armPoll().
        }
        countTick().
        wait 0.
    }
}

// The clock stands still until the count is resumed. The boosters get the new liftoff time.
function holdCount {
    parameter c, satTags.
    set holding to true.
    set resumeWanted to false.
    set heldSince to time:seconds.
    set t0 to time:seconds + holdAt.
    phase("Hold at T-" + holdAt).
    webcast(c, true).
    local checkAt is time:seconds + 2.
    until resumeWanted {
        set t0 to time:seconds + holdAt.
        countTick().
        if time:seconds > checkAt { checkStations(c, satTags). set checkAt to time:seconds + 2. }
        if testResume > 0 and time:seconds > heldSince + testResume and allGo() { set resumeWanted to true. }
        wait 0.
    }
    set t0 to time:seconds + holdAt.
    set holding to false.
    set c["t0"] to t0.
    for tag in list("core", "side1", "side2") { if ship:partstagged(tag):length > 0 { processor(tag):connection:sendmessage(lexicon("t0", t0)). } }
    for tag in satTags { processor(tag):connection:sendmessage(lexicon("t0", t0)). }
    webcast(c, true).
    if not allGo() { say("[!] NO GO overridden"). }
    say("count resumes after a " + round(time:seconds - heldSince) + " s hold").
    phase("Countdown").
}

function flyUpper {
    clearRequests().
    local heavy is ship:partstagged("side1"):length > 0.
    local c is missionWindow(heavy).

    // Timeline in webcast order.
    timeline:add("STARTUP"). timeline:add("LIFTOFF"). timeline:add("MAX-Q").
    if heavy { timeline:add("BECO"). }
    timeline:add("MECO"). timeline:add("STAGE SEP").
    if c["coreMode"] = "KSC pad" or c["coreMode"] = "Droneship" or (heavy and c["sideMode"] = "KSC pad") { timeline:add("BOOSTBACK"). }
    timeline:add("SES-1"). timeline:add("FAIRING"). timeline:add("SECO-1"). timeline:add("SES-2").
    if c["coreMode"] <> "Expend" or (heavy and c["sideMode"] <> "Expend") {
        timeline:add("ENTRY BURN"). timeline:add("LANDING BURN"). timeline:add("LANDING").
    }
    if heavy and c["sideMode"] <> "Expend" and c["coreMode"] <> "Expend" {
        timeline:add("CORE BOOSTBACK"). timeline:add("CORE ENTRY BURN"). timeline:add("CORE LANDING BURN"). timeline:add("CORE TOUCHDOWN").
    }
    timeline:add("SECO").
    local satTags is satsOnBoard().
    from { local i is satTags:length - 1. } until i < 0 step { set i to i - 1. } do { timeline:add(satEvent(satTags[i], satTags:length)). }
    if satTags:length > 0 and c["deorbit"] { timeline:add("DEORBIT BURN"). }

    for f in list("events.txt", "camera.txt", "poll.txt", "count.txt") { if exists(dir + f) { deletepath(dir + f). } }
    clearRequests().
    when abort then { set aborted to true. }  // only when Abort is actually active (ON would fire on any change)
    extendPhysicsRange().
    set coreTank to tankOf("core").
    set sideTank to choose tankOf("side1") if heavy else coreTank.
    local tgt is c["orbit"] * 1000.
    local coreReserve is choose 0.005 if c["coreMode"] = "Expend" else c["reserve"] / 100.
    local sideReserve is choose 0.005 if c["sideMode"] = "Expend" else c["reserve"] / 100.

    // Countdown: telemetry on screen, KSP UI hidden, ignition at T-3, release at T-0.
    // With the go / no-go poll the count starts at T-2:00, with only a hold at T-1:00.
    local count is choose 120 if c["poll"] else (choose 60 if c["hold"] else countdown).
    set canHold to count > holdAt.
    set holdWanted to c["hold"].
    set t0 to time:seconds + count.
    set camera to cameraBooster(c).
    set missionCfg to c.
    set c["t0"] to t0.  // boosters run on the same mission clock
    for tag in list("core", "side1", "side2") {
        for f in list("heartbeat_", "down_", "fc_", "abort_", "fts_", "destruct_", "lost_") { if exists(dir + f + tag + ".txt") { deletepath(dir + f + tag + ".txt"). } }
        if ship:partstagged(tag):length > 0 { processor(tag):connection:sendmessage(c). }
    }
    for tag in satTags { processor(tag):connection:sendmessage(c). }
    webcast(c, true).
    controlWindow(c).
    say("target " + c["orbit"] + " km, reserve " + c["reserve"] + " %, booster " + c["coreMode"] + (choose ", sides " + c["sideMode"] if heavy else "")).
    phase("Countdown").
    for tag in list("core", "side1", "side2") {  // all nine engines for liftoff
        if ship:partstagged(tag):length > 0 { writeFile("enginecmd_" + tag + ".txt", "AllEngines"). }
    }
    // No steering on the pad: it worked against the clamps, and a Heavy rocked more and more, 1.5 deg after 90 s.
    lock throttle to 0.
    runCountdown(c, satTags).
    phase("Engine startup").
    lock throttle to 1.
    wait until stage:ready.
    stage.
    mark("STARTUP").
    until time:seconds > t0 {
        countTick().
        if finalCount and turnedNoGo() <> "" { standDown(turnedNoGo()). }
        wait 0.
    }
    set finalCount to false.
    // Hold-down check: never release a rocket that cannot fly.
    local twr is round(liftoffTWR(), 2).
    if twr < 1.15 { standDown("thrust too low for liftoff (TWR " + twr + "), check the engine mode"). }
    say("engines good, TWR " + twr).
    set lifted to true.
    moveStrongback("Full Retract Tower Step 2").
    wait until stage:ready.
    stage.
    lock steering to heading(90, 90).
    mark("LIFTOFF").
    phase("Liftoff").
    clearRequests().
    if heavy {  // throttle the center core down so it keeps fuel after side booster separation (Falcon Heavy style)
        for p in coreTank:children { if p:name:contains("Engine") { set p:thrustlimit to 40. } }
    }
    until alt:radar > 200 { upperTick(). wait 0. }

    // Gravity turn on altitude, throttle back at high dynamic pressure.
    // The Heavy climbs steeper: more time in the air for the core to fly back.
    local turnEnd is choose 60000 if heavy else 45000.
    lock steering to heading(90, clamp(90 - 90 * (altitude / turnEnd) ^ 0.6, 8, 90)).
    lock throttle to choose 0.75 if ship:q > 0.25 else 1.
    if heavy {
        until fuelFrac(sideTank) <= sideReserve or apoapsis > tgt { upperTick(). wait 0. }
        // Side engines off first: still burning, the released boosters would slide forward along the core and hit it.
        for tag in list("side1", "side2") {
            for p in tankOf(tag):children { if p:name:contains("Engine") { p:shutdown(). } }
        }
        local offAt is time:seconds + 0.6.
        until time:seconds > offAt { upperTick(). wait 0. }
        fire("TE.FH.Decoupler", "ModuleTundraAnchoredDecoupler").
        mark("BECO").
        phase("Side booster separation").
        // FalconTools' stage pusher moves the side boosters outwards. The core stays at low thrust until they are clear.
        local clearAt is time:seconds + 3.
        until time:seconds > clearAt { upperTick(). wait 0. }
        for p in coreTank:children { if p:name:contains("Engine") { set p:thrustlimit to 100. } }
        waitTicks(1).
    }
    // A Heavy core that returns to a pad stops early, while it still has the fuel to turn around.
    // The same goes for the droneship, which waits just off the coast.
    local corePlace is choose shipName if c["coreMode"] = "Droneship" else c["corePad"].
    local coreReturns is heavy and (c["coreMode"] = "KSC pad" or c["coreMode"] = "Droneship") and c["pads"]:haskey(corePlace).
    // An expended core could reach the target on its own; it stops at 85 % and the second stage does the exact rest.
    local mecoApo is choose 0.85 * tgt if heavy and c["coreMode"] = "Expend" else tgt.
    until fuelFrac(coreTank) <= coreReserve or apoapsis > mecoApo or (coreReturns and returnMargin(c["pads"][corePlace]) < 1300) {
        // About 10 s before the engine cutoff FalconTools switches on the interstage camera.
        if fuelFrac(coreTank) < coreReserve + 0.08 or apoapsis > 0.7 * mecoApo { mark("SEP VIEW"). }
        upperTick(). wait 0.
    }
    if coreReturns { say("core shuts down with " + round(fuelFrac(coreTank) * 100) + " % fuel for the flight back"). }
    lock throttle to 0.
    mark("MECO").
    phase("MECO").
    say("MECO at " + km(altitude) + ", " + round(ship:velocity:surface:mag) + " m/s, apogee " + km(apoapsis)).
    waitTicks(1).
    fire("TE.19.F9.S1.Interstage", "ModuleTundraDecoupler").
    set separated to true.
    set sepTime to time:seconds.
    if c["follow"] <> "Booster" { set backToS2 to true. }
    mark("STAGE SEP").
    phase("Stage separation").
    rcs on.  // no gimbal while coasting
    lock steering to heading(90, max(0, 90 - vang(up:vector, ship:velocity:surface))).
    // FalconTools' stage pusher drives the stages apart (8 m/s). KSP's exhaust damage reaches 10 m behind the nozzle,
    // so light the engine at a gap of 14 m. Never light it closer, that destroys the booster's interstage.
    wait 0.1.
    gapOpened().
    set ship:control:fore to 1.
    until gapOpened() > 14 or time:seconds - sepTime > 20 { upperTick(). wait 0. }
    set ship:control:neutralize to true.
    // Low target orbits: the first stage can reach the apoapsis alone, no first burn then.
    local burn1 is apoapsis < tgt - 1000.
    if burn1 {
        say("S2 ignition, " + round(gapOpened()) + " m clear of the booster").
        ignite().
        mark("SES-1").
        phase("Second stage burn").
    } else {
        for e in list("SES-1", "SECO-1") { if timeline:contains(e) { timeline:remove(timeline:find(e)). } }
        webcast(c, true).
        lock throttle to 0.
        ignite().  // ready for the insertion burn
    }

    // Burn 1: climb on the ascent's pitch curve until the apoapsis is at the target. The throttle tapers off near the
    // end so the cut-off is accurate.
    set fairingOn to true.
    lock steering to heading(90, clamp(90 - 90 * (altitude / max(60000, 0.6 * tgt)) ^ 0.6, 5, 60)).
    lock throttle to clamp((tgt - apoapsis) / 8000, 0.05, 1).
    until not burn1 or apoapsis >= tgt or ship:availablethrust = 0 { upperTick(). wait 0. }
    lock throttle to 0.
    if burn1 { mark("SECO-1"). }
    phase("Coast to apoapsis").
    // Steer softly from here on: quick corrections made the satellites on top of the stage swing like a whip.
    set steeringmanager:maxstoppingtime to 1.
    set steeringmanager:pitchts to 5.
    set steeringmanager:yawts to 5.
    lock steering to heading(90, 0).

    // Coast until half of the circularization burn lies before the apoapsis.
    // The RCS thrusters push the stage forward for the last seconds: that settles the propellant for the relight.
    local settling is false.
    until eta:apoapsis > ship:obt:period / 2 or eta:apoapsis < circTime() * 0.55 {
        if not settling and eta:apoapsis < circTime() * 0.55 + 6 {
            set settling to true.
            set ship:control:fore to 1.
            say("thrusters settle the propellant").
        }
        upperTick(). wait 0.
    }
    set ship:control:neutralize to true.
    mark("SES-2").
    phase("Orbit insertion burn").
    local pitchCmd is 0.
    local thrCmd is 0.05.
    lock steering to heading(90, pitchCmd).
    lock throttle to thrCmd.
    // Burn 2: horizontal, up to the local circular speed; the pitch keeps the flight level at the target altitude.
    local missing is 1.
    until missing <= 0.3 or periapsis > tgt - 300 or ship:availablethrust = 0 {
        local rad is body:radius + altitude.
        local vh is horiz(ship:velocity:orbit):mag.
        set missing to sqrt(body:mu / rad) - vh.
        // Close to the target altitude only cancel the vertical speed: 1 m/s left at cut-off costs 300 m of roundness.
        local climb is choose 0 if abs(tgt - altitude) < 3000 else clamp((tgt - altitude) / 40, -40, 40).
        local az is (climb - ship:verticalspeed) / 2 + gravity() - vh ^ 2 / rad.
        set pitchCmd to arcsin(clamp(az / maxAccel(), -0.7, 0.7)).
        set thrCmd to clamp(missing / (maxAccel() * 2), 0.02, 1).
        upperTick().
        wait 0.
    }
    lock throttle to 0.
    if fairingOn { dropFairing(). }
    mark("SECO").
    phase(choose "Orbit " + km(apoapsis) + " x " + km(periapsis) if periapsis > 70000 else "SECO - orbit not reached").
    unlock steering. unlock throttle.
    set ship:control:pilotmainthrottle to 0.
    sas on.  // the thrusters stay on and hold the stage steady

    // Wait until the boosters are down (or 10 minutes), then deploy the payload.
    local tEnd is time:seconds.
    function allDown {
        if kuniverse:activevessel <> ship { return false. }
        local seen is choose open(dir + "events.txt"):readall:string if exists(dir + "events.txt") else "".
        return (not timeline:contains("LANDING") or seen:contains("LANDING;"))
            and (not timeline:contains("CORE TOUCHDOWN") or seen:contains("CORE TOUCHDOWN;")).
    }
    until time:seconds - tEnd > 600 or allDown() {
        upperTick(). wait 1.
    }
    flyPayload(c).
    waitTicks(20).
    webcast(c, false).
    clearguis().
}

// Keep separated stages under physics. Each vessel has its own copy of the load distances (taken from the defaults
// when it was created), so set both the defaults (for vessels created later) and this vessel's own copy.
// Order matters: unload > load and pack > unpack.
function extendPhysicsRange {
    for d in list(kuniverse:defaultloaddistance, ship:loaddistance) {
        for s in list(d:flying, d:suborbital, d:orbit, d:splashed, d:landed) {
            set s:unload to 900000. set s:load to 899000. wait 0.
            set s:pack to 500000. set s:unpack to 498000. wait 0.
        }
    }
}

// ---------------------------------------------------------------- Tundra engine modes and soot (boosters)
local engMode is 0.  // index into engineNames; Tundra cycles AllEngines -> ThreeLanding -> CenterOnly

// Select a Tundra engine mode. kOS can't see which mode is really active, so the FalconTools plugin does it:
// enginecmd_<tag>.txt asks for the engineID, enginestate_<tag>.txt confirms "<engineID>;ok" once that mode is
// selected and lit. Without the plugin (no answer in 3 s), fall back to cycling "Next Engine Mode" blindly.
local engineIDs is list("AllEngines", "ThreeLanding", "CenterOnly").
local engAsked is 0.
local engWaiting is false.
local engTime is 0.
function setEngines {
    parameter want.
    if engAsked = want and (engWaiting or engMode = want) and want <> 0 { return. }
    local stateFile is dir + "enginestate_" + role + ".txt".
    if exists(stateFile) { deletepath(stateFile). }
    writeFile("enginecmd_" + role + ".txt", engineIDs[want]).
    set engAsked to want.
    set engTime to time:seconds.
    set engWaiting to true.
}

// Called every tick: the guidance keeps running while the engines switch.
function engineTick {
    if not engWaiting { return. }
    local stateFile is dir + "enginestate_" + role + ".txt".
    local ok is exists(stateFile) and open(stateFile):readall:string:trim = engineIDs[engAsked] + ";ok".
    if not ok {
        if time:seconds - engTime < 3 { return. }
        local steps is mod(engAsked - engMode + 3, 3).
        for m in ship:modulesnamed("ModuleTundraEngineSwitch") {
            from { local i is 0. } until i >= steps step { set i to i + 1. } do {
                if m:hasevent("next engine mode") { m:doevent("next engine mode"). }
            }
        }
        lightEngines().
    }
    set engWaiting to false.
    set engMode to engAsked.
    say("engines: " + engineNames[engMode] + (choose "" if ok else " (unconfirmed, no FalconTools answer)")).
}

// Tundra's mode switch does not relight a stopped engine: activate whichever engine module the current mode shows.
function lightEngines {
    for p in ship:parts {
        if p:hasmodule("ModuleTundraEngineSwitch") {
            from { local i is 0. } until i >= p:modules:length step { set i to i + 1. } do {
                local m is p:getmodulebyindex(i).
                if m:name = "ModuleEnginesFX" and m:hasevent("activate engine") { m:doevent("activate engine"). }
            }
        }
    }
}

// Braking acceleration available in the current engine mode. Uses the mode's rated thrust (sea level, kN)
// when the engine is not lit yet, so burn timing never sees zero thrust.
local modeThrust is list(2560, 1706, 764).
function brakeAccel {
    return (choose ship:availablethrust if ship:availablethrust > 100 else modeThrust[engMode] * 0.9) / ship:mass.
}

// Air drag of the falling booster (m/s^2) and the side force of its body per degree of tilt and atm of dynamic pressure
// (kN), both measured on Jaguar 9 test flights.
function sideForce { return 50 + 100 * clamp((ship:velocity:surface:mag - 200) / 130, 0, 1). }
// Above the speed of sound the drag per dynamic pressure is lower: 1300 kN up to 450 m/s, 850 kN from 700 m/s.
// Fast boosters fall straighter and have less: 1200 kN up to 400 m/s, 650 kN from 600 m/s. With the higher values the
// core of a Heavy (peak 62 km) hit the droneship at 24 m/s, and a Jaguar 9 booster that peaked at 41 km arrived too fast
// to stop over its pad.
function dragAccel {
    local spd is ship:velocity:surface:mag.
    local slowD is 1300 - 450 * clamp((spd - 450) / 250, 0, 1).
    local fastD is 1200 - 550 * clamp((spd - 400) / 200, 0, 1).
    return (slowD + (fastD - slowD) * highPeak(31000, 40000)) * ship:q / ship:mass.
}
// Slow boosters lose range on the way down, so they aim farther past the pad while they are high. One that peaked at 41 km
// lost none of it: it came 118 m too far and hovered back to the droneship. 1 for such a flight, 0 for slow boosters and for
// the core of a Heavy.
function keepsRange { return highPeak(31000, 40000) * (1 - highPeak(45000, 60000)). }
// 0 for a booster that peaked at the first height, 1 from the second on.
function highPeak {
    parameter a, b.
    return clamp((peak - a) / (b - a), 0, 1).
}

function toggleSoot {
    local n is 0.
    for m in ship:modulesnamed("ModuleTundraSoot") {
        for a in m:allactionnames {
            if a:tolower:contains("soot") { m:doaction(a, true). set n to n + 1. break. }
        }
    }
    say("soot on " + n + " parts").
}

// ---------------------------------------------------------------- booster cores: recovery
local landAlt is 0.          // ASL altitude of the landing surface (sea level, terrain, or pad)
local hasPad is false.       // RTLS: landing on a pad
local padGeo is kscPad.      // target pad (GeoCoordinates) when hasPad
local myTank is 0.
local bnd is 0.              // vessel bounds, refreshed while the legs move
local bndTime is 0.
local stageText is "".
local reportsTimeline is false.  // only the camera booster feeds the webcast timeline

function bottomHeight {
    if time:seconds - bndTime > 1 { set bnd to ship:bounds. set bndTime to time:seconds. }
    return bnd:bottomalt - landAlt.
}

function useTrajectories { return addons:hasaddon("tr") and addons:tr:available and kuniverse:activevessel = ship. }

// MechJeb as a helper (FalconTools bridge): its drag-aware landing prediction, used when Trajectories has none.
// Returns a list: empty, or one GeoCoordinates.
function mechjebImpact {
    local f is dir + "mjpred_" + role + ".txt".
    if not exists(f) { return list(). }
    local p is open(f):readall:string:split(";").
    if p:length < 3 or p[0] <> "LANDED" { return list(). }
    return list(latlng(p[1]:tonumber(0), p[2]:tonumber(0))).
}

// Predicted touchdown point: Trajectories (with drag) for the active vessel, else MechJeb's prediction, else flat-earth
// vacuum ballistics. Read once per tick at the start of the tick (the prediction must not vanish between asking whether
// it exists and reading it: kOS would stop the program) and kept as coordinates.
local impactGeo is kscPad.
local impactFrom is "".
function updateImpact {
    if useTrajectories() and addons:tr:hasimpact {
        set impactGeo to addons:tr:impactpos.
        set impactFrom to "Trajectories".
        return.
    }
    local mj is mechjebImpact().
    if mj:length > 0 { set impactGeo to mj[0]. set impactFrom to "MechJeb". return. }
    set impactGeo to body:geopositionof(horiz(ship:velocity:surface) * fallTime()).
    set impactFrom to "ballistic estimate".
}

function fallTime {
    local vz is ship:verticalspeed.
    return (vz + sqrt(max(0, vz ^ 2 + 2 * gravity() * max(0, altitude - landAlt)))) / gravity().
}

// Horizontal vector from the predicted touchdown point to the pad (what still has to be corrected).
// aimLong: metres past the pad (along the flight path) to aim at while falling. The landing burn can always fall a bit
// shorter, but hardly fly further.
local aimLong is 0.
function missVec {
    if not hasPad { return v(0, 0, 0). }
    return horiz(padGeo:position - impactGeo:position) + unit(horiz(ship:velocity:surface)) * aimLong.
}

// Trajectories setup for the active booster: the pad as target and an engine-first (retrograde, 0 deg AoA)
// descent profile, so its drag-aware prediction matches how the booster actually falls.
function setupTrajectories {
    if not useTrajectories() { return false. }
    addons:tr:settarget(padGeo).
    addons:tr:resetdescentprofile(0).
    set addons:tr:retrograde to true.
    return true.
}

// Landing-zone steering: around surface retrograde, tilted by the impact error (impact minus pad), limited to aoa
// degrees. Positive aoa while falling unpowered (body lift carries the impact towards the pad), negative under thrust
// (the engine pushes it there).
// Tilt angle = atan(error / speed), capped at |aoa|.
local aoaLimit is 0.
local peak is 0.            // m, highest point of the booster's flight
local burnSpeed is 40.      // m/s the running burn is expected to take off, sets the tilt against sideways errors
// Range trim: once the booster has settled engine first, a short burn against the flight direction pulls the predicted
// landing point back to 250 m past the pad. The turn before costs a different distance on every flight.
function trimRange {
    function past { return vdot(impactGeo:position - padGeo:position, unit(horiz(ship:velocity:surface))). }
    // The same burn takes out the sideways error: 130 m left here stayed until the landing burn, and leaning against it
    // all the way down braked the booster until it fell 230 m short. At high speed a core only bears a small tilt.
    set aoaLimit to choose -4 if ship:velocity:surface:mag > 500 else -12.
    local goal is 250 - 60 * keepsRange().   // m past the pad
    local calm is time:seconds.
    waitFor({
        set burnSpeed to max(8, (past() - goal) / max(20, fallTime())).
        if vang(ship:facing:forevector, zoneSteer():forevector) > 4 { set calm to time:seconds. }
        return time:seconds - calm > 1.5 or altitude < 14000.
    }).
    local before is past().
    if before > goal + 100 {
        local thr is 0.02.
        lock throttle to thr.
        local t0 is time:seconds.
        waitFor({
            set thr to clamp((past() - goal + 30) / max(20, fallTime()) / maxAccel(), 0.02, choose 1 if landingOff else 0.4).
            return past() < goal or fuelFrac(myTank) < 0.08 or time:seconds - t0 > (choose 30 if landingOff else 15).
        }).
        lock throttle to 0.
    }
    say("range trim at " + km(altitude) + ": " + round(before) + " m past the pad, now " + round(past()) + " m, "
        + round(vxcl(unit(horiz(ship:velocity:surface)), missVec()):mag) + " m to the side").
    set burnSpeed to 40.
}
function zoneSteer {
    local retro is -ship:velocity:surface:normalized.
    // Steer the error out over 3 s, not at once: with full tilt for every 130 m the booster turned from one limit to the
    // other, swung more each time and flipped over.
    local miss is missVec() / 3.
    local fwd is unit(horiz(ship:velocity:surface)).
    if aoaLimit < 0 {
        // Engines burning: the length of the burn sets the range, the tilt takes out the sideways error. The air alone
        // cannot do that later (flown: 250 m to the side stayed 250 m at 5 deg, then a 45 s hover to the droneship).
        local cross is vxcl(fwd, missVec()).
        return lookdirup(retro + unit(vxcl(retro, cross)) * tan(min(-aoaLimit, arctan(cross:mag / max(5, fallTime()) / burnSpeed))), ship:facing:topvector).
    }
    if aoaLimit > 0 {
        // Falling short: tilting brakes more than it lifts, so the harder the tilt, the shorter it falls (flown: 180 m
        // became 880 m at 5 deg). Tilt only against flying too far and against sideways errors.
        set miss to miss - fwd * max(0, vdot(miss, fwd)).
    }
    local lat is vxcl(retro, -miss).
    local ang is min(aoaLimit, arctan(lat:mag / max(1, ship:velocity:surface:mag))).
    return lookdirup(retro + unit(lat) * tan(ang), ship:facing:topvector).
}

function boosterEvent {
    parameter e, text.
    say(text).
    set stageText to e.
    if not homeconnection:isconnected { return. }
    // A Heavy core next to recovered side boosters reports under its own names.
    if secondCore {
        if e = "BOOSTBACK" or e = "ENTRY BURN" or e = "LANDING BURN" { log "CORE " + e + ";" + time:seconds to dir + "events.txt". }
        if e = "LANDING" { log "CORE TOUCHDOWN;" + time:seconds to dir + "events.txt". }
        if e = "BOOSTER LOST" { log "CORE LOST;" + time:seconds to dir + "events.txt". }
        if e = "LANDING ABORT" { log "CORE LANDING ABORT;" + time:seconds to dir + "events.txt". }
    } else if reportsTimeline { log e + ";" + time:seconds to dir + "events.txt". }
}

local secondCore is false.
local onCamera is false.
local lastBeat is 0.

// Flight termination: a booster that has tipped over on its way down and stays that way for 1.5 s is blown up. A core once
// turned sideways at 3 km and came down 1.4 km from the droneship. Not in thin air, where it can still turn back, and
// not close to the ground.
local fts is true.
local tumbling is -1.        // time it tipped over
local destruct is false.     // asked for by destruct_<tag>.txt (test)
function watchTumble {
    local vel is ship:velocity:surface.
    local off is choose vang(ship:facing:forevector, -vel) if vel:mag > 100 else tilt().
    local falling is (stageText = "AERODYNAMIC DESCENT" and ship:q > 0.1) or stageText = "LANDING BURN".
    if not falling or altitude - landAlt < 100 or (off < 50 and not destruct) { set tumbling to -1. return. }
    if tumbling < 0 { set tumbling to time:seconds. }
    if time:seconds - tumbling < 1.5 { return. }
    lock throttle to 0.
    boosterEvent("BOOSTER LOST", "[!] out of control at " + km(altitude) + ", " + round(off) + " deg off, flight terminated").
    writeFile("fts_" + role + ".txt", "1").
    wait until false.
}

// Landing abort by the flight controller (abort_<tag>.txt from the launch control window): the booster gives up its pad or
// the droneship and comes down in the sea east of it. fc_<tag>.txt tells the window what is still possible.
local wantsPad is false.     // this booster is going to land on a pad or the droneship
local boostDone is false.    // the boostback is over (or there is none)
local landingOff is false.   // aborted
local retrim is false.       // the aim has moved: trim the range again
local fcState is "".
// First open water east of the pad: deep enough for 600 m, and far enough from a droneship.
function seaPoint {
    local perM is 1 / (body:radius * constant:degtorad).
    local d is 600.
    until d > 20000 {
        local ok is true.
        for more in list(0, 300, 600) {
            if latlng(padGeo:lat, padGeo:lng + (d + more) * perM):terrainheight > -5 { set ok to false. }
        }
        if ok { break. }
        set d to d + 200.
    }
    return latlng(padGeo:lat, padGeo:lng + (d + 600) * perM).
}
// Too short already (over the sea): fall there. Else aim for the water, the range trim burn shortens the flight.
function goForSea {
    if not hasPad { return. }
    local sea is seaPoint().
    set landAlt to 0.
    if vdot(impactGeo:position - sea:position, heading(90, 0):vector) > -300 { set hasPad to false. }
    else { set padGeo to sea. set retrim to true. }
}
function canAbort {
    return wantsPad and not landingOff and stageText <> "LANDING BURN" and stageText <> "LANDED" and stageText <> "SPLASHDOWN"
        and (ship:verticalspeed > 0 or altitude > 15000).
}
function flightController {
    if exists(dir + "abort_" + role + ".txt") {
        deletepath(dir + "abort_" + role + ".txt").
        if canAbort() {
            local stageBefore is stageText.
            set landingOff to true.
            boosterEvent("LANDING ABORT", "[!] landing aborted by the flight controller at " + km(altitude) + ", going for the sea").
            set stageText to stageBefore.
            if boostDone { goForSea(). }
        } else { say("[!] too late to abort the landing"). }
    }
    local state is choose "abort" if landingOff else (choose "none" if not wantsPad else (choose "ready" if canAbort() else "late")).
    if state <> fcState { set fcState to state. writeFile("fc_" + role + ".txt", state). }
}

function boosterTick {
    updateImpact().
    engineTick().
    if fts { watchTumble(). }
    flightData(role, (choose horiz(padGeo:position):mag if hasPad and stageText = "LANDING BURN" else missVec():mag), aoaLimit).
    if time:seconds - lastBeat < 1 { return. }
    set lastBeat to time:seconds.
    if homeconnection:isconnected {
        if exists(dir + "destruct_" + role + ".txt") { set destruct to true. }
        flightController().
    }
    // Without its control unit (interstage or nose cone) or its engines the booster cannot be flown any more.
    if ship:modulesnamed("ModuleCommand"):length = 0 or ship:modulesnamed("ModuleTundraEngineSwitch"):length = 0 {
        boosterEvent("BOOSTER LOST", "[!] booster broke up at " + km(altitude) + ", recovery abandoned").
        lock throttle to 0.
        unlock steering.
        wait until false.
    }
    writeFile("heartbeat_" + role + ".txt", time:seconds:tostring).
    if not onCamera and homeconnection:isconnected and exists(dir + "camera.txt") and open(dir + "camera.txt"):readall:string:trim = role {
        set onCamera to true.
        kuniverse:forcesetactivevessel(ship).
        if hasPad { setupTrajectories(). }
        say(choose "camera on the center core" if secondCore else "camera on this booster").
    }
}

function waitFor { parameter cond. until cond() { boosterTick(). wait 0. } }

// Boostback on 3 engines (RTLS):
//  - flip: loosened steering limits, RCS and a little thrust for the engine gimbals. The nose swings up and over, so
//    this thrust only adds height.
//  - burn: the remaining speed change is miss / fall time, and the throttle follows it, so the burn ends gently on the
//    aim point. Stops there, when the miss grows again, or at the 10 % fuel floor that the landing burn needs.
//  - the aim point is slightly past the pad: the landing burn shortens the glide
// Metres past the pad: turning around with the thrusters after the burn costs 450-2000 m, different every time. Too short
// cannot be corrected any more, so aim well past the pad; the trim burn takes out what is left (see trimRange).
local aimPast is 1800.
// Farther still for the core of a Heavy (it peaks above 45 km): its entry burn ends when it has come back to 600 m, so this
// sets how much it brakes, 1300 m for 100 m/s. With 600 m here a core launched from 39A fell at 760 m/s through 7 km, where
// the air pressed so hard on it (1.4 atm) that it rocked more and more and tipped over. Up to 1.1 atm cores fell calmly.
local entryLoss is 1500.
// The Falcon 9 booster loses more than the side boosters while it turns over after the boostback: with 1000 m it came
// down 200 to 350 m short.
local coreLoss is 850.
local entryDv is 250.
function boostback {
    setupTrajectories().
    setEngines(1).
    boosterTick().
    local m0 is missVec().
    local aimGeo is body:geopositionof(padGeo:position + unit(m0) * (aimPast + (choose entryLoss if ship:obt:apoapsis > 45000 else (choose coreLoss if role = "core" else 0)))).
    function aimMiss { return horiz(aimGeo:position - impactGeo:position). }
    local thr is 0.
    local burnDir is unit(m0) + up:vector * 0.05.
    // Turn over calmly: at 6 s it turned faster than it could stop and swung past the direction again and again.
    set steeringmanager:maxstoppingtime to 3.
    lock throttle to thr.
    // The new direction is almost exactly behind the booster, so either way round is equally short. Always go over the
    // top: with the nose down the engines cost 3 km of height during the flip.
    local flipDir is burnDir.
    lock steering to lookdirup(flipDir, ship:facing:topvector).
    local tf is time:seconds.
    set stageText to "FLIP".
    until vang(ship:facing:forevector, burnDir) < 30 or time:seconds - tf > 60 or landingOff {
        boosterTick().
        set burnDir to unit(aimMiss()) + up:vector * 0.05.
        set flipDir to choose unit(aimMiss()) * 0.3 + up:vector if vang(ship:facing:forevector, burnDir) > 100 else burnDir.
        set thr to 0.12.
        wait 0.
    }
    lock steering to lookdirup(burnDir, ship:facing:topvector).
    if not landingOff { boosterEvent("BOOSTBACK", "boostback burn after a " + round(time:seconds - tf) + " s flip (roll " + round(vdot(ship:angularvel, ship:facing:forevector) * constant:radtodeg) + " deg/s), miss " + km(missVec():mag) + " (" + impactFrom + ")"). }
    local best is aimMiss():mag.
    until landingOff {
        boosterTick().
        local m is aimMiss().
        if m:mag < best { set best to m:mag. }
        if m:mag < 50 or (m:mag > best + 200 and best < 5000) or fuelFrac(myTank) < 0.10 { break. }
        if m:mag > 500 { set burnDir to unit(m) + up:vector * 0.05. }  // hold the direction for the last bit
        local align is clamp((30 - vang(ship:facing:forevector, burnDir)) / 20, 0, 1).
        set thr to align * clamp(m:mag / max(20, fallTime()) / maxAccel(), 0.03, 1).
        wait 0.
    }
    set thr to 0.
    set steeringmanager:maxstoppingtime to 2.
    say("boostback done, impact " + round(missVec():mag) + " m from the pad, fuel " + round(fuelFrac(myTank) * 100) + " %").
}

function flyBooster {
    wait until not core:messages:empty.
    local c is core:messages:pop():content.
    set t0 to c["t0"].
    set fts to c["fts"].
    local mode is choose c["sideMode"] if role:startswith("side") else c["coreMode"].
    local padName is c[role + "Pad"].
    if mode = "Droneship" { set padName to shipName. }
    if (mode = "KSC pad" or mode = "Droneship") and not c["pads"]:haskey(padName) { set mode to "Ocean". }
    set myTank to core:part:parent.
    wait until ship:partstagged("upper"):length = 0.
    set sepTime to time:seconds.
    until core:messages:empty { set t0 to core:messages:pop():content["t0"]. }  // new liftoff time after a hold
    wait 0.1.
    gapOpened().  // start distance to the other stage
    wait 0.9.  // let KSP finish creating the new vessel
    if altitude < 2000 { say("[!] separated on or near the ground: no recovery"). return. }
    extendPhysicsRange().  // this new vessel's own load distances
    writeFile("mjcmd_" + role + ".txt", "predict").  // MechJeb landing prediction as a helper (if installed)
    say("separated at " + km(altitude) + ", " + round(ship:velocity:surface:mag) + " m/s, mode " + mode).

    // Camera: switch to this booster (side booster 1 on the Heavy). Forced: KSP refuses a normal switch while
    // another vessel is under thrust in the atmosphere. Retry: the new vessel may not be ready right after separation.
    set camera to cameraBooster(c).
    set reportsTimeline to role = camera.
    set secondCore to role = "core" and camera <> "core".
    // On a Heavy the main view follows side booster 1 until both side boosters stand, then the center core (camera.txt).
    // With the view on the far away core, the side boosters would touch down without solid ground.
    if c["follow"] = "Booster" and role = camera {
        if secondCore { set onCamera to true. }
        local tries is 0.
        until kuniverse:activevessel = ship or tries >= 10 {
            kuniverse:forcesetactivevessel(ship).
            wait 0.5.
            set tries to tries + 1.
        }
        say(choose "camera on this booster" if kuniverse:activevessel = ship else "[!] could not switch camera").
    }
    if c["soot"] = "At separation" { toggleSoot(). }
    if mode = "Expend" { say("expended"). return. }

    set wantsPad to mode = "KSC pad" or mode = "Droneship".
    lock throttle to 0.
    unlock steering.
    rcs on.
    // Side boosters start right next to the core: grid fins stay in until they are clear of it.
    local fromSide is role:startswith("side").
    if not fromSide { brakes on. }
    set stageText to "COAST".
    // Separation like the real thing: cold gas pushes the booster back and sideways out of the upper stage's exhaust
    // line. The upper stage lights at 14 m; flip once it is 60 m away, so the turning booster cannot touch it.
    set ship:control:fore to -1.
    if not fromSide { set ship:control:starboard to 1. }
    waitFor({ return gapOpened() > 60 or time:seconds - sepTime > 30. }).
    set ship:control:neutralize to true.
    brakes on.

    if (mode = "KSC pad" or mode = "Droneship") and not landingOff {
        local p is c["pads"][padName].
        set padGeo to latlng(p[0], p[1]).
        set landAlt to p[2].
        set hasPad to true.
        boostback().
    }
    set boostDone to true.
    if landingOff { goForSea(). }
    set stageText to "GRID FINS DEPLOYED".
    // Above the air: fall engine first without tilt. The cold gas thrusters sit at the top only, so every puff also
    // pushes the booster sideways: holding a tilt with them moved the impact point by 500 m. They fire only when needed.
    set aoaLimit to 0.
    lock steering to zoneSteer().

    // Entry burn on 3 engines at 32.5 km until slower than 500 m/s, only for a real atmospheric entry
    // (the booster peaked above 45 km). A low-MECO RTLS flight skips it: it would cancel the boostback velocity.
    set peak to max(altitude, ship:obt:apoapsis).
    waitFor({
        local err is vang(ship:facing:forevector, -ship:velocity:surface).
        if err > 12 { rcs on. } else if err < 3 and ship:angularvel:mag < 0.02 { rcs off. }
        // Take up the entry burn's sideways tilt just before it starts.
        if hasPad and ship:verticalspeed < 0 and altitude < 35000 and peak > 45000 and ship:velocity:surface:mag > 600 { set aoaLimit to -5. rcs on. }
        return ship:verticalspeed < 0 and altitude < 32500.
    }).
    rcs on.
    if peak > 45000 and ship:velocity:surface:mag > 600 {
        setEngines(1).
        if c["soot"] = "At entry burn" { toggleSoot(). }
        boosterEvent("ENTRY BURN", "entry burn at " + round(ship:velocity:surface:mag) + " m/s").
        if hasPad { set aoaLimit to -5. }
        lock throttle to 1.
        // The burn also sets the range: it ends when the predicted landing point has come back to the aim point.
        local v0 is ship:velocity:surface:mag.
        waitFor({
            local used is v0 - ship:velocity:surface:mag.
            local past is vdot(impactGeo:position - padGeo:position, unit(horiz(ship:velocity:surface))).
            local enough is choose (used > entryDv * 0.4 and past < 600) or used > entryDv * 1.8 if hasPad else used > entryDv.
            return enough or ship:velocity:surface:mag < 500 or fuelFrac(myTank) < 0.08.
        }).
        say("entry burn done at " + round(ship:velocity:surface:mag) + " m/s, impact " + round(missVec():mag) + " m from the pad").
        lock throttle to 0.
    } else {
        if c["soot"] = "At entry burn" { toggleSoot(). }
        // "SKIP" lines are for the upper core only: it takes the event off the timeline
        if reportsTimeline and homeconnection:isconnected { log "SKIP ENTRY BURN;" + time:seconds to dir + "events.txt". }
    }
    if hasPad { set retrim to false. trimRange(). }
    set stageText to "AERODYNAMIC DESCENT".
    set aoaLimit to 4.

    // Landing burn on 3 engines, as late as is safe: planned with 80 % of the braking power plus half of the air drag
    // (it fades with speed), and lit 0.5 s early for the engine start: about 4.5 km. Below 3 km three engines cannot stop
    // it any more. The higher the booster peaked the later it starts, up to 90 % and 60 % of the drag for the core of a Heavy
    // (at about 7.6 km, from 800 m/s). An early burn falls short. The AoA limit shrinks with height below 10 km.
    setEngines(1).
    if not hasPad { set landAlt to max(0, ship:geoposition:terrainheight). }
    set bnd to ship:bounds.
    function burnHeight {
        local fast is highPeak(31000, 60000).
        local net is (0.8 + 0.1 * fast) * brakeAccel() * cos(min(45, vang(up:vector, -ship:velocity:surface))) - gravity()
            + dragAccel() * (0.5 + 0.1 * fast).
        return ship:verticalspeed ^ 2 / (2 * max(3, net)) - ship:verticalspeed * 0.5.
    }
    until altitude - landAlt < 10000 and bottomHeight() <= burnHeight() {
        boosterTick().
        if retrim and hasPad and altitude > 14500 { set retrim to false. trimRange(). }
        if not hasPad { set landAlt to max(0, ship:geoposition:terrainheight). }
        // Come in from the far side: boosters that got short on the way down could not make it up again.
        // The later the burn starts, the less it falls short of the predicted point: 130 m for a booster, 160 m if it
        // peaked at 41 km, 220 m for the core.
        // A core from 39A peaks at 65 km and brakes longer at entry, so its landing burn starts lower: it came 99 m too far.
        set aimLong to 105 + 45 * highPeak(31000, 40000) + 40 * highPeak(31000, 60000) - 140 * highPeak(60000, 65000) + 130 * (1 - 0.85 * keepsRange()) * clamp((altitude - 5000) / 12000, 0, 1).
        // Fast in thick air a tilted booster can flip over: flown, 9 deg at 850 m/s could not be steered back.
        // 15 deg up to 500 m/s, 5 deg from 750 m/s.
        set aoaLimit to clamp(15 - (ship:velocity:surface:mag - 500) * 0.04, 5, 15).
        // In thin air a tilt hardly moves the landing point, and the fins cannot stop the turn.
        set aoaLimit to min(aoaLimit, clamp(3 + ship:q * 100, 3, 10)).
        if altitude < 10000 { set aoaLimit to min(aoaLimit, clamp(bottomHeight() / 100, 3, 15)). }
        wait 0.
    }
    if landingOff {   // no spot to reach: straight down from here
        set hasPad to false.
        set landAlt to max(0, impactGeo:terrainheight).
        say("aborted landing: coming down " + (choose "in the sea" if impactGeo:terrainheight < 0 else "on land, too late for the sea")).
    }
    boosterEvent("LANDING BURN", "landing burn at " + round(bottomHeight()) + " m, " + round(ship:velocity:surface:mag) + " m/s, " + round(horiz(padGeo:position):mag * (choose 1 if hasPad else 0)) + " m from the pad").

    // Braking: three engines slow the booster to 40 m/s at the height from which the center engine alone can stop it at
    // half of its spare thrust (about 200 m), then the center engine does the rest. If that ever is not enough, the
    // three engines come back.
    // Steering, fast part: stay on retrograde and correct where the path meets the ground with a small tilt, which also
    // cancels gravity's bending of the path. In fast air the side force on the long body beats the tilted thrust and
    // points the other way, so the sign and size of the tilt follow from the balance of both.
    // Steering, below 90 m/s: tilt the thrust so that position and drift reach zero over the pad at touchdown.
    local thrCmd is 1.
    local aimVec is up:vector.
    local tiltNow is 0.    // deg, tilt off retrograde in the fast part
    local tiltTime is time:seconds.
    lock throttle to thrCmd.
    lock steering to lookdirup(aimVec, ship:facing:topvector).
    local lastVS is 0.
    local lowTime is time:seconds.
    local handover is 40.  // m/s, speed at which one engine takes over
    local rescued is false.
    local lockH is 8.      // m, below this the booster is locked vertical
    // Not over the pad yet when the center engine has taken over: stay at 45 m, move over and stop there, then go down.
    local holdH is 45.
    local overPad is not hasPad.
    until ship:status = "SPLASHED" or ship:status = "LANDED" or time:seconds - lowTime > 1.5 {
        boosterTick().
        if not hasPad { set landAlt to max(0, ship:geoposition:terrainheight). }
        local h is bottomHeight().
        local vz is ship:verticalspeed.
        local vh is horiz(ship:velocity:surface).
        local toPad is choose horiz(padGeo:position) if hasPad else v(0, 0, 0).
        // Pad out of reach: do not chase it sideways into the ground, land straight down here.
        if hasPad and toPad:mag > 450 + h {
            say("[!] pad out of reach (" + round(toPad:mag) + " m), landing here").
            set hasPad to false.
            set landAlt to max(0, ship:geoposition:terrainheight).
            set toPad to v(0, 0, 0).
        }
        local speed is ship:velocity:surface:mag.
        local oneNet is max(2, modeThrust[2] * 0.9 / ship:mass - gravity()).
        local overH is clamp(handover ^ 2 / oneNet + 29, 120, 400).
        // Only when the center engine can still stop it in the height that is left.
        if engAsked = 1 and not rescued and vz > -handover - 2 and vz ^ 2 / (2 * oneNet) + 12 < h { setEngines(2). }
        local hold is false.
        if not overPad and engMode = 2 and not engWaiting and h < overH {
            if not hasPad or fuelFrac(myTank) < 0.02 or (toPad:mag < 4 and vh:mag < 1 and tilt() < 4) { set overPad to true. }
            else { set hold to toPad:mag > 4 or h < 80. }
        }
        local left is choose h - holdH if hold else h.  // height to stop in
        local need is (vz ^ 2 - (choose 0 if hold else 6)) / (2 * max(1, left - 4)).  // braking for that
        local tgo is max(2.5, h / 2).           // time to touchdown
        // wanted vertical acceleration
        local azUp is choose (clamp(-left * 0.4, -7, 3) - vz) * 1.5 if hold
            else (-max(clamp(h / 3, 1, 2), min(7, sqrt(2.4 * max(0, h - 6)))) - vz) * 1.5.
        if h > overH and vz < -handover {
            set azUp to (vz ^ 2 - handover ^ 2) / (2 * max(5, h - overH * 0.93)).
            set tgo to 2 * (h - overH) / (handover - vz) + 2 * overH / (handover + 3).
        } else if left > 5 and vz < -2.5 and need > 1 {
            set azUp to need.
            set tgo to max(2.5, 2 * h / (2.5 - vz)).
        }
        if hold { set azUp to min(azUp, 0.95 * brakeAccel() - gravity()). }  // no need to call the other engines back
        local retro is -ship:velocity:surface:normalized.
        local upThrust is max(0.2 * gravity(), azUp + gravity() - dragAccel() * vdot(retro, up:vector)).
        if engMode = 2 and not engWaiting and h > 15 and upThrust > 1.05 * brakeAccel() {
            set rescued to true.
            setEngines(1).
        }
        if speed > 90 {
            local side is v(0, 0, 0).
            if hasPad {
                local lineMiss is toPad - vh * (h / max(1, -vz)).
                set side to vxcl(retro, lineMiss * (6 / tgo ^ 2) + up:vector * gravity()).
            }
            // sideways force per degree of tilt, kN: thrust minus body side force
            local perDeg is throttle * ship:availablethrust * 0.0175 - sideForce() * ship:q.
            local ang is 0.
            if abs(perDeg) > 2 {
                if abs(perDeg) < 6 { set perDeg to 6 * perDeg / abs(perDeg). }
                set ang to clamp(side:mag * ship:mass / perDeg, -8, 8).
            }
            // Where thrust and side force swap, the tilt changes sides. As a jump of 11 deg it made a core of a Heavy
            // swing past it and turn over at 400 m, so it goes over at 4 deg/s.
            local most is 4 * clamp(time:seconds - tiltTime, 0, 0.5).
            set tiltTime to time:seconds.
            set tiltNow to tiltNow + clamp(ang - tiltNow, -most, most).
            set ang to tiltNow.
            set aimVec to retro + unit(side) * tan(ang).
            set thrCmd to clamp(upThrust / max(0.5, vdot(aimVec:normalized, up:vector)) / max(0.001, brakeAccel()), 0.02, 1).
            set aoaLimit to ang.
        } else {
            // On one engine the booster turned faster than it could stop, and swung by 20 deg from side to side until the
            // fuel was gone. Turn more gently here.
            // Not while it still turns fast: the gentle steering could not stop that.
            if steeringmanager:maxstoppingtime > 1 and (ship:angularvel:mag < 0.12 or engMode = 2) {
                set steeringmanager:maxstoppingtime to 1.
                for turn in list(steeringmanager:pitchpid, steeringmanager:yawpid) { set turn:kp to 0.5. set turn:ki to 0.05. }
            }
            // The booster needs about 1.6 s to turn. Steering by the drift it has now makes it swing from side to side, so
            // use the drift it will have then: the tilt it already has goes on accelerating it.
            local soon is vh + horiz(ship:facing:forevector) * (throttle * ship:availablethrust / ship:mass * 1.6).
            // wanted drift: 2 x distance / time left, but never more than can be stopped again
            local want is unit(toPad) * min(2 * toPad:mag / tgo, min(2.5 * tgo, max(0, (h - lockH) / 8))).
            local ah is (want - soon) * min(1, 3 / tgo) - soon / tgo.
            local maxTilt is min(15, 5 + h / 8).
            if hold or overPad or h < 60 {  // slow and calm: move over the pad, stop the drift, stand upright
                // Far away move over fast, up to 25 m/s, and slow down on the way: at 8 m/s it hovered for over a minute.
                local drift is min(clamp(toPad:mag / 16, 8, 25), min(sqrt(1.4 * toPad:mag), 0.2 * toPad:mag)).
                if not hold and h < 30 { set drift to min(drift, max(0, (h - lockH) / 12)). }
                set ah to (unit(toPad) * drift - soon) * 0.5.
                set maxTilt to choose 8 if h > 20 else 3.
            }
            if h <= lockH { set maxTilt to 0. }
            if h <= lockH { set ah to v(0, 0, 0). }
            if ah:mag > upThrust * tan(maxTilt) { set ah to unit(ah) * upThrust * tan(maxTilt). }
            set aimVec to up:vector * upThrust + ah.
            set thrCmd to clamp(aimVec:mag / max(0.001, brakeAccel()), 0.02, 1).
        }
        if h < 1000 and not gear { gear on. }
        if h > 1 or vz < -0.5 { set lowTime to time:seconds. }  // standing still at the bottom also counts as landed
        set lastVS to vz.
        wait 0.
    }
    // On land the engine holds part of the weight for 2 s more and the booster is steered upright, so all legs come
    // down gently. Cutting it at the first contact dropped the booster on one leg and broke it.
    if ship:status = "SPLASHED" { set thrCmd to 0. }
    else {
        set aimVec to up:vector.
        local touchTime is time:seconds.
        local hold is 0.7 * gravity() / max(0.001, brakeAccel()).
        until time:seconds - touchTime > 2 {
            set thrCmd to hold * (1 - (time:seconds - touchTime) / 2).
            wait 0.
        }
        set thrCmd to 0.
    }
    lock throttle to 0.
    writeFile("mjcmd_" + role + ".txt", "stop").
    boosterEvent("LANDING", (choose "splashdown" if ship:status = "SPLASHED" else "landed") + " at " + round(lastVS, 1) + " m/s, tilt " + round(tilt(), 1) + " deg" + (choose ", " + round(horiz(padGeo:position):mag, 1) + " m from the pad center" if hasPad else "")).
    set stageText to choose "SPLASHDOWN" if ship:status = "SPLASHED" else "LANDED".
    if ship:status = "SPLASHED" { writeFile("down_" + role + ".txt", "1"). }
    else {  // RCS keeps it upright while the legs settle
        local touched is time:seconds.
        wait until time:seconds - touched > 5.
        say("standing at " + round(tilt(), 1) + " deg, " + ship:modulesnamed("ModuleWheelDeployment"):length + " legs").
        writeFile("down_" + role + ".txt", "1").
    }
    unlock steering.
    set ship:control:neutralize to true.

    // RocketFailure test: a booster standing in the water should fall over and be destroyed by the mod.
    // After an aborted landing too: the mod finishes the booster if the flight controller does not trigger the FTS.
    if (c["tipTest"] or landingOff) and ship:status = "SPLASHED" {
        local ts is time:seconds.
        local pushed is false.
        until time:seconds - ts > 60 {
            if not pushed and time:seconds - ts > 15 and tilt() < 75 {
                say("still standing (tilt " + round(tilt(), 1) + "), pushing over with RCS").
                rcs on. set ship:control:pitch to 1. set pushed to true.
            }
            wait 0.5.
        }
        set ship:control:neutralize to true.
        say("[!] RocketFailure test: booster still alive 60 s after splashdown").
        rcs off.
        sas on.  // tells FalconTools that the test is over
    } else {
        rcs off.
        sas on.
    }
}

// ----------------------------------------------------------------
if ship:status <> "PRELAUNCH" {
    print "falcon mission (" + role + "): not on the pad, nothing to do.".
} else if role = "upper" {
    flyUpper().
} else if role = "core" or role = "side1" or role = "side2" {
    flyBooster().
} else if satNames:haskey(role) {
    flySatellite().
} else {
    print "falcon mission: unknown core tag '" + role + "'.".
}
