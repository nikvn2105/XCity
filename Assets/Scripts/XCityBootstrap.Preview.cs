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
            if (HasTerrainArg("-xcityBuildCardArt") || HasTerrainArg("-xcityStatisticsPreview"))
            {
                try
                {
                    if (HasTerrainArg("-xcityBuildCardArt")) CaptureBuildCardArt();
                    else VerifyStatisticsChartPreview();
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
            else if (HasTerrainArg("-xcityHudPreview")) yield return CaptureHudPreview();
            else if (HasTerrainArg("-xcitySettingsPreview")) yield return CaptureSettingsPreview();
            else if (HasTerrainArg("-xcityUiKitPreview")) yield return CaptureUiKitPreview();
            else if (HasTerrainArg("-xcityCameraControlsPreview")) yield return CaptureCameraControlsPreview();
            else if (HasTerrainArg("-xcityBuildBarPreview")) yield return CaptureBuildBarPreview();
            else yield return CaptureGridlessCity();
        }

        private Vector3 BuildDiamondPreview(out DiamondInterchange diamond)
        {
            bool sandbox = _city.Sandbox;
            _city.Sandbox = true;
            try
            {
                for (int x = 280; x < GridSize - 20; x++)
                for (int z = 160; z < GridSize - 20; z++)
                {
                    if (!WorldTerrain.IsLand(x - 17, z) || !WorldTerrain.IsLand(x + 17, z)) continue;
                    var segment = new RoadSegment(x - 16.5f, z + .5f, x + .5f, z + .5f,
                        x + 17.5f, z + .5f, RoadType.Highway);
                    if (!_city.TryBuildSegment(segment, out _)) continue;
                    if (!_city.TryBuildDiamond(x, z))
                    {
                        _city.TryUndoBuild();
                        continue;
                    }
                    diamond = _city.DiamondAt(x, z);
                    var approaches = new (int, int)[4];
                    for (int side = -1; side <= 1; side += 2)
                    {
                        for (int i = 0; i < approaches.Length; i++) approaches[i] = (x, z + side * (i + 6));
                        _city.TryBuildRoad(approaches, RoadType.Street);
                    }
                    float offset = CitySimulation.LegacyOffset;
                    return new Vector3((x + .5f - offset) * CellSize, diamond.Height, (z + .5f - offset) * CellSize);
                }
            }
            finally { _city.Sandbox = sandbox; }
            throw new InvalidOperationException("Could not place the diamond interchange preview.");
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

        private void VerifyStatisticsChartPreview()
        {
            ToggleBudget();
            _statisticsTab.onClick.Invoke();
            var renderer = _statisticsChart.GetComponent<CanvasRenderer>();
            if (renderer == null || _statSelection.text != UiText.StatsNoHistory)
                throw new InvalidOperationException("The statistics tab did not open with a renderer and an empty history.");

            Canvas.ForceUpdateCanvases();
            if (renderer.materialCount == 0)
                throw new InvalidOperationException("The statistics chart could not rebuild with an empty history.");

            _city.CityHistory.Add(new CityDaySample { day = 1, population = 100, money = 50000 });
            var latest = new CityDaySample { day = 2, population = 150, money = 51000 };
            _city.CityHistory.Add(latest);
            _statMetrics[1].onClick.Invoke();
            Canvas.ForceUpdateCanvases();
            if (renderer.materialCount == 0 || _statSelection.text != UiText.StatsPoint(latest, 1) ||
                _statAxis[2].text != UiText.StatsAxisValue(latest.money, 1))
                throw new InvalidOperationException("The statistics chart could not rebuild with the populated money series.");

            _budgetTab.onClick.Invoke();
            _statisticsTab.onClick.Invoke();
            Canvas.ForceUpdateCanvases();
            if (_statisticsChart.GetComponent<CanvasRenderer>() != renderer || !renderer.gameObject.activeInHierarchy)
                throw new InvalidOperationException("The statistics chart lost its renderer when reopening the tab.");

            Debug.Log("XCITY_STATISTICS_CHART empty=pass populated=pass reopened=pass");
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
