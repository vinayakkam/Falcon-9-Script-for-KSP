"""Make the kOS-equipped Jaguar 9 / Jaguar Heavy crafts from Tundra Exploration's example crafts.

- Adds a radial kOS core (CX-4181 radial, boot /boot/falcon.ks) to the S2 tank (tag "upper") and to every
  S1 booster tank (tag "core", plus "side1"/"side2" on the Heavy).
- Pins Tundra's 1000 t erector platform to the ground with four stock launch clamps hidden in its base (on its own
  the erector can settle and let the rocket lean). The clamps release on the erector's stage.
- Adds HullcamVDS cameras: one on every booster looking down (tags "cam_core", "cam_side1", "cam_side2"), one on the S2
  tank looking at the engine ("cam_engine") and one on the payload adapter looking up at the payload ("cam_payload").
- Writes a second version of each rocket with satellites under the fairing: one on the Jaguar 9, two on the Heavy. Each
  has its own kOS core (tags "sat1", "sat2"), which opens the solar panels and antennas after the release.
- Puts the Jaguar skin (make_skins.py) on the boosters: the emblem at the top of the tank, the name below it.

usage: python make_falcon_crafts.py <Tundra Ships/VAB dir> <stock Ships/VAB dir> <output dir>
"""
import math, os, sys

def qmul(a, b):
    ax, ay, az, aw = a; bx, by, bz, bw = b
    return (aw*bx + ax*bw + ay*bz - az*by, aw*by - ax*bz + ay*bw + az*bx,
            aw*bz + ax*by - ay*bx + az*bw, aw*bw - ax*bx - ay*by - az*bz)

def qinv(q): return (-q[0], -q[1], -q[2], q[3])

def qrot(q, v):
    return qmul(qmul(q, (v[0], v[1], v[2], 0.0)), qinv(q))[:3]

def yaw(deg):
    a = math.radians(deg) / 2
    return (0.0, math.sin(a), 0.0, math.cos(a))

def vec(s): return tuple(float(x) for x in s.split(","))
def fmt(v): return ",".join("%.7g" % x for x in v)
def add(a, b): return tuple(a[k] + b[k] for k in range(3))
def sub(a, b): return tuple(a[k] - b[k] for k in range(3))

def split(lines):
    header, blocks, i = [], [], 0
    while lines[i] != "PART":
        header.append(lines[i]); i += 1
    while i < len(lines):
        j, depth = i + 1, 0
        while True:
            s = lines[j].strip()
            if s == "{" or s.endswith("{"): depth += 1
            if s == "}": depth -= 1
            j += 1
            if depth == 0: break
        blocks.append(lines[i:j]); i = j
    return header, blocks

def field(b, k):
    for l in b:
        if l.startswith("\t" + k + " = "): return l.split(" = ", 1)[1]

def pid_of(b): return field(b, "part")
def name_of(b): return pid_of(b).rsplit("_", 1)[0]

def link(parent, child_pid):
    k = max(i for i, l in enumerate(parent) if l.startswith(("\tlink = ", "\tattN = ", "\tsrfN = ")))
    parent.insert(k + 1, "\tlink = " + child_pid)

def header_lines(pid, n, pos, rot, parent, istg, sidx, stacked=False, strutted=False):
    ppos, prot = vec(field(parent, "pos")), vec(field(parent, "rot"))
    rel = qrot(qinv(prot), sub(pos, ppos))
    return [
        "PART", "{", "\tpart = " + pid, "\tpartName = Part", "\tpersistentId = %d" % (1999100 + n),
        "\tpos = " + fmt(pos), "\tattPos = 0,0,0", "\tattPos0 = " + fmt(rel),
        "\trot = " + fmt(rot), "\tattRot = 0,0,0,1", "\tattRot0 = " + fmt(qmul(qinv(prot), rot)), "\tmir = 1,1,1",
        "\tsymMethod = Radial", "\tautostrutMode = %s" % ("Grandparent" if stacked or strutted else "Off"), "\trigidAttachment = %s" % stacked,
        "\tistg = %d" % istg, "\tresPri = 0", "\tdstg = 0", "\tsidx = %d" % sidx, "\tsqor = %d" % istg,
        "\tsepI = 0", "\tattm = %d" % (0 if stacked else 1),
        "\tsameVesselCollision = False", "\tmodCost = 0", "\tmodMass = 0", "\tmodSize = 0,0,0",
    ] + ([] if stacked else ["\tsrfN = srfAttach," + pid_of(parent)])

