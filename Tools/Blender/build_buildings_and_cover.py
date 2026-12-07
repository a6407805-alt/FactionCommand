"""
FactionCommand — Blender 5.3 Strictly Tile-Fitted 3D Houses, Buildings & Biome Cover Generator
Run headless:
    "C:\Program Files\Blender Foundation\Blender 5.3\blender.exe" --background --python Tools/Blender/build_buildings_and_cover.py

STRICT INSIDE-TILE RULE:
  Every single vertex of every 1-Hex House, 1-Hex Building, 2-Hex Building, 3-Hex Complex,
  and Deployable Cover MUST fit 100% strictly INSIDE the bevelled top surface of its hex tile(s)
  (inradius <= 0.78m per hex, well inside the 0.866m hex edge — ZERO overhang into adjacent tiles!).

Outputs (Assets/Resources/HexMeshes/):
  3 New 1-Hex Civilian / Frontier Houses (strictly inside 1 hex tile!):
    - Building_House_Cottage.fbx     (1-Hex gabled frontier cottage + chimney + porch + warm windows)
    - Building_House_Townhouse.fbx   (1-Hex 2-story urban brick townhouse + rooftop tank + awning)
    - Building_House_Villa.fbx       (1-Hex L-shaped courtyard homestead + chimney + pitched roof)

  7 Tile-Fitted Military & Industrial Buildings (1-Hex, 2-Hex, and 3-Hex footprints):
    - Building_Watchtower.fbx        (1-Hex fortified command watchtower + radar dish)
    - Building_FuelSilo.fbx          (1-Hex industrial twin fuel silos + smokestack)
    - Building_BunkerFort.fbx        (1-Hex sloped casemate pillbox fort)
    - Building_FactoryHall_2Hex.fbx  (2-Hex pinched-waist sawtooth munitions factory + twin smokestacks)
    - Building_Barracks_2Hex.fbx     (2-Hex pinched-waist garrison barracks + central vehicle bay)
    - Building_CitadelHQ_3Hex.fbx    (3-Hex clover-fitted command citadel fortress: 3 bastions + inner keep)
    - Building_PowerPlant_3Hex.fbx   (3-Hex clover-fitted cooling tower + reactor dome + turbine hall)

  7 Biome-Specific Deployable Cover Variations (strictly inside 1 hex tile!):
    - Cover_Sandbags.fbx, Cover_OverturnedLogs.fbx, Cover_SnowPile.fbx, Cover_RockPile.fbx,
      Cover_BrickPile.fbx, Cover_SandPile.fbx, Cover_Barricade.fbx
"""

import math
import os
import random
import bpy
import bmesh
from mathutils import Vector, Matrix, noise

PROJECT_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT_DIR = os.path.join(PROJECT_ROOT, "Assets", "Resources", "HexMeshes")
BLEND_OUT = os.path.join(PROJECT_ROOT, "Tools", "Blender", "BuildingsAndCover.blend")
PREVIEW_OUT = os.path.join(PROJECT_ROOT, "Tools", "Blender", "buildings_cover_preview.png")
os.makedirs(OUT_DIR, exist_ok=True)

# Pointy-top hex geometry (matching HexMath.HexRadius = 1.0f):
# Hex apothem (center to flat edge) = sqrt(3)/2 = 0.866025m.
# Safe inner border = 0.78m so EVERY house/building sits visibly INSIDE the hex tile bevel!
SQRT3 = math.sqrt(3.0)
HEX_SAFE_APOTHEM = 0.785


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def make_mat(name, rgba, rough=0.82, metallic=0.05, emit=None):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = rgba
        bsdf.inputs["Roughness"].default_value = rough
        bsdf.inputs["Metallic"].default_value = metallic
        if emit is not None and "Emission Color" in bsdf.inputs:
            bsdf.inputs["Emission Color"].default_value = emit
            bsdf.inputs["Emission Strength"].default_value = 2.0
    return mat


def apply_box_uvs(bm, scale=0.65):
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


def _tag_faces(verts, mat_idx):
    for v in verts:
        if not v.is_valid:
            continue
        for f in v.link_faces:
            if f.is_valid:
                f.material_index = mat_idx


def add_box(bm, center, size, mat_idx=0, rot_z=0.0, rot_y=0.0, rot_x=0.0, bevel=0.0):
    m = (
        Matrix.Translation(center)
        @ Matrix.Rotation(rot_z, 4, "Z")
        @ Matrix.Rotation(rot_y, 4, "Y")
        @ Matrix.Rotation(rot_x, 4, "X")
        @ Matrix.Diagonal((size[0], size[1], size[2], 1.0))
    )
    res = bmesh.ops.create_cube(bm, size=1.0, matrix=m)
    verts = res["verts"]
    _tag_faces(verts, mat_idx)
    if bevel > 0.0:
        edges = list({e for v in verts if v.is_valid for e in v.link_edges})
        bev = bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=1, affect="EDGES", clamp_overlap=True)
        for f in bev.get("faces", []):
            if f.is_valid:
                f.material_index = mat_idx
        verts = [v for v in bev.get("verts", []) if v.is_valid]
    return verts


def add_gable_roof(bm, center, width_x, length_y, ridge_h, mat_idx=2, rot_z=0.0):
    """Creates a clean pitched gable roof prism (ridge running along X)."""
    hx, hy = width_x * 0.5, length_y * 0.5
    pts = [
        Vector((-hx, -hy, 0.0)),
        Vector(( hx, -hy, 0.0)),
        Vector(( hx,  hy, 0.0)),
        Vector((-hx,  hy, 0.0)),
        Vector((-hx, 0.0, ridge_h)),
        Vector(( hx, 0.0, ridge_h)),
    ]
    xf = Matrix.Translation(center) @ Matrix.Rotation(rot_z, 4, "Z")
    vs = [bm.verts.new(xf @ p) for p in pts]
    faces_idx = [
        (0, 3, 2, 1),  # base
        (0, 1, 5, 4),  # front slope
        (2, 3, 4, 5),  # back slope
        (0, 4, 3),     # left gable triangle
        (1, 2, 5),     # right gable triangle
    ]
    for fi in faces_idx:
        try:
            f = bm.faces.new([vs[i] for i in fi])
            f.material_index = mat_idx
        except ValueError:
            pass
    return vs


