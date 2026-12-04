using System;
using System.Collections.Generic;

namespace XCity
{
    [Flags]
    public enum RoadConnections : byte
    {
        None = 0,
        West = 1,
        East = 2,
        South = 4,
        North = 8,
        All = West | East | South | North
    }
}
