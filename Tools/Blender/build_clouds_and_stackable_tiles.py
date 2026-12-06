import bpy
import bmesh
import math
import os
import random
from mathutils import Vector, noise

OUT_DIR = r"C:\Users\ahren\.gemini\antigravity\scratch\FactionCommand\Assets\Resources\HexMeshes"
BLEND_OUT = r"C:\Users\ahren\.gemini\antigravity\scratch\FactionCommand\Tools\Blender\Clouds3D.blend"
PREVIEW_OUT = r"C:\Users\ahren\.gemini\antigravity\scratch\FactionCommand\Tools\Blender\clouds_preview.png"
os.makedirs(OUT_DIR, exist_ok=True)


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def make_mat(name, rgba, rough=0.88):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = rgba
        bsdf.inputs["Roughness"].default_value = rough
    return mat


def build_sculpted_cloud(name, lobes, seed, flat_bottom_z, displace_amp, mat_top, mat_under):
    """
    Sculpts a rich, organic billowing 3D cumulus/storm cloud using merged metaball-like
    icosphere clusters, flat condensation-base sculpting, and 3D procedural Perlin turbulence,
    splitting upper sunlit puffs (slot 0) from shaded storm undersides (slot 1).
    """
    rng = random.Random(seed)
    bm = bmesh.new()

    for (cx, cy, cz, rx, ry, rz) in lobes:
        sub_bm = bmesh.new()
        bmesh.ops.create_icosphere(sub_bm, subdivisions=2, radius=1.0)
        for v in sub_bm.verts:
            p = Vector((v.co.x * rx + cx, v.co.y * ry + cy, v.co.z * rz + cz))
            # Organic cloud billow turbulence via 3D fractal noise
            n1 = noise.noise(p * 1.45 + Vector((seed * 3.1, seed * 1.7, 0.5)))
            n2 = noise.noise(p * 3.10 + Vector((0.3, seed * 2.3, seed * 0.9)))
            disp = (n1 * 0.7 + n2 * 0.3) * displace_amp
            nrm = v.co.normalized()
            p += nrm * disp
            # Flatten condensation cloud base cleanly like real cumulus / cumulonimbus clouds
            if p.z < flat_bottom_z:
                p.z = flat_bottom_z + (p.z - flat_bottom_z) * 0.22
            v.co = p

        # Copy sub_bm into master bm
        vert_map = {}
        for v in sub_bm.verts:
            vert_map[v.index] = bm.verts.new(v.co)
        for f in sub_bm.faces:
            try:
                nf = bm.faces.new([vert_map[v.index] for v in f.verts])
                nf.smooth = True
                # Assign material slot 1 (shaded cloud belly) to downward-facing/lower faces, slot 0 to sunlit billowing tops
                center_z = sum(v.co.z for v in nf.verts) / len(nf.verts)
                nf.material_index = 1 if center_z < (flat_bottom_z + 0.18) else 0
            except ValueError:
                pass
        sub_bm.free()

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)

    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()

    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(mat_top)
    obj.data.materials.append(mat_under)

    # Ensure smooth shading across all polygons
    for poly in obj.data.polygons:
        poly.use_smooth = True

    return obj


def export_fbx(obj, filepath):
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    orig_loc = obj.location.copy()
    obj.location = (0.0, 0.0, 0.0)
    bpy.ops.export_scene.fbx(
        filepath=filepath,
        use_selection=True,
        global_scale=1.0,
        apply_unit_scale=True,
        apply_scale_options='FBX_SCALE_ALL',
        axis_forward='-Z',
        axis_up='Y',
        mesh_smooth_type='FACE',
        use_mesh_modifiers=True,
        add_leaf_bones=False,
        bake_anim=False,
    )
    obj.location = orig_loc


