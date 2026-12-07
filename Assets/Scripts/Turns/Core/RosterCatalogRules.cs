using System;
using System.Collections.Generic;

namespace FactionCommand.Turns
{
    public enum UnitRoleTag
    {
        Combat = 0,
        Logistics = 1, // all Logistics Bay units: canFireWeapon = false
        Support = 2,
        Builder = 3,
        CombatEngineer = 4
    }

    /// <summary>
    /// Full unit datasheet specification keyed by producer building and backed by AAA Blender FBX assets.
    /// Pure C# (no UnityEngine imports). Int fields align directly with FactionSchema enums:
    ///   unitClass: 0 Infantry, 1 Tank, 2 Walker, 3 Air, 4 Space, 5 Naval, 6 Underground
    ///   domainLayer: 0 Ground, 1 Air, 2 Space, 3 Naval, 4 Subterranean
    ///   footprint: 0 SingleHex, 1 DualHex2, 2 TriangleHex3, 3 RingHex7
    /// </summary>
    public sealed class RosterUnitSpec
    {
        public string id;
        public string displayName;
        public BaseBuildingType producerBuilding;
        public string subcategory;
        public int unitClass;
        public int domainLayer;
        public int footprint;
        public UnitTargetClass targetClass;
        public UnitTargetClass weaponSpecialty;
        public UnitRoleTag roleTag;
        public bool canFireWeapon = true;
        public bool canTakeCover;
        public bool canGoProne;
        public bool canBurrow;
        public bool canTransitLayers;
        public bool canThrowGrenade;
        public int costRp;
        public int woodCost;
        public int stoneCost;
        public int goldCost;
        public int popCost = 1;
        public int maxHp = 10;
        public int moveHexes = 4;
        public int cargoCapacity;
        public bool requiresOrbitalFuel;
        public int maxOrbitalFuel;
        public bool isOrbitalStation;
        public bool isPermanentSatellite;
        public Rank3Perk rank3Perk;
        public string weaponLabel = "NONE";
        public int weaponDamage;
        public float weaponSplashRadius;
        public int weaponSplashDamage;
        public float weaponMuzzleSpeed = 140f;
        public float weaponDrag = 0.08f;
        public float weaponWindup = 0.6f;
        public float weaponMaxRange = 85f;
        public int weaponShotsPerTurn = 1;
        public bool isBeam;
        public int burnTurns;
        public string fbxResourcePath;
    }

    /// <summary>
    /// Complete producer-building-gated roster catalog (Section 2).
    /// Underground is strictly Driller + Tunnel Transport (both Logistics Bay, unarmed).
    /// All Logistics Bay units enforce canFireWeapon = false.
    /// </summary>
    public static class RosterCatalogRules
    {
        private const int ClsInf = 0, ClsTank = 1, ClsAir = 3, ClsSpace = 4, ClsNaval = 5, ClsUnder = 6;
        private const int LayGround = 0, LayAir = 1, LaySpace = 2, LayNaval = 3, LaySub = 4;
        private const int Fp1 = 0, Fp2 = 1, Fp3 = 2;

        private static RosterUnitSpec U(
            string id, string name, BaseBuildingType producer, string subcat,
            int cls, int layer, int fp, UnitTargetClass tgt, UnitTargetClass spec,
            UnitRoleTag role, bool armed, bool cover, bool prone, bool burrow, bool transit, bool grenade,
            int rp, int w, int s, int g, int pop, int hp, int move, int cargo,
            bool fuel, int maxFuel, bool station, bool sat, Rank3Perk perk,
            string wLbl, int wDmg, float wSplashR, int wSplashDmg, float wSpd, float wDrag, float wWind, float wRange, int wShots,
            bool beam, int burn, string fbx) => new RosterUnitSpec
        {
            id = id, displayName = name, producerBuilding = producer, subcategory = subcat,
            unitClass = cls, domainLayer = layer, footprint = fp, targetClass = tgt, weaponSpecialty = spec,
            roleTag = role, canFireWeapon = armed, canTakeCover = cover, canGoProne = prone,
            canBurrow = burrow, canTransitLayers = transit, canThrowGrenade = grenade,
            costRp = rp, woodCost = w, stoneCost = s, goldCost = g, popCost = pop, maxHp = hp, moveHexes = move,
            cargoCapacity = cargo, requiresOrbitalFuel = fuel, maxOrbitalFuel = maxFuel,
            isOrbitalStation = station, isPermanentSatellite = sat, rank3Perk = perk,
            weaponLabel = wLbl, weaponDamage = wDmg, weaponSplashRadius = wSplashR, weaponSplashDamage = wSplashDmg,
            weaponMuzzleSpeed = wSpd, weaponDrag = wDrag, weaponWindup = wWind, weaponMaxRange = wRange,
            weaponShotsPerTurn = wShots, isBeam = beam, burnTurns = burn, fbxResourcePath = fbx
        };

