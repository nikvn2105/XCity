using System;
using System.Collections.Generic;
using static XCity.V2.RoadIntersectionMath;

namespace XCity.V2
{
    public struct RoadBuildRequest
    {
        public CubicBezier3D Curve;
        public RoadKind Kind;
        public float ElevationOffset;
        public EntityId StartNode, EndNode, StartSplitEdge, EndSplitEdge;
        public int? Budget;
        public SpatialHash2D Obstacles;
        public byte LaneFlags;
        public RoadBridgeStyle BridgeStyle;
        internal bool DetachedAccess;
        // Return true for an obstruction, including a bridge support at this height.
        public Func<Vec3, float, bool> IsBlocked;
    }

    internal enum BridgeStyleFit : byte { Fits, NoCrossing, ShortSpan, LongSpan, TightCurve, TowerInChannel }

    public enum RoadBuildFailure : byte
    {
        None, OutOfBounds, TooShort, TurnTooSharp, SlopeTooSteep,
        AngleTooSharp, InsufficientClearance, ObstacleBlocked, InsufficientFunds, InvalidUpgrade, InvalidTarget,
        RampWrongDirection, RampNeedsOneHighway, RampNeedsHighwayBody,
        RoundaboutBusStop, RoundaboutMedianOpening, RoundaboutElevation, RoundaboutProtectedJunction,
        BridgeStyleDoesNotFit, BridgeNavigationClearance, BridgeNeedsLanding, BridgeSpanIncomplete, BridgeTowerInChannel,
        RoadFootprintOverlap
    }

    public sealed class RoadBuildPlan
    {
        public bool IsValid => Failure == RoadBuildFailure.None;
        public RoadBuildFailure Failure { get; internal set; }
        public RoadElevationMode Elevation { get; internal set; }
        public int EstimatedCost { get; internal set; }
        public int GradingCost { get; internal set; }
        public float BridgeLength { get; internal set; }
        public float BridgeClearance { get; internal set; } = float.PositiveInfinity;
        public RoadBridgeStyle BridgeStyle { get; internal set; }
        public float BridgeDeckTarget { get; internal set; } = float.NegativeInfinity;
        public bool BridgeGradeAdjusted { get; internal set; }
        public float BridgeStartAdjustment { get; internal set; }
        public float BridgeEndAdjustment { get; internal set; }
        public bool StartCreatesMapGate { get; internal set; }
        public bool EndCreatesMapGate { get; internal set; }
        public bool CreatesMapGate => StartCreatesMapGate || EndCreatesMapGate;
        internal float MeasuredLength
        {
            get
            {
                if (!IsValid || Pieces.Count == 0) return Request.Curve.Length;
                float length = 0;
                foreach (var piece in Pieces) length += piece.Length;
                return length;
            }
        }
        public float MinimumGradeLength { get; internal set; }
        internal readonly List<(EntityId Edge, float T, int Joint)> Cuts = new List<(EntityId, float, int)>();
        internal readonly List<(float T, Vec3 Point, EntityId Node)> Joints = new List<(float, Vec3, EntityId)>();
        internal readonly List<CubicBezier3D> Pieces = new List<CubicBezier3D>();
        internal readonly List<RoadElevationMode> PieceElevations = new List<RoadElevationMode>();
        internal readonly List<RoadBridgeDesign> PieceBridges = new List<RoadBridgeDesign>();
        public IReadOnlyList<(EntityId Edge, float T, int Joint)> SplitEdges { get; }
        public IReadOnlyList<CubicBezier3D> NewEdges { get; }
        public IReadOnlyList<RoadElevationMode> NewEdgeElevations { get; }

        internal bool TryGetDetachedEdge(out RoadEdge edge)
        {
            edge = default;
            if (!IsValid || !Request.DetachedAccess || Pieces.Count != 1) return false;
            edge = new RoadEdge
            {
                Curve = Pieces[0], Elevation = PieceElevations[0], Kind = BuiltKind,
                LaneFlags = LaneFlags, EditFlags = BuiltEditFlags
            };
            return true;
        }

        internal RoadBuildPlan()
        {
            SplitEdges = Cuts.AsReadOnly();
            NewEdges = Pieces.AsReadOnly();
            NewEdgeElevations = PieceElevations.AsReadOnly();
        }
        internal RoadNetworkV2 Owner;
        internal ContinuousHeightmap Terrain;
        internal int Version;
        internal RoadBuildRequest Request;
        internal RoadKind BuiltKind;
        internal RoadEditFlags BuiltEditFlags;
        internal byte LaneFlags;
        internal bool? HighwayExit;
        internal List<Vec3[]> GradingRuns;
        // A deck piece (elevated/bridge) is chosen from a single sample of the span, so the same span can
        // still pass through a hill elsewhere: these runs only cut terrain down below the deck, never fill.
        internal List<Vec3[]> DeckCutRuns;
        internal RoadEdge RampHighway, RampOtherHighway;
        internal bool HasGrading => GradingRuns != null || DeckCutRuns != null;
    }

    public sealed class RoadBuildUndoRecord
    {
        private readonly RoadNetworkV2 _network;
        private readonly object _command;
        internal RoadBuildUndoRecord(RoadNetworkV2 network) { _network = network; _command = network.ActiveCommand; }
        internal EntityId FirstNewEdge { get; set; }
        public bool Undo() => _network.UndoCommand(_command);
        public bool Redo() => _network.RedoCommand(_command);
    }

    public sealed class ParallelRoadBuildPlan
    {
        public bool IsValid => Failure == RoadBuildFailure.None && Primary != null && Secondary != null &&
            Primary.IsValid && Secondary.IsValid;
        public RoadBuildFailure Failure { get; internal set; }
        public RoadBuildPlan Primary { get; internal set; }
        public RoadBuildPlan Secondary { get; internal set; }
        public float Spacing { get; internal set; }
        public bool OppositeDirection { get; internal set; }
        public int EstimatedCost => (Primary?.EstimatedCost ?? 0) + (Secondary?.EstimatedCost ?? 0);
        public int GradingCost => (Primary?.GradingCost ?? 0) + (Secondary?.GradingCost ?? 0);
        internal RoadNetworkV2 Owner;
        internal ContinuousHeightmap Terrain;
        internal int Version;
        internal RoadBuildRequest Request;
    }

    public static class RoadBuilderV2
    {
        private const float EndTolerance = .000001f;
        public const float NavigationClearance = 5.5f;
        internal const float BridgeDeckThickness = .32f;
        internal const float DeckCutClearance = .5f;
        internal const float ConcreteDeckThickness = .68f;
        public static bool QuoteRoad(RoadNetworkV2 network, ContinuousHeightmap terrain, in RoadBuildRequest req, out RoadBuildPlan plan)
        {
            plan = new RoadBuildPlan { Owner = network, Terrain = terrain, Version = network.Version, Request = req };
            plan.Failure = Prepare(plan);
            if (req.DetachedAccess && plan.IsValid &&
                (plan.BuiltKind != RoadKind.Street || plan.Pieces.Count != 1 || plan.Cuts.Count != 0 ||
                 plan.Joints.Count != 2 || plan.Joints[0].Node.IsValid || plan.Joints[1].Node.IsValid ||
                 plan.PieceElevations[0] != RoadElevationMode.Ground))
                plan.Failure = RoadBuildFailure.InvalidTarget;
            if (plan.IsValid && (req.DetachedAccess || ExtendsDetachedAccess(plan)))
                plan.BuiltEditFlags = RoadEditFlags.DetachedAccess;
            return plan.IsValid;
        }

        private static bool ExtendsDetachedAccess(RoadBuildPlan plan)
        {
            bool hasDetached = false;
            foreach (var cut in plan.Cuts)
                if (plan.Owner.TryGetEdge(cut.Edge, out var edge) && edge.Kind != RoadKind.Pedestrian)
                {
                    if ((edge.EditFlags & RoadEditFlags.DetachedAccess) == 0) return false;
                    hasDetached = true;
                }

            foreach (var joint in plan.Joints)
            {
                if (!joint.Node.IsValid) continue;
                var connected = plan.Owner.ConnectedEdges(joint.Node);
                for (int i = 0; i < connected.Count; i++)
                    if (plan.Owner.TryGetEdge(connected[i], out var edge) && edge.Kind != RoadKind.Pedestrian)
                    {
                        if ((edge.EditFlags & RoadEditFlags.DetachedAccess) == 0) return false;
                        hasDetached = true;
                    }
            }
            return hasDetached;
        }

        internal static float ConnectionAngle(Vec2 newOutward, Vec2 existingTangent, bool onEdge)
        {
            float dot = Math.Clamp(Vec2.Dot(newOutward.Normalized, existingTangent.Normalized), -1f, 1f);
            return MathF.Acos(onEdge ? MathF.Abs(dot) : -dot) * (180f / MathF.PI);
        }

        internal static Vec2 PointAtLockedLength(ContinuousHeightmap terrain, Vec3 start, Vec2 target, float lift, float length)
        {
            var origin = new Vec2(start.X, start.Z);
            var direction = (target - origin).Normalized;
            float low = 0, high = length;
            for (int i = 0; i < 18; i++)
            {
                float run = (low + high) * .5f;
                var point = origin + direction * run;
                float rise = terrain.SampleHeight(point.X, point.Z) + lift - start.Y;
                if (run * run + rise * rise > length * length) high = run;
                else low = run;
            }
            return origin + direction * low;
        }

        private static RoadBuildFailure Shape(CubicBezier3D c, RoadProfile profile)
        {
            if (!float.IsFinite(c.Length) || c.Length < 1f) return RoadBuildFailure.TooShort;
            if (c.MinHorizontalRadius() < profile.MinTurnRadius) return RoadBuildFailure.TurnTooSharp;
            if (c.MaxGrade() > profile.MaxGrade + 1e-6f) return RoadBuildFailure.SlopeTooSteep;
            return RoadBuildFailure.None;
        }

