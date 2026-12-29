"""Build the Starship crafts (ship, Super Heavy, launch mount and tower) for Script/starship.

Block 2 needs the mods Starship Expansion Project and Starship Launch Expansion (Experimental branch) in KSP.
Block 3 needs Starship Expansion Project 3.4.0 and, for its launch pad, F3's GSE 2.1.
The parts are stacked by their attachment nodes: every position in the craft follows from the tables below.

usage: python make_starship.py <output .craft> [3]
"""
import math
import sys
from make_falcon_crafts import qmul, qinv, qrot, yaw, fmt, add, sub

S = "SEP.25.SHIP."; B = "SEP.25.BOOSTER."; T = "SLE.SS."
I = (0.0, 0.0, 0.0, 1.0)
ROCKET = yaw(90)          # the ship's belly faces away from the tower
UP, DOWN = (0, 1, 0), (0, -1, 0)
FLAP = (0.5, 0.5, 0.5, 0.5)

# name, part, parent, node on the parent (name, position, direction), own node, rotation in the craft, inverse stage, switches, tag
PARTS = [
    ("core", S + "CORE", None, None, None, ROCKET, -1,
        [("SEP_Docking_Switch", "QD"), ("SEP_Raptor_VAC", "3RVAC"), ("SEP_Engine_Shield", "shieled")], "upper"),
    ("nose", S + "PEZ", "core", ("node_top", (0, 10.8315, 0), UP), ("node_bottom", (0, -5.45869, 0), DOWN), ROCKET, -1, [], "ship_nose"),
    ("aftR", S + "AFT.RIGHT.FLAP", "core", ("node_fin_right", (3.20867, -6.50436, 0), (1, 0, 0)), ("node_fin_right", (0, 0, 0), UP), FLAP, -1, [], "flap_aft_right"),
    ("aftL", S + "AFT.LEFT.FLAP", "core", ("node_fin_left", (-3.20867, -6.50436, 0), (-1, 0, 0)), ("node_fin_left", (0, 0, 0), UP), (-0.5, 0.5, -0.5, 0.5), -1, [], "flap_aft_left"),
    ("fwdR", S + "FWD.RIGHT.FLAP", "nose", ("node_fin_right", (2.296388, 1.667686, -0.835818), (0.883022, 0.34202, -0.321394)), ("node_fin_right", (0, 0, 0), UP),
        (0.656085, 0.479843, 0.490472, 0.31423), -1, [], "flap_fwd_right"),
    ("fwdL", S + "FWD.LEFT.FLAP", "nose", ("node_fin_left", (-2.296388, 1.667686, -0.835818), (-0.883022, 0.34202, -0.321394)), ("node_fin_left", (0, 0, 0), UP),
        (-0.490472, 0.31423, -0.656085, 0.479843), -1, [], "flap_fwd_left"),
]
for i, (x, z, turn) in enumerate(((0, -0.601707, 90), (0.521094, 0.300855, -30), (-0.521094, 0.300855, -150)), 1):
    PARTS.append(("sea%d" % i, "SEP.23.RAPTOR2.SL.RC", "core", ("node_R2_%d" % i, (x, -8.310431, z), DOWN), ("node_top_R2SL", (0, 0.856, 0), UP),
                  yaw(turn), 0, [("nozzleSwitch", "Enabled"), ("CoverSwitch", "Shielded Ship"), ("CoverNumbers", "E%d" % i)], "ship_sea"))
for i, (x, z, turn) in enumerate(((0, 1.884509, 90), (1.632033, -0.942253, -150), (-1.632033, -0.942253, -30)), 1):
    PARTS.append(("vac%d" % i, "SEP.23.RAPTOR.VAC", "core", ("node_rvac_%d" % i, (x, -7.399599, z), DOWN), ("node_top_R2V", (0, 1.789803, 0), UP),
                  yaw(turn), 0, [("nozzleSwitch", "Enabled"), ("ShieldSwitch", "Shielded")], "ship_vac"))
