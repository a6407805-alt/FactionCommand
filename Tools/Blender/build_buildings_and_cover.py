"""
FactionCommand — Blender 5.3 3D Multi-Hex Buildings & Biome Deployable Cover Generator
Run headless:
    "C:\Program Files\Blender Foundation\Blender 5.3\blender.exe" --background --python Tools/Blender/build_buildings_and_cover.py

Outputs (Assets/Resources/HexMeshes/):
  Multi-type 3D Buildings (1-Hex, 2-Hex, and 3-Hex footprints):
    - Building_Watchtower.fbx        (1-Hex fortified command watchtower + radar dish)
    - Building_FuelSilo.fbx          (1-Hex industrial twin fuel silos + smokestack)
    - Building_BunkerFort.fbx        (1-Hex sloped casemate pillbox fort)
    - Building_FactoryHall_2Hex.fbx  (2-Hex sawtooth munitions factory + twin smokestacks)
    - Building_Barracks_2Hex.fbx     (2-Hex garrison barracks + armored vehicle bay)
    - Building_CitadelHQ_3Hex.fbx    (3-Hex triangular command citadel fortress complex)
    - Building_PowerPlant_3Hex.fbx   (3-Hex cooling tower + turbine hall + reactor complex)

  7 Biome-Specific Deployable Cover Variations:
    - Cover_Sandbags.fbx             (stacked burlap sandbag breastwork + ammo crate)
    - Cover_OverturnedLogs.fbx       (fallen/overturned mossy timber logs + stump)
    - Cover_SnowPile.fbx             (packed snowbank drift + glacial ice chunks)
    - Cover_RockPile.fbx             (stacked jagged slate boulder cairn wall)
    - Cover_BrickPile.fbx            (crumbled red masonry brick rubble wall)
    - Cover_SandPile.fbx             (heaped desert sand berm + timber stakes)
    - Cover_Barricade.fbx            (deployable concrete jersey barriers + steel shields)

Material slot conventions:
  Buildings (4 slots): [0]=Concrete, [1]=SteelDark, [2]=BrickRed/Accent, [3]=WindowGlow/Hazard
  Covers    (3 slots): [0]=PrimaryCoverMat, [1]=SecondaryAccentMat, [2]=DetailTrimMat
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
    faces = list({f for v in verts for f in v.link_faces})
    for f in faces:
        f.material_index = mat_idx
    if bevel > 0.0:
        edges = list({e for v in verts for e in v.link_edges})
        bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=1, affect="EDGES", clamp_overlap=True)
    return verts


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
    for v in res["verts"]:
        for f in v.link_faces:
            f.material_index = mat_idx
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


def finalize_obj(name, bm, mats, smooth_default=False):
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
# A. 3D ARCHITECTURAL BUILDINGS (1-HEX, 2-HEX, AND 3-HEX MULTI-TILE!)
# Slots: [0]=Concrete, [1]=SteelDark, [2]=BrickRed/Accent, [3]=WindowGlow/Hazard
# ===========================================================================

def build_watchtower(mats):
    """1-Hex Fortified Command Watchtower (~2.15m tall)."""
    bm = bmesh.new()
    # Hexagonal armored foundation plinth
    add_prism(bm, (0, 0, 0.14), 0.72, 0.28, sides=6, mat_idx=0, taper=0.92)
    # Tapered lower bunker shaft
    add_prism(bm, (0, 0, 0.72), 0.46, 0.96, sides=8, mat_idx=0, taper=0.80)
    # 4 Steel corner buttresses
    for i in range(4):
        a = i * math.pi * 0.5 + math.pi * 0.25
        add_box(bm, (math.cos(a) * 0.40, math.sin(a) * 0.40, 0.56), (0.14, 0.14, 0.92), mat_idx=1, rot_z=a)
    # Cantilevered observation balcony deck
    add_prism(bm, (0, 0, 1.26), 0.62, 0.14, sides=8, mat_idx=1)
    # Observation glass/slit band (glowing tactical amber!)
    add_prism(bm, (0, 0, 1.44), 0.50, 0.22, sides=8, mat_idx=3)
    # Corner window mullions + armored roof cap
    for i in range(8):
        a = i * math.pi * 0.25
        add_box(bm, (math.cos(a) * 0.50, math.sin(a) * 0.50, 1.44), (0.07, 0.07, 0.26), mat_idx=1, rot_z=a)
    add_prism(bm, (0, 0, 1.62), 0.64, 0.14, sides=8, mat_idx=0, taper=0.88)
    add_prism(bm, (0, 0, 1.73), 0.44, 0.10, sides=8, mat_idx=1)
    # Radar dish + tall comm spire
    add_cyl(bm, (0.14, 0.0, 1.98), 0.035, 0.02, 0.48, segs=8, mat_idx=1)
    add_cyl(bm, (-0.16, 0.08, 1.92), 0.18, 0.04, 0.08, segs=12, mat_idx=2, rot_y=0.65)
    add_cyl(bm, (0.14, 0.0, 2.24), 0.05, 0.05, 0.07, segs=8, mat_idx=3)
    return finalize_obj("Building_Watchtower", bm, mats)


def build_fuel_silo(mats):
    """1-Hex Industrial Fuel Refinery & Twin Silo Complex."""
    bm = bmesh.new()
    # Concrete containment bund slab
    add_prism(bm, (0, 0, 0.08), 0.76, 0.16, sides=6, mat_idx=0)
    # Two ribbed cylindrical fuel tanks
    for sx in (-0.28, 0.26):
        add_cyl(bm, (sx, -0.06, 0.54), 0.26, 0.26, 0.78, segs=16, mat_idx=1)
        add_cyl(bm, (sx, -0.06, 0.96), 0.25, 0.12, 0.10, segs=16, mat_idx=0)
        # Hazard/red industrial stripe band
        add_cyl(bm, (sx, -0.06, 0.72), 0.272, 0.272, 0.11, segs=16, mat_idx=2)
    # Overhead catwalk & pipe bridge linking tanks
    add_box(bm, (0.0, -0.06, 0.88), (0.58, 0.12, 0.07), mat_idx=0)
    add_cyl(bm, (0.0, 0.22, 0.34), 0.06, 0.06, 0.60, segs=10, mat_idx=1, rot_y=math.pi * 0.5)
    # Pump house shack + glowing control panel
    add_box(bm, (-0.12, 0.34, 0.28), (0.48, 0.30, 0.32), mat_idx=0)
    add_box(bm, (-0.12, 0.50, 0.32), (0.20, 0.03, 0.10), mat_idx=3)
    # Tall refinery exhaust smokestack
    add_cyl(bm, (0.34, 0.32, 0.80), 0.10, 0.07, 1.32, segs=12, mat_idx=2)
    add_cyl(bm, (0.34, 0.32, 1.48), 0.09, 0.09, 0.08, segs=12, mat_idx=1)
    return finalize_obj("Building_FuelSilo", bm, mats)


def build_bunker_fort(mats):
    """1-Hex Heavy Reinforced Casemate Pillbox & Radar Fort."""
    bm = bmesh.new()
    # Heavy sloped hexagonal casemate base
    add_prism(bm, (0, 0, 0.18), 0.78, 0.36, sides=6, mat_idx=0, taper=0.84)
    # Upper armored roof deck
    add_prism(bm, (0, 0, 0.48), 0.64, 0.26, sides=6, mat_idx=0, taper=0.86)
    # Recessed glowing horizontal firing embrasures on 3 front faces
    for a_deg in (0, 60, -60, 180):
        a = math.radians(a_deg)
        add_box(bm, (math.cos(a) * 0.56, math.sin(a) * 0.56, 0.46), (0.10, 0.34, 0.10), mat_idx=3, rot_z=a)
        add_box(bm, (math.cos(a) * 0.54, math.sin(a) * 0.54, 0.56), (0.16, 0.42, 0.07), mat_idx=1, rot_z=a)
    # Armored gun cupola + twin antennae
    add_cyl(bm, (0.0, 0.0, 0.72), 0.28, 0.22, 0.22, segs=10, mat_idx=1)
    add_box(bm, (0.0, 0.0, 0.85), (0.24, 0.24, 0.07), mat_idx=2)
    add_cyl(bm, (-0.28, -0.20, 0.88), 0.025, 0.015, 0.56, segs=6, mat_idx=1)
    add_cyl(bm, (-0.22, -0.28, 0.80), 0.020, 0.012, 0.40, segs=6, mat_idx=1)
    return finalize_obj("Building_BunkerFort", bm, mats)


def build_factory_2hex(mats):
    """
    2-HEX Industrial Munitions Foundry!
    Centered at (0,0,0), spanning two adjacent hex centers at x = -0.866 and x = +0.866!
    Total footprint ~2.80m x 1.32m so it cleanly occupies BOTH hex tiles!
    """
    bm = bmesh.new()
    # Full 2-hex concrete foundation apron spanning both tiles
    add_box(bm, (0.0, 0.0, 0.10), (2.78, 1.30, 0.20), mat_idx=0)
    # Main brick-and-concrete factory hall body
    add_box(bm, (-0.18, 0.0, 0.56), (2.10, 1.12, 0.74), mat_idx=2)
    # Concrete structural pilasters along long walls
    for px in (-1.15, -0.65, -0.15, 0.35, 0.85):
        add_box(bm, (px, 0.57, 0.56), (0.14, 0.08, 0.76), mat_idx=0)
        add_box(bm, (px, -0.57, 0.56), (0.14, 0.08, 0.76), mat_idx=0)
    # Iconic 3-bay sawtooth industrial roof ridges
    for rx in (-0.82, -0.18, 0.46):
        add_box(bm, (rx, 0.0, 1.06), (0.56, 1.14, 0.28), mat_idx=1, rot_y=0.28)
        # Glowing factory clerestory skylight strip
        add_box(bm, (rx + 0.24, 0.0, 1.08), (0.06, 0.98, 0.16), mat_idx=3)
    # Loading dock & armored garage bay on the +X hex side
    add_box(bm, (1.06, 0.0, 0.44), (0.54, 0.94, 0.52), mat_idx=0)
    add_box(bm, (1.34, 0.0, 0.38), (0.05, 0.58, 0.38), mat_idx=1)
    # Overhead steel crane gantry frame on +X side
    add_box(bm, (1.08, 0.48, 0.76), (0.10, 0.08, 0.64), mat_idx=1)
    add_box(bm, (1.08, -0.48, 0.76), (0.10, 0.08, 0.64), mat_idx=1)
    add_box(bm, (1.08, 0.0, 1.06), (0.14, 1.04, 0.10), mat_idx=3)
    # Twin tall industrial smokestacks on the -X hex side
    for sy in (-0.32, 0.32):
        add_cyl(bm, (-1.16, sy, 1.10), 0.15, 0.10, 1.92, segs=12, mat_idx=0)
        add_cyl(bm, (-1.16, sy, 1.88), 0.12, 0.11, 0.18, segs=12, mat_idx=2)
        add_cyl(bm, (-1.16, sy, 2.08), 0.12, 0.12, 0.08, segs=12, mat_idx=1)
    # Glowing factory floor windows
    for wx in (-0.90, -0.40, 0.10, 0.60):
        add_box(bm, (wx, 0.57, 0.62), (0.24, 0.04, 0.18), mat_idx=3)
        add_box(bm, (wx, -0.57, 0.62), (0.24, 0.04, 0.18), mat_idx=3)
    return finalize_obj("Building_FactoryHall_2Hex", bm, mats)


def build_barracks_2hex(mats):
    """
    2-HEX Military Garrison Barracks & Armored Hangar!
    Centered at (0,0,0), spanning two adjacent hex centers (-0.866 and +0.866).
    """
    bm = bmesh.new()
    # Armored foundation plinth
    add_box(bm, (0.0, 0.0, 0.09), (2.74, 1.28, 0.18), mat_idx=0)
    # Left & Right garrison wing blocks
    for sx in (-0.84, 0.84):
        add_box(bm, (sx, 0.0, 0.48), (0.96, 1.06, 0.64), mat_idx=0)
        # Beveled armored steel roof cap + rooftop HVAC unit
        add_box(bm, (sx, 0.0, 0.86), (1.02, 1.12, 0.14), mat_idx=1)
        add_box(bm, (sx, 0.18, 0.99), (0.36, 0.30, 0.14), mat_idx=1)
        add_box(bm, (sx, -0.24, 0.97), (0.50, 0.24, 0.08), mat_idx=2)
        # Barracks glowing viewports
        for wy in (-0.54, 0.54):
            add_box(bm, (sx - 0.22, wy, 0.54), (0.22, 0.04, 0.14), mat_idx=3)
            add_box(bm, (sx + 0.22, wy, 0.54), (0.22, 0.04, 0.14), mat_idx=3)
    # Central arched armored vehicle hangar linking the two wings
    add_box(bm, (0.0, 0.0, 0.44), (0.76, 0.96, 0.56), mat_idx=1)
    add_cyl(bm, (0.0, 0.0, 0.72), 0.38, 0.38, 0.96, segs=12, mat_idx=1, rot_x=math.pi * 0.5)
    # Twin dark hangar doors + hazard lintel
    add_box(bm, (0.0, 0.49, 0.38), (0.50, 0.04, 0.40), mat_idx=2)
    add_box(bm, (0.0, -0.49, 0.38), (0.50, 0.04, 0.40), mat_idx=2)
    add_box(bm, (0.0, 0.50, 0.62), (0.58, 0.05, 0.07), mat_idx=3)
    # Comms mast on left wing
    add_cyl(bm, (-1.10, -0.34, 1.24), 0.03, 0.015, 0.66, segs=6, mat_idx=1)
    return finalize_obj("Building_Barracks_2Hex", bm, mats)


def build_citadel_3hex(mats):
    """
    3-HEX Command Citadel Fortress Complex!
    Centered on the centroid of a 3-hex triangular cluster (each hex center at radius 1.0m, 120 deg apart!).
    3 heavy corner bastions + curtain walls + towering central command keep!
    """
    bm = bmesh.new()
    # Triangular-hexagonal citadel podium bridging all 3 hex tiles
    add_prism(bm, (0, 0, 0.12), 1.56, 0.24, sides=6, mat_idx=0, rot_z=math.pi / 6.0)
    # 3 Heavy Corner Bastion Towers sitting right over the 3 hex centers (radius 0.96m, 120 deg apart)
    for i in range(3):
        a = math.radians(30 + i * 120)
        bx, by = math.cos(a) * 0.92, math.sin(a) * 0.92
        add_prism(bm, (bx, by, 0.62), 0.58, 0.92, sides=6, mat_idx=0, taper=0.88)
        add_prism(bm, (bx, by, 1.14), 0.60, 0.16, sides=6, mat_idx=1)
        # Turret parapet + glowing bastion slit
        add_prism(bm, (bx, by, 1.28), 0.34, 0.18, sides=6, mat_idx=2)
        add_box(bm, (bx + math.cos(a) * 0.48, by + math.sin(a) * 0.48, 0.84), (0.10, 0.32, 0.12), mat_idx=3, rot_z=a)
        # Thick curtain wall connecting bastion i to bastion i+1
        a2 = math.radians(30 + ((i + 1) % 3) * 120)
        mx = (bx + math.cos(a2) * 0.92) * 0.5
        my = (by + math.sin(a2) * 0.92) * 0.5
        wall_ang = math.atan2(math.sin(a2) - math.sin(a), math.cos(a2) - math.cos(a))
        add_box(bm, (mx, my, 0.50), (1.18, 0.34, 0.72), mat_idx=0, rot_z=wall_ang)
        add_box(bm, (mx, my, 0.90), (1.16, 0.38, 0.10), mat_idx=1, rot_z=wall_ang)
    # Towering Central Command Keep & Spire
    add_prism(bm, (0, 0, 0.88), 0.72, 1.38, sides=6, mat_idx=0, taper=0.82)
    add_prism(bm, (0, 0, 1.66), 0.58, 0.24, sides=6, mat_idx=3)
    add_prism(bm, (0, 0, 1.88), 0.66, 0.22, sides=6, mat_idx=1, taper=0.78)
    # Helipad / orbital relay crown
    add_cyl(bm, (0, 0, 2.04), 0.40, 0.40, 0.08, segs=12, mat_idx=2)
    add_cyl(bm, (0.18, 0.12, 2.32), 0.04, 0.02, 0.58, segs=8, mat_idx=1)
    add_cyl(bm, (-0.18, -0.10, 2.26), 0.03, 0.015, 0.44, segs=8, mat_idx=1)
    add_cyl(bm, (0.18, 0.12, 2.62), 0.06, 0.06, 0.07, segs=8, mat_idx=3)
    return finalize_obj("Building_CitadelHQ_3Hex", bm, mats)


def build_powerplant_3hex(mats):
    """
    3-HEX Geothermal / Reactor Power Plant Complex!
    Spans 3 mutually adjacent hexes: Cooling Tower + Armored Reactor Dome + Turbine Hall!
    """
    bm = bmesh.new()
    # Concrete industrial foundation pad bridging all 3 hexes
    add_prism(bm, (0, 0, 0.10), 1.54, 0.20, sides=6, mat_idx=0, rot_z=math.pi / 6.0)

    # Hex 1 (30 deg): Iconic Hyperbolic Cooling Tower (2 stacked tapered cones)
    a0 = math.radians(30)
    cx, cy = math.cos(a0) * 0.86, math.sin(a0) * 0.86
    add_cyl(bm, (cx, cy, 0.64), 0.62, 0.42, 0.96, segs=16, mat_idx=0)
    add_cyl(bm, (cx, cy, 1.54), 0.42, 0.48, 0.86, segs=16, mat_idx=0)
    add_cyl(bm, (cx, cy, 1.98), 0.50, 0.50, 0.08, segs=16, mat_idx=2)

    # Hex 2 (150 deg): Armored Reactor Containment Dome with glowing energy rings!
    a1 = math.radians(150)
    rx, ry = math.cos(a1) * 0.86, math.sin(a1) * 0.86
    add_cyl(bm, (rx, ry, 0.52), 0.58, 0.56, 0.72, segs=14, mat_idx=1)
    add_cyl(bm, (rx, ry, 0.96), 0.55, 0.34, 0.24, segs=14, mat_idx=0)
    add_cyl(bm, (rx, ry, 1.14), 0.34, 0.12, 0.14, segs=14, mat_idx=1)
    add_cyl(bm, (rx, ry, 0.66), 0.60, 0.60, 0.12, segs=14, mat_idx=3)

    # Hex 3 (270 deg): Turbine Generator Hall + Transformer Yard
    a2 = math.radians(270)
    tx, ty = math.cos(a2) * 0.84, math.sin(a2) * 0.84
    add_box(bm, (tx, ty, 0.46), (1.16, 0.78, 0.62), mat_idx=2)
    add_box(bm, (tx, ty, 0.82), (1.20, 0.82, 0.12), mat_idx=1)
    add_box(bm, (tx, ty - 0.40, 0.48), (0.76, 0.04, 0.16), mat_idx=3)

    # Heavy insulated steel steam/coolant conduits linking all 3 hex installations at center
    for ang in (a0, a1, a2):
        add_box(bm, (math.cos(ang) * 0.44, math.sin(ang) * 0.44, 0.42), (0.76, 0.20, 0.22), mat_idx=1, rot_z=ang)
    add_cyl(bm, (0, 0, 0.52), 0.30, 0.26, 0.66, segs=10, mat_idx=1)
    add_cyl(bm, (0, 0, 0.88), 0.20, 0.20, 0.10, segs=10, mat_idx=3)
    return finalize_obj("Building_PowerPlant_3Hex", bm, mats)


# ===========================================================================
# B. 7 BIOME-SPECIFIC DEPLOYABLE COVER VARIATIONS
# Slots: [0]=PrimaryCoverMat, [1]=SecondaryAccentMat, [2]=DetailTrimMat
# ===========================================================================

def build_cover_sandbags(mats):
    """Curved stacked burlap sandbag breastwork + ammo crate (Grass / Plains / Deployable)."""
    bm = bmesh.new()
    # Two-tier curved arc of individual sculpted pillowy sandbags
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
    # Wooden support stakes + ammo crate tucked behind the sandbag arc
    for sx in (-0.34, 0.0, 0.34):
        add_cyl(bm, (sx, 0.22, 0.22), 0.03, 0.025, 0.44, segs=6, mat_idx=1)
    add_box(bm, (-0.18, -0.06, 0.12), (0.24, 0.16, 0.20), mat_idx=1, rot_z=0.35)
    add_box(bm, (0.16, -0.10, 0.09), (0.20, 0.14, 0.16), mat_idx=2, rot_z=-0.25)
    return finalize_obj("Cover_Sandbags", bm, mats, smooth_default=True)


def build_cover_overturned_logs(mats):
    """Fallen/overturned mossy timber logs wedged against a cut stump (Forest / Swamp)."""
    bm = bmesh.new()
    # Main heavy overturned log + stacked second log + slanted bracing log
    logs = [
        ((0.0,  0.14, 0.16), 0.16, 0.14, 1.18, 0.18, 0.04),
        ((0.06, 0.22, 0.34), 0.13, 0.11, 1.02, -0.10, 0.12),
        ((-0.26, -0.04, 0.12), 0.12, 0.10, 0.68, 0.95, 0.02),
    ]
    for (pos, r1, r2, length, rz, ry) in logs:
        verts = add_cyl(bm, pos, r1, r2, length, segs=10, mat_idx=0, rot_y=math.pi * 0.5 + ry, rot_z=rz)
        for v in verts:
            n = noise.noise(v.co * 4.2)
            v.co += Vector((n * 0.022, n * 0.022, n * 0.018))
            v.co.z = max(0.0, v.co.z)
    # Cut tree stump anchor + mossy forest shrub tufts
    add_cyl(bm, (0.42, 0.02, 0.16), 0.17, 0.14, 0.32, segs=9, mat_idx=0)
    add_sculpted_blob(bm, (-0.36, 0.22, 0.14), (0.18, 0.16, 0.14), subdivs=2, noise_amp=0.25, seed=7.1, mat_idx=1)
    add_sculpted_blob(bm, (0.28, 0.28, 0.12), (0.16, 0.14, 0.12), subdivs=2, noise_amp=0.25, seed=9.4, mat_idx=1)
    # Loose bark/rock wedge
    add_sculpted_blob(bm, (0.04, -0.08, 0.09), (0.16, 0.12, 0.10), subdivs=1, noise_amp=0.24, seed=4.2, mat_idx=2)
    return finalize_obj("Cover_OverturnedLogs", bm, mats, smooth_default=True)


def build_cover_snow_pile(mats):
    """Wind-carved packed snowbank breastwork reinforced with ice chunks (SnowPeak / FrozenIce / Winter)."""
    bm = bmesh.new()
    # Sweeping crescent snow drift mound
    snow_lobes = [
        (( 0.00, 0.18, 0.24), (0.42, 0.24, 0.28), 2.1),
        ((-0.34, 0.08, 0.18), (0.30, 0.22, 0.22), 5.3),
        (( 0.34, 0.10, 0.19), (0.32, 0.22, 0.24), 8.7),
        ((-0.16, 0.22, 0.32), (0.24, 0.18, 0.18), 11.2),
        (( 0.18, 0.20, 0.30), (0.24, 0.18, 0.18), 14.8),
    ]
    for pos, scl, sd in snow_lobes:
        add_sculpted_blob(bm, pos, scl, subdivs=2, noise_amp=0.18, noise_freq=2.1, seed=sd, mat_idx=0)
    # Crystalline blue-white glacial ice blocks embedded in the breastwork
    ice_blocks = [
        ((-0.24, 0.02, 0.16), (0.22, 0.14, 0.24), 0.35),
        (( 0.22, 0.04, 0.18), (0.24, 0.15, 0.26), -0.42),
        (( 0.00, 0.28, 0.22), (0.26, 0.14, 0.28), 0.12),
    ]
    for pos, scl, rz in ice_blocks:
        add_box(bm, pos, scl, mat_idx=1, rot_z=rz, rot_x=0.15, bevel=0.025)
    # Frozen timber marker stakes
    add_cyl(bm, (-0.42, 0.02, 0.22), 0.028, 0.022, 0.44, segs=6, mat_idx=2, rot_x=0.14)
    add_cyl(bm, (0.42, 0.02, 0.20), 0.028, 0.022, 0.40, segs=6, mat_idx=2, rot_x=-0.12)
    return finalize_obj("Cover_SnowPile", bm, mats, smooth_default=True)


def build_cover_rock_pile(mats):
    """Jagged stacked slate boulder cairn & scree barricade (Highland / Ravine / Volcano)."""
    bm = bmesh.new()
    rocks = [
        (( 0.00, 0.16, 0.24), (0.34, 0.24, 0.26), 1.5, 0),
        ((-0.34, 0.08, 0.18), (0.28, 0.22, 0.22), 4.1, 0),
        (( 0.32, 0.10, 0.20), (0.26, 0.22, 0.24), 7.9, 1),
        ((-0.14, 0.22, 0.36), (0.22, 0.18, 0.20), 12.3, 1),
        (( 0.16, 0.20, 0.34), (0.20, 0.18, 0.18), 16.4, 0),
        ((-0.44, -0.06, 0.10), (0.18, 0.15, 0.14), 21.0, 2),
        (( 0.40, -0.04, 0.12), (0.18, 0.14, 0.14), 25.2, 2),
    ]
    for pos, scl, sd, m_idx in rocks:
        add_sculpted_blob(bm, pos, scl, subdivs=1, noise_amp=0.28, noise_freq=2.6, seed=sd, mat_idx=m_idx)
    return finalize_obj("Cover_RockPile", bm, mats, smooth_default=False)


def build_cover_brick_pile(mats):
    """Crumbled red-clay masonry brick rubble wall & broken mortar blocks (Badlands / Urban)."""
    bm = bmesh.new()
    rng = random.Random(42)
    # Rubble earth mound base
    add_sculpted_blob(bm, (0.0, 0.16, 0.12), (0.52, 0.24, 0.14), subdivs=2, noise_amp=0.20, seed=3.3, mat_idx=1)
    # Jagged half-collapsed brick wall section (staggered brick courses)
    for row in range(4):
        cols = 5 - (row // 2)
        for c in range(cols):
            bx = (c - (cols - 1) * 0.5) * 0.21 + (0.05 if row % 2 else -0.04)
            by = 0.18 + rng.uniform(-0.02, 0.02)
            bz = 0.12 + row * 0.105
            add_box(bm, (bx, by, bz), (0.18, 0.13, 0.092), mat_idx=0, rot_z=rng.uniform(-0.14, 0.14), bevel=0.01)
    # Scattered toppled individual bricks & concrete mortar chunks in front/behind
    for i in range(9):
        bx = rng.uniform(-0.48, 0.48)
        by = rng.uniform(-0.16, 0.34)
        bz = 0.05 + (0.04 if abs(by - 0.16) < 0.12 else 0.0)
        m_i = 0 if i % 3 != 0 else 2
        add_box(bm, (bx, by, bz), (0.15, 0.09, 0.065), mat_idx=m_i, rot_z=rng.uniform(0, 3.14), rot_x=rng.uniform(-0.35, 0.35))
    return finalize_obj("Cover_BrickPile", bm, mats, smooth_default=False)


def build_cover_sand_pile(mats):
    """Sculpted wind-heaped desert sand berm / foxhole parapet with timber stakes (Sand / SandDune)."""
    bm = bmesh.new()
    berms = [
        (( 0.00, 0.16, 0.22), (0.48, 0.26, 0.24), 3.1),
        ((-0.36, 0.06, 0.16), (0.32, 0.22, 0.19), 6.4),
        (( 0.36, 0.08, 0.17), (0.32, 0.22, 0.20), 9.8),
        (( 0.02, 0.20, 0.28), (0.30, 0.18, 0.16), 13.5),
    ]
    for pos, scl, sd in berms:
        add_sculpted_blob(bm, pos, scl, subdivs=2, noise_amp=0.14, noise_freq=1.8, seed=sd, mat_idx=0)
    # Wooden fascine retaining stakes & cross-plank holding back the sand berm
    for sx in (-0.34, -0.12, 0.12, 0.34):
        add_cyl(bm, (sx, 0.02, 0.20), 0.032, 0.026, 0.42, segs=6, mat_idx=1, rot_x=0.18)
    add_box(bm, (0.0, 0.04, 0.22), (0.76, 0.04, 0.12), mat_idx=1, rot_x=0.18)
    # Small sandstone rocks anchoring the flanks
    add_sculpted_blob(bm, (-0.42, -0.06, 0.08), (0.14, 0.11, 0.10), subdivs=1, noise_amp=0.25, seed=2.2, mat_idx=2)
    add_sculpted_blob(bm, (0.42, -0.05, 0.09), (0.15, 0.12, 0.10), subdivs=1, noise_amp=0.25, seed=8.8, mat_idx=2)
    return finalize_obj("Cover_SandPile", bm, mats, smooth_default=True)


def build_cover_barricade(mats):
    """Deployable tactical Aegis concrete jersey barriers + steel blast shield + hazard stripe."""
    bm = bmesh.new()
    # Two angled heavy concrete jersey barrier blocks
    for sx, rz in ((-0.26, 0.22), (0.26, -0.22)):
        # Wide foot base + tapered concrete barrier wall
        add_box(bm, (sx, 0.14, 0.08), (0.50, 0.26, 0.16), mat_idx=0, rot_z=rz)
        add_box(bm, (sx, 0.14, 0.27), (0.48, 0.16, 0.28), mat_idx=0, rot_z=rz)
        # Angled steel ballistic shield top lip
        add_box(bm, (sx, 0.16, 0.45), (0.44, 0.07, 0.14), mat_idx=1, rot_z=rz, rot_x=-0.22)
        # Yellow tactical hazard stripe bar
        add_box(bm, (sx, 0.23, 0.30), (0.36, 0.03, 0.06), mat_idx=2, rot_z=rz)
    # Center steel connector brace & sandbag footing
    add_box(bm, (0.0, 0.18, 0.22), (0.14, 0.18, 0.36), mat_idx=1)
    return finalize_obj("Cover_Barricade", bm, mats, smooth_default=False)


def main():
    clear_scene()

    mat_concrete = make_mat("Concrete",     (0.56, 0.59, 0.62, 1.0), 0.85, 0.05)
    mat_steel    = make_mat("SteelDark",    (0.24, 0.28, 0.34, 1.0), 0.48, 0.58)
    mat_brick    = make_mat("BrickRed",     (0.62, 0.27, 0.19, 1.0), 0.86, 0.04)
    mat_glow     = make_mat("WindowGlow",   (0.95, 0.72, 0.28, 1.0), 0.35, 0.10, emit=(1.0, 0.72, 0.25, 1.0))
    mat_sandbag  = make_mat("SandbagTan",   (0.72, 0.62, 0.42, 1.0), 0.90, 0.02)
    mat_timber   = make_mat("TimberLog",    (0.43, 0.28, 0.16, 1.0), 0.88, 0.02)
    mat_pine     = make_mat("MossPine",     (0.24, 0.42, 0.18, 1.0), 0.86, 0.02)
    mat_snow     = make_mat("SnowCover",    (0.88, 0.92, 0.96, 1.0), 0.60, 0.02)
    mat_ice      = make_mat("IceChunk",     (0.60, 0.84, 0.96, 1.0), 0.25, 0.08)
    mat_rock     = make_mat("RockSlate",    (0.42, 0.45, 0.49, 1.0), 0.82, 0.06)
    mat_sand     = make_mat("SandBerm",     (0.80, 0.62, 0.35, 1.0), 0.88, 0.02)
    mat_hazard   = make_mat("HazardYellow", (0.86, 0.62, 0.18, 1.0), 0.50, 0.20)

    bld_mats = [mat_concrete, mat_steel, mat_brick, mat_glow]

    buildings = [
        (build_watchtower(bld_mats),     "Building_Watchtower.fbx",      (-4.2,  3.2, 0.0)),
        (build_fuel_silo(bld_mats),      "Building_FuelSilo.fbx",        (-2.0,  3.2, 0.0)),
        (build_bunker_fort(bld_mats),    "Building_BunkerFort.fbx",      ( 0.2,  3.2, 0.0)),
        (build_factory_2hex(bld_mats),   "Building_FactoryHall_2Hex.fbx",( 3.2,  3.2, 0.0)),
        (build_barracks_2hex(bld_mats),  "Building_Barracks_2Hex.fbx",   (-3.6,  0.0, 0.0)),
        (build_citadel_3hex(bld_mats),   "Building_CitadelHQ_3Hex.fbx",  ( 0.4,  0.0, 0.0)),
        (build_powerplant_3hex(bld_mats),"Building_PowerPlant_3Hex.fbx", ( 4.2,  0.0, 0.0)),
    ]

    covers = [
        (build_cover_sandbags([mat_sandbag, mat_timber, mat_steel]),     "Cover_Sandbags.fbx",       (-4.5, -3.2, 0.0)),
        (build_cover_overturned_logs([mat_timber, mat_pine, mat_rock]),  "Cover_OverturnedLogs.fbx", (-3.0, -3.2, 0.0)),
        (build_cover_snow_pile([mat_snow, mat_ice, mat_timber]),         "Cover_SnowPile.fbx",       (-1.5, -3.2, 0.0)),
        (build_cover_rock_pile([mat_rock, mat_steel, mat_concrete]),     "Cover_RockPile.fbx",       ( 0.0, -3.2, 0.0)),
        (build_cover_brick_pile([mat_brick, mat_timber, mat_concrete]),  "Cover_BrickPile.fbx",      ( 1.5, -3.2, 0.0)),
        (build_cover_sand_pile([mat_sand, mat_timber, mat_rock]),        "Cover_SandPile.fbx",       ( 3.0, -3.2, 0.0)),
        (build_cover_barricade([mat_concrete, mat_steel, mat_hazard]),   "Cover_Barricade.fbx",      ( 4.5, -3.2, 0.0)),
    ]

    for obj, fname, pos in buildings + covers:
        export_fbx(obj, os.path.join(OUT_DIR, fname))
        obj.location = pos

    # Diorama preview lighting + camera so we can inspect all 14 Blender models!
    ground_bm = bmesh.new()
    add_box(ground_bm, (0.0, 0.0, -0.08), (15.0, 11.0, 0.16), mat_idx=0)
    finalize_obj("StudioFloor", ground_bm, [make_mat("Floor", (0.14, 0.18, 0.24, 1.0), 0.90)])

    sun_data = bpy.data.lights.new("KeySun", type="SUN")
    sun_data.energy = 3.2
    sun = bpy.data.objects.new("KeySun", sun_data)
    bpy.context.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(48), math.radians(15), math.radians(-38))

    fill_data = bpy.data.lights.new("FillSun", type="SUN")
    fill_data.energy = 1.1
    fill_data.color = (0.68, 0.82, 1.0)
    fill = bpy.data.objects.new("FillSun", fill_data)
    bpy.context.collection.objects.link(fill)
    fill.rotation_euler = (math.radians(60), 0.0, math.radians(135))

    cam_data = bpy.data.cameras.new("Cam")
    cam_data.lens = 36
    cam = bpy.data.objects.new("Cam", cam_data)
    bpy.context.collection.objects.link(cam)
    cam.location = (0.0, -11.5, 8.2)
    direction = Vector((0.0, 0.0, 0.4)) - cam.location
    cam.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
    bpy.context.scene.camera = cam

    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 720
    scene.render.filepath = PREVIEW_OUT
    if scene.world is None:
        scene.world = bpy.data.worlds.new("World")
    scene.world.use_nodes = True
    bg = scene.world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs[0].default_value = (0.08, 0.12, 0.18, 1.0)
        bg.inputs[1].default_value = 0.6

    bpy.ops.wm.save_as_mainfile(filepath=BLEND_OUT)
    bpy.ops.render.render(write_still=True)
    print(f"Exported {len(buildings)} buildings + {len(covers)} biome covers to {OUT_DIR}")


if __name__ == "__main__":
    main()