        private static RoadBuildFailure Prepare(RoadBuildPlan plan)
        {
            var req = plan.Request; var network = plan.Owner; var terrain = plan.Terrain;
            if ((byte)req.Kind > (byte)RoadKind.HighwayRamp || !float.IsFinite(req.ElevationOffset) ||
                (byte)req.BridgeStyle > (byte)RoadBridgeStyle.TwinTowerCableStayed ||
                !float.IsFinite(req.Curve.Length)) return RoadBuildFailure.InvalidTarget;
            var buffer = new List<EntityId>();
            plan.BuiltKind = req.Kind;
            plan.LaneFlags = req.LaneFlags;
            RoadEdge startHighway = default, endHighway = default;
            float startT = 0, endT = 0;
            bool exit = req.Kind == RoadKind.OneWay && FindHighway(true, out startHighway, out startT);
            bool entrance = req.Kind == RoadKind.OneWay && FindHighway(false, out endHighway, out endT);
            if (exit && entrance) return RoadBuildFailure.RampNeedsOneHighway;
            bool ramp = exit || entrance;
            var highway = exit ? startHighway : endHighway;
            float highwayT = exit ? startT : endT;
            RoadEdge otherHighway = default;
            var anchorNode = exit ? req.StartNode : req.EndNode;
            if (ramp)
            {
                plan.BuiltKind = RoadKind.HighwayRamp;
                plan.LaneFlags = (byte)((plan.LaneFlags & ~RoadProfile.CustomProfileMask) | RoadNetworkV2.HighwayTaperFlag);
                plan.HighwayExit = exit;
                if (anchorNode.IsValid)
                {
                    network.GetConnectedEdges(anchorNode, buffer);
                    if (buffer.Count != 2) return RoadBuildFailure.RampNeedsHighwayBody;
                    foreach (var id in buffer)
                        if (id != highway.Id) network.TryGetEdge(id, out otherHighway);
                    if (otherHighway.Kind != RoadKind.Highway) return RoadBuildFailure.RampNeedsHighwayBody;
                    var mainTangent = XZ(highway.Curve.Tangent(highwayT)).Normalized * (highwayT == 0 ? 1 : -1);
                    bool otherStarts = otherHighway.StartNode == anchorNode;
                    var otherTangent = XZ(otherHighway.Curve.Tangent(otherStarts ? 0 : 1)).Normalized * (otherStarts ? 1 : -1);
                    if (Vec2.Dot(mainTangent, otherTangent) > -.9999f) return RoadBuildFailure.RampNeedsHighwayBody;
                }
            }
            plan.RampHighway = highway;
            plan.RampOtherHighway = otherHighway;
            var profile = RoadProfile.Get(plan.BuiltKind, plan.LaneFlags);
            bool anchoredStart = req.StartNode.IsValid || req.StartSplitEdge.IsValid;
            bool anchoredEnd = req.EndNode.IsValid || req.EndSplitEdge.IsValid;
            bool deckStart = !ramp && IsDeckStart();
            var original = req.Curve;
            bool aboveGround = deckStart && (terrain == null ||
                original.P0.Y - terrain.SampleHeight(original.P0.X, original.P0.Z) > 1);
            var lift = new Vec3(0, req.ElevationOffset, 0);
            CubicBezier3D c;
            CubicBezier3D[] rampPieces = null;
            if (ramp)
            {
                var free = (exit ? original.P3 : original.P0) + lift;
                bool snapped = exit ? req.EndNode.IsValid || req.EndSplitEdge.IsValid :
                    req.StartNode.IsValid || req.StartSplitEdge.IsValid;
                if (!snapped && terrain != null)
                    free = new Vec3(free.X, terrain.SampleHeight(free.X, free.Z) + req.ElevationOffset, free.Z);
                if (!TryShapeHighwayRamp(highway.Curve, highwayT, free, exit, original, RoadProfile.Get(highway),
                    out rampPieces, out var failure, otherHighway,
                    RoadProfile.IsOneWayHighway(highway.Kind, highway.LaneFlags)))
                    return rampPieces == null ? failure : CheckShape(rampPieces[0]);
                c = rampPieces[0];
            }
            else if (anchoredStart || anchoredEnd)
            {
                var start = anchoredStart ? original.P0 : original.P0 + lift;
                var end = anchoredEnd ? original.P3 : original.P3 + lift;
                bool transition = start.Y != end.Y && (req.ElevationOffset != 0 || deckStart ||
                    IsAboveGround(start) || IsAboveGround(end));
                c = transition ? new CubicBezier3D(start,
                    new Vec3(original.P1.X, start.Y, original.P1.Z),
                    new Vec3(original.P2.X, end.Y, original.P2.Z), end) : Section(original, 0, 1, start, end);
            }
            else c = new CubicBezier3D(original.P0 + lift, original.P1 + lift, original.P2 + lift, original.P3 + lift);
            var endPoint = ramp ? rampPieces[rampPieces.Length - 1].P3 : c.P3;
            float size = Math.Min(network.WorldSize, terrain?.WorldSize ?? network.WorldSize);
            bool startMapGate = !anchoredStart && IsHighwayKind(plan.BuiltKind) && IsValidMapGatePoint(c.P0, size, terrain);
            bool endMapGate = !anchoredEnd && IsHighwayKind(plan.BuiltKind) && IsValidMapGatePoint(endPoint, size, terrain);
            float boundaryWidth = startMapGate || endMapGate ? 0 : profile.HalfWidth;
            if (ramp ? Array.Exists(rampPieces, piece => OutsideMap(piece, boundaryWidth)) : OutsideMap(c, boundaryWidth))
                return RoadBuildFailure.OutOfBounds;
            plan.StartCreatesMapGate = startMapGate;
            plan.EndCreatesMapGate = endMapGate;
            List<RiverSpan> spans = null;
            if (!ramp && terrain != null && req.BridgeStyle != RoadBridgeStyle.Legacy && req.ElevationOffset == 0 &&
                ((!anchoredStart && NeedsLanding(c.P0)) || (!anchoredEnd && NeedsLanding(c.P3))))
                return RoadBuildFailure.BridgeNeedsLanding;
            if (!ramp && terrain != null && req.ElevationOffset >= 0 &&
                terrain.IsLand(c.P0.X, c.P0.Z) && terrain.IsLand(c.P3.X, c.P3.Z))
            {
                if (req.BridgeStyle != RoadBridgeStyle.Legacy)
                {
                    spans = FindRiverSpans(c, terrain, req.BridgeStyle, profile.HalfWidth);
                    if (spans != null)
                    {
                        plan.BridgeStyle = spans[0].Style;
                        foreach (var span in spans)
                        {
                            plan.BridgeLength += span.Length;
                            if (span.Style != plan.BridgeStyle) plan.BridgeStyle = RoadBridgeStyle.Automatic;
                        }
                        foreach (var span in spans)
                            if (span.Style == RoadBridgeStyle.Automatic) return RoadBuildFailure.BridgeStyleDoesNotFit;
                    }
                }
                var initial = c;
                c = ArchOverWater(c, terrain, spans, out float deckTarget);
                if (spans != null)
                {
                    plan.BridgeDeckTarget = deckTarget;
                    plan.BridgeGradeAdjusted = c.P1.Y != initial.P1.Y || c.P2.Y != initial.P2.Y;
                    if (c.MaxGrade() > profile.MaxGrade && TryFitRiverGrade(initial, terrain, spans, profile.MaxGrade,
                        !anchoredStart && req.ElevationOffset == 0 && !startMapGate,
                        !anchoredEnd && req.ElevationOffset == 0 && !endMapGate, out var adjusted))
                    {
                        c = adjusted;
                        plan.BridgeGradeAdjusted = true;
                        plan.BridgeStartAdjustment = c.P0.Y - initial.P0.Y;
                        plan.BridgeEndAdjustment = c.P3.Y - initial.P3.Y;
                    }
                }
            }
            var issue = CheckShape(c);
            if (issue != RoadBuildFailure.None) return issue;
            var lastCurve = ramp ? rampPieces[rampPieces.Length - 1] : c;
            var highwayAnchor = ramp ? highway.Curve.Evaluate(highwayT) : default;
            if (!Endpoint(0, ramp && exit ? highwayAnchor : c.P0, req.StartNode) ||
                !Endpoint(1, ramp && entrance ? highwayAnchor : lastCurve.P3, req.EndNode))
                return RoadBuildFailure.InvalidTarget;
            if (HasShallowRingConnection(network, req.StartNode, c.Tangent(0)) ||
                HasShallowRingConnection(network, req.EndNode, lastCurve.Tangent(1)))
                return RoadBuildFailure.AngleTooSharp;

            var hits = new List<CurveIntersection>();
            float spacing = Math.Min(2f, terrain?.VertexSpacing ?? 2f);
            float length = c.Length;
            bool startFound = !req.StartSplitEdge.IsValid, endFound = !req.EndSplitEdge.IsValid;
            if (ramp)
            {
                var split = exit ? req.StartSplitEdge : req.EndSplitEdge;
                if (split.IsValid)
                {
                    if (highwayT <= EndTolerance || highwayT >= 1 - EndTolerance) return RoadBuildFailure.InvalidTarget;
                    plan.Cuts.Add((split, highwayT, exit ? 0 : 1));
                    if (exit) startFound = true; else endFound = true;
                }
                RoadElevationMode? elevation = highway.Elevation == RoadElevationMode.Ground && req.ElevationOffset != 0
                    ? (RoadElevationMode?)null : highway.Elevation;
                for (int i = 1; i < rampPieces.Length; i++)
                    plan.Joints.Add((i / (float)rampPieces.Length, rampPieces[i].P0, default));
                length = 0;
                for (int i = 0; i < rampPieces.Length; i++)
                {
                    var piece = rampPieces[i];
                    issue = PrepareSection(piece, i / (float)rampPieces.Length, (i + 1f) / rampPieces.Length, elevation);
                    if (issue != RoadBuildFailure.None) return issue;
                    length += piece.Length;
                }
            }
            else if (spans != null)
            {
                float start = 0;
                plan.BridgeLength = 0;
                foreach (var span in spans)
                {
                    issue = PrepareBridgePart(start, span.From, false, default);
                    if (issue != RoadBuildFailure.None) return issue;
                    var deck = Section(c, span.From, span.To, c.Evaluate(span.From), c.Evaluate(span.To));
                    float thickness = span.Style == RoadBridgeStyle.ConcreteGirder ? ConcreteDeckThickness : BridgeDeckThickness;
                    int spanSteps = Math.Max(2, (int)Math.Ceiling(deck.Length));
                    for (int i = 0; i <= spanSteps; i++)
                    {
                        var point = deck.Evaluate(i / (float)spanSteps);
                        if (terrain.WaterDepth(point.X, point.Z) >= HarborDockV2.NavigationDepth)
                            plan.BridgeClearance = Math.Min(plan.BridgeClearance,
                                point.Y - thickness - terrain.SampleWaterElevation(point.X, point.Z));
                    }
                    plan.BridgeLength += deck.Length;
                    issue = PrepareBridgePart(span.From, span.To, true,
                        span.Style == RoadBridgeStyle.Legacy ? default : new RoadBridgeDesign(span.Style, 0, 1, deck.Length));
                    if (issue != RoadBuildFailure.None) return issue;
                    start = span.To;
                }
                issue = PrepareBridgePart(start, 1, false, default);
                length = 0;
                foreach (var piece in plan.Pieces) length += piece.Length;
            }
            else if (aboveGround && req.ElevationOffset == 0 && terrain != null &&
                !CrossesNavigableWater(c, terrain) && TryMakeLanding(c, terrain, profile,
                out float contactT, out var descent, out var landing))
            {
                plan.Joints.Add((contactT, descent.P3, default));
                issue = PrepareSection(descent, 0, contactT, RoadElevationMode.Elevated);
                if (issue != RoadBuildFailure.None) return issue;
                issue = PrepareSection(landing, contactT, 1, RoadElevationMode.Ground);
                length = descent.Length + landing.Length;
            }
            else
            {
                bool elevated = terrain == null ? aboveGround && c.P3.Y >= c.P0.Y :
                    IsAboveGround(c.P0) || IsAboveGround(c.P3);
                issue = PrepareSection(c, 0, 1, elevated ? RoadElevationMode.Elevated : (RoadElevationMode?)null);
            }
            if (issue != RoadBuildFailure.None) return issue;
            if (!startFound || !endFound) return RoadBuildFailure.InvalidTarget;
            plan.Elevation = plan.PieceElevations[0];
            if (terrain != null)
            {
                var samples = new List<Vec3>();
                for (int i = 0; i < plan.Pieces.Count; i++)
                {
                    var mode = plan.PieceElevations[i];
                    bool approach = !ramp && i == 0 && anchoredStart && mode == RoadElevationMode.Elevated &&
                        !aboveGround && IsAboveGround(c.P3);
                    bool gradeBank = mode == RoadElevationMode.Elevated &&
                        (i == 0 && plan.BridgeStartAdjustment != 0 || i == plan.Pieces.Count - 1 && plan.BridgeEndAdjustment != 0);
                    if (gradeBank)
                    {
                        SaveGradingRun();
                        bool fromEnd = i == plan.Pieces.Count - 1 && plan.BridgeEndAdjustment != 0;
                        var bank = plan.Pieces[i];
                        int steps = Math.Max(1, (int)Math.Ceiling(bank.Length / spacing));
                        for (int j = 0; j <= steps; j++)
                        {
                            bank.SampleAtDistance(bank.Length * (fromEnd ? steps - j : j) / steps, out var point, out _);
                            if (terrain.WaterDepth(point.X, point.Z) > .08f ||
                                Math.Abs(point.Y - terrain.SampleHeight(point.X, point.Z)) > RoadProfile.DefaultGradingEmbankment + .02f) break;
                            samples.Add(point);
                        }
                        SaveGradingRun();
                        continue;
                    }
                    if (mode != RoadElevationMode.Ground && !approach)
                    {
                        if ((spans != null || ramp) && samples.Count > 0) SaveGradingRun();
                        if (mode is RoadElevationMode.Elevated or RoadElevationMode.Bridge)
                            SaveDeckCutRun(plan.Pieces[i]);
                        continue;
                    }
                    var piece = plan.Pieces[i];
                    int count = (int)Math.Ceiling(piece.Length / spacing);
                    for (int j = samples.Count == 0 ? 0 : 1; j <= count; j++)
                    {
                        piece.SampleAtDistance(piece.Length * j / count, out var point, out _);
                        if (approach && Math.Abs(point.Y - terrain.SampleHeight(point.X, point.Z)) > .25f) break;
                        samples.Add(point);
                    }
                }
                if (samples.Count > 0)
                {
                    SaveGradingRun();
                }
                if (plan.HasGrading)
                {
                    var edits = new List<HeightEdit>();
                    ApplyPlanGrading(plan, terrain, edits, apply: false);
                    plan.GradingCost = (int)Math.Ceiling(TerrainCutAndFill.QuoteGradingCost(terrain, edits.ToArray()));
                }

                void SaveDeckCutRun(CubicBezier3D deck)
                {
                    int steps = Math.Max(1, (int)Math.Ceiling(deck.Length / spacing));
                    var run = new Vec3[steps + 1];
                    for (int j = 0; j <= steps; j++)
                    {
                        deck.SampleAtDistance(deck.Length * j / steps, out var point, out _);
                        // Hermite terrain overshoots between vertices next to a cut; keep a margin under the deck.
                        run[j] = new Vec3(point.X, point.Y - DeckCutClearance, point.Z);
                    }
                    (plan.DeckCutRuns ??= new List<Vec3[]>(1)).Add(run);
                }

                void SaveGradingRun()
                {
                    if (samples.Count > 0)
                        (plan.GradingRuns ??= new List<Vec3[]>(2)).Add(samples.ToArray());
                    samples.Clear();
                }
            }
            float bridgeCostM = 0;
            for (int i = 0; i < plan.Pieces.Count; i++)
            {
                bridgeCostM += plan.Pieces[i].Length * BridgeCostFactor(plan.PieceBridges[i].Style);
            }
            plan.EstimatedCost = checked((int)Math.Ceiling((length + bridgeCostM) * profile.CostPerMeter) + plan.GradingCost);
            return req.Budget.HasValue && req.Budget.Value < plan.EstimatedCost ? RoadBuildFailure.InsufficientFunds : RoadBuildFailure.None;

            bool OutsideMap(CubicBezier3D curve, float width)
            {
                var bounds = curve.ComputeBounds2D(width);
                return bounds.MinX < 0 || bounds.MinZ < 0 || bounds.MaxX > size || bounds.MaxZ > size;
            }

            RoadBuildFailure PrepareBridgePart(float from, float to, bool water, RoadBridgeDesign bridge)
            {
                if (to - from <= EndTolerance) return RoadBuildFailure.None;
                Vec3 a = c.Evaluate(from), b = c.Evaluate(to);
                if (to < 1) plan.Joints.Add((to, b, default));
                var section = Section(c, from, to, a, b);
                bool offGround = Math.Max(a.Y - terrain.SampleHeight(a.X, a.Z), b.Y - terrain.SampleHeight(b.X, b.Z)) > .45f;
                var mode = water ? RoadElevationMode.Bridge : offGround ? RoadElevationMode.Elevated : RoadElevationMode.Ground;
                return PrepareSection(section, from, to, mode, bridge, classifyWater: false);
            }

            bool NeedsLanding(Vec3 point) =>
                terrain.WaterDepth(point.X, point.Z) > .20f &&
                point.Y <= terrain.SampleWaterElevation(point.X, point.Z) + BridgeDeckThickness;

            RoadBuildFailure CheckShape(CubicBezier3D curve)
            {
                var failure = Shape(curve, profile);
                if (failure == RoadBuildFailure.SlopeTooSteep)
                {
                    var horizontal = new CubicBezier3D(Flat(curve.P0), Flat(curve.P1), Flat(curve.P2), Flat(curve.P3));
                    float minimumRun = Math.Abs(curve.P3.Y - curve.P0.Y) / profile.MaxGrade;
                    float grade = curve.MaxGrade();
                    plan.MinimumGradeLength = float.IsFinite(grade) ? Math.Max(minimumRun, horizontal.Length * (grade / profile.MaxGrade)) : minimumRun;
                }
                return failure;
                static Vec3 Flat(Vec3 p) => new Vec3(p.X, 0, p.Z);
            }

            RoadBuildFailure PrepareSection(CubicBezier3D curve, float from, float to, RoadElevationMode? elevation,
                RoadBridgeDesign bridge = default, bool classifyWater = true)
            {
                int steps = (int)Math.Ceiling(curve.Length / spacing);
                var centerline = new Vec3[steps + 1];
                bool water = false;
                for (int i = 0; i <= steps; i++)
                {
                    float distance = curve.Length * i / steps;
                    curve.SampleAtDistance(distance, out var p, out var tangent);
                    centerline[i] = p;
                    water |= terrain != null && !terrain.IsLand(p.X, p.Z);
                    if (terrain != null && req.ElevationOffset >= 0 && terrain.WaterDepth(p.X, p.Z) >= HarborDockV2.NavigationDepth)
                    {
                        float minimum = NavigationClearance + BridgeDeckThickness;
                        if (!classifyWater)
                            minimum = terrain.SampleWaterElevation(p.X, p.Z) + NavigationClearance + DeckThickness(bridge.Style);
                        if (p.Y < minimum - .02f)
                            return classifyWater ? RoadBuildFailure.InsufficientClearance : RoadBuildFailure.BridgeNavigationClearance;
                    }
                    if (req.IsBlocked?.Invoke(p, profile.HalfWidth) == true) return RoadBuildFailure.ObstacleBlocked;
                    float progress = req.IsBlocked != null && bridge.Style != RoadBridgeStyle.Legacy
                        ? bridge.Position(curve.ParameterAtDistance(distance)) : 0f;
                    if (BridgeStructureBlocked(bridge, progress, p, tangent, profile.HalfWidth, terrain, req.IsBlocked))
                        return RoadBuildFailure.ObstacleBlocked;
                    if (i == 0 && TowerInChannel(bridge, p, tangent, profile.HalfWidth, terrain, start: true) ||
                        i == steps && TowerInChannel(bridge, p, tangent, profile.HalfWidth, terrain, start: false))
                        return RoadBuildFailure.BridgeTowerInChannel;
                    if (i == 0 || req.Obstacles == null) continue;
                    var prev = XZ(centerline[i - 1]); var delta = XZ(p) - prev;
                    var box = Obb2D.FromAngle(prev + delta * .5f, delta.Length * .5f, profile.HalfWidth, MathF.Atan2(delta.Z, delta.X));
                    req.Obstacles.QueryObb(box, buffer);
                    if (buffer.Count > 0) return RoadBuildFailure.ObstacleBlocked;
                }
                var mid = curve.Evaluate(.5f);
                float height = terrain == null ? req.ElevationOffset : mid.Y - terrain.SampleHeight(mid.X, mid.Z);
                bool wantsTunnel = req.ElevationOffset < -1.5f ? height < -2f : height < -6f;
                var mode = classifyWater && water ? RoadElevationMode.Bridge : elevation ?? (height > 1.5f ? RoadElevationMode.Elevated :
                    wantsTunnel ? RoadElevationMode.Tunnel : RoadElevationMode.Ground);
                network.QueryEdgesInBounds(curve.ComputeBounds2D(profile.HalfWidth), buffer);
                foreach (var edgeId in buffer)
                {
                    network.TryGetEdge(edgeId, out var e);
                    FindIntersectionsXZ(curve, e.Curve, hits);
                    bool roundabout = JunctionSolver.TryGetRoundaboutCenter(network, e, out var ringCenter);
                    bool ringStart = roundabout && from == 0f && req.StartSplitEdge == edgeId;
                    bool ringEnd = roundabout && to == 1f && req.EndSplitEdge == edgeId;
                    if (ringStart)
                    {
                        var anchorFailure = AnchorRing(0, curve.P0, curve.Tangent(0), e, ringCenter);
                        if (anchorFailure != RoadBuildFailure.None) return anchorFailure;
                        startFound = true;
                    }
                    if (ringEnd)
                    {
                        var anchorFailure = AnchorRing(1, curve.P3, curve.Tangent(1), e, ringCenter);
                        if (anchorFailure != RoadBuildFailure.None) return anchorFailure;
                        endFound = true;
                    }
                    bool taperHighway = ramp && (edgeId == highway.Id || edgeId == otherHighway.Id);
                    foreach (var h in hits)
                    {
                        // The endpoint projection already registered this cut. The numeric intersection finder
                        // can return a second hit millimetres from the end on large maps.
                        if (ringStart && Vec3.DistanceSq(h.PointA, curve.P0) < .01f ||
                            ringEnd && Vec3.DistanceSq(h.PointA, curve.P3) < .01f) continue;
                        float heightA = bridge.StructureHeight(bridge.Position(h.TA));
                        float heightB = e.Bridge.StructureHeight(e.Bridge.Position(h.TB));
                        if (heightA > .01f && h.PointB.Y > h.PointA.Y && h.VerticalGap < heightA + MinVerticalClearance ||
                            heightB > .01f && h.PointA.Y > h.PointB.Y && h.VerticalGap < heightB + MinVerticalClearance)
                            return RoadBuildFailure.InsufficientClearance;
                        if (h.VerticalGap >= MinVerticalClearance) continue;
                        bool first = h.TA <= EndTolerance, last = h.TA >= 1 - EndTolerance;
                        bool start = from == 0 && first, end = to == 1 && last;
                        EntityId node = h.TB <= EndTolerance ? e.StartNode : h.TB >= 1 - EndTolerance ? e.EndNode : default;
                        if (taperHighway && (exit ? start : end)) continue;
                        if (ramp && e.Kind == RoadKind.Highway) return RoadBuildFailure.InvalidTarget;
                        bool joinedEnds = (start || end) && node.IsValid;
                        if (h.CrossingAngleDeg < MinIntersectionAngleDeg && (!joinedEnds || roundabout)) return RoadBuildFailure.AngleTooSharp;
                        if (joinedEnds && h.CrossingAngleDeg < .01f)
                        {
                            Vec2 away = XZ(curve.Tangent(h.TA)) * (start ? 1 : -1);
                            Vec2 old = XZ(e.Curve.Tangent(h.TB)) * (node == e.StartNode ? 1 : -1);
                            if (Vec2.Dot(away, old) > 0) return RoadBuildFailure.AngleTooSharp;
                        }
                        if ((mode != e.Elevation || e.Elevation != RoadElevationMode.Ground) && h.VerticalGap > .001f)
                            return RoadBuildFailure.InsufficientClearance;
                        float t = first ? from : last ? to : from + (to - from) * h.TA;
                        var jointPoint = !node.IsValid && roundabout ? OnRoundaboutCircle(e, ringCenter, h.PointB) : h.PointB;
                        int joint = plan.Joints.FindIndex(j => Math.Abs(j.T - t) <= EndTolerance);
                        if (joint < 0) { joint = plan.Joints.Count; plan.Joints.Add((t, jointPoint, node)); }
                        else
                        {
                            var old = plan.Joints[joint];
                            if (old.Node.IsValid && node.IsValid && old.Node != node) return RoadBuildFailure.InvalidTarget;
                            if (!old.Node.IsValid) plan.Joints[joint] = (old.T, jointPoint, node);
                        }
                        if (!node.IsValid && (!first || from == 0 || !plan.Cuts.Exists(cut => cut.Edge == edgeId && cut.Joint == joint)))
                            plan.Cuts.Add((edgeId, h.TB, joint));
                        startFound |= start && req.StartSplitEdge == edgeId;
                        endFound |= end && req.EndSplitEdge == edgeId;
                    }

                    if (taperHighway) continue;
                    var footprint = CheckRoadFootprint(curve, mode, bridge, profile.HalfWidth, e, spacing, hits);
                    if (footprint != RoadBuildFailure.None) return footprint;
                }
                var ordered = Ordered(plan);
                for (int i = 1; i < ordered.Count; i++)
                {
                    var a = plan.Joints[ordered[i - 1]]; var b = plan.Joints[ordered[i]];
                    if (a.T < from || b.T > to) continue;
                    // The lane originates at the shoulder. Its shared junction node stays on the
                    // highway axis so both carriageways retain their existing lane connections.
                    var start = ramp && exit && a.T == 0 ? curve.P0 : a.Point;
                    var end = ramp && entrance && b.T == 1 ? curve.P3 : b.Point;
                    var piece = Section(curve, (a.T - from) / (to - from), (b.T - from) / (to - from), start, end);
                    var failure = CheckShape(piece);
                    if (failure != RoadBuildFailure.None) return failure;
                    plan.Pieces.Add(piece);
                    plan.PieceElevations.Add(mode);
                    plan.PieceBridges.Add(bridge.Section((a.T - from) / (to - from), (b.T - from) / (to - from)));
                }
                return RoadBuildFailure.None;

                RoadBuildFailure AnchorRing(int joint, Vec3 point, Vec3 tangent, RoadEdge ring, Vec2 center)
                {
                    ring.Curve.ClosestPoint(XZ(point), out float cut, out float distanceSq);
                    var cutPoint = ring.Curve.Evaluate(cut);
                    if (distanceSq > .0025f || MathF.Abs(point.Y - cutPoint.Y) > .05f || mode != ring.Elevation)
                        return RoadBuildFailure.InvalidTarget;
                    const float endSnapSq = .25f * .25f;
                    var node = Vec3.DistanceSq(cutPoint, ring.Curve.P0) < endSnapSq ? ring.StartNode :
                        Vec3.DistanceSq(cutPoint, ring.Curve.P3) < endSnapSq ? ring.EndNode : default;
                    float ringParameter = node.IsValid ? (node == ring.StartNode ? 0f : 1f) : cut;
                    if (IsShallowConnection(tangent, ring.Curve.Tangent(ringParameter)))
                        return RoadBuildFailure.AngleTooSharp;
                    if (node.IsValid)
                    {
                        network.TryGetNode(node, out var existing);
                        plan.Joints[joint] = (joint, existing.Position, node);
                        return RoadBuildFailure.None;
                    }
                    plan.Joints[joint] = (joint, OnRoundaboutCircle(ring, center, cutPoint), default);
                    plan.Cuts.Add((ring.Id, cut, joint));
                    return RoadBuildFailure.None;
                }
            }

            bool FindHighway(bool atStart, out RoadEdge edge, out float t)
            {
                var split = atStart ? req.StartSplitEdge : req.EndSplitEdge;
                var node = atStart ? req.StartNode : req.EndNode;
                t = 0;
                if (network.TryGetEdge(split, out edge) && edge.Kind == RoadKind.Highway)
                {
                    edge.Curve.ClosestPoint(XZ(atStart ? req.Curve.P0 : req.Curve.P3), out t, out _);
                    return true;
                }
                if (node.IsValid)
                {
                    network.GetConnectedEdges(node, buffer);
                    foreach (var id in buffer)
                    {
                        network.TryGetEdge(id, out edge);
                        if (edge.Kind != RoadKind.Highway) continue;
                        t = edge.StartNode == node ? 0 : 1;
                        return true;
                    }
                }
                return false;
            }

            bool IsAboveGround(Vec3 point) => terrain != null &&
                point.Y - terrain.SampleHeight(point.X, point.Z) > 1.5f;

            bool IsDeckStart()
            {
                if (network.TryGetEdge(req.StartSplitEdge, out var edge)) return IsDeck(edge);
                if (!req.StartNode.IsValid) return false;
                network.GetConnectedEdges(req.StartNode, buffer);
                foreach (var id in buffer)
                    if (network.TryGetEdge(id, out edge) && IsDeck(edge)) return true;
                return false;

                static bool IsDeck(RoadEdge e) => e.Elevation is RoadElevationMode.Elevated or RoadElevationMode.Bridge;
            }

            bool Endpoint(float t, Vec3 p, EntityId id)
            {
                if (id.IsValid && (!network.TryGetNode(id, out var n) || Vec3.Distance(p, n.Position) > .0001f)) return false;
                plan.Joints.Add((t, p, id)); return true;
            }
        }

        public const float MapGateBoundaryMargin = 24f;
        public const float MinParallelSpacing = 8f;
        public const float MaxParallelSpacing = 32f;
        public const float DefaultParallelSpacing = 16f;

        public static bool IsValidMapGatePoint(Vec3 point, float worldSize, ContinuousHeightmap terrain)
        {
            if (!float.IsFinite(point.X) || !float.IsFinite(point.Z) || !(worldSize > 0f)) return false;
            if (point.X < 0f || point.Z < 0f || point.X > worldSize || point.Z > worldSize) return false;
            bool nearEdge = point.X <= MapGateBoundaryMargin || point.Z <= MapGateBoundaryMargin ||
                point.X >= worldSize - MapGateBoundaryMargin || point.Z >= worldSize - MapGateBoundaryMargin;
            if (!nearEdge) return false;
            return terrain == null || terrain.IsLand(point.X, point.Z);
        }

        internal static bool TryShapeHighwayRamp(CubicBezier3D highway, float t, Vec3 free, bool exit,
            CubicBezier3D input, RoadProfile mainProfile, out CubicBezier3D[] pieces, out RoadBuildFailure failure,
            RoadEdge otherHighway = default, bool oneWayHighway = false)
        {
            pieces = null;
            failure = RoadBuildFailure.RampWrongDirection;
            var anchor = highway.Evaluate(t);
            var tangent = highway.Tangent(t);
            var direction = XZ(tangent).Normalized;
            var offset = XZ(free - anchor);
            float side = Math.Sign(Vec2.Dot(offset, direction.PerpRight));
            float away = side * (exit ? 1f : -1f);
            float along = Vec2.Dot(offset, direction) * away;
            float across = Math.Abs(Vec2.Dot(offset, direction.PerpRight));
            if (across < mainProfile.HalfWidth + 2f || along < 2f || oneWayHighway && side < 0) return false;

            var ramp = RoadProfile.Get(RoadKind.HighwayRamp);
            var outside = direction.PerpRight * side;
            var heading = new Vec3(direction.X, tangent.Y / XZ(tangent).Length, direction.Z) * away;
            float travel = away;
            float s = highway.DistanceAtParameter(t);
            float available = travel > 0 ? highway.Length - s : s;
            if (available < .01f && otherHighway.Id.IsValid)
            {
                highway = otherHighway.Curve;
                bool starts = Vec3.DistanceSq(highway.P0, anchor) < .001f;
                s = starts ? 0 : highway.Length;
                travel = starts ? 1 : -1;
                available = highway.Length;
            }

            float departure = MathF.Tan(4f * MathF.PI / 180);
            float fullOffset = mainProfile.RoadwayHalfWidth + ramp.HalfWidth;
            float initialOffset = mainProfile.RoadwayHalfWidth - ramp.HalfWidth + .1f;
            var shoulder = anchor + new Vec3(outside.X, 0, outside.Z) * initialOffset;
            var far = exit ? input.P2 + (free - input.P3) : input.P1 + (free - input.P0);
            var farHeading = XZ(far - free).Normalized;
            float farHandle = XZ(far - free).Length;
            float turnRun = Math.Max(28, (across - fullOffset) * .95f);
            const float openingRun = 27;
            float longest = Math.Min(90, Math.Min(available - openingRun, along - turnRun - openingRun));
            if (longest >= 60f)
            {
                var openingEnd = ShoulderAt(openingRun, out var openingHeading, out _);
                var opening = new CubicBezier3D(shoulder, shoulder + heading * (openingRun / 3),
                    openingEnd - openingHeading * (openingRun / 3), openingEnd);
                if (Shape(opening, ramp) == RoadBuildFailure.None)
                {
                    for (float run = longest; ; run = Math.Max(60, run - 5))
                    {
                        var end = ShoulderAt(openingRun + run, out var atEnd, out var outward);
                        float tailHandle = run * .18f;
                        var depart = atEnd + outward * departure;
                        end += outward * (departure * tailHandle);
                        var auxiliary = new CubicBezier3D(openingEnd, openingEnd + openingHeading * (run / 3),
                            end - depart * tailHandle, end);
                        var branch = Branch(end, depart);
                        if (Shape(auxiliary, ramp) == RoadBuildFailure.None && Shape(branch, ramp) == RoadBuildFailure.None)
                        {
                            pieces = exit ? new[] { opening, auxiliary, branch } :
                                new[] { branch.Reversed(), auxiliary.Reversed(), opening.Reversed() };
                            failure = RoadBuildFailure.None;
                            return true;
                        }
                        if (run <= 60) break;
                    }
                }
            }

            // On constrained connections the taper and turn share a single curve.
            var compactHeading = heading + new Vec3(outside.X, 0, outside.Z) * departure;
            var compact = Branch(shoulder, compactHeading);
            failure = Shape(compact, ramp);
            if (failure == RoadBuildFailure.SlopeTooSteep)
            {
                // Spread the elevation change over the entire short approach when
                // the grade of the through lanes would consume too much of the run.
                var floor = new CubicBezier3D(Flat(compact.P0), Flat(compact.P1), Flat(compact.P2), Flat(compact.P3));
                float grade = (free.Y - shoulder.Y) / floor.Length;
                var p1 = compact.P1;
                var p2 = compact.P2;
                compact = new CubicBezier3D(shoulder,
                    new Vec3(p1.X, shoulder.Y + grade * XZ(p1 - shoulder).Length, p1.Z),
                    new Vec3(p2.X, free.Y - grade * XZ(free - p2).Length, p2.Z), free);
                failure = Shape(compact, ramp);
            }
            pieces = new[] { exit ? compact : compact.Reversed() };
            return failure == RoadBuildFailure.None;

            static Vec3 Flat(Vec3 p) => new Vec3(p.X, 0, p.Z);

            Vec3 ShoulderAt(float distance, out Vec3 forward, out Vec3 outward)
            {
                highway.SampleAtDistance(s + travel * distance, out var point, out var derivative);
                var alongHighway = XZ(derivative).Normalized;
                var normal = alongHighway.PerpRight * Math.Sign(Vec2.Dot(alongHighway.PerpRight, outside));
                outward = new Vec3(normal.X, 0, normal.Z);
                forward = new Vec3(alongHighway.X * travel, derivative.Y / XZ(derivative).Length * travel,
                    alongHighway.Z * travel);
                return point + outward * fullOffset;
            }

            CubicBezier3D Branch(Vec3 start, Vec3 forward)
            {
                float span = XZ(free - start).Length;
                var toward = new Vec3(farHeading.X, 0, farHeading.Z);
                return new CubicBezier3D(start, start + forward * (span / 3),
                    free + toward * Math.Min(farHandle, span * .45f), free);
            }
        }

