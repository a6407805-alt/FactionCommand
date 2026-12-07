using System;
using System.Collections.Generic;

namespace FactionCommand.Factions
{
    public enum RosterProducerBuilding
    {
        CommandCenter,
        Barracks,
        VehicleFactory,
        Airfield,
        Shipyard,
        OrbitalBay,
        LogisticsBay,
        SupportBay,
        BuilderPlaced,
        CombatEngineerPlaced,
        MechanicGarage,
        TunnelDepot,
    }

    public readonly struct RosterBuildingDef
    {
        public readonly string Id;
        public readonly string DisplayName;
        public readonly RosterProducerBuilding Group;
        public readonly string ResourcePath;
        public readonly int HexFootprint;
        public readonly int Tier;

        public RosterBuildingDef(string id, string displayName, RosterProducerBuilding group, string resourcePath, int hexFootprint, int tier = 1)
        {
            Id = id;
            DisplayName = displayName;
            Group = group;
            ResourcePath = resourcePath;
            HexFootprint = hexFootprint;
            Tier = tier;
        }
    }

    public readonly struct RosterUnitDef
    {
        public readonly string Id;
        public readonly string DisplayName;
        public readonly RosterProducerBuilding Producer;
        public readonly string Subcategory;
        public readonly string ResourcePath;
        public readonly float ProportionalScale;
        public readonly float MuzzleHeight;
        public readonly float MuzzleForward;

        public RosterUnitDef(string id, string displayName, RosterProducerBuilding producer, string subcategory, string resourcePath, float proportionalScale, float muzzleHeight = 0.55f, float muzzleForward = 0.55f)
        {
            Id = id;
            DisplayName = displayName;
            Producer = producer;
            Subcategory = subcategory;
            ResourcePath = resourcePath;
            ProportionalScale = proportionalScale;
            MuzzleHeight = muzzleHeight;
            MuzzleForward = muzzleForward;
        }
    }

