using System.Collections.Generic;
using UnityEngine;
using FactionCommand.Core;
using FactionCommand.Turns;
using FactionCommand.Units;

namespace FactionCommand.World
{
    /// <summary>
    /// RTS-style base building on the war table: Builders place Lumber Camps, Quarries, Gold Mines, Workshops,
    /// Outposts and Barracks on hexes; each costs wood/stone/gold and finishes after a few turns; finished buildings
    /// claim territory and work the resource tiles around them for income every turn.
    /// Rules live in <see cref="BaseBuildingRules"/> (pure, tested); this class holds the live state and visuals.
    /// Building visuals here are simple placeholder blocks: swap in real models via <see cref="BuildingModelOverride"/>.
    /// </summary>
    public class BaseBuildingSystem : MonoBehaviour
    {
        public static BaseBuildingSystem Instance { get; private set; }

        /// <summary>
        /// Optional hook for real 3D models (e.g. Antigravity's Blender pieces): return a GameObject for the building
        /// (parented and positioned by this system), or null to keep the placeholder. Called again when construction finishes.
        /// </summary>
        public static System.Func<BaseBuildingType, int, bool, GameObject> BuildingModelOverride;

        public IReadOnlyList<PlacedBuilding> Buildings => _buildings;
        public IReadOnlyDictionary<HexKey, int> Territory => _territory;
        public event System.Action OnBasesChanged;

        private readonly List<PlacedBuilding> _buildings = new List<PlacedBuilding>();
        private readonly Dictionary<int, ResourceStock> _stock = new Dictionary<int, ResourceStock>();
        private readonly Dictionary<int, ResourceIncome> _lastIncome = new Dictionary<int, ResourceIncome>();
        private readonly Dictionary<int, CommandCenterState> _commandCenters = new Dictionary<int, CommandCenterState>();
        private readonly Dictionary<HexKey, RoadTileRecord> _roads = new Dictionary<HexKey, RoadTileRecord>();
        private Dictionary<HexKey, int> _territory = new Dictionary<HexKey, int>();
        private readonly Dictionary<HexKey, GameObject> _visuals = new Dictionary<HexKey, GameObject>();
        private readonly Dictionary<int, GameObject> _territoryMeshes = new Dictionary<int, GameObject>();

        private InfiniteHexWorld _world;
        private Transform _root;
        private Material _matScaffold, _matWood, _matStone, _matGold, _matWorkshop, _matOutpost, _matBarracks, _matTeam0, _matTeam1, _matTerr0, _matTerr1;

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        public void Bind(InfiniteHexWorld world)
        {
            _world = world;
            EnsureMaterials();
        }

        private void EnsureMaterials()
        {
            if (_root != null) return;
            _root = new GameObject("PlayerBuiltBases").transform;
            _root.SetParent(transform, false);
            _matScaffold = FactionCommandPalette.CreateUrpLit("BaseScaffold", FactionCommandPalette.PanelRaised, 0.2f, 0.3f);
            _matWood     = FactionCommandPalette.CreateUrpLit("BaseLumber",   FactionCommandPalette.BrassGold * 0.6f, 0.0f, 0.2f);
            _matStone    = FactionCommandPalette.CreateUrpLit("BaseQuarry",   FactionCommandPalette.MutedAsh, 0.1f, 0.25f);
            _matGold     = FactionCommandPalette.CreateUrpLit("BaseGoldMine", FactionCommandPalette.BrassBright, 0.8f, 0.6f, FactionCommandPalette.BrassGold * 0.6f);
            _matWorkshop = FactionCommandPalette.CreateUrpLit("BaseWorkshop", FactionCommandPalette.CommandSteel, 0.5f, 0.4f);
            _matOutpost  = FactionCommandPalette.CreateUrpLit("BaseOutpost",  FactionCommandPalette.IvoryLight, 0.1f, 0.3f);
            _matBarracks = FactionCommandPalette.CreateUrpLit("BaseBarracks", FactionCommandPalette.WarboardSlate, 0.3f, 0.35f);
            _matTeam0    = FactionCommandPalette.CreateUrpLit("BaseTeam0", FactionCommandPalette.TacticalTeal, 0.1f, 0.5f, FactionCommandPalette.TacticalTeal * 1.6f);
            _matTeam1    = FactionCommandPalette.CreateUrpLit("BaseTeam1", FactionCommandPalette.SignalCrimson, 0.1f, 0.5f, FactionCommandPalette.SignalCrimson * 1.6f);
            _matTerr0    = FactionCommandPalette.CreateUrpLit("TerritoryTeam0", FactionCommandPalette.TacticalTeal, 0f, 0.2f, FactionCommandPalette.TacticalTeal * 0.9f);
            _matTerr1    = FactionCommandPalette.CreateUrpLit("TerritoryTeam1", FactionCommandPalette.SignalCrimson, 0f, 0.2f, FactionCommandPalette.SignalCrimson * 0.9f);
        }

