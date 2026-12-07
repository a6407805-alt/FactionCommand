using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using FactionCommand.Core;
using FactionCommand.Factions;
using FactionCommand.Turns;
using FactionCommand.World;

namespace FactionCommand.Units
{
    public enum UnitStance
    {
        Standing = 0,
        InCover = 1,
        ProneInCover = 2,
        Braced = 3,
        HoverOverwatch = 4,
        Burrowed = 5,
        Surfaced = 6,
        NavalBroadside = 7
    }

    /// <summary>
    /// Slot 3 animated 3D tabletop unit controller supporting Infantry, Tanks, Walkers, Air Gunships, and Space Cruisers.
    /// Drives articulated animations (idle breathing, hex movement stride/banking, crouched cover, prone cover,
    /// turret rotation, weapon firing + tracers, and orbital lance beams) and enforces domain altitude + footprint rules.
    /// </summary>
    public class TacticalUnitController : MonoBehaviour
    {
        public UnitProfile Profile { get; private set; }
        /// <summary>Stable id shared by every machine in a match (assigned in spawn order); used by turn orders and results.</summary>
        public int UnitId { get; private set; } = -1;
        public string DisplayName => Profile != null ? Profile.name : name;
        public int TeamId { get; private set; } // 0 = Player, 1 = Enemy AI
        public Vector2Int AnchorHex { get; private set; }
        public int Facing { get; private set; } // 0..5 axial direction
        public UnitStance Stance { get; private set; } = UnitStance.Standing;
        public bool IsMoving { get; private set; }
        public bool IsFiring { get; private set; }
        public bool IsSelected { get; private set; }
        public int MaxWounds { get; private set; } = 10;
        public int CurrentWounds { get; private set; } = 10;
        public int MaxActionsPerTurn => 1;
        public int ActionsRemaining { get; private set; } = 1;
        public bool CanActThisTurn => ActionsRemaining > 0;
        public int CurrentElevationLayer { get; private set; } = 1;
        public int BurrowDepthTiles { get; private set; } = 0;
        public int PreferredDigSlope { get; set; } = -1; // -1 = 45 deg DOWN, 0 = FLAT 0 deg, +1 = 45 deg UP
        public string DigSlopeLabel => PreferredDigSlope > 0 ? "45° UP (+1 LV)" : (PreferredDigSlope < 0 ? "45° DOWN (-1 LV)" : "FLAT (0°)");
        // ---- Veterancy, Burn-Over-Time & Orbital Fuel/Supply state (reset every match)
        public int VeterancyXp { get; private set; }
        public int VeterancyRank { get; private set; }
        public int BurnTurnsRemaining { get; set; }
        public bool FirstHitResistUsed { get; set; }
        public OrbitalUnitState OrbitalState;

        public string StarBadgeText => VeterancyRank <= 0 ? "" : (VeterancyRank == 1 ? "★" : (VeterancyRank == 2 ? "★★" : "★★★"));
        public int EffectiveMoveHexes
        {
            get
            {
                int baseMove = Profile != null && Profile.movementHexes > 0 ? Profile.movementHexes : 4;
                if (Profile != null && VeterancyRank >= 3 &&
                    (Profile.rank3Perk == (int)Rank3Perk.ExtraMoveRange || Profile.rank3Perk == (int)Rank3Perk.FasterNavalSpeed))
                    baseMove += 2;
                return baseMove;
            }
        }

        public void SyncFromFinalState(UnitFinalState f)
        {
            if (f == null) return;
            VeterancyXp = f.veterancyXp;
            if (f.veterancyRank > VeterancyRank)
            {
                int prevMax = MaxWounds;
                VeterancyRank = f.veterancyRank;
                int baseMax = Profile != null && Profile.wounds > 0 ? Profile.wounds
                    : (string.Equals(Profile?.role, "HQ", System.StringComparison.OrdinalIgnoreCase) ? 20 : DefaultMaxWounds(Profile != null ? Profile.unitClass : UnitClass.Infantry));
                MaxWounds = Mathf.Max(baseMax, Mathf.RoundToInt(baseMax * VeterancyRules.MaxHpMultiplier(VeterancyRank)));
                int hpGain = Mathf.Max(0, MaxWounds - prevMax);
                if (hpGain > 0 && f.alive) CurrentWounds = Mathf.Min(MaxWounds, f.hp + hpGain);
                else CurrentWounds = Mathf.Clamp(f.hp, 0, MaxWounds);
            }
            else
            {
                SetWoundsFromTurn(f.hp);
            }
            BurnTurnsRemaining = f.burnTurnsRemaining;
            FirstHitResistUsed = f.firstHitResistUsed;
        }

        // ---- Altitude-layer transit (transatmospheric lifters: Ground -> Air -> Orbit) + per-round budgets
        public UnitDomainLayer CurrentLayer => Profile != null ? Profile.domainLayer : UnitDomainLayer.Ground;
        public bool IsTransiting { get; private set; }
        public bool LayerShiftUsedThisRound { get; private set; }
        public bool MovedThisRound { get; private set; }
        public int ManualShotsUsedThisRound { get; private set; }

        public string BurrowDepthLabel => Stance == UnitStance.Burrowed ? $"LV {CurrentElevationLayer} (-{BurrowDepthTiles} DEEP · {DigSlopeLabel})" : $"SURFACE LV {CurrentElevationLayer} (MUST ENTER TILE FIRST)";

        public void RefreshTurnActions() => ActionsRemaining = MaxActionsPerTurn;

        public bool TryConsumeAction(out string reason)
        {
            if (ActionsRemaining <= 0)
            {
                reason = $"{DisplayName.ToUpperInvariant()} HAS 0/1 ACTIONS LEFT THIS TURN — PRESS TAB OR CLICK END TURN!";
                return false;
            }
            ActionsRemaining--;
            reason = "OK";
            return true;
        }

        public string CurrentActionLabel
        {
            get
            {
                if (IsTransiting) return Profile.domainLayer == UnitDomainLayer.Space ? "ORBITAL INSERTION" : (Profile.domainLayer == UnitDomainLayer.Air ? "FLIGHT TRANSIT" : "LANDING");
                if (IsMoving) return Profile != null && Profile.domainLayer == UnitDomainLayer.Subterranean && Stance == UnitStance.Burrowed ? "DIGGING" : "MOVING";
                if (IsFiring) return "FIRING";
                switch (Stance)
                {
                    case UnitStance.InCover:       return "IN COVER";
                    case UnitStance.ProneInCover:  return "PRONE";
                    case UnitStance.Braced:        return "HULL DOWN";
                    case UnitStance.HoverOverwatch:return "OVERWATCH";
                    case UnitStance.Burrowed:      return $"TUNNEL LV {CurrentElevationLayer} (-{BurrowDepthTiles} DEEP)";
                    case UnitStance.Surfaced:      return "SURFACED BREACH";
                    case UnitStance.NavalBroadside:return "BROADSIDE READY";
                    default:                       return "READY";
                }
            }
        }

        private Transform _visualRoot;
        private Transform _bodyPivot;
        private Transform _turretOrWeapon;
        private Transform _muzzlePoint;
        private Transform _selectionRing;
        private Transform _groundProjector;
        private Transform _drillHead;
        private Transform _burrowSurfaceMarker;
        private Transform _navalWake;
        private Material _dirtClodMat;
        private float _animTime;
        private Vector3 _baseLocalOffset;
        private Vector3 _targetLocalOffset;
        private Quaternion _targetBodyRot = Quaternion.identity;
        private float _recoil;
        private Coroutine _moveRoutine;
        private Transform _thrusterFlame;
        private long _seed;
        private WorldBiomePreset _preset;

