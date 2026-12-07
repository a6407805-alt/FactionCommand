using System;
using System.Collections.Generic;

namespace FactionCommand.Turns
{
    public enum EventPriority
    {
        Low = 0,
        Medium = 1,
        High = 2
    }

    /// <summary>
    /// Fog-of-war filtering and priority ranking for the turn resolution replay and end-of-turn combat log (Section 11).
    /// Pure C# (no UnityEngine) so visibility guarantees are covered by Tools/TurnSimTests.
    /// </summary>
    public static class ReplayFilterRules
    {
        public static EventPriority ClassifyPriority(ResolutionEvent ev)
        {
            if (ev == null) return EventPriority.Low;
            switch (ev.kind)
            {
                case ResolutionEventKind.Killed:
                case ResolutionEventKind.OrbitalCrash:
                case ResolutionEventKind.Captured:
                case ResolutionEventKind.VeterancyUp:
                    return EventPriority.High;
                case ResolutionEventKind.Impact:
                    return ev.splashRadius >= 2.0f ? EventPriority.High : EventPriority.Medium;
                case ResolutionEventKind.Damaged:
                case ResolutionEventKind.BurnDamage:
                case ResolutionEventKind.Fired:
                case ResolutionEventKind.BuildStarted:
                    return EventPriority.Medium;
                default:
                    return EventPriority.Low;
            }
        }

        public static bool IsEventVisibleToTeam(
            ResolutionEvent ev,
            int viewingTeamId,
            Func<int, int> teamOfUnit,
            Func<HexKey, bool> isHexVisibleToTeam)
        {
            if (ev == null) return false;
            if (teamOfUnit != null)
            {
                if (ev.unitId >= 0 && teamOfUnit(ev.unitId) == viewingTeamId) return true;
                if (ev.targetUnitId >= 0 && teamOfUnit(ev.targetUnitId) == viewingTeamId) return true;
            }
            if (isHexVisibleToTeam != null && isHexVisibleToTeam(ev.hex)) return true;
            return false;
        }

        public static List<ResolutionEvent> FilterEventsForTeam(
            IEnumerable<ResolutionEvent> events,
            int viewingTeamId,
            Func<int, int> teamOfUnit,
            Func<HexKey, bool> isHexVisibleToTeam)
        {
            var result = new List<ResolutionEvent>();
            if (events == null) return result;
            foreach (ResolutionEvent ev in events)
                if (IsEventVisibleToTeam(ev, viewingTeamId, teamOfUnit, isHexVisibleToTeam))
                    result.Add(ev);
            return result;
        }

        /// <summary>
        /// Builds the concise, strictly fog-limited end-of-turn combat log (hits, kills, captures,
        /// rank-ups, and orbital crashes) whether the replay was watched or skipped.
        /// </summary>
        public static List<string> BuildEndOfTurnLog(
            IEnumerable<ResolutionEvent> events,
            int viewingTeamId,
            Func<int, int> teamOfUnit,
            Func<HexKey, bool> isHexVisibleToTeam)
        {
            var lines = new List<string>();
            foreach (ResolutionEvent ev in FilterEventsForTeam(events, viewingTeamId, teamOfUnit, isHexVisibleToTeam))
            {
                switch (ev.kind)
                {
                    case ResolutionEventKind.Killed:
                    case ResolutionEventKind.Damaged:
                    case ResolutionEventKind.BurnDamage:
                    case ResolutionEventKind.Captured:
                    case ResolutionEventKind.VeterancyUp:
                    case ResolutionEventKind.OrbitalCrash:
                    case ResolutionEventKind.BuildStarted:
                    case ResolutionEventKind.RoadDamaged:
                        if (!string.IsNullOrWhiteSpace(ev.text)) lines.Add(ev.text);
                        break;
                    case ResolutionEventKind.Impact:
                        if (ev.splashRadius >= 1.5f && !string.IsNullOrWhiteSpace(ev.text)) lines.Add(ev.text);
                        break;
                }
            }
            return lines;
        }
    }
}
