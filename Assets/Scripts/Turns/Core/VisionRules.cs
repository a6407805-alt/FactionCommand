using System;
using System.Collections.Generic;

// Pure C# (no UnityEngine) vision rules, shared by the on-screen fog of war (HexFogOfWarSystem) and the turn
// resolver, so "can this team see that unit?" gets the same answer on the map and when the host resolves a turn.
namespace FactionCommand.Turns
{
    /// <summary>What the vision rules need to know about the map. The Unity side samples the hex map.</summary>
    public interface IVisionMap
    {
        /// <summary>Hex terrain level (HexTileData.Elevation; water and ice count as 0).</summary>
        int ElevationAt(HexKey hex);
        /// <summary>Extra levels a hex blocks sight by on top of its terrain (forest, buildings). 0 = open.</summary>
        int SightBlockAt(HexKey hex);
        /// <summary>Hexes of vision lost to local weather over this hex (rain, sandstorm, smog...).</summary>
        int WeatherPenaltyAt(HexKey hex);
    }

    /// <summary>Optional extension on IVisionMap for fixed walled maps: nothing past MapBounds is visible.</summary>
    public interface IBoundedVisionMap : IVisionMap
    {
        bool IsInBounds(HexKey hex);
    }

    /// <summary>Open, level map with no weather: every hex is elevation 0. Used by tests and as a fallback.</summary>
    public sealed class FlatVisionMap : IVisionMap
    {
        public readonly Dictionary<HexKey, int> Elevation = new Dictionary<HexKey, int>();
        public readonly Dictionary<HexKey, int> Blocks = new Dictionary<HexKey, int>();
        public int WeatherPenalty;
        public int ElevationAt(HexKey hex) => Elevation.TryGetValue(hex, out int e) ? e : 0;
        public int SightBlockAt(HexKey hex) => Blocks.TryGetValue(hex, out int b) ? b : 0;
        public int WeatherPenaltyAt(HexKey hex) => WeatherPenalty;
    }

    /// <summary>The part of a unit the vision rules look at.</summary>
    public struct VisionUnit
    {
        public int unitId;
        public int teamId;
        public int unitClass;   // FactionCommand.Factions.UnitClass value
        public int layer;       // SimLayer value
        public bool burrowed;
        public HexKey hex;
        public bool alive;

        public static VisionUnit From(SimUnit u) => new VisionUnit
        {
            unitId = u.unitId, teamId = u.teamId, unitClass = u.unitClass, layer = u.layer,
            burrowed = u.burrowed, hex = u.hex, alive = u.alive && u.hp > 0
        };
    }

    /// <summary>
    /// Fog-of-war rules (owner's rework, 2026-12-06):
    ///  - Every unit has its own vision. Commander view is the union of all of a team's units.
    ///  - The higher you are, the further you see: ground units gain range from terrain height, and ridges block
    ///    a ground unit's line of sight; Air and Orbit look down over the terrain.
    ///  - Infantry keep the standard radius (6); tanks see 1.5x, air 2x, orbital 5x. Everything within 2 hexes is always seen.
    ///  - Burrowed (underground) units see nothing on the surface. Their sonar picks up other underground units.
    /// Values marked GUESS are placeholders for the owner to tune.
    /// </summary>
    public static class VisionRules
    {
        /// <summary>Standard infantry vision in hexes. Owner (2026-12-06): long-range game, reveal much more — raised from 4.</summary>
        public const int StandardRadius = 6;
        /// <summary>Hexes this close to a unit are always visible, whatever the terrain in between (owner: show the surrounding hexes).</summary>
        public const int AlwaysVisibleRadius = 2;
        /// <summary>GUESS: sonar range in hexes for a burrowed unit, through rock, ignoring line of sight.</summary>
        public const int SonarRadius = 6;
        /// <summary>GUESS: a ground unit gains +1 hex of vision for every 2 levels of terrain under it.</summary>
        public const int LevelsPerBonusHex = 2;
        /// <summary>GUESS: eye height above the hex surface, in terrain levels, for line-of-sight checks.</summary>
        public const float EyeHeightLevels = 2f; // raised from 1 so small rises stop hiding everything behind them