        public void Initialize(UnitProfile profile, int teamId, Vector2Int startHex, int facing, long seed, WorldBiomePreset preset)
        {
            // Lifters change their own domainLayer at runtime, so give them a private copy of the datasheet.
            Profile = profile.canTransitLayers ? profile.CloneForUnit() : profile;
            profile = Profile;
            _seed = seed;
            _preset = preset;
            TeamId = teamId;
            AnchorHex = startHex;
            Facing = ((facing % 6) + 6) % 6;
            MaxWounds = string.Equals(profile.role, "HQ", System.StringComparison.OrdinalIgnoreCase)
                ? 20
                : (profile.wounds > 0 ? profile.wounds : DefaultMaxWounds(profile.unitClass));
            CurrentWounds = MaxWounds;
            VeterancyXp = 0;
            VeterancyRank = 0;
            BurnTurnsRemaining = 0;
            FirstHitResistUsed = false;
            if (!string.IsNullOrEmpty(profile.rosterId))
                OrbitalState = OrbitalUnitState.FromRosterSpec(RosterCatalogRules.GetById(profile.rosterId));

            Material bodyMat = FactionCommandPalette.CreateUrpLit(
                $"UnitBody_{profile.id}",
                teamId == 0 ? FactionCommandPalette.SquadAlpha : FactionCommandPalette.SquadBeta,
                profile.unitClass == UnitClass.Infantry ? 0.25f : 0.55f,
                0.45f);
            Material accentMat = FactionCommandPalette.CreateUrpLit(
                $"UnitAccent_{profile.id}",
                teamId == 0 ? FactionCommandPalette.BrassGold : FactionCommandPalette.TacticalTeal,
                0.70f, 0.55f);
            Material darkMat = FactionCommandPalette.CreateUrpLit($"UnitDark_{profile.id}", FactionCommandPalette.VoidInk, 0.3f, 0.35f);
            Material glowMat = FactionCommandPalette.CreateUrpLit(
                $"UnitGlow_{profile.id}",
                teamId == 0 ? FactionCommandPalette.HaloBlue : FactionCommandPalette.SignalCrimson,
                0.1f, 0.5f,
                (teamId == 0 ? FactionCommandPalette.HaloBlue : FactionCommandPalette.SignalCrimson) * 2.2f);

            _visualRoot = new GameObject("VisualRoot").transform;
            _visualRoot.SetParent(transform, false);
            _bodyPivot = new GameObject("BodyPivot").transform;
            _bodyPivot.SetParent(_visualRoot, false);

            string lookupId = !string.IsNullOrEmpty(profile.rosterId) ? profile.rosterId : profile.id;
            if (RosterAssetCatalog.TryGetUnit(lookupId, out RosterUnitDef rosterUnit)
                && TryAttachAaaUnitFbx(
                    rosterUnit.ResourcePath,
                    _bodyPivot,
                    Vector3.zero,
                    Quaternion.identity,
                    Vector3.one * rosterUnit.ProportionalScale,
                    new[] { bodyMat, accentMat, darkMat, glowMat }))
            {
                _muzzlePoint = new GameObject("Muzzle").transform;
                _muzzlePoint.SetParent(_bodyPivot, false);
                _muzzlePoint.localPosition = new Vector3(0f, rosterUnit.MuzzleHeight, rosterUnit.MuzzleForward);
            }
            else if (string.Equals(profile.role, "HQ", System.StringComparison.OrdinalIgnoreCase))
                BuildHqModel(bodyMat, accentMat, darkMat, glowMat);
            else if (profile.canTransitLayers)
                BuildLifterModel(bodyMat, accentMat, darkMat, glowMat);
            else
                BuildClassModel(profile.unitClass, bodyMat, accentMat, darkMat, glowMat);
            BuildSelectionRing(teamId == 0 ? FactionCommandPalette.BrassBright : FactionCommandPalette.SignalCrimson);

            // Air & Space units get a vertical holographic beacon line down to the ground hex they overlap!
            if (profile.canTransitLayers)
                BuildDomainProjector(glowMat, 1f); // resized every frame from live altitude
            else if (profile.domainLayer == UnitDomainLayer.Air)
                BuildDomainProjector(glowMat, 8.8f);
            else if (profile.domainLayer == UnitDomainLayer.Space)
                BuildDomainProjector(glowMat, 16.5f);

            // Underground Mole starts ON THE SURFACE — player must spend 1 Action to ENTER THE TILE at surface level,
            // then dig into adjacent tiles at a 45° angle (±1 stacked layer per adjacent hex, 1 Action per move)!
            if (profile.domainLayer == UnitDomainLayer.Subterranean)
            {
                HexTileData startTile = HexMath.SampleTile(seed, preset, startHex.x, startHex.y);
                CurrentElevationLayer = startTile.Elevation;
                BurrowDepthTiles = 0;
                Stance = UnitStance.Surfaced;
                PreferredDigSlope = -1; // Default 45° DOWN after entering tile
                _dirtClodMat = FactionCommandPalette.CreateUrpLit("DirtClodMat", FactionCommandPalette.HexTunnelEarth, 0.05f, 0.12f);
                BuildBurrowSurfaceMarker(glowMat, _dirtClodMat);
            }

            // Add click collider scaled cleanly to proportional unit footprints
            BoxCollider col = gameObject.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 0.42f, 0f);
            col.size = profile.footprint == UnitFootprint.SingleHex ? new Vector3(0.85f, 0.90f, 0.85f) : new Vector3(1.35f, 1.0f, 1.35f);

            SnapToHex(startHex, seed, preset);
        }

        public Transform MuzzlePoint => _muzzlePoint;
        public Transform VisualRoot => _visualRoot;

        /// <summary>Manually aims the infantry trooper's facing and rifle toward a 3D world aim point in Third-Person OTS mode.</summary>
        public void SetManualAim(float yawDeg, float pitchDeg)
        {
            bool turreted = Profile != null && (Profile.unitClass == UnitClass.Tank || Profile.unitClass == UnitClass.Naval) && _turretOrWeapon != null;
            if (turreted)
            {
                // Hull stays put; the turret traverses to the aim yaw (no barrel elevation rig yet).
                _turretOrWeapon.rotation = Quaternion.Euler(0f, yawDeg, 0f);
                return;
            }
            transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
            if (_turretOrWeapon != null)
                _turretOrWeapon.localRotation = Quaternion.Euler(Mathf.Clamp(pitchDeg, -38f, 38f), 0f, 0f);
        }

        /// <summary>Height above the unit's transform the Third-Person camera orbits around.</summary>
        public float ThirdPersonPivotHeight
        {
            get
            {
                if (Profile == null) return 0.9f;
                if (Profile.canTransitLayers) return 0.7f;
                switch (Profile.unitClass)
                {
                    case UnitClass.Tank:   return 1.15f;
                    case UnitClass.Walker: return 1.6f;
                    case UnitClass.Naval:  return 0.9f;
                    case UnitClass.Air:    return 0.2f;
                    case UnitClass.Space:  return 0.5f;
                    default:
                        return Stance == UnitStance.ProneInCover ? 0.44f : (Stance == UnitStance.InCover ? 0.72f : 0.94f);
                }
            }
        }

        // ------------------------------------------------------------------ Per-Round Budgets (DESIGN GUESS v1)
        public void ResetRoundBudgets()
        {
            LayerShiftUsedThisRound = false;
            MovedThisRound = false;
            ManualShotsUsedThisRound = 0;
        }

        public void ConsumeManualShot() => ManualShotsUsedThisRound++;

        public void AssignUnitId(int id) => UnitId = id;

        /// <summary>Sets HP from simultaneous-turn results (can reach 0, unlike hazard damage which leaves 1 HP).</summary>
        public void SetWoundsFromTurn(int wounds)
        {
            int clamped = Mathf.Clamp(wounds, 0, MaxWounds);
            if (clamped < CurrentWounds) _recoil = 1.2f;
            CurrentWounds = clamped;
        }

        public void MarkMovedThisRound() => MovedThisRound = true;

