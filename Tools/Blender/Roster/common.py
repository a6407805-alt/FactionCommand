"""
FactionCommand — Shared Blender 5.3 AAA Hard-Surface Modeling & Export Library.
Provides chamfered armor primitives, sloped wedges, gable roofs, strict inside-hex boundary
validation for buildings/turrets, 4-slot material enforcement, FBX export, and contact-sheet rendering.
"""

import math
import os
import bpy
import bmesh
from mathutils import Vector, Matrix

PROJECT_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
ROSTER_OUT_BUILDINGS = os.path.join(PROJECT_ROOT, "Assets", "Resources", "RosterMeshes", "Buildings")
ROSTER_OUT_UNITS = os.path.join(PROJECT_ROOT, "Assets", "Resources", "RosterMeshes", "Units")
PREVIEW_DIR = os.path.dirname(__file__)

os.makedirs(ROSTER_OUT_BUILDINGS, exist_ok=True)
os.makedirs(ROSTER_OUT_UNITS, exist_ok=True)

SQRT3 = math.sqrt(3.0)
HEX_SAFE_APOTHEM = 0.785


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def make_mat(name, rgba, rough=0.45, metallic=0.35, emit=None):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = rgba
        bsdf.inputs["Roughness"].default_value = rough
        bsdf.inputs["Metallic"].default_value = metallic
        if emit is not None and "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = emit
            bsdf.inputs["Emission Strength"].default_value = 2.8
    return mat


def make_unit_mats():
    return [
        make_mat("UnitBody",   (0.24, 0.52, 0.78, 1.0), 0.38, 0.45),
        make_mat("UnitAccent", (0.84, 0.62, 0.22, 1.0), 0.32, 0.65),
        make_mat("UnitDark",   (0.12, 0.16, 0.21, 1.0), 0.44, 0.55),
        make_mat("UnitGlow",   (0.32, 0.80, 1.00, 1.0), 0.20, 0.10, emit=(0.32, 0.82, 1.00, 1.0)),
    ]


def make_building_mats():
    return [
        make_mat("BldConcrete", (0.62, 0.65, 0.70, 1.0), 0.82, 0.08),
        make_mat("BldSteel",    (0.24, 0.29, 0.36, 1.0), 0.45, 0.58),
        make_mat("BldAccent",   (0.68, 0.30, 0.20, 1.0), 0.80, 0.10),
        make_mat("BldGlow",     (0.96, 0.76, 0.30, 1.0), 0.30, 0.10, emit=(1.0, 0.74, 0.26, 1.0)),
    ]


def apply_box_uvs(bm, scale=0.75):
    uv_layer = bm.loops.layers.uv.verify()
    for f in bm.faces:
        n = f.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop in f.loops:
            co = loop.vert.co
            if az >= ax and az >= ay:
                loop[uv_layer].uv = (co.x * scale, co.y * scale)
            elif ax >= ay:
                loop[uv_layer].uv = (co.y * scale, co.z * scale)
            else:
                loop[uv_layer].uv = (co.x * scale, co.z * scale)


def _tag_faces(verts, mat_idx, smooth=False):
    faces = list({f for v in verts if v.is_valid for f in v.link_faces if f.is_valid})
    for f in faces:
        f.material_index = mat_idx
        f.smooth = smooth
    return faces


def add_box(bm, center, size, mat_idx=0, rx=0.0, ry=0.0, rz=0.0, bevel=0.0, smooth=False):
    m = (
        Matrix.Translation(center)
        @ Matrix.Rotation(rz, 4, "Z")
        @ Matrix.Rotation(ry, 4, "Y")
        @ Matrix.Rotation(rx, 4, "X")
        @ Matrix.Diagonal((size[0], size[1], size[2], 1.0))
    )
    res = bmesh.ops.create_cube(bm, size=1.0, matrix=m)
    verts = res["verts"]
    _tag_faces(verts, mat_idx, smooth)
    if bevel > 0.0:
        edges = list({e for v in verts if v.is_valid for e in v.link_edges})
        bev = bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=1, affect="EDGES", clamp_overlap=True)
        for f in bev.get("faces", []):
            if f.is_valid:
                f.material_index = mat_idx
                f.smooth = smooth
        verts = [v for v in bev.get("verts", []) if v.is_valid]
    return verts


