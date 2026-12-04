namespace XCity
{
    public enum CityOverlayMode
    {
        None,
        Power,
        Services,
        Education,
        Age,
        Environment,
        Happiness,
        LandValue,
        Garbage,
        Water,
        // Always on, separate instance: tints dirty river and lake water. Not in the overlay cycle.
        PollutedWater,
        Traffic,
        District,
        PublicTransit,
        FarmSoil,
        ResidentialGrowth,
        Sewage
    }
}
