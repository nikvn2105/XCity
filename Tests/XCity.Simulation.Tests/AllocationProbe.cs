using System;
using Xunit;

namespace XCity.Tests
{
    internal static class AllocationProbe
    {
        internal static long Measure(Action body)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            body();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }

    [Collection("V2 allocation measurements")]
    public sealed class AllocationProbeTests
    {
        private static object _sink;

        [Fact]
        public void ReportsAllocationOnTheFirstAndOnlyInvocation()
        {
            int calls = 0;
            long bytes = AllocationProbe.Measure(() =>
            {
                if (calls++ == 0) _sink = new byte[64];
            });
            Assert.Equal(1, calls);
            Assert.True(bytes > 0);
            Assert.Equal(0, AllocationProbe.Measure(() => _sink = null));
        }

        [Fact]
        public void TestHostUsesNonConcurrentGcForAllocationMeasurements()
        {
            Assert.False(Assert.IsType<bool>(GC.GetConfigurationVariables()["ConcurrentGC"]));
        }
    }
}
