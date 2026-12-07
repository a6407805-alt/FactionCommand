using System;
using System.Collections.Generic;
using UnityEngine;
using FactionCommand.Core;
using FactionCommand.Factions;
using FactionCommand.Turns;
using FactionCommand.Units;

namespace FactionCommand.World
{
    public enum MatchVictoryReason
    {
        None = 0,
        ObjectiveDominance = 1,
        RegicideHqDestroyed = 2,
        TotalAnnihilation = 3
    }

    public struct ReinforcementCatalogEntry
    {
        public string Id;
        public string DisplayName;
        public int CostRp;
        public UnitClass UnitClass;
        public UnitDomainLayer DomainLayer;
        public UnitFootprint Footprint;
        public bool CanTakeCover;
        public bool CanGoProne;
        public bool CanBurrow;
        public bool CanTransitLayers;
        public string Role;          // e.g. "Builder" (unarmed, builds base buildings)
        public bool Unarmed;
    }

    /// <summary>
    /// Tracks the complete Turn-Based Match Economy, Building Capture, Objective Victory Points (VP),
    /// Command HQ Regicide, and Reinforcement Deployment for FactionCommand!
    ///
    /// Rules:
    /// - Each team starts with 150 RP (+50 base RP/turn) and a fortified 20-HP Command HQ at their Start Hex.
    /// - Moving a friendly ground unit onto/adjacent to any 1-, 2-, or 3-hex map Building captures it,
    ///   stamping a glowing team control ring and generating +25..+150 RP every turn!
    /// - Holding Strategic Objective Beacons scores +3 VP/turn (Command Citadels also add +1 VP/turn).
    /// - 3 Ways to Win: (1) Reach Target VP (default 15), (2) Destroy enemy Command HQ (Regicide),
    ///   or (3) Total Annihilation of all enemy units.
    /// </summary>
    public class MatchEconomyAndVictorySystem : MonoBehaviour
    {
        public static MatchEconomyAndVictorySystem Instance { get; private set; }

        public const int DefaultTargetVp = 15;
        public const int StartingRp = 150;
        public const int BaseRpPerTurn = 50;
        public const int ObjectiveVpPerTurn = 3;

        public static readonly ReinforcementCatalogEntry[] Catalog =
        {
            new ReinforcementCatalogEntry { Id = "builder",   DisplayName = "BUILDER",         CostRp = 60,  UnitClass = UnitClass.Infantry,    DomainLayer = UnitDomainLayer.Ground,       Footprint = UnitFootprint.SingleHex, CanTakeCover = true, Role = "Builder", Unarmed = true },
            new ReinforcementCatalogEntry { Id = "riflemen",  DisplayName = "RIFLEMEN SQUAD",  CostRp = 100, UnitClass = UnitClass.Infantry,    DomainLayer = UnitDomainLayer.Ground,       Footprint = UnitFootprint.SingleHex, CanTakeCover = true,  CanGoProne = true },
            new ReinforcementCatalogEntry { Id = "walker",    DisplayName = "SIEGE WALKER",    CostRp = 180, UnitClass = UnitClass.Walker,      DomainLayer = UnitDomainLayer.Ground,       Footprint = UnitFootprint.SingleHex },
            new ReinforcementCatalogEntry { Id = "mole",      DisplayName = "TERMITE MOLE",    CostRp = 200, UnitClass = UnitClass.Underground, DomainLayer = UnitDomainLayer.Subterranean, Footprint = UnitFootprint.SingleHex, CanBurrow = true },
            new ReinforcementCatalogEntry { Id = "tank",      DisplayName = "HEAVY TANK",      CostRp = 220, UnitClass = UnitClass.Tank,        DomainLayer = UnitDomainLayer.Ground,       Footprint = UnitFootprint.DualHex2 },
            new ReinforcementCatalogEntry { Id = "gunship",   DisplayName = "GUNSHIP (AIR)",   CostRp = 240, UnitClass = UnitClass.Air,         DomainLayer = UnitDomainLayer.Air,          Footprint = UnitFootprint.SingleHex },
            new ReinforcementCatalogEntry { Id = "lifter",    DisplayName = "ORBITAL LIFTER",  CostRp = 260, UnitClass = UnitClass.Space,       DomainLayer = UnitDomainLayer.Ground,       Footprint = UnitFootprint.SingleHex, CanTransitLayers = true }
        };

