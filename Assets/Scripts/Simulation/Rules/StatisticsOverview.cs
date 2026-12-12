using System;
using XCity.V2;

namespace XCity
{
    internal enum StatisticsView { Overview, Population, Finance, Happiness, Traffic, Services, Milestone, Districts, Housing, Count }
    internal enum StatisticsStatus { Unknown, Good, Warning, Danger }
    internal enum StatisticsService { Garbage, Power, Water, Health }

    internal static class StatisticsOverview
    {
        internal const int Week = 7;
        internal const int Missing = -1;

        internal static StatisticsStatus PopulationStatus(int residents, int unemployment) =>
            residents == 0 ? StatisticsStatus.Unknown : AtMost(unemployment, 15, 25);

        internal static StatisticsStatus FinanceStatus(int funds, int net, bool sandbox)
        {
            if (sandbox) return StatisticsStatus.Unknown;
            if (funds < 0 || (net < 0 && funds <= -(long)net * GameClock.TicksPerDay))
                return StatisticsStatus.Danger;
            return net < 0 ? StatisticsStatus.Warning : StatisticsStatus.Good;
        }

        internal static StatisticsStatus HappinessStatus(int residents, int happiness) =>
            residents == 0 ? StatisticsStatus.Unknown : AtLeast(happiness, 50, 40);

        internal static StatisticsStatus TrafficStatus(int flow) => AtLeast(flow, 70, 45);
        internal static StatisticsStatus ServiceStatus(int coverage) => AtLeast(coverage, 90, 75);

        internal static StatisticsStatus MilestoneStatus(int tier, int population) =>
            AtLeast((int)(100 * CityMilestoneV2.ProgressToNext(tier, population)), 90, 50);

        internal static bool NeedsAttention(StatisticsStatus status) =>
            status is StatisticsStatus.Warning or StatisticsStatus.Danger;

        internal static string PopulationReason(StatisticsStatus status, int unemployment) => status switch
        {
            StatisticsStatus.Unknown => UiText.StatsNoResidents,
            StatisticsStatus.Good => "Việc làm ổn định",
            _ => $"Thất nghiệp {unemployment}%"
        };

        internal static string FinanceReason(StatisticsStatus status, int funds, int net) =>
            status == StatisticsStatus.Unknown ? "Chế độ tự do" :
            funds < 0 ? $"Thiếu ${-(long)funds:N0}" :
            net == 0 ? "Thu chi cân bằng" :
            $"{(net < 0 ? "Lỗ" : "Lãi")} ${Math.Abs((long)net):N0}{UiText.PerTick}";

        internal static string HappinessReason(StatisticsStatus status, int penalty, int affected) => status switch
        {
            StatisticsStatus.Unknown => UiText.StatsNoResidents,
            StatisticsStatus.Good => "Ổn định",
            _ when penalty >= 0 && affected > 0 => $"{UiText.StatsHappinessPenalties[penalty]} · {affected:N0} dân",
            _ => "Chưa rõ nguyên nhân"
        };

        internal static string TrafficReason(StatisticsStatus status, int jammed, int roads, string district) => status switch
        {
            StatisticsStatus.Unknown => "Chưa có đường",
            StatisticsStatus.Good => "Thông thoáng",
            _ when jammed == 0 => "Chưa có đoạn kẹt",
            _ when district != null => $"{UiText.StatsRoadsJammed(jammed, roads)} đoạn kẹt · {district}",
            _ => $"{UiText.StatsRoadsJammed(jammed, roads)} đoạn kẹt"
        };

        internal static string ServiceReason(StatisticsStatus status, StatisticsService service, int coverage) => status switch
        {
            StatisticsStatus.Unknown => "Chưa có nhu cầu dịch vụ",
            StatisticsStatus.Good => "Đáp ứng tốt",
            _ => $"{UiText.StatsServiceNames[(int)service]} đáp ứng {coverage}%"
        };

        internal static string MilestoneReason(int tier, int? remaining) =>
            remaining.HasValue ? $"{UiText.CityMilestoneShortName(tier)} · Còn {remaining.Value:N0} dân" :
            UiText.CityMilestoneName(tier);

        internal static int PercentServed(long served, long demand) =>
            demand <= 0 ? Missing : (int)(100m * Math.Clamp(served, 0, demand) / demand);

        internal static (StatisticsService Service, int Coverage) WeakestService(int garbage, int power, int water, int health)
        {
            var result = (Service: StatisticsService.Garbage, Coverage: garbage);
            if (IsWeaker(power, result.Coverage)) result = (StatisticsService.Power, power);
            if (IsWeaker(water, result.Coverage)) result = (StatisticsService.Water, water);
            if (IsWeaker(health, result.Coverage)) result = (StatisticsService.Health, health);
            return result;
        }

        // Prefer a larger share of jammed roads, then a larger number of affected roads.
        internal static bool IsWorseTraffic(int jammed, int roads, int worstJammed, int worstRoads)
        {
            if (jammed == 0) return false;
            long compared = (long)jammed * worstRoads - (long)worstJammed * roads;
            return compared > 0 || (compared == 0 && jammed > worstJammed);
        }

        internal static int DominantPenalty(ReadOnlySpan<int> residentsByPenalty)
        {
            int best = Missing, mostAffected = 0;
            for (int i = 0; i < residentsByPenalty.Length; i++)
            {
                if (residentsByPenalty[i] <= mostAffected) continue;
                best = i;
                mostAffected = residentsByPenalty[i];
            }
            return best;
        }

        internal static int? WeekDirection(DailyHistoryV2 history, int metric)
        {
            if (history.Count == 0) return null;
            var latest = history.Latest;
            for (int i = history.Count - 2; i >= 0; i--)
            {
                var earlier = history[i];
                long days = latest.Day - earlier.Day;
                if (days == Week)
                    return DailyHistoryV2.GetMetricValue(latest, metric).CompareTo(DailyHistoryV2.GetMetricValue(earlier, metric));
                if (days > Week) break;
            }
            return null;
        }

        internal static int? WeekDirection(DayHistory<CityDaySample> history, bool services)
        {
            if (history.Count == 0) return null;
            var latest = history[history.Count - 1];
            int? value = Read(latest);
            if (!value.HasValue) return null;
            for (int i = history.Count - 2; i >= 0; i--)
            {
                var earlier = history[i];
                long days = latest.day - earlier.day;
                if (days == Week)
                {
                    int? previous = Read(earlier);
                    return previous.HasValue ? value.Value.CompareTo(previous.Value) : null;
                }
                if (days > Week) break;
            }
            return null;

            int? Read(CityDaySample sample) => services ? sample.serviceCoverage :
                sample.population > 0 ? sample.happiness : null;
        }

        private static bool IsWeaker(int candidate, int current) =>
            candidate >= 0 && (current < 0 || candidate < current);

        private static StatisticsStatus AtMost(int value, int good, int warning) =>
            value <= good ? StatisticsStatus.Good : value <= warning ? StatisticsStatus.Warning : StatisticsStatus.Danger;

        private static StatisticsStatus AtLeast(int value, int good, int warning) =>
            value < 0 ? StatisticsStatus.Unknown :
            value >= good ? StatisticsStatus.Good : value >= warning ? StatisticsStatus.Warning : StatisticsStatus.Danger;
    }
}
