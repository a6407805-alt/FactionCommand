using System;

namespace FactionCommand.Turns
{
    /// <summary>
    /// End-of-turn orbital logistics &amp; fuel state (Section 12).
    /// - Fighters / Strike Platforms / Drop Pods burn fuel in Orbit and must return to Air to refuel
    ///   at a friendly Airfield or Orbital Bay before relaunching.
    /// - Recon Satellites stay in Orbit permanently (no fuel burn).
    /// - Space Stations require ongoing Orbital Cargo Shuttle resupply; cutting the supply line triggers
    ///   a deorbit countdown ending in an impact crash onto whatever is underneath!
    /// </summary>
    public struct OrbitalUnitState
    {
        public bool requiresFuel;
        public int fuel;
        public int maxFuel;
        public int refuelTurnsRemaining;
        public bool isPermanentSatellite;
        public bool isSpaceStation;
        public int supplyTurnsRemaining;
        public int maxSupplyTurns;
        public int deorbitCountdown;
        public bool crashed;

        public static OrbitalUnitState FromRosterSpec(RosterUnitSpec spec, BalanceTuning tuning = null)
        {
            tuning ??= BalanceTuning.Default;
            if (spec == null) return default;
            int fuel = spec.maxOrbitalFuel > 0 ? spec.maxOrbitalFuel
                : (spec.id != null && spec.id.Contains("strike") ? tuning.OrbitalStrikeMaxFuel : tuning.OrbitalFighterMaxFuel);
            return new OrbitalUnitState
            {
                requiresFuel = spec.requiresOrbitalFuel,
                fuel = spec.requiresOrbitalFuel ? fuel : 0,
                maxFuel = spec.requiresOrbitalFuel ? fuel : 0,
                refuelTurnsRemaining = 0,
                isPermanentSatellite = spec.isPermanentSatellite,
                isSpaceStation = spec.isOrbitalStation,
                supplyTurnsRemaining = spec.isOrbitalStation ? tuning.SpaceStationMaxSupply : 0,
                maxSupplyTurns = spec.isOrbitalStation ? tuning.SpaceStationMaxSupply : 0,
                deorbitCountdown = 0,
                crashed = false
            };
        }
    }

    public static class OrbitalLogisticsRules
    {
        public static void StepEndOfTurn(
            ref OrbitalUnitState state,
            int currentLayer,
            bool atFriendlyRefuelFacility,
            bool shuttleSupplyAdjacent,
            bool hasFasterRefuelPerk,
            BalanceTuning tuning,
            out string logMessage,
            out bool mustReturnToAir,
            out bool crashedThisTurn)
        {
            tuning ??= BalanceTuning.Default;
            logMessage = "";
            mustReturnToAir = false;
            crashedThisTurn = false;

            if (state.crashed) return;
            if (state.isPermanentSatellite) return;

            // Space Station resupply / deorbit crash countdown
            if (state.isSpaceStation)
            {
                if (shuttleSupplyAdjacent)
                {
                    bool wasCritical = state.deorbitCountdown > 0;
                    state.supplyTurnsRemaining = Math.Max(1, state.maxSupplyTurns > 0 ? state.maxSupplyTurns : tuning.SpaceStationMaxSupply);
                    state.deorbitCountdown = 0;
                    if (wasCritical) logMessage = "Space Station resupplied by Orbital Cargo Shuttle — orbit stabilized!";
                    return;
                }

                if (state.supplyTurnsRemaining > 0)
                {
                    state.supplyTurnsRemaining--;
                    if (state.supplyTurnsRemaining == 0)
                    {
                        state.deorbitCountdown = Math.Max(1, tuning.SpaceStationDeorbitCountdown);
                        logMessage = $"WARNING: Space Station supply exhausted! Deorbit impact in {state.deorbitCountdown} turns unless an Orbital Cargo Shuttle resupplies it.";
                    }
                    return;
                }

                if (state.deorbitCountdown > 0)
                {
                    state.deorbitCountdown--;
                    if (state.deorbitCountdown <= 0)
                    {
                        state.crashed = true;
                        crashedThisTurn = true;
                        logMessage = "CRITICAL: Unsupplied Space Station has deorbited and crashed onto the battlefield!";
                    }
                    else
                    {
                        logMessage = $"WARNING: Space Station decaying — impact in {state.deorbitCountdown} turn(s)!";
                    }
                }
                return;
            }

            // Fuel-burning orbital craft (fighters, strike platforms, drop pods)
            if (!state.requiresFuel) return;

            if (currentLayer == SimLayer.Space)
            {
                state.fuel = Math.Max(0, state.fuel - Math.Max(1, tuning.OrbitalFuelBurnPerTurn));
                if (state.fuel <= 0)
                {
                    mustReturnToAir = true;
                    state.refuelTurnsRemaining = Math.Max(1, tuning.OrbitalRefuelTurns - (hasFasterRefuelPerk ? 1 : 0));
                    logMessage = $"Orbital craft out of fuel! Returning to Air altitude ({state.refuelTurnsRemaining}T refuel).";
                }
                else if (state.fuel == 1)
                {
                    logMessage = "Orbital craft low on fuel (1 turn left in orbit).";
                }
            }
            else
            {
                // Air or Ground layer: refuel when at/near a friendly Airfield or Orbital Bay
                if (state.fuel < state.maxFuel && atFriendlyRefuelFacility)
                {
                    if (state.refuelTurnsRemaining <= 0)
                        state.refuelTurnsRemaining = Math.Max(1, tuning.OrbitalRefuelTurns - (hasFasterRefuelPerk ? 1 : 0));
                    state.refuelTurnsRemaining = Math.Max(0, state.refuelTurnsRemaining - (hasFasterRefuelPerk ? 2 : 1));
                    if (state.refuelTurnsRemaining == 0)
                    {
                        state.fuel = state.maxFuel;
                        logMessage = "Orbital craft refueled and ready for launch.";
                    }
                    else
                    {
                        logMessage = $"Refueling orbital craft ({state.refuelTurnsRemaining}T remaining).";
                    }
                }
            }
        }
    }
}
