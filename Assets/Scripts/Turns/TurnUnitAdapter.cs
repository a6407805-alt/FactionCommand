using System.Collections.Generic;
using UnityEngine;
using FactionCommand.Factions;
using FactionCommand.Units;
using FactionCommand.World;

namespace FactionCommand.Turns
{
    /// <summary>Converts war-table objects (units, terrain, weather) into the pure resolver's snapshots and back.</summary>
    public static class TurnUnitAdapter
    {
        public static SimVec3 ToSim(Vector3 v) => new SimVec3(v.x, v.y, v.z);
        public static Vector3 ToUnity(SimVec3 v) => new Vector3(v.x, v.y, v.z);
        public static HexKey ToKey(Vector2Int h) => new HexKey(h.x, h.y);
        public static Vector2Int ToHex(HexKey k) => new Vector2Int(k.q, k.r);

        /// <summary>Height of the body centre above the unit's feet: where rounds aim and hit.</summary>
        public static float BodyCentreHeight(TacticalUnitController u)
        {
            if (u == null || u.Profile == null) return 0.45f;
            if (u.Profile.domainLayer == UnitDomainLayer.Air || u.Profile.domainLayer == UnitDomainLayer.Space) return 0f;
            switch (u.Profile.unitClass)
            {
                case UnitClass.Tank:   return 0.45f;
                case UnitClass.Walker: return 0.9f;
                case UnitClass.Naval:  return 0.4f;
                default:
                    if (u.Stance == UnitStance.ProneInCover) return 0.18f;
                    if (u.Stance == UnitStance.InCover) return 0.32f;
                    return 0.45f;
            }
        }

        /// <summary>GUESS: hit sphere radius per class (metres).</summary>
        public static float HitRadius(TacticalUnitController u)
        {
            if (u == null || u.Profile == null) return 0.5f;
            switch (u.Profile.unitClass)
            {
                case UnitClass.Tank:        return 1.1f;
                case UnitClass.Walker:      return 0.9f;
                case UnitClass.Air:         return 1.2f;
                case UnitClass.Space:       return 2.0f;
                case UnitClass.Naval:       return 1.3f;
                case UnitClass.Underground: return 0.8f;
                default:
                    if (u.Stance == UnitStance.ProneInCover) return 0.28f; // prone and in cover: much harder to hit
                    if (u.Stance == UnitStance.InCover) return 0.38f;
                    return 0.5f;
            }
        }

        public static Vector3 BodyCentre(TacticalUnitController u)
            => u.transform.position + Vector3.up * BodyCentreHeight(u);

        public static bool IsMarksman(TacticalUnitController u)
        {
            if (u == null || u.Profile == null) return false;
            string key = ((u.Profile.id ?? "") + " " + (u.Profile.name ?? "") + " " + (u.Profile.role ?? "")).ToLowerInvariant();
            return key.Contains("sniper") || key.Contains("marksman");
        }

