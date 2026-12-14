using System;
using UnityEditor;
using UnityEngine;

namespace XCity
{
    internal sealed class XCityAudioImporter : AssetPostprocessor
    {
        private const string Root = "Assets/Resources/Audio/";

        public override uint GetVersion() => 3;

        private void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith(Root, StringComparison.Ordinal)) return;
            var importer = (AudioImporter)assetImporter;
            var settings = importer.defaultSampleSettings;
            if (assetPath.StartsWith(Root + "ambience/", StringComparison.Ordinal) ||
                assetPath.StartsWith(Root + "sfx/", StringComparison.Ordinal) ||
                assetPath.StartsWith(Root + "music/music_stinger_", StringComparison.Ordinal))
            {
                importer.forceToMono = true;
                settings.loadType = AudioClipLoadType.CompressedInMemory;
            }
            else if (assetPath.StartsWith(Root + "ui/", StringComparison.Ordinal))
                settings.loadType = AudioClipLoadType.DecompressOnLoad;
            else if (assetPath.StartsWith(Root + "music/", StringComparison.Ordinal))
            {
                settings.loadType = AudioClipLoadType.Streaming;
                settings.preloadAudioData = true;
            }
            else return;

            importer.defaultSampleSettings = settings;
        }
    }
}
