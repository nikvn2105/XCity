using System;

namespace XCity
{
    internal static class BuildPickerLayout
    {
        internal static float ClampOffset(float offset, float contentWidth, float viewportWidth) =>
            Math.Min(Math.Max(0f, offset), Math.Max(0f, contentWidth - viewportWidth));

        internal static float PanelWidth(float availableWidth, float cardWidth, int tabCount) =>
            Math.Min(Math.Max(0f, availableWidth), Math.Max(cardWidth, tabCount * 112f + 16f));
    }
}