def kos_part(n, tag, parent, offset=None, rot=(0.0, 0.0, 0.0, 1.0)):
    if offset is None:  # +X side of the tank, outward-facing (identity rotation)
        offset = (1.30, 1.0 if ".S2." in pid_of(parent) else 8.0, 0.0)
    pos = add(vec(field(parent, "pos")), offset)
    pid = "kOSMachineRad_%d" % (4294800000 + n)
    return pid, header_lines(pid, n, pos, rot, parent, 0, -1) + [
        "\tMODULE", "\t{", "\t\tname = kOSProcessor", "\t\tisEnabled = True", "\t\tbootFile = /boot/falcon.ks", "\t}",
        "\tMODULE", "\t{", "\t\tname = KOSNameTag", "\t\tisEnabled = True", "\t\tnameTag = " + tag, "\t}",
        "\tRESOURCE", "\t{", "\t\tname = ElectricCharge", "\t\tamount = 5", "\t\tmaxAmount = 5", "\t\tflowState = True",
        "\t\tisTweakable = True", "\t\thideFlow = False", "\t\tisVisible = True", "\t\tflowMode = Both", "\t}", "}",
    ]

def resource(name, units, most=None):
    return ["\tRESOURCE", "\t{", "\t\tname = " + name, "\t\tamount = %d" % units, "\t\tmaxAmount = %d" % (most or units),
            "\t\tflowState = True", "\t\tisTweakable = True", "\t\thideFlow = False", "\t\tisVisible = True",
            "\t\tflowMode = Both", "\t}"]

def name_tag(tag):
    return ["\tMODULE", "\t{", "\t\tname = KOSNameTag", "\t\tisEnabled = True", "\t\tnameTag = " + tag, "\t}"] if tag else []

def surface_part(part, n, parent, offset, rot, tag="", strutted=False):
    pid = "%s_%d" % (part, 4294600000 + n)
    pos = add(vec(field(parent, "pos")), offset)
    return pid, header_lines(pid, 200 + n, pos, rot, parent, 0, -1, False, strutted) + name_tag(tag) + ["}"]

# Four struts around the long axis from `low` to `high`: (part, height above its origin, distances of its surface from the axis
# at 45, 135, 225 and 315 degrees).
# KSP drops them when a decoupler parts the two ends.
def struts(n, low, high):
    made = []
    for i, a in enumerate((45, 135, 225, 315)):
        ux, uz = math.cos(math.radians(a)), math.sin(math.radians(a))
        foot, head = ((r[i] * ux, y, r[i] * uz) for _, y, r in (low, high))
        rot = facing("-x", a)
        pid, p = surface_part("strutConnector", n + i, low[0], foot, rot)
        start, end = add(vec(field(low[0], "pos")), foot), add(vec(field(high[0], "pos")), head)
        way = qrot(qinv(rot), sub(end, start))
        length = math.sqrt(sum(c * c for c in way))
        p[3] = "\tpartName = CompoundPart"
        p[-1:] = ["\tPARTDATA", "\t{", "\t\ttgt = " + pid_of(high[0]).rsplit("_", 1)[1], "\t\tpos = " + fmt(way), "\t\trot = 0,0,0,1",
                  "\t\tdir = " + fmt([c / length for c in way]), "\t}",
                  "\tMODULE", "\t{", "\t\tname = CModuleLinkedMesh", "\t\tisEnabled = True", "\t}",
                  "\tMODULE", "\t{", "\t\tname = CModuleStrut", "\t\tisEnabled = True", "\t}", "}"]
        link(low[0], pid); made.append(p)
    return made