        // ------------------------------------------------------------------ match lifecycle
        public void ResetForMatch()
        {
            EnsureMaterials();
            _buildings.Clear();
            _stock.Clear();
            _lastIncome.Clear();
            _commandCenters.Clear();
            _roads.Clear();
            _territory = new Dictionary<HexKey, int>();
            foreach (GameObject go in _visuals.Values) if (go != null) Destroy(go);
            _visuals.Clear();
            foreach (GameObject go in _territoryMeshes.Values) if (go != null) Destroy(go);
            _territoryMeshes.Clear();
            OnBasesChanged?.Invoke();
        }

        public ResourceStock GetStock(int teamId)
        {
            if (!_stock.TryGetValue(teamId, out ResourceStock s)) { s = BaseBuildingRules.StartingStock; _stock[teamId] = s; }
            return s;
        }

        public bool TrySpendResources(int teamId, int wood, int stone, int gold)
        {
            ResourceStock s = GetStock(teamId);
            if (!s.CanAfford(wood, stone, gold)) return false;
            _stock[teamId] = s.Minus(wood, stone, gold);
            OnBasesChanged?.Invoke();
            return true;
        }

        public void RegisterCommandCenter(int teamId, Vector2Int hex)
        {
            _commandCenters[teamId] = new CommandCenterState { teamId = teamId, hex = TurnUnitAdapter.ToKey(hex), tier = 1 };
            OnBasesChanged?.Invoke();
        }

        public CommandCenterState GetCommandCenter(int teamId)
            => _commandCenters.TryGetValue(teamId, out CommandCenterState cc) ? cc : null;

        public bool TryUpgradeCommandCenter(int teamId, out string feedback)
        {
            CommandCenterState cc = GetCommandCenter(teamId);
            if (cc == null) { feedback = "No Command Center registered."; return false; }
            ResourceStock stock = GetStock(teamId);
            if (!cc.TryUpgrade(ref stock, FactionCommandBalanceConfig.Active, out feedback)) return false;
            _stock[teamId] = stock;
            OnBasesChanged?.Invoke();
            return true;
        }

        public bool SetCommandCenterCornerTurret(int teamId, int cornerIndex, UnitTargetClass targetClass, out string feedback)
        {
            CommandCenterState cc = GetCommandCenter(teamId);
            if (cc == null) { feedback = "No Command Center registered."; return false; }
            cc.SetCornerTurret(cornerIndex, targetClass);
            feedback = $"Command Center Corner {((cornerIndex % 4) + 4) % 4 + 1} set to ANTI-{targetClass.ToString().ToUpperInvariant()} (T{cc.tier}).";
            OnBasesChanged?.Invoke();
            return true;
        }

        public int GetPopCap(int teamId) => PopulationCapRules.ComputeEffectiveTotalCap(teamId, _buildings, FactionCommandBalanceConfig.Active);

