using System.Collections.Generic;
using UnityEngine;

namespace FactionCommand.World
{
    /// <summary>How big a blast is. Higher tiers dig deeper craters and wreck cover further out.</summary>
    public enum BlastTier
    {
        Grenade = 1,     // frag grenades, breach charges: ground-zero cover only, no crater
        Shell = 2,       // tank main cannon, deck guns: small crater, cover wrecked at ground zero
        Artillery = 3,   // artillery shells: crater, forest/bunkers in the first ring torn apart
        Orbital = 4      // orbital lance / bombardment: deep crater, two rings of cover flattened
    }

    /// <summary>One hex changed by a blast, so turn resolution can log or replicate it.</summary>
    public struct BlastHexChange
    {
        public Vector2Int Hex;
        public HexTileMutation Mutation;
    }

    /// <summary>
    /// Deterministic "terraform on impact" for explosions (grenades, shells, artillery, orbital strikes).
    /// Reuses the same persistent <see cref="HexMath.Mutations"/> layer as Natural Disasters.
    ///
    /// Determinism contract (for simultaneous turn resolution / network replay):
    ///   • <see cref="ComputeImpact"/> is a pure function of (current HexMath tile state, impact hex, tier, salt).
    ///     It uses only HexMath.HashHex rolls, never UnityEngine.Random or time.
    ///   • Two clients that apply the same impacts in the same order end up with identical terrain.
    ///   • Pass a salt that both clients agree on (e.g. battleRound * 1000 + shotIndex) so repeated hits on one hex vary.
    ///
    /// DESIGN GUESS v1 (owner to confirm):
    ///   • Ground zero always loses its cover prop (forest, boulder, bunker). Bunkers become Badlands rubble.
    ///   • Shell+ digs a crater: ground zero drops 1 level (2 for Orbital), never below Lv 1, and becomes Badlands.
    ///   • Artillery+ wrecks forest and bunkers in ring 1 (boulders survive ~half the time); Orbital also strips ring 2 forests
    ///     and scorches ring-1 grass to Badlands.
    ///   • Water, ocean, ice, lava, volcano and ravine hexes don't change shape.
    /// </summary>
    public static class ExplosionTerraform
    {
        private const uint SaltRing = 7211u;

        public static int RadiusFor(BlastTier tier) => tier >= BlastTier.Orbital ? 2 : (tier >= BlastTier.Artillery ? 1 : 0);

        /// <summary>Maps an existing manual weapon's splash radius (metres) to a blast tier.</summary>
        public static BlastTier TierForSplash(float splashRadius)
        {
            if (splashRadius >= 2.2f) return BlastTier.Orbital;
            if (splashRadius >= 1.0f) return BlastTier.Shell;
            return BlastTier.Grenade;
        }

        /// <summary>Pure: works out what a blast at <paramref name="impactHex"/> would change, without changing anything.</summary>
        public static List<BlastHexChange> ComputeImpact(long seed, WorldBiomePreset preset, Vector2Int impactHex, BlastTier tier, int salt)
        {
            var changes = new List<BlastHexChange>();
            int radius = RadiusFor(tier);
            for (int dq = -radius; dq <= radius; dq++)
            {
                for (int dr = Mathf.Max(-radius, -dq - radius); dr <= Mathf.Min(radius, -dq + radius); dr++)
                {
                    Vector2Int hex = new Vector2Int(impactHex.x + dq, impactHex.y + dr);
                    int ring = HexMath.HexDistance(impactHex, hex);
                    HexTileData cur = HexMath.SampleTile(seed, preset, hex.x, hex.y);
                    uint roll = HexMath.HashHex(seed ^ salt, hex.x, hex.y, SaltRing) % 100u;
                    if (TryBlastHex(cur, ring, tier, roll, out HexTileMutation m))
                        changes.Add(new BlastHexChange { Hex = hex, Mutation = m });
                }
            }
            return changes;
        }

        /// <summary>Applies precomputed changes to HexMath.Mutations and returns the chunks that need rebuilding.</summary>
        public static HashSet<Vector2Int> ApplyChanges(List<BlastHexChange> changes)
        {
            var chunks = new HashSet<Vector2Int>();
            for (int i = 0; i < changes.Count; i++)
            {
                HexMath.ApplyMutation(changes[i].Hex, changes[i].Mutation);
                chunks.Add(new Vector2Int(
                    HexMath.FloorDiv(changes[i].Hex.x, HexMath.ChunkSize),
                    HexMath.FloorDiv(changes[i].Hex.y, HexMath.ChunkSize)));
            }
            return chunks;
        }

