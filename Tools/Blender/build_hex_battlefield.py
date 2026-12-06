"""
FactionCommand — Blender Heroscape-Inspired 3D Hex Battlefield Asset & Texture Generator
Run headless:
    blender --background --python Tools/Blender/build_hex_battlefield.py

Outputs:
  - Assets/Resources/HexMeshes/*.fbx   (sculpted beveled hex tiles, notched teal forest bases + flocked conifers, boulders, cliff bushes)
  - Assets/Resources/HexTextures/*.png (512x512 tactile PBR albedo + tangent normal maps: grass flock, carved sand, water ripples, slate rock, earth cliff, pine flock)
  - Tools/Blender/HeroscapeBattlefield.blend (interactive Blender diorama scene)
  - Tools/Blender/battlefield_preview.png (rendered preview)
"""

import math
import os
import random
import bpy
import bmesh
from mathutils import Vector, Matrix, noise
import numpy as np

PROJECT_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
MESH_OUT = os.path.join(PROJECT_ROOT, "Assets", "Resources", "HexMeshes")
TEX_OUT = os.path.join(PROJECT_ROOT, "Assets", "Resources", "HexTextures")
BLEND_OUT = os.path.join(PROJECT_ROOT, "Tools", "Blender", "HeroscapeBattlefield.blend")
PREVIEW_OUT = os.path.join(PROJECT_ROOT, "Tools", "Blender", "battlefield_preview.png")

os.makedirs(MESH_OUT, exist_ok=True)
os.makedirs(TEX_OUT, exist_ok=True)

HEX_RADIUS = 1.0
STEP_HEIGHT = 0.44


# ---------------------------------------------------------------------------
# 1. Procedural 512x512 Tileable PBR Albedo + Tangent Normal Maps (via numpy + Blender Image)
# ---------------------------------------------------------------------------
def save_rgba_png(path, rgba_float):
    h, w, _ = rgba_float.shape
    img = bpy.data.images.new(os.path.basename(path), width=w, height=h, alpha=False)
    # Blender expects bottom-to-top flat float array RGBA
    flat = np.clip(rgba_float, 0.0, 1.0).astype(np.float32).ravel()
    img.pixels.foreach_set(flat)
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def tileable_noise_grid(size, scales_weights, seed_offset=0.0):
    """Generates a seamlessly tileable multi-octave 2D noise field using 4D torus mapping -> fast periodic trig/value noise."""
    rng = np.random.default_rng(int(seed_offset * 1000) + 1337)
    field = np.zeros((size, size), dtype=np.float32)
    total_w = 0.0
    for freq, weight in scales_weights:
        grid = rng.random((freq, freq), dtype=np.float32)
        # Bilinear upscale with periodic wrap
        coords = np.linspace(0, freq, size, endpoint=False, dtype=np.float32)
        ix = np.floor(coords).astype(np.int32) % freq
        ix1 = (ix + 1) % freq
        tx = coords - np.floor(coords)
        sx = tx * tx * (3.0 - 2.0 * tx)

        g00 = grid[ix[:, None], ix[None, :]]
        g10 = grid[ix1[:, None], ix[None, :]]
        g01 = grid[ix[:, None], ix1[None, :]]
        g11 = grid[ix1[:, None], ix1[None, :]]
        nx0 = g00 * (1.0 - sx[:, None]) + g10 * sx[:, None]
        nx1 = g01 * (1.0 - sx[:, None]) + g11 * sx[:, None]
        layer = nx0 * (1.0 - sx[None, :]) + nx1 * sx[None, :]
        field += layer * weight
        total_w += weight
    return field / max(total_w, 1e-5)


def height_to_normal(height_map, strength=3.5):
    dx = (np.roll(height_map, -1, axis=1) - np.roll(height_map, 1, axis=1)) * strength
    dy = (np.roll(height_map, -1, axis=0) - np.roll(height_map, 1, axis=0)) * strength
    nx = -dx
    ny = -dy
    nz = np.ones_like(height_map)
    length = np.sqrt(nx * nx + ny * ny + nz * nz) + 1e-6
    h, w = height_map.shape
    rgba = np.ones((h, w, 4), dtype=np.float32)
    rgba[:, :, 0] = (nx / length) * 0.5 + 0.5
    rgba[:, :, 1] = (ny / length) * 0.5 + 0.5
    rgba[:, :, 2] = (nz / length) * 0.5 + 0.5
    return rgba


def build_color_map(height_map, detail_map, col_dark, col_mid, col_light):
    h, w = height_map.shape
    rgba = np.ones((h, w, 4), dtype=np.float32)
    t = np.clip(height_map * 0.65 + detail_map * 0.35, 0.0, 1.0)
    for c in range(3):
        lo = col_dark[c] * (1.0 - t * 2.0) + col_mid[c] * (t * 2.0)
        hi = col_mid[c] * (1.0 - (t - 0.5) * 2.0) + col_light[c] * ((t - 0.5) * 2.0)
        rgba[:, :, c] = np.where(t < 0.5, lo, hi)
    return rgba


