using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private string _previewOutput;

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

            Shader.SetGlobalFloat("_XCityTime", 12.5f);
            _dayNight?.SetMode(LightingMode.Day);
            _construction?.SeedPreviewSites();
            var previewCenter = Vector3.one * ((CitySimulation.LegacyOffset + 16) * CellSize);
            _camTarget = new Vector3(previewCenter.x, 0f, previewCenter.z);
            UpdateCameraTransform();
            RefreshSceneDetail(int.MaxValue);
            _industrialSmoke?.Prewarm(15f);
            _construction?.Update(0.05f, true, LocalView);
            _vehicles?.Prewarm(20f);
            _helicopters?.Prewarm(14f);
            _watercraft?.Prewarm(8f);
            _citizens?.Prewarm(18f);
            RefreshWorldMap();
            File.WriteAllBytes(Path.Combine(_previewOutput, "world-map.png"), _worldMapTexture.EncodeToPNG());

            var shots = new (string Name, Vector3 Target, float Distance, float Pitch, float Yaw)[]
            {
                ("nha-xe-buyt", new Vector3(104f, 0.8f, 104f), 18f, 37f, 113f),
                ("bai-do-xe", new Vector3(104f, 0.35f, 116f), 16f, 52f, 112f),
                ("nha-xe-buyt-ban-dem", new Vector3(104f, 0.8f, 104f), 18f, 37f, 113f)
            };

            const int width = 1280;
            const int height = 720;
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            RenderTexture prevActive = RenderTexture.active;
            RenderTexture prevCamTarget = _cam.targetTexture;
            WorldView lastPrewarmed = LocalView;

            try
            {
                _cam.targetTexture = rt;
                for (int i = 0; i < shots.Length; i++)
                {
                    var shot = shots[i];
                    _dayNight?.SetMode(shot.Name.EndsWith("-ban-dem", StringComparison.Ordinal) ? LightingMode.Night : LightingMode.Day);
                    float offset = CitySimulation.LegacyOffset * CellSize;
                    _camTarget = shot.Target + new Vector3(offset, 0f, offset);
                    _camDistance = shot.Distance;
                    _camPitch = shot.Pitch;
                    _camYaw = shot.Yaw;
                    UpdateCameraTransform();
                    RefreshSceneDetail(int.MaxValue);
                    if (_chunkScheduler.ShowEffects && !LocalView.SameAnchor(lastPrewarmed))
                    {
                        lastPrewarmed = LocalView;
                        _vehicles?.Prewarm(8f);
                        _watercraft?.Prewarm(5f);
                        _citizens?.Prewarm(6f);
                    }
                    var counts = _chunkScheduler.GetChunkCounts();
                    Debug.Log($"XCITY_PREVIEW_LOD {shot.Name} full={counts.Full} overview={counts.Overview} hidden={counts.Hidden} effects={_chunkScheduler.ShowEffects}");

                    _cam.Render();
                    RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                    tex.Apply();

                    string path = Path.Combine(_previewOutput, $"{i:00}-{shot.Name}.png");
                    File.WriteAllBytes(path, tex.EncodeToPNG());
                    Debug.Log($"XCITY_PREVIEW_SHOT {path}");
                }
            }
            finally
            {
                _cam.targetTexture = prevCamTarget;
                RenderTexture.active = prevActive;
                Destroy(rt);
                Destroy(tex);
            }

            Debug.Log("XCITY_PREVIEW_DONE");
            Application.Quit();
            yield break;
        }
    }
}
