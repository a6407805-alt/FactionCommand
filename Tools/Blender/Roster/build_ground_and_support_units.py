"""
FactionCommand — AAA Blender Sculpt Pipeline: Ground, Vehicle, Ground-Logistics & Ground-Support Units (29 FBXs).
Run via:
  blender --background --python Tools/Blender/Roster/build_ground_and_support_units.py

Produces 29 unique AAA hard-surface FBXs in Assets/Resources/RosterMeshes/Units/:
  - Barracks (6): SMG, AssaultRifle, Launcher, Sniper, Flamethrower, Shotgun
  - Vehicle Factory (13): Motorcycle, Quad, Car, GunTruck, Humvee, MRAP,
    LightTank, HeavyTank, MinigunAA, MissileAA, LightMortarMRAP, HeavyArtillery, LongRangeArtillery
  - Logistics Bay Ground (5): Driller, TunnelTransport, Builder, CargoTruck, Porter
  - Support Bay Ground (5): Medic, Mechanic, CombatEngineer, Ambulance, APC
Orientation: nose +Y, up +Z, grounded at z=0, 4-slot materials [Body, Accent, Dark, Glow].
"""

import math
import os
import sys
import bmesh

sys.path.insert(0, os.path.dirname(__file__))
from common import (
    ROSTER_OUT_UNITS,
    PREVIEW_DIR,
    clear_scene,
    make_unit_mats,
    add_box,
    add_wedge,
    add_cyl,
    add_prism,
    add_sphere,
    finalize_mesh,
    export_fbx,
    render_contact_sheet,
)


# ---------------------------------------------------------------------------
# SHARED VEHICLE / TROOPER DETAIL HELPERS
# ---------------------------------------------------------------------------

def add_wheel(bm, x, y, z, radius=0.14, width=0.09):
    add_cyl(bm, (x, y, z), radius, radius, width, segs=14, mat_idx=2, ry=math.pi * 0.5)
    add_cyl(bm, (x, y, z), radius * 0.55, radius * 0.55, width + 0.015, segs=8, mat_idx=1, ry=math.pi * 0.5, smooth=False)
    add_cyl(bm, (x, y, z), radius * 0.24, radius * 0.24, width + 0.028, segs=6, mat_idx=2, ry=math.pi * 0.5, smooth=False)


def add_tracks(bm, x_offset, length=1.18, width=0.22, height=0.26, wheels=5):
    for side in (-1.0, 1.0):
        tx = side * x_offset
        add_box(bm, (tx, 0.0, height * 0.52), (width, length, height * 0.84), mat_idx=2, bevel=0.025)
        add_box(bm, (tx, 0.0, height * 0.94), (width + 0.04, length + 0.05, 0.06), mat_idx=0, bevel=0.01)
        for i in range(wheels):
            wy = -length * 0.38 + i * (length * 0.76 / max(1, wheels - 1))
            add_cyl(bm, (tx, wy, height * 0.42), height * 0.36, height * 0.36, width + 0.02, segs=10, mat_idx=1, ry=math.pi * 0.5)


def add_trooper_base(bm, scale=1.0, heavy=False, cloak=False, backpack="standard", exo=False):
    s = scale
    # Boots & legs
    for side in (-1.0, 1.0):
        lx = side * 0.13 * s
        add_box(bm, (lx, 0.03 * s, 0.06 * s), (0.11 * s, 0.20 * s, 0.12 * s), mat_idx=2, bevel=0.015 * s)
        add_box(bm, (lx, 0.0, 0.26 * s), (0.12 * s, 0.13 * s, 0.28 * s), mat_idx=0, bevel=0.015 * s)
        add_box(bm, (lx, 0.07 * s, 0.36 * s), (0.10 * s, 0.06 * s, 0.09 * s), mat_idx=1, bevel=0.01 * s)
        add_box(bm, (lx, 0.0, 0.52 * s), (0.13 * s, 0.14 * s, 0.24 * s), mat_idx=0, bevel=0.015 * s)
    # Pelvis & tactical belt
    add_box(bm, (0.0, 0.0, 0.65 * s), (0.36 * s, 0.20 * s, 0.12 * s), mat_idx=2, bevel=0.015 * s)
    for side in (-1.0, 1.0):
        add_box(bm, (side * 0.19 * s, 0.04 * s, 0.67 * s), (0.06 * s, 0.09 * s, 0.08 * s), mat_idx=1, bevel=0.008 * s)
    # Torso / cuirass
    tw = 0.46 if heavy else 0.40
    td = 0.28 if heavy else 0.24
    add_wedge(bm, (0.0, 0.0, 0.87 * s), (0.34 * s, 0.20 * s), (tw * s, td * s), 0.34 * s, mat_idx=0)
    add_box(bm, (0.0, 0.12 * s, 0.90 * s), (0.28 * s, 0.08 * s, 0.22 * s), mat_idx=1 if heavy else 0, bevel=0.015 * s)
    # Layered pauldrons
    pw = 0.16 if heavy else 0.12
    for side in (-1.0, 1.0):
        add_box(bm, (side * 0.27 * s, 0.0, 0.98 * s), (pw * s, 0.20 * s, 0.15 * s), mat_idx=1, ry=side * 0.22, bevel=0.018 * s)
        # Arms
        add_box(bm, (side * 0.28 * s, 0.04 * s, 0.80 * s), (0.10 * s, 0.12 * s, 0.22 * s), mat_idx=0, rx=-0.35, bevel=0.012 * s)
        add_box(bm, (side * 0.20 * s, 0.20 * s, 0.78 * s), (0.09 * s, 0.20 * s, 0.09 * s), mat_idx=2, rz=-side * 0.35, bevel=0.01 * s)
    # Neck & Spartan/tactical helmet + glowing visor
    add_cyl(bm, (0.0, 0.0, 1.06 * s), 0.07 * s, 0.07 * s, 0.08 * s, segs=10, mat_idx=2)
    add_sphere(bm, (0.0, 0.0, 1.18 * s), (0.13 * s, 0.15 * s, 0.14 * s), subdivs=2, mat_idx=0)
    add_box(bm, (0.0, 0.02 * s, 1.28 * s), (0.08 * s, 0.22 * s, 0.05 * s), mat_idx=1, bevel=0.008 * s)
    add_box(bm, (0.0, 0.11 * s, 1.18 * s), (0.19 * s, 0.09 * s, 0.075 * s), mat_idx=3, bevel=0.01 * s)
    # Cloak
    if cloak:
        add_wedge(bm, (0.0, -0.17 * s, 0.64 * s), (0.42 * s, 0.06 * s), (0.30 * s, 0.05 * s), 0.76 * s, top_offset_y=0.06 * s, mat_idx=2)
    # Backpack
    if backpack == "standard":
        add_box(bm, (0.0, -0.18 * s, 0.88 * s), (0.26 * s, 0.14 * s, 0.28 * s), mat_idx=2, bevel=0.015 * s)
        add_cyl(bm, (-0.11 * s, -0.20 * s, 1.14 * s), 0.01 * s, 0.006 * s, 0.26 * s, segs=6, mat_idx=1)
    elif backpack == "flamer":
        for side in (-1.0, 1.0):
            add_cyl(bm, (side * 0.09 * s, -0.20 * s, 0.90 * s), 0.075 * s, 0.075 * s, 0.36 * s, segs=12, mat_idx=1)
            add_sphere(bm, (side * 0.09 * s, -0.20 * s, 1.08 * s), (0.075 * s, 0.075 * s, 0.06 * s), subdivs=1, mat_idx=2)
    elif backpack == "launcher":
        add_box(bm, (0.0, -0.19 * s, 0.88 * s), (0.30 * s, 0.16 * s, 0.30 * s), mat_idx=2, bevel=0.015 * s)
        for sx in (-0.08, 0.08):
            add_cyl(bm, (sx * s, -0.23 * s, 0.94 * s), 0.045 * s, 0.045 * s, 0.38 * s, segs=10, mat_idx=1)
    elif backpack == "medic":
        add_box(bm, (0.0, -0.19 * s, 0.89 * s), (0.28 * s, 0.15 * s, 0.30 * s), mat_idx=1, bevel=0.015 * s)
        add_box(bm, (0.0, -0.27 * s, 0.90 * s), (0.14 * s, 0.02 * s, 0.04 * s), mat_idx=3)
        add_box(bm, (0.0, -0.27 * s, 0.90 * s), (0.04 * s, 0.02 * s, 0.14 * s), mat_idx=3)
    elif backpack == "engineer":
        add_box(bm, (0.0, -0.19 * s, 0.89 * s), (0.30 * s, 0.18 * s, 0.32 * s), mat_idx=2, bevel=0.015 * s)
        add_cyl(bm, (0.14 * s, -0.20 * s, 1.10 * s), 0.025 * s, 0.025 * s, 0.24 * s, segs=8, mat_idx=1, rx=0.4)
        add_box(bm, (0.14 * s, -0.12 * s, 1.22 * s), (0.08 * s, 0.14 * s, 0.06 * s), mat_idx=3)
    if exo:
        # Powered dorsal exo-frame + stacked cargo crates
        for side in (-1.0, 1.0):
            add_box(bm, (side * 0.22 * s, -0.16 * s, 0.98 * s), (0.05 * s, 0.06 * s, 0.62 * s), mat_idx=1)
        add_box(bm, (0.0, -0.26 * s, 0.88 * s), (0.44 * s, 0.28 * s, 0.26 * s), mat_idx=1, bevel=0.02 * s)
        add_box(bm, (0.0, -0.26 * s, 1.15 * s), (0.38 * s, 0.24 * s, 0.22 * s), mat_idx=0, bevel=0.02 * s)
        add_cyl(bm, (0.0, -0.26 * s, 1.30 * s), 0.04 * s, 0.04 * s, 0.08 * s, segs=10, mat_idx=3)


