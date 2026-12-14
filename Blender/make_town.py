# Builds the Night Bazaar's buildings: a shop, a tileable wall section, the escape gate and its bars.
# Run: Blender -b --factory-startup -P Blender/make_town.py -- <out.fbx> <out.blend>
#
# Conventions (read by Shift.Editor.ContentBuilder), as in make_props.py / make_market.py:
# - Built at the origin, ground at z = 0, the side that faces the market is -Y (Unity +Z).
# - One flat object per material: "<Model>__<Material>".
# - Footprints match the gameplay colliders:
#     Shop      6.0 wide (x) × 9.0 deep (y), walls 3.2 high (roof rises above, no collider needed)
#     Wall      one 4.0 m section: 4.0 long (x) × 0.6 thick (y) × 3.4 high, decorated on both faces,
#               scaled in Unity to fit each wall's length, thickness and height
#     Gate      pillars at x ±2.8 (0.8 square), arch over a 4.8 m opening, 0.9 deep
#     GateBars  4.8 wide × 3.2 high, toggled with the gate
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

    def finish(self):
        me = bpy.data.meshes.new(self.name)
        bmesh.ops.remove_doubles(self.bm, verts=self.bm.verts, dist=1e-5)
        self.bm.to_mesh(me)
        self.bm.free()
        ob = bpy.data.objects.new(self.name, me)
        bpy.context.collection.objects.link(ob)
        ob.data.materials.append(mat(self.material))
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

