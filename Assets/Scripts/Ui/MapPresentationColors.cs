using UnityEngine;

namespace XCity
{
    // Colours applied to world guides and category artwork.
    internal static class MapPresentationColors
    {
        internal static readonly Color RoadGray = new Color(.66f, .72f, .80f);
        internal static readonly Color Residential = new Color(.29f, .83f, .46f);
        internal static readonly Color Utilities = new Color(.96f, .84f, .28f);
        internal static readonly Color Services = new Color(.95f, .48f, .48f);
        internal static readonly Color Education = new Color(.66f, .55f, .96f);
        internal static readonly Color MapTeal = new Color(.24f, .81f, .81f);
        internal static readonly Color Selected = new Color32(36, 82, 106, 255);
        internal static readonly Color Warning = new Color(1f, .82f, .25f);
        internal static readonly Color Danger = new Color(.58f, .24f, .24f);
    }
}
