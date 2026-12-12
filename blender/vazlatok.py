"""Lumi külsejének vázlatai: négy szőrös változat egy-egy képen, választáshoz.

Futtatás:  blender -b --factory-startup --python vazlatok.py
Ugyanazokból az elemekből épül, mint a végleges modell (gömbökből összeolvasztott test, részecskebunda).
"""
import math
import os

import bpy
from mathutils import Vector

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "vazlat")
os.makedirs(OUT, exist_ok=True)


def lin(hexa):
    c = [int(hexa[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return [v / 12.92 if v <= 0.04045 else ((v + 0.055) / 1.055) ** 2.4 for v in c]


def mat(name, color, rough=0.9, emit=0.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    b.inputs["Base Color"].default_value = (*color, 1)
    b.inputs["Roughness"].default_value = rough
    if emit:
        b.inputs["Emission Color"].default_value = (*color, 1)
        b.inputs["Emission Strength"].default_value = emit
    return m


def ball(loc, scale, rot=(0, 0, 0), seg=32):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=seg, ring_count=seg // 2, radius=1, location=loc, rotation=rot)
    o = bpy.context.object
    o.scale = scale
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bpy.ops.object.shade_smooth()
    return o


def cone(loc, r, h, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_cone_add(vertices=24, radius1=r, radius2=r * 0.12, depth=h, location=loc, rotation=rot)
    return bpy.context.object


def fuse(parts, voxel=0.005):
    bpy.ops.object.select_all(action="DESELECT")
    for p in parts:
        p.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    if len(parts) > 1:
        bpy.ops.object.join()
    o = bpy.context.object
    m = o.modifiers.new("r", "REMESH")
    m.mode, m.voxel_size, m.use_smooth_shade = "VOXEL", voxel, True
    bpy.ops.object.modifier_apply(modifier=m.name)
    m = o.modifiers.new("s", "SMOOTH")
    m.factor, m.iterations = 0.5, 10
    bpy.ops.object.modifier_apply(modifier=m.name)
    return o


def fur(o, color, length=0.03, count=30000, keep=None):
    """Bolyhos bunda; keep(co) megmondja, hol nőjön."""
    o.data.materials.append(mat("skin", color))
    g = o.vertex_groups.new(name="d")
    ids = [v.index for v in o.data.vertices if keep is None or keep(v.co)]
    g.add(ids, 1, "REPLACE")
    o.modifiers.new("fur", "PARTICLE_SYSTEM")
    ps = o.particle_systems[-1]
    ps.vertex_group_density = "d"
    st = ps.settings
    st.type, st.count, st.hair_length, st.hair_step = "HAIR", count, length, 5
    st.child_type = "INTERPOLATED"
    st.child_percent = st.rendered_child_count = 22
    st.roughness_2, st.roughness_endpoint = 0.012, 0.014
    st.clump_factor, st.clump_shape = 0.25, 0.3
    st.root_radius, st.tip_radius, st.radius_scale = 1.0, 0.05, 0.0006
    st.use_advanced_hair = True
    st.normal_factor, st.object_align_factor = length * 0.55, (0, 0, -length * 0.5)      # lefelé omlik
    o.data.materials.append(mat("hair", [min(1, c * 1.08) for c in color], 0.85))
    st.material = len(o.material_slots)
    return o


FZ, FW, FH, FD, FY = 0.3, 0.1, 0.078, 0.058, -0.062       # a sima arc közepe, félméretei, mélysége


def face_y(x, z):
    """A szőrtelen arc felületének y értéke."""
    return FY - FD * math.sqrt(max(0.0, 1 - (x / FW) ** 2 - ((z - FZ) / FH) ** 2))


def bare(c):
    """Itt nem nő szőr: az arc előtt."""
    return not (c.y < -0.03 and (c.x / (FW * 0.86)) ** 2 + ((c.z - FZ) / (FH * 0.84)) ** 2 < 1)


def face(z, x, r, eye, cheek, mouth_z=None, nose=None, skin=None):
    """Sima, szőrtelen arc: nagy, csillogó szemek, pirospozsgás orca, pici mosoly."""
    made = []
    p = ball((0, FY, FZ), (FW, FD, FH))
    p.data.materials.append(mat("face", skin or lin("ffe9d6"), 0.75))
    for s in (1, -1):
        y = face_y(s * x, z) - 0.001
        e = ball((s * x, y, z), (r, r * 0.4, r * 1.12), seg=24)
        e.data.materials.append(mat("eye", eye, 0.05))
        g = ball((s * x + r * 0.32, y - r * 0.36, z + r * 0.42), (r * 0.3, r * 0.12, r * 0.3), seg=12)
        g.data.materials.append(mat("glint", (1, 1, 1), 0.2, 1.5))
        g2 = ball((s * x - r * 0.3, y - r * 0.36, z - r * 0.35), (r * 0.14, r * 0.08, r * 0.14), seg=12)
        g2.data.materials.append(mat("glint", (1, 1, 1), 0.2, 1.5))
        cx, cz = s * (x + r * 0.75), z - r * 1.3
        c = ball((cx, face_y(cx, cz) - 0.0005, cz), (r * 0.6, 0.003, r * 0.38), rot=(0, 0, s * 0.45), seg=16)
        c.data.materials.append(mat("cheek", cheek, 0.9))
        made += [e, g, g2, c]
    mz = mouth_z if mouth_z is not None else z - r * 1.45
    if nose:
        nz = mz + r * 0.5
        n = ball((0, face_y(0, nz) - 0.002, nz), (r * 0.26, r * 0.16, r * 0.18), seg=12)
        n.data.materials.append(mat("nose", nose, 0.3))
        made.append(n)
    for i in range(13):                      # mosoly: ívben sorakozó pöttyök
        u = (i - 6) / 6
        mx, zz = u * r * 0.6, mz - r * 0.3 * (1 - u * u)
        d = ball((mx, face_y(mx, zz) - 0.0012, zz), (0.0028, 0.002, 0.0026), seg=8)
        d.data.materials.append(mat("mouth", lin("3a2a22"), 0.6))
        made.append(d)
    return made


EYE = lin("15131a")


def base(head=(0.128, 0.112, 0.118), head_z=0.305, belly=(0.098, 0.088, 0.105), arm_x=0.105):
    """Nagy fej, pici test, apró kezek és lábak."""
    p = [ball((0, 0, head_z), head), ball((0, 0.004, 0.135), belly)]
    for s in (1, -1):
        p.append(ball((s * arm_x, -0.012, 0.16), (0.03, 0.03, 0.048), rot=(0, s * -0.55, 0)))
        p.append(ball((s * 0.05, -0.022, 0.03), (0.04, 0.052, 0.03)))
    return p


def pamacs():
    """1. Pamacs: hófehér, gömbölyű gombóc, kis kerek fülek, világító antenna."""
    c, inner = lin("f6f1e7"), lin("f7c9c4")
    p = base()
    for s in (1, -1):
        p.append(ball((s * 0.088, 0.0, 0.405), (0.036, 0.026, 0.036)))
    o = fur(fuse(p), c, keep=bare)
    for s in (1, -1):
        e = ball((s * 0.088, -0.022, 0.405), (0.02, 0.006, 0.02))
        e.data.materials.append(mat("in", inner))
    st = ball((0, 0, 0.455), (0.004, 0.004, 0.03))
    st.data.materials.append(mat("stem", c))
    b = ball((0, 0, 0.492), (0.017, 0.017, 0.017))
    b.data.materials.append(mat("glow", lin("8fe6ff"), 0.3, 6))
    face(0.305, 0.048, 0.023, EYE, lin("f4a3a0"))
    return "1. Pamacs", o


def roka():
    """2. Rókamanó: krémszín és barack, nagy hegyes fülek, bolyhos farok világító heggyel."""
    c, tip = lin("f7b98a"), lin("fff4e2")
    p = base()
    for s in (1, -1):
        e = cone((s * 0.082, 0.005, 0.44), 0.048, 0.13, rot=(0, s * 0.3, 0))
        p.append(e)
    p.append(ball((0, 0.11, 0.12), (0.05, 0.07, 0.06), rot=(0.6, 0, 0)))
    p.append(ball((0, 0.16, 0.19), (0.058, 0.06, 0.075), rot=(0.3, 0, 0)))
    o = fur(fuse(p), c, keep=bare)
    t = fur(ball((0, 0.175, 0.255), (0.04, 0.04, 0.045)), tip, 0.035, 7000)
    b = fur(ball((0, -0.052, 0.13), (0.058, 0.045, 0.07)), tip, 0.026, 7000, lambda v: v.y < -0.07)
    for s in (1, -1):
        e = cone((s * 0.084, -0.022, 0.435), 0.026, 0.085, rot=(0, s * 0.3, 0))
        e.data.materials.append(mat("in", lin("f4a3a0")))
    face(0.305, 0.048, 0.023, EYE, lin("f08f7a"), nose=lin("3a2a22"), skin=lin("fff1e0"))
    return "2. Rókamanó", o


def nyuszi():
    """3. Nyuszimaci: halvány levendula, hosszú lógó fülek, pamacsfarok."""
    c, inner = lin("d9cdf5"), lin("f9d3e3")
    p = base()
    for s in (1, -1):
        p.append(ball((s * 0.105, 0.0, 0.38), (0.03, 0.022, 0.05), rot=(0, s * 0.5, 0)))
        p.append(ball((s * 0.15, 0.0, 0.3), (0.034, 0.022, 0.075), rot=(0, s * 0.18, 0)))
    p.append(ball((0, 0.095, 0.1), (0.04, 0.04, 0.04)))
    o = fur(fuse(p), c, keep=bare)
    fur(ball((0, -0.05, 0.13), (0.06, 0.045, 0.072)), lin("f7f2ff"), 0.026, 7000, lambda v: v.y < -0.068)
    for s in (1, -1):
        e = ball((s * 0.152, -0.02, 0.29), (0.019, 0.006, 0.05), rot=(0, s * 0.18, 0))
        e.data.materials.append(mat("in", inner))
    face(0.305, 0.048, 0.023, EYE, lin("f29ac0"), nose=lin("f29ac0"), skin=lin("fff0f3"))
    return "3. Nyuszimaci", o


def cica():
    """4. Csillagcica: menta-fehér, cicafülek, hosszú farok világító csillagheggyel, bojt a fején."""
    c = lin("c9f0e4")
    p = base()
    for s in (1, -1):
        p.append(cone((s * 0.085, 0.0, 0.415), 0.045, 0.075, rot=(0, s * 0.42, 0)))
    for i in range(7):
        a = i / 6
        p.append(ball((0.03 + 0.11 * a, 0.085 + 0.02 * math.sin(a * 3), 0.07 + 0.2 * a * a), (0.02, 0.02, 0.022)))
    p.append(ball((0, -0.03, 0.42), (0.02, 0.02, 0.028)))
    o = fur(fuse(p), c, keep=bare)
    fur(ball((0, -0.05, 0.13), (0.058, 0.045, 0.07)), lin("ffffff"), 0.026, 7000, lambda v: v.y < -0.068)
    for s in (1, -1):
        e = cone((s * 0.086, -0.02, 0.412), 0.024, 0.045, rot=(0, s * 0.42, 0))
        e.data.materials.append(mat("in", lin("f7c9c4")))
    b = ball((0.145, 0.1, 0.29), (0.024, 0.024, 0.024))
    b.data.materials.append(mat("glow", lin("fff2a8"), 0.3, 6))
    face(0.305, 0.048, 0.023, EYE, lin("f4a3a0"), nose=lin("f29ac0"))
    return "4. Csillagcica", o


def cords(o, color, length, count, keep, short=None, thick=0.0017, sheen=0.45):
    """Puli-bunda: vastag, lelógó zsinórok. short(co) = ott rövidebb (0..1), hogy ne takarja a szemét."""
    o.data.materials.append(mat("skin", color))
    d, ln = o.vertex_groups.new(name="d"), o.vertex_groups.new(name="len")
    for v in o.data.vertices:
        if keep(v.co):
            d.add([v.index], 1, "REPLACE")
        ln.add([v.index], short(v.co) if short else 1, "REPLACE")
    o.modifiers.new("fur", "PARTICLE_SYSTEM")
    ps = o.particle_systems[-1]
    ps.vertex_group_density, ps.vertex_group_length = "d", "len"
    st = ps.settings
    st.type, st.count, st.hair_length, st.hair_step = "HAIR", count, length, 7
    st.child_type = "INTERPOLATED"
    st.child_percent = st.rendered_child_count = 9
    st.clump_factor, st.clump_shape = 0.96, -0.4          # a szálak zsinórrá állnak össze
    st.roughness_1, st.roughness_1_size = 0.006, 0.02
    st.roughness_2, st.roughness_endpoint = 0.002, 0.004
    st.kink, st.kink_amplitude, st.kink_frequency = "WAVE", 0.0035, 5
    st.root_radius, st.tip_radius, st.radius_scale = 1.0, 0.7, thick
    st.use_advanced_hair = True
    E = lambda k, d: float(os.environ.get(k, d))
    st.normal_factor, st.object_align_factor = E("NF", 0.05), (0, 0, 0)     # kifelé indul, aztán a súlya lehúzza
    st.effector_weights.gravity = E("GR", 0.03)
    bpy.context.scene.use_gravity = True
    o.data.materials.append(mat("hair", [c * 1.5 + 0.004 for c in color], sheen))
    st.material = len(o.material_slots)
    return o


def cord_mesh(body, color, keep, short, spacing=0.017, longest=0.14, seed=4):
    """Zsinórok valódi hálóból: a felületről kifelé indulnak, aztán a súlyuk lehúzza őket.
    A csúcsszín alfája a zsinór mentén 0-tól 1-ig nő: ennyire lenghet majd ki."""
    import random
    rnd = random.Random(seed)
    cells, verts, faces, cols = set(), [], [], []
    order = list(body.data.vertices)
    rnd.shuffle(order)
    SIDES, SEGS = 6, 7
    down = Vector((0, 0, -1))
    for v in order:
        co, n = v.co, v.normal
        if not keep(co) or co.z < 0.012:
            continue
        cell = (round(co.x / spacing), round(co.y / spacing), round(co.z / spacing))
        if cell in cells:
            continue
        cells.add(cell)
        length = min(longest, max(0.035, co.z + 0.01)) * short(co) * rnd.uniform(0.85, 1.1)
        shade = rnd.uniform(0.75, 1.5)
        p, base_i = co - n * 0.004, len(verts)
        side = Vector((rnd.uniform(-1, 1), rnd.uniform(-1, 1), 0)) * 0.12
        for k in range(SEGS + 1):
            s = k / SEGS
            w = min(1.0, s * 1.6) ** 0.8
            d = (n * (1 - w) + down * w + Vector((n.x, n.y, 0)) * 0.22 + side * s).normalized()
            if k:
                p = p + d * (length / SEGS)
            p.z = max(p.z, 0.004)
            rad = (0.0078 - 0.003 * s) * (0.55 if k == SEGS else 1) * (0.7 + 0.5 * min(1, k / 1.5))
            u = d.cross(Vector((0.9, 0.3, 0.2))).normalized()
            w2 = d.cross(u)
            for i in range(SIDES):
                a = math.tau * i / SIDES + k * 0.5                 # enyhén csavarodik
                verts.append(p + (u * math.cos(a) + w2 * math.sin(a)) * rad)
                c = [x * shade * (1 + 0.9 * s) for x in color]
                cols.append((*c, s))
        for k in range(SEGS):
            for i in range(SIDES):
                a, b = base_i + k * SIDES + i, base_i + k * SIDES + (i + 1) % SIDES
                faces.append((a, b, b + SIDES, a + SIDES))
        faces.append(tuple(base_i + SEGS * SIDES + i for i in range(SIDES)))
    me = bpy.data.meshes.new("cords")
    me.from_pydata(verts, [], faces)
    o = bpy.data.objects.new("cords", me)
    bpy.context.scene.collection.objects.link(o)
    ca = me.color_attributes.new("Col", "FLOAT_COLOR", "POINT")
    for i, c in enumerate(cols):
        ca.data[i].color = c
    for pl in me.polygons:
        pl.use_smooth = True
    m = bpy.data.materials.new("cord")
    m.use_nodes = True
    b = next(x for x in m.node_tree.nodes if x.type == "BSDF_PRINCIPLED")
    b.inputs["Roughness"].default_value = 0.55
    a = m.node_tree.nodes.new("ShaderNodeVertexColor")
    a.layer_name = "Col"
    m.node_tree.links.new(a.outputs["Color"], b.inputs["Base Color"])
    me.materials.append(m)
    print("ZSINOR", len(cells), "db,", len(faces) * 2, "háromszög")
    return o


def puli():
    """Lumi, a mesebeli puli: fekete zsinóros bunda, nagy csillogó szemek, kilógó nyelv, világító csillag a nyakában."""
    global FZ, FW, FH, FD, FY
    FZ, FW, FH, FD, FY = 0.292, 0.082, 0.062, 0.05, -0.07
    black = lin("16151b")
    p = base(head=(0.125, 0.112, 0.115))
    for s in (1, -1):                                       # lelógó fülek
        p.append(ball((s * 0.118, 0.0, 0.3), (0.036, 0.034, 0.07), rot=(0, s * 0.2, 0)))
    p.append(ball((0, 0.1, 0.15), (0.04, 0.04, 0.045)))     # felkunkorodó pamacsfarok
    body = fuse(p)

    def short(c):                                           # a homlokán rövidebb a frufru, a fülén hosszabb
        if c.y < 0.03 and abs(c.x) < FW * 1.2 and c.z > FZ:
            return 0.3
        return 1.25 if abs(c.x) > 0.105 and c.z > 0.26 else 1
    body.data.materials.append(mat("skin", black))
    cord_mesh(body, black, bare, short)

    face_skin = lin("3a3138")
    plate = ball((0, FY, FZ), (FW, FD, FH))
    plate.data.materials.append(mat("face", face_skin, 0.7))
    r = 0.025
    for s in (1, -1):
        x, z = s * 0.04, FZ + 0.012
        y = face_y(x, z) - 0.001
        for rr, col, dy, rough, emit in ((r, lin("fffdf8"), 0, 0.15, 0.25), (r * 0.74, lin("7a4a21"), -r * 0.2, 0.1, 0),
                                         (r * 0.48, lin("0b0a0d"), -r * 0.33, 0.05, 0)):
            e = ball((x - s * (r - rr) * 0.25, y + dy, z - (r - rr) * 0.1), (rr, rr * 0.42, rr * 1.1), seg=24)
            e.data.materials.append(mat("eye", col, rough, emit))
        for gx, gz, gr in ((0.3, 0.42, 0.26), (-0.28, -0.34, 0.12)):
            g = ball((x + r * gx, y - r * 0.56, z + r * gz), (r * gr, r * 0.1, r * gr), seg=12)
            g.data.materials.append(mat("glint", (1, 1, 1), 0.2, 2.5))
        cx, cz = s * 0.064, FZ - 0.022
        c = ball((cx, face_y(cx, cz) - 0.0005, cz), (0.012, 0.003, 0.008), seg=16)
        c.data.materials.append(mat("cheek", lin("e8738a"), 0.9))
    # pici pofa: fényes orr, mosoly, kilógó nyelv
    mz = FZ - 0.026
    m = ball((0, face_y(0, mz) + 0.012, mz), (0.03, 0.03, 0.02))
    m.data.materials.append(mat("muzzle", lin("4a4048"), 0.7))
    n = ball((0, face_y(0, mz) - 0.017, mz + 0.008), (0.0105, 0.007, 0.0075), seg=16)
    n.data.materials.append(mat("nose", lin("050507"), 0.08))
    tg = ball((0, face_y(0, mz) - 0.012, mz - 0.017), (0.0085, 0.005, 0.012), seg=16)
    tg.data.materials.append(mat("tongue", lin("ff7d95"), 0.4))
    # világító csillag a nyakában: innen a neve
    st = ball((0, -0.118, 0.205), (0.015, 0.008, 0.015), seg=16)
    st.data.materials.append(mat("glow", lin("ffe58a"), 0.3, 7))
    return "Lumi, a puli", body


def stage():
    scene = bpy.context.scene
    world = bpy.data.worlds.new("w")
    scene.world = world
    world.use_nodes = True
    bg = next(n for n in world.node_tree.nodes if n.type == "BACKGROUND")
    bg.inputs[0].default_value = (0.93, 0.94, 0.97, 1) if not os.environ.get("PULI") else (0.72, 0.8, 0.95, 1)
    bg.inputs[1].default_value = 0.6
    bpy.ops.mesh.primitive_plane_add(size=6)
    bpy.context.object.data.materials.append(mat("floor", lin("9aa3b5")))
    for loc, e, s in (((-1, -1.4, 1.5), 16, 0.9), ((1.3, -0.9, 0.8), 7, 0.9), ((0.4, 1.3, 1.2), 14, 0.5)):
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
    scene.render.resolution_x = scene.render.resolution_y = 700
    scene.render.resolution_percentage = 60 if os.environ.get("GYORS") else 100
    scene.view_settings.view_transform = "Standard"
    return cam


VIEWS = (("a", (-0.42, -1.15, 0.4)), ("b", (1.05, -0.62, 0.36)), ("c", (0, -1.2, 0.3)))
for i, make in ((5, puli),) if os.environ.get("PULI") else enumerate((pamacs, roka, nyuszi, cica), 1):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    cam = stage()
    name, _ = make()
    for k, pos in VIEWS[2:] if os.environ.get("GYORS") else VIEWS:
        cam.location = pos
        cam.rotation_euler = (Vector((0, 0, 0.25)) - cam.location).to_track_quat("-Z", "Y").to_euler()
        bpy.context.scene.render.filepath = os.path.join(OUT, f"{i}{k}.png")
        bpy.ops.render.render(write_still=True)
    print("VAZLAT", name)