        public PopCapSnapshot GetPopSnapshot(int teamId, IReadOnlyList<TacticalUnitController> units)
        {
            var list = new List<(UnitRoleTag, int, bool)>();
            if (units != null)
            {
                for (int i = 0; i < units.Count; i++)
                {
                    TacticalUnitController u = units[i];
                    if (u == null || u.TeamId != teamId || u.Profile == null) continue;
                    bool isHq = string.Equals(u.Profile.role, "HQ", System.StringComparison.OrdinalIgnoreCase);
                    list.Add(((UnitRoleTag)u.Profile.roleTag, u.Profile.popCost, isHq));
                }
            }
            return PopulationCapRules.BuildSnapshot(teamId, list, _buildings, FactionCommandBalanceConfig.Active);
        }

        public int GetCurrentPop(int teamId, IReadOnlyList<TacticalUnitController> units)
            => GetPopSnapshot(teamId, units).totalUsed;

        // ------------------------------------------------------------------ Road Network API
        public RoadTileRecord RoadAt(Vector2Int hex)
            => _roads.TryGetValue(TurnUnitAdapter.ToKey(hex), out RoadTileRecord r) ? r : null;

        public bool HasEnemyRoadNear(int teamId, Vector2Int hex, out Vector2Int foundHex)
        {
            var check = new List<Vector2Int> { hex };
            for (int d = 0; d < 6; d++) check.Add(hex + HexMath.AxialDirections[d]);
            foreach (Vector2Int h in check)
            {
                RoadTileRecord r = RoadAt(h);
                if (r != null && r.Complete && r.tier != RoadTier.None && r.tier != RoadTier.Damaged && r.ownerTeamId != teamId)
                { foundHex = h; return true; }
            }
            foundHex = default;
            return false;
        }

        public bool CanLayRoad(int teamId, Vector2Int site, Vector2Int unitHex, bool isRoadLayer, bool isBuilder, bool hasRoadPerk,
            out RoadTier targetTier, out int stoneCost, out int buildTurns, out string why)
        {
            return RoadNetworkRules.CanLayRoad(
                teamId, TurnUnitAdapter.ToKey(site), TurnUnitAdapter.ToKey(unitHex),
                isRoadLayer, isBuilder, hasRoadPerk, GetStock(teamId), IsBuildableTerrain(site),
                RoadAt(site), FactionCommandBalanceConfig.Active,
                out targetTier, out stoneCost, out buildTurns, out why);
        }

        public bool StartLayRoad(int teamId, Vector2Int site, bool isRoadLayer, bool isBuilder, bool hasRoadPerk, out string feedback)
        {
            if (!CanLayRoad(teamId, site, site, isRoadLayer, isBuilder, hasRoadPerk, out RoadTier targetTier, out int stoneCost, out int turns, out string why))
            {
                feedback = $"ROAD WORK FAILED at ({site.x}, {site.y}): {why}";
                return false;
            }
            TrySpendResources(teamId, 0, stoneCost, 0);
            HexKey k = TurnUnitAdapter.ToKey(site);
            if (!_roads.TryGetValue(k, out RoadTileRecord rec) || rec == null)
            {
                rec = new RoadTileRecord { hex = k, ownerTeamId = teamId, tier = RoadTier.None };
                _roads[k] = rec;
            }
            rec.ownerTeamId = teamId;
            rec.targetTier = targetTier;
            rec.turnsLeft = turns;

            if (turns <= 0)
            {
                rec.tier = targetTier;
                rec.maxHp = targetTier == RoadTier.PavedHighway ? FactionCommandBalanceConfig.Active.RoadT2MaxHp : FactionCommandBalanceConfig.Active.RoadT1MaxHp;
                rec.hp = rec.maxHp;
                StampAndRebuildRoadHex(site, (int)rec.tier);
            }
            OnBasesChanged?.Invoke();
            feedback = turns <= 1
                ? $"ROAD ({targetTier}) READY in 1 turn at ({site.x}, {site.y}) (-{stoneCost} Stone)."
                : $"ROAD CONSTRUCTION STARTED at ({site.x}, {site.y}) — {turns} turns (-{stoneCost} Stone).";
            return true;
        }

