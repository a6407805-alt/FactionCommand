using System.Collections.Generic;
using System.Text;
using UnityEngine;
using FactionCommand.Core;
using FactionCommand.Factions;
using FactionCommand.Turns;
using FactionCommand.Units;

namespace FactionCommand.World
{
    /// <summary>
    /// Tracks Slot 3 (Units) across all three vertical domain layers (Ground, Air, Space) and multi-hex footprints.
    /// Rules enforced:
    ///   - Two Ground units (e.g. Tank & Infantry) CANNOT occupy the same Ground hex.
    ///   - Air units CAN overlap above Ground units (and block other Air units).
    ///   - Space units CAN overlap above both Air and Ground units (and block other Space units).
    ///   - Multi-hex units (2-hex Tanks, 3-hex Walkers/Cruisers, 7-hex Titans) reserve every hex in their footprint.
    /// </summary>
    public sealed class HexOccupancyGrid
    {
        private readonly Dictionary<(int q, int r, UnitDomainLayer layer), TacticalUnitController> _cells =
            new Dictionary<(int, int, UnitDomainLayer), TacticalUnitController>();

        public void Clear() => _cells.Clear();

        public TacticalUnitController GetOccupant(int q, int r, UnitDomainLayer layer)
        {
            _cells.TryGetValue((q, r, layer), out TacticalUnitController u);
            return u;
        }

        public static int MaxSlopeStep(UnitProfile profile)
        {
            if (profile == null) return 2;
            if (profile.domainLayer != UnitDomainLayer.Ground) return 99;
            return profile.unitClass == UnitClass.Tank ? 1 : 2;
        }

        public static string TraversalLimitLabel(UnitProfile profile)
        {
            if (profile == null) return "GROUND";
            switch (profile.domainLayer)
            {
                case UnitDomainLayer.Air:          return "AIR (CLOUDS & WIND LAYER)";
                case UnitDomainLayer.Space:        return "ORBITAL (AVOIDS DEBRIS, HULKS & ASTEROIDS)";
                case UnitDomainLayer.Naval:        return "NAVAL (WATER/OCEAN ONLY)";
                case UnitDomainLayer.Subterranean: return "MOLE TUNNEL (MAX ±1 LAYER / HEX STEP)";
                default:
                    return profile.unitClass == UnitClass.Tank
                        ? "MAX SLOPE ±1 LV (NO FOREST/LAVA)"
                        : "MAX SLOPE ±2 LV (CLIMBS RAMPS)";
            }
        }