        /// <summary>
        /// The call turn resolution should use: compute + apply a blast at a world position, then rebuild the
        /// touched chunks and re-snap units if a world is given. Pass world = null to change terrain state only
        /// (e.g. resolve a whole turn, then rebuild once with <see cref="InfiniteHexWorld.RebuildChunksAndUnits"/>).
        /// </summary>
        public static List<BlastHexChange> ApplyImpact(Vector3 impactWorld, BlastTier tier, int salt, long seed, WorldBiomePreset preset, InfiniteHexWorld world)
        {
            Vector2Int hex = HexMath.WorldToHex(impactWorld);
            List<BlastHexChange> changes = ComputeImpact(seed, preset, hex, tier, salt);
            HashSet<Vector2Int> chunks = ApplyChanges(changes);
            if (world != null && chunks.Count > 0) world.RebuildChunksAndUnits(chunks);
            if (world != null && world.Bases != null)
            {
                int dmg = tier >= BlastTier.Orbital ? 12 : (tier >= BlastTier.Artillery ? 8 : 5);
                int r = RadiusFor(tier);
                for (int dq = -r; dq <= r; dq++)
                    for (int dr = Mathf.Max(-r, -dq - r); dr <= Mathf.Min(r, -dq + r); dr++)
                        world.Bases.DamageRoadAt(new Vector2Int(hex.x + dq, hex.y + dr), dmg, out _);
            }
            return changes;
        }

        /// <summary>Convenience overload using the live world's seed and preset.</summary>
        public static List<BlastHexChange> ApplyImpact(Vector3 impactWorld, BlastTier tier, int salt, InfiniteHexWorld world)
        {
            if (world == null) return new List<BlastHexChange>();
            return ApplyImpact(impactWorld, tier, salt, world.ActiveSeed, world.ActivePreset, world);
        }

        private static bool TryBlastHex(HexTileData cur, int ring, BlastTier tier, uint roll, out HexTileMutation m)
        {
            m = default;
            bool immune = cur.Biome == HexBiome.Water || cur.Biome == HexBiome.DeepOcean || cur.Biome == HexBiome.FrozenIce ||
                          cur.Biome == HexBiome.LavaFlow || cur.Biome == HexBiome.Volcano || cur.Biome == HexBiome.Ravine;
            if (immune) return false;

            if (ring == 0)
            {
                m.StripProps = cur.HasCoverTerrain || cur.HasForest;
                if (cur.HasBuilding || tier >= BlastTier.Shell)
                {
                    m.HasBiomeOverride = true;
                    m.BiomeOverride = HexBiome.BattlefieldScar; // scorched cratered earth
                    if (cur.HasBuilding)
                    {
                        m.HasCoverOverride = true;
                        m.CoverOverride = DeployableCoverType.BrickPile;
                    }
                }
                if (tier >= BlastTier.Shell && cur.Elevation > 1)
                {
                    int depth = tier >= BlastTier.Orbital ? 2 : 1;
                    m.ElevationDelta = -Mathf.Min(depth, cur.Elevation - 1);
                }
                return m.StripProps || m.HasBiomeOverride || m.ElevationDelta != 0;
            }

            if (ring == 1 && tier >= BlastTier.Artillery)
            {
                bool wreck = cur.HasForest || cur.HasBuilding || (cur.HasBoulder && roll < 50u);
                if (wreck) m.StripProps = true;
                if (cur.HasBuilding)
                {
                    m.HasBiomeOverride = true;
                    m.BiomeOverride = HexBiome.BattlefieldScar;
                }
                else if (tier >= BlastTier.Orbital && (cur.Biome == HexBiome.Grass || cur.Biome == HexBiome.Meadow || cur.Biome == HexBiome.Forest || cur.Biome == HexBiome.Farmland))
                {
                    m.HasBiomeOverride = true;
                    m.BiomeOverride = HexBiome.BattlefieldScar; // scorched battlefield scar
                }
                return m.StripProps || m.HasBiomeOverride;
            }

            if (ring == 2 && tier >= BlastTier.Orbital)
            {
                if (cur.HasForest && roll < 70u)
                {
                    m.StripProps = true;
                    return true;
                }
            }
            return false;
        }
    }
}
