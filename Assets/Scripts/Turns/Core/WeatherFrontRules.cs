using System;
using System.Collections.Generic;

namespace FactionCommand.Turns
{
    /// <summary>
    /// All nine Part E weather types plus Clear sky:
    ///   Rain, Thunderstorm, Hail, Snow, Blizzard, Fog, Sandstorm, Heatwave, AshFall.
    /// Spreads as fixed-size oval fronts drifting downwind across the fixed walled map.
    /// </summary>
    public enum WeatherFrontKind
    {
        Clear = 0,
        Rain = 1,
        Thunderstorm = 2,
        Hail = 3,
        Snow = 4,
        Blizzard = 5,
        Fog = 6,
        Sandstorm = 7,
        Heatwave = 8,
        AshFall = 9
    }

    [Serializable]
    public sealed class WeatherFront
    {
        public int id;
        public WeatherFrontKind kind;
        public float centerX;
        public float centerZ;
        public float radiusMajor;
        public float radiusMinor;
        public float cosAngle;
        public float sinAngle;
        public int turnsRemaining;
        public HexKey anchorHex; // mainly used by AshFall near volcanic clusters

        public bool ContainsWorld(float worldX, float worldZ)
        {
            float dx = worldX - centerX;
            float dz = worldZ - centerZ;
            float lx = dx * cosAngle + dz * sinAngle;
            float lz = -dx * sinAngle + dz * cosAngle;
            float rx = Math.Max(1f, radiusMajor);
            float rz = Math.Max(1f, radiusMinor);
            return (lx * lx) / (rx * rx) + (lz * lz) / (rz * rz) <= 1.0f;
        }
    }

    /// <summary>
    /// Pure-C# fixed-size oval weather-front simulation and gameplay effect rules (Part E1 &amp; E3).
    /// </summary>
    public sealed class WeatherFrontField
    {
        public readonly List<WeatherFront> Fronts = new List<WeatherFront>();
        private int _nextFrontId = 1;
        private const float HexWidthFactor = 1.7320508f;

        public void Initialize(
            long seed,
            MapBounds bounds,
            int season,
            int preset,
            IReadOnlyList<HexKey> volcanoHexes,
            BalanceTuning tuning = null)
        {
            Fronts.Clear();
            _nextFrontId = 1;
            tuning ??= BalanceTuning.Default;

            int desiredCount = bounds.WidthHexes >= 130 ? 7 : (bounds.WidthHexes >= 85 ? 5 : 4);
            for (int i = 0; i < desiredCount; i++)
            {
                WeatherFrontKind kind = PickKindForSlot(seed, 1, i, season, preset, volcanoHexes);
                SpawnFront(seed, 1, i, kind, bounds, volcanoHexes, tuning);
            }
        }

        public void AdvanceTurn(
            long seed,
            int battleRound,
            float windDirX,
            float windDirZ,
            MapBounds bounds,
            int season,
            int preset,
            IReadOnlyList<HexKey> volcanoHexes,
            BalanceTuning tuning = null)
        {
            tuning ??= BalanceTuning.Default;
            float len = (float)Math.Sqrt(windDirX * windDirX + windDirZ * windDirZ);
            if (len < 1e-4f) { windDirX = 1f; windDirZ = 0f; len = 1f; }
            float dx = (windDirX / len) * tuning.WeatherFrontDriftHexesPerTurn * HexWidthFactor;
            float dz = (windDirZ / len) * tuning.WeatherFrontDriftHexesPerTurn * HexWidthFactor;

            for (int i = Fronts.Count - 1; i >= 0; i--)
            {
                WeatherFront f = Fronts[i];
                f.turnsRemaining--;
                // Fixed-size patch shifts uniformly along wind direction (size NEVER grows or shrinks).
                f.centerX += dx;
                f.centerZ += dz;

                if (f.turnsRemaining <= 0 || (bounds.enabled && !bounds.ContainsWorld(f.centerX, f.centerZ)))
                    Fronts.RemoveAt(i);
            }

            int desiredCount = bounds.WidthHexes >= 130 ? 7 : (bounds.WidthHexes >= 85 ? 5 : 4);
            int slot = 0;
            while (Fronts.Count < desiredCount && slot < 12)
            {
                WeatherFrontKind kind = PickKindForSlot(seed, battleRound, slot++, season, preset, volcanoHexes);
                SpawnFront(seed, battleRound, slot + 100, kind, bounds, volcanoHexes, tuning);
            }
        }

        public WeatherFrontKind SampleAt(float worldX, float worldZ, int biomeId, bool nearVolcano)
        {
            for (int i = 0; i < Fronts.Count; i++)
            {
                WeatherFront f = Fronts[i];
                if (!f.ContainsWorld(worldX, worldZ)) continue;
                if (!IsAllowedInBiome(f.kind, biomeId, nearVolcano)) continue;
                return f.kind;
            }
            return WeatherFrontKind.Clear;
        }