        public bool DamageRoadAt(Vector2Int hex, int damage, out string feedback)
        {
            feedback = "";
            RoadTileRecord r = RoadAt(hex);
            if (r == null || r.tier == RoadTier.None) return false;
            if (!RoadNetworkRules.DamageRoad(r, damage, FactionCommandBalanceConfig.Active)) return false;
            StampAndRebuildRoadHex(hex, (int)r.tier);
            if (r.tier == RoadTier.None) _roads.Remove(TurnUnitAdapter.ToKey(hex));
            feedback = r.tier == RoadTier.Damaged
                ? $"SUPPLY ROAD RAIDED at ({hex.x}, {hex.y}) — surface damaged!"
                : $"SUPPLY ROAD DESTROYED at ({hex.x}, {hex.y})!";
            OnBasesChanged?.Invoke();
            return true;
        }

        private void StampAndRebuildRoadHex(Vector2Int hex, int roadTier)
        {
            HexMath.StampRoad(hex, roadTier);
            if (_world == null) return;
            var chunks = new HashSet<Vector2Int>
            {
                new Vector2Int(HexMath.FloorDiv(hex.x, HexMath.ChunkSize), HexMath.FloorDiv(hex.y, HexMath.ChunkSize))
            };
            for (int d = 0; d < 6; d++)
            {
                Vector2Int nb = hex + HexMath.AxialDirections[d];
                chunks.Add(new Vector2Int(HexMath.FloorDiv(nb.x, HexMath.ChunkSize), HexMath.FloorDiv(nb.y, HexMath.ChunkSize)));
            }
            _world.RebuildChunksAndUnits(chunks);
        }

        public bool HasCompletedBuilding(int teamId, BaseBuildingType type, out Vector2Int hex)
        {
            foreach (PlacedBuilding b in _buildings)
                if (b.teamId == teamId && b.type == type && b.Complete) { hex = TurnUnitAdapter.ToHex(b.hex); return true; }
            hex = default;
            return false;
        }

        public bool HasRefuelFacilityNear(int teamId, Vector2Int hex, int radius = 2)
        {
            HexKey k = TurnUnitAdapter.ToKey(hex);
            foreach (PlacedBuilding b in _buildings)
            {
                if (b.teamId != teamId || !b.Complete) continue;
                if (b.type != BaseBuildingType.Airfield && b.type != BaseBuildingType.OrbitalBay) continue;
                if (HexKey.Distance(b.hex, k) <= radius) return true;
            }
            return false;
        }

        public ResourceIncome GetLastIncome(int teamId) => _lastIncome.TryGetValue(teamId, out ResourceIncome i) ? i : default;

        // ------------------------------------------------------------------ tiles
        public ResourceKind ResourceAt(Vector2Int hex)
        {
            if (_world == null) return ResourceKind.None;
            HexTileData t = HexMath.SampleTile(_world.ActiveSeed, _world.ActivePreset, hex.x, hex.y);
            return BaseBuildingRules.ResourceForTerrain((int)t.Biome, t.HasForest, HexMath.GoldRoll(_world.ActiveSeed, hex.x, hex.y));
        }

        public bool IsBuildableTerrain(Vector2Int hex)
        {
            if (_world == null) return false;
            if (HexMath.ActiveMapBounds.enabled && !HexMath.ActiveMapBounds.ContainsHex(hex.x, hex.y)) return false;
            HexTileData t = HexMath.SampleTile(_world.ActiveSeed, _world.ActivePreset, hex.x, hex.y);
            if (!BiomeRules.GetSpec((int)t.Biome).isBuildable || t.IsLavaHazard || t.IsImpassableForGround) return false;
            if (t.HasBuilding) return false; // map ruins / districts stay as they are
            return true;
        }

