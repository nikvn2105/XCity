using System;
using System.Collections.Generic;

namespace XCity
{
    public sealed partial class CitySimulation
    {
        private const int PresetRampSchemaVersion = OutsideTrafficSchemaVersion + 1;
        private const int FreeRampSchemaVersion = PresetRampSchemaVersion + 1;
        private const int MinimumRampRun = 7, MaximumRampRun = 47, MaximumStreetOffset = 14;
        private const int RampTileCost = 355;
        private readonly SortedDictionary<int, HighwayRamp> _presetRamps = new SortedDictionary<int, HighwayRamp>();
        private readonly Dictionary<int, HighwayRamp> _presetRampTiles = new Dictionary<int, HighwayRamp>();
        internal IReadOnlyDictionary<int, HighwayRamp> HighwayRamps => _presetRamps;
        internal event Action<int, int> RampTileChanged;

        internal HighwayRamp PresetRampAt(int x, int z) => IsInBounds(x, z) && _presetRampTiles.Count != 0
            ? _presetRampTiles.GetValueOrDefault(CellIndex(x, z)) : null;

        internal bool IsUnifiedRampHighway(int x, int z, bool elevated) =>
            IsInBounds(x, z) && (elevated ? ElevatedHighwayAt(x, z) : GroundHighwayAt(x, z)) != 0;

        internal RampQuote QuoteUnifiedRampStart(int x, int z, bool elevated, out bool highway)
        {
            highway = IsUnifiedRampHighway(x, z, elevated);
            if (PresetRampAt(x, z) != null || DiamondAt(x, z) != null) return RampQuote.RampBlocked;
            if (highway)
            {
                // The final search can attach just beside this pick if the exact tile
                // lacks room for the taper.
                var status = QuoteFreeRampStart(x, z, elevated, entrance: false);
                return status == RampQuote.Level ? RampQuote.Ready : status;
            }
            return CanSelectFreeRampStreet(x, z) ? RampQuote.Ready : RampQuote.Road;
        }

        internal RampQuote QuoteUnifiedRamp(int startX, int startZ, bool startElevated, int endX, int endZ,
            bool endElevated, out HighwayRamp plan, out int cost)
        {
            plan = null;
            cost = 0;
            var first = QuoteUnifiedRampStart(startX, startZ, startElevated, out bool startsOnHighway);
            if (first != RampQuote.Ready) return first;
            if (PresetRampAt(endX, endZ) != null || DiamondAt(endX, endZ) != null) return RampQuote.RampBlocked;
            if (startsOnHighway == IsUnifiedRampHighway(endX, endZ, endElevated))
                return startsOnHighway ? RampQuote.Road : RampQuote.Highway;

            int hx = startsOnHighway ? startX : endX, hz = startsOnHighway ? startZ : endZ;
            int tx = startsOnHighway ? endX : startX, tz = startsOnHighway ? endZ : startZ;
            bool elevated = startsOnHighway ? startElevated : endElevated;
            bool entrance = !startsOnHighway;
            var status = QuoteAutomaticFreeRamp(hx, hz, elevated, entrance, tx, tz, out plan, out cost, searchElbow: true);
            if (status is RampQuote.Ready or RampQuote.Funds) return status;

            int parent = elevated ? ElevatedHighwayAt(hx, hz) : GroundHighwayAt(hx, hz);
            // Prefer the touched lane. If it cannot connect, visit nearby tiles on
            // the same highway by grid distance, then by tile index.
            for (int radius = 1; radius <= 2; radius++)
            for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
            {
                int x = hx + dx, z = hz + dz;
                if (dx * dx + dz * dz != radius || !IsInBounds(x, z) ||
                    (elevated ? ElevatedHighwayAt(x, z) : GroundHighwayAt(x, z)) != parent)
                    continue;
                RampQuote adjacent = QuoteAutomaticFreeRamp(x, z, elevated, entrance, tx, tz,
                    out var alternate, out int alternateCost, searchElbow: true);
                if (adjacent is not (RampQuote.Ready or RampQuote.Funds)) continue;
                plan = alternate;
                cost = alternateCost;
                return adjacent;
            }
            return status;
        }