        private static RoadBuildFailure CheckRoadFootprint(CubicBezier3D curve, RoadElevationMode mode,
            RoadBridgeDesign bridge, float halfWidth, RoadEdge other, float spacing, List<CurveIntersection> joins)
        {
            if (ClearlyAbove(curve, other.Curve, other.Bridge) || ClearlyAbove(other.Curve, curve, bridge))
                return RoadBuildFailure.None;
            bool atGrade = mode == RoadElevationMode.Ground && other.Elevation == RoadElevationMode.Ground;
            float width = halfWidth + RoadProfile.Get(other).HalfWidth;
            if (HasFootprintConflict(curve, other.Curve, width, spacing, Clearance))
                return atGrade ? RoadBuildFailure.RoadFootprintOverlap : RoadBuildFailure.InsufficientClearance;
            if (!atGrade && HasFootprintConflict(other.Curve, curve, width, spacing,
                    (b, a, delta) => Clearance(a, b, delta * -1)))
                return RoadBuildFailure.InsufficientClearance;
            return RoadBuildFailure.None;

            float Clearance(float a, float b, Vec3 delta)
            {
                float gap = delta.Y;
                float structure = atGrade ? 0 : gap > 0 ? bridge.StructureHeight(bridge.Position(a)) :
                    other.Bridge.StructureHeight(other.Bridge.Position(b));
                float clearance = Math.Abs(gap) - (MinVerticalClearance + structure);
                if (atGrade)
                {
                    var otherDirection = XZ(other.Curve.Tangent(b)).Normalized;
                    var direction = XZ(curve.Tangent(a)).Normalized;
                    float angleMargin = width * (Math.Abs(Vec2.Cross(direction, otherDirection)) -
                        MathF.Sin(5f * MathF.PI / 180f));
                    clearance = Math.Max(clearance, angleMargin);
                    // A projection past a flat end does not overlap the road strip.
                    float longitudinal = -Vec2.Dot(XZ(delta), otherDirection);
                    if (b <= EndTolerance) clearance = Math.Max(clearance, -longitudinal - .001f);
                    if (b >= 1 - EndTolerance) clearance = Math.Max(clearance, longitudinal - .001f);
                }
                if (clearance >= 0) return clearance;

                // Allow the shared mouth of an actual join, bounded along both curves.
                foreach (var join in joins)
                {
                    if (join.IsOverlap || (atGrade ? join.VerticalGap >= MinVerticalClearance : join.VerticalGap > .001f))
                        continue;
                    float sine = MathF.Sin(join.CrossingAngleDeg * MathF.PI / 180f);
                    float reach = width / Math.Max(sine, MathF.Sin(MinIntersectionAngleDeg * MathF.PI / 180f));
                    float alongA = Math.Abs(curve.DistanceAtParameter(a) - curve.DistanceAtParameter(join.TA));
                    float alongB = Math.Abs(other.Curve.DistanceAtParameter(b) - other.Curve.DistanceAtParameter(join.TB));
                    clearance = Math.Max(clearance, reach - Math.Max(alongA, alongB));
                }
                return clearance;
            }
        }

        private static bool ClearlyAbove(CubicBezier3D upper, CubicBezier3D lower, RoadBridgeDesign lowerBridge)
        {
            float bottom = Math.Min(Math.Min(upper.P0.Y, upper.P1.Y), Math.Min(upper.P2.Y, upper.P3.Y));
            float top = Math.Max(Math.Max(lower.P0.Y, lower.P1.Y), Math.Max(lower.P2.Y, lower.P3.Y));
            if (bottom - top < MinVerticalClearance) return false;
            float structure = Math.Max(lowerBridge.StructureHeight(lowerBridge.From),
                lowerBridge.StructureHeight(lowerBridge.To));
            if (lowerBridge.Style == RoadBridgeStyle.SteelArch && lowerBridge.From < .5f && lowerBridge.To > .5f)
                structure = lowerBridge.StructureHeight(.5f);
            return bottom - top >= MinVerticalClearance + structure;
        }

        private readonly struct RiverSpan
        {
            internal readonly float From, To, Length;
            internal readonly RoadBridgeStyle Style;
            internal readonly BridgeStyleFit Fit;
            internal RiverSpan(float from, float to, float length, RoadBridgeStyle style, BridgeStyleFit fit)
            {
                From = from;
                To = to;
                Length = length;
                Style = style;
                Fit = fit;
            }
        }

        private static List<RiverSpan> FindRiverSpans(CubicBezier3D road, ContinuousHeightmap terrain, RoadBridgeStyle requested, float halfWidth)
        {
            List<RiverSpan> spans = null;
            int steps = Math.Max(8, (int)Math.Ceiling(road.Length / 2));
            float start = -1;
            for (int i = 1; i <= steps; i++)
            {
                float t = i / (float)steps;
                bool wet = IsWet(t);
                if (wet && start < 0) start = FindBank((i - 1) / (float)steps, t, true);
                if (wet || start < 0) continue;
                float end = FindBank((i - 1) / (float)steps, t, false);
                if (road.DistanceAtParameter(start) < 1f) start = 0;
                if (road.Length - road.DistanceAtParameter(end) < 1f) end = 1;
                var part = Section(road, start, end, road.Evaluate(start), road.Evaluate(end));
                if (part.Length >= 1.5f)
                {
                    var span = new CubicBezier3D(Flat(part.P0), Flat(part.P1), Flat(part.P2), Flat(part.P3));
                    float radius = span.MinHorizontalRadius();
                    var fit = requested == RoadBridgeStyle.Automatic ? BridgeStyleFit.Fits : ClassifyBridgeSpan(requested, span.Length, radius);
                    var style = requested == RoadBridgeStyle.Automatic ? AutomaticBridgeStyle(span, radius, terrain, halfWidth) :
                        fit == BridgeStyleFit.Fits ? requested : RoadBridgeStyle.Automatic;
                    if (requested == RoadBridgeStyle.TwinTowerCableStayed && fit == BridgeStyleFit.Fits &&
                        !TowerFootprintsFit(span, terrain, halfWidth))
                        fit = BridgeStyleFit.TowerInChannel;
                    (spans ??= new List<RiverSpan>(2)).Add(new RiverSpan(start, end, part.Length, style, fit));
                }
                start = -1;
            }
            return spans;

            static Vec3 Flat(Vec3 p) => new Vec3(p.X, 0, p.Z);

            bool IsWet(float t)
            {
                var point = road.Evaluate(t);
                return terrain.WaterDepth(point.X, point.Z) > .08f;
            }

            float FindBank(float lo, float hi, bool entering)
            {
                for (int i = 0; i < 12; i++)
                {
                    float mid = (lo + hi) * .5f;
                    if (IsWet(mid) == entering) hi = mid;
                    else lo = mid;
                }
                return (lo + hi) * .5f;
            }
        }

        private static RoadBridgeStyle AutomaticBridgeStyle(CubicBezier3D span, float radius, ContinuousHeightmap terrain, float halfWidth)
        {
            if (SupportsBridgeStyle(RoadBridgeStyle.ConcreteGirder, span.Length, radius)) return RoadBridgeStyle.ConcreteGirder;
            if (SupportsBridgeStyle(RoadBridgeStyle.SteelArch, span.Length, radius)) return RoadBridgeStyle.SteelArch;
            const RoadBridgeStyle cable = RoadBridgeStyle.TwinTowerCableStayed;
            return SupportsBridgeStyle(cable, span.Length, radius) && TowerFootprintsFit(span, terrain, halfWidth)
                ? cable : RoadBridgeStyle.Legacy;
        }

        private static bool TowerFootprintsFit(CubicBezier3D span, ContinuousHeightmap terrain, float halfWidth)
        {
            var design = new RoadBridgeDesign(RoadBridgeStyle.TwinTowerCableStayed, 0, 1, span.Length);
            return !TowerInChannel(design, span.P0, span.P1 - span.P0, halfWidth, terrain, start: true) &&
                !TowerInChannel(design, span.P3, span.P3 - span.P2, halfWidth, terrain, start: false);
        }

        internal static (int Min, int Max, int RadiusFactor) BridgeStyleLimits(RoadBridgeStyle style) => style switch
        {
            RoadBridgeStyle.ConcreteGirder => (0, 44, 0),
            RoadBridgeStyle.SteelTruss => (35, 100, 2),
            RoadBridgeStyle.SteelArch => (28, 165, 1),
            RoadBridgeStyle.TwinTowerCableStayed => (120, 280, 2),
            _ => (0, 0, 0)
        };

        private static BridgeStyleFit ClassifyBridgeSpan(RoadBridgeStyle style, float length, float radius)
        {
            var limits = BridgeStyleLimits(style);
            if (length < limits.Min) return BridgeStyleFit.ShortSpan;
            if (length > limits.Max) return BridgeStyleFit.LongSpan;
            return radius < length * limits.RadiusFactor ? BridgeStyleFit.TightCurve : BridgeStyleFit.Fits;
        }

        private static bool SupportsBridgeStyle(RoadBridgeStyle style, float length, float radius) =>
            RoadBridgeDesign.IsSelectable(style) && ClassifyBridgeSpan(style, length, radius) == BridgeStyleFit.Fits;

        internal static BridgeStyleFit InspectBridgeAlignment(ContinuousHeightmap terrain, in RoadBuildRequest request)
        {
            if (terrain == null || !terrain.IsLand(request.Curve.P0.X, request.Curve.P0.Z) ||
                !terrain.IsLand(request.Curve.P3.X, request.Curve.P3.Z)) return BridgeStyleFit.NoCrossing;
            var spans = FindRiverSpans(request.Curve, terrain, request.BridgeStyle,
                RoadProfile.Get(request.Kind, request.LaneFlags).HalfWidth);
            if (spans == null) return BridgeStyleFit.NoCrossing;
            foreach (var span in spans)
                if (span.Fit != BridgeStyleFit.Fits) return span.Fit;
            return BridgeStyleFit.Fits;
        }

        private static readonly float[] BridgeAlignmentMoves = { 4f, 10f, 20f, 32f, 48f, 64f };
        private static readonly float[] BridgeAlignmentBends = { 1f, .65f, .3f, 0f };

        internal static bool TryAlignRiverBridge(RoadNetworkV2 network, ContinuousHeightmap terrain,
            RoadBuildRequest request, float lockedLength, out RoadBuildPlan plan, out RoadBuildFailure failure)
        {
            plan = null;
            failure = RoadBuildFailure.BridgeStyleDoesNotFit;
            if (terrain == null || !RoadBridgeDesign.IsSelectable(request.BridgeStyle) ||
                !float.IsFinite(request.Curve.Length) || request.Curve.Length < 1f) return false;
            var original = request.Curve;
            bool freeStart = !request.StartNode.IsValid && !request.StartSplitEdge.IsValid;
            bool freeEnd = !request.EndNode.IsValid && !request.EndSplitEdge.IsValid;
            var along = XZ(original.P3 - original.P0).Normalized;
            if (along.LengthSq == 0) return false;
            var side = along.PerpRight;
            var curveOffset1 = XZ(original.P1 - original.P0 - (original.P3 - original.P0) / 3f);
            var curveOffset2 = XZ(original.P2 - original.P3 + (original.P3 - original.P0) / 3f);
            RoadBuildPlan accepted = null;
            RoadBuildFailure lastFailure = failure;
            int remainingQuotes = 40;

            if ((InspectBridgeAlignment(terrain, request) == BridgeStyleFit.Fits && Accept(request)) ||
                TryRoute(original.P0, original.P3))
            {
                plan = accepted;
                failure = RoadBuildFailure.None;
                return true;
            }

            // First keep both picked points. If that fails, probe small moves on dry land
            // in both longitudinal and lateral directions, without moving existing connections.
            foreach (float metres in BridgeAlignmentMoves)
            {
                if ((!freeStart && !freeEnd) || remainingQuotes <= 0) break;
                for (int i = 0; i < 8; i++)
                {
                    float angle = MathF.PI * i / 4f;
                    Vec2 offset = (along * MathF.Cos(angle) + side * MathF.Sin(angle)) * metres;
                    if ((freeEnd && TryRoute(original.P0, Move(original.P3, offset))) ||
                        (freeStart && TryRoute(Move(original.P0, offset * -1f), original.P3)) ||
                        (freeStart && freeEnd && TryRoute(Move(original.P0, offset * -1f), Move(original.P3, offset))))
                    {
                        plan = accepted;
                        failure = RoadBuildFailure.None;
                        return true;
                    }
                }
            }
            failure = lastFailure;
            return false;

            Vec3 Move(Vec3 point, Vec2 offset)
            {
                float x = point.X + offset.X, z = point.Z + offset.Z;
                return new Vec3(x, terrain.SampleHeight(x, z), z);
            }

            bool TryRoute(Vec3 start, Vec3 end)
            {
                var displacement = end - start;
                var direction = XZ(displacement).Normalized;
                if (direction.LengthSq == 0 || remainingQuotes <= 0 ||
                    !Inside(start) || !Inside(end) ||
                    !terrain.IsLand(start.X, start.Z) || !terrain.IsLand(end.X, end.Z)) return false;
                var perpendicular = direction.PerpRight;
                float scale = XZ(displacement).Length / XZ(original.P3 - original.P0).Length;
                var offset1 = Rotate(curveOffset1);
                var offset2 = Rotate(curveOffset2);
                foreach (float bend in BridgeAlignmentBends)
                {
                    if (bend != 1f && curveOffset1.LengthSq + curveOffset2.LengthSq < .0001f) break;
                    var candidate = request;
                    candidate.ElevationOffset = 0f;
                    candidate.Curve = new CubicBezier3D(start, start + displacement / 3 + offset1 * bend,
                        end - displacement / 3 + offset2 * bend, end);
                    if (InspectBridgeAlignment(terrain, candidate) == BridgeStyleFit.Fits && Accept(candidate)) return true;
                }
                return false;

                Vec3 Rotate(Vec2 offset)
                {
                    var value = (direction * Vec2.Dot(offset, along) + perpendicular * Vec2.Dot(offset, side)) * scale;
                    return new Vec3(value.X, 0f, value.Z);
                }
            }

            bool Inside(Vec3 point) => point.X >= 0 && point.Z >= 0 && point.X <= terrain.WorldSize && point.Z <= terrain.WorldSize;

            bool Accept(RoadBuildRequest candidate)
            {
                if (remainingQuotes-- <= 0) return false;
                if (!QuoteRoad(network, terrain, candidate, out var quote))
                {
                    lastFailure = quote.Failure;
                    return false;
                }
                if (lockedLength > 0 && Math.Abs(quote.MeasuredLength - lockedLength) > .15f) return false;
                if (quote.BridgeStyle != request.BridgeStyle || quote.BridgeLength <= 0) return false;
                accepted = quote;
                return true;
            }
        }

        private static float BridgeCostFactor(RoadBridgeStyle style) => style switch
        {
            RoadBridgeStyle.ConcreteGirder => .35f,
            RoadBridgeStyle.SteelTruss => .70f,
            RoadBridgeStyle.SteelArch => .9f,
            RoadBridgeStyle.TwinTowerCableStayed => 1.45f,
            _ => 0f
        };

        private static bool TowerInChannel(RoadBridgeDesign design, Vec3 point, Vec3 tangent, float width,
            ContinuousHeightmap terrain, bool start)
        {
            if (terrain == null || design.Style != RoadBridgeStyle.TwinTowerCableStayed ||
                (start ? design.From != 0f : design.To != 1f)) return false;
            var direction = XZ(tangent).Normalized;
            var tower = XZ(point) + direction * (start ? -RoadBridgeDesign.TowerSetback : RoadBridgeDesign.TowerSetback);
            var right = direction.PerpRight * (width + RoadBridgeDesign.TowerOffset);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = tower.X + side * right.X;
                float z = tower.Z + side * right.Z;
                for (int i = -1; i <= 1; i++)
                    for (int j = -1; j <= 1; j++)
                        if (terrain.WaterDepth(x + i * .8f, z + j * .8f) >= HarborDockV2.NavigationDepth) return true;
            }
            return false;
        }

        private static bool BridgeStructureBlocked(RoadBridgeDesign design, float progress, Vec3 point, Vec3 tangent,
            float width, ContinuousHeightmap terrain, Func<Vec3, float, bool> blocked)
        {
            if (blocked == null) return false;
            float height = design.StructureHeight(progress);
            if (height <= .25f) return false;
            bool tower = design.Style == RoadBridgeStyle.TwinTowerCableStayed && (progress == 0f || progress == 1f);
            float offset = width + (tower ? RoadBridgeDesign.TowerOffset : RoadBridgeDesign.StructureOffset);
            var direction = XZ(tangent).Normalized;
            var right = direction.PerpRight * offset;
            if (tower)
            {
                var bankOffset = direction * (progress == 0f ? -RoadBridgeDesign.TowerSetback : RoadBridgeDesign.TowerSetback);
                point = new Vec3(point.X + bankOffset.X, point.Y, point.Z + bankOffset.Z);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                float x = point.X + side * right.X;
                float z = point.Z + side * right.Z;
                float bottom = tower && terrain != null ? Math.Min(0, terrain.SampleHeight(x, z) - point.Y) : 0;
                for (float y = height; y >= bottom; y -= 1f)
                    if (blocked(new Vec3(x, point.Y + y, z), tower ? 1f : .5f)) return true;
                if (blocked(new Vec3(x, point.Y + bottom, z), tower ? 1f : .5f)) return true;
            }
            return (tower || design.Style == RoadBridgeStyle.SteelTruss) && blocked(new Vec3(point.X, point.Y + height, point.Z), width);
        }

        internal static float DeckThickness(RoadBridgeStyle style) =>
            style == RoadBridgeStyle.ConcreteGirder ? ConcreteDeckThickness : BridgeDeckThickness;

        private static float RiverDeckFloor(ContinuousHeightmap terrain, Vec3 point, float depth, RoadBridgeStyle style)
        {
            float thickness = DeckThickness(style);
            return terrain.SampleWaterElevation(point.X, point.Z) +
                (depth >= HarborDockV2.NavigationDepth - .15f ? NavigationClearance + thickness + .10f :
                    Math.Clamp((depth - .20f) / .8f, 0, 1) * (.60f + thickness));
        }

        private static CubicBezier3D ArchOverWater(CubicBezier3D road, ContinuousHeightmap terrain,
            List<RiverSpan> spans, out float deckTarget)
        {
            deckTarget = float.NegativeInfinity;
            float lift = 0;
            int count = Math.Max(8, (int)MathF.Ceiling(road.Length));
            int spanIndex = 0;
            for (int i = 1; i < count; i++)
            {
                float t = i / (float)count;
                var p = road.Evaluate(t);
                float depth = terrain.WaterDepth(p.X, p.Z);
                float required;
                if (spans == null)
                {
                    if (depth < HarborDockV2.NavigationDepth - .15f) continue;
                    required = NavigationClearance + BridgeDeckThickness + .06f;
                }
                else
                {
                    if (depth <= .20f) continue;
                    while (spanIndex + 1 < spans.Count && t > spans[spanIndex].To) spanIndex++;
                    var span = spans[spanIndex];
                    if (t < span.From || t > span.To) continue;
                    required = RiverDeckFloor(terrain, p, depth, span.Style);
                    deckTarget = Math.Max(deckTarget, required);
                }
                // Both inner controls have a combined cubic weight of 3t(1-t).
                lift = Math.Max(lift, (required - p.Y) / (3 * t * (1 - t)));
            }
            if (lift <= 0) return road;
            Vec3 crown = new Vec3(0, lift, 0);
            return new CubicBezier3D(road.P0, road.P1 + crown, road.P2 + crown, road.P3);
        }

        private readonly struct RiverGradeSample
        {
            internal readonly float GradeLimit, DeckFloor;
            internal RiverGradeSample(float gradeLimit, float deckFloor) => (GradeLimit, DeckFloor) = (gradeLimit, deckFloor);
        }

        private const int MaxRiverGradeSteps = 256;

        private static bool TryFitRiverGrade(CubicBezier3D road, ContinuousHeightmap terrain, List<RiverSpan> spans,
            float maxGrade, bool adjustStart, bool adjustEnd, out CubicBezier3D fitted)
        {
            int count = Math.Clamp((int)Math.Ceiling(road.Length), 32, MaxRiverGradeSteps);
            Span<RiverGradeSample> samples = stackalloc RiverGradeSample[count + 1];
            int spanIndex = 0;
            for (int i = 0; i <= count; i++)
            {
                float t = i / (float)count;
                float limit = XZ(road.Derivative(t)).Length * maxGrade * .985f;
                while (spanIndex + 1 < spans.Count && t > spans[spanIndex].To) spanIndex++;
                var span = spans[spanIndex];
                float floor = float.NegativeInfinity;
                if (t >= span.From && t <= span.To)
                {
                    var point = road.Evaluate(t);
                    float depth = terrain.WaterDepth(point.X, point.Z);
                    if (depth > .20f) floor = RiverDeckFloor(terrain, point, depth, span.Style);
                }
                samples[i] = new RiverGradeSample(limit, floor);
            }

            // Prefer an alignment that keeps the two bank elevations. If there is no such grade,
            // search small independent cut/fill corrections on free land ends only.
            if (FitRiverControls(road, samples, maxGrade, 0, 0, out fitted)) return true;
            const float step = .5f;
            int steps = (int)(RoadProfile.DefaultGradingEmbankment / step);
            for (int effort = 1; effort <= (adjustStart && adjustEnd ? 2 : 1) * steps; effort++)
                for (int a = adjustStart ? -steps : 0; a <= (adjustStart ? steps : 0); a++)
                {
                    int b = effort - Math.Abs(a);
                    if (b < 0 || b > steps || b != 0 && !adjustEnd) continue;
                    if (FitRiverControls(road, samples, maxGrade, a * step, b * step, out fitted) ||
                        b != 0 && FitRiverControls(road, samples, maxGrade, a * step, -b * step, out fitted))
                        return true;
                }
            fitted = default;
            return false;
        }