        public bool IsBridgeSite(Vector2Int hex)
        {
            if (_world == null) return false;
            if (HexMath.ActiveMapBounds.enabled && !HexMath.ActiveMapBounds.ContainsHex(hex.x, hex.y)) return false;
            HexTileData t = HexMath.SampleTile(_world.ActiveSeed, _world.ActivePreset, hex.x, hex.y);
            return BiomeRules.IsBridgeableSite((int)t.Biome) && !t.HasBridge;
        }

        public static string ResourceLabel(ResourceKind k)
        {
            switch (k)
            {
                case ResourceKind.Wood: return "WOOD";
                case ResourceKind.Stone: return "STONE";
                case ResourceKind.Gold: return "GOLD VEIN";
                case ResourceKind.Production: return "PRODUCTION";
                default: return "NONE";
            }
        }

        public int OwnerOf(Vector2Int hex) => _territory.TryGetValue(TurnUnitAdapter.ToKey(hex), out int t) ? t : -1;

        public PlacedBuilding BuildingAt(Vector2Int hex)
        {
            HexKey k = TurnUnitAdapter.ToKey(hex);
            foreach (PlacedBuilding b in _buildings) if (b.hex == k) return b;
            return null;
        }

        // ------------------------------------------------------------------ placement
        public bool CanPlace(int teamId, BaseBuildingType type, Vector2Int site, Vector2Int builderHex, out string why)
            => CanPlace(teamId, type, site, builderHex, isCombatEngineer: true, out why);

        public bool CanPlace(int teamId, BaseBuildingType type, Vector2Int site, Vector2Int builderHex, bool isCombatEngineer, out string why)
        {
            return BaseBuildingRules.CanPlace(teamId, type, TurnUnitAdapter.ToKey(site), TurnUnitAdapter.ToKey(builderHex), GetStock(teamId),
                IsBuildableTerrain(site), ResourceAt(site), _buildings, _territory, isCombatEngineer, IsBridgeSite(site), out why);
        }

        public bool StartConstruction(int teamId, BaseBuildingType type, Vector2Int site, out string feedback)
            => StartConstruction(teamId, type, site, isCombatEngineer: true, hasFasterBuildPerk: false, out feedback);

        /// <summary>
        /// Starts construction (called on every machine when a Build order resolves). Supports in-place upgrades
        /// for 4-tier Houses and turrets, plus Rank-3 faster-build perks.
        /// </summary>
        public bool StartConstruction(int teamId, BaseBuildingType type, Vector2Int site, bool isCombatEngineer, bool hasFasterBuildPerk, out string feedback)
        {
            BaseBuildingSpec spec = BaseBuildingRules.Spec(type);
            if (spec == null) { feedback = "Unknown building."; return false; }
            if (!CanPlace(teamId, type, site, site, isCombatEngineer, out string why))
            {
                feedback = $"{spec.label} NOT STARTED at ({site.x}, {site.y}): {why}";
                return false;
            }

            _stock[teamId] = GetStock(teamId).Minus(spec);
            HexKey siteKey = TurnUnitAdapter.ToKey(site);
            if (spec.upgradesFrom != BaseBuildingType.None)
                _buildings.RemoveAll(existing => existing.hex == siteKey && existing.teamId == teamId);

            int turns = Mathf.Max(1, spec.buildTurns - (hasFasterBuildPerk ? 1 : 0));
            var b = new PlacedBuilding { teamId = teamId, type = type, hex = siteKey, turnsLeft = turns };
            _buildings.Add(b);

            // Clear the hex (trees, rocks, cover) so the building has a pad.
            HexMath.StampClearedProps(site);
            _world?.RebuildChunksAndUnits(new HashSet<Vector2Int>
            {
                new Vector2Int(HexMath.FloorDiv(site.x, HexMath.ChunkSize), HexMath.FloorDiv(site.y, HexMath.ChunkSize))
            });

            RebuildVisual(b);
            OnBasesChanged?.Invoke();
            feedback = $"CONSTRUCTION STARTED: {spec.label} at ({site.x}, {site.y}) — ready in {turns} turn(s).";
            return true;
        }