        public int TargetVp { get; private set; } = DefaultTargetVp;
        public bool MatchEnded { get; private set; }
        public int WinningTeamId { get; private set; } = -1;
        public MatchVictoryReason VictoryReason { get; private set; } = MatchVictoryReason.None;
        public string VictorySummary { get; private set; } = "";

        public event Action OnEconomyOrScoreChanged;

        private readonly Dictionary<int, int> _teamVp = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _teamRp = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _teamLastIncome = new Dictionary<int, int>();
        private readonly Dictionary<int, TacticalUnitController> _teamHq = new Dictionary<int, TacticalUnitController>();
        private readonly Dictionary<Vector2Int, int> _capturedBuildings = new Dictionary<Vector2Int, int>(); // BuildingAnchorHex -> teamId
        private readonly Dictionary<Vector2Int, GameObject> _captureMarkers = new Dictionary<Vector2Int, GameObject>();

        private Transform _markersRoot;
        private Material _matTeam0Ring;
        private Material _matTeam1Ring;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void EnsureInitialized()
        {
            if (Instance == null) Instance = this;
            if (_markersRoot != null) return;
            _markersRoot = new GameObject("BuildingCaptureMarkers").transform;
            _markersRoot.SetParent(transform, false);
            _matTeam0Ring = FactionCommandPalette.CreateUrpLit("CaptureTeam0", FactionCommandPalette.TacticalTeal, 0.1f, 0.5f, FactionCommandPalette.TacticalTeal * 2.1f);
            _matTeam1Ring = FactionCommandPalette.CreateUrpLit("CaptureTeam1", FactionCommandPalette.SignalCrimson, 0.1f, 0.5f, FactionCommandPalette.SignalCrimson * 2.1f);
        }

        public void ResetForMatch(int targetVp = DefaultTargetVp)
        {
            EnsureInitialized();
            TargetVp = Mathf.Max(5, targetVp);
            MatchEnded = false;
            WinningTeamId = -1;
            VictoryReason = MatchVictoryReason.None;
            VictorySummary = "";

            _teamVp.Clear();
            _teamRp.Clear();
            _teamLastIncome.Clear();
            _teamHq.Clear();
            _capturedBuildings.Clear();

            foreach (GameObject go in _captureMarkers.Values)
                if (go != null) Destroy(go);
            _captureMarkers.Clear();

            for (int t = 0; t < 2; t++)
            {
                _teamVp[t] = 0;
                _teamRp[t] = StartingRp;
                _teamLastIncome[t] = BaseRpPerTurn;
            }
            OnEconomyOrScoreChanged?.Invoke();
        }

        public void RegisterTeamHq(int teamId, TacticalUnitController hqUnit)
        {
            if (hqUnit == null) return;
            _teamHq[teamId] = hqUnit;
            if (!_teamVp.ContainsKey(teamId)) _teamVp[teamId] = 0;
            if (!_teamRp.ContainsKey(teamId)) _teamRp[teamId] = StartingRp;
            if (!_teamLastIncome.ContainsKey(teamId)) _teamLastIncome[teamId] = BaseRpPerTurn;
            OnEconomyOrScoreChanged?.Invoke();
        }

        /// <summary>Adds RP (e.g. Workshop production from the base-building system).</summary>
        public void AddRp(int teamId, int amount)
        {
            if (amount == 0) return;
            _teamRp[teamId] = GetRp(teamId) + amount;
            OnEconomyOrScoreChanged?.Invoke();
        }

        /// <summary>Hex of a team's living Command HQ.</summary>
        public bool TryGetHqHex(int teamId, out Vector2Int hex)
        {
            if (_teamHq.TryGetValue(teamId, out TacticalUnitController hq) && hq != null && hq.CurrentWounds > 0) { hex = hq.AnchorHex; return true; }
            hex = default;
            return false;
        }

