using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity.V2
{
    internal sealed class RailAndLogisticsRendererV2 : IDisposable
    {
        // The route's y coordinate follows the formation. Raise the visible wheel contact by the rail height.
        internal const float RailHeadHeight = .36f;
        private const float RailHeadHalfWidth = .038f, RailHalfGauge = 1.435f * .5f + RailHeadHalfWidth;
        private const float BedHeight = .14f, BedShoulder = 1.52f, BedToe = 2f;
        private const float SleeperSpacing = .60f;
        private static readonly Color32 RailHead = new Color32(182, 188, 194, 255);
        private static readonly Color32 RailWeb = new Color32(89, 81, 75, 255);
        private static readonly Color32 SleeperTop = new Color32(156, 153, 143, 255);
        private static readonly Color32 SleeperSide = new Color32(112, 108, 99, 255);
        private static readonly Color32 BallastToe = new Color32(75, 70, 64, 255);
        private static readonly Color32 BallastJoin = new Color32(110, 106, 100, 255);
        private readonly RailNetworkV2 _rail;
        private readonly ContinuousHeightmap _terrain;
        private FreightLogisticsV2 _freight;
        private FarmLogisticsV2 _farm;
        private readonly List<Transform> _forklifts = new List<Transform>();
        private Mesh _forklift;
        private readonly List<(MeshFilter Filter, MeshRenderer Renderer)> _vessels =
            new List<(MeshFilter, MeshRenderer)>();
        private readonly MaterialPropertyBlock _vesselProperties = new MaterialPropertyBlock();
        private static readonly int FadeProperty = Shader.PropertyToID("_XCityFade");
        private readonly Mesh[] _watercraft = new Mesh[2];
        private readonly Dictionary<int, Mesh> _cargoShipsByLoad = new Dictionary<int, Mesh>(16);
        private readonly Material _material;
        private readonly Transform _root;
        private readonly RenderSlotPool _trackPool;
        private readonly Action _flushTrack;
        private readonly List<RenderSlot> _track = new List<RenderSlot>();
        private readonly List<EntityId> _railNeighbors = new List<EntityId>(8);
        private const int StockBatchSize = 256;
        private const float StockDrawDistance = 1600f, StockShadowDistance = 320f;
        private static readonly int NightProperty = Shader.PropertyToID("_XCityNight");
        private readonly Material _railBodyMaterial;
        private readonly Material _railGlowMaterial;
        private readonly Material _undergroundTrainMaterial;
        private readonly RailBlockSignalRendererV2 _blockSignals;
        private readonly (Mesh Body, Mesh Glow)[] _stock = new (Mesh, Mesh)[RailStockCatalog.ModelCount + 3];
        private readonly (Matrix4x4[] Near, Matrix4x4[] Far, int NearCount, int FarCount)[] _stockBatches;
        private readonly MeshBuilder _builder = new MeshBuilder();
        private int _trackVersion = -1, _terrainVersion = -1;

        internal RailAndLogisticsRendererV2(Transform root, RailNetworkV2 rail, Material material,
            FreightLogisticsV2 freight = null, FarmLogisticsV2 farm = null, ContinuousHeightmap terrain = null)
        {
            _rail = rail;
            _terrain = terrain;
            _freight = freight;
            _farm = farm;
            _material = material;
            _root = root;
            _trackPool = new RenderSlotPool(root, "V2 curved rail");
            _flushTrack = Flush;
            for (int i = 0; i < RailStockCatalog.ModelCount; i++)
                _stock[i] = RailStockMeshes.Build((RailStockId)i);
            _stock[RailStockCatalog.ModelCount] = RailStockMeshes.Build(RailStockId.LocomotiveDiesel, RailNetworkV2.CarSpacing);
            _stock[RailStockCatalog.ModelCount + 1] = RailStockMeshes.Build(RailStockId.PassengerHardSeat, RailNetworkV2.CarSpacing);
            _stock[RailStockCatalog.ModelCount + 2] = RailStockMeshes.Build(RailStockId.FreightOpen, RailNetworkV2.CarSpacing);

            bool supportsInstancing = SystemInfo.supportsInstancing;
            if (supportsInstancing)
            {
                // Use the ship-ready VertexColor instancing variant already retained by the fleet.
                var instanced = Resources.Load<Material>("XCityVertexColorInstanced");
                if (instanced != null)
                    _railBodyMaterial = new Material(instanced) { enableInstancing = true };
            }

            var glow = Resources.Load<Shader>("XCityGlow");
            if (glow != null) _railGlowMaterial = new Material(glow) { enableInstancing = supportsInstancing };
            var overlayShader = Resources.Load<Shader>("XCityOverlay");
            if (overlayShader != null)
            {
                _undergroundTrainMaterial = new Material(overlayShader) { renderQueue = 3016 };
                _undergroundTrainMaterial.SetFloat("_OverlayZTest", (float)CompareFunction.Always);
                _undergroundTrainMaterial.SetFloat("_UseVertexAlpha", 0f);
            }
            _stockBatches = new (Matrix4x4[], Matrix4x4[], int, int)[_stock.Length];
            for (int i = 0; i < _stockBatches.Length; i++)
                _stockBatches[i] = (new Matrix4x4[StockBatchSize], new Matrix4x4[StockBatchSize], 0, 0);
            _blockSignals = new RailBlockSignalRendererV2(rail, root, material, glow, terrain);
        }

        internal void RebindLogistics(FreightLogisticsV2 freight, FarmLogisticsV2 farm)
        {
            _freight = freight;
            _farm = farm;
        }

        internal void Refresh(Vector3 view, Vector3? cameraPosition = null, bool undergroundView = false)
        {
            RefreshTrack();
            DrawRailStock(cameraPosition ?? view, undergroundView);
            _blockSignals.Refresh(view);
            RefreshVessels();
            int lifts = 0;
            var exports = _freight?.Active;
            for (int i = 0; i < exports?.Count; i++)
            {
                var job = exports[i];
                if (job.Unloading) ShowForklift(view, job.LoadingPosition, job.LoadingForward, job.LoadingSeconds, ref lifts);
            }
            var shipments = _farm?.Active;
            for (int i = 0; i < shipments?.Count; i++)
            {
                var job = shipments[i];
                if (job.Loading) ShowForklift(view, job.LoadingPosition, job.LoadingForward, job.LoadingSeconds, ref lifts);
            }
            for (int i = lifts; i < _forklifts.Count; i++) _forklifts[i].gameObject.SetActive(false);
        }

        // Slots follow draw order. Validate identity too, since trains may be removed or reordered.
        private CarPose[] _carPoses = new CarPose[StockBatchSize];

        private struct CarPose
        {
            private EntityId _train;
            private int _car, _version;
            private float _distance;
            private Vec3 _front, _rear;

            internal bool TrySample(RailNetworkV2 rail, EntityId train, int car, float distance,
                out Vec3 front, out Vec3 rear)
            {
                if (_train == train && _car == car && _version == rail.Version && _distance == distance)
                {
                    front = _front;
                    rear = _rear;
                    return true;
                }
                if (!rail.SampleCar(train, car, out front, out rear, out _, out _)) return false;
                _train = train;
                _car = car;
                _version = rail.Version;
                _distance = distance;
                _front = front;
                _rear = rear;
                return true;
            }
        }

        private void DrawRailStock(Vector3 view, bool undergroundView)
        {
            int slot = 0;
            var trains = _rail.Trains;
            if (trains.Count == 0) return;
            Matrix4x4 world = _root.localToWorldMatrix;
            int layer = _root.gameObject.layer;
            bool night = _railGlowMaterial != null && Shader.GetGlobalFloat(NightProperty) > .001f;
            for (int t = 0; t < trains.Count; t++)
            {
                var train = trains[t];
                bool isUnderground = _rail.IsTrainUnderground(train);
                if (isUnderground && !undergroundView) continue;
                int count = _rail.CarCount(train);
                if (slot + count > _carPoses.Length)
                    Array.Resize(ref _carPoses, Math.Max(slot + count, _carPoses.Length * 2));
                float distance = _rail.GetTrainDistance(train);
                bool freight = _rail.IsFreight(train);
                for (int i = 0; i < count; i++)
                {
                    if (!_carPoses[slot++].TrySample(_rail, train, i, distance, out var front, out var rear)) continue;
                    Vector3 center = RoadRibbonRenderer.Vector((front + rear) * .5f) + Vector3.up * RailHeadHeight;
                    float distanceSq = (world.MultiplyPoint3x4(center) - view).sqrMagnitude;
                    // Cull each car independently, so a long consist can still enter the visible range.
                    if (distanceSq > StockDrawDistance * StockDrawDistance) continue;
                    var facing = RoadRibbonRenderer.Vector(front - rear);
                    if (facing.sqrMagnitude < 1e-6f) continue;
                    int stock = _rail.TryGetUnitStockId(train, i, out var id) ? (int)id :
                        RailStockCatalog.ModelCount + (i == 0 ? 0 : freight ? 2 : 1);
                    Matrix4x4 pose = world * Matrix4x4.TRS(center,
                        Quaternion.LookRotation(facing, Vector3.up), Vector3.one);
                    if (isUnderground && _undergroundTrainMaterial != null)
                    {
                        Graphics.DrawMesh(_stock[stock].Body, pose, _undergroundTrainMaterial, layer, null, 0, null,
                            ShadowCastingMode.Off, false, null, LightProbeUsage.Off, null);
                        continue;
                    }
                    ref var batch = ref _stockBatches[stock];
                    if (distanceSq <= StockShadowDistance * StockShadowDistance)
                        batch.Near[batch.NearCount++] = pose;
                    else
                        batch.Far[batch.FarCount++] = pose;

                    if (batch.NearCount + batch.FarCount == StockBatchSize) DrawStockBatch(stock, layer, night);
                }
            }
            for (int i = 0; i < _stockBatches.Length; i++)
                DrawStockBatch(i, layer, night);
        }

        private void DrawStockBatch(int stock, int layer, bool night)
        {
            ref var batch = ref _stockBatches[stock];
            int count = batch.NearCount + batch.FarCount;
            if (count == 0) return;

            var unit = _stock[stock];
            var bodyMaterial = _railBodyMaterial != null ? _railBodyMaterial : _material;
            DrawStockMesh(unit.Body, bodyMaterial, _railBodyMaterial != null, batch.Near, batch.NearCount,
                layer, ShadowCastingMode.On, true);
            DrawStockMesh(unit.Body, bodyMaterial, _railBodyMaterial != null, batch.Far, batch.FarCount,
                layer, ShadowCastingMode.Off, true);

            if (night && unit.Glow != null)
            {
                // Glow shares one shadow-free draw across both groups.
                Matrix4x4[] glowMatrices = batch.NearCount == 0 ? batch.Far : batch.Near;
                if (batch.NearCount != 0 && batch.FarCount != 0)
                    Array.Copy(batch.Far, 0, glowMatrices, batch.NearCount, batch.FarCount);
                DrawStockMesh(unit.Glow, _railGlowMaterial, _railGlowMaterial.enableInstancing, glowMatrices, count,
                    layer, ShadowCastingMode.Off, false);
            }

            batch.NearCount = batch.FarCount = 0;
        }

        private static void DrawStockMesh(Mesh mesh, Material material, bool instanced, Matrix4x4[] matrices, int count,
            int layer, ShadowCastingMode shadows, bool receiveShadows)
        {
            if (count == 0) return;
            if (instanced)
                Graphics.DrawMeshInstanced(mesh, 0, material, matrices, count, null, shadows, receiveShadows,
                    layer, null, LightProbeUsage.Off);
            else
                for (int i = 0; i < count; i++)
                    Graphics.DrawMesh(mesh, matrices[i], material, layer, null, 0, null, shadows, receiveShadows,
                        null, receiveShadows ? LightProbeUsage.BlendProbes : LightProbeUsage.Off, null);
        }

        private void ShowForklift(Vector3 view, Vec3 position, Vec3 heading, float time, ref int visible)
        {
            var truck = RoadRibbonRenderer.Vector(position);
            if ((truck - view).sqrMagnitude > 100 * 100 || heading.LengthSq < .01f) return;
            if (visible == _forklifts.Count)
            {
                var go = new GameObject("Cargo forklift");
                go.transform.SetParent(_root, false);
                go.AddComponent<MeshFilter>().sharedMesh = _forklift ??= ForkliftMeshFactory.Build(_builder);
                go.AddComponent<MeshRenderer>().sharedMaterial = _material;
                _forklifts.Add(go.transform);
            }
            var lift = _forklifts[visible++];
            var side = Vector3.Cross(Vector3.up, RoadRibbonRenderer.Vector(heading)).normalized;
            float t = Mathf.PingPong(time / 1.5f, 1);
            lift.localPosition = truck + side * Mathf.Lerp(4.5f, 7, t);
            lift.localRotation = Quaternion.LookRotation(time > 1.5f ? -side : side);
            if (!lift.gameObject.activeSelf) lift.gameObject.SetActive(true);
        }

        private void RefreshVessels()
        {
            int visible = 0;
            var voyages = _freight?.Active;
            for (int i = 0; i < voyages?.Count; i++)
            {
                var voyage = voyages[i];
                if (!voyage.IsOnWater) continue;
                if (visible == _vessels.Count)
                {
                    var go = new GameObject("V2 watercraft");
                    go.transform.SetParent(_root, false);
                    var renderer = go.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = _material;
                    _vessels.Add((go.AddComponent<MeshFilter>(), renderer));
                }
                var (filter, vesselRenderer) = _vessels[visible++];
                if (voyage.IsFerry)
                {
                    filter.sharedMesh = _watercraft[1] ??= WatercraftSystem.BuildLogisticsMesh(true);
                }
                else
                {
                    int load = Mathf.Clamp(voyage.DeckContainers, 0, 64);
                    if (!_cargoShipsByLoad.TryGetValue(load, out var cargoMesh))
                    {
                        cargoMesh = WatercraftSystem.BuildCargoShipMesh(load);
                        _cargoShipsByLoad.Add(load, cargoMesh);
                    }
                    filter.sharedMesh = cargoMesh;
                }
                filter.transform.localPosition = RoadRibbonRenderer.Vector(voyage.VesselPosition);
                var fwd = RoadRibbonRenderer.Vector(voyage.VesselForward);
                if (fwd.sqrMagnitude > 1e-4f)
                    filter.transform.localRotation = Quaternion.LookRotation(fwd, Vector3.up);
                filter.transform.localScale = Vector3.one * 4;
                _vesselProperties.SetFloat(FadeProperty, Mathf.SmoothStep(0, 1, voyage.HorizonFade));
                vesselRenderer.SetPropertyBlock(_vesselProperties);
                filter.gameObject.SetActive(true);
            }
            for (int i = visible; i < _vessels.Count; i++) _vessels[i].Filter.gameObject.SetActive(false);
        }

        private void RefreshTrack()
        {
            int terrainVersion = _terrain?.Version ?? 0;
            if (_trackVersion == _rail.Version && _terrainVersion == terrainVersion) return;
            ClearTrack();
            var ids = _rail.Edges;
            for (int i = 0; i < ids.Count; i++)
            {
                if (!_rail.TryGetEdge(ids[i], out var edge) || edge.IsUnderground) continue;
                var layout = _rail.TrackLayout(edge);
                var neighbors = _rail.PhysicalParallelNeighbors(edge, _railNeighbors);
                var merge = layout.ReverseSide ? (Left: neighbors.Right, Right: neighbors.Left) : neighbors;
                // Both physical splines keep their own rails. Their ballast crests meet halfway between the tracks.
                AddTrackMesh(_builder, edge.Curve, _terrain, edge.IsDoubleTrack, Horizontal(layout.StartRight),
                    Horizontal(layout.EndRight), layout.ReverseSide, merge, _flushTrack);
                if (_builder.VertexCount > 0) Flush();
            }
            _trackVersion = _rail.Version;
            _terrainVersion = terrainVersion;
        }

        private static Vector3 Horizontal(Vec2 direction) => new Vector3(direction.X, 0f, direction.Z);
        private static Vector3 HorizontalRight(Vec3 tangent) => Horizontal(RailNetworkV2.HorizontalTrackRight(tangent));

        private readonly struct TrackSection
        {
            internal readonly Vector3 Position, Right, LeftCrest, RightCrest, LeftToe, RightToe;
            internal readonly Color32 Stone;

            internal TrackSection(Vec3 point, Vector3 right, float parallel, (bool Left, bool Right) merge,
                ContinuousHeightmap terrain)
            {
                Position = RoadRibbonRenderer.Vector(point);
                Right = right;
                const float join = TransportRules.ParallelRailSpacing * .5f;
                LeftCrest = Position - right * (merge.Left ? join : BedShoulder) + Vector3.up * BedHeight;
                RightCrest = Position + right * (parallel + (merge.Right ? join : BedShoulder)) + Vector3.up * BedHeight;
                LeftToe = merge.Left ? LeftCrest : SetToe(Position - right * BedToe, terrain);
                RightToe = merge.Right ? RightCrest : SetToe(Position + right * (parallel + BedToe), terrain);
                int hash = unchecked(Mathf.FloorToInt(point.X * 2f) * 73856093 ^ Mathf.FloorToInt(point.Z * 2f) * 19349663);
                int value = 102 + (hash & 15);
                Stone = new Color32((byte)value, (byte)(value - 4), (byte)(value - 10), 255);
            }

            internal Vector3 At(float cross, float height) => Position + Right * cross + Vector3.up * height;

            private static Vector3 SetToe(Vector3 point, ContinuousHeightmap terrain)
            {
                if (terrain != null)
                    point.y = Mathf.Min(point.y + .03f, terrain.SampleHeight(point.x, point.z) - .12f);
                else point.y -= .04f;
                return point;
            }
        }

        internal static void AddTrackMesh(MeshBuilder builder, CubicBezier3D curve,
            bool isDoubleTrack = false, ContinuousHeightmap terrain = null) =>
            AddTrackMesh(builder, curve, terrain, isDoubleTrack, HorizontalRight(curve.Tangent(0)),
                HorizontalRight(curve.Tangent(1)), false, default, null);

        private static void AddTrackMesh(MeshBuilder builder, CubicBezier3D curve, ContinuousHeightmap terrain,
            bool isDoubleTrack, Vector3 startRight, Vector3 endRight, bool reverseSide, (bool Left, bool Right) merge, Action flush)
        {
            float length = curve.Length;
            if (length <= 0f) return;
            bool drawParallel = isDoubleTrack && !merge.Right;
            float parallel = drawParallel ? TransportRules.ParallelRailSpacing : 0f;
            float side = reverseSide ? -1f : 1f;
            var start = new TrackSection(curve.P0, startRight * side, parallel, merge, terrain);
            int totalSleepers = Mathf.Max(1, Mathf.RoundToInt(length / SleeperSpacing));
            Vector3 initialDirection = RoadRibbonRenderer.Vector(curve.Tangent(0));
            AddBedEnd(builder, start, merge, -initialDirection);

            // Share four sleepers per continuous strip section. A shorter final section keeps equal sleeper spacing.
            for (int firstSleeper = 0; firstSleeper < totalSleepers; firstSleeper += 4)
            {
                int count = Math.Min(4, totalSleepers - firstSleeper);
                int lastSleeper = firstSleeper + count;
                bool last = lastSleeper == totalSleepers;
                curve.SampleAtDistance(last ? length : length * lastSleeper / totalSleepers, out var point, out var tangent);
                var end = new TrackSection(point, (last ? endRight : HorizontalRight(tangent)) * side, parallel, merge, terrain);
                AddBallast(builder, start, end, merge);
                AddTrackPair(builder, start, end, 0f, count);
                if (drawParallel) AddTrackPair(builder, start, end, parallel, count);
                if (last) AddBedEnd(builder, end, merge, RoadRibbonRenderer.Vector(tangent));
                if (builder.VertexCount >= 12000) flush?.Invoke();
                start = end;
            }
        }

        private static void AddBedEnd(MeshBuilder builder, TrackSection section, (bool Left, bool Right) merge, Vector3 outward)
        {
            if (!merge.Left && !merge.Right)
                builder.AddQuad(section.LeftToe, section.LeftCrest, section.RightCrest, section.RightToe, outward, BallastToe);
            else if (!merge.Left)
                builder.AddTriangle(section.LeftToe, section.LeftCrest, section.RightCrest, outward, BallastToe);
            else if (!merge.Right)
                builder.AddTriangle(section.LeftCrest, section.RightCrest, section.RightToe, outward, BallastToe);
        }

        private static void AddBallast(MeshBuilder builder, TrackSection a, TrackSection b, (bool Left, bool Right) merge)
        {
            builder.AddQuadColors(a.LeftCrest, b.LeftCrest, b.RightCrest, a.RightCrest,
                merge.Left ? BallastJoin : a.Stone, merge.Left ? BallastJoin : b.Stone,
                merge.Right ? BallastJoin : b.Stone, merge.Right ? BallastJoin : a.Stone, Vector3.up);
            if (!merge.Left)
                builder.AddQuadColors(a.LeftToe, b.LeftToe, b.LeftCrest, a.LeftCrest,
                    BallastToe, BallastToe, b.Stone, a.Stone, -a.Right);
            if (!merge.Right)
                builder.AddQuadColors(a.RightCrest, b.RightCrest, b.RightToe, a.RightToe,
                    a.Stone, b.Stone, BallastToe, BallastToe, a.Right);
        }

        private static void AddTrackPair(MeshBuilder builder, TrackSection a, TrackSection b, float center, int sleeperCount)
        {
            AddRail(builder, a, b, center - RailHalfGauge);
            AddRail(builder, a, b, center + RailHalfGauge);

            Vector3 forward = (b.Position - a.Position).normalized;
            Vector3 depth = forward * .125f;
            Vector3 thickness = Vector3.up * .105f;
            for (int i = 0; i < sleeperCount; i++)
            {
                float t = (i + .5f) / sleeperCount;
                Vector3 cross = Vector3.Lerp(a.Right, b.Right, t).normalized * 1.22f;
                Vector3 position = Vector3.Lerp(a.At(center, .245f), b.At(center, .245f), t);
                Vector3 leftNear = position - cross - depth;
                Vector3 leftFar = position - cross + depth;
                Vector3 rightNear = position + cross - depth;
                Vector3 rightFar = position + cross + depth;
                builder.AddQuad(leftNear, leftFar, rightFar, rightNear, Vector3.up, SleeperTop);
                builder.AddQuad(leftNear, rightNear, rightNear - thickness, leftNear - thickness, -forward, SleeperSide);
                builder.AddQuad(rightFar, leftFar, leftFar - thickness, rightFar - thickness, forward, SleeperSide);
            }
        }

        private static void AddRail(MeshBuilder builder, TrackSection a, TrackSection b, float offset)
        {
            const float foot = .062f, baseHeight = .243f;
            var leftA = a.At(offset - RailHeadHalfWidth, RailHeadHeight);
            var leftB = b.At(offset - RailHeadHalfWidth, RailHeadHeight);
            var rightA = a.At(offset + RailHeadHalfWidth, RailHeadHeight);
            var rightB = b.At(offset + RailHeadHalfWidth, RailHeadHeight);
            builder.AddQuad(leftA, leftB, rightB, rightA, Vector3.up, RailHead);
            builder.AddQuad(a.At(offset - foot, baseHeight), b.At(offset - foot, baseHeight), leftB, leftA, -a.Right, RailWeb);
            builder.AddQuad(rightA, rightB, b.At(offset + foot, baseHeight), a.At(offset + foot, baseHeight), a.Right, RailWeb);
        }

        private void Flush()
        {
            var slot = _trackPool.Acquire(Vector3.zero, _material, ShadowCastingMode.Off, true);
            _builder.ApplyTo(slot.Mesh);
            _track.Add(slot);
            _builder.Clear();
        }

        private void ClearTrack()
        {
            for (int i = 0; i < _track.Count; i++)
            {
                var slot = _track[i];
                _trackPool.Release(ref slot);
            }
            _track.Clear();
        }

        public void Dispose()
        {
            foreach (var lift in _forklifts) UnityEngine.Object.Destroy(lift.gameObject);
            if (_forklift != null) UnityEngine.Object.Destroy(_forklift);
            foreach (var vessel in _vessels) UnityEngine.Object.Destroy(vessel.Filter.gameObject);
            foreach (var mesh in _watercraft) if (mesh != null) UnityEngine.Object.Destroy(mesh);
            foreach (var mesh in _cargoShipsByLoad.Values) if (mesh != null) UnityEngine.Object.Destroy(mesh);
            _cargoShipsByLoad.Clear();
            foreach (var (body, glow) in _stock)
            {
                UnityEngine.Object.Destroy(body);
                if (glow != null) UnityEngine.Object.Destroy(glow);
            }
            if (_railBodyMaterial != null) UnityEngine.Object.Destroy(_railBodyMaterial);
            if (_railGlowMaterial != null) UnityEngine.Object.Destroy(_railGlowMaterial);
            if (_undergroundTrainMaterial != null) UnityEngine.Object.Destroy(_undergroundTrainMaterial);
            _blockSignals.Dispose();
            ClearTrack();
            _trackPool.Dispose();
        }
    }
}
