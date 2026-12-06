using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using FactionCommand.Core;
using FactionCommand.Factions;
using FactionCommand.Menu;
using FactionCommand.Units;

namespace FactionCommand.World
{
    /// <summary>
    /// Artillery barrage: shells rain onto a target hex in a seeded spread, each one cratering the ground and wrecking
    /// cover through <see cref="ExplosionTerraform"/>. The shell landing spots are deterministic (world seed + target
    /// hex + salt), so a turn-resolution system can call <see cref="ComputeShellImpacts"/> and get identical results
    /// on every client. The animation is presentation only.
    ///
    /// DESIGN GUESS v1 (owner to confirm): 5 shells per barrage, landing within 2 hexes of the target,
    /// 3 damage to enemy Ground/Naval/surfaced units within 1.6 m of each shell. Terrain changes land on impact.
    /// </summary>
    public class ArtilleryStrikeSystem : MonoBehaviour
    {
        public static ArtilleryStrikeSystem Instance { get; private set; }

        public const int ShellsPerBarrage = 5;
        public const int ShellDamage = 3;
        public const float ShellDamageRadius = 1.6f;

        private Material _matShell;
        private Material _matBlast;
        private Material _matSmoke;
        private Transform _vfxRoot;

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
            if (_vfxRoot != null) return;
            _vfxRoot = new GameObject("ArtilleryVfx").transform;
            _vfxRoot.SetParent(transform, false);
            _matShell = FactionCommandPalette.CreateUrpLit("ArtilleryShell", FactionCommandPalette.CommandSteel, 0.6f, 0.5f);
            _matBlast = FactionCommandPalette.CreateUrpLit("ArtilleryBlast", FactionCommandPalette.HexLavaGlow, 0.1f, 0.4f, FactionCommandPalette.HexLavaGlow * 3.2f);
            _matSmoke = FactionCommandPalette.CreateUrpLit("ArtillerySmoke", FactionCommandPalette.SmogCloud, 0.02f, 0.10f);
        }

        public void ResetForWorld()
        {
            EnsureInitialized();
            StopAllCoroutines();
            for (int i = _vfxRoot.childCount - 1; i >= 0; i--)
                Destroy(_vfxRoot.GetChild(i).gameObject);
        }

        /// <summary>Pure and deterministic: the hexes a barrage on <paramref name="targetHex"/> will hit, in firing order.</summary>
        public static List<Vector2Int> ComputeShellImpacts(long seed, Vector2Int targetHex, int salt, int shells = ShellsPerBarrage)
        {
            var hits = new List<Vector2Int>(shells);
            hits.Add(targetHex); // the first round is always on target
            for (int i = 1; i < shells; i++)
            {
                uint h = HexMath.HashHex(seed ^ salt, targetHex.x * 17 + i, targetHex.y, 8807u);
                int ring = 1 + (int)(h % 2u);                 // 1 or 2 hexes off target
                Vector2Int hex = targetHex;
                for (int s = 0; s < ring; s++)
                    hex += HexMath.AxialDirections[(int)((h >> (4 + s * 3)) % 6u)];
                hits.Add(hex);
            }
            return hits;
        }

        /// <summary>Fires an animated barrage. Each shell terraforms the moment it lands.</summary>
        public void CallBarrage(Vector2Int targetHex, int salt, InfiniteHexWorld world, int attackerTeam = 0)
        {
            if (world == null) return;
            EnsureInitialized();
            List<Vector2Int> impacts = ComputeShellImpacts(world.ActiveSeed, targetHex, salt);
            StartCoroutine(AnimateBarrage(impacts, salt, world, attackerTeam));
        }

