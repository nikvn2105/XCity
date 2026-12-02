using System;

namespace XCity
{
    internal enum RailForkliftStage : byte { Idle, Approach, Lift, Carry, Lower, Place, Complete, Cancelled }
    internal enum RailContainerHolder : byte { None, Train, Forklift, Yard, Truck }

    // The source keeps the shipment in the ledger until placement. Only its model
    // changes holder while the load is on the forks, so cancellation needs no rollback.
    internal sealed class RailForkliftTransfer
    {
        private float _elapsed, _duration, _approach, _carry;
        private RailContainerHolder _source, _destination;

        internal RailForkliftStage Stage { get; private set; }
        internal RailContainerHolder Holder { get; private set; }
        internal float Progress => _elapsed / Math.Max(.001f, _duration);
        internal bool Active => Stage is RailForkliftStage.Approach or RailForkliftStage.Lift or
            RailForkliftStage.Carry or RailForkliftStage.Lower or RailForkliftStage.Place;

        internal void Start(bool loading, float approachDistance, float carryDistance)
            => Start(loading ? RailContainerHolder.Yard : RailContainerHolder.Train,
                loading ? RailContainerHolder.Train : RailContainerHolder.Yard, approachDistance, carryDistance);

        internal void StartTruckUnload(float approachDistance, float carryDistance) =>
            Start(RailContainerHolder.Truck, RailContainerHolder.Yard, approachDistance, carryDistance);

        private void Start(RailContainerHolder source, RailContainerHolder destination, float approachDistance, float carryDistance)
        {
            _source = source;
            _destination = destination;
            _approach = Math.Max(.2f, approachDistance / 4f);
            _carry = Math.Max(.2f, carryDistance / 4f);
            Holder = _source;
            Enter(RailForkliftStage.Approach, _approach);
        }

        internal void Advance(float dt)
        {
            while (Active && Stage != RailForkliftStage.Place && dt > 0f)
            {
                float remaining = _duration - _elapsed;
                if (dt < remaining)
                {
                    _elapsed += dt;
                    return;
                }
                dt -= remaining;
                switch (Stage)
                {
                    case RailForkliftStage.Approach:
                        Holder = RailContainerHolder.Forklift;
                        Enter(RailForkliftStage.Lift, .35f);
                        break;
                    case RailForkliftStage.Lift: Enter(RailForkliftStage.Carry, _carry); break;
                    case RailForkliftStage.Carry: Enter(RailForkliftStage.Lower, .35f); break;
                    case RailForkliftStage.Lower: Enter(RailForkliftStage.Place, 0f); break;
                }
            }
        }

        internal void Place(bool applied)
        {
            if (Stage != RailForkliftStage.Place) return;
            if (!applied) { Cancel(); return; }
            Holder = _destination;
            Stage = RailForkliftStage.Complete;
        }

        internal void Cancel()
        {
            if (!Active) return;
            Holder = _source;
            Stage = RailForkliftStage.Cancelled;
        }

        private void Enter(RailForkliftStage stage, float duration)
        {
            Stage = stage;
            _elapsed = 0f;
            _duration = duration;
        }
    }
}
