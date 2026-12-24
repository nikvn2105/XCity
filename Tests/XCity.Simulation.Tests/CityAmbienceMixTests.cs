using System;
using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public sealed class CityAmbienceMixTests
    {
        private static AmbienceSample Scene(float hour) => new AmbienceSample
        {
            Active = true, Hour = hour, Height = 20f, Traffic = 1f, Commercial = 1f,
            Greenery = 1f, Residential = 1f, RiverMeters = 500f, SeaMeters = 500f
        };

        [Fact]
        public void LocalTrafficCommercialAndMorningAnimalsFollowTimeAndCamera()
        {
            var day = Scene(12f);
            var night = Scene(22f);
            var morning = Scene(8f);
            Assert.True(Gain(day, AmbienceLayer.TrafficBusy) > Gain(day, AmbienceLayer.TrafficLight));
            Assert.True(Gain(night, AmbienceLayer.TrafficLight) > Gain(night, AmbienceLayer.TrafficBusy));
            Assert.True(Gain(day, AmbienceLayer.City) > 0f);
            Assert.Equal(0f, Gain(night, AmbienceLayer.City));
            Assert.True(Gain(morning, AmbienceLayer.Birds) > 0f);
            Assert.Equal(0f, Gain(day, AmbienceLayer.Birds));
            Assert.True(Gain(night, AmbienceLayer.Crickets) > 0f);
            Assert.Equal(0f, Gain(day, AmbienceLayer.Crickets));

            day.Height = 100f;
            Assert.True(Gain(day, AmbienceLayer.City) < Gain(Scene(12f), AmbienceLayer.City));
            day.Height = 320f;
            Span<float> gains = stackalloc float[(int)AmbienceLayer.Count];
            CityAmbienceMix.Evaluate(day, gains);
            for (int i = 0; i < gains.Length; i++)
                if (i == (int)AmbienceLayer.Wind) Assert.True(gains[i] > 0f);
                else Assert.Equal(0f, gains[i]);
        }

        [Fact]
        public void WaterRainAndConstructionFadeWithDistanceAndWeather()
        {
            var s = Scene(15f);
            Assert.Equal(0f, Gain(s, AmbienceLayer.River));
            Assert.Equal(0f, Gain(s, AmbienceLayer.Sea));
            Assert.Equal(0f, Gain(s, AmbienceLayer.RainLight));
            Assert.Equal(0f, Gain(s, AmbienceLayer.RainHeavy));
            Assert.Equal(0f, Gain(s, AmbienceLayer.Construction));

            s.RiverMeters = 12f;
            s.SeaMeters = 20f;
            s.Construction = .8f;
            s.Rain = .4f;
            Assert.True(Gain(s, AmbienceLayer.River) > 0f);
            Assert.True(Gain(s, AmbienceLayer.Sea) > 0f);
            Assert.True(Gain(s, AmbienceLayer.Construction) > 0f);
            Assert.True(Gain(s, AmbienceLayer.RainLight) > 0f);
            Assert.Equal(0f, Gain(s, AmbienceLayer.RainHeavy));
            float lastGain = 0f;
            for (int i = 1; i <= 20; i++)
            {
                s.Rain = i / 20f;
                float light = Gain(s, AmbienceLayer.RainLight), heavy = Gain(s, AmbienceLayer.RainHeavy);
                Assert.True((light > 0f) ^ (heavy > 0f));
                Assert.True(light + heavy > lastGain);
                lastGain = light + heavy;
            }
            s.Rain = 0f;
            Assert.Equal(0f, Gain(s, AmbienceLayer.RainLight) + Gain(s, AmbienceLayer.RainHeavy));
        }

        [Fact]
        public void MixerGainsStayNormalizedAndClearWhenLeavingCity()
        {
            Span<float> gains = stackalloc float[(int)AmbienceLayer.Count];
            var s = Scene(12f);
            s.Traffic = 8f;
            s.Construction = 5f;
            s.Rain = 4f;
            s.RiverMeters = s.SeaMeters = 0f;
            for (int hour = 0; hour < 24; hour++)
            {
                s.Hour = hour;
                CityAmbienceMix.Evaluate(s, gains);
                foreach (float value in gains) Assert.InRange(value, 0f, 1f);
            }
            s.Active = false;
            CityAmbienceMix.Evaluate(s, gains);
            foreach (float value in gains) Assert.Equal(0f, value);
        }

        [Fact]
        public void AmbienceLayerOrdinalsAndFiveNewLayersBehaveSmoothlyAcrossSpansAndTime()
        {
            Assert.Equal(0, (int)AmbienceLayer.TrafficLight);
            Assert.Equal(10, (int)AmbienceLayer.Construction);
            Assert.Equal(11, (int)AmbienceLayer.IndustrialHum);
            Assert.Equal(12, (int)AmbienceLayer.MarketBustle);
            Assert.Equal(13, (int)AmbienceLayer.RuralDay);
            Assert.Equal(14, (int)AmbienceLayer.HarborQuay);
            Assert.Equal(15, (int)AmbienceLayer.MotorbikeTraffic);
            Assert.Equal(16, (int)AmbienceLayer.Count);

            var day = new AmbienceSample
            {
                Active = true, Hour = 12f, Height = 20f, RiverMeters = 500f, SeaMeters = 500f,
                Industrial = 1f, Market = 1f, Rural = 1f, Port = 1f, Motorbikes = 1f
            };
            var night = day;
            night.Hour = 2f;

            Assert.True(Gain(day, AmbienceLayer.IndustrialHum) > Gain(night, AmbienceLayer.IndustrialHum));
            Assert.True(Gain(night, AmbienceLayer.IndustrialHum) > 0f);
            Assert.True(Gain(day, AmbienceLayer.MarketBustle) > 0f);
            Assert.Equal(0f, Gain(night, AmbienceLayer.MarketBustle));
            Assert.True(Gain(day, AmbienceLayer.RuralDay) > 0f);
            Assert.Equal(0f, Gain(night, AmbienceLayer.RuralDay));
            Assert.True(Gain(day, AmbienceLayer.HarborQuay) > Gain(night, AmbienceLayer.HarborQuay));
            Assert.True(Gain(night, AmbienceLayer.HarborQuay) > 0f);
            Assert.True(Gain(day, AmbienceLayer.MotorbikeTraffic) > Gain(night, AmbienceLayer.MotorbikeTraffic));
            Assert.True(Gain(night, AmbienceLayer.MotorbikeTraffic) > 0f);

            // High altitude mutes all ground-based new layers.
            var high = day;
            high.Height = 320f;
            Assert.Equal(0f, Gain(high, AmbienceLayer.IndustrialHum));
            Assert.Equal(0f, Gain(high, AmbienceLayer.MarketBustle));
            Assert.Equal(0f, Gain(high, AmbienceLayer.RuralDay));
            Assert.Equal(0f, Gain(high, AmbienceLayer.HarborQuay));
            Assert.Equal(0f, Gain(high, AmbienceLayer.MotorbikeTraffic));

            // Safe for legacy 11-element spans and empty spans.
            Span<float> legacy = stackalloc float[11];
            var fullDay = Scene(12f);
            fullDay.Industrial = 1f;
            fullDay.Market = 1f;
            fullDay.Rural = 1f;
            fullDay.Port = 1f;
            fullDay.Motorbikes = 1f;
            CityAmbienceMix.Evaluate(fullDay, legacy);
            Assert.True(legacy[(int)AmbienceLayer.TrafficBusy] > 0f);
            foreach (float v in legacy) Assert.InRange(v, 0f, 1f);

            CityAmbienceMix.Evaluate(fullDay, Span<float>.Empty);
        }

        [Fact]
        public void SoftBusEnergyCapLimitsTotalEnergyAndPreservesProportions()
        {
            Assert.Equal(2.6f, CityAmbienceMix.DefaultMaxTotalEnergy, 3);

            Span<float> gains = stackalloc float[(int)AmbienceLayer.Count];
            var saturated = Scene(8f);
            saturated.RiverMeters = 0f;
            saturated.SeaMeters = 0f;
            saturated.Rain = 1f;
            saturated.Construction = 1f;
            saturated.Industrial = 1f;
            saturated.Market = 1f;
            saturated.Rural = 1f;
            saturated.Port = 1f;
            saturated.Motorbikes = 1f;

            CityAmbienceMix.Evaluate(saturated, gains);
            float total = 0f;
            for (int i = 0; i < gains.Length; i++)
            {
                Assert.InRange(gains[i], 0f, 1f);
                total += gains[i];
            }
            Assert.InRange(total, CityAmbienceMix.DefaultMaxTotalEnergy - 1e-3f, CityAmbienceMix.DefaultMaxTotalEnergy + 1e-3f);

            // Below cap stays unscaled.
            Span<float> small = stackalloc float[] { 0.5f, 0.5f, 0.5f };
            CityAmbienceMix.NormalizeAmbienceEnergy(small, CityAmbienceMix.DefaultMaxTotalEnergy);
            Assert.Equal(0.5f, small[0], 4);
            Assert.Equal(0.5f, small[1], 4);
            Assert.Equal(0.5f, small[2], 4);

            // Above cap scales proportionally.
            Span<float> large = stackalloc float[] { 1f, 0.5f, 1f, 1f };
            CityAmbienceMix.NormalizeAmbienceEnergy(large, 1.75f);
            Assert.Equal(0.5f, large[0], 4);
            Assert.Equal(0.25f, large[1], 4);
            Assert.Equal(0.5f, large[2], 4);
            Assert.Equal(0.5f, large[3], 4);
        }

        [Fact]
        public void AudioAcousticsZoomLowPassSpatialPanAndMusicMood()
        {
            // ZoomLowPassCutoffHz: <=25m -> 20000Hz, >=300m -> 2200Hz, smooth log curve.
            Assert.Equal(20000f, AudioAcoustics.ZoomLowPassCutoffHz(0f), 2);
            Assert.Equal(20000f, AudioAcoustics.ZoomLowPassCutoffHz(25f), 2);
            Assert.Equal(2200f, AudioAcoustics.ZoomLowPassCutoffHz(300f), 2);
            Assert.Equal(2200f, AudioAcoustics.ZoomLowPassCutoffHz(500f), 2);
            float mid = AudioAcoustics.ZoomLowPassCutoffHz(162.5f);
            float expectedGeoMid = MathF.Sqrt(20000f * 2200f);
            Assert.InRange(mid, expectedGeoMid - 1f, expectedGeoMid + 1f);
            float prev = 20001f;
            for (float h = 25f; h <= 300f; h += 25f)
            {
                float hz = AudioAcoustics.ZoomLowPassCutoffHz(h);
                Assert.True(hz < prev);
                prev = hz;
            }

            // SpatialPanAndGain
            Assert.True(AudioAcoustics.SpatialPanAndGain(0f, 0f, 1f, 0f, 50f, 0f, 100f, out float rightPan, out float rightGain));
            Assert.Equal(0.85f, rightPan, 3);
            Assert.InRange(rightGain, 0.24f, 0.26f);

            Assert.True(AudioAcoustics.SpatialPanAndGain(0f, 0f, 1f, 0f, -50f, 0f, 100f, out float leftPan, out float leftGain));
            Assert.Equal(-0.85f, leftPan, 3);
            Assert.Equal(rightGain, leftGain, 4);

            Assert.True(AudioAcoustics.SpatialPanAndGain(0f, 0f, 1f, 0f, 0f, 50f, 100f, out float centerPan, out float centerGain));
            Assert.Equal(0f, centerPan, 4);
            Assert.Equal(rightGain, centerGain, 4);

            Assert.True(AudioAcoustics.SpatialPanAndGain(10f, 10f, 1f, 0f, 10f, 10f, 100f, out float zeroPan, out float maxGain));
            Assert.Equal(0f, zeroPan, 4);
            Assert.Equal(1f, maxGain, 4);

            Assert.False(AudioAcoustics.SpatialPanAndGain(0f, 0f, 1f, 0f, 100f, 0f, 100f, out float outPan, out float outGain));
            Assert.Equal(0f, outPan);
            Assert.Equal(0f, outGain);
            Assert.False(AudioAcoustics.SpatialPanAndGain(0f, 0f, 1f, 0f, 150f, 0f, 100f, out _, out _));

            // Weather and time select the city soundtrack.
            Assert.Equal(MusicMood.Rain, AudioAcoustics.SelectMusicMood(2f, raining: true, morningMist: true));
            Assert.Equal(MusicMood.Rain, AudioAcoustics.SelectMusicMood(14f, raining: true, morningMist: false));
            Assert.Equal(MusicMood.Night, AudioAcoustics.SelectMusicMood(5.4f, raining: false, morningMist: true));
            Assert.Equal(MusicMood.Night, AudioAcoustics.SelectMusicMood(19.5f, raining: false, morningMist: false));
            Assert.Equal(MusicMood.Morning, AudioAcoustics.SelectMusicMood(5.5f, raining: false, morningMist: false));
            Assert.Equal(MusicMood.Morning, AudioAcoustics.SelectMusicMood(10.4f, raining: false, morningMist: false));
            Assert.Equal(MusicMood.Morning, AudioAcoustics.SelectMusicMood(14f, raining: false, morningMist: true));
            Assert.Equal(MusicMood.Day, AudioAcoustics.SelectMusicMood(10.5f, raining: false, morningMist: false));
            Assert.Equal(MusicMood.Evening, AudioAcoustics.SelectMusicMood(19.4f, raining: false, morningMist: false));

            // BuildMaterialKind values exist
            Assert.Equal(6, Enum.GetValues(typeof(BuildMaterialKind)).Length);
        }

        [Fact]
        public void SmartDuckingEnvelopeAttacksHoldsReleasesAndAllocatesZeroBytes()
        {
            SmartDuckingEnvelope env = default;
            Assert.Equal(1f, env.CurrentGain);
            Assert.False(env.IsDucking);

            // Clamps below MinGain (0.4f)
            env.Trigger(0.1f, 0.2f);
            Assert.True(env.IsDucking);

            float g1 = env.Step(0.02f);
            Assert.InRange(g1, SmartDuckingEnvelope.MinGain, 0.99f);

            // Finish attack
            float g2 = env.Step(0.08f);
            Assert.Equal(SmartDuckingEnvelope.MinGain, g2, 4);

            // Still holding
            float gHold = env.Step(0.05f);
            Assert.Equal(SmartDuckingEnvelope.MinGain, gHold, 4);

            // Release after hold expires
            env.Step(0.10f);
            float gRelMid = env.Step(0.15f);
            Assert.True(gRelMid > SmartDuckingEnvelope.MinGain && gRelMid < 1f);

            // Complete release
            float gDone = env.Step(0.60f);
            Assert.Equal(1f, gDone, 4);
            Assert.False(env.IsDucking);

            // Reset restores immediately
            env.Trigger(0.5f, 1.0f);
            env.Step(0.08f);
            Assert.True(env.IsDucking);
            env.Reset();
            Assert.Equal(1f, env.CurrentGain);
            Assert.False(env.IsDucking);

            // 0-alloc check
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
            {
                env.Trigger(0.5f, 0.1f);
                env.Step(0.016f);
                env.Reset();
            }
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        [Fact]
        public void MusicShuffleBagCoversFullCyclesWithoutBoundaryRepeatsAndGeneratesValidGaps()
        {
            var rng = new Random(42);
            var bag = new MusicShuffleBag(5);
            Assert.Equal(5, bag.Count);

            int prev = -1;
            var seen = new HashSet<int>();
            for (int cycle = 0; cycle < 30; cycle++)
            {
                seen.Clear();
                for (int i = 0; i < bag.Count; i++)
                {
                    int pick = bag.Next(rng);
                    Assert.InRange(pick, 0, bag.Count - 1);
                    Assert.NotEqual(prev, pick);
                    Assert.True(seen.Add(pick));
                    prev = pick;
                }
            }

            // Two-track edge case must strictly alternate without ever repeating back-to-back.
            var two = new MusicShuffleBag(2);
            int lastTwo = -1;
            for (int i = 0; i < 40; i++)
            {
                int pick = two.Next(rng);
                Assert.NotEqual(lastTwo, pick);
                lastTwo = pick;
            }

            // Single-track and empty edge cases + Reset.
            var one = new MusicShuffleBag(1);
            Assert.Equal(0, one.Next(rng));
            Assert.Equal(0, one.Next(rng));
            var empty = new MusicShuffleBag(0);
            Assert.Equal(-1, empty.Next(rng));
            bag.Reset();
            Assert.InRange(bag.Next(rng), 0, bag.Count - 1);

            // Breathing gap in [18f..45f].
            float minGap = float.MaxValue, maxGap = float.MinValue;
            for (int i = 0; i < 200; i++)
            {
                float gap = MusicShuffleBag.NextBreathingGapSeconds(rng);
                Assert.InRange(gap, 18f, 45f);
                if (gap < minGap) minGap = gap;
                if (gap > maxGap) maxGap = gap;
            }
            Assert.True(maxGap - minGap > 15f);
        }

        [Fact]
        public void AudioSourcesForMixAndSamplerGatherExtendedDensitiesAndSpatialAnchors()
        {
            var sources = new AudioSourcesV2
            {
                Roads = 0.4f,
                Traffic = 0.5f,
                Industrial = 0.8f,
                Commercial = 0.6f,
                Greenery = 0.3f,
                Residential = 0.7f,
                RiverMeters = 40f,
                SeaMeters = 120f,
                Market = 0.9f,
                Rural = 0.25f,
                Port = 0.65f,
                Motorbikes = 0.75f
            };
            var mix = sources.ForMix(11f, 30f, 0.2f);
            Assert.True(mix.Active);
            Assert.Equal(0.8f, mix.Industrial, 4);
            Assert.Equal(0.9f, mix.Market, 4);
            Assert.Equal(0.25f, mix.Rural, 4);
            Assert.Equal(0.65f, mix.Port, 4);
            Assert.Equal(0.75f, mix.Motorbikes, 4);

            // Verify AudioSamplerV2 populates densities, anchors within AnchorRadius, and stays 0-alloc.
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(512);
            var n0 = roads.AddNode(new Vec3(20, 0, 90));
            var n1 = roads.AddNode(new Vec3(460, 0, 90));
            roads.AddEdge(n0, n1, CubicBezier3D.Line(new Vec3(20, 0, 90), new Vec3(460, 0, 90)), RoadKind.Street);
            var buildings = new BuildingManagerV2(roads, terrain, 2000000);

            Assert.True(buildings.TryPlaceManual(BuildingModel.Factory, new Vec2(70, 105), 0f, 1f, out var facUndo));
            Assert.True(buildings.TryPlaceManual(BuildingModel.Market, new Vec2(140, 105), 0f, 1f, out var mktUndo));
            Assert.True(buildings.TryPlaceManual(BuildingModel.FireStation, new Vec2(210, 105), 0f, 1f, out var fireUndo));
            Assert.True(buildings.TryPlaceManual(BuildingModel.BusDepot, new Vec2(280, 105), 0f, 1f, out var busUndo));
            var a = new Vec3(90, 0, 185);
            var b = new Vec3(190, 0, 185);
            roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            Assert.True(buildings.TryPlaceManual(BuildingModel.RiceFarm, new Vec2(140, 200), 0f, 1f, out var farmUndo));

            Assert.True(buildings.TryGet(facUndo.BuildingId, out var factory));
            Assert.True(buildings.TryGet(mktUndo.BuildingId, out var market));
            Assert.True(buildings.TryGet(fireUndo.BuildingId, out var fire));
            Assert.True(buildings.TryGet(busUndo.BuildingId, out var bus));
            Assert.True(buildings.TryGet(farmUndo.BuildingId, out var farm));

            using var sampler = new AudioSamplerV2(roads, buildings);
            Assert.Equal(180f, AudioSamplerV2.AnchorRadius);

            var nearMarket = sampler.Sample(new Vec2(market.Position.X, market.Position.Z), 30f);
            Assert.True(nearMarket.Market > 0.9f);
            Assert.True(nearMarket.Anchors.HasMarket);
            Assert.Equal(market.Position.X, nearMarket.Anchors.MarketPos.X, 2);
            Assert.True(nearMarket.Anchors.HasIndustrial);
            Assert.Equal(factory.Position.X, nearMarket.Anchors.IndustrialPos.X, 2);
            Assert.True(nearMarket.Anchors.HasEmergency);
            Assert.Equal(fire.Position.X, nearMarket.Anchors.EmergencyPos.X, 2);
            Assert.True(nearMarket.Anchors.HasTransit);
            Assert.Equal(bus.Position.X, nearMarket.Anchors.TransitPos.X, 2);
            Assert.False(nearMarket.Anchors.HasPort);

            var nearFarm = sampler.Sample(new Vec2(farm.Position.X, farm.Position.Z), 30f);
            Assert.True(nearFarm.Rural > 0.9f);

            // Warm up and verify 0-alloc sampling.
            var probe = new Vec2(market.Position.X, market.Position.Z);
            for (int i = 0; i < 64; i++) sampler.Sample(probe, 30f);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 500; i++) sampler.Sample(probe, 30f);
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        [Fact]
        public void EmptyRoadsDoNotGenerateTrafficAndConstructionReplacesOperatingSounds()
        {
            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(512);
            var a = new Vec3(20, 0, 90);
            var b = new Vec3(460, 0, 90);
            roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            var sites = new BuildingManagerV2(roads, terrain, 2000000);
            Assert.True(sites.TryPlaceManual(BuildingModel.Market, new Vec2(140, 105), 0, 1, out var placement));
            using var sampler = new AudioSamplerV2(roads, sites);
            var center = new Vec2(140, 105);
            var works = sampler.Sample(center, 145, building: id => id == placement.BuildingId);
            Assert.True(works.Anchors.HasConstruction);
            Assert.False(works.Anchors.HasMarket);
            Assert.True(works.Roads > 0);
            var open = sampler.Sample(center, 145);
            Assert.True(open.Anchors.HasMarket);
            Assert.False(open.Anchors.HasConstruction);
            Assert.Equal(0f, open.ForMix(12, 5, 0).Traffic);
            Assert.Equal(0f, open.Motorbikes);
            sites.GetSimulationRef(placement.BuildingId).FireRemaining = 5f;
            var burning = sampler.Sample(center, 145);
            Assert.True(burning.Anchors.HasFire);
            Assert.False(burning.Anchors.HasMarket);
        }

        [Fact]
        public void TrainDepartureOnlyFiresOnceWhenTrainStartsMoving()
        {
            var rail = new RailNetworkV2(512);
            var a = new Vec3(50, 0, 100);
            var b = new Vec3(450, 0, 100);
            var from = rail.AddNode(a);
            var to = rail.AddNode(b);
            rail.AddEdge(from, to, CubicBezier3D.Line(a, b));
            int events = 0;
            rail.TrainDeparted += _ => events++;
            Assert.True(rail.DispatchTrain(from, to, 2, 20f).IsValid);
            rail.StepTrains(0);
            Assert.Equal(0, events);
            for (int i = 0; i < 100; i++) rail.StepTrains(.1f);
            Assert.Equal(1, events);
        }

        private static float Gain(AmbienceSample sample, AmbienceLayer layer)
        {
            Span<float> gains = stackalloc float[(int)AmbienceLayer.Count];
            CityAmbienceMix.Evaluate(sample, gains);
            return gains[(int)layer];
        }
    }
}