        internal RampQuote QuoteUnifiedRampCurve(HighwayRamp automatic, int bend, out HighwayRamp plan, out int cost)
        {
            var saved = automatic.Saved;
            cost = 0;
            plan = null;
            int x = saved.attachment / GridSize, z = saved.attachment % GridSize;
            int tx = saved.road / GridSize, tz = saved.road % GridSize;
            int guide = saved.guidePlusOne - 1;
            if (guide < 0) return RampQuote.Guide;
            var shoulder = automatic.SampleOutward(automatic.TaperLength, out _, out _, out _);
            var end = automatic.SampleOutward(automatic.Length, out _, out _, out _);
            var offset = (end - shoulder).Unit.Right * bend;
            int gx = (int)Math.Floor(guide / GridSize + .5f + offset.X);
            int gz = (int)Math.Floor(guide % GridSize + .5f + offset.Z);
            var quote = QuoteFreeRamp(x, z, saved.elevated, saved.entrance, gx, gz, tx, tz, out plan, out cost);
            if (plan != null && (plan.Heading != automatic.Heading || plan.Parent != automatic.Parent ||
                plan.Saved.forward != saved.forward))
            {
                plan = null;
                cost = 0;
                return RampQuote.Curvature;
            }
            return quote;
        }

        internal bool TryBuildUnifiedRamp(HighwayRamp automatic, int bend)
        {
            return QuoteUnifiedRampCurve(automatic, bend, out var ramp, out int cost) == RampQuote.Ready &&
                BuildQuotedRamp(ramp, cost);
        }

        internal RampQuote QuotePresetRamp(int x, int z, bool elevated, bool entrance, out HighwayRamp plan, out int cost)
        {
            plan = null; cost = 0;
            RampQuote start = QuoteRampStart(x, z, elevated, entrance, out var saved, out var attach);
            if (start != RampQuote.Ready) return start;

            RoadPoint axis = Cardinal(attach.Travel);
            RoadPoint scan = entrance ? axis * -1f : axis;
            RoadPoint across = axis.Right;
            int sx = (int)attach.BranchStart.X, sz = (int)attach.BranchStart.Z;
            RampQuote rejected = RampQuote.Road;
            for (int side = 1; side <= MaximumStreetOffset; side++)
            for (int run = MinimumRampRun; run <= MaximumRampRun; run++)
            {
                int tx = sx + (int)(scan.X * run + across.X * side);
                int tz = sz + (int)(scan.Z * run + across.Z * side);
                if (!IsInBounds(tx, tz)) continue;
                saved.road = CellIndex(tx, tz);
                RampQuote candidate = PlanPresetRamp(saved, attach, out plan);
                if (candidate == RampQuote.Ready)
                {
                    cost = Math.Max(1, plan.Tiles.Count) * RampTileCost;
                    return !IsBankrupt && Money >= cost ? RampQuote.Ready : RampQuote.Funds;
                }
                if (rejected == RampQuote.Road && candidate != RampQuote.Road) rejected = candidate;
            }

            plan = null;
            return rejected;
        }

        internal RampQuote QuoteFreeRampStart(int x, int z, bool elevated, bool entrance) =>
            QuoteRampStart(x, z, elevated, entrance, out _, out _, free: true);

        private RampQuote QuoteRampStart(int x, int z, bool elevated, bool entrance,
            out SavedHighwayRamp saved, out RampAttachment attach, bool free = false)
        {
            saved = default;
            attach = default;
            if (!IsInBounds(x, z)) return RampQuote.Highway;
            int parent = elevated ? ElevatedHighwayAt(x, z) : GroundHighwayAt(x, z);
            if (parent == 0) return RampQuote.Highway;
            if (PresetRampAt(x, z) != null || DiamondAt(x, z) != null)
                return free ? RampQuote.RampBlocked : RampQuote.Obstructed;
            var deck = elevated ? _elevatedHighways[parent] : null;
            var shape = deck?.Geometry ?? _highways[parent];
            var pick = new RoadPoint(x + .5f, z + .5f);
            float position = shape.Arc.ClosestDistance(pick);
            var center = shape.Arc.Sample(position, out var bearing);
            bool forward = RoadPoint.Dot(pick - center, bearing.Right) >= -.05f;
            saved = new SavedHighwayRamp { attachment = CellIndex(x, z), elevated = elevated, entrance = entrance, forward = forward };
            if (!TryRampAttachment(saved, parent, out attach, free)) return RampQuote.Level;

            return RampQuote.Ready;
        }

        private readonly struct RampAttachment
        {
            internal readonly int Parent;
            internal readonly RoadPoint Lane, BranchStart, Bearing, BranchBearing, Travel;
            internal readonly float Height, Distance;

            internal RampAttachment(int parent, RoadPoint lane, RoadPoint branchStart, RoadPoint bearing,
                RoadPoint branchBearing, RoadPoint travel, float height, float distance)
            {
                Parent = parent; Lane = lane; BranchStart = branchStart; Bearing = bearing;
                BranchBearing = branchBearing; Travel = travel; Height = height; Distance = distance;
            }
        }

