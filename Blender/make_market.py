# Builds the Night Bazaar's market stall and street lamp post and exports them as one FBX.
# Run: Blender -b --factory-startup -P Blender/make_market.py -- <out.fbx> <out.blend>
#
# Conventions (read by Shift.Editor.ContentBuilder), same as make_props.py:
# - Built at the origin, ground at z = 0, the side that faces the street is -Y (Unity +Z).
# - One flat object per material: "<Model>__<Material>". The canopy's stripes use two
#   materials, "Canopy" (tinted per stall in Unity) and "CanopyStripe".
# - Stall footprint matches the gameplay colliders: counter 3.0 long (x) × 1.2 deep (y) × 1.0 high,
#   posts at x ±1.4, y ±0.75, canopy about 3.4 × 2.2 at 2.45–2.9 m.
import bpy, bmesh, sys, math
from mathutils import Vector, Matrix

argv = sys.argv[sys.argv.index("--") + 1:]
out_fbx, out_blend = argv[0], argv[1]
bpy.ops.wm.read_factory_settings(use_empty=True)

MATS = {}
def mat(name):
    if name not in MATS:
        MATS[name] = bpy.data.materials.new(name)
    return MATS[name]

class Part:
    def __init__(self, model, material):
        self.name = f"{model}__{material}"
        self.material = material
        self.bm = bmesh.new()

    def add(self, src, matrix=Matrix()):
        me = bpy.data.meshes.new("tmp")
        src.to_mesh(me)
        me.transform(matrix)
        self.bm.from_mesh(me)
        bpy.data.meshes.remove(me)
        src.free()

    def finish(self, smooth=False, split_angle=35):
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
            mod = ob.modifiers.new("EdgeSplit", 'EDGE_SPLIT')
            mod.split_angle = math.radians(split_angle)
            bpy.context.view_layer.objects.active = ob
            bpy.ops.object.modifier_apply(modifier="EdgeSplit")
        return ob

def box(sx, sy, sz, center=(0, 0, 0), bevel=0.0):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector((sx, sy, sz)), verts=bm.verts)
    if bevel > 0:
        bmesh.ops.bevel(bm, geom=list(bm.edges) + list(bm.verts), offset=min(bevel, min(sx, sy, sz) * 0.45),
                        segments=1, affect='EDGES', profile=0.5)
    bmesh.ops.translate(bm, vec=Vector(center), verts=bm.verts)
    return bm

def lathe(profile, segments=8, cap_bottom=True, cap_top=True, center=(0, 0, 0)):
    bm = bmesh.new()
    rings = []
    for r, z in profile:
        rings.append([bm.verts.new((center[0] + r * math.cos(2 * math.pi * i / segments + math.pi / segments),
                                    center[1] + r * math.sin(2 * math.pi * i / segments + math.pi / segments),
                                    center[2] + z)) for i in range(segments)])
    for k in range(len(rings) - 1):
        a, b = rings[k], rings[k + 1]
        for i in range(segments):
            j = (i + 1) % segments
            bm.faces.new((a[i], a[j], b[j], b[i]))
    if cap_bottom and profile[0][0] > 1e-4: bm.faces.new(list(reversed(rings[0])))
    if cap_top and profile[-1][0] > 1e-4: bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm

def uvsphere(radius, center, seg=10, rings=7, scale=(1, 1, 1)):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=seg, v_segments=rings, radius=radius)
    bmesh.ops.scale(bm, vec=Vector(scale), verts=bm.verts)
    bmesh.ops.translate(bm, vec=Vector(center), verts=bm.verts)
    return bm

