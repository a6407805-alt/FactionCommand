using System;
using System.Collections.Generic;
using UnityEngine;
using FactionCommand.Factions;

namespace FactionCommand.World
{
    public enum HexBiome
    {
        Water = 0,
        Sand = 1,
        Grass = 2,
        Forest = 3,
        Highland = 4,
        SnowPeak = 5,
        Ravine = 6,
        SandDune = 7,
        DeepOcean = 8,
        Swamp = 9,
        Badlands = 10,
        Volcano = 11,
        LavaFlow = 12,
        FrozenIce = 13
    }

    public enum WorldSeason
    {
        Spring = 0,
        Summer = 1,
        Fall = 2,
        Winter = 3
    }

    public enum HexTerrainProp
    {
        None = 0,
        PineForest = 1,
        Boulder = 2,
        RuinedBuilding = 3
    }

    public enum WorldBiomePreset
    {
        Balanced = 0,
        Archipelago = 1,
        Highlands = 2,
        DesertCanyon = 3,
        FrozenPeaks = 4,
        VolcanicCaldera = 5,
        StormShattered = 6
    }

    /// <summary>Persistent terrain mutation applied by Natural Disasters or Underground Tunneling.</summary>
    public struct HexTileMutation
    {
        public int ElevationDelta;
        public bool HasBiomeOverride;
        public HexBiome BiomeOverride;
        public bool StripProps;
        public bool HasTunnelMound;
    }

    public struct HexTileData
    {
        public int Q;
        public int R;
        public int Elevation;       // -4..-1 = ravines, 0 = water, 1..14 = extreme stepped mountain & volcano layers
        public HexBiome Biome;
        public HexTerrainProp TerrainProp; // Slot 2: 3D cover/terrain prop sharing this hex
        public bool HasForest;
        public bool HasBoulder;
        public bool HasBuilding;
        public bool HasObjective;   // Slot 4: tactical overlay/objective marker
        public bool HasTunnelMound; // Underground burrowing trail marker
        public int TreeVariant;

        public float TopY => (Biome == HexBiome.Water || Biome == HexBiome.DeepOcean || Biome == HexBiome.FrozenIce)
            ? 0.14f
            : (Elevation < 0 ? Elevation * HexMath.StepHeight : (Elevation == 0 ? 0.14f : Elevation * HexMath.StepHeight));

        public bool HasCoverTerrain => TerrainProp != HexTerrainProp.None;
        public bool IsWaterNavigable => Biome == HexBiome.Water || Biome == HexBiome.DeepOcean;
        public bool IsImpassableForGround =>
            Biome == HexBiome.Water || Biome == HexBiome.DeepOcean || Biome == HexBiome.Ravine ||
            Biome == HexBiome.LavaFlow || Biome == HexBiome.Volcano || Elevation >= 9;
        public bool IsImpassableForUnderground =>
            Biome == HexBiome.DeepOcean || Biome == HexBiome.LavaFlow || Biome == HexBiome.Volcano;

        public string TerrainPropLabel
        {
            get
            {
                string extra = HasTunnelMound ? " + TUNNEL BOREHOLE" : "";
                switch (TerrainProp)
                {
                    case HexTerrainProp.PineForest:     return "PINE FOREST (DENSE COVER)" + extra;
                    case HexTerrainProp.Boulder:        return "BOULDER OUTCROP (HARD COVER)" + extra;
                    case HexTerrainProp.RuinedBuilding: return "INDUSTRIAL BUNKER (COVER + SMOG)" + extra;
                    default:                            return HasTunnelMound ? "UNDERGROUND TUNNEL BOREHOLE" : "NONE";
                }
            }
        }

