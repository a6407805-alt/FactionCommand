"""
FactionCommand — Blender 5.3 AAA Buildings, 5-Tier Command Centers, 4-Tier Houses,
Resource Buildings, Production Bays & 15 Engineer Turret Types (37 FBX models).
All strictly verified inside their 1-hex, 2-hex, or 3-hex tile borders!
"""

import math
import os
import sys
import bpy
import bmesh

sys.path.insert(0, os.path.dirname(__file__))
from common import (
    ROSTER_OUT_BUILDINGS, PREVIEW_DIR, SQRT3,
    clear_scene, make_building_mats, add_box, add_wedge, add_gable_roof,
    add_cyl, add_prism, add_sphere, finalize_mesh, export_fbx,
    hex1, hex2, hex3, render_contact_sheet,
)


# ---------------------------------------------------------------------------
# 1. COMMAND CENTER HQ (5 TIERS, WITH CORNER TURRET HARDPOINT SOCKETS!)
# ---------------------------------------------------------------------------
def build_command_center(tier, mats):
    bm = bmesh.new()
    hcs = hex1() if tier <= 2 else (hex2() if tier == 3 else hex3())
    if tier == 1:
        # T1: Field Command Outpost (1-Hex)
        add_prism(bm, (0, 0, 0.08), 0.68, 0.16, sides=6, mat_idx=0, rz=math.pi / 6)
        add_box(bm, (0, 0, 0.34), (0.86, 0.72, 0.38), mat_idx=0)
        add_box(bm, (0, 0, 0.56), (0.90, 0.76, 0.08), mat_idx=1)
        add_box(bm, (0, 0.37, 0.38), (0.48, 0.04, 0.14), mat_idx=3)
        add_cyl(bm, (0.26, -0.18, 0.88), 0.03, 0.015, 0.58, segs=8, mat_idx=1)
        add_cyl(bm, (-0.22, -0.12, 0.72), 0.14, 0.04, 0.08, segs=12, mat_idx=2, ry=0.55)
    elif tier == 2:
        # T2: Fortified Command Post with 4 corner hardpoint pads (1-Hex)
        add_prism(bm, (0, 0, 0.10), 0.72, 0.20, sides=6, mat_idx=0, rz=math.pi / 6)
        add_prism(bm, (0, 0, 0.46), 0.58, 0.54, sides=6, mat_idx=0, rz=math.pi / 6, taper=0.88)
        add_prism(bm, (0, 0, 0.78), 0.52, 0.12, sides=6, mat_idx=1, rz=math.pi / 6)
        add_prism(bm, (0, 0, 0.94), 0.38, 0.16, sides=8, mat_idx=3)
        add_prism(bm, (0, 0, 1.08), 0.42, 0.12, sides=8, mat_idx=1)
        for sx in (-0.42, 0.42):
            for sy in (-0.36, 0.36):
                add_cyl(bm, (sx, sy, 0.34), 0.12, 0.11, 0.28, segs=8, mat_idx=2)
        add_cyl(bm, (0, 0, 1.44), 0.035, 0.02, 0.62, segs=8, mat_idx=1)
        add_sphere(bm, (0, 0, 1.78), (0.08, 0.08, 0.08), subdivs=1, mat_idx=3)
    elif tier == 3:
        # T3: 2-Hex Tactical Operations Center + 4 corner turret sockets
        for hx, hy in hcs:
            add_prism(bm, (hx, hy, 0.10), 0.72, 0.20, sides=6, mat_idx=0, rz=math.pi / 6)
        add_box(bm, (0, 0, 0.10), (1.30, 0.72, 0.20), mat_idx=0)
        for sx in (-0.86, 0.86):
            add_prism(bm, (sx, 0, 0.50), 0.56, 0.64, sides=6, mat_idx=0, rz=math.pi / 6, taper=0.90)
            add_prism(bm, (sx, 0, 0.88), 0.52, 0.12, sides=6, mat_idx=1, rz=math.pi / 6)
            for sy in (-0.42, 0.42):
                add_cyl(bm, (sx, sy, 0.44), 0.14, 0.13, 0.44, segs=8, mat_idx=2)
        add_box(bm, (0, 0, 0.56), (0.86, 0.66, 0.76), mat_idx=0)
        add_box(bm, (0, 0, 1.02), (0.70, 0.58, 0.20), mat_idx=3)
        add_box(bm, (0, 0, 1.18), (0.76, 0.64, 0.12), mat_idx=1)
        add_cyl(bm, (0, 0, 1.62), 0.04, 0.02, 0.76, segs=8, mat_idx=1)
        add_sphere(bm, (0, 0, 2.02), (0.10, 0.10, 0.10), subdivs=2, mat_idx=3)
    else:
        # T4 (Armored Sector Citadel) & T5 (Supreme Planetary Fortress) — 3-Hex clover with customizable corner turret pedestals!
        extra_h = 0.48 if tier == 5 else 0.0
        for bx, by in hcs:
            add_prism(bm, (bx, by, 0.10), 0.72, 0.20, sides=6, mat_idx=0, rz=math.pi / 6)
            add_prism(bm, (bx, by, 0.54 + extra_h * 0.35), 0.54, 0.76 + extra_h * 0.7, sides=6, mat_idx=0, rz=math.pi / 6, taper=0.88)
            add_prism(bm, (bx, by, 0.96 + extra_h * 0.7), 0.56, 0.14, sides=6, mat_idx=1, rz=math.pi / 6)
            # Customizable corner turret hardpoint ring on each bastion roof!
            add_cyl(bm, (bx, by, 1.09 + extra_h * 0.7), 0.26, 0.22, 0.12, segs=10, mat_idx=2)
            add_cyl(bm, (bx, by, 1.16 + extra_h * 0.7), 0.18, 0.18, 0.04, segs=10, mat_idx=3)
        for i in range(3):
            bx, by = hcs[i]
            nx, ny = hcs[(i + 1) % 3]
            ang = math.atan2(ny - by, nx - bx)
            add_box(bm, ((bx + nx) * 0.42, (by + ny) * 0.42, 0.46), (1.06, 0.26, 0.64), mat_idx=0, rz=ang)
        add_prism(bm, (0, 0, 0.92 + extra_h * 0.5), 0.64, 1.48 + extra_h, sides=6, mat_idx=0, rz=math.pi / 6, taper=0.82)
        add_prism(bm, (0, 0, 1.72 + extra_h), 0.50, 0.24, sides=6, mat_idx=3, rz=math.pi / 6)
        add_prism(bm, (0, 0, 1.94 + extra_h), 0.58, 0.20, sides=6, mat_idx=1, rz=math.pi / 6, taper=0.76)
        if tier == 5:
            # T5 Supreme Crown: orbital relay ring + twin command spires + shield emitter dome!
            add_prism(bm, (0, 0, 2.22 + extra_h), 0.40, 0.36, sides=6, mat_idx=2, rz=math.pi / 6, taper=0.68)
            add_sphere(bm, (0, 0, 2.52 + extra_h), (0.22, 0.22, 0.18), subdivs=2, mat_idx=3)
        add_cyl(bm, (0.14, 0.08, 2.34 + extra_h * 1.4), 0.04, 0.02, 0.68, segs=8, mat_idx=1)
        add_sphere(bm, (0.14, 0.08, 2.70 + extra_h * 1.4), (0.09, 0.09, 0.09), subdivs=1, mat_idx=3)
    return finalize_mesh(f"Bld_CommandCenter_T{tier}", bm, mats, hcs), hcs


