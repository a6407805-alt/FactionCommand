using System;
using System.Collections.Generic;

namespace FactionCommand.Factions
{
    /// <summary>
    /// Data-driven schema for custom tabletop factions loaded from JSON + standard 3D models (.glb/.gltf).
    /// Supports 5-phase turn-based tabletop wargame stat blocks (Move, Toughness, Save, Wounds, Leadership, Objective Control)
    /// and weapon profiles (Range, Attacks, Skill, Strength, Armor Penetration, Damage, Traits).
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
        public string role = "Battleline";          // Character, Battleline, Elite, Vehicle, Monster, HeavySupport
        public int pointsCost = 100;
        public int modelCount = 5;
        public float baseDiameterMm = 32f;

        // Core tabletop stat block
        public float movementInches = 6f;
        public int toughness = 4;
        public int armorSave = 4;                   // 4+ save
        public int invulnSave = 0;                  // 0 = none, e.g. 5 = 5++
        public int wounds = 2;
        public int leadership = 7;                  // 2D6 >= leadership
        public int objectiveControl = 2;

        // Relative path to a standard .glb/.gltf model inside the faction folder (optional; falls back to stylized miniature)
        public string modelGlbPath = "";
        public List<string> keywords = new List<string>();
        public List<WeaponProfile> weapons = new List<WeaponProfile>();
    }

    [Serializable]
    public class WeaponProfile
    {
        public string name = "Pulse Carbine";
        public bool isMelee = false;
        public float rangeInches = 24f;
        public string attacks = "2";                // e.g. "2", "D6", "D3+1"
        public int skillThreshold = 3;              // 3+ BS/WS
        public int strength = 4;
        public int armorPenetration = -1;
        public string damage = "1";                 // e.g. "1", "D3", "D6+2"
        public List<string> traits = new List<string>(); // e.g. "ASSAULT", "HEAVY", "RAPID FIRE 1", "LETHAL HITS"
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