    /// <summary>
    /// Complete 101-asset AAA Blender roster registry (41 Buildings/Houses/Defenses/Turrets + 60 Units)
    /// grouped by producer facility and calibrated to proportional hex-tile / 1-hex-house scale.
    /// </summary>
    public static class RosterAssetCatalog
    {
        public static readonly RosterBuildingDef[] Buildings =
        {
            // Command Center HQ (5 Tiers, corner turret slots)
            new RosterBuildingDef("command_center_t1", "Command Center T1", RosterProducerBuilding.CommandCenter, "RosterMeshes/Buildings/Bld_CommandCenter_T1", 1, 1),
            new RosterBuildingDef("command_center_t2", "Command Center T2", RosterProducerBuilding.CommandCenter, "RosterMeshes/Buildings/Bld_CommandCenter_T2", 1, 2),
            new RosterBuildingDef("command_center_t3", "Command Center T3", RosterProducerBuilding.CommandCenter, "RosterMeshes/Buildings/Bld_CommandCenter_T3", 2, 3),
            new RosterBuildingDef("command_center_t4", "Command Center T4", RosterProducerBuilding.CommandCenter, "RosterMeshes/Buildings/Bld_CommandCenter_T4", 3, 4),
            new RosterBuildingDef("command_center_t5", "Command Center T5", RosterProducerBuilding.CommandCenter, "RosterMeshes/Buildings/Bld_CommandCenter_T5", 3, 5),

            // Production Facilities (7 core + 2 optional standalone Mechanic Garage & Tunnel Depot)
            new RosterBuildingDef("barracks",        "Barracks",        RosterProducerBuilding.Barracks,       "RosterMeshes/Buildings/Bld_Barracks", 2),
            new RosterBuildingDef("vehicle_factory", "Vehicle Factory", RosterProducerBuilding.VehicleFactory, "RosterMeshes/Buildings/Bld_VehicleFactory", 2),
            new RosterBuildingDef("airfield",        "Airfield",        RosterProducerBuilding.Airfield,       "RosterMeshes/Buildings/Bld_Airfield", 3),
            new RosterBuildingDef("shipyard",        "Shipyard",        RosterProducerBuilding.Shipyard,       "RosterMeshes/Buildings/Bld_Shipyard", 3),
            new RosterBuildingDef("orbital_bay",     "Orbital Bay",     RosterProducerBuilding.OrbitalBay,     "RosterMeshes/Buildings/Bld_OrbitalBay", 3),
            new RosterBuildingDef("logistics_bay",   "Logistics Bay",   RosterProducerBuilding.LogisticsBay,   "RosterMeshes/Buildings/Bld_LogisticsBay", 2),
            new RosterBuildingDef("support_bay",     "Support Bay",     RosterProducerBuilding.SupportBay,     "RosterMeshes/Buildings/Bld_SupportBay", 2),
            new RosterBuildingDef("mechanic_garage", "Mechanic Garage", RosterProducerBuilding.MechanicGarage, "RosterMeshes/Buildings/Bld_MechanicGarage", 1),
            new RosterBuildingDef("tunnel_depot",    "Tunnel Depot",    RosterProducerBuilding.TunnelDepot,    "RosterMeshes/Buildings/Bld_TunnelDepot", 1),

            // Builder-Placed Resource Buildings & 4-Tier Houses
            new RosterBuildingDef("lumber_mill",         "Lumber Mill",        RosterProducerBuilding.BuilderPlaced, "RosterMeshes/Buildings/Bld_LumberMill", 1),
            new RosterBuildingDef("quarry",              "Quarry",             RosterProducerBuilding.BuilderPlaced, "RosterMeshes/Buildings/Bld_Quarry", 1),
            new RosterBuildingDef("gold_mine",           "Gold Mine",          RosterProducerBuilding.BuilderPlaced, "RosterMeshes/Buildings/Bld_GoldMine", 1),
            new RosterBuildingDef("house_t1_tent",       "House T1 (Tent)",    RosterProducerBuilding.BuilderPlaced, "RosterMeshes/Buildings/Bld_House_T1_Tent", 1, 1),
            new RosterBuildingDef("house_t2_basic",      "House T2 (Basic)",   RosterProducerBuilding.BuilderPlaced, "RosterMeshes/Buildings/Bld_House_T2_Basic", 1, 2),
            new RosterBuildingDef("house_t3_nicer",      "House T3 (Nicer)",   RosterProducerBuilding.BuilderPlaced, "RosterMeshes/Buildings/Bld_House_T3_Nicer", 1, 3),
            new RosterBuildingDef("house_t4_skyscraper", "House T4 (Skyscraper)", RosterProducerBuilding.BuilderPlaced, "RosterMeshes/Buildings/Bld_House_T4_Skyscraper", 1, 4),

            // Combat Engineer Field Defenses (5)
            new RosterBuildingDef("def_wall",              "Fortified Wall",    RosterProducerBuilding.CombatEngineerPlaced, "RosterMeshes/Buildings/Bld_Def_Wall", 1),
            new RosterBuildingDef("def_watchtower",        "Watchtower",        RosterProducerBuilding.CombatEngineerPlaced, "RosterMeshes/Buildings/Bld_Def_Watchtower", 1),
            new RosterBuildingDef("def_radar_station",     "Radar Station",     RosterProducerBuilding.CombatEngineerPlaced, "RosterMeshes/Buildings/Bld_Def_RadarStation", 1),
            new RosterBuildingDef("def_artillery_battery", "Artillery Battery", RosterProducerBuilding.CombatEngineerPlaced, "RosterMeshes/Buildings/Bld_Def_ArtilleryBattery", 1),
            new RosterBuildingDef("def_missile_battery",   "Missile Battery",   RosterProducerBuilding.CombatEngineerPlaced, "RosterMeshes/Buildings/Bld_Def_MissileBattery", 1),

            // 15 Modular Turrets (Light / Med / Heavy x Infantry / Armor / Air / Naval / Orbital)
            new RosterBuildingDef("turret_light_infantry", "Light Anti-Infantry Turret", RosterProducerBuilding.CombatEngineerPlaced, "RosterMeshes/Buildings/Bld_Turret_Light_Infantry", 1, 1),
            new RosterBuildingDef("turret_light_armor",    "Light Anti-Armor Turret",    RosterProducerBuilding.CombatEngineerPlaced, "RosterMeshes/Buildings/Bld_Turret_Light_Armor", 1, 1),
            new RosterBuildingDef("turret_light_air",      "Light Anti-Air Turret",      RosterProducerBuilding.CombatEngineerPlaced, "RosterMeshes/Buildings/Bld_Turret_Light_Air", 1, 1),
            new RosterBuildingDef("turret_light_naval",    "Light Anti-Naval Turret",    RosterProducerBuilding.CombatEngineerPlaced, "RosterMeshes/Buildings/Bld_Turret_Light_Naval", 1, 1),
            new RosterBuildingDef("turret_light_orbital",  "Light Anti-Orbital Turret",  RosterProducerBuilding.CombatEngineerPlaced, "RosterMeshes/Buildings/Bld_Turret_Light_Orbital", 1, 1),
            new RosterBuildingDef("turret_med_infantry",   "Medium Anti-Infantry Turret",RosterProducerBuilding.CombatEngineerPlaced, "RosterMeshes/Buildings/Bld_Turret_Med_Infantry", 1, 2),
            new RosterBuildingDef("turret_med_armor",      "Medium Anti-Armor Turret",   RosterProducerBuilding.CombatEngineerPlaced, "RosterMeshes/Buildings/Bld_Turret_Med_Armor", 1, 2),
            new RosterBuildingDef("turret_med_air",        "Medium Anti-Air Turret",     RosterProducerBuilding.CombatEngineerPlaced, "RosterMeshes/Buildings/Bld_Turret_Med_Air", 1, 2),
            new RosterBuildingDef("turret_med_naval",      "Medium Anti-Naval Turret",   RosterProducerBuilding.CombatEngineerPlaced, "RosterMeshes/Buildings/Bld_Turret_Med_Naval", 1, 2),
            new RosterBuildingDef("turret_med_orbital",    "Medium Anti-Orbital Turret", RosterProducerBuilding.CombatEngineerPlaced, "RosterMeshes/Buildings/Bld_Turret_Med_Orbital", 1, 2),
            new RosterBuildingDef("turret_heavy_infantry", "Heavy Anti-Infantry Turret", RosterProducerBuilding.CombatEngineerPlaced, "RosterMeshes/Buildings/Bld_Turret_Heavy_Infantry", 1, 3),
            new RosterBuildingDef("turret_heavy_armor",    "Heavy Anti-Armor Turret",    RosterProducerBuilding.CombatEngineerPlaced, "RosterMeshes/Buildings/Bld_Turret_Heavy_Armor", 1, 3),
            new RosterBuildingDef("turret_heavy_air",      "Heavy Anti-Air Turret",      RosterProducerBuilding.CombatEngineerPlaced, "RosterMeshes/Buildings/Bld_Turret_Heavy_Air", 1, 3),
            new RosterBuildingDef("turret_heavy_naval",    "Heavy Anti-Naval Turret",    RosterProducerBuilding.CombatEngineerPlaced, "RosterMeshes/Buildings/Bld_Turret_Heavy_Naval", 1, 3),
            new RosterBuildingDef("turret_heavy_orbital",  "Heavy Anti-Orbital Turret",  RosterProducerBuilding.CombatEngineerPlaced, "RosterMeshes/Buildings/Bld_Turret_Heavy_Orbital", 1, 3),
        };