def add_rider(bm, y_pos, z_seat):
    add_box(bm, (0.0, y_pos, z_seat + 0.18), (0.24, 0.18, 0.28), mat_idx=0, rx=0.35, bevel=0.015)
    add_sphere(bm, (0.0, y_pos + 0.06, z_seat + 0.40), (0.10, 0.11, 0.10), subdivs=2, mat_idx=0)
    add_box(bm, (0.0, y_pos + 0.14, z_seat + 0.40), (0.14, 0.06, 0.06), mat_idx=3)
    for side in (-1.0, 1.0):
        add_box(bm, (side * 0.14, y_pos + 0.12, z_seat + 0.22), (0.07, 0.24, 0.07), mat_idx=2, rx=0.15)


# ---------------------------------------------------------------------------
# 1. BARRACKS INFANTRY (6)
# ---------------------------------------------------------------------------

def build_inf_smg():
    bm = bmesh.new()
    add_trooper_base(bm, scale=0.98, heavy=False, backpack="standard")
    # Compact PDW / SMG with vertical stick mag & reflex optic
    add_box(bm, (0.08, 0.34, 0.80), (0.07, 0.36, 0.10), mat_idx=2, bevel=0.008)
    add_box(bm, (0.08, 0.30, 0.88), (0.05, 0.10, 0.05), mat_idx=3)
    add_box(bm, (0.08, 0.38, 0.67), (0.04, 0.06, 0.18), mat_idx=1, rx=0.15)
    add_cyl(bm, (0.08, 0.56, 0.81), 0.022, 0.022, 0.16, segs=8, mat_idx=2, rx=math.pi * 0.5)
    return bm


def build_inf_assault_rifle():
    bm = bmesh.new()
    add_trooper_base(bm, scale=1.0, heavy=False, backpack="standard")
    # Bullpup tactical pulse assault rifle
    add_box(bm, (0.08, 0.36, 0.80), (0.075, 0.56, 0.11), mat_idx=2, bevel=0.01)
    add_box(bm, (0.08, 0.26, 0.70), (0.05, 0.08, 0.14), mat_idx=1, rx=-0.2)
    add_box(bm, (0.08, 0.42, 0.88), (0.05, 0.18, 0.05), mat_idx=1)
    add_cyl(bm, (0.08, 0.72, 0.82), 0.02, 0.02, 0.24, segs=8, mat_idx=2, rx=math.pi * 0.5)
    add_box(bm, (0.08, 0.56, 0.82), (0.085, 0.10, 0.04), mat_idx=3)
    return bm


def build_inf_launcher():
    bm = bmesh.new()
    add_trooper_base(bm, scale=1.02, heavy=True, backpack="launcher")
    # Shoulder-fired anti-armor rocket launcher tube
    add_cyl(bm, (0.24, 0.12, 1.06), 0.085, 0.085, 0.96, segs=14, mat_idx=2, rx=math.pi * 0.5)
    add_cyl(bm, (0.24, -0.38, 1.06), 0.115, 0.085, 0.14, segs=14, mat_idx=1, rx=math.pi * 0.5)
    add_cyl(bm, (0.24, 0.62, 1.06), 0.098, 0.098, 0.12, segs=14, mat_idx=1, rx=math.pi * 0.5)
    add_box(bm, (0.14, 0.30, 1.10), (0.09, 0.18, 0.10), mat_idx=3, bevel=0.01)
    return bm


