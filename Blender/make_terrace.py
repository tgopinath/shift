# Builds the Night Bazaar's rooftop terrace, its ramp and the storage room roof; exports one FBX.
# Run: Blender -b --factory-startup -P Blender/make_terrace.py -- <out.fbx> <out.blend>
#
# Unlike the other scripts, these are modelled in MAP axes (Blender x = east, y = north, z = up)
# and placed in Unity with a 180° turn, which cancels the FBX axis conversion. Footprints match
# the gameplay colliders exactly:
#   Terrace    8.7 (x) × 7.7 (y) × 2.4 high, centred on its collider; railing on the east edge and the
#              north edge except the ramp gap (local x +1.15 … +3.55)
#   Ramp       2.4 wide × 6.66 long × 0.25 thick, centred (placed with the collider's tilt)
#   FlatRoof   10.9 (x) × 13.0 (y), slab 0.2 thick centred at its collider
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
    bm = bmesh.new()
    f = [bm.verts.new((x, y0, z)) for x, z in points_xz]
    b = [bm.verts.new((x, y1, z)) for x, z in points_xz]
    bm.faces.new(f)
    bm.faces.new(list(reversed(b)))
    for i in range(len(points_xz)):
        j = (i + 1) % len(points_xz)
        bm.faces.new((f[i], f[j], b[j], b[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm

# ---------------------------------------------------------------- terrace (local origin = collider centre at ground level)

def terrace():
    W, D, H = 8.7, 7.7, 2.4
    stone, band, coping, deck, dark, glow = (Part("Terrace", m) for m in ("Stone", "Coping", "CopingTop", "Wood", "WoodDark", "LanternGlow"))
    stone.add(box(W - 0.1, D - 0.1, H - 0.15, center=(0, 0, (H - 0.15) / 2)))                       # body
    for z in (0.15, 0.85, 1.55):                                                                     # course bands
        band.add(box(W, D, 0.08, center=(0, 0, z)))
    # Buttress piers: corners and mid-sides, slightly proud of the wall.
    piers = [(-W / 2, -D / 2), (W / 2, -D / 2), (-W / 2, D / 2), (W / 2, D / 2), (0, -D / 2), (-W / 2, 0)]
    def inset(v, half):
        # Pier outer faces sit only 6 cm proud of the wall, so players can't walk into unseen stone.
        return 0.0 if v == 0 else v - math.copysign(0.275 - 0.06, v)
    for x, y in piers:
        cx, cy = inset(x, W / 2), inset(y, D / 2)
        stone.add(box(0.55, 0.55, H - 0.1, center=(cx, cy, (H - 0.1) / 2), bevel=0.03))
        band.add(box(0.6, 0.6, 0.12, center=(cx, cy, H - 0.16), bevel=0.02))
    coping.add(box(W + 0.08, D + 0.08, 0.12, center=(0, 0, H - 0.06), bevel=0.02))                  # coping ring (under the deck)
    # Plank deck on top, running east–west, with small gaps.
    n = 26
    pw = (D - 0.3) / n
    for i in range(n):
        y = -D / 2 + 0.15 + pw * (i + 0.5)
        deck.add(box(W - 0.3, pw - 0.02, 0.04, center=(0, y, H + 0.02)))
    # Railing: east edge (full) and north edge (two runs either side of the ramp gap).
    def rail_run(x0, y0, x1, y1):
        length = math.hypot(x1 - x0, y1 - y0)
        steps = max(1, round(length / 1.3))
        for k in range(steps + 1):
            t = k / steps
            dark.add(box(0.1, 0.1, 0.95, center=(x0 + (x1 - x0) * t, y0 + (y1 - y0) * t, H + 0.475), bevel=0.015))
        cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
        along_x = abs(x1 - x0) > abs(y1 - y0)
        for z, th in ((H + 0.92, 0.08), (H + 0.5, 0.05)):
            deck.add(box(length if along_x else 0.07, 0.07 if along_x else length, th, center=(cx, cy, z), bevel=0.01))
    e = W / 2 - 0.05
    nth = D / 2 - 0.05
    rail_run(e, -D / 2 + 0.05, e, nth)                 # east
    rail_run(-W / 2 + 0.05, nth, 1.15, nth)            # north, west of the ramp
    rail_run(3.55, nth, e, nth)                        # north, east of the ramp
    # Lanterns on the corner posts either side of the ramp, lighting the way up.
    for x in (1.15, 3.55):
        dark.add(box(0.2, 0.2, 0.04, center=(x, nth, H + 1.0)))
        glow.add(box(0.15, 0.15, 0.22, center=(x, nth, H + 1.13)))
        dark.add(box(0.2, 0.2, 0.04, center=(x, nth, H + 1.26)))
    for p in (stone, band, coping, deck, dark, glow): p.finish()

# ---------------------------------------------------------------- ramp (centred, along +y, flat; tilted in Unity)

def ramp():
    W, L, T = 2.4, 6.66, 0.25
    wood, dark = Part("Ramp", "Wood"), Part("Ramp", "WoodDark")
    for x in (-W / 2 + 0.08, W / 2 - 0.08):                                                          # stringers
        dark.add(box(0.16, L, T, center=(x, 0, 0), bevel=0.02))
    dark.add(box(W - 0.3, L - 0.1, 0.06, center=(0, 0, -T / 2 + 0.03)))                              # under-board
    n = 24
    pl = (L - 0.1) / n
    for i in range(n):
        y = -L / 2 + 0.05 + pl * (i + 0.5)
        wood.add(box(W - 0.34, pl - 0.025, 0.05, center=(0, y, T / 2 - 0.025)))
        if i % 3 == 1:                                                                              # grip cleats
            dark.add(box(W - 0.5, 0.05, 0.03, center=(0, y, T / 2 + 0.015)))
    for p in (wood, dark): p.finish()

# ---------------------------------------------------------------- storage roof (centred on its slab)

def flat_roof():
    W, D, T = 10.9, 13.0, 0.2
    tile, fascia, metal = Part("FlatRoof", "RoofTile"), Part("FlatRoof", "WoodDark"), Part("FlatRoof", "Iron")
    tile.add(box(W - 0.1, D - 0.1, T, center=(0, 0, 0)))
    # Low ridges of tile courses running north–south.
    for k in range(14):
        x = -W / 2 + 0.45 + k * (W - 0.9) / 13
        tile.add(prism([(x - 0.18, T / 2), (x + 0.18, T / 2), (x, T / 2 + 0.07)], -D / 2 + 0.15, D / 2 - 0.15))
    for y in (-D / 2, D / 2):
        fascia.add(box(W + 0.1, 0.12, T + 0.12, center=(0, y, 0)))
    for x in (-W / 2, W / 2):
        fascia.add(box(0.12, D + 0.1, T + 0.12, center=(x, 0, 0)))
    fascia.add(box(1.2, 1.0, 0.25, center=(-2.5, 3.0, T / 2 + 0.1), bevel=0.02))                     # roof hatch
    metal.add(box(0.18, 0.18, 0.9, center=(3.2, -4.0, T / 2 + 0.45)))                                 # vent pipe
    metal.add(box(0.32, 0.32, 0.08, center=(3.2, -4.0, T / 2 + 0.92)))
    for p in (tile, fascia, metal): p.finish()

terrace()
ramp()
flat_roof()

bpy.ops.wm.save_as_mainfile(filepath=out_blend)
bpy.ops.object.select_all(action='SELECT')
bpy.ops.export_scene.fbx(filepath=out_fbx, use_selection=True, apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS',
                         axis_forward='-Z', axis_up='Y', bake_space_transform=True, object_types={'MESH'},
                         use_mesh_modifiers=True, mesh_smooth_type='FACE', add_leaf_bones=False, bake_anim=False)
for model in ("Terrace", "Ramp", "FlatRoof"):
    obs = [o for o in bpy.data.objects if o.name.startswith(model + "__")]
    vs = [v.co for o in obs for v in o.data.vertices]
    print(f"[SHIFT] {model}: x {min(v.x for v in vs):.2f}..{max(v.x for v in vs):.2f}, y {min(v.y for v in vs):.2f}..{max(v.y for v in vs):.2f}, "
          f"z {min(v.z for v in vs):.2f}..{max(v.z for v in vs):.2f}, {sum(len(o.data.polygons) for o in obs)} faces")
print(f"[SHIFT] terrace models exported: {out_fbx}")