        private static bool FitRiverControls(CubicBezier3D road, ReadOnlySpan<RiverGradeSample> samples,
            float maxGrade, float startChange, float endChange, out CubicBezier3D fitted)
        {
            fitted = default;
            float start = road.P0.Y + startChange, end = road.P3.Y + endChange;
            float range = road.Length * maxGrade;
            if (Math.Abs(end - start) > range) return false;
            // Each sampled parameter contributes at most three half-plane constraints on
            // the two inner control heights. Clipping adds at most one vertex per constraint.
            int capacity = 3 * samples.Length + 4;
            Span<Vec2> polygon = stackalloc Vec2[capacity];
            Span<Vec2> clipped = stackalloc Vec2[capacity];
            polygon[0] = new Vec2(-range, -range);
            polygon[1] = new Vec2(range, -range);
            polygon[2] = new Vec2(range, range);
            polygon[3] = new Vec2(-range, range);
            int count = 4;
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)(samples.Length - 1), u = 1 - t;
                float limit = samples[i].GradeLimit;
                float d1 = 3 * u * (1 - 3 * t), d2 = 3 * t * (2 - 3 * t);
                if (!Clip(new Vec2(d1, d2), limit - (end - start), ref polygon, ref clipped, ref count) ||
                    !Clip(new Vec2(-d1, -d2), limit + (end - start), ref polygon, ref clipped, ref count)) return false;
                float floor = samples[i].DeckFloor;
                if (!float.IsFinite(floor)) continue;
                var weights = new Vec2(3 * u * u * t, 3 * u * t * t);
                if (!Clip(weights * -1, start + (end - start) * t - floor, ref polygon, ref clipped, ref count)) return false;
            }
            // Use the feasible controls nearest a uniform grade, avoiding an unnecessarily high crown.
            Vec2 controls = default;
            float nearest = float.PositiveInfinity;
            bool containsOrigin = true;
            for (int i = 0; i < count; i++)
            {
                Vec2 a = polygon[i], b = polygon[(i + 1) % count], delta = b - a;
                if (delta.X * a.Z - delta.Z * a.X > 0) containsOrigin = false;
                float fraction = delta.LengthSq > 0 ? Math.Clamp(-Vec2.Dot(a, delta) / delta.LengthSq, 0, 1) : 0;
                var candidate = a + delta * fraction;
                if (candidate.LengthSq >= nearest) continue;
                controls = candidate;
                nearest = candidate.LengthSq;
            }
            if (containsOrigin) controls = default;
            fitted = new CubicBezier3D(AtY(road.P0, start), AtY(road.P1, start + (end - start) / 3 + controls.X),
                AtY(road.P2, end - (end - start) / 3 + controls.Z), AtY(road.P3, end));
            return fitted.MaxGrade() <= maxGrade;

            static Vec3 AtY(Vec3 p, float y) => new Vec3(p.X, y, p.Z);
            static bool Clip(Vec2 normal, float bound, ref Span<Vec2> input, ref Span<Vec2> output, ref int points)
            {
                int next = 0;
                Vec2 previous = input[points - 1];
                float before = Vec2.Dot(previous, normal) - bound;
                for (int i = 0; i < points; i++)
                {
                    Vec2 point = input[i];
                    float value = Vec2.Dot(point, normal) - bound;
                    if (value > 0 && before < 0 || value < 0 && before > 0)
                        output[next++] = previous + (point - previous) * (before / (before - value));
                    if (value <= 0) output[next++] = point;
                    previous = point;
                    before = value;
                }
                var swap = input;
                input = output;
                output = swap;
                points = next;
                return points != 0;
            }
        }

        private static bool CrossesNavigableWater(CubicBezier3D curve, ContinuousHeightmap terrain)
        {
            int steps = Math.Max(1, (int)MathF.Ceiling(curve.Length / 2f));
            for (int i = 0; i <= steps; i++)
            {
                var p = curve.Evaluate(i / (float)steps);
                if (terrain.WaterDepth(p.X, p.Z) >= HarborDockV2.NavigationDepth) return true;
            }
            return false;
        }

        private static bool TryMakeLanding(CubicBezier3D curve, ContinuousHeightmap terrain, RoadProfile profile,
            out float t, out CubicBezier3D descent, out CubicBezier3D landing)
        {
            t = 1;
            descent = landing = default;
            if (Math.Abs(curve.P3.Y - terrain.SampleHeight(curve.P3.X, curve.P3.Z)) > .25f) return false;

            for (float run = Math.Min(24f, curve.Length * .2f); run >= 2; run *= .5f)
            {
                t = curve.ParameterAtDistance(curve.Length - run);
                curve.Split(t, out var a, out var b);
                var point = OnTerrain(a.P3);
                if (!terrain.IsLand(point.X, point.Z)) continue;
                var normal = terrain.SampleNormal(point.X, point.Z);
                descent = new CubicBezier3D(a.P0, AtY(a.P1, a.P0.Y), AtTangent(a.P2), point);
                landing = new CubicBezier3D(point, AtTangent(b.P1), OnTerrain(b.P2), b.P3);
                if (Shape(descent, profile) == RoadBuildFailure.None && Shape(landing, profile) == RoadBuildFailure.None) return true;

                Vec3 AtTangent(Vec3 p) => AtY(p, point.Y - (normal.X * (p.X - point.X) + normal.Z * (p.Z - point.Z)) / normal.Y);
            }
            return false;

            Vec3 OnTerrain(Vec3 p) => AtY(p, terrain.SampleHeight(p.X, p.Z));
            static Vec3 AtY(Vec3 p, float y) => new Vec3(p.X, y, p.Z);
        }

        private static List<int> Ordered(RoadBuildPlan plan)
        {
            var list = new List<int>();
            for (int i = 0; i < plan.Joints.Count; i++) list.Add(i);
            list.Sort((x, y) => plan.Joints[x].T.CompareTo(plan.Joints[y].T));
            return list;
        }

        private static CubicBezier3D Section(CubicBezier3D curve, float lo, float hi, Vec3 start, Vec3 end)
        {
            if (hi < 1) curve.Split(hi, out curve, out _);
            if (lo > 0) curve.Split(lo / hi, out _, out curve);
            return new CubicBezier3D(start, curve.P1 + (start - curve.P0), curve.P2 + (end - curve.P3), end);
        }


        private static void GradeTouchedJunctions(RoadNetworkV2 network, ContinuousHeightmap terrain, RoadBuildPlan plan, List<HeightEdit> edits)
        {
            if (terrain == null || plan == null) return;
            var visited = new HashSet<EntityId>();
            var nearby = new List<EntityId>();
            for (int i = 0; i < plan.Joints.Count; i++)
            {
                var pt = plan.Joints[i].Point;
                network.QueryNodesInRadius(new Vec2(pt.X, pt.Z), 0.25f, nearby);
                for (int j = 0; j < nearby.Count; j++)
                    if (visited.Add(nearby[j]))
                        GradeJunctionNode(network, terrain, nearby[j], edits);
            }
        }

        // The grading disk at a short connector's end can fill across the downhill
        // approach. Keep its existing bed where that fill would rise above the road.
        private static void PreserveApproach(RoadNetworkV2 network, ContinuousHeightmap terrain,
            RoadEdge join, EntityId node, List<HeightEdit> edits)
        {
            var ids = network.ConnectedEdges(node);
            if (ids.Count != 2 || !network.TryGetEdge(ids[0] == join.Id ? ids[1] : ids[0], out var approach) ||
                approach.Kind != join.Kind || approach.Elevation != RoadElevationMode.Ground ||
                RoadProfile.Get(approach).HalfWidth != RoadProfile.Get(join).HalfWidth) return;
            bool start = node == approach.StartNode;
            var origin = XZ(start ? approach.Curve.P0 : approach.Curve.P3);
            var axis = XZ(approach.Curve.Tangent(start ? 0 : 1)).Normalized * (start ? 1 : -1);
            var incoming = XZ(join.Curve.Tangent(node == join.StartNode ? 0 : 1)).Normalized * (node == join.StartNode ? -1 : 1);
            if (Vec2.Dot(axis, incoming) < MathF.Cos(MinIntersectionAngleDeg * MathF.PI / 180)) return;
            float width = RoadProfile.Get(approach).GetGradingHalfWidth();
            for (int i = edits.Count - 1; i >= 0; i--)
            {
                var edit = edits[i];
                if (edit.NewHeight <= edit.OldHeight) continue;
                var point = new Vec2(edit.VertexIndex / terrain.VertexResolution,
                    edit.VertexIndex % terrain.VertexResolution) * terrain.VertexSpacing;
                if (Vec2.Dot(point - origin, axis) <= 0) continue;
                approach.Curve.ClosestPoint(point, out float t, out float distanceSq);
                if (distanceSq > width * width || edit.NewHeight <= approach.Curve.Evaluate(t).Y) continue;
                terrain.SetHeight(edit.VertexIndex, edit.OldHeight);
                edits.RemoveAt(i);
            }
        }

        internal static void GradeJunctionNode(RoadNetworkV2 network, ContinuousHeightmap terrain, EntityId nodeId, List<HeightEdit> edits)
        {
            if (!nodeId.IsValid || !network.TryGetNode(nodeId, out _)) return;
            var connected = network.ConnectedEdges(nodeId);
            if (connected.Count < 2) return;
            for (int i = 0; i < connected.Count; i++)
                if (!network.TryGetEdge(connected[i], out var e) || e.Elevation != RoadElevationMode.Ground)
                    return;

            // Visual continuity at shallow turns must not change the grading footprint.
            var g = JunctionSolver.SolveForRendering(network, nodeId, terrain, joinRibbons: false);
            var extra = new List<HeightEdit>();
            if (g.Kind == JunctionKind.Bend && g.Arms != null && g.Arms.Length > 0)
            {
                int steps = Math.Max(4, g.Bend.Segments(g.Arms[0].HalfWidth));
                var arc = new Vec3[steps + 1];
                for (int i = 0; i <= steps; i++)
                    arc[i] = g.Bend.Point(i / (float)steps, 0f);
                TerrainCutAndFill.ApplyRoadGrading(terrain, arc, g.Arms[0].HalfWidth + RoadProfile.DefaultGradingMargin,
                    RoadProfile.DefaultGradingEmbankment, extra, apply: true);
            }
            else if (g.OuterPolygon != null && g.OuterPolygon.Length >= 3)
            {
                TerrainCutAndFill.ApplyPolygonGrading(terrain, g.OuterPolygon, RoadProfile.DefaultGradingMargin,
                    RoadProfile.DefaultGradingEmbankment, extra, apply: true);
            }
            MergeGradingEdits(edits, extra);
        }

        internal static void MergeGradingEdits(List<HeightEdit> edits, List<HeightEdit> extra)
        {
            if (extra.Count == 0) return;
            var indexMap = new Dictionary<int, int>(edits.Count + extra.Count);
            for (int i = 0; i < edits.Count; i++) indexMap[edits[i].VertexIndex] = i;
            for (int i = 0; i < extra.Count; i++)
            {
                var e = extra[i];
                if (indexMap.TryGetValue(e.VertexIndex, out int existing))
                    edits[existing] = new HeightEdit(e.VertexIndex, edits[existing].OldHeight, e.NewHeight);
                else
                {
                    indexMap[e.VertexIndex] = edits.Count;
                    edits.Add(e);
                }
            }
            for (int i = edits.Count - 1; i >= 0; i--)
                if (edits[i].OldHeight == edits[i].NewHeight)
                    edits.RemoveAt(i);
        }

        private static void ApplyPlanGrading(RoadBuildPlan plan, ContinuousHeightmap terrain, List<HeightEdit> edits, bool apply = true)
        {
            if (!plan.HasGrading) return;
            float width = RoadProfile.Get(plan.BuiltKind, plan.LaneFlags).GetGradingHalfWidth();
            List<HeightEdit> extra = null;
            Func<Vec2, bool> protect = null;
            if (plan.RampHighway.Id.IsValid)
            {
                // Include the neighbouring grid samples used to interpolate the pavement.
                width += terrain.VertexSpacing;
                protect = point => UnderHighway(plan.RampHighway, point) || UnderHighway(plan.RampOtherHighway, point);
            }
            Apply(plan.GradingRuns, false);
            Apply(plan.DeckCutRuns, true);

            void Apply(List<Vec3[]> runs, bool cutOnly)
            {
                if (runs == null) return;
                foreach (var run in runs)
                {
                    if (edits.Count == 0)
                        TerrainCutAndFill.ApplyRoadGrading(terrain, run, width, RoadProfile.DefaultGradingEmbankment, edits, apply,
                            cutOnly: cutOnly, protect: protect);
                    else
                    {
                        extra ??= new List<HeightEdit>();
                        TerrainCutAndFill.ApplyRoadGrading(terrain, run, width, RoadProfile.DefaultGradingEmbankment, extra, apply,
                            cutOnly: cutOnly, protect: protect);
                        MergeGradingEdits(edits, extra);
                    }
                }
            }
        }

        private static bool UnderHighway(RoadEdge edge, Vec2 point) =>
            edge.Id.IsValid && WithinRoadFootprint(edge.Curve, RoadProfile.Get(edge).HalfWidth, point);

        internal static bool WithinRoadFootprint(CubicBezier3D curve, float halfWidth, Vec2 point)
        {
            curve.ClosestPoint(point, out _, out float distanceSq);
            return distanceSq <= halfWidth * halfWidth;
        }

        public static bool CommitRoad(RoadNetworkV2 network, ContinuousHeightmap terrain, in RoadBuildPlan plan, out RoadBuildUndoRecord undo)
        {
            undo = null;
            if (plan == null || !plan.IsValid || network != plan.Owner || terrain != plan.Terrain || network.Version != plan.Version ||
                !QuoteRoad(network, terrain, plan.Request, out var p) || p.EstimatedCost != plan.EstimatedCost || p.Elevation != plan.Elevation) return false;
            RoadBuildUndoRecord record = null;
            network.Execute(n =>
            {
                record = new RoadBuildUndoRecord(n);
                record.FirstNewEdge = ApplyRoadGeometry(n, p);
                if (p.HasGrading)
                {
                    var edits = new List<HeightEdit>();
                    ApplyPlanGrading(p, terrain, edits);
                    if (p.GradingRuns != null) GradeTouchedJunctions(n, terrain, p, edits);
                    if (p.Pieces.Count == 1 && p.Request.StartNode.IsValid && p.Request.EndNode.IsValid &&
                        p.BuiltKind is RoadKind.Street or RoadKind.Boulevard or RoadKind.Avenue &&
                        n.TryGetEdge(record.FirstNewEdge, out var join) && join.Elevation == RoadElevationMode.Ground &&
                        join.Length < 2 * RoadProfile.Get(join).HalfWidth &&
                        n.ConnectedEdges(join.StartNode).Count == 2 && n.ConnectedEdges(join.EndNode).Count == 2)
                    {
                        PreserveApproach(n, terrain, join, join.StartNode, edits);
                        PreserveApproach(n, terrain, join, join.EndNode, edits);
                    }
                    if (edits.Count > 0) n.AttachGrading(terrain, new TerrainPatchDiff(edits));
                }
            });
            undo = record; return true;
        }

        public static CubicBezier3D OffsetParallelCurve(CubicBezier3D center, float lateralOffset, bool reverse, ContinuousHeightmap terrain = null)
        {
            var chord = XZ(center.P3 - center.P0);
            var fallback = chord.LengthSq > 1e-8f ? chord.Normalized : new Vec2(1f, 0f);
            var r0 = NormalRight(XZ(center.Tangent(0f)), fallback);
            var r1 = NormalRight(XZ(center.Derivative(1f / 3f)), fallback);
            var r2 = NormalRight(XZ(center.Derivative(2f / 3f)), fallback);
            var r3 = NormalRight(XZ(center.Tangent(1f)), fallback);

            var q0 = center.P0 + new Vec3(r0.X * lateralOffset, 0f, r0.Z * lateralOffset);
            var q1 = center.P1 + new Vec3(r1.X * lateralOffset, 0f, r1.Z * lateralOffset);
            var q2 = center.P2 + new Vec3(r2.X * lateralOffset, 0f, r2.Z * lateralOffset);
            var q3 = center.P3 + new Vec3(r3.X * lateralOffset, 0f, r3.Z * lateralOffset);

            if (terrain != null)
            {
                float lift0 = center.P0.Y - terrain.SampleHeight(center.P0.X, center.P0.Z);
                float lift3 = center.P3.Y - terrain.SampleHeight(center.P3.X, center.P3.Z);
                q0 = new Vec3(q0.X, terrain.SampleHeight(q0.X, q0.Z) + lift0, q0.Z);
                q3 = new Vec3(q3.X, terrain.SampleHeight(q3.X, q3.Z) + lift3, q3.Z);
                q1 = new Vec3(q1.X, q0.Y + (q3.Y - q0.Y) / 3f, q1.Z);
                q2 = new Vec3(q2.X, q0.Y + (q3.Y - q0.Y) * (2f / 3f), q2.Z);
            }

            return reverse ? new CubicBezier3D(q3, q2, q1, q0) : new CubicBezier3D(q0, q1, q2, q3);

            static Vec2 NormalRight(Vec2 tangent, Vec2 fallbackDir)
            {
                var dir = tangent.LengthSq > 1e-8f ? tangent.Normalized : fallbackDir;
                return dir.PerpRight;
            }
        }

        public static bool QuoteParallelRoad(RoadNetworkV2 network, ContinuousHeightmap terrain, in RoadBuildRequest req,
            float spacing, bool oppositeDirection, out ParallelRoadBuildPlan plan)
        {
            plan = new ParallelRoadBuildPlan
            {
                Owner = network,
                Terrain = terrain,
                Version = network?.Version ?? -1,
                Request = req,
                Spacing = spacing,
                OppositeDirection = oppositeDirection
            };
            if (network == null || !float.IsFinite(spacing) || spacing < MinParallelSpacing || spacing > MaxParallelSpacing ||
                !float.IsFinite(req.Curve.Length) || req.Curve.Length < 1f)
            {
                plan.Failure = RoadBuildFailure.InvalidTarget;
                return false;
            }

            float half = spacing * 0.5f;
            var rightReq = req;
            rightReq.Curve = OffsetParallelCurve(req.Curve, half, reverse: false, terrain);
            rightReq.StartNode = default;
            rightReq.EndNode = default;
            rightReq.StartSplitEdge = default;
            rightReq.EndSplitEdge = default;
            rightReq.Budget = null;

            var leftReq = req;
            leftReq.Curve = OffsetParallelCurve(req.Curve, -half, reverse: oppositeDirection, terrain);
            leftReq.StartNode = default;
            leftReq.EndNode = default;
            leftReq.StartSplitEdge = default;
            leftReq.EndSplitEdge = default;
            leftReq.Budget = null;

            bool rightOk = QuoteRoad(network, terrain, rightReq, out var rightPlan);
            bool leftOk = QuoteRoad(network, terrain, leftReq, out var leftPlan);
            plan.Primary = rightPlan;
            plan.Secondary = leftPlan;

            if (!rightOk)
            {
                plan.Failure = rightPlan.Failure;
                return false;
            }
            if (!leftOk)
            {
                plan.Failure = leftPlan.Failure;
                return false;
            }
            float width = RoadProfile.Get(rightPlan.BuiltKind, rightPlan.LaneFlags).HalfWidth +
                RoadProfile.Get(leftPlan.BuiltKind, leftPlan.LaneFlags).HalfWidth;
            foreach (var primary in rightPlan.Pieces)
                foreach (var secondary in leftPlan.Pieces)
                    if (HasFootprintConflict(primary, secondary, width, 2f) || HasFootprintConflict(secondary, primary, width, 2f))
                    {
                        plan.Failure = RoadBuildFailure.RoadFootprintOverlap;
                        return false;
                    }
            if (req.Budget.HasValue && req.Budget.Value < plan.EstimatedCost)
            {
                plan.Failure = RoadBuildFailure.InsufficientFunds;
                return false;
            }
            plan.Failure = RoadBuildFailure.None;
            return true;
        }

        public static bool CommitParallelRoad(RoadNetworkV2 network, ContinuousHeightmap terrain,
            ParallelRoadBuildPlan plan, out RoadBuildUndoRecord undo)
        {
            undo = null;
            if (plan == null || !plan.IsValid || network != plan.Owner || terrain != plan.Terrain ||
                network.Version != plan.Version ||
                !QuoteParallelRoad(network, terrain, plan.Request, plan.Spacing, plan.OppositeDirection, out var fresh) ||
                fresh.EstimatedCost != plan.EstimatedCost)
                return false;

            RoadBuildUndoRecord record = null;
            bool secondaryOk = true;
            network.Execute(n =>
            {
                record = new RoadBuildUndoRecord(n);
                record.FirstNewEdge = ApplyRoadGeometry(n, fresh.Primary);
                RoadBuildPlan liveSecondary = fresh.Secondary;
                if (fresh.Secondary.Cuts.Count > 0 || fresh.Primary.Cuts.Count > 0)
                {
                    if (!QuoteRoad(n, terrain, fresh.Secondary.Request, out liveSecondary))
                    {
                        secondaryOk = false;
                        return;
                    }
                }
                ApplyRoadGeometry(n, liveSecondary);
                if (terrain != null && (fresh.Primary.HasGrading || liveSecondary.HasGrading))
                {
                    var edits = new List<HeightEdit>();
                    ApplyPlanGrading(fresh.Primary, terrain, edits);
                    ApplyPlanGrading(liveSecondary, terrain, edits);
                    if (edits.Count > 0) n.AttachGrading(terrain, new TerrainPatchDiff(edits));
                }
            });

            if (!secondaryOk)
            {
                record?.Undo();
                return false;
            }
            undo = record;
            return true;
        }

        // Copy the affected arms by ID so the exact commit geometry can be rendered
        // without writing terrain, changing the live network or consuming any funds.
        internal static RoadNetworkV2 MakePreview(RoadBuildPlan plan, out HashSet<EntityId> contextEdges)
        {
            contextEdges = null;
            if (plan?.IsValid != true || plan.Owner.Version != plan.Version) return null;
            var source = plan.Owner;
            var preview = new RoadNetworkV2(source.WorldSize);
            var linked = new List<EntityId>();
            var relevant = new HashSet<EntityId>();
            foreach (var joint in plan.Joints)
            {
                if (!joint.Node.IsValid) continue;
                source.GetConnectedEdges(joint.Node, linked);
                foreach (var edge in linked) relevant.Add(edge);
            }
            foreach (var cut in plan.Cuts) relevant.Add(cut.Edge);
            HashSet<EntityId> context = null;
            foreach (var id in relevant)
            {
                source.TryGetEdge(id, out var edge);
                CopyEdge(edge);
                if (!JunctionSolver.TryGetRoundaboutCenter(source, edge, out _)) continue;
                context ??= new HashSet<EntityId>();
                AddContext(edge.StartNode, context);
                AddContext(edge.EndNode, context);
            }
            if (context != null)
                foreach (var id in context)
                    if (source.TryGetEdge(id, out var edge)) CopyEdge(edge);
            foreach (var joint in plan.Joints)
                if (joint.Node.IsValid) CopyNode(joint.Node);

            ApplyRoadGeometry(preview, plan);
            contextEdges = context;
            return preview;

            void AddContext(EntityId node, HashSet<EntityId> ids)
            {
                // Each ring arc shares its trim with the opposite mouth. Keep that mouth's
                // topology in the preview while leaving its unaffected ribbons in the live world.
                var adjacent = source.ConnectedEdges(node);
                for (int i = 0; i < adjacent.Count; i++)
                    if (!relevant.Contains(adjacent[i])) ids.Add(adjacent[i]);
            }

            void CopyEdge(in RoadEdge edge)
            {
                CopyNode(edge.StartNode);
                CopyNode(edge.EndNode);
                preview.RestoreEdge(edge);
            }

            void CopyNode(EntityId id)
            {
                if (preview.TryGetNode(id, out _)) return;
                source.TryGetNode(id, out var node);
                preview.RestoreNode(node);
            }
        }

        private static bool IsShallowConnection(Vec3 branch, Vec3 ring) =>
            MathF.Abs(Vec2.Dot(XZ(branch).Normalized, XZ(ring).Normalized)) >
                MathF.Cos(MinIntersectionAngleDeg * MathF.PI / 180f);

        private static bool HasShallowRingConnection(RoadNetworkV2 network, EntityId node, Vec3 branchTangent)
        {
            if (!node.IsValid) return false;
            var connected = network.ConnectedEdges(node);
            for (int i = 0; i < connected.Count; i++)
                if (network.TryGetEdge(connected[i], out var edge) && JunctionSolver.TryGetRoundaboutCenter(network, edge, out _) &&
                    IsShallowConnection(branchTangent, edge.Curve.Tangent(edge.StartNode == node ? 0f : 1f)))
                    return true;
            return false;
        }

        private static bool HasRoundaboutArc(RoadNetworkV2 network, EntityId node)
        {
            var connected = network.ConnectedEdges(node);
            for (int i = 0; i < connected.Count; i++)
                if (network.TryGetEdge(connected[i], out var edge) && JunctionSolver.TryGetRoundaboutCenter(network, edge, out _))
                    return true;
            return false;
        }

        private static EntityId ApplyRoadGeometry(RoadNetworkV2 n, RoadBuildPlan p)
        {
            var nodes = new EntityId[p.Joints.Count];
            for (int i = 0; i < nodes.Length; i++)
            {
                var j = p.Joints[i];
                bool isMapGate = (j.T <= EndTolerance && p.StartCreatesMapGate) ||
                    (j.T >= 1f - EndTolerance && p.EndCreatesMapGate);
                nodes[i] = j.Node.IsValid ? j.Node : n.AddNode(j.Point, hasTrafficLight: false, isMapGate: isMapGate);
            }
            var cuts = new List<(EntityId Edge, float T, int Joint)>(p.Cuts);
            cuts.Sort((a, b) => a.Edge != b.Edge ? a.Edge.CompareTo(b.Edge) : a.T.CompareTo(b.T));
            int k = 0;
            while (k < cuts.Count)
            {
                n.TryGetEdge(cuts[k].Edge, out var old);
                var splits = new List<(float T, EntityId Node)>();
                while (k < cuts.Count && cuts[k].Edge == old.Id)
                {
                    var cut = cuts[k++]; splits.Add((cut.T, nodes[cut.Joint]));
                }
                Replace(n, old, splits);
            }
            var order = Ordered(p);
            bool entersStart = false, entersEnd = false;
            bool reverse = p.BuiltKind == RoadKind.OneWay && (p.BuiltEditFlags & RoadEditFlags.ReverseOneWay) != 0;
            if (p.BuiltKind != RoadKind.Pedestrian)
                foreach (var lane in RoadProfile.Get(p.BuiltKind, p.LaneFlags, p.BuiltEditFlags).Lanes)
                {
                    if ((lane.AllowedAgents & RoadLaneAgents.AllVehicles) == 0) continue;
                    if (lane.Forward != reverse) entersEnd = true;
                    else entersStart = true;
                }
            EntityId first = default;
            for (int i = 0; i < p.Pieces.Count; i++)
            {
                var start = nodes[order[i]];
                var end = nodes[order[i + 1]];
                var flags = p.BuiltEditFlags;
                if (p.HighwayExit.HasValue)
                {
                    flags |= RoadEditFlags.ShapedHighwayRamp;
                    if (p.HighwayExit.Value && i == 0) flags |= RoadEditFlags.HighwayRampShoulderStart;
                    if (!p.HighwayExit.Value && i == p.Pieces.Count - 1) flags |= RoadEditFlags.HighwayRampShoulderEnd;
                }
                if (entersStart && HasRoundaboutArc(n, start)) flags |= RoadEditFlags.YieldStart;
                if (entersEnd && HasRoundaboutArc(n, end)) flags |= RoadEditFlags.YieldEnd;
                var edge = n.AddEdge(start, end, p.Pieces[i], p.BuiltKind, p.PieceElevations[i],
                    p.LaneFlags, flags, p.PieceBridges[i]);
                if (i == 0) first = edge;
            }
            return first;
        }

        private static void Replace(RoadNetworkV2 n, RoadEdge old, List<(float T, EntityId Node)> splits)
        {
            bool roundabout = JunctionSolver.TryGetRoundaboutCenter(n, old, out var center);
            float radius = roundabout ? (XZ(old.Curve.P0) - center).Length : 0f;
            var laneMasks = CaptureSplitLaneMasks(n, old);
            n.RemoveEdge(old.Id, false);
            splits.Add((1, old.EndNode));
            EntityId start = old.StartNode; float lo = 0;
            foreach (var cut in splits)
            {
                n.TryGetNode(start, out var a); n.TryGetNode(cut.Node, out var b);
                var curve = roundabout ? CircularArc(center, radius, a.Position, b.Position) :
                    Section(old.Curve, lo, cut.T, lo == 0 ? old.Curve.P0 : a.Position, cut.T == 1 ? old.Curve.P3 : b.Position);
                var flags = old.EditFlags;
                if (lo > 0) flags &= ~RoadEditFlags.HighwayRampShoulderStart;
                if (cut.T < 1) flags &= ~RoadEditFlags.HighwayRampShoulderEnd;
                if (lo > 0) flags &= ~RoundaboutStartFlags;
                if (cut.T < 1) flags &= ~RoundaboutEndFlags;
                if (roundabout) flags |= RoadEditFlags.NoCrosswalkStart | RoadEditFlags.NoCrosswalkEnd;
                var id = n.AddEdge(start, cut.Node, curve, old.Kind, old.Elevation, old.LaneFlags, flags, old.Bridge.Section(lo, cut.T));
                ApplySplitLaneMasks(n, id, laneMasks, keepsStart: lo == 0, keepsEnd: cut.T == 1);
                if (old.TrafficLoad != 0)
                {
                    n.TryGetEdge(id, out var child); child.TrafficLoad = old.TrafficLoad; n.UpdateEdge(child);
                }
                start = cut.Node; lo = cut.T;
            }
        }

        private static List<(int Lane, LaneTurnMask Mask, bool ReachesEnd)> CaptureSplitLaneMasks(RoadNetworkV2 n, in RoadEdge edge)
        {
            List<(int, LaneTurnMask, bool)> masks = null;
            var lanes = RoadProfile.Get(edge).Lanes;
            for (int lane = 0; lane < lanes.Length; lane++)
            {
                var mask = n.GetLaneTurnMask(edge.Id, lane);
                if (mask == LaneTurnMask.All) continue;
                masks ??= new List<(int, LaneTurnMask, bool)>();
                masks.Add((lane, mask, lanes[lane].Forward != edge.RunsInReverse));
            }
            return masks;
        }

        private static void ApplySplitLaneMasks(RoadNetworkV2 n, EntityId id,
            List<(int Lane, LaneTurnMask Mask, bool ReachesEnd)> masks, bool keepsStart, bool keepsEnd)
        {
            if (masks == null) return;
            // A turn mask belongs to the downstream junction of its lane.
            foreach (var mask in masks)
                if (mask.ReachesEnd ? keepsEnd : keepsStart)
                    n.SetLaneTurnMask(id, mask.Lane, mask.Mask);
        }

        internal static CubicBezier3D CircularArc(Vec2 center, float radius, Vec3 start, Vec3 end)
        {
            var radialA = (XZ(start) - center).Normalized;
            var radialB = (XZ(end) - center).Normalized;
            float sweep = MathF.Atan2(Vec2.Cross(radialA, radialB), Vec2.Dot(radialA, radialB));
            // A zero angular span cannot describe a full turn. Keep a sub-millimetre
            // seam finite instead of creating enormous handles from rounding noise.
            if (Vec2.DistanceSq(radialA, radialB) <= 1e-10f) return CubicBezier3D.Line(start, end);
            if (sweep <= 0f) sweep += 2f * MathF.PI;
            float handle = (4f / 3f) * MathF.Tan(sweep * .25f) * radius;
            var tangentA = radialA.PerpLeft;
            var tangentB = radialB.PerpLeft;
            return new CubicBezier3D(start, start + new Vec3(tangentA.X, 0, tangentA.Z) * handle,
                end - new Vec3(tangentB.X, 0, tangentB.Z) * handle, end);
        }

        private static Vec3 OnRoundaboutCircle(in RoadEdge ring, Vec2 center, Vec3 point)
        {
            float radius = (XZ(ring.Curve.P0) - center).Length;
            var projected = center + (XZ(point) - center).Normalized * radius;
            return new Vec3(projected.X, ring.Curve.P0.Y, projected.Z);
        }

        internal static bool TryBridgeNeighbor(RoadNetworkV2 network, in RoadEdge edge, bool forward, out RoadEdge neighbor)
        {
            neighbor = default;
            float boundary = forward ? edge.Bridge.To : edge.Bridge.From;
            if (forward ? boundary == 1f : boundary == 0f) return false;
            var node = forward ? edge.EndNode : edge.StartNode;
            foreach (var id in network.ConnectedEdges(node))
            {
                if (id == edge.Id || !network.TryGetEdge(id, out var candidate) ||
                    candidate.Elevation != RoadElevationMode.Bridge || candidate.Bridge.Style != edge.Bridge.Style ||
                    candidate.Bridge.SpanLength != edge.Bridge.SpanLength) continue;
                if (forward ? candidate.StartNode != node || candidate.Bridge.From != boundary || candidate.Bridge.To <= boundary
                    : candidate.EndNode != node || candidate.Bridge.To != boundary || candidate.Bridge.From >= boundary) continue;
                if (neighbor.Id.IsValid)
                {
                    neighbor = default;
                    return false;
                }
                neighbor = candidate;
            }
            return neighbor.Id.IsValid;
        }

        internal static RoadBuildFailure QuoteBridgeChange(RoadNetworkV2 network, ContinuousHeightmap terrain,
            EntityId id, RoadBridgeStyle style, Func<Vec3, float, bool> blocked, out int price, out List<RoadEdge> replacements)
        {
            replacements = null;
            price = 0;
            if (!network.TryGetEdge(id, out var selected) || selected.Elevation != RoadElevationMode.Bridge ||
                !RoadBridgeDesign.IsSelectable(style) || selected.Bridge.Style == style)
                return RoadBuildFailure.InvalidUpgrade;

            bool legacy = selected.Bridge.Style == RoadBridgeStyle.Legacy;
            if (legacy && !IsCompleteLegacyRiverBridge(selected.Curve, terrain))
                return RoadBuildFailure.BridgeSpanIncomplete;

            var piece = selected;
            while (!legacy && piece.Bridge.From > 0f)
            {
                if (!TryBridgeNeighbor(network, piece, false, out var previous)) return RoadBuildFailure.BridgeSpanIncomplete;
                piece = previous;
            }

            float length = legacy ? selected.Length : selected.Bridge.SpanLength;
            float cost = 0f;
            float factor = Math.Max(.15f, BridgeCostFactor(style) - BridgeCostFactor(selected.Bridge.Style));
            var upgraded = new List<RoadEdge>(4);
            var edges = new List<EntityId>(16);
            while (true)
            {
                if (!SupportsBridgeStyle(style, length, piece.Curve.MinHorizontalRadius()))
                    return RoadBuildFailure.BridgeStyleDoesNotFit;

                var updated = piece;
                updated.Bridge = RoadBridgeDesign.Restore(style, legacy ? 0f : piece.Bridge.From,
                    legacy ? 1f : piece.Bridge.To, length);
                var profile = RoadProfile.Get(piece);
                if (TowerInChannel(updated.Bridge, piece.Curve.P0, piece.Curve.P1 - piece.Curve.P0, profile.HalfWidth, terrain, start: true) ||
                    TowerInChannel(updated.Bridge, piece.Curve.P3, piece.Curve.P3 - piece.Curve.P2, profile.HalfWidth, terrain, start: false))
                    return RoadBuildFailure.BridgeTowerInChannel;

                float width = profile.HalfWidth + (style == RoadBridgeStyle.TwinTowerCableStayed ? 2f : .8f);
                network.QueryEdgesInBounds(piece.Curve.ComputeBounds2D(width), edges);
                int samples = Math.Max(2, (int)MathF.Ceiling(piece.Length));
                for (int i = 0; i <= samples; i++)
                {
                    float distance = piece.Length * i / samples;
                    piece.Curve.SampleAtDistance(distance, out var point, out var tangent);
                    if (terrain != null && terrain.WaterDepth(point.X, point.Z) >= HarborDockV2.NavigationDepth &&
                        point.Y - DeckThickness(style) < terrain.SampleWaterElevation(point.X, point.Z) + NavigationClearance - .02f)
                        return RoadBuildFailure.BridgeNavigationClearance;
                    float progress = updated.Bridge.Position(piece.Curve.ParameterAtDistance(distance));
                    if (BridgeStructureBlocked(updated.Bridge, progress, point, tangent, profile.HalfWidth, terrain, blocked))
                        return RoadBuildFailure.ObstacleBlocked;
                    foreach (var nearby in edges)
                    {
                        if (nearby == piece.Id || !network.TryGetEdge(nearby, out var other)) continue;
                        other.Curve.ClosestPoint(XZ(point), out float t, out float distSq);
                        float reach = width + RoadProfile.Get(other).HalfWidth;
                        if (distSq >= reach * reach) continue;
                        if ((t <= EndTolerance && (other.StartNode == piece.StartNode || other.StartNode == piece.EndNode)) ||
                            (t >= 1f - EndTolerance && (other.EndNode == piece.StartNode || other.EndNode == piece.EndNode))) continue;
                        float height = updated.Bridge.StructureHeight(progress);
                        float gap = other.Curve.Evaluate(t).Y - point.Y;
                        if (height > .01f && gap > .1f && gap < height + MinVerticalClearance)
                            return RoadBuildFailure.InsufficientClearance;
                    }
                }
                cost += piece.Length * profile.CostPerMeter * factor;
                upgraded.Add(updated);
                if (legacy || piece.Bridge.To == 1f) break;
                if (!TryBridgeNeighbor(network, piece, true, out var next)) return RoadBuildFailure.BridgeSpanIncomplete;
                piece = next;
            }
            price = (int)MathF.Ceiling(cost);
            replacements = upgraded;
            return RoadBuildFailure.None;
        }

        private static bool IsCompleteLegacyRiverBridge(CubicBezier3D curve, ContinuousHeightmap terrain)
        {
            if (terrain == null || terrain.WaterDepth(curve.P0.X, curve.P0.Z) >= HarborDockV2.NavigationDepth ||
                terrain.WaterDepth(curve.P3.X, curve.P3.Z) >= HarborDockV2.NavigationDepth) return false;
            bool crossedChannel = false, leftChannel = false;
            int steps = Math.Max(2, (int)MathF.Ceiling(curve.Length));
            for (int i = 1; i < steps; i++)
            {
                var point = curve.Evaluate(i / (float)steps);
                if (terrain.WaterDepth(point.X, point.Z) >= HarborDockV2.NavigationDepth)
                {
                    if (leftChannel) return false;
                    crossedChannel = true;
                }
                else if (crossedChannel) leftChannel = true;
            }
            return crossedChannel;
        }

        internal static RoadNetworkV2 MakeBridgeChangePreview(RoadNetworkV2 network, IReadOnlyList<RoadEdge> replacements)
        {
            if (replacements == null || replacements.Count == 0) return null;
            var preview = new RoadNetworkV2(network.WorldSize);
            foreach (var edge in replacements)
            {
                CopyNode(edge.StartNode);
                CopyNode(edge.EndNode);
                preview.RestoreEdge(edge);
            }
            return preview;

            void CopyNode(EntityId id)
            {
                if (!preview.TryGetNode(id, out _) && network.TryGetNode(id, out var node))
                    preview.RestoreNode(node);
            }
        }

        internal static RoadBuildUndoRecord ApplyBridgeChange(RoadNetworkV2 network, List<RoadEdge> replacements)
        {
            RoadBuildUndoRecord record = null;
            network.Execute(n =>
            {
                record = new RoadBuildUndoRecord(n);
                foreach (var edge in replacements) n.UpdateEdge(edge);
            });
            return record;
        }

        public static bool TryUpgradeEdge(RoadNetworkV2 network, EntityId edgeId, RoadKind newKind, out RoadBuildFailure failure)
        {
            failure = RoadBuildFailure.InvalidUpgrade;
            if (!network.TryGetEdge(edgeId, out var edge) || (byte)newKind > (byte)RoadKind.HighwayRamp) return false;
            failure = Shape(edge.Curve, RoadProfile.Get(newKind));
            if (failure != RoadBuildFailure.None) return false;
            failure = CheckWidenedRoad(network, edge, RoadProfile.Get(newKind, edge.LaneFlags, edge.EditFlags).HalfWidth, 2f);
            if (failure != RoadBuildFailure.None) return false;
            edge.Kind = newKind; network.Execute(n => n.UpdateEdge(edge)); return true;
        }

        public const int DiamondInterchangeCost = 8600;
        public const int TrumpetInterchangeCost = 14800;
        public const int CloverleafInterchangeCost = 24500;

        // One undoable command changes the road type, lane configuration and lane edits of a single edge.
        public static bool TryEditEdge(RoadNetworkV2 network, EntityId edgeId, RoadKind kind, RoadEditFlags flags,
            out RoadBuildUndoRecord undo, out RoadBuildFailure failure)
        {
            byte laneFlags = network != null && network.TryGetEdge(edgeId, out var current) ? current.LaneFlags : (byte)0;
            return TryEditEdge(network, null, edgeId, kind, laneFlags, flags, out undo, out failure);
        }

        public static bool TryEditEdge(RoadNetworkV2 network, EntityId edgeId, RoadKind kind, byte laneFlags, RoadEditFlags flags,
            out RoadBuildUndoRecord undo, out RoadBuildFailure failure) =>
            TryEditEdge(network, null, edgeId, kind, laneFlags, flags, out undo, out failure);

        public static bool TryEditEdge(RoadNetworkV2 network, ContinuousHeightmap terrain, EntityId edgeId, RoadKind kind, byte laneFlags, RoadEditFlags flags,
            out RoadBuildUndoRecord undo, out RoadBuildFailure failure)
        {
            undo = null;
            failure = RoadBuildFailure.InvalidUpgrade;
            if (network == null || !network.TryGetEdge(edgeId, out var edge) || (byte)kind > (byte)RoadKind.HighwayRamp) return false;
            flags = (flags & ~RoadProfile.RampGeometryFlags) | (edge.EditFlags & RoadProfile.RampGeometryFlags);
            byte mergedFlags = (byte)((edge.LaneFlags & ~RoadProfile.CustomProfileMask) | (laneFlags & RoadProfile.CustomProfileMask));
            if ((flags & RoadEditFlags.ShapedHighwayRamp) != 0)
                mergedFlags = (byte)(mergedFlags & ~RoadProfile.CustomProfileMask);
            if (kind != edge.Kind)
            {
                if (IsHighwayKind(edge.Kind) || IsHighwayKind(kind)) return false;
            }
            if (!RoadProfile.SupportsTramTrack(kind))
                flags &= ~RoadEditFlags.TramTrack;
            var targetProfile = RoadProfile.Get(kind, mergedFlags, flags);
            if (targetProfile.MedianHalfWidth <= 0f || (flags & RoadEditFlags.OpenMedian) == 0)
                flags &= ~(RoadEditFlags.OpenMedian | RoadEditFlags.OpenMedianFull);
            if (targetProfile.SidewalkWidth <= 0f || kind == RoadKind.Pedestrian)
                flags &= ~(RoadEditFlags.PedestrianOverpassStart | RoadEditFlags.PedestrianOverpassEnd);
            if (kind != edge.Kind || mergedFlags != edge.LaneFlags)
            {
                failure = Shape(edge.Curve, targetProfile);
                if (failure != RoadBuildFailure.None) return false;
            }
            failure = CheckWidenedRoad(network, edge, targetProfile.HalfWidth, Math.Min(2f, terrain?.VertexSpacing ?? 2f));
            if (failure != RoadBuildFailure.None) return false;
            if (kind == edge.Kind && mergedFlags == edge.LaneFlags && flags == edge.EditFlags) return true;
            bool parkingOnly = kind == edge.Kind && mergedFlags == edge.LaneFlags &&
                (edge.EditFlags ^ flags) == RoadEditFlags.NoCurbParking;
            edge.Kind = kind;
            edge.LaneFlags = mergedFlags;
            edge.EditFlags = flags;
            RoadBuildUndoRecord record = null;
            network.Execute(n =>
            {
                record = new RoadBuildUndoRecord(n);
                n.UpdateEdge(edge);
                if (!parkingOnly && terrain != null && edge.Elevation == RoadElevationMode.Ground)
                {
                    float spacing = Math.Min(2f, terrain.VertexSpacing);
                    int steps = Math.Max(2, (int)Math.Ceiling(edge.Length / spacing));
                    var samples = new Vec3[steps + 1];
                    for (int i = 0; i <= steps; i++)
                    {
                        edge.Curve.SampleAtDistance(edge.Length * i / steps, out var pt, out _);
                        samples[i] = pt;
                    }
                    var edits = new List<HeightEdit>();
                    TerrainCutAndFill.ApplyRoadGrading(terrain, samples, targetProfile.GetGradingHalfWidth(), RoadProfile.DefaultGradingEmbankment, edits);
                    GradeJunctionNode(n, terrain, edge.StartNode, edits);
                    GradeJunctionNode(n, terrain, edge.EndNode, edits);
                    if (edits.Count > 0) n.AttachGrading(terrain, new TerrainPatchDiff(edits));
                }
            });
            undo = record;
            return true;
        }

        private static RoadBuildFailure CheckWidenedRoad(RoadNetworkV2 network, RoadEdge edge, float halfWidth, float spacing)
        {
            if (halfWidth <= RoadProfile.Get(edge).HalfWidth) return RoadBuildFailure.None;
            var nearby = new List<EntityId>();
            var joins = new List<CurveIntersection>(2);
            network.QueryEdgesInBounds(edge.Curve.ComputeBounds2D(halfWidth), nearby);
            foreach (var id in nearby)
            {
                if (id == edge.Id || !network.TryGetEdge(id, out var other)) continue;
                FindIntersectionsXZ(edge.Curve, other.Curve, joins);
                joins.RemoveAll(hit => !SameEndpoint(hit));
                var failure = CheckRoadFootprint(edge.Curve, edge.Elevation, edge.Bridge, halfWidth, other, spacing, joins);
                if (failure != RoadBuildFailure.None) return failure;

                bool SameEndpoint(CurveIntersection hit)
                {
                    EntityId a = hit.TA <= EndTolerance ? edge.StartNode : hit.TA >= 1 - EndTolerance ? edge.EndNode : default;
                    EntityId b = hit.TB <= EndTolerance ? other.StartNode : hit.TB >= 1 - EndTolerance ? other.EndNode : default;
                    return a.IsValid && a == b;
                }
            }
            return RoadBuildFailure.None;
        }

        public static bool IsHighwayKind(RoadKind kind) => kind == RoadKind.Highway || kind == RoadKind.HighwayRamp;

        // A ramp must start or end on a highway lane: either on the body of a highway edge or at a node one touches.
        public static bool TouchesHighway(RoadNetworkV2 network, EntityId node, EntityId edge, List<EntityId> scratch)
        {
            if (network.TryGetEdge(edge, out var body)) return IsHighwayKind(body.Kind);
            if (!node.IsValid || !network.TryGetNode(node, out _)) return false;
            network.GetConnectedEdges(node, scratch);
            foreach (var id in scratch)
                if (network.TryGetEdge(id, out var connected) && IsHighwayKind(connected.Kind)) return true;
            return false;
        }

        public static bool IsMapGateEdge(RoadNetworkV2 network, EntityId edgeId)
        {
            if (!network.TryGetEdge(edgeId, out var edge)) return false;
            return network.TryGetNode(edge.StartNode, out var a) && a.IsMapGate ||
                network.TryGetNode(edge.EndNode, out var b) && b.IsMapGate;
        }

        public static bool TryPlaceDiamondInterchange(RoadNetworkV2 network, ContinuousHeightmap terrain, EntityId highwayEdgeId,
            float splitT, float crossHalfLength, RoadKind crossRoadKind, out RoadBuildUndoRecord undo, out RoadBuildFailure failure)
            => BuildDiamondInterchange(network, terrain, highwayEdgeId, splitT, crossHalfLength, crossRoadKind,
                false, out _, out undo, out failure);

        internal static bool QuoteDiamondInterchange(RoadNetworkV2 network, ContinuousHeightmap terrain,
            EntityId highwayEdgeId, float splitT, out CubicBezier3D[] preview, out RoadBuildFailure failure) =>
            BuildDiamondInterchange(network, terrain, highwayEdgeId, splitT, 80, RoadKind.Street, true,
                out preview, out _, out failure);

        private static bool BuildDiamondInterchange(RoadNetworkV2 network, ContinuousHeightmap terrain,
            EntityId highwayEdgeId, float splitT, float crossHalfLength, RoadKind crossRoadKind, bool quote,
            out CubicBezier3D[] preview, out RoadBuildUndoRecord undo, out RoadBuildFailure failure)
        {
            preview = null;
            undo = null; failure = RoadBuildFailure.InvalidTarget;
            if (!network.TryGetEdge(highwayEdgeId, out var highway) || highway.Kind != RoadKind.Highway ||
                highway.Elevation is not (RoadElevationMode.Ground or RoadElevationMode.Elevated) ||
                !(splitT > 0 && splitT < 1 && float.IsFinite(crossHalfLength) && crossHalfLength > 0) ||
                (byte)crossRoadKind > (byte)RoadKind.Avenue) return false;
            var center = highway.Curve.Evaluate(splitT);
            var dir = XZ(highway.Curve.Tangent(splitT)).Normalized;
            Vec2 normal = dir.PerpLeft;
            float s = highway.Curve.ClosestPoint(XZ(center), out _, out _);
            bool over = highway.Elevation == RoadElevationMode.Ground;
            float y = over ? center.Y + 5f : terrain?.SampleHeight(center.X, center.Z) ?? center.Y - 5f;
            float gap = Math.Abs(center.Y - y);
            if (!over && center.Y - y < MinVerticalClearance) { failure = RoadBuildFailure.InsufficientClearance; return false; }
            float run = Math.Max(55, gap / .08f);
            if (s <= run + 1 || highway.Length - s <= run + 1 || crossHalfLength < 12) { failure = RoadBuildFailure.TooShort; return false; }
            float t0 = highway.Curve.ParameterAtDistance(s - run), t1 = highway.Curve.ParameterAtDistance(s + run);
            var positions = new Vec3[6];
            positions[0] = highway.Curve.Evaluate(t0); positions[1] = highway.Curve.Evaluate(t1);
            float side = crossHalfLength * .65f;
            positions[2] = Cross(-crossHalfLength); positions[3] = Cross(-side);
            positions[4] = Cross(side); positions[5] = Cross(crossHalfLength);
            var layout = new (int From, int To, RoadKind Kind, RoadElevationMode Mode)[]
            {
                (2,3,crossRoadKind,over?RoadElevationMode.Elevated:RoadElevationMode.Ground),
                (3,4,crossRoadKind,over?RoadElevationMode.Elevated:RoadElevationMode.Ground),
                (4,5,crossRoadKind,over?RoadElevationMode.Elevated:RoadElevationMode.Ground),
                (0,3,RoadKind.HighwayRamp,RoadElevationMode.Elevated),(3,1,RoadKind.HighwayRamp,RoadElevationMode.Elevated),
                (1,4,RoadKind.HighwayRamp,RoadElevationMode.Elevated),(4,0,RoadKind.HighwayRamp,RoadElevationMode.Elevated)
            };
            var curves = new CubicBezier3D[layout.Length];
            var candidates = new List<EntityId>();
            var hits = new List<CurveIntersection>();
            for (int i = 0; i < layout.Length; i++)
            {
                var leg = layout[i];
                var curve = CubicBezier3D.Line(positions[leg.From], positions[leg.To]);
                curves[i] = curve;
                var profile = RoadProfile.Get(leg.Kind);
                failure = Shape(curve, profile);
                if (failure != RoadBuildFailure.None) return false;
                var box = curve.ComputeBounds2D(profile.HalfWidth);
                float limit = Math.Min(network.WorldSize, terrain?.WorldSize ?? network.WorldSize);
                if (box.MinX < 0 || box.MinZ < 0 || box.MaxX > limit || box.MaxZ > limit)
                { failure = RoadBuildFailure.OutOfBounds; return false; }
                network.QueryEdgesInBounds(box, candidates);
                foreach (var id in candidates)
                {
                    network.TryGetEdge(id, out var other);
                    FindIntersectionsXZ(curve, other.Curve, hits);
                    foreach (var h in hits)
                    {
                        if (h.VerticalGap >= MinVerticalClearance || id == highway.Id &&
                            leg.Kind == RoadKind.HighwayRamp && (h.TA < EndTolerance || h.TA > 1 - EndTolerance)) continue;
                        failure = RoadBuildFailure.InsufficientClearance; return false;
                    }
                }
            }
            if (quote)
            {
                preview = curves;
                failure = RoadBuildFailure.None;
                return true;
            }
            RoadBuildUndoRecord record = null;
            network.Execute(n =>
            {
                record = new RoadBuildUndoRecord(n);
                var ids = new EntityId[positions.Length];
                for (int i = 0; i < ids.Length; i++) ids[i] = n.AddNode(positions[i]);
                Replace(n, highway, new List<(float, EntityId)> { (t0, ids[0]), (t1, ids[1]) });
                for (int i = 0; i < layout.Length; i++)
                {
                    var leg = layout[i];
                    n.AddEdge(ids[leg.From], ids[leg.To], curves[i], leg.Kind, leg.Mode);
                }
                if (!over && terrain != null)
                {
                    var edits = new List<HeightEdit>();
                    TerrainCutAndFill.ApplyRoadGrading(terrain, positions.AsSpan(2, 4), RoadProfile.Get(crossRoadKind).GetGradingHalfWidth(), RoadProfile.DefaultGradingEmbankment, edits);
                    n.AttachGrading(terrain, new TerrainPatchDiff(edits));
                }
            });
            undo = record; failure = RoadBuildFailure.None; return true;

            Vec3 Cross(float offset)
            {
                var p = XZ(center) + normal * offset;
                return new Vec3(p.X, !over && terrain != null ? terrain.SampleHeight(p.X, p.Z) : y, p.Z);
            }
        }

        public const float RoundaboutSmallRadius = 14f;
        public const float RoundaboutMediumRadius = 20f;
        public const float RoundaboutLargeRadius = 28f;
        public const float RoundaboutTouchSnapRadius = 28f;

        public static int QuoteRoundaboutCost(float radius) => (int)Math.Ceiling(2f * MathF.PI * radius * RoadProfile.Get(RoadKind.OneWay).CostPerMeter);

        /// <summary>
        /// Finds the nearest junction node (degree >= 2, preferring degree >= 3 non-highway junctions) within maxRadius.
        /// </summary>
        public static bool FindNearestRoundaboutJunction(RoadNetworkV2 network, Vec2 point, float maxRadius, out EntityId nodeId)
        {
            nodeId = default;
            if (network == null || !(maxRadius > 0f) || !float.IsFinite(point.X) || !float.IsFinite(point.Z)) return false;

            var nearbyNodes = new List<EntityId>();
            var connected = new List<EntityId>();
            network.QueryNodesInRadius(point, maxRadius, nearbyNodes);
            float maxDistSq = maxRadius * maxRadius;
            int bestTier = int.MaxValue;
            float bestDistSq = float.MaxValue;

            for (int i = 0; i < nearbyNodes.Count; i++)
            {
                if (!network.TryGetNode(nearbyNodes[i], out var node) || node.IsMapGate) continue;
                float dx = node.Position.X - point.X;
                float dz = node.Position.Z - point.Z;
                float distSq = dx * dx + dz * dz;
                if (distSq > maxDistSq) continue;

                connected.Clear();
                network.GetConnectedEdges(node.Id, connected);
                if (connected.Count < 2) continue;

                bool hasHighway = false;
                for (int e = 0; e < connected.Count; e++)
                {
                    if (network.TryGetEdge(connected[e], out var edge) &&
                        (edge.Kind == RoadKind.Highway || edge.Kind == RoadKind.HighwayRamp))
                    {
                        hasHighway = true;
                        break;
                    }
                }

                int tier = connected.Count >= 3 ? (hasHighway ? 1 : 0) : 2;
                if (tier < bestTier || (tier == bestTier && distSq < bestDistSq))
                {
                    bestTier = tier;
                    bestDistSq = distSq;
                    nodeId = node.Id;
                }
            }
            return nodeId.IsValid;
        }

        private const RoadEditFlags RoundaboutStartFlags = RoadEditFlags.NoLeftTurnStart | RoadEditFlags.ForceTrafficLightStart |
            RoadEditFlags.NoCrosswalkStart | RoadEditFlags.StopSignStart | RoadEditFlags.YieldStart | RoadEditFlags.PedestrianOverpassStart;
        private const RoadEditFlags RoundaboutEndFlags = RoadEditFlags.NoLeftTurnEnd | RoadEditFlags.ForceTrafficLightEnd |
            RoadEditFlags.NoCrosswalkEnd | RoadEditFlags.StopSignEnd | RoadEditFlags.YieldEnd | RoadEditFlags.PedestrianOverpassEnd;

        private sealed class RoundaboutArm
        {
            internal readonly List<EntityId> InnerEdges = new List<EntityId>();
            internal readonly List<EntityId> InnerNodes = new List<EntityId>();
            internal RoadEdge CutEdge;
            internal bool OutwardFromStart;
            internal float SplitT, Angle;
        }

        /// <summary>
        /// Pre-validates whether a junction node can be converted into a roundabout of the given radius.
        /// </summary>
        public static bool CanConvertJunctionToRoundabout(RoadNetworkV2 network, EntityId nodeId, float radius,
            out RoadBuildFailure failure, TransitSystemV2 transit = null) =>
            ValidateRoundaboutArms(network, nodeId, radius, transit, out _, out _, out failure);

        private static bool ValidateRoundaboutArms(RoadNetworkV2 network, EntityId nodeId, float radius,
            TransitSystemV2 transit, out RoadNode centerNode, out List<RoundaboutArm> arms, out RoadBuildFailure failure)
        {
            centerNode = default;
            arms = null;
            failure = RoadBuildFailure.InvalidTarget;
            if (network == null || !network.TryGetNode(nodeId, out centerNode) || centerNode.IsMapGate) return false;
            if (!(radius >= 10f) || radius > 40f) return false;

            var edgeIds = new List<EntityId>();
            network.GetConnectedEdges(nodeId, edgeIds);
            if (edgeIds.Count < 3) return false;

            var connected = new List<EntityId>(2);
            // A tight loop can lead two arms back to the same edge. Never trim it twice.
            var replaced = new HashSet<EntityId>();
            arms = new List<RoundaboutArm>(edgeIds.Count);
            foreach (var edgeId in edgeIds)
            {
                var arm = new RoundaboutArm();
                failure = TraceRoundaboutArm(network, centerNode, edgeId, radius, transit, arm, connected, replaced);
                if (failure != RoadBuildFailure.None) return false;
                arms.Add(arm);
            }
            arms.Sort((a, b) => a.Angle.CompareTo(b.Angle));

            // Check minimum angular spacing between ring nodes.
            for (int i = 0; i < arms.Count; i++)
            {
                float a0 = arms[i].Angle;
                float a1 = i + 1 < arms.Count ? arms[i + 1].Angle : arms[0].Angle + 2f * MathF.PI;
                if (a1 - a0 < 0.25f) { failure = RoadBuildFailure.AngleTooSharp; return false; }
            }

            failure = RoadBuildFailure.None;
            return true;
        }

        private static RoadBuildFailure TraceRoundaboutArm(RoadNetworkV2 network, RoadNode center, EntityId edgeId,
            float radius, TransitSystemV2 transit, RoundaboutArm arm, List<EntityId> connected, HashSet<EntityId> replaced)
        {
            const float cutTolerance = .01f;
            float remaining = 0f;
            var from = center.Id;
            while (network.TryGetEdge(edgeId, out var edge))
            {
                bool outwardFromStart = edge.StartNode == from;
                var next = outwardFromStart ? edge.EndNode : edge.StartNode;
                // Only the edges up to the cut are replaced. Continue past it to check the approach length.
                if (!arm.CutEdge.Id.IsValid)
                {
                    if (!replaced.Add(edgeId)) return RoadBuildFailure.RoundaboutProtectedJunction;
                    if (edge.Kind is RoadKind.Highway or RoadKind.HighwayRamp) return RoadBuildFailure.InvalidTarget;
                    if (edge.Elevation != RoadElevationMode.Ground) return RoadBuildFailure.RoundaboutElevation;
                    if (edge.OpenMedian) return RoadBuildFailure.RoundaboutMedianOpening;
                    if (transit != null)
                        foreach (var stop in transit.Stops)
                            if (stop.EdgeId.Value == edgeId) return RoadBuildFailure.RoundaboutBusStop;
                    if (edge.HasTramTrack || edge.HasPedestrianOverpassAt(from))
                        return RoadBuildFailure.RoundaboutProtectedJunction;

                    if (!TryCrossRoundaboutCircle(edge.Curve, XZ(center.Position), radius, outwardFromStart, out float t))
                    {
                        if (!network.TryGetNode(next, out var node) || node.IsMapGate || node.HasTrafficLight ||
                            network.TryGetStoredJunctionSignalConfig(next, out _) || edge.HasPedestrianOverpassAt(next))
                            return RoadBuildFailure.RoundaboutProtectedJunction;
                        arm.InnerEdges.Add(edgeId);
                        arm.InnerNodes.Add(next);
                    }
                    else
                    {
                        var point = edge.Curve.Evaluate(t);
                        var delta = XZ(point) - XZ(center.Position);
                        if (delta.LengthSq < 1e-4f) return RoadBuildFailure.InvalidTarget;
                        arm.Angle = MathF.Atan2(delta.Z, delta.X);
                        arm.SplitT = t;
                        arm.CutEdge = edge;
                        arm.OutwardFromStart = outwardFromStart;
                        edge.Curve.Split(t, out var before, out var after);
                        remaining = (outwardFromStart ? after : before).Length;
                    }
                }
                else remaining += edge.Length;

                if (arm.CutEdge.Id.IsValid && remaining >= 10f - cutTolerance) return RoadBuildFailure.None;
                if (next == center.Id || edge.Length <= cutTolerance) return RoadBuildFailure.RoundaboutProtectedJunction;
                connected.Clear();
                network.GetConnectedEdges(next, connected);
                if (connected.Count < 2) return RoadBuildFailure.TooShort;
                if (connected.Count != 2) return arm.CutEdge.Id.IsValid
                    ? RoadBuildFailure.TooShort : RoadBuildFailure.RoundaboutProtectedJunction;

                from = next;
                edgeId = connected[0] == edgeId ? connected[1] : connected[0];
            }
            return RoadBuildFailure.InvalidTarget;
        }

        private static bool TryCrossRoundaboutCircle(CubicBezier3D curve, Vec2 center, float radius, bool forward, out float cut)
        {
            cut = 0f;
            // A convex disk contains the entire curve if it contains all four controls.
            float radiusSq = radius * radius;
            if (Inside(curve.P0) && Inside(curve.P1) && Inside(curve.P2) && Inside(curve.P3)) return false;
            int steps = Math.Max(8, (int)MathF.Ceiling(curve.Length * 2f));
            float inside = forward ? 0f : 1f;
            for (int i = 1; i <= steps; i++)
            {
                float next = forward ? i / (float)steps : 1f - i / (float)steps;
                if (Inside(curve.Evaluate(next))) { inside = next; continue; }
                float outside = next;
                for (int k = 0; k < 24; k++)
                {
                    float mid = (inside + outside) * .5f;
                    if (Inside(curve.Evaluate(mid))) inside = mid;
                    else outside = mid;
                }
                cut = (inside + outside) * .5f;
                // When the crossing is a split node, remove that node with the inner arm.
                return Math.Abs(cut - (forward ? 1f : 0f)) > EndTolerance;
            }
            return false;

            bool Inside(Vec3 point) => Vec2.DistanceSq(XZ(point), center) <= radiusSq;
        }

        /// <summary>
        /// Converts a degree >= 3 junction node into a one-way circular roundabout with atomic Undo/Redo.
        /// </summary>
        public static bool TryConvertJunctionToRoundabout(RoadNetworkV2 network, ContinuousHeightmap terrain,
            EntityId nodeId, float radius, out RoadBuildUndoRecord undo, out RoadBuildFailure failure, TransitSystemV2 transit = null)
        {
            undo = null;
            if (!ValidateRoundaboutArms(network, nodeId, radius, transit, out var centerNode, out var arms, out failure))
                return false;

            RoadBuildUndoRecord record = null;
            float ringY = centerNode.Position.Y;
            network.Execute(n =>
            {
                record = new RoadBuildUndoRecord(n);
                var ringNodes = new EntityId[arms.Count];
                for (int i = 0; i < arms.Count; i++)
                {
                    var arm = arms[i];
                    var pos = new Vec3(
                        centerNode.Position.X + MathF.Cos(arm.Angle) * radius,
                        ringY,
                        centerNode.Position.Z + MathF.Sin(arm.Angle) * radius);
                    ringNodes[i] = n.AddNode(pos, hasTrafficLight: false, isMapGate: false);
                }

                var ringEdits = terrain != null ? new List<HeightEdit>() : null;
                var ringGrading = terrain != null ? new List<HeightEdit>() : null;
                float spacing = terrain != null ? Math.Min(2f, terrain.VertexSpacing) : 2f;
                void Grade(CubicBezier3D curve, float halfWidth, bool cutOnly)
                {
                    int steps = Math.Max(2, (int)Math.Ceiling(curve.Length / spacing));
                    var samples = new Vec3[steps + 1];
                    for (int j = 0; j <= steps; j++)
                        curve.SampleAtDistance(curve.Length * j / steps, out samples[j], out _);
                    TerrainCutAndFill.ApplyRoadGrading(terrain, samples, halfWidth,
                        RoadProfile.DefaultGradingEmbankment, ringEdits, cutOnly: cutOnly);
                    MergeGradingEdits(ringGrading, ringEdits);
                }

                // Replace each arm with its trimmed outer segment ending at its ring node.
                for (int i = 0; i < arms.Count; i++)
                {
                    var arm = arms[i];
                    foreach (var innerEdge in arm.InnerEdges) n.RemoveEdge(innerEdge, pruneOrphanNodes: false);
                    var edge = arm.CutEdge;
                    var profile = RoadProfile.Get(edge);
                    var laneMasks = new LaneTurnMask[profile.Lanes.Length];
                    for (int lane = 0; lane < laneMasks.Length; lane++) laneMasks[lane] = n.GetLaneTurnMask(edge.Id, lane);
                    n.RemoveEdge(edge.Id, pruneOrphanNodes: false);
                    foreach (var innerNode in arm.InnerNodes) n.RemoveNode(innerNode);
                    edge.Curve.Split(arm.SplitT, out var left, out var right);
                    n.TryGetNode(ringNodes[i], out var ringNode);
                    var remaining = arm.OutwardFromStart ? right : left;
                    var trimmed = arm.OutwardFromStart
                        ? new CubicBezier3D(ringNode.Position, remaining.P1 + (ringNode.Position - remaining.P0), remaining.P2, remaining.P3)
                        : new CubicBezier3D(remaining.P0, remaining.P1, remaining.P2 + (ringNode.Position - remaining.P3), ringNode.Position);
                    var flags = edge.EditFlags & ~(arm.OutwardFromStart ? RoundaboutStartFlags : RoundaboutEndFlags);
                    if (edge.Kind != RoadKind.Pedestrian && (!profile.IsOneWay || arm.OutwardFromStart == edge.RunsInReverse))
                        flags |= arm.OutwardFromStart ? RoadEditFlags.YieldStart : RoadEditFlags.YieldEnd;
                    var newEdge = n.AddEdge(arm.OutwardFromStart ? ringNode.Id : edge.StartNode,
                        arm.OutwardFromStart ? edge.EndNode : ringNode.Id, trimmed, edge.Kind, edge.Elevation,
                        edge.LaneFlags, flags);
                    // Lowering the cut end to the level ring also lowers the remaining spline.
                    // Cut the old bed without filling across other approaches or the far junction.
                    if (terrain != null && (arm.OutwardFromStart ? remaining.P0 : remaining.P3).Y > ringY + .001f)
                        Grade(trimmed, profile.GetGradingHalfWidth(), cutOnly: true);
                    for (int lane = 0; lane < laneMasks.Length; lane++)
                    {
                        // A turn mask applies where a lane ends. Only retain masks at the unchanged junction.
                        if ((profile.Lanes[lane].Forward != edge.RunsInReverse) == arm.OutwardFromStart)
                            n.SetLaneTurnMask(newEdge, lane, laneMasks[lane]);
                    }
                }
                n.RemoveNode(nodeId);

                // Connect ring nodes counter-clockwise with circular Bezier OneWay arcs.
                const RoadEditFlags ringFlags = RoadEditFlags.NoCurbParking | RoadEditFlags.NoCrosswalkStart | RoadEditFlags.NoCrosswalkEnd;
                float ringGradingHalfWidth = RoadProfile.Get(RoadKind.OneWay, 0, RoadEditFlags.NoCurbParking).GetGradingHalfWidth();
                for (int i = 0; i < arms.Count; i++)
                {
                    int nextIdx = (i + 1) % arms.Count;
                    float a0 = arms[i].Angle;
                    float a1 = nextIdx == 0 ? arms[0].Angle + 2f * MathF.PI : arms[nextIdx].Angle;
                    // Cubic semicircles bow outward. Use at most 90 degrees per arc.
                    int pieces = Math.Max(1, (int)Math.Ceiling((a1 - a0) / (MathF.PI * .5f) - 1e-5f));
                    float sweep = (a1 - a0) / pieces;
                    var previous = ringNodes[i];
                    for (int part = 1; part <= pieces; part++)
                    {
                        float endAngle = a0 + sweep * part;
                        var next = part == pieces ? ringNodes[nextIdx] : n.AddNode(new Vec3(
                            centerNode.Position.X + MathF.Cos(endAngle) * radius,
                            ringY,
                            centerNode.Position.Z + MathF.Sin(endAngle) * radius));
                        n.TryGetNode(previous, out var n0);
                        n.TryGetNode(next, out var n1);
                        var arc = CircularArc(XZ(centerNode.Position), radius, n0.Position, n1.Position);
                        n.AddEdge(previous, next, arc, RoadKind.OneWay, RoadElevationMode.Ground, 0, ringFlags);
                        previous = next;
                        if (terrain != null) Grade(arc, ringGradingHalfWidth, cutOnly: false);
                    }
                }
                if (ringGrading != null && ringGrading.Count > 0)
                    n.AttachGrading(terrain, new TerrainPatchDiff(ringGrading));
            });

            undo = record;
            failure = RoadBuildFailure.None;
            return true;
        }

        public const float PartialBulldozeSnapDistance = 8f;

        public static void ResolvePartialBulldozeSpan(float edgeLength, float distA, float distB,
            out float startDist, out float endDist)
        {
            float lo = Math.Clamp(Math.Min(distA, distB), 0f, edgeLength);
            float hi = Math.Clamp(Math.Max(distA, distB), 0f, edgeLength);
            if (lo < PartialBulldozeSnapDistance) lo = 0f;
            if (edgeLength - hi < PartialBulldozeSnapDistance) hi = edgeLength;
            startDist = lo;
            endDist = hi;
        }

        public static CubicBezier3D ExtractSubCurve(in CubicBezier3D curve, float length, float startDist, float endDist)
        {
            if (length <= 1e-4f) return curve;
            float loDist = Math.Clamp(Math.Min(startDist, endDist), 0f, length);
            float hiDist = Math.Clamp(Math.Max(startDist, endDist), 0f, length);
            float t0 = loDist <= 1e-4f ? 0f : curve.ParameterAtDistance(loDist);
            float t1 = hiDist >= length - 1e-4f ? 1f : curve.ParameterAtDistance(hiDist);
            if (t1 <= t0 + EndTolerance) return curve;
            return Section(curve, t0, t1, curve.Evaluate(t0), curve.Evaluate(t1));
        }

        /// <summary>
        /// Removes a sub-segment [distA, distB] of a RoadEdge with atomic Undo/Redo.
        /// Snaps endpoints within 8m of the edge start/end to the node; removes the full edge if the whole span is covered.
        /// </summary>
        public static bool TryRemoveRoadSegment(RoadNetworkV2 network, ContinuousHeightmap terrain,
            EntityId edgeId, float distA, float distB, out RoadBuildUndoRecord undo)
        {
            undo = null;
            if (network == null || !network.TryGetEdge(edgeId, out var edge)) return false;
            if (!float.IsFinite(distA) || !float.IsFinite(distB)) return false;
            if (IsMapGateEdge(network, edgeId)) return false;

            ResolvePartialBulldozeSpan(edge.Length, distA, distB, out float startDist, out float endDist);
            bool atStart = startDist <= 1e-4f;
            bool atEnd = endDist >= edge.Length - 1e-4f;
            bool fullEdge = atStart && atEnd;
            if (!fullEdge && endDist - startDist < 1f) return false;

            float tA = atStart ? 0f : edge.Curve.ParameterAtDistance(startDist);
            float tB = atEnd ? 1f : edge.Curve.ParameterAtDistance(endDist);
            if (!atStart && (tA <= EndTolerance || tA >= 1f - EndTolerance)) return false;
            if (!atEnd && (tB <= EndTolerance || tB >= 1f - EndTolerance)) return false;
            if (!fullEdge && tB <= tA + EndTolerance) return false;

            const RoadEditFlags startOnlyFlags = RoadEditFlags.NoLeftTurnStart | RoadEditFlags.ForceTrafficLightStart |
                RoadEditFlags.NoCrosswalkStart | RoadEditFlags.StopSignStart | RoadEditFlags.PedestrianOverpassStart | RoadEditFlags.YieldStart | RoadEditFlags.HighwayRampShoulderStart;
            const RoadEditFlags endOnlyFlags = RoadEditFlags.NoLeftTurnEnd | RoadEditFlags.ForceTrafficLightEnd |
                RoadEditFlags.NoCrosswalkEnd | RoadEditFlags.StopSignEnd | RoadEditFlags.PedestrianOverpassEnd | RoadEditFlags.YieldEnd | RoadEditFlags.HighwayRampShoulderEnd;

            RoadBuildUndoRecord record = null;
            network.Execute(n =>
            {
                record = new RoadBuildUndoRecord(n);
                if (fullEdge)
                {
                    n.RemoveEdge(edge.Id, pruneOrphanNodes: true);
                    return;
                }

                n.TryGetNode(edge.StartNode, out var startNode);
                n.TryGetNode(edge.EndNode, out var endNode);
                var laneMasks = CaptureSplitLaneMasks(n, edge);
                n.RemoveEdge(edge.Id, pruneOrphanNodes: false);

                if (atStart)
                {
                    var cutPos = edge.Curve.Evaluate(tB);
                    var cutNode = n.AddNode(cutPos);
                    var kept = Section(edge.Curve, tB, 1f, cutPos, edge.Curve.P3);
                    var flags = edge.EditFlags & ~startOnlyFlags;
                    var newId = n.AddEdge(cutNode, edge.EndNode, kept, edge.Kind, edge.Elevation, edge.LaneFlags, flags,
                        edge.Bridge.Section(tB, 1f));
                    ApplySplitLaneMasks(n, newId, laneMasks, keepsStart: false, keepsEnd: true);
                    PreserveLoad(n, newId, edge.TrafficLoad);
                    if (!startNode.IsMapGate) n.RemoveNode(edge.StartNode);
                }
                else if (atEnd)
                {
                    var cutPos = edge.Curve.Evaluate(tA);
                    var cutNode = n.AddNode(cutPos);
                    var kept = Section(edge.Curve, 0f, tA, edge.Curve.P0, cutPos);
                    var flags = edge.EditFlags & ~endOnlyFlags;
                    var newId = n.AddEdge(edge.StartNode, cutNode, kept, edge.Kind, edge.Elevation, edge.LaneFlags, flags,
                        edge.Bridge.Section(0f, tA));
                    ApplySplitLaneMasks(n, newId, laneMasks, keepsStart: true, keepsEnd: false);
                    PreserveLoad(n, newId, edge.TrafficLoad);
                    if (!endNode.IsMapGate) n.RemoveNode(edge.EndNode);
                }
                else
                {
                    var posA = edge.Curve.Evaluate(tA);
                    var posB = edge.Curve.Evaluate(tB);
                    var nodeA = n.AddNode(posA);
                    var nodeB = n.AddNode(posB);
                    var leftCurve = Section(edge.Curve, 0f, tA, edge.Curve.P0, posA);
                    var rightCurve = Section(edge.Curve, tB, 1f, posB, edge.Curve.P3);
                    var leftId = n.AddEdge(edge.StartNode, nodeA, leftCurve, edge.Kind, edge.Elevation,
                        edge.LaneFlags, edge.EditFlags & ~endOnlyFlags, edge.Bridge.Section(0f, tA));
                    var rightId = n.AddEdge(nodeB, edge.EndNode, rightCurve, edge.Kind, edge.Elevation,
                        edge.LaneFlags, edge.EditFlags & ~startOnlyFlags, edge.Bridge.Section(tB, 1f));
                    ApplySplitLaneMasks(n, leftId, laneMasks, keepsStart: true, keepsEnd: false);
                    ApplySplitLaneMasks(n, rightId, laneMasks, keepsStart: false, keepsEnd: true);
                    PreserveLoad(n, leftId, edge.TrafficLoad);
                    PreserveLoad(n, rightId, edge.TrafficLoad);
                }
            });

            undo = record;
            return true;

            static void PreserveLoad(RoadNetworkV2 n, EntityId id, float load)
            {
                if (load == 0f || !n.TryGetEdge(id, out var child)) return;
                child.TrafficLoad = load;
                n.UpdateEdge(child);
            }
        }

        public const float RouteMaxTurnDegrees = 30f;

        /// <summary>
        /// The continuous road through <paramref name="edgeId"/>: at each node it follows the same-kind,
        /// same-elevation edge that turns least, while the turn stays under <see cref="RouteMaxTurnDegrees"/>.
        /// Ordered from one end of the route to the other; always contains the start edge.
        /// </summary>
        public static List<EntityId> TraceRoadRoute(RoadNetworkV2 network, EntityId edgeId)
        {
            var route = new List<EntityId>();
            if (network == null || !network.TryGetEdge(edgeId, out var start)) return route;
            var visited = new HashSet<EntityId> { edgeId };
            var backward = new List<EntityId>();
            Walk(start, start.StartNode, backward);
            for (int i = backward.Count - 1; i >= 0; i--) route.Add(backward[i]);
            route.Add(edgeId);
            Walk(start, start.EndNode, route);
            return route;

            void Walk(RoadEdge current, EntityId node, List<EntityId> output)
            {
                float minCos = MathF.Cos(RouteMaxTurnDegrees * MathF.PI / 180f);
                var connected = new List<EntityId>();
                while (true)
                {
                    var heading = Outward(current, node) * -1f;
                    network.GetConnectedEdges(node, connected);
                    EntityId best = default;
                    float bestCos = minCos;
                    foreach (var id in connected)
                    {
                        if (visited.Contains(id) || !network.TryGetEdge(id, out var next) ||
                            next.Kind != current.Kind || next.Elevation != current.Elevation) continue;
                        float cos = Vec2.Dot(heading, Outward(next, node));
                        if (cos >= bestCos) { bestCos = cos; best = id; }
                    }
                    if (!best.IsValid || !network.TryGetEdge(best, out var chosen)) return;
                    visited.Add(best);
                    output.Add(best);
                    node = chosen.StartNode == node ? chosen.EndNode : chosen.StartNode;
                    current = chosen;
                }
            }

            static Vec2 Outward(in RoadEdge edge, EntityId node)
            {
                var tangent = edge.StartNode == node ? edge.Curve.Tangent(0f) : edge.Curve.Tangent(1f) * -1f;
                var flat = new Vec2(tangent.X, tangent.Z);
                return flat.LengthSq > 1e-8f ? flat.Normalized : flat;
            }
        }

        /// <summary>
        /// Cuts [distA, distB] out of an edge as its own edge, keeping every flag on the outer pieces.
        /// Ends within <see cref="PartialBulldozeSnapDistance"/> of a node snap to it; a span covering the
        /// whole edge returns the edge itself with no record.
        /// </summary>
        public static bool TrySplitEdgeSpan(RoadNetworkV2 network, EntityId edgeId, float distA, float distB,
            out EntityId middle, out RoadBuildUndoRecord undo)
        {
            middle = default;
            undo = null;
            if (network == null || !network.TryGetEdge(edgeId, out var edge)) return false;
            if (!float.IsFinite(distA) || !float.IsFinite(distB)) return false;
            ResolvePartialBulldozeSpan(edge.Length, distA, distB, out float startDist, out float endDist);
            bool atStart = startDist <= 1e-4f;
            bool atEnd = endDist >= edge.Length - 1e-4f;
            if (atStart && atEnd)
            {
                middle = edgeId;
                return true;
            }
            if (endDist - startDist < 1f) return false;
            float tA = atStart ? 0f : edge.Curve.ParameterAtDistance(startDist);
            float tB = atEnd ? 1f : edge.Curve.ParameterAtDistance(endDist);
            if ((!atStart && (tA <= EndTolerance || tA >= 1f - EndTolerance)) ||
                (!atEnd && (tB <= EndTolerance || tB >= 1f - EndTolerance)) || tB <= tA + EndTolerance) return false;

            const RoadEditFlags startOnly = RoadEditFlags.NoLeftTurnStart | RoadEditFlags.ForceTrafficLightStart |
                RoadEditFlags.NoCrosswalkStart | RoadEditFlags.StopSignStart | RoadEditFlags.PedestrianOverpassStart | RoadEditFlags.YieldStart | RoadEditFlags.HighwayRampShoulderStart;
            const RoadEditFlags endOnly = RoadEditFlags.NoLeftTurnEnd | RoadEditFlags.ForceTrafficLightEnd |
                RoadEditFlags.NoCrosswalkEnd | RoadEditFlags.StopSignEnd | RoadEditFlags.PedestrianOverpassEnd | RoadEditFlags.YieldEnd | RoadEditFlags.HighwayRampShoulderEnd;

            EntityId mid = default;
            RoadBuildUndoRecord record = null;
            network.Execute(n =>
            {
                record = new RoadBuildUndoRecord(n);
                var laneMasks = CaptureSplitLaneMasks(n, edge);
                n.RemoveEdge(edge.Id, pruneOrphanNodes: false);
                var from = edge.StartNode;
                var fromPos = edge.Curve.P0;
                if (!atStart)
                {
                    var posA = edge.Curve.Evaluate(tA);
                    var nodeA = n.AddNode(posA);
                    Keep(n.AddEdge(edge.StartNode, nodeA, Section(edge.Curve, 0f, tA, edge.Curve.P0, posA),
                        edge.Kind, edge.Elevation, edge.LaneFlags, edge.EditFlags & ~endOnly, edge.Bridge.Section(0f, tA)),
                        keepsStart: true, keepsEnd: false);
                    from = nodeA;
                    fromPos = posA;
                }
                var to = edge.EndNode;
                var toPos = edge.Curve.P3;
                if (!atEnd)
                {
                    var posB = edge.Curve.Evaluate(tB);
                    var nodeB = n.AddNode(posB);
                    Keep(n.AddEdge(nodeB, edge.EndNode, Section(edge.Curve, tB, 1f, posB, edge.Curve.P3),
                        edge.Kind, edge.Elevation, edge.LaneFlags, edge.EditFlags & ~startOnly, edge.Bridge.Section(tB, 1f)),
                        keepsStart: false, keepsEnd: true);
                    to = nodeB;
                    toPos = posB;
                }
                var midFlags = edge.EditFlags & ~((atStart ? 0 : startOnly) | (atEnd ? 0 : endOnly));
                mid = n.AddEdge(from, to, Section(edge.Curve, tA, tB, fromPos, toPos),
                    edge.Kind, edge.Elevation, edge.LaneFlags, midFlags, edge.Bridge.Section(tA, tB));
                Keep(mid, keepsStart: atStart, keepsEnd: atEnd);

                void Keep(EntityId id, bool keepsStart, bool keepsEnd)
                {
                    ApplySplitLaneMasks(n, id, laneMasks, keepsStart, keepsEnd);
                    if (edge.TrafficLoad == 0f || !n.TryGetEdge(id, out var child)) return;
                    child.TrafficLoad = edge.TrafficLoad;
                    n.UpdateEdge(child);
                }
            });
            middle = mid;
            undo = record;
            return true;
        }

        private readonly struct PresetLeg
        {
            internal readonly int From, To;
            internal readonly CubicBezier3D Curve;
            internal readonly RoadKind Kind;
            internal readonly RoadElevationMode Mode;

            internal PresetLeg(int from, int to, CubicBezier3D curve, RoadKind kind, RoadElevationMode mode)
            {
                From = from;
                To = to;
                Curve = curve;
                Kind = kind;
                Mode = mode;
            }
        }

        public static bool TryPlaceTrumpetInterchange(RoadNetworkV2 network, ContinuousHeightmap terrain,
            Vec2 center, float yawRadians, bool quoteOnly, out RoadBuildPlan plan) =>
            TryPlaceTrumpetInterchange(network, terrain, center, yawRadians, quoteOnly, out plan, out _);

        public static bool TryPlaceTrumpetInterchange(RoadNetworkV2 network, ContinuousHeightmap terrain,
            Vec2 center, float yawRadians, bool quoteOnly, out RoadBuildPlan plan, out RoadBuildUndoRecord undo)
        {
            undo = null;
            plan = new RoadBuildPlan { Owner = network, Terrain = terrain, Version = network?.Version ?? 0 };
            if (network == null || !float.IsFinite(center.X) || !float.IsFinite(center.Z) || !float.IsFinite(yawRadians))
            {
                plan.Failure = RoadBuildFailure.InvalidTarget;
                return false;
            }

            float cos = MathF.Cos(yawRadians), sin = MathF.Sin(yawRadians);
            float baseY = terrain != null ? terrain.SampleHeight(center.X, center.Z) : 0f;
            float deckY = baseY + 5f;
            float midY = baseY + 2.5f;

            Vec3 W(float lx, float lz, float y) =>
                new Vec3(center.X + lx * cos - lz * sin, y, center.Z + lx * sin + lz * cos);

            // Nodes:
            // 0..3: Main E-W Highway at baseY: W0(-120,0), W1(-75,0), E1(+75,0), E0(+120,0)
            // 4..6: T-Branch N-S Highway: S0(0,+145,baseY), S1(0,+55,deckY), S2(0,-20,deckY)
            // 7: SE elevated loop midpoint L1(+45,-55,midY)
            var nodes = new Vec3[]
            {
                W(-120, 0, baseY),   // 0: W0
                W(-75, 0, baseY),    // 1: W1
                W(75, 0, baseY),     // 2: E1
                W(120, 0, baseY),    // 3: E0
                W(0, 145, baseY),    // 4: S0 (North stem ground end)
                W(0, 55, deckY),     // 5: S1 (North stem elevated junction)
                W(0, -20, deckY),    // 6: S2 (Overpass south end)
                W(45, -55, midY),    // 7: L1 (Trumpet loop apex)
            };

            var legs = new PresetLeg[]
            {
                // Main E-W highway (Ground)
                new PresetLeg(0, 1, CubicBezier3D.Line(nodes[0], nodes[1]), RoadKind.Highway, RoadElevationMode.Ground),
                new PresetLeg(1, 2, CubicBezier3D.Line(nodes[1], nodes[2]), RoadKind.Highway, RoadElevationMode.Ground),
                new PresetLeg(2, 3, CubicBezier3D.Line(nodes[2], nodes[3]), RoadKind.Highway, RoadElevationMode.Ground),
                // T-stem highway rising smoothly (5m over 90m = 5.56% <= 7%) to overpass over main highway
                new PresetLeg(4, 5, CubicBezier3D.Line(nodes[4], nodes[5]), RoadKind.Highway, RoadElevationMode.Elevated),
                new PresetLeg(5, 6, CubicBezier3D.Line(nodes[5], nodes[6]), RoadKind.Highway, RoadElevationMode.Elevated),
                // Direct outer ramp NW (W1 -> S1)
                new PresetLeg(1, 5, new CubicBezier3D(nodes[1], W(-45, 10, baseY + 1.65f), W(-15, 40, baseY + 3.35f), nodes[5]), RoadKind.HighwayRamp, RoadElevationMode.Elevated),
                // Direct outer ramp NE (S1 -> E1)
                new PresetLeg(5, 2, new CubicBezier3D(nodes[5], W(15, 40, baseY + 3.35f), W(45, 10, baseY + 1.65f), nodes[2]), RoadKind.HighwayRamp, RoadElevationMode.Elevated),
                // Trumpet loop ramp SE (S2 -> L1 -> E1)
                new PresetLeg(6, 7, new CubicBezier3D(nodes[6], W(5, -50, baseY + 4.15f), W(25, -60, baseY + 3.35f), nodes[7]), RoadKind.HighwayRamp, RoadElevationMode.Elevated),
                new PresetLeg(7, 2, new CubicBezier3D(nodes[7], W(68, -48, baseY + 1.65f), W(75, -24, baseY + 0.85f), nodes[2]), RoadKind.HighwayRamp, RoadElevationMode.Elevated),
                // Semi-directional ramp SW (W1 -> S2)
                new PresetLeg(1, 6, new CubicBezier3D(nodes[1], W(-65, -35, baseY + 1.65f), W(-25, -45, baseY + 3.35f), nodes[6]), RoadKind.HighwayRamp, RoadElevationMode.Elevated),
            };

            return BuildPresetInterchange(network, terrain, nodes, legs, TrumpetInterchangeCost, quoteOnly, plan, out undo);
        }

        public static bool TryPlaceCloverleafInterchange(RoadNetworkV2 network, ContinuousHeightmap terrain,
            Vec2 center, float yawRadians, bool quoteOnly, out RoadBuildPlan plan) =>
            TryPlaceCloverleafInterchange(network, terrain, center, yawRadians, quoteOnly, out plan, out _);

        public static bool TryPlaceCloverleafInterchange(RoadNetworkV2 network, ContinuousHeightmap terrain,
            Vec2 center, float yawRadians, bool quoteOnly, out RoadBuildPlan plan, out RoadBuildUndoRecord undo)
        {
            undo = null;
            plan = new RoadBuildPlan { Owner = network, Terrain = terrain, Version = network?.Version ?? 0 };
            if (network == null || !float.IsFinite(center.X) || !float.IsFinite(center.Z) || !float.IsFinite(yawRadians))
            {
                plan.Failure = RoadBuildFailure.InvalidTarget;
                return false;
            }

            float cos = MathF.Cos(yawRadians), sin = MathF.Sin(yawRadians);
            float baseY = terrain != null ? terrain.SampleHeight(center.X, center.Z) : 0f;
            float deckY = baseY + 5f;
            float midY = baseY + 2.5f;

            Vec3 W(float lx, float lz, float y) =>
                new Vec3(center.X + lx * cos - lz * sin, y, center.Z + lx * sin + lz * cos);

            // Nodes:
            // 0..5: E-W Highway (Ground at baseY): W0(-145), W1(-95), W2(-40), E2(+40), E1(+95), E0(+145)
            // 6..11: N-S Highway (Elevated at deckY over center, descending to baseY at ±185): S0(-185), S1(-95), S2(-40), N2(+40), N1(+95), N0(+185)
            // 12..15: 4 quadrant cloverleaf loop apexes at (±42, ±42, midY)
            var nodes = new Vec3[]
            {
                W(-145, 0, baseY),   // 0: W0
                W(-95, 0, baseY),    // 1: W1
                W(-40, 0, baseY),    // 2: W2
                W(40, 0, baseY),     // 3: E2
                W(95, 0, baseY),     // 4: E1
                W(145, 0, baseY),    // 5: E0
                W(0, -185, baseY),   // 6: S0
                W(0, -95, deckY),    // 7: S1
                W(0, -40, deckY),    // 8: S2
                W(0, 40, deckY),     // 9: N2
                W(0, 95, deckY),     // 10: N1
                W(0, 185, baseY),    // 11: N0
                W(42, 42, midY),     // 12: NE loop apex
                W(-42, 42, midY),    // 13: NW loop apex
                W(-42, -42, midY),   // 14: SW loop apex
                W(42, -42, midY),    // 15: SE loop apex
            };

            var legs = new PresetLeg[]
            {
                // E-W Highway (Ground)
                new PresetLeg(0, 1, CubicBezier3D.Line(nodes[0], nodes[1]), RoadKind.Highway, RoadElevationMode.Ground),
                new PresetLeg(1, 2, CubicBezier3D.Line(nodes[1], nodes[2]), RoadKind.Highway, RoadElevationMode.Ground),
                new PresetLeg(2, 3, CubicBezier3D.Line(nodes[2], nodes[3]), RoadKind.Highway, RoadElevationMode.Ground),
                new PresetLeg(3, 4, CubicBezier3D.Line(nodes[3], nodes[4]), RoadKind.Highway, RoadElevationMode.Ground),
                new PresetLeg(4, 5, CubicBezier3D.Line(nodes[4], nodes[5]), RoadKind.Highway, RoadElevationMode.Ground),
                // N-S Highway (Elevated overpass across E-W, 5m over 90m = 5.56% <= 7%)
                new PresetLeg(6, 7, CubicBezier3D.Line(nodes[6], nodes[7]), RoadKind.Highway, RoadElevationMode.Elevated),
                new PresetLeg(7, 8, CubicBezier3D.Line(nodes[7], nodes[8]), RoadKind.Highway, RoadElevationMode.Elevated),
                new PresetLeg(8, 9, CubicBezier3D.Line(nodes[8], nodes[9]), RoadKind.Highway, RoadElevationMode.Elevated),
                new PresetLeg(9, 10, CubicBezier3D.Line(nodes[9], nodes[10]), RoadKind.Highway, RoadElevationMode.Elevated),
                new PresetLeg(10, 11, CubicBezier3D.Line(nodes[10], nodes[11]), RoadKind.Highway, RoadElevationMode.Elevated),
                // 4 Outer Right-Turn Ramps
                new PresetLeg(4, 10, new CubicBezier3D(nodes[4], W(88, 35, baseY + 1.65f), W(35, 88, baseY + 3.35f), nodes[10]), RoadKind.HighwayRamp, RoadElevationMode.Elevated),
                new PresetLeg(10, 1, new CubicBezier3D(nodes[10], W(-35, 88, baseY + 3.35f), W(-88, 35, baseY + 1.65f), nodes[1]), RoadKind.HighwayRamp, RoadElevationMode.Elevated),
                new PresetLeg(1, 7, new CubicBezier3D(nodes[1], W(-88, -35, baseY + 1.65f), W(-35, -88, baseY + 3.35f), nodes[7]), RoadKind.HighwayRamp, RoadElevationMode.Elevated),
                new PresetLeg(7, 4, new CubicBezier3D(nodes[7], W(35, -88, baseY + 3.35f), W(88, -35, baseY + 1.65f), nodes[4]), RoadKind.HighwayRamp, RoadElevationMode.Elevated),
                // 4 Inner Cloverleaf Loop Ramps (2 segments per quadrant)
                // NE loop: E2 -> L_NE -> N2
                new PresetLeg(3, 12, new CubicBezier3D(nodes[3], W(58, 12, baseY + 0.83f), W(58, 34, baseY + 1.67f), nodes[12]), RoadKind.HighwayRamp, RoadElevationMode.Elevated),
                new PresetLeg(12, 9, new CubicBezier3D(nodes[12], W(34, 58, baseY + 3.33f), W(12, 58, baseY + 4.17f), nodes[9]), RoadKind.HighwayRamp, RoadElevationMode.Elevated),
                // NW loop: N2 -> L_NW -> W2
                new PresetLeg(9, 13, new CubicBezier3D(nodes[9], W(-12, 58, baseY + 4.17f), W(-34, 58, baseY + 3.33f), nodes[13]), RoadKind.HighwayRamp, RoadElevationMode.Elevated),
                new PresetLeg(13, 2, new CubicBezier3D(nodes[13], W(-58, 34, baseY + 1.67f), W(-58, 12, baseY + 0.83f), nodes[2]), RoadKind.HighwayRamp, RoadElevationMode.Elevated),
                // SW loop: W2 -> L_SW -> S2
                new PresetLeg(2, 14, new CubicBezier3D(nodes[2], W(-58, -12, baseY + 0.83f), W(-58, -34, baseY + 1.67f), nodes[14]), RoadKind.HighwayRamp, RoadElevationMode.Elevated),
                new PresetLeg(14, 8, new CubicBezier3D(nodes[14], W(-34, -58, baseY + 3.33f), W(-12, -58, baseY + 4.17f), nodes[8]), RoadKind.HighwayRamp, RoadElevationMode.Elevated),
                // SE loop: S2 -> L_SE -> E2
                new PresetLeg(8, 15, new CubicBezier3D(nodes[8], W(12, -58, baseY + 4.17f), W(34, -58, baseY + 3.33f), nodes[15]), RoadKind.HighwayRamp, RoadElevationMode.Elevated),
                new PresetLeg(15, 3, new CubicBezier3D(nodes[15], W(58, -34, baseY + 1.67f), W(58, -12, baseY + 0.83f), nodes[3]), RoadKind.HighwayRamp, RoadElevationMode.Elevated),
            };

            return BuildPresetInterchange(network, terrain, nodes, legs, CloverleafInterchangeCost, quoteOnly, plan, out undo);
        }

        public const float InterchangeWeldTolerance = 2.5f;
        public const float InterchangeStubSnapRadius = 48f;
        public const float InterchangeAxisAlignRadius = 70f;
        private const float InterchangeWeldEndTolerance = 0.02f;

        private readonly struct InterchangeArm
        {
            internal readonly float LocalX, LocalZ, OutwardAngle;
            internal InterchangeArm(float localX, float localZ, float outwardAngle)
            {
                LocalX = localX;
                LocalZ = localZ;
                OutwardAngle = outwardAngle;
            }
        }

        private static readonly InterchangeArm[] TrumpetArms =
        {
            new InterchangeArm(-120f, 0f, MathF.PI),
            new InterchangeArm(120f, 0f, 0f),
            new InterchangeArm(0f, 145f, MathF.PI * 0.5f),
        };

        private static readonly InterchangeArm[] CloverleafArms =
        {
            new InterchangeArm(-145f, 0f, MathF.PI),
            new InterchangeArm(145f, 0f, 0f),
            new InterchangeArm(0f, -185f, -MathF.PI * 0.5f),
            new InterchangeArm(0f, 185f, MathF.PI * 0.5f),
        };

        /// <summary>
        /// Snaps and auto-aligns a preset interchange (Trumpet or Cloverleaf) to the nearest open highway/road stub
        /// within 48 m, or auto-aligns its yaw to the nearest highway axis within 70 m.
        /// </summary>
        public static void SnapInterchangePlacement(RoadNetworkV2 network, ContinuousHeightmap terrain,
            bool isCloverleaf, Vec2 rawCenter, float currentYawRad,
            out Vec2 snappedCenter, out float snappedYawRad, out bool snappedToRoad)
        {
            float baseYaw = float.IsFinite(currentYawRad) ? NormalizeAngleRad(currentYawRad) : 0f;
            snappedCenter = rawCenter;
            snappedYawRad = baseYaw;
            snappedToRoad = false;
            if (network == null || !float.IsFinite(rawCenter.X) || !float.IsFinite(rawCenter.Z)) return;

            var arms = isCloverleaf ? CloverleafArms : TrumpetArms;
            var nodeBuf = new List<EntityId>();
            var edgeBuf = new List<EntityId>();

            // Priority 1: Snap & auto-align to an existing open road stub (preferring Highway stubs).
            // First check near rawCenter (tapping directly near a highway end); if none found, check near arm tips.
            if (TrySnapInterchangeToNearbyStub(network, terrain, isCloverleaf, arms, rawCenter, baseYaw, nodeBuf, edgeBuf,
                out var bestStubCenter, out float bestStubYaw))
            {
                snappedCenter = bestStubCenter;
                snappedYawRad = bestStubYaw;
                snappedToRoad = true;
                return;
            }

            float cosBase = MathF.Cos(baseYaw), sinBase = MathF.Sin(baseYaw);
            for (int a = 0; a < arms.Length; a++)
            {
                var tip = new Vec2(
                    rawCenter.X + arms[a].LocalX * cosBase - arms[a].LocalZ * sinBase,
                    rawCenter.Z + arms[a].LocalX * sinBase + arms[a].LocalZ * cosBase);
                if (TrySnapInterchangeToNearbyStub(network, terrain, isCloverleaf, arms, tip, baseYaw, nodeBuf, edgeBuf,
                    out bestStubCenter, out bestStubYaw))
                {
                    snappedCenter = bestStubCenter;
                    snappedYawRad = bestStubYaw;
                    snappedToRoad = true;
                    return;
                }
            }

            // Priority 2: Auto-align yaw parallel to the nearest Highway axis within 70 m (nearest 90 deg increment).
            edgeBuf.Clear();
            network.QueryEdgesInRadius(rawCenter, InterchangeAxisAlignRadius, edgeBuf);
            float bestDistSq = InterchangeAxisAlignRadius * InterchangeAxisAlignRadius;
            bool foundHighway = false;
            float highwayAxisAngle = 0f;

            for (int i = 0; i < edgeBuf.Count; i++)
            {
                if (!network.TryGetEdge(edgeBuf[i], out var edge) || edge.Kind != RoadKind.Highway) continue;
                edge.Curve.ClosestPoint(rawCenter, out float nearT, out float distSq);
                if (distSq > bestDistSq) continue;
                var tan = XZ(edge.Curve.Tangent(nearT));
                if (tan.LengthSq < 1e-6f) tan = XZ(edge.Curve.P3 - edge.Curve.P0);
                if (tan.LengthSq < 1e-6f) continue;
                bestDistSq = distSq;
                highwayAxisAngle = MathF.Atan2(tan.Z, tan.X);
                foundHighway = true;
            }

            if (foundHighway)
            {
                float delta = DeltaAngleRad(highwayAxisAngle, baseYaw);
                float quarterStep = MathF.Round(delta / (MathF.PI * 0.5f)) * (MathF.PI * 0.5f);
                snappedYawRad = NormalizeAngleRad(highwayAxisAngle + quarterStep);
            }
        }

        private static bool TrySnapInterchangeToNearbyStub(RoadNetworkV2 network, ContinuousHeightmap terrain,
            bool isCloverleaf, InterchangeArm[] arms, Vec2 queryPoint, float currentYawRad,
            List<EntityId> nodeBuf, List<EntityId> edgeBuf,
            out Vec2 snappedCenter, out float snappedYawRad)
        {
            snappedCenter = default;
            snappedYawRad = currentYawRad;

            nodeBuf.Clear();
            network.QueryNodesInRadius(queryPoint, InterchangeStubSnapRadius, nodeBuf);
            if (nodeBuf.Count == 0) return false;

            float maxDistSq = InterchangeStubSnapRadius * InterchangeStubSnapRadius;
            var stubCandidates = new List<(EntityId NodeId, Vec2 Pos, float BackAngle, int Tier, float DistSq)>();

            for (int i = 0; i < nodeBuf.Count; i++)
            {
                if (!network.TryGetNode(nodeBuf[i], out var node) || node.IsMapGate) continue;
                var pos2 = new Vec2(node.Position.X, node.Position.Z);
                float distSq = (pos2 - queryPoint).LengthSq;
                if (distSq > maxDistSq) continue;

                edgeBuf.Clear();
                network.GetConnectedEdges(node.Id, edgeBuf);
                if (edgeBuf.Count != 1) continue;
                if (!network.TryGetEdge(edgeBuf[0], out var edge)) continue;
                if (edge.Kind == RoadKind.Pedestrian) continue;

                var backDir = EdgeDirectionFromNode(edge, node.Id);
                if (backDir.LengthSq < 1e-6f) continue;
                int tier = edge.Kind == RoadKind.Highway || edge.Kind == RoadKind.HighwayRamp ? 0 : 1;
                stubCandidates.Add((node.Id, pos2, MathF.Atan2(backDir.Z, backDir.X), tier, distSq));
            }

            if (stubCandidates.Count == 0) return false;
            stubCandidates.Sort((a, b) =>
            {
                int tc = a.Tier.CompareTo(b.Tier);
                return tc != 0 ? tc : a.DistSq.CompareTo(b.DistSq);
            });

            bool hasFallback = false;
            Vec2 fallbackCenter = default;
            float fallbackYaw = currentYawRad;

            for (int s = 0; s < stubCandidates.Count; s++)
            {
                var stub = stubCandidates[s];
                bool foundValid = false;
                float bestValidDelta = float.MaxValue;
                Vec2 bestValidCenter = default;
                float bestValidYaw = currentYawRad;

                float bestAnyDelta = float.MaxValue;
                Vec2 bestAnyCenter = default;
                float bestAnyYaw = currentYawRad;

                for (int a = 0; a < arms.Length; a++)
                {
                    float candYaw = NormalizeAngleRad(stub.BackAngle - arms[a].OutwardAngle);
                    float c = MathF.Cos(candYaw), sn = MathF.Sin(candYaw);
                    var candCenter = new Vec2(
                        stub.Pos.X - (arms[a].LocalX * c - arms[a].LocalZ * sn),
                        stub.Pos.Z - (arms[a].LocalX * sn + arms[a].LocalZ * c));
                    float angleDelta = MathF.Abs(DeltaAngleRad(candYaw, currentYawRad));

                    if (angleDelta < bestAnyDelta)
                    {
                        bestAnyDelta = angleDelta;
                        bestAnyCenter = candCenter;
                        bestAnyYaw = candYaw;
                    }

                    bool valid = isCloverleaf
                        ? TryPlaceCloverleafInterchange(network, terrain, candCenter, candYaw, true, out _)
                        : TryPlaceTrumpetInterchange(network, terrain, candCenter, candYaw, true, out _);
                    if (valid && angleDelta < bestValidDelta)
                    {
                        foundValid = true;
                        bestValidDelta = angleDelta;
                        bestValidCenter = candCenter;
                        bestValidYaw = candYaw;
                    }
                }

                if (foundValid)
                {
                    snappedCenter = bestValidCenter;
                    snappedYawRad = bestValidYaw;
                    return true;
                }

                if (!hasFallback)
                {
                    hasFallback = true;
                    fallbackCenter = bestAnyCenter;
                    fallbackYaw = bestAnyYaw;
                }
            }

            if (hasFallback)
            {
                snappedCenter = fallbackCenter;
                snappedYawRad = fallbackYaw;
                return true;
            }
            return false;
        }

        private static Vec2 EdgeDirectionFromNode(in RoadEdge edge, EntityId nodeId)
        {
            Vec2 dir = edge.StartNode == nodeId
                ? XZ(edge.Curve.Tangent(0f))
                : XZ(edge.Curve.Tangent(1f)) * -1f;
            if (dir.LengthSq < 1e-6f)
                dir = edge.StartNode == nodeId ? XZ(edge.Curve.P3 - edge.Curve.P0) : XZ(edge.Curve.P0 - edge.Curve.P3);
            float len = dir.Length;
            return len > 1e-6f ? dir / len : default;
        }

        private static bool StubOverlapsLeg(in CubicBezier3D legCurve, bool atLegStart, in RoadEdge other, EntityId weldNodeId)
        {
            Vec2 legInward = atLegStart ? XZ(legCurve.P3 - legCurve.P0) : XZ(legCurve.P0 - legCurve.P3);
            float legLen = legInward.Length;
            if (legLen <= 1e-6f) return false;
            legInward /= legLen;
            Vec2 otherOutward = EdgeDirectionFromNode(other, weldNodeId);
            if (otherOutward.LengthSq <= 1e-6f) return false;
            return Vec2.Dot(legInward, otherOutward) > 0.5f;
        }

        private static float NormalizeAngleRad(float rad)
        {
            const float TwoPi = MathF.PI * 2f;
            rad %= TwoPi;
            if (rad < 0f) rad += TwoPi;
            return rad;
        }

        private static float DeltaAngleRad(float fromRad, float toRad)
        {
            const float TwoPi = MathF.PI * 2f;
            float diff = (toRad - fromRad) % TwoPi;
            if (diff > MathF.PI) diff -= TwoPi;
            if (diff < -MathF.PI) diff += TwoPi;
            return diff;
        }

        private static bool BuildPresetInterchange(RoadNetworkV2 network, ContinuousHeightmap terrain,
            Vec3[] nodes, PresetLeg[] legs, int cost, bool quoteOnly, RoadBuildPlan plan, out RoadBuildUndoRecord undo)
        {
            undo = null;
            float limit = Math.Min(network.WorldSize, terrain?.WorldSize ?? network.WorldSize);
            var candidates = new List<EntityId>();
            var hits = new List<CurveIntersection>();

            // Identify outer terminal nodes (degree 1 in the preset) and allow welding to existing open road stubs.
            var presetDegree = new int[nodes.Length];
            for (int i = 0; i < legs.Length; i++)
            {
                presetDegree[legs[i].From]++;
                presetDegree[legs[i].To]++;
            }

            var weldedNodes = new EntityId[nodes.Length];
            var nearbyNodes = new List<EntityId>();
            var connected = new List<EntityId>();
            float weldRadiusSq = InterchangeWeldTolerance * InterchangeWeldTolerance;

            for (int i = 0; i < nodes.Length; i++)
            {
                if (presetDegree[i] != 1) continue;
                nearbyNodes.Clear();
                var p2 = new Vec2(nodes[i].X, nodes[i].Z);
                network.QueryNodesInRadius(p2, InterchangeWeldTolerance, nearbyNodes);
                float bestDistSq = weldRadiusSq;
                EntityId bestNodeId = default;
                Vec3 bestPos = default;

                for (int j = 0; j < nearbyNodes.Count; j++)
                {
                    if (!network.TryGetNode(nearbyNodes[j], out var existing) || existing.IsMapGate) continue;
                    bool alreadyUsed = false;
                    for (int k = 0; k < i; k++)
                    {
                        if (weldedNodes[k] == existing.Id) { alreadyUsed = true; break; }
                    }
                    if (alreadyUsed) continue;

                    float dx = existing.Position.X - nodes[i].X;
                    float dz = existing.Position.Z - nodes[i].Z;
                    float distSq = dx * dx + dz * dz;
                    if (distSq > bestDistSq) continue;
                    if (Math.Abs(existing.Position.Y - nodes[i].Y) > MinVerticalClearance) continue;

                    connected.Clear();
                    network.GetConnectedEdges(existing.Id, connected);
                    if (connected.Count > 1) continue;

                    bestDistSq = distSq;
                    bestNodeId = existing.Id;
                    bestPos = existing.Position;
                }

                if (bestNodeId.IsValid)
                {
                    weldedNodes[i] = bestNodeId;
                    nodes[i] = bestPos;
                }
            }

            // Re-anchor terminal straight legs onto any welded existing node positions so curves meet cleanly.
            for (int i = 0; i < legs.Length; i++)
            {
                var leg = legs[i];
                if (weldedNodes[leg.From].IsValid || weldedNodes[leg.To].IsValid)
                {
                    legs[i] = new PresetLeg(leg.From, leg.To, CubicBezier3D.Line(nodes[leg.From], nodes[leg.To]), leg.Kind, leg.Mode);
                }
            }

            for (int i = 0; i < legs.Length; i++)
            {
                var leg = legs[i];
                var profile = RoadProfile.Get(leg.Kind);
                var shapeFailure = Shape(leg.Curve, profile);
                if (shapeFailure != RoadBuildFailure.None)
                {
                    plan.Failure = shapeFailure;
                    return false;
                }
                var box = leg.Curve.ComputeBounds2D(profile.HalfWidth);
                if (box.MinX < 0 || box.MinZ < 0 || box.MaxX > limit || box.MaxZ > limit)
                {
                    plan.Failure = RoadBuildFailure.OutOfBounds;
                    return false;
                }
                if (terrain != null && leg.Mode == RoadElevationMode.Ground)
                {
                    int steps = Math.Max(4, (int)MathF.Ceiling(leg.Curve.Length / 4f));
                    for (int s = 0; s <= steps; s++)
                    {
                        var p = leg.Curve.Evaluate(s / (float)steps);
                        if (!terrain.IsLand(p.X, p.Z))
                        {
                            plan.Failure = RoadBuildFailure.ObstacleBlocked;
                            return false;
                        }
                    }
                }
                EntityId weldFrom = weldedNodes[leg.From];
                EntityId weldTo = weldedNodes[leg.To];
                network.QueryEdgesInBounds(box, candidates);
                for (int c = 0; c < candidates.Count; c++)
                {
                    network.TryGetEdge(candidates[c], out var other);
                    bool meetsFrom = weldFrom.IsValid && (other.StartNode == weldFrom || other.EndNode == weldFrom);
                    bool meetsTo = weldTo.IsValid && (other.StartNode == weldTo || other.EndNode == weldTo);
                    if (meetsFrom && StubOverlapsLeg(leg.Curve, true, other, weldFrom))
                    {
                        plan.Failure = RoadBuildFailure.InsufficientClearance;
                        return false;
                    }
                    if (meetsTo && StubOverlapsLeg(leg.Curve, false, other, weldTo))
                    {
                        plan.Failure = RoadBuildFailure.InsufficientClearance;
                        return false;
                    }
                    FindIntersectionsXZ(leg.Curve, other.Curve, hits);
                    for (int h = 0; h < hits.Count; h++)
                    {
                        if (hits[h].VerticalGap < MinVerticalClearance)
                        {
                            if ((meetsFrom && hits[h].TA <= InterchangeWeldEndTolerance) ||
                                (meetsTo && hits[h].TA >= 1f - InterchangeWeldEndTolerance))
                                continue;
                            plan.Failure = RoadBuildFailure.InsufficientClearance;
                            return false;
                        }
                    }
                }
                plan.Pieces.Add(leg.Curve);
                plan.PieceElevations.Add(leg.Mode);
            }

            plan.Elevation = legs.Length > 0 ? legs[0].Mode : RoadElevationMode.Ground;
            plan.EstimatedCost = cost;
            plan.Failure = RoadBuildFailure.None;

            if (quoteOnly) return true;

            RoadBuildUndoRecord record = null;
            network.Execute(n =>
            {
                record = new RoadBuildUndoRecord(n);
                var ids = new EntityId[nodes.Length];
                for (int i = 0; i < nodes.Length; i++)
                    ids[i] = weldedNodes[i].IsValid ? weldedNodes[i] : n.AddNode(nodes[i]);
                for (int i = 0; i < legs.Length; i++)
                {
                    var leg = legs[i];
                    n.AddEdge(ids[leg.From], ids[leg.To], leg.Curve, leg.Kind, leg.Mode);
                }
                if (terrain != null)
                {
                    var edits = new List<HeightEdit>();
                    var grading = new List<HeightEdit>();
                    float spacing = Math.Min(2f, terrain.VertexSpacing);
                    for (int i = 0; i < legs.Length; i++)
                    {
                        if (legs[i].Mode != RoadElevationMode.Ground) continue;
                        var curve = legs[i].Curve;
                        int steps = Math.Max(2, (int)Math.Ceiling(curve.Length / spacing));
                        var pts = new Vec3[steps + 1];
                        for (int s = 0; s <= steps; s++)
                        {
                            curve.SampleAtDistance(curve.Length * s / steps, out var pt, out _);
                            pts[s] = pt;
                        }
                        TerrainCutAndFill.ApplyRoadGrading(terrain, pts, RoadProfile.Get(legs[i].Kind).GetGradingHalfWidth(), RoadProfile.DefaultGradingEmbankment, edits);
                        MergeGradingEdits(grading, edits);
                    }
                    if (grading.Count > 0) n.AttachGrading(terrain, new TerrainPatchDiff(grading));
                }
            });

            undo = record;
            return true;
        }
    }
}
