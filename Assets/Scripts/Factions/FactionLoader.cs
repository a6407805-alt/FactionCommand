using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace FactionCommand.Factions
{
    /// <summary>
    /// Discovers built-in starter factions plus any custom faction folders dropped into
    /// StreamingAssets/Factions or %LOCALAPPDATA%\FactionCommand\Factions.
    /// </summary>
    public static class FactionLoader
    {
        private static readonly List<FactionDefinition> Cached = new List<FactionDefinition>();
        private static bool _loaded;

        public static string UserFactionsDirectory =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FactionCommand", "Factions");

        public static string StreamingFactionsDirectory =>
            Path.Combine(Application.streamingAssetsPath, "Factions");

        public static IReadOnlyList<FactionDefinition> GetAll(bool forceReload = false)
        {
            if (_loaded && !forceReload) return Cached;
            Cached.Clear();
            AddBuiltInStarters(Cached);
            ScanDirectory(StreamingFactionsDirectory, Cached);
            ScanDirectory(UserFactionsDirectory, Cached);
            _loaded = true;
            return Cached;
        }

        private static void ScanDirectory(string root, List<FactionDefinition> target)
        {
            try
            {
                if (!Directory.Exists(root)) return;
                foreach (string dir in Directory.GetDirectories(root))
                {
                    string jsonPath = Path.Combine(dir, "faction.json");
                    if (!File.Exists(jsonPath)) continue;
                    try
                    {
                        string raw = File.ReadAllText(jsonPath);
                        FactionDefinition def = JsonUtility.FromJson<FactionDefinition>(raw);
                        if (def == null) continue;
                        if (string.IsNullOrWhiteSpace(def.id)) def.id = Path.GetFileName(dir);
                        if (string.IsNullOrWhiteSpace(def.name)) def.name = def.id;
                        def.SourcePath = dir;
                        def.IsBuiltIn = false;

                        int existing = target.FindIndex(f => string.Equals(f.id, def.id, StringComparison.OrdinalIgnoreCase));
                        if (existing >= 0) target[existing] = def;
                        else target.Add(def);
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning($"[FactionLoader] Failed to parse '{jsonPath}': {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[FactionLoader] Could not scan '{root}': {ex.Message}");
            }
        }

        private static void AddBuiltInStarters(List<FactionDefinition> target)
        {
            target.Add(new FactionDefinition
            {
                id = "vanguard-coalition",
                name = "Vanguard Coalition",
                version = "1.0.0",
                author = "FactionCommand Core",
                description = "Disciplined mechanized infantry and heavy armored walkers built around combined-arms firepower and sturdy objective control.",
                primaryColorHex = "#3D82B8",
                secondaryColorHex = "#D49B35",
                armyRuleName = "Coordinated Fire",
                armyRuleDescription = "Once per Shooting phase, mark one enemy unit; Coalition squads gain +1 to Hit against that target.",
                IsBuiltIn = true,
                units = new List<UnitProfile>
                {
                    new UnitProfile
                    {
                        id = "vanguard-troopers",
                        name = "Vanguard Strike Squad",
                        role = "Battleline",
                        pointsCost = 100,
                        modelCount = 5,
                        movementInches = 6f,
                        toughness = 4,
                        armorSave = 3,
                        wounds = 2,
                        leadership = 6,
                        objectiveControl = 2,
                        keywords = new List<string> { "INFANTRY", "BATTLELINE" },
                        weapons = new List<WeaponProfile>
                        {
                            new WeaponProfile { name = "Gauss Rifle", rangeInches = 24f, attacks = "2", skillThreshold = 3, strength = 4, armorPenetration = -1, damage = "1", traits = new List<string> { "ASSAULT", "HEAVY" } },
                            new WeaponProfile { name = "Combat Blade", isMelee = true, rangeInches = 1f, attacks = "3", skillThreshold = 3, strength = 4, armorPenetration = 0, damage = "1" }
                        }
                    },
                    new UnitProfile
                    {
                        id = "bastion-walker",
                        name = "Bastion Siege Walker",
                        role = "Vehicle",
                        pointsCost = 185,
                        modelCount = 1,
                        baseDiameterMm = 90f,
                        movementInches = 8f,
                        toughness = 10,
                        armorSave = 2,
                        wounds = 12,
                        leadership = 6,
                        objectiveControl = 4,
                        keywords = new List<string> { "VEHICLE", "WALKER" },
                        weapons = new List<WeaponProfile>
                        {
                            new WeaponProfile { name = "Twin Autocannon", rangeInches = 36f, attacks = "6", skillThreshold = 3, strength = 9, armorPenetration = -2, damage = "3", traits = new List<string> { "TWIN-LINKED" } },
                            new WeaponProfile { name = "Crushing Claw", isMelee = true, rangeInches = 1f, attacks = "4", skillThreshold = 3, strength = 12, armorPenetration = -3, damage = "3" }
                        }
                    }
                }
            });

            target.Add(new FactionDefinition
            {
                id = "obsidian-directorate",
                name = "Obsidian Directorate",
                version = "1.0.0",
                author = "FactionCommand Core",
                description = "Fast-moving cybernetic shock troops and arcane heavy constructs that excel at close-range ambushes and aggressive charges.",
                primaryColorHex = "#B8453D",
                secondaryColorHex = "#2AD4C5",
                armyRuleName = "Overclocked Protocol",
                armyRuleDescription = "At the start of your Command phase, choose +2\" Movement or +1 Melee Strength for the battle round.",
                IsBuiltIn = true,
                units = new List<UnitProfile>
                {
                    new UnitProfile
                    {
                        id = "obsidian-reavers",
                        name = "Obsidian Shock Reavers",
                        role = "Battleline",
                        pointsCost = 95,
                        modelCount = 5,
                        movementInches = 7f,
                        toughness = 4,
                        armorSave = 4,
                        invulnSave = 5,
                        wounds = 2,
                        leadership = 7,
                        objectiveControl = 2,
                        keywords = new List<string> { "INFANTRY", "BATTLELINE" },
                        weapons = new List<WeaponProfile>
                        {
                            new WeaponProfile { name = "Arc Blaster", rangeInches = 18f, attacks = "2", skillThreshold = 3, strength = 5, armorPenetration = -1, damage = "1", traits = new List<string> { "ASSAULT" } },
                            new WeaponProfile { name = "Phase Halberd", isMelee = true, rangeInches = 1f, attacks = "3", skillThreshold = 3, strength = 5, armorPenetration = -2, damage = "1" }
                        }
                    },
                    new UnitProfile
                    {
                        id = "wraith-colossus",
                        name = "Wraith Construct",
                        role = "Monster",
                        pointsCost = 195,
                        modelCount = 1,
                        baseDiameterMm = 90f,
                        movementInches = 9f,
                        toughness = 9,
                        armorSave = 3,
                        invulnSave = 4,
                        wounds = 11,
                        leadership = 6,
                        objectiveControl = 3,
                        keywords = new List<string> { "MONSTER", "CONSTRUCT" },
                        weapons = new List<WeaponProfile>
                        {
                            new WeaponProfile { name = "Void Lance", rangeInches = 24f, attacks = "2", skillThreshold = 3, strength = 12, armorPenetration = -3, damage = "D6+1" },
                            new WeaponProfile { name = "Rending Talons", isMelee = true, rangeInches = 1f, attacks = "6", skillThreshold = 2, strength = 8, armorPenetration = -2, damage = "2" }
                        }
                    }
                }
            });
        }
    }
}