def main():
    clear_scene()

    mat_fair_top   = make_mat("CloudFairTop",   (0.95, 0.97, 1.00, 1.0), 0.90)
    mat_fair_under = make_mat("CloudFairUnder", (0.72, 0.78, 0.86, 1.0), 0.92)
    mat_rain_top   = make_mat("CloudRainTop",   (0.55, 0.64, 0.75, 1.0), 0.92)
    mat_rain_under = make_mat("CloudRainUnder", (0.28, 0.34, 0.44, 1.0), 0.95)
    mat_storm_top  = make_mat("CloudStormTop",  (0.42, 0.48, 0.58, 1.0), 0.94)
    mat_storm_under= make_mat("CloudStormUnder",(0.18, 0.22, 0.30, 1.0), 0.96)

    # 1. Fair-weather fluffy billowing cumulus cloud (~1.8m hex footprint)
    fair_lobes = [
        ( 0.00,  0.00, 0.32, 0.62, 0.56, 0.48),
        (-0.48,  0.14, 0.16, 0.46, 0.42, 0.34),
        ( 0.46, -0.10, 0.18, 0.48, 0.44, 0.35),
        ( 0.12,  0.42, 0.14, 0.42, 0.38, 0.30),
        (-0.22, -0.38, 0.12, 0.40, 0.38, 0.28),
        ( 0.15, -0.05, 0.58, 0.38, 0.36, 0.34),
    ]
    c_fair = build_sculpted_cloud("HexCloud_Fair", fair_lobes, 101, -0.08, 0.14, mat_fair_top, mat_fair_under)
    export_fbx(c_fair, os.path.join(OUT_DIR, "HexCloud_Fair.fbx"))

    # 2. Dense layered Rain Cloud (broader flat dark belly + billowing crown)
    rain_lobes = [
        ( 0.00,  0.00, 0.38, 0.72, 0.68, 0.56),
        (-0.56,  0.18, 0.18, 0.54, 0.50, 0.38),
        ( 0.56, -0.16, 0.20, 0.56, 0.52, 0.40),
        ( 0.18,  0.52, 0.16, 0.50, 0.46, 0.34),
        (-0.24, -0.48, 0.15, 0.48, 0.44, 0.34),
        (-0.14,  0.12, 0.72, 0.48, 0.44, 0.44),
        ( 0.30,  0.16, 0.58, 0.40, 0.38, 0.36),
    ]
    c_rain = build_sculpted_cloud("HexCloud_Rain", rain_lobes, 202, -0.10, 0.16, mat_rain_top, mat_rain_under)
    export_fbx(c_rain, os.path.join(OUT_DIR, "HexCloud_Rain.fbx"))

    # 3. Towering Cumulonimbus Storm / Anvil Cloud (dramatic multi-tiered thunderhead!)
    storm_lobes = [
        ( 0.00,  0.00, 0.35, 0.80, 0.76, 0.52),
        (-0.62,  0.22, 0.16, 0.58, 0.54, 0.36),
        ( 0.64, -0.20, 0.18, 0.60, 0.54, 0.38),
        ( 0.20,  0.58, 0.14, 0.52, 0.48, 0.32),
        (-0.28, -0.54, 0.14, 0.52, 0.48, 0.32),
        ( 0.00,  0.04, 0.82, 0.58, 0.54, 0.52),
        (-0.32,  0.18, 1.15, 0.52, 0.46, 0.38),
        ( 0.36, -0.10, 1.18, 0.56, 0.48, 0.36),
        ( 0.04,  0.06, 1.38, 0.68, 0.56, 0.28),
    ]
    c_storm = build_sculpted_cloud("HexCloud_Storm", storm_lobes, 303, -0.12, 0.18, mat_storm_top, mat_storm_under)
    export_fbx(c_storm, os.path.join(OUT_DIR, "HexCloud_Storm.fbx"))

    # Line them up for a quick Blender render preview
    c_fair.location  = (-2.4, 0.0, 0.0)
    c_rain.location  = ( 0.0, 0.0, 0.0)
    c_storm.location = ( 2.6, 0.0, 0.0)

    # Save .blend file for artist inspection/tweaking
    bpy.ops.wm.save_as_mainfile(filepath=BLEND_OUT)

    # Render quick preview PNG with EEVEE
    sun_data = bpy.data.lights.new(name="Sun", type='SUN')
    sun_data.energy = 3.2
    sun = bpy.data.objects.new(name="Sun", object_data=sun_data)
    sun.rotation_euler = (math.radians(48), math.radians(15), math.radians(38))
    bpy.context.collection.objects.link(sun)

    cam_data = bpy.data.cameras.new(name="Cam")
    cam = bpy.data.objects.new(name="Cam", object_data=cam_data)
    cam.location = (0.2, -6.5, 2.2)
    direction = Vector((0.1, 0.0, 0.5)) - cam.location
    cam.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
    bpy.context.collection.objects.link(cam)
    bpy.context.scene.camera = cam

    scene = bpy.context.scene
    scene.world = bpy.data.worlds.new("Sky")
    scene.world.use_nodes = True
    bg = scene.world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs[0].default_value = (0.08, 0.14, 0.24, 1.0)
    scene.render.resolution_x = 960
    scene.render.resolution_y = 480
    scene.render.filepath = PREVIEW_OUT
    bpy.ops.render.render(write_still=True)
    print("BLENDER_CLOUDS_DONE")


if __name__ == "__main__":
    main()