def generate_all_textures():
    sz = 512

    # 1. Flocked tabletop grass (granular static-grass look from reference image)
    h_grass = tileable_noise_grid(sz, [(8, 0.25), (24, 0.30), (64, 0.45), (128, 0.55)], seed_offset=1.1)
    d_grass = tileable_noise_grid(sz, [(32, 0.35), (96, 0.65), (192, 0.70)], seed_offset=1.7)
    alb_grass = build_color_map(h_grass, d_grass, (0.20, 0.29, 0.11), (0.37, 0.49, 0.19), (0.52, 0.61, 0.26))
    save_rgba_png(os.path.join(TEX_OUT, "Tex_GrassFlock_Albedo.png"), alb_grass)
    save_rgba_png(os.path.join(TEX_OUT, "Tex_GrassFlock_Normal.png"), height_to_normal(d_grass, 4.8))

    # 2. Carved ochre sand / dry tabletop earth
    h_sand = tileable_noise_grid(sz, [(6, 0.35), (18, 0.40), (48, 0.30), (110, 0.20)], seed_offset=2.3)
    d_sand = tileable_noise_grid(sz, [(16, 0.40), (64, 0.45), (140, 0.35)], seed_offset=2.9)
    # Subtle sculpted cracks
    cracks = np.abs(h_sand - 0.5)
    crack_mask = np.clip((0.045 - cracks) / 0.045, 0.0, 1.0)
    h_sand_sculpt = np.clip(h_sand - crack_mask * 0.22, 0.0, 1.0)
    alb_sand = build_color_map(h_sand_sculpt, d_sand, (0.50, 0.34, 0.16), (0.74, 0.54, 0.29), (0.86, 0.68, 0.42))
    save_rgba_png(os.path.join(TEX_OUT, "Tex_SandCarved_Albedo.png"), alb_sand)
    save_rgba_png(os.path.join(TEX_OUT, "Tex_SandCarved_Normal.png"), height_to_normal(h_sand_sculpt * 0.6 + d_sand * 0.4, 4.2))

    # 3. Glossy rippled cobalt water (Heroscape blue water tiles!)
    h_water = tileable_noise_grid(sz, [(8, 0.45), (16, 0.40), (32, 0.25)], seed_offset=3.4)
    y_idx, x_idx = np.mgrid[0:sz, 0:sz].astype(np.float32) / sz
    ripples = 0.5 + 0.25 * np.sin((x_idx * 4.0 + h_water * 1.2) * math.tau) + 0.25 * np.cos((y_idx * 3.0 - h_water * 1.1) * math.tau)
    alb_water = build_color_map(ripples, h_water, (0.16, 0.27, 0.62), (0.28, 0.43, 0.80), (0.56, 0.68, 0.94))
    save_rgba_png(os.path.join(TEX_OUT, "Tex_WaterRipples_Albedo.png"), alb_water)
    save_rgba_png(os.path.join(TEX_OUT, "Tex_WaterRipples_Normal.png"), height_to_normal(ripples, 3.6))

    # 4. Chiseled slate highland rock
    h_rock = tileable_noise_grid(sz, [(6, 0.45), (16, 0.35), (48, 0.30), (128, 0.25)], seed_offset=4.2)
    d_rock = tileable_noise_grid(sz, [(24, 0.5), (96, 0.5)], seed_offset=4.8)
    alb_rock = build_color_map(h_rock, d_rock, (0.22, 0.25, 0.29), (0.38, 0.42, 0.46), (0.55, 0.59, 0.63))
    save_rgba_png(os.path.join(TEX_OUT, "Tex_RockSlate_Albedo.png"), alb_rock)
    save_rgba_png(os.path.join(TEX_OUT, "Tex_RockSlate_Normal.png"), height_to_normal(h_rock * 0.55 + d_rock * 0.45, 5.2))

    # 5. Earthy mossy hex cliff wall (brown + dark moss mottling like ref1.jpg!)
    h_earth = tileable_noise_grid(sz, [(8, 0.35), (28, 0.45), (96, 0.45)], seed_offset=5.1)
    d_earth = tileable_noise_grid(sz, [(32, 0.45), (128, 0.55)], seed_offset=5.7)
    alb_earth = build_color_map(h_earth, d_earth, (0.22, 0.16, 0.09), (0.36, 0.28, 0.16), (0.33, 0.40, 0.17))
    save_rgba_png(os.path.join(TEX_OUT, "Tex_EarthCliff_Albedo.png"), alb_earth)
    save_rgba_png(os.path.join(TEX_OUT, "Tex_EarthCliff_Normal.png"), height_to_normal(d_earth, 4.4))

    # 6. Miniature flocked pine foliage
    h_pine = tileable_noise_grid(sz, [(12, 0.30), (40, 0.50), (128, 0.65)], seed_offset=6.3)
    d_pine = tileable_noise_grid(sz, [(48, 0.45), (160, 0.65)], seed_offset=6.9)
    alb_pine = build_color_map(h_pine, d_pine, (0.14, 0.32, 0.10), (0.28, 0.52, 0.16), (0.46, 0.72, 0.22))
    save_rgba_png(os.path.join(TEX_OUT, "Tex_PineFlock_Albedo.png"), alb_pine)
    save_rgba_png(os.path.join(TEX_OUT, "Tex_PineFlock_Normal.png"), height_to_normal(d_pine, 5.0))


