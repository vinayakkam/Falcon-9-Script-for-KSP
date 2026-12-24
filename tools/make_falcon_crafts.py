"""Make kOS-equipped Ghidorah 9 / Ghidorah Heavy crafts from Tundra Exploration's example crafts.

- Adds a radial kOS core (CX-4181 radial, boot /boot/falcon.ks) to the S2 tank (tag "upper") and to every
  S1 booster tank (tag "core", plus "side1"/"side2" on the Heavy).
- Pins Tundra's 1000 t erector platform to the ground with four stock launch clamps hidden in its base (on its own
  the erector can settle and let the rocket lean). The clamps release on the erector's stage.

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

def header_lines(pid, n, pos, rot, parent, istg, sidx):
    ppos, prot = vec(field(parent, "pos")), vec(field(parent, "rot"))
    rel = qrot(qinv(prot), sub(pos, ppos))
    return [
        "PART", "{", "\tpart = " + pid, "\tpartName = Part", "\tpersistentId = %d" % (1999100 + n),
        "\tpos = " + fmt(pos), "\tattPos = 0,0,0", "\tattPos0 = " + fmt(rel),
        "\trot = " + fmt(rot), "\tattRot = 0,0,0,1", "\tattRot0 = " + fmt(qmul(qinv(prot), rot)), "\tmir = 1,1,1",
        "\tsymMethod = Radial", "\tautostrutMode = Off", "\trigidAttachment = False",
        "\tistg = %d" % istg, "\tresPri = 0", "\tdstg = 0", "\tsidx = %d" % sidx, "\tsqor = %d" % istg,
        "\tsepI = 0", "\tattm = 1",
        "\tsameVesselCollision = False", "\tmodCost = 0", "\tmodMass = 0", "\tmodSize = 0,0,0",
        "\tsrfN = srfAttach," + pid_of(parent),
    ]

def kos_part(n, tag, parent):
    ppos = vec(field(parent, "pos"))
    dy = 1.0 if ".S2." in pid_of(parent) else 8.0
    pos = (ppos[0] + 1.30, ppos[1] + dy, ppos[2])  # +X side of the tank, outward-facing (identity rotation)
    pid = "kOSMachineRad_%d" % (4294800000 + n)
    return pid, header_lines(pid, n, pos, (0.0, 0.0, 0.0, 1.0), parent, 0, -1) + [
        "\tMODULE", "\t{", "\t\tname = kOSProcessor", "\t\tisEnabled = True", "\t\tbootFile = /boot/falcon.ks", "\t}",
        "\tMODULE", "\t{", "\t\tname = KOSNameTag", "\t\tisEnabled = True", "\t\tnameTag = " + tag, "\t}",
        "\tRESOURCE", "\t{", "\t\tname = ElectricCharge", "\t\tamount = 5", "\t\tmaxAmount = 5", "\t\tflowState = True",
        "\t\tisTweakable = True", "\t\thideFlow = False", "\t\tisVisible = True", "\t\tflowMode = Both", "\t}", "}",
    ]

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

def make(src, clamp_template, dst, name):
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

    out = []
    for l in header:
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
    make(os.path.join(tundra, "Ghidorah 9 - Fairing.craft"), tpl, os.path.join(out, "RF Ghidorah 9.craft"), "RF Ghidorah 9")
    make(os.path.join(tundra, "Ghidorah Heavy - Fairing.craft"), tpl, os.path.join(out, "RF Ghidorah Heavy.craft"), "RF Ghidorah Heavy")
