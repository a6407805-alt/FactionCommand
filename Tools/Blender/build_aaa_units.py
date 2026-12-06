"""
FactionCommand — Blender 5.3 AAA Hard-Surface Sci-Fi Military Unit Generator
Run headless:
    "C:\Program Files\Blender Foundation\Blender 5.3\blender.exe" --background --python Tools/Blender/build_aaa_units.py

Exports 12 high-detail multi-material FBX models to Assets/Resources/UnitMeshes/:
  1. Unit_Infantry_Rifleman.fbx     (AAA Shock Trooper in beveled power armor + pulse bullpup rifle)
  2. Unit_Infantry_Marksman.fbx     (Recon Sniper with tactical cowl/hood + long rail sniper rifle + optic)
  3. Unit_Tank_Hull.fbx             (2-Hex Heavy MBT hull: sloped glacis, road wheels, ERA side skirts, louvers)
  4. Unit_Tank_Turret.fbx           (Separate rotating wedge turret: 120mm rail-cannon, bore evacuator, muzzle brake, cupola)
  5. Unit_Air_Gunship.fbx           (AAA Twin-VTOL Strike Fighter/Gunship: swept wings, missile pods, chin gun, V-tail)
  6. Unit_Orbital_Cruiser.fbx       (3-Hex Sovereign Orbital Battlecruiser: twin MAC prows, dorsal citadel, 4 turrets, 4 ion drives)
  7. Unit_Orbital_Lifter.fbx        (Delta-wing Ground-to-Orbit Drop-Lifter shuttle with vector nozzles)
  8. Unit_Walker_Mech.fbx           (Reverse-jointed Heavy Siege Battlemech with rotary cannon + missile pod + claw)
  9. Unit_Naval_Destroyer.fbx       (Stealth tumblehome Aegis Guided-Missile Warship + dual deck turrets + radar mast)
 10. Unit_Underground_Mole.fbx      (Armored Subterranean Crawler chassis with heavy treads + floodlights)
 11. Unit_Underground_DrillCone.fbx (Separate spinning helical-fluted tungsten auger drill head)
 12. Unit_Command_HQ.fbx            (Fortified Hexagonal Command Citadel Bastion + holo-dome + beacon spire)

Convention:
  - Nose / Facing = +Y in Blender, Up = +Z in Blender, Origin = ground/pivot center.
  - 4 Material Slots on EVERY mesh (order preserved):
      [0] BodyMat   (Primary Faction Armor)
      [1] AccentMat (Brass / Trim / Reactive Plates / Stripes)
      [2] DarkMat   (Gunmetal Steel / Tracks / Barrels / Chassis)
      [3] GlowMat   (Emissive Visors / Thrusters / MAC Core / Bridge Glass)
"""

import math
import os
import bpy
import bmesh
from mathutils import Vector, Matrix

PROJECT_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT_DIR = os.path.join(PROJECT_ROOT, "Assets", "Resources", "UnitMeshes")
BLEND_OUT = os.path.join(PROJECT_ROOT, "Tools", "Blender", "AAA_Units.blend")
PREVIEW_OUT = os.path.join(PROJECT_ROOT, "Tools", "Blender", "aaa_units_preview.png")
os.makedirs(OUT_DIR, exist_ok=True)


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
            bsdf.inputs["Emission Strength"].default_value = 3.2
    return mat


def apply_box_uvs(bm, scale=0.8):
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
    """Creates a clean tapered armored prism / glacis / sloped turret hull."""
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
    quads = [
        (0, 3, 2, 1),  # bottom
        (4, 5, 6, 7),  # top
        (0, 1, 5, 4),  # back
        (2, 3, 7, 6),  # front
        (1, 2, 6, 5),  # right
        (3, 0, 4, 7),  # left
    ]
    for q in quads:
        try:
            f = bm.faces.new([vs[i] for i in q])
            f.material_index = mat_idx
        except ValueError:
            pass
    return vs


def add_cyl(bm, center, r1, r2, height, segs=14, mat_idx=0, rx=0.0, ry=0.0, rz=0.0, smooth=True):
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


def ensure_all_4_slots_used(bm):
    """Guarantees all 4 material indices (0..3) always exist in submesh order in FBX export."""
    used = {f.material_index for f in bm.faces}
    for idx in range(4):
        if idx not in used:
            add_box(bm, (0.0, 0.0, 0.05), (0.002, 0.002, 0.002), mat_idx=idx)


def finalize_unit(name, bm, mats):
    ensure_all_4_slots_used(bm)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    apply_box_uvs(bm, scale=0.8)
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


# ===========================================================================
# 1. AAA INFANTRY: SHOCK TROOPER RIFLEMAN & RECON MARKSMAN SNIPER
# ===========================================================================

