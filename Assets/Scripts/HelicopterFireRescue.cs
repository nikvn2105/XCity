using UnityEngine;
using XCity.V2;
using EntityId = XCity.V2.EntityId;

namespace XCity
{
    internal sealed partial class HelicopterSystem
    {
        private const float CableLength = 15f;
        private const float BucketDepth = 1.3f;
        private const float PickupRadius = 140f;
        private const float PassSpeed = 6.5f;
        private const float FillSeconds = 1.35f;
        private static readonly Vector3 BellyHook = new Vector3(0f, -.58f, .22f);

        private readonly HelicopterWaterVfx _waterVfx;
        private static HeliTemplate _cable, _bucket, _cistern;
        private static int _bucketDoors;
        private Vector3 _waterSurface, _passStart, _passEnd, _passForward;
        private Vector3 _legacyArrivalPosition, _swing, _swingVelocity, _lastHelicopterVelocity;
        private Vector3 _hook, _bucketTop, _effectsView;
        private Obb2D _fireFootprint;
        private float _roofY, _legacyArrival, _fireLegSeconds, _cruiseY, _fillElapsed, _cableLength, _bucketOpening;
        private bool _usesCistern, _fullBucket, _bucketSubmerged;

        private void BeginFireMission(Helicopter h, in BuildingEntity fire, Vector3 legacyTarget)
        {
            _legacyArrivalPosition = legacyTarget;
            _legacyArrival = h.Managed ? Mathf.Max(0f, _incidents.AirSeconds) :
                Mathf.Max(28f, Vector3.Distance(h.Position, legacyTarget)) / h.Template.CruiseSpeed;
            _swing = _swingVelocity = _lastHelicopterVelocity = Vector3.zero;
            _cableLength = _bucketOpening = 0f;
            _waterVfx.BeginMission(h.Incident);
            BeginPickup(h, in fire);
        }

        private void BeginPickup(Helicopter h, in BuildingEntity fire)
        {
            _fullBucket = false;
            Vector3 center = new Vector3(fire.Footprint.Center.X, fire.Position.Y + fire.Height, fire.Footprint.Center.Z);
            _fireFootprint = fire.Footprint;
            _roofY = center.y;
            _usesCistern = !TryFindPickup(center, h.Position, out _waterSurface);
            if (_usesCistern)
            {
                if (!_buildings.TryGet(h.Home, out var station))
                {
                    _usesCistern = false;
                    StartReturn(h);
                    return;
                }
                Vec2 tank = station.Footprint.Center + station.Footprint.Axis.PerpLeft * (station.Depth * .28f);
                _waterSurface = new Vector3(tank.X, station.Position.Y + station.Height + .85f, tank.Z);
            }
            _topologyDirty = true;

            _passForward = center - _waterSurface;
            _passForward.y = 0f;
            _passForward = _passForward.sqrMagnitude > .01f ? _passForward.normalized : Vector3.forward;
            center.y += CableLength - BellyHook.y + BucketDepth + 4.7f;
            _passStart = center - _passForward * 8f;
            _passEnd = center + _passForward * 12f;
            SetFireLeg(h, _waterSurface + Vector3.up * (CableLength - BellyHook.y + BucketDepth + .62f),
                FlightStage.FetchingWater);
        }