        /// <summary>A finished Barracks for this team to deploy reinforcements at (null if none).</summary>
        public bool TryGetBarracks(int teamId, out Vector2Int hex)
        {
            foreach (PlacedBuilding b in _buildings)
                if (b.teamId == teamId && b.type == BaseBuildingType.Barracks && b.Complete) { hex = TurnUnitAdapter.ToHex(b.hex); return true; }
            hex = default;
            return false;
        }

        // ------------------------------------------------------------------ end of turn
        /// <summary>
        /// Called once per turn on every machine, after the turn's results have played: finishes construction,
        /// recomputes territory and pays income (production goes into the RP pool). Returns a report for the local team.
        /// </summary>
        public string EndOfTurn(MatchEconomyAndVictorySystem economy, int localTeamId)
        {
            List<PlacedBuilding> finished = BaseBuildingRules.AdvanceConstruction(_buildings);
            foreach (PlacedBuilding b in finished)
            {
                if (b.type == BaseBuildingType.Bridge)
                {
                    Vector2Int bh = TurnUnitAdapter.ToHex(b.hex);
                    HexMath.StampBridge(bh, true);
                    _world?.RebuildChunksAndUnits(new HashSet<Vector2Int>
                    {
                        new Vector2Int(HexMath.FloorDiv(bh.x, HexMath.ChunkSize), HexMath.FloorDiv(bh.y, HexMath.ChunkSize))
                    });
                }
                RebuildVisual(b);
            }

            List<RoadTileRecord> roadsDone = RoadNetworkRules.AdvanceRoadConstruction(_roads.Values, FactionCommandBalanceConfig.Active);
            foreach (RoadTileRecord r in roadsDone)
                StampAndRebuildRoadHex(TurnUnitAdapter.ToHex(r.hex), (int)r.tier);

            RecomputeTerritory(economy);

            var teams = new HashSet<int>(_stock.Keys);
            foreach (PlacedBuilding b in _buildings) teams.Add(b.teamId);
            string report = "";
            foreach (int team in teams)
            {
                ResourceIncome inc = BaseBuildingRules.ComputeIncome(team, _buildings, _territory, h => ResourceAt(TurnUnitAdapter.ToHex(h)));
                ResourceStock s = GetStock(team);
                s.wood += inc.wood; s.stone += inc.stone; s.gold += inc.gold;
                _stock[team] = s;
                _lastIncome[team] = inc;
                if (inc.production > 0) economy?.AddRp(team, inc.production);
                if (team == localTeamId && (inc.wood + inc.stone + inc.gold + inc.production) > 0) report = $"BASE INCOME: {inc}";
            }

            foreach (PlacedBuilding b in finished)
                if (b.teamId == localTeamId)
                {
                    BaseBuildingSpec spec = BaseBuildingRules.Spec(b.type);
                    report = $"{(spec != null ? spec.label : "BUILDING")} COMPLETE at {b.hex}.  " + report;
                }

            OnBasesChanged?.Invoke();
            return report;
        }

        public void RecomputeTerritory(MatchEconomyAndVictorySystem economy)
        {
            var hqs = new List<(int, HexKey)>();
            if (economy != null)
                for (int team = 0; team < 8; team++)
                    if (economy.TryGetHqHex(team, out Vector2Int hq)) hqs.Add((team, TurnUnitAdapter.ToKey(hq)));
            _territory = BaseBuildingRules.ComputeTerritory(hqs, _buildings);
            RebuildTerritoryMeshes();
        }

