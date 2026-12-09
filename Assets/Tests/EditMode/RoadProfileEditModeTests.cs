using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using XCity.V2;

namespace XCity.EditModeTests
{
    // Runs inside the Unity player runtime so a Unity-only divergence from the .NET suite shows up on CI.
    public sealed class RoadProfileEditModeTests
    {
        [TestCase(2, 16f)]
        [TestCase(4, 22f)]
        [TestCase(6, 28f)]
        public void StreetProfileHasTheChosenLaneCount(int lanes, float costPerMeter)
        {
            byte flags = RoadProfile.EncodeLaneFlags(0, lanes, false);
            var profile = RoadProfile.Get(RoadKind.Street, flags);
            Assert.That(RoadProfile.LaneCountOf(RoadKind.Street, flags), Is.EqualTo(lanes));
            Assert.That(profile.Lanes.Length, Is.EqualTo(lanes));
            Assert.That(profile.CostPerMeter, Is.EqualTo(costPerMeter));
        }

        [Test]
        public void SixLaneStreetStaysSixAfterFourWasCached()
        {
            RoadProfile.Get(RoadKind.Street, RoadProfile.EncodeLaneFlags(0, 4, false));
            var six = RoadProfile.Get(RoadKind.Street, RoadProfile.EncodeLaneFlags(0, 6, false));
            Assert.That(six.Lanes.Length, Is.EqualTo(6));
            Assert.That(six.SpeedLimit, Is.EqualTo(65f));
        }

        [Test]
        public void SwitchingLaneCountsBackAndForthReturnsTheRequestedProfile()
        {
            foreach (int lanes in new[] { 6, 4, 6, 4, 2, 6 })
                Assert.That(RoadProfile.Get(RoadKind.Street, RoadProfile.EncodeLaneFlags(0, lanes, false)).Lanes.Length, Is.EqualTo(lanes));
        }

        [Test]
        public void StreetQuoteDoesNotWarnWhenAOneWayLaneSelectionNormalizesToTwo()
        {
            const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = System.Type.GetType("XCity.XCityBootstrap, Assembly-CSharp", throwOnError: true);
            var host = new GameObject("Road lane quote test");
            host.SetActive(false);
            bool warned = false;
            void OnLog(string message, string _, LogType logType)
            {
                if (logType == LogType.Warning && message.StartsWith("[LaneProbe]", System.StringComparison.Ordinal))
                    warned = true;
            }

            Application.logMessageReceived += OnLog;
            try
            {
                var bootstrap = host.AddComponent(type);
                type.GetField("_roadLanesV2", instance).SetValue(bootstrap, 1);
                byte flags = (byte)type.GetMethod("CurrentRoadLaneFlagsV2", instance)
                    .Invoke(bootstrap, new object[] { RoadKind.Street });
                Assert.That(RoadProfile.LaneCountOf(RoadKind.Street, flags), Is.EqualTo(2));
                type.GetMethod("ProbeLaneCountV2", instance)
                    .Invoke(bootstrap, new object[] { "quote", RoadKind.Street, flags, RoadEditFlags.None, 282 });
                Assert.That(warned, Is.False);
            }
            finally
            {
                Application.logMessageReceived -= OnLog;
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void ProfileLaneCountMatchesLaneCountOfForEveryFlagByte()
        {
            foreach (RoadKind kind in System.Enum.GetValues(typeof(RoadKind)))
                for (int flags = 0; flags < 256; flags++)
                    Assert.That(RoadProfile.Get(kind, (byte)flags).Lanes.Length,
                        Is.EqualTo(RoadProfile.LaneCountOf(kind, (byte)flags)), $"{kind} flags=0x{flags:X2}");
        }
    }
}
