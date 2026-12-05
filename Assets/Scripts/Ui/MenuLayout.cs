using System;

namespace XCity
{
    internal static class MenuLayout
    {
        // How far to raise a dialog so its text field sits gap above the on-screen keyboard. Panel points, y down;
        // the field never rises past safeTop. Positions are taken before any lift.
        internal static float KeyboardLift(float fieldTop, float fieldBottom, float keyboardTop, float safeTop, float gap)
        {
            float lift = fieldBottom + gap - keyboardTop, room = fieldTop - safeTop;
            // Written so a layout that is not ready yet (NaN) gives no lift.
            return lift > 0f && room > 0f ? Math.Min(lift, room) : 0f;
        }
    }
}