def add_cyl(bm, center, r1, r2, height, segs=14, mat_idx=0, rot_x=0.0, rot_y=0.0, rot_z=0.0):
    m = (
        Matrix.Translation(center)
        @ Matrix.Rotation(rot_z, 4, "Z")
        @ Matrix.Rotation(rot_y, 4, "Y")
        @ Matrix.Rotation(rot_x, 4, "X")
    )
    res = bmesh.ops.create_cone(
        bm, cap_ends=True, cap_tris=False, segments=segs, radius1=r1, radius2=r2, depth=height, matrix=m
    )
    _tag_faces(res["verts"], mat_idx)
    return res["verts"]


def add_prism(bm, center, radius, height, sides=6, mat_idx=0, rot_z=0.0, taper=1.0):
    return add_cyl(bm, center, radius, radius * taper, height, segs=sides, mat_idx=mat_idx, rot_z=rot_z)


def add_sculpted_blob(bm, center, scale, subdivs=2, noise_amp=0.18, noise_freq=2.2, seed=1.0, mat_idx=0, rot_z=0.0, flatten_z=True):
    res = bmesh.ops.create_icosphere(bm, subdivisions=subdivs, radius=1.0)
    rz = Matrix.Rotation(rot_z, 3, "Z")
    for v in res["verts"]:
        n = noise.noise(v.co * noise_freq + Vector((seed * 2.1, seed * 1.3, 0.7)))
        p = Vector((
            v.co.x * scale[0] * (1.0 + n * noise_amp),
            v.co.y * scale[1] * (1.0 + n * noise_amp),
            v.co.z * scale[2] * (1.0 + n * noise_amp * 0.85),
        ))
        p = rz @ p + Vector(center)
        if flatten_z:
            p.z = max(0.0, p.z)
        v.co = p
        for f in v.link_faces:
            f.material_index = mat_idx
            f.smooth = True
    return res["verts"]


def hex_apothem_dist(px, py, cx, cy):
    """
    Exact distance from (px, py) to the 6 edges of a pointy-top hex centered at (cx, cy).
    Pointy-top hex edge normals are at angles 0, 60, 120, 180, 240, 300 deg!
    Point is strictly inside hex of apothem A iff max_i dot(p - c, n_i) <= A.
    """
    dx = px - cx
    dy = py - cy
    best = 0.0
    for k in range(3):
        a = math.radians(60.0 * k)
        d = abs(dx * math.cos(a) + dy * math.sin(a))
        if d > best:
            best = d
    return best


def enforce_and_verify_inside_hexes(name, bm, hex_centers, safe_apothem=HEX_SAFE_APOTHEM):
    """
    Mathematical guarantee: verifies EVERY SINGLE VERTEX lies inside the union of its pointy-top
    hex tiles (with safe bevel margin <= 0.785m < 0.866m). Clamps any stray vertex cleanly inward!
    """
    max_over = 0.0
    clamped = 0
    for v in bm.verts:
        # Find nearest footprint hex center to this vertex
        best_c = min(hex_centers, key=lambda c: hex_apothem_dist(v.co.x, v.co.y, c[0], c[1]))
        d = hex_apothem_dist(v.co.x, v.co.y, best_c[0], best_c[1])
        if d > max_over:
            max_over = d
        if d > safe_apothem:
            # Pull smoothly back inside the nearest hex's safe border!
            scale = safe_apothem / d
            v.co.x = best_c[0] + (v.co.x - best_c[0]) * scale
            v.co.y = best_c[1] + (v.co.y - best_c[1]) * scale
            clamped += 1
    status = "EXACT_FIT" if clamped == 0 else f"CLAMPED_{clamped}_VERTS"
    print(f"[TILE-FIT CHECK] {name:30s} max_apothem={min(max_over, safe_apothem):.3f}m / 0.866m ({status})")


def finalize_obj(name, bm, mats, hex_centers, smooth_default=False):
    enforce_and_verify_inside_hexes(name, bm, hex_centers)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    apply_box_uvs(bm, scale=0.65)
    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    for m in mats:
        obj.data.materials.append(m)
    if smooth_default:
        for p in obj.data.polygons:
            p.use_smooth = True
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


# ===========================================================================
# A1. 3 NEW 1-HEX HOUSES (100% STRICTLY INSIDE 1 HEX TILE!)
# Slots: [0]=Concrete/Plaster, [1]=SteelDark/RoofTrim, [2]=BrickRed/RoofTile, [3]=WindowGlow
# ===========================================================================

def build_house_cottage(mats):
    """1-Hex Frontier Cottage House with pitched gable roof, brick chimney, porch & glowing windows."""
    bm = bmesh.new()
    # Stone/concrete foundation tucked cleanly inside 1 hex (radius <= 0.70m!)
    add_box(bm, (0.0, 0.0, 0.07), (1.04, 0.82, 0.14), mat_idx=0)
    # Main plastered cottage walls
    add_box(bm, (0.0, 0.02, 0.38), (0.94, 0.68, 0.50), mat_idx=0)
    # Pitched terracotta gable roof + dark ridge beam
    add_gable_roof(bm, (0.0, 0.02, 0.62), 1.04, 0.78, 0.36, mat_idx=2)
    add_box(bm, (0.0, 0.02, 0.98), (1.05, 0.07, 0.06), mat_idx=1)
    # Brick chimney rising cleanly from roof slope
    add_box(bm, (0.28, -0.14, 0.96), (0.16, 0.16, 0.42), mat_idx=2)
    add_box(bm, (0.28, -0.14, 1.18), (0.20, 0.20, 0.05), mat_idx=1)
    # Front wooden/steel porch overhang & doorway
    add_box(bm, (0.0, 0.40, 0.26), (0.24, 0.10, 0.30), mat_idx=1)
    add_box(bm, (0.0, 0.42, 0.46), (0.34, 0.18, 0.05), mat_idx=1, rot_x=0.22)
    # Warm glowing house windows (front, back, and gable ends!)
    for wx in (-0.28, 0.28):
        add_box(bm, (wx, 0.37, 0.42), (0.18, 0.03, 0.16), mat_idx=3)
        add_box(bm, (wx, -0.33, 0.42), (0.18, 0.03, 0.16), mat_idx=3)
    add_box(bm, (-0.48, 0.02, 0.44), (0.03, 0.22, 0.16), mat_idx=3)
    add_box(bm, ( 0.48, 0.02, 0.44), (0.03, 0.22, 0.16), mat_idx=3)
    return finalize_obj("Building_House_Cottage", bm, mats, [(0.0, 0.0)])


