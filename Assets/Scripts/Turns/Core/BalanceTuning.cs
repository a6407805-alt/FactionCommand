using System;

namespace FactionCommand.Turns
{
    /// <summary>
    /// Central repository for all tunable game-design numbers across combat, ballistics,
    /// veterancy, base building, population cap, and orbital logistics.
    /// Pure C# (no UnityEngine) so Tools/TurnSimTests and host resolution share the exact defaults.
    /// </summary>
    [Serializable]
    public sealed class BalanceTuning
    {
        public static BalanceTuning Default { get; set; } = new BalanceTuning();

        // ---------------- Starting Economy & Population Cap ----------------
        /// <summary>TUNABLE GUESS: starting Wood stockpile for each side.</summary>
        public int StartingWood = 120;
        /// <summary>TUNABLE GUESS: starting Stone stockpile for each side.</summary>
        public int StartingStone = 60;
        /// <summary>TUNABLE GUESS: starting Gold stockpile for each side.</summary>
        public int StartingGold = 20;
        /// <summary>TUNABLE GUESS: starting Reinforcement Points for each side.</summary>
        public int StartingRp = 150;
        /// <summary>TUNABLE GUESS: base population cap provided by Tier-1 Command Center before Houses.</summary>
        public int BasePopCap = 30;
        /// <summary>TUNABLE GUESS: hard total population ceiling across all owned units (Section 6).</summary>
        public int MaxTotalPopCap = 250;
        /// <summary>TUNABLE GUESS: Combat &amp; non-engineer Support pool ceiling (Section 6).</summary>
        public int MaxCombatSupportPop = 200;
        /// <summary>TUNABLE GUESS: Logistics + Builder + Combat Engineer pool ceiling (Section 6).</summary>
        public int MaxLogisticsEngPop = 50;
        /// <summary>TUNABLE GUESS: hard sub-cap on Builder units within the Logistics/Eng pool (Section 6).</summary>
        public int MaxBuilderCount = 10;
        /// <summary>TUNABLE GUESS: additional pop cap per Tier-1 House (Tent).</summary>
        public int HouseTentPopBonus = 10;
        /// <summary>TUNABLE GUESS: additional cumulative pop cap for Tier-2 Basic House.</summary>
        public int HouseBasicPopBonus = 25;
        /// <summary>TUNABLE GUESS: additional cumulative pop cap for Tier-3 Nicer House.</summary>
        public int HouseNicerPopBonus = 45;
        /// <summary>TUNABLE GUESS: additional cumulative pop cap for Tier-4 Skyscraper.</summary>
        public int HouseSkyscraperPopBonus = 80;

