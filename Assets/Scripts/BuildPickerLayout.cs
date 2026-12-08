using System;

namespace XCity
{
    internal static class BuildPickerLayout
    {
        internal static float ClampOffset(float offset, float contentWidth, float viewportWidth) =>
            Math.Min(Math.Max(0f, offset), Math.Max(0f, contentWidth - viewportWidth));

        internal static (float Left, float Top, float Width, float Height) AnchoredMenuBounds(
            float viewportWidth, float viewportHeight, float anchorLeft, float anchorTop,
            float anchorWidth, float anchorHeight, float desiredHeight)
        {
            const float margin = 8f, gap = 4f;
            float width = Math.Min(Math.Max(0f, viewportWidth - 2 * margin), Math.Max(anchorWidth, 320f));
            float left = Math.Clamp(anchorLeft + anchorWidth - width, margin, Math.Max(margin, viewportWidth - width - margin));
            float above = Math.Max(0f, anchorTop - margin - gap);
            float below = Math.Max(0f, viewportHeight - anchorTop - anchorHeight - margin - gap);
            bool openBelow = below >= desiredHeight || below >= above;
            float height = Math.Min(desiredHeight, openBelow ? below : above);
            float top = openBelow ? anchorTop + anchorHeight + gap : anchorTop - gap - height;
            return (left, top, width, height);
        }

        internal static float HudPanelHeight(float viewportHeight, float preferredHeight = 0f)
        {
            // Top bar and bottom dock clearances. Content must fit inside the remaining safe area.
            float available = Math.Max(0f, viewportHeight - 58f - 82f);
            return preferredHeight > 0f ? Math.Min(preferredHeight, available) : available;
        }

        internal static float PanelWidth(float availableWidth, float cardWidth, int tabCount) =>
            Math.Min(Math.Max(0f, availableWidth), Math.Max(cardWidth, tabCount * 112f + 16f));
    }
}
