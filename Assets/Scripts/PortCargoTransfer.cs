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

    internal readonly struct PortTransferAnchors
    {
        public readonly PortPoint StackerStandby;
        public readonly PortPoint YardSlot;
        public readonly PortPoint TransferPad;
        public readonly PortPoint ShipSlot;
        public readonly float ClearanceY;
        public readonly float BoomY;

        public PortTransferAnchors(PortPoint stackerStandby, PortPoint yardSlot, PortPoint transferPad,
            PortPoint shipSlot, float clearanceY, float boomY)
        {
            StackerStandby = stackerStandby;
            YardSlot = yardSlot;
            TransferPad = transferPad;
            ShipSlot = shipSlot;
            ClearanceY = clearanceY;
            BoomY = boomY;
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
            PortTransferStage.StackerRelease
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
            _stageDuration = stage switch
            {
                PortTransferStage.StackerApproach => 0.90f,
                PortTransferStage.StackerAlignAndLock => 0.45f,
                PortTransferStage.StackerTransport => 1.15f,
                PortTransferStage.StackerRelease => 0.45f,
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

            switch (Stage)
            {
                case PortTransferStage.StackerApproach:
                    StackerPosition = PortPoint.Lerp(_anchors.StackerStandby, stackerPickup, t);
                    SpreaderPosition = cranePickupHigh;
                    break;
                case PortTransferStage.StackerAlignAndLock:
                    StackerPosition = stackerPickup;
                    SpreaderPosition = cranePickupHigh;
                    break;
                case PortTransferStage.StackerTransport:
                    float carryLift = 0.55f * MathF.Sin(StageProgress * MathF.PI);
                    PortPoint carried = PortPoint.Lerp(stackerPickup, stackerDrop, t);
                    StackerPosition = carried;
                    ContainerPosition = new PortPoint(carried.X, carried.Y + carryLift, carried.Z);
                    SpreaderPosition = cranePickupHigh;
                    break;
                case PortTransferStage.StackerRelease:
                    StackerPosition = PortPoint.Lerp(stackerDrop, _anchors.StackerStandby, t * 0.45f);
                    ContainerPosition = stackerDrop;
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

        private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
        private static float SmoothStep(float t) => t * t * (3f - 2f * t);
    }
}