        public string CoverLabel
        {
            get
            {
                if (Biome == HexBiome.Volcano)   return "ACTIVE VOLCANO CALDERA (AIR/SPACE ONLY)";
                if (Biome == HexBiome.LavaFlow)  return "MOLTEN LAVA FLOW (LETHAL TERRAIN)";
                if (Biome == HexBiome.Ravine)    return "DEEP RAVINE CHASM (AIR/SPACE/TUNNEL)";
                if (Biome == HexBiome.DeepOcean) return "DEEP OCEAN (NAVAL/AIR/SPACE)";
                if (Biome == HexBiome.Water)     return "COASTAL WATER (NAVAL/AIR/SPACE)";
                if (Biome == HexBiome.FrozenIce) return "WINTER FROZEN ICE (GROUND CROSSABLE)";
                if (Elevation >= 9)              return "SHEER ALPINE PEAK (AIR/SPACE/TUNNEL)";
                if (HasBuilding)                 return "FORTIFIED COVER (+2 SAVE · SMOG PLUME)";
                if (HasForest)                   return "DENSE COVER (+1 SAVE · OBSCURING)";
                if (HasBoulder)                  return "HARD COVER (+1 SAVE)";
                if (Biome == HexBiome.Swamp)     return "SWAMP MARSH (-1 MOVE · CONCEALMENT)";
                if (Biome == HexBiome.Badlands)  return "BADLANDS MESA (ROUGH TERRAIN)";
                if (Biome == HexBiome.SandDune)  return "SHIFTING DUNE CREST (-1 MOVE · LIGHT COVER)";
                if (Elevation >= 4)              return "HIGH GROUND (+1 TO HIT · +1 VISION)";
                return "OPEN GROUND";
            }
        }
    }

    /// <summary>
    /// Deterministic Minecraft-style seed hashing, pointy-top axial hex coordinates,
    /// and infinite multi-octave terrain sampling.
    /// </summary>
    public static class HexMath
    {
        public const float HexRadius = 1.0f;
        public const float StepHeight = 0.44f;
        public const int ChunkSize = 10; // 10x10 hexes per streamed chunk

        private static readonly float Sqrt3 = Mathf.Sqrt(3f);

        public static WorldSeason ActiveSeason { get; set; } = WorldSeason.Spring;
        public static readonly Dictionary<Vector2Int, HexTileMutation> Mutations = new Dictionary<Vector2Int, HexTileMutation>();

        public static void ClearMutations() => Mutations.Clear();

        public static void ApplyMutation(Vector2Int hex, HexTileMutation delta)
        {
            Mutations.TryGetValue(hex, out HexTileMutation cur);
            cur.ElevationDelta = Mathf.Clamp(cur.ElevationDelta + delta.ElevationDelta, -8, 10);
            if (delta.HasBiomeOverride)
            {
                cur.HasBiomeOverride = true;
                cur.BiomeOverride = delta.BiomeOverride;
            }
            if (delta.StripProps) cur.StripProps = true;
            if (delta.HasTunnelMound) cur.HasTunnelMound = true;
            Mutations[hex] = cur;
        }

        public static void StampTunnelHex(Vector2Int hex)
        {
            Mutations.TryGetValue(hex, out HexTileMutation cur);
            cur.HasTunnelMound = true;
            Mutations[hex] = cur;
        }

        public static readonly string[] PresetNames =
        {
            "BALANCED FRONTIER",
            "ARCHIPELAGO",
            "HIGHLAND MESAS",
            "DESERT CANYON",
            "FROZEN PEAKS",
            "VOLCANIC CALDERA",
            "STORM SHATTERED"
        };

        /// <summary>Minecraft-style seed parser: numeric strings keep exact value; words hash deterministically via FNV-1a.</summary>
        public static long ParseSeed(string seedText)
        {
            string s = (seedText ?? "").Trim();
            if (s.Length == 0) return 4042026L;
            if (long.TryParse(s, out long numeric)) return numeric;

            unchecked
            {
                ulong hash = 14695981039346656037UL;
                for (int i = 0; i < s.Length; i++)
                {
                    hash ^= s[i];
                    hash *= 1099511628211UL;
                }
                return (long)hash;
            }
        }

