#if UNITY_IOS && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace XCity
{
    internal static class XCityHaptics
    {
        internal static bool Enabled { get; set; } = true;

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void XCityRoadSnapHaptic();

        [DllImport("__Internal")]
        private static extern void XCityBuildImpactHaptic();

        [DllImport("__Internal")]
        private static extern void XCityBulldozeImpactHaptic();

        [DllImport("__Internal")]
        private static extern void XCityMilestoneHaptic();

        [DllImport("__Internal")]
        private static extern void XCityAlertHaptic();
#endif

        internal static void Snap()
        {
            if (!Enabled) return;
#if UNITY_IOS && !UNITY_EDITOR
            XCityRoadSnapHaptic();
#endif
        }

        internal static void Build()
        {
            if (!Enabled) return;
#if UNITY_IOS && !UNITY_EDITOR
            XCityBuildImpactHaptic();
#endif
        }

        internal static void Bulldoze()
        {
            if (!Enabled) return;
#if UNITY_IOS && !UNITY_EDITOR
            XCityBulldozeImpactHaptic();
#endif
        }

        internal static void Milestone()
        {
            if (!Enabled) return;
#if UNITY_IOS && !UNITY_EDITOR
            XCityMilestoneHaptic();
#endif
        }

        internal static void Alert()
        {
            if (!Enabled) return;
#if UNITY_IOS && !UNITY_EDITOR
            XCityAlertHaptic();
#endif
        }
    }
}