PARTS += [
    ("hsr", B + "HSR", "core", ("node_bottom", (0, -10.293751, 0), DOWN), ("node_top", (0, 0.4, 0), UP), ROCKET, 0, [("DockingSwitch", "Enabled")], "hotstage"),
    ("booster", B + "CORE", "hsr", ("node_bottom", (0, -0.737225, 0), DOWN), ("node_top", (0, 17.160271, 0), UP), ROCKET, 0, [("DockingSwitch", "Enabled")], "core"),
    ("cluster", B + "CLUSTER", "booster", ("node_bottom", (0, -24.244049, 0), DOWN), ("node_top", (0, 1.876504, 0), UP), ROCKET, 0,
        [("nozzleSwitch", "Enabled"), ("DockingSwitch", "Enabled")], "booster_engines"),
]
for i, (x, z, a, b) in enumerate(((2.364776, -1.365306, 0.5, -0.866025), (2.364776, 1.365306, 0.866025, -0.5), (-2.364776, 1.365306, 0.866025, 0.5), (-2.364776, -1.365306, 0.5, 0.866025)), 1):
    PARTS.append(("fin%d" % i, B + "GRIDFIN", "booster", ("node_gridfin_%d" % i, (x, 16.564028, z), (0.866025 * (1 if x > 0 else -1), 0, 0.5 * (1 if z > 0 else -1))),
                  ("node_gridfin", (-0.217594, 0, 0), (-1, 0, 0)), (a, 0.0, b, 0.0), 0, [], "gridfin"))
PARTS += [
    ("mount", T + "OLM", "cluster", ("node_bottom", (0, 0.07941, 0), DOWN), ("node_stack_top", (0, 11.247883, 0), UP), I, 0,
        [("OLM Texture Switch", "dirty"), ("ClampSwitch", "Enabled")], "mount"),
    ("plate", T + "SteelPlate", "mount", (None, (0, 0.412074, 0), UP), ("bottom", (0, 0, 0), DOWN), I, 0, [("puddles", "Puddles")], "plate"),
    ("base", T + "OLIT.Base", "mount", (None, (-20.841235, 0.4, -0.559341), UP), ("bottom", (-0.002522, -3.5, 0.00971), DOWN), I, 0, [("", "Enabled")], "tower"),
    ("tower", T + "OLIT.Core", "base", ("top", (-0.002522, 3.495994, 0.009708), UP), ("bottom", (-0.003336, -0.02295, 0.034762), DOWN), I, 0,
        [("railSwitch", "Enabled"), ("arm switch", "Disabled"), ("lightningrodSwitch", "Disabled"), ("cameraSwitch", "Enabled")], "tower_core"),
    ("top", T + "OLIT.Top", "tower", ("top", (-0.005071, 73.4, 0.021607), UP), ("bottom", (-0.000293, 0, 0.021604), DOWN), I, 0,
        [("railSwitch", "Enabled"), ("lightningrodSwitch", "Enabled")], "tower_top"),
    ("arms", T + "OLIT.MZ", "tower", ("node_stack_connect01", (5.455114, 71.102051, 0.709499), (0.992447, 0, 0.122678)), ("node_stack_connect01", (-2.067948, 0.293592, -1.175591), (-0.990268, 0.139174, 0)),
        (0.707082, -0.005883, -0.005883, -0.707083), 0, [("MZPulleyToggle", "Enabled"), ("StickLengthToggle", "Long"), ("Stbls2AxisToggle", "Single axis")], "arms"),
    ("quick", T + "OLIT.SQD", "tower", ("node_stack_connect02", (-5.551083, 45.480293, -0.850655), (-0.999632, 0, 0.027107)), ("node_stack_connect02", (6.800529, -4.03555, -0.993909), (-0.983612, 0, 0.180295)),
        (0.0, 0.99703, 0.0, 0.077012), 0, [], "quick"),
]
# The mount and tower parts, whose drawn place differs from their nodes: measured offsets from the parent.
PLACED = {"mount": (0, -11.368477, 0), "base": (-20.838713, 3.900005, -0.56905), "tower": (0.000885, 3.518948, -0.025042), "top": (-0.000088, 73.399994, 0.000004),
          "arms": (7.52765, 72.278374, 0.968577), "quick": (1.321331, 47.340839, -0.878441)}   # quick: 2.175 m below the usual place, so that its plate meets the port of the Block 2 ship

