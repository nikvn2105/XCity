using System;

namespace XCity
{
    internal enum PortTransferDirection
    {
        Export,
        Import
    }

    internal enum ContainerHolder
    {
        None,
        Yard,
        ReachStacker,
        TransferPad,
        CraneSpreader,
        Ship
    }

    internal enum PortTransferStage
    {
        Idle,
        StackerApproach,
        StackerAlignAndLock,
        StackerTransport,
        StackerRelease,
        StackerReturn,
        CraneApproach,
        CraneLowerAndLock,
        CraneHoistClear,
        CraneTrolleyTraverse,
        CraneLowerAndRelease,
        CraneHoistClearExit,
        Completed,
        Cancelled
    }

    internal readonly struct PortPoint
    {
        public readonly float X, Y, Z;

        public PortPoint(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public static PortPoint Lerp(PortPoint a, PortPoint b, float t) =>
            new PortPoint(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);

        public float DistanceTo(PortPoint other)
        {
            float dx = X - other.X, dy = Y - other.Y, dz = Z - other.Z;
            return MathF.Sqrt(dx * dx + dy * dy + dz * dz);
        }
    }

    internal sealed class PortStackerPath
    {
        private readonly PortPoint[] _points;
        private readonly float[] _distances;
        internal float Length => _distances[_distances.Length - 1];

        internal PortStackerPath(PortPoint[] points)
        {
            _points = points;
            _distances = new float[points.Length];
            for (int i = 1; i < points.Length; i++)
                _distances[i] = _distances[i - 1] + points[i - 1].DistanceTo(points[i]);
        }

        internal PortPoint Sample(float t, out PortPoint bearing)
        {
            float distance = Length * Math.Clamp(t, 0f, 1f);
            int end = 1;
            while (end < _points.Length - 1 && distance >= _distances[end]) end++;
            PortPoint a = _points[end - 1], b = _points[end];
            bearing = new PortPoint(b.X - a.X, 0f, b.Z - a.Z);
            float span = _distances[end] - _distances[end - 1];
            return PortPoint.Lerp(a, b, span > .001f ? (distance - _distances[end - 1]) / span : 0f);
        }
    }

    internal readonly struct PortTransferAnchors
    {
        public readonly PortPoint StackerStandby;
        public readonly PortPoint YardSlot;
        public readonly PortPoint TransferPad;
        public readonly PortPoint ShipSlot;
        public readonly float ClearanceY;
        public readonly float BoomY;
        internal readonly PortStackerPath StackerPath;

        public PortTransferAnchors(PortPoint stackerStandby, PortPoint yardSlot, PortPoint transferPad,
            PortPoint shipSlot, float clearanceY, float boomY, PortStackerPath stackerPath = null)
        {
            StackerStandby = stackerStandby;
            YardSlot = yardSlot;
            TransferPad = transferPad;
            ShipSlot = shipSlot;
            ClearanceY = clearanceY;
            BoomY = boomY;
            StackerPath = stackerPath;
        }
    }

    /// <summary>
    /// Pure C# state machine for a single port container handover cycle.
    /// Guarantees a single visible container holder at all times, clearance before
    /// horizontal crane traverse, symmetric export/import stages, and graceful cancellation.
    /// </summary>
    internal sealed class PortCargoTransfer
    {
        private static readonly PortTransferStage[] ExportSequence =
        {
            PortTransferStage.StackerApproach,
            PortTransferStage.StackerAlignAndLock,
            PortTransferStage.StackerTransport,
            PortTransferStage.StackerRelease,
            PortTransferStage.StackerReturn,
            PortTransferStage.CraneApproach,
            PortTransferStage.CraneLowerAndLock,
            PortTransferStage.CraneHoistClear,
            PortTransferStage.CraneTrolleyTraverse,
            PortTransferStage.CraneLowerAndRelease,
            PortTransferStage.CraneHoistClearExit
        };

        private static readonly PortTransferStage[] ImportSequence =
        {
            PortTransferStage.CraneApproach,
            PortTransferStage.CraneLowerAndLock,
            PortTransferStage.CraneHoistClear,
            PortTransferStage.CraneTrolleyTraverse,
            PortTransferStage.CraneLowerAndRelease,
            PortTransferStage.CraneHoistClearExit,
            PortTransferStage.StackerApproach,
            PortTransferStage.StackerAlignAndLock,
            PortTransferStage.StackerTransport,
            PortTransferStage.StackerRelease,
            PortTransferStage.StackerReturn
        };

        private PortTransferAnchors _anchors;
        private PortTransferStage[] _sequence;
        private int _stepIndex;
        private float _stageElapsed;
        private float _stageDuration;

        public PortTransferDirection Direction { get; private set; }
        public PortTransferStage Stage { get; private set; } = PortTransferStage.Idle;
        public ContainerHolder Holder { get; private set; } = ContainerHolder.None;
        public float StageProgress => _stageDuration > 0f ? Clamp01(_stageElapsed / _stageDuration) : 1f;
        public bool IsActive => Stage != PortTransferStage.Idle && Stage != PortTransferStage.Completed && Stage != PortTransferStage.Cancelled;

        public PortPoint ContainerPosition { get; private set; }
        public PortPoint SpreaderPosition { get; private set; }
        public PortPoint StackerPosition { get; private set; }
        internal PortPoint StackerBearing { get; private set; }
        internal float Duration { get; private set; }
        public float LoadSwayOffset { get; private set; }
        public float SpreaderCableLength => MathF.Max(0.15f, _anchors.BoomY - SpreaderPosition.Y);

        public void Start(PortTransferDirection direction, PortTransferAnchors anchors)
        {
            Direction = direction;
            _anchors = anchors;
            _sequence = direction == PortTransferDirection.Export ? ExportSequence : ImportSequence;
            _stepIndex = 0;
            Holder = direction == PortTransferDirection.Export ? ContainerHolder.Yard : ContainerHolder.Ship;
            ContainerPosition = direction == PortTransferDirection.Export ? anchors.YardSlot : anchors.ShipSlot;
            StackerPosition = anchors.StackerStandby;
            SpreaderPosition = new PortPoint(anchors.TransferPad.X, anchors.ClearanceY, anchors.TransferPad.Z);
            LoadSwayOffset = 0f;
            Duration = 0f;
            foreach (PortTransferStage stage in _sequence) Duration += StageDuration(stage);
            EnterStage(_sequence[0]);
            EvaluatePositions();
        }

        public void Cancel()
        {
            if (Stage == PortTransferStage.Idle || Stage == PortTransferStage.Cancelled) return;
            Stage = PortTransferStage.Cancelled;
            Holder = ContainerHolder.None;
            LoadSwayOffset = 0f;
        }

        public void Advance(float dt, bool berthValid, bool shipDocked)
        {
            if (!IsActive) return;
            if (!berthValid || !shipDocked)
            {
                Cancel();
                return;
            }
            if (dt <= 0f) return;

            float remaining = dt;
            while (remaining > 0f && IsActive)
            {
                float needed = _stageDuration - _stageElapsed;
                if (remaining < needed)
                {
                    _stageElapsed += remaining;
                    remaining = 0f;
                }
                else
                {
                    remaining -= needed;
                    _stageElapsed = _stageDuration;
                    CompleteCurrentStage();
                }
            }
            if (IsActive) EvaluatePositions();
        }

        private void EnterStage(PortTransferStage stage)
        {
            Stage = stage;
            _stageElapsed = 0f;
            _stageDuration = StageDuration(stage);
        }

        private float StageDuration(PortTransferStage stage)
        {
            float travel = _anchors.StackerPath == null ? 1.15f : MathF.Max(.65f, _anchors.StackerPath.Length / 4.2f);
            bool export = Direction == PortTransferDirection.Export;
            return stage switch
            {
                PortTransferStage.StackerApproach => _anchors.StackerPath != null && !export ? travel : .90f,
                PortTransferStage.StackerAlignAndLock => 0.45f,
                PortTransferStage.StackerTransport => travel,
                PortTransferStage.StackerRelease => 0.45f,
                PortTransferStage.StackerReturn => _anchors.StackerPath != null && export ? travel : .65f,
                PortTransferStage.CraneApproach => 0.70f,
                PortTransferStage.CraneLowerAndLock => 0.85f,
                PortTransferStage.CraneHoistClear => 0.90f,
                PortTransferStage.CraneTrolleyTraverse => 1.35f,
                PortTransferStage.CraneLowerAndRelease => 0.90f,
                PortTransferStage.CraneHoistClearExit => 0.70f,
                _ => 0.1f
            };
        }

        private void CompleteCurrentStage()
        {
            // Explicit atomic ownership handover at lock / release moments (never duplicated).
            if (Stage == PortTransferStage.StackerAlignAndLock)
                Holder = ContainerHolder.ReachStacker;
            else if (Stage == PortTransferStage.StackerRelease)
                Holder = Direction == PortTransferDirection.Export ? ContainerHolder.TransferPad : ContainerHolder.Yard;
            else if (Stage == PortTransferStage.CraneLowerAndLock)
                Holder = ContainerHolder.CraneSpreader;
            else if (Stage == PortTransferStage.CraneLowerAndRelease)
                Holder = Direction == PortTransferDirection.Export ? ContainerHolder.Ship : ContainerHolder.TransferPad;

            _stepIndex++;
            if (_stepIndex >= _sequence.Length)
            {
                Stage = PortTransferStage.Completed;
                LoadSwayOffset = 0f;
                ContainerPosition = Direction == PortTransferDirection.Export ? _anchors.ShipSlot : _anchors.YardSlot;
                return;
            }
            EnterStage(_sequence[_stepIndex]);
        }

        private void EvaluatePositions()
        {
            float t = SmoothStep(StageProgress);
            bool export = Direction == PortTransferDirection.Export;
            PortPoint stackerPickup = export ? _anchors.YardSlot : _anchors.TransferPad;
            PortPoint stackerDrop = export ? _anchors.TransferPad : _anchors.YardSlot;
            PortPoint cranePickup = export ? _anchors.TransferPad : _anchors.ShipSlot;
            PortPoint craneDrop = export ? _anchors.ShipSlot : _anchors.TransferPad;

            PortPoint cranePickupHigh = new PortPoint(cranePickup.X, _anchors.ClearanceY, cranePickup.Z);
            PortPoint craneDropHigh = new PortPoint(craneDrop.X, _anchors.ClearanceY, craneDrop.Z);
            LoadSwayOffset = 0f;
            StackerBearing = Bearing(stackerPickup, stackerDrop);

            switch (Stage)
            {
                case PortTransferStage.StackerApproach:
                    StackerPosition = _anchors.StackerPath != null && !export
                        ? FollowStackerPath(t, towardsPad: true)
                        : PortPoint.Lerp(_anchors.StackerStandby, stackerPickup, t);
                    SpreaderPosition = cranePickupHigh;
                    break;
                case PortTransferStage.StackerAlignAndLock:
                    StackerPosition = stackerPickup;
                    SpreaderPosition = cranePickupHigh;
                    break;
                case PortTransferStage.StackerTransport:
                    float carryLift = 0.34f * MathF.Sin(StageProgress * MathF.PI);
                    PortPoint carried = _anchors.StackerPath == null ? PortPoint.Lerp(stackerPickup, stackerDrop, t)
                        : FollowStackerPath(t, towardsPad: export);
                    StackerPosition = carried;
                    ContainerPosition = new PortPoint(carried.X, carried.Y + carryLift, carried.Z);
                    SpreaderPosition = cranePickupHigh;
                    break;
                case PortTransferStage.StackerRelease:
                    StackerPosition = stackerDrop;
                    ContainerPosition = stackerDrop;
                    SpreaderPosition = cranePickupHigh;
                    break;
                case PortTransferStage.StackerReturn:
                    StackerPosition = _anchors.StackerPath != null && export
                        ? FollowStackerPath(t, towardsPad: false)
                        : PortPoint.Lerp(stackerDrop, _anchors.StackerStandby, t);
                    SpreaderPosition = cranePickupHigh;
                    break;
                case PortTransferStage.CraneApproach:
                    StackerPosition = _anchors.StackerStandby;
                    SpreaderPosition = PortPoint.Lerp(craneDropHigh, cranePickupHigh, t);
                    ContainerPosition = cranePickup;
                    break;
                case PortTransferStage.CraneLowerAndLock:
                    StackerPosition = _anchors.StackerStandby;
                    SpreaderPosition = PortPoint.Lerp(cranePickupHigh, cranePickup, t);
                    ContainerPosition = cranePickup;
                    break;
                case PortTransferStage.CraneHoistClear:
                    StackerPosition = _anchors.StackerStandby;
                    SpreaderPosition = PortPoint.Lerp(cranePickup, cranePickupHigh, t);
                    ContainerPosition = SpreaderPosition;
                    break;
                case PortTransferStage.CraneTrolleyTraverse:
                    StackerPosition = _anchors.StackerStandby;
                    SpreaderPosition = PortPoint.Lerp(cranePickupHigh, craneDropHigh, t);
                    // Subtle pendulum sway during trolley acceleration/deceleration, damped to 0 at endpoints.
                    LoadSwayOffset = MathF.Sin(StageProgress * MathF.PI * 2f) * (1f - StageProgress * 0.65f) * 0.16f;
                    ContainerPosition = new PortPoint(SpreaderPosition.X + LoadSwayOffset, SpreaderPosition.Y, SpreaderPosition.Z);
                    break;
                case PortTransferStage.CraneLowerAndRelease:
                    StackerPosition = _anchors.StackerStandby;
                    SpreaderPosition = PortPoint.Lerp(craneDropHigh, craneDrop, t);
                    ContainerPosition = SpreaderPosition;
                    break;
                case PortTransferStage.CraneHoistClearExit:
                    StackerPosition = _anchors.StackerStandby;
                    SpreaderPosition = PortPoint.Lerp(craneDrop, craneDropHigh, t);
                    ContainerPosition = craneDrop;
                    break;
            }
        }

        private PortPoint FollowStackerPath(float t, bool towardsPad)
        {
            PortPoint point = _anchors.StackerPath.Sample(towardsPad ? t : 1f - t, out var facing);
            StackerBearing = towardsPad ? facing : new PortPoint(-facing.X, 0f, -facing.Z);
            return point;
        }

        private static PortPoint Bearing(PortPoint from, PortPoint to) =>
            new PortPoint(to.X - from.X, 0f, to.Z - from.Z);

        private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
        private static float SmoothStep(float t) => t * t * (3f - 2f * t);
    }
}