# ---------------------------------------------------------------------------
# 2. Blender Material Helpers (clean named slots so Unity binds PBR maps reliably)
# ---------------------------------------------------------------------------
MAT_CACHE = {}


def get_mat(name, base_rgba, roughness=0.75, metallic=0.0, tex_prefix=None):
    if name in MAT_CACHE:
        return MAT_CACHE[name]
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = base_rgba
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic

    if tex_prefix:
        alb_path = os.path.join(TEX_OUT, f"{tex_prefix}_Albedo.png")
        nrm_path = os.path.join(TEX_OUT, f"{tex_prefix}_Normal.png")
        if os.path.exists(alb_path):
            tex_node = nt.nodes.new("ShaderNodeTexImage")
            tex_node.image = bpy.data.images.load(alb_path, check_existing=True)
            nt.links.new(tex_node.outputs["Color"], bsdf.inputs["Base Color"])
        if os.path.exists(nrm_path):
            n_tex = nt.nodes.new("ShaderNodeTexImage")
            n_tex.image = bpy.data.images.load(nrm_path, check_existing=True)
            n_tex.image.colorspace_settings.name = "Non-Color"
            n_map = nt.nodes.new("ShaderNodeNormalMap")
            n_map.inputs["Strength"].default_value = 0.85
            nt.links.new(n_tex.outputs["Color"], n_map.inputs["Color"])
            nt.links.new(n_map.outputs["Normal"], bsdf.inputs["Normal"])

    MAT_CACHE[name] = mat
    return mat


def hex_corners(radius):
    """Pointy-top hex corners in Blender XY plane (matching Unity XZ HexMath: 60*i - 30 deg)."""
    pts = []
    for i in range(6):
        ang = math.radians(60.0 * i - 30.0)
        pts.append((math.cos(ang) * radius, math.sin(ang) * radius))
    return pts


def apply_box_uvs(bm, scale=0.65):
    uv_layer = bm.loops.layers.uv.verify()
    for f in bm.faces:
        n = f.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop in f.loops:
            co = loop.vert.co
            if az >= ax and az >= ay:
                loop[uv_layer].uv = (co.x * scale + 0.5, co.y * scale + 0.5)
            elif ax >= ay:
                loop[uv_layer].uv = (co.y * scale + 0.5, co.z * scale + 0.5)
            else:
                loop[uv_layer].uv = (co.x * scale + 0.5, co.z * scale + 0.5)


def export_fbx(obj, filename):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    out_path = os.path.join(MESH_OUT, filename)
    bpy.ops.export_scene.fbx(
        filepath=out_path,
        use_selection=True,
        global_scale=1.0,
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        use_mesh_modifiers=True,
        mesh_smooth_type="FACE",
        bake_anim=False,
        path_mode="AUTO",
    )
    print(f"[BlenderHex] Exported {out_path}")