        public int GetVp(int teamId) => _teamVp.TryGetValue(teamId, out int v) ? v : 0;
        public int GetRp(int teamId) => _teamRp.TryGetValue(teamId, out int v) ? v : 0;
        public int GetLastIncome(int teamId) => _teamLastIncome.TryGetValue(teamId, out int v) ? v : BaseRpPerTurn;

        public int GetHqHp(int teamId, out int maxHp)
        {
            maxHp = 20;
            if (_teamHq.TryGetValue(teamId, out TacticalUnitController hq) && hq != null && hq.CurrentWounds > 0)
            {
                maxHp = hq.MaxWounds;
                return hq.CurrentWounds;
            }
            return 0;
        }

        public int CountControlledBuildings(int teamId)
        {
            int count = 0;
            foreach (int owner in _capturedBuildings.Values)
                if (owner == teamId) count++;
            return count;
        }

        public static int BuildingRpIncome(HexBuildingType type)
        {
            switch (type)
            {
                case HexBuildingType.HouseCottage:
                case HexBuildingType.HouseTownhouse:
                case HexBuildingType.HouseVilla:      return 20;
                case HexBuildingType.Watchtower:      return 25;
                case HexBuildingType.BunkerFort:      return 30;
                case HexBuildingType.FuelSilo:        return 50;
                case HexBuildingType.Barracks2Hex:    return 75;
                case HexBuildingType.FactoryHall2Hex: return 100;
                case HexBuildingType.CitadelHQ3Hex:   return 125;
                case HexBuildingType.PowerPlant3Hex:  return 150;
                default:                              return 0;
            }
        }

        public string DescribeBuildingOwnership(Vector2Int buildingAnchor)
        {
            if (!_capturedBuildings.TryGetValue(buildingAnchor, out int owner))
                return "NEUTRAL (MOVE ADJACENT TO CAPTURE)";
            return owner == InfiniteHexWorld.LocalTeamId ? "CONTROLLED BY YOU" : "CONTROLLED BY ENEMY";
        }

