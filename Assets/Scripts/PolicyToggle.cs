namespace XCity
{
    internal static class PolicyToggle
    {
        internal static bool IsInherited(CitySimulation city, int scope, CityPolicy policy) =>
            scope != 0 && city.HasPolicy(0, policy);

        internal static bool TryToggle(CitySimulation city, int scope, CityPolicy policy) =>
            !IsInherited(city, scope, policy) && city.SetPolicy(scope, policy, !city.HasPolicy(scope, policy));
    }
}
