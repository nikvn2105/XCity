namespace XCity
{
    internal static class CameraLookSpeed
    {
        internal const int DefaultSensitivity = 175;

        internal static float HoldScale(int sensitivity, bool slowMotion, bool driverView) =>
            slowMotion ? 1f : sensitivity / 100f * (driverView ? 1f : 2f);

        // The old edge taps were fixed at the default sensitivity, even with SloMo off.
        internal static float StepScale(int sensitivity, bool slowMotion, bool driverView) =>
            slowMotion || driverView ? 1f : 2f * sensitivity / DefaultSensitivity;
    }
}