        /// <summary>
        /// Evaluated at the end of every Battle Round:
        /// 1. Captures buildings & objectives occupied/contested by ground units.
        /// 2. Grants RP income from base + controlled buildings, and VP from objectives + Citadels.
        /// 3. Checks all 3 victory conditions: Objective Dominance, HQ Regicide, Total Annihilation.
        /// </summary>
        public bool EvaluateEndOfTurn(InfiniteHexWorld world, int battleRound, out string turnScoreReport)
        {
            turnScoreReport = "";
            if (world == null || MatchEnded) return MatchEnded;
            EnsureInitialized();

            // 1. Check building captures around every living ground unit (distance <= 1 from any building hex)
            var buildingContest = new Dictionary<Vector2Int, HashSet<int>>();
            var objectiveContest = new Dictionary<Vector2Int, HashSet<int>>();

            for (int i = 0; i < world.Units.Count; i++)
            {
                TacticalUnitController u = world.Units[i];
                if (u == null || u.CurrentWounds <= 0) continue;
                if (u.Profile.domainLayer != UnitDomainLayer.Ground && u.Profile.domainLayer != UnitDomainLayer.Subterranean) continue;

                // Scan unit's hex + 6 immediate neighbors for Buildings & Strategic Objective Beacons
                for (int d = -1; d < 6; d++)
                {
                    Vector2Int check = d < 0 ? u.AnchorHex : u.AnchorHex + HexMath.AxialDirections[d];
                    HexTileData td = HexMath.SampleTile(world.ActiveSeed, world.ActivePreset, check.x, check.y);
                    if (td.HasBuilding && td.BuildingType != HexBuildingType.None)
                    {
                        if (!buildingContest.TryGetValue(td.BuildingAnchorHex, out HashSet<int> teams))
                        {
                            teams = new HashSet<int>();
                            buildingContest[td.BuildingAnchorHex] = teams;
                        }
                        teams.Add(u.TeamId);
                    }
                    if (td.HasObjective)
                    {
                        if (!objectiveContest.TryGetValue(check, out HashSet<int> teams))
                        {
                            teams = new HashSet<int>();
                            objectiveContest[check] = teams;
                        }
                        teams.Add(u.TeamId);
                    }
                }
            }

            int newlyCaptured = 0;
            foreach (KeyValuePair<Vector2Int, HashSet<int>> kvp in buildingContest)
            {
                if (kvp.Value.Count != 1) continue; // Contested — no change
                int teamId = 0;
                foreach (int t in kvp.Value) { teamId = t; break; }
                if (!_capturedBuildings.TryGetValue(kvp.Key, out int prev) || prev != teamId)
                {
                    _capturedBuildings[kvp.Key] = teamId;
                    UpdateCaptureMarker(world, kvp.Key, teamId);
                    newlyCaptured++;
                }
            }

            // Remove markers for buildings destroyed by artillery or natural disasters!
            var destroyedAnchors = new List<Vector2Int>();
            foreach (Vector2Int anchor in _capturedBuildings.Keys)
            {
                HexTileData td = HexMath.SampleTile(world.ActiveSeed, world.ActivePreset, anchor.x, anchor.y);
                if (!td.HasBuilding) destroyedAnchors.Add(anchor);
            }
            for (int i = 0; i < destroyedAnchors.Count; i++)
            {
                Vector2Int a = destroyedAnchors[i];
                _capturedBuildings.Remove(a);
                if (_captureMarkers.TryGetValue(a, out GameObject mk) && mk != null) Destroy(mk);
                _captureMarkers.Remove(a);
            }

            // 2. Tally per-turn RP income (base + controlled structures) & VP (uncontested Objectives + Citadels)
            var roundRp = new Dictionary<int, int> { [0] = BaseRpPerTurn, [1] = BaseRpPerTurn };
            var roundVp = new Dictionary<int, int> { [0] = 0, [1] = 0 };

            foreach (KeyValuePair<Vector2Int, int> kvp in _capturedBuildings)
            {
                HexTileData td = HexMath.SampleTile(world.ActiveSeed, world.ActivePreset, kvp.Key.x, kvp.Key.y);
                int rp = BuildingRpIncome(td.BuildingType);
                if (!roundRp.ContainsKey(kvp.Value)) roundRp[kvp.Value] = BaseRpPerTurn;
                roundRp[kvp.Value] += rp;
                if (td.BuildingType == HexBuildingType.CitadelHQ3Hex)
                {
                    if (!roundVp.ContainsKey(kvp.Value)) roundVp[kvp.Value] = 0;
                    roundVp[kvp.Value] += 1;
                }
            }

            foreach (KeyValuePair<Vector2Int, HashSet<int>> kvp in objectiveContest)
            {
                if (kvp.Value.Count != 1) continue;
                int teamId = 0;
                foreach (int t in kvp.Value) { teamId = t; break; }
                if (!roundVp.ContainsKey(teamId)) roundVp[teamId] = 0;
                roundVp[teamId] += ObjectiveVpPerTurn;
            }

            foreach (int t in new[] { 0, 1 })
            {
                _teamRp[t] = GetRp(t) + roundRp[t];
                _teamLastIncome[t] = roundRp[t];
                _teamVp[t] = GetVp(t) + roundVp[t];
            }

            int localTeam = InfiniteHexWorld.LocalTeamId;
            string capNote = newlyCaptured > 0 ? $" · {newlyCaptured} BUILDING(S) CAPTURED!" : "";
            turnScoreReport = $"ECONOMY: +{roundRp[localTeam]} RP (TOTAL {GetRp(localTeam)} RP) · +{roundVp[localTeam]} VP ({GetVp(localTeam)}/{TargetVp} VP){capNote}";

            // 3. Evaluate all 3 Victory Conditions!
            // 3a. Regicide: Command HQ Destroyed
            if (_teamHq.Count >= 2)
            {
                int localHq = GetHqHp(localTeam, out _);
                int enemyTeam = localTeam == 0 ? 1 : 0;
                int enemyHq = GetHqHp(enemyTeam, out _);
                if (enemyHq <= 0 && localHq > 0)
                {
                    DeclareVictory(localTeam, MatchVictoryReason.RegicideHqDestroyed,
                        $"VICTORY BY REGICIDE — ENEMY COMMAND HQ DESTROYED ON TURN {battleRound}!");
                    return true;
                }
                if (localHq <= 0 && enemyHq > 0)
                {
                    DeclareVictory(enemyTeam, MatchVictoryReason.RegicideHqDestroyed,
                        $"DEFEAT — YOUR COMMAND HQ WAS DESTROYED ON TURN {battleRound}.");
                    return true;
                }
                if (localHq <= 0 && enemyHq <= 0)
                {
                    DeclareVictory(-1, MatchVictoryReason.RegicideHqDestroyed,
                        $"MUTUAL REGICIDE — BOTH COMMAND HQs DESTROYED ON TURN {battleRound}!");
                    return true;
                }
            }

            // 3b. Objective Dominance: First to Target VP
            int vp0 = GetVp(0), vp1 = GetVp(1);
            if (vp0 >= TargetVp || vp1 >= TargetVp)
            {
                int winTeam = vp0 == vp1 ? -1 : (vp0 > vp1 ? 0 : 1);
                string msg = winTeam == localTeam
                    ? $"VICTORY BY OBJECTIVE DOMINANCE ({GetVp(localTeam)}/{TargetVp} VP ON TURN {battleRound})!"
                    : (winTeam < 0
                        ? $"DRAW — BOTH COMMANDERS REACHED {TargetVp} VP!"
                        : $"DEFEAT — ENEMY REACHED {TargetVp} VP ON TURN {battleRound}.");
                DeclareVictory(winTeam, MatchVictoryReason.ObjectiveDominance, msg);
                return true;
            }

            // 3c. Total Annihilation fallback
            var teamsAlive = new HashSet<int>();
            for (int i = 0; i < world.Units.Count; i++)
                if (world.Units[i] != null && world.Units[i].CurrentWounds > 0)
                    teamsAlive.Add(world.Units[i].TeamId);

            if (teamsAlive.Count <= 1 && world.Units.Count > 0)
            {
                int winTeam = -1;
                foreach (int t in teamsAlive) { winTeam = t; break; }
                string msg = winTeam == localTeam
                    ? $"TOTAL ANNIHILATION VICTORY ON TURN {battleRound}!"
                    : (winTeam < 0 ? "MUTUAL ANNIHILATION — NO SURVIVORS." : $"DEFEAT — YOUR FORCE WAS ANNIHILATED ON TURN {battleRound}.");
                DeclareVictory(winTeam, MatchVictoryReason.TotalAnnihilation, msg);
                return true;
            }

            OnEconomyOrScoreChanged?.Invoke();
            return false;
        }