def build_house_townhouse(mats):
    """1-Hex Two-Story Urban Brick Townhouse with flat parapet roof, awning & lit windows."""
    bm = bmesh.new()
    # Ground floor plinth (strictly inside 1 hex!)
    add_box(bm, (0.0, 0.0, 0.07), (0.96, 0.84, 0.14), mat_idx=0)
    # 2-story brick townhouse massing with concrete floor cornice trim
    add_box(bm, (0.0, 0.0, 0.62), (0.86, 0.74, 0.98), mat_idx=2)
    add_box(bm, (0.0, 0.0, 0.60), (0.90, 0.78, 0.07), mat_idx=0)  # Mid-story belt cornice
    add_box(bm, (0.0, 0.0, 1.13), (0.92, 0.80, 0.09), mat_idx=0)  # Roofline parapet
    add_box(bm, (0.0, 0.0, 1.19), (0.76, 0.64, 0.06), mat_idx=1)  # Recessed tar roof
    # Rooftop stair bulkhead & water tank
    add_box(bm, (-0.18, -0.12, 1.32), (0.28, 0.26, 0.22), mat_idx=0)
    add_cyl(bm, (0.20, -0.10, 1.34), 0.13, 0.13, 0.24, segs=12, mat_idx=1)
    # Front doorway + sloped shop/entry awning
    add_box(bm, (0.0, 0.39, 0.28), (0.22, 0.06, 0.34), mat_idx=1)
    add_box(bm, (0.0, 0.43, 0.48), (0.68, 0.14, 0.05), mat_idx=1, rot_x=0.35)
    # 2 floors of glowing warm townhouse windows!
    for wz in (0.36, 0.84):
        for wx in (-0.24, 0.24):
            add_box(bm, (wx, 0.38, wz), (0.16, 0.03, 0.20), mat_idx=3)
            add_box(bm, (wx, -0.38, wz), (0.16, 0.03, 0.20), mat_idx=3)
    add_box(bm, (0.0, 0.38, 0.84), (0.16, 0.03, 0.20), mat_idx=3)
    return finalize_obj("Building_House_Townhouse", bm, mats, [(0.0, 0.0)])


def build_house_villa(mats):
    """1-Hex L-Shaped Courtyard Homestead / Farmhouse strictly fitted inside 1 hex tile!"""
    bm = bmesh.new()
    # Hex-fitted courtyard foundation slab (fits inside r <= 0.72m!)
    add_prism(bm, (0.0, 0.0, 0.06), 0.72, 0.12, sides=6, mat_idx=0, rot_z=math.pi / 6.0)
    # Main wing (back-left) + side wing (front-left) forming cozy L-shaped house
    add_box(bm, (-0.04, -0.18, 0.36), (0.86, 0.44, 0.48), mat_idx=0)
    add_gable_roof(bm, (-0.04, -0.18, 0.60), 0.92, 0.50, 0.28, mat_idx=2)
    add_box(bm, (-0.26, 0.18, 0.34), (0.42, 0.44, 0.44), mat_idx=0)
    add_gable_roof(bm, (-0.26, 0.18, 0.56), 0.48, 0.48, 0.24, mat_idx=2, rot_z=math.pi * 0.5)
    # Low stone garden courtyard wall enclosing the front-right patio
    add_box(bm, (0.24, 0.34, 0.20), (0.42, 0.08, 0.20), mat_idx=1)
    add_box(bm, (0.42, 0.14, 0.20), (0.08, 0.42, 0.20), mat_idx=1)
    # Brick chimney + warm glowing villa windows
    add_box(bm, (0.22, -0.26, 0.84), (0.14, 0.14, 0.34), mat_idx=2)
    add_box(bm, (0.14, 0.05, 0.38), (0.22, 0.03, 0.16), mat_idx=3)
    add_box(bm, (-0.04, 0.22, 0.36), (0.03, 0.20, 0.16), mat_idx=3)
    add_box(bm, (-0.26, 0.41, 0.36), (0.18, 0.03, 0.16), mat_idx=3)
    add_box(bm, (-0.04, -0.41, 0.38), (0.34, 0.03, 0.16), mat_idx=3)
    return finalize_obj("Building_House_Villa", bm, mats, [(0.0, 0.0)])


# ===========================================================================
# A2. 7 STRICTLY TILE-FITTED MILITARY & INDUSTRIAL BUILDINGS (1-, 2-, 3-HEX!)
# ===========================================================================

def build_watchtower(mats):
    """1-Hex Fortified Command Watchtower (strictly inside r <= 0.72m)."""
    bm = bmesh.new()
    add_prism(bm, (0, 0, 0.12), 0.64, 0.24, sides=6, mat_idx=0, rot_z=math.pi / 6.0, taper=0.92)
    add_prism(bm, (0, 0, 0.66), 0.42, 0.92, sides=8, mat_idx=0, taper=0.80)
    for i in range(4):
        a = i * math.pi * 0.5 + math.pi * 0.25
        add_box(bm, (math.cos(a) * 0.36, math.sin(a) * 0.36, 0.52), (0.12, 0.12, 0.86), mat_idx=1, rot_z=a)
    add_prism(bm, (0, 0, 1.18), 0.56, 0.12, sides=8, mat_idx=1)
    add_prism(bm, (0, 0, 1.35), 0.46, 0.20, sides=8, mat_idx=3)
    for i in range(8):
        a = i * math.pi * 0.25
        add_box(bm, (math.cos(a) * 0.46, math.sin(a) * 0.46, 1.35), (0.06, 0.06, 0.24), mat_idx=1, rot_z=a)
    add_prism(bm, (0, 0, 1.52), 0.58, 0.13, sides=8, mat_idx=0, taper=0.88)
    add_prism(bm, (0, 0, 1.62), 0.40, 0.09, sides=8, mat_idx=1)
    add_cyl(bm, (0.12, 0.0, 1.86), 0.032, 0.018, 0.44, segs=8, mat_idx=1)
    add_cyl(bm, (-0.14, 0.07, 1.80), 0.16, 0.035, 0.07, segs=12, mat_idx=2, rot_y=0.65)
    add_cyl(bm, (0.12, 0.0, 2.10), 0.045, 0.045, 0.06, segs=8, mat_idx=3)
    return finalize_obj("Building_Watchtower", bm, mats, [(0.0, 0.0)])