def add_wedge(bm, center, bot_xy, top_xy, height, top_offset_y=0.0, mat_idx=0, rx=0.0, ry=0.0, rz=0.0):
    hw_b, hl_b = bot_xy[0] * 0.5, bot_xy[1] * 0.5
    hw_t, hl_t = top_xy[0] * 0.5, top_xy[1] * 0.5
    hz = height * 0.5
    local_pts = [
        Vector((-hw_b, -hl_b, -hz)),
        Vector(( hw_b, -hl_b, -hz)),
        Vector(( hw_b,  hl_b, -hz)),
        Vector((-hw_b,  hl_b, -hz)),
        Vector((-hw_t, -hl_t + top_offset_y,  hz)),
        Vector(( hw_t, -hl_t + top_offset_y,  hz)),
        Vector(( hw_t,  hl_t + top_offset_y,  hz)),
        Vector((-hw_t,  hl_t + top_offset_y,  hz)),
    ]
    xf = Matrix.Translation(center) @ Matrix.Rotation(rz, 4, "Z") @ Matrix.Rotation(ry, 4, "Y") @ Matrix.Rotation(rx, 4, "X")
    vs = [bm.verts.new(xf @ p) for p in local_pts]
    for q in [(0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (2, 3, 7, 6), (1, 2, 6, 5), (3, 0, 4, 7)]:
        try:
            f = bm.faces.new([vs[i] for i in q])
            f.material_index = mat_idx
        except ValueError:
            pass
    return vs


def add_gable_roof(bm, center, width_x, length_y, ridge_h, mat_idx=2, rz=0.0):
    hx, hy = width_x * 0.5, length_y * 0.5
    pts = [
        Vector((-hx, -hy, 0.0)), Vector(( hx, -hy, 0.0)),
        Vector(( hx,  hy, 0.0)), Vector((-hx,  hy, 0.0)),
        Vector((-hx, 0.0, ridge_h)), Vector(( hx, 0.0, ridge_h)),
    ]
    xf = Matrix.Translation(center) @ Matrix.Rotation(rz, 4, "Z")
    vs = [bm.verts.new(xf @ p) for p in pts]
    for fi in [(0, 3, 2, 1), (0, 1, 5, 4), (2, 3, 4, 5), (0, 4, 3), (1, 2, 5)]:
        try:
            f = bm.faces.new([vs[i] for i in fi])
            f.material_index = mat_idx
        except ValueError:
            pass
    return vs


def add_cyl(bm, center, r1, r2, height, segs=12, mat_idx=0, rx=0.0, ry=0.0, rz=0.0, smooth=True):
    m = (
        Matrix.Translation(center)
        @ Matrix.Rotation(rz, 4, "Z")
        @ Matrix.Rotation(ry, 4, "Y")
        @ Matrix.Rotation(rx, 4, "X")
    )
    res = bmesh.ops.create_cone(
        bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r1, radius2=r2, depth=height, matrix=m
    )
    _tag_faces(res["verts"], mat_idx, smooth)
    return res["verts"]


def add_prism(bm, center, radius, height, sides=6, mat_idx=0, rz=0.0, taper=1.0):
    return add_cyl(bm, center, radius, radius * taper, height, segs=sides, mat_idx=mat_idx, rz=rz, smooth=False)


def add_sphere(bm, center, scale, subdivs=2, mat_idx=0, rx=0.0, ry=0.0, rz=0.0, smooth=True):
    m = (
        Matrix.Translation(center)
        @ Matrix.Rotation(rz, 4, "Z")
        @ Matrix.Rotation(ry, 4, "Y")
        @ Matrix.Rotation(rx, 4, "X")
        @ Matrix.Diagonal((scale[0], scale[1], scale[2], 1.0))
    )
    res = bmesh.ops.create_icosphere(bm, subdivisions=subdivs, radius=1.0, matrix=m)
    _tag_faces(res["verts"], mat_idx, smooth)
    return res["verts"]


def hex_apothem_dist(px, py, cx, cy):
    dx, dy = px - cx, py - cy
    best = 0.0
    for k in range(3):
        a = math.radians(60.0 * k)
        d = abs(dx * math.cos(a) + dy * math.sin(a))
        if d > best:
            best = d
    return best


def clamp_inside_hexes(bm, hex_centers, safe_apothem=HEX_SAFE_APOTHEM):
    for v in bm.verts:
        best_c = min(hex_centers, key=lambda c: hex_apothem_dist(v.co.x, v.co.y, c[0], c[1]))
        d = hex_apothem_dist(v.co.x, v.co.y, best_c[0], best_c[1])
        if d > safe_apothem:
            s = safe_apothem / d
            v.co.x = best_c[0] + (v.co.x - best_c[0]) * s
            v.co.y = best_c[1] + (v.co.y - best_c[1]) * s


def ensure_4_slots(bm):
    used = {f.material_index for f in bm.faces}
    for idx in range(4):
        if idx not in used:
            add_box(bm, (0.0, 0.0, 0.04), (0.002, 0.002, 0.002), mat_idx=idx)


def finalize_mesh(name, bm, mats, hex_centers=None):
    if hex_centers is not None:
        clamp_inside_hexes(bm, hex_centers)
    ensure_4_slots(bm)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    apply_box_uvs(bm, scale=0.75)
    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    for m in mats:
        obj.data.materials.append(m)
    return obj


def export_fbx(obj, filepath):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    orig = obj.location.copy()
    obj.location = (0.0, 0.0, 0.0)
    bpy.ops.export_scene.fbx(
        filepath=filepath,
        use_selection=True,
        global_scale=1.0,
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        mesh_smooth_type="FACE",
        use_mesh_modifiers=True,
        add_leaf_bones=False,
        bake_anim=False,
    )
    obj.location = orig


def hex1():
    return [(0.0, 0.0)]


def hex2():
    return [(-SQRT3 * 0.5, 0.0), (SQRT3 * 0.5, 0.0)]


def hex3():
    return [(math.cos(math.radians(30 + i * 120)), math.sin(math.radians(30 + i * 120))) for i in range(3)]


def render_contact_sheet(objects_with_pos, preview_png, blend_path, cam_pos, look_at, floor_size=(28.0, 20.0), draw_hex_pads=None):
    if draw_hex_pads:
        mat_pad = make_mat("HexPadRef", (0.20, 0.38, 0.22, 1.0), 0.90, 0.02)
        for pos, hcs in draw_hex_pads:
            bm = bmesh.new()
            for cx, cy in hcs:
                add_prism(bm, (pos[0] + cx, pos[1] + cy, -0.04), 0.95, 0.08, sides=6, mat_idx=0, rz=math.pi / 6.0)
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
            m = bpy.data.meshes.new("HexPad")
            bm.to_mesh(m)
            bm.free()
            o = bpy.data.objects.new("HexPad", m)
            bpy.context.collection.objects.link(o)
            o.data.materials.append(mat_pad)

    fbm = bmesh.new()
    add_box(fbm, (look_at[0], look_at[1], -0.14), (floor_size[0], floor_size[1], 0.14), mat_idx=0)
    bmesh.ops.recalc_face_normals(fbm, faces=fbm.faces)
    fm = bpy.data.meshes.new("Floor")
    fbm.to_mesh(fm)
    fbm.free()
    fo = bpy.data.objects.new("Floor", fm)
    bpy.context.collection.objects.link(fo)
    fo.data.materials.append(make_mat("FloorMat", (0.09, 0.13, 0.19, 1.0), 0.90, 0.05))

    sun_d = bpy.data.lights.new("KeySun", type="SUN")
    sun_d.energy = 3.4
    sun = bpy.data.objects.new("KeySun", sun_d)
    bpy.context.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(48), math.radians(16), math.radians(-35))

    rim_d = bpy.data.lights.new("RimSun", type="SUN")
    rim_d.energy = 1.3
    rim_d.color = (0.68, 0.84, 1.0)
    rim = bpy.data.objects.new("RimSun", rim_d)
    bpy.context.collection.objects.link(rim)
    rim.rotation_euler = (math.radians(58), 0.0, math.radians(145))

    cam_d = bpy.data.cameras.new("Cam")
    cam_d.lens = 38
    cam = bpy.data.objects.new("Cam", cam_d)
    bpy.context.collection.objects.link(cam)
    cam.location = cam_pos
    cam.rotation_euler = (Vector(look_at) - Vector(cam_pos)).to_track_quat("-Z", "Y").to_euler()
    bpy.context.scene.camera = cam

    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x = 1600
    scene.render.resolution_y = 900
    scene.render.filepath = preview_png
    if scene.world is None:
        scene.world = bpy.data.worlds.new("World")
    scene.world.use_nodes = True
    bg = scene.world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs[0].default_value = (0.06, 0.10, 0.16, 1.0)
        bg.inputs[1].default_value = 0.55

    bpy.ops.wm.save_as_mainfile(filepath=blend_path)
    bpy.ops.render.render(write_still=True)