# ---------------------------------------------------------------------------
# 3. Sculpted Heroscape Hex Tile Builder
# ---------------------------------------------------------------------------
def build_hex_tile(name, top_mat, wall_mat, is_water=False, relief_amp=0.028, relief_freq=2.8, seed=1.0):
    """
    Builds a crisp Heroscape-style sculpted hex tile with:
      - Subdivided organic top cap (radius 0.855) with sculpted surface bumpiness
      - Molded dark bevel groove & chamfer rim (0.855 -> 0.965)
      - Interlocking hexagonal side walls extending down to z = -0.52 (covers 1+ full elevation step cleanly)
    """
    bm = bmesh.new()

    top_z = 0.0
    bevel_z = -0.025 if is_water else -0.072
    bot_z = -0.14 if is_water else -0.54

    outer_r = HEX_RADIUS * 0.968
    inner_r = HEX_RADIUS * 0.855
    mid_r = HEX_RADIUS * 0.44

    # Center vertex + mid ring + inner cap ring (gives smooth tactile sculpted relief on top!)
    v_center = bm.verts.new((0.0, 0.0, top_z))
    mid_pts = hex_corners(mid_r)
    inner_pts = hex_corners(inner_r)
    outer_pts = hex_corners(outer_r)

    # Also add edge midpoints on inner ring so the top cap has rich sculpted facets
    v_mid = [bm.verts.new((x, y, top_z)) for (x, y) in mid_pts]
    v_in = [bm.verts.new((x, y, top_z)) for (x, y) in inner_pts]
    v_bev = [bm.verts.new((x, y, bevel_z)) for (x, y) in outer_pts]
    v_bot = [bm.verts.new((x, y, bot_z)) for (x, y) in outer_pts]

    # Top cap faces (material index 0 = top_mat)
    for i in range(6):
        ni = (i + 1) % 6
        f1 = bm.faces.new((v_center, v_mid[i], v_mid[ni]))
        f1.material_index = 0
        f2 = bm.faces.new((v_mid[i], v_in[i], v_in[ni], v_mid[ni]))
        f2.material_index = 0

    # Bevel rim & vertical cliff walls (material index 1 = wall_mat)
    wall_slot = 0 if is_water else 1
    for i in range(6):
        ni = (i + 1) % 6
        fb = bm.faces.new((v_in[i], v_bev[i], v_bev[ni], v_in[ni]))
        fb.material_index = wall_slot
        fs = bm.faces.new((v_bev[i], v_bot[i], v_bot[ni], v_bev[ni]))
        fs.material_index = wall_slot

    # Subdivide only top cap faces once for organic tabletop flock / ripple sculpting
    top_edges = [e for e in bm.edges if all(abs(v.co.z - top_z) < 1e-4 for v in e.verts)]
    bmesh.ops.subdivide_edges(bm, edges=top_edges, cuts=1, use_grid_fill=True)

    # Sculpt organic relief onto interior top vertices (keep outer rim crisp so hexes read sharply!)
    for v in bm.verts:
        r_xy = math.hypot(v.co.x, v.co.y)
        if abs(v.co.z - top_z) < 0.015 and r_xy < inner_r * 0.95:
            falloff = 1.0 - (r_xy / (inner_r * 0.98)) ** 2
            n_val = noise.noise(Vector((v.co.x * relief_freq + seed, v.co.y * relief_freq + seed * 1.7, seed)))
            if is_water:
                ripple = math.sin(r_xy * 11.0 + n_val * 2.5) * 0.5
                v.co.z += (n_val * 0.5 + ripple * 0.5) * relief_amp * falloff
            else:
                v.co.z += (n_val * 0.5 + 0.35) * relief_amp * falloff

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    apply_box_uvs(bm, scale=0.55)

    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()

    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(top_mat)
    if not is_water:
        obj.data.materials.append(wall_mat)

    for poly in obj.data.polygons:
        poly.use_smooth = is_water
    return obj


# ---------------------------------------------------------------------------
# 4. Heroic Miniature Forest Tile (Notched Teal Clip-Base + Moss Mound + Sculpted Flocked Pines!)
# ---------------------------------------------------------------------------
def add_sculpted_conifer(bm, base_pos, height, radius, foliage_mat_idx, trunk_mat_idx, seed_val, slim_cypress=False):
    """Builds a sculpted tabletop miniature conifer tree with organic lumpy flocked foliage puffs (just like ref1.jpg!)."""
    # Tapered trunk
    trunk_h = height * 0.30
    res_t = bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        cap_tris=False,
        segments=7,
        radius1=radius * 0.22,
        radius2=radius * 0.10,
        depth=trunk_h,
        matrix=Matrix.Translation(base_pos + Vector((0, 0, trunk_h * 0.5))),
    )
    for v in res_t["verts"]:
        for f in v.link_faces:
            f.material_index = trunk_mat_idx

    # Stacked irregular flocked bough clusters (sculpted icospheres squashed into organic pine boughs!)
    tiers = 5 if slim_cypress else 4
    rng = random.Random(seed_val)
    for t in range(tiers):
        frac = t / float(tiers)
        z_center = base_pos.z + trunk_h * 0.72 + frac * (height * 0.72)
        tier_r = radius * (1.0 - frac * 0.72) * (0.78 if slim_cypress else 1.05)
        tier_z = (height / tiers) * (0.85 if slim_cypress else 0.72)

        # Main central cluster + 3 radial bough puffs on lower tiers
        sub_count = 1 if t >= tiers - 1 else 3
        for s in range(sub_count):
            if sub_count == 1:
                off = Vector((0, 0, 0))
                sr = tier_r * 0.92
            else:
                ang = s * (math.tau / sub_count) + t * 0.9 + rng.uniform(-0.25, 0.25)
                off = Vector((math.cos(ang) * tier_r * 0.34, math.sin(ang) * tier_r * 0.34, rng.uniform(-0.03, 0.03)))
                sr = tier_r * 0.68

            res = bmesh.ops.create_icosphere(bm, subdivisions=2, radius=1.0)
            for v in res["verts"]:
                # Organic bumpy flock displacement
                n = noise.noise(v.co * 2.1 + Vector((seed_val * 0.3 + t, s * 1.9, frac * 3.1)))
                bump = 1.0 + n * 0.26
                # Slight pine-cone taper upward
                taper = 0.72 if v.co.z > 0 else 1.06
                v.co.x = v.co.x * sr * bump * taper + base_pos.x + off.x
                v.co.y = v.co.y * sr * bump * taper + base_pos.y + off.y
                v.co.z = v.co.z * tier_z * bump + z_center + off.z
                for f in v.link_faces:
                    f.material_index = foliage_mat_idx


