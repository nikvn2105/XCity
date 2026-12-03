#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace XCity
{
    public partial class XCityBootstrap
    {
        // Player evidence for shared road-end surfaces: stills at several angles, an old-save avenue,
        // and a routed car driving through the 4→2 taper in both directions.
        private IEnumerator CaptureRoadEndEvidence()
        {
            RoadPoint motionKnot = default;
            foreach (var (name, degrees, legacy) in new[]
                { ("straight", 0f, false), ("angle-35", 35f, false), ("angle-90", 90f, false), ("legacy-avenue", 30f, true) })
            {
                Vector2Int site = PrepareReviewSite(26, 16);
                var knot = new RoadPoint(site.x + 12.5f, site.y + 7.5f);
                if (legacy)
                {
                    var cells = new List<(int, int)>();
                    for (int i = 0; i < 8; i++) cells.Add((site.x + 4 + i, site.y + 7));
                    CheckReview(_city.TryBuildRoad(cells, RoadType.Avenue), "old avenue placement failed");
                    var twin = _city.AvenueTwin(site.x + 11, site.y + 7);
                    CheckReview(twin != RoadConnections.None, "old avenue has no second half");
                    knot = new RoadPoint(site.x + 12.5f, site.y + 7.5f + RoadGraph.Offset(twin).Z * .5f);
                }
                else
                {
                    CheckReview(_city.TryBuildSliderRoad(HighwayGeometry.AvenueCenterline(
                        RoadSegment.FromBend(knot - new RoadPoint(10, 0), knot, RoadType.Avenue, 0f), true)),
                        $"road-end avenue {name} failed");
                }
                float r = degrees * Mathf.Deg2Rad;
                var far = knot + new RoadPoint(Mathf.Cos(r), Mathf.Sin(r)) * 9f;
                CheckReview(_city.TryBuildSliderRoad(RoadSegment.FromBend(knot, far, RoadType.Street, 0f)),
                    $"road-end street {name} failed");
                int tiles = 0, oldTiles = 0;
                for (int x = site.x; x < site.x + 26; x++)
                for (int z = site.y; z < site.y + 16; z++)
                {
                    if (!_city.RoadCurves.TryEndTile(x, z, out _)) continue;
                    tiles++;
                    if (_city.SegmentAt(x, z) == 0 && _city.GetCell(x, z).Type == CellType.Road) oldTiles++;
                }
                CheckReview(tiles > 0 && (!legacy || oldTiles > 0), $"road-end {name} has no shared surface");
                FrameRoadEnd(knot, 58f, 26f);
                yield return null;
                yield return new WaitForEndOfFrame();
                WriteUiKitPreviewFrame($"road-end-{name}.png");
                Debug.Log($"XCITY_ROAD_END scene={name} tiles={tiles} oldRoadTiles={oldTiles}");
                if (name == "angle-35") motionKnot = knot;
            }

            foreach (bool widening in new[] { false, true })
            {
                string clip = widening ? "widening" : "narrowing";
                float r = 35f * Mathf.Deg2Rad;
                var avenue = motionKnot - new RoadPoint(7.5f, 0f);
                var street = motionKnot + new RoadPoint(Mathf.Cos(r), Mathf.Sin(r)) * 7.5f;
                var route = widening ? Route(street, avenue) : Route(avenue, street);
                FrameRoadEnd(motionKnot, 66f, 22f);
                const int framesPerCell = 6;
                Vector3 car = default;
                float seam = 0f;
                string carState = "", worst = "";
                int frames = route.Count * framesPerCell;
                for (int frame = 0; frame < frames; frame++)
                {
                    var step = route[frame / framesPerCell];
                    float t = (frame % framesPerCell) / (framesPerCell - 1f);
                    Vector3 next = _vehicles.ShowJunctionCar(step.Cell, step.Path, step.Index, t);
                    string nextState = _vehicles.DescribeJunctionCar();
                    if (frame > 0 && frame % framesPerCell == 0)
                    {
                        float jump = Vector2.Distance(new Vector2(car.x, car.z), new Vector2(next.x, next.z)) / CellSize;
                        if (jump > seam)
                        {
                            seam = jump;
                            worst = $"from [{carState}] at ({car.x / CellSize:F3},{car.z / CellSize:F3}) " +
                                $"to [{nextState}] at ({next.x / CellSize:F3},{next.z / CellSize:F3})";
                        }
                    }
                    car = next;
                    carState = nextState;
                    yield return new WaitForEndOfFrame();
                    WriteUiKitPreviewFrame($"road-end-{clip}-{frame:D3}.png");
                }
                CheckReview(seam < .015f, $"road-end seam {clip} car={seam} {worst}");
                Debug.Log($"XCITY_ROAD_END_MOTION route={clip} frames={frames} carSeamCells={seam:F4}");
            }

            List<(Vector2Int Cell, List<int> Path, int Index)> Route(RoadPoint from, RoadPoint to)
            {
                var dirs = new List<int>();
                int x = (int)from.X, z = (int)from.Z;
                CheckReview(_city.Roads.TryFindPath(x, z, (int)to.X, (int)to.Z, dirs), "road-end route unavailable");
                var steps = new List<(Vector2Int, List<int>, int)>();
                bool crossed = false;
                for (int i = 0; i < dirs.Count; i++)
                {
                    if (i > 0)
                    {
                        crossed |= _city.RoadCurves.TryEndTile(x, z, out _);
                        steps.Add((new Vector2Int(x, z), dirs, i));
                    }
                    var step = RoadCurveGeometry.Step(dirs[i]);
                    x += (int)step.X;
                    z += (int)step.Z;
                }
                CheckReview(crossed && steps.Count > 2, "road-end route missed the shared surface");
                return steps;
            }
        }
    }

    internal sealed partial class VehicleSystem
    {
        // Which motion the evidence car follows on its tile, for seam reports.
        internal string DescribeJunctionCar()
        {
            var v = _junctionCar;
            if (v == null) return "none";
            string kind;
            if (TryHighwayMotion(v, out _, out _, out _)) kind = "highway";
            else if (TryCurvedMotion(v, out var motion))
            {
                var pass = motion.EndPass;
                kind = motion.OnEndJoin
                    ? $"end outer={pass.Outer} nativeIn={pass.NativeEnter} nativeOut={pass.NativeExit} merge={pass.Merging}"
                    : motion.Kind;
            }
            else kind = "grid";
            var c = v.Cell;
            return $"cell={c.x},{c.y} in={v.InDir} out={v.OutDir} step={v.RouteStep} seg={_city.SegmentAt(c.x, c.y)} " +
                $"road={_city.GetCell(c.x, c.y).RoadType} endTile={_city.RoadCurves.TryEndTile(c.x, c.y, out _)} {kind}";
        }
    }

    public partial class XCityBootstrap
    {
        private void FrameRoadEnd(RoadPoint knot, float pitch, float distance)
        {
            _camTarget = new Vector3(knot.X * CellSize, WorldTerrain.SurfaceY((int)knot.X, (int)knot.Z), knot.Z * CellSize);
            _camPitch = pitch;
            _camDistance = distance;
            _camYaw = 0f;
            UpdateCameraTransform();
            RefreshSceneDetail(int.MaxValue);
            _cityRenderer.RebuildDirtyChunks(int.MaxValue);
        }
    }
}
#endif
