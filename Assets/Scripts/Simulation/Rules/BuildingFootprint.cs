using System;
using System.Collections.Generic;

namespace XCity
{
    internal readonly struct BuildingFootprint
    {
        internal const int MaxSize = 64;
        internal readonly int Width, Depth;

        internal BuildingFootprint(int width, int depth)
        {
            if (width < 1 || width > MaxSize) throw new ArgumentOutOfRangeException(nameof(width));
            if (depth < 1 || depth > MaxSize) throw new ArgumentOutOfRangeException(nameof(depth));
            Width = width;
            Depth = depth;
        }

        internal bool IsMultiTile => Width > 1 || Depth > 1;
    }
}
