# Builds SHIFT's stylized market-runner character and exports it as FBX for Unity.
# Run: Blender -b --factory-startup -P Blender/make_character.py -- <out.fbx> <out.blend>
import bpy, bmesh, sys, math
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:]
out_fbx, out_blend = argv[0], argv[1]

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.unit_settings.system = 'METRIC'

def mat(name, rgb):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (*rgb, 1)
    return m

M_BODY = mat("Body", (0.2, 0.75, 0.78))
M_SKIN = mat("Face", (0.98, 0.86, 0.72))
M_EYE = mat("Eye", (0.08, 0.06, 0.12))
M_SCARF = mat("Scarf", (1.0, 0.62, 0.2))
M_SHOE = mat("Shoe", (0.22, 0.16, 0.34))

def finish(obj, material, smooth=True, bevel=0.0):
    obj.data.materials.append(material)
    if bevel > 0:
        mod = obj.modifiers.new("Bevel", 'BEVEL'); mod.width = bevel; mod.segments = 2
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.modifier_apply(modifier="Bevel")
    if smooth:
        for p in obj.data.polygons: p.use_smooth = True
    return obj

def uv_sphere(name, radius, location, scale=(1, 1, 1), seg=16, rings=10):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=seg, ring_count=rings, radius=radius, location=location)
    o = bpy.context.active_object; o.name = name; o.scale = scale
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    return o

def set_origin(obj, point):
    cursor = scene.cursor.location.copy()
    scene.cursor.location = point
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
    obj.select_set(False)
    scene.cursor.location = cursor

def parent(child, par):
    # Every part hangs directly off the root: nested FBX parenting with axis baking puts
    # children back in Z-up space. CharacterBuilder rebuilds Body > Head > Cap/Eyes in Unity.
    root_obj = bpy.data.objects["ShiftCharacter"]
    child.parent = root_obj
    child.matrix_parent_inverse = root_obj.matrix_world.inverted()

# Root at the feet (Blender Z-up; exported Y-up).
bpy.ops.object.empty_add(type='PLAIN_AXES', location=(0, 0, 0))
root = bpy.context.active_object; root.name = "ShiftCharacter"

# Bean-shaped body: a sphere stretched tall, slightly wider at the hips.
body = uv_sphere("Body", 0.36, (0, 0, 0.62), scale=(1.0, 0.92, 1.25), seg=20, rings=12)
bm = bmesh.new(); bm.from_mesh(body.data)
for v in bm.verts:
    t = (v.co.z + 0.45) / 0.9           # 0 at the bottom, 1 at the top
    k = 1.0 + 0.10 * (1.0 - t)          # wider low
    v.co.x *= k; v.co.y *= k
bm.to_mesh(body.data); bm.free()
finish(body, M_BODY)
set_origin(body, Vector((0, 0, 0.3)))   # hips: body bobs and leans from here
parent(body, root)

# Head: a round face sphere sitting on the body.
head = uv_sphere("Head", 0.3, (0, 0, 1.3), scale=(1.05, 1.0, 0.95), seg=20, rings=12)
finish(head, M_SKIN)
set_origin(head, Vector((0, 0, 1.06)))   # neck pivot
parent(head, body)

# Hood/hair cap over the head, body colour.
cap = uv_sphere("Cap", 0.315, (0, 0.03, 1.4), scale=(1.06, 1.02, 0.8), seg=20, rings=12)
bm = bmesh.new(); bm.from_mesh(cap.data)
bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z < -0.02 or (v.co.y < -0.12 and v.co.z < 0.12)], context='VERTS')
bm.to_mesh(cap.data); bm.free()
finish(cap, M_BODY)
parent(cap, head)

# Eyes: two dark ovals on the face (−Y is the character's front in Blender; becomes +Z in Unity).
for side, x in (("L", -0.1), ("R", 0.1)):
    e = uv_sphere("Eye_" + side, 0.055, (x, -0.27, 1.31), scale=(0.8, 0.5, 1.15), seg=10, rings=6)
    finish(e, M_EYE)
    parent(e, head)

# Scarf ring at the neck: market-vendor touch, readable from behind.
bpy.ops.mesh.primitive_torus_add(major_radius=0.27, minor_radius=0.07, location=(0, 0, 1.04), major_segments=20, minor_segments=8)
scarf = bpy.context.active_object; scarf.name = "Scarf"; scarf.scale = (1.0, 0.95, 0.9)
bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
finish(scarf, M_SCARF)
parent(scarf, body)
bpy.ops.mesh.primitive_cube_add(size=1, location=(0.12, 0.26, 0.86))
tail = bpy.context.active_object; tail.name = "ScarfTail"; tail.scale = (0.12, 0.05, 0.28); tail.rotation_euler = (0.3, 0, -0.25)
bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
finish(tail, M_SCARF, smooth=False, bevel=0.02)
parent(tail, body)

# Mitten hands and round shoes as separate parts, so animation can swing them.
for side, x in (("L", -0.42), ("R", 0.42)):
    h = uv_sphere("Hand_" + side, 0.1, (x, 0, 0.66), seg=12, rings=8)
    finish(h, M_SKIN)
    set_origin(h, Vector((x * 0.85, 0, 0.8)))   # shoulder-ish pivot so a rotation swings it
    parent(h, root)
for side, x in (("L", -0.15), ("R", 0.15)):
    f = uv_sphere("Foot_" + side, 0.12, (x, -0.04, 0.07), scale=(0.9, 1.35, 0.6), seg=12, rings=8)
    finish(f, M_SHOE)
    set_origin(f, Vector((x, 0, 0.25)))           # hip pivot for stepping arcs
    parent(f, root)

bpy.ops.wm.save_as_mainfile(filepath=out_blend)
bpy.ops.object.select_all(action='SELECT')
bpy.ops.export_scene.fbx(filepath=out_fbx, use_selection=True, apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS',
                         axis_forward='-Z', axis_up='Y', bake_space_transform=True, object_types={'EMPTY', 'MESH'},
                         use_mesh_modifiers=True, mesh_smooth_type='FACE', add_leaf_bones=False, bake_anim=False)
tris = sum(len(o.data.polygons) for o in bpy.data.objects if o.type == 'MESH')
print(f"[SHIFT] character exported: {out_fbx} ({tris} faces)")