def build_forest_prop(name, variant_idx, mats):
    """
    Material slots:
      0: ForestBase (dark teal notched clip-on hex rim, matching ref1.jpg!)
      1: GrassTop (flocked mossy mound inside base)
      2: RockTop (tiny miniature pebbles on mound)
      3: TreeTrunk (warm brown bark)
      4: PineDark (deep conifer flock)
      5: PineLight (bright lime-green flock)
    """
    bm = bmesh.new()

    # 1. Notched teal hexagonal clip-on base rim (exact signature look of ref1.jpg!)
    rim_out = hex_corners(HEX_RADIUS * 0.84)
    rim_in = hex_corners(HEX_RADIUS * 0.74)
    for i in range(6):
        ni = (i + 1) % 6
        p0 = Vector((rim_out[i][0], rim_out[i][1], 0.0))
        p1 = Vector((rim_out[ni][0], rim_out[ni][1], 0.0))
        q0 = Vector((rim_in[i][0], rim_in[i][1], 0.0))
        q1 = Vector((rim_in[ni][0], rim_in[ni][1], 0.0))

        # Main rim wall bar
        mid = (p0 + p1 + q0 + q1) * 0.25
        edge_dir = (p1 - p0).normalized()
        edge_len = (p1 - p0).length
        rot = Matrix.Rotation(math.atan2(edge_dir.y, edge_dir.x), 4, "Z")
        res = bmesh.ops.create_cube(bm, size=1.0, matrix=Matrix.Translation(mid + Vector((0, 0, 0.06))) @ rot @ Matrix.Diagonal((edge_len * 0.96, 0.085, 0.12, 1.0)))
        for v in res["verts"]:
            for f in v.link_faces:
                f.material_index = 0

        # Signature raised vertical picket notches along the teal hex rim
        for k in (0.25, 0.75):
            np_pos = p0.lerp(p1, k) * 0.95 + Vector((0, 0, 0.145))
            res_n = bmesh.ops.create_cube(bm, size=1.0, matrix=Matrix.Translation(np_pos) @ rot @ Matrix.Diagonal((0.065, 0.065, 0.11, 1.0)))
            for v in res_n["verts"]:
                for f in v.link_faces:
                    f.material_index = 0

    # 2. Flocked mossy dirt mound inside the hex base
    res_m = bmesh.ops.create_icosphere(bm, subdivisions=2, radius=1.0)
    for v in res_m["verts"]:
        n = noise.noise(v.co * 2.4 + Vector((variant_idx * 3.1, 1.2, 0.5)))
        v.co.x *= HEX_RADIUS * 0.72 * (1.0 + n * 0.08)
        v.co.y *= HEX_RADIUS * 0.72 * (1.0 + n * 0.08)
        v.co.z = max(0.0, v.co.z) * 0.19 * (1.0 + n * 0.25) + 0.01
        for f in v.link_faces:
            f.material_index = 1

    # 3. Tiny miniature pebbles nestled on the mossy base
    rng = random.Random(900 + variant_idx * 41)
    for p in range(3):
        ang = rng.uniform(0, math.tau)
        dist = rng.uniform(0.22, 0.52)
        pr = rng.uniform(0.055, 0.095)
        res_p = bmesh.ops.create_icosphere(bm, subdivisions=1, radius=pr, matrix=Matrix.Translation((math.cos(ang) * dist, math.sin(ang) * dist, 0.08)))
        for v in res_p["verts"]:
            v.co.z *= 0.72
            for f in v.link_faces:
                f.material_index = 2

    # 4. Sculpted flocked miniature conifer trees
    if variant_idx == 0:
        # 3-tree copse: tall bright cypress + two rich dark spruces
        add_sculpted_conifer(bm, Vector((-0.24, 0.18, 0.09)), 1.95, 0.36, 5, 3, 101, slim_cypress=True)
        add_sculpted_conifer(bm, Vector((0.28, -0.14, 0.09)), 1.55, 0.38, 4, 3, 102, slim_cypress=False)
        add_sculpted_conifer(bm, Vector((0.02, -0.32, 0.08)), 1.20, 0.30, 4, 3, 103, slim_cypress=False)
    elif variant_idx == 1:
        # 2-tree hero stand: wide dark pine + medium lime spruce
        add_sculpted_conifer(bm, Vector((-0.20, -0.12, 0.10)), 1.85, 0.44, 4, 3, 201, slim_cypress=False)
        add_sculpted_conifer(bm, Vector((0.26, 0.16, 0.09)), 1.50, 0.34, 5, 3, 202, slim_cypress=True)
    else:
        # 3-tree bright + dark grove
        add_sculpted_conifer(bm, Vector((0.0, 0.26, 0.10)), 1.78, 0.40, 5, 3, 301, slim_cypress=False)
        add_sculpted_conifer(bm, Vector((-0.28, -0.20, 0.08)), 1.42, 0.34, 4, 3, 302, slim_cypress=True)
        add_sculpted_conifer(bm, Vector((0.28, -0.18, 0.08)), 1.32, 0.32, 5, 3, 303, slim_cypress=False)

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    apply_box_uvs(bm, scale=0.85)

    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()

    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    for m in mats:
        obj.data.materials.append(m)
    for poly in obj.data.polygons:
        poly.use_smooth = True
    return obj


