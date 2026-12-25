using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity.V2
{
    /// <summary>
    /// Zero-allocation dynamic mesh renderer for 1:1 port animations:
    /// - CargoPort: 3 STS crane trolleys, hoist cables, spreaders, swaying lifted containers &amp; blinking apex beacons.
    /// - FerryTerminal: hydraulic Ro-Ro boarding ramp lifting/lowering with ferry proximity, hoist cables &amp; signal lights.
    /// - Marina: moored sailboats &amp; motor cruisers gently bobbing (heave, roll &amp; pitch) in comb-shaped slips.
    /// </summary>
    internal sealed class PortAnimationRendererV2 : IDisposable
    {
        private const MeshUpdateFlags DynamicMeshFlags =
            MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds;

        private static readonly Bounds CityBounds = new Bounds(
            new Vector3(MapGenerator.Size * 2f, 224f, MapGenerator.Size * 2f),
            new Vector3(MapGenerator.Size * 4f, 576f, MapGenerator.Size * 4f));

        private static readonly Color32 TrolleySteel = new Color32(62, 72, 80, 255);
        private static readonly Color32 CableSteel = new Color32(42, 46, 52, 255);
        private static readonly Color32 SpreaderYellow = new Color32(238, 178, 44, 255);
        private static readonly Color32 CabinWhite = new Color32(238, 240, 236, 255);
        private static readonly Color32 CabinGlass = new Color32(38, 62, 84, 255);
        private static readonly Color32 BeaconOn = new Color32(255, 52, 42, 0);
        private static readonly Color32 BeaconOff = new Color32(92, 26, 22, 255);
        private static readonly Color32 SignalGreen = new Color32(56, 232, 112, 0);
        private static readonly Color32 SignalRed = new Color32(246, 64, 52, 0);
        private static readonly Color32 RampDeck = new Color32(94, 102, 108, 255);
        private static readonly Color32 YachtWhite = new Color32(244, 244, 240, 255);
        private static readonly Color32 YachtNavy = new Color32(36, 62, 102, 255);
        private static readonly Color32 YachtBurgundy = new Color32(128, 46, 58, 255);
        private static readonly Color32 YachtTeak = new Color32(168, 126, 78, 255);
        private static readonly Color32 SailCream = new Color32(246, 242, 230, 255);
        private static readonly Color32 MastSilver = new Color32(198, 204, 210, 255);
        private static readonly Color32 AnchorLamp = new Color32(255, 226, 158, 0);

        private readonly BuildingManagerV2 _buildings;
        internal Func<EntityId, bool> UnderConstruction { get; set; }
        private readonly FreightLogisticsV2 _freight;
        private readonly GameObject _root;
        private readonly Mesh _mesh;
        private readonly List<EntityId> _allIds = new List<EntityId>(64);
        private readonly List<EntityId> _portIds = new List<EntityId>(16);
        private readonly Dictionary<EntityId, float> _rampStates = new Dictionary<EntityId, float>(8);
        private readonly List<Vector3> _vertices = new List<Vector3>(2048);
        private readonly List<Vector3> _normals = new List<Vector3>(2048);
        private readonly List<Color32> _colors = new List<Color32>(2048);
        private readonly List<int> _triangles = new List<int>(3072);
        private int _cachedBuildingVersion = -1;
        private float _clock;
        private int _lastVertexCount = -1;

        internal PortAnimationRendererV2(Transform parent, BuildingManagerV2 buildings, FreightLogisticsV2 freight, Material surface)
        {
            _buildings = buildings;
            _freight = freight;
            _root = new GameObject("V2 port animations");
            _root.transform.SetParent(parent, false);
            _mesh = new Mesh { name = "V2 port animations", indexFormat = IndexFormat.UInt32 };
            _mesh.MarkDynamic();
            _mesh.bounds = CityBounds;
            _root.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var renderer = _root.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = surface;
            renderer.shadowCastingMode = ShadowCastingMode.On;
            renderer.receiveShadows = true;
        }

        internal void Update(float dt, Vector3 view)
        {
            if (dt > 0f) _clock += dt;
            SyncPortCache();
            if (_portIds.Count == 0)
            {
                if (_lastVertexCount != 0)
                {
                    _mesh.Clear();
                    _mesh.bounds = CityBounds;
                    _lastVertexCount = 0;
                }
                return;
            }

            _vertices.Clear();
            _normals.Clear();
            _colors.Clear();
            _triangles.Clear();

            const float maxRangeSq = 680f * 680f;
            for (int i = 0; i < _portIds.Count; i++)
            {
                if (UnderConstruction?.Invoke(_portIds[i]) == true || !_buildings.TryGet(_portIds[i], out var b)) continue;
                var origin = new Vector3(b.Position.X, b.Position.Y + BuildingVisual.BaseHeight, b.Position.Z);
                float dx = origin.x - view.x;
                float dz = origin.z - view.z;
                if (dx * dx + dz * dz > maxRangeSq) continue;

                float sin = Mathf.Sin(b.YawRadians);
                float cos = Mathf.Cos(b.YawRadians);
                var right = new Vector3(-cos, 0f, sin);
                var seaward = new Vector3(-sin, 0f, -cos);

                if (b.Model == BuildingModel.CargoPort)
                    EmitCargoPortAnimation(b, origin, right, seaward);
                else if (b.Model == BuildingModel.FerryTerminal)
                    EmitFerryTerminalAnimation(b, origin, right, seaward, dt);
                else if (b.Model == BuildingModel.Marina)
                    EmitMarinaAnimation(b, origin, right, seaward);
            }

            UploadMesh();
        }

        private void UploadMesh()
        {
            int vertCount = _vertices.Count;
            if (vertCount == 0)
            {
                if (_lastVertexCount != 0)
                {
                    _mesh.Clear();
                    _mesh.bounds = CityBounds;
                    _lastVertexCount = 0;
                }
                return;
            }

            // Unity validates the replacement vertices against the previous indices.
            if (vertCount < _lastVertexCount) _mesh.Clear();
            _mesh.SetVertices(_vertices, 0, vertCount, DynamicMeshFlags);
            _mesh.SetNormals(_normals, 0, vertCount, DynamicMeshFlags);
            _mesh.SetColors(_colors, 0, vertCount, DynamicMeshFlags);
            _mesh.SetTriangles(_triangles, 0, _triangles.Count, 0, false);
            _lastVertexCount = vertCount;
        }

        private void SyncPortCache()
        {
            int version = _buildings.Version;
            if (version == _cachedBuildingVersion) return;
            _cachedBuildingVersion = version;
            _portIds.Clear();
            _allIds.Clear();
            _buildings.CopyIds(_allIds);
            for (int i = 0; i < _allIds.Count; i++)
            {
                var id = _allIds[i];
                if (_buildings.TryGet(id, out var b) && !b.ParentBuildingId.IsValid && BuildingRules.IsMarinePort(b.Model))
                    _portIds.Add(id);
            }
        }

        private FreightLogisticsV2.Export FindDockedCargoVoyage(EntityId terminalId)
        {
            var active = _freight?.Active;
            if (active == null) return null;
            for (int i = 0; i < active.Count; i++)
            {
                var v = active[i];
                if (!v.IsFerry && v.IsDockedAtBerth && v.TerminalId == terminalId)
                    return v;
            }
            return null;
        }

        private bool IsFerryNearBerth(Vector3 berthWorld)
        {
            var active = _freight?.Active;
            if (active == null) return false;
            const float radiusSq = 38f * 38f;
            for (int i = 0; i < active.Count; i++)
            {
                var v = active[i];
                if (!v.IsFerry || !v.IsOnWater) continue;
                float dx = v.VesselPosition.X - berthWorld.x;
                float dz = v.VesselPosition.Z - berthWorld.z;
                if (dx * dx + dz * dz <= radiusSq) return true;
            }
            return false;
        }

        private void EmitCargoPortAnimation(in BuildingEntity b, Vector3 origin, Vector3 right, Vector3 seaward)
        {
            const float front = 32f;
            const float yardPadZ = front - 19.5f;   // +12.5m
            const float shipDeckZ = front + 14.0f;  // +46.0m
            const float idleZ = front - 4.0f;       // +28.0m
            const float boomRailY = 22.7f;
            const float apexY = 36.28f;
            const float apexZ = front - 7.4f;

            var docked = FindDockedCargoVoyage(b.Id);
            bool beaconLit = ((_clock + (b.Id.Index & 7) * 0.23f) % 1.6f) < 0.72f;
            Color32 beaconColor = beaconLit ? BeaconOn : BeaconOff;

            var craneX = BuildingMeshFactory.CargoPortCraneX;
            var palette = BuildingMeshFactory.PortContainerColors;
            for (int c = 0; c < craneX.Length; c++)
            {
                float cx = craneX[c];
                // Blinking red aviation warning beacon at top of A-frame apex
                AddBoxFrame(origin, right, Vector3.up, seaward, new Vector3(cx, apexY, apexZ), new Vector3(0.75f, 0.58f, 0.75f), beaconColor);

                CraneTransferState state = docked != null ? docked.GetCraneState(c) : default;
                float trolleyZ;
                float spreaderY;
                float swayZ;
                bool carrying;
                int containerIdx;

                if (state.Active)
                {
                    trolleyZ = Mathf.Lerp(yardPadZ, shipDeckZ, state.Trolley01);
                    float lowY = state.Trolley01 < 0.5f ? 3.25f : 4.55f;
                    spreaderY = Mathf.Lerp(lowY, 17.6f, state.Hoist01);
                    swayZ = state.Sway;
                    carrying = state.Carrying;
                    containerIdx = state.ContainerIndex;
                }
                else
                {
                    float idleWave = Mathf.Sin(_clock * 0.65f + c * 1.9f);
                    trolleyZ = idleZ + idleWave * 0.6f;
                    spreaderY = 18.6f;
                    swayZ = idleWave * 0.08f;
                    carrying = false;
                    containerIdx = 0;
                }

                // Moving trolley carriage & hanging glass operator cabin
                AddBoxFrame(origin, right, Vector3.up, seaward, new Vector3(cx, boomRailY - 0.15f, trolleyZ), new Vector3(11.6f, 0.85f, 3.2f), TrolleySteel);
                AddBoxFrame(origin, right, Vector3.up, seaward, new Vector3(cx + 3.8f, boomRailY - 1.65f, trolleyZ + 0.6f), new Vector3(2.0f, 1.95f, 2.4f), CabinWhite);
                AddBoxFrame(origin, right, Vector3.up, seaward, new Vector3(cx + 3.8f, boomRailY - 1.85f, trolleyZ + 1.82f), new Vector3(1.7f, 1.15f, 0.14f), CabinGlass);

                // Twin steel hoist cables from trolley down to spreader
                float cableTopY = boomRailY - 0.55f;
                float cableBotY = spreaderY + 0.35f;
                float cableLen = Mathf.Max(0.4f, cableTopY - cableBotY);
                float cableMidY = (cableTopY + cableBotY) * 0.5f;
                float cableMidZ = trolleyZ + swayZ * 0.5f;
                for (int side = -1; side <= 1; side += 2)
                {
                    AddBoxFrame(origin, right, Vector3.up, seaward,
                        new Vector3(cx + side * 4.4f, cableMidY, cableMidZ - 0.75f),
                        new Vector3(0.14f, cableLen, 0.14f), CableSteel);
                    AddBoxFrame(origin, right, Vector3.up, seaward,
                        new Vector3(cx + side * 4.4f, cableMidY, cableMidZ + 0.75f),
                        new Vector3(0.14f, cableLen, 0.14f), CableSteel);
                }

                // Yellow container spreader frame
                float spreadZ = trolleyZ + swayZ;
                AddBoxFrame(origin, right, Vector3.up, seaward, new Vector3(cx, spreaderY, spreadZ), new Vector3(12.5f, 0.55f, 2.65f), SpreaderYellow);

                // Lifted 40ft shipping container with gentle pendulum sway
                if (carrying)
                {
                    Color32 paint = palette[Mathf.Abs(containerIdx) % palette.Length];
                    AddBoxFrame(origin, right, Vector3.up, seaward,
                        new Vector3(cx, spreaderY - 1.56f, spreadZ),
                        new Vector3(12.2f, 2.56f, 2.48f), paint);
                }
            }
        }

        private void EmitFerryTerminalAnimation(in BuildingEntity b, Vector3 origin, Vector3 right, Vector3 seaward, float dt)
        {
            const float front = 20f;
            var berthWorld = origin + seaward * (front + 14f);
            bool ferryPresent = IsFerryNearBerth(berthWorld);

            _rampStates.TryGetValue(b.Id, out float down01);
            float target = ferryPresent ? 1f : 0f;
            if (dt > 0f)
            {
                float step = dt * 0.85f;
                down01 = down01 < target ? Mathf.Min(target, down01 + step) : Mathf.Max(target, down01 - step);
            }
            else if (ferryPresent && down01 == 0f)
            {
                down01 = 1f;
            }
            _rampStates[b.Id] = down01;

            // Smoothly pivot steel Ro-Ro bridge ramp around hinge at (0, 0.48, front)
            float waterLocalY = WaterSurface.SeaLevel - b.Position.Y - BuildingVisual.BaseHeight;
            float loweredTipY = Mathf.Max(waterLocalY + 1.15f, -0.35f);
            float raisedTipY = 4.6f;
            float tipY = Mathf.Lerp(raisedTipY, loweredTipY, down01 * down01 * (3f - 2f * down01));
            const float hingeY = 0.48f;
            const float rampLen = 12.2f;
            float dy = tipY - hingeY;
            float pitchRad = Mathf.Atan2(dy, rampLen);
            float cosP = Mathf.Cos(pitchRad);
            float sinP = Mathf.Sin(pitchRad);

            var rampFwd = seaward * cosP + Vector3.up * sinP;
            var rampUp = Vector3.up * cosP - seaward * sinP;
            var hingeWorld = origin + seaward * front + Vector3.up * hingeY;
            var rampCenter = hingeWorld + rampFwd * (rampLen * 0.5f);

            // Checkered steel Ro-Ro bridge deck + yellow side curbs + handrails
            AddBoxFrame(rampCenter, right, rampUp, rampFwd, Vector3.zero, new Vector3(14.8f, 0.36f, rampLen), RampDeck);
            for (int side = -1; side <= 1; side += 2)
            {
                AddBoxFrame(rampCenter, right, rampUp, rampFwd, new Vector3(side * 7.25f, 0.32f, 0f), new Vector3(0.42f, 0.42f, rampLen), SpreaderYellow);
                AddBoxFrame(rampCenter, right, rampUp, rampFwd, new Vector3(side * 7.25f, 0.92f, 0f), new Vector3(0.14f, 0.85f, rampLen - 0.6f), TrolleySteel);

                // Taut steel lift cable connecting outer ramp edge up to gantry sheave
                var sheaveWorld = origin + right * (side * 10.4f) + Vector3.up * 11.4f + seaward * (front + 2.5f);
                var attachWorld = hingeWorld + right * (side * 7.25f) + rampFwd * (rampLen - 1.4f) + rampUp * 0.35f;
                AddCableSegment(sheaveWorld, attachWorld, 0.16f, CableSteel);
            }

            // Green/Red boarding signal lights on overhead lift beam
            Color32 signal = down01 > 0.72f ? SignalGreen : SignalRed;
            AddBoxFrame(origin, right, Vector3.up, seaward, new Vector3(-4.2f, 11.8f, front + 3.28f), new Vector3(1.1f, 0.62f, 0.24f), signal);
            AddBoxFrame(origin, right, Vector3.up, seaward, new Vector3(4.2f, 11.8f, front + 3.28f), new Vector3(1.1f, 0.62f, 0.24f), signal);
        }

        private void EmitMarinaAnimation(in BuildingEntity b, Vector3 origin, Vector3 right, Vector3 seaward)
        {
            const float front = 24f;
            float waterY = WaterSurface.SeaLevel - b.Position.Y - BuildingVisual.BaseHeight;

            // 6 moored yachts & motor cruisers tucked inside the 6 comb-shaped slips
            for (int side = -1; side <= 1; side += 2)
            {
                float slipX = side * 19.6f;
                for (int slot = 0; slot < 3; slot++)
                {
                    int idx = (side < 0 ? 0 : 3) + slot;
                    float slipZ = front + 14.0f + slot * 9.0f;
                    float phase = b.Id.Index * 1.37f + idx * 2.13f;

                    float heave = Mathf.Sin(_clock * 1.45f + phase) * 0.14f;
                    float roll = Mathf.Sin(_clock * 1.15f + phase * 0.8f) * 0.056f;
                    float pitch = Mathf.Cos(_clock * 1.65f + phase * 1.1f) * 0.028f;

                    // Local boat axes: bow faces inward/outward perpendicular to main pier
                    Vector3 boatFwd = side < 0 ? -right : right;
                    Vector3 boatRight = side < 0 ? seaward : -seaward;
                    Vector3 boatUp = (Vector3.up + boatRight * roll + boatFwd * pitch).normalized;
                    boatRight = Vector3.Cross(boatUp, boatFwd).normalized;
                    boatFwd = Vector3.Cross(boatRight, boatUp).normalized;

                    var boatOrigin = origin + right * slipX + seaward * slipZ + Vector3.up * (waterY + 0.35f + heave);
                    bool sailboat = ((idx + b.Id.Index) & 1) == 0;
                    Color32 stripe = (idx % 3 == 0) ? YachtBurgundy : YachtNavy;

                    if (sailboat)
                    {
                        // Sleek 9m moored sailboat with mast, boom, furled/trimmed cream sail & anchor lamp
                        AddBoxFrame(boatOrigin, boatRight, boatUp, boatFwd, new Vector3(0f, 0.12f, 0f), new Vector3(2.35f, 0.85f, 8.6f), YachtWhite);
                        AddBoxFrame(boatOrigin, boatRight, boatUp, boatFwd, new Vector3(0f, 0.34f, 0f), new Vector3(2.42f, 0.18f, 8.2f), stripe);
                        AddBoxFrame(boatOrigin, boatRight, boatUp, boatFwd, new Vector3(0f, 0.62f, -0.4f), new Vector3(1.55f, 0.45f, 4.4f), YachtTeak);
                        AddBoxFrame(boatOrigin, boatRight, boatUp, boatFwd, new Vector3(0f, 0.92f, 0.2f), new Vector3(1.35f, 0.55f, 2.8f), YachtWhite);
                        AddBoxFrame(boatOrigin, boatRight, boatUp, boatFwd, new Vector3(0f, 4.9f, 0.5f), new Vector3(0.16f, 8.2f, 0.16f), MastSilver);
                        AddBoxFrame(boatOrigin, boatRight, boatUp, boatFwd, new Vector3(0f, 2.15f, -1.25f), new Vector3(0.14f, 0.16f, 3.6f), TrolleySteel);
                        AddBoxFrame(boatOrigin, boatRight, boatUp, boatFwd, new Vector3(0f, 4.5f, -0.85f), new Vector3(0.12f, 4.4f, 2.6f), SailCream);
                        AddBoxFrame(boatOrigin, boatRight, boatUp, boatFwd, new Vector3(0f, 9.15f, 0.5f), new Vector3(0.24f, 0.24f, 0.24f), AnchorLamp);
                    }
                    else
                    {
                        // Sleek 10m flybridge motor cruiser with glass salon & warm cabin light
                        AddBoxFrame(boatOrigin, boatRight, boatUp, boatFwd, new Vector3(0f, 0.22f, 0f), new Vector3(2.85f, 1.05f, 9.4f), YachtWhite);
                        AddBoxFrame(boatOrigin, boatRight, boatUp, boatFwd, new Vector3(0f, 0.42f, 0f), new Vector3(2.92f, 0.22f, 8.8f), stripe);
                        AddBoxFrame(boatOrigin, boatRight, boatUp, boatFwd, new Vector3(0f, 0.78f, -3.5f), new Vector3(2.45f, 0.22f, 2.0f), YachtTeak);
                        AddBoxFrame(boatOrigin, boatRight, boatUp, boatFwd, new Vector3(0f, 1.32f, -0.3f), new Vector3(2.25f, 1.15f, 5.2f), YachtWhite);
                        AddBoxFrame(boatOrigin, boatRight, boatUp, boatFwd, new Vector3(0f, 1.48f, 0.2f), new Vector3(2.32f, 0.48f, 3.8f), CabinGlass);
                        AddBoxFrame(boatOrigin, boatRight, boatUp, boatFwd, new Vector3(0f, 2.15f, -0.8f), new Vector3(1.75f, 0.55f, 2.6f), YachtWhite);
                        AddBoxFrame(boatOrigin, boatRight, boatUp, boatFwd, new Vector3(0f, 2.62f, -1.2f), new Vector3(1.85f, 0.20f, 0.32f), stripe);
                        AddBoxFrame(boatOrigin, boatRight, boatUp, boatFwd, new Vector3(0f, 2.86f, -1.2f), new Vector3(0.24f, 0.22f, 0.24f), AnchorLamp);
                    }
                }
            }
        }

        private void AddCableSegment(Vector3 a, Vector3 b, float thickness, Color32 color)
        {
            Vector3 diff = b - a;
            float len = diff.magnitude;
            if (len < 0.05f) return;
            Vector3 up = diff / len;
            Vector3 right = Vector3.Cross(up, Vector3.right);
            if (right.sqrMagnitude < 0.01f) right = Vector3.Cross(up, Vector3.forward);
            right.Normalize();
            Vector3 fwd = Vector3.Cross(right, up).normalized;
            AddBoxFrame((a + b) * 0.5f, right, up, fwd, Vector3.zero, new Vector3(thickness, len, thickness), color);
        }

        private void AddBoxFrame(Vector3 origin, Vector3 right, Vector3 up, Vector3 fwd,
            Vector3 localCenter, Vector3 size, Color32 color)
        {
            Vector3 c = origin + right * localCenter.x + up * localCenter.y + fwd * localCenter.z;
            Vector3 rx = right * (size.x * 0.5f);
            Vector3 ry = up * (size.y * 0.5f);
            Vector3 rz = fwd * (size.z * 0.5f);

            // Top (+up)
            AddQuad(c - rx + ry - rz, c - rx + ry + rz, c + rx + ry + rz, c + rx + ry - rz, up, color);
            // Bottom (-up)
            AddQuad(c - rx - ry + rz, c - rx - ry - rz, c + rx - ry - rz, c + rx - ry + rz, -up, color);
            // Front (+fwd)
            AddQuad(c - rx - ry + rz, c + rx - ry + rz, c + rx + ry + rz, c - rx + ry + rz, fwd, color);
            // Back (-fwd)
            AddQuad(c + rx - ry - rz, c - rx - ry - rz, c - rx + ry - rz, c + rx + ry - rz, -fwd, color);
            // Right (+right)
            AddQuad(c + rx - ry + rz, c + rx - ry - rz, c + rx + ry - rz, c + rx + ry + rz, right, color);
            // Left (-right)
            AddQuad(c - rx - ry - rz, c - rx - ry + rz, c - rx + ry + rz, c - rx + ry - rz, -right, color);
        }

        private void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, Color32 color)
        {
            int v = _vertices.Count;
            _vertices.Add(a);
            _vertices.Add(b);
            _vertices.Add(c);
            _vertices.Add(d);
            _normals.Add(normal);
            _normals.Add(normal);
            _normals.Add(normal);
            _normals.Add(normal);
            _colors.Add(color);
            _colors.Add(color);
            _colors.Add(color);
            _colors.Add(color);
            _triangles.Add(v);
            _triangles.Add(v + 1);
            _triangles.Add(v + 2);
            _triangles.Add(v);
            _triangles.Add(v + 2);
            _triangles.Add(v + 3);
        }

        public void Dispose()
        {
            if (_mesh != null) UnityEngine.Object.Destroy(_mesh);
            if (_root != null) UnityEngine.Object.Destroy(_root);
        }
    }
}