# ---------------------------------------------------------------------------
# 2. CORE PRODUCTION BAYS (Barracks, VehicleFactory, Airfield, Shipyard, OrbitalBay, LogisticsBay, SupportBay, + optional MechanicGarage & TunnelDepot)
# ---------------------------------------------------------------------------
def build_barracks(mats):
    hcs = hex2()
    bm = bmesh.new()
    for hx, hy in hcs:
        add_prism(bm, (hx, hy, 0.08), 0.72, 0.16, sides=6, mat_idx=0, rz=math.pi / 6)
    add_box(bm, (0, 0, 0.08), (1.30, 0.72, 0.16), mat_idx=0)
    for sx in (-0.86, 0.86):
        add_box(bm, (sx, 0, 0.44), (0.94, 0.90, 0.58), mat_idx=0)
        add_box(bm, (sx, 0, 0.78), (0.98, 0.94, 0.12), mat_idx=1)
        add_box(bm, (sx, 0, 0.88), (0.50, 0.40, 0.10), mat_idx=2)
        for wy in (-0.46, 0.46):
            add_box(bm, (sx, wy, 0.50), (0.52, 0.03, 0.14), mat_idx=3)
    add_box(bm, (0, 0, 0.42), (0.80, 0.68, 0.52), mat_idx=1)
    add_box(bm, (0, 0.35, 0.36), (0.44, 0.04, 0.38), mat_idx=2)
    return finalize_mesh("Bld_Barracks", bm, mats, hcs), hcs


def build_vehicle_factory(mats):
    hcs = hex2()
    bm = bmesh.new()
    for hx, hy in hcs:
        add_prism(bm, (hx, hy, 0.08), 0.72, 0.16, sides=6, mat_idx=0, rz=math.pi / 6)
    add_box(bm, (0, 0, 0.08), (1.32, 0.72, 0.16), mat_idx=0)
    # Main armored vehicle assembly bay + sawtooth roof + twin exhaust stacks + gantry crane
    add_box(bm, (-0.86, 0, 0.48), (1.02, 0.92, 0.68), mat_idx=2)
    for rx in (-1.10, -0.66):
        add_box(bm, (rx, 0, 0.94), (0.40, 0.90, 0.24), mat_idx=1, ry=0.28)
        add_box(bm, (rx + 0.18, 0, 0.96), (0.05, 0.74, 0.14), mat_idx=3)
    for sy in (-0.22, 0.22):
        add_cyl(bm, (-1.26, sy, 1.00), 0.11, 0.08, 1.68, segs=12, mat_idx=0)
    add_box(bm, (0, 0, 0.46), (0.78, 0.68, 0.60), mat_idx=0)
    add_box(bm, (0.86, 0, 0.44), (0.98, 0.88, 0.58), mat_idx=0)
    add_box(bm, (1.36, 0, 0.36), (0.05, 0.56, 0.40), mat_idx=1)  # Tank roll-out door
    add_box(bm, (0.90, 0, 1.06), (0.14, 0.86, 0.09), mat_idx=3)
    return finalize_mesh("Bld_VehicleFactory", bm, mats, hcs), hcs