        // ------------------------------------------------------------------ Altitude-Layer Transit (Ground <-> Air <-> Orbit)
        /// <summary>
        /// Climbs (+1) or descends (-1) exactly one altitude layer on the current hex.
        /// DESIGN GUESS v1: a layer change uses the unit's whole move for the Battle Round (no hex move before or after it).
        /// </summary>
        public bool TryShiftLayer(int direction, HexOccupancyGrid occupancy, out string message)
        {
            if (Profile == null || !Profile.canTransitLayers)
            { message = $"{DisplayName} cannot change altitude layers."; return false; }
            if (IsMoving || IsTransiting)
            { message = $"{DisplayName} is still moving."; return false; }
            if (LayerShiftUsedThisRound)
            { message = $"{DisplayName} already changed layer this round — END TURN to climb again."; return false; }
            if (MovedThisRound)
            { message = $"{DisplayName} already moved this round — a layer change needs the whole move."; return false; }

            UnitDomainLayer from = Profile.domainLayer;
            if (!LayerCombatRules.TryGetAdjacentLayer(from, direction, out UnitDomainLayer to))
            {
                message = direction > 0 ? $"{DisplayName} is already in ORBIT — highest layer." : $"{DisplayName} is already on the GROUND.";
                return false;
            }

            // Validate the destination layer at the same hex (terrain + same-layer stacking) by testing with the new layer.
            Profile.domainLayer = to;
            string reason = "";
            bool ok = occupancy == null || occupancy.CanPlaceUnit(this, AnchorHex, Facing, _seed, _preset, out reason);
            if (!ok)
            {
                Profile.domainLayer = from;
                message = $"{DisplayName} cannot {(direction > 0 ? "climb" : "descend")} to {LayerCombatRules.LayerLabel(to)}: {reason}";
                return false;
            }

            occupancy?.RegisterUnit(this, AnchorHex, Facing);
            LayerShiftUsedThisRound = true;
            Stance = UnitStance.Standing;
            if (_moveRoutine != null) StopCoroutine(_moveRoutine);
            _moveRoutine = StartCoroutine(LayerTransitRoutine(from, to));

            if (to == UnitDomainLayer.Space)
                message = $"{DisplayName} BURNING FOR ORBIT — climbing out of the AIR layer into LOW ORBIT!";
            else if (to == UnitDomainLayer.Air && from == UnitDomainLayer.Ground)
                message = $"{DisplayName} LIFT-OFF — engines lit, climbing to the AIR layer!";
            else if (to == UnitDomainLayer.Air)
                message = $"{DisplayName} DE-ORBIT BURN — dropping from ORBIT into the AIR layer!";
            else
                message = $"{DisplayName} LANDING at ({AnchorHex.x}, {AnchorHex.y}) on the GROUND layer!";
            return true;
        }

        private IEnumerator LayerTransitRoutine(UnitDomainLayer from, UnitDomainLayer to)
        {
            IsTransiting = true;
            IsMoving = true;
            bool ascending = to == UnitDomainLayer.Space || (from == UnitDomainLayer.Ground && to == UnitDomainLayer.Air);

            Vector3 startPos = transform.position;
            Vector3 endPos = ComputeWorldPosition(AnchorHex, _seed, _preset);
            // Nose up for a vertical climb, nose slightly down for re-entry / landing.
            _targetBodyRot = ascending ? Quaternion.Euler(-72f, 0f, 0f) : Quaternion.Euler(14f, 0f, 0f);

            float duration = to == UnitDomainLayer.Space || from == UnitDomainLayer.Space ? 2.2f : 1.5f;
            float t = 0f;
            while (t < 1f)
            {
                t += Time.deltaTime / duration;
                // Ascent: slow start, fast finish (rocket). Descent: fast start, gentle touchdown.
                float s = ascending ? t * t : 1f - (1f - t) * (1f - t);
                transform.position = Vector3.Lerp(startPos, endPos, Mathf.Clamp01(s));
                if (_thrusterFlame != null)
                {
                    float flicker = 1f + 0.18f * Mathf.Sin(_animTime * 46f);
                    float power = ascending ? Mathf.Lerp(1.6f, 2.4f, t) : Mathf.Lerp(0.8f, 1.5f, t);
                    _thrusterFlame.localScale = new Vector3(0.26f, 0.45f * power * flicker, 0.26f);
                }
                if (t > 0.2f && t < 0.9f && Mathf.Repeat(_animTime, 0.25f) < Time.deltaTime && from == UnitDomainLayer.Ground)
                    SpawnDiggingBurst(startPos); // launch-pad dust kick
                yield return null;
            }

            transform.position = endPos;
            _targetBodyRot = Quaternion.identity;
            if (_thrusterFlame != null) _thrusterFlame.localScale = new Vector3(0.22f, to == UnitDomainLayer.Ground ? 0.02f : 0.22f, 0.22f);
            ApplyCoverOffsetForHex(AnchorHex, _seed, _preset);
            IsMoving = false;
            IsTransiting = false;
            _moveRoutine = null;
            InfiniteHexWorld.Instance?.RefreshFogOfWar();
        }

        public void SetSelected(bool selected)
        {
            IsSelected = selected;
            if (_selectionRing != null) _selectionRing.gameObject.SetActive(selected);
        }

        private bool _fogVisible = true;
        private BattlefieldCameraLayer _camLayer = BattlefieldCameraLayer.Ground;

        public void SetFogVisibility(bool visible)
        {
            _fogVisible = visible;
            ApplyCombinedVisibility();
        }

        /// <summary>
        /// Enforces strict 5-view stratum visibility:
        ///   - Orbital/Space units ONLY visible in [4] ORBITAL view (hidden from Air/Ground/Underground/3rd Person!)
        ///   - [4] ORBITAL view sees ALL layers EXCEPT Underground (hides burrowed Mole rigs!)
        ///   - [1] UNDERGROUND view hides Air &amp; Space units
        /// </summary>
        public void SetCameraLayerVisibility(BattlefieldCameraLayer layer)
        {
            _camLayer = layer;
            ApplyCombinedVisibility();
        }

        public void ApplyCombinedVisibility()
        {
            bool layerAllows = true;
            if (Profile != null)
            {
                if (Profile.domainLayer == UnitDomainLayer.Space)
                    layerAllows = (_camLayer == BattlefieldCameraLayer.Orbital);
                else if (Profile.domainLayer == UnitDomainLayer.Air)
                    layerAllows = (_camLayer != BattlefieldCameraLayer.Underground);
                else if (Profile.domainLayer == UnitDomainLayer.Subterranean)
                    layerAllows = (_camLayer != BattlefieldCameraLayer.Orbital) || (Stance == UnitStance.Surfaced);
            }

            bool show = _fogVisible && layerAllows;
            if (_visualRoot != null) _visualRoot.gameObject.SetActive(show);
            if (_groundProjector != null) _groundProjector.gameObject.SetActive(show);
            if (_selectionRing != null) _selectionRing.gameObject.SetActive(show && IsSelected);
            BoxCollider col = GetComponent<BoxCollider>();
            if (col != null) col.enabled = show;
        }

        public void SnapToHex(Vector2Int hex, long seed, WorldBiomePreset preset)
        {
            AnchorHex = hex;
            transform.position = ComputeWorldPosition(hex, seed, preset);
            transform.rotation = Quaternion.Euler(0f, Facing * 60f, 0f);
            ApplyCoverOffsetForHex(hex, seed, preset);
        }

        private static int DefaultMaxWounds(UnitClass cls)
        {
            switch (cls)
            {
                case UnitClass.Space:       return 24;
                case UnitClass.Naval:       return 20;
                case UnitClass.Tank:        return 16;
                case UnitClass.Walker:      return 14;
                case UnitClass.Underground: return 14;
                case UnitClass.Air:         return 12;
                default:                    return 10;
            }
        }

        public string ApplyHazardDamage(int damage, string hazardName)
        {
            CurrentWounds = Mathf.Max(1, CurrentWounds - Mathf.Max(1, damage));
            _recoil = 1.2f;
            return $"{DisplayName} took -{damage} HP from {hazardName} ({CurrentWounds}/{MaxWounds} HP)!";
        }

        /// <summary>
        /// Action 1 for Underground Mole: ENTERS the current tile at surface level (costs 1 Action / 1 Turn).
        /// Once entered underground, the Mole digs into adjacent tiles at a 45° angle (+1 LV / 0° / -1 LV).
        /// </summary>
        public string EnterTileAtSurface(long seed, WorldBiomePreset preset)
        {
            if (Profile.domainLayer != UnitDomainLayer.Subterranean)
                return $"{DisplayName} is not an Underground digger.";
            if (Stance == UnitStance.Burrowed)
                return $"{DisplayName} is already underground at LV {CurrentElevationLayer} — pick 45° UP / FLAT / 45° DOWN & click an adjacent hex!";

            HexTileData surf = HexMath.SampleTile(seed, preset, AnchorHex.x, AnchorHex.y);
            CurrentElevationLayer = Mathf.Max(-8, surf.Elevation - 1);
            BurrowDepthTiles = Mathf.Max(1, surf.Elevation - CurrentElevationLayer);
            Stance = UnitStance.Burrowed;
            _targetBodyRot = Quaternion.Euler(45f, 0f, 0f); // Exact 45° entry pitch!

            HexMath.StampTunnelLayer(AnchorHex, CurrentElevationLayer);
            transform.position = ComputeMoleWorldPosition(AnchorHex, CurrentElevationLayer, seed, preset);
            InfiniteHexWorld.Instance?.NotifyTunnelHexMutated(AnchorHex);
            SpawnDiggingBurst(HexMath.HexToWorld(AnchorHex.x, AnchorHex.y, surf.TopY));
            ApplyCombinedVisibility();

            return $"{DisplayName} ENTERED TILE ({AnchorHex.x},{AnchorHex.y}) AT SURFACE LEVEL -> LV {CurrentElevationLayer} [1 ACTION USED]. Next turn: dig 45° into an adjacent tile!";
        }