        private bool TryFindPickup(Vector3 fire, Vector3 from, out Vector3 surface)
        {
            var terrain = _buildings.Terrain;
            surface = default;
            float best = float.PositiveInfinity;
            float step = Mathf.Clamp(terrain.VertexSpacing, 2f, 6f);
            int minX = Mathf.CeilToInt(Mathf.Max(2f, fire.x - PickupRadius) / step);
            int maxX = Mathf.FloorToInt(Mathf.Min(_span - 2f, fire.x + PickupRadius) / step);
            int minZ = Mathf.CeilToInt(Mathf.Max(2f, fire.z - PickupRadius) / step);
            int maxZ = Mathf.FloorToInt(Mathf.Min(_span - 2f, fire.z + PickupRadius) / step);
            for (int x = minX; x <= maxX; x++)
                for (int z = minZ; z <= maxZ; z++)
                    Consider(x * step, z * step, ref surface);

            // Placed sources can be smaller than the scan spacing.
            var sources = terrain.WaterSources;
            for (int i = 0; i < sources.Count; i++)
                Consider(sources[i].X, sources[i].Z, ref surface);
            return best < float.PositiveInfinity;

            void Consider(float x, float z, ref Vector3 result)
            {
                float dx = x - fire.x, dz = z - fire.z;
                float distance = dx * dx + dz * dz;
                if (distance > PickupRadius * PickupRadius || terrain.WaterDepth(x, z) < .75f) return;
                float fx = x - from.x, fz = z - from.z;
                float cost = Mathf.Sqrt(distance) + .65f * Mathf.Sqrt(fx * fx + fz * fz);
                if (cost >= best) return;
                if (terrain.WaterDepth(x - 1.2f, z) < .35f || terrain.WaterDepth(x + 1.2f, z) < .35f ||
                    terrain.WaterDepth(x, z - 1.2f) < .35f || terrain.WaterDepth(x, z + 1.2f) < .35f) return;
                best = cost;
                result = new Vector3(x, terrain.SampleWaterElevation(x, z), z);
            }
        }

        private void SetFireLeg(Helicopter h, Vector3 target, FlightStage stage)
        {
            SetLeg(h, target, stage);
            if (stage == FlightStage.DroppingWater)
            {
                _fireLegSeconds = Vector3.Distance(h.Start, target) / PassSpeed;
                return;
            }

            Vector3 delta = h.Target - h.Start;
            float distance = new Vector2(delta.x, delta.z).magnitude;
            int samples = Mathf.Max(1, Mathf.CeilToInt(distance / 14f));
            _cruiseY = Mathf.Max(h.Start.y, h.Target.y) + 10f;
            for (int i = 0; i <= samples; i++)
            {
                Vector3 point = Vector3.Lerp(h.Start, h.Target, (float)i / samples);
                _cruiseY = Mathf.Max(_cruiseY, SurfaceBelow(point) + 24f);
            }
            _fireLegSeconds = Mathf.Max(2.25f + distance / 42f, (2f * _cruiseY - h.Start.y - target.y) / 26f);
        }