def _build_trooper_body(bm, is_marksman=False):
    # Beveled tactical miniature hex plinth base
    add_cyl(bm, (0, 0, 0.025), 0.34, 0.31, 0.05, segs=6, mat_idx=2, smooth=False)
    add_cyl(bm, (0, 0, 0.055), 0.28, 0.27, 0.015, segs=6, mat_idx=1, smooth=False)

    # Armored combat boots, greaves, knee pads & articulated thighs (athletic firing stance!)
    for sx, dy, tilt in ((-0.105, -0.03, 0.06), (0.105, 0.04, -0.05)):
        add_box(bm, (sx, dy + 0.04, 0.095), (0.105, 0.17, 0.08), mat_idx=2, bevel=0.015)  # Boot
        add_wedge(bm, (sx, dy, 0.23), (0.10, 0.11), (0.115, 0.125), 0.21, mat_idx=0, rx=tilt)  # Greave armor
        add_box(bm, (sx, dy + 0.06, 0.335), (0.09, 0.055, 0.075), mat_idx=1, bevel=0.012)  # Knee guard
        add_wedge(bm, (sx, dy - 0.01, 0.44), (0.115, 0.12), (0.125, 0.135), 0.19, mat_idx=0, rx=-tilt)  # Thigh plate

    # Pelvis & tactical utility belt with ammo pouches
    add_box(bm, (0, 0, 0.54), (0.27, 0.16, 0.09), mat_idx=2, bevel=0.015)
    for px in (-0.13, -0.06, 0.06, 0.13):
        add_box(bm, (px, 0.085, 0.545), (0.055, 0.04, 0.065), mat_idx=1, bevel=0.008)

    # Angular beveled sci-fi power armor chest cuirass + abdominal plates
    add_wedge(bm, (0, 0.01, 0.69), (0.25, 0.17), (0.33, 0.22), 0.26, top_offset_y=0.02, mat_idx=0)
    add_wedge(bm, (0, 0.115, 0.72), (0.22, 0.05), (0.26, 0.03), 0.18, mat_idx=1)  # Pectoral armor plate
    add_box(bm, (0, 0.135, 0.74), (0.08, 0.03, 0.045), mat_idx=3)  # Sternum HUD status core

    # Dorsal power/thruster backpack + angled comm antenna
    add_wedge(bm, (0, -0.145, 0.72), (0.22, 0.12), (0.25, 0.10), 0.25, mat_idx=2)
    add_cyl(bm, (-0.07, -0.19, 0.64), 0.032, 0.04, 0.08, segs=10, mat_idx=3, rx=0.25)
    add_cyl(bm, ( 0.07, -0.19, 0.64), 0.032, 0.04, 0.08, segs=10, mat_idx=3, rx=0.25)
    add_cyl(bm, (-0.11, -0.16, 0.96), 0.010, 0.006, 0.28, segs=6, mat_idx=1, rx=-0.12)

    # Layered sculpted shoulder pauldrons
    for sx, rz in ((-0.215, 0.22), (0.215, -0.22)):
        add_wedge(bm, (sx, 0.01, 0.79), (0.14, 0.18), (0.10, 0.14), 0.13, mat_idx=1, ry=sx * 1.4)
        add_box(bm, (sx * 1.03, 0.01, 0.73), (0.10, 0.13, 0.08), mat_idx=0, bevel=0.015)

    # Armored neck collar + Spartan/ODST-style angular combat helmet + recessed glowing panoramic visor
    add_cyl(bm, (0, 0.01, 0.855), 0.085, 0.075, 0.06, segs=10, mat_idx=2)
    add_sphere(bm, (0, 0.015, 0.945), (0.108, 0.122, 0.108), subdivs=2, mat_idx=0)
    add_wedge(bm, (0, 0.03, 1.015), (0.14, 0.19), (0.09, 0.14), 0.065, mat_idx=1)  # Helmet brow/crest
    add_wedge(bm, (0, 0.108, 0.945), (0.135, 0.05), (0.155, 0.04), 0.062, mat_idx=3)  # Glowing visor!
    add_box(bm, (0, 0.102, 0.885), (0.11, 0.07, 0.05), mat_idx=2, bevel=0.01)  # Respirator chin guard

    if is_marksman:
        # Tactical recon hood/cape shoulder cloak!
        add_wedge(bm, (0, -0.12, 0.62), (0.34, 0.06), (0.28, 0.08), 0.42, mat_idx=1, rx=0.22)

    # Articulated arms gripping the weapon cleanly forward (+Y)
    add_box(bm, ( 0.18, 0.12, 0.66), (0.085, 0.22, 0.085), mat_idx=2, rx=0.18, rz=0.18, bevel=0.014)
    add_box(bm, (-0.15, 0.15, 0.65), (0.082, 0.24, 0.082), mat_idx=2, rx=0.12, rz=-0.42, bevel=0.014)


def build_infantry_rifleman(mats):
    bm = bmesh.new()
    _build_trooper_body(bm, is_marksman=False)
    # Detailed Bullpup Pulse Assault Rifle held forward (+Y)
    add_box(bm, (0.08, 0.26, 0.67), (0.065, 0.42, 0.105), mat_idx=2, bevel=0.01)  # Receiver & stock
    add_box(bm, (0.08, 0.34, 0.73), (0.055, 0.24, 0.045), mat_idx=1, bevel=0.008)  # Top optic rail shroud
    add_cyl(bm, (0.08, 0.54, 0.68), 0.024, 0.020, 0.24, segs=10, mat_idx=2, rx=math.pi * 0.5)  # Main barrel
    add_cyl(bm, (0.08, 0.48, 0.635), 0.022, 0.022, 0.16, segs=8, mat_idx=1, rx=math.pi * 0.5)  # Under-barrel launcher
    add_box(bm, (0.08, 0.30, 0.765), (0.038, 0.09, 0.032), mat_idx=3)  # Holo sight glow
    add_box(bm, (0.08, 0.64, 0.68), (0.038, 0.05, 0.042), mat_idx=1)  # Muzzle brake
    return finalize_unit("Unit_Infantry_Rifleman", bm, mats)