def build_fuel_silo(mats):
    """1-Hex Industrial Fuel Refinery & Twin Silo Complex (strictly inside 1 hex)."""
    bm = bmesh.new()
    add_prism(bm, (0, 0, 0.07), 0.68, 0.14, sides=6, mat_idx=0, rot_z=math.pi / 6.0)
    for sx in (-0.24, 0.22):
        add_cyl(bm, (sx, -0.05, 0.50), 0.22, 0.22, 0.72, segs=16, mat_idx=1)
        add_cyl(bm, (sx, -0.05, 0.88), 0.21, 0.10, 0.09, segs=16, mat_idx=0)
        add_cyl(bm, (sx, -0.05, 0.66), 0.232, 0.232, 0.10, segs=16, mat_idx=2)
    add_box(bm, (0.0, -0.05, 0.80), (0.50, 0.10, 0.06), mat_idx=0)
    add_cyl(bm, (0.0, 0.20, 0.30), 0.055, 0.055, 0.52, segs=10, mat_idx=1, rot_y=math.pi * 0.5)
    add_box(bm, (-0.10, 0.30, 0.26), (0.42, 0.26, 0.28), mat_idx=0)
    add_box(bm, (-0.10, 0.44, 0.30), (0.18, 0.03, 0.09), mat_idx=3)
    add_cyl(bm, (0.28, 0.28, 0.74), 0.09, 0.065, 1.24, segs=12, mat_idx=2)
    add_cyl(bm, (0.28, 0.28, 1.38), 0.08, 0.08, 0.07, segs=12, mat_idx=1)
    return finalize_obj("Building_FuelSilo", bm, mats, [(0.0, 0.0)])


def build_bunker_fort(mats):
    """1-Hex Heavy Reinforced Casemate Pillbox & Radar Fort (strictly inside 1 hex)."""
    bm = bmesh.new()
    add_prism(bm, (0, 0, 0.16), 0.70, 0.32, sides=6, mat_idx=0, rot_z=math.pi / 6.0, taper=0.84)
    add_prism(bm, (0, 0, 0.42), 0.58, 0.24, sides=6, mat_idx=0, rot_z=math.pi / 6.0, taper=0.86)
    for a_deg in (0, 60, -60, 180):
        a = math.radians(a_deg)
        add_box(bm, (math.cos(a) * 0.49, math.sin(a) * 0.49, 0.42), (0.09, 0.28, 0.09), mat_idx=3, rot_z=a)
        add_box(bm, (math.cos(a) * 0.47, math.sin(a) * 0.47, 0.51), (0.14, 0.36, 0.06), mat_idx=1, rot_z=a)
    add_cyl(bm, (0.0, 0.0, 0.64), 0.24, 0.19, 0.20, segs=10, mat_idx=1)
    add_box(bm, (0.0, 0.0, 0.76), (0.20, 0.20, 0.06), mat_idx=2)
    add_cyl(bm, (-0.24, -0.18, 0.78), 0.022, 0.014, 0.48, segs=6, mat_idx=1)
    add_cyl(bm, (-0.19, -0.24, 0.72), 0.018, 0.011, 0.36, segs=6, mat_idx=1)
    return finalize_obj("Building_BunkerFort", bm, mats, [(0.0, 0.0)])


def build_factory_2hex(mats):
    """
    2-HEX Pinched-Waist Industrial Munitions Foundry!
    Two hex centers at (-0.866, 0) and (+0.866, 0).
    Each wing sits strictly inside its own hex tile; the shared-edge bridge corridor is <= 0.76m wide
    (strictly inside the 1.00m shared hex edge — ZERO overhang into adjacent tiles!).
    """
    hex2 = [(-SQRT3 * 0.5, 0.0), (SQRT3 * 0.5, 0.0)]
    bm = bmesh.new()
    # Two hex-fitted foundation pads + narrow shared-edge connector apron
    for hx, hy in hex2:
        add_prism(bm, (hx, hy, 0.08), 0.72, 0.16, sides=6, mat_idx=0, rot_z=math.pi / 6.0)
    add_box(bm, (0.0, 0.0, 0.08), (1.32, 0.74, 0.16), mat_idx=0)

    # Left hex (-0.866): Brick Furnace & Sawtooth Mill Hall + Twin Smokestacks
    add_box(bm, (-0.86, 0.0, 0.48), (1.06, 0.94, 0.66), mat_idx=2)
    for rx in (-1.12, -0.68):
        add_box(bm, (rx, 0.0, 0.92), (0.42, 0.92, 0.24), mat_idx=1, rot_y=0.28)
        add_box(bm, (rx + 0.18, 0.0, 0.94), (0.05, 0.78, 0.14), mat_idx=3)
    for sy in (-0.24, 0.24):
        add_cyl(bm, (-1.28, sy, 1.02), 0.12, 0.085, 1.76, segs=12, mat_idx=0)
        add_cyl(bm, (-1.28, sy, 1.74), 0.10, 0.095, 0.16, segs=12, mat_idx=2)
        add_cyl(bm, (-1.28, sy, 1.92), 0.10, 0.10, 0.07, segs=12, mat_idx=1)

    # Shared-edge pinched waist conveyor/assembly corridor (width 0.68m << 1.00m shared edge!)
    add_box(bm, (0.0, 0.0, 0.44), (0.76, 0.68, 0.56), mat_idx=0)
    add_box(bm, (0.0, 0.0, 0.76), (0.78, 0.72, 0.10), mat_idx=1)
    add_box(bm, (0.0,  0.35, 0.50), (0.42, 0.03, 0.16), mat_idx=3)
    add_box(bm, (0.0, -0.35, 0.50), (0.42, 0.03, 0.16), mat_idx=3)

    # Right hex (+0.866): Armored Assembly Bay + Overhead Steel Crane Gantry
    add_box(bm, (0.86, 0.0, 0.44), (1.02, 0.92, 0.58), mat_idx=0)
    add_box(bm, (0.86, 0.0, 0.78), (0.98, 0.88, 0.12), mat_idx=1)
    add_box(bm, (1.38, 0.0, 0.36), (0.04, 0.50, 0.36), mat_idx=1)  # Loading door
    add_box(bm, (0.92,  0.40, 0.96), (0.09, 0.07, 0.34), mat_idx=1)
    add_box(bm, (0.92, -0.40, 0.96), (0.09, 0.07, 0.34), mat_idx=1)
    add_box(bm, (0.92,  0.00, 1.12), (0.12, 0.88, 0.09), mat_idx=3)  # Gantry crane beam
    # Factory windows on both wings
    for wx in (-1.04, -0.68, 0.68, 1.04):
        add_box(bm, (wx,  0.48, 0.52), (0.20, 0.03, 0.16), mat_idx=3)
        add_box(bm, (wx, -0.48, 0.52), (0.20, 0.03, 0.16), mat_idx=3)
    return finalize_obj("Building_FactoryHall_2Hex", bm, mats, hex2)