        public static readonly RosterUnitSpec[] All =
        {
            // ===================== BARRACKS (6 Armed Infantry) =====================
            U("inf_smg",           "SMG TROOPER",       BaseBuildingType.Barracks, "Infantry", ClsInf, LayGround, Fp1, UnitTargetClass.Infantry, UnitTargetClass.Infantry,
              UnitRoleTag.Combat, true, true, true, false, false, true, 65, 10, 0, 0, 1, 8, 5, 0, false, 0, false, false, Rank3Perk.FasterReload,
              "SUBMACHINE GUN", 2, 0f, 0, 130f, 0.09f, 0.45f, 60f, 4, false, 0, "RosterMeshes/Units/Unit_Inf_SMG"),
            U("inf_assault_rifle", "ASSAULT RIFLEMAN",  BaseBuildingType.Barracks, "Infantry", ClsInf, LayGround, Fp1, UnitTargetClass.Infantry, UnitTargetClass.Infantry,
              UnitRoleTag.Combat, true, true, true, false, false, true, 85, 10, 5, 0, 1, 10, 4, 0, false, 0, false, false, Rank3Perk.TighterSpread,
              "ASSAULT RIFLE", 2, 0f, 0, 145f, 0.08f, 0.58f, 85f, 3, false, 0, "RosterMeshes/Units/Unit_Inf_AssaultRifle"),
            U("inf_launcher",      "LAUNCHER TROOPER",  BaseBuildingType.Barracks, "Infantry", ClsInf, LayGround, Fp1, UnitTargetClass.Infantry, UnitTargetClass.Armor,
              UnitRoleTag.Combat, true, true, true, false, false, false, 115, 10, 15, 5, 1, 9, 3, 0, false, 0, false, false, Rank3Perk.NoSelfSplash,
              "AT ROCKET LAUNCHER", 5, 1.8f, 3, 82f, 0.07f, 1.05f, 90f, 1, false, 0, "RosterMeshes/Units/Unit_Inf_Launcher"),
            U("inf_sniper",        "SNIPER",            BaseBuildingType.Barracks, "Infantry", ClsInf, LayGround, Fp1, UnitTargetClass.Infantry, UnitTargetClass.Infantry,
              UnitRoleTag.Combat, true, true, true, false, false, false, 120, 10, 10, 5, 1, 7, 4, 0, false, 0, false, false, Rank3Perk.LongerRange,
              "RAIL SNIPER RIFLE", 6, 0f, 0, 220f, 0.05f, 1.35f, 150f, 2, false, 0, "RosterMeshes/Units/Unit_Inf_Sniper"),
            U("inf_flamethrower",  "FLAMETHROWER",      BaseBuildingType.Barracks, "Infantry", ClsInf, LayGround, Fp1, UnitTargetClass.Infantry, UnitTargetClass.Infantry,
              UnitRoleTag.Combat, true, true, false, false, false, false, 100, 15, 10, 0, 1, 10, 4, 0, false, 0, false, false, Rank3Perk.ExtraBurnTurn,
              "FLAME PROJECTOR", 3, 1.6f, 2, 48f, 0.18f, 0.65f, 38f, 2, false, 2, "RosterMeshes/Units/Unit_Inf_Flamethrower"),
            U("inf_shotgun",       "SHOTGUN BREACHER",  BaseBuildingType.Barracks, "Infantry", ClsInf, LayGround, Fp1, UnitTargetClass.Infantry, UnitTargetClass.Infantry,
              UnitRoleTag.Combat, true, true, true, false, false, true, 80, 10, 5, 0, 1, 11, 4, 0, false, 0, false, false, Rank3Perk.WiderFalloff,
              "COMBAT SHOTGUN", 4, 0f, 0, 115f, 0.11f, 0.50f, 42f, 2, false, 0, "RosterMeshes/Units/Unit_Inf_Shotgun"),

            // ===================== VEHICLE FACTORY (13 Armor & Artillery) =====================
            // Light (4)
            U("veh_motorcycle", "MOTORCYCLE", BaseBuildingType.VehicleFactory, "Light", ClsTank, LayGround, Fp1, UnitTargetClass.Armor, UnitTargetClass.Infantry,
              UnitRoleTag.Combat, true, false, false, false, false, false, 70, 5, 10, 0, 1, 8, 8, 0, false, 0, false, false, Rank3Perk.ExtraMoveRange,
              "HANDLEBAR SMG", 2, 0f, 0, 125f, 0.09f, 0.50f, 65f, 2, false, 0, "RosterMeshes/Units/Unit_Veh_Motorcycle"),
            U("veh_quad", "QUAD", BaseBuildingType.VehicleFactory, "Light", ClsTank, LayGround, Fp1, UnitTargetClass.Armor, UnitTargetClass.Infantry,
              UnitRoleTag.Combat, true, false, false, false, false, false, 80, 5, 15, 0, 1, 9, 7, 0, false, 0, false, false, Rank3Perk.ExtraMoveRange,
              "LIGHT AUTOGUN", 2, 0f, 0, 130f, 0.08f, 0.55f, 70f, 2, false, 0, "RosterMeshes/Units/Unit_Veh_Quad"),
            U("veh_car", "SCOUT CAR", BaseBuildingType.VehicleFactory, "Light", ClsTank, LayGround, Fp1, UnitTargetClass.Armor, UnitTargetClass.Infantry,
              UnitRoleTag.Combat, true, false, false, false, false, false, 95, 5, 20, 0, 1, 11, 7, 0, false, 0, false, false, Rank3Perk.FasterMountedReload,
              "ROOF CARBINE", 2, 0f, 0, 135f, 0.08f, 0.60f, 78f, 3, false, 0, "RosterMeshes/Units/Unit_Veh_Car"),
            U("veh_gun_truck", "GUN TRUCK (LMG)", BaseBuildingType.VehicleFactory, "Light", ClsTank, LayGround, Fp1, UnitTargetClass.Armor, UnitTargetClass.Infantry,
              UnitRoleTag.Combat, true, false, false, false, false, false, 110, 10, 20, 5, 2, 12, 6, 1, false, 0, false, false, Rank3Perk.FasterMountedReload,
              "BED-MOUNTED LMG", 3, 0f, 0, 140f, 0.07f, 0.60f, 88f, 3, false, 0, "RosterMeshes/Units/Unit_Veh_GunTruck"),
            // Medium (2)
            U("veh_humvee", "ARMORED HUMVEE", BaseBuildingType.VehicleFactory, "Medium", ClsTank, LayGround, Fp1, UnitTargetClass.Armor, UnitTargetClass.Infantry,
              UnitRoleTag.Combat, true, false, false, false, false, false, 135, 10, 25, 10, 2, 14, 6, 1, false, 0, false, false, Rank3Perk.FirstHitResistance,
              "HEAVY MG TURRET", 3, 0f, 0, 145f, 0.06f, 0.70f, 92f, 3, false, 0, "RosterMeshes/Units/Unit_Veh_Humvee"),
            U("veh_mrap", "MRAP", BaseBuildingType.VehicleFactory, "Medium", ClsTank, LayGround, Fp1, UnitTargetClass.Armor, UnitTargetClass.Armor,
              UnitRoleTag.Combat, true, false, false, false, false, false, 160, 10, 35, 10, 2, 18, 5, 2, false, 0, false, false, Rank3Perk.FirstHitResistance,
              "RWS AUTOCANNON", 4, 0.8f, 1, 135f, 0.05f, 0.80f, 95f, 2, false, 0, "RosterMeshes/Units/Unit_Veh_MRAP"),
            // Heavy (4)
            U("veh_light_tank", "LIGHT TANK", BaseBuildingType.VehicleFactory, "Heavy", ClsTank, LayGround, Fp1, UnitTargetClass.Armor, UnitTargetClass.Armor,
              UnitRoleTag.Combat, true, false, false, false, false, false, 190, 0, 45, 15, 2, 20, 5, 0, false, 0, false, false, Rank3Perk.FasterTurretTraverse,
              "75MM TANK GUN", 5, 1.0f, 2, 105f, 0.04f, 0.95f, 100f, 2, false, 0, "RosterMeshes/Units/Unit_Veh_LightTank"),
            U("veh_heavy_tank", "HEAVY TANK", BaseBuildingType.VehicleFactory, "Heavy", ClsTank, LayGround, Fp2, UnitTargetClass.Armor, UnitTargetClass.Armor,
              UnitRoleTag.Combat, true, false, false, false, false, false, 260, 0, 65, 25, 3, 28, 3, 0, false, 0, false, false, Rank3Perk.ExtraToughness,
              "120MM MAIN CANNON", 7, 1.4f, 3, 95f, 0.04f, 1.15f, 105f, 1, false, 0, "RosterMeshes/Units/Unit_Veh_HeavyTank"),
            U("veh_minigun_aa", "MINIGUN ANTI-AIR", BaseBuildingType.VehicleFactory, "Heavy", ClsTank, LayGround, Fp1, UnitTargetClass.Armor, UnitTargetClass.Air,
              UnitRoleTag.Combat, true, false, false, false, false, false, 195, 0, 45, 20, 2, 16, 4, 0, false, 0, false, false, Rank3Perk.FasterFireRate,
              "TWIN GATLING AA", 3, 0f, 0, 175f, 0.05f, 0.55f, 120f, 4, false, 0, "RosterMeshes/Units/Unit_Veh_MinigunAA"),
            U("veh_missile_aa", "MISSILE ANTI-AIR", BaseBuildingType.VehicleFactory, "Heavy", ClsTank, LayGround, Fp2, UnitTargetClass.Armor, UnitTargetClass.Air,
              UnitRoleTag.Combat, true, false, false, false, false, false, 230, 0, 50, 30, 3, 17, 4, 0, false, 0, false, false, Rank3Perk.LongerLockOnRange,
              "SAM BATTERY", 6, 1.6f, 2, 155f, 0.04f, 0.90f, 140f, 2, false, 0, "RosterMeshes/Units/Unit_Veh_MissileAA"),
            // Artillery (3)
            U("veh_light_mortar_mrap", "LIGHT MORTAR MRAP", BaseBuildingType.VehicleFactory, "Artillery", ClsTank, LayGround, Fp1, UnitTargetClass.Armor, UnitTargetClass.Infantry,
              UnitRoleTag.Combat, true, false, false, false, false, false, 185, 10, 40, 15, 2, 14, 4, 0, false, 0, false, false, Rank3Perk.FasterReposition,
              "81MM MORTAR", 5, 2.2f, 4, 26f, 0.16f, 1.15f, 125f, 1, false, 0, "RosterMeshes/Units/Unit_Veh_LightMortarMRAP"),
            U("veh_heavy_artillery", "HEAVY ARTILLERY", BaseBuildingType.VehicleFactory, "Artillery", ClsTank, LayGround, Fp2, UnitTargetClass.Armor, UnitTargetClass.Armor,
              UnitRoleTag.Combat, true, false, false, false, false, false, 270, 0, 65, 30, 3, 16, 3, 0, false, 0, false, false, Rank3Perk.LargerBlastRadius,
              "155MM HOWITZER", 7, 2.8f, 5, 42f, 0.12f, 1.45f, 165f, 1, false, 0, "RosterMeshes/Units/Unit_Veh_HeavyArtillery"),
            U("veh_long_range_artillery", "EXTRA-LONG-RANGE ARTILLERY", BaseBuildingType.VehicleFactory, "Artillery", ClsTank, LayGround, Fp2, UnitTargetClass.Armor, UnitTargetClass.Armor,
              UnitRoleTag.Combat, true, false, false, false, false, false, 340, 0, 80, 45, 4, 15, 2, 0, false, 0, false, false, Rank3Perk.TighterMaxRangeAccuracy,
              "SIEGE ROCKET BATTERY", 9, 3.2f, 6, 56f, 0.10f, 1.65f, 230f, 1, false, 0, "RosterMeshes/Units/Unit_Veh_LongRangeArtillery"),

            // ===================== AIRFIELD (10 Airfield Units — Light & Heavy Tiers) =====================
            U("air_fighter_light", "LIGHT FIGHTER", BaseBuildingType.Airfield, "Fighter", ClsAir, LayAir, Fp1, UnitTargetClass.Air, UnitTargetClass.Air,
              UnitRoleTag.Combat, true, false, false, false, false, false, 180, 0, 35, 20, 2, 12, 9, 0, false, 0, false, false, Rank3Perk.BetterEvasion,
              "INTERCEPTOR CANNONS", 4, 0f, 0, 175f, 0.06f, 0.40f, 115f, 3, false, 0, "RosterMeshes/Units/Unit_Air_Fighter_Light"),
            U("air_fighter_heavy", "HEAVY FIGHTER", BaseBuildingType.Airfield, "Fighter", ClsAir, LayAir, Fp1, UnitTargetClass.Air, UnitTargetClass.Air,
              UnitRoleTag.Combat, true, false, false, false, false, false, 240, 0, 45, 30, 3, 16, 8, 0, false, 0, false, false, Rank3Perk.BetterEvasion,
              "AIR-TO-AIR MISSILES", 6, 0.8f, 2, 185f, 0.05f, 0.50f, 130f, 2, false, 0, "RosterMeshes/Units/Unit_Air_Fighter_Heavy"),
            U("air_attack_light", "LIGHT ATTACK AIRCRAFT", BaseBuildingType.Airfield, "Attack", ClsAir, LayAir, Fp1, UnitTargetClass.Air, UnitTargetClass.Armor,
              UnitRoleTag.Combat, true, false, false, false, false, false, 200, 0, 40, 25, 2, 14, 7, 0, false, 0, false, false, Rank3Perk.BonusArmorDamage,
              "NOSE AUTOCANNON", 5, 1.0f, 2, 150f, 0.07f, 0.55f, 110f, 2, false, 0, "RosterMeshes/Units/Unit_Air_Attack_Light"),
            U("air_attack_heavy", "HEAVY ATTACK AIRCRAFT", BaseBuildingType.Airfield, "Attack", ClsAir, LayAir, Fp2, UnitTargetClass.Air, UnitTargetClass.Armor,
              UnitRoleTag.Combat, true, false, false, false, false, false, 270, 0, 55, 35, 3, 18, 6, 0, false, 0, false, false, Rank3Perk.BonusArmorDamage,
              "HEAVY MAVERICK PODS", 7, 1.6f, 3, 145f, 0.06f, 0.65f, 120f, 2, false, 0, "RosterMeshes/Units/Unit_Air_Attack_Heavy"),
            U("air_bomber_light", "LIGHT BOMBER", BaseBuildingType.Airfield, "Bomber", ClsAir, LayAir, Fp1, UnitTargetClass.Air, UnitTargetClass.Infantry,
              UnitRoleTag.Combat, true, false, false, false, false, false, 220, 0, 45, 25, 2, 15, 7, 0, false, 0, false, false, Rank3Perk.ExtraBombPerPass,
              "TACTICAL BOMBS", 6, 2.5f, 5, 38f, 0.14f, 0.85f, 95f, 1, false, 0, "RosterMeshes/Units/Unit_Air_Bomber_Light"),
            U("air_bomber_heavy", "HEAVY BOMBER", BaseBuildingType.Airfield, "Bomber", ClsAir, LayAir, Fp2, UnitTargetClass.Air, UnitTargetClass.Armor,
              UnitRoleTag.Combat, true, false, false, false, false, false, 310, 0, 65, 45, 4, 22, 6, 0, false, 0, false, false, Rank3Perk.ExtraBombPerPass,
              "CARPET ORDNANCE", 8, 3.0f, 6, 36f, 0.14f, 1.00f, 105f, 2, false, 0, "RosterMeshes/Units/Unit_Air_Bomber_Heavy"),
            U("air_heli_light", "LIGHT HELICOPTER", BaseBuildingType.Airfield, "Helicopter", ClsAir, LayAir, Fp1, UnitTargetClass.Air, UnitTargetClass.Infantry,
              UnitRoleTag.Combat, true, false, false, false, false, false, 165, 0, 35, 15, 2, 12, 6, 0, false, 0, false, false, Rank3Perk.HoverFireNoPenalty,
              "ROTARY CHAINGUN", 3, 0.6f, 1, 145f, 0.08f, 0.45f, 95f, 3, false, 0, "RosterMeshes/Units/Unit_Air_Heli_Light"),
            U("air_heli_heavy", "HEAVY HELICOPTER", BaseBuildingType.Airfield, "Helicopter", ClsAir, LayAir, Fp1, UnitTargetClass.Air, UnitTargetClass.Armor,
              UnitRoleTag.Combat, true, false, false, false, false, false, 235, 0, 50, 30, 3, 17, 6, 0, false, 0, false, false, Rank3Perk.HoverFireNoPenalty,
              "ATGM & ROCKETS", 5, 1.4f, 3, 130f, 0.06f, 0.65f, 110f, 2, false, 0, "RosterMeshes/Units/Unit_Air_Heli_Heavy"),
            U("air_drone_light", "LIGHT DRONE", BaseBuildingType.Airfield, "Drone", ClsAir, LayAir, Fp1, UnitTargetClass.Air, UnitTargetClass.Infantry,
              UnitRoleTag.Combat, true, false, false, false, false, false, 95, 0, 20, 15, 1, 6, 8, 0, false, 0, false, false, Rank3Perk.WiderVisionRadius,
              "MICRO DARTS", 2, 0f, 0, 140f, 0.08f, 0.40f, 70f, 2, false, 0, "RosterMeshes/Units/Unit_Air_Drone_Light"),
            U("air_drone_heavy", "HEAVY DRONE", BaseBuildingType.Airfield, "Drone", ClsAir, LayAir, Fp1, UnitTargetClass.Air, UnitTargetClass.Armor,
              UnitRoleTag.Combat, true, false, false, false, false, false, 155, 0, 35, 25, 2, 10, 7, 0, false, 0, false, false, Rank3Perk.WiderVisionRadius,
              "UCAV LASER MISSILE", 5, 1.2f, 2, 145f, 0.05f, 0.70f, 120f, 1, false, 0, "RosterMeshes/Units/Unit_Air_Drone_Heavy"),

            // ===================== SHIPYARD (7 Combat Ships) =====================
            U("nav_patrol_boat", "PATROL BOAT", BaseBuildingType.Shipyard, "Naval", ClsNaval, LayNaval, Fp1, UnitTargetClass.Naval, UnitTargetClass.Infantry,
              UnitRoleTag.Combat, true, false, false, false, false, false, 110, 20, 20, 5, 2, 12, 7, 0, false, 0, false, false, Rank3Perk.FasterNavalSpeed,
              "DECK AUTOCANNON", 3, 0f, 0, 130f, 0.06f, 0.65f, 85f, 3, false, 0, "RosterMeshes/Units/Unit_Nav_PatrolBoat"),
            U("nav_destroyer", "DESTROYER", BaseBuildingType.Shipyard, "Naval", ClsNaval, LayNaval, Fp2, UnitTargetClass.Naval, UnitTargetClass.Naval,
              UnitRoleTag.Combat, true, false, false, false, false, false, 230, 0, 55, 25, 3, 22, 6, 0, false, 0, false, false, Rank3Perk.BetterSubDetection,
              "NAVAL BATTERY & ASW", 5, 1.4f, 2, 100f, 0.04f, 1.00f, 115f, 2, false, 0, "RosterMeshes/Units/Unit_Nav_Destroyer"),
            U("nav_frigate", "FRIGATE", BaseBuildingType.Shipyard, "Naval", ClsNaval, LayNaval, Fp1, UnitTargetClass.Naval, UnitTargetClass.Air,
              UnitRoleTag.Combat, true, false, false, false, false, false, 195, 0, 45, 20, 2, 18, 6, 0, false, 0, false, false, Rank3Perk.BetterSubDetection,
              "AA & DECK MISSILE", 4, 1.0f, 2, 135f, 0.04f, 0.85f, 125f, 2, false, 0, "RosterMeshes/Units/Unit_Nav_Frigate"),
            U("nav_cruiser", "CRUISER", BaseBuildingType.Shipyard, "Naval", ClsNaval, LayNaval, Fp2, UnitTargetClass.Naval, UnitTargetClass.Naval,
              UnitRoleTag.Combat, true, false, false, false, false, false, 290, 0, 75, 40, 4, 28, 5, 0, false, 0, false, false, Rank3Perk.ExtraShipArmor,
              "CRUISE SALVO", 6, 2.0f, 4, 92f, 0.04f, 1.15f, 135f, 2, false, 0, "RosterMeshes/Units/Unit_Nav_Cruiser"),
            U("nav_battleship", "BATTLESHIP", BaseBuildingType.Shipyard, "Naval", ClsNaval, LayNaval, Fp3, UnitTargetClass.Naval, UnitTargetClass.Armor,
              UnitRoleTag.Combat, true, false, false, false, false, false, 420, 0, 110, 65, 5, 40, 4, 0, false, 0, false, false, Rank3Perk.ExtraShipArmor,
              "TRIPLE 16-INCH GUNS", 9, 2.8f, 5, 78f, 0.05f, 1.45f, 165f, 2, false, 0, "RosterMeshes/Units/Unit_Nav_Battleship"),
            U("nav_carrier", "AIRCRAFT CARRIER", BaseBuildingType.Shipyard, "Naval", ClsNaval, LayNaval, Fp3, UnitTargetClass.Naval, UnitTargetClass.Air,
              UnitRoleTag.Combat, true, false, false, false, false, false, 450, 0, 120, 75, 5, 36, 4, 4, false, 0, false, false, Rank3Perk.FasterAircraftLaunch,
              "CIWS DEFENSE GRID", 4, 0f, 0, 165f, 0.05f, 0.65f, 110f, 3, false, 0, "RosterMeshes/Units/Unit_Nav_Carrier"),
            U("nav_submarine", "SUBMARINE", BaseBuildingType.Shipyard, "Naval", ClsNaval, LayNaval, Fp1, UnitTargetClass.Naval, UnitTargetClass.Naval,
              UnitRoleTag.Combat, true, false, false, false, false, false, 240, 0, 50, 35, 3, 15, 5, 0, false, 0, false, false, Rank3Perk.HarderToDetect,
              "HEAVY TORPEDOES", 7, 1.4f, 3, 72f, 0.04f, 1.10f, 110f, 1, false, 0, "RosterMeshes/Units/Unit_Nav_Submarine"),

            // ===================== ORBITAL BAY (6 Orbital Assets) =====================
            U("orb_fighter_light", "LIGHT ORBITAL FIGHTER", BaseBuildingType.OrbitalBay, "Orbital", ClsSpace, LayGround, Fp1, UnitTargetClass.Orbital, UnitTargetClass.Orbital,
              UnitRoleTag.Combat, true, false, false, false, true, false, 240, 0, 50, 40, 2, 14, 7, 0, true, 4, false, false, Rank3Perk.FasterRefuelTurnaround,
              "ORBITAL PULSE LASER", 4, 0f, 0, 2800f, 0f, 0.65f, 135f, 3, true, 0, "RosterMeshes/Units/Unit_Orb_Fighter_Light"),
            U("orb_fighter_heavy", "HEAVY ORBITAL FIGHTER", BaseBuildingType.OrbitalBay, "Orbital", ClsSpace, LayGround, Fp1, UnitTargetClass.Orbital, UnitTargetClass.Orbital,
              UnitRoleTag.Combat, true, false, false, false, true, false, 310, 0, 65, 55, 3, 18, 6, 0, true, 4, false, false, Rank3Perk.FasterRefuelTurnaround,
              "HEAVY ION CANNONS", 6, 1.2f, 2, 2800f, 0f, 0.85f, 145f, 2, true, 0, "RosterMeshes/Units/Unit_Orb_Fighter_Heavy"),
            U("orb_strike_platform", "STRIKE PLATFORM", BaseBuildingType.OrbitalBay, "Orbital", ClsSpace, LayGround, Fp2, UnitTargetClass.Orbital, UnitTargetClass.Armor,
              UnitRoleTag.Combat, true, false, false, false, true, false, 380, 0, 85, 70, 4, 22, 4, 0, true, 3, false, false, Rank3Perk.ShorterStrikeCooldown,
              "ORBITAL LANCE", 8, 2.8f, 4, 3000f, 0f, 1.45f, 180f, 1, true, 0, "RosterMeshes/Units/Unit_Orb_StrikePlatform"),
            U("orb_drop_pod", "DROP POD", BaseBuildingType.OrbitalBay, "Orbital", ClsSpace, LayGround, Fp1, UnitTargetClass.Orbital, UnitTargetClass.Infantry,
              UnitRoleTag.Combat, true, false, false, false, true, false, 150, 0, 30, 25, 1, 10, 3, 1, true, 2, false, false, Rank3Perk.TighterDropZone,
              "BREACHING FLAK", 4, 1.8f, 2, 120f, 0.05f, 0.70f, 55f, 1, false, 0, "RosterMeshes/Units/Unit_Orb_DropPod"),
            U("orb_recon_satellite", "RECON SATELLITE", BaseBuildingType.OrbitalBay, "Orbital", ClsSpace, LaySpace, Fp1, UnitTargetClass.Orbital, UnitTargetClass.Orbital,
              UnitRoleTag.Support, true, false, false, false, false, false, 180, 0, 40, 45, 2, 10, 4, 0, false, 0, false, true, Rank3Perk.JamResistant,
              "POINT LASER", 2, 0f, 0, 2600f, 0f, 0.80f, 120f, 1, true, 0, "RosterMeshes/Units/Unit_Orb_ReconSatellite"),
            U("orb_space_station", "SPACE STATION", BaseBuildingType.OrbitalBay, "Orbital", ClsSpace, LaySpace, Fp3, UnitTargetClass.Orbital, UnitTargetClass.Orbital,
              UnitRoleTag.Combat, true, false, false, false, false, false, 520, 0, 140, 120, 6, 45, 1, 0, false, 0, true, false, Rank3Perk.ShorterStrikeCooldown,
              "STATION SOLAR LANCE", 9, 3.0f, 5, 3000f, 0f, 1.60f, 200f, 2, true, 0, "RosterMeshes/Units/Unit_Orb_SpaceStation"),

            // ===================== LOGISTICS BAY (12 Unarmed Haulers — ALL canFireWeapon = false) =====================
            U("log_driller", "DRILLER", BaseBuildingType.LogisticsBay, "Subterranean", ClsUnder, LaySub, Fp1, UnitTargetClass.Armor, UnitTargetClass.Armor,
              UnitRoleTag.Logistics, false, false, false, true, false, false, 130, 15, 35, 10, 2, 16, 4, 2, false, 0, false, false, Rank3Perk.DigOneTurnFaster,
              "UNARMED DRILL", 0, 0f, 0, 0f, 0f, 1f, 0f, 0, false, 0, "RosterMeshes/Units/Unit_Log_Driller"),
            U("log_tunnel_transport", "TUNNEL TRANSPORT", BaseBuildingType.LogisticsBay, "Subterranean", ClsUnder, LaySub, Fp1, UnitTargetClass.Armor, UnitTargetClass.Armor,
              UnitRoleTag.Logistics, false, false, false, true, false, false, 145, 15, 35, 15, 2, 18, 5, 4, false, 0, false, false, Rank3Perk.ExtraCargoCapacity,
              "UNARMED HAULER", 0, 0f, 0, 0f, 0f, 1f, 0f, 0, false, 0, "RosterMeshes/Units/Unit_Log_TunnelTransport"),
            U("log_builder", "BUILDER", BaseBuildingType.LogisticsBay, "Ground", ClsInf, LayGround, Fp1, UnitTargetClass.Infantry, UnitTargetClass.Infantry,
              UnitRoleTag.Builder, false, true, false, false, false, false, 60, 10, 5, 0, 1, 10, 4, 1, false, 0, false, false, Rank3Perk.BuildOneTierFaster,
              "UNARMED BUILDER", 0, 0f, 0, 0f, 0f, 1f, 0f, 0, false, 0, "RosterMeshes/Units/Unit_Log_Builder"),
            U("log_cargo_truck", "CARGO TRUCK", BaseBuildingType.LogisticsBay, "Ground", ClsTank, LayGround, Fp1, UnitTargetClass.Armor, UnitTargetClass.Armor,
              UnitRoleTag.Logistics, false, false, false, false, false, false, 85, 20, 10, 0, 1, 12, 6, 4, false, 0, false, false, Rank3Perk.ExtraCargoCapacity,
              "UNARMED CONVOY", 0, 0f, 0, 0f, 0f, 1f, 0f, 0, false, 0, "RosterMeshes/Units/Unit_Log_CargoTruck"),
            U("log_transport_plane_light", "LIGHT TRANSPORT PLANE", BaseBuildingType.LogisticsBay, "Air", ClsAir, LayAir, Fp1, UnitTargetClass.Air, UnitTargetClass.Air,
              UnitRoleTag.Logistics, false, false, false, false, false, false, 130, 10, 25, 10, 2, 12, 8, 3, false, 0, false, false, Rank3Perk.ExtraCargoCapacity,
              "UNARMED AIRLIFT", 0, 0f, 0, 0f, 0f, 1f, 0f, 0, false, 0, "RosterMeshes/Units/Unit_Log_TransportPlane"),
            U("log_transport_plane_heavy", "HEAVY TRANSPORT PLANE", BaseBuildingType.LogisticsBay, "Air", ClsAir, LayAir, Fp2, UnitTargetClass.Air, UnitTargetClass.Air,
              UnitRoleTag.Logistics, false, false, false, false, false, false, 185, 10, 40, 20, 3, 18, 7, 6, false, 0, false, false, Rank3Perk.ExtraCargoCapacity,
              "UNARMED HEAVY AIRLIFT", 0, 0f, 0, 0f, 0f, 1f, 0f, 0, false, 0, "RosterMeshes/Units/Unit_Log_TransportPlane"),
            U("log_transport_heli_light", "LIGHT TRANSPORT HELI", BaseBuildingType.LogisticsBay, "Air", ClsAir, LayAir, Fp1, UnitTargetClass.Air, UnitTargetClass.Air,
              UnitRoleTag.Logistics, false, false, false, false, false, false, 115, 10, 20, 10, 1, 11, 7, 2, false, 0, false, false, Rank3Perk.ExtraCargoCapacity,
              "UNARMED CHOPPER", 0, 0f, 0, 0f, 0f, 1f, 0f, 0, false, 0, "RosterMeshes/Units/Unit_Log_TransportHeli"),
            U("log_transport_heli_heavy", "HEAVY TRANSPORT HELI", BaseBuildingType.LogisticsBay, "Air", ClsAir, LayAir, Fp1, UnitTargetClass.Air, UnitTargetClass.Air,
              UnitRoleTag.Logistics, false, false, false, false, false, false, 160, 10, 35, 15, 2, 16, 6, 4, false, 0, false, false, Rank3Perk.ExtraCargoCapacity,
              "UNARMED SKYCRANE", 0, 0f, 0, 0f, 0f, 1f, 0f, 0, false, 0, "RosterMeshes/Units/Unit_Log_TransportHeli"),
            U("log_cargo_ship", "CARGO SHIP", BaseBuildingType.LogisticsBay, "Naval", ClsNaval, LayNaval, Fp2, UnitTargetClass.Naval, UnitTargetClass.Naval,
              UnitRoleTag.Logistics, false, false, false, false, false, false, 140, 25, 25, 10, 2, 20, 6, 6, false, 0, false, false, Rank3Perk.ExtraCargoCapacity,
              "UNARMED FREIGHTER", 0, 0f, 0, 0f, 0f, 1f, 0f, 0, false, 0, "RosterMeshes/Units/Unit_Log_CargoShip"),
            U("log_landing_craft", "LANDING CRAFT", BaseBuildingType.LogisticsBay, "Naval", ClsNaval, LayNaval, Fp1, UnitTargetClass.Naval, UnitTargetClass.Naval,
              UnitRoleTag.Logistics, false, false, false, false, false, false, 120, 20, 20, 5, 2, 16, 6, 4, false, 0, false, false, Rank3Perk.ExtraCargoCapacity,
              "UNARMED AMPHIB", 0, 0f, 0, 0f, 0f, 1f, 0f, 0, false, 0, "RosterMeshes/Units/Unit_Log_LandingCraft"),
            U("log_porter", "PORTER", BaseBuildingType.LogisticsBay, "Ground", ClsInf, LayGround, Fp1, UnitTargetClass.Infantry, UnitTargetClass.Infantry,
              UnitRoleTag.Logistics, false, true, true, false, false, false, 45, 5, 0, 0, 1, 8, 5, 2, false, 0, false, false, Rank3Perk.ExtraCargoCapacity,
              "UNARMED PORTER", 0, 0f, 0, 0f, 0f, 1f, 0f, 0, false, 0, "RosterMeshes/Units/Unit_Log_Porter"),
            U("log_road_layer", "ROAD-LAYER", BaseBuildingType.LogisticsBay, "Ground", ClsTank, LayGround, Fp1, UnitTargetClass.Armor, UnitTargetClass.Armor,
              UnitRoleTag.Logistics, false, false, false, false, false, false, 95, 10, 20, 0, 1, 14, 5, 2, false, 0, false, false, Rank3Perk.FasterCheaperRoads,
              "UNARMED PAVER", 0, 0f, 0, 0f, 0f, 1f, 0f, 0, false, 0, "RosterMeshes/Units/Unit_Log_RoadLayer"),
            U("log_orbital_cargo_shuttle", "ORBITAL CARGO SHUTTLE", BaseBuildingType.LogisticsBay, "Orbital", ClsSpace, LayGround, Fp1, UnitTargetClass.Orbital, UnitTargetClass.Orbital,
              UnitRoleTag.Logistics, false, false, false, false, true, false, 190, 0, 40, 30, 2, 16, 6, 4, false, 0, false, false, Rank3Perk.ExtraCargoCapacity,
              "UNARMED SHUTTLE", 0, 0f, 0, 0f, 0f, 1f, 0f, 0, false, 0, "RosterMeshes/Units/Unit_Log_OrbitalCargoShuttle"),

            // ===================== SUPPORT BAY (8 Armed Role-Tagged Support Units) =====================
            U("sup_medic", "MEDIC", BaseBuildingType.SupportBay, "Infantry", ClsInf, LayGround, Fp1, UnitTargetClass.Infantry, UnitTargetClass.Infantry,
              UnitRoleTag.Support, true, true, true, false, false, false, 75, 10, 5, 5, 1, 9, 4, 0, false, 0, false, false, Rank3Perk.WiderHealRadius,
              "SELF-DEFENSE PISTOL", 1, 0f, 0, 120f, 0.09f, 0.50f, 50f, 2, false, 0, "RosterMeshes/Units/Unit_Sup_Medic"),
            U("sup_mechanic", "MECHANIC", BaseBuildingType.SupportBay, "Infantry", ClsInf, LayGround, Fp1, UnitTargetClass.Infantry, UnitTargetClass.Infantry,
              UnitRoleTag.Support, true, true, false, false, false, false, 85, 10, 10, 5, 1, 10, 4, 0, false, 0, false, false, Rank3Perk.HalfRepairTime,
              "SIDEARM CARBINE", 1, 0f, 0, 125f, 0.08f, 0.55f, 55f, 2, false, 0, "RosterMeshes/Units/Unit_Sup_Mechanic"),
            U("sup_combat_engineer", "COMBAT ENGINEER", BaseBuildingType.SupportBay, "Infantry", ClsInf, LayGround, Fp1, UnitTargetClass.Infantry, UnitTargetClass.Armor,
              UnitRoleTag.CombatEngineer, true, true, true, false, false, true, 105, 15, 15, 5, 1, 11, 4, 0, false, 0, false, false, Rank3Perk.FasterFieldDefenseBuild,
              "ENGINEER SHOTGUN", 3, 0f, 0, 120f, 0.10f, 0.55f, 48f, 2, false, 0, "RosterMeshes/Units/Unit_Sup_CombatEngineer"),
            U("sup_ambulance", "AMBULANCE", BaseBuildingType.SupportBay, "Vehicle", ClsTank, LayGround, Fp1, UnitTargetClass.Armor, UnitTargetClass.Infantry,
              UnitRoleTag.Support, true, false, false, false, false, false, 125, 15, 20, 10, 2, 14, 6, 2, false, 0, false, false, Rank3Perk.HealWhileMoving,
              "ROOF DEFENSE PDW", 1, 0f, 0, 130f, 0.08f, 0.60f, 55f, 2, false, 0, "RosterMeshes/Units/Unit_Sup_Ambulance"),
            U("sup_apc", "APC", BaseBuildingType.SupportBay, "Vehicle", ClsTank, LayGround, Fp1, UnitTargetClass.Armor, UnitTargetClass.Infantry,
              UnitRoleTag.Support, true, false, false, false, false, false, 155, 10, 35, 10, 2, 20, 6, 3, false, 0, false, false, Rank3Perk.ExtraPassengerCap,
              "CUPOLA LMG", 3, 0f, 0, 140f, 0.07f, 0.60f, 82f, 3, false, 0, "RosterMeshes/Units/Unit_Sup_APC"),
            U("sup_repair_ship", "REPAIR SHIP", BaseBuildingType.SupportBay, "Naval", ClsNaval, LayNaval, Fp2, UnitTargetClass.Naval, UnitTargetClass.Air,
              UnitRoleTag.Support, true, false, false, false, false, false, 185, 20, 40, 20, 2, 22, 5, 2, false, 0, false, false, Rank3Perk.RepairTwoShips,
              "DECK DEFENSE GUN", 2, 0f, 0, 135f, 0.06f, 0.70f, 75f, 2, false, 0, "RosterMeshes/Units/Unit_Sup_RepairShip"),
            U("sup_minesweeper", "MINESWEEPER", BaseBuildingType.SupportBay, "Naval", ClsNaval, LayNaval, Fp1, UnitTargetClass.Naval, UnitTargetClass.Naval,
              UnitRoleTag.Support, true, false, false, false, false, false, 150, 15, 30, 15, 2, 16, 6, 0, false, 0, false, false, Rank3Perk.ClearMinesMoving,
              "SWEEPER DECK CANNON", 2, 0.8f, 1, 130f, 0.06f, 0.65f, 80f, 2, false, 0, "RosterMeshes/Units/Unit_Sup_Minesweeper"),
            U("sup_radar_picket", "RADAR PICKET", BaseBuildingType.SupportBay, "Naval", ClsNaval, LayNaval, Fp1, UnitTargetClass.Naval, UnitTargetClass.Air,
              UnitRoleTag.Support, true, false, false, false, false, false, 175, 10, 35, 25, 2, 17, 6, 0, false, 0, false, false, Rank3Perk.ExtendedDetection,
              "AA PICKET GUN", 3, 0f, 0, 155f, 0.05f, 0.60f, 110f, 2, false, 0, "RosterMeshes/Units/Unit_Sup_RadarPicket"),
        };

        private static Dictionary<string, RosterUnitSpec> _byId;

        public static RosterUnitSpec GetById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (_byId == null)
            {
                _byId = new Dictionary<string, RosterUnitSpec>(StringComparer.OrdinalIgnoreCase);
                foreach (RosterUnitSpec spec in All) _byId[spec.id] = spec;
            }
            return _byId.TryGetValue(id, out RosterUnitSpec res) ? res : null;
        }

        public static List<RosterUnitSpec> UnitsForBuilding(BaseBuildingType producer)
        {
            var list = new List<RosterUnitSpec>();
            foreach (RosterUnitSpec spec in All)
                if (spec.producerBuilding == producer) list.Add(spec);
            return list;
        }
    }
}
