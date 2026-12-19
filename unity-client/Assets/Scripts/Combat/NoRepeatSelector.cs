using System;

namespace LightWars.Combat
{
    /// <summary>
    /// Guarantees the same variation index is never selected twice in a row.
    /// </summary>
    public sealed class NoRepeatSelector
    {
        private readonly Random _rng;
        private int _lastIndex = -1;

        public NoRepeatSelector(int? seed = null)
        {
            _rng = seed.HasValue ? new Random(seed.Value) : new Random();
        }

        public int Next(int count)
        {
            if (count <= 0) return -1;
            if (count == 1)
            {
                _lastIndex = 0;
                return 0;
            }

            int pick = _rng.Next(0, count - 1);
            if (pick >= _lastIndex && _lastIndex >= 0)
            {
                pick++;
            }
            _lastIndex = pick;
            return pick;
        }
    }
}