        // ---------------- Roads & Logistics Network (Section 5) ----------------
        /// <summary>TUNABLE GUESS: Stone cost for a Builder to lay a Tier-1 Dirt/Stone Road tile.</summary>
        public int BuilderRoadStoneCost = 10;
        /// <summary>TUNABLE GUESS: Turns for a Builder to finish laying a Tier-1 Road tile.</summary>
        public int BuilderRoadTurns = 2;
        /// <summary>TUNABLE GUESS: Stone cost for a dedicated Road-Layer to lay a Tier-1 Road tile.</summary>
        public int RoadLayerT1StoneCost = 6;
        /// <summary>TUNABLE GUESS: Turns for a Road-Layer to finish laying a Tier-1 Road tile.</summary>
        public int RoadLayerT1Turns = 1;
        /// <summary>TUNABLE GUESS: Stone cost for a Road-Layer to upgrade Tier-1 Road -> Tier-2 Paved Highway.</summary>
        public int RoadLayerT2StoneCost = 10;
        /// <summary>TUNABLE GUESS: Turns for a Road-Layer to upgrade a tile to Paved Highway.</summary>
        public int RoadLayerT2Turns = 1;
        /// <summary>TUNABLE GUESS: Stone multiplier for Road-Layer Rank-3 perk (Rapid Paving).</summary>
        public float RoadPerkCostMultiplier = 0.60f;
        /// <summary>TUNABLE GUESS: Weighted movement cost per hex along a Tier-1 Road (0.50 = 2x range).</summary>
        public float RoadT1MoveCost = 0.50f;
        /// <summary>TUNABLE GUESS: Weighted movement cost per hex along a Tier-2 Paved Highway (~2.8x range).</summary>
        public float RoadT2MoveCost = 0.35f;
        /// <summary>TUNABLE GUESS: Weighted movement cost per hex across a raided/damaged road.</summary>
        public float RoadDamagedMoveCost = 1.15f;
        /// <summary>PROVISIONAL: Weighted movement cost per hex along a seeded overland Natural Path (~+54% move bonus).</summary>
        public float NaturalPathStepCost = 0.65f;
        /// <summary>PROVISIONAL: Hex spacing between regional Natural Path hubs across the map.</summary>
        public int NaturalPathHubSpacing = 14;
        /// <summary>TUNABLE GUESS: Durability HP of a Tier-1 Road tile.</summary>
        public int RoadT1MaxHp = 6;
        /// <summary>TUNABLE GUESS: Durability HP of a Tier-2 Paved Highway tile.</summary>
        public int RoadT2MaxHp = 12;
        /// <summary>TUNABLE GUESS: Structural damage dealt by a unit raiding an enemy road tile.</summary>
        public int RoadRaidDamage = 6;

        // ---------------- Universal Weapon Specialty Multipliers ----------------
        /// <summary>TUNABLE GUESS: damage multiplier when weapon specialty matches target class (1.50 = +50%).</summary>
        public float SpecialtyBonusMult = 1.50f;
        /// <summary>TUNABLE GUESS: neutral damage multiplier for adjacent/non-mismatched classes.</summary>
        public float NeutralDamageMult = 1.00f;
        /// <summary>TUNABLE GUESS: reduced damage multiplier outside specialty mismatch (0.60 = -40%).</summary>
        public float MismatchDamageMult = 0.60f;

        // ---------------- Blast Radius & Grenade Timing ----------------
        /// <summary>TUNABLE GUESS: full damage multiplier on the target impact hex.</summary>
        public float BlastCenterMult = 1.00f;
        /// <summary>TUNABLE GUESS: falloff multiplier on the 6 immediately adjacent hexes.</summary>
        public float BlastNeighborHexMult = 0.50f;
        /// <summary>TUNABLE GUESS: 2nd-ring falloff multiplier unlocked by Heavy Artillery Rank-3 perk.</summary>
        public float BlastOuterRingPerkMult = 0.30f;
        /// <summary>TUNABLE GUESS: fraction of windup elapsed when grenade pin is pulled (killed after this -> drops live grenade).</summary>
        public float GrenadePinPullFraction = 0.35f;
        /// <summary>TUNABLE GUESS: seconds until a dropped live grenade detonates on the thrower's death hex.</summary>
        public float GrenadeDropFuseSeconds = 0.90f;

