#if UNITY_IOS && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace XCity
{
    internal static class XCityHaptics
    {
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void XCityRoadSnapHaptic();

        [DllImport("__Internal")]
        private static extern void XCityBuildImpactHaptic();

        [DllImport("__Internal")]
        private static extern void XCityBulldozeImpactHaptic();

        [DllImport("__Internal")]
        private static extern void XCityMilestoneHaptic();
#endif

        internal static void Snap()
        {
#if UNITY_IOS && !UNITY_EDITOR
            XCityRoadSnapHaptic();
#endif
        }

        internal static void Build()
        {
#if UNITY_IOS && !UNITY_EDITOR
            XCityBuildImpactHaptic();
#endif
        }

        internal static void Bulldoze()
        {
#if UNITY_IOS && !UNITY_EDITOR
            XCityBulldozeImpactHaptic();
#endif
        }

        internal static void Milestone()
        {
#if UNITY_IOS && !UNITY_EDITOR
            XCityMilestoneHaptic();
#endif
        }
    }
}
