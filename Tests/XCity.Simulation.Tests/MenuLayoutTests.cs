using XCity;
using Xunit;

public class MenuLayoutTests
{
    [Fact]
    public void FieldAboveTheKeyboardStaysPut() =>
        Assert.Equal(0f, MenuLayout.KeyboardLift(100f, 144f, 200f, 0f, 8f));

    [Fact]
    public void NoKeyboardMeansNoLift() =>
        Assert.Equal(0f, MenuLayout.KeyboardLift(300f, 344f, 390f, 0f, 8f));

    [Fact]
    public void FieldRisesToClearTheKeyboard() =>
        Assert.Equal(52f, MenuLayout.KeyboardLift(160f, 204f, 160f, 0f, 8f));

    [Fact]
    public void FieldNeverRisesPastTheSafeArea() =>
        Assert.Equal(40f, MenuLayout.KeyboardLift(60f, 104f, 40f, 20f, 8f));

    [Fact]
    public void LayoutNotReadyMeansNoLift() =>
        Assert.Equal(0f, MenuLayout.KeyboardLift(float.NaN, float.NaN, 180f, 0f, 8f));
}