def quad_strip(x0, x1, y0, y1, z_of_y, sag, thickness, steps=4):
    """A sloped, slightly sagging cloth panel from (x0..x1) × (y0..y1), with thickness."""
    bm = bmesh.new()
    top, bot = [], []
    for i in range(steps + 1):
        t = i / steps
        y = y0 + (y1 - y0) * t
        z = z_of_y(y) - sag * math.sin(math.pi * t)
        top.append((bm.verts.new((x0, y, z)), bm.verts.new((x1, y, z))))
        bot.append((bm.verts.new((x0, y, z - thickness)), bm.verts.new((x1, y, z - thickness))))
    for i in range(steps):
        (a0, a1), (b0, b1) = top[i], top[i + 1]
        bm.faces.new((a0, a1, b1, b0))
        (c0, c1), (d0, d1) = bot[i], bot[i + 1]
        bm.faces.new((d0, d1, c1, c0))
        bm.faces.new((a0, b0, d0, c0))
        bm.faces.new((b1, a1, c1, d1))
    bm.faces.new((top[0][0], bot[0][0], bot[0][1], top[0][1]))
    bm.faces.new((top[-1][1], bot[-1][1], bot[-1][0], top[-1][0]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm

# ---------------------------------------------------------------- market stall

def stall():
    wood, dark, canopy, stripe = (Part("Stall", m) for m in ("Wood", "WoodDark", "Canopy", "CanopyStripe"))
    L, D, H = 3.0, 1.2, 1.0
    # Counter: frame, vertical front planks, side panels, overhanging top board.
    dark.add(box(L - 0.04, D - 0.1, 0.08, center=(0, 0, 0.04)))                       # plinth
    for x in (-L / 2 + 0.06, L / 2 - 0.06):
        for y in (-D / 2 + 0.06, D / 2 - 0.06):
            dark.add(box(0.1, 0.1, H - 0.06, center=(x, y, (H - 0.06) / 2), bevel=0.01))
    n = 11
    pw = (L - 0.06) / n
    for i in range(n):
        x = -L / 2 + 0.03 + pw * (i + 0.5)
        wood.add(box(pw - 0.012, 0.035, H - 0.14, center=(x, -D / 2 + 0.02, 0.08 + (H - 0.14) / 2), bevel=0.006))
    for x in (-L / 2 + 0.02, L / 2 - 0.02):
        wood.add(box(0.035, D - 0.08, H - 0.14, center=(x, 0, 0.08 + (H - 0.14) / 2)))
    wood.add(box(L + 0.06, D + 0.04, 0.06, center=(0, -0.02, H - 0.03), bevel=0.015))  # top board
    dark.add(box(L - 0.1, 0.05, 0.08, center=(0, -D / 2 + 0.01, H - 0.12)))            # rail under the lip

    # Posts: back ones taller, so the awning slopes down toward the street.
    front_h, back_h = 2.42, 2.78
    for x in (-1.4, 1.4):
        dark.add(lathe([(0.065, 0.0), (0.055, front_h)], segments=6), Matrix.Translation((x, -0.75, 0)))
        dark.add(lathe([(0.065, 0.0), (0.055, back_h)], segments=6), Matrix.Translation((x, 0.75, 0)))
        dark.add(box(0.07, 1.5, 0.07, center=(x, 0, front_h - 0.12)))                   # side rail
    # Striped awning (alternating canopy colour and white), sagging between the rails,
    # with a scalloped valance hanging at the front.
    y_front, y_back = -1.1, 1.1
    def z_of_y(y):
        t = (y - y_front) / (y_back - y_front)
        return front_h + 0.05 + (back_h - front_h + 0.04) * t
    stripes = 8
    x0 = -1.7
    sw = 3.4 / stripes
    for i in range(stripes):
        part = canopy if i % 2 == 0 else stripe
        part.add(quad_strip(x0 + i * sw, x0 + (i + 1) * sw, y_front, y_back, z_of_y, 0.06, 0.03))
        # Valance flap: a rounded tab under each stripe.
        tab = bmesh.new()
        cx = x0 + (i + 0.5) * sw
        zt = z_of_y(y_front) - 0.03
        pts = [(cx - sw / 2, zt)]
        for k in range(7):
            a = math.pi + math.pi * k / 6
            pts.append((cx + math.cos(a) * sw / 2, zt - 0.06 + math.sin(a) * 0.18))
        pts.append((cx + sw / 2, zt))
        front = [tab.verts.new((x, y_front - 0.005, z)) for x, z in pts]
        back = [tab.verts.new((x, y_front + 0.015, z)) for x, z in pts]
        tab.faces.new(front)
        tab.faces.new(list(reversed(back)))
        for k in range(len(pts) - 1):
            tab.faces.new((front[k], back[k], back[k + 1], front[k + 1]))
        bmesh.ops.recalc_face_normals(tab, faces=tab.faces)
        part.add(tab)

    # Goods on the counter: two produce crates and a sack.
    for cx, fruit in ((-0.8, "Orange"), (0.55, "Apple")):
        dark.add(box(0.5, 0.36, 0.14, center=(cx, -0.08, H + 0.07), bevel=0.01))
        p = Part("Stall", fruit) if fruit not in GOODS else GOODS[fruit]
        GOODS[fruit] = p
        for gx in range(4):
            for gy in range(3):
                p.add(uvsphere(0.055, (cx - 0.17 + gx * 0.113, -0.2 + gy * 0.12, H + 0.17), seg=6, rings=4))
    sack = Part("Stall", "Sack")
    sack.add(lathe([(0.12, 0.0), (0.17, 0.12), (0.15, 0.3), (0.06, 0.36), (0.08, 0.42)], segments=8), Matrix.Translation((1.15, 0.15, H)))
    sack.finish(smooth=True)
    for p in (wood, dark, canopy, stripe): p.finish()
    for p in GOODS.values(): p.finish(smooth=True)

GOODS = {}

# ---------------------------------------------------------------- lamp post

def lamp_post():
    iron, glow = Part("LampPost", "Iron"), Part("LampPost", "LanternGlow")
    iron.add(lathe([(0.16, 0.0), (0.16, 0.08), (0.11, 0.12), (0.09, 0.32), (0.07, 0.36)], segments=8))   # base
    iron.add(lathe([(0.055, 0.36), (0.04, 2.9)], segments=8, cap_bottom=False))                          # tapered post
    iron.add(lathe([(0.07, 2.88), (0.09, 2.95), (0.06, 3.0)], segments=8))                               # collar
    iron.add(lathe([(0.08, 3.0), (0.16, 3.04), (0.16, 3.06)], segments=8))                               # cup under the globe
    glow.add(uvsphere(0.2, (0, 0, 3.25), seg=12, rings=8))                                                # glass globe
    iron.add(lathe([(0.12, 3.42), (0.05, 3.5), (0.015, 3.58)], segments=8))                              # cap + finial
    for k in range(4):                                                                                   # cage ribs
        a = math.radians(45 + 90 * k)
        rib = bmesh.new()
        pts = [(0.15 * math.cos(a), 0.15 * math.sin(a), 3.05)]
        for t in range(1, 6):
            ang = math.pi * t / 6
            pts.append((0.205 * math.sin(ang) * math.cos(a), 0.205 * math.sin(ang) * math.sin(a), 3.25 - 0.205 * math.cos(ang)))
        for i in range(len(pts) - 1):
            p0, p1 = Vector(pts[i]), Vector(pts[i + 1])
            mid, d = (p0 + p1) / 2, (p1 - p0)
            seg = box(0.012, 0.012, d.length, center=(0, 0, 0))
            rot = d.to_track_quat('Z', 'Y').to_matrix().to_4x4()
            iron.add(seg, Matrix.Translation(mid) @ rot)
    iron.finish(smooth=True, split_angle=45)
    glow.finish(smooth=True)

stall()
lamp_post()

bpy.ops.wm.save_as_mainfile(filepath=out_blend)
bpy.ops.object.select_all(action='SELECT')
bpy.ops.export_scene.fbx(filepath=out_fbx, use_selection=True, apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS',
                         axis_forward='-Z', axis_up='Y', bake_space_transform=True, object_types={'MESH'},
                         use_mesh_modifiers=True, mesh_smooth_type='FACE', add_leaf_bones=False, bake_anim=False)
for model in ("Stall", "LampPost"):
    obs = [o for o in bpy.data.objects if o.name.startswith(model + "__")]
    vs = [v.co for o in obs for v in o.data.vertices]
    faces = sum(len(o.data.polygons) for o in obs)
    print(f"[SHIFT] {model}: {max(v.x for v in vs) - min(v.x for v in vs):.2f} x {max(v.y for v in vs) - min(v.y for v in vs):.2f} x "
          f"{max(v.z for v in vs):.2f}h, {faces} faces, parts {[o.name.split('__')[1] for o in obs]}")
print(f"[SHIFT] market models exported: {out_fbx}")