def build_infantry_marksman(mats):
    bm = bmesh.new()
    _build_trooper_body(bm, is_marksman=True)
    # Long-Barreled Rail Sniper Rifle with bipod & glowing magnetic rails
    add_box(bm, (0.07, 0.28, 0.68), (0.06, 0.44, 0.095), mat_idx=2, bevel=0.01)
    add_box(bm, (0.07, 0.62, 0.69), (0.05, 0.42, 0.055), mat_idx=0, bevel=0.008)  # Rail shroud
    add_box(bm, (0.07, 0.68, 0.69), (0.056, 0.32, 0.018), mat_idx=3)  # Glowing rail coil strip!
    add_cyl(bm, (0.07, 0.88, 0.69), 0.018, 0.016, 0.20, segs=8, mat_idx=2, rx=math.pi * 0.5)  # Suppressor/brake
    add_cyl(bm, (0.07, 0.34, 0.765), 0.026, 0.030, 0.22, segs=10, mat_idx=1, rx=math.pi * 0.5)  # Sniper scope
    add_cyl(bm, (0.07, 0.455, 0.765), 0.024, 0.024, 0.015, segs=10, mat_idx=3, rx=math.pi * 0.5)  # Glowing lens
    return finalize_unit("Unit_Infantry_Marksman", bm, mats)


# ===========================================================================
# 2. AAA HEAVY MAIN BATTLE TANK (2-HEX HULL + SEPARATE ARTICULATED TURRET!)
# ===========================================================================

def build_tank_hull(mats):
    bm = bmesh.new()
    # Dual heavy armored track pods + individual road wheels + armored ERA skirts!
    for sx in (-0.58, 0.58):
        # Upper & lower track run + sloped front/rear idlers
        add_wedge(bm, (sx, 0.30, 0.24), (0.32, 1.88), (0.34, 2.22), 0.36, mat_idx=2)
        # 5 individual beveled road wheels visible along lower outer track
        for wy in (-0.42, -0.06, 0.30, 0.66, 1.02):
            add_cyl(bm, (sx * 1.04, wy, 0.16), 0.13, 0.13, 0.30, segs=12, mat_idx=1, ry=math.pi * 0.5)
            add_cyl(bm, (sx * 1.06, wy, 0.16), 0.06, 0.06, 0.31, segs=8, mat_idx=2, ry=math.pi * 0.5)
        # Heavy angled side armor fender + 4 reactive ERA armor blocks
        add_wedge(bm, (sx * 1.05, 0.30, 0.38), (0.36, 2.18), (0.30, 2.10), 0.18, mat_idx=0)
        for ey in (-0.28, 0.10, 0.48, 0.86):
            add_box(bm, (sx * 1.32, ey, 0.32), (0.07, 0.30, 0.18), mat_idx=1, bevel=0.012)

    # Sloped composite armored main hull chassis + sharp wedge front glacis
    add_wedge(bm, (0.0, 0.24, 0.38), (0.94, 1.96), (0.88, 1.72), 0.38, top_offset_y=-0.10, mat_idx=0)
    add_wedge(bm, (0.0, 1.24, 0.32), (0.92, 0.52), (0.84, 0.18), 0.30, top_offset_y=-0.15, mat_idx=1)  # Sloped glacis!
    # Twin recessed glowing armored headlights + driver periscope visor
    for hx in (-0.34, 0.34):
        add_box(bm, (hx, 1.44, 0.36), (0.14, 0.06, 0.08), mat_idx=3)
    add_box(bm, (0.0, 1.06, 0.54), (0.28, 0.10, 0.06), mat_idx=3)
    # Rear louvered engine deck + twin armored exhaust mufflers + stowage rack
    for ly in (-0.42, -0.26, -0.10):
        add_box(bm, (0.0, ly, 0.585), (0.72, 0.09, 0.04), mat_idx=2)
    for ex in (-0.34, 0.34):
        add_cyl(bm, (ex, -0.78, 0.44), 0.08, 0.08, 0.24, segs=10, mat_idx=2, rx=math.pi * 0.5)
    add_cyl(bm, (0.0, 0.38, 0.60), 0.42, 0.40, 0.08, segs=16, mat_idx=2)  # Turret ring race
    return finalize_unit("Unit_Tank_Hull", bm, mats)