        public static bool IsAllowedInBiome(WeatherFrontKind kind, int biomeId, bool nearVolcano)
        {
            BiomeSpec spec = BiomeRules.GetSpec(biomeId);
            switch (kind)
            {
                case WeatherFrontKind.Sandstorm: return spec.isDryBiome;
                case WeatherFrontKind.Heatwave:  return spec.isDesertBiome;
                case WeatherFrontKind.AshFall:   return nearVolcano || spec.id == BiomeRules.Volcano || spec.id == BiomeRules.LavaFlow || spec.id == BiomeRules.VolcanicSlope;
                default:                         return true;
            }
        }

        private void SpawnFront(
            long seed,
            int round,
            int slot,
            WeatherFrontKind kind,
            MapBounds bounds,
            IReadOnlyList<HexKey> volcanoHexes,
            BalanceTuning tuning)
        {
            float cx, cz;
            if (kind == WeatherFrontKind.AshFall && volcanoHexes != null && volcanoHexes.Count > 0)
            {
                HexKey v = volcanoHexes[(int)(Hash(seed, round, slot, 313u) % (uint)volcanoHexes.Count)];
                cx = HexWidthFactor * (v.q + v.r * 0.5f);
                cz = 1.5f * v.r;
            }
            else if (bounds.enabled)
            {
                float u = 0.12f + Hash01(seed, round, slot, 401u) * 0.76f;
                float v = 0.12f + Hash01(seed, round, slot, 409u) * 0.76f;
                bounds.UvToWorld(u, v, out cx, out cz);
            }
            else
            {
                cx = (Hash01(seed, round, slot, 401u) - 0.5f) * 60f;
                cz = (Hash01(seed, round, slot, 409u) - 0.5f) * 60f;
            }

            float angle = Hash01(seed, round, slot, 419u) * (float)(Math.PI * 2.0);
            int dur = kind == WeatherFrontKind.Hail
                ? Math.Max(1, tuning.HailFrontDurationTurns)
                : Math.Max(2, tuning.WeatherFrontDurationTurns);

            Fronts.Add(new WeatherFront
            {
                id = _nextFrontId++,
                kind = kind,
                centerX = cx,
                centerZ = cz,
                radiusMajor = Math.Max(2f, tuning.WeatherFrontMajorRadiusHex) * HexWidthFactor,
                radiusMinor = Math.Max(1.5f, tuning.WeatherFrontMinorRadiusHex) * HexWidthFactor,
                cosAngle = (float)Math.Cos(angle),
                sinAngle = (float)Math.Sin(angle),
                turnsRemaining = dur
            });
        }

        private static WeatherFrontKind PickKindForSlot(long seed, int round, int slot, int season, int preset, IReadOnlyList<HexKey> volcanoHexes)
        {
            bool hasVolc = volcanoHexes != null && volcanoHexes.Count > 0;
            uint r = Hash(seed, round + slot * 17, season * 31 + preset, 773u) % 100u;

            if (hasVolc && slot == 0 && (round % 2 == 1 || preset == 5))
                return WeatherFrontKind.AshFall;

            // Winter favors Snow/Blizzard/Hail/Fog
            if (season == 3 || preset == 4)
            {
                if (r < 32u) return WeatherFrontKind.Snow;
                if (r < 60u) return WeatherFrontKind.Blizzard;
                if (r < 78u) return WeatherFrontKind.Hail;
                if (r < 92u) return WeatherFrontKind.Fog;
                return WeatherFrontKind.Thunderstorm;
            }
            // Dry/Desert preset favors Sandstorm/Heatwave/Thunderstorm
            if (preset == 3)
            {
                if (r < 38u) return WeatherFrontKind.Sandstorm;
                if (r < 72u) return WeatherFrontKind.Heatwave;
                if (r < 88u) return WeatherFrontKind.Thunderstorm;
                return WeatherFrontKind.Fog;
            }

            // General mix ensuring all 9 weather types appear over a match
            uint idx = Hash(seed, round + slot * 13, slot + preset * 7, 829u) % 9u;
            return (WeatherFrontKind)(1 + (int)idx);
        }

        // ---------------- Gameplay Effect Rules (E3) ----------------
        public static int VisionPenalty(WeatherFrontKind kind)
        {
            switch (kind)
            {
                case WeatherFrontKind.Rain:
                case WeatherFrontKind.Snow:
                case WeatherFrontKind.Hail:         return 1;
                case WeatherFrontKind.Thunderstorm:
                case WeatherFrontKind.Blizzard:
                case WeatherFrontKind.Sandstorm:
                case WeatherFrontKind.AshFall:      return 2;
                case WeatherFrontKind.Fog:          return 3; // stronger vision drop than rain
                default:                            return 0;
            }
        }

