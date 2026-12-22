using System;
using System.Reflection;
using NUnit.Framework;

namespace XCity.EditModeTests
{
    public sealed class MetricLotCardEditModeTests
    {
        [TestCase(BuildingModel.SmallPark, "CustomPark")]
        [TestCase(BuildingModel.Plaza, "CustomPlaza")]
        public void DrawnSitesKeepRoadRequirementWithoutAFixedSize(BuildingModel model, string toolName)
        {
            var bootstrap = Type.GetType("XCity.XCityBootstrap, Assembly-CSharp", true);
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
            var tool = Enum.Parse(bootstrap.Assembly.GetType("XCity.BuildTool", true), toolName);
            var option = bootstrap.GetMethod("ModelOption", flags).Invoke(null, new object[] { tool, model });
            var details = (string)bootstrap.GetMethod("BuildCardRichDetails", flags).Invoke(null, new[] { option, "100" });
            StringAssert.Contains(UiText.BuildDetailRequiresRoad, details);
            var size = V2.BuildingManagerV2.ManualDimensions(model);
            StringAssert.DoesNotContain(UiText.BuildingCardSize(size.Width, size.Depth, stacked: true), details);
        }

        [TestCase(BuildingModel.BusStop, 8, 4)]
        [TestCase(BuildingModel.MetroStation, 16, 12)]
        [TestCase(BuildingModel.Harbor, 32, 24)]
        [TestCase(BuildingModel.RiceFarm, 24, 20)]
        [TestCase(BuildingModel.VegetableFarm, 24, 20)]
        [TestCase(BuildingModel.ClockTower, 12, 12)]
        [TestCase(BuildingModel.Plaza, 32, 32)]
        [TestCase(BuildingModel.SmallPark, 16, 16)]
        [TestCase(BuildingModel.Office, 24, 28)]
        public void FixedCardShowsFrontageAndDepthInMetres(BuildingModel model, int width, int depth)
        {
            var bootstrap = Type.GetType("XCity.XCityBootstrap, Assembly-CSharp", true);
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
            var toolName = model == BuildingModel.Office ? "Commercial" : "CivicService";
            var tool = Enum.Parse(bootstrap.Assembly.GetType("XCity.BuildTool", true), toolName);
            var option = bootstrap.GetMethod("ModelOption", flags).Invoke(null, new object[] { tool, model });
            if (model != BuildingModel.Office)
            {
                var compact = (string)bootstrap.GetMethod("CompactCardMeta", flags).Invoke(null, new[] { option, "100" });
                Assert.AreEqual($"{width}m × {depth}m", compact);
            }
            foreach (var method in new[] { "BuildCardSummary", "BuildCardRichDetails" })
            {
                var text = (string)bootstrap.GetMethod(method, flags).Invoke(null, new[] { option, "100" });
                StringAssert.Contains($"{width}m×{depth}m", text.Replace(" ", ""), method);
            }
        }
    }
}