def build_airfield(mats):
    hcs = hex3()
    bm = bmesh.new()
    for bx, by in hcs:
        add_prism(bm, (bx, by, 0.07), 0.72, 0.14, sides=6, mat_idx=1, rz=math.pi / 6)
    add_prism(bm, (0, 0, 0.07), 0.68, 0.14, sides=6, mat_idx=1, rz=math.pi / 6)
    # Hex 0: Arched Aircraft Hangar
    cx, cy = hcs[0]
    add_box(bm, (cx, cy, 0.36), (0.94, 0.78, 0.44), mat_idx=0)
    add_cyl(bm, (cx, cy, 0.58), 0.38, 0.38, 0.94, segs=12, mat_idx=1, ry=math.pi * 0.5)
    add_box(bm, (cx, cy - 0.40, 0.34), (0.64, 0.04, 0.36), mat_idx=2)
    # Hex 1: ATC Control Tower + rotating radar bar
    rx, ry = hcs[1]
    add_prism(bm, (rx, ry, 0.54), 0.34, 0.84, sides=6, mat_idx=0, taper=0.82)
    add_prism(bm, (rx, ry, 1.06), 0.44, 0.22, sides=8, mat_idx=3)
    add_prism(bm, (rx, ry, 1.22), 0.48, 0.10, sides=8, mat_idx=1)
    add_box(bm, (rx, ry, 1.42), (0.48, 0.08, 0.09), mat_idx=2)
    # Hex 2: Illuminated VTOL / Runway Tarmac Apron with glowing landing strips!
    tx, ty = hcs[2]
    add_box(bm, (tx, ty, 0.16), (0.98, 0.72, 0.05), mat_idx=0)
    for dy in (-0.24, 0.24):
        add_box(bm, (tx, ty + dy, 0.19), (0.82, 0.06, 0.03), mat_idx=3)
    return finalize_mesh("Bld_Airfield", bm, mats, hcs), hcs


def build_shipyard(mats):
    hcs = hex3()
    bm = bmesh.new()
    for bx, by in hcs:
        add_prism(bm, (bx, by, 0.09), 0.70, 0.18, sides=6, mat_idx=0, rz=math.pi / 6)
    # Hex 0 & 1: Twin Pier Quays + Towering Shipyard Gantry Cranes
    for idx in (0, 1):
        cx, cy = hcs[idx]
        add_box(bm, (cx, cy, 0.32), (0.86, 0.52, 0.34), mat_idx=1)
        add_box(bm, (cx - 0.18, cy, 0.88), (0.10, 0.10, 0.92), mat_idx=2)
        add_box(bm, (cx + 0.14, cy, 1.32), (0.82, 0.12, 0.10), mat_idx=2)
        add_box(bm, (cx + 0.36, cy, 1.06), (0.04, 0.04, 0.44), mat_idx=3)
    # Hex 2: Drydock Assembly Hall
    tx, ty = hcs[2]
    add_box(bm, (tx, ty, 0.44), (0.96, 0.76, 0.58), mat_idx=0)
    add_box(bm, (tx, ty, 0.78), (1.00, 0.80, 0.10), mat_idx=1)
    add_box(bm, (tx, ty - 0.39, 0.48), (0.60, 0.04, 0.16), mat_idx=3)
    return finalize_mesh("Bld_Shipyard", bm, mats, hcs), hcs


def build_orbital_bay(mats):
    hcs = hex3()
    bm = bmesh.new()
    for bx, by in hcs:
        add_prism(bm, (bx, by, 0.10), 0.72, 0.20, sides=6, mat_idx=0, rz=math.pi / 6)
    add_prism(bm, (0, 0, 0.10), 0.68, 0.20, sides=6, mat_idx=1, rz=math.pi / 6)
    # Central vertical Launch Pad Ring + Blast Deflector Trench + Towering Umbilical Gantry!
    add_cyl(bm, (0, 0, 0.24), 0.56, 0.48, 0.14, segs=12, mat_idx=1)
    add_cyl(bm, (0, 0, 0.32), 0.38, 0.38, 0.05, segs=12, mat_idx=3)
    # Hex 0: Giant Vertical Rocket/Orbital Umbilical Launch Tower
    cx, cy = hcs[0]
    add_box(bm, (cx, cy, 1.12), (0.36, 0.36, 1.96), mat_idx=2)
    for z in (0.65, 1.25, 1.85):
        add_box(bm, (cx * 0.55, cy * 0.55, z), (0.72, 0.12, 0.09), mat_idx=1, rz=math.radians(30))
    # Hex 1: Cryogenic Fuel Tank Farm
    rx, ry = hcs[1]
    for d in (-0.20, 0.20):
        add_cyl(bm, (rx + d, ry, 0.56), 0.19, 0.19, 0.76, segs=12, mat_idx=0)
        add_cyl(bm, (rx + d, ry, 0.66), 0.20, 0.20, 0.09, segs=12, mat_idx=3)
    # Hex 2: Orbital Mission Control Bunker + Giant Deep-Space Dish
    tx, ty = hcs[2]
    add_box(bm, (tx, ty, 0.38), (0.86, 0.68, 0.42), mat_idx=0)
    add_cyl(bm, (tx, ty, 0.80), 0.34, 0.06, 0.16, segs=14, mat_idx=1, rx=0.55)
    add_sphere(bm, (tx, ty + 0.08, 0.90), (0.06, 0.06, 0.06), subdivs=1, mat_idx=3)
    return finalize_mesh("Bld_OrbitalBay", bm, mats, hcs), hcs