        /// <summary>
        /// Dig into ONE adjacent hex tile at an exact 45° angle (slope -1 = 45° DOWN, 0 = FLAT 0°, +1 = 45° UP).
        /// Costs 1 Action / 1 Turn!
        /// </summary>
        public bool TryDigAdjacentAt45Deg(Vector2Int nextHex, int slopeDelta, long seed, WorldBiomePreset preset, out string feedback)
        {
            if (Stance != UnitStance.Burrowed)
            {
                feedback = $"{DisplayName} IS ON THE SURFACE — CLICK 'ENTER TILE' (1 ACTION) BEFORE DIGGING UNDERGROUND!";
                return false;
            }
            if (HexMath.HexDistance(AnchorHex, nextHex) != 1)
            {
                feedback = $"TURN-BASED 45° DIGGING: CLICK AN ADJACENT HEX (1 TILE = 1 ACTION)! CURRENT ANGLE: {DigSlopeLabel}";
                return false;
            }

            HexTileData nextTile = HexMath.SampleTile(seed, preset, nextHex.x, nextHex.y);
            if (nextTile.IsImpassableForUnderground)
            {
                feedback = $"BLOCKED: CANNOT DIG INTO {nextTile.Biome.ToString().ToUpperInvariant()} AT ({nextHex.x},{nextHex.y})!";
                return false;
            }

            int clampedSlope = Mathf.Clamp(slopeDelta, -1, 1);
            int nextLayer = CurrentElevationLayer + clampedSlope;
            if (nextLayer < -8)
            {
                feedback = "BLOCKED: SOLID BEDROCK AT LV -8 — SWITCH TO FLAT (0°) OR 45° UP (+1 LV)!";
                return false;
            }
            if (nextLayer > nextTile.Elevation)
            {
                feedback = $"BLOCKED: DIGGING 45° UP INTO ({nextHex.x},{nextHex.y}) EXCEEDS SURFACE LV {nextTile.Elevation} — SWITCH TO FLAT (0°) OR 45° DOWN!";
                return false;
            }

            var singleStep = new List<(Vector2Int hex, int layer)> { (nextHex, nextLayer) };
            MoveAlongMole3DPath(singleStep, seed, preset);

            bool breaching = (nextLayer == nextTile.Elevation);
            string angleTxt = clampedSlope > 0 ? "45° UP (+1 LV)" : (clampedSlope < 0 ? "45° DOWN (-1 LV)" : "FLAT (0°)");
            feedback = breaching
                ? $"{DisplayName} DUG {angleTxt} INTO ({nextHex.x},{nextHex.y}) & BREACHED SURFACE LV {nextLayer} [1 ACTION USED]!"
                : $"{DisplayName} DUG {angleTxt} INTO ({nextHex.x},{nextHex.y}) -> LV {nextLayer} ({nextTile.Elevation - nextLayer} LAYER(S) DEEP) [1 ACTION USED]!";
            return true;
        }

        /// <summary>Moves the Underground Mole strictly ±1 elevation layer vertically on its current hex.</summary>
        public string StepBurrowLayer(int deltaLayer, long seed, WorldBiomePreset preset)
        {
            if (Profile.domainLayer != UnitDomainLayer.Subterranean)
                return $"{DisplayName} is not an Underground burrowing unit.";

            int step = deltaLayer >= 0 ? 1 : -1;
            HexTileData surface = HexMath.SampleTile(seed, preset, AnchorHex.x, AnchorHex.y);
            int nextLayer = CurrentElevationLayer + step;

            if (nextLayer > surface.Elevation)
                return $"{DisplayName} is already at the surface (LV {surface.Elevation}) — cannot dig into open air!";
            if (nextLayer < -8)
                return $"{DisplayName} hit solid bedrock at LV -8 — cannot dig deeper!";

            CurrentElevationLayer = nextLayer;
            BurrowDepthTiles = Mathf.Max(0, surface.Elevation - CurrentElevationLayer);
            Stance = (BurrowDepthTiles == 0) ? UnitStance.Surfaced : UnitStance.Burrowed;
            _targetBodyRot = step > 0 ? Quaternion.Euler(-22f, 0f, 0f) : Quaternion.Euler(26f, 0f, 0f);

            HexMath.StampTunnelLayer(AnchorHex, CurrentElevationLayer);
            transform.position = ComputeMoleWorldPosition(AnchorHex, CurrentElevationLayer, seed, preset);
            InfiniteHexWorld.Instance?.NotifyTunnelHexMutated(AnchorHex);
            SpawnDiggingBurst(HexMath.HexToWorld(AnchorHex.x, AnchorHex.y, surface.TopY));

            return BurrowDepthTiles == 0
                ? $"{DisplayName} BREACHED THE SURFACE at LV {CurrentElevationLayer}!"
                : $"{DisplayName} drilled {(step > 0 ? "UP +1" : "DOWN -1")} layer -> LV {CurrentElevationLayer} ({BurrowDepthTiles} layer(s) below surface LV {surface.Elevation})!";
        }

        /// <summary>Drives the Mole through a 3D layer-by-layer tunnel path where every hex step changes by at most ±1 layer!</summary>
        public void MoveAlongMole3DPath(List<(Vector2Int hex, int layer)> path, long seed, WorldBiomePreset preset)
        {
            if (path == null || path.Count == 0) return;
            if (_moveRoutine != null) StopCoroutine(_moveRoutine);
            _moveRoutine = StartCoroutine(MoveMole3DRoutine(path, seed, preset));
        }

        private IEnumerator MoveMole3DRoutine(List<(Vector2Int hex, int layer)> path, long seed, WorldBiomePreset preset)
        {
            IsMoving = true;
            HexMath.StampTunnelLayer(AnchorHex, CurrentElevationLayer);
            InfiniteHexWorld.Instance?.NotifyTunnelHexMutated(AnchorHex);

            for (int step = 0; step < path.Count; step++)
            {
                Vector2Int nextHex = path[step].hex;
                int nextLayer = path[step].layer;
                int dLayer = nextLayer - CurrentElevationLayer;

                Vector3 startPos = transform.position;
                Vector3 endPos = ComputeMoleWorldPosition(nextHex, nextLayer, seed, preset);
                Vector3 dir = endPos - startPos;
                dir.y = 0f;
                Quaternion startRot = transform.rotation;
                Quaternion endRot = dir.sqrMagnitude > 0.01f ? Quaternion.LookRotation(dir.normalized, Vector3.up) : startRot;

                // Exact 45° pitch when digging UP (+1 layer) or DOWN (-1 layer) into the next tile!
                _targetBodyRot = dLayer > 0 ? Quaternion.Euler(-45f, 0f, 0f)
                               : (dLayer < 0 ? Quaternion.Euler(45f, 0f, 0f) : Quaternion.identity);

                float stepDur = 0.28f;
                float t = 0f;
                while (t < 1f)
                {
                    t += Time.deltaTime / stepDur;
                    float s = t * t * (3f - 2f * t);
                    transform.position = Vector3.Lerp(startPos, endPos, s);
                    transform.rotation = Quaternion.Slerp(startRot, endRot, Mathf.Min(1f, s * 2.6f));
                    yield return null;
                }

                AnchorHex = nextHex;
                CurrentElevationLayer = nextLayer;
                HexTileData surf = HexMath.SampleTile(seed, preset, nextHex.x, nextHex.y);
                BurrowDepthTiles = Mathf.Max(0, surf.Elevation - CurrentElevationLayer);
                Stance = (BurrowDepthTiles == 0) ? UnitStance.Surfaced : UnitStance.Burrowed;
                transform.position = endPos;

                HexMath.StampTunnelLayer(nextHex, nextLayer);
                InfiniteHexWorld.Instance?.NotifyTunnelHexMutated(nextHex);
                SpawnDiggingBurst(HexMath.HexToWorld(nextHex.x, nextHex.y, surf.TopY));
            }

            IsMoving = false;
            _moveRoutine = null;
        }