        public static readonly RosterUnitDef[] Units =
        {
            // Barracks (6 Infantry)
            new RosterUnitDef("inf_smg",           "SMG Trooper",         RosterProducerBuilding.Barracks, "Infantry", "RosterMeshes/Units/Unit_Inf_SMG",           0.52f, 0.42f, 0.32f),
            new RosterUnitDef("inf_assault_rifle", "Assault Rifleman",    RosterProducerBuilding.Barracks, "Infantry", "RosterMeshes/Units/Unit_Inf_AssaultRifle",  0.52f, 0.42f, 0.38f),
            new RosterUnitDef("inf_launcher",      "Launcher Trooper",    RosterProducerBuilding.Barracks, "Infantry", "RosterMeshes/Units/Unit_Inf_Launcher",      0.52f, 0.54f, 0.36f),
            new RosterUnitDef("inf_sniper",        "Sniper",              RosterProducerBuilding.Barracks, "Infantry", "RosterMeshes/Units/Unit_Inf_Sniper",        0.52f, 0.44f, 0.62f),
            new RosterUnitDef("inf_flamethrower",  "Flamethrower",        RosterProducerBuilding.Barracks, "Infantry", "RosterMeshes/Units/Unit_Inf_Flamethrower",  0.52f, 0.42f, 0.48f),
            new RosterUnitDef("inf_shotgun",       "Shotgun Breacher",    RosterProducerBuilding.Barracks, "Infantry", "RosterMeshes/Units/Unit_Inf_Shotgun",       0.52f, 0.42f, 0.38f),

            // Vehicle Factory (13 Armor + Artillery)
            new RosterUnitDef("veh_motorcycle",           "Motorcycle",            RosterProducerBuilding.VehicleFactory, "Light",     "RosterMeshes/Units/Unit_Veh_Motorcycle",           0.48f, 0.28f, 0.30f),
            new RosterUnitDef("veh_quad",                 "Quad",                  RosterProducerBuilding.VehicleFactory, "Light",     "RosterMeshes/Units/Unit_Veh_Quad",                 0.48f, 0.28f, 0.30f),
            new RosterUnitDef("veh_car",                  "Scout Car",             RosterProducerBuilding.VehicleFactory, "Light",     "RosterMeshes/Units/Unit_Veh_Car",                  0.50f, 0.32f, 0.38f),
            new RosterUnitDef("veh_gun_truck",            "Gun Truck (LMG)",       RosterProducerBuilding.VehicleFactory, "Light",     "RosterMeshes/Units/Unit_Veh_GunTruck",             0.50f, 0.46f, 0.42f),
            new RosterUnitDef("veh_humvee",               "Armored Humvee",        RosterProducerBuilding.VehicleFactory, "Medium",    "RosterMeshes/Units/Unit_Veh_Humvee",               0.50f, 0.50f, 0.42f),
            new RosterUnitDef("veh_mrap",                 "MRAP",                  RosterProducerBuilding.VehicleFactory, "Medium",    "RosterMeshes/Units/Unit_Veh_MRAP",                 0.50f, 0.62f, 0.42f),
            new RosterUnitDef("veh_light_tank",           "Light Tank",            RosterProducerBuilding.VehicleFactory, "Heavy",     "RosterMeshes/Units/Unit_Veh_LightTank",            0.54f, 0.34f, 0.68f),
            new RosterUnitDef("veh_heavy_tank",           "Heavy Tank",            RosterProducerBuilding.VehicleFactory, "Heavy",     "RosterMeshes/Units/Unit_Veh_HeavyTank",            0.56f, 0.40f, 0.88f),
            new RosterUnitDef("veh_minigun_aa",           "Minigun Anti-Air",      RosterProducerBuilding.VehicleFactory, "Heavy",     "RosterMeshes/Units/Unit_Veh_MinigunAA",            0.54f, 0.56f, 0.52f),
            new RosterUnitDef("veh_missile_aa",           "Missile Anti-Air",      RosterProducerBuilding.VehicleFactory, "Heavy",     "RosterMeshes/Units/Unit_Veh_MissileAA",            0.54f, 0.60f, 0.36f),
            new RosterUnitDef("veh_light_mortar_mrap",    "Light Mortar MRAP",     RosterProducerBuilding.VehicleFactory, "Artillery", "RosterMeshes/Units/Unit_Veh_LightMortarMRAP",      0.52f, 0.62f, 0.25f),
            new RosterUnitDef("veh_heavy_artillery",      "Heavy Artillery",       RosterProducerBuilding.VehicleFactory, "Artillery", "RosterMeshes/Units/Unit_Veh_HeavyArtillery",       0.54f, 0.72f, 0.80f),
            new RosterUnitDef("veh_long_range_artillery", "Extra-Long-Range Artillery", RosterProducerBuilding.VehicleFactory, "Artillery", "RosterMeshes/Units/Unit_Veh_LongRangeArtillery", 0.56f, 0.72f, 0.52f),

            // Airfield (10 Air: Light & Heavy)
            new RosterUnitDef("air_fighter_light", "Light Fighter",        RosterProducerBuilding.Airfield, "Fighter",    "RosterMeshes/Units/Unit_Air_Fighter_Light", 0.38f, 0.14f, 0.44f),
            new RosterUnitDef("air_fighter_heavy", "Heavy Fighter",        RosterProducerBuilding.Airfield, "Fighter",    "RosterMeshes/Units/Unit_Air_Fighter_Heavy", 0.40f, 0.14f, 0.48f),
            new RosterUnitDef("air_attack_light",  "Light Attack Aircraft",RosterProducerBuilding.Airfield, "Attack",     "RosterMeshes/Units/Unit_Air_Attack_Light",  0.38f, 0.14f, 0.44f),
            new RosterUnitDef("air_attack_heavy",  "Heavy Attack Aircraft",RosterProducerBuilding.Airfield, "Attack",     "RosterMeshes/Units/Unit_Air_Attack_Heavy",  0.40f, 0.14f, 0.48f),
            new RosterUnitDef("air_bomber_light",  "Light Bomber",         RosterProducerBuilding.Airfield, "Bomber",     "RosterMeshes/Units/Unit_Air_Bomber_Light",  0.40f, 0.14f, 0.48f),
            new RosterUnitDef("air_bomber_heavy",  "Heavy Bomber",         RosterProducerBuilding.Airfield, "Bomber",     "RosterMeshes/Units/Unit_Air_Bomber_Heavy",  0.44f, 0.14f, 0.44f),
            new RosterUnitDef("air_heli_light",    "Light Helicopter",     RosterProducerBuilding.Airfield, "Helicopter", "RosterMeshes/Units/Unit_Air_Heli_Light",    0.38f, 0.12f, 0.34f),
            new RosterUnitDef("air_heli_heavy",    "Heavy Helicopter",     RosterProducerBuilding.Airfield, "Helicopter", "RosterMeshes/Units/Unit_Air_Heli_Heavy",    0.40f, 0.12f, 0.38f),
            new RosterUnitDef("air_drone_light",   "Light Drone",          RosterProducerBuilding.Airfield, "Drone",      "RosterMeshes/Units/Unit_Air_Drone_Light",   0.36f, 0.10f, 0.24f),
            new RosterUnitDef("air_drone_heavy",   "Heavy Drone",          RosterProducerBuilding.Airfield, "Drone",      "RosterMeshes/Units/Unit_Air_Drone_Heavy",   0.38f, 0.12f, 0.36f),

            // Shipyard (7 Combat Ships)
            new RosterUnitDef("nav_patrol_boat", "Patrol Boat", RosterProducerBuilding.Shipyard, "Naval", "RosterMeshes/Units/Unit_Nav_PatrolBoat", 0.50f, 0.20f, 0.38f),
            new RosterUnitDef("nav_destroyer",   "Destroyer",   RosterProducerBuilding.Shipyard, "Naval", "RosterMeshes/Units/Unit_Nav_Destroyer",  0.60f, 0.24f, 0.52f),
            new RosterUnitDef("nav_frigate",     "Frigate",     RosterProducerBuilding.Shipyard, "Naval", "RosterMeshes/Units/Unit_Nav_Frigate",    0.58f, 0.24f, 0.48f),
            new RosterUnitDef("nav_cruiser",     "Cruiser",     RosterProducerBuilding.Shipyard, "Naval", "RosterMeshes/Units/Unit_Nav_Cruiser",    0.62f, 0.26f, 0.58f),
            new RosterUnitDef("nav_battleship",  "Battleship",  RosterProducerBuilding.Shipyard, "Naval", "RosterMeshes/Units/Unit_Nav_Battleship", 0.68f, 0.30f, 0.68f),
            new RosterUnitDef("nav_carrier",     "Carrier",     RosterProducerBuilding.Shipyard, "Naval", "RosterMeshes/Units/Unit_Nav_Carrier",    0.68f, 0.32f, 0.62f),
            new RosterUnitDef("nav_submarine",   "Submarine",   RosterProducerBuilding.Shipyard, "Naval", "RosterMeshes/Units/Unit_Nav_Submarine",  0.58f, 0.18f, 0.52f),

            // Orbital Bay (6 Orbital)
            new RosterUnitDef("orb_fighter_light",   "Light Orbital Fighter", RosterProducerBuilding.OrbitalBay, "Orbital", "RosterMeshes/Units/Unit_Orb_Fighter_Light",  0.40f, 0.16f, 0.44f),
            new RosterUnitDef("orb_fighter_heavy",   "Heavy Orbital Fighter", RosterProducerBuilding.OrbitalBay, "Orbital", "RosterMeshes/Units/Unit_Orb_Fighter_Heavy",  0.44f, 0.18f, 0.48f),
            new RosterUnitDef("orb_strike_platform", "Strike Platform",       RosterProducerBuilding.OrbitalBay, "Orbital", "RosterMeshes/Units/Unit_Orb_StrikePlatform", 0.52f, 0.22f, 0.56f),
            new RosterUnitDef("orb_drop_pod",        "Drop Pod",              RosterProducerBuilding.OrbitalBay, "Orbital", "RosterMeshes/Units/Unit_Orb_DropPod",        0.44f, 0.24f, 0.24f),
            new RosterUnitDef("orb_recon_satellite", "Recon Satellite",       RosterProducerBuilding.OrbitalBay, "Orbital", "RosterMeshes/Units/Unit_Orb_ReconSatellite", 0.46f, 0.22f, 0.22f),
            new RosterUnitDef("orb_space_station",   "Space Station",         RosterProducerBuilding.OrbitalBay, "Orbital", "RosterMeshes/Units/Unit_Orb_SpaceStation",   0.60f, 0.36f, 0.48f),

            // Logistics Bay (10 Unarmed)
            new RosterUnitDef("log_driller",               "Driller",               RosterProducerBuilding.LogisticsBay, "Subterranean", "RosterMeshes/Units/Unit_Log_Driller",               0.54f, 0.26f, 0.62f),
            new RosterUnitDef("log_tunnel_transport",      "Tunnel Transport",      RosterProducerBuilding.LogisticsBay, "Subterranean", "RosterMeshes/Units/Unit_Log_TunnelTransport",       0.52f, 0.30f, 0.44f),
            new RosterUnitDef("log_builder",               "Builder",               RosterProducerBuilding.LogisticsBay, "Ground",       "RosterMeshes/Units/Unit_Log_Builder",               0.52f, 0.28f, 0.40f),
            new RosterUnitDef("log_cargo_truck",           "Cargo Truck",           RosterProducerBuilding.LogisticsBay, "Ground",       "RosterMeshes/Units/Unit_Log_CargoTruck",            0.52f, 0.34f, 0.42f),
            new RosterUnitDef("log_transport_plane",       "Transport Plane",       RosterProducerBuilding.LogisticsBay, "Air",          "RosterMeshes/Units/Unit_Log_TransportPlane",        0.42f, 0.18f, 0.42f),
            new RosterUnitDef("log_transport_heli",        "Transport Helicopter",  RosterProducerBuilding.LogisticsBay, "Air",          "RosterMeshes/Units/Unit_Log_TransportHeli",         0.40f, 0.16f, 0.36f),
            new RosterUnitDef("log_cargo_ship",            "Cargo Ship",            RosterProducerBuilding.LogisticsBay, "Naval",        "RosterMeshes/Units/Unit_Log_CargoShip",             0.62f, 0.26f, 0.56f),
            new RosterUnitDef("log_landing_craft",         "Landing Craft",         RosterProducerBuilding.LogisticsBay, "Naval",        "RosterMeshes/Units/Unit_Log_LandingCraft",          0.54f, 0.18f, 0.48f),
            new RosterUnitDef("log_porter",                "Porter",                RosterProducerBuilding.LogisticsBay, "Ground",       "RosterMeshes/Units/Unit_Log_Porter",                0.52f, 0.42f, 0.26f),
            new RosterUnitDef("log_road_layer",            "Road-Layer",            RosterProducerBuilding.LogisticsBay, "Ground",       "RosterMeshes/Units/Unit_Log_RoadLayer",             0.54f, 0.34f, 0.46f),
            new RosterUnitDef("log_orbital_cargo_shuttle", "Orbital Cargo Shuttle", RosterProducerBuilding.LogisticsBay, "Orbital",      "RosterMeshes/Units/Unit_Log_OrbitalCargoShuttle",   0.44f, 0.18f, 0.42f),

            // Support Bay (8 Support)
            new RosterUnitDef("sup_medic",           "Medic",           RosterProducerBuilding.SupportBay, "Infantry", "RosterMeshes/Units/Unit_Sup_Medic",           0.52f, 0.42f, 0.26f),
            new RosterUnitDef("sup_mechanic",        "Mechanic",        RosterProducerBuilding.SupportBay, "Infantry", "RosterMeshes/Units/Unit_Sup_Mechanic",        0.52f, 0.42f, 0.38f),
            new RosterUnitDef("sup_combat_engineer", "Combat Engineer", RosterProducerBuilding.SupportBay, "Infantry", "RosterMeshes/Units/Unit_Sup_CombatEngineer",  0.52f, 0.42f, 0.34f),
            new RosterUnitDef("sup_ambulance",       "Ambulance",       RosterProducerBuilding.SupportBay, "Vehicle",  "RosterMeshes/Units/Unit_Sup_Ambulance",       0.52f, 0.40f, 0.42f),
            new RosterUnitDef("sup_apc",             "APC",             RosterProducerBuilding.SupportBay, "Vehicle",  "RosterMeshes/Units/Unit_Sup_APC",             0.54f, 0.40f, 0.48f),
            new RosterUnitDef("sup_repair_ship",     "Repair Ship",     RosterProducerBuilding.SupportBay, "Naval",    "RosterMeshes/Units/Unit_Sup_RepairShip",      0.60f, 0.28f, 0.48f),
            new RosterUnitDef("sup_minesweeper",     "Minesweeper",     RosterProducerBuilding.SupportBay, "Naval",    "RosterMeshes/Units/Unit_Sup_Minesweeper",     0.54f, 0.22f, 0.44f),
            new RosterUnitDef("sup_radar_picket",    "Radar Picket",    RosterProducerBuilding.SupportBay, "Naval",    "RosterMeshes/Units/Unit_Sup_RadarPicket",     0.58f, 0.32f, 0.48f),
        };

        private static Dictionary<string, RosterBuildingDef> _buildingById;
        private static Dictionary<string, RosterUnitDef> _unitById;

        private static void EnsureMaps()
        {
            if (_buildingById == null)
            {
                _buildingById = new Dictionary<string, RosterBuildingDef>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < Buildings.Length; i++)
                    _buildingById[Buildings[i].Id] = Buildings[i];
            }
            if (_unitById == null)
            {
                _unitById = new Dictionary<string, RosterUnitDef>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < Units.Length; i++)
                    _unitById[Units[i].Id] = Units[i];
            }
        }

        public static bool TryGetBuilding(string id, out RosterBuildingDef def)
        {
            EnsureMaps();
            if (string.IsNullOrEmpty(id)) { def = default; return false; }
            return _buildingById.TryGetValue(id, out def);
        }

        public static bool TryGetUnit(string id, out RosterUnitDef def)
        {
            EnsureMaps();
            if (string.IsNullOrEmpty(id)) { def = default; return false; }
            return _unitById.TryGetValue(id, out def);
        }
    }
}
