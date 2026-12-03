#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections;
using System.Globalization;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
            string[] contacts = { "end", "body", "cross", "parallel", "short", "blocked", "chunk", "overpass", "undo", "inside" };
            bool reverse = Array.IndexOf(args, "-joinReverse") >= 0;
            bool batch = Array.IndexOf(args, "-joinBatch") >= 0;
            float bendA = float.Parse(Option("-joinBendA", "0"), CultureInfo.InvariantCulture);
            float bendB = float.Parse(Option("-joinBendB", "0"), CultureInfo.InvariantCulture);
            yield return null;
            var site = PrepareReviewSite(30, 20);
            var panel = BuildRect(_safeAreaRoot, "RoadJoinLab", new Vector2(.05f,.75f), new Vector2(.95f,.81f), Vector2.zero, Vector2.zero);
            panel.gameObject.AddComponent<HorizontalLayoutGroup>().childControlWidth = true;
            bool run = true, confirm = false;
            var status = BuildLabel(_safeAreaRoot, "", UiTheme.SmallSize, new Vector2(.06f,.68f), new Vector2(.94f,.74f),
                Vector2.zero, Vector2.zero);
            status.raycastTarget = false;
            if (!batch)
            {
                panel.gameObject.AddComponent<Image>().color = UiTheme.Panel;
                Choice(() => $"A · {a}", () => a = (RoadType)(((int)a + 1) % 6));
                Choice(() => $"B · {b}", () => b = (RoadType)(((int)b + 1) % 6));
                Choice(() => contact switch { "end" => "Đầu cụt", "body" => "Thân đường", "cross" => "Giao cắt",
                    "parallel" => "Lệch trục", "short" => "Thiếu chỗ", "blocked" => "Vướng nhà",
                    "chunk" => "Biên chunk", "overpass" => "Khác tầng", "undo" => "Hoàn tác", _ => "Bụng cua" }, () => contact = contacts[(Array.IndexOf(contacts, contact) + 1) % contacts.Length]);
                Choice(() => "−5°", () => angle = Mathf.Max(-180, angle - 5));
                Choice(() => "+5°", () => angle = Mathf.Min(180, angle + 5));
                Choice(() => $"Cua A {bendA}", () => bendA = bendA == 0 ? 1 : 0);
                Choice(() => $"Cua B {bendB}", () => bendB = bendB == 0 ? 1 : 0);
                Choice(() => reverse ? "B trước" : "A trước", () => reverse = !reverse);
                CreateUiPrimaryButton(panel, "Xem", () => run = true);
                CreateUiPrimaryButton(panel, "Xây", () => confirm = true);
            }
            int undo = 0;
            while (true)
            {
                while (!run) yield return null;
                run = confirm = false;
                ClearRoadAnchor();
                while (undo > 0) { CheckReview(_city.TryUndoBuild(), "fixture undo"); undo--; }
                var join = new RoadPoint(site.x + 14.5f, site.y + 10.5f);
                if (contact == "chunk") join = new RoadPoint(Mathf.Round(join.X / ChunkRenderScheduler.Size) * ChunkRenderScheduler.Size, join.Z);
                var direction = new RoadPoint(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
                var left = join - new RoadPoint(contact == "short" ? 1.5f : 8, 0);
                var right = contact == "body" || contact == "cross" ? join + new RoadPoint(8,0) : join;
                var outer = join + direction * 8;
                var target = contact == "cross" ? join - direction * 7 : join;
                if (contact == "parallel") outer = join + new RoadPoint(4, 2);
                if (contact == "overpass")
                {
                    left = join - new RoadPoint(13, 0);
                    right = join + new RoadPoint(13, 0);
                    target = join - direction * 7;
                }
                var seed = RoadSegment.FromBend(reverse ? outer : left, reverse ? target : right, reverse ? b : a, reverse ? bendB : bendA);
                bool prepared = contact == "overpass" ? seed.type == RoadType.Highway && _city.TryBuildElevatedHighway(seed, 1, out _) :
                    _city.TryBuildSliderRoad(seed);
                if (prepared) undo++;
                if (prepared && contact == "parallel")
                {
                    var near = reverse ? left : outer;
                    var far = near + new RoadPoint(reverse ? -4 : 4, 0);
                    prepared = _city.TryBuildSliderRoad(RoadSegment.FromBend(far, near, reverse ? a : b, 0));
                    if (prepared) undo++;
                }
                if (contact == "blocked" || contact == "inside")
                {
                    var obstacle = contact == "blocked" ? outer :
                        join + new RoadPoint(-1, direction.Z >= 0 ? 1 : -1);
                    bool placed = _city.TrySetCell((int)obstacle.X, (int)obstacle.Z, CellType.Residential);
                    prepared &= placed;
                    if (placed) undo++;
                }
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
                RoadSegment? quoted = _pendingBuild == PendingBuild.Curve && _roadAnchor.HasValue && _curvePreviewEnd.HasValue
                    && !_straightPairedRoad ? RoadCurve(_roadAnchor.Value, _curvePreviewEnd.Value) : (RoadSegment?)null;
                var priorIds = new HashSet<int>(_city.RoadSegments.Keys);
                bool ready = _pendingBuild != PendingBuild.None && _confirmBuild.interactable;
                string snap = kind != RoadSnap.Centerline ? kind.ToString() :
                    _activeRoadType != RoadType.Street ? "centerline (unknown end/body)" :
                    candidate.Endpoint ? "endpoint" : "body";
                string result = $"A={a} B={b} contact={contact} angle={angle} reverse={reverse} prepared={prepared} snap={snap} segment={candidate.Segment} ready={ready} quote={_strokeCost} issue={_curveIssue}";
                status.text = $"{angle}° · {snap} · #{candidate.Segment} · ${_strokeCost} · {_curveIssue}";
                yield return new WaitForEndOfFrame();
                WriteUiKitPreviewFrame("preview.png");
                if (!batch)
                {
                    while (!run && !confirm && (!ready || _pendingBuild != PendingBuild.None)) yield return null;
                    if (run) continue;
                }
                if (ready && _pendingBuild != PendingBuild.None && _confirmBuild.interactable) _confirmBuild.onClick.Invoke();
                if (ready && _pendingBuild == PendingBuild.None) ClearRoadAnchor();
                _cityRenderer.RebuildDirtyChunks(int.MaxValue);
                yield return new WaitForEndOfFrame();
                WriteUiKitPreviewFrame("built.png");
                bool changed = before != JsonUtility.ToJson(_city.CreateSnapshot());
                if (changed && ready) undo++;
                var route = new List<int>();
                // Sample inside each arm: a quantized endpoint can end up across a tile boundary.
                var source = RoadArc.Edge(left, join);
                var branch = RoadArc.Edge(outer, join);
                if (quoted.HasValue)
                {
                    var drawn = new RoadArc(quoted.Value);
                    var inside = drawn.Sample(drawn.Length * .2f, out _);
                    if (reverse) source = inside; else branch = inside;
                }
                var seeded = new RoadArc(seed);
                var approach = seeded.Sample(seeded.Length * .2f, out _);
                if (reverse) branch = approach; else source = approach;
                bool forward = Route(source, branch), backward = Route(branch, source);
                string match = "n/a";
                if (ready && quoted.HasValue && _activeRoadType != RoadType.Highway)
                {
                    match = "no new segment";
                    foreach (var pair in _city.RoadSegments)
                        if (!priorIds.Contains(pair.Key)) match = pair.Value.Equals(quoted.Value) ? "exact" : "different";
                }
                result += $" authoredMatch={match} changed={changed} debit={money-_city.Money} forward={forward} backward={backward}";
                bool Route(RoadPoint u, RoadPoint v) => _city.Roads.TryFindPath((int)u.X,(int)u.Z,(int)v.X,(int)v.Z,route);
                if (contact == "undo" && ready && changed)
                {
                    ClearRoadAnchor();
                    SelectTool(BuildTool.Bulldoze);
                    var builtSegments = _city.RoadSegments.OrderBy(pair => pair.Key).Select(pair => pair.Value).ToArray();
                    var builtCity = JsonUtility.ToJson(_city.CreateSnapshot());
                    var point = Vector2.Lerp(from, to, .35f);
                    BeginGesture(point); EndGesture(point);
                    bool staged = _pendingBuild != PendingBuild.None && _confirmBuild.interactable;
                    if (staged) _confirmBuild.onClick.Invoke();
                    bool removed = JsonUtility.ToJson(_city.CreateSnapshot()) != builtCity;
                    if (removed)
                    {
                        _cityRenderer.RebuildDirtyChunks(int.MaxValue);
                        yield return new WaitForEndOfFrame();
                        WriteUiKitPreviewFrame("removed.png");
                        UndoBuild();
                        _cityRenderer.RebuildDirtyChunks(int.MaxValue);
                        yield return new WaitForEndOfFrame();
                        WriteUiKitPreviewFrame("restored.png");
                    }
                    bool restored = builtSegments.SequenceEqual(_city.RoadSegments.OrderBy(pair => pair.Key).Select(pair => pair.Value));
                    result += $" removed={removed} restoredSegments={restored} restoredRoute={Route(source, branch)}";
                }
                File.WriteAllText(Path.Combine(_previewOutput,"result.txt"), result);
                Debug.Log("XCITY_JOIN " + result);
                if (batch) { Application.Quit(prepared && (ready || !changed) ? 0 : 1); yield break; }
                status.text = $"{snap} · thay đổi={changed} · chiều đi={forward} · chiều về={backward}";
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