# Part stacked on top of `parent`: `top` is the parent's node (name, height), `bottom` the height of the part's own node.
# `names` are the part's own node names, for the parts whose "top" node is at their lower end.
def stack_part(part, n, parent, top, bottom, resources=(), own_top=None, rot=(0.0, 0.0, 0.0, 1.0), names=("bottom", "top")):
    pid = "%s_%d" % (part, 4294600000 + n)
    pos = add(vec(field(parent, "pos")), (0.0, top[1] - bottom, 0.0))
    node = lambda name, other, y, d: "\tattN = %s,%s_0|%.7g|0_0|%d|0_0|%.7g|0_0|%d|0" % (name, other, y, d, y, d)
    body = [node(names[0], pid_of(parent), bottom, -1)] + ([node(names[1], "Null_0", own_top, 1)] if own_top is not None else [])
    old = [i for i, l in enumerate(parent) if l.startswith("\tattN = %s,Null_0" % top[0])]
    for i in old: parent[i] = node(top[0], pid, top[1], 1)
    if not old: raise SystemExit("no free node %s on %s" % (top[0], pid_of(parent)))
    link(parent, pid)
    return header_lines(pid, 200 + n, pos, rot, parent, 0, -1, True) + body + list(resources) + ["}"]

# Communications satellite, built like a real one from the bottom up:
#   ion engine, propulsion module (MTM stage: xenon, reaction wheels, thruster clusters), payload module (MPO: its own
#   computer and a pointing dish) and a 2 m relay dish on the topmost satellite. On the walls: two 7 m Gigantor wings, two
#   folding dishes, a magnetometer boom, two gold foil tanks, two radiators, batteries, sensors, navigation lights and the
#   kOS core that flies it.
# The propulsion module's node called "top" is at its lower end. Its walls, seen from its origin (upper end, y = 0): +-X are
# 0.60 m out where the wings sit, +Z is flat at 0.74 m, -Z is a blunt wedge with two faces 15 degrees off -Z. The payload
# module is turned by 90 degrees, so that its flat walls (0.55 and 0.72 m out) are under the folded wings.
def facing(axis, angle):
    """Rotation that points a wall part away from the wall: `axis` is the part's own outward axis, `angle` the direction in
    degrees from +X towards +Z."""
    if axis == "-x": return yaw(180 - angle)
    if axis == "-z": return yaw(270 - angle)
    if axis == "+x": return yaw(-angle)
    a, h = math.radians(angle), math.sqrt(0.5)       # "+y"
    return (math.sin(a) * h, 0.0, -math.cos(a) * h, h)

def satellite(k, tag, base, top, last, below=None):
    n = 10 + 30 * k
    engine = stack_part("ionEngine", n, base, top, -0.187, (), 0.2136)
    bus = stack_part("MtmStage", n + 1, engine, ("top", 0.2136), -0.95,
                     resource("ElectricCharge", 4000) + resource("XenonGas", 1500, 3800), 0.0, names=("top", "bottom"))
    payload = stack_part("MpoProbe", n + 2, bus, ("bottom", 0.0), -0.5,
                         resource("LiquidFuel", 18, 45) + resource("Oxidizer", 22, 55) + resource("ElectricCharge", 1000), 0.5, yaw(90))
    parts = [engine, bus, payload]
    def wall(part, axis, angle, x, y, z, on=bus):
        pid, p = surface_part(part, n + 3 + len(parts), on, (x, y, z), facing(axis, angle), strutted=True); link(on, pid); parts.append(p)
    for s, a in ((1, 0), (-1, 180)):
        wall("largeSolarPanel", "-x", a, s * 0.67, -0.05, 0.05)
        wall("HighGainAntenna5.v2", "+y", 90, s * 0.28, -0.12, 0.74)
        wall("batteryPack", "-z", 90, s * 0.30, -0.62, 0.74)
        wall("externalTankRound", "-x", 270 + s * 15, s * 0.42, -0.92, -1.03)
        wall("radPanelSm", "-z", 270 + s * 15, s * 0.36, -0.48, -0.72)
        wall("navLight1", "-z", a, s * 0.72, 0.44, 0.0, payload)
    wall("Magnetometer", "+y", 90, 0.0, -0.60, 0.74)
    wall("sensorThermometer", "-z", 90, 0.0, -0.30, 0.74)
    kid, p = kos_part(10 + k, tag, bus, (0.68, -0.30, -0.33), yaw(-15)); link(bus, kid); parts.append(p)
    # Braced against whatever carries the satellite: two of them on top of the stage swung like a whip.
    parts += struts(400 + 10 * k, (base, 0.0, (1.01,) * 4) if k == 0 else (below, 0.38, (0.78, 0.71, 0.75, 0.78)),
                    (bus, -0.72, (0.68, 0.68, 1.03, 1.03)))
    if last: parts.append(stack_part("RelayAntenna50", n + 29, payload, ("top", 0.5), 0.0))
    return payload, parts

