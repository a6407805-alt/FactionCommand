using System.Collections.Generic;
using System.Text;
using UnityEngine;
using FactionCommand.Factions;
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

        public bool CanPlaceUnit(TacticalUnitController unit, Vector2Int anchor, int facing, long seed, WorldBiomePreset preset, out string reason)
        {
            List<Vector2Int> footprint = HexMath.GetFootprintHexes(anchor, unit.Profile.footprint, facing);
            UnitDomainLayer layer = unit.Profile.domainLayer;

            for (int i = 0; i < footprint.Count; i++)
            {
                Vector2Int c = footprint[i];
                HexTileData tile = HexMath.SampleTile(seed, preset, c.x, c.y);

                // Ground units cannot enter water, deep ocean, ravines, lava, volcanoes, or sheer Lv 9+ peaks
                if (layer == UnitDomainLayer.Ground && tile.IsImpassableForGround)
                {
                    reason = $"BLOCKED: {tile.Biome.ToString().ToUpperInvariant()} (LV {tile.Elevation}) AT ({c.x},{c.y}) IS IMPASSABLE FOR GROUND";
                    return false;
                }

                // Naval units require Water or Deep Ocean (blocked by land or Winter Frozen Ice!)
                if (layer == UnitDomainLayer.Naval && !tile.IsWaterNavigable)
                {
                    reason = tile.Biome == HexBiome.FrozenIce
                        ? $"BLOCKED: WINTER ICE AT ({c.x},{c.y}) BLOCKS NAVAL VESSEL — WAIT FOR THAW OR USE DEEP OCEAN"
                        : $"BLOCKED: NAVAL VESSEL REQUIRES WATER / DEEP OCEAN AT ({c.x},{c.y})";
                    return false;
                }

                // Underground units tunnel beneath ANY dry land, mountains, ravines, or Ground units — blocked only by Deep Ocean & Lava!
                if (layer == UnitDomainLayer.Subterranean && tile.IsImpassableForUnderground)
                {
                    reason = $"BLOCKED: UNDERGROUND RIG CANNOT TUNNEL THROUGH {tile.Biome.ToString().ToUpperInvariant()} AT ({c.x},{c.y})";
                    return false;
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