def build_inf_sniper():
    bm = bmesh.new()
    add_trooper_base(bm, scale=1.0, heavy=False, cloak=True, backpack="standard")
    # Long-barreled rail sniper rifle with scope & bipod
    add_box(bm, (0.08, 0.38, 0.80), (0.07, 0.62, 0.10), mat_idx=2, bevel=0.01)
    add_cyl(bm, (0.08, 0.92, 0.82), 0.022, 0.018, 0.56, segs=10, mat_idx=2, rx=math.pi * 0.5)
    add_box(bm, (0.08, 1.22, 0.82), (0.06, 0.10, 0.05), mat_idx=1)
    add_cyl(bm, (0.08, 0.42, 0.91), 0.035, 0.042, 0.28, segs=10, mat_idx=1, rx=math.pi * 0.5)
    add_box(bm, (0.08, 0.78, 0.82), (0.075, 0.24, 0.03), mat_idx=3)
    return bm


def build_inf_flamethrower():
    bm = bmesh.new()
    add_trooper_base(bm, scale=1.02, heavy=True, backpack="flamer")
    # Heavy flame projector + underslung canister + glowing igniter
    add_box(bm, (0.10, 0.38, 0.78), (0.11, 0.54, 0.13), mat_idx=2, bevel=0.012)
    add_cyl(bm, (0.10, 0.48, 0.68), 0.055, 0.055, 0.26, segs=10, mat_idx=1, rx=math.pi * 0.5)
    add_cyl(bm, (0.10, 0.76, 0.79), 0.042, 0.055, 0.28, segs=10, mat_idx=2, rx=math.pi * 0.5)
    add_sphere(bm, (0.10, 0.92, 0.79), (0.045, 0.07, 0.045), subdivs=1, mat_idx=3)
    return bm


def build_inf_shotgun():
    bm = bmesh.new()
    add_trooper_base(bm, scale=1.03, heavy=True, backpack="standard")
    # Heavy breacher combat shotgun with drum mag + left buckler shield
    add_box(bm, (0.10, 0.36, 0.80), (0.09, 0.52, 0.12), mat_idx=2, bevel=0.01)
    add_cyl(bm, (0.10, 0.42, 0.70), 0.08, 0.08, 0.09, segs=12, mat_idx=1, rx=math.pi * 0.5)
    add_cyl(bm, (0.10, 0.68, 0.83), 0.03, 0.03, 0.20, segs=10, mat_idx=2, rx=math.pi * 0.5)
    # Breacher forearm shield
    add_box(bm, (-0.28, 0.28, 0.82), (0.06, 0.28, 0.44), mat_idx=1, rz=0.25, bevel=0.012)
    add_box(bm, (-0.27, 0.30, 0.94), (0.07, 0.18, 0.07), mat_idx=3, rz=0.25)
    return bm


# ---------------------------------------------------------------------------
# 2. VEHICLE FACTORY (13)
# ---------------------------------------------------------------------------

def build_veh_motorcycle():
    bm = bmesh.new()
    add_wheel(bm, 0.0,  0.42, 0.18, radius=0.18, width=0.10)
    add_wheel(bm, 0.0, -0.40, 0.18, radius=0.18, width=0.12)
    # Chassis & armored fairing
    add_wedge(bm, (0.0, 0.04, 0.32), (0.20, 0.68), (0.24, 0.54), 0.24, top_offset_y=0.08, mat_idx=0)
    add_wedge(bm, (0.0, 0.36, 0.46), (0.24, 0.26), (0.16, 0.16), 0.22, top_offset_y=-0.04, mat_idx=1)
    add_box(bm, (0.0, 0.48, 0.42), (0.14, 0.06, 0.07), mat_idx=3)
    # Front fork & handlebars
    for side in (-1.0, 1.0):
        add_cyl(bm, (side * 0.08, 0.36, 0.36), 0.022, 0.022, 0.42, segs=8, mat_idx=2, rx=-0.38)
    add_cyl(bm, (0.0, 0.26, 0.56), 0.018, 0.018, 0.42, segs=8, mat_idx=2, ry=math.pi * 0.5)
    add_rider(bm, -0.06, 0.38)
    return bm


def build_veh_quad():
    bm = bmesh.new()
    for sx in (-0.30, 0.30):
        for sy in (-0.34, 0.36):
            add_wheel(bm, sx, sy, 0.16, radius=0.16, width=0.13)
    add_box(bm, (0.0, 0.0, 0.28), (0.48, 0.86, 0.16), mat_idx=2, bevel=0.02)
    add_wedge(bm, (0.0, 0.04, 0.42), (0.56, 0.82), (0.44, 0.64), 0.16, mat_idx=0)
    # Front bullbar & headlights + rear ammo rack
    add_box(bm, (0.0, 0.46, 0.38), (0.44, 0.08, 0.14), mat_idx=2, bevel=0.01)
    for sx in (-0.16, 0.16):
        add_box(bm, (sx, 0.45, 0.44), (0.09, 0.04, 0.06), mat_idx=3)
    add_box(bm, (0.0, -0.34, 0.54), (0.42, 0.22, 0.16), mat_idx=1, bevel=0.012)
    add_rider(bm, -0.04, 0.44)
    return bm


def build_veh_car():
    bm = bmesh.new()
    for sx in (-0.42, 0.42):
        for sy in (-0.44, 0.46):
            add_wheel(bm, sx, sy, 0.17, radius=0.17, width=0.12)
    # Sleek armored scout car body
    add_box(bm, (0.0, 0.0, 0.28), (0.80, 1.32, 0.22), mat_idx=0, bevel=0.03)
    add_wedge(bm, (0.0, 0.42, 0.42), (0.74, 0.48), (0.64, 0.32), 0.14, top_offset_y=-0.06, mat_idx=0)
    add_wedge(bm, (0.0, -0.08, 0.56), (0.72, 0.72), (0.56, 0.44), 0.26, top_offset_y=-0.04, mat_idx=0)
    # Windshield & headlights
    add_box(bm, (0.0, 0.24, 0.56), (0.54, 0.12, 0.16), mat_idx=3, rx=0.45)
    for sx in (-0.28, 0.28):
        add_box(bm, (sx, 0.67, 0.32), (0.14, 0.04, 0.07), mat_idx=3)
    # Roof rack & spare wheel
    add_box(bm, (0.0, -0.10, 0.72), (0.46, 0.34, 0.06), mat_idx=1, bevel=0.01)
    add_cyl(bm, (0.0, -0.68, 0.36), 0.15, 0.15, 0.09, segs=12, mat_idx=2, rx=math.pi * 0.5)
    return bm