        /// <summary>
        /// Finds a slope-limited, terrain-respecting A* hex path from the unit's current hex to dest.
        /// Tanks only climb ±1 level per hex (seeking gradual ramps); Infantry/Walkers climb ±2 levels;
        /// Naval sticks to Water/Ocean; Underground tunnels under cliffs; Air &amp; Space fly directly!
        /// </summary>
        public bool FindTraversablePath(TacticalUnitController unit, Vector2Int dest, long seed, WorldBiomePreset preset,
            out List<Vector2Int> path, out string reason)
        {
            path = null;
            if (!CanPlaceUnit(unit, dest, unit.Facing, seed, preset, out reason))
                return false;

            Vector2Int start = unit.AnchorHex;
            if (start == dest)
            {
                path = new List<Vector2Int>();
                return true;
            }

            // Air units fly straight over ground terrain (checking Blizzard grounding + Jet Stream directional budget);
            // Space units now A* pathfind around Orbital Satellites & Asteroids!
            if (unit.Profile.domainLayer == UnitDomainLayer.Air)
            {
                WeatherAndWindSystem wxAir = WeatherAndWindSystem.Instance;
                if (wxAir != null && wxAir.IsActive && WeatherFrontField.GroundsAircraft(wxAir.GetFrontAt(unit.AnchorHex.x, unit.AnchorHex.y)))
                {
                    reason = "GROUNDED BY BLIZZARD: AIRCRAFT CANNOT TAKE OFF";
                    return false;
                }
                float airBudget = Units.LayerCombatRules.ComputeEffectiveAirMove(unit, start, dest);
                int airDist = HexMath.HexDistance(start, dest);
                int maxAir = Mathf.Max(2, Mathf.RoundToInt(airBudget));
                if (airDist > maxAir)
                {
                    reason = $"TOO FAR ({airDist} HEXES — AIR RANGE {maxAir} HEXES WITH CURRENT WIND)";
                    return false;
                }
                path = new List<Vector2Int> { dest };
                reason = $"AIR FLIGHT PATH ({airDist}/{maxAir} HEXES)";
                return true;
            }

            int maxClimb = MaxSlopeStep(unit.Profile);
            float moveBudget = unit.EffectiveMoveHexes;
            int distLimit = unit.Profile.domainLayer == UnitDomainLayer.Ground
                ? Mathf.Clamp(Mathf.CeilToInt(moveBudget * 3.0f) + 2, 12, 24)
                : 18;
            if (HexMath.HexDistance(start, dest) > distLimit)
            {
                reason = $"TOO FAR ({HexMath.HexDistance(start, dest)} HEXES — MAX {distLimit} HEXES PER ORDER)";
                return false;
            }

            var open = new List<Vector2Int> { start };
            var cameFrom = new Dictionary<Vector2Int, Vector2Int>();
            var gScore = new Dictionary<Vector2Int, float> { [start] = 0f };
            var fScore = new Dictionary<Vector2Int, float> { [start] = HexMath.HexDistance(start, dest) * 0.35f };
            var closed = new HashSet<Vector2Int>();
            int expanded = 0;

            while (open.Count > 0 && expanded < 420)
            {
                int bestIdx = 0;
                float bestF = fScore[open[0]];
                for (int i = 1; i < open.Count; i++)
                {
                    float f = fScore[open[i]];
                    if (f < bestF) { bestF = f; bestIdx = i; }
                }

                Vector2Int cur = open[bestIdx];
                if (cur == dest)
                {
                    path = new List<Vector2Int>();
                    Vector2Int step = dest;
                    bool usedBonus = false;
                    while (step != start)
                    {
                        path.Add(step);
                        HexTileData st = HexMath.SampleTile(seed, preset, step.x, step.y);
                        if (st.RoadTier == 1 || st.RoadTier == 2 || st.HasNaturalPath) usedBonus = true;
                        step = cameFrom[step];
                    }
                    path.Reverse();
                    reason = usedBonus ? $"VALID ROUTE ({path.Count} HEXES · ROAD/PATH BONUS)" : $"VALID ROUTE ({path.Count} HEXES)";
                    return true;
                }

                open.RemoveAt(bestIdx);
                closed.Add(cur);
                expanded++;

                HexTileData curTile = HexMath.SampleTile(seed, preset, cur.x, cur.y);
                for (int d = 0; d < 6; d++)
                {
                    Vector2Int nb = cur + HexMath.AxialDirections[d];
                    if (closed.Contains(nb)) continue;
                    if (HexMath.ActiveMapBounds.enabled && !HexMath.ActiveMapBounds.ContainsHex(nb.x, nb.y)) continue;
                    if (HexMath.HexDistance(start, nb) > distLimit + 4) continue;

                    HexTileData nbTile = HexMath.SampleTile(seed, preset, nb.x, nb.y);
                    BiomeSpec bSpec = BiomeRules.GetSpec((int)nbTile.Biome);

                    // Enforce unit traversal & slope climbing limitations!
                    if (unit.Profile.domainLayer == UnitDomainLayer.Ground)
                    {
                        if (nbTile.IsImpassableForGround) continue;
                        if (unit.Profile.unitClass == UnitClass.Tank && (nbTile.HasForest || bSpec.blocksHeavyVehicles)) continue;
                        if (Mathf.Abs(nbTile.Elevation - curTile.Elevation) > maxClimb) continue;
                    }
                    else if (unit.Profile.domainLayer == UnitDomainLayer.Naval)
                    {
                        bool icebreaker = unit.Profile.rosterId != null && unit.Profile.rosterId.Contains("icebreaker");
                        if (!nbTile.IsWaterNavigable && !(bSpec.requiresIcebreakerForNaval && icebreaker)) continue;
                    }
                    else if (unit.Profile.domainLayer == UnitDomainLayer.Subterranean)
                    {
                        if (nbTile.IsImpassableForUnderground) continue;
                    }
                    else if (unit.Profile.domainLayer == UnitDomainLayer.Space)
                    {
                        OrbitalObstacleType obs = HexMath.SampleOrbitalObstacle(seed, nb.x, nb.y);
                        if (HexMath.IsOrbitalObstacleImpassable(obs)) continue;
                    }

                    // Avoid stepping through another unit on the same domain layer (except allowing destination check already passed)
                    if (nb != dest && _cells.TryGetValue((nb.x, nb.y, unit.Profile.domainLayer), out TacticalUnitController blocker) && blocker != null && blocker != unit)
                        continue;

                    float stepCost = nbTile.IsRampPass ? 0.85f
                                   : (unit.Profile.unitClass == UnitClass.Infantry ? bSpec.infantryMoveCost : bSpec.groundMoveCost);
                    WeatherAndWindSystem wx = WeatherAndWindSystem.Instance;
                    if (unit.Profile.domainLayer == UnitDomainLayer.Ground && wx != null && wx.IsActive)
                        stepCost += WeatherFrontField.GroundMovePenalty(wx.GetFrontAt(nb.x, nb.y));
                    if (unit.Profile.domainLayer == UnitDomainLayer.Ground)
                    {
                        if (nbTile.RoadTier > 0)
                            stepCost = RoadNetworkRules.MovementStepCost((RoadTier)nbTile.RoadTier, FactionCommandBalanceConfig.Active);
                        else if (nbTile.HasNaturalPath)
                            stepCost = Mathf.Min(stepCost, FactionCommandBalanceConfig.Active.NaturalPathStepCost);
                    }
                    if (unit.Profile.domainLayer == UnitDomainLayer.Space && HexMath.SampleOrbitalObstacle(seed, nb.x, nb.y) == OrbitalObstacleType.SpaceJunk)
                        stepCost = 1.75f;
                    float tentativeG = gScore[cur] + stepCost;
                    if (unit.Profile.domainLayer == UnitDomainLayer.Ground && tentativeG > moveBudget + 0.05f)
                        continue;

                    if (!gScore.TryGetValue(nb, out float prevG) || tentativeG < prevG)
                    {
                        cameFrom[nb] = cur;
                        gScore[nb] = tentativeG;
                        fScore[nb] = tentativeG + HexMath.HexDistance(nb, dest) * 0.35f;
                        if (!open.Contains(nb)) open.Add(nb);
                    }
                }
            }

            reason = unit.Profile.domainLayer == UnitDomainLayer.Ground
                ? $"BLOCKED: NO TRAVERSABLE ROUTE FOR {unit.DisplayName.ToUpperInvariant()} (MAX SLOPE ±{maxClimb} LV) — USE A GRADUAL RAMP!"
                : $"BLOCKED: NO CLEAR ROUTE TO ({dest.x},{dest.y}) FOR {unit.Profile.domainLayer.ToString().ToUpperInvariant()} UNIT";
            return false;
        }