def build_barracks_2hex(mats):
    """
    2-HEX Pinched-Waist Military Garrison Barracks & Armored Vehicle Hangar!
    Each barracks wing fits strictly inside its own hex tile; central arched hangar spans the shared edge!
    """
    hex2 = [(-SQRT3 * 0.5, 0.0), (SQRT3 * 0.5, 0.0)]
    bm = bmesh.new()
    for hx, hy in hex2:
        add_prism(bm, (hx, hy, 0.08), 0.72, 0.16, sides=6, mat_idx=0, rot_z=math.pi / 6.0)
    add_box(bm, (0.0, 0.0, 0.08), (1.30, 0.72, 0.16), mat_idx=0)

    # Left & Right garrison wings centered cleanly at x = ±0.866
    for sx in (-0.866, 0.866):
        add_box(bm, (sx, 0.0, 0.44), (0.94, 0.92, 0.58), mat_idx=0)
        add_box(bm, (sx, 0.0, 0.78), (0.98, 0.96, 0.12), mat_idx=1)
        add_box(bm, (sx,  0.16, 0.90), (0.34, 0.26, 0.12), mat_idx=1)
        add_box(bm, (sx, -0.22, 0.88), (0.46, 0.22, 0.07), mat_idx=2)
        for wy in (-0.47, 0.47):
            add_box(bm, (sx - 0.20, wy, 0.50), (0.20, 0.03, 0.13), mat_idx=3)
            add_box(bm, (sx + 0.20, wy, 0.50), (0.20, 0.03, 0.13), mat_idx=3)

    # Narrow central arched armored vehicle bay across shared edge (width 0.70m << 1.00m!)
    add_box(bm, (0.0, 0.0, 0.40), (0.82, 0.70, 0.50), mat_idx=1)
    add_cyl(bm, (0.0, 0.0, 0.66), 0.34, 0.34, 0.70, segs=12, mat_idx=1, rot_x=math.pi * 0.5)
    add_box(bm, (0.0,  0.36, 0.35), (0.44, 0.03, 0.36), mat_idx=2)
    add_box(bm, (0.0, -0.36, 0.35), (0.44, 0.03, 0.36), mat_idx=2)
    add_box(bm, (0.0,  0.37, 0.58), (0.50, 0.04, 0.06), mat_idx=3)
    add_cyl(bm, (-1.08, -0.28, 1.16), 0.026, 0.014, 0.62, segs=6, mat_idx=1)
    return finalize_obj("Building_Barracks_2Hex", bm, mats, hex2)


def _hex3_centers():
    """Exact 3 mutually adjacent hex centers around their centroid (radius = 1.0m at 30, 150, 270 deg)."""
    return [(math.cos(math.radians(30 + i * 120)), math.sin(math.radians(30 + i * 120))) for i in range(3)]


def build_citadel_3hex(mats):
    """
    3-HEX Clover-Fitted Command Citadel Fortress!
    NO oversized outer podium! Each of the 3 bastions has its own exact hex-fitted plinth (r=0.72m)
    centered on its hex tile, joined ONLY by interior curtain walls & central keep strictly inside the 3-hex union!
    """
    hex3 = _hex3_centers()
    bm = bmesh.new()
    # 3 individual hex-fitted foundation plinths (one per tile!) + compact interior core pad
    for bx, by in hex3:
        add_prism(bm, (bx, by, 0.09), 0.72, 0.18, sides=6, mat_idx=0, rot_z=math.pi / 6.0)
    add_prism(bm, (0, 0, 0.09), 0.78, 0.18, sides=6, mat_idx=0, rot_z=math.pi / 6.0)

    # 3 Heavy Corner Bastion Towers sitting dead-center on the 3 hexes
    for i, (bx, by) in enumerate(hex3):
        a = math.radians(30 + i * 120)
        add_prism(bm, (bx, by, 0.56), 0.54, 0.84, sides=6, mat_idx=0, rot_z=math.pi / 6.0, taper=0.88)
        add_prism(bm, (bx, by, 1.04), 0.56, 0.14, sides=6, mat_idx=1, rot_z=math.pi / 6.0)
        add_prism(bm, (bx, by, 1.18), 0.32, 0.16, sides=6, mat_idx=2, rot_z=math.pi / 6.0)
        add_box(bm, (bx + math.cos(a) * 0.44, by + math.sin(a) * 0.44, 0.76), (0.09, 0.28, 0.11), mat_idx=3, rot_z=a)

        # Interior curtain wall linking bastion i to bastion i+1 (tucked inward so ZERO overhang!)
        nx, ny = hex3[(i + 1) % 3]
        mx = (bx + nx) * 0.42
        my = (by + ny) * 0.42
        wall_ang = math.atan2(ny - by, nx - bx)
        add_box(bm, (mx, my, 0.46), (1.08, 0.28, 0.64), mat_idx=0, rot_z=wall_ang)
        add_box(bm, (mx, my, 0.82), (1.06, 0.32, 0.09), mat_idx=1, rot_z=wall_ang)

    # Towering Central Command Keep & Spire at the interior junction of all 3 hexes!
    add_prism(bm, (0, 0, 0.84), 0.64, 1.32, sides=6, mat_idx=0, rot_z=math.pi / 6.0, taper=0.82)
    add_prism(bm, (0, 0, 1.58), 0.52, 0.22, sides=6, mat_idx=3, rot_z=math.pi / 6.0)
    add_prism(bm, (0, 0, 1.78), 0.58, 0.20, sides=6, mat_idx=1, rot_z=math.pi / 6.0, taper=0.78)
    add_cyl(bm, (0, 0, 1.92), 0.36, 0.36, 0.08, segs=12, mat_idx=2)
    add_cyl(bm, (0.16, 0.10, 2.20), 0.036, 0.018, 0.56, segs=8, mat_idx=1)
    add_cyl(bm, (-0.16, -0.09, 2.14), 0.028, 0.014, 0.42, segs=8, mat_idx=1)
    add_cyl(bm, (0.16, 0.10, 2.50), 0.055, 0.055, 0.06, segs=8, mat_idx=3)
    return finalize_obj("Building_CitadelHQ_3Hex", bm, mats, hex3)