def build_building_prop(name, mat_rock, mat_earth, mat_bush):
    """
    Sculpted ruined tabletop bunker / fortified cover wall offset toward +Y of the hex
    so a Ground unit shares the hex cleanly right behind the cover wall (matching the user's sketch!).
    """
    bm = bmesh.new()
    # Low rubble plinth offset to +Y edge
    res_p = bmesh.ops.create_cube(bm, size=1.0, matrix=Matrix.Translation((0.0, 0.30, 0.05)) @ Matrix.Diagonal((1.05, 0.52, 0.10, 1.0)))
    for v in res_p["verts"]:
        for f in v.link_faces:
            f.material_index = 1

    # Main L-shaped concrete fortress cover walls with crenellations / firing embrasure
    walls = [
        (Vector((0.0, 0.42, 0.30)), Vector((0.96, 0.16, 0.46))),
        (Vector((-0.42, 0.22, 0.24)), Vector((0.16, 0.44, 0.36))),
        (Vector((0.40, 0.28, 0.20)), Vector((0.16, 0.30, 0.28))),
        (Vector((-0.24, 0.42, 0.58)), Vector((0.28, 0.17, 0.16))),
        (Vector((0.26, 0.42, 0.56)), Vector((0.24, 0.17, 0.12))),
    ]
    for pos, scl in walls:
        res_w = bmesh.ops.create_cube(bm, size=1.0, matrix=Matrix.Translation(pos) @ Matrix.Diagonal((scl.x, scl.y, scl.z, 1.0)))
        for v in res_w["verts"]:
            n = noise.noise(v.co * 4.2 + Vector((1.7, 0.9, 2.3)))
            v.co += Vector((n * 0.015, n * 0.015, n * 0.012))
            for f in v.link_faces:
                f.material_index = 0

    # Small mossy overgrowth on one corner
    res_b = bmesh.ops.create_icosphere(bm, subdivisions=1, radius=0.14, matrix=Matrix.Translation((0.36, 0.36, 0.12)))
    for v in res_b["verts"]:
        v.co.z = max(0.0, v.co.z)
        for f in v.link_faces:
            f.material_index = 2

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    apply_box_uvs(bm, scale=0.8)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(mat_rock)
    obj.data.materials.append(mat_earth)
    obj.data.materials.append(mat_bush)
    return obj


def build_boulder_prop(name, mat_rock, mat_bush):
    bm = bmesh.new()
    specs = [
        (Vector((0.0, 0.0, 0.24)), Vector((0.46, 0.38, 0.34)), 11.1),
        (Vector((0.30, -0.18, 0.16)), Vector((0.28, 0.24, 0.22)), 22.3),
        (Vector((-0.26, 0.22, 0.14)), Vector((0.24, 0.20, 0.18)), 33.7),
    ]
    for pos, scl, sd in specs:
        res = bmesh.ops.create_icosphere(bm, subdivisions=2, radius=1.0)
        for v in res["verts"]:
            n = noise.noise(v.co * 1.9 + Vector((sd, sd * 0.7, 1.0)))
            v.co.x = v.co.x * scl.x * (1.0 + n * 0.24) + pos.x
            v.co.y = v.co.y * scl.y * (1.0 + n * 0.24) + pos.y
            v.co.z = max(0.0, v.co.z * scl.z * (1.0 + n * 0.20) + pos.z)
            for f in v.link_faces:
                f.material_index = 0

    # Small mossy shrub tuft beside boulder
    res_b = bmesh.ops.create_icosphere(bm, subdivisions=2, radius=0.22, matrix=Matrix.Translation((-0.28, -0.22, 0.12)))
    for v in res_b["verts"]:
        n = noise.noise(v.co * 5.0)
        v.co += Vector((n * 0.04, n * 0.04, n * 0.03))
        v.co.z = max(0.0, v.co.z)
        for f in v.link_faces:
            f.material_index = 1

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    apply_box_uvs(bm, scale=0.8)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(mat_rock)
    obj.data.materials.append(mat_bush)
    return obj