        /// <summary>
        /// 3D Layer-by-Layer A* Pathfinding for Underground Mole rigs:
        /// Every adjacent hex step can change elevation by AT MOST ±1 layer (stay flat, dig +1 layer up, or -1 layer down),
        /// allowing the mole to bore horizontally into mountain flanks and climb/descend layer by layer!
        /// </summary>
        public bool FindMole3DPath(TacticalUnitController unit, Vector2Int destHex, long seed, WorldBiomePreset preset,
            out List<(Vector2Int hex, int layer)> path, out string reason)
        {
            path = null;
            if (!CanPlaceUnit(unit, destHex, unit.Facing, seed, preset, out reason))
                return false;

            Vector2Int startHex = unit.AnchorHex;
            int startLayer = unit.CurrentElevationLayer;
            HexTileData destTile = HexMath.SampleTile(seed, preset, destHex.x, destHex.y);

            if (startHex == destHex)
            {
                path = new List<(Vector2Int, int)>();
                return true;
            }

            int hexDist = HexMath.HexDistance(startHex, destHex);
            if (hexDist > 16)
            {
                reason = $"TOO FAR ({hexDist} HEXES — MAX 16 HEXES PER TUNNEL ORDER)";
                return false;
            }

            // Build a smooth hex route first, then advance elevation strictly ±1 layer per hex step toward the destination!
            if (!FindTraversablePath(unit, destHex, seed, preset, out List<Vector2Int> hexRoute, out reason))
                return false;

            path = new List<(Vector2Int, int)>(hexRoute.Count);
            int curLayer = startLayer;
            // Preferred target layer: 1 layer below destination surface if burrowed (or current layer if boring straight into a mountain!)
            int desiredEndLayer = unit.Stance == UnitStance.Surfaced
                ? destTile.Elevation
                : Mathf.Min(destTile.Elevation - 1, Mathf.Max(-8, startLayer + hexRoute.Count));
            if (destTile.Elevation - 1 < curLayer)
                desiredEndLayer = Mathf.Max(-8, destTile.Elevation - 1);

            for (int i = 0; i < hexRoute.Count; i++)
            {
                Vector2Int stepHex = hexRoute[i];
                HexTileData stepTile = HexMath.SampleTile(seed, preset, stepHex.x, stepHex.y);
                int maxAllowed = stepTile.Elevation; // Cannot tunnel into open air above surface!

                // Compute desired next layer clamped strictly to [curLayer - 1, curLayer + 1] (layer by layer!)
                int targetForStep = (i == hexRoute.Count - 1) ? desiredEndLayer : desiredEndLayer;
                int nextLayer = curLayer;
                if (targetForStep > curLayer) nextLayer = curLayer + 1;
                else if (targetForStep < curLayer) nextLayer = curLayer - 1;

                // If ground drops abruptly below curLayer (like exiting a cliff face), can only step down 1 layer per hex!
                if (nextLayer > maxAllowed)
                {
                    if (curLayer - 1 > maxAllowed)
                    {
                        reason = $"BLOCKED: CLIFF DROP AT ({stepHex.x},{stepHex.y}) EXCEEDS MOLE ±1 LAYER/HEX LIMIT (AT LV {curLayer}, SURFACE LV {maxAllowed}) — DIG DOWN FIRST!";
                        return false;
                    }
                    nextLayer = maxAllowed;
                }
                nextLayer = Mathf.Clamp(nextLayer, -8, maxAllowed);

                path.Add((stepHex, nextLayer));
                curLayer = nextLayer;
            }

            int finalDepth = Mathf.Max(0, destTile.Elevation - curLayer);
            reason = finalDepth == 0
                ? $"TUNNEL PATH ({path.Count} HEXES) -> BREACH SURFACE LV {curLayer}"
                : $"TUNNEL PATH ({path.Count} HEXES) -> LV {curLayer} ({finalDepth} LAYER(S) DEEP INSIDE LV {destTile.Elevation})";
            return true;
        }

