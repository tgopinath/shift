# Builds SHIFT's 10 disguise props as stylized low-poly models and exports them as one FBX.
# Run: Blender -b --factory-startup -P Blender/make_props.py -- <out.fbx> <out.blend>
#
# Conventions (read by Shift.Editor.ContentBuilder):
# - Every prop is built at the origin, base on the ground (z = 0), front facing -Y (Unity +Z).
# - Each part is a separate object named "<Prop>__<Material>", parented to nothing (flat FBX:
#   nested parenting with axis baking misplaces children). One object per material per prop.
# - Outer dimensions match the gameplay bounding boxes exactly (see SIZES).
import bpy, bmesh, sys, math
from mathutils import Vector, Matrix

argv = sys.argv[sys.argv.index("--") + 1:]
out_fbx, out_blend = argv[0], argv[1]
bpy.ops.wm.read_factory_settings(use_empty=True)

# Gameplay sizes (x width, y height, z depth in Unity) -> Blender (x, depth y, height z).
SIZES = {
    "Barrel": (0.7, 1.0, 0.7), "SmallBox": (0.5, 0.4, 0.5), "LargeBox": (1.0, 0.9, 1.0),
    "Chair": (0.5, 0.95, 0.5), "SmallTable": (0.9, 0.75, 0.6), "PlantPot": (0.6, 1.0, 0.6),
    "FruitBasket": (0.55, 0.45, 0.55), "Lantern": (0.32, 0.65, 0.32), "Crate": (0.8, 0.8, 0.8),
    "Vase": (0.4, 0.7, 0.4),
}

MATS = {}
def mat(name):
    if name not in MATS:
        m = bpy.data.materials.new(name)
        MATS[name] = m
    return MATS[name]

# ---------------------------------------------------------------- mesh helpers

class Part:
    """Collects geometry for one prop+material, then becomes one object."""
    def __init__(self, prop, material):
        self.name = f"{prop}__{material}"
        self.material = material
        self.bm = bmesh.new()

    def add(self, bm_src, matrix=Matrix()):
        me = bpy.data.meshes.new("tmp")
        bm_src.to_mesh(me)
        me.transform(matrix)
        self.bm.from_mesh(me)
        bpy.data.meshes.remove(me)
        bm_src.free()

    def finish(self, smooth=True, auto_smooth_angle=40):
        me = bpy.data.meshes.new(self.name)
        bmesh.ops.remove_doubles(self.bm, verts=self.bm.verts, dist=1e-5)
        self.bm.to_mesh(me)
        self.bm.free()
        for p in me.polygons:
            p.use_smooth = smooth
        ob = bpy.data.objects.new(self.name, me)
        bpy.context.collection.objects.link(ob)
        ob.data.materials.append(mat(self.material))
        if smooth:
            # Keep hard edges crisp: split normals above the angle (low-poly look, smooth curves).
            mod = ob.modifiers.new("EdgeSplit", 'EDGE_SPLIT')
            mod.split_angle = math.radians(auto_smooth_angle)
            bpy.context.view_layer.objects.active = ob
            bpy.ops.object.modifier_apply(modifier="EdgeSplit")
        return ob

def box(sx, sy, sz, center=(0, 0, 0), bevel=0.0, segments=2):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector((sx, sy, sz)), verts=bm.verts)
    if bevel > 0:
        bmesh.ops.bevel(bm, geom=list(bm.edges) + list(bm.verts), offset=min(bevel, min(sx, sy, sz) * 0.45),
                        segments=segments, affect='EDGES', profile=0.5)
    bmesh.ops.translate(bm, vec=Vector(center), verts=bm.verts)
    return bm

def lathe(profile, segments=16, center=(0, 0, 0), cap_bottom=True, cap_top=True):
    """Spin a (radius, z) profile around Z. Profile goes bottom -> top."""
    bm = bmesh.new()
    rings = []
    for r, z in profile:
        ring = []
        for i in range(segments):
            a = 2 * math.pi * i / segments
            ring.append(bm.verts.new((center[0] + r * math.cos(a), center[1] + r * math.sin(a), center[2] + z)))
        rings.append(ring)
    for k in range(len(rings) - 1):
        a, b = rings[k], rings[k + 1]
        for i in range(segments):
            j = (i + 1) % segments
            bm.faces.new((a[i], a[j], b[j], b[i]))
    if cap_bottom and profile[0][0] > 1e-4:
        bm.faces.new(list(reversed(rings[0])))
    if cap_top and profile[-1][0] > 1e-4:
        bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm

def ico(radius, center, subdiv=1, scale=(1, 1, 1)):
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=radius)
    bmesh.ops.scale(bm, vec=Vector(scale), verts=bm.verts)
    bmesh.ops.translate(bm, vec=Vector(center), verts=bm.verts)
    return bm