        public static string GenerateRandomSeedWord()
        {
            string[] prefixes = { "REACH", "IRON", "BASTION", "VERDANT", "OBSIDIAN", "SOLARIS", "FROST", "VANGUARD", "TERRA", "CRATER" };
            int p = UnityEngine.Random.Range(0, prefixes.Length);
            int num = UnityEngine.Random.Range(1000, 9999);
            return $"{prefixes[p]}-{num}";
        }

        public static Vector3 HexToWorld(int q, int r, float y = 0f)
        {
            float x = HexRadius * Sqrt3 * (q + r * 0.5f);
            float z = HexRadius * 1.5f * r;
            return new Vector3(x, y, z);
        }

        public static Vector2Int WorldToHex(Vector3 worldPos)
        {
            float fq = (Sqrt3 / 3f * worldPos.x - 1f / 3f * worldPos.z) / HexRadius;
            float fr = (2f / 3f * worldPos.z) / HexRadius;
            return AxialRound(fq, fr);
        }

        public static Vector2Int AxialRound(float fq, float fr)
        {
            float fs = -fq - fr;
            int rq = Mathf.RoundToInt(fq);
            int rr = Mathf.RoundToInt(fr);
            int rs = Mathf.RoundToInt(fs);

            float dq = Mathf.Abs(rq - fq);
            float dr = Mathf.Abs(rr - fr);
            float ds = Mathf.Abs(rs - fs);

            if (dq > dr && dq > ds) rq = -rr - rs;
            else if (dr > ds) rr = -rq - rs;
            return new Vector2Int(rq, rr);
        }

        public static readonly Vector2Int[] AxialDirections =
        {
            new Vector2Int(1, 0),
            new Vector2Int(1, -1),
            new Vector2Int(0, -1),
            new Vector2Int(-1, 0),
            new Vector2Int(-1, 1),
            new Vector2Int(0, 1)
        };

        public static int HexDistance(Vector2Int a, Vector2Int b)
        {
            int dq = a.x - b.x;
            int dr = a.y - b.y;
            return (Mathf.Abs(dq) + Mathf.Abs(dq + dr) + Mathf.Abs(dr)) / 2;
        }

        /// <summary>Returns every axial hex coordinate occupied by a unit footprint anchored at (q, r) with facing 0..5.</summary>
        public static List<Vector2Int> GetFootprintHexes(Vector2Int anchor, UnitFootprint footprint, int facing = 0)
        {
            int f = ((facing % 6) + 6) % 6;
            var list = new List<Vector2Int>(7) { anchor };
            switch (footprint)
            {
                case UnitFootprint.DualHex2:
                    list.Add(anchor + AxialDirections[f]);
                    break;
                case UnitFootprint.TriangleHex3:
                    list.Add(anchor + AxialDirections[f]);
                    list.Add(anchor + AxialDirections[(f + 1) % 6]);
                    break;
                case UnitFootprint.RingHex7:
                    for (int i = 0; i < 6; i++)
                        list.Add(anchor + AxialDirections[i]);
                    break;
            }
            return list;
        }

        public static float DomainAltitudeOffset(UnitDomainLayer layer)
        {
            switch (layer)
            {
                case UnitDomainLayer.Air:          return 2.95f;
                case UnitDomainLayer.Space:        return 6.20f;
                case UnitDomainLayer.Naval:        return 0.04f;
                case UnitDomainLayer.Subterranean: return 0.0f;
                default:                           return 0f;
            }
        }

        public static int FloorDiv(int a, int b)
        {
            int q = a / b;
            int r = a % b;
            if (r != 0 && ((a < 0) ^ (b < 0))) q--;
            return q;
        }