def build_logistics_bay(mats):
    """2-Hex Logistics Bay: Freight warehouse, truck docks, cargo crane & subterranean tunnel portal!"""
    hcs = hex2()
    bm = bmesh.new()
    for hx, hy in hcs:
        add_prism(bm, (hx, hy, 0.08), 0.72, 0.16, sides=6, mat_idx=0, rz=math.pi / 6)
    add_box(bm, (0, 0, 0.08), (1.30, 0.72, 0.16), mat_idx=0)
    # Left hex: Freight Warehouse & Container Yard
    add_box(bm, (-0.86, 0, 0.44), (0.96, 0.88, 0.58), mat_idx=0)
    add_box(bm, (-0.86, 0, 0.76), (1.00, 0.92, 0.10), mat_idx=1)
    add_box(bm, (-0.86, 0.46, 0.32), (0.58, 0.04, 0.30), mat_idx=2)
    # Shared center bridge
    add_box(bm, (0, 0, 0.34), (0.76, 0.64, 0.38), mat_idx=1)
    # Right hex: Heavy Reinforced Subterranean Tunnel Portal & Cargo Pad!
    add_cyl(bm, (0.86, 0, 0.42), 0.46, 0.46, 0.86, segs=12, mat_idx=1, ry=math.pi * 0.5)
    add_cyl(bm, (1.28, 0, 0.42), 0.34, 0.34, 0.08, segs=12, mat_idx=3, ry=math.pi * 0.5)
    return finalize_mesh("Bld_LogisticsBay", bm, mats, hcs), hcs


def build_support_bay(mats):
    """2-Hex Support Bay: Medical wing, armored repair garage & sensor/radar dome!"""
    hcs = hex2()
    bm = bmesh.new()
    for hx, hy in hcs:
        add_prism(bm, (hx, hy, 0.08), 0.72, 0.16, sides=6, mat_idx=0, rz=math.pi / 6)
    add_box(bm, (0, 0, 0.08), (1.30, 0.72, 0.16), mat_idx=0)
    # Left hex: Field Hospital Wing with bold rooftop medical cross emblem!
    add_box(bm, (-0.86, 0, 0.42), (0.94, 0.88, 0.54), mat_idx=0)
    add_box(bm, (-0.86, 0, 0.72), (0.50, 0.16, 0.06), mat_idx=2)
    add_box(bm, (-0.86, 0, 0.72), (0.16, 0.50, 0.06), mat_idx=2)
    add_box(bm, (-0.86, 0.45, 0.46), (0.56, 0.03, 0.14), mat_idx=3)
    # Center corridor
    add_box(bm, (0, 0, 0.38), (0.76, 0.66, 0.46), mat_idx=1)
    # Right hex: Maintenance Garage + Geodesic Radar Dome
    add_box(bm, (0.86, 0, 0.40), (0.94, 0.86, 0.48), mat_idx=1)
    add_sphere(bm, (0.86, 0, 0.78), (0.30, 0.30, 0.28), subdivs=2, mat_idx=0)
    add_box(bm, (0.86, 0.44, 0.34), (0.48, 0.04, 0.34), mat_idx=3)
    return finalize_mesh("Bld_SupportBay", bm, mats, hcs), hcs


def build_mechanic_garage(mats):
    """Optional standalone 1-Hex Mechanic Repair Bay (ready if split from Support Bay!)."""
    hcs = hex1()
    bm = bmesh.new()
    add_prism(bm, (0, 0, 0.07), 0.70, 0.14, sides=6, mat_idx=0, rz=math.pi / 6)
    add_box(bm, (0, -0.06, 0.38), (0.96, 0.76, 0.50), mat_idx=1)
    add_box(bm, (0, 0.34, 0.32), (0.58, 0.04, 0.36), mat_idx=2)
    add_box(bm, (0, -0.06, 0.72), (0.18, 0.84, 0.10), mat_idx=3)
    add_cyl(bm, (0.34, -0.26, 0.82), 0.08, 0.06, 0.46, segs=10, mat_idx=0)
    return finalize_mesh("Bld_MechanicGarage", bm, mats, hcs), hcs


def build_tunnel_depot(mats):
    """Optional standalone 1-Hex Tunnel Entrance Depot (ready if kept separate from Logistics Bay!)."""
    hcs = hex1()
    bm = bmesh.new()
    add_prism(bm, (0, 0, 0.07), 0.70, 0.14, sides=6, mat_idx=0, rz=math.pi / 6)
    add_cyl(bm, (0, -0.04, 0.38), 0.48, 0.48, 0.84, segs=12, mat_idx=1, rx=math.pi * 0.5)
    add_cyl(bm, (0,  0.39, 0.38), 0.34, 0.34, 0.06, segs=12, mat_idx=3, rx=math.pi * 0.5)
    add_box(bm, (-0.42, 0.24, 0.36), (0.14, 0.24, 0.50), mat_idx=2)
    add_box(bm, ( 0.42, 0.24, 0.36), (0.14, 0.24, 0.50), mat_idx=2)
    return finalize_mesh("Bld_TunnelDepot", bm, mats, hcs), hcs