        /// <summary>0 = clear air, 1 = tier-1 penalty (Rain/Snow/Fog), 2 = severe storm/sand/ash/hail, 2+grounded for Blizzard.</summary>
        public static int AirSeverity(WeatherFrontKind kind)
        {
            switch (kind)
            {
                case WeatherFrontKind.Rain:
                case WeatherFrontKind.Snow:
                case WeatherFrontKind.Fog:          return 1;
                case WeatherFrontKind.Thunderstorm:
                case WeatherFrontKind.Hail:
                case WeatherFrontKind.Blizzard:
                case WeatherFrontKind.Sandstorm:
                case WeatherFrontKind.AshFall:      return 2;
                default:                            return 0;
            }
        }

        public static bool GroundsAircraft(WeatherFrontKind kind) => kind == WeatherFrontKind.Blizzard;

        public static float GroundMovePenalty(WeatherFrontKind kind)
        {
            switch (kind)
            {
                case WeatherFrontKind.Snow:     return 0.20f;
                case WeatherFrontKind.Blizzard: return 0.55f;
                default:                        return 0f;
            }
        }

        public static float LongRangeMultiplier(WeatherFrontKind kind, BalanceTuning tuning = null)
        {
            tuning ??= BalanceTuning.Default;
            return kind == WeatherFrontKind.Fog ? tuning.FogLongRangeMultiplier : 1.0f;
        }

        public static int InfantryDamagePerTurn(WeatherFrontKind kind, bool adjacentWaterOrShade, BalanceTuning tuning = null)
        {
            tuning ??= BalanceTuning.Default;
            if (kind == WeatherFrontKind.Hail) return Math.Max(0, tuning.HailInfantryDamage);
            if (kind == WeatherFrontKind.Heatwave && !adjacentWaterOrShade) return Math.Max(0, tuning.HeatwaveInfantryDamage);
            return 0;
        }

        public static int LightVehicleDamagePerTurn(WeatherFrontKind kind, BalanceTuning tuning = null)
        {
            tuning ??= BalanceTuning.Default;
            return kind == WeatherFrontKind.Hail ? Math.Max(0, tuning.HailLightVehicleDamage) : 0;
        }

        public static int AircraftDamagePerTurn(WeatherFrontKind kind, BalanceTuning tuning = null)
        {
            tuning ??= BalanceTuning.Default;
            return kind == WeatherFrontKind.Hail ? Math.Max(0, tuning.HailAirDamage) : 0;
        }

        public static bool HasLightningRisk(WeatherFrontKind kind) => kind == WeatherFrontKind.Thunderstorm;

        public static string DisplayName(WeatherFrontKind kind)
        {
            switch (kind)
            {
                case WeatherFrontKind.Rain:         return "RAIN (-1 VIS · AIR T1)";
                case WeatherFrontKind.Thunderstorm: return "THUNDERSTORM (-2 VIS · LIGHTNING · AIR T2)";
                case WeatherFrontKind.Hail:         return "HAIL (-1 VIS · DAMAGES EXPOSED UNITS & AIR)";
                case WeatherFrontKind.Snow:         return "SNOW (-1 VIS · SLIGHT GROUND SLOW · TRACKS)";
                case WeatherFrontKind.Blizzard:     return "BLIZZARD (-2 VIS · GROUND SLOW · AIR GROUNDED)";
                case WeatherFrontKind.Fog:          return "DENSE FOG (-3 VIS · SNIPER/ARTY RANGE -45%)";
                case WeatherFrontKind.Sandstorm:    return "SANDSTORM (-2 VIS · ENGINE/AIR PENALTY)";
                case WeatherFrontKind.Heatwave:     return "HEATWAVE (DESERT HEAT DMG UNLESS SHADE/WATER)";
                case WeatherFrontKind.AshFall:      return "ASH FALL (-2 VIS · ENGINE/AIR PENALTY)";
                default:                            return "CLEAR & DRY";
            }
        }

        private static uint Hash(long seed, int a, int b, uint salt)
        {
            unchecked
            {
                ulong h = (ulong)seed ^ 0x9E3779B97F4A7C15UL;
                h ^= (ulong)(uint)a * 0xBF58476D1CE4E5B9UL;
                h ^= (ulong)(uint)b * 0x94D049BB133111EBUL;
                h ^= salt * 0xD6E8FEB86659FD93UL;
                h ^= h >> 30;
                h *= 0xBF58476D1CE4E5B9UL;
                h ^= h >> 27;
                h *= 0x94D049BB133111EBUL;
                h ^= h >> 31;
                return (uint)(h & 0xFFFFFFFFUL);
            }
        }

        private static float Hash01(long seed, int a, int b, uint salt)
            => (Hash(seed, a, b, salt) & 0x00FFFFFFu) / 16777216f;
    }
}
