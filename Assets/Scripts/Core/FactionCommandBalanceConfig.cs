using UnityEngine;
using FactionCommand.Turns;

namespace FactionCommand.Core
{
    /// <summary>
    /// Designer-tunable ScriptableObject mirroring all BalanceTuning parameters so every
    /// gameplay number (starting stockpile, weapon specialty multipliers, blast falloff,
    /// two-roll accuracy, veterancy XP ratios, orbital fuel/supply, HQ upgrade costs) can
    /// be tuned directly in the Unity Inspector without touching C#.
    /// </summary>
    [CreateAssetMenu(fileName = "FactionCommandBalance", menuName = "FactionCommand/Balance Config")]
    public sealed class FactionCommandBalanceConfig : ScriptableObject
    {
        public BalanceTuning tuning = new BalanceTuning();

        private static FactionCommandBalanceConfig _cached;

        public static BalanceTuning Active
        {
            get
            {
                if (_cached == null)
                    _cached = Resources.Load<FactionCommandBalanceConfig>("FactionCommandBalance");
                if (_cached != null && _cached.tuning != null)
                {
                    BalanceTuning.Default = _cached.tuning;
                    return _cached.tuning;
                }
                return BalanceTuning.Default;
            }
        }
    }
}