def build_tank_turret(mats):
    """Separate rotating turret centered at (0,0,0) pivot (mounted at local (0, 0.66, 0.38) in Unity)."""
    bm = bmesh.new()
    # Sleek modern wedge-cheek composite turret housing + rear bustle rack
    add_wedge(bm, (0.0, 0.04, 0.16), (0.86, 1.08), (0.68, 0.88), 0.34, top_offset_y=-0.06, mat_idx=0)
    add_wedge(bm, (0.0, 0.62, 0.15), (0.74, 0.32), (0.48, 0.14), 0.28, top_offset_y=-0.08, mat_idx=1)  # Wedge front cheeks
    add_box(bm, (0.0, -0.60, 0.18), (0.72, 0.24, 0.24), mat_idx=2, bevel=0.02)  # Bustle ammo rack
    # Commander cupola + CITV glowing thermal sight pod + coaxial MG + twin comm whips
    add_cyl(bm, (-0.18, -0.10, 0.37), 0.16, 0.14, 0.10, segs=10, mat_idx=1)
    add_box(bm, (0.20, 0.16, 0.38), (0.14, 0.16, 0.12), mat_idx=2, bevel=0.01)
    add_box(bm, (0.20, 0.25, 0.38), (0.10, 0.03, 0.07), mat_idx=3)  # Thermal optic glow
    add_cyl(bm, (-0.30, -0.44, 0.56), 0.012, 0.008, 0.52, segs=6, mat_idx=2)
    add_cyl(bm, ( 0.30, -0.44, 0.50), 0.012, 0.008, 0.40, segs=6, mat_idx=2)
    # Smoke grenade discharger clusters on both turret cheeks
    for sx in (-0.42, 0.42):
        add_box(bm, (sx, 0.22, 0.20), (0.08, 0.18, 0.10), mat_idx=2, rz=sx * 0.4)
    # Armored gun mantlet + 120mm Rifled Rail-Cannon with thermal sleeve, bore evacuator & slotted muzzle brake!
    add_box(bm, (0.0, 0.68, 0.16), (0.34, 0.22, 0.20), mat_idx=2, bevel=0.02)
    add_cyl(bm, (0.0, 1.18, 0.17), 0.075, 0.062, 0.96, segs=12, mat_idx=2, rx=math.pi * 0.5)  # Main barrel
    add_cyl(bm, (0.0, 1.06, 0.17), 0.102, 0.102, 0.24, segs=12, mat_idx=1, rx=math.pi * 0.5)  # Bore evacuator
    add_box(bm, (0.0, 1.68, 0.17), (0.16, 0.18, 0.13), mat_idx=1, bevel=0.015)  # Slotted muzzle brake
    add_box(bm, (0.0, 1.32, 0.22), (0.04, 0.54, 0.025), mat_idx=3)  # Rail accelerator glow strip
    return finalize_unit("Unit_Tank_Turret", bm, mats)


# ===========================================================================
# 3. AAA PLANE / VTOL STRIKE FIGHTER & ATTACK GUNSHIP
# ===========================================================================

def build_air_gunship(mats):
    bm = bmesh.new()
    # Sleek faceted stealth fuselage + sharp armored nose cone
    add_wedge(bm, (0.0, 0.05, 0.05), (0.68, 1.72), (0.50, 1.48), 0.40, mat_idx=0)
    add_wedge(bm, (0.0, 1.12, 0.00), (0.56, 0.68), (0.18, 0.20), 0.28, top_offset_y=-0.20, mat_idx=0)
    add_wedge(bm, (0.0, -1.06, 0.08), (0.52, 0.66), (0.32, 0.58), 0.30, mat_idx=2)  # Rear tail boom

    # Angular glowing armored cockpit canopy + chin twin-barrel rotary autocannon!
    add_wedge(bm, (0.0, 0.62, 0.29), (0.44, 0.72), (0.28, 0.44), 0.20, top_offset_y=-0.06, mat_idx=3)
    add_box(bm, (0.0, 0.66, 0.31), (0.05, 0.52, 0.21), mat_idx=2)  # Canopy spine strut
    add_cyl(bm, (0.0, 1.02, -0.18), 0.11, 0.09, 0.16, segs=10, mat_idx=2)  # Chin turret mount
    add_cyl(bm, (-0.04, 1.32, -0.20), 0.022, 0.020, 0.48, segs=8, mat_idx=2, rx=math.pi * 0.5)
    add_cyl(bm, ( 0.04, 1.32, -0.20), 0.022, 0.020, 0.48, segs=8, mat_idx=2, rx=math.pi * 0.5)

    # Swept forward-canted attack wings + wingtip winglets + twin missile pods!
    for sx in (-1.0, 1.0):
        # Main wing root + swept wing spar
        add_box(bm, (sx * 0.86, -0.06, 0.08), (1.28, 0.58, 0.08), mat_idx=0, rz=-sx * 0.24, ry=sx * 0.06, bevel=0.015)
        add_box(bm, (sx * 1.18, -0.14, 0.09), (0.64, 0.24, 0.09), mat_idx=1, rz=-sx * 0.24)  # Faction wing stripe!
        # Wingtip canted winglet
        add_box(bm, (sx * 1.48, -0.24, 0.22), (0.06, 0.40, 0.28), mat_idx=1, ry=-sx * 0.30)
        # Under-wing rocket/missile pod pylon
        add_cyl(bm, (sx * 0.78, 0.04, -0.10), 0.105, 0.095, 0.56, segs=10, mat_idx=2, rx=math.pi * 0.5)
        add_cyl(bm, (sx * 0.78, 0.33, -0.10), 0.09, 0.02, 0.12, segs=10, mat_idx=1, rx=math.pi * 0.5)
        # Twin heavy VTOL vector-thrust engine nacelles with glowing plasma intakes & nozzles!
        add_box(bm, (sx * 1.18, -0.18, 0.02), (0.34, 0.78, 0.28), mat_idx=2, bevel=0.03)
        add_box(bm, (sx * 1.18,  0.22, 0.02), (0.26, 0.05, 0.20), mat_idx=3)  # Intake glow
        add_cyl(bm, (sx * 1.18, -0.58, 0.02), 0.12, 0.15, 0.18, segs=12, mat_idx=3, rx=math.pi * 0.5)  # Thruster bell!
        # Twin canted V-Tail stabilizers!
        add_box(bm, (sx * 0.34, -1.14, 0.34), (0.07, 0.52, 0.48), mat_idx=1, ry=-sx * 0.42, bevel=0.012)

    # Dorsal engine spine + twin main afterburner exhausts
    add_box(bm, (0.0, -0.22, 0.28), (0.38, 1.05, 0.14), mat_idx=1, bevel=0.02)
    for ex in (-0.14, 0.14):
        add_cyl(bm, (ex, -1.40, 0.08), 0.10, 0.12, 0.16, segs=12, mat_idx=3, rx=math.pi * 0.5)
    return finalize_unit("Unit_Air_Gunship", bm, mats)