# ---------------------------------------------------------------------------
# 5. Main Pipeline: Generate Textures -> Export FBXs -> Assemble Blender Diorama + Render Preview
# ---------------------------------------------------------------------------
def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    generate_all_textures()

    mat_grass      = get_mat("GrassTop",   (0.37, 0.49, 0.19, 1.0), roughness=0.88, tex_prefix="Tex_GrassFlock")
    mat_earth      = get_mat("EarthWall",  (0.35, 0.26, 0.15, 1.0), roughness=0.90, tex_prefix="Tex_EarthCliff")
    mat_sand_top   = get_mat("SandTop",    (0.76, 0.56, 0.30, 1.0), roughness=0.84, tex_prefix="Tex_SandCarved")
    mat_sand_wall  = get_mat("SandWall",   (0.56, 0.39, 0.20, 1.0), roughness=0.88, tex_prefix="Tex_SandCarved")
    mat_water      = get_mat("WaterBlue",  (0.28, 0.43, 0.80, 1.0), roughness=0.14, metallic=0.08, tex_prefix="Tex_WaterRipples")
    mat_rock_top   = get_mat("RockTop",    (0.40, 0.44, 0.48, 1.0), roughness=0.78, tex_prefix="Tex_RockSlate")
    mat_rock_wall  = get_mat("RockWall",   (0.26, 0.29, 0.33, 1.0), roughness=0.85, tex_prefix="Tex_RockSlate")
    mat_snow_top   = get_mat("SnowTop",    (0.86, 0.90, 0.94, 1.0), roughness=0.52)
    mat_forest_rim = get_mat("ForestBase", (0.11, 0.38, 0.32, 1.0), roughness=0.55)
    mat_trunk      = get_mat("TreeTrunk",  (0.30, 0.21, 0.13, 1.0), roughness=0.90)
    mat_pine_dark  = get_mat("PineDark",   (0.18, 0.38, 0.13, 1.0), roughness=0.92, tex_prefix="Tex_PineFlock")
    mat_pine_light = get_mat("PineLight",  (0.38, 0.64, 0.18, 1.0), roughness=0.90, tex_prefix="Tex_PineFlock")

    # Build and export each clean FBX at world origin
    tile_grass = build_hex_tile("HexTile_Grass", mat_grass, mat_earth, is_water=False, relief_amp=0.032, relief_freq=3.1, seed=1.3)
    export_fbx(tile_grass, "HexTile_Grass.fbx")

    tile_sand = build_hex_tile("HexTile_Sand", mat_sand_top, mat_sand_wall, is_water=False, relief_amp=0.022, relief_freq=2.6, seed=2.7)
    export_fbx(tile_sand, "HexTile_Sand.fbx")

    tile_water = build_hex_tile("HexTile_Water", mat_water, mat_water, is_water=True, relief_amp=0.024, relief_freq=4.0, seed=3.9)
    export_fbx(tile_water, "HexTile_Water.fbx")

    tile_rock = build_hex_tile("HexTile_Rock", mat_rock_top, mat_rock_wall, is_water=False, relief_amp=0.048, relief_freq=2.4, seed=4.5)
    export_fbx(tile_rock, "HexTile_Rock.fbx")

    tile_snow = build_hex_tile("HexTile_Snow", mat_snow_top, mat_rock_wall, is_water=False, relief_amp=0.038, relief_freq=2.2, seed=5.4)
    export_fbx(tile_snow, "HexTile_Snow.fbx")

    forest_mats = [mat_forest_rim, mat_grass, mat_rock_top, mat_trunk, mat_pine_dark, mat_pine_light]
    forest_a = build_forest_prop("HexProp_Forest_A", 0, forest_mats)
    export_fbx(forest_a, "HexProp_Forest_A.fbx")

    forest_b = build_forest_prop("HexProp_Forest_B", 1, forest_mats)
    export_fbx(forest_b, "HexProp_Forest_B.fbx")

    forest_c = build_forest_prop("HexProp_Forest_C", 2, forest_mats)
    export_fbx(forest_c, "HexProp_Forest_C.fbx")

    boulder = build_boulder_prop("HexProp_Boulder", mat_rock_top, mat_pine_dark)
    export_fbx(boulder, "HexProp_Boulder.fbx")

    building = build_building_prop("HexProp_Building", mat_rock_top, mat_earth, mat_pine_dark)
    export_fbx(building, "HexProp_Building.fbx")

    # Arrange a showcase Heroscape diorama in HeroscapeBattlefield.blend (matching ref1.jpg!)
    templates = {
        "grass": tile_grass.data,
        "sand": tile_sand.data,
        "water": tile_water.data,
        "rock": tile_rock.data,
        "fa": forest_a.data,
        "fb": forest_b.data,
        "fc": forest_c.data,
        "boulder": boulder.data,
    }
    for obj in list(bpy.data.objects):
        bpy.data.objects.remove(obj, do_unlink=True)

    sqrt3 = math.sqrt(3.0)
    rng = random.Random(2552)
    for q in range(-5, 6):
        for r in range(-5, 6):
            wx = HEX_RADIUS * sqrt3 * (q + r * 0.5)
            wy = HEX_RADIUS * 1.5 * r
            dist_pond = math.hypot(wx + 2.0, wy - 4.5)
            if dist_pond < 3.4:
                kind, elev = "water", 0
            elif wx > 4.2:
                kind, elev = "sand", 1 if wy > 0 else 2
            else:
                n = noise.noise(Vector((wx * 0.16 + 1.2, wy * 0.16 + 0.7, 0.5)))
                elev = max(1, min(4, int((n + 0.65) * 3.0)))
                kind = "sand" if (elev == 2 and rng.random() < 0.16) else ("rock" if elev >= 4 else "grass")

            z = 0.14 if elev == 0 else elev * STEP_HEIGHT
            o = bpy.data.objects.new(f"Hex_{q}_{r}", templates[kind])
            o.location = (wx, wy, z)
            bpy.context.collection.objects.link(o)

            if kind == "grass" and rng.random() < 0.20:
                fk = rng.choice(["fa", "fb", "fc"])
                fo = bpy.data.objects.new(f"Forest_{q}_{r}", templates[fk])
                fo.location = (wx, wy, z)
                fo.rotation_euler = (0, 0, rng.randint(0, 5) * math.radians(60))
                bpy.context.collection.objects.link(fo)
            elif kind in ("grass", "rock") and rng.random() < 0.08:
                bo = bpy.data.objects.new(f"Boulder_{q}_{r}", templates["boulder"])
                bo.location = (wx, wy, z)
                bo.rotation_euler = (0, 0, rng.uniform(0, math.tau))
                bpy.context.collection.objects.link(bo)

    # Warm tabletop photography lighting + camera (same angle as ref1.jpg)
    sun_data = bpy.data.lights.new("SunKey", type="SUN")
    sun_data.energy = 3.2
    sun_data.color = (1.0, 0.94, 0.84)
    sun_obj = bpy.data.objects.new("SunKey", sun_data)
    sun_obj.rotation_euler = (math.radians(48), math.radians(16), math.radians(32))
    bpy.context.collection.objects.link(sun_obj)

    fill_data = bpy.data.lights.new("CoolFill", type="AREA")
    fill_data.energy = 260.0
    fill_data.size = 12.0
    fill_data.color = (0.72, 0.84, 1.0)
    fill_obj = bpy.data.objects.new("CoolFill", fill_data)
    fill_obj.location = (-8.0, -8.0, 9.0)
    fill_obj.rotation_euler = (math.radians(52), 0.0, math.radians(-42))
    bpy.context.collection.objects.link(fill_obj)

    world = bpy.data.worlds.new("TabletopWorld")
    bpy.context.scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs["Color"].default_value = (0.09, 0.11, 0.14, 1.0)
        bg.inputs["Strength"].default_value = 0.6

    cam_data = bpy.data.cameras.new("DioramaCam")
    cam_data.lens = 42.0
    cam_obj = bpy.data.objects.new("DioramaCam", cam_data)
    cam_obj.location = (0.8, -11.5, 9.2)
    direction = Vector((0.0, 0.8, 1.1)) - cam_obj.location
    cam_obj.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
    bpy.context.collection.objects.link(cam_obj)
    bpy.context.scene.camera = cam_obj

    scene = bpy.context.scene
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 720
    scene.render.filepath = PREVIEW_OUT
    # Use Cycles CPU with low samples OR EEVEE depending on Blender version
    try:
        scene.render.engine = "BLENDER_EEVEE_NEXT"
    except Exception:
        scene.render.engine = "BLENDER_EEVEE"

    bpy.ops.wm.save_as_mainfile(filepath=BLEND_OUT)
    print(f"[BlenderHex] Saved {BLEND_OUT}")
    try:
        bpy.ops.render.render(write_still=True)
        print(f"[BlenderHex] Rendered preview to {PREVIEW_OUT}")
    except Exception as ex:
        print(f"[BlenderHex] Preview render skipped in headless mode: {ex}")


if __name__ == "__main__":
    main()