        /// <summary>
        /// Ballistics for the unit's main weapon: damage, splash and shots come from LayerCombatRules; speed, drag
        /// and aim time are added here. DESIGN GUESS v1: tabletop-scaled speeds so drop and wind read on the board.
        /// </summary>
        public static WeaponBallistics PrimaryBallistics(TacticalUnitController u)
        {
            ManualWeaponSpec spec = LayerCombatRules.GetManualWeapon(u);
            var w = new WeaponBallistics
            {
                label = spec.Label,
                damage = spec.Damage,
                splashRadius = spec.SplashRadius,
                splashDamage = spec.SplashDamage,
                maxRange = spec.MaxRange,
                shotsPerTurn = Mathf.Max(1, spec.ShotsPerRound),
            };

            if (u != null && u.Profile != null && !string.IsNullOrEmpty(u.Profile.rosterId))
            {
                RosterUnitSpec rSpec = RosterCatalogRules.GetById(u.Profile.rosterId);
                if (rSpec != null)
                {
                    w.specialty = rSpec.weaponSpecialty;
                    w.muzzleSpeed = rSpec.weaponMuzzleSpeed > 0f ? rSpec.weaponMuzzleSpeed : 140f;
                    w.drag = rSpec.weaponDrag;
                    w.windupSeconds = Mathf.Max(0.2f, rSpec.weaponWindup);
                    w.isBeam = rSpec.isBeam;
                    w.gravityScale = rSpec.isBeam ? 0f : 1f;
                    w.burnTurns = rSpec.burnTurns;
                    if (!rSpec.canFireWeapon) { w.damage = 0; w.shotsPerTurn = 0; }
                    int airWxRoster = LayerCombatRules.AirWeatherSeverity(u);
                    if (airWxRoster > 0) w.windupSeconds += airWxRoster >= 2 ? 0.6f : 0.3f;
                    return w;
                }
            }

            if (IsMarksman(u))
            {
                w.label = "SNIPER RIFLE";
                w.damage = 6; w.splashRadius = 0f; w.splashDamage = 0;
                w.muzzleSpeed = 220f; w.drag = 0.05f; w.windupSeconds = 1.4f; w.maxRange = 150f; w.shotsPerTurn = 2;
                return w;
            }

            UnitDomainLayer layer = u.Profile.domainLayer;
            if (layer == UnitDomainLayer.Space)
            {
                w.isBeam = true; w.muzzleSpeed = 3000f; w.gravityScale = 0f; w.drag = 0f; w.windupSeconds = 1.6f;
                return w;
            }

            switch (u.Profile.unitClass)
            {
                case UnitClass.Tank:        w.muzzleSpeed = 95f;  w.drag = 0.04f; w.windupSeconds = 1.1f; break;
                case UnitClass.Walker:      w.muzzleSpeed = 110f; w.drag = 0.06f; w.windupSeconds = 0.9f; break;
                case UnitClass.Naval:       w.muzzleSpeed = 90f;  w.drag = 0.04f; w.windupSeconds = 1.2f; break;
                case UnitClass.Air:         w.muzzleSpeed = 150f; w.drag = 0.08f; w.windupSeconds = 0.5f; break;
                case UnitClass.Underground: w.muzzleSpeed = 60f;  w.drag = 0.10f; w.windupSeconds = 1.0f; break;
                default:                    w.muzzleSpeed = 140f; w.drag = 0.08f; w.windupSeconds = 0.6f; break; // rifle burst
            }

            // Air units aim slower inside cloud (GUESS: +0.3 s fair cloud, +0.6 s dark cloud or storm), so they fire later in the timeline.
            int airWeather = LayerCombatRules.AirWeatherSeverity(u);
            if (airWeather > 0) w.windupSeconds += airWeather >= 2 ? 0.6f : 0.3f;
            return w;
        }

        /// <summary>Frag grenade (infantry with grenade capability). Matches existing 4 damage / 2.2m blast.</summary>
        public static WeaponBallistics GrenadeBallistics(TacticalUnitController u)
        {
            if (u == null || u.Profile == null || u.Profile.unitClass != UnitClass.Infantry) return null;
            if (!u.Profile.canFireWeapon) return null;
            if (!string.IsNullOrEmpty(u.Profile.rosterId))
            {
                RosterUnitSpec rSpec = RosterCatalogRules.GetById(u.Profile.rosterId);
                if (rSpec != null && !rSpec.canThrowGrenade) return null;
            }
            return new WeaponBallistics
            {
                label = "FRAG GRENADE", damage = 4, splashRadius = 2.2f, splashDamage = 4,
                muzzleSpeed = GrenadeThrowSpeed, gravityScale = 11.4f / 9.81f, drag = 0.25f,
                windupSeconds = 0.8f, maxRange = 40f, maxFlightSeconds = 4f, shotsPerTurn = 3,
                isGrenade = true, specialty = UnitTargetClass.Infantry
            };
        }

        public const float GrenadeThrowSpeed = 9.8f;