        public bool CanPlaceUnit(TacticalUnitController unit, Vector2Int anchor, int facing, long seed, WorldBiomePreset preset, out string reason)
        {
            List<Vector2Int> footprint = HexMath.GetFootprintHexes(anchor, unit.Profile.footprint, facing);
            UnitDomainLayer layer = unit.Profile.domainLayer;

            for (int i = 0; i < footprint.Count; i++)
            {
                Vector2Int c = footprint[i];
                if (HexMath.ActiveMapBounds.enabled && !HexMath.ActiveMapBounds.ContainsHex(c.x, c.y))
                {
                    reason = $"BLOCKED BY MAP BORDER WALL AT ({c.x},{c.y})";
                    return false;
                }
                HexTileData tile = HexMath.SampleTile(seed, preset, c.x, c.y);
                BiomeSpec spec = BiomeRules.GetSpec((int)tile.Biome);

                // Ground units cannot enter water, deep ocean, lakes, unbridged rivers without fords, lava, or volcanoes
                if (layer == UnitDomainLayer.Ground && (tile.IsImpassableForGround || (unit.Profile.unitClass == UnitClass.Tank && spec.blocksHeavyVehicles)))
                {
                    reason = $"BLOCKED: {tile.Biome.ToString().ToUpperInvariant()} (LV {tile.Elevation}) AT ({c.x},{c.y}) IS IMPASSABLE FOR {unit.Profile.unitClass.ToString().ToUpperInvariant()}";
                    return false;
                }

                // Naval units require navigable water (Water, Deep Ocean, Lake, Coral Shallows, deep River), or Icebreaker on Glacier/FrozenIce
                bool icebreaker = unit.Profile.rosterId != null && unit.Profile.rosterId.Contains("icebreaker");
                if (layer == UnitDomainLayer.Naval && !tile.IsWaterNavigable && !(spec.requiresIcebreakerForNaval && icebreaker))
                {
                    reason = tile.Biome == HexBiome.FrozenIce || tile.Biome == HexBiome.Glacier
                        ? $"BLOCKED: ICE AT ({c.x},{c.y}) REQUIRES ICEBREAKER VESSEL OR OPEN WATER"
                        : $"BLOCKED: NAVAL VESSEL REQUIRES WATER / LAKE / DEEP RIVER AT ({c.x},{c.y})";
                    return false;
                }

                // Underground units tunnel beneath ANY dry land, mountains, ravines, or Ground units — blocked only by Deep Ocean & Lava!
                if (layer == UnitDomainLayer.Subterranean && tile.IsImpassableForUnderground)
                {
                    reason = $"BLOCKED: UNDERGROUND RIG CANNOT TUNNEL THROUGH {tile.Biome.ToString().ToUpperInvariant()} AT ({c.x},{c.y})";
                    return false;
                }

                // Space / Orbital units must navigate around Asteroids, Derelict Hulks, Debris Clouds & Satellites!
                if (layer == UnitDomainLayer.Space)
                {
                    OrbitalObstacleType obs = HexMath.SampleOrbitalObstacle(seed, c.x, c.y);
                    if (HexMath.IsOrbitalObstacleImpassable(obs))
                    {
                        reason = $"BLOCKED: {HexMath.OrbitalObstacleLabel(obs)} AT ({c.x},{c.y}) — PLOT COURSE AROUND OBSTACLE";
                        return false;
                    }
                }

                // Heavy Ground vehicles cannot enter dense forest hexes
                if (layer == UnitDomainLayer.Ground && unit.Profile.unitClass == UnitClass.Tank && tile.HasForest)
                {
                    reason = $"BLOCKED: HEAVY TANK CANNOT ENTER DENSE FOREST AT ({c.x},{c.y})";
                    return false;
                }

                // Check same-layer collision (Air can overlap Ground, Space can overlap Air + Ground!)
                if (_cells.TryGetValue((c.x, c.y, layer), out TacticalUnitController existing) && existing != null && existing != unit)
                {
                    reason = $"BLOCKED: {existing.DisplayName.ToUpperInvariant()} ALREADY OCCUPIES {layer.ToString().ToUpperInvariant()} LAYER AT ({c.x},{c.y})";
                    return false;
                }
            }

            reason = "VALID MOVE";
            return true;
        }

