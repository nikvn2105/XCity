using System;

namespace XCity
{
    internal readonly struct BuildingCardLayout
    {
        internal readonly float Width;
        internal readonly float Inset;
        internal readonly float ArtHeight;
        internal readonly float TitleTop;
        internal readonly float SizeTop;
        internal readonly float PriceTop;
        internal readonly float LockTop;
        internal readonly float Height;

        internal BuildingCardLayout(float width, float minTouch, float inset)
        {
            Width = Math.Max(width, minTouch);
            Inset = inset;
            ArtHeight = (Width - 2f * inset) * .62f;
            TitleTop = inset + ArtHeight + inset;
            SizeTop = TitleTop + 24f;
            PriceTop = SizeTop + 20f;
            LockTop = PriceTop + 20f;
            Height = LockTop + 36f + inset;
        }
    }
}