        // ---------------- Two-Roll Dice Accuracy & Scatter ----------------
        /// <summary>TUNABLE GUESS: baseline probability a trained shot connects before range/cover/movement.</summary>
        public float BaseHitChance = 0.78f;
        /// <summary>TUNABLE GUESS: hit-chance penalty per hex of distance to target.</summary>
        public float HitChancePerHexRangePenalty = 0.015f;
        /// <summary>TUNABLE GUESS: hit-chance penalty when intended target is in cover.</summary>
        public float CoverHitPenalty = 0.18f;
        /// <summary>TUNABLE GUESS: hit-chance penalty when shooter moved earlier this turn.</summary>
        public float MovedHitPenalty = 0.12f;
        /// <summary>TUNABLE GUESS: hit-chance penalty when shooter is suppressed (took damage earlier this turn).</summary>
        public float SuppressedHitPenalty = 0.20f;
        /// <summary>TUNABLE GUESS: flat hit-chance bonus per veterancy star (1..3).</summary>
        public float VetHitBonusPerStar = 0.06f;
        /// <summary>TUNABLE GUESS: evasion penalty against shots targeting a Rank-3 Fighter.</summary>
        public float FighterEvasionPerkPenalty = 0.18f;
        /// <summary>TUNABLE GUESS: baseline angular scatter cone radius in degrees when hit roll fails.</summary>
        public float BaseScatterDegrees = 7.5f;
        /// <summary>TUNABLE GUESS: scatter cone multiplier when shooter moved this turn.</summary>
        public float MovedScatterMult = 1.35f;
        /// <summary>TUNABLE GUESS: scatter cone multiplier when shooter is suppressed/hit.</summary>
        public float SuppressedScatterMult = 1.50f;
        /// <summary>TUNABLE GUESS: scatter reduction fraction per veterancy star.</summary>
        public float VetScatterReductionPerStar = 0.18f;
        /// <summary>TUNABLE GUESS: relative speed jitter (+/-) applied on scattered grenade throws.</summary>
        public float GrenadeScatterSpeedJitter = 0.18f;

        // ---------------- Veterancy (3 Ranks, Resets Per Match) ----------------
        /// <summary>TUNABLE GUESS: XP awarded per point of damage dealt to an enemy.</summary>
        public int XpPerDamageDealt = 10;
        /// <summary>TUNABLE GUESS: flat bonus XP for finishing off an enemy (independent of victim rank — no farming).</summary>
        public int XpPerKillBonus = 40;
        /// <summary>TUNABLE GUESS: Rank 1 XP threshold = unitCostValue * Rank1CostRatio.</summary>
        public float Rank1CostRatio = 1.0f;
        /// <summary>TUNABLE GUESS: Rank 2 XP threshold = unitCostValue * Rank2CostRatio.</summary>
        public float Rank2CostRatio = 2.5f;
        /// <summary>TUNABLE GUESS: Rank 3 XP threshold = unitCostValue * Rank3CostRatio.</summary>
        public float Rank3CostRatio = 4.5f;
        /// <summary>TUNABLE GUESS: damage bonus per veterancy star (+10% per star).</summary>
        public float VetDamageBonusPerStar = 0.10f;
        /// <summary>TUNABLE GUESS: incoming damage reduction per veterancy star (+12% toughness per star).</summary>
        public float VetToughnessBonusPerStar = 0.12f;
        /// <summary>TUNABLE GUESS: max HP boost multiplier per veterancy star (+15% per star).</summary>
        public float VetMaxHpBonusPerStar = 0.15f;

        // ---------------- Orbital Fuel & Space Station Resupply ----------------
        /// <summary>TUNABLE GUESS: turns of orbital fuel for Light/Heavy Orbital Fighters.</summary>
        public int OrbitalFighterMaxFuel = 4;
        /// <summary>TUNABLE GUESS: turns of orbital fuel for Orbital Strike Platforms.</summary>
        public int OrbitalStrikeMaxFuel = 3;
        /// <summary>TUNABLE GUESS: orbital fuel consumed at the end of each turn while in Orbit.</summary>
        public int OrbitalFuelBurnPerTurn = 1;
        /// <summary>TUNABLE GUESS: turns required in Air layer near an Airfield/Orbital Bay to refuel.</summary>
        public int OrbitalRefuelTurns = 2;
        /// <summary>TUNABLE GUESS: turns the Space Station stays supplied before deorbit countdown begins.</summary>
        public int SpaceStationMaxSupply = 5;
        /// <summary>TUNABLE GUESS: countdown turns after supply runs out before Space Station crashes to surface.</summary>
        public int SpaceStationDeorbitCountdown = 3;
        /// <summary>TUNABLE GUESS: blast impact damage dealt to units underneath a crashing Space Station.</summary>
        public int SpaceStationCrashDamage = 12;

