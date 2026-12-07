"""
FactionCommand — AAA Blender Sculpt Pipeline: Airfield, Shipyard, Orbital Bay,
Air/Sea/Orbital Logistics & Support Ships (31 FBXs).
Run via:
  blender --background --python Tools/Blender/Roster/build_air_naval_orbital_units.py

Produces 31 unique AAA hard-surface FBXs in Assets/Resources/RosterMeshes/Units/:
  - Airfield (10): Fighter, Attack, Bomber, Heli, Drone (each Light & Heavy)
  - Shipyard (7): PatrolBoat, Destroyer, Frigate, Cruiser, Battleship, Carrier, Submarine
  - Orbital Bay (6): Fighter_Light, Fighter_Heavy, StrikePlatform, DropPod, ReconSatellite, SpaceStation
  - Logistics Bay Air/Sea/Orbital (5): TransportPlane, TransportHeli, CargoShip, LandingCraft, OrbitalCargoShuttle
  - Support Bay Ships (3): RepairShip, Minesweeper, RadarPicket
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
# SHARED AIR / SHIP HELPERS
# ---------------------------------------------------------------------------

def add_ship_hull(bm, beam=0.56, length=1.80, height=0.30, bow_len=0.45):
    body_len = length - bow_len
    add_wedge(bm, (0.0, -bow_len * 0.45, height * 0.5), (beam * 0.78, body_len), (beam, body_len + 0.08), height, mat_idx=0)
    # Tapered bow
    add_wedge(bm, (0.0, body_len * 0.5 + bow_len * 0.05, height * 0.52), (beam * 0.72, bow_len), (0.06, bow_len * 0.75), height * 1.04, top_offset_y=bow_len * 0.14, mat_idx=0)
    # Waterline dark hull stripe
    add_box(bm, (0.0, -bow_len * 0.25, 0.04), (beam * 0.84, body_len + bow_len * 0.5, 0.08), mat_idx=2)
    # Deck dark plate
    add_box(bm, (0.0, -bow_len * 0.35, height + 0.015), (beam * 0.88, body_len * 0.94, 0.03), mat_idx=2)


def add_naval_turret(bm, y_pos, z_base, scale=1.0, barrels=1):
    s = scale
    add_wedge(bm, (0.0, y_pos, z_base + 0.07 * s), (0.18 * s, 0.22 * s), (0.14 * s, 0.16 * s), 0.14 * s, mat_idx=1)
    offsets = [0.0] if barrels == 1 else ([-0.032 * s, 0.032 * s] if barrels == 2 else [-0.05 * s, 0.0, 0.05 * s])
    for ox in offsets:
        add_cyl(bm, (ox, y_pos + 0.22 * s, z_base + 0.09 * s), 0.016 * s, 0.013 * s, 0.34 * s, segs=8, mat_idx=2, rx=-math.pi * 0.5 + 0.14)


def add_rotor(bm, center, radius=0.68, blades=4):
    add_cyl(bm, center, 0.07, 0.06, 0.10, segs=10, mat_idx=2)
    for k in range(blades):
        a = k * (2.0 * math.pi / blades) + 0.25
        add_box(
            bm,
            (center[0] + math.cos(a) * radius * 0.5, center[1] + math.sin(a) * radius * 0.5, center[2] + 0.04),
            (radius, 0.065, 0.016),
            mat_idx=2,
            rz=a,
        )


# ---------------------------------------------------------------------------
# 1. AIRFIELD (10 — Light & Heavy of Fighter, Attack, Bomber, Heli, Drone)
# ---------------------------------------------------------------------------

def build_air_fighter(heavy=False):
    bm = bmesh.new()
    s = 1.15 if heavy else 0.95
    # Needle fuselage + forward intakes
    add_wedge(bm, (0.0, 0.0, 0.28), (0.28 * s, 1.30 * s), (0.20 * s, 1.10 * s), 0.20 * s, mat_idx=0)
    add_cyl(bm, (0.0, 0.86 * s, 0.26), 0.12 * s, 0.015, 0.48 * s, segs=10, mat_idx=1, rx=-math.pi * 0.5)
    # Swept delta wings
    for side in (-1.0, 1.0):
        add_box(bm, (side * 0.46 * s, -0.06 * s, 0.26), (0.72 * s, 0.36 * s, 0.04), mat_idx=0, rz=-side * 0.48, bevel=0.008)
        # Wingtip missile rail
        add_cyl(bm, (side * 0.78 * s, -0.14 * s, 0.26), 0.024, 0.018, 0.40 * s, segs=8, mat_idx=1, rx=math.pi * 0.5)
        # Canted twin tail fins
        add_box(bm, (side * 0.16 * s, -0.52 * s, 0.44), (0.04, 0.30 * s, 0.28 * s), mat_idx=1, ry=side * 0.32)
        if heavy:
            # Twin afterburners
            add_cyl(bm, (side * 0.10 * s, -0.68 * s, 0.26), 0.075, 0.065, 0.20, segs=10, mat_idx=2, rx=math.pi * 0.5)
            add_cyl(bm, (side * 0.10 * s, -0.78 * s, 0.26), 0.055, 0.045, 0.06, segs=10, mat_idx=3, rx=math.pi * 0.5)
    if not heavy:
        add_cyl(bm, (0.0, -0.66 * s, 0.26), 0.085, 0.07, 0.20, segs=10, mat_idx=2, rx=math.pi * 0.5)
        add_cyl(bm, (0.0, -0.76 * s, 0.26), 0.065, 0.05, 0.06, segs=10, mat_idx=3, rx=math.pi * 0.5)
    # Bubble canopy
    add_sphere(bm, (0.0, 0.28 * s, 0.38), (0.10 * s, 0.26 * s, 0.09 * s), subdivs=2, mat_idx=3)
    return bm


def build_air_attack(heavy=False):
    bm = bmesh.new()
    s = 1.12 if heavy else 0.96
    # Armored CAS fuselage (A-10 / Frogfoot inspired) + nose gatling
    add_box(bm, (0.0, 0.02, 0.28), (0.30 * s, 1.32 * s, 0.22 * s), mat_idx=0, bevel=0.03)
    add_cyl(bm, (0.0, 0.80 * s, 0.24), 0.05, 0.035, 0.32 * s, segs=8, mat_idx=2, rx=-math.pi * 0.5)
    add_sphere(bm, (0.0, 0.36 * s, 0.40), (0.11 * s, 0.24 * s, 0.10 * s), subdivs=2, mat_idx=3)
    # Straight thick ordnance wings with rocket pods
    add_box(bm, (0.0, 0.04, 0.26), (1.72 * s, 0.36 * s, 0.055), mat_idx=0, bevel=0.01)
    for side in (-1.0, 1.0):
        for wx in (0.40, 0.66):
            add_cyl(bm, (side * wx * s, 0.06, 0.18), 0.048 * s, 0.045 * s, 0.34 * s, segs=8, mat_idx=1, rx=math.pi * 0.5)
        # High dorsal twin turbofan pods
        add_cyl(bm, (side * 0.22 * s, -0.34 * s, 0.46), 0.10 * s, 0.09 * s, 0.44 * s, segs=12, mat_idx=2, rx=math.pi * 0.5)
        add_cyl(bm, (side * 0.22 * s, -0.56 * s, 0.46), 0.07 * s, 0.06 * s, 0.06, segs=10, mat_idx=3, rx=math.pi * 0.5)
        # Twin vertical tail stabilizers
        add_box(bm, (side * 0.34 * s, -0.60 * s, 0.42), (0.04, 0.24 * s, 0.28 * s), mat_idx=1)
    add_box(bm, (0.0, -0.60 * s, 0.32), (0.76 * s, 0.20 * s, 0.04), mat_idx=0)
    return bm


def build_air_bomber(heavy=False):
    bm = bmesh.new()
    if not heavy:
        # Light tactical supersonic bomber (swept swing-wing)
        add_wedge(bm, (0.0, 0.0, 0.30), (0.38, 1.56), (0.28, 1.30), 0.24, mat_idx=0)
        add_cyl(bm, (0.0, 0.92, 0.28), 0.15, 0.02, 0.44, segs=10, mat_idx=1, rx=-math.pi * 0.5)
        add_box(bm, (0.0, 0.50, 0.42), (0.22, 0.32, 0.10), mat_idx=3, bevel=0.015)
        for side in (-1.0, 1.0):
            add_box(bm, (side * 0.56, -0.06, 0.28), (0.94, 0.38, 0.055), mat_idx=0, rz=-side * 0.36, bevel=0.01)
            add_cyl(bm, (side * 0.28, -0.22, 0.20), 0.09, 0.08, 0.50, segs=10, mat_idx=2, rx=math.pi * 0.5)
            add_cyl(bm, (side * 0.28, -0.48, 0.20), 0.07, 0.06, 0.06, segs=10, mat_idx=3, rx=math.pi * 0.5)
        add_box(bm, (0.0, -0.66, 0.50), (0.05, 0.36, 0.38), mat_idx=1)
        add_box(bm, (0.0, -0.66, 0.34), (0.72, 0.22, 0.04), mat_idx=0)
    else:
        # Heavy stealth flying-wing strategic bomber (B-2 / strategic silhouette)
        add_wedge(bm, (0.0, 0.14, 0.28), (0.64, 1.06), (0.48, 0.84), 0.22, mat_idx=0)
        add_box(bm, (0.0, 0.40, 0.38), (0.34, 0.24, 0.09), mat_idx=3, bevel=0.012)
        for side in (-1.0, 1.0):
            add_box(bm, (side * 0.68, -0.08, 0.24), (1.16, 0.56, 0.08), mat_idx=0, rz=-side * 0.52, bevel=0.015)
            add_box(bm, (side * 0.34, 0.06, 0.34), (0.20, 0.52, 0.10), mat_idx=2, bevel=0.012)
            add_box(bm, (side * 0.34, -0.24, 0.30), (0.18, 0.08, 0.07), mat_idx=3)
            # Sawtooth trailing edge accent
            add_box(bm, (side * 0.42, -0.40, 0.24), (0.56, 0.16, 0.06), mat_idx=1, rz=side * 0.42)
    return bm


def build_air_heli(heavy=False):
    bm = bmesh.new()
    s = 1.14 if heavy else 0.94
    # Gunship fuselage + tandem cockpit + tail boom
    add_wedge(bm, (0.0, 0.12, 0.34), (0.34 * s, 0.96 * s), (0.26 * s, 0.80 * s), 0.30 * s, mat_idx=0)
    add_box(bm, (0.0, 0.42 * s, 0.44), (0.24 * s, 0.42 * s, 0.18 * s), mat_idx=3, rx=0.22, bevel=0.02)
    # Chin turret autocannon
    add_cyl(bm, (0.0, 0.68 * s, 0.20), 0.028, 0.024, 0.30 * s, segs=8, mat_idx=2, rx=math.pi * 0.5)
    # Stub weapon wings + rocket pods
    wing_w = 1.06 if heavy else 0.72
    add_box(bm, (0.0, 0.08, 0.32), (wing_w * s, 0.22 * s, 0.05), mat_idx=1, bevel=0.008)
    for side in (-1.0, 1.0):
        add_cyl(bm, (side * wing_w * 0.42 * s, 0.10, 0.24), 0.065 * s, 0.065 * s, 0.28 * s, segs=8, mat_idx=2, rx=math.pi * 0.5)
        if heavy:
            # Twin side engine nacelles
            add_cyl(bm, (side * 0.24 * s, 0.0, 0.48), 0.09, 0.08, 0.42 * s, segs=10, mat_idx=2, rx=math.pi * 0.5)
        # Landing skids
        add_cyl(bm, (side * 0.24 * s, 0.10, 0.06), 0.022, 0.022, 0.76 * s, segs=8, mat_idx=2, rx=math.pi * 0.5)
        add_box(bm, (side * 0.20 * s, 0.10, 0.16), (0.04, 0.38 * s, 0.16), mat_idx=2)
    # Tail boom + tail fin + tail rotor
    add_box(bm, (0.0, -0.58 * s, 0.38), (0.12 * s, 0.72 * s, 0.14 * s), mat_idx=0, bevel=0.015)
    add_box(bm, (0.0, -0.92 * s, 0.52), (0.04, 0.22 * s, 0.32 * s), mat_idx=1)
    add_cyl(bm, (0.06, -0.92 * s, 0.56), 0.14, 0.14, 0.02, segs=10, mat_idx=2, ry=math.pi * 0.5)
    # Main rotor
    add_rotor(bm, (0.0, 0.08, 0.62), radius=0.78 * s, blades=5 if heavy else 4)
    return bm


def build_air_drone(heavy=False):
    bm = bmesh.new()
    if not heavy:
        # Light quad-rotor / sleek recon UAV
        add_box(bm, (0.0, 0.0, 0.22), (0.28, 0.42, 0.12), mat_idx=0, bevel=0.02)
        add_sphere(bm, (0.0, 0.16, 0.14), (0.08, 0.08, 0.07), subdivs=2, mat_idx=3)
        for sx in (-0.36, 0.36):
            for sy in (-0.32, 0.32):
                add_box(bm, (sx * 0.5, sy * 0.5, 0.24), (0.44, 0.05, 0.04), mat_idx=2, rz=math.atan2(sy, sx))
                add_cyl(bm, (sx, sy, 0.26), 0.18, 0.18, 0.03, segs=12, mat_idx=1)
                add_cyl(bm, (sx, sy, 0.28), 0.14, 0.14, 0.015, segs=10, mat_idx=3)
    else:
        # Heavy UCAV Reaper/Predator-style hunter-killer drone
        add_cyl(bm, (0.0, 0.04, 0.28), 0.13, 0.10, 1.38, segs=12, mat_idx=0, rx=-math.pi * 0.5)
        add_sphere(bm, (0.0, 0.54, 0.34), (0.14, 0.24, 0.12), subdivs=2, mat_idx=1)
        add_sphere(bm, (0.0, 0.56, 0.18), (0.09, 0.09, 0.08), subdivs=2, mat_idx=3)
        # Long high-aspect wings + underwing missiles
        add_box(bm, (0.0, 0.04, 0.28), (1.84, 0.22, 0.04), mat_idx=0, bevel=0.008)
        for side in (-1.0, 1.0):
            add_cyl(bm, (side * 0.42, 0.04, 0.20), 0.032, 0.028, 0.36, segs=8, mat_idx=1, rx=math.pi * 0.5)
            add_box(bm, (side * 0.18, -0.58, 0.40), (0.04, 0.24, 0.28), mat_idx=1, ry=side * 0.48)
        # Rear pusher prop
        add_cyl(bm, (0.0, -0.68, 0.28), 0.16, 0.16, 0.02, segs=12, mat_idx=2, rx=math.pi * 0.5)
    return bm


# ---------------------------------------------------------------------------
# 2. SHIPYARD — COMBAT SHIPS (7)
# ---------------------------------------------------------------------------

def build_nav_patrol_boat():
    bm = bmesh.new()
    add_ship_hull(bm, beam=0.46, length=1.36, height=0.22, bow_len=0.42)
    add_box(bm, (0.0, -0.06, 0.34), (0.34, 0.44, 0.22), mat_idx=0, bevel=0.02)
    add_box(bm, (0.0, 0.16, 0.38), (0.28, 0.05, 0.09), mat_idx=3)
    add_cyl(bm, (0.0, -0.14, 0.58), 0.02, 0.015, 0.28, segs=6, mat_idx=2)
    add_naval_turret(bm, 0.36, 0.22, scale=0.72, barrels=1)
    return bm


def build_nav_destroyer():
    bm = bmesh.new()
    add_ship_hull(bm, beam=0.52, length=1.78, height=0.26, bow_len=0.48)
    # Stealth angled superstructure + Aegis panels + VLS deck + helipad
    add_wedge(bm, (0.0, 0.02, 0.44), (0.42, 0.72), (0.30, 0.54), 0.34, mat_idx=0)
    add_box(bm, (0.0, 0.32, 0.50), (0.28, 0.06, 0.10), mat_idx=3)
    add_box(bm, (0.0, -0.16, 0.68), (0.22, 0.24, 0.20), mat_idx=2, bevel=0.015)
    add_cyl(bm, (0.0, 0.06, 0.80), 0.03, 0.015, 0.38, segs=8, mat_idx=1)
    add_naval_turret(bm, 0.56, 0.26, scale=0.85, barrels=1)
    # VLS cell grid
    add_box(bm, (0.0, 0.38, 0.28), (0.24, 0.18, 0.04), mat_idx=1)
    return bm


def build_nav_frigate():
    bm = bmesh.new()
    add_ship_hull(bm, beam=0.50, length=1.64, height=0.26, bow_len=0.46)
    # Integrated stealth pyramid mast (FREMM / Zumwalt-inspired)
    add_wedge(bm, (0.0, 0.06, 0.42), (0.40, 0.62), (0.24, 0.42), 0.32, mat_idx=0)
    add_wedge(bm, (0.0, 0.08, 0.72), (0.20, 0.22), (0.08, 0.10), 0.34, mat_idx=1)
    add_box(bm, (0.0, 0.30, 0.48), (0.26, 0.05, 0.08), mat_idx=3)
    add_naval_turret(bm, 0.50, 0.26, scale=0.80, barrels=1)
    # Aft hangar & missile box
    add_box(bm, (0.0, -0.34, 0.38), (0.36, 0.34, 0.22), mat_idx=2, bevel=0.015)
    add_box(bm, (0.0, -0.64, 0.28), (0.36, 0.24, 0.03), mat_idx=1)
    return bm


def build_nav_cruiser():
    bm = bmesh.new()
    add_ship_hull(bm, beam=0.58, length=1.92, height=0.28, bow_len=0.50)
    # Dual forward/aft twin turrets + tall twin-funnel superstructure
    add_wedge(bm, (0.0, 0.0, 0.48), (0.46, 0.88), (0.34, 0.64), 0.38, mat_idx=0)
    add_box(bm, (0.0, 0.36, 0.56), (0.32, 0.06, 0.10), mat_idx=3)
    for fy in (-0.22, 0.14):
        add_box(bm, (0.0, fy, 0.76), (0.24, 0.18, 0.24), mat_idx=2, bevel=0.015)
    add_box(bm, (0.0, 0.14, 0.96), (0.32, 0.06, 0.08), mat_idx=1)
    add_naval_turret(bm, 0.62, 0.28, scale=0.95, barrels=2)
    add_naval_turret(bm, -0.64, 0.28, scale=0.92, barrels=2)
    return bm


def build_nav_battleship():
    bm = bmesh.new()
    add_ship_hull(bm, beam=0.68, length=2.12, height=0.32, bow_len=0.52)
    # Heavy citadel pagoda superstructure + THREE triple-barrel main turrets!
    add_wedge(bm, (0.0, -0.02, 0.54), (0.50, 0.84), (0.36, 0.58), 0.44, mat_idx=0)
    add_box(bm, (0.0, 0.14, 0.88), (0.30, 0.28, 0.26), mat_idx=1, bevel=0.015)
    add_box(bm, (0.0, 0.29, 0.88), (0.24, 0.05, 0.08), mat_idx=3)
    add_box(bm, (0.0, -0.22, 0.82), (0.28, 0.24, 0.24), mat_idx=2, bevel=0.015)
    add_naval_turret(bm, 0.72, 0.32, scale=1.02, barrels=3)
    add_naval_turret(bm, 0.44, 0.44, scale=0.96, barrels=3)
    add_box(bm, (0.0, 0.44, 0.38), (0.30, 0.26, 0.12), mat_idx=0)
    add_naval_turret(bm, -0.70, 0.32, scale=1.00, barrels=3)
    return bm


def build_nav_carrier():
    bm = bmesh.new()
    # Wide lower hull + overhanging angled flat flight deck + starboard island!
    add_ship_hull(bm, beam=0.66, length=2.04, height=0.30, bow_len=0.36)
    # Flat flight deck with angled runway overhang
    add_box(bm, (0.0, 0.0, 0.36), (0.94, 2.02, 0.08), mat_idx=2, bevel=0.015)
    add_box(bm, (-0.18, -0.08, 0.37), (0.44, 1.56, 0.07), mat_idx=2, rz=0.14)
    # Runway stripe glow
    add_box(bm, (-0.12, 0.0, 0.41), (0.05, 1.72, 0.015), mat_idx=3, rz=0.06)
    add_box(bm, (0.20, 0.18, 0.41), (0.04, 1.44, 0.015), mat_idx=1)
    # Starboard carrier island tower + radar mast
    add_box(bm, (0.36, -0.18, 0.62), (0.20, 0.48, 0.44), mat_idx=0, bevel=0.02)
    add_box(bm, (0.36, -0.02, 0.74), (0.18, 0.14, 0.10), mat_idx=3)
    add_cyl(bm, (0.36, -0.22, 0.98), 0.03, 0.018, 0.32, segs=8, mat_idx=1)
    # Micro parked fighter silhouettes on deck
    for py in (-0.64, -0.34, 0.56):
        add_box(bm, (-0.28, py, 0.43), (0.22, 0.14, 0.04), mat_idx=0)
    return bm


def build_nav_submarine():
    bm = bmesh.new()
    # Sleek teardrop cigar hull + tall conning sail + dive planes + stern cruciform fins
    add_cyl(bm, (0.0, -0.04, 0.24), 0.22, 0.22, 1.24, segs=16, mat_idx=2, rx=math.pi * 0.5)
    add_sphere(bm, (0.0, 0.58, 0.24), (0.22, 0.36, 0.21), subdivs=2, mat_idx=2)
    add_cyl(bm, (0.0, -0.82, 0.24), 0.06, 0.22, 0.36, segs=14, mat_idx=2, rx=-math.pi * 0.5)
    # Conning tower / sail + periscopes + fairwater planes
    add_box(bm, (0.0, 0.18, 0.52), (0.16, 0.42, 0.34), mat_idx=0, bevel=0.025)
    add_box(bm, (0.0, 0.18, 0.56), (0.52, 0.14, 0.03), mat_idx=1)
    add_cyl(bm, (0.0, 0.26, 0.78), 0.022, 0.018, 0.22, segs=8, mat_idx=1)
    add_box(bm, (0.0, 0.40, 0.56), (0.10, 0.04, 0.08), mat_idx=3)
    # Stern fins
    add_box(bm, (0.0, -0.88, 0.24), (0.44, 0.16, 0.03), mat_idx=1)
    add_box(bm, (0.0, -0.88, 0.24), (0.03, 0.16, 0.40), mat_idx=1)
    return bm


# ---------------------------------------------------------------------------
# 3. ORBITAL BAY (6)
# ---------------------------------------------------------------------------

def build_orb_fighter(heavy=False):
    bm = bmesh.new()
    s = 1.15 if heavy else 0.95
    # Space-superiority starfighter with split X-wings & glowing ion drives
    add_wedge(bm, (0.0, 0.08, 0.32), (0.32 * s, 1.24 * s), (0.20 * s, 1.00 * s), 0.22 * s, mat_idx=0)
    add_cyl(bm, (0.0, 0.86 * s, 0.30), 0.11 * s, 0.02, 0.42 * s, segs=8, mat_idx=1, rx=-math.pi * 0.5)
    add_sphere(bm, (0.0, 0.22 * s, 0.44), (0.11 * s, 0.24 * s, 0.10 * s), subdivs=2, mat_idx=3)
    angles = (0.34, -0.34) if heavy else (0.14,)
    for side in (-1.0, 1.0):
        for ang in angles:
            add_box(bm, (side * 0.54 * s, -0.06, 0.32 + ang * 0.28), (0.76 * s, 0.28 * s, 0.045), mat_idx=0, ry=-side * ang, rz=-side * 0.25, bevel=0.008)
            add_cyl(bm, (side * 0.88 * s, 0.04, 0.32 + ang * 0.42), 0.026, 0.018, 0.50 * s, segs=8, mat_idx=1, rx=math.pi * 0.5)
        # Ion engine pods
        add_cyl(bm, (side * 0.16 * s, -0.56 * s, 0.32), 0.085 * s, 0.075 * s, 0.26 * s, segs=10, mat_idx=2, rx=math.pi * 0.5)
        add_cyl(bm, (side * 0.16 * s, -0.70 * s, 0.32), 0.068 * s, 0.055 * s, 0.06, segs=10, mat_idx=3, rx=math.pi * 0.5)
    return bm


def build_orb_strike_platform():
    bm = bmesh.new()
    # Heavy orbital kinetic/laser bombardment platform (catamaran weapons barge)
    add_box(bm, (0.0, 0.0, 0.42), (0.56, 1.56, 0.32), mat_idx=0, bevel=0.03)
    for side in (-1.0, 1.0):
        add_box(bm, (side * 0.52, 0.06, 0.38), (0.30, 1.44, 0.26), mat_idx=1, bevel=0.025)
        add_box(bm, (side * 0.52, -0.68, 0.38), (0.20, 0.08, 0.16), mat_idx=3)
    # Central spinal rail-laser & downward orbital strike aperture
    add_cyl(bm, (0.0, 0.38, 0.42), 0.14, 0.10, 1.12, segs=12, mat_idx=2, rx=-math.pi * 0.5)
    add_cyl(bm, (0.0, 0.96, 0.42), 0.10, 0.08, 0.10, segs=12, mat_idx=3, rx=-math.pi * 0.5)
    add_cyl(bm, (0.0, 0.0, 0.18), 0.22, 0.14, 0.18, segs=12, mat_idx=3)
    # Solar radiator wings
    for side in (-1.0, 1.0):
        add_box(bm, (side * 0.98, -0.18, 0.42), (0.54, 0.68, 0.04), mat_idx=2)
    return bm


def build_orb_drop_pod():
    bm = bmesh.new()
    # Armored hexagonal orbital assault drop pod with ablative heat-shield & retro fins
    add_prism(bm, (0.0, 0.0, 0.14), 0.48, 0.22, sides=6, mat_idx=2, taper=0.88)
    add_prism(bm, (0.0, 0.0, 0.52), 0.44, 0.58, sides=6, mat_idx=0, taper=0.72)
    add_prism(bm, (0.0, 0.0, 0.92), 0.30, 0.24, sides=6, mat_idx=1, taper=0.45)
    # 3 heavy armored deployment petals / fins
    for k in range(3):
        a = k * (2.0 * math.pi / 3.0) + math.pi / 6.0
        add_box(bm, (math.cos(a) * 0.46, math.sin(a) * 0.46, 0.46), (0.12, 0.24, 0.54), mat_idx=1, rz=a, bevel=0.015)
        add_box(bm, (math.cos(a) * 0.44, math.sin(a) * 0.44, 0.84), (0.08, 0.12, 0.14), mat_idx=3, rz=a)
    return bm


def build_orb_recon_satellite():
    bm = bmesh.new()
    # Octagonal gold-foil/accent bus + twin large solar panel wings + nadir optical sensor dish
    add_prism(bm, (0.0, 0.0, 0.52), 0.30, 0.46, sides=8, mat_idx=1)
    add_cyl(bm, (0.0, 0.0, 0.24), 0.16, 0.24, 0.18, segs=12, mat_idx=2)
    add_sphere(bm, (0.0, 0.0, 0.18), (0.12, 0.12, 0.08), subdivs=2, mat_idx=3)
    # Twin long solar arrays
    for side in (-1.0, 1.0):
        add_box(bm, (side * 0.82, 0.0, 0.52), (0.98, 0.46, 0.03), mat_idx=0, rx=0.22, bevel=0.006)
        add_box(bm, (side * 0.82, 0.0, 0.54), (0.90, 0.38, 0.02), mat_idx=3, rx=0.22)
    # High-gain comms dish on top
    add_cyl(bm, (0.0, 0.16, 0.88), 0.24, 0.04, 0.10, segs=14, mat_idx=0, rx=0.5)
    return bm


def build_orb_space_station():
    bm = bmesh.new()
    # Iconic spinning-habitat ring + central command spire + 4 docking trusses + solar wings
    add_cyl(bm, (0.0, 0.0, 0.58), 0.26, 0.22, 1.08, segs=12, mat_idx=0)
    add_cyl(bm, (0.0, 0.0, 1.18), 0.12, 0.03, 0.32, segs=10, mat_idx=1)
    add_sphere(bm, (0.0, 0.0, 0.96), (0.30, 0.30, 0.18), subdivs=2, mat_idx=3)
    # Segmented octagonal habitat ring (8 segments + 4 radial spokes)
    r_ring = 0.78
    for k in range(8):
        a = k * (math.pi / 4.0)
        add_box(bm, (math.cos(a) * r_ring, math.sin(a) * r_ring, 0.56), (0.22, 0.62, 0.18), mat_idx=0, rz=a, bevel=0.02)
        add_box(bm, (math.cos(a) * (r_ring + 0.08), math.sin(a) * (r_ring + 0.08), 0.56), (0.08, 0.42, 0.07), mat_idx=3, rz=a)
    for k in range(4):
        a = k * (math.pi * 0.5)
        add_box(bm, (math.cos(a) * 0.42, math.sin(a) * 0.42, 0.56), (0.64, 0.12, 0.12), mat_idx=1, rz=a)
    return bm


# ---------------------------------------------------------------------------
# 4. LOGISTICS BAY — AIR / SEA / ORBITAL (5)
# ---------------------------------------------------------------------------

def build_log_transport_plane():
    bm = bmesh.new()
    # Fat C-130 / C-17 tactical cargo aircraft with high wings, 4 engines & T-tail
    add_cyl(bm, (0.0, 0.02, 0.34), 0.26, 0.24, 1.56, segs=14, mat_idx=0, rx=math.pi * 0.5)
    add_sphere(bm, (0.0, 0.80, 0.32), (0.24, 0.28, 0.22), subdivs=2, mat_idx=0)
    add_box(bm, (0.0, 0.84, 0.42), (0.28, 0.12, 0.10), mat_idx=3, rx=0.25)
    # High straight cargo wings + 4 underslung engine nacelles
    add_box(bm, (0.0, 0.08, 0.52), (1.96, 0.36, 0.06), mat_idx=0, bevel=0.01)
    for side in (-1.0, 1.0):
        for wx in (0.42, 0.72):
            add_cyl(bm, (side * wx, 0.18, 0.44), 0.065, 0.06, 0.30, segs=10, mat_idx=2, rx=math.pi * 0.5)
            add_cyl(bm, (side * wx, 0.34, 0.44), 0.12, 0.12, 0.02, segs=10, mat_idx=1, rx=math.pi * 0.5)
    # Tall T-tail
    add_box(bm, (0.0, -0.74, 0.66), (0.06, 0.32, 0.56), mat_idx=1)
    add_box(bm, (0.0, -0.78, 0.94), (0.76, 0.22, 0.05), mat_idx=0)
    return bm


def build_log_transport_heli():
    bm = bmesh.new()
    # Tandem-rotor Chinook-style heavy cargo helicopter!
    add_box(bm, (0.0, 0.0, 0.32), (0.44, 1.38, 0.34), mat_idx=0, bevel=0.04)
    add_box(bm, (0.0, 0.68, 0.36), (0.36, 0.18, 0.22), mat_idx=3, rx=0.3)
    # Side fuel sponsons
    for side in (-1.0, 1.0):
        add_box(bm, (side * 0.26, -0.04, 0.20), (0.14, 1.08, 0.16), mat_idx=1, bevel=0.02)
    # Front & rear rotor pylons + twin overlapping rotors
    add_box(bm, (0.0,  0.46, 0.54), (0.20, 0.24, 0.16), mat_idx=2)
    add_box(bm, (0.0, -0.58, 0.62), (0.22, 0.32, 0.32), mat_idx=1)
    add_rotor(bm, (0.0,  0.46, 0.66), radius=0.62, blades=3)
    add_rotor(bm, (0.0, -0.58, 0.80), radius=0.62, blades=3)
    return bm


def build_log_cargo_ship():
    bm = bmesh.new()
    add_ship_hull(bm, beam=0.68, length=1.96, height=0.28, bow_len=0.38)
    # Aft bridge house
    add_box(bm, (0.0, -0.68, 0.52), (0.56, 0.34, 0.44), mat_idx=0, bevel=0.02)
    add_box(bm, (0.0, -0.50, 0.66), (0.62, 0.08, 0.10), mat_idx=3)
    # Stacked intermodal shipping containers across forward deck
    for iy in (-0.30, 0.04, 0.38):
        for ix in (-0.17, 0.17):
            add_box(bm, (ix, iy, 0.40), (0.28, 0.30, 0.20), mat_idx=1 if (iy > 0) else 0, bevel=0.01)
            add_box(bm, (ix, iy, 0.59), (0.26, 0.28, 0.16), mat_idx=2 if (ix > 0) else 1, bevel=0.01)
    return bm


def build_log_landing_craft():
    bm = bmesh.new()
    # Flat-bottomed amphibious assault craft (LCAC / LCU) with bow drop ramp
    add_box(bm, (0.0, 0.0, 0.12), (0.86, 1.56, 0.18), mat_idx=2, bevel=0.02)
    # Side armored gunwales + open vehicle well deck
    for sx in (-0.38, 0.38):
        add_box(bm, (sx, -0.02, 0.30), (0.12, 1.48, 0.24), mat_idx=0, bevel=0.015)
    # Large hinged bow drop ramp
    add_box(bm, (0.0, 0.80, 0.26), (0.74, 0.08, 0.36), mat_idx=1, rx=-0.22, bevel=0.012)
    # Aft twin ducted hover-fans & pilothouse
    add_box(bm, (0.28, -0.58, 0.48), (0.26, 0.32, 0.26), mat_idx=0, bevel=0.015)
    add_box(bm, (0.28, -0.41, 0.52), (0.22, 0.04, 0.10), mat_idx=3)
    for sx in (-0.22, 0.04):
        add_cyl(bm, (sx, -0.66, 0.38), 0.14, 0.14, 0.16, segs=12, mat_idx=1, rx=math.pi * 0.5)
    return bm


def build_log_orbital_cargo_shuttle():
    bm = bmesh.new()
    # Bulky lifting-body orbital cargo shuttle with delta stub-wings & ventral cargo bay
    add_wedge(bm, (0.0, 0.04, 0.36), (0.58, 1.44), (0.44, 1.18), 0.36, mat_idx=0)
    add_box(bm, (0.0, 0.58, 0.46), (0.36, 0.26, 0.14), mat_idx=3, rx=0.3, bevel=0.015)
    # Delta stub-wings + twin outboard VTOL thruster pods
    for side in (-1.0, 1.0):
        add_box(bm, (side * 0.54, -0.14, 0.26), (0.64, 0.56, 0.08), mat_idx=1, rz=-side * 0.36, bevel=0.012)
        add_cyl(bm, (side * 0.82, -0.20, 0.30), 0.12, 0.10, 0.54, segs=10, mat_idx=2, rx=math.pi * 0.5)
        add_cyl(bm, (side * 0.82, -0.48, 0.30), 0.09, 0.08, 0.07, segs=10, mat_idx=3, rx=math.pi * 0.5)
        add_box(bm, (side * 0.24, -0.62, 0.62), (0.05, 0.30, 0.34), mat_idx=1, ry=side * 0.25)
    # Ventral cargo pod
    add_box(bm, (0.0, -0.04, 0.12), (0.44, 0.86, 0.16), mat_idx=2, bevel=0.015)
    return bm


# ---------------------------------------------------------------------------
# 5. SUPPORT BAY — SHIPS (3)
# ---------------------------------------------------------------------------

def build_sup_repair_ship():
    bm = bmesh.new()
    add_ship_hull(bm, beam=0.64, length=1.78, height=0.28, bow_len=0.40)
    # Aft workshop deckhouse + two heavy deck cranes + spare hull plates
    add_box(bm, (0.0, -0.44, 0.52), (0.50, 0.56, 0.42), mat_idx=0, bevel=0.02)
    add_box(bm, (0.0, -0.15, 0.62), (0.44, 0.06, 0.10), mat_idx=3)
    for sx in (-0.22, 0.22):
        add_cyl(bm, (sx, 0.24, 0.44), 0.06, 0.05, 0.32, segs=8, mat_idx=1)
        add_box(bm, (sx, 0.46, 0.66), (0.07, 0.52, 0.07), mat_idx=1, rx=0.45)
    add_box(bm, (0.0, 0.06, 0.36), (0.42, 0.28, 0.14), mat_idx=2, bevel=0.01)
    return bm


def build_sup_minesweeper():
    bm = bmesh.new()
    add_ship_hull(bm, beam=0.52, length=1.52, height=0.24, bow_len=0.40)
    # Forward compact bridge + aft large acoustic/magnetic minesweeping winch & paravane crane
    add_box(bm, (0.0, 0.16, 0.42), (0.38, 0.48, 0.30), mat_idx=0, bevel=0.02)
    add_box(bm, (0.0, 0.41, 0.48), (0.32, 0.05, 0.10), mat_idx=3)
    # Large aft cable reel drum + A-frame sweep gantry
    add_cyl(bm, (0.0, -0.34, 0.38), 0.16, 0.16, 0.32, segs=12, mat_idx=1, ry=math.pi * 0.5)
    for sx in (-0.22, 0.22):
        add_box(bm, (sx, -0.64, 0.42), (0.05, 0.08, 0.38), mat_idx=2, rx=-0.3)
    add_box(bm, (0.0, -0.70, 0.60), (0.48, 0.06, 0.06), mat_idx=1)
    # Bow sonar dome glow
    add_sphere(bm, (0.0, 0.66, 0.14), (0.12, 0.12, 0.08), subdivs=2, mat_idx=3)
    return bm


def build_sup_radar_picket():
    bm = bmesh.new()
    add_ship_hull(bm, beam=0.56, length=1.74, height=0.26, bow_len=0.46)
    # Tall EW superstructure + giant radome golfball + dual long-range rotating radar arrays
    add_box(bm, (0.0, 0.02, 0.44), (0.44, 0.78, 0.32), mat_idx=0, bevel=0.02)
    add_box(bm, (0.0, 0.42, 0.50), (0.34, 0.05, 0.10), mat_idx=3)
    # Huge white/glow sensor radome
    add_sphere(bm, (0.0, 0.14, 0.80), (0.24, 0.24, 0.24), subdivs=2, mat_idx=1)
    # Giant aft early-warning dish array
    add_cyl(bm, (0.0, -0.32, 0.76), 0.06, 0.04, 0.36, segs=8, mat_idx=2)
    add_box(bm, (0.0, -0.32, 0.98), (0.64, 0.10, 0.24), mat_idx=1, bevel=0.015)
    add_box(bm, (0.0, -0.26, 0.98), (0.54, 0.04, 0.16), mat_idx=3)
    return bm


# ---------------------------------------------------------------------------
# MAIN BUILD & EXPORT
# ---------------------------------------------------------------------------

def main():
    clear_scene()
    mats = make_unit_mats()

    specs = [
        # Row 0: Airfield Light (5) + Heavy (5) split into Row 0 & 1
        ("Unit_Air_Fighter_Light",       lambda: build_air_fighter(False),  (0, 0)),
        ("Unit_Air_Fighter_Heavy",       lambda: build_air_fighter(True),   (1, 0)),
        ("Unit_Air_Attack_Light",        lambda: build_air_attack(False),   (2, 0)),
        ("Unit_Air_Attack_Heavy",        lambda: build_air_attack(True),    (3, 0)),
        ("Unit_Air_Bomber_Light",        lambda: build_air_bomber(False),   (4, 0)),
        ("Unit_Air_Bomber_Heavy",        lambda: build_air_bomber(True),    (5, 0)),
        ("Unit_Air_Heli_Light",          lambda: build_air_heli(False),     (0, 1)),
        ("Unit_Air_Heli_Heavy",          lambda: build_air_heli(True),      (1, 1)),
        ("Unit_Air_Drone_Light",         lambda: build_air_drone(False),    (2, 1)),
        ("Unit_Air_Drone_Heavy",         lambda: build_air_drone(True),     (3, 1)),
        # Row 1 tail + Row 2: Shipyard Combat Ships (7)
        ("Unit_Nav_PatrolBoat",          build_nav_patrol_boat,             (4, 1)),
        ("Unit_Nav_Submarine",           build_nav_submarine,               (5, 1)),
        ("Unit_Nav_Destroyer",           build_nav_destroyer,               (0, 2)),
        ("Unit_Nav_Frigate",             build_nav_frigate,                 (1, 2)),
        ("Unit_Nav_Cruiser",             build_nav_cruiser,                 (2, 2)),
        ("Unit_Nav_Battleship",          build_nav_battleship,              (3, 2)),
        ("Unit_Nav_Carrier",             build_nav_carrier,                 (4, 2)),
        # Row 3: Orbital Bay (6)
        ("Unit_Orb_Fighter_Light",       lambda: build_orb_fighter(False),  (0, 3)),
        ("Unit_Orb_Fighter_Heavy",       lambda: build_orb_fighter(True),   (1, 3)),
        ("Unit_Orb_StrikePlatform",      build_orb_strike_platform,         (2, 3)),
        ("Unit_Orb_DropPod",             build_orb_drop_pod,                (3, 3)),
        ("Unit_Orb_ReconSatellite",      build_orb_recon_satellite,         (4, 3)),
        ("Unit_Orb_SpaceStation",        build_orb_space_station,           (5, 3)),
        # Row 4: Logistics Air/Sea/Orbital (5) + Support Ships (3) -> 8 across row 4
        ("Unit_Log_TransportPlane",      build_log_transport_plane,         (0, 4)),
        ("Unit_Log_TransportHeli",       build_log_transport_heli,          (1, 4)),
        ("Unit_Log_CargoShip",           build_log_cargo_ship,              (2, 4)),
        ("Unit_Log_LandingCraft",        build_log_landing_craft,           (3, 4)),
        ("Unit_Log_OrbitalCargoShuttle", build_log_orbital_cargo_shuttle,   (4, 4)),
        ("Unit_Sup_RepairShip",          build_sup_repair_ship,             (5, 4)),
        ("Unit_Sup_Minesweeper",         build_sup_minesweeper,             (6, 4)),
        ("Unit_Sup_RadarPicket",         build_sup_radar_picket,            (7, 4)),
    ]

    objs = []
    for name, fn, (gx, gy) in specs:
        bm = fn()
        obj = finalize_mesh(name, bm, mats, hex_centers=None)
        pos = ((gx - 3.5) * 2.7, (gy - 2.0) * 2.8, 0.0)
        obj.location = pos
        objs.append((obj, pos))

    render_contact_sheet(
        objs,
        os.path.join(PREVIEW_DIR, "preview_air_naval_orbital.png"),
        os.path.join(PREVIEW_DIR, "Roster_AirNavalOrbital.blend"),
        cam_pos=(0.0, -17.5, 13.0),
        look_at=(0.0, 0.0, 0.4),
        floor_size=(28.0, 20.0),
    )

    for obj, _ in objs:
        export_fbx(obj, os.path.join(ROSTER_OUT_UNITS, f"{obj.name}.fbx"))

    print(f"ROSTER_AIR_NAVAL_ORBITAL_OK count={len(objs)}")


if __name__ == "__main__":
    main()
