namespace BarPromenade
{
#if UNITY_EDITOR
    // Opt-in counters for the focused continuity replay. They exclude graph
    // evaluation, existing IK, cameras' collision queries and render readback.
    internal struct PlayerGaitCost : System.IDisposable
    {
        internal static bool Enabled;
        internal static long Ticks, Bytes, ClothTicks, ClothCalls, ClothBytes;
        private readonly long at, allocated;
        private readonly bool cloth;

        internal PlayerGaitCost(bool fabric)
        {
            cloth = fabric;
            allocated = Enabled ? System.GC.GetAllocatedBytesForCurrentThread() : 0;
            at = Enabled ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        }

        public void Dispose()
        {
            if (at == 0) return;
            long elapsed = System.Diagnostics.Stopwatch.GetTimestamp() - at;
            long delta = System.GC.GetAllocatedBytesForCurrentThread() - allocated;
            Ticks += elapsed;
            Bytes += delta;
            if (!cloth) return;
            ClothTicks += elapsed;
            ClothBytes += delta;
            ++ClothCalls;
        }

        internal static void Start()
        {
            Ticks = Bytes = ClothTicks = ClothCalls = ClothBytes = 0;
            Enabled = true;
        }
    }
#endif
}