        public void UnregisterUnit(TacticalUnitController unit)
        {
            if (unit == null) return;
            var toRemove = new List<(int, int, UnitDomainLayer)>();
            foreach (KeyValuePair<(int, int, UnitDomainLayer), TacticalUnitController> kvp in _cells)
            {
                if (kvp.Value == unit) toRemove.Add(kvp.Key);
            }
            for (int i = 0; i < toRemove.Count; i++)
                _cells.Remove(toRemove[i]);
        }

        public void RegisterUnit(TacticalUnitController unit, Vector2Int anchor, int facing)
        {
            UnregisterUnit(unit);
            List<Vector2Int> footprint = HexMath.GetFootprintHexes(anchor, unit.Profile.footprint, facing);
            for (int i = 0; i < footprint.Count; i++)
                _cells[(footprint[i].x, footprint[i].y, unit.Profile.domainLayer)] = unit;
        }

        /// <summary>Returns a compact summary of Subterranean / Ground / Naval / Air / Space occupants stacked over hex (q, r).</summary>
        public string DescribeHexOccupants(int q, int r)
        {
            var sb = new StringBuilder();
            AppendLayer(sb, "SUB", GetOccupant(q, r, UnitDomainLayer.Subterranean));
            AppendLayer(sb, "GND", GetOccupant(q, r, UnitDomainLayer.Ground));
            AppendLayer(sb, "NAV", GetOccupant(q, r, UnitDomainLayer.Naval));
            AppendLayer(sb, "AIR", GetOccupant(q, r, UnitDomainLayer.Air));
            AppendLayer(sb, "SPC", GetOccupant(q, r, UnitDomainLayer.Space));
            return sb.Length == 0 ? "NONE" : sb.ToString();
        }

        private static void AppendLayer(StringBuilder sb, string tag, TacticalUnitController u)
        {
            if (u == null) return;
            if (sb.Length > 0) sb.Append(" | ");
            sb.Append($"{tag}: {u.DisplayName} [{u.CurrentActionLabel}]");
        }
    }
}
