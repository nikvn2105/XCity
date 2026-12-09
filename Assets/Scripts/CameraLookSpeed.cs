namespace XCity
{
    internal static class CameraLookSpeed
    {
        internal const int DefaultSensitivity = 175;

        internal static float HoldScale(int sensitivity, bool slowMotion, bool driverView) =>
            slowMotion ? 1f : (driverView ? 2f : 4f) * sensitivity / 100f;

        internal static float StepScale(int sensitivity, bool slowMotion, bool driverView) =>
            slowMotion ? 1f : (driverView ? 2f : 4f) * sensitivity / DefaultSensitivity;
    }
}