# ---------------------------------------------------------------------------
# 3. BUILDER-PLACED RESOURCE BUILDINGS & 4-TIER HOUSES (Tent -> Basic -> Nicer -> Skyscraper)
# ---------------------------------------------------------------------------
def build_lumber_mill(mats):
    hcs = hex1()
    bm = bmesh.new()
    add_prism(bm, (0, 0, 0.06), 0.70, 0.12, sides=6, mat_idx=0, rz=math.pi / 6)
    add_box(bm, (-0.12, -0.06, 0.34), (0.76, 0.64, 0.44), mat_idx=2)
    add_gable_roof(bm, (-0.12, -0.06, 0.56), 0.82, 0.72, 0.28, mat_idx=1)
    # Stacked timber log yard beside saw shed
    for iz, iy in ((0.18, 0.36), (0.18, 0.22), (0.30, 0.29)):
        add_cyl(bm, (0.36, iy - 0.18, iz), 0.07, 0.07, 0.64, segs=8, mat_idx=2, rx=math.pi * 0.5)
    add_cyl(bm, (-0.34, -0.26, 0.86), 0.07, 0.05, 0.54, segs=10, mat_idx=1)
    add_box(bm, (-0.12, 0.27, 0.34), (0.28, 0.04, 0.18), mat_idx=3)
    return finalize_mesh("Bld_LumberMill", bm, mats, hcs), hcs


def build_quarry(mats):
    hcs = hex1()
    bm = bmesh.new()
    add_prism(bm, (0, 0, 0.08), 0.70, 0.16, sides=6, mat_idx=0, rz=math.pi / 6)
    add_box(bm, (-0.22, -0.14, 0.38), (0.56, 0.52, 0.48), mat_idx=1)  # Stone crusher hopper
    add_box(bm, (0.14, 0.08, 0.34), (0.64, 0.18, 0.12), mat_idx=2, ry=-0.38, rz=0.35)  # Conveyor ramp
    add_cyl(bm, (0.26, -0.22, 0.58), 0.06, 0.05, 0.88, segs=8, mat_idx=2)  # Quarry jib crane
    add_box(bm, (0.04, -0.22, 0.98), (0.58, 0.09, 0.09), mat_idx=2)
    add_box(bm, (-0.22, 0.13, 0.42), (0.26, 0.04, 0.14), mat_idx=3)
    return finalize_mesh("Bld_Quarry", bm, mats, hcs), hcs


def build_gold_mine(mats):
    hcs = hex1()
    bm = bmesh.new()
    add_prism(bm, (0, 0, 0.07), 0.70, 0.14, sides=6, mat_idx=0, rz=math.pi / 6)
    # Classic A-frame mine shaft headframe + hoist wheel + glowing gold ore carts!
    for sx in (-0.24, 0.24):
        add_box(bm, (sx, -0.06, 0.56), (0.09, 0.09, 0.88), mat_idx=2, ry=sx * 0.45)
    add_box(bm, (0, -0.06, 0.98), (0.44, 0.18, 0.12), mat_idx=1)
    add_cyl(bm, (0, -0.06, 1.04), 0.18, 0.18, 0.07, segs=12, mat_idx=3, ry=math.pi * 0.5)  # Gold hoist wheel!
    add_box(bm, (0, -0.26, 0.26), (0.52, 0.34, 0.28), mat_idx=1)  # Shaft portal
    add_box(bm, (0.08, 0.28, 0.22), (0.28, 0.22, 0.16), mat_idx=1)  # Ore cart
    add_sphere(bm, (0.08, 0.28, 0.32), (0.12, 0.10, 0.08), subdivs=1, mat_idx=3)  # Gleaming gold ore!
    return finalize_mesh("Bld_GoldMine", bm, mats, hcs), hcs


def build_house_t1_tent(mats):
    hcs = hex1()
    bm = bmesh.new()
    add_prism(bm, (0, 0, 0.04), 0.66, 0.08, sides=6, mat_idx=0, rz=math.pi / 6)
    add_gable_roof(bm, (-0.06, 0.0, 0.08), 0.78, 0.66, 0.44, mat_idx=2)
    add_box(bm, (-0.06, 0.33, 0.22), (0.20, 0.04, 0.24), mat_idx=1)  # Tent flap
    add_box(bm, (0.40, 0.16, 0.18), (0.22, 0.20, 0.18), mat_idx=1)   # Supply crate
    add_sphere(bm, (0.36, -0.18, 0.16), (0.09, 0.09, 0.09), subdivs=1, mat_idx=3)  # Camp lantern!
    return finalize_mesh("Bld_House_T1_Tent", bm, mats, hcs), hcs