        private bool TryRampAttachment(SavedHighwayRamp saved, int parent, out RampAttachment attach, bool free = false)
        {
            attach = default;
            var deck = saved.elevated ? _elevatedHighways[parent] : null;
            var shape = deck?.Geometry ?? _highways[parent];
            var point = new RoadPoint(saved.attachment / GridSize + .5f, saved.attachment % GridSize + .5f);
            float location = shape.Arc.ClosestDistance(point);
            float along = deck == null ? location * ElevatedHighway.TileSize :
                ClosestDeckDistance(deck, point, location / shape.Arc.Length);
            float full = deck?.Length ?? shape.Arc.Length * ElevatedHighway.TileSize;
            float other = along + (saved.forward != saved.entrance ? 1f : -1f) *
                DiamondRamp.TaperCells * ElevatedHighway.TileSize;
            if (along < 2f || along > full - 2f || other < 2f || other > full - 2f) return false;
            RoadPoint a = At(along, out var travel, out float y, out float grade);
            RoadPoint b = At(other, out var shoulder, out float y2, out float grade2);
            if (Math.Abs(grade) > .002f || Math.Abs(grade2) > .002f || Math.Abs(y - y2) > .015f ||
                !saved.elevated && (!HighwayGround((int)b.X, (int)b.Z) || !HighwayGround((int)a.X, (int)a.Z))) return false;
            if (!saved.forward) { travel *= -1f; shoulder *= -1f; }
            if (!free && saved.guidePlusOne == 0 && RoadPoint.Dot(travel, Cardinal(travel)) < .975f) return false;
            float outward = saved.entrance ? -1f : 1f;
            attach = new RampAttachment(parent, a + travel.Right * .8f, b + shoulder.Right * HighwayRamp.ShoulderLane,
                travel * outward, shoulder * outward, travel, y, saved.forward ? along : full - along);
            return true;

            RoadPoint At(float distance, out RoadPoint bearing, out float height, out float gradient)
            {
                if (deck != null)
                {
                    height = deck.HeightAtDistance(distance);
                    gradient = deck.GradeAtDistance(distance);
                    return shape.Offset(deck.ParameterAt(distance), 0f, out bearing);
                }
                var p = shape.Arc.Sample(distance / ElevatedHighway.TileSize, out bearing);
                height = WorldTerrain.SurfaceY(p.X * ElevatedHighway.TileSize, p.Z * ElevatedHighway.TileSize, ElevatedHighway.TileSize);
                gradient = 0f;
                return p;
            }
        }

        private static float ClosestDeckDistance(ElevatedHighway deck, RoadPoint point, float estimate)
        {
            // The elevated sampler measures the arc at its own tessellation. Refine in its
            // parameter space so the stored join and the rendered highway use the same point.
            float low = Math.Max(0f, estimate - .10f), high = Math.Min(1f, estimate + .10f);
            for (int i = 0; i < 22; i++)
            {
                float a = (2f * low + high) / 3f, b = (low + 2f * high) / 3f;
                if ((deck.Geometry.Offset(a, 0f, out _) - point).LengthSquared <
                    (deck.Geometry.Offset(b, 0f, out _) - point).LengthSquared) high = b;
                else low = a;
            }
            return deck.DistanceAt((low + high) * .5f);
        }

        private RampQuote PlanPresetRamp(SavedHighwayRamp saved, RampAttachment attach, out HighwayRamp plan)
        {
            plan = null;
            if ((uint)saved.road >= GridSize * GridSize) return RampQuote.Road;
            int x = saved.road / GridSize, z = saved.road % GridSize;
            RoadPoint travel = Cardinal(attach.Travel);
            var direction = RoadCatalog.Direction((int)travel.X, (int)travel.Z);
            int heading = direction == RoadConnections.West ? 0 : direction == RoadConnections.East ? 1 :
                direction == RoadConnections.South ? 2 : 3;
            var parallel = direction | RoadGraph.Opposite(direction);
            CityCell cell = _cells[x, z];
            if (!IsPresetSurfaceStreet(x, z) || (Roads.SurfaceConnections(x, z) & parallel) != parallel) return RampQuote.Road;
            if ((Roads.GetVehicleExits(x, z) & direction) == 0 || !Roads.HasVehicleApproach(x, z, heading))
                return RampQuote.Direction;
            if (Roads.GetAvenueMedian(x, z) != RoadConnections.None) return RampQuote.Road;

            RoadPoint outward = saved.entrance ? travel * -1f : travel;
            RoadPoint finish = new RoadPoint(x + .5f, z + .5f) + travel.Right * HighwayRamp.StreetLane;
            RoadPoint diff = finish - attach.BranchStart;
            float run = RoadPoint.Dot(diff, outward);
            if (run < MinimumRampRun - .8f || run > MaximumRampRun + 2f ||
                RoadPoint.Dot(diff, travel.Right) < 1f || RoadPoint.Dot(diff, travel.Right) > MaximumStreetOffset + 1f)
                return RampQuote.Length;
            var taper = HighwayRamp.Curve(attach.Lane, attach.Bearing, attach.BranchStart, attach.BranchBearing, 1.14f);
            var route = HighwayRamp.Curve(attach.BranchStart, attach.BranchBearing, finish, outward, run / 3f);
            if (!HighwayRamp.HasGentleCurve(taper) || !HighwayRamp.HasGentleCurve(route)) return RampQuote.Length;
            float streetHeight = WorldTerrain.SurfaceY(x, z);
            if (saved.elevated && streetHeight > attach.Height + .01f) return RampQuote.Level;
            var ramp = new HighwayRamp(saved, attach.Parent, heading, attach.Distance, taper, route,
                attach.Height, streetHeight);
            if (!ramp.FitsGrade) return RampQuote.Length;
            RampQuote quote = ValidateRamp(ramp, x, z, travel, parallel);
            if (quote == RampQuote.Ready) plan = ramp;
            return quote;
        }