        // ---------------- Command Center Upgrade Costs (Tier 2..5) ----------------
        public int CcT2WoodCost = 80;
        public int CcT2StoneCost = 60;
        public int CcT2GoldCost = 10;
        public int CcT3WoodCost = 100;
        public int CcT3StoneCost = 110;
        public int CcT3GoldCost = 40;
        public int CcT4WoodCost = 120;
        public int CcT4StoneCost = 160;
        public int CcT4GoldCost = 80;
        public int CcT5WoodCost = 140;
        public int CcT5StoneCost = 220;
        public int CcT5GoldCost = 140;

        // ---------------- Map Size, Border Wall & Preload (Pass 1 Parts A5, C1, C2) ----------------
        /// <summary>TUNABLE GUESS: half-extent in hexes for Small fixed map (61x61 tiles).</summary>
        public int MapSmallHalfExtent = 30;
        /// <summary>TUNABLE GUESS: half-extent in hexes for Medium fixed map (101x101 tiles).</summary>
        public int MapMediumHalfExtent = 50;
        /// <summary>TUNABLE GUESS: half-extent in hexes for Large fixed map (151x151 tiles).</summary>
        public int MapLargeHalfExtent = 75;
        /// <summary>TUNABLE GUESS: world height in metres of the impassable map border wall.</summary>
        public float BorderWallHeightMetres = 90f;
        /// <summary>PROVISIONAL: chunk preload radius around camera focus (chunks of 10x10 hexes).</summary>
        public int ChunkPreloadRadius = 5;
        /// <summary>PROVISIONAL: extra hex margin beyond playable bounds rendered into seamless horizon fog (Part C2).</summary>
        public int HorizonFogMarginHexes = 24;
        /// <summary>TUNABLE GUESS: extra hex margin beyond viewport camera focus preloaded.</summary>
        public int PreloadHexMargin = 10;

        // ---------------- River Network & Bridges (Pass 1 Part A2) ----------------
        /// <summary>TUNABLE GUESS: minimum terrain elevation for high-altitude river headwaters.</summary>
        public int RiverSourceMinElevation = 6;
        /// <summary>TUNABLE GUESS: minimum hex spacing between river source springs.</summary>
        public int RiverSourceMinSpacing = 10;
        /// <summary>TUNABLE GUESS: upstream tributary flow count needed for a 2-hex-wide valley river.</summary>
        public int RiverWideFlowThreshold = 3;
        /// <summary>PROVISIONAL: accumulated discharge needed for a 3-hex-wide lower river / coastal estuary.</summary>
        public int RiverEstuaryFlowThreshold = 5;
        /// <summary>TUNABLE GUESS: minimum accumulated flow for a river hex to be navigable by naval craft.</summary>
        public int RiverNavalMinFlow = 2;
        /// <summary>TUNABLE GUESS: maximum flow allowed on natural shallow ford crossings.</summary>
        public int RiverFordMaxFlow = 2;
        /// <summary>TUNABLE GUESS: step interval along shallow rivers for placing natural crossable fords.</summary>
        public int RiverFordSpacing = 7;
        /// <summary>TUNABLE GUESS: Wood cost for Builder/Engineer to construct a 1-hex Bridge.</summary>
        public int BridgeWoodCost = 20;
        /// <summary>TUNABLE GUESS: Stone cost for Builder/Engineer to construct a 1-hex Bridge.</summary>
        public int BridgeStoneCost = 30;
        /// <summary>TUNABLE GUESS: Turns required to build a Bridge across a river or dry ravine.</summary>
        public int BridgeBuildTurns = 1;