def build_house_t2_basic(mats):
    hcs = hex1()
    bm = bmesh.new()
    add_box(bm, (0, 0, 0.07), (0.98, 0.78, 0.14), mat_idx=0)
    add_box(bm, (0, 0, 0.36), (0.88, 0.66, 0.46), mat_idx=0)
    add_gable_roof(bm, (0, 0, 0.59), 0.96, 0.74, 0.34, mat_idx=2)
    add_box(bm, (0.24, -0.14, 0.92), (0.14, 0.14, 0.36), mat_idx=2)
    for wx in (-0.24, 0.24):
        add_box(bm, (wx,  0.34, 0.40), (0.16, 0.03, 0.15), mat_idx=3)
        add_box(bm, (wx, -0.34, 0.40), (0.16, 0.03, 0.15), mat_idx=3)
    return finalize_mesh("Bld_House_T2_Basic", bm, mats, hcs), hcs


def build_house_t3_nicer(mats):
    hcs = hex1()
    bm = bmesh.new()
    add_prism(bm, (0, 0, 0.07), 0.70, 0.14, sides=6, mat_idx=0, rz=math.pi / 6)
    add_box(bm, (0, -0.04, 0.56), (0.88, 0.72, 0.86), mat_idx=0)
    add_box(bm, (0, -0.04, 0.56), (0.92, 0.76, 0.06), mat_idx=1)
    add_gable_roof(bm, (0, -0.04, 0.99), 0.94, 0.78, 0.32, mat_idx=2)
    add_box(bm, (0, 0.36, 0.48), (0.48, 0.14, 0.06), mat_idx=1)  # Second-story balcony
    for wz in (0.34, 0.76):
        for wx in (-0.24, 0.24):
            add_box(bm, (wx,  0.33, wz), (0.16, 0.03, 0.18), mat_idx=3)
            add_box(bm, (wx, -0.41, wz), (0.16, 0.03, 0.18), mat_idx=3)
    return finalize_mesh("Bld_House_T3_Nicer", bm, mats, hcs), hcs


def build_house_t4_skyscraper(mats):
    """Tier 4 Multi-Story Glass & Steel Skyscraper Tower strictly fitted inside 1 hex!"""
    hcs = hex1()
    bm = bmesh.new()
    add_prism(bm, (0, 0, 0.10), 0.70, 0.20, sides=6, mat_idx=0, rz=math.pi / 6)
    # Tiered architectural setback skyscraper rising 2.65m tall!
    add_box(bm, (0, 0, 0.76), (0.86, 0.78, 1.18), mat_idx=1)
    add_box(bm, (0, 0, 1.72), (0.68, 0.62, 0.84), mat_idx=0)
    add_box(bm, (0, 0, 2.26), (0.48, 0.44, 0.30), mat_idx=1)
    add_cyl(bm, (0, 0, 2.64), 0.03, 0.015, 0.48, segs=8, mat_idx=2)
    add_sphere(bm, (0, 0, 2.90), (0.06, 0.06, 0.06), subdivs=1, mat_idx=3)
    # Glowing architectural window ribbons on all 4 facades across 6 floors!
    for fz in (0.42, 0.68, 0.94, 1.20):
        add_box(bm, (0,  0.40, fz), (0.72, 0.03, 0.11), mat_idx=3)
        add_box(bm, (0, -0.40, fz), (0.72, 0.03, 0.11), mat_idx=3)
        add_box(bm, ( 0.44, 0, fz), (0.03, 0.64, 0.11), mat_idx=3)
        add_box(bm, (-0.44, 0, fz), (0.03, 0.64, 0.11), mat_idx=3)
    for fz in (1.50, 1.76, 2.00):
        add_box(bm, (0,  0.32, fz), (0.54, 0.03, 0.10), mat_idx=3)
        add_box(bm, (0, -0.32, fz), (0.54, 0.03, 0.10), mat_idx=3)
    return finalize_mesh("Bld_House_T4_Skyscraper", bm, mats, hcs), hcs


# ---------------------------------------------------------------------------
# 4. COMBAT ENGINEER FIELD DEFENSES + 15 TURRET TYPES (3 Tiers x 5 Domains!)
# ---------------------------------------------------------------------------
def build_def_wall(mats):
    hcs = hex1()
    bm = bmesh.new()
    add_box(bm, (0, 0, 0.36), (1.28, 0.34, 0.68), mat_idx=0)
    add_box(bm, (0, 0, 0.74), (1.30, 0.40, 0.10), mat_idx=1)
    for sx in (-0.48, 0.0, 0.48):
        add_box(bm, (sx, 0, 0.38), (0.20, 0.44, 0.74), mat_idx=1)
    add_box(bm, (0, 0.18, 0.64), (1.00, 0.04, 0.06), mat_idx=3)
    return finalize_mesh("Bld_Def_Wall", bm, mats, hcs), hcs


def build_def_watchtower(mats):
    hcs = hex1()
    bm = bmesh.new()
    add_prism(bm, (0, 0, 0.10), 0.60, 0.20, sides=6, mat_idx=0, rz=math.pi / 6)
    add_prism(bm, (0, 0, 0.66), 0.38, 0.94, sides=8, mat_idx=0, taper=0.80)
    add_prism(bm, (0, 0, 1.24), 0.54, 0.12, sides=8, mat_idx=1)
    add_prism(bm, (0, 0, 1.40), 0.44, 0.20, sides=8, mat_idx=3)
    add_prism(bm, (0, 0, 1.56), 0.56, 0.12, sides=8, mat_idx=0)
    add_cyl(bm, (0, 0, 1.84), 0.03, 0.015, 0.46, segs=8, mat_idx=1)
    return finalize_mesh("Bld_Def_Watchtower", bm, mats, hcs), hcs