        internal RampQuote QuoteFreeRamp(int x, int z, bool elevated, bool entrance, int gx, int gz, int tx, int tz,
            out HighwayRamp plan, out int cost)
        {
            plan = null;
            cost = 0;
            RampQuote start = QuoteRampStart(x, z, elevated, entrance, out var saved, out var attachment, free: true);
            if (start != RampQuote.Ready) return start;
            if (!IsInBounds(gx, gz)) return RampQuote.Guide;
            if (!IsInBounds(tx, tz)) return RampQuote.Road;
            saved.guidePlusOne = CellIndex(gx, gz) + 1;
            saved.road = CellIndex(tx, tz);
            var quote = PlanFreeRamp(saved, attachment, out plan);
            if (quote != RampQuote.Ready) return quote;
            cost = Math.Max(1, plan.Tiles.Count) * RampTileCost;
            return !IsBankrupt && Money >= cost ? RampQuote.Ready : RampQuote.Funds;
        }

        internal RampQuote QuoteAutomaticFreeRamp(int x, int z, bool elevated, bool entrance, int tx, int tz,
            out HighwayRamp plan, out int cost, bool searchElbow = false)
        {
            plan = null;
            cost = 0;
            RampQuote start = QuoteRampStart(x, z, elevated, entrance, out var saved, out var attach, free: true);
            if (start != RampQuote.Ready) return start;
            if (!CanSelectFreeRampStreet(tx, tz)) return RampQuote.Road;

            var target = new RoadPoint(tx + .5f, tz + .5f);
            var toward = target - attach.BranchStart;
            float range = toward.Length;
            if (range < 2f) return RampQuote.Length;
            if (range > MaximumRampRun + MaximumStreetOffset) return RampQuote.TooFar;
            if (RoadPoint.Dot(toward, attach.Travel.Right) < .75f) return RampQuote.Side;
            if (RoadPoint.Dot(toward, attach.BranchBearing) <= 0f) return RampQuote.Side;
            if (saved.elevated && WorldTerrain.SurfaceY(tx, tz) > attach.Height + .01f)
                return RampQuote.TargetHeight;

            saved.road = CellIndex(tx, tz);
            var side = toward.Unit.Right;
            RoadConnections axis = Math.Abs(attach.Travel.X) >= Math.Abs(attach.Travel.Z) ? BridgeAlongX : BridgeAlongZ;
            bool elbow = searchElbow && (Roads.SurfaceConnections(tx, tz) & ~axis) != 0;
            ReadOnlySpan<float> alongFractions = elbow
                ? stackalloc float[] { .70f, .80f, .88f, .94f, .97f, .62f, .52f, .42f }
                : stackalloc float[] { .42f, .52f, .34f, .62f, .26f, .72f };
            ReadOnlySpan<float> offsets = elbow
                ? stackalloc float[] { 0f, -1.7f, 1.7f, -3.4f, 3.4f, -5.1f, 5.1f, -6.8f, 6.8f }
                : stackalloc float[] { 0f, -.85f, .85f, -1.7f, 1.7f, -2.6f, 2.6f };
            Span<int> tried = stackalloc int[alongFractions.Length * offsets.Length];
            int count = 0;
            RampQuote failure = RampQuote.Length;
            foreach (float along in alongFractions)
            foreach (float offset in offsets)
            {
                var point = attach.BranchStart + toward * along + side * offset;
                int gx = (int)Math.Floor(point.X), gz = (int)Math.Floor(point.Z);
                if (!IsInBounds(gx, gz)) continue;
                int key = CellIndex(gx, gz) + 1;
                if (tried.Slice(0, count).IndexOf(key) >= 0) continue;
                tried[count++] = key;
                saved.guidePlusOne = key;
                var quote = PlanFreeRamp(saved, attach, out var candidate);
                int price = 0;
                if (quote == RampQuote.Ready)
                {
                    price = Math.Max(1, candidate.Tiles.Count) * RampTileCost;
                    if (!IsBankrupt && Money >= price)
                    {
                        plan = candidate;
                        cost = price;
                        return RampQuote.Ready;
                    }
                    quote = RampQuote.Funds;
                }
                if (FreeRampFailurePriority(quote) <= FreeRampFailurePriority(failure)) continue;
                plan = candidate;
                cost = price;
                failure = quote;
            }
            return failure;
        }

