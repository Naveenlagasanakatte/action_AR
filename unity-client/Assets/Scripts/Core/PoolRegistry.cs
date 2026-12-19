using System.Collections.Generic;

namespace LightWars.Core
{
    public struct PoolStats
    {
        public string Name;
        public int Capacity;
        public int Live;
        public int Peak;
        public int Misses;
    }

    /// <summary>
    /// Central registry tracking capacity, live count, peak usage, and misses for all object pools.
    /// Steady-state misses/growth are flagged in development builds and asserted in tests.
    /// </summary>
    public sealed class PoolRegistry
    {
        private readonly Dictionary<string, PoolStats> _pools = new Dictionary<string, PoolStats>(16);

        public void RegisterPool(string name, int capacity)
        {
            if (string.IsNullOrEmpty(name)) return;
            _pools[name] = new PoolStats { Name = name, Capacity = capacity };
        }

        public void RecordUsage(string name, int liveCount, bool missed = false)
        {
            if (!_pools.TryGetValue(name, out PoolStats st)) return;
            st.Live = liveCount;
            if (liveCount > st.Peak) st.Peak = liveCount;
            if (missed)
            {
                st.Misses++;
                Log.Warning("PoolRegistry", $"Pool '{name}' missed/exhausted (cap={st.Capacity}, misses={st.Misses}).");
            }
            _pools[name] = st;
        }

        public bool TryGetStats(string name, out PoolStats stats) => _pools.TryGetValue(name, out stats);

        public int GetTotalMisses()
        {
            int total = 0;
            foreach (PoolStats st in _pools.Values) total += st.Misses;
            return total;
        }

        public void GetAll(List<PoolStats> results)
        {
            results.Clear();
            foreach (PoolStats st in _pools.Values) results.Add(st);
        }
    }
}