        public static SimUnit Snapshot(TacticalUnitController u, int ownerPlayerId)
        {
            return new SimUnit
            {
                unitId = u.UnitId,
                teamId = u.TeamId,
                ownerPlayerId = ownerPlayerId,
                name = u.DisplayName,
                rosterId = u.Profile.rosterId ?? "",
                unitClass = (int)u.Profile.unitClass,
                layer = (int)u.Profile.domainLayer,
                targetClass = u.Profile.targetClass,
                weaponSpecialty = u.Profile.weaponSpecialty,
                unitCostValue = u.Profile.unitCostValue > 0 ? u.Profile.unitCostValue : (u.Profile.pointsCost > 0 ? u.Profile.pointsCost : 100),
                veterancyXp = u.VeterancyXp,
                veterancyRank = u.VeterancyRank,
                rank3Perk = u.Profile.rank3Perk,
                firstHitResistUsed = u.FirstHitResistUsed,
                burnTurnsRemaining = u.BurnTurnsRemaining,
                canFireWeapon = u.Profile.canFireWeapon,
                isCombatEngineer = u.Profile.roleTag == (int)UnitRoleTag.CombatEngineer,
                burrowed = u.Stance == UnitStance.Burrowed,
                hex = ToKey(u.AnchorHex),
                position = ToSim(BodyCentre(u)),
                hitRadius = HitRadius(u),
                hp = u.CurrentWounds,
                maxHp = u.MaxWounds,
                primary = PrimaryBallistics(u),
                grenade = GrenadeBallistics(u)
            };
        }

        /// <summary>
        /// Weather, global breeze vector, and jet streams from the live weather system.
        /// Wind strength from WeatherAndWindSystem bends shells and grenades while jet streams carve high-speed air lanes.
        /// </summary>
        public static BattleEnvironment CurrentEnvironment()
        {
            var env = new BattleEnvironment { mapBounds = HexMath.ActiveMapBounds };
            WeatherAndWindSystem w = WeatherAndWindSystem.Instance;
            if (w == null) return env;
            env.weather = (int)w.CurrentWeather;
            Vector3 windVec = w.WindVector * Mathf.Lerp(1.5f, 8.5f, Mathf.Clamp01(w.WindStrength));
            env.windX = windVec.x;
            env.windZ = windVec.z;
            env.jetStream = w.JetStream != null ? w.JetStream.Clone() : new JetStreamField();
            return env;
        }
    }

    /// <summary>Terrain height from the hex map (same sampler the chunk builder uses, including craters and mutations).</summary>
    public sealed class HexTerrainQuery : ITerrainQuery
    {
        private readonly long _seed;
        private readonly WorldBiomePreset _preset;
        private readonly Dictionary<Vector2Int, float> _cache = new Dictionary<Vector2Int, float>();

        public HexTerrainQuery(long seed, WorldBiomePreset preset) { _seed = seed; _preset = preset; }

        public float GroundHeightAt(float x, float z)
        {
            Vector2Int hex = HexMath.WorldToHex(new Vector3(x, 0f, z));
            if (!_cache.TryGetValue(hex, out float h))
            {
                h = HexMath.SampleTile(_seed, _preset, hex.x, hex.y).TopY;
                _cache[hex] = h;
            }
            return h;
        }
    }

    /// <summary>World position of a unit's body centre on a hex and layer.</summary>
    public sealed class WorldHexPositioner : IHexPositioner, IHexCoordinateLookup
    {
        private readonly long _seed;
        private readonly WorldBiomePreset _preset;
        private readonly Dictionary<int, TacticalUnitController> _units;

        public WorldHexPositioner(long seed, WorldBiomePreset preset, Dictionary<int, TacticalUnitController> units)
        {
            _seed = seed; _preset = preset; _units = units;
        }

        public HexKey HexAt(SimVec3 worldPos) => TurnUnitAdapter.ToKey(HexMath.WorldToHex(TurnUnitAdapter.ToUnity(worldPos)));

        public SimVec3 PositionFor(SimUnit unit, HexKey hex, int layer)
        {
            HexTileData tile = HexMath.SampleTile(_seed, _preset, hex.q, hex.r);
            float y = HexMath.GetDomainWorldY((UnitDomainLayer)layer, tile.TopY);
            float centre = 0.45f;
            if (_units != null && _units.TryGetValue(unit.unitId, out TacticalUnitController u)) centre = TurnUnitAdapter.BodyCentreHeight(u);
            if (layer == (int)UnitDomainLayer.Air || layer == (int)UnitDomainLayer.Space) centre = 0f;
            Vector3 p = HexMath.HexToWorld(hex.q, hex.r, y + centre);
            return TurnUnitAdapter.ToSim(p);
        }
    }
}