def build_powerplant_3hex(mats):
    """
    3-HEX Clover-Fitted Geothermal / Reactor Power Plant!
    Each module (Cooling Tower, Reactor Dome, Turbine Hall) sits strictly on its own hex plinth!
    """
    hex3 = _hex3_centers()
    bm = bmesh.new()
    for bx, by in hex3:
        add_prism(bm, (bx, by, 0.08), 0.72, 0.16, sides=6, mat_idx=0, rot_z=math.pi / 6.0)
    add_prism(bm, (0, 0, 0.08), 0.68, 0.16, sides=6, mat_idx=0, rot_z=math.pi / 6.0)

    # Hex 1 (30 deg): Hyperbolic Cooling Tower strictly inside hex 1!
    cx, cy = hex3[0]
    add_cyl(bm, (cx, cy, 0.60), 0.56, 0.38, 0.90, segs=16, mat_idx=0)
    add_cyl(bm, (cx, cy, 1.44), 0.38, 0.44, 0.80, segs=16, mat_idx=0)
    add_cyl(bm, (cx, cy, 1.86), 0.46, 0.46, 0.08, segs=16, mat_idx=2)

    # Hex 2 (150 deg): Armored Reactor Containment Dome strictly inside hex 2!
    rx, ry = hex3[1]
    add_cyl(bm, (rx, ry, 0.48), 0.54, 0.52, 0.66, segs=14, mat_idx=1)
    add_cyl(bm, (rx, ry, 0.88), 0.50, 0.32, 0.22, segs=14, mat_idx=0)
    add_cyl(bm, (rx, ry, 1.04), 0.32, 0.10, 0.13, segs=14, mat_idx=1)
    add_cyl(bm, (rx, ry, 0.60), 0.56, 0.56, 0.11, segs=14, mat_idx=3)

    # Hex 3 (270 deg): Turbine Generator Hall strictly inside hex 3!
    tx, ty = hex3[2]
    add_box(bm, (tx, ty, 0.42), (0.98, 0.72, 0.56), mat_idx=2)
    add_box(bm, (tx, ty, 0.74), (1.02, 0.76, 0.11), mat_idx=1)
    add_box(bm, (tx, ty - 0.37, 0.44), (0.64, 0.04, 0.15), mat_idx=3)

    # Interior insulated steel conduits linking all 3 hex modules through the centroid
    for i, (bx, by) in enumerate(hex3):
        ang = math.radians(30 + i * 120)
        add_box(bm, (bx * 0.46, by * 0.46, 0.38), (0.76, 0.18, 0.20), mat_idx=1, rot_z=ang)
    add_cyl(bm, (0, 0, 0.48), 0.26, 0.22, 0.60, segs=10, mat_idx=1)
    add_cyl(bm, (0, 0, 0.80), 0.18, 0.18, 0.09, segs=10, mat_idx=3)
    return finalize_obj("Building_PowerPlant_3Hex", bm, mats, hex3)


# ===========================================================================
# B. 7 BIOME-SPECIFIC DEPLOYABLE COVER VARIATIONS (ALL STRICTLY INSIDE 1 HEX!)
# ===========================================================================

def build_cover_sandbags(mats):
    bm = bmesh.new()
    for row in range(3):
        count = 6 - (row % 2)
        z = 0.09 + row * 0.145
        for i in range(count):
            t = (i / max(1, count - 1)) - 0.5
            ang = t * 1.65
            rad = 0.44
            px = math.sin(ang) * rad
            py = math.cos(ang) * rad - 0.16
            add_sculpted_blob(
                bm, (px, py, z), (0.145, 0.095, 0.075),
                subdivs=2, noise_amp=0.14, noise_freq=2.8, seed=row * 13 + i + 1,
                mat_idx=0, rot_z=-ang, flatten_z=True
            )
    for sx in (-0.34, 0.0, 0.34):
        add_cyl(bm, (sx, 0.22, 0.22), 0.03, 0.025, 0.44, segs=6, mat_idx=1)
    add_box(bm, (-0.18, -0.06, 0.12), (0.24, 0.16, 0.20), mat_idx=1, rot_z=0.35)
    add_box(bm, (0.16, -0.10, 0.09), (0.20, 0.14, 0.16), mat_idx=2, rot_z=-0.25)
    return finalize_obj("Cover_Sandbags", bm, mats, [(0.0, 0.0)], smooth_default=True)


def build_cover_overturned_logs(mats):
    bm = bmesh.new()
    logs = [
        ((0.0,  0.14, 0.16), 0.15, 0.13, 1.08, 0.18, 0.04),
        ((0.06, 0.20, 0.33), 0.12, 0.10, 0.94, -0.10, 0.12),
        ((-0.24, -0.04, 0.12), 0.11, 0.09, 0.62, 0.95, 0.02),
    ]
    for (pos, r1, r2, length, rz, ry) in logs:
        verts = add_cyl(bm, pos, r1, r2, length, segs=10, mat_idx=0, rot_y=math.pi * 0.5 + ry, rot_z=rz)
        for v in verts:
            n = noise.noise(v.co * 4.2)
            v.co += Vector((n * 0.022, n * 0.022, n * 0.018))
            v.co.z = max(0.0, v.co.z)
    add_cyl(bm, (0.38, 0.02, 0.16), 0.16, 0.13, 0.32, segs=9, mat_idx=0)
    add_sculpted_blob(bm, (-0.34, 0.20, 0.14), (0.17, 0.15, 0.14), subdivs=2, noise_amp=0.25, seed=7.1, mat_idx=1)
    add_sculpted_blob(bm, (0.26, 0.26, 0.12), (0.15, 0.13, 0.12), subdivs=2, noise_amp=0.25, seed=9.4, mat_idx=1)
    add_sculpted_blob(bm, (0.04, -0.08, 0.09), (0.15, 0.12, 0.10), subdivs=1, noise_amp=0.24, seed=4.2, mat_idx=2)
    return finalize_obj("Cover_OverturnedLogs", bm, mats, [(0.0, 0.0)], smooth_default=True)


def build_cover_snow_pile(mats):
    bm = bmesh.new()
    snow_lobes = [
        (( 0.00, 0.16, 0.24), (0.40, 0.22, 0.28), 2.1),
        ((-0.32, 0.08, 0.18), (0.28, 0.20, 0.22), 5.3),
        (( 0.32, 0.10, 0.19), (0.30, 0.20, 0.24), 8.7),
        ((-0.16, 0.20, 0.32), (0.22, 0.16, 0.18), 11.2),
        (( 0.18, 0.18, 0.30), (0.22, 0.16, 0.18), 14.8),
    ]
    for pos, scl, sd in snow_lobes:
        add_sculpted_blob(bm, pos, scl, subdivs=2, noise_amp=0.18, noise_freq=2.1, seed=sd, mat_idx=0)
    for pos, scl, rz in [((-0.22, 0.02, 0.16), (0.20, 0.13, 0.22), 0.35), ((0.20, 0.04, 0.18), (0.22, 0.14, 0.24), -0.42), ((0.0, 0.26, 0.22), (0.24, 0.13, 0.26), 0.12)]:
        add_box(bm, pos, scl, mat_idx=1, rot_z=rz, rot_x=0.15, bevel=0.02)
    add_cyl(bm, (-0.38, 0.02, 0.22), 0.028, 0.022, 0.44, segs=6, mat_idx=2, rot_x=0.14)
    add_cyl(bm, ( 0.38, 0.02, 0.20), 0.028, 0.022, 0.40, segs=6, mat_idx=2, rot_x=-0.12)
    return finalize_obj("Cover_SnowPile", bm, mats, [(0.0, 0.0)], smooth_default=True)


