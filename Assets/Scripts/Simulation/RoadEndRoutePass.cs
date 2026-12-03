namespace XCity
{
    internal sealed partial class RoadCurveGeometry
    {
        // The same pass as TryEndPass, checked against the route on both sides. before is the direction
        // the route entered the previous tile by and after the direction it leaves the next tile by
        // (-1 when unknown). A neighbour of the same join only shares the tile edge when the route also
        // crosses that neighbour on the join surface. A tile the route merely clips at a corner has no
        // join pass and falls back to the ordinary lane, so the edge it shares is native: the car meets
        // the ordinary lane there instead of jumping between the join lane and the lane next door.
        internal bool TryEndPass(int x, int z, int incoming, int outgoing, bool outer, int before, int after,
            out RoadEndPass pass)
        {
            if (!TryEndPass(x, z, incoming, outgoing, outer, out pass)) return false;
            bool nativeEnter = pass.NativeEnter, nativeExit = pass.NativeExit;
            var back = Step(incoming);
            var ahead = Step(outgoing);
            if (!nativeEnter && before >= 0 && !Carries(x - (int)back.X, z - (int)back.Z, before, incoming, pass.Join))
                nativeEnter = true;
            if (!nativeExit && after >= 0 && !Carries(x + (int)ahead.X, z + (int)ahead.Z, outgoing, after, pass.Join))
                nativeExit = true;
            if (nativeEnter != pass.NativeEnter || nativeExit != pass.NativeExit)
                pass = new RoadEndPass(pass.Join, pass.From, pass.To, pass.Outer, nativeEnter, nativeExit);
            return true;

            bool Carries(int nx, int nz, int enter, int leave, RoadEndJoin join) =>
                TryEndPass(nx, nz, enter, leave, outer, out var neighbour) && neighbour.Join == join;
        }
    }
}
