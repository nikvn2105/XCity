using System;
using System.Collections.Generic;

namespace XCity
{
    [Serializable]
    internal struct MigrationCounts
    {
        public int arrived, displaced, road, power, water, sewage, jobs, happiness;
        [NonSerialized] internal int lowDemand;

        internal int Departed => road + power + water + sewage + jobs + happiness + lowDemand;
        internal bool Empty => arrived == 0 && displaced == 0 && Departed == 0;
        internal bool IsValid => arrived >= 0 && displaced >= 0 && road >= 0 && power >= 0 && water >= 0 &&
            sewage >= 0 && jobs >= 0 && happiness >= 0 && lowDemand >= 0 &&
            (long)arrived + displaced + road + power + water + sewage + jobs + happiness + lowDemand <= int.MaxValue;

        internal int ByCause(HousingIssue issue) => issue switch
        {
            HousingIssue.Road => road, HousingIssue.Power => power, HousingIssue.Water => water,
            HousingIssue.Sewage => sewage, HousingIssue.Jobs => jobs, HousingIssue.Happiness => happiness,
            HousingIssue.Demand => lowDemand, _ => 0
        };

        internal void AddDeparture(HousingIssue issue, int amount)
        {
            switch (issue)
            {
                case HousingIssue.Road: road += amount; break;
                case HousingIssue.Power: power += amount; break;
                case HousingIssue.Water: water += amount; break;
                case HousingIssue.Sewage: sewage += amount; break;
                case HousingIssue.Jobs: jobs += amount; break;
                case HousingIssue.Happiness: happiness += amount; break;
                case HousingIssue.Demand: lowDemand += amount; break;
            }
        }

        internal void Add(MigrationCounts counts)
        {
            arrived += counts.arrived;
            displaced += counts.displaced;
            road += counts.road;
            power += counts.power;
            water += counts.water;
            sewage += counts.sewage;
            jobs += counts.jobs;
            happiness += counts.happiness;
            lowDemand += counts.lowDemand;
        }
    }
}