        private static int FreeRampFailurePriority(RampQuote quote) => quote switch
        {
            RampQuote.Funds => 7,
            RampQuote.RampBlocked or RampQuote.RoadBlocked or RampQuote.BuildingBlocked or RampQuote.TerrainBlocked or
                RampQuote.Obstructed or RampQuote.Supports => 6,
            RampQuote.Grade => 5,
            RampQuote.Curvature => 4,
            RampQuote.Direction => 3,
            RampQuote.Road => 2,
            RampQuote.Length => 1,
            _ => 0
        };

        private RampQuote PlanFreeRamp(SavedHighwayRamp saved, RampAttachment attach, out HighwayRamp plan)
        {
            plan = null;
            if ((uint)saved.road >= GridSize * GridSize) return RampQuote.Road;
            int guideIndex = saved.guidePlusOne - 1;
            if ((uint)guideIndex >= GridSize * GridSize) return RampQuote.Guide;
            var guide = new RoadPoint(guideIndex / GridSize + .5f, guideIndex % GridSize + .5f);
            int x = saved.road / GridSize, z = saved.road % GridSize;
            if (!IsPresetSurfaceStreet(x, z) || Roads.GetAvenueMedian(x, z) != RoadConnections.None) return RampQuote.Road;

            RoadPoint center = new RoadPoint(x + .5f, z + .5f);
            RoadPoint highway = Cardinal(attach.Travel);
            var links = Roads.SurfaceConnections(x, z);
            bool terminal = SingleRampStreetLink(links);
            RoadPoint travel;
            if (terminal)
            {
                var (dx, dz) = RoadGraph.Offset(links);
                int sign = saved.entrance ? -1 : 1;
                travel = new RoadPoint(dx * sign, dz * sign);
            }
            else
            {
                var highwayDirection = RoadCatalog.Direction((int)highway.X, (int)highway.Z);
                var axis = highwayDirection | RoadGraph.Opposite(highwayDirection);
                travel = highway;
                if ((links & axis) != axis)
                {
                    var cross = highway.Right;
                    float along = RoadPoint.Dot(center - guide, cross);
                    if (Math.Abs(along) < .1f) return RampQuote.Guide;
                    travel = cross * Math.Sign(saved.entrance ? -along : along);
                }
            }
            var facing = RoadCatalog.Direction((int)travel.X, (int)travel.Z);
            int heading = facing == RoadConnections.West ? 0 : facing == RoadConnections.East ? 1 :
                facing == RoadConnections.South ? 2 : 3;
            var parallel = facing | RoadGraph.Opposite(facing);
            if (!terminal && (links & parallel) != parallel) return RampQuote.Road;

            float streetHeight = WorldTerrain.SurfaceY(x, z);
            if (saved.elevated && streetHeight > attach.Height + .01f) return RampQuote.Level;
            RoadPoint outward = saved.entrance ? travel * -1f : travel;
            RoadPoint finish = center + travel.Right * HighwayRamp.StreetLane;
            RoadPoint from = guide - attach.BranchStart, to = finish - guide;
            if (from.Length < 1f || to.Length < 1f || from.Length + to.Length > MaximumRampRun + MaximumStreetOffset)
                return RampQuote.Length;
            if (RoadPoint.Dot(from, attach.BranchBearing) <= 0f || RoadPoint.Dot(to, outward) <= 0f ||
                RoadPoint.Dot(from, attach.Travel.Right) <= .10f ||
                RoadPoint.Dot(finish - attach.BranchStart, attach.Travel.Right) < .75f)
                return RampQuote.Guide;

            var taper = HighwayRamp.Curve(attach.Lane, attach.Bearing, attach.BranchStart, attach.BranchBearing, 1.14f);
            RoadPoint middle = (from.Unit + to.Unit).Unit;
            var start = HighwayRamp.Curve(attach.BranchStart, attach.BranchBearing, guide, middle, from.Length / 3f);
            var tail = HighwayRamp.Curve(guide, middle, finish, outward, to.Length / 3f);
            plan = new HighwayRamp(saved, attach.Parent, heading, attach.Distance, taper, start,
                attach.Height, streetHeight, tail);
            if ((!terminal || !saved.entrance) && (Roads.GetVehicleExits(x, z) & facing) == 0)
                return RampQuote.Direction;
            if ((!terminal || saved.entrance) && !Roads.HasVehicleApproach(x, z, heading))
                return RampQuote.Direction;

            bool taperFits = HighwayRamp.HasGentleCurve(taper), firstFits = HighwayRamp.HasGentleCurve(start),
                tailFits = HighwayRamp.HasGentleCurve(tail);
            if (!taperFits || !firstFits || !tailFits)
            {
                float split = plan.TaperLength + start.Length * ElevatedHighway.TileSize;
                plan.BadCurveStart = !taperFits ? 0f : !firstFits ? plan.TaperLength : split;
                plan.BadCurveEnd = !tailFits ? plan.Length : !firstFits ? split : plan.TaperLength;
                return RampQuote.Curvature;
            }
            if (!plan.FitsGrade) return RampQuote.Grade;
            return ValidateRamp(plan, x, z, travel, parallel, terminal);
        }

