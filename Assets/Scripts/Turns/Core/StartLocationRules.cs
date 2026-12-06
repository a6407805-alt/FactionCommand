using System;
using System.Collections.Generic;

namespace FactionCommand.Turns
{
    [Serializable]
    public class StartPick
    {
        public int playerId;
        public HexKey hex;
        /// <summary>Accepted in an earlier reveal; a locked pick never has to move.</summary>
        public bool locked;
    }

    /// <summary>
    /// Civ-style start location rules. Everyone picks a start hex in secret; picks are revealed together.
    /// GUESS: picks must be at least <see cref="DefaultMinDistance"/> hexes apart. When two new picks are too close,
    /// both players pick again; a new pick too close to an already accepted one re-picks alone.
    /// </summary>
    public static class StartLocationRules
    {
        public const int DefaultMinDistance = 8;

        public static List<int> FindRepicks(IReadOnlyList<StartPick> picks, int minDistance = DefaultMinDistance)
        {
            var repick = new HashSet<int>();
            for (int i = 0; i < picks.Count; i++)
            {
                for (int j = i + 1; j < picks.Count; j++)
                {
                    StartPick a = picks[i], b = picks[j];
                    if (HexKey.Distance(a.hex, b.hex) >= minDistance) continue;
                    if (!a.locked) repick.Add(a.playerId);
                    if (!b.locked) repick.Add(b.playerId);
                }
            }
            var list = new List<int>(repick);
            list.Sort();
            return list;
        }
    }
}