        // UnitClass values (mirrors FactionCommand.Factions.UnitClass).
        private const int Infantry = 0, Tank = 1, Walker = 2, AirClass = 3, SpaceClass = 4, Naval = 5, Underground = 6;

        /// <summary>
        /// Vision multiplier on the standard radius. The unit's current layer wins over its class, so a lifter
        /// that climbed into orbit sees like an orbital unit. 0 = blind.
        /// </summary>
        public static float Multiplier(int unitClass, int layer, bool burrowed)
        {
            if (layer == SimLayer.Subterranean && burrowed) return 0f;
            if (layer == SimLayer.Space) return 5f;
            if (layer == SimLayer.Air) return 2f;
            switch (unitClass)
            {
                case Tank:       return 1.5f;
                case Walker:     return 1.5f; // GUESS: walkers are armour, same as tanks
                case Naval:      return 1.5f; // GUESS: ships see like tanks
                case SpaceClass: return 5f;
                case AirClass:   return 2f;
                case Underground:return 1f;   // GUESS: a surfaced mole rig sees like infantry
                default:         return 1f;   // infantry: the standard
            }
        }

        /// <summary>Bonus hexes from standing on high terrain (ground and naval units only; Air/Orbit already get their altitude multiplier).</summary>
        public static int HeightBonus(int layer, int elevation)
        {
            if (layer == SimLayer.Air || layer == SimLayer.Space || layer == SimLayer.Subterranean) return 0;
            if (elevation <= 0) return 0;
            return elevation / LevelsPerBonusHex;
        }

        /// <summary>
        /// How far a unit sees, in hexes, standing where it is now. 0 = blind (burrowed).
        /// GUESS: weather cuts every layer but orbit (orbital sensors look through cloud); vision never drops below 1.
        /// </summary>
        public static int Radius(VisionUnit u, IVisionMap map)
        {
            float mult = Multiplier(u.unitClass, u.layer, u.burrowed);
            if (mult <= 0f) return 0;
            int r = (int)Math.Round(StandardRadius * mult, MidpointRounding.AwayFromZero);
            if (map != null)
            {
                r += HeightBonus(u.layer, map.ElevationAt(u.hex));
                if (u.layer != SimLayer.Space) r -= Math.Max(0, map.WeatherPenaltyAt(u.hex));
            }
            return Math.Max(1, r);
        }

        /// <summary>True when terrain can block this unit's sight (it looks along the ground, not down from above).</summary>
        public static bool UsesTerrainLineOfSight(int layer)
            => layer == SimLayer.Ground || layer == SimLayer.Naval || layer == SimLayer.Subterranean;

        /// <summary>Every hex this unit can see right now (its own fog of war). Empty for a burrowed unit.</summary>
        public static HashSet<HexKey> VisibleHexes(VisionUnit u, IVisionMap map)
        {
            var set = new HashSet<HexKey>();
            if (!u.alive) return set;
            var bounded = map as IBoundedVisionMap;
            int radius = Radius(u, map);
            if (radius <= 0) return set;
            bool los = map != null && UsesTerrainLineOfSight(u.layer);
            for (int dq = -radius; dq <= radius; dq++)
            {
                int rMin = Math.Max(-radius, -dq - radius);
                int rMax = Math.Min(radius, -dq + radius);
                for (int dr = rMin; dr <= rMax; dr++)
                {
                    var h = new HexKey(u.hex.q + dq, u.hex.r + dr);
                    if (bounded != null && !bounded.IsInBounds(h)) continue;
                    if (!los || HasLineOfSight(u.hex, h, map)) set.Add(h);
                }
            }
            return set;
        }