        // ---------------- Jet Streams Directional Speed (Pass 1 Part D2 & D3) ----------------
        /// <summary>TUNABLE GUESS: aircraft speed multiplier when aligned directly downwind inside a jet stream.</summary>
        public float JetAlignedMultiplier = 2.0f;
        /// <summary>TUNABLE GUESS: hex speed penalty when flying perpendicular across a jet stream.</summary>
        public float JetPerpendicularPenalty = 0.5f;
        /// <summary>TUNABLE GUESS: hex speed penalty when flying directly against a jet stream.</summary>
        public float JetOpposedPenalty = 1.0f;
        /// <summary>TUNABLE GUESS: lateral displacement strength in metres when bending jet streams around cloud density.</summary>
        public float JetCloudBendStrength = 2.6f;

        // ---------------- Weather Fronts (Pass 1 Part E1-E3) ----------------
        /// <summary>TUNABLE GUESS: fixed semi-major radius of an oval weather front in hexes.</summary>
        public float WeatherFrontMajorRadiusHex = 6.5f;
        /// <summary>TUNABLE GUESS: fixed semi-minor radius of an oval weather front in hexes.</summary>
        public float WeatherFrontMinorRadiusHex = 4.5f;
        /// <summary>TUNABLE GUESS: downwind drift distance of each weather front per turn (hexes).</summary>
        public float WeatherFrontDriftHexesPerTurn = 2.0f;
        /// <summary>TUNABLE GUESS: standard lifespan in turns of a spawned weather front before dissipation.</summary>
        public int WeatherFrontDurationTurns = 5;
        /// <summary>TUNABLE GUESS: short violent lifespan in turns for Hail fronts.</summary>
        public int HailFrontDurationTurns = 2;
        /// <summary>TUNABLE GUESS: lightning damage dealt to exposed units in active Thunderstorm fronts.</summary>
        public int ThunderstormLightningDamage = 3;
        /// <summary>TUNABLE GUESS: per-turn probability a unit inside a Thunderstorm front takes a lightning strike.</summary>
        public float ThunderstormStrikeChance = 0.25f;
        /// <summary>TUNABLE GUESS: hail damage per turn to exposed infantry inside a Hail front.</summary>
        public int HailInfantryDamage = 2;
        /// <summary>TUNABLE GUESS: hail damage per turn to light vehicles inside a Hail front.</summary>
        public int HailLightVehicleDamage = 1;
        /// <summary>TUNABLE GUESS: hail damage per turn to aircraft inside a Hail front.</summary>
        public int HailAirDamage = 1;
        /// <summary>TUNABLE GUESS: heatwave HP damage per turn to infantry not adjacent to water or forest/shade.</summary>
        public int HeatwaveInfantryDamage = 1;
        /// <summary>TUNABLE GUESS: radius in hexes around active Volcano/Lava tiles where Ash Fall fronts can form.</summary>
        public int AshFallVolcanoRadius = 8;
        /// <summary>PROVISIONAL: minimum hex distance a natural disaster must spawn away from any live unit.</summary>
        public int DisasterMinUnitBufferHexes = 6;
        /// <summary>PROVISIONAL: minimum hex distance a natural disaster must spawn away from any base/building.</summary>
        public int DisasterMinBaseBufferHexes = 8;
        /// <summary>TUNABLE GUESS: range multiplier applied to snipers/artillery standing inside Fog fronts.</summary>
        public float FogLongRangeMultiplier = 0.55f;

        // ---------------- Pass 2 UI / Unit Control Timings (Part F) ----------------
        /// <summary>TUNABLE GUESS: screen pixel drag threshold before left-click becomes box-selection.</summary>
        public float BoxDragThresholdPx = 8f;
        /// <summary>TUNABLE GUESS: max seconds between clicks to trigger on-screen unit-type double-click selection.</summary>
        public float DoubleClickWindowSeconds = 0.35f;
        /// <summary>TUNABLE GUESS: camera jump smoothing rate when cycling walkthrough units or clicking minimap.</summary>
        public float CameraJumpSpeed = 8.5f;
        /// <summary>TUNABLE GUESS: world hit radius in metres when clicking or hovering persistent order markers.</summary>
        public float OrderMarkerHoverRadius = 0.95f;
    }
}
