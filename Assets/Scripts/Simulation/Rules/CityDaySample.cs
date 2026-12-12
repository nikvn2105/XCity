using System;
using System.Collections.Generic;

namespace XCity
{
    [Serializable]
    internal struct CityDaySample
    {
        public long day;
        public int population, money, netPerTick, happiness, employed, vacant;
        public int childrenPercent, seniorsPercent, universityPercent;
        public int births, deaths;
        public bool demographicsRecorded;
        public bool housingRecorded;
        public int housingCapacity;
        public MigrationCounts migration, unassignedMigration;
        public int roads, jammed, garbageCollected, garbageProduced, busRiders, metroRiders, ferryRiders, railRiders;
        public float averageCongestion;
        public int roadTrips;
        public int? serviceCoverage;
        internal bool HasMetric(int metric) => metric switch
        {
            2 => population > 0,
            >= 6 => demographicsRecorded,
            _ => true
        };
        internal int PublicTransportRiders => busRiders + metroRiders + ferryRiders + railRiders;
        internal float JamRate => roads == 0 ? 0f : jammed * 100f / roads;
    }
}
