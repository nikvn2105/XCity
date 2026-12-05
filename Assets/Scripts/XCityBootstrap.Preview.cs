#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections;
using UnityEngine.UI;
using System.IO;
using UnityEngine;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private string _previewOutput;
        private static bool OpeningPreview => Array.IndexOf(Environment.GetCommandLineArgs(), "-xcityOpeningPreview") >= 0;
        private static bool HasTerrainArg(string name) => Array.IndexOf(Environment.GetCommandLineArgs(), name) >= 0;

        private static string GetPreviewOutputArg()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-xcityPreview" && !string.IsNullOrEmpty(args[i + 1]))
                    return args[i + 1];
            }
            return null;
        }

        private IEnumerator CapturePreviewShots()
        {
            Debug.Log("XCITY_PREVIEW_START");
            Directory.CreateDirectory(_previewOutput);
            if (HasTerrainArg("-xcityBuildCardArt"))
            {
                try
                {
                    CaptureBuildCardArt();
                    Application.Quit();
                }
                catch (Exception error)
                {
                    Debug.LogException(error);
                    Application.Quit(1);
                }
                yield break;
            }

            if (LightingEvidencePreview) yield return RunLightingEvidence();
            else if (OpeningPreview) yield return CaptureOpeningPreview();
            else if (HasTerrainArg("-xcityFleetEvidence")) yield return CaptureFleetEvidence();
            else if (HasTerrainArg("-xcityHudPreview")) yield return CaptureHudPreview();
            else if (HasTerrainArg("-xcitySettingsPreview")) yield return CaptureSettingsPreview();
            else if (HasTerrainArg("-xcityBudgetPreview")) yield return CaptureBudgetPreview();
            else if (HasTerrainArg("-xcityStatisticsPreview")) yield return CaptureStatisticsPreview();
            else if (HasTerrainArg("-xcityUiKitPreview")) yield return CaptureUiKitPreview();
            else if (HasTerrainArg("-xcityCameraControlsPreview")) yield return CaptureCameraControlsPreview();
            else if (HasTerrainArg("-xcityBuildBarPreview")) yield return CaptureBuildBarPreview();
            else if (HasTerrainArg("-xcityInspectorPreview")) yield return CaptureInspectorPreview();
            else if (HasTerrainArg("-xcityRoadReview")) yield return CaptureToolReviewPreview("road");
            else if (HasTerrainArg("-xcityRouteReview")) yield return CaptureToolReviewPreview("route");
            else if (HasTerrainArg("-xcityPipeReview")) yield return CaptureToolReviewPreview("pipe");
            else if (HasTerrainArg("-xcityMenuPreview")) yield return CaptureMenuPreview();
            else yield return CaptureGridlessCity();
        }

        private sealed class StarterPreviewCapture : IDisposable
        {
            private readonly Camera _camera;
            private readonly RenderTexture _previous, _active;
            private readonly RenderTexture _target = new RenderTexture(1280, 720, 24);
            private readonly Texture2D _texture = new Texture2D(1280, 720, TextureFormat.RGB24, false);

            internal StarterPreviewCapture(Camera camera)
            {
                _camera = camera;
                _previous = camera.targetTexture;
                _active = RenderTexture.active;
                if (LightingEvidencePreview)
                    _target.antiAliasing = Mathf.Max(1, QualitySettings.antiAliasing);
                camera.targetTexture = _target;
            }

            internal void Write(string path)
            {
                _camera.Render();
                RenderTexture.active = _target;
                _texture.ReadPixels(new Rect(0, 0, _texture.width, _texture.height), 0, 0);
                _texture.Apply();
                File.WriteAllBytes(path, _texture.EncodeToPNG());
            }

            public void Dispose()
            {
                _camera.targetTexture = _previous;
                RenderTexture.active = _active;
                Destroy(_target);
                Destroy(_texture);
            }
        }

        private static void PreviewDeliveryClick(UnityEngine.UI.Button button)
        {
            var click = new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current);
            button.OnPointerClick(click);
        }

        private static Button MenuPreviewButton(Transform parent, string caption)
        {
            foreach (Button button in parent.GetComponentsInChildren<Button>())
                if (UiButtonCaption(button).text == caption) return button;
            throw new InvalidOperationException($"Missing menu action: {caption}");
        }

        private static void CheckReview(bool condition, string issue)
        {
            if (!condition) throw new InvalidOperationException($"Construction preview: {issue}.");
        }
    }
}
#endif
