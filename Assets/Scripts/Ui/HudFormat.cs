namespace XCity
{
    // Text and sizes for the play-screen HUD. Plain C# so the tests can run it without Unity.
    internal static class HudFormat
    {
        internal static string Money(int money) => "$" + money.ToString("N0");
        internal static string Net(int net, string perTick) => net.ToString("+#,##0;-#,##0;0") + perTick;
        internal static string Count(int count) => count.ToString("N0");
        internal static string Percent(int value) => value + "%";
        internal static string Day(string dayWord, long dayIndex) => dayWord + (dayIndex + 1);
        // Minutes since midnight, shown in 10-minute steps so the clock text changes six times an hour.
        internal static string Clock(int minutes) => $"{minutes / 60 % 24:00}:{minutes % 60 / 10 * 10:00}";

        // Demand runs -100..100; the bar shows it as a 0..1 fill. Offices only grow, so their bar starts at 0.
        internal static float DemandFill(int demand) => Clamp01((demand + 100) / 200f);
        internal static float OfficeFill(int demand) => Clamp01(demand / 100f);

        // UI Toolkit points to the uGUI HUD canvas, which is ScaleWithScreenSize, match width.
        internal static float CanvasUnits(float points, float pixelsPerPoint, float screenWidth, float referenceWidth) =>
            screenWidth <= 0f ? points : points * pixelsPerPoint * referenceWidth / screenWidth;

        private static float Clamp01(float value) => value < 0f ? 0f : value > 1f ? 1f : value;
    }
}