def build_veh_gun_truck():
    """Tacoma-style tactical pickup truck with bed-mounted LMG."""
    bm = bmesh.new()
    for sx in (-0.45, 0.45):
        for sy in (-0.50, 0.52):
            add_wheel(bm, sx, sy, 0.19, radius=0.19, width=0.14)
    # Pickup chassis + front bullbar
    add_box(bm, (0.0, 0.0, 0.30), (0.84, 1.54, 0.20), mat_idx=2, bevel=0.02)
    add_box(bm, (0.0, 0.78, 0.36), (0.78, 0.09, 0.20), mat_idx=2, bevel=0.012)
    # Front hood + double cab
    add_box(bm, (0.0, 0.48, 0.44), (0.82, 0.54, 0.20), mat_idx=0, bevel=0.025)
    add_wedge(bm, (0.0, 0.10, 0.68), (0.80, 0.56), (0.68, 0.42), 0.30, top_offset_y=-0.04, mat_idx=0)
    add_box(bm, (0.0, 0.36, 0.66), (0.66, 0.08, 0.18), mat_idx=3, rx=0.35)
    for sx in (-0.30, 0.30):
        add_box(bm, (sx, 0.76, 0.44), (0.14, 0.04, 0.08), mat_idx=3)
    # Open pickup bed walls (left, right, tailgate)
    for sx in (-0.38, 0.38):
        add_box(bm, (sx, -0.44, 0.48), (0.08, 0.64, 0.24), mat_idx=0, bevel=0.01)
    add_box(bm, (0.0, -0.74, 0.48), (0.82, 0.08, 0.24), mat_idx=0, bevel=0.01)
    # Rollbar + bed-mounted heavy LMG & shield
    add_box(bm, (0.0, -0.18, 0.80), (0.72, 0.06, 0.06), mat_idx=2)
    for sx in (-0.34, 0.34):
        add_cyl(bm, (sx, -0.18, 0.66), 0.025, 0.025, 0.30, segs=8, mat_idx=2)
    add_cyl(bm, (0.0, -0.42, 0.62), 0.04, 0.06, 0.42, segs=8, mat_idx=2)
    add_box(bm, (0.0, -0.34, 0.86), (0.28, 0.04, 0.22), mat_idx=1, bevel=0.008)
    add_box(bm, (0.0, -0.40, 0.86), (0.10, 0.32, 0.10), mat_idx=2, bevel=0.01)
    add_cyl(bm, (0.0, -0.04, 0.87), 0.022, 0.022, 0.46, segs=8, mat_idx=1, rx=math.pi * 0.5)
    add_box(bm, (0.12, -0.42, 0.84), (0.10, 0.14, 0.10), mat_idx=1)
    return bm


def build_veh_humvee():
    bm = bmesh.new()
    for sx in (-0.50, 0.50):
        for sy in (-0.48, 0.50):
            add_wheel(bm, sx, sy, 0.20, radius=0.20, width=0.16)
    # Wide flat HMMWV hull
    add_box(bm, (0.0, 0.0, 0.32), (0.96, 1.46, 0.22), mat_idx=0, bevel=0.025)
    add_wedge(bm, (0.0, 0.48, 0.48), (0.92, 0.48), (0.84, 0.40), 0.16, top_offset_y=-0.03, mat_idx=0)
    add_box(bm, (0.0, 0.48, 0.57), (0.48, 0.24, 0.04), mat_idx=2)
    # Armored boxy cab + slant-back hatch
    add_box(bm, (0.0, -0.02, 0.64), (0.90, 0.72, 0.34), mat_idx=0, bevel=0.02)
    add_wedge(bm, (0.0, -0.52, 0.58), (0.90, 0.34), (0.86, 0.12), 0.30, top_offset_y=0.10, mat_idx=0)
    add_box(bm, (0.0, 0.35, 0.66), (0.76, 0.06, 0.16), mat_idx=3)
    # Roof armored turret ring & HMG
    add_cyl(bm, (0.0, -0.04, 0.86), 0.26, 0.26, 0.12, segs=12, mat_idx=1)
    add_box(bm, (0.0, 0.12, 0.96), (0.34, 0.05, 0.20), mat_idx=1, bevel=0.008)
    add_box(bm, (0.0, 0.02, 0.98), (0.10, 0.32, 0.10), mat_idx=2)
    add_cyl(bm, (0.0, 0.36, 0.99), 0.024, 0.024, 0.44, segs=8, mat_idx=2, rx=math.pi * 0.5)
    return bm


def build_veh_mrap():
    bm = bmesh.new()
    for sx in (-0.52, 0.52):
        for sy in (-0.52, 0.54):
            add_wheel(bm, sx, sy, 0.24, radius=0.24, width=0.18)
    # High-clearance V-hull
    add_wedge(bm, (0.0, 0.0, 0.36), (0.56, 1.48), (0.98, 1.56), 0.26, mat_idx=2)
    # Tall armored cab & hood
    add_box(bm, (0.0, 0.54, 0.62), (0.86, 0.46, 0.30), mat_idx=0, bevel=0.025)
    add_box(bm, (0.0, -0.14, 0.80), (0.96, 1.04, 0.56), mat_idx=0, bevel=0.03)
    # Armored glass slits
    add_box(bm, (0.0, 0.39, 0.88), (0.78, 0.06, 0.16), mat_idx=3)
    for sx in (-0.49, 0.49):
        add_box(bm, (sx, -0.14, 0.86), (0.04, 0.72, 0.14), mat_idx=3)
        add_box(bm, (sx * 1.04, -0.14, 0.64), (0.06, 0.84, 0.18), mat_idx=1)
    # Remote Weapon Station (RWS)
    add_cyl(bm, (0.0, 0.08, 1.14), 0.20, 0.18, 0.12, segs=10, mat_idx=1)
    add_box(bm, (0.0, 0.10, 1.24), (0.18, 0.28, 0.14), mat_idx=2, bevel=0.01)
    add_cyl(bm, (0.0, 0.42, 1.25), 0.026, 0.026, 0.42, segs=8, mat_idx=2, rx=math.pi * 0.5)
    return bm


def build_veh_light_tank():
    bm = bmesh.new()
    add_tracks(bm, 0.46, length=1.24, width=0.22, height=0.26, wheels=5)
    add_wedge(bm, (0.0, 0.02, 0.34), (0.76, 1.20), (0.70, 0.96), 0.26, top_offset_y=-0.06, mat_idx=0)
    add_box(bm, (0.0, -0.44, 0.46), (0.56, 0.22, 0.06), mat_idx=2)
    # Low-profile sleek turret
    add_wedge(bm, (0.0, 0.04, 0.58), (0.64, 0.68), (0.50, 0.48), 0.24, top_offset_y=-0.04, mat_idx=0)
    add_box(bm, (0.0, -0.28, 0.60), (0.48, 0.14, 0.16), mat_idx=1, bevel=0.012)
    add_cyl(bm, (0.0, 0.76, 0.59), 0.036, 0.028, 0.90, segs=12, mat_idx=2, rx=-math.pi * 0.5)
    add_cyl(bm, (0.0, 1.20, 0.59), 0.048, 0.048, 0.09, segs=10, mat_idx=1, rx=-math.pi * 0.5)
    add_box(bm, (0.16, 0.24, 0.72), (0.12, 0.10, 0.07), mat_idx=3)
    return bm