        private IEnumerator AnimateBarrage(List<Vector2Int> impacts, int salt, InfiniteHexWorld world, int attackerTeam)
        {
            int totalHits = 0;
            int totalChanged = 0;
            for (int i = 0; i < impacts.Count; i++)
            {
                Vector2Int hex = impacts[i];
                HexTileData tile = HexMath.SampleTile(world.ActiveSeed, world.ActivePreset, hex.x, hex.y);
                Vector3 ground = HexMath.HexToWorld(hex.x, hex.y, tile.TopY);

                // Incoming shell: drops steeply from high above with a slight lean.
                GameObject shell = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                Destroy(shell.GetComponent<Collider>());
                shell.name = "ArtilleryShell";
                shell.transform.SetParent(_vfxRoot, false);
                shell.transform.localScale = new Vector3(0.12f, 0.28f, 0.12f);
                shell.GetComponent<Renderer>().sharedMaterial = _matShell;
                Vector3 start = ground + new Vector3(-3f, 18f, -2f);
                float t = 0f;
                while (t < 0.55f)
                {
                    t += Time.deltaTime;
                    float f = Mathf.Clamp01(t / 0.55f);
                    shell.transform.position = Vector3.Lerp(start, ground, f * f);
                    shell.transform.up = (start - ground).normalized;
                    yield return null;
                }
                Destroy(shell);

                // Impact: terrain first (state), then damage, then the show.
                List<BlastHexChange> changes = ExplosionTerraform.ApplyImpact(ground, BlastTier.Artillery, salt * 31 + i, world);
                totalChanged += changes.Count;
                totalHits += DamageNear(world, ground, attackerTeam);
                FindFirstObjectByType<WarTableBackdrop>()?.AddCameraShake(0.5f);
                StartCoroutine(AnimateBlast(ground));

                yield return new WaitForSeconds(0.22f);
            }

            string msg = $"ARTILLERY BARRAGE: {impacts.Count} SHELLS, {totalChanged} HEXES CRATERED OR STRIPPED OF COVER";
            if (totalHits > 0) msg += $", {totalHits} ENEMY HIT(S) (-{ShellDamage} HP)";
            world.NotifyFeedback(msg + "!");
        }

        private static int DamageNear(InfiniteHexWorld world, Vector3 pos, int attackerTeam)
        {
            int hits = 0;
            for (int i = 0; i < world.Units.Count; i++)
            {
                TacticalUnitController u = world.Units[i];
                if (u == null || u.TeamId == attackerTeam) continue;
                UnitDomainLayer layer = u.CurrentLayer;
                if (layer == UnitDomainLayer.Air || layer == UnitDomainLayer.Space) continue;
                if (layer == UnitDomainLayer.Subterranean && u.Stance == UnitStance.Burrowed) continue;
                if (Vector3.Distance(u.transform.position, pos) <= ShellDamageRadius)
                {
                    u.ApplyHazardDamage(ShellDamage, "ARTILLERY SHELL");
                    hits++;
                }
            }
            return hits;
        }

        private IEnumerator AnimateBlast(Vector3 pos)
        {
            GameObject blast = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(blast.GetComponent<Collider>());
            blast.name = "ArtilleryBlast";
            blast.transform.SetParent(_vfxRoot, false);
            blast.transform.position = pos + Vector3.up * 0.3f;
            blast.GetComponent<Renderer>().sharedMaterial = _matBlast;

            var smoke = new List<Transform>();
            for (int i = 0; i < 5; i++)
            {
                GameObject s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(s.GetComponent<Collider>());
                s.transform.SetParent(_vfxRoot, false);
                float a = i * 1.2566f;
                s.transform.position = pos + new Vector3(Mathf.Cos(a) * 0.35f, 0.25f, Mathf.Sin(a) * 0.35f);
                s.transform.localScale = Vector3.one * 0.3f;
                s.GetComponent<Renderer>().sharedMaterial = _matSmoke;
                smoke.Add(s.transform);
            }

            float t = 0f;
            while (t < 1.6f)
            {
                t += Time.deltaTime;
                float fb = Mathf.Clamp01(t / 0.4f);
                if (blast != null)
                {
                    blast.transform.localScale = Vector3.one * Mathf.Max(0.05f, Mathf.Sin(fb * Mathf.PI) * 2.2f);
                    if (fb >= 1f) Destroy(blast);
                }
                for (int i = 0; i < smoke.Count; i++)
                {
                    smoke[i].position += (Vector3.up * 0.9f + (smoke[i].position - pos).normalized * 0.4f) * Time.deltaTime;
                    smoke[i].localScale = Vector3.one * Mathf.Lerp(0.3f, 0.9f, t / 1.6f) * (1f - Mathf.Clamp01((t - 1.1f) / 0.5f));
                }
                yield return null;
            }
            for (int i = 0; i < smoke.Count; i++) Destroy(smoke[i].gameObject);
        }
    }
}
