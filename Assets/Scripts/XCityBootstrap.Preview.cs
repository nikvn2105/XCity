#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.UIElements;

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
            if (DemoTrailerPreview)
            {
                yield return RunDemoTrailer();
                yield break;
            }
            if (HasTerrainArg("-xcityBuildCardArt"))
            {
                try
                {
                    Directory.CreateDirectory(_previewOutput);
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
            if (HasTerrainArg("-xcityBuildingEvidence"))
            {
                yield return CaptureBuildingEvidence();
                yield break;
            }
            Directory.CreateDirectory(_previewOutput);

            if (LightingEvidencePreview) yield return RunLightingEvidence();
            else if (OpeningPreview) yield return CaptureOpeningPreview();
            else if (HasTerrainArg("-xcityCitizenEvidence")) yield return CaptureCitizenEvidence();
            else if (HasTerrainArg("-xcityFleetEvidence")) yield return CaptureFleetEvidence();
            else if (HasTerrainArg("-xcityHudPreview")) yield return CaptureHudPreview();
            else if (HasTerrainArg("-xcityRoadHudEvidence")) yield return CaptureRoadHudEvidence();
            else if (HasTerrainArg("-xcityRoadJoinEvidence")) yield return CaptureRoadJoinEvidence();
            else if (HasTerrainArg("-xcityRoundaboutEvidence")) yield return CaptureRoundaboutEvidence();
            else if (HasTerrainArg("-xcityWasteEvidence")) yield return CaptureWasteEvidence();
            else if (HasTerrainArg("-xcitySettingsPreview")) yield return CaptureSettingsPreview();
            else if (HasTerrainArg("-xcityBudgetPreview")) yield return CaptureBudgetPreview();
            else if (HasTerrainArg("-xcityStatisticsPreview")) yield return CaptureStatisticsPreview();
            else if (HasTerrainArg("-xcityCameraControlsPreview")) yield return CaptureCameraControlsPreview();
            else if (HasTerrainArg("-xcityBuildBarPreview")) yield return CaptureBuildBarPreview();
            else if (HasTerrainArg("-xcityBuildingTransferEvidence")) yield return CaptureBuildingTransferEvidence();
            else if (HasTerrainArg("-xcityHighwayNodeEvidence")) yield return CaptureHighwayNodeEvidence();
            else if (HasTerrainArg("-xcityJunctionCurbsEvidence")) yield return CaptureJunctionCurbsEvidence();
            else if (HasTerrainArg("-xcityParkingStripeEvidence")) yield return CaptureParkingStripeEvidence();
            else if (HasTerrainArg("-xcityInspectorPreview")) yield return CaptureInspectorComparison();
            else if (HasTerrainArg("-xcityRoadEditReview")) yield return CaptureToolReviewPreview("road-edit");
            else if (HasTerrainArg("-xcityRoadReview")) yield return CaptureToolReviewPreview("road");
            else if (HasTerrainArg("-xcityRouteReview")) yield return CaptureToolReviewPreview("route");
            else if (HasTerrainArg("-xcityPipeReview")) yield return CaptureToolReviewPreview("pipe");
            else if (HasTerrainArg("-xcityMenuPreview")) yield return CaptureMenuPreview();
            else if (HasTerrainArg("-xcityFinalHudPreview")) yield return CaptureFinalHudPreview();
            else yield return CaptureGridlessCity();
        }

        private IEnumerator CaptureFinalHudPreview()
        {
            yield return PreparePanelPreview();
            if (!PreviewStep(() =>
            {
                SetupTutorial(preview: true);
                Expect(Shown(_questCard) && _dockSpotlight?.parent != null, "The quest and its dock highlight did not open.");
            })) yield break;
            yield return new WaitForEndOfFrame();
            if (!PreviewStep(() =>
            {
                Expect(_questCard.worldBound.height > 0f && !_questCard.worldBound.Overlaps(_dockRow[0].worldBound),
                    "The quest is empty or overlaps the dock.");
                WriteUiKitPreviewFrame("tutorial.png");
                PreviewClick(_questCard.Q<Button>());
                Expect(!_tutorialActive && !Shown(_questCard) && _dockSpotlight.parent == null, "Skipping kept the tutorial visible.");
                ToggleSettings();
                OpenCrashLog();
                Expect(_crashLogScreen.Shown && !_settingsScreen.Shown, "The crash log did not cover settings.");
                _crashLogBody.text = UiText.CrashLogEmpty;
                _captureToasts = true;
                ShowCrashLogToast(UiText.CrashLogCopied, ChipKind.Good);
                Expect(_toasts.Count == 1 && _ui.TopSafe[_ui.TopSafe.childCount - 1] == _toastRoot,
                    "The toast was not placed above the log viewer.");
            })) yield break;
            yield return new WaitForSecondsRealtime(.45f);
            yield return new WaitForEndOfFrame();
            if (!PreviewStep(() =>
            {
                Expect(_crashLogScreen.Panel.worldBound.height > 0f && _toasts[0].Root.worldBound.height > 0f,
                    "The log or toast is missing its layout.");
                WriteUiKitPreviewFrame("crash-log-toast.png");
                PreviewClick(_crashLogScreen.Panel.Q<Button>(className: "x-close"));
                Expect(SettingsOpen && _settingsScreen.Shown && !_crashLogScreen.Shown, "Closing the log did not restore settings.");
            })) yield break;
            Debug.Log("XCITY_FINAL_HUD tutorial=pass crash-log=pass toast=pass");
            Application.Quit();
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

        private void WriteUiKitPreviewFrame(string filename)
        {
            var image = ScreenCapture.CaptureScreenshotAsTexture();
            try { File.WriteAllBytes(Path.Combine(_previewOutput, filename), image.EncodeToPNG()); }
            finally { Destroy(image); }
        }

        private static void CheckReview(bool condition, string issue)
        {
            if (!condition) throw new InvalidOperationException($"Construction preview: {issue}.");
        }
    }
}
#endif