def prism(points_xz, y0, y1):
    """Extrude a polygon given in the XZ plane between y0 and y1 (for gables and arches)."""
    bm = bmesh.new()
    f = [bm.verts.new((x, y0, z)) for x, z in points_xz]
    b = [bm.verts.new((x, y1, z)) for x, z in points_xz]
    bm.faces.new(f)
    bm.faces.new(list(reversed(b)))
    n = len(points_xz)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((f[i], f[j], b[j], b[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm

def uvsphere(radius, center, seg=10, rings=7):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=seg, v_segments=rings, radius=radius)
    bmesh.ops.translate(bm, vec=Vector(center), verts=bm.verts)
    return bm

# ---------------------------------------------------------------- shop

def shop():
    W, D, H = 6.0, 9.0, 3.2
    plaster, stone, timber, roof, door, window = (Part("Shop", m) for m in ("Plaster", "Stone", "Timber", "RoofTile", "Door", "Window"))
    stone.add(box(W, D, 0.35, center=(0, 0, 0.175)))                                   # plinth
    plaster.add(box(W - 0.1, D - 0.1, H - 0.35, center=(0, 0, 0.35 + (H - 0.35) / 2)))  # walls
    # Timber frame: corner posts, mid and top beams, braces on the street face.
    for x in (-W / 2, W / 2):
        for y in (-D / 2, D / 2):
            timber.add(box(0.2, 0.2, H, center=(x * 0.985, y * 0.99, H / 2)))
    for z in (1.6, H - 0.1):
        timber.add(box(W, 0.14, 0.16, center=(0, -D / 2 + 0.02, z)))
        timber.add(box(W, 0.14, 0.16, center=(0, D / 2 - 0.02, z)))
        timber.add(box(0.14, D, 0.16, center=(-W / 2 + 0.02, 0, z)))
        timber.add(box(0.14, D, 0.16, center=(W / 2 - 0.02, 0, z)))
    for x in (-W / 2 + 0.6, W / 2 - 0.6):
        brace = box(0.12, 0.1, 1.9, center=(0, 0, 0))
        timber.add(brace, Matrix.Translation((x, -D / 2 - 0.01, 2.4)) @ Matrix.Rotation(math.radians(30 if x < 0 else -30), 4, 'Y'))
    # Street face: a plank door on the left, a shuttered window on the right; the sign sits between.
    door.add(box(1.1, 0.08, 2.1, center=(-1.6, -D / 2 - 0.04, 0.35 + 1.05), bevel=0.02))
    timber.add(box(1.35, 0.12, 0.14, center=(-1.6, -D / 2 - 0.03, 2.52)))
    stone.add(box(1.4, 0.4, 0.12, center=(-1.6, -D / 2 - 0.15, 0.06)))                  # door step
    window.add(box(1.2, 0.06, 0.9, center=(1.6, -D / 2 - 0.02, 1.55)))
    for sx in (-1, 1):
        timber.add(box(0.55, 0.06, 1.0, center=(1.6 + sx * 0.92, -D / 2 - 0.05, 1.55), bevel=0.015))  # shutters
    timber.add(box(1.5, 0.22, 0.08, center=(1.6, -D / 2 - 0.1, 1.04)))                  # sill
    # A side window on each long wall.
    for x in (-W / 2 - 0.02, W / 2 + 0.02):
        for y in (-1.8, 1.8):
            window.add(box(0.06, 1.0, 0.8, center=(x, y, 1.75)))
            timber.add(box(0.1, 1.2, 0.1, center=(x * 1.005, y, 1.3)))
    # Gable roof: ridge runs front-to-back, eaves overhang; tile courses as stepped strips.
    eave, ridge, over = H, H + 1.3, 0.35
    half = W / 2 + over
    courses = 6
    for side in (-1, 1):
        for k in range(courses):
            t0, t1 = k / courses, (k + 1) / courses
            x0 = side * half * (1 - t0)
            x1 = side * half * (1 - t1)
            z0 = eave + (ridge - eave) * t0
            z1 = eave + (ridge - eave) * t1
            slab = prism([(x0, z0 - 0.02), (x1, z1 - 0.02), (x1, z1 + 0.09), (x0, z0 + 0.06)], -D / 2 - over, D / 2 + over)
            roof.add(slab)
    roof.add(box(0.22, D + 2 * over + 0.05, 0.16, center=(0, 0, ridge + 0.05), bevel=0.03))   # ridge cap
    for y in (-D / 2, D / 2):                                                               # gables
        plaster.add(prism([(-W / 2 + 0.05, eave), (W / 2 - 0.05, eave), (0, ridge - 0.05)], y - 0.04, y + 0.04))
        timber.add(box(0.12, 0.12, ridge - eave, center=(0, y * 1.005, (eave + ridge) / 2)))
    stone.add(box(0.6, 0.6, 1.4, center=(1.3, D / 2 - 1.2, ridge - 0.2)))                   # chimney
    stone.add(box(0.72, 0.72, 0.12, center=(1.3, D / 2 - 1.2, ridge + 0.55)))
    for p in (plaster, stone, timber, roof, door, window): p.finish()

# ---------------------------------------------------------------- wall section

def wall():
    L, T, H = 4.0, 0.6, 3.4
    stone, plaster, coping, timber = (Part("Wall", m) for m in ("Stone", "Plaster", "Coping", "Timber"))
    stone.add(box(L, T + 0.08, 0.55, center=(0, 0, 0.275)))                            # base course
    plaster.add(box(L, T - 0.04, H - 0.75, center=(0, 0, 0.55 + (H - 0.75) / 2)))
    for x in (-L / 2 + 0.09, L / 2 - 0.09):                                           # half pilasters: adjoining sections make a full one
        stone.add(box(0.18, T + 0.1, H - 0.2, center=(x, 0, (H - 0.2) / 2)))
    coping.add(box(L, T + 0.14, 0.2, center=(0, 0, H - 0.1), bevel=0.03))
    for y in (-T / 2 + 0.005, T / 2 - 0.005):                                         # timber band on both faces
        timber.add(box(L - 0.36, 0.06, 0.12, center=(0, y + (0.02 if y > 0 else -0.02), 2.3)))
        # Recessed panel suggestion: a lighter frame of stone blocks along the base course.
        for k in range(4):
            stone.add(box(0.5, 0.05, 0.22, center=(-1.35 + k * 0.9, y + (0.04 if y > 0 else -0.04), 0.4), bevel=0.02))
    for p in (stone, plaster, coping, timber): p.finish()

# ---------------------------------------------------------------- escape gate and bars

def gate():
    stone, trim, iron, glow = (Part("Gate", m) for m in ("Stone", "GateTrim", "Iron", "LanternGlow"))
    for x in (-2.8, 2.8):
        stone.add(box(1.0, 1.0, 0.4, center=(x, 0, 0.2), bevel=0.03))                # base
        stone.add(box(0.8, 0.8, 3.6, center=(x, 0, 2.2), bevel=0.04))                # shaft
        trim.add(box(0.95, 0.95, 0.18, center=(x, 0, 4.06), bevel=0.03))             # capital
        stone.add(box(0.6, 0.6, 0.3, center=(x, 0, 4.3), bevel=0.04))
        trim.add(uvsphere(0.18, (x, 0, 4.6), seg=10, rings=6))                       # finial ball
        # Wall lantern on the market face.
        iron.add(box(0.06, 0.4, 0.06, center=(x, -0.6, 3.1)))
        iron.add(box(0.26, 0.26, 0.05, center=(x, -0.8, 2.92)))
        glow.add(box(0.2, 0.2, 0.3, center=(x, -0.8, 2.75)))
        iron.add(box(0.26, 0.26, 0.05, center=(x, -0.8, 2.58)))
    # Segmental arch spanning the opening (inner 4.8 m), with voussoirs and a keystone.
    r_in, r_out = 2.75, 3.25
    cz = 3.2 - 1.0
    blocks = 9
    a0, a1 = math.radians(29), math.radians(151)
    for k in range(blocks):
        t0 = a0 + (a1 - a0) * k / blocks
        t1 = a0 + (a1 - a0) * (k + 1) / blocks
        pts = [(r_in * math.cos(t0), cz + r_in * math.sin(t0)), (r_out * math.cos(t0), cz + r_out * math.sin(t0)),
               (r_out * math.cos(t1), cz + r_out * math.sin(t1)), (r_in * math.cos(t1), cz + r_in * math.sin(t1))]
        part = trim if k == blocks // 2 else stone
        part.add(prism(pts, -0.42 if k == blocks // 2 else -0.4, 0.4))
    stone.add(box(6.4, 0.9, 0.35, center=(0, 0, 3.0)))                                 # lintel band between pillars
    for p in (stone, trim, iron, glow): p.finish()

def gate_bars():
    iron = Part("GateBars", "Iron")
    W, H = 4.8, 3.2
    n = 17
    for i in range(n):
        x = -W / 2 + 0.12 + (W - 0.24) * i / (n - 1)
        iron.add(box(0.045, 0.045, H - 0.1, center=(x, 0, (H - 0.1) / 2)))
        tip = bmesh.new()
        bmesh.ops.create_cone(tip, cap_ends=True, segments=4, radius1=0.05, radius2=0.0, depth=0.16)
        bmesh.ops.translate(tip, vec=Vector((x, 0, H - 0.02)), verts=tip.verts)
        iron.add(tip)
    for z in (0.25, 1.6, 2.85):
        iron.add(box(W, 0.06, 0.07, center=(0, 0, z)))
    for x in (-1.2, 1.2):                                                             # scrolls suggested by rings
        ring = bmesh.new()
        bmesh.ops.create_circle(ring, cap_ends=False, segments=12, radius=0.28)
        bmesh.ops.rotate(ring, verts=ring.verts, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90), 3, 'X'))
        bmesh.ops.translate(ring, vec=Vector((x, 0, 2.22)), verts=ring.verts)
        geom = bmesh.ops.extrude_edge_only(ring, edges=list(ring.edges))
        verts = [e for e in geom["geom"] if isinstance(e, bmesh.types.BMVert)]
        bmesh.ops.scale(ring, vec=Vector((0.82, 1, 0.82)), verts=verts, space=Matrix.Translation((-x, 0, -2.22)))
        iron.add(ring)
    iron.finish()

shop()
wall()
gate()
gate_bars()

bpy.ops.wm.save_as_mainfile(filepath=out_blend)
bpy.ops.object.select_all(action='SELECT')
bpy.ops.export_scene.fbx(filepath=out_fbx, use_selection=True, apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS',
                         axis_forward='-Z', axis_up='Y', bake_space_transform=True, object_types={'MESH'},
                         use_mesh_modifiers=True, mesh_smooth_type='FACE', add_leaf_bones=False, bake_anim=False)
for model in ("Shop", "Wall", "Gate", "GateBars"):
    obs = [o for o in bpy.data.objects if o.name.startswith(model + "__")]
    vs = [v.co for o in obs for v in o.data.vertices]
    print(f"[SHIFT] {model}: {max(v.x for v in vs) - min(v.x for v in vs):.2f} x {max(v.y for v in vs) - min(v.y for v in vs):.2f} x "
          f"{max(v.z for v in vs):.2f}h, {sum(len(o.data.polygons) for o in obs)} faces, parts {[o.name.split('__')[1] for o in obs]}")
print(f"[SHIFT] town models exported: {out_fbx}")
