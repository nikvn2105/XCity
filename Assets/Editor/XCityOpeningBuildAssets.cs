#if XCITY_CAPTURE_PREVIEW
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace XCity
{
    internal sealed class XCityOpeningBuildAssets : BuildPlayerProcessor
    {
        public override void PrepareForBuild(BuildPlayerContext context)
        {
            if (context.BuildPlayerOptions.target != BuildTarget.StandaloneLinux64) return;
            const string archive = "XCityOpeningFrames.zip";
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "BuildSupport", archive));
            context.AddAdditionalPathToStreamingAssets(path, archive);
        }
    }
}
#endif