        /// <summary>
        /// Produces any unit from the full 62-unit RosterCatalogRules, strictly gated by its required
        /// production building (Barracks, Vehicle Factory, Airfield, Shipyard, Orbital Bay, Logistics Bay, Support Bay),
        /// RP + resource costs, and House-driven Population Cap!
        /// </summary>
        public bool TryProduceUnit(InfiniteHexWorld world, int teamId, string rosterId, out string feedback)
        {
            feedback = "";
            if (world == null || MatchEnded) { feedback = "Match is not active."; return false; }
            RosterUnitSpec spec = RosterCatalogRules.GetById(rosterId);
            if (spec == null) { feedback = $"Unknown roster unit '{rosterId}'."; return false; }

            BaseBuildingSystem bases = world.Bases ?? BaseBuildingSystem.Instance;
            if (bases == null) { feedback = "Base building system unavailable."; return false; }

            if (!bases.HasCompletedBuilding(teamId, spec.producerBuilding, out Vector2Int spawnOrigin))
            {
                BaseBuildingSpec bSpec = BaseBuildingRules.Spec(spec.producerBuilding);
                feedback = $"REQUIRES COMPLETED {(bSpec != null ? bSpec.label : spec.producerBuilding.ToString().ToUpperInvariant())} TO PRODUCE {spec.displayName}!";
                return false;
            }

            PopCapSnapshot popSnap = bases.GetPopSnapshot(teamId, world.Units);
            if (!PopulationCapRules.CanAddUnit(popSnap, spec.roleTag, spec.popCost, out string popReason))
            {
                feedback = popReason;
                return false;
            }

            int rp = GetRp(teamId);
            if (rp < spec.costRp)
            {
                feedback = $"NEED {spec.costRp} RP FOR {spec.displayName} (HAVE {rp} RP).";
                return false;
            }
            ResourceStock stock = bases.GetStock(teamId);
            if (!stock.CanAfford(spec.woodCost, spec.stoneCost, spec.goldCost))
            {
                feedback = $"NEED {spec.woodCost}W {spec.stoneCost}S {spec.goldCost}G FOR {spec.displayName} (HAVE {stock}).";
                return false;
            }

            string side = teamId % 2 == 0 ? "Vanguard" : "Obsidian";
            UnitProfile profile = UnitProfile.FromRosterSpec(spec, $"prod-{Time.frameCount}", side);
            TacticalUnitController spawned = world.SpawnReinforcementUnit(profile, teamId, spawnOrigin, teamId % 2 == 0 ? 0 : 3);
            if (spawned == null)
            {
                feedback = $"NO OPEN HEX NEAR {spec.producerBuilding} ({spawnOrigin.x},{spawnOrigin.y}) TO DEPLOY {spec.displayName}!";
                return false;
            }

            _teamRp[teamId] = rp - spec.costRp;
            bases.TrySpendResources(teamId, spec.woodCost, spec.stoneCost, spec.goldCost);
            OnEconomyOrScoreChanged?.Invoke();
            feedback = $"PRODUCED {spec.displayName} AT ({spawned.AnchorHex.x},{spawned.AnchorHex.y}) (-{spec.costRp} RP · POP {popSnap.totalUsed + spec.popCost}/{popSnap.effectiveTotalCap})!";
            return true;
        }

