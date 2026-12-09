#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.UIElements;
using XCity.V2;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private IEnumerator CaptureInspectorComparison()
        {
            Application.runInBackground = true;
            Application.logMessageReceived += StopOnException;
            bool baseline = HasTerrainArg("-xcityInspectorBaseline");
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var local = Road(25, 225, 100, RoadKind.Street, 2);
            roads.TryGetEdge(local, out var street);
            Road(225, 490, 100, RoadKind.Street, 2, start: street.EndNode);
            var arterial = Road(50, 430, 250, RoadKind.Street, 4, RoadEditFlags.BusLane | RoadEditFlags.BusBayLeft);
            var avenue = Road(50, 430, 320, RoadKind.Avenue, 6, RoadEditFlags.OpenMedian);
            var highway = Road(50, 430, 390, RoadKind.Highway, 4);
            var districts = new DistrictManagerV2(terrain.WorldSize);
            // Keep the compact inspector gallery independent of gameplay placement constraints.
            var buildings = new BuildingManagerV2(roads, terrain, 1000000, districts: districts, sandbox: true)
                { BypassPollutionSeparation = true };
            var city = new RestoredCityV2(new CityEconomyV2(buildings, districts), MapSpec.Classic,
                new RailNetworkV2(terrain.WorldSize), null, null, default);

            var home = Place(BuildingModel.RowHouse, 58);
            ConfigureHousehold(buildings, home.Id);
            var shop = Place(BuildingModel.Market, 102);
            var service = Place(BuildingModel.PolicePost, 148);
            var utility = Place(BuildingModel.DieselPlant, 196);
            var park = Place(BuildingModel.SmallPark, 256, 115);
            var campus = Place(BuildingModel.PrimarySchool, 327);
            Expect(CampusCatalog.TryLayout(campus, out var schoolLayout), "The inspector school has no campus layout.");
            Expect(buildings.TryAttachExtension(campus.Id, schoolLayout.Slots[0].Name, BuildingExtensionKind.SchoolWing,
                    out var extension) && buildings.TryGet(extension.BuildingId, out _),
                "The inspector school has no extension.");
            buildings.TryGet(extension.BuildingId, out var wing);
            var station = Place(BuildingModel.RailStation, 437);
            var stopId = city.Transit.FindOrAddStop(local, 58f, 1, out _);
            Expect(city.Transit.TryGetStop(stopId, out var stop), "The inspector bus stop was not created.");
            foreach (var id in new[] { local, arterial, avenue, highway }) roads.SetTrafficLoad(id, .56f);

            buildings.BypassPollutionSeparation = false;
            Expect(TryEnterV2(city, 0, "Inspector evidence", false), "The inspector scene did not open.");
            _simSpeed = 0f;
            _camPitch = 65f;
            _camYaw = 0f;
            _dayNight.SetMode(LightingMode.Day);
            var report = new System.Text.StringBuilder("screen\tpanel_width_pt\tpanel_height_pt\ttitle\ttext_overflow\tbutton_overlaps\n");
            var layoutIssues = new System.Collections.Generic.List<string>();
            var titles = new System.Collections.Generic.HashSet<string>();
            foreach (var (name, edgeId) in new[]
            {
                ("road-2-lane", local), ("road-4-lane", arterial), ("road-6-lane", avenue), ("road-highway", highway)
            })
            {
                Expect(roads.TryGetEdge(edgeId, out var edge), $"Inspector road {name} is missing.");
                var focus = edge.Curve.Evaluate(.4f);
                Focus(focus, 86f);
                InspectV2(CityWorldV2.Flat(focus));
                Expect(_inspectRoadV2 == edgeId, $"The inspector picked a different road for {name}.");
                yield return new WaitForEndOfFrame();
                Capture(name);
                if (baseline)
                    Expect(_infoTitle.text == UiText.RoadKind(edge.Kind), $"Baseline road {name} has an unexpected title: {_infoTitle.text}.");
                else
                    Expect(titles.Add(_infoTitle.text), $"Road {name} repeats the title {_infoTitle.text}.");
                if (edgeId != arterial) continue;
                if (baseline) OpenRoadEditV2(edge);
                else Click("inspector-tab-1");
                yield return null;
                yield return new WaitForEndOfFrame();
                Expect(_roadEditV2.Open && _infoPanel.Contains(_roadEditV2.Root), "The road configuration is missing from the inspector.");
                Capture("road-configuration");
                if (!baseline) Click("inspector-tab-0");
            }

            foreach (var (name, entity) in new[]
            {
                ("housing", home), ("commerce", shop), ("service", service), ("utility", utility),
                ("public-space", park), ("campus", campus), ("extension", wing), ("rail-station", station)
            })
            {
                Focus(entity.Position, name == "rail-station" ? 118f : 73f);
                InspectV2(entity.Footprint.Center);
                yield return null;
                yield return new WaitForEndOfFrame();
                Expect(_inspectBuildingV2 == entity.Id && _inspectedOutline != null && _inspectedOutline.enabled,
                    $"The inspector did not highlight {name}.");
                Capture(name);
                if (baseline) continue;
                if (name == "housing" || name == "utility" || name == "campus" || name == "rail-station")
                {
                    Click("inspector-tab-1");
                    yield return null;
                    yield return new WaitForEndOfFrame();
                    Capture(name + (name == "housing" ? "-needs" : "-upgrades"));
                }
                if (name != "service") continue;
                Click("inspector-tab-2");
                yield return null;
                yield return new WaitForEndOfFrame();
                Capture("service-fleet");
                Click("inspector-tab-0");
                Click("inspector-more");
                Click("inspector-demolition-open");
                yield return null;
                yield return new WaitForEndOfFrame();
                Expect(Shown(_infoPanel.Q<VisualElement>("inspector-demolition-confirm")), "Demolition has no inline confirmation.");
                Capture("service-demolition-confirmation");
                Click("inspector-demolition-cancel");
                Expect(buildings.TryGet(entity.Id, out _), "Cancel demolished the selected building.");
            }

            Expect(BusStopPositionV2(stop, out var stopPosition), "The inspector bus stop has no position.");
            Focus(stopPosition, 65f);
            InspectV2(CityWorldV2.Flat(stopPosition));
            yield return null;
            yield return new WaitForEndOfFrame();
            Expect(_inspectBusStopV2.Value == stopId.Value, "The inspector did not select the bus stop.");
            Capture("bus-stop");
            if (!baseline)
            {
                Click("inspector-collapse");
                yield return null;
                yield return new WaitForEndOfFrame();
                Expect(!Shown(_infoPanel), "Collapse kept the inspector visible.");
                Click("inspector-expand");
                yield return null;
                yield return new WaitForEndOfFrame();
                Expect(_infoOpen && Shown(_infoPanel) && _inspectBusStopV2.Value == stopId.Value,
                    "Expanding the inspector lost the selected bus stop.");
            }

            Focus(new Vec3(236, 0, 149), 290f);
            InspectV2(new Vec2(240, 460));
            OpenCityOverviewPanel();
            yield return null;
            yield return new WaitForEndOfFrame();
            Capture("city-overview");
            if (!baseline)
            {
                Click("inspector-tab-1");
                yield return null;
                yield return new WaitForEndOfFrame();
                Capture("city-traffic");
                Click("inspector-tab-2");
                yield return null;
                yield return new WaitForEndOfFrame();
                Capture("city-details");
            }
            File.WriteAllText(Path.Combine(_previewOutput, "inspector-layout.tsv"), report.ToString());
            Application.logMessageReceived -= StopOnException;
            foreach (string issue in layoutIssues) Debug.LogError($"XCITY_INSPECTOR_LAYOUT {issue}");
            string result = layoutIssues.Count == 0 ? "pass" : "fail";
            Debug.Log($"XCITY_INSPECTOR_EVIDENCE {result} baseline={baseline} screen={Screen.width}x{Screen.height} layout_issues={layoutIssues.Count}");
            Application.Quit(layoutIssues.Count == 0 ? 0 : 1);

            static void StopOnException(string message, string stackTrace, LogType type)
            {
                if (type == LogType.Exception) Application.Quit(1);
            }

            V2.EntityId Road(float x0, float x1, float z, RoadKind kind, byte lanes, RoadEditFlags flags = RoadEditFlags.None,
                V2.EntityId start = default)
            {
                var from = new Vec3(x0, 0, z);
                var to = new Vec3(x1, 0, z);
                return roads.AddEdge(start.IsValid ? start : roads.AddNode(from), roads.AddNode(to), CubicBezier3D.Line(from, to), kind,
                    laneFlags: lanes, editFlags: flags);
            }

            BuildingEntity Place(BuildingModel model, float x, float z = 108f)
            {
                if (!buildings.TryPlaceManual(model, new Vec2(x, z), 0, 1, out var placed) ||
                    !buildings.TryGet(placed.BuildingId, out var entity))
                    throw new InvalidOperationException($"Cannot place {model} in the inspector scene.");
                return entity;
            }

            void Focus(Vec3 position, float distance)
            {
                _camTarget = RoadRibbonRenderer.Vector(position) + Vector3.right * (distance * .21f);
                _camDistance = distance;
                UpdateCameraTransform();
                DrawWorldV2();
            }

            void Click(string name)
            {
                var button = _hud.Q<Button>(name);
                Expect(Shown(button) && button.enabledInHierarchy, $"Missing or disabled inspector control {name}.");
                SubmitToolPreview(button);
                if (name.StartsWith("inspector-tab-", StringComparison.Ordinal))
                    Expect(button.ClassListContains("x-inspector__tab--active"), $"Inspector tab {name} did not open.");
            }

            void Capture(string name)
            {
                Rect panel = _infoPanel.worldBound;
                CheckLayout(_infoOpen && Shown(_infoPanel) && panel.width > 0f && panel.height > 0f,
                    $"Inspector {name} is not visible: {panel}.");
                int overflow = CountInspectorTextOverflow(_infoPanel, panel);
                int overlaps = CountInspectorButtonOverlaps(_infoPanel, panel);
                report.Append(FormattableString.Invariant($"{name}\t{panel.width:F2}\t{panel.height:F2}\t{_infoTitle.text}\t{overflow}\t{overlaps}\n"));
                WriteUiKitPreviewFrame(name + ".png");
                if (baseline) return;
                CheckLayout(Mathf.Abs(panel.width - 288f) <= .75f, $"Inspector {name} is {panel.width:F2} pt wide.");
                Rect safe = _ui.Safe.worldBound;
                CheckLayout(panel.xMin >= safe.xMin - .75f && panel.xMax <= safe.xMax + .75f &&
                    panel.yMin >= safe.yMin - .75f && panel.yMax <= safe.yMax + .75f &&
                    !panel.Overlaps(_dockRow[0].worldBound), $"Inspector {name} leaves the safe area or overlaps the dock: {panel}.");
                CheckLayout(overflow == 0, $"Inspector {name} has {overflow} visibly clipped text elements.");
                CheckLayout(overlaps == 0, $"Inspector {name} has {overlaps} overlapping button pairs.");
            }

            void CheckLayout(bool condition, string message)
            {
                if (!condition) layoutIssues.Add(message);
            }
        }

        private static void ConfigureHousehold(BuildingManagerV2 buildings, V2.EntityId home)
        {
            ref var household = ref buildings.GetSimulationRef(home);
            household.Level = 2;
            household.ResidentCount = 4;
            household.Powered = household.Watered = household.Sewered = true;
        }

        private int CountInspectorTextOverflow(VisualElement root, Rect panel)
        {
            if (root.resolvedStyle.display == DisplayStyle.None) return 0;
            int issues = 0;
            if (root is TextElement text && !string.IsNullOrWhiteSpace(text.text))
            {
                Rect bounds = text.worldBound;
                // Scroll content can extend below the panel. Only inspect text in the visible area.
                if (bounds.width > 0f && bounds.height > 0f && bounds.yMin >= panel.yMin && bounds.yMax <= panel.yMax)
                {
                    Rect content = text.contentRect;
                    bool nowrap = text.resolvedStyle.whiteSpace == WhiteSpace.NoWrap;
                    // Unity 6 floors the width of this measurement to physical pixels,
                    // while the renderer can use the fractional width of the laid-out text.
                    float measureWidth = content.width + .5f / _ui.PixelsPerUnit;
                    Vector2 size = text.MeasureTextSize(text.text, measureWidth,
                        nowrap ? VisualElement.MeasureMode.Undefined : VisualElement.MeasureMode.AtMost, 0f, VisualElement.MeasureMode.Undefined);
                    if (bounds.xMin < panel.xMin - .75f || bounds.xMax > panel.xMax + .75f ||
                        size.y > content.height + 1.5f || (nowrap && size.x > content.width + 1.5f))
                    {
                        Debug.Log($"XCITY_INSPECTOR_TEXT_OVERFLOW {text.text} bounds={bounds} content={content} measured={size}");
                        issues++;
                    }
                }
            }
            for (int i = 0; i < root.hierarchy.childCount; i++) issues += CountInspectorTextOverflow(root.hierarchy[i], panel);
            return issues;
        }

        private static int CountInspectorButtonOverlaps(VisualElement root, Rect panel)
        {
            if (root.resolvedStyle.display == DisplayStyle.None) return 0;
            int overlaps = 0;
            for (int i = 0; i < root.hierarchy.childCount; i++)
            {
                var child = root.hierarchy[i];
                overlaps += CountInspectorButtonOverlaps(child, panel);
                if (!(child is Button first) || first.resolvedStyle.display == DisplayStyle.None ||
                    !first.worldBound.Overlaps(panel)) continue;
                for (int j = i + 1; j < root.hierarchy.childCount; j++)
                {
                    if (!(root.hierarchy[j] is Button other) || other.resolvedStyle.display == DisplayStyle.None ||
                        !other.worldBound.Overlaps(panel)) continue;
                    Rect a = first.worldBound, b = other.worldBound;
                    float width = Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin);
                    float height = Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin);
                    if (width > .75f && height > .75f)
                    {
                        Debug.Log($"XCITY_INSPECTOR_BUTTON_OVERLAP {first.tooltip} {a} and {other.tooltip} {b}");
                        overlaps++;
                    }
                }
            }
            return overlaps;
        }
    }
}
#endif