        // ------------------------------------------------------------------ visuals
        private void RebuildVisual(PlacedBuilding b)
        {
            if (_visuals.TryGetValue(b.hex, out GameObject old) && old != null) Destroy(old);
            if (_world == null) return;

            Vector2Int hex = TurnUnitAdapter.ToHex(b.hex);
            HexTileData t = HexMath.SampleTile(_world.ActiveSeed, _world.ActivePreset, hex.x, hex.y);
            var root = new GameObject($"Base_{b.type}_{hex.x}_{hex.y}_t{b.teamId}");
            root.transform.SetParent(_root, false);
            root.transform.position = HexMath.HexToWorld(hex.x, hex.y, t.TopY);

            GameObject custom = BuildingModelOverride != null ? BuildingModelOverride(b.type, b.teamId, b.Complete) : null;
            if (custom != null)
            {
                custom.transform.SetParent(root.transform, false);
            }
            else if (!b.Complete)
            {
                // Scaffold: a low frame of posts around an unfinished slab.
                Part(PrimitiveType.Cube, "Slab", new Vector3(0f, 0.06f, 0f), new Vector3(1.1f, 0.12f, 1.1f), _matScaffold, root.transform);
                for (int i = 0; i < 4; i++)
                {
                    float x = (i % 2 == 0 ? -1f : 1f) * 0.45f, z = (i < 2 ? -1f : 1f) * 0.45f;
                    Part(PrimitiveType.Cube, $"Post{i}", new Vector3(x, 0.4f, z), new Vector3(0.08f, 0.7f, 0.08f), _matScaffold, root.transform);
                }
            }
            else
            {
                Material body = BodyMaterial(b.type);
                switch (b.type)
                {
                    case BaseBuildingType.Outpost:
                        Part(PrimitiveType.Cylinder, "Tower", new Vector3(0f, 0.6f, 0f), new Vector3(0.45f, 0.6f, 0.45f), body, root.transform);
                        Part(PrimitiveType.Cube, "Flag", new Vector3(0.12f, 1.35f, 0f), new Vector3(0.3f, 0.18f, 0.03f), b.teamId % 2 == 0 ? _matTeam0 : _matTeam1, root.transform);
                        break;
                    case BaseBuildingType.Barracks:
                        Part(PrimitiveType.Cube, "Hall", new Vector3(0f, 0.32f, 0f), new Vector3(1.15f, 0.64f, 0.8f), body, root.transform);
                        Part(PrimitiveType.Cube, "Roof", new Vector3(0f, 0.7f, 0f), new Vector3(1.2f, 0.12f, 0.86f), _matScaffold, root.transform);
                        break;
                    case BaseBuildingType.GoldMine:
                        Part(PrimitiveType.Cube, "Headframe", new Vector3(0f, 0.45f, 0f), new Vector3(0.5f, 0.9f, 0.5f), _matScaffold, root.transform);
                        Part(PrimitiveType.Sphere, "Ore", new Vector3(0.38f, 0.18f, 0.2f), Vector3.one * 0.36f, body, root.transform);
                        break;
                    case BaseBuildingType.Bridge:
                        // Terrain mesh renders the spanned bridge deck once HexMath.StampBridge is applied
                        break;
                    default:
                        Part(PrimitiveType.Cube, "Body", new Vector3(0f, 0.3f, 0f), new Vector3(0.9f, 0.6f, 0.9f), body, root.transform);
                        Part(PrimitiveType.Cube, "Roof", new Vector3(0f, 0.66f, 0f), new Vector3(0.96f, 0.12f, 0.96f), _matScaffold, root.transform);
                        break;
                }
            }
            // Team colour band so ownership reads at a glance.
            Part(PrimitiveType.Cylinder, "TeamBand", new Vector3(0f, 0.02f, 0f), new Vector3(1.25f, 0.015f, 1.25f), b.teamId % 2 == 0 ? _matTeam0 : _matTeam1, root.transform);
            _visuals[b.hex] = root;
        }

