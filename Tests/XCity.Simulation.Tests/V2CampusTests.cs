using System;
using Xunit;
using XCity.V2;

namespace XCity.Tests
{
    public class V2CampusTests
    {
        [Fact]
        public void SlotsAreSeparateFromParentAndEachOtherAfterRotation()
        {
            int count = 0;
            foreach (BuildingModel model in Enum.GetValues(typeof(BuildingModel)))
            {
                if (!CampusCatalog.TryGet(model, out var campus)) continue;
                count++;
                Assert.Equal(0, campus.WidthM % 4);
                Assert.Equal(0, campus.DepthM % 4);
                var body = Obb2D.FromAngle(new Vec2(56, 94), campus.WidthM / 2f, campus.DepthM / 2f, .73f);
                for (int i = 0; i < campus.Slots.Length; i++)
                {
                    var slot = campus.Slots[i];
                    Assert.Equal(0, slot.WidthM % 4);
                    Assert.Equal(0, slot.DepthM % 4);
                    var box = slot.Footprint(body);
                    var interior = new Obb2D(box.Center, box.HalfWidth - .01f, box.HalfDepth - .01f, box.Cos, box.Sin);
                    Assert.False(Geometry2D.Overlaps(interior, body));
                    for (int j = 0; j < i; j++) Assert.False(Geometry2D.Overlaps(interior, campus.Slots[j].Footprint(body)));
                }
            }
            Assert.Equal(17, count);
        }
    }
}