# ===========================================================================
# 4. AAA ORBITAL CAPITAL WARSHIP (3-HEX SOVEREIGN BATTLECRUISER) & LIFTER
# ===========================================================================

def build_orbital_cruiser(mats):
    """3-Hex Sovereign Orbital Battlecruiser — twin armored prow pincers + spinal MAC railgun + 4 turrets + 4 ion drives!"""
    bm = bmesh.new()
    # Central armored keel & reactor spine (~3.5m long!)
    add_wedge(bm, (0.0, 0.0, 0.0), (1.16, 2.75), (0.94, 2.40), 0.56, mat_idx=0)
    # Armored lateral hull sponsons & bulkhead armor ribs
    for sx in (-0.72, 0.72):
        add_wedge(bm, (sx, -0.10, -0.02), (0.44, 2.05), (0.34, 1.72), 0.42, mat_idx=1)
        for ry in (-0.75, -0.25, 0.25, 0.75):
            add_box(bm, (sx * 1.24, ry, 0.0), (0.10, 0.16, 0.34), mat_idx=2)

    # Iconic twin armored forward prow pincers flanking a glowing spinal MAC Railgun accelerator!
    for sx in (-0.36, 0.36):
        add_wedge(bm, (sx, 1.54, 0.02), (0.34, 1.18), (0.26, 0.96), 0.46, mat_idx=0)
        add_box(bm, (sx * 1.12, 1.66, 0.08), (0.14, 0.78, 0.26), mat_idx=1, bevel=0.02)
    add_box(bm, (0.0, 1.48, 0.02), (0.24, 1.25, 0.18), mat_idx=2)  # MAC Railgun barrel trough
    add_box(bm, (0.0, 1.56, 0.04), (0.14, 1.18, 0.08), mat_idx=3)  # Glowing MAC plasma accelerator!

    # Tiered Dorsal Citadel Command Bridge Tower + glowing panoramic bridge windows + sensor spire
    add_wedge(bm, (0.0, -0.58, 0.48), (0.76, 1.05), (0.58, 0.82), 0.44, mat_idx=0)
    add_wedge(bm, (0.0, -0.66, 0.82), (0.58, 0.68), (0.46, 0.50), 0.28, mat_idx=1)
    add_box(bm, (0.0, -0.34, 0.84), (0.42, 0.08, 0.11), mat_idx=3)  # Panoramic bridge glass!
    add_cyl(bm, (0.0, -0.76, 1.18), 0.045, 0.022, 0.52, segs=8, mat_idx=2)  # Orbital sensor mast
    add_box(bm, (0.0, -0.76, 1.26), (0.44, 0.06, 0.06), mat_idx=1)
    add_sphere(bm, (0.0, -0.76, 1.45), (0.06, 0.06, 0.06), subdivs=1, mat_idx=3)

    # 4 Broadside Twin-Barrel Orbital Defense Turrets (2 port, 2 starboard)
    for sx in (-0.56, 0.56):
        for ty in (0.35, -0.35):
            add_cyl(bm, (sx, ty, 0.30), 0.14, 0.12, 0.12, segs=8, mat_idx=2)
            add_cyl(bm, (sx + sx * 0.16, ty, 0.32), 0.025, 0.022, 0.28, segs=6, mat_idx=1, ry=math.pi * 0.5)

    # 4 Massive Glowing Ion-Drive Engine Bells at stern + armored stern cowlings
    add_box(bm, (0.0, -1.42, 0.0), (1.36, 0.34, 0.52), mat_idx=2, bevel=0.03)
    for ex, ez in ((-0.46, 0.08), (0.46, 0.08), (-0.24, -0.14), (0.24, -0.14)):
        add_cyl(bm, (ex, -1.64, ez), 0.16, 0.21, 0.26, segs=12, mat_idx=2, rx=math.pi * 0.5)
        add_cyl(bm, (ex, -1.76, ez), 0.14, 0.14, 0.06, segs=12, mat_idx=3, rx=math.pi * 0.5)
    return finalize_unit("Unit_Orbital_Cruiser", bm, mats)


