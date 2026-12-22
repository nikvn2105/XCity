#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections;
using System.IO;
using UnityEngine;
using XCity.V2;
using EntityId = XCity.V2.EntityId;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private IEnumerator CaptureCitizenEvidence()
        {
            Application.runInBackground = true;
            Application.logMessageReceived += StopOnFailure;
            _dayNight.SetMode(LightingMode.Day);
            string statsPath = Path.Combine(_previewOutput, "citizen-renderer.tsv");
            using var stats = new StreamWriter(statsPath);
            stats.WriteLine("scene\tbackend\tagents\ttriangles\tsubmissions");
            int count = CitizenMeshFactory.ArchetypeCount;
            using (var catalog = new StreamWriter(Path.Combine(_previewOutput, "citizen-archetypes.tsv")))
            {
                catalog.WriteLine("id\tgroup\ttriangles");
                for (int i = 0; i < count; i++)
                {
                    var template = CitizenMeshFactory.GetArchetype(i);
                    Expect(Array.Exists(template.PartIds, p => p == CitizenMeshFactory.PartLeftLeg) &&
                        Array.Exists(template.PartIds, p => p == CitizenMeshFactory.PartShadow),
                        $"Archetype {i} needs a ground contact and a shadow.");
                    catalog.WriteLine($"{i}\t{template.Group}\t{template.Triangles.Length / 3}");
                }
            }

            const int columns = 8;
            int rows = (count + columns - 1) / columns;
            Vector3 corner = new Vector3(120, 320, 120);
            var center = corner + new Vector3((columns - 1) * 1.25f, .85f, (rows - 1) * 1.65f);
            var stage = new GameObject("Citizen evidence stage");
            var floor = new Mesh { name = "Citizen evidence floor" };
            var mb = new MeshBuilder();
            mb.SetFrame(corner, 0);
            mb.AddQuad(new Vector3(-4, 0, -4), new Vector3(-4, 0, rows * 3.3f + 4),
                new Vector3(columns * 2.5f + 4, 0, rows * 3.3f + 4), new Vector3(columns * 2.5f + 4, 0, -4),
                Vector3.up, new Color32(151, 156, 158, 255));
            mb.ApplyTo(floor);
            stage.AddComponent<MeshFilter>().sharedMesh = floor;
            stage.AddComponent<MeshRenderer>().sharedMaterial = _vertexColorMat;
            var camera = new GameObject("Citizen evidence camera").AddComponent<Camera>();
            camera.enabled = false;
            camera.orthographic = true;
            camera.orthographicSize = Mathf.Max(7.4f, rows * 1.65f);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.59f, .63f, .67f);
            camera.farClipPlane = 75f;
            using (var capture = new StarterPreviewCapture(camera))
            {
                for (int pass = SystemInfo.supportsInstancing ? 0 : 1; pass < 2; pass++)
                {
                    string backend = pass == 0 ? "gpu" : "cpu";
                    using var renderer = new CitizenRendererV2(stage.transform, null, _vertexColorMat, forceCpu: pass == 1);
                    renderer.BeginFrame();
                    for (int i = 0; i < 1024; i++)
                        renderer.AddCitizen(0, corner + new Vector3(i % 32, -1000, i / 32), Vector3.back, i);
                    renderer.DrawFrame();
                    Expect(renderer.LastRenderedCount == 1024 &&
                        (renderer.UsesInstancing ? renderer.LastDrawCount == 2 : renderer.LastDrawCount > 1),
                        $"The {backend} renderer did not split the 1,024-person crowd.");
                    Record("crowd", renderer);
                    yield return null;

                    for (int view = 0; view < 2; view++)
                    {
                        Quaternion angle = Quaternion.Euler(view == 0 ? 34 : 61, view == 0 ? 0 : 28, 0);
                        camera.transform.SetPositionAndRotation(center - angle * Vector3.forward * 33, angle);
                        renderer.BeginFrame();
                        for (int i = 0; i < count; i++)
                        {
                            var p = corner + new Vector3(i % columns * 2.5f, 0, i / columns * 3.3f);
                            renderer.AddCitizen(i, p, Vector3.back, view == 0 ? 0f : (i % 2 == 0 ? 1.3f : 4.4f));
                        }
                        renderer.DrawFrame();
                        Expect(renderer.LastRenderedCount == count, "The lineup dropped a citizen.");
                        capture.Write(Path.Combine(_previewOutput, $"citizen-lineup-{backend}-{view}.png"));
                        Record("lineup-" + view, renderer);
                        yield return null;
                    }

                    renderer.BeginFrame();
                    renderer.AddCitizen(-1, corner, Vector3.back, 0f);
                    renderer.AddCitizen(count, corner, Vector3.back, 0f);
                    renderer.DrawFrame();
                    Expect(renderer.LastTriangleCount == (CitizenMeshFactory.GetArchetype(count - 1).Triangles.Length +
                        CitizenMeshFactory.GetArchetype(0).Triangles.Length) / 3, "The renderer did not wrap archetype IDs.");
                    renderer.BeginFrame();
                    renderer.DrawFrame();
                }
            }
            Destroy(camera.gameObject);
            Destroy(stage);
            Destroy(floor);

            var city = XCityPreviewCityV2.BuildDemoCity();
            Expect(TryEnterV2(city, 0, "Citizen evidence", false), "Could not enter the demo city.");
            _simSpeed = 0;
            var walkers = _worldV2.EvidenceWalkers;
            Expect(walkers.Citizens.Count > 0, "The demo did not seed street pedestrians.");
            EntityId streetCitizen = walkers.Citizens[0];
            var streetArchetypes = new System.Collections.Generic.SortedSet<byte>();
            foreach (var citizen in walkers.Citizens)
                streetArchetypes.Add(walkers.GetArchetype(citizen));
            Expect(streetArchetypes.Max >= 18, "The live city did not select a new citizen appearance.");
            File.WriteAllText(Path.Combine(_previewOutput, "citizen-street-ids.txt"), string.Join(", ", streetArchetypes));

            bool verifiedTransit = false;
            foreach (var walk in city.Lanes.Sidewalks.Edges)
            {
                if (walk.IsCrosswalk || walk.IsFillet || walk.Length < 8f) continue;
                var stop = city.Lanes.Sidewalks.Nodes[walk.To].Position;
                var toStop = walkers.SpawnToTransitStop(walk.From, walk.To, new EntityId(0, 1), stop, new Vec3(0, 0, 1), 16);
                var fromStop = walkers.SpawnAlightingWalker(walk.From, 17);
                Expect(toStop.IsValid && fromStop.IsValid, "The transit connector could not seed both walks.");
                Expect(walkers.SampleCitizenPose(toStop, out var before, out _, out _), "The stop approach has no starting pose.");
                _worldV2.Step(.35f);
                Expect(walkers.SampleCitizenPose(toStop, out var after, out _, out float phase) &&
                    (after - before).Length > .1f && phase > 0f && walkers.WalkingSpeed(fromStop) > 0f,
                    "The stop approach or alighting walk did not advance.");
                verifiedTransit = true;
                break;
            }
            Expect(verifiedTransit, "The demo has no suitable walk to a stop.");

            Expect(_worldV2.TryCitizenPose(streetCitizen, out var streetPose, out _, out _), "The street citizen has no pose.");
            _camTarget = streetPose;
            _camDistance = 24f;
            _camPitch = 53f;
            _camYaw = 28f;
            UpdateCameraTransform();
            var pick = new Ray(_cam.transform.position, streetPose + Vector3.up - _cam.transform.position);
            Expect(_worldV2.TryPickCitizen(pick, out _, out _, out _), "The street citizen could not be picked.");

            for (int pass = SystemInfo.supportsInstancing ? 0 : 1; pass < 2; pass++)
            {
                if (pass == 1) _worldV2.UseCpuCitizensForEvidence();
                var renderer = _worldV2.EvidenceCitizenRenderer;
                renderer.UpdateMesh(streetPose, AdaptiveAgentBudget.CitizenHideDistance, 0);
                Expect(renderer.LastRenderedCount == 0 && renderer.LastDrawCount == 0, "Overview still draws citizens.");
                renderer.SetHiddenCitizen(streetCitizen);
                renderer.UpdateMesh();
                int hidden = renderer.LastRenderedCount;
                yield return null;
                renderer.SetHiddenCitizen(default);
                renderer.UpdateMesh();
                Expect(renderer.LastRenderedCount == hidden + 1, "The followed citizen did not hide and reappear.");
                yield return null;
                yield return new WaitForEndOfFrame();
                string backend = renderer.UsesInstancing ? "gpu" : "cpu";
                using (var capture = new StarterPreviewCapture(_cam))
                    capture.Write(Path.Combine(_previewOutput, $"citizen-street-{backend}.png"));
                Record("street", renderer);
            }
            stats.Flush();
            Application.logMessageReceived -= StopOnFailure;
            Debug.Log($"XCITY_CITIZEN_EVIDENCE pass archetypes={count} gpu={SystemInfo.supportsInstancing}");
            Application.Quit();

            void Record(string scene, CitizenRendererV2 renderer) =>
                stats.WriteLine($"{scene}\t{(renderer.UsesInstancing ? "gpu" : "cpu")}\t{renderer.LastRenderedCount}\t" +
                    $"{renderer.LastTriangleCount}\t{renderer.LastDrawCount}");

            void StopOnFailure(string message, string stack, LogType type)
            {
                if (type == LogType.Exception) Application.Quit(1);
            }
        }
    }
}
#endif