        private Vector3 ComputeMoleWorldPosition(Vector2Int hex, int layer, long seed, WorldBiomePreset preset)
        {
            HexTileData tile = HexMath.SampleTile(seed, preset, hex.x, hex.y);
            // Keep transform anchored at surface hex for Ground-view borehole visibility; actual 3D layer depth applied in Update!
            return HexMath.HexToWorld(hex.x, hex.y, tile.TopY);
        }

        public void MoveAlongPath(List<Vector2Int> path, long seed, WorldBiomePreset preset)
        {
            if (path == null || path.Count == 0) return;
            if (_moveRoutine != null) StopCoroutine(_moveRoutine);
            if (Profile.domainLayer != UnitDomainLayer.Subterranean)
            {
                Stance = UnitStance.Standing;
                _targetBodyRot = Quaternion.identity;
            }
            _moveRoutine = StartCoroutine(MovePathRoutine(path, seed, preset));
        }

        private IEnumerator MovePathRoutine(List<Vector2Int> path, long seed, WorldBiomePreset preset)
        {
            IsMoving = true;
            bool isDigging = Profile.domainLayer == UnitDomainLayer.Subterranean;
            if (isDigging)
            {
                HexMath.StampTunnelHex(AnchorHex);
                InfiniteHexWorld.Instance?.NotifyTunnelHexMutated(AnchorHex);
                SpawnDiggingBurst(transform.position);
            }

            for (int step = 0; step < path.Count; step++)
            {
                Vector2Int nextHex = path[step];
                Vector3 startPos = transform.position;
                Vector3 endPos = ComputeWorldPosition(nextHex, seed, preset);
                Vector3 dir = endPos - startPos;
                dir.y = 0f;
                Quaternion startRot = transform.rotation;
                Quaternion endRot = dir.sqrMagnitude > 0.01f ? Quaternion.LookRotation(dir.normalized, Vector3.up) : startRot;

                float stepDur = Profile.domainLayer == UnitDomainLayer.Air || Profile.domainLayer == UnitDomainLayer.Space ? 0.16f : 0.24f;
                float t = 0f;
                while (t < 1f)
                {
                    t += Time.deltaTime / stepDur;
                    float s = t * t * (3f - 2f * t);
                    Vector3 pos = Vector3.Lerp(startPos, endPos, s);
                    if (Profile.domainLayer == UnitDomainLayer.Ground)
                        pos.y += Mathf.Sin(s * Mathf.PI) * 0.22f;
                    transform.position = pos;
                    transform.rotation = Quaternion.Slerp(startRot, endRot, Mathf.Min(1f, s * 2.6f));
                    yield return null;
                }

                AnchorHex = nextHex;
                transform.position = endPos;
                if (isDigging)
                {
                    HexMath.StampTunnelHex(nextHex);
                    InfiniteHexWorld.Instance?.NotifyTunnelHexMutated(nextHex);
                    SpawnDiggingBurst(endPos);
                }
            }

            ApplyCoverOffsetForHex(AnchorHex, seed, preset);
            IsMoving = false;
            _moveRoutine = null;
        }

        public void MoveToHex(Vector2Int targetHex, long seed, WorldBiomePreset preset)
        {
            if (_moveRoutine != null) StopCoroutine(_moveRoutine);
            if (Profile.domainLayer != UnitDomainLayer.Subterranean)
            {
                Stance = UnitStance.Standing;
                _targetBodyRot = Quaternion.identity;
            }
            _moveRoutine = StartCoroutine(MoveRoutine(targetHex, seed, preset));
        }

        private IEnumerator MoveRoutine(Vector2Int targetHex, long seed, WorldBiomePreset preset)
        {
            IsMoving = true;
            bool isDigging = Profile.domainLayer == UnitDomainLayer.Subterranean;
            Vector3 startPos = transform.position;
            Vector3 endPos = ComputeWorldPosition(targetHex, seed, preset);
            Vector3 dir = endPos - startPos;
            dir.y = 0f;
            Quaternion startRot = transform.rotation;
            Quaternion endRot = dir.sqrMagnitude > 0.01f ? Quaternion.LookRotation(dir.normalized, Vector3.up) : startRot;

            if (isDigging)
            {
                HexMath.StampTunnelHex(AnchorHex);
                InfiniteHexWorld.Instance?.NotifyTunnelHexMutated(AnchorHex);
                SpawnDiggingBurst(startPos);
            }

            float dist = Vector3.Distance(startPos, endPos);
            float duration = Mathf.Clamp(dist * 0.15f, 0.35f, 1.45f);
            float t = 0f;
            float nextDirtTime = 0.08f;
            Vector2Int lastStamped = AnchorHex;

            while (t < 1f)
            {
                t += Time.deltaTime / duration;
                float s = t * t * (3f - 2f * t);
                Vector3 pos = Vector3.Lerp(startPos, endPos, s);
                if (Profile.domainLayer == UnitDomainLayer.Ground)
                    pos.y += Mathf.Sin(s * Mathf.PI) * 0.25f;
                transform.position = pos;
                transform.rotation = Quaternion.Slerp(startRot, endRot, Mathf.Min(1f, s * 2.2f));

                if (isDigging)
                {
                    if (t >= nextDirtTime)
                    {
                        nextDirtTime += 0.12f;
                        SpawnDiggingBurst(pos);
                    }
                    Vector2Int curHex = HexMath.WorldToHex(pos);
                    if (curHex != lastStamped)
                    {
                        lastStamped = curHex;
                        HexMath.StampTunnelHex(curHex);
                        InfiniteHexWorld.Instance?.NotifyTunnelHexMutated(curHex);
                    }
                }
                yield return null;
            }

            AnchorHex = targetHex;
            transform.position = endPos;
            if (isDigging)
            {
                HexMath.StampTunnelHex(targetHex);
                InfiniteHexWorld.Instance?.NotifyTunnelHexMutated(targetHex);
                SpawnDiggingBurst(endPos);
            }
            ApplyCoverOffsetForHex(targetHex, seed, preset);
            IsMoving = false;
            _moveRoutine = null;
        }

        /// <summary>Executes stance actions determined by unit class (Take Cover, Go Prone, Stand Ready, Hull Down, Overwatch).</summary>
        public string SetStanceAction(UnitStance newStance, long seed, WorldBiomePreset preset)
        {
            if (newStance == UnitStance.InCover && !Profile.canTakeCover)
                return $"{DisplayName} cannot take infantry cover.";
            if (newStance == UnitStance.ProneInCover && !Profile.canGoProne)
                return $"{DisplayName} cannot go prone.";

            Stance = newStance;
            ApplyCoverOffsetForHex(AnchorHex, seed, preset);

            switch (newStance)
            {
                case UnitStance.InCover:
                    _targetBodyRot = Quaternion.Euler(14f, 0f, 0f);
                    return $"{DisplayName} crouched into cover!";
                case UnitStance.ProneInCover:
                    // Lay flat prone in cover!
                    _targetBodyRot = Quaternion.Euler(82f, 0f, 0f);
                    return $"{DisplayName} dropped PRONE in cover (+defensive profile)!";
                case UnitStance.Braced:
                    _targetBodyRot = Quaternion.identity;
                    return $"{DisplayName} locked into HULL-DOWN / BRACED stance!";
                case UnitStance.HoverOverwatch:
                    _targetBodyRot = Quaternion.Euler(-8f, 0f, 0f);
                    return $"{DisplayName} entered AIR OVERWATCH!";
                case UnitStance.Burrowed:
                    _targetBodyRot = Quaternion.Euler(26f, 0f, 0f);
                    HexMath.StampTunnelHex(AnchorHex);
                    InfiniteHexWorld.Instance?.NotifyTunnelHexMutated(AnchorHex);
                    SpawnDiggingBurst(transform.position);
                    return $"{DisplayName} BURROWED underground — tunneling beneath surface units!";
                case UnitStance.Surfaced:
                    _targetBodyRot = Quaternion.Euler(-16f, 0f, 0f);
                    HexMath.StampTunnelHex(AnchorHex);
                    InfiniteHexWorld.Instance?.NotifyTunnelHexMutated(AnchorHex);
                    SpawnDiggingBurst(transform.position);
                    return $"{DisplayName} BREACHED THE SURFACE — auger drill locked for ambush fire!";
                case UnitStance.NavalBroadside:
                    _targetBodyRot = Quaternion.identity;
                    return $"{DisplayName} angled for NAVAL BROADSIDE SALVO!";
                default:
                    _targetBodyRot = Quaternion.identity;
                    return $"{DisplayName} standing ready.";
            }
        }