def build_orbital_lifter(mats):
    """Delta-Wing Transatmospheric Orbital Drop-Lifter Shuttle."""
    bm = bmesh.new()
    # Sleek lifting-body fuselage + heat-shielded nose
    add_wedge(bm, (0.0, 0.04, 0.42), (0.64, 1.48), (0.44, 1.20), 0.38, mat_idx=0)
    add_wedge(bm, (0.0, 0.96, 0.38), (0.50, 0.52), (0.16, 0.18), 0.26, top_offset_y=-0.16, mat_idx=1)
    add_wedge(bm, (0.0, 0.50, 0.64), (0.36, 0.52), (0.24, 0.32), 0.16, mat_idx=3)  # Cockpit canopy
    # Swept delta orbital wings + vertical twin tails + landing struts
    for sx in (-1.0, 1.0):
        add_box(bm, (sx * 0.64, -0.20, 0.34), (0.94, 0.72, 0.07), mat_idx=1, rz=-sx * 0.42, bevel=0.014)
        add_box(bm, (sx * 0.72, -0.44, 0.56), (0.06, 0.42, 0.40), mat_idx=0, ry=-sx * 0.22)
        add_cyl(bm, (sx * 0.38, 0.08, 0.14), 0.04, 0.05, 0.28, segs=8, mat_idx=2)
        add_box(bm, (sx * 0.38, 0.08, 0.02), (0.16, 0.22, 0.04), mat_idx=2)
    add_cyl(bm, (0.0, 0.68, 0.14), 0.04, 0.05, 0.28, segs=8, mat_idx=2)
    # Twin main plasma lifter engine bells
    for ex in (-0.18, 0.18):
        add_cyl(bm, (ex, -0.78, 0.40), 0.13, 0.16, 0.22, segs=12, mat_idx=2, rx=math.pi * 0.5)
        add_cyl(bm, (ex, -0.90, 0.40), 0.11, 0.11, 0.05, segs=12, mat_idx=3, rx=math.pi * 0.5)
    return finalize_unit("Unit_Orbital_Lifter", bm, mats)


# ===========================================================================
# 5. AAA SIEGE WALKER MECH, NAVAL DESTROYER, MOLE DRILL & COMMAND HQ
# ===========================================================================

def build_walker_mech(mats):
    bm = bmesh.new()
    # Wide armored talon feet + reverse-jointed hydraulic mech legs
    for sx in (-0.34, 0.34):
        add_box(bm, (sx, 0.08, 0.06), (0.26, 0.42, 0.12), mat_idx=2, bevel=0.02)
        add_box(bm, (sx, -0.02, 0.30), (0.18, 0.20, 0.42), mat_idx=0, rx=-0.22, bevel=0.02)  # Lower shin
        add_cyl(bm, (sx, -0.08, 0.48), 0.11, 0.11, 0.24, segs=10, mat_idx=1, ry=math.pi * 0.5)  # Knee piston
        add_box(bm, (sx, 0.02, 0.66), (0.20, 0.22, 0.34), mat_idx=2, rx=0.25, bevel=0.02)  # Upper thigh
    # Pelvis turntable + heavy angular battlemech torso cockpit + glowing optic slit
    add_cyl(bm, (0, 0, 0.82), 0.34, 0.30, 0.14, segs=10, mat_idx=2)
    add_wedge(bm, (0, 0.04, 1.14), (0.86, 0.78), (0.74, 0.64), 0.56, mat_idx=0)
    add_wedge(bm, (0, 0.42, 1.16), (0.56, 0.22), (0.42, 0.14), 0.34, mat_idx=1)  # Armored chest glacis
    add_box(bm, (0, 0.51, 1.20), (0.38, 0.05, 0.11), mat_idx=3)  # Glowing mech cockpit visor!
    # Dorsal shoulder 6-tube missile launcher pod + reactor exhausts
    add_box(bm, (-0.32, -0.06, 1.54), (0.36, 0.42, 0.28), mat_idx=1, bevel=0.02)
    add_box(bm, (-0.32,  0.16, 1.54), (0.30, 0.04, 0.20), mat_idx=3)
    # Right arm: Heavy rotary twin-barrel autocannon!
    add_box(bm, (0.56, 0.14, 1.14), (0.24, 0.54, 0.26), mat_idx=1, bevel=0.02)
    for bx in (0.50, 0.62):
        add_cyl(bm, (bx, 0.68, 1.14), 0.045, 0.040, 0.68, segs=8, mat_idx=2, rx=math.pi * 0.5)
    # Left arm: Siege shield & hydraulic crusher claw!
    add_box(bm, (-0.56, 0.12, 1.08), (0.22, 0.46, 0.24), mat_idx=2, bevel=0.02)
    add_wedge(bm, (-0.64, 0.28, 1.08), (0.12, 0.54), (0.10, 0.44), 0.48, mat_idx=0)
    return finalize_unit("Unit_Walker_Mech", bm, mats)