        private void AdvanceFireMission(Helicopter h, float dt)
        {
            if (_usesCistern && (h.Stage == FlightStage.FetchingWater || h.Stage == FlightStage.FillingBucket) &&
                !_buildings.IsAlive(h.Home))
            {
                _usesCistern = false;
                _topologyDirty = true;
                StartReturn(h);
                if (_mission == null) return;
            }

            Vector3 previous = h.Position;
            bool finished = false;
            if (h.Stage == FlightStage.Returning)
            {
                finished = AdvanceFlightLeg(h, dt);
            }
            else
            {
                // The legacy disaster timer consumes this pulse. Keep its original direct-flight ETA.
                _legacyArrival -= dt;
                if (_legacyArrival <= 0f) _emergency.NotifyAirResponder(h.Incident, _legacyArrivalPosition);

                if (h.Stage == FlightStage.FillingBucket)
                {
                    _fillElapsed += dt;
                    h.Position = h.Target - Vector3.up * Mathf.SmoothStep(0f, 1.26f, _fillElapsed / .65f);
                }
                else
                    finished = AdvanceFireLeg(h, dt);
            }

            Vector3 velocity = (h.Position - previous) / dt;
            UpdateBucket(h, velocity, dt);
            Vector3 outlet = _bucketTop + (_bucketTop - _hook).normalized * BucketDepth;
            bool near = _visible && (h.Position - _effectsView).sqrMagnitude <= HelicopterWaterVfx.DetailDistanceSquared;
            if (near && (h.Stage == FlightStage.FetchingWater && h.FlightProgress > .82f ||
                h.Stage == FlightStage.FillingBucket))
            {
                Vector3 wash = new Vector3(h.Position.x, _waterSurface.y + .15f, h.Position.z);
                _waterVfx.RotorWash(wash, false, dt);
            }

            if (h.Stage == FlightStage.FillingBucket)
            {
                if (!_bucketSubmerged && outlet.y <= _waterSurface.y)
                {
                    _bucketSubmerged = true;
                    if (near)
                    {
                        Vector3 splash = new Vector3(outlet.x, _waterSurface.y, outlet.z);
                        _waterVfx.Splash(_usesCistern ? _waterSurface : splash, _usesCistern);
                    }
                }
                if (_fillElapsed >= FillSeconds)
                {
                    _fullBucket = true;
                    SetFireLeg(h, _passStart, FlightStage.ApproachingFire);
                }
            }
            else if (h.Stage == FlightStage.ApproachingFire && finished)
            {
                SetFireLeg(h, _passEnd, FlightStage.DroppingWater);
            }
            else if (h.Stage == FlightStage.DroppingWater)
            {
                Vector3 roof = new Vector3(h.Position.x, _roofY + .25f, h.Position.z);
                if (near && _fireFootprint.DistanceSqToPoint(new Vec2(roof.x, roof.z)) <= 16f)
                    _waterVfx.RotorWash(roof, true, dt);
                if (_fullBucket && h.FlightProgress >= .10f && h.FlightProgress < .69f && IsFireBurning(h))
                    _waterVfx.Release(outlet, velocity, _passForward, in _fireFootprint, _roofY, dt);
                if (h.FlightProgress >= .69f) _fullBucket = false;
                if (finished)
                {
                    if (_buildings.TryGet(h.Incident, out var currentFire)) BeginPickup(h, in currentFire);
                    else StartReturn(h);
                }
            }
            else if (h.Stage == FlightStage.FetchingWater && finished)
            {
                if (!_usesCistern && (_buildings.Terrain.WaterDepth(_waterSurface.x, _waterSurface.z) < .75f ||
                    Mathf.Abs(_buildings.Terrain.SampleWaterElevation(_waterSurface.x, _waterSurface.z) - _waterSurface.y) > .15f) &&
                    _buildings.TryGet(h.Incident, out var currentFire))
                {
                    BeginPickup(h, in currentFire);
                }
                else
                {
                    h.Stage = FlightStage.FillingBucket;
                    _fillElapsed = 0f;
                    _bucketSubmerged = false;
                }
            }
            else if (h.Stage == FlightStage.ApproachingFire && _fullBucket && near)
            {
                _waterVfx.Drip(outlet, velocity, dt);
            }
            else if (h.Stage == FlightStage.Returning && finished)
            {
                FinishLeg(h);
            }
        }

        private bool IsFireBurning(Helicopter h) =>
            _buildings.TryGet(h.Incident, out var fire) && !fire.Collapsed &&
            (h.Managed ? fire.FireRemaining > 0f : _emergency.HasActiveFire && _emergency.FireSerial == h.FireSerial);