        /// <summary>Aims toward target world position and plays weapon firing animation + glowing tracer/beam VFX.</summary>
        public void FireWeaponAt(Vector3 targetWorldPos)
        {
            StartCoroutine(FireRoutine(targetWorldPos));
        }

        private IEnumerator FireRoutine(Vector3 targetWorldPos)
        {
            IsFiring = true;
            Vector3 lookDir = targetWorldPos - transform.position;
            lookDir.y = 0f;
            if (lookDir.sqrMagnitude > 0.01f)
            {
                if (_turretOrWeapon != null && Profile.unitClass == UnitClass.Tank)
                    _turretOrWeapon.rotation = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
                else
                    transform.rotation = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
            }

            // Fire burst (1 heavy cannon / orbital beam or 3 infantry/air pulses)
            int shots = (Profile.unitClass == UnitClass.Infantry || Profile.unitClass == UnitClass.Air) ? 3 : 1;
            Color boltColor = TeamId == 0 ? FactionCommandPalette.HaloBlue : FactionCommandPalette.SignalCrimson;
            if (Profile.unitClass == UnitClass.Space) boltColor = FactionCommandPalette.BrassBright;

            for (int i = 0; i < shots; i++)
            {
                _recoil = 1f;
                Vector3 muzzle = _muzzlePoint != null ? _muzzlePoint.position : (transform.position + Vector3.up * 0.7f);
                SpawnTracerBeam(muzzle, targetWorldPos + Vector3.up * 0.45f, boltColor, Profile.unitClass == UnitClass.Space ? 0.36f : 0.09f);
                yield return new WaitForSeconds(0.16f);
            }

            yield return new WaitForSeconds(0.25f);
            IsFiring = false;
        }

        private void SpawnTracerBeam(Vector3 from, Vector3 to, Color color, float thickness)
        {
            GameObject beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            beam.name = "WeaponTracer";
            Destroy(beam.GetComponent<Collider>());
            Vector3 mid = (from + to) * 0.5f;
            float dist = Vector3.Distance(from, to);
            beam.transform.position = mid;
            beam.transform.up = (to - from).normalized;
            beam.transform.localScale = new Vector3(thickness, dist * 0.5f, thickness);
            beam.GetComponent<Renderer>().sharedMaterial = FactionCommandPalette.CreateUrpLit("TracerMat", color, 0.1f, 0.5f, color * 3.2f);
            Destroy(beam, 0.22f);
        }

        private void Update()
        {
            _animTime += Time.deltaTime;
            if (_recoil > 0f) _recoil = Mathf.Max(0f, _recoil - Time.deltaTime * 5.5f);

            if (_bodyPivot == null) return;

            if (Profile.canTransitLayers) UpdateLifterProjectorAndIdleFlame();

            // Smooth pose interpolation (Standing / Crouched Cover / Prone / Air Hover / Space Drift)
            float targetY = 0f;
            Vector3 targetScale = Vector3.one;

            if (Profile.domainLayer == UnitDomainLayer.Air)
            {
                targetY = Mathf.Sin(_animTime * 3.2f) * 0.14f;
            }
            else if (Profile.domainLayer == UnitDomainLayer.Space)
            {
                targetY = Mathf.Sin(_animTime * 1.1f) * 0.18f;
            }
            else if (Profile.domainLayer == UnitDomainLayer.Naval)
            {
                targetY = Mathf.Sin(_animTime * 2.0f) * 0.06f;
                _targetBodyRot = Quaternion.Euler(Mathf.Sin(_animTime * 1.6f) * 2.2f, 0f, Mathf.Cos(_animTime * 2.1f) * 3.0f);
                if (_navalWake != null)
                {
                    float w = 1f + 0.08f * Mathf.Sin(_animTime * 5f);
                    _navalWake.localScale = new Vector3(1.1f * w, 0.02f, 2.3f * w);
                }
            }
            else if (Profile.domainLayer == UnitDomainLayer.Subterranean)
            {
                bool burrowed = (Stance == UnitStance.Burrowed);
                bool xrayView = UndergroundXRaySystem.Instance != null && UndergroundXRaySystem.Instance.IsXRayActive;
                // In Underground X-Ray View, show the Mole rig cleanly at its true layer depth relative to the surface hex
                // (clamped slightly so it's always crisply visible inside the X-Ray mountain slice!).
                float trueLayerDeltaY = -BurrowDepthTiles * HexMath.StepHeight;
                targetY = xrayView
                    ? (burrowed ? Mathf.Max(-2.8f, trueLayerDeltaY * 0.45f) + 0.35f : 0.42f)
                    : (burrowed ? (-0.42f + Mathf.Sin(_animTime * 14f) * 0.04f) : 0.05f);
                if (_drillHead != null)
                    _drillHead.Rotate(Vector3.up, (IsMoving || burrowed ? 520f : 120f) * Time.deltaTime, Space.Self);
                if (_burrowSurfaceMarker != null)
                {
                    _burrowSurfaceMarker.gameObject.SetActive(true);
                    float p = 1f + 0.07f * Mathf.Sin(_animTime * 4.5f);
                    _burrowSurfaceMarker.localScale = new Vector3(p, 1f, p);
                }
            }
            else if (Stance == UnitStance.InCover)
            {
                targetY = -0.18f;
                targetScale = new Vector3(1.04f, 0.76f, 1.04f);
            }
            else if (Stance == UnitStance.ProneInCover)
            {
                targetY = 0.14f;
            }
            else if (IsMoving)
            {
                targetY = Mathf.Abs(Mathf.Sin(_animTime * 11f)) * 0.10f;
            }
            else
            {
                targetY = Mathf.Sin(_animTime * 2.2f) * 0.02f;
            }

            _baseLocalOffset = Vector3.Lerp(_baseLocalOffset, _targetLocalOffset, Time.deltaTime * 8f);
            Vector3 recoilKick = Vector3.back * (_recoil * 0.16f);
            _bodyPivot.localPosition = Vector3.Lerp(_bodyPivot.localPosition, _baseLocalOffset + new Vector3(0f, targetY, 0f) + recoilKick, Time.deltaTime * 12f);
            _bodyPivot.localRotation = Quaternion.Slerp(_bodyPivot.localRotation, _targetBodyRot, Time.deltaTime * 10f);
            _bodyPivot.localScale = Vector3.Lerp(_bodyPivot.localScale, targetScale, Time.deltaTime * 10f);
        }

        private void UpdateLifterProjectorAndIdleFlame()
        {
            HexTileData tile = HexMath.SampleTile(_seed, _preset, AnchorHex.x, AnchorHex.y);
            float altitude = transform.position.y - tile.TopY;
            if (_groundProjector != null)
            {
                bool show = altitude > 0.8f && (_visualRoot == null || _visualRoot.gameObject.activeSelf);
                if (_groundProjector.gameObject.activeSelf != show) _groundProjector.gameObject.SetActive(show);
                if (show)
                {
                    _groundProjector.localPosition = new Vector3(0f, -altitude * 0.5f, 0f);
                    _groundProjector.localScale = new Vector3(0.035f, altitude * 0.5f, 0.035f);
                }
            }
            if (_thrusterFlame != null && !IsTransiting)
            {
                float idle = Profile.domainLayer == UnitDomainLayer.Ground ? 0.02f : 0.22f + 0.03f * Mathf.Sin(_animTime * 18f);
                _thrusterFlame.localScale = new Vector3(0.22f, idle, 0.22f);
            }
        }

        private Vector3 ComputeWorldPosition(Vector2Int hex, long seed, WorldBiomePreset preset)
        {
            HexTileData tile = HexMath.SampleTile(seed, preset, hex.x, hex.y);
            float y = HexMath.GetDomainWorldY(Profile.domainLayer, tile.TopY, BurrowDepthTiles);
            return HexMath.HexToWorld(hex.x, hex.y, y);
        }

        private void ApplyCoverOffsetForHex(Vector2Int hex, long seed, WorldBiomePreset preset)
        {
            // When sharing a hex with Slot 2 cover terrain (building/rock/tree), nestle into the cover pocket (just like user's diagram!)
            HexTileData tile = HexMath.SampleTile(seed, preset, hex.x, hex.y);
            if (Profile.domainLayer == UnitDomainLayer.Ground && tile.HasCoverTerrain)
            {
                _targetLocalOffset = (Stance == UnitStance.InCover || Stance == UnitStance.ProneInCover)
                    ? new Vector3(0.0f, 0f, -0.34f)
                    : new Vector3(0.18f, 0f, -0.26f);
            }
            else
            {
                _targetLocalOffset = Vector3.zero;
            }
        }

