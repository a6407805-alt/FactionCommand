using System;
using System.Collections.Generic;

namespace FactionCommand.Factions
{
    /// <summary>
    /// Elevation domain layer on the hex grid.
    /// Subterranean tunnels beneath Ground; Ground blocks Ground; Naval patrols Water/Ocean;
    /// Air overlaps above Ground/Naval; Space overlaps above all lower layers.
    /// </summary>
    public enum UnitDomainLayer
    {
        Ground = 0,
        Air = 1,
        Space = 2,
        Naval = 3,
        Subterranean = 4
    }

    public enum UnitClass
    {
        Infantry = 0,
        Tank = 1,
        Walker = 2,
        Air = 3,
        Space = 4,
        Naval = 5,
        Underground = 6
    }

    /// <summary>Number of hexes a unit physically occupies on its domain layer.</summary>
    public enum UnitFootprint
    {
        SingleHex = 0,      // 1 hex (Infantry, light scouts, fighters)
        DualHex2 = 1,       // 2 adjacent hexes (Heavy Tanks, artillery)
        TriangleHex3 = 2,   // 3 hex cluster (Heavy Walkers, Gunships, Cruisers)
        RingHex7 = 3        // 7 hex ring (Super-heavy Titans, Capital Ships)
    }

    /// <summary>
    /// Data-driven schema for custom tabletop factions loaded from JSON + standard 3D models (.glb/.gltf).
    /// Supports 5-phase turn-based tabletop wargame stat blocks, domain layers, hex footprints, and action capabilities.
    /// </summary>
    [Serializable]
    public class FactionDefinition
    {
        public string id = "";
        public string name = "Unnamed Faction";
        public string version = "1.0.0";
        public string author = "Community";
        public string description = "";
        public string primaryColorHex = "#3D82B8";
        public string secondaryColorHex = "#D49B35";
        public string armyRuleName = "Combined Doctrine";
        public string armyRuleDescription = "Units within 6 inches of an Officer gain +1 to Leadership checks.";
        public List<UnitProfile> units = new List<UnitProfile>();

        [NonSerialized] public string SourcePath = "";
        [NonSerialized] public bool IsBuiltIn;
    }

    [Serializable]
    public class UnitProfile
    {
        public string id = "";
        public string name = "Rifle Squad";
        public string role = "Battleline";          // Character, Battleline, Elite, Vehicle, Monster, Air, Orbital
        public UnitClass unitClass = UnitClass.Infantry;
        public UnitDomainLayer domainLayer = UnitDomainLayer.Ground;
        public UnitFootprint footprint = UnitFootprint.SingleHex;

        // Unit-determined action capabilities (customizable per faction datasheet)
        public bool canTakeCover = true;
        public bool canGoProne = true;
        public bool canFireWeapon = true;
        public bool canBurrow = false;
        // Transatmospheric lifter: spawns on the Ground and can climb Ground -> Air -> Orbit (and back down), one layer per Battle Round.
        public bool canTransitLayers = false;

        public int pointsCost = 100;
        public int modelCount = 5;
        public float baseDiameterMm = 32f;

        // Core tabletop stat block
        public float movementInches = 6f;
        public int movementHexes = 4;
        public int toughness = 4;
        public int armorSave = 4;                   // 4+ save
        public int invulnSave = 0;                  // 0 = none, e.g. 5 = 5++
        public int wounds = 2;
        public int leadership = 7;                  // 2D6 >= leadership
        public int objectiveControl = 2;

        // Relative path to a standard .glb/.gltf model inside the faction folder (optional)
        public string modelGlbPath = "";
        public string rosterId = "";
        public int targetClass;       // FactionCommand.Turns.UnitTargetClass
        public int weaponSpecialty;   // FactionCommand.Turns.UnitTargetClass
        public int roleTag;           // FactionCommand.Turns.UnitRoleTag
        public int producerBuilding;  // FactionCommand.Turns.BaseBuildingType
        public int popCost = 1;
        public int unitCostValue = 100;
        public int cargoCapacity = 0;
        public int rank3Perk = 0;     // FactionCommand.Turns.Rank3Perk
        public List<string> keywords = new List<string>();
        public List<WeaponProfile> weapons = new List<WeaponProfile>();

        /// <summary>Per-unit copy so a unit can change its own domainLayer without touching a shared faction datasheet.</summary>
        public UnitProfile CloneForUnit() => (UnitProfile)MemberwiseClone();

        /// <summary>Builds a full UnitProfile from a pure-C# RosterUnitSpec (matching 101 AAA Blender assets).</summary>
        public static UnitProfile FromRosterSpec(FactionCommand.Turns.RosterUnitSpec spec, string idPrefix = "", string factionPrefix = "")
        {
            if (spec == null) return new UnitProfile();
            string name = string.IsNullOrEmpty(factionPrefix) ? spec.displayName : $"{factionPrefix} {spec.displayName}";
            string uid = string.IsNullOrEmpty(idPrefix) ? spec.id : $"{idPrefix}-{spec.id}";
            string role = spec.roleTag == FactionCommand.Turns.UnitRoleTag.Builder ? "Builder"
                        : (spec.roleTag == FactionCommand.Turns.UnitRoleTag.CombatEngineer ? "CombatEngineer"
                        : (spec.roleTag == FactionCommand.Turns.UnitRoleTag.Logistics ? "Logistics"
                        : (spec.roleTag == FactionCommand.Turns.UnitRoleTag.Support ? "Support" : "Combat")));
            return new UnitProfile
            {
                id = uid,
                rosterId = spec.id,
                name = name,
                role = role,
                unitClass = (UnitClass)spec.unitClass,
                domainLayer = (UnitDomainLayer)spec.domainLayer,
                footprint = (UnitFootprint)spec.footprint,
                canTakeCover = spec.canTakeCover,
                canGoProne = spec.canGoProne,
                canFireWeapon = spec.canFireWeapon,
                canBurrow = spec.canBurrow,
                canTransitLayers = spec.canTransitLayers,
                pointsCost = spec.costRp,
                wounds = spec.maxHp,
                movementHexes = spec.moveHexes,
                targetClass = (int)spec.targetClass,
                weaponSpecialty = (int)spec.weaponSpecialty,
                roleTag = (int)spec.roleTag,
                producerBuilding = (int)spec.producerBuilding,
                popCost = spec.popCost,
                unitCostValue = spec.costRp + spec.woodCost + spec.stoneCost + spec.goldCost * 2,
                cargoCapacity = spec.cargoCapacity,
                rank3Perk = (int)spec.rank3Perk,
            };
        }
    }

    [Serializable]
    public class WeaponProfile
    {
        public string name = "Pulse Carbine";
        public bool isMelee = false;
        public float rangeInches = 24f;
        public string attacks = "2";
        public int skillThreshold = 3;
        public int strength = 4;
        public int armorPenetration = -1;
        public string damage = "1";
        public List<string> traits = new List<string>();
    }

    /// <summary>Core 5-phase tabletop turn sequence.</summary>
    public enum TurnPhase
    {
        Command = 0,
        Movement = 1,
        Shooting = 2,
        Charge = 3,
        Fight = 4
    }
}
