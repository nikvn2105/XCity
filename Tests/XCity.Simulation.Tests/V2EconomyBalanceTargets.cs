namespace XCity.Tests
{
    // Provisional targets for a relaxed city-building playthrough. These only annotate the report.
    internal static class V2EconomyBalanceTargets
    {
        // Expansion should remain playable throughout the whole session.
        internal const int AllowedBankruptcies = 0;
        // Leave time to lay out the first districts, then unlock the first services and cemetery
        // within one sitting at 1×. Higher tiers are recorded but are outside this fixture's scope.
        internal const int MinMinutesTo500 = 5;
        internal const int MaxMinutesTo500 = 25;
        internal const int MinMinutesTo1500 = 15;
        internal const int MaxMinutesTo1500 = 55;
        // Sample cash halfway through the run. Up to four starting treasuries leaves room
        // for ambitious projects without making construction choices irrelevant.
        internal const int MidgameCashMultiple = 4;
        // Give expansion 15 minutes to establish a tax base, then allow at most
        // five consecutive real minutes of negative operating cash flow.
        internal const int CashFlowGraceMinutes = 15;
        internal const int MaxNegativeMinutes = 5;

        internal static double Minutes(long ticks) => ticks * (double)GameClock.TickSeconds / 60;
    }
}