def build_veh_heavy_tank():
    bm = bmesh.new()
    add_tracks(bm, 0.56, length=1.52, width=0.28, height=0.30, wheels=6)
    # Sloped wide heavy hull + ERA skirt blocks
    add_wedge(bm, (0.0, 0.02, 0.38), (0.94, 1.48), (0.86, 1.22), 0.30, top_offset_y=-0.08, mat_idx=0)
    for side in (-1.0, 1.0):
        for i in range(4):
            add_box(bm, (side * 0.72, -0.42 + i * 0.28, 0.28), (0.06, 0.24, 0.20), mat_idx=1, bevel=0.008)
    # Massive angular MBT turret + bustle + reactive cheeks
    add_wedge(bm, (0.0, 0.04, 0.66), (0.88, 0.94), (0.72, 0.68), 0.30, top_offset_y=-0.06, mat_idx=0)
    add_box(bm, (0.0, -0.44, 0.68), (0.74, 0.22, 0.22), mat_idx=1, bevel=0.015)
    add_cyl(bm, (0.0, 0.96, 0.68), 0.052, 0.040, 1.22, segs=14, mat_idx=2, rx=-math.pi * 0.5)
    add_cyl(bm, (0.0, 0.88, 0.68), 0.072, 0.072, 0.22, segs=12, mat_idx=1, rx=-math.pi * 0.5)
    add_cyl(bm, (0.0, 1.56, 0.68), 0.062, 0.062, 0.12, segs=10, mat_idx=1, rx=-math.pi * 0.5)
    # Commander cupola + CITV sensor
    add_cyl(bm, (-0.18, -0.06, 0.86), 0.14, 0.14, 0.08, segs=10, mat_idx=2)
    add_box(bm, (0.20, 0.20, 0.86), (0.14, 0.14, 0.12), mat_idx=3, bevel=0.01)
    return bm


def build_veh_minigun_aa():
    bm = bmesh.new()
    add_tracks(bm, 0.48, length=1.34, width=0.24, height=0.28, wheels=5)
    add_wedge(bm, (0.0, 0.0, 0.36), (0.82, 1.30), (0.76, 1.06), 0.26, mat_idx=0)
    # Wide SPAAG turret + twin elevated rotary gatling pods + rear tracking radar
    add_box(bm, (0.0, 0.0, 0.62), (0.74, 0.66, 0.28), mat_idx=0, bevel=0.025)
    add_cyl(bm, (0.0, -0.32, 0.96), 0.24, 0.24, 0.05, segs=14, mat_idx=1, rx=1.25)
    add_cyl(bm, (0.0, -0.28, 0.84), 0.04, 0.04, 0.18, segs=8, mat_idx=2)
    # Twin rotary gatling pods angled up 32°
    elev = 0.55
    for sx in (-0.42, 0.42):
        add_box(bm, (sx, 0.04, 0.68), (0.20, 0.36, 0.22), mat_idx=1, rx=elev, bevel=0.015)
        cy_b = 0.04 + math.cos(elev) * 0.42
        cz_b = 0.68 + math.sin(elev) * 0.42
        for k in range(4):
            a = k * math.pi * 0.5
            bx = sx + math.cos(a) * 0.042
            bz = cz_b + math.sin(a) * 0.042
            add_cyl(bm, (bx, cy_b, bz), 0.016, 0.016, 0.72, segs=6, mat_idx=2, rx=-math.pi * 0.5 + elev)
        add_cyl(bm, (sx, 0.04 + math.cos(elev) * 0.76, 0.68 + math.sin(elev) * 0.76), 0.072, 0.072, 0.05, segs=10, mat_idx=3, rx=-math.pi * 0.5 + elev)
    return bm


def build_veh_missile_aa():
    bm = bmesh.new()
    for sx in (-0.48, 0.48):
        for sy in (-0.54, 0.0, 0.54):
            add_wheel(bm, sx, sy, 0.20, radius=0.20, width=0.15)
    add_box(bm, (0.0, 0.0, 0.32), (0.90, 1.54, 0.22), mat_idx=2, bevel=0.02)
    # Forward armored cab
    add_box(bm, (0.0, 0.48, 0.60), (0.86, 0.54, 0.36), mat_idx=0, bevel=0.025)
    add_box(bm, (0.0, 0.76, 0.64), (0.72, 0.05, 0.15), mat_idx=3)
    # Rotating rear 2x2 SAM canister pod + radar bar
    add_cyl(bm, (0.0, -0.32, 0.50), 0.32, 0.36, 0.14, segs=12, mat_idx=2)
    for sx in (-0.18, 0.18):
        for sz in (0.76, 0.98):
            add_box(bm, (sx, -0.26, sz), (0.20, 0.88, 0.18), mat_idx=1, rx=0.52, bevel=0.015)
            add_box(bm, (sx, 0.12, sz + 0.22), (0.16, 0.05, 0.14), mat_idx=3, rx=0.52)
    add_box(bm, (0.0, -0.46, 1.24), (0.64, 0.10, 0.14), mat_idx=0, bevel=0.01)
    add_cyl(bm, (0.0, -0.46, 1.10), 0.04, 0.04, 0.24, segs=8, mat_idx=2)
    return bm


def build_veh_light_mortar_mrap():
    bm = bmesh.new()
    for sx in (-0.50, 0.50):
        for sy in (-0.50, 0.52):
            add_wheel(bm, sx, sy, 0.22, radius=0.22, width=0.17)
    add_wedge(bm, (0.0, 0.0, 0.34), (0.56, 1.44), (0.94, 1.50), 0.24, mat_idx=2)
    # Forward armored cab
    add_box(bm, (0.0, 0.44, 0.66), (0.88, 0.58, 0.44), mat_idx=0, bevel=0.025)
    add_box(bm, (0.0, 0.74, 0.72), (0.74, 0.05, 0.16), mat_idx=3)
    # Open rear armored fighting bay with high-angle mortar
    for sx in (-0.44, 0.44):
        add_box(bm, (sx, -0.34, 0.62), (0.08, 0.82, 0.34), mat_idx=0, bevel=0.01)
    add_box(bm, (0.0, -0.72, 0.62), (0.92, 0.08, 0.34), mat_idx=0, bevel=0.01)
    add_cyl(bm, (0.0, -0.34, 0.52), 0.28, 0.28, 0.08, segs=12, mat_idx=1)
    add_cyl(bm, (0.0, -0.18, 0.86), 0.075, 0.068, 0.76, segs=12, mat_idx=2, rx=-0.42)
    add_cyl(bm, (0.0, -0.02, 1.20), 0.095, 0.095, 0.09, segs=12, mat_idx=1, rx=-0.42)
    return bm