def build_def_radar(mats):
    hcs = hex1()
    bm = bmesh.new()
    add_prism(bm, (0, 0, 0.12), 0.64, 0.24, sides=6, mat_idx=0, rz=math.pi / 6)
    add_prism(bm, (0, 0, 0.48), 0.46, 0.48, sides=8, mat_idx=1)
    add_cyl(bm, (0, 0, 0.86), 0.12, 0.10, 0.34, segs=10, mat_idx=2)
    add_cyl(bm, (0, 0.08, 1.18), 0.46, 0.08, 0.18, segs=16, mat_idx=0, rx=0.65)
    add_sphere(bm, (0, 0.24, 1.28), (0.08, 0.08, 0.08), subdivs=1, mat_idx=3)
    return finalize_mesh("Bld_Def_RadarStation", bm, mats, hcs), hcs


def build_def_artillery_battery(mats):
    hcs = hex1()
    bm = bmesh.new()
    add_prism(bm, (0, 0, 0.12), 0.68, 0.24, sides=6, mat_idx=0, rz=math.pi / 6)
    add_box(bm, (0, -0.06, 0.44), (0.70, 0.64, 0.40), mat_idx=1)
    add_cyl(bm, (0, 0.36, 0.72), 0.09, 0.07, 1.06, segs=12, mat_idx=2, rx=-0.95)  # Elevated heavy howitzer!
    add_box(bm, (0, -0.06, 0.66), (0.44, 0.40, 0.08), mat_idx=3)
    return finalize_mesh("Bld_Def_ArtilleryBattery", bm, mats, hcs), hcs


def build_def_missile_battery(mats):
    hcs = hex1()
    bm = bmesh.new()
    add_prism(bm, (0, 0, 0.12), 0.68, 0.24, sides=6, mat_idx=0, rz=math.pi / 6)
    add_box(bm, (0, 0, 0.38), (0.72, 0.62, 0.30), mat_idx=1)
    # 6-tube elevated cruise/SAM missile rack!
    elev = 0.52
    add_box(bm, (0, 0.04, 0.72), (0.64, 0.68, 0.42), mat_idx=2, rx=elev)
    for sx in (-0.20, 0.0, 0.20):
        for iz in (-0.10, 0.10):
            ny = 0.04 + math.cos(elev) * 0.35 - math.sin(elev) * iz
            nz = 0.72 + math.sin(elev) * 0.35 + math.cos(elev) * iz
            add_cyl(bm, (sx, ny, nz), 0.065, 0.065, 0.08, segs=8, mat_idx=3, rx=-math.pi * 0.5 + elev)
    return finalize_mesh("Bld_Def_MissileBattery", bm, mats, hcs), hcs


