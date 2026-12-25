using System;
using System.Reflection;
using NUnit.Framework;
using XCity.V2;
using EntityId = XCity.V2.EntityId;

namespace XCity.EditModeTests
{
    public class RailCarPoseTests
    {
        [Test]
        public void ReusedSlotMatchesRailSamplingAfterMovementAndTrainReplacement()
        {
            var rail = new RailNetworkV2();
            var a = new Vec3(25, 0, 50);
            var b = new Vec3(210, 0, 75);
            var start = rail.AddNode(a);
            var end = rail.AddNode(b);
            rail.AddEdge(start, end, new CubicBezier3D(a, new Vec3(80, 0, 50), new Vec3(150, 0, 75), b));
            var train = rail.DispatchTrain(start, end, 4, 16, true);
            var type = Type.GetType("XCity.V2.RailAndLogisticsRendererV2+CarPose, Assembly-CSharp", true);
            var slot = Activator.CreateInstance(type);
            var sample = type.GetMethod("TrySample", BindingFlags.Instance | BindingFlags.NonPublic);

            void Check(EntityId id, int car)
            {
                Assert.True(rail.SampleCar(id, car, out var front, out var rear, out _, out _));
                object[] args = { rail, id, car, rail.GetTrainDistance(id), null, null };
                Assert.True((bool)sample.Invoke(slot, args));
                Assert.AreEqual(front, args[4]);
                Assert.AreEqual(rear, args[5]);
            }

            Check(train, 0);
            Check(train, 0);
            Check(train, 1);
            rail.StepTrains(.3f);
            Check(train, 1);
            Assert.True(rail.RemoveTrain(train));
            var replacement = rail.DispatchTrain(end, start, 4, 16, true);
            rail.StepTrains(.3f);
            Check(replacement, 1);
        }
    }
}