        /// <summary>Spends Reinforcement Points to deploy a fresh unit at the team's Command HQ or a controlled Building!</summary>
        public bool TryDeployReinforcement(InfiniteHexWorld world, int teamId, int catalogIndex, out string feedback)
        {
            feedback = "";
            if (world == null || MatchEnded) { feedback = "Match is not active."; return false; }
            if (catalogIndex < 0 || catalogIndex >= Catalog.Length) { feedback = "Invalid unit catalog entry."; return false; }

            ReinforcementCatalogEntry entry = Catalog[catalogIndex];
            int rp = GetRp(teamId);
            if (rp < entry.CostRp)
            {
                feedback = $"NEED {entry.CostRp} RP TO DEPLOY {entry.DisplayName} (HAVE {rp} RP) — CAPTURE FACTORIES/SILOS/POWER PLANTS!";
                return false;
            }

            // Find valid deployment anchor: a player-built Barracks first, then a controlled map building, then the Command HQ.
            Vector2Int spawnOrigin = Vector2Int.zero;
            bool foundAnchor = false;
            if (BaseBuildingSystem.Instance != null && BaseBuildingSystem.Instance.TryGetBarracks(teamId, out Vector2Int barracksHex))
            {
                spawnOrigin = barracksHex;
                foundAnchor = true;
            }
            if (!foundAnchor)
            foreach (KeyValuePair<Vector2Int, int> kvp in _capturedBuildings)
            {
                if (kvp.Value == teamId)
                {
                    spawnOrigin = kvp.Key;
                    foundAnchor = true;
                    break;
                }
            }
            if (!foundAnchor && _teamHq.TryGetValue(teamId, out TacticalUnitController hq) && hq != null)
            {
                spawnOrigin = hq.AnchorHex;
                foundAnchor = true;
            }
            if (!foundAnchor)
            {
                feedback = "NO CONTROLLED COMMAND HQ OR BUILDING AVAILABLE FOR REINFORCEMENT DEPLOYMENT!";
                return false;
            }

            string side = teamId % 2 == 0 ? "Vanguard" : "Obsidian";
            var profile = new UnitProfile
            {
                id = $"reinf-{entry.Id}-{Time.frameCount}",
                name = $"{side} {entry.DisplayName}",
                role = string.IsNullOrEmpty(entry.Role) ? "Battleline" : entry.Role,
                unitClass = entry.UnitClass,
                domainLayer = entry.DomainLayer,
                footprint = entry.Footprint,
                canTakeCover = entry.CanTakeCover,
                canGoProne = entry.CanGoProne,
                canFireWeapon = !entry.Unarmed,
                canBurrow = entry.CanBurrow,
                canTransitLayers = entry.CanTransitLayers
            };

            TacticalUnitController spawned = world.SpawnReinforcementUnit(profile, teamId, spawnOrigin, teamId % 2 == 0 ? 0 : 3);
            if (spawned == null)
            {
                feedback = $"NO OPEN HEX NEAR ({spawnOrigin.x},{spawnOrigin.y}) TO DEPLOY {entry.DisplayName}!";
                return false;
            }

            _teamRp[teamId] = rp - entry.CostRp;
            OnEconomyOrScoreChanged?.Invoke();
            feedback = $"REINFORCEMENT DEPLOYED: {entry.DisplayName} AT ({spawned.AnchorHex.x},{spawned.AnchorHex.y}) (-{entry.CostRp} RP · {_teamRp[teamId]} RP LEFT)!";
            return true;
        }