def build_naval_destroyer(mats):
    bm = bmesh.new()
    # Stealth Zumwalt-inspired tumblehome warship hull + wave-piercing bow!
    add_wedge(bm, (0.0, 0.15, 0.22), (0.86, 2.25), (0.68, 2.05), 0.36, mat_idx=0)
    add_wedge(bm, (0.0, 1.54, 0.24), (0.72, 0.72), (0.18, 0.34), 0.34, top_offset_y=-0.16, mat_idx=0)  # Razor bow!
    add_box(bm, (0.0, 0.30, 0.41), (0.62, 1.85, 0.04), mat_idx=2)  # Main deck + VLS cells
    # Stealth sloped radar deckhouse + glowing panoramic bridge + phased-array panels
    add_wedge(bm, (0.0, 0.02, 0.68), (0.56, 0.96), (0.38, 0.68), 0.50, mat_idx=1)
    add_box(bm, (0.0, 0.42, 0.78), (0.34, 0.08, 0.10), mat_idx=3)  # Bridge windows!
    add_cyl(bm, (0.0, -0.08, 1.14), 0.05, 0.025, 0.48, segs=8, mat_idx=2)
    # Forward & Aft armored deck turrets + rear helipad!
    for ty, dir_y in ((0.96, 1.0), (-0.74, -1.0)):
        add_wedge(bm, (0.0, ty, 0.50), (0.38, 0.42), (0.28, 0.32), 0.18, mat_idx=1)
        add_cyl(bm, (-0.07, ty + dir_y * 0.34, 0.52), 0.032, 0.028, 0.48, segs=8, mat_idx=2, rx=math.pi * 0.5)
        add_cyl(bm, ( 0.07, ty + dir_y * 0.34, 0.52), 0.032, 0.028, 0.48, segs=8, mat_idx=2, rx=math.pi * 0.5)
    add_cyl(bm, (0.0, -0.82, 0.43), 0.24, 0.24, 0.02, segs=12, mat_idx=3)  # Aft helipad beacon ring
    return finalize_unit("Unit_Naval_Destroyer", bm, mats)


def build_underground_mole(mats):
    bm = bmesh.new()
    # Heavy subterranean armored crawler treads + ribbed pressure hull
    for sx in (-0.44, 0.44):
        add_wedge(bm, (sx, -0.10, 0.20), (0.22, 1.12), (0.24, 1.24), 0.30, mat_idx=2)
        add_box(bm, (sx * 1.05, -0.10, 0.36), (0.24, 1.16, 0.08), mat_idx=1, bevel=0.015)
    add_cyl(bm, (0.0, -0.12, 0.36), 0.36, 0.36, 1.18, segs=12, mat_idx=0, rx=math.pi * 0.5)  # Ribbed pressure hull
    for ry in (-0.48, -0.22, 0.04, 0.30):
        add_cyl(bm, (0.0, ry, 0.36), 0.39, 0.39, 0.07, segs=12, mat_idx=1, rx=math.pi * 0.5)
    # Glowing floodlights + dorsal exhaust manifold
    for fx in (-0.22, 0.22):
        add_sphere(bm, (fx, 0.48, 0.52), (0.06, 0.06, 0.06), subdivs=1, mat_idx=3)
    add_box(bm, (0.0, -0.44, 0.68), (0.44, 0.34, 0.14), mat_idx=3, bevel=0.02)
    return finalize_unit("Unit_Underground_Mole", bm, mats)


def build_underground_drill_cone(mats):
    """Separate spinning helical-fluted tungsten auger cone (axis = +Z, rotated 90 deg X in Unity)."""
    bm = bmesh.new()
    add_cyl(bm, (0, 0, 0.34), 0.36, 0.03, 0.68, segs=12, mat_idx=1, smooth=False)
    # 4 tiered helical cutting blades spiraling up the auger cone!
    for i in range(6):
        z = 0.08 + i * 0.105
        r = 0.37 - i * 0.052
        add_cyl(bm, (0, 0, z), r, r * 0.88, 0.045, segs=6, mat_idx=2, rz=i * 0.45, smooth=False)
    add_sphere(bm, (0, 0, 0.68), (0.06, 0.06, 0.06), subdivs=1, mat_idx=3)
    return finalize_unit("Unit_Underground_DrillCone", bm, mats)