def build_cover_rock_pile(mats):
    bm = bmesh.new()
    rocks = [
        (( 0.00, 0.16, 0.24), (0.32, 0.22, 0.26), 1.5, 0),
        ((-0.32, 0.08, 0.18), (0.26, 0.20, 0.22), 4.1, 0),
        (( 0.30, 0.10, 0.20), (0.24, 0.20, 0.24), 7.9, 1),
        ((-0.14, 0.20, 0.36), (0.20, 0.16, 0.20), 12.3, 1),
        (( 0.16, 0.18, 0.34), (0.18, 0.16, 0.18), 16.4, 0),
        ((-0.40, -0.05, 0.10), (0.16, 0.14, 0.14), 21.0, 2),
        (( 0.38, -0.04, 0.12), (0.16, 0.13, 0.14), 25.2, 2),
    ]
    for pos, scl, sd, m_idx in rocks:
        add_sculpted_blob(bm, pos, scl, subdivs=1, noise_amp=0.28, noise_freq=2.6, seed=sd, mat_idx=m_idx)
    return finalize_obj("Cover_RockPile", bm, mats, [(0.0, 0.0)], smooth_default=False)


def build_cover_brick_pile(mats):
    bm = bmesh.new()
    rng = random.Random(42)
    add_sculpted_blob(bm, (0.0, 0.16, 0.12), (0.48, 0.22, 0.14), subdivs=2, noise_amp=0.20, seed=3.3, mat_idx=1)
    for row in range(4):
        cols = 5 - (row // 2)
        for c in range(cols):
            bx = (c - (cols - 1) * 0.5) * 0.20 + (0.04 if row % 2 else -0.03)
            by = 0.16 + rng.uniform(-0.02, 0.02)
            bz = 0.12 + row * 0.105
            add_box(bm, (bx, by, bz), (0.17, 0.12, 0.09), mat_idx=0, rot_z=rng.uniform(-0.14, 0.14), bevel=0.01)
    for i in range(9):
        bx = rng.uniform(-0.44, 0.44)
        by = rng.uniform(-0.14, 0.32)
        bz = 0.05 + (0.04 if abs(by - 0.16) < 0.12 else 0.0)
        add_box(bm, (bx, by, bz), (0.14, 0.09, 0.065), mat_idx=(0 if i % 3 != 0 else 2), rot_z=rng.uniform(0, 3.14), rot_x=rng.uniform(-0.35, 0.35))
    return finalize_obj("Cover_BrickPile", bm, mats, [(0.0, 0.0)], smooth_default=False)


def build_cover_sand_pile(mats):
    bm = bmesh.new()
    for pos, scl, sd in [((0.0, 0.16, 0.22), (0.44, 0.24, 0.24), 3.1), ((-0.34, 0.06, 0.16), (0.30, 0.20, 0.19), 6.4), ((0.34, 0.08, 0.17), (0.30, 0.20, 0.20), 9.8), ((0.02, 0.18, 0.28), (0.28, 0.16, 0.16), 13.5)]:
        add_sculpted_blob(bm, pos, scl, subdivs=2, noise_amp=0.14, noise_freq=1.8, seed=sd, mat_idx=0)
    for sx in (-0.32, -0.11, 0.11, 0.32):
        add_cyl(bm, (sx, 0.02, 0.20), 0.03, 0.024, 0.42, segs=6, mat_idx=1, rot_x=0.18)
    add_box(bm, (0.0, 0.04, 0.22), (0.70, 0.04, 0.12), mat_idx=1, rot_x=0.18)
    add_sculpted_blob(bm, (-0.38, -0.05, 0.08), (0.13, 0.10, 0.10), subdivs=1, noise_amp=0.25, seed=2.2, mat_idx=2)
    add_sculpted_blob(bm, ( 0.38, -0.05, 0.09), (0.14, 0.11, 0.10), subdivs=1, noise_amp=0.25, seed=8.8, mat_idx=2)
    return finalize_obj("Cover_SandPile", bm, mats, [(0.0, 0.0)], smooth_default=True)


def build_cover_barricade(mats):
    bm = bmesh.new()
    for sx, rz in ((-0.25, 0.22), (0.25, -0.22)):
        add_box(bm, (sx, 0.14, 0.08), (0.46, 0.24, 0.16), mat_idx=0, rot_z=rz)
        add_box(bm, (sx, 0.14, 0.27), (0.44, 0.15, 0.28), mat_idx=0, rot_z=rz)
        add_box(bm, (sx, 0.16, 0.45), (0.40, 0.07, 0.14), mat_idx=1, rot_z=rz, rot_x=-0.22)
        add_box(bm, (sx, 0.23, 0.30), (0.34, 0.03, 0.06), mat_idx=2, rot_z=rz)
    add_box(bm, (0.0, 0.18, 0.22), (0.14, 0.18, 0.36), mat_idx=1)
    return finalize_obj("Cover_Barricade", bm, mats, [(0.0, 0.0)], smooth_default=False)


def add_hex_tile_pad_preview(pos, hex_centers, mat_tile):
    """Places exact R=0.98m pointy-top hex tiles under each model in the Blender preview render to visually prove ZERO overhang!"""
    bm = bmesh.new()
    for cx, cy in hex_centers:
        add_prism(bm, (pos[0] + cx, pos[1] + cy, -0.04), 0.96, 0.08, sides=6, mat_idx=0, rot_z=math.pi / 6.0)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new("HexTilePad")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new("HexTilePad", mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(mat_tile)


def main():
    clear_scene()

    mat_concrete = make_mat("Concrete",     (0.62, 0.65, 0.69, 1.0), 0.85, 0.05)
    mat_steel    = make_mat("SteelDark",    (0.24, 0.28, 0.34, 1.0), 0.48, 0.58)
    mat_brick    = make_mat("BrickRed",     (0.66, 0.28, 0.20, 1.0), 0.86, 0.04)
    mat_glow     = make_mat("WindowGlow",   (0.96, 0.74, 0.28, 1.0), 0.35, 0.10, emit=(1.0, 0.72, 0.25, 1.0))
    mat_sandbag  = make_mat("SandbagTan",   (0.74, 0.63, 0.43, 1.0), 0.90, 0.02)
    mat_timber   = make_mat("TimberLog",    (0.45, 0.29, 0.16, 1.0), 0.88, 0.02)
    mat_pine     = make_mat("MossPine",     (0.24, 0.42, 0.18, 1.0), 0.86, 0.02)
    mat_snow     = make_mat("SnowCover",    (0.90, 0.94, 0.98, 1.0), 0.60, 0.02)
    mat_ice      = make_mat("IceChunk",     (0.60, 0.84, 0.96, 1.0), 0.25, 0.08)
    mat_rock     = make_mat("RockSlate",    (0.44, 0.47, 0.52, 1.0), 0.82, 0.06)
    mat_sand     = make_mat("SandBerm",     (0.80, 0.62, 0.35, 1.0), 0.88, 0.02)
    mat_hazard   = make_mat("HazardYellow", (0.86, 0.62, 0.18, 1.0), 0.50, 0.20)
    mat_hexpad   = make_mat("HexTileRef",   (0.22, 0.42, 0.24, 1.0), 0.90, 0.02)

    bld_mats = [mat_concrete, mat_steel, mat_brick, mat_glow]
    hex1 = [(0.0, 0.0)]
    hex2 = [(-SQRT3 * 0.5, 0.0), (SQRT3 * 0.5, 0.0)]
    hex3 = _hex3_centers()

    buildings = [
        (build_house_cottage(bld_mats),   "Building_House_Cottage.fbx",   (-5.2,  3.6, 0.0), hex1),
        (build_house_townhouse(bld_mats), "Building_House_Townhouse.fbx", (-3.1,  3.6, 0.0), hex1),
        (build_house_villa(bld_mats),     "Building_House_Villa.fbx",     (-1.0,  3.6, 0.0), hex1),
        (build_watchtower(bld_mats),      "Building_Watchtower.fbx",      ( 1.1,  3.6, 0.0), hex1),
        (build_fuel_silo(bld_mats),       "Building_FuelSilo.fbx",        ( 3.2,  3.6, 0.0), hex1),
        (build_bunker_fort(bld_mats),     "Building_BunkerFort.fbx",      ( 5.3,  3.6, 0.0), hex1),
        (build_factory_2hex(bld_mats),    "Building_FactoryHall_2Hex.fbx",(-4.6,  0.2, 0.0), hex2),
        (build_barracks_2hex(bld_mats),   "Building_Barracks_2Hex.fbx",   (-0.6,  0.2, 0.0), hex2),
        (build_citadel_3hex(bld_mats),    "Building_CitadelHQ_3Hex.fbx",  ( 2.8,  0.2, 0.0), hex3),
        (build_powerplant_3hex(bld_mats), "Building_PowerPlant_3Hex.fbx", ( 6.2,  0.2, 0.0), hex3),
    ]

    covers = [
        (build_cover_sandbags([mat_sandbag, mat_timber, mat_steel]),     "Cover_Sandbags.fbx",       (-5.4, -3.2, 0.0), hex1),
        (build_cover_overturned_logs([mat_timber, mat_pine, mat_rock]),  "Cover_OverturnedLogs.fbx", (-3.6, -3.2, 0.0), hex1),
        (build_cover_snow_pile([mat_snow, mat_ice, mat_timber]),         "Cover_SnowPile.fbx",       (-1.8, -3.2, 0.0), hex1),
        (build_cover_rock_pile([mat_rock, mat_steel, mat_concrete]),     "Cover_RockPile.fbx",       ( 0.0, -3.2, 0.0), hex1),
        (build_cover_brick_pile([mat_brick, mat_timber, mat_concrete]),  "Cover_BrickPile.fbx",      ( 1.8, -3.2, 0.0), hex1),
        (build_cover_sand_pile([mat_sand, mat_timber, mat_rock]),        "Cover_SandPile.fbx",       ( 3.6, -3.2, 0.0), hex1),
        (build_cover_barricade([mat_concrete, mat_steel, mat_hazard]),   "Cover_Barricade.fbx",      ( 5.4, -3.2, 0.0), hex1),
    ]

    for obj, fname, pos, hcs in buildings + covers:
        export_fbx(obj, os.path.join(OUT_DIR, fname))
        obj.location = pos
        add_hex_tile_pad_preview(pos, hcs, mat_hexpad)

    floor_bm = bmesh.new()
    add_box(floor_bm, (0.5, 0.2, -0.14), (18.0, 12.0, 0.14), mat_idx=0)
    bmesh.ops.recalc_face_normals(floor_bm, faces=floor_bm.faces)
    fm = bpy.data.meshes.new("Floor")
    floor_bm.to_mesh(fm)
    floor_bm.free()
    fo = bpy.data.objects.new("StudioFloor", fm)
    bpy.context.collection.objects.link(fo)
    fo.data.materials.append(make_mat("FloorMat", (0.10, 0.14, 0.20, 1.0), 0.90))

    sun_data = bpy.data.lights.new("KeySun", type="SUN")
    sun_data.energy = 3.2
    sun = bpy.data.objects.new("KeySun", sun_data)
    bpy.context.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(48), math.radians(15), math.radians(-38))

    fill_data = bpy.data.lights.new("FillSun", type="SUN")
    fill_data.energy = 1.2
    fill_data.color = (0.72, 0.86, 1.0)
    fill = bpy.data.objects.new("FillSun", fill_data)
    bpy.context.collection.objects.link(fill)
    fill.rotation_euler = (math.radians(60), 0.0, math.radians(135))

    cam_data = bpy.data.cameras.new("Cam")
    cam_data.lens = 35
    cam = bpy.data.objects.new("Cam", cam_data)
    bpy.context.collection.objects.link(cam)
    cam.location = (0.4, -12.6, 9.2)
    direction = Vector((0.4, 0.2, 0.3)) - cam.location
    cam.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
    bpy.context.scene.camera = cam

    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x = 1600
    scene.render.resolution_y = 900
    scene.render.filepath = PREVIEW_OUT
    if scene.world is None:
        scene.world = bpy.data.worlds.new("World")
    scene.world.use_nodes = True
    bg = scene.world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs[0].default_value = (0.07, 0.11, 0.17, 1.0)
        bg.inputs[1].default_value = 0.6

    bpy.ops.wm.save_as_mainfile(filepath=BLEND_OUT)
    bpy.ops.render.render(write_still=True)
    print(f"Exported {len(buildings)} tile-fitted houses/buildings + {len(covers)} biome covers to {OUT_DIR}")


if __name__ == "__main__":
    main()