        // ------------------------------------------------------------------ 3D Unit Silhouettes per Class
        private bool TryAttachAaaUnitFbx(string resourcePath, Transform parent, Vector3 localPos, Quaternion localRot, Vector3 localScale, Material[] teamMats)
        {
            GameObject prefab = Resources.Load<GameObject>(resourcePath);
            if (prefab == null) return false;
            GameObject inst = Instantiate(prefab, parent, false);
            inst.name = prefab.name;
            // Blender +Y forward imports as Unity -Z with axis_forward='-Z'; rotate 180° Y so every unit nose/rifle/cannon faces Unity +Z!
            Quaternion forwardFix = resourcePath.Contains("DrillCone") ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f);
            inst.transform.localPosition = localPos;
            inst.transform.localRotation = localRot * forwardFix * prefab.transform.localRotation;
            inst.transform.localScale = Vector3.Scale(localScale, prefab.transform.localScale);
            foreach (Collider c in inst.GetComponentsInChildren<Collider>(true))
                Destroy(c);
            foreach (MeshRenderer mr in inst.GetComponentsInChildren<MeshRenderer>(true))
            {
                MeshFilter mf = mr.GetComponent<MeshFilter>();
                int subCount = (mf != null && mf.sharedMesh != null) ? mf.sharedMesh.subMeshCount : teamMats.Length;
                var mats = new Material[Mathf.Max(1, subCount)];
                for (int i = 0; i < mats.Length; i++)
                    mats[i] = teamMats[Mathf.Clamp(i, 0, teamMats.Length - 1)];
                mr.sharedMaterials = mats;
            }
            return true;
        }

        private void BuildHqModel(Material bodyMat, Material accentMat, Material darkMat, Material glowMat)
        {
            _muzzlePoint = new GameObject("MuzzlePoint").transform;
            _muzzlePoint.SetParent(_bodyPivot, false);
            _muzzlePoint.localPosition = new Vector3(0f, 0.95f, 0.40f);

            Material[] teamMats = { bodyMat, accentMat, darkMat, glowMat };
            if (TryAttachAaaUnitFbx("UnitMeshes/Unit_Command_HQ", _bodyPivot, Vector3.zero, Quaternion.identity, Vector3.one * 0.68f, teamMats))
                return;

            Part(PrimitiveType.Cylinder, "HqBase", new Vector3(0f, 0.10f, 0f), new Vector3(0.95f, 0.10f, 0.95f), darkMat, _visualRoot);
            Part(PrimitiveType.Cube, "HqBunker", new Vector3(0f, 0.36f, 0f), new Vector3(0.74f, 0.44f, 0.74f), bodyMat, _bodyPivot);
            Part(PrimitiveType.Cylinder, "HqSpire", new Vector3(0f, 1.24f, 0f), new Vector3(0.06f, 0.44f, 0.06f), accentMat, _bodyPivot);
            Part(PrimitiveType.Sphere, "HqBeacon", new Vector3(0f, 1.70f, 0f), new Vector3(0.18f, 0.18f, 0.18f), glowMat, _bodyPivot);
        }

        private void BuildClassModel(UnitClass cls, Material bodyMat, Material accentMat, Material darkMat, Material glowMat)
        {
            _muzzlePoint = new GameObject("MuzzlePoint").transform;
            _muzzlePoint.SetParent(_bodyPivot, false);
            Material[] teamMats = { bodyMat, accentMat, darkMat, glowMat };

            // All AAA units calibrated proportionally against 1-hex houses (~0.98m tall), sandbags (~0.44m), and 1.73m hex tiles!
            switch (cls)
            {
                case UnitClass.Infantry:
                {
                    bool isMarksman = Profile != null && string.Equals(Profile.role, "Sniper", System.StringComparison.OrdinalIgnoreCase);
                    string path = isMarksman ? "UnitMeshes/Unit_Infantry_Marksman" : "UnitMeshes/Unit_Infantry_Rifleman";
                    if (TryAttachAaaUnitFbx(path, _bodyPivot, Vector3.zero, Quaternion.identity, Vector3.one * 0.52f, teamMats))
                    {
                        _muzzlePoint.localPosition = new Vector3(0.04f, 0.36f, isMarksman ? 0.52f : 0.36f);
                        break;
                    }
                    Part(PrimitiveType.Cylinder, "Base", new Vector3(0f, 0.02f, 0f), new Vector3(0.36f, 0.02f, 0.36f), darkMat, _visualRoot);
                    Part(PrimitiveType.Cube, "Torso", new Vector3(0f, 0.28f, 0f), new Vector3(0.16f, 0.22f, 0.12f), bodyMat, _bodyPivot);
                    _muzzlePoint.localPosition = new Vector3(0.08f, 0.30f, 0.32f);
                    break;
                }

                case UnitClass.Tank:
                {
                    const float tankScale = 0.54f;
                    bool hullOk = TryAttachAaaUnitFbx("UnitMeshes/Unit_Tank_Hull", _bodyPivot, Vector3.zero, Quaternion.identity, Vector3.one * tankScale, teamMats);
                    Transform turret = new GameObject("Turret").transform;
                    turret.SetParent(_bodyPivot, false);
                    turret.localPosition = new Vector3(0f, 0.62f * tankScale, 0.38f * tankScale);
                    bool turretOk = TryAttachAaaUnitFbx("UnitMeshes/Unit_Tank_Turret", turret, Vector3.zero, Quaternion.identity, Vector3.one * tankScale, teamMats);

                    if (!hullOk)
                        Part(PrimitiveType.Cube, "Hull", new Vector3(0f, 0.20f, 0.24f), new Vector3(0.54f, 0.24f, 0.96f), bodyMat, _bodyPivot);
                    if (!turretOk)
                    {
                        Part(PrimitiveType.Cube, "TurretBody", Vector3.zero, new Vector3(0.42f, 0.18f, 0.48f), accentMat, turret);
                        Part(PrimitiveType.Cylinder, "MainCannon", new Vector3(0f, 0.02f, 0.46f), new Vector3(0.07f, 0.40f, 0.07f), darkMat, turret).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    }
                    _turretOrWeapon = turret;
                    _muzzlePoint.SetParent(turret, false);
                    _muzzlePoint.localPosition = new Vector3(0f, 0.17f * tankScale, 1.78f * tankScale);
                    break;
                }

                case UnitClass.Walker:
                    if (TryAttachAaaUnitFbx("UnitMeshes/Unit_Walker_Mech", _bodyPivot, Vector3.zero, Quaternion.identity, Vector3.one * 0.56f, teamMats))
                    {
                        _muzzlePoint.localPosition = new Vector3(0.32f, 0.64f, 0.58f);
                        break;
                    }
                    Part(PrimitiveType.Cube, "Hull", new Vector3(0f, 0.58f, 0f), new Vector3(0.52f, 0.46f, 0.44f), bodyMat, _bodyPivot);
                    _muzzlePoint.localPosition = new Vector3(0.34f, 0.58f, 0.52f);
                    break;

                case UnitClass.Air:
                    if (TryAttachAaaUnitFbx("UnitMeshes/Unit_Air_Gunship", _bodyPivot, Vector3.zero, Quaternion.identity, Vector3.one * 0.38f, teamMats))
                    {
                        _muzzlePoint.localPosition = new Vector3(0f, -0.08f, 0.60f);
                        break;
                    }
                    Part(PrimitiveType.Cube, "Fuselage", Vector3.zero, new Vector3(0.32f, 0.16f, 0.80f), bodyMat, _bodyPivot);
                    _muzzlePoint.localPosition = new Vector3(0f, -0.08f, 0.44f);
                    break;

                case UnitClass.Space:
                    if (TryAttachAaaUnitFbx("UnitMeshes/Unit_Orbital_Cruiser", _bodyPivot, Vector3.zero, Quaternion.identity, Vector3.one * 0.52f, teamMats))
                    {
                        _muzzlePoint.localPosition = new Vector3(0f, -0.06f, 1.12f);
                        break;
                    }
                    Part(PrimitiveType.Cube, "MainSpine", new Vector3(0f, 0f, 0.1f), new Vector3(0.60f, 0.28f, 1.65f), bodyMat, _bodyPivot);
                    _muzzlePoint.localPosition = new Vector3(0f, -0.16f, 0.72f);
                    break;

                case UnitClass.Naval:
                {
                    if (TryAttachAaaUnitFbx("UnitMeshes/Unit_Naval_Destroyer", _bodyPivot, Vector3.zero, Quaternion.identity, Vector3.one * 0.60f, teamMats))
                    {
                        _muzzlePoint.localPosition = new Vector3(0f, 0.32f, 0.94f);
                    }
                    else
                    {
                        Part(PrimitiveType.Cube, "HullMain", new Vector3(0f, 0.14f, 0.18f), new Vector3(0.48f, 0.22f, 1.38f), bodyMat, _bodyPivot);
                        _muzzlePoint.localPosition = new Vector3(0f, 0.28f, 0.92f);
                    }
                    Material wakeMat = FactionCommandPalette.CreateUrpLit("NavalWakeMat", FactionCommandPalette.TsunamiFoam, 0.1f, 0.7f, FactionCommandPalette.TsunamiFoam * 1.1f);
                    _navalWake = Part(PrimitiveType.Cylinder, "WaterWake", new Vector3(0f, 0.02f, 0.15f), new Vector3(0.68f, 0.02f, 1.45f), wakeMat, _visualRoot).transform;
                    break;
                }

                case UnitClass.Underground:
                {
                    const float moleScale = 0.54f;
                    bool moleOk = TryAttachAaaUnitFbx("UnitMeshes/Unit_Underground_Mole", _bodyPivot, Vector3.zero, Quaternion.identity, Vector3.one * moleScale, teamMats);
                    if (!moleOk)
                        Part(PrimitiveType.Cube, "Chassis", new Vector3(0f, 0.16f, -0.06f), new Vector3(0.42f, 0.24f, 0.60f), bodyMat, _bodyPivot);

                    Transform drill = new GameObject("AugerDrill").transform;
                    drill.SetParent(_bodyPivot, false);
                    drill.localPosition = new Vector3(0f, 0.36f * moleScale, 0.48f * moleScale);
                    drill.localRotation = Quaternion.Euler(84f, 0f, 0f);
                    if (!TryAttachAaaUnitFbx("UnitMeshes/Unit_Underground_DrillCone", drill, Vector3.zero, Quaternion.identity, Vector3.one * moleScale, teamMats))
                        Part(PrimitiveType.Cylinder, "DrillTip", new Vector3(0f, 0.18f, 0f), new Vector3(0.24f, 0.14f, 0.24f), accentMat, drill);

                    _drillHead = drill;
                    _muzzlePoint.localPosition = new Vector3(0f, 0.26f, 0.52f);
                    break;
                }
            }
        }

        /// <summary>Compact single-hex transatmospheric lifter: stands upright on landing struts, flies Air, and docks in Orbit.</summary>
        private void BuildLifterModel(Material bodyMat, Material accentMat, Material darkMat, Material glowMat)
        {
            const float lifterScale = 0.42f;
            _muzzlePoint = new GameObject("MuzzlePoint").transform;
            _muzzlePoint.SetParent(_bodyPivot, false);
            Material[] teamMats = { bodyMat, accentMat, darkMat, glowMat };

            if (!TryAttachAaaUnitFbx("UnitMeshes/Unit_Orbital_Lifter", _bodyPivot, Vector3.zero, Quaternion.identity, Vector3.one * lifterScale, teamMats))
                Part(PrimitiveType.Cube, "Fuselage", new Vector3(0f, 0.20f, 0f), new Vector3(0.24f, 0.16f, 0.64f), bodyMat, _bodyPivot);

            Transform flamePivot = new GameObject("ThrusterFlamePivot").transform;
            flamePivot.SetParent(_bodyPivot, false);
            flamePivot.localPosition = new Vector3(0f, 0.40f * lifterScale, -0.94f * lifterScale);
            flamePivot.localRotation = Quaternion.Euler(90f, 0f, 0f);
            flamePivot.localScale = new Vector3(0.11f, 0.02f, 0.11f);
            Part(PrimitiveType.Cylinder, "ThrusterFlame", new Vector3(0f, -1f, 0f), Vector3.one, glowMat, flamePivot);
            _thrusterFlame = flamePivot;

            _muzzlePoint.localPosition = new Vector3(0f, 0.16f, 0.54f);
        }

        private void BuildBurrowSurfaceMarker(Material glowMat, Material dirtMat)
        {
            _burrowSurfaceMarker = new GameObject("SubterraneanSonarAndMound").transform;
            _burrowSurfaceMarker.SetParent(_visualRoot, false);

            // Surface disturbed dirt ring + pulsing subterranean sonar scanner ring so players ALWAYS see burrowed rigs!
            Part(PrimitiveType.Cylinder, "DirtMound", new Vector3(0f, 0.07f, 0f), new Vector3(1.18f, 0.09f, 1.18f), dirtMat, _burrowSurfaceMarker);
            Part(PrimitiveType.Cylinder, "SonarRing", new Vector3(0f, 0.13f, 0f), new Vector3(1.38f, 0.025f, 1.38f), glowMat, _burrowSurfaceMarker);
        }

        private void SpawnDiggingBurst(Vector3 worldPos)
        {
            if (_dirtClodMat == null)
                _dirtClodMat = FactionCommandPalette.CreateUrpLit("DirtClodMat", FactionCommandPalette.HexTunnelEarth, 0.05f, 0.12f);
            StartCoroutine(DirtClodRoutine(worldPos));
        }

        private IEnumerator DirtClodRoutine(Vector3 origin)
        {
            var root = new GameObject("DiggingClods").transform;
            var clods = new List<(Transform tf, Vector3 vel)>();
            for (int i = 0; i < 8; i++)
            {
                GameObject c = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(c.GetComponent<Collider>());
                c.transform.SetParent(root, false);
                c.transform.position = origin + Vector3.up * 0.12f;
                float sz = 0.12f + (i % 3) * 0.05f;
                c.transform.localScale = Vector3.one * sz;
                c.GetComponent<Renderer>().sharedMaterial = _dirtClodMat;
                float ang = (i / 8f) * Mathf.PI * 2f;
                Vector3 vel = new Vector3(Mathf.Cos(ang) * 1.8f, 2.6f + (i % 2) * 0.9f, Mathf.Sin(ang) * 1.8f);
                clods.Add((c.transform, vel));
            }
            float t = 0f;
            while (t < 0.75f)
            {
                float dt = Time.deltaTime;
                t += dt;
                for (int i = 0; i < clods.Count; i++)
                {
                    var item = clods[i];
                    item.vel.y -= 8.8f * dt;
                    item.tf.position += item.vel * dt;
                    item.tf.Rotate(180f * dt, 120f * dt, 0f);
                    clods[i] = item;
                }
                yield return null;
            }
            Destroy(root.gameObject);
        }

        private void BuildSelectionRing(Color col)
        {
            GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "SelectionRing";
            Destroy(ring.GetComponent<Collider>());
            ring.transform.SetParent(transform, false);
            ring.transform.localPosition = new Vector3(0f, 0.02f, 0f);
            float sz = Profile.unitClass == UnitClass.Infantry ? 0.88f
                     : (Profile.footprint == UnitFootprint.SingleHex ? 1.12f : 1.48f);
            ring.transform.localScale = new Vector3(sz, 0.02f, sz);
            ring.GetComponent<Renderer>().sharedMaterial = FactionCommandPalette.CreateUrpLit("SelRingMat", col, 0.1f, 0.5f, col * 2.2f);
            ring.SetActive(false);
            _selectionRing = ring.transform;
        }

        private void BuildDomainProjector(Material glowMat, float altitude)
        {
            GameObject line = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            line.name = "AltitudeProjector";
            Destroy(line.GetComponent<Collider>());
            line.transform.SetParent(transform, false);
            line.transform.localPosition = new Vector3(0f, -altitude * 0.5f, 0f);
            line.transform.localScale = new Vector3(0.035f, altitude * 0.5f, 0.035f);
            line.GetComponent<Renderer>().sharedMaterial = glowMat;
            _groundProjector = line.transform;
        }

        private static GameObject Part(PrimitiveType type, string name, Vector3 pos, Vector3 scale, Material mat, Transform parent)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }
    }
}