# ---------------------------------------------------------------- Block 3, on Pad B
def block3():
    """The Block 3 table and the places of its tower parts. The tower stands south-west of the mount."""
    N, V, P = "SEP.26.SHIP.", "SEP.26.BOOSTER.", yaw(55.7)      # the heat shield faces away from the middle of the arms' root
    turn = qmul(P, qinv(ROCKET))                                # Block 2's flaps, turned along with the ship
    parts = [
        ("core", N + "CORE", None, None, None, P, -1, [("SEP_Raptor_VAC", "3RVAC"), ("SEP_Ablative", "39")], "upper"),
        ("nose", N + "PEZ", "core", ("node_top", (0, 8.5044, 0), UP), ("node_bottom", (0, -2.895, 0), DOWN), P, -1, [("SEP_Ablative", "39")], "ship_nose"),
        ("aftR", N + "AFT.RIGHT.FLAP", "core", ("node_fin_right", (3.1233, -9.0473, 0), (1, 0, 0)), ("node_fin_right", (0, 0, 0), UP), qmul(turn, FLAP), -1, [], "flap_aft_right"),
        ("aftL", N + "AFT.LEFT.FLAP", "core", ("node_fin_left", (-3.1233, -9.0473, 0), (-1, 0, 0)), ("node_fin_left", (0, 0, 0), UP), qmul(turn, (-0.5, 0.5, -0.5, 0.5)), -1, [], "flap_aft_left"),
        ("fwdR", N + "FWD.RIGHT.FLAP", "nose", ("node_fin_right", (2.2964, 4.2529, -0.8358), (0.883022, 0.34202, -0.321394)), ("node_fin_right", (0, 0, 0), UP),
            qmul(turn, (0.656085, 0.479843, 0.490472, 0.31423)), -1, [], "flap_fwd_right"),
        ("fwdL", N + "FWD.LEFT.FLAP", "nose", ("node_fin_left", (-2.2964, 4.2529, -0.8358), (-0.883022, 0.34202, -0.321394)), ("node_fin_left", (0, 0, 0), UP),
            qmul(turn, (-0.490472, 0.31423, -0.656085, 0.479843)), -1, [], "flap_fwd_left"),
    ]
    for i, (x, z, a) in enumerate(((-0.5048, 0.2915, 150), (0.5048, 0.2915, 30), (0, -0.5829, -90)), 1):
        parts.append(("sea%d" % i, "SEP.26.R3.SL.C", "core", ("node_raptor_%d" % i, (x, -10.7077, z), DOWN), ("node_top_R3", (0, 1.8125, 0), UP), qmul(P, yaw(a)), 0, [], "ship_sea"))
    for i, (x, z, a) in enumerate(((1.7285, -0.9979, -30), (0, 1.9958, 90), (-1.7285, -0.9979, -150)), 1):
        parts.append(("vac%d" % i, "SEP.26.R3.VAC", "core", ("node_raptorv_%d" % i, (x, -9.8172, z), DOWN), ("node_top_R3", (0, 1.8125, 0), UP), qmul(P, yaw(a)), 0, [], "ship_vac"))
    parts += [
        ("booster", V + "CORE", "core", ("node_bottom", (0, -12.5993, 0), DOWN), ("node_top", (0, 21.4853, 0), UP), P, 0, [("DockingSwitch", "Disabled")], "core"),
        ("cluster", V + "CLUSTER", "booster", ("node_bottom", (0, -21.5635, 0), DOWN), ("node_top_Cluster", (0, 0.7013, 0), UP), P, 0, [("DockingSwitch", "Enabled")], "booster_engines"),
    ]
    for i, (at, a) in enumerate((((-2.7904, 17.3228, 0), 180), ((2.7904, 17.3228, 0), 0), ((0, 17.3228, 2.7904), -90)), 1):
        out = tuple(x / 2.7904 for x in (at[0], 0, at[2]))
        parts.append(("fin%d" % i, V + "GRIDFIN", "booster", ("node_gridfin_%d" % i, at, out), ("node_gridfin", (0.0128, 0, 0), (-1, 0, 0)), qmul(qmul(P, yaw(a)), (1, 0, 0, 0)), 0,      # turned over: the catch point is on the underside
                      [("SEP_CatchPoint", "Bare" if i == 3 else "Installed")], "gridfin"))
    half, r2 = yaw(180), 1.032
    parts += [
        ("mount", "OLM.B2", "cluster", ("node_bottom_Cluster", (0, -0.7423, 0), DOWN), ("MountNode", (0, 4.804 * r2, 0.0073 * r2), UP), I, 0, [], "mount"),
        ("tower", "OLIT.2", "mount", ("BaseNode", (-15.773 * r2, -2.4169 * r2, -12.3943 * r2), UP), ("Empty.001", (-0.9026 * 0.625, 0, 0.365 * 0.625), DOWN), half, 0, [], "tower_core"),
        ("arms", "PadB.Chopsticks", "tower", ("node_stack_connect01", (-7.1206 * 0.625, 125.2751 * 0.625, -5.8365 * 0.625), (-0.7071, 0, -0.7071)),
            ("node_stack_connect01", (-2.067948, 0.293592, -1.175591), (-0.990268, 0.139174, 0)), None, 0,
            [("MZPulleyToggle", "Enabled"), ("Stbls2AxisToggle", "Single axis")], "arms"),
        ("quick", "Sqd.2", "tower", ("node_stack_connect02", (5.2925 * 0.625, 79.3281 * 0.625, 6.6229 * 0.625), (0.7071, 0, 0.7071)),
            ("node_stack_connect02", (6.6831, -4.0474, -1.1996), (-0.998, 0, 0.0552)), None, 0, [], "quick"),
    ]
    # The arms hang on their tower like Block 2's do on theirs, only turned: from 7.05 deg to 45 deg.
    more = yaw(-(45 - 7.05))
    old = next(p for p in PARTS if p[0] == "arms")
    parts = [p if p[0] != "arms" else p[:5] + (qmul(more, old[5]),) + p[6:] for p in parts]
    fix = qrot(more, sub(PLACED["arms"], old[3][1]))
    node = qrot(half, next(p for p in parts if p[0] == "arms")[3][1])
    # The quick disconnect's own node must look away from the arm's direction, 45 deg.
    parts = [p if p[0] != "quick" else p[:5] + (yaw(math.degrees(math.atan2(0.0552, -0.998)) - 45),) + p[6:] for p in parts]
    return parts, {"arms": add(node, fix)}


