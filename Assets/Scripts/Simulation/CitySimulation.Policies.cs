using System;

namespace XCity
{
    /// <summary>Phase 6b policies. Each can be on city-wide (scope 0) or per district (scope = district id).</summary>
    [Flags]
    public enum CityPolicy : byte
    {
        None = 0,
        /// <summary>Commercial and industrial tax 3 points lower in scope; local growth gets the matching demand.</summary>
        TaxIncentive = 1,
        /// <summary>Garbage from buildings in scope is 20% lower, for a fee per 100 units of unsorted garbage.</summary>
        Recycling = 2,
    }

    public sealed partial class CitySimulation
    {
        internal const int TaxIncentivePoints = TaxRules.TaxIncentivePoints;
        internal const int RecyclingFeePer100Units = TaxRules.RecyclingFeePer100Units;
        internal const CityPolicy AllPolicies = CityPolicy.TaxIncentive | CityPolicy.Recycling;

        private readonly byte[] _policies = new byte[MaxDistricts + 1];
        private bool _policyGarbageDirty;

        public int PolicyVersion { get; private set; }

        /// <summary>Whether the policy is switched on in this scope (0 = whole city, otherwise a district id).</summary>
        public bool HasPolicy(int scope, CityPolicy policy) =>
            (uint)scope <= MaxDistricts && (_policies[scope] & (byte)policy) != 0;

        /// <summary>
        /// Switches a policy in one scope. A cell is covered when the policy is on city-wide or in its district;
        /// the two never stack and a covered cell pays its fee once.
        /// </summary>
        public bool SetPolicy(int scope, CityPolicy policy, bool enabled)
        {
            if ((uint)scope > MaxDistricts || policy == CityPolicy.None || (policy & ~AllPolicies) != 0) return false;
            if (scope != 0 && GetDistrict(scope).id == 0) return false;
            byte next = enabled ? (byte)(_policies[scope] | (byte)policy) : (byte)(_policies[scope] & ~(byte)policy);
            if (next == _policies[scope]) return true;
            _policies[scope] = next;
            PoliciesChanged((policy & CityPolicy.Recycling) != 0);
            return true;
        }

        /// <summary>Policies in force on this cell: city-wide ones plus those of its district.</summary>
        internal CityPolicy PolicyAt(int x, int z)
        {
            byte flags = _policies[0];
            int district = LotDistrictAt(x, z);
            if (district != 0) flags |= _policies[district];
            return (CityPolicy)flags;
        }

        private bool AnyPolicy()
        {
            for (int i = 0; i <= MaxDistricts; i++)
                if (_policies[i] != 0) return true;
            return false;
        }

        // District paint or deletion changes which cells a district policy covers.
        private void DistrictCoverageChanged()
        {
            if (AnyPolicy()) PoliciesChanged(recycling: true);
        }

        private void ClearDistrictPolicies(int id)
        {
            if (_policies[id] == 0) return;
            _policies[id] = 0;
            PoliciesChanged(recycling: true);
        }

        private void PoliciesChanged(bool recycling)
        {
            PolicyVersion++;
            if (recycling) _policyGarbageDirty = true;
        }

        // Garbage units are cached per cell, so a coverage change re-tracks every building once.
        private void ApplyPolicyGarbage()
        {
            if (!_policyGarbageDirty) return;
            _policyGarbageDirty = false;
            foreach (int index in OccupiedIndices)
                TrackGarbageDemand(index, _cells[index / GridSize, index % GridSize]);
        }

        // Recycling keeps 80% of the garbage. A fixed per-cell offset spreads the rounding so the
        // city-wide total is 80% even though each building only makes a few units.
        private int PolicyGarbageUnits(int index, int units)
        {
            if (units == 0 || (PolicyAt(index / GridSize, index % GridSize) & CityPolicy.Recycling) == 0) return units;
            uint hash = unchecked((uint)index * 2654435761u) >> 16;
            return (units * 4 + (int)(hash % 5u)) / 5;
        }

        private int IncentiveDemandBonus(int x, int z, CellType type) =>
            (type == CellType.Commercial || type == CellType.Industrial) &&
            (PolicyAt(x, z) & CityPolicy.TaxIncentive) != 0 ? TaxIncentivePoints * DemandPerTaxPoint : 0;

        private int IncentiveTaxRate(TaxZone zone) =>
            EffectiveTaxRate(Math.Max(0, _taxRates[(int)zone] - TaxIncentivePoints));

        private void WritePolicies(CitySnapshot snapshot)
        {
            if (!AnyPolicy()) return;
            snapshot.policies = (byte[])_policies.Clone();
        }

        private bool RestorePolicies(CitySnapshot snapshot)
        {
            if (snapshot.schemaVersion < 24 || snapshot.policies == null) return true;
            if (snapshot.policies.Length != MaxDistricts + 1) return false;
            for (int scope = 0; scope <= MaxDistricts; scope++)
            {
                byte flags = snapshot.policies[scope];
                if ((flags & ~(byte)AllPolicies) != 0 || (flags != 0 && scope != 0 && GetDistrict(scope).id == 0)) return false;
                _policies[scope] = flags;
            }
            PoliciesChanged(recycling: true);
            return true;
        }
    }
}