def uvsphere(radius, center, seg=10, rings=7, scale=(1, 1, 1)):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=seg, v_segments=rings, radius=radius)
    bmesh.ops.scale(bm, vec=Vector(scale), verts=bm.verts)
    bmesh.ops.translate(bm, vec=Vector(center), verts=bm.verts)
    return bm

def torus(major, minor, z, seg=20, minor_seg=6, center=(0, 0)):
    bm = bmesh.new()
    rings = []
    for i in range(seg):
        a = 2 * math.pi * i / seg
        ring = []
        for k in range(minor_seg):
            b = 2 * math.pi * k / minor_seg
            r = major + minor * math.cos(b)
            ring.append(bm.verts.new((center[0] + r * math.cos(a), center[1] + r * math.sin(a), z + minor * math.sin(b))))
        rings.append(ring)
    for i in range(seg):
        a, b = rings[i], rings[(i + 1) % seg]
        for k in range(minor_seg):
            m = (k + 1) % minor_seg
            bm.faces.new((a[k], b[k], b[m], a[m]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm

def rot_z(deg):
    return Matrix.Rotation(math.radians(deg), 4, 'Z')

def tilt(deg_x=0, deg_y=0, pivot=(0, 0, 0)):
    p = Matrix.Translation(Vector(pivot))
    return p @ Matrix.Rotation(math.radians(deg_x), 4, 'X') @ Matrix.Rotation(math.radians(deg_y), 4, 'Y') @ p.inverted()

# ---------------------------------------------------------------- props

def barrel():
    w, h, _ = SIZES["Barrel"]
    r = w / 2
    wood, metal, lid = Part("Barrel", "Wood"), Part("Barrel", "Metal"), Part("Barrel", "WoodDark")
    # Bulging stave body: narrower at the ends, widest in the middle.
    prof = [(r * 0.84, 0.0), (r * 0.93, h * 0.18), (r * 1.0, h * 0.5), (r * 0.93, h * 0.82), (r * 0.84, h)]
    body = lathe(prof, segments=18, cap_bottom=True, cap_top=False)
    wood.add(body)
    lid.add(lathe([(r * 0.8, h - 0.035), (r * 0.8, h - 0.035)], segments=18, cap_bottom=False, cap_top=True))
    lid.add(box(r * 1.2, 0.05, 0.012, center=(0, -0.09, h - 0.03)))
    lid.add(box(r * 1.1, 0.05, 0.012, center=(0, 0.06, h - 0.03)))
    for z, rr in ((0.12, 0.905), (0.88, 0.905)):
        metal.add(torus(r * rr, 0.018, h * z, seg=24, minor_seg=5))
    for p in (wood, metal, lid): p.finish()

def cardboard(prop, size, flap_angle=18):
    w, h, d = size
    card, tape = Part(prop, "Cardboard"), Part(prop, "Tape")
    card.add(box(w, d, h - 0.01, center=(0, 0, (h - 0.01) / 2), bevel=0.012, segments=1))
    # Two lids slightly open at the seam, so it reads as a box, not a cube.
    for side in (-1, 1):
        lidbm = box(w * 0.98, d / 2 - 0.004, 0.012, center=(0, side * d / 4, h - 0.006))
        card.add(lidbm)  # flat lids with a seam: reads as a box without poking outside its bounds
    tape.add(box(0.07 if w < 0.7 else 0.1, d - 0.004, 0.004, center=(0, 0, h - 0.002)))
    tape.add(box(0.07 if w < 0.7 else 0.1, 0.004, h * 0.35, center=(0, -d / 2 + 0.002, h - h * 0.175)))
    card.finish(smooth=False)
    tape.finish(smooth=False)

def chair():
    w, h, d = SIZES["Chair"]
    wood, dark = Part("Chair", "Wood"), Part("Chair", "WoodDark")
    seat_z = 0.46
    wood.add(box(w, d, 0.06, center=(0, 0, seat_z), bevel=0.015))
    for sx in (-1, 1):
        for sy in (-1, 1):
            leg = lathe([(0.026, 0.0), (0.03, seat_z - 0.03)], segments=8)
            dark.add(leg, Matrix.Translation((sx * (w / 2 - 0.05), sy * (d / 2 - 0.05), 0)))
    # Backrest: two posts, two curved slats.
    for sx in (-1, 1):
        dark.add(box(0.045, 0.045, h - seat_z, center=(sx * (w / 2 - 0.05), d / 2 - 0.04, seat_z + (h - seat_z) / 2), bevel=0.01))
    for z in (0.66, 0.84):
        wood.add(box(w - 0.06, 0.035, 0.09, center=(0, d / 2 - 0.04, z), bevel=0.01))
    dark.add(box(w - 0.1, 0.03, 0.03, center=(0, 0, 0.16), bevel=0.006))
    wood.finish(); dark.finish()

def table():
    w, h, d = SIZES["SmallTable"]
    wood, dark = Part("SmallTable", "Wood"), Part("SmallTable", "WoodDark")
    wood.add(box(w, d, 0.055, center=(0, 0, h - 0.0275), bevel=0.02))
    dark.add(box(w - 0.08, d - 0.08, 0.06, center=(0, 0, h - 0.085)))
    for sx in (-1, 1):
        for sy in (-1, 1):
            leg = lathe([(0.022, 0.0), (0.034, h - 0.11)], segments=8)
            dark.add(leg, Matrix.Translation((sx * (w / 2 - 0.07), sy * (d / 2 - 0.07), 0)))
    dark.add(box(w - 0.16, 0.03, 0.03, center=(0, 0, 0.18)))
    wood.finish(); dark.finish()

def plant():
    w, h, _ = SIZES["PlantPot"]
    clay, soil, leaf = Part("PlantPot", "Clay"), Part("PlantPot", "Soil"), Part("PlantPot", "Leaf")
    pr = 0.215
    clay.add(lathe([(pr * 0.72, 0.0), (pr * 0.95, 0.36), (pr * 1.06, 0.37), (pr * 1.06, 0.45), (pr * 0.95, 0.45)], segments=14, cap_top=False))
    soil.add(lathe([(pr * 0.94, 0.42), (pr * 0.94, 0.42)], segments=14, cap_bottom=False))
    # Foliage: a cluster of chunky leaf blobs filling the top 0.55 m up to the full height.
    blobs = [((0, 0, 0.72), 0.2, (1.0, 1.0, 1.1)), ((0.13, 0.04, 0.63), 0.14, (1, 1, 0.9)), ((-0.12, -0.06, 0.62), 0.14, (1, 1, 0.9)),
             ((0.02, -0.14, 0.66), 0.13, (1, 1, 1)), ((-0.04, 0.13, 0.68), 0.13, (1, 1, 1)), ((0.0, 0.0, 0.88), 0.12, (1, 1, 1))]
    for c, rad, sc in blobs:
        leaf.add(ico(rad, c, subdiv=1, scale=sc))
    clay.finish(); soil.finish(); leaf.finish(smooth=False)

def basket():
    w, h, _ = SIZES["FruitBasket"]
    r = w / 2
    wicker = Part("FruitBasket", "Wicker")
    wicker.add(lathe([(r * 0.7, 0.0), (r * 0.95, 0.24), (r * 1.0, 0.25), (r * 1.0, 0.28), (r * 0.9, 0.28)], segments=16, cap_top=False))
    wicker.add(torus(r * 0.92, 0.02, 0.27, seg=20, minor_seg=5))
    wicker.add(torus(r * 0.82, 0.014, 0.1, seg=20, minor_seg=4))
    wicker.finish(smooth=False)
    fruit = {"Orange": Part("FruitBasket", "Orange"), "Apple": Part("FruitBasket", "Apple"), "Lime": Part("FruitBasket", "Lime")}
    placed = [("Orange", (0.0, 0.0, 0.36), 0.085), ("Apple", (0.12, 0.05, 0.31), 0.075), ("Lime", (-0.11, 0.07, 0.31), 0.065),
              ("Orange", (-0.06, -0.12, 0.31), 0.08), ("Apple", (0.08, -0.11, 0.3), 0.07), ("Lime", (0.02, 0.13, 0.3), 0.06),
              ("Orange", (0.04, 0.03, 0.36), 0.07)]
    for kind, c, rad in placed:
        fruit[kind].add(uvsphere(rad, c, seg=10, rings=7))
    for p in fruit.values(): p.finish()

def lantern():
    w, h, _ = SIZES["Lantern"]
    metal, glow = Part("Lantern", "Metal"), Part("Lantern", "LanternGlow")
    metal.add(lathe([(0.16, 0.0), (0.16, 0.05), (0.12, 0.07)], segments=6, cap_top=True))
    glow.add(lathe([(0.105, 0.07), (0.115, 0.28), (0.105, 0.47)], segments=6))
    for i in range(6):
        a = math.radians(30 + 60 * i)
        metal.add(box(0.018, 0.018, 0.42, center=(math.cos(a) * 0.117, math.sin(a) * 0.117, 0.28)))
    metal.add(lathe([(0.15, 0.47), (0.15, 0.5), (0.05, 0.57), (0.02, 0.58)], segments=6))
    metal.add(torus(0.04, 0.009, 0.6, seg=12, minor_seg=4), tilt(deg_x=90, pivot=(0, 0, 0.6)))
    metal.finish(smooth=False); glow.finish(smooth=False)

def crate():
    s = SIZES["Crate"][0]
    wood, dark = Part("Crate", "Wood"), Part("Crate", "WoodDark")
    dark.add(box(s * 0.94, s * 0.94, s * 0.94, center=(0, 0, s / 2)))  # inner core, seen between slats
    # Corner posts and edge rails.
    t = 0.07
    for sx in (-1, 1):
        for sy in (-1, 1):
            wood.add(box(t, t, s, center=(sx * (s - t) / 2, sy * (s - t) / 2, s / 2), bevel=0.01, segments=1))
    for z in (t / 2, s - t / 2):
        for sy in (-1, 1):
            wood.add(box(s, t, t, center=(0, sy * (s - t) / 2, z), bevel=0.01, segments=1))
        for sx in (-1, 1):
            wood.add(box(t, s, t, center=(sx * (s - t) / 2, 0, z), bevel=0.01, segments=1))
    # Two slats per side with gaps, plus a diagonal brace on the front and back.
    for z in (s * 0.36, s * 0.64):
        for sy in (-1, 1):
            wood.add(box(s - 2 * t, 0.03, 0.1, center=(0, sy * (s / 2 - 0.015), z), bevel=0.006, segments=1))
        for sx in (-1, 1):
            wood.add(box(0.03, s - 2 * t, 0.1, center=(sx * (s / 2 - 0.015), 0, z), bevel=0.006, segments=1))
    diag = math.degrees(math.atan2(s - 2 * t, s - 2 * t))
    for sy in (-1, 1):
        brace = box((s - 2 * t) * 1.38, 0.025, 0.07, center=(0, 0, 0))
        wood.add(brace, Matrix.Translation((0, sy * (s / 2 - 0.0125), s / 2)) @ Matrix.Rotation(math.radians(diag), 4, 'Y'))
    wood.finish(smooth=False); dark.finish(smooth=False)

def vase():
    w, h, _ = SIZES["Vase"]
    r = w / 2
    ceramic, gold = Part("Vase", "Ceramic"), Part("Vase", "Gold")
    prof = [(r * 0.45, 0.0), (r * 0.8, 0.06), (r * 1.0, 0.2), (r * 0.9, 0.36), (r * 0.45, 0.5), (r * 0.36, 0.58), (r * 0.48, 0.66), (r * 0.6, h)]
    ceramic.add(lathe(prof, segments=16, cap_top=False))
    gold.add(torus(r * 0.94, 0.012, 0.2, seg=20, minor_seg=4))
    gold.add(torus(r * 0.6, 0.012, h - 0.014, seg=16, minor_seg=4))
    ceramic.finish(); gold.finish()

barrel()
cardboard("SmallBox", SIZES["SmallBox"])
cardboard("LargeBox", SIZES["LargeBox"])
chair()
table()
plant()
basket()
lantern()
crate()
vase()

# Rotate so Blender front (-Y) becomes Unity +Z after the FBX axis conversion (same as the character).
bpy.ops.wm.save_as_mainfile(filepath=out_blend)
bpy.ops.object.select_all(action='SELECT')
bpy.ops.export_scene.fbx(filepath=out_fbx, use_selection=True, apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS',
                         axis_forward='-Z', axis_up='Y', bake_space_transform=True, object_types={'MESH'},
                         use_mesh_modifiers=True, mesh_smooth_type='FACE', add_leaf_bones=False, bake_anim=False)

report = {}
for ob in bpy.data.objects:
    prop = ob.name.split("__")[0]
    xs = [v.co.x for v in ob.data.vertices]; ys = [v.co.y for v in ob.data.vertices]; zs = [v.co.z for v in ob.data.vertices]
    b = report.setdefault(prop, [1e9, -1e9, 1e9, -1e9, 1e9, -1e9, 0])
    b[0] = min(b[0], min(xs)); b[1] = max(b[1], max(xs)); b[2] = min(b[2], min(ys)); b[3] = max(b[3], max(ys))
    b[4] = min(b[4], min(zs)); b[5] = max(b[5], max(zs)); b[6] += len(ob.data.polygons)
for prop, b in sorted(report.items()):
    print(f"[SHIFT] {prop}: {b[1]-b[0]:.3f} x {b[5]-b[4]:.3f}h x {b[3]-b[2]:.3f}  (z {b[4]:.3f}..{b[5]:.3f}), {b[6]} faces")
print(f"[SHIFT] props exported: {out_fbx}")