        /// <summary>Fast deterministic integer hash per hex coordinate + seed.</summary>
        public static uint HashHex(long seed, int q, int r, uint salt = 0u)
        {
            unchecked
            {
                ulong h = (ulong)seed ^ 0x9E3779B97F4A7C15UL;
                h ^= (ulong)(uint)q * 0xBF58476D1CE4E5B9UL;
                h ^= (ulong)(uint)r * 0x94D049BB133111EBUL;
                h ^= salt * 0xD6E8FEB86659FD93UL;
                h ^= h >> 30;
                h *= 0xBF58476D1CE4E5B9UL;
                h ^= h >> 27;
                h *= 0x94D049BB133111EBUL;
                h ^= h >> 31;
                return (uint)(h & 0xFFFFFFFFUL);
            }
        }

        public static float Hash01(long seed, int q, int r, uint salt = 0u)
        {
            return (HashHex(seed, q, r, salt) & 0x00FFFFFFu) / 16777216f;
        }

        /// <summary>Deterministic infinite value-noise FBM that works cleanly at any negative or massive coordinate.</summary>
        private static float ValueNoise2D(long seed, float x, float y, uint salt)
        {
            int x0 = Mathf.FloorToInt(x);
            int y0 = Mathf.FloorToInt(y);
            float tx = x - x0;
            float ty = y - y0;
            float sx = tx * tx * (3f - 2f * tx);
            float sy = ty * ty * (3f - 2f * ty);

            float v00 = Hash01(seed, x0, y0, salt);
            float v10 = Hash01(seed, x0 + 1, y0, salt);
            float v01 = Hash01(seed, x0, y0 + 1, salt);
            float v11 = Hash01(seed, x0 + 1, y0 + 1, salt);

            float nx0 = Mathf.Lerp(v00, v10, sx);
            float nx1 = Mathf.Lerp(v01, v11, sx);
            return Mathf.Lerp(nx0, nx1, sy);
        }

        private static float Fbm(long seed, float x, float y, uint salt, int octaves = 3)
        {
            float sum = 0f;
            float amp = 0.55f;
            float freq = 1f;
            float norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                sum += ValueNoise2D(seed, x * freq, y * freq, salt + (uint)(i * 37)) * amp;
                norm += amp;
                amp *= 0.48f;
                freq *= 2.07f;
            }
            return sum / norm;
        }

