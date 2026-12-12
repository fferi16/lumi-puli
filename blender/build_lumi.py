"""Lumi, a mesebeli puli (3. változat): háló, csontváz, alakkulcsok, animációk, FBX, előnézet.

Futtatás:  blender -b --factory-startup --python build_lumi.py
Lumi -Y felé néz, Z a felfelé. A méretek a referenciaképről mért arányok, H = 0,45 m.
A "Col" csúcsszín a végleges szín, az alfája zsinóronként véletlen fázis a lengéshez.
Az Off1/Off2 UV-réteg a zsinór tövétől mért eltolás (x, y) és (z): ebből tud a shader mindig lefelé lógatni.
Az UV u-ja: mennyire lenghet ki a csúcs (0 = a testen, 1 = a zsinór vége); v-je: 0 matt, 0,5 fényes, 1 világít.
"""
import math
import os
import random

import bmesh
import bpy
from mathutils import Quaternion, Vector
from mathutils.bvhtree import BVHTree

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "out")
os.makedirs(OUT, exist_ok=True)
H = 0.45
X, Y, Z = Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1))

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.render.fps = 24


def top(f):
    """A fejtetőtől mért arányból magasság."""
    return H * (1 - f)


def smooth(t):
    t = max(0.0, min(1.0, t))
    return t * t * (3 - 2 * t)