        private RampQuote ValidateRamp(HighwayRamp ramp, int x, int z, RoadPoint travel, RoadConnections parallel, bool terminal = false)
        {
            var saved = ramp.Saved;
            bool free = saved.guidePlusOne != 0;
            if (!CollectRampTiles(ramp)) return free ? RampQuote.TerrainBlocked : RampQuote.Obstructed;

            foreach (var (key, slice) in ramp.Tiles)
            {
                int tx = key / GridSize, tz = key % GridSize;
                float first = ramp.Length * slice.First / ramp.Steps, last = ramp.Length * (slice.Last + 1) / ramp.Steps;
                float lower = Math.Min(ramp.Height(first), ramp.Height(last));
                float clearance = lower - ElevatedHighway.DeckThickness - WorldTerrain.GetSurface(tx, tz).MaxY;
                bool ownHighway = saved.elevated ? ElevatedHighwayAt(tx, tz) == ramp.Parent :
                    GroundHighwayAt(tx, tz) == ramp.Parent;
                if (_presetRampTiles.ContainsKey(key) || DiamondAt(tx, tz) != null)
                    return Block(free ? RampQuote.RampBlocked : RampQuote.Obstructed, slice);
                if (_cells[tx, tz].OverpassAxis != RoadConnections.None || _cells[tx, tz].AvenueOverpassStep != 0 ||
                    ElevatedHighwayAt(tx, tz) != 0 && !ownHighway)
                    return Block(free ? RampQuote.RoadBlocked : RampQuote.Obstructed, slice);
                if (ownHighway && last <= ramp.FlatStart + .9f) continue;

                CityCell tile = _cells[tx, tz];
                if (GroundHighwayAt(tx, tz) != 0 || ElevatedHighwayAt(tx, tz) != 0)
                    return Block(free ? RampQuote.RoadBlocked : RampQuote.Obstructed, slice);
                if (!WorldTerrain.IsLand(tx, tz))
                {
                    if (lower < .6f) return Block(free ? RampQuote.TerrainBlocked : RampQuote.Obstructed, slice);
                    continue;
                }

                if (tile.Type == CellType.Road && IsPresetSurfaceStreet(tx, tz) &&
                    RoadPoint.Dot(new RoadPoint(tx - x, tz - z), travel.Right) == 0f &&
                    (terminal && tx == x && tz == z || (Roads.SurfaceConnections(tx, tz) & parallel) == parallel) &&
                    first >= ramp.FlatEnd - .35f) continue;

                bool throughRail = ThroughStationTrack(tx, tz) != RoadConnections.None;
                if (tile.Type == CellType.Empty && !throughRail)
                {
                    if (clearance < -ElevatedHighway.DeckThickness - .06f)
                        return Block(free ? RampQuote.TerrainBlocked : RampQuote.Obstructed, slice);
                    continue;
                }
                int owner = tile.IsBuildingPart ? BuildingAnchorIndex(tx, tz) : key;
                float structure = _cells[owner / GridSize, owner % GridSize].Height;
                float required = Math.Max(structure > 0f ? structure + .35f : 0f,
                    ClearanceNeeded(throughRail ? CellType.Rail : tile.Type));
                if (tile.IsBridge || tile.Type is CellType.PortYard or CellType.RailYard || clearance < required)
                {
                    if (!free) return RampQuote.Obstructed;
                    return Block(throughRail || tile.IsBridge || tile.Type is CellType.Road or CellType.Rail
                        ? RampQuote.RoadBlocked : RampQuote.BuildingBlocked, slice);
                }
            }
            if (!SupportPresetRamp(ramp)) return RampQuote.Supports;
            return RampQuote.Ready;

            RampQuote Block(RampQuote reason, (int First, int Last) slice)
            {
                ramp.BlockedStart = slice.First;
                ramp.BlockedEnd = slice.Last;
                return reason;
            }
        }