        /// <summary>
        /// Samples dramatic Heroscape-style terrain across the infinite world:
        /// deep winding ravines (Lv -3..-1), water basins (Lv 0), rolling sand dunes, lush grass & pine forests,
        /// industrial ruined bunkers (with smog), and towering ridged mountains & snow peaks (Lv 6..10).
        /// </summary>
        public static HexTileData SampleTile(long seed, WorldBiomePreset preset, int q, int r)
        {
            Vector3 wp = HexToWorld(q, r);
            float nx = wp.x * 0.052f;
            float nz = wp.z * 0.052f;

            float cont = Fbm(seed, nx * 0.48f, nz * 0.48f, 11u, 3);
            float detail = Fbm(seed, nx * 1.45f, nz * 1.45f, 53u, 3);
            float moisture = Fbm(seed, nx * 0.58f, nz * 0.58f, 101u, 3);
            float temp = Fbm(seed, nx * 0.38f, nz * 0.38f, 211u, 2);

            // Ridged mountain chains (sharp dramatic peaks!)
            float ridgeRaw = Fbm(seed, nx * 0.72f + 4.2f, nz * 0.72f - 1.9f, 307u, 3);
            float mountainRidge = Mathf.Pow(1f - Mathf.Abs(ridgeRaw * 2f - 1f), 2.4f);

            // Winding fault-line ravines & gorges!
            float faultRaw = Fbm(seed, nx * 0.62f - 2.3f, nz * 0.62f + 5.1f, 521u, 3);
            float faultDist = Mathf.Abs(faultRaw - 0.50f);

            // Rolling wind-sculpted desert sand dune waves
            float duneWarp = Fbm(seed, nx * 0.9f, nz * 0.9f, 641u, 2) * 2.4f;
            float duneWave = 0.5f + 0.5f * Mathf.Sin((wp.x * 0.36f + wp.z * 0.22f) + duneWarp);

            float h = cont * 0.52f + detail * 0.23f + mountainRidge * 0.34f;

            switch (preset)
            {
                case WorldBiomePreset.Archipelago:
                    h -= 0.16f;
                    moisture += 0.18f;
                    break;
                case WorldBiomePreset.Highlands:
                    h += 0.22f;
                    mountainRidge = Mathf.Min(1f, mountainRidge * 1.45f);
                    break;
                case WorldBiomePreset.DesertCanyon:
                    moisture -= 0.38f;
                    temp += 0.28f;
                    h += 0.06f;
                    break;
                case WorldBiomePreset.FrozenPeaks:
                    temp -= 0.44f;
                    h += 0.18f;
                    break;
                case WorldBiomePreset.VolcanicCaldera:
                    temp += 0.34f;
                    h += 0.14f;
                    mountainRidge = Mathf.Min(1f, mountainRidge * 1.35f);
                    break;
                case WorldBiomePreset.StormShattered:
                    h -= 0.05f;
                    moisture += 0.24f;
                    mountainRidge = Mathf.Min(1f, mountainRidge * 1.3f);
                    break;
            }

            // Volcanic hotspot grid (massive obsidian volcanoes with glowing lava calderas!)
            float volcNoise = Fbm(seed, nx * 0.42f + 11.7f, nz * 0.42f - 8.3f, 881u, 2);
            bool isShowcaseVolcano = (q == 3 && r == 3) || (q == 4 && r == 3) || (q == 3 && r == 4);
            bool isShowcaseBay = (q >= -3 && q <= 0 && r <= -3 && r >= -5) || (q == -2 && r == -2) || (q == -1 && r == -2);

            // Guarantee a playable tactical staging zone around (0,0) with coastal naval bay & volcano rim nearby
            float distOrigin = Mathf.Sqrt(wp.x * wp.x + wp.z * wp.z);
            bool inOriginSafe = distOrigin < 5.2f && !isShowcaseBay && !isShowcaseVolcano;
            if (inOriginSafe)
            {
                if (h < 0.42f) h = Mathf.Lerp(0.46f, h, distOrigin / 5.2f);
                if (h > 0.66f) h = Mathf.Lerp(0.54f, h, distOrigin / 5.2f);
            }

            int elevation;
            HexBiome biome;

            float volcThreshold = preset == WorldBiomePreset.VolcanicCaldera ? 0.64f : 0.78f;
            bool isVolcanoCenter = (q == 3 && r == 3) || (volcNoise > volcThreshold && mountainRidge > 0.56f && !inOriginSafe && !isShowcaseBay);
            bool isVolcanoSlope = isShowcaseVolcano || (volcNoise > volcThreshold - 0.06f && mountainRidge > 0.48f && !inOriginSafe && !isShowcaseBay);

            // Check dramatic fault-line RAVINE, COASTAL NAVAL BAY, VOLCANOES, EXTREME MOUNTAINS, BADLANDS, SWAMPS, DUNES
            float ravineWidth = (preset == WorldBiomePreset.DesertCanyon || preset == WorldBiomePreset.StormShattered) ? 0.048f : 0.036f;
            if (isShowcaseBay)
            {
                elevation = 0;
                biome = (r <= -4 || (q == -2 && r == -3)) ? HexBiome.DeepOcean : HexBiome.Water;
            }
            else if (isVolcanoCenter)
            {
                elevation = (q == 3 && r == 3) ? 8 : Mathf.Clamp(8 + Mathf.RoundToInt((volcNoise - volcThreshold) * 28f), 8, 12);
                biome = HexBiome.Volcano;
            }
            else if (isVolcanoSlope)
            {
                elevation = isShowcaseVolcano ? 5 : Mathf.Clamp(5 + Mathf.RoundToInt(mountainRidge * 4f), 4, 9);
                biome = (Hash01(seed, q, r, 887u) > 0.55f) ? HexBiome.LavaFlow : HexBiome.Highland;
            }
            else if (!inOriginSafe && faultDist < ravineWidth && h > 0.34f)
            {
                float depth01 = 1f - (faultDist / ravineWidth);
                elevation = depth01 > 0.68f ? -4 : (depth01 > 0.42f ? -3 : (depth01 > 0.20f ? -2 : -1));
                biome = HexBiome.Ravine;
            }
            else if (h < 0.24f)
            {
                elevation = 0;
                biome = HexBiome.DeepOcean;
            }
            else if (h < 0.34f)
            {
                elevation = 0;
                biome = HexBiome.Water;
            }
            else if (mountainRidge > 0.64f && h > 0.62f && !inOriginSafe)
            {
                // Extreme jagged alpine mountains (Lv 7..14)!
                float peak01 = Mathf.Clamp01((h - 0.60f) / 0.30f);
                elevation = Mathf.Clamp(7 + Mathf.RoundToInt(peak01 * 7f), 7, 14);
                biome = (elevation >= 9 || temp < 0.46f || preset == WorldBiomePreset.FrozenPeaks) ? HexBiome.SnowPeak : HexBiome.Highland;
            }
            else if (moisture > 0.66f && h < 0.48f && temp > 0.34f && !inOriginSafe)
            {
                elevation = 1;
                biome = HexBiome.Swamp;
            }
            else if (temp > 0.64f && moisture < 0.42f && h >= 0.50f && h < 0.72f)
            {
                elevation = Mathf.Clamp(3 + Mathf.RoundToInt((h - 0.50f) * 14f), 3, 6);
                biome = HexBiome.Badlands;
            }
            else if ((moisture < 0.37f || preset == WorldBiomePreset.DesertCanyon) && h < 0.66f)
            {
                elevation = Mathf.Clamp(1 + Mathf.RoundToInt(duneWave * 4f), 1, 5);
                biome = duneWave > 0.52f ? HexBiome.SandDune : HexBiome.Sand;
            }
            else if (h < 0.42f)
            {
                elevation = 1;
                biome = moisture < 0.50f ? HexBiome.Sand : HexBiome.Grass;
            }
            else if (h < 0.55f)
            {
                elevation = 2;
                biome = HexBiome.Grass;
            }
            else if (h < 0.66f)
            {
                elevation = 3;
                biome = temp < 0.26f ? HexBiome.Highland : HexBiome.Grass;
            }
            else if (h < 0.76f)
            {
                elevation = 4 + (mountainRidge > 0.50f ? 2 : 0);
                biome = (temp < 0.34f) ? HexBiome.SnowPeak : HexBiome.Highland;
            }
            else
            {
                elevation = Mathf.Clamp(6 + Mathf.RoundToInt((h - 0.74f) * 20f), 6, 12);
                biome = (temp < 0.52f || preset == WorldBiomePreset.FrozenPeaks) ? HexBiome.SnowPeak : HexBiome.Highland;
            }

            // Slot 2 Terrain Props: Forests, Boulders, and Industrial Smog-Emitting Ruined Buildings
            float propRoll = Hash01(seed, q, r, 709u);
            float forestNoise = Fbm(seed, nx * 1.9f, nz * 1.9f, 409u, 2);
            bool hasForest = false;
            bool hasBoulder = false;
            bool hasBuilding = false;
            HexTerrainProp terrainProp = HexTerrainProp.None;

            if ((biome == HexBiome.Grass || biome == HexBiome.Swamp) && elevation >= 1 && elevation <= 3)
            {
                if (moisture > 0.42f && forestNoise > 0.48f && propRoll < 0.40f && distOrigin > 2.2f)
                {
                    hasForest = true;
                    biome = HexBiome.Forest;
                    terrainProp = HexTerrainProp.PineForest;
                }
            }

            bool canHostProp = biome != HexBiome.Water && biome != HexBiome.DeepOcean && biome != HexBiome.Ravine &&
                               biome != HexBiome.Volcano && biome != HexBiome.LavaFlow;
            if (terrainProp == HexTerrainProp.None && canHostProp && elevation <= 6 && distOrigin > 2.0f)
            {
                if (propRoll > 0.915f && elevation >= 1 && elevation <= 4)
                {
                    hasBuilding = true;
                    terrainProp = HexTerrainProp.RuinedBuilding;
                }
                else if (propRoll > 0.84f)
                {
                    hasBoulder = true;
                    terrainProp = HexTerrainProp.Boulder;
                }
            }

            // Guarantee showcase ruined industrial bunker right near origin for immediate cover + smog testing!
            if ((q == -1 && r == 0) || (q == 2 && r == -2))
            {
                if (canHostProp)
                {
                    hasForest = false;
                    hasBoulder = false;
                    hasBuilding = true;
                    terrainProp = HexTerrainProp.RuinedBuilding;
                }
            }

            // Apply persistent Natural Disaster & Underground Tunnel mutations!
            bool hasTunnelMound = false;
            if (Mutations.TryGetValue(new Vector2Int(q, r), out HexTileMutation mut))
            {
                elevation = Mathf.Clamp(elevation + mut.ElevationDelta, -4, 14);
                if (mut.HasBiomeOverride) biome = mut.BiomeOverride;
                if (mut.StripProps)
                {
                    hasForest = false;
                    hasBoulder = false;
                    hasBuilding = false;
                    terrainProp = HexTerrainProp.None;
                }
                hasTunnelMound = mut.HasTunnelMound;
            }

            // Apply live 4-Season terraforming (Winter freezes shallow water into crossable FrozenIce & drops snowline; Summer melts snow!)
            if (ActiveSeason == WorldSeason.Winter)
            {
                if (biome == HexBiome.Water)
                    biome = HexBiome.FrozenIce;
                else if (biome == HexBiome.Highland && elevation >= 4)
                    biome = HexBiome.SnowPeak;
                else if (biome == HexBiome.Grass && elevation >= 3 && !hasForest)
                    biome = HexBiome.SnowPeak;
            }
            else if (ActiveSeason == WorldSeason.Summer)
            {
                if (biome == HexBiome.SnowPeak && elevation < 9)
                    biome = HexBiome.Highland;
            }

            bool hasObjective = false;
            bool canHostObj = biome != HexBiome.Water && biome != HexBiome.DeepOcean && biome != HexBiome.Ravine &&
                              biome != HexBiome.Volcano && biome != HexBiome.LavaFlow && elevation <= 6 && terrainProp == HexTerrainProp.None;
            if (canHostObj)
            {
                int cq = FloorDiv(q, ChunkSize);
                int cr = FloorDiv(r, ChunkSize);
                int objQ = cq * ChunkSize + (int)(HashHex(seed, cq, cr, 911u) % ChunkSize);
                int objR = cr * ChunkSize + (int)(HashHex(seed, cq, cr, 977u) % ChunkSize);
                if (q == objQ && r == objR && ((cq + cr) & 1) == 0)
                    hasObjective = true;
            }

            return new HexTileData
            {
                Q = q,
                R = r,
                Elevation = elevation,
                Biome = biome,
                TerrainProp = terrainProp,
                HasForest = hasForest,
                HasBoulder = hasBoulder,
                HasBuilding = hasBuilding,
                HasObjective = hasObjective,
                HasTunnelMound = hasTunnelMound,
                TreeVariant = (int)(HashHex(seed, q, r, 331u) % 3u)
            };
        }
    }
}
