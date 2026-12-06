using System.Collections.Generic;
using UnityEngine;
using FactionCommand.Factions;
using FactionCommand.Turns;
using FactionCommand.Units;

namespace FactionCommand.World
{
    /// <summary>
    /// The live hex map as the pure VisionRules see it: terrain level (craters and disasters included), forest and
    /// building sight blocks, and local weather. Used by the fog of war and by the host when it resolves a turn.
    /// </summary>
    public sealed class HexVisionMap : IVisionMap
    {
        /// <summary>GUESS: forests hide what's behind them like 1 extra level of terrain, buildings like 2. Boulders don't block.</summary>
        public const int ForestSightBlock = 1;
        public const int BuildingSightBlock = 2;

        private readonly long _seed;
        private readonly WorldBiomePreset _preset;
        private readonly bool _useWeather;
        private readonly Dictionary<HexKey, HexTileData> _cache = new Dictionary<HexKey, HexTileData>();

        public HexVisionMap(long seed, WorldBiomePreset preset, bool useWeather = true)
        {
            _seed = seed; _preset = preset; _useWeather = useWeather;
        }

        private HexTileData Tile(HexKey h)
        {
            if (!_cache.TryGetValue(h, out HexTileData t))
            {
                t = HexMath.SampleTile(_seed, _preset, h.q, h.r);
                _cache[h] = t;
            }
            return t;
        }

        public int ElevationAt(HexKey hex)
        {
            HexTileData t = Tile(hex);
            if (t.IsWaterNavigable || t.Biome == HexBiome.FrozenIce) return 0;
            return t.Elevation;
        }

        public int SightBlockAt(HexKey hex)
        {
            HexTileData t = Tile(hex);
            if (t.HasBuilding) return BuildingSightBlock;
            if (t.HasForest) return ForestSightBlock;
            return 0;
        }

        public int WeatherPenaltyAt(HexKey hex)
        {
            if (!_useWeather) return 0;
            WeatherAndWindSystem w = WeatherAndWindSystem.Instance;
            return w != null ? w.GetLocalVisionPenalty(hex.q, hex.r) : 0;
        }

        /// <summary>A war-table unit as the vision rules see it.</summary>
        public static VisionUnit From(TacticalUnitController u)
        {
            return new VisionUnit
            {
                unitId = u.UnitId,
                teamId = u.TeamId,
                unitClass = (int)u.Profile.unitClass,
                layer = (int)u.Profile.domainLayer,
                burrowed = u.Stance == UnitStance.Burrowed,
                hex = TurnUnitAdapter.ToKey(u.AnchorHex),
                alive = u.CurrentWounds > 0
            };
        }
    }
}
