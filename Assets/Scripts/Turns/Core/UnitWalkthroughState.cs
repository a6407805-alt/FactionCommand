using System.Collections.Generic;

namespace FactionCommand.Turns
{
    /// <summary>
    /// Civilization-style per-turn unit walkthrough state machine (Part F4):
    ///  - Each planning turn starts fresh with all player units un-acted and not held.
    ///  - Giving a unit an order marks it acted; Hold Position removes it from *this* turn's walkthrough only
    ///    (resets completely next turn); Skip rotates the unit to the back of the queue so it is visited
    ///    again once every other un-acted unit has been visited.
    ///  - Pure C# (no UnityEngine) so Tools/TurnSimTests verifies every transition.
    /// </summary>
    public sealed class UnitWalkthroughState
    {
        private readonly HashSet<int> _acted = new HashSet<int>();
        private readonly HashSet<int> _heldThisTurn = new HashSet<int>();
        private readonly List<int> _skipQueue = new List<int>();

        public IReadOnlyCollection<int> HeldUnitIds => _heldThisTurn;
        public IReadOnlyCollection<int> ActedUnitIds => _acted;

        public void BeginNewTurn()
        {
            _acted.Clear();
            _heldThisTurn.Clear();
            _skipQueue.Clear();
        }

        public bool IsActed(int unitId) => _acted.Contains(unitId);
        public bool IsHeld(int unitId) => _heldThisTurn.Contains(unitId);
        public bool IsHandled(int unitId) => _acted.Contains(unitId) || _heldThisTurn.Contains(unitId);

        public void MarkActed(int unitId)
        {
            _acted.Add(unitId);
            _heldThisTurn.Remove(unitId);
            _skipQueue.Remove(unitId);
        }

        public void ClearActed(int unitId)
        {
            _acted.Remove(unitId);
        }

        public void MarkHeld(int unitId)
        {
            _heldThisTurn.Add(unitId);
            _skipQueue.Remove(unitId);
        }

        public void UnmarkHeld(int unitId)
        {
            _heldThisTurn.Remove(unitId);
        }

        public void SkipUnit(int unitId)
        {
            if (IsHandled(unitId)) return;
            _skipQueue.Remove(unitId);
            _skipQueue.Add(unitId);
        }

        public int RemainingCount(IReadOnlyList<int> teamUnitIds)
        {
            if (teamUnitIds == null) return 0;
            int count = 0;
            for (int i = 0; i < teamUnitIds.Count; i++)
                if (!IsHandled(teamUnitIds[i])) count++;
            return count;
        }

        public bool AllUnitsHandled(IReadOnlyList<int> teamUnitIds) => RemainingCount(teamUnitIds) == 0;

        /// <summary>
        /// Picks the next un-acted, un-held unit ID: prioritizes un-skipped units first, then rotates
        /// through skipped units in skip order so skipped units return after everyone else is visited.
        /// </summary>
        public int GetNextPendingUnit(IReadOnlyList<int> teamUnitIds, int currentUnitId = -1)
        {
            if (teamUnitIds == null || teamUnitIds.Count == 0) return -1;

            int startIdx = 0;
            if (currentUnitId >= 0)
            {
                for (int i = 0; i < teamUnitIds.Count; i++)
                    if (teamUnitIds[i] == currentUnitId) { startIdx = (i + 1) % teamUnitIds.Count; break; }
            }

            // Pass 1: un-acted, un-held, and not currently deferred in _skipQueue
            for (int offset = 0; offset < teamUnitIds.Count; offset++)
            {
                int id = teamUnitIds[(startIdx + offset) % teamUnitIds.Count];
                if (!IsHandled(id) && !_skipQueue.Contains(id))
                    return id;
            }

            // Pass 2: skipped units cycle back once every non-skipped unit is done!
            var liveSet = new HashSet<int>(teamUnitIds);
            for (int i = 0; i < _skipQueue.Count; i++)
            {
                int sid = _skipQueue[i];
                if (liveSet.Contains(sid) && !IsHandled(sid))
                {
                    if (sid == currentUnitId && RemainingCount(teamUnitIds) > 1) continue;
                    return sid;
                }
            }
            return RemainingCount(teamUnitIds) > 0 && liveSet.Contains(currentUnitId) && !IsHandled(currentUnitId)
                ? currentUnitId
                : -1;
        }
    }
}