def build_veh_heavy_artillery():
    bm = bmesh.new()
    add_tracks(bm, 0.54, length=1.56, width=0.26, height=0.30, wheels=6)
    add_wedge(bm, (0.0, 0.04, 0.38), (0.92, 1.50), (0.86, 1.32), 0.28, mat_idx=0)
    # Rear recoil spades
    for sx in (-0.36, 0.36):
        add_box(bm, (sx, -0.80, 0.16), (0.24, 0.12, 0.28), mat_idx=2, rx=-0.35)
    # Large boxy rear SPG howitzer turret + long elevated 155mm barrel
    add_box(bm, (0.0, -0.18, 0.72), (0.84, 0.86, 0.42), mat_idx=0, bevel=0.03)
    add_box(bm, (0.0, 0.24, 0.74), (0.34, 0.26, 0.26), mat_idx=1, bevel=0.015)
    elev = 0.42
    by = 0.24 + math.cos(elev) * 0.64
    bz = 0.74 + math.sin(elev) * 0.64
    add_cyl(bm, (0.0, by, bz), 0.056, 0.046, 1.36, segs=14, mat_idx=2, rx=-math.pi * 0.5 + elev)
    ty = 0.24 + math.cos(elev) * 1.30
    tz = 0.74 + math.sin(elev) * 1.30
    add_box(bm, (0.0, ty, tz), (0.14, 0.16, 0.10), mat_idx=1, rx=elev, bevel=0.01)
    add_box(bm, (0.26, 0.12, 0.96), (0.16, 0.14, 0.10), mat_idx=3)
    return bm


def build_veh_long_range_artillery():
    bm = bmesh.new()
    # Heavy 8x8 siege MLRS / long-range rocket artillery
    for sx in (-0.54, 0.54):
        for sy in (-0.64, -0.22, 0.24, 0.64):
            add_wheel(bm, sx, sy, 0.21, radius=0.21, width=0.16)
    add_box(bm, (0.0, 0.0, 0.34), (0.98, 1.72, 0.24), mat_idx=2, bevel=0.025)
    # Armored twin cab forward
    add_box(bm, (0.0, 0.58, 0.62), (0.94, 0.52, 0.36), mat_idx=0, bevel=0.025)
    add_box(bm, (0.0, 0.85, 0.66), (0.80, 0.05, 0.14), mat_idx=3)
    # Huge elevated 6-tube (3x2) long-range siege rocket pod
    elev = 0.46
    add_box(bm, (0.0, -0.20, 0.90), (0.82, 1.34, 0.44), mat_idx=1, rx=elev, bevel=0.025)
    for ix in (-0.24, 0.0, 0.24):
        for iz in (-0.10, 0.10):
            ny = -0.20 + math.cos(elev) * 0.68 - math.sin(elev) * iz
            nz = 0.90 + math.sin(elev) * 0.68 + math.cos(elev) * iz
            add_cyl(bm, (ix, ny, nz), 0.085, 0.085, 0.16, segs=10, mat_idx=2, rx=-math.pi * 0.5 + elev)
            add_cyl(bm, (ix, ny + math.cos(elev) * 0.09, nz + math.sin(elev) * 0.09), 0.06, 0.06, 0.05, segs=8, mat_idx=3, rx=-math.pi * 0.5 + elev)
    # Hydraulic lift pistons
    for sx in (-0.26, 0.26):
        add_cyl(bm, (sx, -0.04, 0.62), 0.045, 0.045, 0.46, segs=8, mat_idx=2, rx=-0.3)
    return bm


# ---------------------------------------------------------------------------
# 3. LOGISTICS BAY — GROUND (5)
# ---------------------------------------------------------------------------

def build_log_driller():
    bm = bmesh.new()
    add_tracks(bm, 0.46, length=1.18, width=0.22, height=0.28, wheels=5)
    # Cylindrical armored mole hull
    add_cyl(bm, (0.0, -0.10, 0.44), 0.36, 0.36, 1.04, segs=12, mat_idx=0, rx=math.pi * 0.5)
    add_box(bm, (0.0, -0.12, 0.78), (0.44, 0.52, 0.16), mat_idx=1, bevel=0.015)
    add_box(bm, (0.0, 0.15, 0.78), (0.32, 0.06, 0.10), mat_idx=3)
    # Giant multi-tier tungsten drill cone pointing forward (+Y)
    add_cyl(bm, (0.0, 0.62, 0.44), 0.38, 0.22, 0.42, segs=12, mat_idx=1, rx=-math.pi * 0.5)
    add_cyl(bm, (0.0, 0.98, 0.44), 0.22, 0.02, 0.36, segs=12, mat_idx=2, rx=-math.pi * 0.5)
    for k in range(4):
        a = k * math.pi * 0.5
        add_box(bm, (math.cos(a) * 0.26, 0.68, 0.44 + math.sin(a) * 0.26), (0.06, 0.44, 0.08), mat_idx=2, ry=a)
    return bm


def build_log_tunnel_transport():
    bm = bmesh.new()
    for sx in (-0.48, 0.48):
        for sy in (-0.54, 0.0, 0.54):
            add_wheel(bm, sx, sy, 0.19, radius=0.19, width=0.15)
    # Low-profile arched tunnel-shield transport hull
    add_box(bm, (0.0, 0.0, 0.34), (0.90, 1.56, 0.26), mat_idx=0, bevel=0.03)
    add_cyl(bm, (0.0, 0.0, 0.54), 0.44, 0.44, 1.48, segs=10, mat_idx=0, rx=math.pi * 0.5)
    # Ribbed tunnel armor arches + bright front headlamps
    for ry in (-0.52, -0.16, 0.20, 0.54):
        add_cyl(bm, (0.0, ry, 0.54), 0.47, 0.47, 0.08, segs=10, mat_idx=1, rx=math.pi * 0.5)
    add_box(bm, (0.0, 0.77, 0.54), (0.56, 0.06, 0.18), mat_idx=3)
    add_box(bm, (0.0, -0.78, 0.48), (0.64, 0.08, 0.38), mat_idx=2, bevel=0.015)
    return bm


