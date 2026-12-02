#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace XCity
{
    public partial class XCityBootstrap
    {
        // Step real routed actors at fixed positions so screenshots do not depend on the runner's frame rate.
        private IEnumerator CaptureJunctionMotion(RoadPoint junction, RoadPoint branch, RoadPoint left, RoadPoint right, bool reverse)
        {
            string clip = reverse ? "from-main" : "from-branch";
            var driving = reverse ? Route(right, branch, false) : Route(branch, left, false);
            var walking = reverse ? Route(right, left, true) : Route(left, right, true);
            _camTarget = new Vector3(junction.X * CellSize, WorldTerrain.SurfaceY((int)junction.X, (int)junction.Z),
                junction.Z * CellSize);
            _camPitch = 70f;
            _camDistance = 24f;
            UpdateCameraTransform();
            RefreshSceneDetail(int.MaxValue);
            _cityRenderer.RebuildDirtyChunks(int.MaxValue);
            Vector3 car = default, walker = default;
            float carSeam = 0f, walkerSeam = 0f;
            const int framesPerCell = 6;
            int frames = Math.Max(driving.Count, walking.Count) * framesPerCell;
            for (int frame = 0; frame < frames; frame++)
            {
                var a = driving[Math.Min(frame / framesPerCell, driving.Count - 1)];
                var b = walking[Math.Min(frame / framesPerCell, walking.Count - 1)];
                float t = (frame % framesPerCell) / (framesPerCell - 1f);
                Vector3 nextCar = _vehicles.ShowJunctionCar(a.Cell, a.Path, a.Index,
                    frame >= driving.Count * framesPerCell ? 1f : t);
                Vector3 nextWalker = _citizens.ShowJunctionWalker(b.Cell, b.Path, b.Index,
                    frame >= walking.Count * framesPerCell ? 1f : t, frame);
                if (frame > 0 && frame % framesPerCell == 0)
                {
                    carSeam = Mathf.Max(carSeam, Vector2.Distance(new Vector2(car.x, car.z), new Vector2(nextCar.x, nextCar.z)) / CellSize);
                    walkerSeam = Mathf.Max(walkerSeam, Vector2.Distance(new Vector2(walker.x, walker.z), new Vector2(nextWalker.x, nextWalker.z)) / CellSize);
                }
                car = nextCar;
                walker = nextWalker;
                yield return new WaitForEndOfFrame();
                WriteUiKitPreviewFrame($"junction-{clip}-{frame:D3}.png");
            }
            CheckReview(carSeam < .015f && walkerSeam < .015f, $"junction seam {clip} car={carSeam} walker={walkerSeam}");
            Debug.Log($"XCITY_JUNCTION_MOTION route={clip} frames={frames} carSeamCells={carSeam:F4} walkerSeamCells={walkerSeam:F4}");

            List<(Vector2Int Cell, List<int> Path, int Index)> Route(RoadPoint from, RoadPoint to, bool pedestrian)
            {
                var dirs = new List<int>();
                int x = (int)from.X, z = (int)from.Z;
                bool found = pedestrian ? _city.Roads.TryFindWalkPath(x, z, (int)to.X, (int)to.Z, dirs, 2000) :
                    _city.Roads.TryFindPath(x, z, (int)to.X, (int)to.Z, dirs);
                CheckReview(found, "junction motion route unavailable");
                var steps = new List<(Vector2Int, List<int>, int)>();
                float nearest = float.PositiveInfinity;
                int middle = 0;
                for (int i = 0; i < dirs.Count; i++)
                {
                    if (i > 0)
                    {
                        float distance = (new RoadPoint(x + .5f, z + .5f) - junction).LengthSquared;
                        if (distance < nearest) { nearest = distance; middle = steps.Count; }
                        steps.Add((new Vector2Int(x, z), dirs, i));
                    }
                    var step = RoadCurveGeometry.Step(dirs[i]);
                    x += (int)step.X;
                    z += (int)step.Z;
                }
                CheckReview(nearest < 3.25f * 3.25f, $"route {clip} pedestrian={pedestrian} missed the junction");
                int first = Math.Max(0, middle - 4);
                return steps.GetRange(first, Math.Min(steps.Count, middle + 5) - first);
            }
        }

        private void MeasureDenseJunctions()
        {
            const int streets = 4, span = 24;
            Vector2Int site = PrepareReviewSite(span + 2, span + 2);
            _camDistance = 80f;
            _camTarget = new Vector3((site.x + span / 2) * CellSize, WorldTerrain.SurfaceY(site.x, site.y),
                (site.y + span / 2) * CellSize);
            UpdateCameraTransform();
            RefreshSceneDetail(int.MaxValue);
            _cityRenderer.RebuildDirtyChunks(int.MaxValue);
            for (int i = 0; i < streets; i++)
            {
                float offset = 3.2f + i * 5f;
                Build(.5f, offset, span + .5f, offset + 2);
                Build(offset, .5f, offset + 2, span + .5f);
            }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            _cityRenderer.RebuildDirtyChunks(int.MaxValue);
            clock.Stop();
            double rebuild = clock.Elapsed.TotalMilliseconds;
            int cells = 0, faces = 0;
            for (int x = site.x; x <= site.x + span; x++)
            for (int z = site.y; z <= site.y + span; z++)
                if (_city.RoadCurves.TryGetStreetSurface(x, z, out var surface)) { cells++; faces += surface.Count; }
            CheckReview(faces > 0 && cells >= streets * streets, "dense fixture has no junction surfaces");
            Debug.Log($"XCITY_DENSE_JUNCTIONS platform={Application.platform} crossings={streets * streets} cells={cells} faces={faces} dirtyMeshMs={rebuild:F2}");

            void Build(float ax, float az, float bx, float bz) => CheckReview(_city.TryBuildSliderRoad(
                RoadSegment.FromBend(new RoadPoint(site.x + ax, site.y + az), new RoadPoint(site.x + bx, site.y + bz),
                    RoadType.Street, 0f)), "dense street placement failed");
        }
    }

    internal sealed partial class VehicleSystem
    {
        private Vehicle _junctionCar;

        internal Vector3 ShowJunctionCar(Vector2Int cell, List<int> route, int index, float t)
        {
            if (_junctionCar == null)
            {
                _junctionCar = new Vehicle { Id = ++_nextVehicleId, Template = VehicleMeshFactory.PreviewDriverCabinTemplate(DriverCabinKind.Taxi) };
                _vehicles.Add(_junctionCar);
                _topologyDirty = true;
            }
            _junctionCar.Cell = cell;
            _junctionCar.Route = route;
            _junctionCar.RouteStep = index;
            _junctionCar.InDir = route[index - 1];
            _junctionCar.OutDir = route[index];
            _junctionCar.T = t;
            RenderVehicles();
            SampleVehicle(_junctionCar, out var pos, out _);
            return pos;
        }
    }

    internal sealed partial class CitizenSystem
    {
        private Citizen _junctionWalker;

        internal Vector3 ShowJunctionWalker(Vector2Int cell, List<int> route, int index, float t, int frame)
        {
            if (_junctionWalker == null)
            {
                _junctionWalker = new Citizen { SideSign = 1, Template = CitizenMeshFactory.PickForGroup(_rng, CitizenGroup.Residential) };
                _citizens.Add(_junctionWalker);
                _topologyDirty = true;
            }
            _junctionWalker.Cell = cell;
            _junctionWalker.Route = route;
            _junctionWalker.RouteStep = index;
            _junctionWalker.InDir = route[index - 1];
            _junctionWalker.OutDir = route[index];
            _junctionWalker.T = t;
            _junctionWalker.Phase = frame * .4f;
            RenderCitizens();
            SampleCitizen(_junctionWalker, out var pos, out _);
            return pos;
        }
    }
}
#endif