        /// <summary>
        /// Ground-level line of sight from one hex to another. The viewer's eye sits EyeHeightLevels above its hex;
        /// the target hex's surface must be visible. Any hex in between whose terrain (plus forest/building block)
        /// rises above the sight line hides what's behind it. Hexes within AlwaysVisibleRadius are always visible.
        /// </summary>
        public static bool HasLineOfSight(HexKey from, HexKey to, IVisionMap map)
        {
            int n = HexKey.Distance(from, to);
            if (n <= AlwaysVisibleRadius || map == null) return true;
            float eye = Math.Max(0, map.ElevationAt(from)) + EyeHeightLevels;
            float target = Math.Max(0, map.ElevationAt(to));
            for (int i = 1; i < n; i++)
            {
                float t = (float)i / n;
                HexKey mid = HexLerp(from, to, t);
                float lineAt = eye + (target - eye) * t;
                float blocker = Math.Max(0, map.ElevationAt(mid)) + Math.Max(0, map.SightBlockAt(mid));
                if (blocker > lineAt + 1e-4f) return false;
            }
            return true;
        }

        /// <summary>Hex at fraction t along the straight line between two hexes (cube lerp + round, nudged so ties are stable).</summary>
        public static HexKey HexLerp(HexKey a, HexKey b, float t)
        {
            const double eps = 1e-6;
            double aq = a.q + eps, ar = a.r + eps, @as = -a.q - a.r - 2 * eps;
            double bq = b.q + eps, br = b.r + eps, bs = -b.q - b.r - 2 * eps;
            double q = aq + (bq - aq) * t;
            double r = ar + (br - ar) * t;
            double s = @as + (bs - @as) * t;
            double rq = Math.Round(q), rr = Math.Round(r), rs = Math.Round(s);
            double dq = Math.Abs(rq - q), dr = Math.Abs(rr - r), ds = Math.Abs(rs - s);
            if (dq > dr && dq > ds) rq = -rr - rs;
            else if (dr > ds) rr = -rq - rs;
            return new HexKey((int)rq, (int)rr);
        }

        /// <summary>True when the unit is burrowed underground: blind on the surface, but its sonar works.</summary>
        public static bool HasSonar(VisionUnit u) => u.alive && u.layer == SimLayer.Subterranean && u.burrowed;

        /// <summary>True when the target is underground and so can only be found by sonar, never by eyes.</summary>
        public static bool IsHiddenUnderground(VisionUnit u) => u.layer == SimLayer.Subterranean && u.burrowed;

        /// <summary>Can this one unit detect that target? Eyes for surface targets, sonar for underground ones.</summary>
        public static bool UnitDetects(VisionUnit viewer, VisionUnit target, IVisionMap map)
        {
            if (!viewer.alive || !target.alive) return false;
            if (map is IBoundedVisionMap bounded && !bounded.IsInBounds(target.hex)) return false;
            if (viewer.unitId == target.unitId) return true;
            if (IsHiddenUnderground(target))
                return HasSonar(viewer) && HexKey.Distance(viewer.hex, target.hex) <= SonarRadius;
            int radius = Radius(viewer, map);
            if (radius <= 0 || HexKey.Distance(viewer.hex, target.hex) > radius) return false;
            return !UsesTerrainLineOfSight(viewer.layer) || map == null || HasLineOfSight(viewer.hex, target.hex, map);
        }

        /// <summary>
        /// Commander view: can any living unit on this team detect the target? This is what the resolver uses for
        /// "can I still shoot at it" (GUESS: a unit may fire at anything a teammate spots).
        /// </summary>
        public static bool TeamDetects(IEnumerable<VisionUnit> units, int teamId, VisionUnit target, IVisionMap map)
        {
            if (target.teamId == teamId) return true;
            foreach (VisionUnit v in units)
                if (v.teamId == teamId && UnitDetects(v, target, map)) return true;
            return false;
        }
    }
}