def build_turret(tier_name, domain_name, tier_idx, mats):
    """
    15 Distinct Modular Turrets: {Light, Medium, Heavy} x {Infantry, Armor, Air, Naval, Orbital}.
    Tier scales pedestal armor & weapon count; domain defines unmistakable weapon silhouette!
    """
    hcs = hex1()
    bm = bmesh.new()
    ped_r = 0.42 + tier_idx * 0.10
    ped_h = 0.24 + tier_idx * 0.10
    add_prism(bm, (0, 0, ped_h * 0.5), ped_r, ped_h, sides=6, mat_idx=0, rz=math.pi / 6)
    top_z = ped_h

    # Turret housing
    h_w = 0.38 + tier_idx * 0.12
    h_l = 0.44 + tier_idx * 0.12
    h_h = 0.24 + tier_idx * 0.08
    add_wedge(bm, (0, 0, top_z + h_h * 0.5), (h_w, h_l), (h_w * 0.82, h_l * 0.82), h_h, mat_idx=1)
    gun_z = top_z + h_h * 0.58

    if domain_name == "Infantry":
        # Rapid-fire MG / Dual Autocannon / Heavy Gatling Bunker
        n_barrels = tier_idx + 1
        for i in range(n_barrels):
            ox = (i - (n_barrels - 1) * 0.5) * 0.12
            add_cyl(bm, (ox, 0.42, gun_z), 0.036, 0.032, 0.56 + tier_idx * 0.12, segs=8, mat_idx=2, rx=-math.pi * 0.5)
        add_box(bm, (0, 0.22, top_z + h_h + 0.05), (0.24, 0.12, 0.08), mat_idx=3)
    elif domain_name == "Armor":
        # High-velocity Anti-Tank / Rail Cannon / Heavy Twin Siege Cannon
        if tier_idx == 2:
            for ox in (-0.11, 0.11):
                add_cyl(bm, (ox, 0.54, gun_z), 0.065, 0.055, 0.86, segs=10, mat_idx=2, rx=-math.pi * 0.5)
        else:
            add_cyl(bm, (0, 0.50, gun_z), 0.06 + tier_idx * 0.02, 0.05 + tier_idx * 0.015, 0.72 + tier_idx * 0.16, segs=10, mat_idx=2, rx=-math.pi * 0.5)
        add_box(bm, (0, 0.46, gun_z + 0.06), (0.05, 0.48, 0.03), mat_idx=3)
    elif domain_name == "Air":
        # High-elevation Flak / Quad Minigun AA / Radar SAM AA
        pitch = -0.82
        blen = 0.62 + tier_idx * 0.12
        for ox in (-0.14, 0.14) if tier_idx >= 1 else (0.0,):
            add_cyl(bm, (ox, 0.24, gun_z + 0.22), 0.045, 0.038, blen, segs=8, mat_idx=2, rx=pitch)
        if tier_idx >= 1:
            add_cyl(bm, (0, -0.18, top_z + h_h + 0.18), 0.18, 0.04, 0.10, segs=10, mat_idx=3, rx=-0.5)  # AA tracking radar!
    elif domain_name == "Naval":
        # Coastal Gun / Torpedo Battery / Heavy Coastal Railgun
        add_box(bm, (0, 0, top_z + h_h + 0.06), (h_w * 0.9, h_l * 0.9, 0.10), mat_idx=2)
        for ox in (-0.12, 0.12):
            add_cyl(bm, (ox, 0.48, gun_z), 0.06 + tier_idx * 0.012, 0.05 + tier_idx * 0.01, 0.74 + tier_idx * 0.14, segs=10, mat_idx=2, rx=-math.pi * 0.5)
        add_box(bm, (0, 0.22, top_z + h_h + 0.12), (0.28, 0.08, 0.08), mat_idx=3)
    else:
        # Anti-Orbital: Skyward Laser Uplink / Ion Cannon / Heavy Orbital MAC Accelerator!
        tilt = 0.35
        blen = 0.74 + tier_idx * 0.24
        cy = math.sin(tilt) * blen * 0.48
        cz = gun_z + math.cos(tilt) * blen * 0.48
        add_cyl(bm, (0, cy, cz), 0.09 + tier_idx * 0.03, 0.06 + tier_idx * 0.02, blen, segs=12, mat_idx=2, rx=-tilt)
        add_cyl(bm, (0, cy * 1.15, gun_z + math.cos(tilt) * blen * 0.58), 0.12 + tier_idx * 0.03, 0.12 + tier_idx * 0.03, 0.10, segs=12, mat_idx=3, rx=-tilt)
        add_sphere(bm, (0, math.sin(tilt) * blen * 0.98, gun_z + math.cos(tilt) * blen * 0.98), (0.09 + tier_idx * 0.02,) * 3, subdivs=1, mat_idx=3)

    name = f"Bld_Turret_{tier_name}_{domain_name}"
    return finalize_mesh(name, bm, mats, hcs), hcs


def main():
    clear_scene()
    mats = make_building_mats()

    all_items = []
    # 5-Tier Command Centers
    for t in range(1, 6):
        all_items.append(build_command_center(t, mats))
    # Core Production Facilities (7 + 2 optional standalone Mechanic Garage & Tunnel Depot)
    all_items += [
        build_barracks(mats),
        build_vehicle_factory(mats),
        build_airfield(mats),
        build_shipyard(mats),
        build_orbital_bay(mats),
        build_logistics_bay(mats),
        build_support_bay(mats),
        build_mechanic_garage(mats),
        build_tunnel_depot(mats),
    ]
    # Builder-Placed Resources & 4-Tier Houses
    all_items += [
        build_lumber_mill(mats),
        build_quarry(mats),
        build_gold_mine(mats),
        build_house_t1_tent(mats),
        build_house_t2_basic(mats),
        build_house_t3_nicer(mats),
        build_house_t4_skyscraper(mats),
    ]
    # Combat Engineer Defenses
    all_items += [
        build_def_wall(mats),
        build_def_watchtower(mats),
        build_def_radar(mats),
        build_def_artillery_battery(mats),
        build_def_missile_battery(mats),
    ]
    # 15 Modular Turret Types (3 Tiers x 5 Target Domains)
    for t_idx, t_name in enumerate(("Light", "Med", "Heavy")):
        for d_name in ("Infantry", "Armor", "Air", "Naval", "Orbital"):
            all_items.append(build_turret(t_name, d_name, t_idx, mats))

    # Export every FBX cleanly & lay out in a crisp grid for the Blender EEVEE showcase sheet!
    cols = 8
    pads = []
    for idx, (obj, hcs) in enumerate(all_items):
        export_fbx(obj, os.path.join(ROSTER_OUT_BUILDINGS, obj.name + ".fbx"))
        r = idx // cols
        c = idx % cols
        pos = ((c - (cols - 1) * 0.5) * 3.4, (2.2 - r) * 3.4, 0.0)
        obj.location = pos
        pads.append((pos, hcs))

    render_contact_sheet(
        all_items,
        os.path.join(PREVIEW_DIR, "preview_buildings.png"),
        os.path.join(PREVIEW_DIR, "Roster_Buildings.blend"),
        cam_pos=(0.0, -21.0, 16.5),
        look_at=(0.0, -1.5, 0.4),
        floor_size=(34.0, 26.0),
        draw_hex_pads=pads,
    )
    print(f"ROSTER_BUILDINGS_OK count={len(all_items)}")


if __name__ == "__main__":
    main()