def build_command_hq(mats):
    """Fortified Armored Command HQ Bastion + Glowing Holo-Dome + Tall Beacon Spire."""
    bm = bmesh.new()
    add_cyl(bm, (0, 0, 0.16), 0.78, 0.72, 0.32, segs=6, mat_idx=2, smooth=False)
    add_cyl(bm, (0, 0, 0.56), 0.62, 0.52, 0.56, segs=6, mat_idx=0, smooth=False)
    # 6 corner armored buttress fins
    for i in range(6):
        a = i * math.pi / 3.0
        add_box(bm, (math.cos(a) * 0.58, math.sin(a) * 0.58, 0.48), (0.20, 0.14, 0.64), mat_idx=1, rz=a, bevel=0.015)
    # Tiered command deck + glowing tactical holo-ring + tall comm beacon spire
    add_cyl(bm, (0, 0, 0.94), 0.54, 0.48, 0.22, segs=6, mat_idx=1, smooth=False)
    add_cyl(bm, (0, 0, 1.12), 0.42, 0.42, 0.14, segs=12, mat_idx=3)
    add_cyl(bm, (0, 0, 1.32), 0.46, 0.30, 0.26, segs=6, mat_idx=0, smooth=False)
    add_cyl(bm, (0, 0, 1.88), 0.05, 0.02, 0.92, segs=8, mat_idx=1)
    add_sphere(bm, (0, 0, 2.38), (0.14, 0.14, 0.14), subdivs=2, mat_idx=3)
    return finalize_unit("Unit_Command_HQ", bm, mats)


def main():
    clear_scene()

    # Vanguard Coalition Showcase Materials (slots 0..3 replaced dynamically per-team in Unity!)
    mat_body   = make_mat("UnitBody",   (0.23, 0.52, 0.78, 1.0), 0.38, 0.45)
    mat_accent = make_mat("UnitAccent", (0.84, 0.62, 0.22, 1.0), 0.32, 0.68)
    mat_dark   = make_mat("UnitDark",   (0.11, 0.15, 0.20, 1.0), 0.42, 0.55)
    mat_glow   = make_mat("UnitGlow",   (0.30, 0.76, 1.00, 1.0), 0.20, 0.10, emit=(0.30, 0.80, 1.00, 1.0))
    mats = [mat_body, mat_accent, mat_dark, mat_glow]

    exports = [
        (build_infantry_rifleman(mats),    "Unit_Infantry_Rifleman.fbx",     (-4.2, -2.6, 0.0)),
        (build_infantry_marksman(mats),    "Unit_Infantry_Marksman.fbx",     (-2.8, -2.6, 0.0)),
        (build_tank_hull(mats),            "Unit_Tank_Hull.fbx",             (-0.8, -2.4, 0.0)),
        (build_tank_turret(mats),          "Unit_Tank_Turret.fbx",           (-0.8, -2.02, 0.62)),
        (build_walker_mech(mats),          "Unit_Walker_Mech.fbx",           ( 1.4, -2.4, 0.0)),
        (build_underground_mole(mats),     "Unit_Underground_Mole.fbx",      ( 3.2, -2.4, 0.0)),
        (build_underground_drill_cone(mats),"Unit_Underground_DrillCone.fbx",( 3.2, -1.78, 0.36)),
        (build_air_gunship(mats),          "Unit_Air_Gunship.fbx",           (-3.2,  0.8, 0.7)),
        (build_orbital_lifter(mats),       "Unit_Orbital_Lifter.fbx",        ( 0.0,  0.8, 0.0)),
        (build_naval_destroyer(mats),      "Unit_Naval_Destroyer.fbx",       ( 3.2,  0.8, 0.0)),
        (build_orbital_cruiser(mats),      "Unit_Orbital_Cruiser.fbx",       (-1.6,  3.6, 0.9)),
        (build_command_hq(mats),           "Unit_Command_HQ.fbx",            ( 2.6,  3.4, 0.0)),
    ]

    for obj, fname, pos in exports:
        export_fbx(obj, os.path.join(OUT_DIR, fname))
        obj.location = pos
        if fname == "Unit_Underground_DrillCone.fbx":
            obj.rotation_euler = (math.radians(-90), 0.0, 0.0)

    # Studio showcase render so we can visually inspect every single AAA unit!
    floor_bm = bmesh.new()
    add_box(floor_bm, (0.0, 0.5, -0.08), (14.0, 11.0, 0.16), mat_idx=0)
    finalize_unit("StudioFloor", floor_bm, [make_mat("Floor", (0.10, 0.14, 0.20, 1.0), 0.85, 0.1)] * 4)

    sun_data = bpy.data.lights.new("KeySun", type="SUN")
    sun_data.energy = 3.5
    sun = bpy.data.objects.new("KeySun", sun_data)
    bpy.context.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(46), math.radians(18), math.radians(-35))

    rim_data = bpy.data.lights.new("RimSun", type="SUN")
    rim_data.energy = 1.4
    rim_data.color = (0.65, 0.85, 1.0)
    rim = bpy.data.objects.new("RimSun", rim_data)
    bpy.context.collection.objects.link(rim)
    rim.rotation_euler = (math.radians(55), 0.0, math.radians(145))

    cam_data = bpy.data.cameras.new("Cam")
    cam_data.lens = 38
    cam = bpy.data.objects.new("Cam", cam_data)
    bpy.context.collection.objects.link(cam)
    cam.location = (0.0, -9.8, 6.2)
    direction = Vector((0.0, 0.6, 0.4)) - cam.location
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
        bg.inputs[0].default_value = (0.06, 0.09, 0.15, 1.0)
        bg.inputs[1].default_value = 0.55

    bpy.ops.wm.save_as_mainfile(filepath=BLEND_OUT)
    bpy.ops.render.render(write_still=True)
    print(f"Exported {len(exports)} AAA unit FBXs to {OUT_DIR}")


if __name__ == "__main__":
    main()