TOWER = ("plate", "base", "tower", "top", "arms", "quick")
BOOSTER_FUEL = 1.0       # part of the full tank
SHIP_FUEL = 0.65         # a full ship would leave the booster too little for the way back to the tower
GROUND = 7.029            # height of the mount's origin above the ground


def build(block=2):
    table, placed = (PARTS, PLACED) if block == 2 else block3()
    ground = GROUND if block == 2 else 9.2      # Pad B stands on its flame trench
    booster_full, ship_full, ship_fuel, closed = (393000, 100500, SHIP_FUEL, 8.5) if block == 2 else (370313, 153750, 0.44, 10.7)
    wide = 96 if block == 2 else 92
    place, pid = {}, {}
    for n, (key, part, parent, theirs, own, rot, stage, switches, tag) in enumerate(table):
        pid[key] = "%s_%d" % (part, 4294500000 + 2 * n)
        if parent is None:
            place[key] = ((0.0, 0.0, 0.0), rot); continue
        ppos, prot = place[parent]
        pos = add(ppos, placed[key]) if key in placed else sub(add(ppos, qrot(prot, theirs[1])), qrot(rot, own[1]))
        place[key] = (pos, rot)
    lift = ground - place["mount"][0][1]
    out = ["ship = Starship", "version = 1.12.5", "description = Block %d Starship on Super Heavy, with launch mount and tower" % block, "type = VAB",
           "size = 30.2,88.6,14.9", "steamPublishedFileId = 0", "persistentId = 1999501", "rot = 0,0,0,0", "missionFlag = Squad/Flags/default",
           "vesselType = Ship", "OverrideDefault = False,False,False,False", "OverrideActionControl = 0,0,0,0", "OverrideAxisControl = 0,0,0,0",
           "OverrideGroupNames = ,,,"]
    order = [p for p in table]
    vec3 = lambda v: "|".join("%.7g" % x for x in v)
    for n, (key, part, parent, theirs, own, _, stage, switches, tag) in enumerate(order):
        pos, rot = place[key]
        if parent:
            ppos, prot = place[parent]
            rel, turn = qrot(qinv(prot), sub(pos, ppos)), qmul(qinv(prot), rot)
        else:
            rel, turn = (0, 0, 0), I
        pos = (pos[0], pos[1] + lift, pos[2])
        out += ["PART", "{", "\tpart = " + pid[key], "\tpartName = Part", "\tpersistentId = %d" % (1999510 + n), "\tpos = " + fmt(pos),
                "\tattPos = 0,0,0", "\tattPos0 = " + fmt(rel if parent else pos), "\trot = " + fmt(rot), "\tattRot = 0,0,0,1",
                "\tattRot0 = " + fmt(turn if parent else rot), "\tmir = 1,1,1", "\tsymMethod = Radial", "\tautostrutMode = %s" % ("Heaviest" if key == "core" else "Off"),
                "\trigidAttachment = False", "\tistg = %d" % stage, "\tresPri = %d" % (-1 if key == "nose" else 0), "\tdstg = 0", "\tsidx = %d" % (n if stage == 0 else -1),
                "\tsqor = %d" % stage, "\tsepI = 0", "\tattm = 0", "\tsameVesselCollision = False", "\tmodCost = 0", "\tmodMass = 0", "\tmodSize = 0,0,0"]
        children = [c for c in order if c[2] == key]
        out += ["\tlink = " + pid[c[0]] for c in children]
        node = lambda name, other, at, d: "\tattN = %s,%s_%s_%s_%s_%s" % (name, other, vec3(at), vec3(d), vec3(at), vec3(d))
        if own: out.append(node(own[0], pid[parent], own[1], own[2]))
        out += [node(c[3][0], pid[c[0]], c[3][1], c[3][2]) for c in children if c[3][0]]
        if key == "mount" and block == 2:   # its two lower nodes have the same name, the parts on them hold on by their own node
            out += [node("connect01", "Null_0", (0, 0.412074, 0), (0, 1, 0))] * 2
        for name, value in switches:
            out += ["\tMODULE", "\t{", "\t\tname = ModuleB9PartSwitch", "\t\tisEnabled = True"] + (["\t\tmoduleID = " + name] if name else []) + ["\t\tcurrentSubtype = " + value, "\t}"]
        out += ["\tMODULE", "\t{", "\t\tname = KOSNameTag", "\t\tisEnabled = True", "\t\tnameTag = " + tag, "\t}"]
        if key in ("core", "booster", "mount"):
            out += ["\tMODULE", "\t{", "\t\tname = kOSProcessor", "\t\tisEnabled = True", "\t\tbootFile = /boot/starship.ks", "\t}"]
        if key == "arms":        # the tower's arms stand wide open for the launch
            out += ["\tMODULE", "\t{", "\t\tname = ModuleSLEController", "\t\tisEnabled = True", "\t\tOpenClose = True", "\t\tCurrentOpenCloseLimit = %d" % wide,
                    "\t\tOpenCloseLimit = %d" % wide, "\t\tExtensionLimit = %s" % closed, "\t\tCurrentExtensionLimit = %s" % closed, "\t}"]
        if key in ("booster", "core"):
            part_full = BOOSTER_FUEL if key == "booster" else ship_fuel
            for name, full in (("LqdMethane", booster_full), ("Oxidizer", booster_full // 3)) if key == "booster" else (("LqdMethane", ship_full), ("Oxidizer", ship_full // 3)):
                out += ["\tRESOURCE", "\t{", "\t\tname = " + name, "\t\tamount = %d" % (full * part_full), "\t\tmaxAmount = %d" % full,
                        "\t\tflowState = True", "\t\tisTweakable = True", "\t\thideFlow = False", "\t\tisVisible = True", "\t\tflowMode = Both", "\t}"]
        out.append("}")
    return out, place, lift


if __name__ == "__main__":
    out, place, lift = build(int(sys.argv[2]) if len(sys.argv) > 2 else 2)
    with open(sys.argv[1], "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(out) + "\n")
    print("wrote", sys.argv[1], len(place), "parts")