        private bool AdvanceFireLeg(Helicopter h, float dt)
        {
            float t = h.FlightProgress = Mathf.Clamp01(h.FlightProgress + dt / _fireLegSeconds);
            bool pass = h.Stage == FlightStage.DroppingWater;
            float travel = pass ? t : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.23f, .78f, t));
            Vector3 position = Vector3.Lerp(h.Start, h.Target, travel);
            if (!pass)
            {
                position.y = t < .23f ? Mathf.SmoothStep(h.Start.y, _cruiseY, t / .23f) :
                    Mathf.SmoothStep(_cruiseY, h.Target.y, Mathf.InverseLerp(.78f, 1f, t));
            }
            h.Position = position;
            Vector3 heading = h.Target - h.Start;
            if (heading.x * heading.x + heading.z * heading.z > .04f)
            {
                float yaw = Mathf.Atan2(heading.x, heading.z) * Mathf.Rad2Deg;
                h.Roll = Mathf.MoveTowards(h.Roll, Mathf.Clamp(-Mathf.DeltaAngle(h.Yaw, yaw) * .3f, -12f, 12f), 30f * dt);
                h.Yaw = Mathf.MoveTowardsAngle(h.Yaw, yaw, 105f * dt);
            }
            h.Pitch = pass ? 3f : 7f * Mathf.Sin(travel * Mathf.PI);
            return t >= 1f;
        }

        private void UpdateBucket(Helicopter h, Vector3 velocity, float dt)
        {
            Vector3 acceleration = Vector3.ClampMagnitude((velocity - _lastHelicopterVelocity) / dt, 11f);
            _lastHelicopterVelocity = velocity;
            acceleration.y = 0f;
            bool dipping = h.Stage == FlightStage.FillingBucket ||
                h.Stage == FlightStage.FetchingWater && h.FlightProgress > .83f;
            float response = _fullBucket ? .75f : 1.25f;
            int steps = Mathf.Clamp(Mathf.CeilToInt(dt / .025f), 1, 12);
            float step = Mathf.Min(dt, .3f) / steps;
            for (int i = 0; i < steps; i++)
            {
                _swingVelocity += (-_swing * (dipping ? 5f : 1.45f) -
                    _swingVelocity * (dipping ? 4.6f : 1.65f) - acceleration * response) * step;
                _swing = Vector3.ClampMagnitude(_swing + _swingVelocity * step, dipping ? .95f : 4f);
            }

            float length = CableLength;
            if (h.Stage == FlightStage.Returning)
                length *= 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.25f, .84f, h.FlightProgress));
            _hook = h.Position + Quaternion.Euler(h.Pitch, h.Yaw, h.Roll) * BellyHook;
            float open = h.Stage == FlightStage.DroppingWater && h.FlightProgress >= .10f && h.FlightProgress < .69f ? 1f : 0f;
            _bucketOpening = Mathf.MoveTowards(_bucketOpening, open, dt * 6f);
            Vector3 direction = (Vector3.down * CableLength + _swing).normalized;
            if (!dipping)
            {
                Vector3 below = _hook + direction * length;
                length = Mathf.Min(length, Mathf.Max(0f, _hook.y - SurfaceBelow(below) - BucketDepth - .2f));
            }
            _cableLength = Mathf.Min(length, Mathf.MoveTowards(_cableLength, length, dt * 11f));
            _bucketTop = _hook + direction * _cableLength;
        }

        private float SurfaceBelow(Vector3 point)
        {
            var terrain = _buildings.Terrain;
            float ground = terrain.SampleHeight(point.x, point.z);
            float surface = Mathf.Max(ground, terrain.SampleWaterElevation(point.x, point.z));
            var from = new Vec3(point.x, Mathf.Max(_mapBounds.max.y, surface + 40f), point.z);
            if (_buildings.FindAlongRay(from, new Vec3(0f, -1f, 0f), from.Y - ground + .1f, out var roof))
                surface = Mathf.Max(surface, roof.Position.Y + (roof.Collapsed ? 1.4f : roof.Height));
            return surface;
        }

        private static void EnsureFireAttachments()
        {
            if (_bucket != null) return;
            var builder = new MeshBuilder();
            var steel = new Color32(76, 76, 80, 255);
            var fabric = new Color32(223, 43, 37, 255);
            var seam = new Color32(161, 29, 27, 255);
            builder.AddBox(new Vector3(0f, -.5f, 0f), new Vector3(.075f, 1f, .075f), steel, steel);
            _cable = BakeAttachment(builder);
            builder.Clear();
            const int sides = 12;
            for (int i = 0; i < sides; i++)
            {
                Vector3 a = RingPoint(i), b = RingPoint(i + 1);
                Vector3 normal = (a + b).normalized;
                Vector3 topA = a * .79f - Vector3.up * .36f;
                Vector3 topB = b * .79f - Vector3.up * .36f;
                Vector3 waistA = a * .85f - Vector3.up * .65f;
                Vector3 waistB = b * .85f - Vector3.up * .65f;
                Vector3 baseA = a * .54f - Vector3.up * BucketDepth;
                Vector3 baseB = b * .54f - Vector3.up * BucketDepth;
                builder.AddQuad(topA, topB, waistB, waistA, normal, i % 3 == 0 ? seam : fabric);
                builder.AddQuad(waistA, waistB, baseB, baseA, normal, i % 3 == 0 ? seam : fabric);
                builder.AddQuad(topB, topA, waistA, waistB, -normal, seam);
                if (i % 3 == 0)
                    builder.AddTriangle(Vector3.zero, topA, topA + b * .07f, normal, steel);
            }
            _bucketDoors = builder.VertexCount;
            for (int i = 0; i < sides; i++)
            {
                Vector3 edge = RingPoint(i + 1) * .54f - Vector3.up * BucketDepth;
                Vector3 start = RingPoint(i) * .54f - Vector3.up * BucketDepth;
                float side = (edge.x + start.x) >= 0f ? 1f : -1f;
                builder.AddTriangle(new Vector3(.001f * side, -BucketDepth, 0f), start, edge, Vector3.down, seam);
            }
            _bucket = BakeAttachment(builder);
            builder.Clear();
            var water = new Color32(66, 155, 184, 255);
            var concrete = new Color32(122, 132, 141, 255);
            builder.AddCylinder(Vector3.down * .85f, 1.42f, 1.42f, .86f, 16, concrete, true, water);
            _cistern = BakeAttachment(builder);

            static Vector3 RingPoint(int index)
            {
                float angle = index * (2f * Mathf.PI / sides);
                return new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
            }
        }

        private static HeliTemplate BakeAttachment(MeshBuilder builder)
        {
            var mesh = new Mesh();
            builder.ApplyTo(mesh);
            var attachment = new HeliTemplate
            {
                Vertices = mesh.vertices,
                Normals = mesh.normals,
                Colors = mesh.colors32,
                Triangles = mesh.triangles
            };
            UnityEngine.Object.Destroy(mesh);
            return attachment;
        }

        private void AppendAttachment(HeliTemplate attachment, ref int vertex, ref int triangle)
        {
            System.Array.Copy(attachment.Colors, 0, _renderColors, vertex, attachment.Colors.Length);
            foreach (int index in attachment.Triangles) _renderTriangles[triangle++] = vertex + index;
            vertex += attachment.Vertices.Length;
        }

        private void RenderFireAttachments(int vertex)
        {
            Vector3 direction = _bucketTop - _hook;
            Quaternion rotation = direction.sqrMagnitude > .0001f
                ? Quaternion.FromToRotation(Vector3.down, direction) : Quaternion.identity;
            float deployed = Mathf.Clamp01(_cableLength / 2f);
            for (int i = 0; i < _cable.Vertices.Length; i++, vertex++)
            {
                Vector3 point = _cable.Vertices[i];
                point.y *= _cableLength;
                _renderVertices[vertex] = _hook + rotation * point;
                _renderNormals[vertex] = rotation * _cable.Normals[i];
            }
            for (int i = 0; i < _bucket.Vertices.Length; i++, vertex++)
            {
                Vector3 point = _bucket.Vertices[i];
                Vector3 normal = _bucket.Normals[i];
                if (i >= _bucketDoors && _bucketOpening > 0f)
                {
                    float side = point.x >= 0f ? 1f : -1f;
                    point.x += side * .29f * _bucketOpening;
                    point.y -= (.55f - Mathf.Abs(point.x) * .55f) * _bucketOpening;
                }
                _renderVertices[vertex] = _bucketTop + rotation * (point * deployed);
                _renderNormals[vertex] = rotation * normal;
            }
            if (!_usesCistern) return;
            for (int i = 0; i < _cistern.Vertices.Length; i++, vertex++)
            {
                _renderVertices[vertex] = _waterSurface + _cistern.Vertices[i];
                _renderNormals[vertex] = _cistern.Normals[i];
            }
        }
    }
}