def build_log_builder():
    bm = bmesh.new()
    add_tracks(bm, 0.44, length=1.10, width=0.22, height=0.26, wheels=5)
    add_box(bm, (0.0, -0.06, 0.42), (0.72, 0.92, 0.28), mat_idx=1, bevel=0.02)
    # Roll-cage cab + beacon
    add_box(bm, (0.0, -0.16, 0.72), (0.56, 0.50, 0.34), mat_idx=0, bevel=0.02)
    add_box(bm, (0.0, 0.10, 0.74), (0.46, 0.05, 0.18), mat_idx=3)
    add_cyl(bm, (0.0, -0.16, 0.94), 0.06, 0.06, 0.08, segs=10, mat_idx=3)
    # Front heavy hydraulic bulldozer blade
    add_box(bm, (0.0, 0.68, 0.28), (1.16, 0.14, 0.42), mat_idx=1, rx=0.22, bevel=0.02)
    for sx in (-0.36, 0.36):
        add_box(bm, (sx, 0.52, 0.24), (0.08, 0.36, 0.10), mat_idx=2)
    # Rear articulated construction crane arm
    add_box(bm, (0.0, -0.58, 0.72), (0.14, 0.16, 0.52), mat_idx=2, rx=-0.35)
    add_box(bm, (0.0, -0.76, 1.02), (0.10, 0.54, 0.10), mat_idx=1, rx=0.35)
    return bm


def build_log_cargo_truck():
    bm = bmesh.new()
    for sx in (-0.46, 0.46):
        for sy in (-0.54, -0.12, 0.52):
            add_wheel(bm, sx, sy, 0.19, radius=0.19, width=0.14)
    add_box(bm, (0.0, 0.0, 0.30), (0.86, 1.62, 0.18), mat_idx=2, bevel=0.02)
    # Forward cab
    add_box(bm, (0.0, 0.54, 0.60), (0.84, 0.48, 0.42), mat_idx=0, bevel=0.025)
    add_box(bm, (0.0, 0.79, 0.66), (0.72, 0.05, 0.16), mat_idx=3)
    # Stacked supply containers & fuel drums on flatbed
    add_box(bm, (0.0, -0.26, 0.64), (0.84, 0.98, 0.48), mat_idx=1, bevel=0.02)
    for ry in (-0.64, -0.34, -0.04, 0.18):
        add_box(bm, (0.0, ry, 0.66), (0.88, 0.05, 0.50), mat_idx=2)
    return bm


def build_log_porter():
    bm = bmesh.new()
    add_trooper_base(bm, scale=1.0, heavy=False, backpack="none", exo=True)
    # Front hand-held cargo case
    add_box(bm, (0.0, 0.34, 0.74), (0.34, 0.22, 0.22), mat_idx=1, bevel=0.015)
    return bm


def build_log_road_layer():
    """Heavy armored Road-Layer / highway paver & compactor roller."""
    bm = bmesh.new()
    # Wide front heavy steel compactor roller drum
    add_cyl(bm, (0.0, 0.56, 0.22), 0.22, 0.22, 1.02, segs=16, mat_idx=2, ry=math.pi * 0.5)
    add_box(bm, (0.0, 0.38, 0.36), (1.06, 0.16, 0.14), mat_idx=1, bevel=0.015)
    # 4 heavy rear drive wheels
    for sx in (-0.46, 0.46):
        for sy in (-0.54, -0.14):
            add_wheel(bm, sx, sy, 0.20, radius=0.20, width=0.16)
    # Heavy chassis + angled grading screed blade underneath
    add_box(bm, (0.0, -0.12, 0.36), (0.86, 1.24, 0.22), mat_idx=0, bevel=0.025)
    add_box(bm, (0.0,  0.14, 0.14), (1.14, 0.12, 0.18), mat_idx=1, rz=0.20, bevel=0.01)
    # Forward cab + hazard amber beacon + heated asphalt hopper in rear
    add_box(bm, (0.0, 0.16, 0.66), (0.68, 0.44, 0.38), mat_idx=0, bevel=0.02)
    add_box(bm, (0.0, 0.39, 0.72), (0.56, 0.05, 0.16), mat_idx=3)
    add_cyl(bm, (0.0, 0.16, 0.90), 0.06, 0.06, 0.08, segs=10, mat_idx=3)
    add_wedge(bm, (0.0, -0.44, 0.64), (0.88, 0.64), (0.70, 0.50), 0.38, mat_idx=1)
    add_box(bm, (0.0, -0.78, 0.28), (0.98, 0.16, 0.14), mat_idx=2, bevel=0.015)
    return bm


# ---------------------------------------------------------------------------
# 4. SUPPORT BAY — GROUND (5)
# ---------------------------------------------------------------------------

def build_sup_medic():
    bm = bmesh.new()
    add_trooper_base(bm, scale=0.98, heavy=False, backpack="medic")
    # Chest medical cross glow + scanner tool & compact sidearm
    add_box(bm, (0.0, 0.16, 0.90), (0.10, 0.02, 0.03), mat_idx=3)
    add_box(bm, (0.0, 0.16, 0.90), (0.03, 0.02, 0.10), mat_idx=3)
    add_box(bm, (0.14, 0.34, 0.78), (0.09, 0.18, 0.07), mat_idx=1, bevel=0.01)
    add_box(bm, (0.14, 0.44, 0.78), (0.07, 0.04, 0.05), mat_idx=3)
    return bm


def build_sup_mechanic():
    bm = bmesh.new()
    add_trooper_base(bm, scale=1.02, heavy=True, backpack="engineer")
    # Heavy plasma wrench / welding torch
    add_cyl(bm, (0.12, 0.40, 0.80), 0.035, 0.035, 0.52, segs=8, mat_idx=2, rx=math.pi * 0.5)
    add_box(bm, (0.12, 0.68, 0.80), (0.14, 0.12, 0.08), mat_idx=1, bevel=0.01)
    add_sphere(bm, (0.12, 0.75, 0.80), (0.04, 0.05, 0.04), subdivs=1, mat_idx=3)
    return bm


def build_sup_combat_engineer():
    bm = bmesh.new()
    add_trooper_base(bm, scale=1.02, heavy=True, backpack="engineer")
    # Fortification builder tool + carried blast-wall panel on left arm
    add_box(bm, (0.14, 0.38, 0.80), (0.10, 0.36, 0.12), mat_idx=1, bevel=0.012)
    add_cyl(bm, (0.14, 0.62, 0.80), 0.05, 0.02, 0.16, segs=8, mat_idx=3, rx=math.pi * 0.5)
    add_box(bm, (-0.28, 0.18, 0.78), (0.08, 0.34, 0.48), mat_idx=0, rz=0.2, bevel=0.015)
    return bm