def linear(hexa):
    c = [int(hexa[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return Vector([v / 12.92 if v <= 0.04045 else ((v + 0.055) / 1.055) ** 2.4 for v in c])


FUR, FACE_C, CHEEK = linear("16151b"), linear("3a3138"), linear("e8738a")
PAW, MUZZLE, IRIS, TONGUE, STAR = linear("453a43"), linear("4f444d"), linear("8a5526"), linear("ff7d95"), linear("fff6d8")
EYE_C, MOUTH_C, WHITE = linear("0b0a0d"), linear("120e13"), linear("FFFFFF")


def select_only(*objs):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[-1]


def material(name, rough):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    b = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    b.inputs["Roughness"].default_value = rough
    a = nt.nodes.new("ShaderNodeVertexColor")
    a.layer_name = "Col"
    nt.links.new(a.outputs["Color"], b.inputs["Base Color"])
    return m


MAT = {n: material("Lumi_" + n, r) for n, r in
       (("Fur", 0.5), ("Face", 0.75), ("Eye", 0.1), ("Mouth", 0.7))}


def paint(o, fn, alpha):
    ca = o.data.color_attributes.new("Col", "FLOAT_COLOR", "POINT")
    for v in o.data.vertices:
        ca.data[v.index].color = (*fn(v.co), alpha)


def tag(o, kind, sway=None):
    """UV: u = kilengés, v = felület fajtája."""
    uv = o.data.uv_layers.get("UVMap") or o.data.uv_layers.new(name="UVMap")
    for l in o.data.loops:
        uv.data[l.index].uv = (sway[l.vertex_index] if sway else 0.0, kind)


def mesh_object(name, verts, faces):
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts, [], faces)
    me.update()
    o = bpy.data.objects.new(name, me)
    scene.collection.objects.link(o)
    select_only(o)
    bpy.ops.object.shade_smooth()
    return o


def ball(name, loc, scale, rot=(0, 0, 0), seg=24):
    bpy.ops.mesh.primitive_uv_sphere_add(
        segments=seg, ring_count=seg // 2, radius=1, location=loc, rotation=rot)
    o = bpy.context.object
    o.name = name
    o.scale = scale
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bpy.ops.object.shade_smooth()
    return o


# ---------------------------------------------------------------- csontok
SHOULDER, ELBOW, HAND = (0.085, 0.272), (0.158, 0.199), (0.223, 0.134)
BONES = {
    "Root": ((0, 0, 0), (0, 0, 0.04), None),
    "Hips": ((0, 0, 0.07), (0, 0, 0.17), "Root"),
    "Body": ((0, 0, 0.17), (0, 0, 0.42), "Hips"),
}
LEG_X = 0.058
for s, x in (("L", 1), ("R", -1)):
    p = [(x * a, 0, b) for a, b in (SHOULDER, ELBOW, HAND)]
    BONES[f"UpperArm.{s}"] = (p[0], p[1], "Body")
    BONES[f"ForeArm.{s}"] = (p[1], p[2], f"UpperArm.{s}")
    BONES[f"Leg.{s}"] = ((x * LEG_X, 0, 0.085), (x * LEG_X, 0, 0.025), "Hips")
    BONES[f"Foot.{s}"] = ((x * LEG_X, 0, 0.025), (x * LEG_X, -0.045, 0.018), f"Leg.{s}")

# ------------------------------------------------------------------ test
# körteprofil: (magasság, félszélesség)
PROFILE = [(top(f), w * H) for f, w in reversed((
    (0.0, 0.0), (0.008, 0.066), (0.024, 0.113), (0.05, 0.157), (0.08, 0.188), (0.115, 0.211),
    (0.16, 0.232), (0.216, 0.247), (0.287, 0.254), (0.358, 0.257), (0.43, 0.257), (0.51, 0.259),
    (0.60, 0.267), (0.68, 0.277), (0.735, 0.281), (0.79, 0.273), (0.83, 0.253), (0.865, 0.215),
    (0.89, 0.15), (0.902, 0.07), (0.905, 0.0)))]
DEPTH = 0.78
SEG = 56
verts, faces = [], []
for z, w in PROFILE:
    for i in range(SEG):
        a = math.tau * i / SEG
        verts.append((max(w, 1e-4) * math.cos(a), max(w, 1e-4) * DEPTH * math.sin(a), z))
for r in range(len(PROFILE) - 1):
    for i in range(SEG):
        j = (i + 1) % SEG
        faces.append((r * SEG + i, r * SEG + j, (r + 1) * SEG + j, (r + 1) * SEG + i))
faces += [tuple(reversed(range(SEG))), tuple(range((len(PROFILE) - 1) * SEG, len(PROFILE) * SEG))]
parts = [mesh_object("torso", verts, faces)]
for x in (1, -1):
    a, b = Vector((x * SHOULDER[0], 0, SHOULDER[1])), Vector((x * HAND[0], 0, HAND[1]))
    for i in range(12):
        t = i / 11
        r = 0.0295 - 0.004 * smooth(t)
        parts.append(ball("arm", a.lerp(b, t), (r, r, r), seg=20))
    for k, r in ((0.0, 0.0125), (0.010, 0.0115)):      # kesztyűszerű hüvelykujj, befelé-előre
        parts.append(ball("thumb", (x * (0.2015 + 0.6 * k), -0.014, 0.1225 - 0.8 * k), (r, r, r), seg=16))
    for i in range(7):
        hip = smooth((0.1 - i * 0.0125 - 0.035) / 0.06)  # fent vastagabban indul
        parts.append(ball("leg", (x * (LEG_X + 0.010 * hip), 0, 0.1 - i * 0.0125),
                          (0.040 + 0.007 * hip, 0.043 + 0.014 * hip, 0.040)))
    parts.append(ball("foot", (x * LEG_X, -0.01, 0.018), (0.041, 0.051, 0.027)))
# kiálló kis kutyapofa
parts.append(ball("muzzle", (0, -0.088, 0.310), (0.032, 0.034, 0.026)))
select_only(*parts)
bpy.ops.object.join()
body = bpy.context.object
body.name = "Lumi"


def apply(mod):
    select_only(body)
    bpy.ops.object.modifier_apply(modifier=mod.name)


def flat_soles():
    for v in body.data.vertices:
        v.co.z = max(v.co.z, 0.0)


flat_soles()
m = body.modifiers.new("remesh", "REMESH")
m.mode, m.voxel_size, m.use_smooth_shade = "VOXEL", 0.0034, True
apply(m)
m = body.modifiers.new("smooth", "SMOOTH")
m.factor, m.iterations = 0.5, 12
apply(m)
m = body.modifiers.new("dec", "DECIMATE")
m.ratio = min(1.0, 9000 / (len(body.data.polygons) * 2))
apply(m)

bm = bmesh.new()
bm.from_mesh(body.data)
bvh = BVHTree.FromBMesh(bm)
bm.free()


def front(x, z):
    """A test elülső felületének y értéke."""
    hit = bvh.ray_cast(Vector((x, -1, z)), Y)[0]
    return hit.y if hit else 0.0


# arc: fekvő, lekerekített ovális; a bunda peremként körülveszi
FACE_Z, FACE_W, FACE_H = (top(0.09) + top(0.365)) / 2, 0.188 * H, 0.1365 * H


def face_r(x, z):
    return (abs(x / FACE_W) ** 2.5 + abs((z - FACE_Z) / FACE_H) ** 2.5) ** (1 / 2.5)


for v in body.data.vertices:
    if v.co.y < -0.01:
        e = face_r(v.co.x, v.co.z)
        n = v.normal.copy()
        if e < 1.1:
            v.co -= n * 0.007 * (1 - smooth((e - 1.0) / 0.1))
        if 1.05 < e < 1.45:
            v.co += n * 0.0058 * math.sin(math.pi * (e - 1.05) / 0.4)
body.data.materials.clear()
body.data.materials.append(MAT["Fur"])
HANDS = [Vector((x * HAND[0], 0, HAND[1])) for x in (1, -1)]


def skin_color(c):
    """A mancsok és a lábujjak kilátszanak a bunda alól, ezek világosabbak."""
    paw = 1 - smooth((min((c - h).length for h in HANDS) - 0.034) / 0.02)
    toe = smooth((-c.y - 0.028) / 0.02) * (1 - smooth((c.z - 0.03) / 0.02))
    return FUR.lerp(PAW, max(paw, toe))


paint(body, skin_color, 1.0)
tag(body, 0.0)
for layer in ("Off1", "Off2"):
    body.data.uv_layers.new(name=layer)
    for d in body.data.uv_layers[layer].data:
        d.uv = (0.0, 0.0)
# az arc pereménél a bunda vastagsága nullára fut ki, hogy ne lógjon az arcra
for v in body.data.vertices:
    if v.co.y < -0.01:
        body.data.color_attributes["Col"].data[v.index].color[3] = \
            max(0.05, smooth((face_r(v.co.x, v.co.z) - 1.08) / 0.3))  # pontosan 0 csak az arc

# ------------------------------------------------------------- csontváz
arm_data = bpy.data.armatures.new("LumiRig")
rig = bpy.data.objects.new("LumiRig", arm_data)
scene.collection.objects.link(rig)
select_only(rig)
bpy.ops.object.mode_set(mode="EDIT")
for name, (h, t, parent) in BONES.items():
    eb = arm_data.edit_bones.new(name)
    eb.head, eb.tail = h, t
    if parent:
        eb.parent = arm_data.edit_bones[parent]
bpy.ops.object.mode_set(mode="OBJECT")
arm_data.bones["Root"].use_deform = False
select_only(body, rig)
bpy.ops.object.parent_set(type="ARMATURE_AUTO")


def half_width(z):
    for (z0, w0), (z1, w1) in zip(PROFILE, PROFILE[1:]):
        if z0 <= z <= z1:
            return w0 + (w1 - w0) * (z - z0) / (z1 - z0)
    return 1e-4


# a törzs puhán, nyak nélkül hajlik; a végtagok megtartják az automatikus súlyt
VG = body.vertex_groups
for v in body.data.vertices:
    w = max(half_width(v.co.z), 1e-4)
    outside = math.hypot(v.co.x / w, v.co.y / (w * DEPTH)) - 1
    limb = max(smooth((outside - 0.02) / 0.22) if v.co.z < 0.33 else 0.0,
               1 - smooth((v.co.z - 0.045) / 0.05))
    if v.co.y < -0.06 and abs(v.co.x) < 0.05 and 0.27 < v.co.z < 0.36:      # a pofa a fejjel mozog, nem a karral
        limb = 0.0
    up = smooth((v.co.z - 0.12) / 0.15)
    want = {"Hips": (1 - up) * (1 - limb), "Body": up * (1 - limb)}
    auto = {VG[g.group].name: g.weight for g in v.groups}
    total = sum(auto.values())
    if total < 0.01:
        limb, auto, total = 1.0, {"Body": up, "Hips": 1 - up}, 1.0
        want = {}
    for n, g in auto.items():
        want[n] = want.get(n, 0) + limb * g / total
    for g in VG:
        g.remove([v.index])
    for n, g in want.items():
        if g > 0.001:
            VG[n].add([v.index], g, "REPLACE")

# ------------------------------------------------------------- arc elemei
RINGS, N = 18, 64
verts, faces = [(0, front(0, FACE_Z) - 0.001, FACE_Z)], []
for r in range(1, RINGS + 1):
    for i in range(N):
        a = math.tau * i / N
        c, s_ = math.cos(a), math.sin(a)
        k = min(r / (RINGS - 1), 1.0) / (abs(c) ** 2.5 + abs(s_) ** 2.5) ** (1 / 2.5)
        px, pz = c * k * FACE_W, FACE_Z + s_ * k * FACE_H
        sink = 0.012 if r == RINGS else 0.0015 * smooth((r / RINGS - 0.8) / 0.15)
        verts.append((px, front(px, pz) - 0.001 + sink, pz))
for i in range(N):
    j = (i + 1) % N
    faces.append((0, 1 + i, 1 + j))
    for r in range(RINGS - 1):
        faces.append((1 + r * N + i, 1 + (r + 1) * N + i, 1 + (r + 1) * N + j, 1 + r * N + j))
plate = mesh_object("plate", verts, faces)
plate.data.materials.append(MAT["Face"])


def face_color(c):
    d = min(math.hypot(c.x - x * 0.066, (c.z - 0.322) * 1.2) for x in (1, -1))
    m = math.hypot(c.x * 0.8, c.z - 0.310)
    return FACE_C.lerp(MUZZLE, 0.9 * (1 - smooth((m - 0.016) / 0.02))).lerp(CHEEK, 0.8 * (1 - smooth((d - 0.004) / 0.009)))


paint(plate, face_color, 0.0)
tag(plate, 0.0)

# nagy, csillogó szemek: fehérje, barna szivárványhártya, pupilla, két fénypont
EYE_X, EYE_Z, EYE_R = 0.041, 0.356, 0.0245
eyes = []
for x in (1, -1):
    ey = front(x * EYE_X, EYE_Z) - 0.0015
    for rr, col, dy, kind, dx in ((1.0, WHITE, 0.0, 0.5, 0.0), (0.76, IRIS, -0.0022, 0.5, -0.0026),
                                  (0.47, EYE_C, -0.004, 0.5, -0.0035)):
        e = ball("eye", (x * (EYE_X + dx), ey + dy, EYE_Z - (1 - rr) * 0.002),
                 (EYE_R * rr, 0.0045, EYE_R * rr * 1.1), rot=(0, 0, x * 0.3))
        e.data.materials.append(MAT["Eye"])
        paint(e, lambda c, col=col: col, 0.0)
        tag(e, kind)
        eyes.append(e)
    for gx, gz, gr in ((0.006, 0.009, 0.0062), (-0.008, -0.008, 0.003)):
        g = ball("glint", (x * EYE_X - 0.002 + gx, ey - 0.0082, EYE_Z + gz), (gr, 0.0012, gr), seg=12)
        g.data.materials.append(MAT["Eye"])
        paint(g, lambda c: WHITE, 0.0)
        tag(g, 1.0)
        eyes.append(g)

# száj: vékony mosolyív, amelynek az alsó széle beszédkor lejjebb nyílik
MN, MW, MZ = 28, 0.015, 0.3085
upper, lower = [], []
for i in range(MN + 1):
    u = -1 + 2 * i / MN
    thick = 0.0032 * math.sqrt(max(0.0, 1 - u ** 6)) + 0.0002
    mz = MZ - 0.0062 * (1 - u * u)
    for row, dz in ((upper, thick / 2), (lower, -thick / 2)):
        row.append((u * MW, front(u * MW, mz + dz) - 0.0022, mz + dz))
mouth = mesh_object("mouth", upper + lower, [(i, i + MN + 1, i + MN + 2, i + 1) for i in range(MN)])
mouth.data.materials.append(MAT["Mouth"])
paint(mouth, lambda c: MOUTH_C, 0.0)
tag(mouth, 0.0)

# fényes orr, kilógó nyelvecske
NOSE_Z = 0.3225
nose = ball("nose", (0, front(0, NOSE_Z) - 0.003, NOSE_Z), (0.011, 0.0075, 0.008), seg=16)
nose.data.materials.append(MAT["Eye"])
paint(nose, lambda c: EYE_C, 0.0)
tag(nose, 0.5)
tongue = ball("tongue", (0, front(0, MZ - 0.012) - 0.0015, MZ - 0.0125), (0.0062, 0.0028, 0.0078), seg=16)
tongue.data.materials.append(MAT["Mouth"])
paint(tongue, lambda c: TONGUE, 0.0)
tag(tongue, 0.0)

# világító csillag a nyakában: innen a neve
SZ = 0.212
sy = front(0, SZ) - 0.066
star = ball("star", (0, sy, SZ), (0.017, 0.009, 0.017), seg=20)
star.data.materials.append(MAT["Eye"])
paint(star, lambda c: STAR, 0.0)
tag(star, 1.0)


ears = []
for x in (1, -1):
    e = ball("ear", (x * 0.121, 0.004, 0.305), (0.036, 0.034, 0.07), rot=(0, x * 0.2, 0), seg=20)
    e.data.materials.append(MAT["Fur"])
    paint(e, lambda c: FUR, 0.0)
    tag(e, 0.0)
    ears.append(e)


def make_cords():
    """A puli bundája: külön zsinórok, a tövük súlyaival, így a testtel együtt mozognak; a lengés a shaderben van."""
    rnd = random.Random(4)
    sides, segs, spacing = 5, 7, 0.0136
    down, cells, verts, faces, cols, sway, weights, offs = -Z, set(), [], [], [], [], {}, []
    order = [(v.co.copy(), v.normal.copy(), {VG[g.group].name: g.weight for g in v.groups}, False) for v in body.data.vertices]
    order += [(v.co.copy(), v.normal.copy(), {"Body": 1.0}, True) for e in ears for v in e.data.vertices]
    rnd.shuffle(order)
    for co, n, w, ear in order:
        if co.z < 0.012 or (co.y < -0.01 and face_r(co.x, co.z) < 0.93):
            continue
        if min((co - h).length for h in HANDS) < 0.03 or (ear and n.z > 0.8):
            continue
        crown = math.hypot(co.x, co.y) < 0.04 and co.z > 0.42          # a feje búbján sűrűbb, kócos pamacs
        cell = tuple(round(c / (spacing * (0.55 if crown else 1))) for c in co)
        if cell in cells:
            continue
        cells.add(cell)
        arm = sum(g for name, g in w.items() if "Arm" in name) > 0.5
        tail = co.y > 0.07 and 0.085 < co.z < 0.17 and abs(co.x) < 0.04
        fringe = co.y < 0.03 and abs(co.x) < FACE_W * 1.2 and co.z > FACE_Z
        length = 0.085 if arm else 0.075 if tail else min(0.19, max(0.03, co.z + 0.012)) * (0.2 if fringe else 1.1 if ear else 1)
        length *= rnd.uniform(0.85, 1.1)
        shade, phase = rnd.uniform(0.7, 1.5), rnd.random()
        p, first = co - n * 0.004, len(verts)
        root = p.copy()
        radial = Vector((co.x, co.y, 0))
        radial = radial.normalized() if radial.length > 0.004 else Vector((0, -1, 0))
        if crown:
            a = rnd.uniform(0, math.tau)
            radial = (radial * 0.6 + Vector((math.cos(a), math.sin(a), 0))).normalized()
            length = rnd.uniform(0.035, 0.06)
        side = Vector((rnd.uniform(-1, 1), rnd.uniform(-1, 1), 0)) * 0.12
        wave, wphase = rnd.uniform(0.04, 0.1), rnd.uniform(0, math.tau)
        for k in range(segs + 1):
            s = k / segs
            if tail:                                        # felkunkorodó pamacs
                d = (n * 0.6 + Z * (1 - 1.5 * s) + Y * 0.5 * s + side * 2).normalized()
            else:
                # puhán lóg: hamar lehajlik, utána a súlya egyenesen lefelé húzza, enyhe hullámmal
                droop = min(1.0, s * (3.4 if ear else 2.2)) ** 0.7
                sway_dir = Vector((math.cos(wphase + s * 5), math.sin(wphase + s * 5), 0)) * wave * droop
                d = (n * (1 - droop) + down * droop + Vector((n.x, n.y, 0)) * 0.06 * (1 - s) + radial * 0.8 * max(0.0, n.z) * (1 - droop)
                     + side * 0.35 * s + sway_dir).normalized()
            if k:
                p = p + d * (length / segs)
            p.z = max(p.z, 0.004)
            if k and not ear:                               # nem megy át a testen: a felszínen kívül marad
                loc, nn, _, dist = bvh.find_nearest(p)
                if loc is not None and ((p - loc).dot(nn) < 0 or dist < 0.0075):
                    p = loc + nn * 0.0075
            rad = (0.0078 - 0.003 * s) * (0.55 if k == segs else 1) * (0.7 + 0.5 * min(1, k / 1.5))
            a1 = d.cross(Vector((0.9, 0.3, 0.2))).normalized()
            a2 = d.cross(a1)
            for i in range(sides):
                a = math.tau * i / sides + k * 0.5
                verts.append(p + (a1 * math.cos(a) + a2 * math.sin(a)) * rad)
                offs.append(verts[-1] - root)
                cols.append((*(FUR * shade * (1 + 0.9 * s)), phase))
                sway.append(s * (0.5 if tail or arm else 1))
        for k in range(segs):
            for i in range(sides):
                a, b = first + k * sides + i, first + k * sides + (i + 1) % sides
                faces.append((a, b, b + sides, a + sides))
        faces.append(tuple(first + segs * sides + i for i in range(sides)))
        for name, g in w.items():
            weights.setdefault(name, []).append((first, len(verts), g))
    o = mesh_object("cords", verts, faces)
    ca = o.data.color_attributes.new("Col", "FLOAT_COLOR", "POINT")
    for i, c in enumerate(cols):
        ca.data[i].color = c
    tag(o, 0.0, sway)
    o1, o2 = o.data.uv_layers.new(name="Off1"), o.data.uv_layers.new(name="Off2")
    for l in o.data.loops:
        f3 = offs[l.vertex_index]
        o1.data[l.index].uv, o2.data[l.index].uv = (f3.x, f3.y), (f3.z, 0.0)
    o.data.materials.append(MAT["Fur"])
    for name, runs in weights.items():
        g = o.vertex_groups.new(name=name)
        for a, b, wt in runs:
            g.add(range(a, b), wt, "REPLACE")
    return o, len(cells)


cords, CORDS = make_cords()
# a medál a bunda elé kerül, bármilyen sűrű is
near = [v.co.y for v in cords.data.vertices if abs(v.co.x) < 0.03 and abs(v.co.z - SZ) < 0.03]
for v in star.data.vertices:
    v.co.y += min(near) + 0.001 - sy

for o in (*eyes, *ears, plate, mouth, nose, tongue, star):
    ids = range(len(o.data.vertices))
    o.vertex_groups.new(name="Body").add(ids, 1, "REPLACE")
    if o in eyes or o is mouth or o is tongue:
        o.vertex_groups.new(name="_mouth" if o is mouth else "_tongue" if o is tongue else "_eye").add(ids, 1, "REPLACE")
    if o is mouth:
        o.vertex_groups.new(name="_low").add(range(MN + 1, 2 * MN + 2), 1, "REPLACE")
select_only(*eyes, *ears, plate, mouth, nose, tongue, star, cords, body)
bpy.ops.object.join()

# a nyelv alapból a szájában van, nem látszik; beszédkor a nyitott szájban van, lihegéskor kilóg
idx = {n: VG[n].index for n in ("_eye", "_mouth", "_low", "_tongue")}
TC, tongue_out = MZ - 0.0125, {}
for v in body.data.vertices:
    if idx["_tongue"] in {g.group for g in v.groups}:
        tongue_out[v.index] = v.co.copy()
        v.co = (v.co.x * 0.5, v.co.y + 0.004, MZ - 0.0045 + (v.co.z - TC) * 0.1)
body.shape_key_add(name="Basis")
blink, mopen, tout = (body.shape_key_add(name=n) for n in ("Blink", "MouthOpen", "TongueOut"))
blink.value = mopen.value = tout.value = 0.0   # különben csukott szemmel exportálódik
for v in body.data.vertices:
    gs = {g.group for g in v.groups}
    if idx["_eye"] in gs:
        blink.data[v.index].co.z = EYE_Z - 0.004 + (v.co.z - EYE_Z) * 0.07
    if idx["_low"] in gs:
        u = v.co.x / MW
        nz = v.co.z - 0.0085 * math.sqrt(max(0.0, 1 - u * u))
        mopen.data[v.index].co = (v.co.x * 0.92, front(v.co.x, nz) - 0.0022, nz)
    if idx["_tongue"] in gs:
        full = tongue_out[v.index]
        tout.data[v.index].co = full
        mopen.data[v.index].co = (full.x * 0.75, full.y, MZ - 0.0095 + (full.z - TC) * 0.4)
for n in idx:
    VG.remove(VG[n])

# ------------------------------------------------------------ animációk
pb = rig.pose.bones
for b in pb:
    b.rotation_mode = "QUATERNION"


def rot(axis, deg):
    return Quaternion(axis, math.radians(deg))


def arm(side, up, fore):
    """Felkar és alkar iránya a karakter tengelyei szerint (x kifelé mutat)."""
    k = 1 if side == "L" else -1
    b = arm_data.bones[f"UpperArm.{side}"]
    rest = b.tail_local - b.head_local
    q1 = rest.rotation_difference(Vector((k * up[0], up[1], up[2])))
    q2 = rest.rotation_difference(Vector((k * fore[0], fore[1], fore[2])))
    return {f"UpperArm.{side}": q1, f"ForeArm.{side}": q1.inverted() @ q2}


def relaxed(side, swing=0.0, out=0.0):
    return arm(side, (0.6 + out, -0.04 - swing, -0.8), (0.185 + out, -0.08 - 1.5 * swing, -0.97))


def key(frame, pose, bob=0.0):
    for b in pb:
        if b.name == "Root":
            continue
        r = arm_data.bones[b.name].matrix_local.to_quaternion()
        q = r.inverted() @ pose.get(b.name, Quaternion()) @ r
        if b.rotation_quaternion.dot(q) < 0:
            q.negate()
        b.rotation_quaternion = q
        b.keyframe_insert("rotation_quaternion", frame=frame)
    pb["Hips"].location = (0, bob, 0)
    pb["Hips"].keyframe_insert("location", frame=frame)


actions = {}


def clip(name, frames):
    rig.animation_data_create()
    act = bpy.data.actions.new(name)
    act.use_fake_user = True
    rig.animation_data.action = act
    actions[name] = act
    for f in frames:
        key(*f)


def idle_pose(p):
    s = math.sin(p)
    return {"Body": rot(Y, 2 * s) @ rot(X, 1.2 * math.cos(p)),
            **relaxed("L", out=0.03 * s), **relaxed("R", out=0.03 * s)}


def walk_pose(p):
    """Totyogás: rövid lépések, erős oldalra billenés."""
    s, c = math.sin(p), math.cos(p)
    pose = {"Hips": rot(Y, -6 * c), "Body": rot(Y, 2.5 * c) @ rot(Z, 6 * s) @ rot(X, 3)}
    for side, k in (("L", 1), ("R", -1)):
        lift = max(0.0, k * c)
        pose[f"Leg.{side}"] = rot(X, -24 * k * s - 8 * lift)
        pose[f"Foot.{side}"] = rot(X, 18 * k * s)
        pose.update(relaxed(side, swing=-0.3 * k * s, out=0.12))
    return pose


def blend_pose(a, b, t):
    return {n: a.get(n, Quaternion()).slerp(b.get(n, Quaternion()), t) for n in {*a, *b}}


REST = {**relaxed("L"), **relaxed("R")}


def gesture(name, target, length):
    clip(name, [(1 + f, blend_pose(REST, {**REST, **target(f)},
                                   smooth(f / 10) * smooth((length - f) / 10)))
                for f in range(0, length + 1, 2)])


def wave(f):
    s = math.sin(math.tau * f / 12)
    return {"Body": rot(Y, 4 + 1.5 * s),
            **arm("R", (0.95, -0.35, 0.12), (0.5 + 0.38 * s, -0.3, 0.85))}


def point(_):
    return {"Body": rot(Z, 8), **arm("R", (0.6, -0.85, -0.15), (0.3, -1.0, 0.0))}


T = math.tau
clip("Idle", [(1 + i * 6, idle_pose(T * i / 16), 0.0015 * math.sin(T * i / 8)) for i in range(17)])
clip("Walk", [(1 + i * 2, walk_pose(T * i / 10), -0.004 * abs(math.sin(T * i / 10)))
              for i in range(11)])
gesture("Wave", wave, 60)
gesture("Point", point, 48)


def flip_clip():
    """Bukfenc előre: guggolás, átfordulás a test közepe körül, földet érés."""
    frames = []
    for f in range(0, 41, 2):
        turn = 360 * smooth((f - 8) / 24)
        air = math.sin(math.pi * max(0.0, min(1.0, (f - 8) / 24)))
        frames.append((f, turn, air))
    act = bpy.data.actions.new("Flip")
    act.use_fake_user = True
    rig.animation_data.action = act
    actions["Flip"] = act
    c, pivot = 0.2, arm_data.bones["Hips"].head_local.z
    for f, turn, air in frames:
        tuck = {**blend_pose(REST, {**arm("L", (0.9, -0.4, 0.2), (0.6, -0.7, 0.3)),
                                    **arm("R", (0.9, -0.4, 0.2), (0.6, -0.7, 0.3))}, air),
                "Hips": rot(X, turn)}
        for s_ in "LR":
            tuck[f"Leg.{s_}"] = rot(X, -55 * air)
        key(1 + f, tuck)
        a, arm_len = math.radians(turn), c - pivot
        # a forgás a csípőcsont körül történik, ezért a testközepet visszatoljuk
        off = Vector((0, arm_len * math.sin(a), arm_len * (1 - math.cos(a)) + 0.16 * air))
        r = arm_data.bones["Hips"].matrix_local.to_quaternion()
        pb["Hips"].location = r.inverted() @ off
        pb["Hips"].keyframe_insert("location", frame=1 + f)


flip_clip()


# ------------------------------------------------- kutyás mozdulatok, érzelmek, játék, pihenés
def both(up, fore):
    return {**arm("L", up, fore), **arm("R", up, fore)}


def move(name, fn, length, ease=8):
    """Egyszer lejátszott mozdulat: alaphelyzetből indul és oda tér vissza. fn(f) -> (póz, függőleges elmozdulás)."""
    frames = []
    for f in range(length + 1):
        pose, bob = fn(f)
        e = smooth(f / ease) * smooth((length - f) / ease)
        frames.append((1 + f, blend_pose(REST, {**REST, **pose}, e), bob * e))
    clip(name, frames)


def hold(name, fn, length=48):
    """Kitartott póz, ismétlődve; az átmenetet az Animator keveri."""
    clip(name, [(1 + f, {**REST, **fn(f)[0]}, fn(f)[1]) for f in range(0, length + 1, 2)])


def legs(deg_l, deg_r=None):
    return {"Leg.L": rot(X, deg_l), "Leg.R": rot(X, deg_l if deg_r is None else deg_r)}


def shake(f):               # megrázza magát: gyors csavarodás a gerince körül
    s = math.sin(T * f / 5)
    return {"Body": rot(Z, 24 * s) @ rot(Y, 4 * s), "Hips": rot(Z, -11 * s)}, 0.0


def wag(f):                 # farkcsóválás: az egész hátsója riszál
    s = math.sin(T * f / 5)
    return {"Hips": rot(Y, 9 * s) @ rot(Z, 7 * s), "Body": rot(Y, -6 * s) @ rot(Z, -4 * s)}, 0.002 * abs(s)


def sit(f):
    b = math.sin(T * f / 48)
    return {**legs(-78), "Body": rot(X, -6 + 0.8 * b),
            **both((0.38, -0.3, -0.85), (0.12, -0.45, -0.9))}, -0.05 + 0.0015 * b


def lie(f):
    b = math.sin(T * f / 48)
    return {**legs(-86), "Hips": rot(X, 8), "Body": rot(X, 13 + b),
            **both((0.45, -0.8, -0.36), (0.3, -0.95, -0.2))}, -0.074 + 0.002 * b


def beg(f):                 # pitizik: mancsok elöl felemelve, picit rugózik
    s = math.sin(T * f / 12)
    return {"Body": rot(X, -11), **legs(-12),
            **both((0.3, -0.85, 0.25), (0.18, -0.55 - 0.12 * s, 0.8))}, 0.006 * abs(s)


def happy(f):               # örömében ugrál, mancsok a magasban
    hop = abs(math.sin(math.pi * f / 12))
    return {**both((0.8, -0.1, 0.6), (0.5, -0.1, 0.95)), **legs(-30 * hop),
            "Body": rot(X, -5) @ rot(Y, 5 * math.sin(T * f / 12))}, 0.055 * hop


def sad(f):                 # lehajtja a fejét, a mancsai lógnak
    return {"Body": rot(X, 21), "Hips": rot(X, 4), **both((0.35, -0.12, -0.93), (0.08, -0.16, -0.98))}, -0.01


def curious(f):             # oldalra billenti a fejét, mancs az állánál
    return {"Body": rot(Y, 17) @ rot(X, 4), **arm("R", (0.5, -0.6, -0.4), (0.08, -0.7, 0.62))}, 0.0


def dance(f):
    s, slow = math.sin(T * f / 24), math.sin(T * f / 48)
    pose = {"Hips": rot(Y, 10 * s), "Body": rot(Y, -6 * s) @ rot(Z, 15 * slow),
            "Leg.L": rot(X, -22 * max(0, s)), "Leg.R": rot(X, -22 * max(0, -s)),
            **arm("L", (0.8, -0.2, 0.3 + 0.5 * s), (0.6, -0.3, 0.2 + 0.75 * s)),
            **arm("R", (0.8, -0.2, 0.3 - 0.5 * s), (0.6, -0.3, 0.2 - 0.75 * s))}
    return pose, 0.022 * abs(math.sin(T * f / 12))


def yawn(f):                # hátradől, kinyújtja a mancsait
    return {"Body": rot(X, -15), **both((0.75, 0.1, 0.65), (0.6, 0.0, 0.8))}, 0.004


def stretch(f):             # kutyanyújtózás: eleje le, hátulja fel
    return {"Body": rot(X, 33), "Hips": rot(X, 10), **legs(14),
            **both((0.3, -0.9, -0.3), (0.2, -0.97, -0.15))}, -0.03


move("Shake", shake, 38, ease=5)
move("Wag", wag, 48, ease=6)
move("Happy", happy, 48, ease=6)
move("Sad", sad, 76, ease=14)
move("Curious", curious, 62, ease=10)
move("Dance", dance, 144, ease=10)
move("Yawn", yawn, 62, ease=16)
move("Stretch", stretch, 70, ease=16)
hold("Sit", sit)
hold("Lie", lie)
hold("Beg", beg, 24)


def eat(f):                 # a tál fölé hajol, és eszik vagy iszik belőle
    s = math.sin(T * f / 12)
    return {"Body": rot(X, 50 + 5 * s), "Hips": rot(X, 14),
            **both((0.3, -0.9, -0.3), (0.2, -0.97, -0.15))}, -0.022


hold("Eat", eat, 24)


def roll_clip():
    """Hempereg: lefekszik, és az oldalán átfordul a hátán keresztül."""
    act = bpy.data.actions.new("Roll")
    act.use_fake_user = True
    rig.animation_data.action = act
    actions["Roll"] = act
    c, pivot = 0.2, arm_data.bones["Hips"].head_local.z
    for f in range(0, 57):
        down = smooth(f / 8) * smooth((56 - f) / 8)
        a = math.radians(360 * smooth((f - 8) / 40))
        pose = blend_pose(REST, {**REST, **legs(-70), **both((0.6, -0.5, 0.5), (0.3, -0.6, 0.7))}, down)
        pose["Hips"] = rot(Y, math.degrees(a))
        key(1 + f, pose)
        arm_len = c - pivot
        # a test közepe a helyén marad, csak lejjebb kerül, mintha a földön gurulna
        off = Vector((-arm_len * math.sin(a), 0, arm_len * (1 - math.cos(a)) - 0.075 * down))
        r = arm_data.bones["Hips"].matrix_local.to_quaternion()
        pb["Hips"].location = r.inverted() @ off
        pb["Hips"].keyframe_insert("location", frame=1 + f)


roll_clip()


def use(name, frame):
    rig.animation_data.action = actions[name]
    scene.frame_set(frame)


# ---------------------------------------------------------------- export
use("Idle", 1)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "lumi.blend"))
select_only(body, rig)
bpy.ops.export_scene.fbx(
    filepath=os.path.join(OUT, "Lumi.fbx"), use_selection=True,
    object_types={"ARMATURE", "MESH"}, add_leaf_bones=False,
    apply_scale_options="FBX_SCALE_UNITS", colors_type="LINEAR",
    mesh_smooth_type="FACE", bake_anim=True, bake_anim_use_all_actions=True,
    bake_anim_use_nla_strips=False, bake_anim_simplify_factor=0.0)

ev = body.evaluated_get(bpy.context.evaluated_depsgraph_get())
pts = [v.co for v in ev.data.vertices]
size = [max(p[i] for p in pts) - min(p[i] for p in pts) for i in range(3)]
stats = {"csucs": len(body.data.vertices), "lap": len(body.data.polygons),
         "sulytalan": sum(1 for v in body.data.vertices if not v.groups),
         "zsinor": CORDS, "szelesseg/H": round(size[0] / H, 3), "melyseg/H": round(size[1] / H, 3),
         "magassag_m": round(size[2], 3), "klipek": list(actions)}

# -------------------------------------------------------------- előnézet
world = bpy.data.worlds.new("w")
scene.world = world
world.use_nodes = True
bg = next(n for n in world.node_tree.nodes if n.type == "BACKGROUND")
bg.inputs[0].default_value = (0.95, 0.95, 0.97, 1)
bg.inputs[1].default_value = 0.55
bpy.ops.mesh.primitive_plane_add(size=4)
floor = bpy.context.object
fm = bpy.data.materials.new("floor")
fm.diffuse_color = (0.3, 0.32, 0.36, 1)
floor.data.materials.append(fm)
for loc, e, s in (((-1, -1.4, 1.5), 15, 0.9), ((1.3, -0.9, 0.8), 6, 0.9), ((0.4, 1.3, 1.2), 14, 0.5)):
    ld = bpy.data.lights.new("l", "AREA")
    ld.energy, ld.size = e, s
    lo = bpy.data.objects.new("l", ld)
    lo.location = loc
    lo.rotation_euler = (Vector((0, 0, 0.22)) - lo.location).to_track_quat("-Z", "Y").to_euler()
    scene.collection.objects.link(lo)
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
cam.data.lens = 62
scene.collection.objects.link(cam)
scene.camera = cam
scene.render.engine = "BLENDER_EEVEE"
scene.render.resolution_x = scene.render.resolution_y = 800
scene.view_settings.view_transform = "Standard"

# rövid plüssbunda, csak az előnézethez (a Questen shell-technika lesz)
try:
    raise RuntimeError("a zsinórok valódi háló, nem kell előnézeti bunda")
    dens = VG.new(name="FurDensity")
    for v in body.data.vertices[:]:
        is_fur = body.data.color_attributes["Col"].data[v.index].color[3] > 0.5
        if is_fur and not (v.co.y < -0.01 and face_r(v.co.x, v.co.z) < 1.12):
            dens.add([v.index], 1, "REPLACE")
    body.modifiers.new("fur", "PARTICLE_SYSTEM")
    ps = body.particle_systems[-1]
    ps.vertex_group_density = "FurDensity"
    st = ps.settings
    st.type, st.count, st.hair_length, st.hair_step = "HAIR", 16000, 0.006, 4
    st.child_type = "INTERPOLATED"
    st.child_percent = st.rendered_child_count = 22
    st.roughness_2, st.roughness_endpoint = 0.0025, 0.0025
    st.root_radius, st.tip_radius, st.radius_scale = 1.0, 0.15, 0.00042
    hm = bpy.data.materials.new("HairPreview")
    hm.use_nodes = True
    hb = next(n for n in hm.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    hb.inputs["Base Color"].default_value = (*FUR, 1)
    hb.inputs["Roughness"].default_value = 0.9
    body.data.materials.append(hm)
    st.material = len(body.material_slots)
    st.use_advanced_hair = True
    st.normal_factor, st.object_align_factor = 0.0022, (0, 0, -0.0022)
    stats["bunda"] = "ok"
except Exception as ex:  # az előnézet bunda nélkül is hasznos
    stats["bunda"] = repr(ex)


def shot(name, action, frame, pos, look=0.222, **keys):
    use(action, frame)
    for k in ("Blink", "MouthOpen", "TongueOut"):
        body.data.shape_keys.key_blocks[k].value = keys.get(k, 0)
    cam.location = pos
    cam.rotation_euler = (Vector((0, 0, look)) - cam.location).to_track_quat("-Z", "Y").to_euler()
    scene.render.filepath = os.path.join(OUT, name + ".png")
    bpy.ops.render.render(write_still=True)


FRONT, SIDE, QUARTER = (0, -1.1, 0.26), (1.1, -0.1, 0.26), (-0.6, -0.95, 0.32)
shot("1_idle", "Idle", 1, FRONT)
shot("2_walk", "Walk", 6, SIDE)
shot("3_wave", "Wave", 28, FRONT)
shot("4_point", "Point", 25, QUARTER)
shot("5_face", "Idle", 1, (0, -0.62, 0.36), look=0.335, Blink=0, MouthOpen=0.6)
shot("5b_csukva", "Idle", 1, (0, -0.62, 0.36), look=0.335)
shot("5c_liheg", "Idle", 1, (0, -0.62, 0.36), look=0.335, TongueOut=1)
shot("5d_felulrol", "Idle", 1, (0.25, -0.5, 0.85), look=0.36)
shot("7_flip", "Flip", 21, (1.3, -0.5, 0.3), look=0.28)
for i, (n, fr) in enumerate((("Shake", 8), ("Wag", 12), ("Sit", 1), ("Lie", 1), ("Beg", 4), ("Happy", 7), ("Sad", 38),
                           ("Curious", 30), ("Dance", 30), ("Yawn", 30), ("Stretch", 35), ("Roll", 22), ("Eat", 6))):
    shot(f"m{i:02d}_{n}", n, fr, QUARTER if i % 2 else (0.7, -0.9, 0.3))

# mozgáspróba: minden klip egymás után képkockákba
if os.environ.get("LUMI_VIDEO"):
    vid = os.path.join(OUT, "video")
    os.makedirs(vid, exist_ok=True)
    scene.render.resolution_x = scene.render.resolution_y = 480
    n = 0
    for name, first, last, loops, pos in (
            ("Idle", 1, 96, 1, FRONT), ("Wave", 1, 61, 1, FRONT), ("Walk", 1, 20, 3, QUARTER),
            ("Point", 1, 49, 1, QUARTER), ("Flip", 1, 41, 1, (-1.2, -0.95, 0.35))):
        for fr in list(range(first, last + 1, 2)) * loops:
            shot(os.path.join("video", f"{n:04d}"), name, fr, pos, look=0.25,
                 Blink=1 if name == "Idle" and 40 <= fr <= 44 else 0)
            n += 1
    scene.render.resolution_x = scene.render.resolution_y = 800

# hologram: kék, áttetsző, csíkos; a szem és a mosoly sötét marad
while body.particle_systems:
    body.modifiers.remove(next(m for m in body.modifiers if m.type == "PARTICLE_SYSTEM"))
h = bpy.data.materials.new("Hologram")
h.use_nodes = True
h.surface_render_method = "BLENDED"
h.use_transparency_overlap = False
nt = h.node_tree
nt.nodes.clear()
new, ln = nt.nodes.new, nt.links.new


def math_node(op, *vals):
    n = new("ShaderNodeMath")
    n.operation = op
    for i, v in enumerate(vals):
        if isinstance(v, (int, float)):
            n.inputs[i].default_value = v
        else:
            ln(v, n.inputs[i])
    return n.outputs[0]


geo, sep = new("ShaderNodeNewGeometry"), new("ShaderNodeSeparateXYZ")
ln(geo.outputs["Position"], sep.inputs[0])
stripes = math_node("SINE", math_node("MULTIPLY", sep.outputs["Z"], 900))
lw = new("ShaderNodeLayerWeight")
lw.inputs["Blend"].default_value = 0.35
alpha = math_node("ADD", math_node("MULTIPLY_ADD", stripes, 0.13, 0.3), lw.outputs["Facing"])
col, tint = new("ShaderNodeVertexColor"), new("ShaderNodeMix")
col.layer_name = "Col"
tint.data_type, tint.blend_type = "RGBA", "MULTIPLY"
tint.inputs[0].default_value = 1.0
ln(col.outputs["Color"], tint.inputs[6])
tint.inputs[7].default_value = (0.16, 0.75, 1.9, 1)
emi, tr, mix, out = (new("ShaderNode" + k) for k in
                     ("Emission", "BsdfTransparent", "MixShader", "OutputMaterial"))
ln(tint.outputs[2], emi.inputs["Color"])
ln(math_node("MINIMUM", alpha, 1.0), mix.inputs[0])
ln(tr.outputs[0], mix.inputs[1])
ln(emi.outputs[0], mix.inputs[2])
ln(mix.outputs[0], out.inputs[0])
for s in body.material_slots:
    if s.material in (MAT["Fur"], MAT["Face"]):
        s.material = h
bg.inputs[1].default_value = 0.08
shot("6_hologram", "Wave", 28, QUARTER)
print("LUMI_OK", stats)
