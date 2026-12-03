using System;
using System.Collections.Generic;
using System.IO;
using Xunit;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class RoadJoinSurveyTests
    {
        [Fact]
        public void SurveyAuthoredEndpointsAcrossSignedDeflections()
        {
            var city = new CitySimulation { Sandbox = true };
            var (x, z) = EconomyTests.FindLand(24, 24);
            var joint = new RoadPoint(x + 12.5f, z + 12.5f);
            var start = joint - new RoadPoint(8, 0);
            Assert.True(city.TryBuildSliderRoad(RoadSegment.FromBend(start, joint, RoadType.Street, 0)));
            var angles = new SortedSet<float>();
            for (int i = -360; i <= 360; i++) angles.Add(i * .5f);
            // StreetCorner compares the two rays pointing OUT of the node.
            foreach (float cosine in new[] { -.01f, .01f, .95f })
            foreach (float epsilon in new[] { -.001f, .001f })
            foreach (int sign in new[] { -1, 1 })
                angles.Add(sign * (180f - MathF.Acos(cosine) * 180f / MathF.PI + epsilon));
            angles.Add(37.17f);
            angles.Add(-37.17f);
            var rows = new List<string> { "degrees,accepted,corner,surface,outbound,inbound,endpoint_error,tangent_dot,curb_at_mouth,crossed_faces" };
            var path = new List<int>();
            foreach (float angle in angles)
            {
                float rad = angle * MathF.PI / 180f;
                var ray = new RoadPoint(MathF.Cos(rad), MathF.Sin(rad));
                var end = joint + ray * 8;
                var segment = RoadSegment.FromBend(joint, end, RoadType.Street, 0);
                var arc = new RoadArc(segment);
                var tip = arc.Sample(0, out var tangent);
                float error = (tip - joint).Length;
                float alignment = RoadPoint.Dot(ray, tangent);
                Assert.InRange(error, 0, .0001f);
                Assert.InRange(alignment, .9999f, 1.0001f);
                int money = city.Money, segments = city.RoadSegments.Count;
                bool accepted = city.TryBuildSliderRoad(segment);
                var geometry = city.RoadCurves;
                bool corner = geometry.TryGetStreetCorner((int)joint.X,(int)joint.Z,out _);
                bool surface = geometry.HasStreetSurface((int)joint.X,(int)joint.Z);
                bool outbound = city.Roads.TryFindPath((int)start.X,(int)start.Z,(int)end.X,(int)end.Z,path);
                bool inbound = city.Roads.TryFindPath((int)end.X,(int)end.Z,(int)start.X,(int)start.Z,path);
                int curb = 0, crossed = 0;
                if (surface)
                {
                    for (int ix = (int)joint.X - 2; ix <= (int)joint.X + 2; ix++)
                    for (int iz = (int)joint.Z - 2; iz <= (int)joint.Z + 2; iz++)
                    {
                        if (!geometry.TryGetStreetSurface(ix, iz, out var faces)) continue;
                        foreach (var face in faces)
                        {
                            if (face.Layer == StreetLayer.Curb && RoadRibbonClip.Contains(face.Points, joint)) curb++;
                            if (Crossed(face.Points)) crossed++;
                        }
                    }
                }
                rows.Add(FormattableString.Invariant($"{angle:R},{accepted},{corner},{surface},{outbound},{inbound},{error:R},{alignment:R},{(surface ? curb : -1)},{(surface ? crossed : -1)}"));
                if (accepted) Assert.True(city.TryUndoBuild());
                Assert.Equal(segments,city.RoadSegments.Count);
                Assert.Equal(money,city.Money);
            }
            static bool Crossed(RoadPoint[] p)
            {
                for (int i = 0; i < p.Length; i++)
                for (int j = i + 2; j < p.Length; j++)
                {
                    var a = p[i]; var b = p[(i+1) % p.Length];
                    var c = p[j]; var d = p[(j+1) % p.Length];
                    if (i == 0 && j == p.Length-1) continue;
                    if (Opposite(a,b,c,d) && Opposite(c,d,a,b)) return true;
                }
                return false;
            }

            static bool Opposite(RoadPoint a, RoadPoint b, RoadPoint c, RoadPoint d)
            {
                var normal = (b-a).Right;
                float u = RoadPoint.Dot(normal,c-a), v = RoadPoint.Dot(normal,d-a);
                return u < -1e-6f && v > 1e-6f || v < -1e-6f && u > 1e-6f;
            }
            string output = Environment.GetEnvironmentVariable("XCITY_JOIN_CSV");
            if (!string.IsNullOrEmpty(output)) File.WriteAllLines(output,rows);
        }
    }
}