def satellites(count, adapter):
    parts, base, top, below = [], adapter, ("top", 0.386), None   # the adapter's own decoupler releases the lowest satellite
    for k in range(count):
        if k:
            below = base
            ring = stack_part("Decoupler.1", 5 + k, base, ("top", 0.5), -0.05, (), 0.05)
            parts.append(ring); base, top = ring, ("top", 0.05)
        base, more = satellite(k, "sat%d" % (k + 1), base, top, k == count - 1, below)
        parts += more
    return parts

# Stock TT18-A launch clamp: attach node (0, 1.354437, 0.8069194) pointing -Z, which ends up facing away from the parent.
CLAMP_NODE = (0.0, 1.354437, 0.8069194)
ANCHOR_RADIUS = 1.6  # metres from the erector centre: inside the platform, under the engine section
ANCHOR_UP = 0.9      # attach point above the erector origin; the clamp's tower base ends up inside the platform base

def clamp_part(n, template, parent, direction, istg, radius, up):
    """direction: outward unit vector in the craft's x/z plane."""
    ppos = vec(field(parent, "pos"))
    # yaw that turns the clamp's -Z (node direction) to `direction`
    rot = yaw(math.degrees(math.atan2(-direction[0], -direction[2])))
    attach = (ppos[0] + direction[0] * radius, ppos[1] + up, ppos[2] + direction[2] * radius)
    pos = sub(attach, qrot(rot, CLAMP_NODE))
    pid = "launchClamp1_%d" % (4294700000 + n)
    body = [l for l in template[2:] if not l.startswith(("\tpart = ", "\tpartName", "\tpersistentId", "\tpos = ", "\tattPos",
            "\trot = ", "\tattRot", "\tmir = ", "\tsymMethod", "\tautostrutMode", "\trigidAttachment", "\tistg", "\tresPri",
            "\tdstg", "\tsidx", "\tsqor", "\tsepI", "\tattm", "\tsameVesselCollision", "\tmodCost", "\tmodMass",
            "\tmodSize", "\tsym = ", "\tsrfN", "\tlink", "\tattN"))]
    return pid, header_lines(pid, 100 + n, pos, rot, parent, istg, 0) + body

def find_template(stock_vab):
    for f in sorted(os.listdir(stock_vab)):
        if not f.endswith(".craft"): continue
        for b in split(open(os.path.join(stock_vab, f), encoding="utf-8-sig").read().splitlines())[1]:
            if name_of(b) == "launchClamp1": return b
    raise SystemExit("no launchClamp1 in stock crafts")

def skin(block, decals):
    """Set the decals of a part's soot shader: {1: texture, 2: ..., 3: ...}, None switches one off."""
    at = block.index("\t\tname = ModuleTundraSoot")
    end = block.index("\t}", at)
    block[at:end] = [l for l in block[at:end] if not l.startswith("\t\tFlag")]
    at += next(k for k, l in enumerate(block[at:end]) if l.startswith("\t\ttoggleSoot")) + 1
    block[at:at] = [l for n, tex in decals.items() for l in ("\t\tFlag%dActive = %s" % (n, tex is not None),
                                                          "\t\tFlag%dTexturePath = %s" % (n, "FalconTools/" + (tex or "Skins/Emblem")))]