        internal bool CanSelectFreeRampStreet(int x, int z)
        {
            if (!IsInBounds(x, z) || !IsPresetSurfaceStreet(x, z) || Roads.GetAvenueMedian(x, z) != RoadConnections.None)
                return false;
            var links = Roads.SurfaceConnections(x, z);
            return SingleRampStreetLink(links) || (links & BridgeAlongX) == BridgeAlongX ||
                (links & BridgeAlongZ) == BridgeAlongZ;
        }

        private static bool SingleRampStreetLink(RoadConnections links) =>
            links is RoadConnections.West or RoadConnections.East or RoadConnections.South or RoadConnections.North;

        private bool IsPresetSurfaceStreet(int x, int z)
        {
            CityCell c = _cells[x, z];
            return c.Type == CellType.Road && c.RoadType is RoadType.Street or RoadType.OneWay or RoadType.Boulevard &&
                !c.IsBridge && c.OverpassAxis == RoadConnections.None && c.AvenueOverpassStep == 0 &&
                SegmentAt(x, z) == 0 && HighwayGround(x, z);
        }

        private static RoadPoint Cardinal(RoadPoint p) => Math.Abs(p.X) >= Math.Abs(p.Z)
            ? new RoadPoint(Math.Sign(p.X), 0f) : new RoadPoint(0f, Math.Sign(p.Z));

        private static bool CollectRampTiles(HighwayRamp ramp)
        {
            Span<RoadPoint> quad = stackalloc RoadPoint[4];
            Span<RoadPoint> clip = stackalloc RoadPoint[8];
            for (int step = 0; step < ramp.Steps; step++)
            {
                ramp.Quad(step, HighwayRamp.HalfWidth, 0f, quad);
                float x0 = quad[0].X, x1 = x0, z0 = quad[0].Z, z1 = z0;
                for (int i = 1; i < 4; i++)
                {
                    x0 = Math.Min(x0, quad[i].X); x1 = Math.Max(x1, quad[i].X);
                    z0 = Math.Min(z0, quad[i].Z); z1 = Math.Max(z1, quad[i].Z);
                }
                for (int x = (int)Math.Floor(x0); x <= (int)Math.Floor(x1); x++)
                for (int z = (int)Math.Floor(z0); z <= (int)Math.Floor(z1); z++)
                {
                    if (HighwayGeometry.ClipToTile(quad, x, z, clip) < 3) continue;
                    if (!IsInBounds(x, z)) return false;
                    ramp.MinX = Math.Min(ramp.MinX, x); ramp.MinZ = Math.Min(ramp.MinZ, z);
                    ramp.MaxX = Math.Max(ramp.MaxX, x); ramp.MaxZ = Math.Max(ramp.MaxZ, z);
                    int key = CellIndex(x, z);
                    ramp.Tiles[key] = ramp.Tiles.TryGetValue(key, out var prior) ? (prior.First, step) : (step, step);
                }
            }
            return true;
        }

        private bool SupportPresetRamp(HighwayRamp ramp)
        {
            float last = ramp.TaperLength;
            for (float s = ramp.TaperLength; s < ramp.Length; s += 1f)
            {
                var point = ramp.SampleOutward(s, out _, out float y, out _);
                if (y - WorldTerrain.SurfaceY((int)point.X, (int)point.Z) < .70f)
                {
                    last = s;
                    continue;
                }
                if (s - last < ElevatedHighway.MaxPierSpacing - 1f) continue;
                bool placed = false;
                for (float site = s; site >= last + 1f && !placed; site -= 1f)
                {
                    var p = ramp.SampleOutward(site, out _, out float top, out _);
                    int x = (int)p.X, z = (int)p.Z, key = CellIndex(x, z);
                    if (_cells[x, z].Type != CellType.Empty || ElevatedHighwayAt(x, z) != 0 ||
                        ThroughStationTrack(x, z) != RoadConnections.None || ramp.Piers.ContainsKey(key) ||
                        top - WorldTerrain.SurfaceY(x, z) < .8f) continue;
                    ramp.Piers.Add(key, site);
                    last = site;
                    placed = true;
                }
                if (!placed) return false;
            }
            return true;
        }
        internal bool TryBuildPresetRamp(int x, int z, bool elevated, bool entrance)
        {
            if (QuotePresetRamp(x, z, elevated, entrance, out var ramp, out int cost) != RampQuote.Ready) return false;
            return BuildQuotedRamp(ramp, cost);
        }