        public string BuildScoreboardSummary(int localTeamId)
        {
            int enemyTeam = localTeamId == 0 ? 1 : 0;
            int myHq = GetHqHp(localTeamId, out int myHqMax);
            int enHq = GetHqHp(enemyTeam, out int enHqMax);
            string rulesTag = GameSettings.CombatRulesMode == 1 ? "2-ROLL DICE" : "DETERMINISTIC";
            int bldCount = CountControlledBuildings(localTeamId);
            string popStr = "";
            if (BaseBuildingSystem.Instance != null && InfiniteHexWorld.Instance != null)
            {
                PopCapSnapshot ps = BaseBuildingSystem.Instance.GetPopSnapshot(localTeamId, InfiniteHexWorld.Instance.Units);
                popStr = $"   |   POP {ps.totalUsed}/{ps.effectiveTotalCap} (C:{ps.combatSupportUsed}/{ps.combatSupportMax} L:{ps.logisticsEngUsed}/{ps.logisticsEngMax} B:{ps.buildersUsed}/{ps.buildersMax})";
            }
            return $"VP: YOU {GetVp(localTeamId)}/{TargetVp} · ENEMY {GetVp(enemyTeam)}/{TargetVp}   |   HQ: {myHq}/{myHqMax} vs {enHq}/{enHqMax}   |   RP: {GetRp(localTeamId)} (+{GetLastIncome(localTeamId)}/T · {bldCount} BLD){popStr}   |   COMBAT: {rulesTag}";
        }

        private void DeclareVictory(int winTeam, MatchVictoryReason reason, string summary)
        {
            MatchEnded = true;
            WinningTeamId = winTeam;
            VictoryReason = reason;
            VictorySummary = summary;
            OnEconomyOrScoreChanged?.Invoke();
        }

        private void UpdateCaptureMarker(InfiniteHexWorld world, Vector2Int anchorHex, int teamId)
        {
            if (_captureMarkers.TryGetValue(anchorHex, out GameObject existing) && existing != null)
                Destroy(existing);

            HexTileData td = HexMath.SampleTile(world.ActiveSeed, world.ActivePreset, anchorHex.x, anchorHex.y);
            Vector3 wp = HexMath.HexToWorld(anchorHex.x, anchorHex.y, td.TopY + 0.08f);
            float radius = td.BuildingFootprintSize == 3 ? 1.65f : (td.BuildingFootprintSize == 2 ? 1.25f : 0.88f);
            Material mat = teamId == InfiniteHexWorld.LocalTeamId ? _matTeam0Ring : _matTeam1Ring;

            var marker = new GameObject($"CaptureRing_{anchorHex.x}_{anchorHex.y}");
            marker.transform.SetParent(_markersRoot, false);
            marker.transform.position = wp;

            for (int i = 0; i < 6; i++)
            {
                float a = (60f * i) * Mathf.Deg2Rad;
                GameObject edge = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(edge.GetComponent<Collider>());
                edge.transform.SetParent(marker.transform, false);
                edge.transform.localPosition = new Vector3(Mathf.Cos(a) * radius, 0.04f, Mathf.Sin(a) * radius);
                edge.transform.localRotation = Quaternion.Euler(0f, -60f * i, 0f);
                edge.transform.localScale = new Vector3(0.08f, 0.06f, radius * 1.05f);
                MeshRenderer mr = edge.GetComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            _captureMarkers[anchorHex] = marker;
        }
    }
}
