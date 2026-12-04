using System;

namespace XCity
{
    [Serializable]
    internal sealed class CitySaveSummary
    {
        public int FormatVersion = 1;
        public string name;
        public int population;
        public int money;
        public int day;
        public long savedUtcTicks;
    }
}