        internal bool TryBuildFreeRamp(int x, int z, bool elevated, bool entrance, int gx, int gz, int tx, int tz)
        {
            if (QuoteFreeRamp(x, z, elevated, entrance, gx, gz, tx, tz, out var ramp, out int cost) != RampQuote.Ready)
                return false;
            return BuildQuotedRamp(ramp, cost);
        }

        internal bool TryBuildAutomaticFreeRamp(int x, int z, bool elevated, bool entrance, int tx, int tz)
        {
            if (QuoteAutomaticFreeRamp(x, z, elevated, entrance, tx, tz, out var ramp, out int cost) != RampQuote.Ready)
                return false;
            return BuildQuotedRamp(ramp, cost);
        }

        private bool BuildQuotedRamp(HighwayRamp ramp, int cost)
        {
            SetPresetRamp(ramp, true);
            Money -= cost;
            PushUndo(new List<(int, int, CityCell)>(), cost);
            _undoSteps[_undoSteps.Count - 1].PresetRampAdded = ramp;
            return true;
        }

        internal bool TryRemovePresetRamp(int x, int z)
        {
            var ramp = PresetRampAt(x, z);
            if (ramp == null || IsBankrupt) return false;
            int cost = AffordableDemolition(ramp.Tiles.Count);
            SetPresetRamp(ramp, false);
            Money -= cost;
            PushUndo(new List<(int, int, CityCell)>(), cost);
            _undoSteps[_undoSteps.Count - 1].PresetRampRemoved = ramp;
            return true;
        }

        private void SetPresetRamp(HighwayRamp ramp, bool present)
        {
            if (present) _presetRamps.Add(ramp.Saved.attachment, ramp);
            else _presetRamps.Remove(ramp.Saved.attachment);
            foreach (int key in ramp.Tiles.Keys)
            {
                if (present) _presetRampTiles.Add(key, ramp);
                else _presetRampTiles.Remove(key);
                RampTileChanged?.Invoke(key / GridSize, key % GridSize);
            }
            HighwayNetworkVersion++;
        }

        private bool HighwayHasPresetRamp(int parent, bool elevated)
        {
            foreach (var ramp in _presetRamps.Values)
                if (ramp.Parent == parent && ramp.Saved.elevated == elevated) return true;
            return false;
        }

        private void WritePresetRamps(CitySnapshot snapshot)
        {
            if (_presetRamps.Count == 0) return;
            snapshot.highwayRamps = new SavedHighwayRamp[_presetRamps.Count];
            int index = 0;
            foreach (var ramp in _presetRamps.Values) snapshot.highwayRamps[index++] = ramp.Saved;
        }

        private bool RestorePresetRamps(CitySnapshot snapshot)
        {
            if (snapshot.schemaVersion < PresetRampSchemaVersion || snapshot.highwayRamps == null) return true;
            foreach (var saved in snapshot.highwayRamps)
            {
                if ((uint)saved.attachment >= GridSize * GridSize || _presetRamps.ContainsKey(saved.attachment)) return false;
                int x = saved.attachment / GridSize, z = saved.attachment % GridSize;
                int parent = saved.elevated ? ElevatedHighwayAt(x, z) : GroundHighwayAt(x, z);
                if (saved.guidePlusOne != 0 && snapshot.schemaVersion < FreeRampSchemaVersion) return false;
                if (parent == 0 || !TryRampAttachment(saved, parent, out var attach)) return false;
                RampQuote quote = saved.guidePlusOne == 0
                    ? PlanPresetRamp(saved, attach, out var ramp) : PlanFreeRamp(saved, attach, out ramp);
                if (quote != RampQuote.Ready) return false;
                SetPresetRamp(ramp, true);
            }
            return true;
        }

        internal bool TryFindPresetRampRoute(HighwayRamp ramp, RoadPoint highwayEndpoint, List<HighwayLeg> route)
        {
            route.Clear();
            if (!_presetRamps.TryGetValue(ramp.Saved.attachment, out var installed) || installed != ramp) return false;
            var saved = ramp.Saved;
            ElevatedHighway deck = saved.elevated ? _elevatedHighways[ramp.Parent] : null;
            var geometry = deck?.Geometry ?? _highways[ramp.Parent];
            return TrySpliceHighwayRamp(geometry, saved.entrance, saved.forward, ramp.HighwayDistance, highwayEndpoint,
                new HighwayLeg(ramp), route);
        }
    }
}
