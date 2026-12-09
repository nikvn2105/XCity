using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace XCity.EditorTools
{
    // Sets the default app icon before every build, so CI builds pick it up too.
    // Unity derives every iOS icon size from the default icon when no per-platform icons are set.
    internal sealed class XCityAppIcon : IPreprocessBuildWithReport
    {
        private const string IconPath = "Assets/Branding/XCityAppIcon.png";

        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
            if (icon == null)
            {
                AssetDatabase.ImportAsset(IconPath, ImportAssetOptions.ForceSynchronousImport |
                    ImportAssetOptions.ForceUpdate);
                icon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
            }
            if (icon == null || icon.width != 1024 || icon.height != 1024)
                throw new BuildFailedException($"XCity requires a 1024×1024 app icon at {IconPath}.");

            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
            if (report.summary.platform == BuildTarget.iOS)
            {
                foreach (PlatformIconKind kind in PlayerSettings.GetSupportedIconKinds(NamedBuildTarget.iOS))
                {
                    PlatformIcon[] slots = PlayerSettings.GetPlatformIcons(NamedBuildTarget.iOS, kind);
                    foreach (PlatformIcon slot in slots) slot.SetTexture(icon);
                    PlayerSettings.SetPlatformIcons(NamedBuildTarget.iOS, kind, slots);
                }
            }
        }
    }
}
