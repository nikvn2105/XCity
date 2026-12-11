using System;
using Xunit;

namespace XCity.Tests
{
    internal static class AllocationProbe
    {
        // A real allocation in deterministic code repeats on every attempt. CI has shown rare one-off
        // per-thread counts (3–6 KB, cause not yet found) that do not, so re-measure before failing.
        internal static long Measure(Action body, int attempts = 3)
        {
            long bytes = 0;
            for (int i = 0; i < attempts; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                body();
                bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                if (bytes == 0) return 0;
                Console.Error.WriteLine($"AllocationProbe: attempt {i + 1} allocated {bytes} bytes");
            }
            return bytes;
        }
    }

    [Collection("V2 allocation measurements")]
    public sealed class AllocationProbeTests
    {
        private static object _sink;

        [Fact]
        public void ReportsAllocationThatRepeatsOnEveryAttempt()
        {
            Assert.True(AllocationProbe.Measure(() => _sink = new byte[64]) > 0);
            Assert.Equal(0, AllocationProbe.Measure(() => _sink = null));
        }
    }
}
