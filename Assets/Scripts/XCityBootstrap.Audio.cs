using UnityEngine;
using UnityEngine.UIElements;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private static readonly string[] AudioVolumeLabels = {
            UiText.AudioMaster, UiText.AudioEffects, UiText.AudioAmbience, UiText.AudioMusic
        };

        private Label _audioMoodLabel;
        private MusicMood _shownAudioMood = (MusicMood)255;
        private int _shownAudioTrackIndex = -2;
        private int _shownAudioPoolCount = -2;
        private float _sirenCooldown;
        private float _nextTyreCheck, _lastTyrePassUntil;
        private V2.EntityId _lastTyreVehicle;

        private void UpdateAudioMixV2()
        {
            if (_audio?.Enabled != true || _worldV2 == null || _cam == null) return;
            bool menu = MainMenuOpen || _simSpeed <= 0f;
            V2.AudioSourcesV2 sources = menu ? default : _worldV2.SampleAudio(_camTarget);
            Transform camera = _cam.transform;
            Vector3 listener = camera.position;
            float cameraHeight = Mathf.Max(0f, listener.y - _camTarget.y);
            float followedSpeedMps = 0f;
            FollowEngine engine = FollowEngine.None;
            if (!menu && _followKind == FollowKind.Vehicle && _worldV2.TryGetVehicle(_followTarget, out var followed) && followed.Active)
            {
                followedSpeedMps = followed.Speed;
                engine = followed.Role switch
                {
                    V2.VehicleRole.Bus => FollowEngine.Bus,
                    V2.VehicleRole.OutsideTraffic when followed.VisualVariant == VehicleScaleCatalog.OutsideCoachVariant => FollowEngine.Bus,
                    V2.VehicleRole.Tram => FollowEngine.None,
                    V2.VehicleRole.Car when VehicleScaleCatalog.IsResidentScooterVariant(followed.VisualVariant) => FollowEngine.None,
                    _ => FollowEngine.Car
                };
            }
            float walkingSpeedMps = !menu && _followKind == FollowKind.Citizen ? _worldV2.CitizenWalkingSpeed(_followTarget) : 0f;
            float hour = _worldV2.ClockHour;
            float rain = _weather != null ? _weather.Visual.Rain : 0f;
            bool raining = rain > 0.15f;
            bool morningMist = _weather != null && (_weather.Kind == WeatherKind.MorningMist || _weather.Visual.Mist > 0.15f);
            Vector3 right = camera.right;
            AmbienceSample sample = menu ? default : sources.ForMix(hour, cameraHeight, rain);
            float dt = Time.unscaledDeltaTime;
            _audio.UpdateFestivalStage(listener, !MainMenuOpen && AudioAcoustics.IsFestivalStageLive(hour, _worldV2.FestivalActive), dt);
            _audio.UpdateMixV2(in sample, in sources.Anchors,
                _camTarget.x, _camTarget.z,
                right.x, right.z,
                cameraHeight, _followKind, _driverView, followedSpeedMps, engine, walkingSpeedMps, menu,
                hour, raining, morningMist, dt);

            _sirenCooldown -= dt;
            if (!menu && _sirenCooldown <= 0f)
            {
                _sirenCooldown = .8f;
                float range = Mathf.Min(145f, _audio.EffectRangeMeters);
                if (_worldV2.TrySiren(_camTarget, right, range, out var sound, out float gain, out float pan))
                {
                    _audio.PlayStreet(sound, gain, pan);
                    _sirenCooldown = 3.5f;
                }
            }
            float now = Time.unscaledTime;
            if (_audio.CanCheckTyrePass(_nextTyreCheck - now))
            {
                _nextTyreCheck = now + .12f;
                V2.EntityId followedVehicle = _followKind == FollowKind.Vehicle ? _followTarget : default;
                V2.EntityId recent = now < _lastTyrePassUntil ? _lastTyreVehicle : default;
                if (_worldV2.TryTyrePass(listener, right, followedVehicle, recent, out var vehicle, out float gain, out float pan) &&
                    _audio.TryPlayTyrePass(gain, pan))
                {
                    _nextTyreCheck = now + 2.5f;
                    _lastTyrePassUntil = now + 6f;
                    _lastTyreVehicle = vehicle;
                }
            }
        }

        internal static BuildMaterialKind ClassifyBuildMaterial(BuildingModel model) => model switch
        {
            BuildingModel.SmallPark or BuildingModel.LargePark or BuildingModel.BotanicalGarden or
            BuildingModel.RiceFarm or BuildingModel.VegetableFarm or BuildingModel.FarmWarehouse or
            BuildingModel.VnRuralHome => BuildMaterialKind.Nature,

            BuildingModel.Harbor or BuildingModel.CargoPort or BuildingModel.FerryTerminal or BuildingModel.Marina or
            BuildingModel.WaterPump or BuildingModel.LargeWaterPump or
            BuildingModel.SewagePlant or BuildingModel.WastewaterWorks => BuildMaterialKind.PortConcrete,

            BuildingModel.Workshop or BuildingModel.Warehouse or BuildingModel.Factory or BuildingModel.RiceMill or
            BuildingModel.VnMechanicalPlant or BuildingModel.VnGarmentFactory or BuildingModel.VnLogisticsCenter or
            BuildingModel.VnFoodFactory or BuildingModel.VnElectronicsPlant or BuildingModel.VnIndustrialComplex or
            BuildingModel.Office or BuildingModel.OfficeTower or BuildingModel.Market or BuildingModel.ShoppingMall or
            BuildingModel.HighStreet or BuildingModel.NightMarket or BuildingModel.VnWholesaleMarket or
            BuildingModel.VnSupermarket or BuildingModel.VnShophouseRow or BuildingModel.VnShoppingPlaza or
            BuildingModel.VnMegaMall or BuildingModel.VnGradeATower or
            BuildingModel.Landfill or BuildingModel.Incinerator or BuildingModel.GasPlant or BuildingModel.WindPlant or
            BuildingModel.RecyclingCentre or BuildingModel.DieselPlant or BuildingModel.CoalPlant or BuildingModel.FusionPlant or
            BuildingModel.BusStop or BuildingModel.MetroStation or BuildingModel.BusDepot or
            BuildingModel.ParkingLot or BuildingModel.ParkingGarage or BuildingModel.RailStation or BuildingModel.LargeRailStation or
            BuildingModel.RegionalAirport => BuildMaterialKind.SteelIndustrial,

            _ => BuildMaterialKind.Default
        };

        private void BuildAudioSettings(VisualElement page)
        {
            for (int i = 0; i < AudioVolumeLabels.Length; i++)
            {
                var channel = (AudioVolume)i;
                AddSliderRow(page, AudioVolumeLabels[i], 0f, 1f, _audio.Volume(channel), false,
                    value => HudFormat.Percent(Mathf.RoundToInt(value * 100f)), value =>
                    {
                        _audio.SetVolume(channel, value);
                        _audioSettingsDirty = true;
                    });
            }

            var row = PanelKit.Box("x-setting");
            _audioMoodLabel = XUi.Text("", XUi.Body);
            _shownAudioTrackIndex = -1;
            _audioMoodLabel.AddToClassList("x-setting__grow");
            row.Add(_audioMoodLabel);
            row.Add(XUi.Button(UiText.AudioNextTrack, () =>
            {
                _audio?.SkipMusicTrack();
                RefreshAudioMoodLabel();
            }, ButtonKind.Secondary));
            page.Add(row);
            RefreshAudioMoodLabel();
        }

        private void RefreshAudioMoodLabel()
        {
            if (_audioMoodLabel == null || _audio == null) return;
            MusicMood mood = _audio.CurrentMusicMood;
            int trackIndex = _audio.CurrentTrackIndex;
            int poolCount = _audio.CurrentMoodPoolCount;
            if (mood == _shownAudioMood && trackIndex == _shownAudioTrackIndex && poolCount == _shownAudioPoolCount)
                return;
            _shownAudioMood = mood;
            _shownAudioTrackIndex = trackIndex;
            _shownAudioPoolCount = poolCount;
            _audioMoodLabel.text = UiText.AudioNowPlaying(mood, trackIndex, poolCount);
        }
    }
}