        private Material BodyMaterial(BaseBuildingType type)
        {
            switch (type)
            {
                case BaseBuildingType.LumberCamp: return _matWood;
                case BaseBuildingType.Quarry: return _matStone;
                case BaseBuildingType.GoldMine: return _matGold;
                case BaseBuildingType.Workshop: return _matWorkshop;
                case BaseBuildingType.Outpost: return _matOutpost;
                default: return _matBarracks;
            }
        }

        private static GameObject Part(PrimitiveType type, string name, Vector3 pos, Vector3 scale, Material mat, Transform parent)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        /// <summary>Thin team-coloured rings on every owned hex (one mesh per team).</summary>
        private void RebuildTerritoryMeshes()
        {
            if (_world == null) return;
            var byTeam = new Dictionary<int, List<HexKey>>();
            foreach (KeyValuePair<HexKey, int> kv in _territory)
            {
                if (!byTeam.TryGetValue(kv.Value, out List<HexKey> list)) byTeam[kv.Value] = list = new List<HexKey>();
                list.Add(kv.Key);
            }

            foreach (KeyValuePair<int, GameObject> kv in _territoryMeshes)
                if (kv.Value != null && !byTeam.ContainsKey(kv.Key)) kv.Value.SetActive(false);

            foreach (KeyValuePair<int, List<HexKey>> kv in byTeam)
            {
                if (!_territoryMeshes.TryGetValue(kv.Key, out GameObject go) || go == null)
                {
                    go = new GameObject($"Territory_t{kv.Key}");
                    go.transform.SetParent(_root, false);
                    go.AddComponent<MeshFilter>();
                    go.AddComponent<MeshRenderer>().sharedMaterial = kv.Key % 2 == 0 ? _matTerr0 : _matTerr1;
                    _territoryMeshes[kv.Key] = go;
                }
                go.SetActive(true);
                MeshFilter mf = go.GetComponent<MeshFilter>();
                if (mf.sharedMesh != null) Destroy(mf.sharedMesh);
                mf.sharedMesh = BuildRingMesh(kv.Value);
            }
        }

        private Mesh BuildRingMesh(List<HexKey> hexes)
        {
            var verts = new List<Vector3>(hexes.Count * 24);
            var norms = new List<Vector3>(hexes.Count * 24);
            var tris = new List<int>(hexes.Count * 36);
            float rIn = HexMath.HexRadius * 0.86f, rOut = HexMath.HexRadius * 0.93f;
            foreach (HexKey h in hexes)
            {
                HexTileData t = HexMath.SampleTile(_world.ActiveSeed, _world.ActivePreset, h.q, h.r);
                if (t.IsWaterNavigable) continue;
                Vector3 c = HexMath.HexToWorld(h.q, h.r, t.TopY + 0.05f);
                for (int i = 0; i < 6; i++)
                {
                    float a0 = (60f * i - 30f) * Mathf.Deg2Rad, a1 = (60f * (i + 1) - 30f) * Mathf.Deg2Rad;
                    int idx = verts.Count;
                    verts.Add(c + new Vector3(Mathf.Cos(a0) * rIn, 0f, Mathf.Sin(a0) * rIn));
                    verts.Add(c + new Vector3(Mathf.Cos(a1) * rIn, 0f, Mathf.Sin(a1) * rIn));
                    verts.Add(c + new Vector3(Mathf.Cos(a1) * rOut, 0f, Mathf.Sin(a1) * rOut));
                    verts.Add(c + new Vector3(Mathf.Cos(a0) * rOut, 0f, Mathf.Sin(a0) * rOut));
                    for (int k = 0; k < 4; k++) norms.Add(Vector3.up);
                    tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 1);
                    tris.Add(idx); tris.Add(idx + 3); tris.Add(idx + 2);
                }
            }
            var mesh = new Mesh { name = "TerritoryRings", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
