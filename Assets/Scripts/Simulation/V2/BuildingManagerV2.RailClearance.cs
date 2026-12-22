using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public sealed partial class BuildingManagerV2
    {
        private RestoredCityV2 _stationCity;
        private readonly List<EntityId> _clearanceHits = new List<EntityId>(32);

        internal void BindStationRails(RestoredCityV2 city)
        {
            _stationCity = city;
            city.Rails.StationBuildings = this;
        }

        internal EntityId PlatformFrame(in BuildingEntity station, out Vec2 center, out Vec2 axis)
        {
            center = station.Footprint.Center;
            axis = station.Footprint.Axis;
            if (_stationCity == null || !_stationCity.TryGetRailPlatformNodes(station.Id, out var stop, out _))
                return default;
            center = new Vec2(stop.Position.X, stop.Position.Z);
            var rails = _stationCity.Rails;
            rails.QueryRails(Bounds2D.FromCenterExtents(center, new Vec2(.1f, .1f)), _clearanceHits);
            float best = -1;
            foreach (var id in _clearanceHits)
            {
                if (!rails.TryGetEdge(id, out var edge) || edge.Start != stop.Id && edge.End != stop.Id) continue;
                var tangent = edge.Curve.Tangent(edge.Start == stop.Id ? 0 : 1);
                var direction = new Vec2(tangent.X, tangent.Z).Normalized;
                float dot = Vec2.Dot(direction, station.Footprint.Axis);
                if (MathF.Abs(dot) < best || direction.LengthSq == 0) continue;
                best = MathF.Abs(dot);
                axis = dot < 0 ? direction * -1 : direction;
            }
            return stop.Id;
        }

        // Both the unbound placement preview and live platform use the street-side rail.
        // O(k) over local edges only, with the manager scratch buffer.
        internal void RoadsideBoardingTrack(in BuildingEntity station, out float z, out float height)
        {
            z = 0;
            height = .07f;
            if (_stationCity == null) return;
            var rails = _stationCity.Rails;
            var lot = station.Footprint;
            rails.QueryRails(lot.GetBounds(), _clearanceHits);
            float best = float.NegativeInfinity;
            foreach (var id in _clearanceHits)
            {
                if (!rails.TryGetEdge(id, out var edge) || edge.IsUnderground) continue;
                edge.Curve.ClosestPoint(lot.Center, out float t, out _);
                var p = edge.Curve.Evaluate(t);
                var delta = new Vec2(p.X, p.Z) - lot.Center;
                if (MathF.Abs(Vec2.Dot(delta, lot.Axis)) > 1f || MathF.Abs(p.Y - station.Position.Y) > 4) continue;
                float local = Vec2.Dot(delta, lot.Axis.PerpLeft);
                if (edge.IsDoubleTrack)
                {
                    var offset = rails.ParallelTrackOffset(edge, t < .5f);
                    local += MathF.Max(0, Vec2.Dot(offset, lot.Axis.PerpLeft));
                }
                if (local <= best || local < -lot.HalfDepth || local > 2.46f) continue;
                best = z = local;
                height = p.Y - station.Position.Y;
            }
        }

        private bool HasStationFrontage(in BuildingEntity part, EntityId ignore)
        {
            var access = part.Access;
            if (!access.IsValid || !_roads.TryGetEdge(access.EdgeId, out var road) ||
                road.Elevation != RoadElevationMode.Ground || !RoadProfile.Get(road.Kind).AllowsZoning ||
                access.Distance < 2.5f || access.Distance > road.Length - 2.5f) return false;
            var lot = part.Footprint;
            var face = lot.Axis.PerpLeft;
            if (Vec2.Dot(face, new Vec2(access.OutwardNormal.X, access.OutwardNormal.Z)) > -.98f) return false;
            var gate = lot.Center + face * lot.HalfDepth;
            var curb = new Vec2(access.RoadPoint.X, access.RoadPoint.Z);
            float gap = Vec2.Dot(curb - gate, face);
            if (gap < -.01f || gap > 4.01f || MathF.Abs(Vec2.Dot(curb - gate, lot.Axis)) > .8f) return false;
            for (int i = -1; i <= 1; i++)
            {
                var side = lot.Axis * (i * 2.2f);
                if (!ClearEntrance(gate + side, curb + side, ignore.IsValid ? ignore : part.Id)) return false;
            }
            return true;
        }

        internal bool IsStationAnnex(in BuildingEntity part) =>
            part.ParentBuildingId.IsValid && _entities.TryGet(part.ParentBuildingId, out var owner) &&
            BuildingRules.IsRailStation(owner.Model);

        // Used for placement, transfer, undo/redo and rendering pre-existing conflicting sites.
        internal bool ObstructsRail(in BuildingEntity part) => IsStationAnnex(part) && IntersectsExistingTrack(part);

        private static float TailReach => BuildingRules.RailPlatformLength(BuildingModel.RailStation) * .5f - 20f;

        private bool IntersectsExistingTrack(in BuildingEntity part)
        {
            if (_stationCity == null) return false;
            var rails = _stationCity.Rails;
            float reach = CampusCatalog.RoadsideStation(part) ? TailReach : 0;
            rails.QueryRails(part.Footprint.GetBounds().Expand(18f + reach), _clearanceHits);
            foreach (var id in _clearanceHits)
                if (rails.TryGetEdge(id, out var edge) && !edge.IsUnderground &&
                    IntersectsTrain(part, edge)) return true;
            return false;
        }

        internal bool ClearsStationAnnexes(RailEdge edge)
        {
            if (edge.IsUnderground) return true;
            _index.QueryBounds(edge.Curve.ComputeBounds2D(18f + TailReach), _clearanceHits);
            foreach (var id in _clearanceHits)
                if (_entities.TryGet(id, out var part) && (IsStationAnnex(part) || CampusCatalog.RoadsideStation(part)) &&
                    IntersectsTrain(part, edge)) return false;
            return true;
        }

        private bool IntersectsTrain(in BuildingEntity part, RailEdge edge)
        {
            if (SweptOverlap(part, edge.Curve, 0, default, default)) return true;
            if (!edge.IsDoubleTrack) return false;
            var layout = _stationCity.Rails.TrackLayout(edge);
            float offset = TransportRules.ParallelRailSpacing * (layout.ReverseSide ? -1 : 1);
            return SweptOverlap(part, edge.Curve, offset, layout.StartRight, layout.EndRight);
        }

        // Use the chord between the bogies, including nose and tail overhang on bends.
        // Abutting edges are checked individually. Extend the tangent at either end.
        private static bool SweptOverlap(in BuildingEntity part, CubicBezier3D curve,
            float offset, Vec2 startRight, Vec2 endRight)
        {
            var bounds = part.Footprint.GetBounds().Expand(14f + (CampusCatalog.RoadsideStation(part) ? TailReach : 0));
            float length = curve.Length;
            // The track tool creates level lines frequently. Test their swept strip once,
            // with no fictitious train length beyond a dead end.
            var span = curve.P3 - curve.P0;
            if (span.Y == 0 && (offset == 0 || startRight.Equals(endRight)) &&
                Vec3.DistanceSq(curve.P1, curve.P0 + span * (1f / 3)) < 1e-6f &&
                Vec3.DistanceSq(curve.P2, curve.P0 + span * (2f / 3)) < 1e-6f)
            {
                var middle = curve.Evaluate(.5f);
                var axis = new Vec2(span.X, span.Z).Normalized;
                var strip = new Obb2D(new Vec2(middle.X, middle.Z) + startRight * offset,
                    length * .5f, 1.55f, axis.X, axis.Z);
                return HitsStructure(part, strip, middle.Y + .36f, middle.Y + 4.9f);
            }
            float halfBogie = RailStockCatalog.BogieSpacing(RailStockId.PassengerHardSeat) * .5f;
            float halfCar = RailStockCatalog.Length(RailStockId.PassengerHardSeat) * .5f;
            int count = Math.Max(1, (int)MathF.Ceiling(length * 2));
            for (int i = 0; i <= count; i++)
            {
                float distance = length * (i / (float)count);
                var center = Point(distance);
                if (!bounds.Contains(new Vec2(center.X, center.Z))) continue;
                var a = Point(distance - halfBogie);
                var b = Point(distance + halfBogie);
                var mid = (a + b) * .5f;
                var direction = new Vec2(b.X - a.X, b.Z - a.Z).Normalized;
                float rise = MathF.Abs(b.Y - a.Y) * halfCar / (2 * halfBogie);
                var body = new Obb2D(new Vec2(mid.X, mid.Z), halfCar + .25f, 1.55f, direction.X, direction.Z);
                if (HitsStructure(part, body, mid.Y + .36f - rise, mid.Y + 4.9f + rise)) return true;
            }
            return false;

            Vec3 Point(float distance)
            {
                float t = curve.ParameterAtDistance(distance);
                var p = curve.Evaluate(t);
                var tangent = curve.Tangent(t);
                if (distance < 0) p += tangent * distance;
                if (distance > length) p += tangent * (distance - length);
                if (offset == 0) return p;
                var right = t <= 0 ? startRight : t >= 1 ? endRight : RailNetworkV2.HorizontalTrackRight(tangent);
                return p + new Vec3(right.X, 0, right.Z) * offset;
            }
        }

        // Local extents follow BuildingMeshFactory.Campuses. Platform edges, bridge spans
        // and the station hall are laid out from the actual track and are not annex solids.
        private static bool HitsStructure(BuildingEntity part, Obb2D body, float bottom, float top)
        {
            var lot = part.Footprint;
            float w = part.Width, d = part.Depth;
            bottom -= part.Position.Y;
            top -= part.Position.Y;
            if (CampusCatalog.RoadsideStation(part))
            {
                float half = BuildingRules.RailPlatformLength(part.Model) * .5f;
                // The platform is straight. A bend can miss the hall but sweep a coach
                // through the platform end. Parallel tracks still get the boarding gap.
                return Box(0, 11, 20, 7, 0, 8.8f) || Box(0, 5, half, 1, 0, 4.9f) ||
                    MathF.Abs(Vec2.Cross(body.Axis, lot.Axis)) > .001f && Box(0, -1, half, 5, 0, 4.9f);
            }
            if (CampusCatalog.RoadsideShed(part))
                return Box(0, 0, 8, 6, 0, 7.2f);
            if (top <= .12f || bottom >= 7f) return false;
            switch (part.ExtensionKind)
            {
                case BuildingExtensionKind.FreightPlatformWing:
                    return Box(0, -.20f*d, .435f*w, .24f*d, .12f, 5.42f) ||
                        Box(0, -.20f*d, .435f*w+.30f, .24f*d+.30f, 5.42f, 6.6f) ||
                        Box(0, .04f*d, .41f*w, .3f, .12f, 4.1f) ||
                        Box(-.43f*w, .32f*d, .2f, .2f, .12f, 7f) ||
                        Box(-.39f*w+1.4f, .22f*d+.725f, 2f, 1.31f, .12f, 1.15f) ||
                        Box(.30f*w, .24f*d, 1.38f, .20f*d, .12f, .82f);
                case BuildingExtensionKind.PassengerPlatformWing:
                    return Box(0, -.07f*d, .47f*w, .325f*d, .12f, .72f) ||
                        Box(0, -.07f*d, .455f*w, .24f*d, 3.65f, 4.43f) ||
                        Box(0, -.07f*d, .34f*w+.1f, .21f*d+.1f, .72f, 3.8f);
                case BuildingExtensionKind.ContainerYard:
                    for (int i = -1; i <= 1; i++)
                        if (Box(i*w*.26f, -.08f*d, .11f*w, .30f*d, .1f, i == 0 ? 2.6f : 5.1f)) return true;
                    return false;
                default:
                    return bottom < 5.5f && Geometry2D.Overlaps(body, lot);
            }

            bool Box(float x, float z, float halfX, float halfZ, float low, float high)
            {
                if (top <= low || bottom >= high) return false;
                var center = lot.Center + lot.Axis*x + lot.Axis.PerpLeft*z;
                return Geometry2D.Overlaps(body, new Obb2D(center, halfX, halfZ, lot.Cos, lot.Sin));
            }
        }
    }
}
