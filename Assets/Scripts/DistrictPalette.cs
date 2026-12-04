using UnityEngine;

namespace XCity
{
    internal static class DistrictPalette
    {
        internal static Color32 DistrictColor(int index) => Palette[index];
        private static readonly Color32[] Palette =
        {
            new Color32(57, 183, 244, 255), new Color32(245, 158, 52, 255),
            new Color32(54, 202, 111, 255), new Color32(225, 87, 159, 255),
            new Color32(151, 119, 242, 255), new Color32(239, 221, 78, 255),
            new Color32(35, 201, 195, 255), new Color32(233, 82, 71, 255),
            new Color32(106, 151, 235, 255), new Color32(185, 124, 74, 255),
            new Color32(162, 209, 77, 255), new Color32(238, 133, 214, 255),
            new Color32(171, 170, 191, 255), new Color32(255, 181, 151, 255),
            new Color32(30, 150, 137, 255), new Color32(143, 78, 184, 255)
        };
    }
}
