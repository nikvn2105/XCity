using System;
using System.Collections.Generic;

namespace XCity
{
    internal enum FreightSource { Warehouse, Industry, PortYard, OffMap }
    internal enum FreightLeg { Outbound, Unloading, Returning, Waiting, Complete }

    internal readonly struct FreightOrder : IEquatable<FreightOrder>
    {
        internal readonly FreightSource Source;
        internal readonly int Origin, Destination;
        internal readonly bool PortExport;
        internal bool IsOffMap => Source == FreightSource.OffMap;
        internal bool IsOutsideExport => IsOffMap && Destination < 0;
        internal bool IsContainer => Source == FreightSource.PortYard || PortExport;

        internal FreightOrder(FreightSource source, int origin, int destination, bool portExport = false)
        {
            Source = source;
            Origin = origin;
            Destination = destination;
            PortExport = portExport;
        }

        public bool Equals(FreightOrder other) => Source == other.Source && Origin == other.Origin &&
            Destination == other.Destination && PortExport == other.PortExport;
        public override bool Equals(object value) => value is FreightOrder other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Source, Origin, Destination, PortExport);
    }

    // Presentation only: orders are observations of simulated handoffs, never stock reservations.
    internal sealed class FreightMissionQueue
    {
        internal const int ActiveLimit = 16;

        private readonly List<FreightOrder> _pending = new List<FreightOrder>();
        private readonly HashSet<int> _shops = new HashSet<int>();
        private readonly HashSet<int> _outsideExports = new HashSet<int>();
        internal int ActiveCount { get; private set; }
        internal int PendingCount => _pending.Count;

        internal void EnqueueShop(FreightOrder order, bool needsDelivery, bool assigned)
        {
            if ((!needsDelivery && !assigned) || order.IsOutsideExport || order.IsContainer ||
                !_shops.Add(order.Destination)) return;
            _pending.Add(order);
        }

        internal void EnqueueOutsideExport(FreightOrder order)
        {
            if (order.IsOutsideExport && _outsideExports.Add(order.Origin)) _pending.Add(order);
        }

        internal void EnqueueContainer(FreightOrder order, int handoffs)
        {
            if (!order.IsContainer) return;
            for (int i = 0; i < handoffs; i++) _pending.Add(order);
        }

        internal bool TryDispatch(Func<FreightOrder, bool> ready, out FreightOrder order)
        {
            order = default;
            if (ActiveCount >= ActiveLimit) return false;
            for (int i = 0; i < _pending.Count; i++)
            {
                if (!ready(_pending[i])) continue;
                order = _pending[i];
                _pending.RemoveAt(i);
                ActiveCount++;
                return true;
            }
            return false;
        }

        internal void RemoveInvalid(Predicate<FreightOrder> invalid)
        {
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                FreightOrder order = _pending[i];
                if (!invalid(order)) continue;
                _pending.RemoveAt(i);
                ReleaseOrder(order);
            }
        }

        internal void Complete(FreightOrder order)
        {
            if (ActiveCount > 0) ActiveCount--;
            ReleaseOrder(order);
        }
        internal void RetryOutside(FreightOrder order)
        {
            if (ActiveCount > 0) ActiveCount--;
            _pending.Add(order);
        }

        private void ReleaseOrder(FreightOrder order)
        {
            if (order.IsOutsideExport) _outsideExports.Remove(order.Origin);
            else if (!order.IsContainer) _shops.Remove(order.Destination);
        }
    }

    internal sealed class FreightItinerary
    {
        internal readonly List<int> Directions = new List<int>();
        internal FreightLeg Leg { get; private set; } = FreightLeg.Outbound;
        private bool _headingHome;

        // Re-route to the current destination, fall back to origin, or wait at the last valid road.
        internal bool Plan(Func<bool, List<int>, bool> route)
        {
            Directions.Clear();
            if (!_headingHome && route(false, Directions))
            {
                Leg = FreightLeg.Outbound;
                return true;
            }

            Directions.Clear();
            if (route(true, Directions))
            {
                _headingHome = true;
                Leg = FreightLeg.Returning;
                return true;
            }

            Directions.Clear();
            Leg = FreightLeg.Waiting;
            return false;
        }

        internal void Arrive() => Leg = _headingHome ? FreightLeg.Complete : FreightLeg.Unloading;
        internal void ReturnHome() => _headingHome = true;
        internal void Reset()
        {
            Directions.Clear();
            _headingHome = false;
            Leg = FreightLeg.Outbound;
        }

        internal bool CanRecycle(bool followed) => Leg == FreightLeg.Complete && !followed;
    }
}