def build_sup_ambulance():
    bm = bmesh.new()
    for sx in (-0.48, 0.48):
        for sy in (-0.48, 0.50):
            add_wheel(bm, sx, sy, 0.20, radius=0.20, width=0.15)
    add_box(bm, (0.0, 0.0, 0.32), (0.90, 1.50, 0.22), mat_idx=2, bevel=0.02)
    # Forward hood + cab
    add_box(bm, (0.0, 0.54, 0.52), (0.86, 0.40, 0.24), mat_idx=0, bevel=0.02)
    add_box(bm, (0.0, 0.24, 0.72), (0.88, 0.36, 0.38), mat_idx=0, bevel=0.02)
    add_box(bm, (0.0, 0.43, 0.76), (0.74, 0.05, 0.18), mat_idx=3)
    # High-roof armored medical module + roof lightbar + cross emblems
    add_box(bm, (0.0, -0.32, 0.76), (0.94, 0.86, 0.64), mat_idx=1, bevel=0.03)
    add_box(bm, (0.0, 0.24, 0.96), (0.56, 0.10, 0.08), mat_idx=3)
    # Roof & side glowing medical cross
    add_box(bm, (0.0, -0.32, 1.09), (0.36, 0.10, 0.03), mat_idx=3)
    add_box(bm, (0.0, -0.32, 1.09), (0.10, 0.36, 0.03), mat_idx=3)
    for sx in (-0.48, 0.48):
        add_box(bm, (sx, -0.32, 0.80), (0.03, 0.32, 0.09), mat_idx=3)
        add_box(bm, (sx, -0.32, 0.80), (0.03, 0.09, 0.32), mat_idx=3)
    return bm


def build_sup_apc():
    bm = bmesh.new()
    # 8x8 sleek amphibious APC
    for sx in (-0.50, 0.50):
        for sy in (-0.56, -0.18, 0.20, 0.58):
            add_wheel(bm, sx, sy, 0.19, radius=0.19, width=0.15)
    add_wedge(bm, (0.0, 0.0, 0.42), (0.94, 1.62), (0.82, 1.38), 0.38, top_offset_y=-0.06, mat_idx=0)
    # Front trim vane & driver vision blocks
    add_box(bm, (0.0, 0.78, 0.44), (0.78, 0.06, 0.18), mat_idx=1, rx=-0.35)
    add_box(bm, (-0.18, 0.52, 0.64), (0.28, 0.12, 0.08), mat_idx=3)
    # Roof troop hatches & compact defensive RWS
    add_box(bm, (0.0, -0.36, 0.64), (0.52, 0.42, 0.06), mat_idx=2, bevel=0.01)
    add_cyl(bm, (0.0, 0.14, 0.68), 0.20, 0.18, 0.12, segs=12, mat_idx=1)
    add_cyl(bm, (0.0, 0.44, 0.72), 0.025, 0.025, 0.46, segs=8, mat_idx=2, rx=math.pi * 0.5)
    add_box(bm, (0.0, -0.78, 0.40), (0.64, 0.06, 0.34), mat_idx=2)
    return bm


# ---------------------------------------------------------------------------
# MAIN BUILD & EXPORT
# ---------------------------------------------------------------------------

def main():
    clear_scene()
    mats = make_unit_mats()

    specs = [
        # Row 0: Barracks Infantry (6)
        ("Unit_Inf_SMG",            build_inf_smg,            (0, 0)),
        ("Unit_Inf_AssaultRifle",   build_inf_assault_rifle,  (1, 0)),
        ("Unit_Inf_Launcher",       build_inf_launcher,       (2, 0)),
        ("Unit_Inf_Sniper",         build_inf_sniper,         (3, 0)),
        ("Unit_Inf_Flamethrower",   build_inf_flamethrower,   (4, 0)),
        ("Unit_Inf_Shotgun",        build_inf_shotgun,        (5, 0)),
        # Row 1: Vehicle Factory Light & Medium (6)
        ("Unit_Veh_Motorcycle",     build_veh_motorcycle,     (0, 1)),
        ("Unit_Veh_Quad",           build_veh_quad,           (1, 1)),
        ("Unit_Veh_Car",            build_veh_car,            (2, 1)),
        ("Unit_Veh_GunTruck",       build_veh_gun_truck,      (3, 1)),
        ("Unit_Veh_Humvee",         build_veh_humvee,         (4, 1)),
        ("Unit_Veh_MRAP",           build_veh_mrap,           (5, 1)),
        # Row 2: Vehicle Factory Heavy & Artillery (7)
        ("Unit_Veh_LightTank",      build_veh_light_tank,     (0, 2)),
        ("Unit_Veh_HeavyTank",      build_veh_heavy_tank,     (1, 2)),
        ("Unit_Veh_MinigunAA",      build_veh_minigun_aa,     (2, 2)),
        ("Unit_Veh_MissileAA",      build_veh_missile_aa,     (3, 2)),
        ("Unit_Veh_LightMortarMRAP",build_veh_light_mortar_mrap, (4, 2)),
        ("Unit_Veh_HeavyArtillery", build_veh_heavy_artillery,(5, 2)),
        ("Unit_Veh_LongRangeArtillery", build_veh_long_range_artillery, (6, 2)),
        # Row 3: Logistics Ground (5) + Support Ground (5) -> split nicely across row 3 & 4
        ("Unit_Log_Driller",        build_log_driller,        (0, 3)),
        ("Unit_Log_TunnelTransport",build_log_tunnel_transport,(1, 3)),
        ("Unit_Log_Builder",        build_log_builder,        (2, 3)),
        ("Unit_Log_CargoTruck",     build_log_cargo_truck,    (3, 3)),
        ("Unit_Log_Porter",         build_log_porter,         (4, 3)),
        ("Unit_Log_RoadLayer",      build_log_road_layer,     (5, 3)),
        ("Unit_Sup_Medic",          build_sup_medic,          (0, 4)),
        ("Unit_Sup_Mechanic",       build_sup_mechanic,       (1, 4)),
        ("Unit_Sup_CombatEngineer", build_sup_combat_engineer,(2, 4)),
        ("Unit_Sup_Ambulance",      build_sup_ambulance,      (3, 4)),
        ("Unit_Sup_APC",            build_sup_apc,            (4, 4)),
    ]

    objs = []
    for name, fn, (gx, gy) in specs:
        bm = fn()
        obj = finalize_mesh(name, bm, mats, hex_centers=None)
        pos = ((gx - 3.0) * 2.5, (gy - 2.0) * 2.6, 0.0)
        obj.location = pos
        objs.append((obj, pos))

    render_contact_sheet(
        objs,
        os.path.join(PREVIEW_DIR, "preview_ground_units.png"),
        os.path.join(PREVIEW_DIR, "Roster_GroundUnits.blend"),
        cam_pos=(0.0, -15.5, 11.5),
        look_at=(0.0, 0.0, 0.4),
        floor_size=(24.0, 18.0),
    )

    for obj, _ in objs:
        export_fbx(obj, os.path.join(ROSTER_OUT_UNITS, f"{obj.name}.fbx"))

    print(f"ROSTER_GROUND_UNITS_OK count={len(objs)}")


if __name__ == "__main__":
    main()