def make(src, clamp_template, dst, name, sats=0):
    header, blocks = split(open(src, encoding="utf-8-sig").read().splitlines())

    # Anchor Tundra's erector platform to the ground with small stock clamps hidden in its base; they release with it.
    erector = next(b for b in blocks if name_of(b) == "TE.Ghidorah.Erector")
    release = int(field(erector, "istg"))
    extra, cores, n = [], [], 0
    for d in [(1, 0, 0), (-1, 0, 0), (0, 0, 1), (0, 0, -1)]:
        cid, part = clamp_part(n, clamp_template, erector, d, release, ANCHOR_RADIUS, ANCHOR_UP)
        link(erector, cid); extra.append(part); n += 1

    for b in blocks:
        p = pid_of(b)
        if p.startswith("TE.19.F9.S2.Tank_"):
            cores.append(("upper", b))
        elif p.startswith("TE.19.F9.S1.Tank_"):
            z = vec(field(b, "pos"))[2]
            cores.append(("core" if abs(z) < 0.5 else ("side1" if z > 0 else "side2"), b))
    for k, (tag, parent) in enumerate(cores):
        kid, part = kos_part(k, tag, parent)
        link(parent, kid); extra.append(part)

    # Hullcam cameras. Booster and engine cameras (base on their -X side) sit on the -X side of the tanks, turned around.
    n = 0
    for tag, parent in cores:
        up = tag == "upper"
        a = math.radians(18 if up else 0) / 2          # the engine camera leans in towards the nozzle
        rot = qmul((0.0, 0.0, math.sin(a), math.cos(a)), yaw(180))
        cid, part = surface_part("hc.booster", n, parent, (-1.28, -2.45 if up else 11.0, 0.0), rot, "cam_engine" if up else "cam_" + tag)
        link(parent, cid); extra.append(part); n += 1
    adapter = next(b for b in blocks if name_of(b) == "TE.F9.Fairing.Adapter")
    a = math.radians(12) / 2                           # leaning in towards the payload
    cid, part = surface_part("hc.navcam", n, adapter, (-1.0, 0.0, 0.0), (0.0, 0.0, -math.sin(a), math.cos(a)), "cam_payload")
    link(adapter, cid); extra.append(part)
    extra += satellites(sats, adapter)
    if sats:  # the joint that carries the satellites
        tank = next(b for b in blocks if name_of(b) == "TE.19.F9.S2.Tank")
        tank[tank.index("\trigidAttachment = False")] = "\trigidAttachment = True"

    heavy = "Heavy" in name
    for b in blocks:
        if name_of(b) == "TE.19.F9.S1.Tank": skin(b, {1: "Skins/Emblem", 2: "Skins/Jaguar_Vertical", 3: None})
        if name_of(b) == "TE.19.F9.S1.Interstage":
            skin(b, {1: None if heavy else "Skins/Jaguar_9", 2: "Skins/Jaguar_Heavy" if heavy else None, 3: None})

    out = []
    for l in header:
        if l.startswith("missionFlag = "): l = "missionFlag = FalconTools/Flags/Jaguar"
        if l.startswith("ship = "): l = "ship = " + name
        elif l.startswith("description = "):
            l = "description = " + name + " with kOS mission computers (boot /boot/falcon.ks). Set up the mission in the kOS window on the pad."
        out.append(l)
    for b in blocks: out += b
    for b in extra: out += b
    open(dst, "w", encoding="utf-8", newline="\n").write("\n".join(out) + "\n")
    print(dst, "| cores:", ", ".join(t for t, _ in cores), "| clamps:", n, "on stage", release)

if __name__ == "__main__":
    tundra, stock, out = sys.argv[1], sys.argv[2], sys.argv[3]
    tpl = find_template(stock)
    for src, name, sats in (("Ghidorah 9 - Fairing", "Jaguar 9", 1), ("Ghidorah Heavy - Fairing", "Jaguar Heavy", 2)):
        src = os.path.join(tundra, src + ".craft")
        make(src, tpl, os.path.join(out, name + ".craft"), name)
        make(src, tpl, os.path.join(out, name + " ComSat.craft"), name + " ComSat", sats)
