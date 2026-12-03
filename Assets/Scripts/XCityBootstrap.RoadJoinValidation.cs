#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        // Each batch process starts from the same preview city. The interactive panel undoes
        // only the fixture's own successful transactions before running the next selection.
        private IEnumerator RoadJoinValidation()
        {
            Application.runInBackground = true;
            _simSpeed = 0;
            _city.Sandbox = true;
            var args = Environment.GetCommandLineArgs();
            string Option(string name, string fallback)
            {
                int at = Array.IndexOf(args, name);
                return at >= 0 && at + 1 < args.Length ? args[at + 1] : fallback;
            }
            RoadType a = (RoadType)Enum.Parse(typeof(RoadType), Option("-joinA", "Street"), true);
            RoadType b = (RoadType)Enum.Parse(typeof(RoadType), Option("-joinB", "Street"), true);
            float angle = float.Parse(Option("-joinAngle", "30"), CultureInfo.InvariantCulture);
            string contact = Option("-joinContact", "end");
            string[] contacts = { "end", "body", "cross", "parallel", "short", "blocked", "chunk" };
            bool reverse = Array.IndexOf(args, "-joinReverse") >= 0;
            bool batch = Array.IndexOf(args, "-joinBatch") >= 0;
            float bendA = float.Parse(Option("-joinBendA", "0"), CultureInfo.InvariantCulture);
            float bendB = float.Parse(Option("-joinBendB", "0"), CultureInfo.InvariantCulture);
            yield return null;
            var site = PrepareReviewSite(30, 20);
            var panel = BuildRect(_safeAreaRoot, "RoadJoinLab", new Vector2(.05f,.75f), new Vector2(.95f,.81f), Vector2.zero, Vector2.zero);
            panel.gameObject.AddComponent<HorizontalLayoutGroup>().childControlWidth = true;
            bool run = true;
            if (!batch)
            {
                Choice(() => a.ToString(), () => a = (RoadType)(((int)a + 1) % 6));
                Choice(() => b.ToString(), () => b = (RoadType)(((int)b + 1) % 6));
                Choice(() => contact, () => contact = contacts[(Array.IndexOf(contacts, contact) + 1) % contacts.Length]);
                Choice(() => $"{angle}° −", () => angle = Mathf.Max(-180, angle - 5));
                Choice(() => $"{angle}° +", () => angle = Mathf.Min(180, angle + 5));
                Choice(() => reverse ? "B trước" : "A trước", () => reverse = !reverse);
                CreateUiPrimaryButton(panel, "Chạy", () => run = true);
            }
            int undo = 0;
            while (true)
            {
                while (!run) yield return null;
                run = false;
                ClearRoadAnchor();
                while (undo > 0) { CheckReview(_city.TryUndoBuild(), "fixture undo"); undo--; }
                var join = new RoadPoint(site.x + 14.5f, site.y + 10.5f);
                if (contact == "chunk") join = new RoadPoint(Mathf.Round(join.X / ChunkRenderScheduler.Size) * ChunkRenderScheduler.Size, join.Z);
                var direction = new RoadPoint(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
                var left = join - new RoadPoint(contact == "short" ? 1.5f : 8, 0);
                var right = contact == "body" || contact == "cross" ? join + new RoadPoint(8,0) : join;
                var outer = join + direction * 8;
                var target = contact == "cross" ? join - direction * 7 : join;
                if (contact == "parallel") outer += new RoadPoint(0, 2);
                var seed = RoadSegment.FromBend(reverse ? outer : left, reverse ? target : right, reverse ? b : a, reverse ? bendB : bendA);
                bool prepared = _city.TryBuildSliderRoad(seed);
                if (prepared) undo++;
                if (contact == "blocked" && _city.TrySetCell((int)outer.X, (int)outer.Z, CellType.Residential)) undo++;
                _camTarget = new Vector3(join.X * CellSize, WorldTerrain.SurfaceY((int)join.X,(int)join.Z), join.Z * CellSize);
                _camYaw = 0; _camPitch = 70; _camDistance = 125;
                UpdateCameraTransform();
                RefreshSceneDetail(int.MaxValue);
                _cityRenderer.RebuildDirtyChunks(int.MaxValue);
                _activeRoadType = reverse ? a : b;
                SelectTool(BuildTool.Road);
                ClearRoadAnchor();
                Canvas.ForceUpdateCanvases();
                var from = Pixel(reverse ? left : outer);
                var to = Pixel(reverse ? right : target);
                var before = JsonUtility.ToJson(_city.CreateSnapshot());
                int money = _city.Money;
                BeginGesture(from); EndGesture(from);
                BeginGesture(Vector2.Lerp(from,to,.33f));
                ContinueGesture(to);
                var kind = _roadSnap;
                var candidate = _roadSnapTarget;
                EndGesture(to);
                if (_roadBendSlider != null && _roadBendSlider.gameObject.activeInHierarchy)
                    _roadBendSlider.value = reverse ? bendA : bendB;
                bool ready = _pendingBuild != PendingBuild.None && _confirmBuild.interactable;
                string snap = kind == RoadSnap.Centerline ? (candidate.Endpoint ? "endpoint" : "body") : kind.ToString();
                string result = $"A={a} B={b} contact={contact} angle={angle} reverse={reverse} prepared={prepared} snap={snap} segment={candidate.Segment} ready={ready}";
                yield return new WaitForEndOfFrame();
                WriteUiKitPreviewFrame("preview.png");
                if (ready) _confirmBuild.onClick.Invoke();
                _cityRenderer.RebuildDirtyChunks(int.MaxValue);
                yield return new WaitForEndOfFrame();
                WriteUiKitPreviewFrame("built.png");
                bool changed = before != JsonUtility.ToJson(_city.CreateSnapshot());
                if (changed && ready) undo++;
                result += $" changed={changed} debit={money-_city.Money}";
                File.WriteAllText(Path.Combine(_previewOutput,"result.txt"), result);
                Debug.Log("XCITY_JOIN " + result);
                if (batch) { Application.Quit(prepared && (ready || !changed) ? 0 : 1); yield break; }
                panel.name = result;
                if (_roadMeasurements != null) _roadMeasurements.text = result;
            }

            Vector2 Pixel(RoadPoint point)
            {
                float x = point.X * CellSize, z = point.Z * CellSize;
                return _cam.WorldToScreenPoint(new Vector3(x, WorldTerrain.SurfaceY(x,z,CellSize), z));
            }

            void Choice(Func<string> caption, Action change)
            {
                Button button = null;
                button = CreateUiSecondaryButton(panel, caption(), () => { change(); UiButtonCaption(button).text = caption(); });
            }
        }
    }
}
#endif
