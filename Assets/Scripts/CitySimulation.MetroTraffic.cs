namespace XCity
{
    public sealed partial class CitySimulation
    {
        internal int MetroRiders(int routeId) =>
            _trafficResult != null && _trafficResult.MetroRiders.TryGetValue(routeId, out int riders) ? riders : 0;

        internal int MetroStationUsage(int station) =>
            _trafficResult != null && _trafficResult.MetroStationUsage.TryGetValue(station, out int usage) ? usage : 0;

        private void AddMetroBudget(ref BudgetReport budget)
        {
            foreach (var route in MetroRoutes)
            {
                if (!route.Active) continue;
                budget.MetroFares += MetroRiders(route.Id) * MetroFare;
                budget.MetroOperations += MetroOperations(route);
            }
        }
    }
}
