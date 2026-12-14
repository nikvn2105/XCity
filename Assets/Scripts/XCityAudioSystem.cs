using System;
using System.Collections.Generic;
using UnityEngine;
using XCity.V2;
using EntityId = XCity.V2.EntityId;

namespace XCity
{
    internal enum AudioVolume { Master, Effects, Ambience, Music }
    internal enum CitySound
    {
        Brake,
        Door,
        Metro,
        Ambulance,
        Fire,
        Police,
        Dog,
        Horn1,
        Horn2,
        Horn3,
        Thunder1,
        Thunder2,
        ShipHorn,
        PortCrane,
        MotorbikeHorn,
        RoosterMorning,
        FerryBell,
        MarinaRigging,
        RadioStatic,
        TyrePass
    }

    internal sealed class XCityAudioSystem : IDisposable
    {
        private const int SampleRate = 22050;
        private const int AmbientVoices = 10;
        private const int SfxVoices = 8;
        private const int MoodCount = (int)MusicMood.Stinger + 1;
        private const int MaxTracksPerMood = 12;
        private const float MusicCrossfadeSeconds = 4f;
        private const float MoodHysteresisSeconds = 8f;
        private const float InitialMusicDelaySeconds = 1.5f;
        private const float DefaultLowPassHz = 20000f;
        private const float RadioHighPassHz = 200f;
        private const float RadioLowPassHz = 5000f;

        private static readonly string[] VolumeKeys = { "master", "effects", "ambience", "music" };
        private static readonly string[] AmbienceNames = {
            "traffic_light", "traffic_busy", "city_day", "birds_morning", "crickets_night", "wind_high",
            "river", "sea_waves", "rain_light", "rain_heavy", "construction",
            "industrial_hum", "market_bustle", "rural_day", "harbor_quay", "motorbike_traffic"
        };
        private static readonly string[] SoundNames = {
            "bus_brake", "bus_door", "metro_pass", "siren_ambulance", "siren_fire", "siren_police",
            "dog_bark", "horn_1", "horn_2", "horn_3", "thunder_1", "thunder_2",
            "ship_horn", "port_crane", "motorbike_horn", "rooster_morning", "ferry_bell", "marina_rigging",
            "radio_static", "tyre_pass"
        };
        private static readonly string[] LocalLoopNames = {
            "engine_car_idle", "engine_car_drive", "engine_bus", "cabin_rain_roof", "footsteps_pavement"
        };
        private static readonly string[] FootstepNames = {
            "footstep_1", "footstep_2", "footstep_3", "footstep_4", "footstep_5", "footstep_6", "footstep_7", "footstep_8"
        };
        private static readonly string[] WetFootstepNames = {
            "footstep_wet_1", "footstep_wet_2", "footstep_wet_3", "footstep_wet_4",
            "footstep_wet_5", "footstep_wet_6", "footstep_wet_7", "footstep_wet_8"
        };
        private static readonly string[] UiNames = {
            "click", "open", "close", "build", "road", "bulldoze", "undo", "terrain", "money", "alert", "milestone",
            "build_nature", "build_steel", "build_port", "upgrade", "levelup"
        };
        private static readonly string[] MoodPrefixes = { "morning", "day", "night", "rain", "evening", "menu", "stinger" };

        private enum LocalLoop { EngineIdle, EngineDrive, Bus, RoofRain, Footsteps, Count }

        private enum UiCue
        {
            Click,
            Open,
            Close,
            Build,
            Road,
            Bulldoze,
            Undo,
            Terrain,
            Money,
            Alert,
            Milestone,
            BuildNature,
            BuildSteel,
            BuildPort,
            Upgrade,
            LevelUp
        }

        private struct MusicDeck
        {
            public AudioSource Source;
            public AudioHighPassFilter HighPass;
            public AudioLowPassFilter LowPass;
            public AudioDistortionFilter Distortion;
            public bool Started;
            public bool PlayRequested;
            public bool FadingOut;
            public float FadeIn;
            public float FadeOut;
            public float FadeOutDuration;
            public int TrackNumber;
            public MusicMood Mood;
        }

        private struct FestivalVoice
        {
            public AudioSource Source;
            public AudioLowPassFilter LowPass;
            public Vector3 Position;
        }

        private readonly GameObject _go;
        private readonly AudioSource _ui;
        private readonly AudioSource _radioStatic;
        private readonly AudioSource _stinger;
        private readonly AudioReverbFilter _cityReverb;
        private readonly MusicDeck[] _musicDecks = new MusicDeck[2];
        private readonly AudioSource[] _ambience = new AudioSource[AmbientVoices];
        private readonly AudioLowPassFilter[] _ambienceFilters = new AudioLowPassFilter[AmbientVoices];
        private readonly AudioSource[] _sfx = new AudioSource[SfxVoices];
        private readonly AudioSource[] _localLoops = new AudioSource[(int)LocalLoop.Count];
        private readonly AudioLowPassFilter[] _effectFilters = new AudioLowPassFilter[SfxVoices];
        private readonly float[] _effectLevels = new float[SfxVoices];
        private readonly float[] _effectPans = new float[SfxVoices];
        private readonly int[] _layer = new int[AmbientVoices];
        private readonly float[] _levels = new float[AmbientVoices];
        private readonly bool[] _wanted = new bool[(int)AmbienceLayer.Count];
        private readonly float[] _gains = new float[(int)AmbienceLayer.Count];
        private readonly float[] _volumes = { 1f, .75f, .70f, .45f };
        private readonly AudioClip[] _ambientClips, _effectClips, _uiClips, _footsteps, _wetFootsteps;
        private readonly int _footstepCount, _wetFootstepCount;
        private readonly AudioClip[][] _musicPools = new AudioClip[MoodCount][];
        private readonly MusicShuffleBag[] _musicBags = new MusicShuffleBag[MoodCount];
        private readonly bool[] _musicAvailable = new bool[MoodCount];
        private AudioClip[] _festivalClips;
        private MusicShuffleBag _festivalBag;
        private readonly Dictionary<EntityId, FestivalVoice> _festivalVoices = new Dictionary<EntityId, FestivalVoice>();
        private CityWorldV2 _festivalWorld;
        private AudioSource _playingFestival;
        private float _festivalCityMusicGain = 1f;
        private readonly AudioClip[] _generated = new AudioClip[7];
        private readonly System.Random _random = new System.Random();

        private SmartDuckingEnvelope _ducking;
        private ListeningMode? _listeningMode;
        private ListeningMix _listeningMix, _previousListeningMix;
        private float _listeningTransition;
        private float _musicGap = InitialMusicDelaySeconds;
        private float _moodHysteresisTimer;
        private int _activeMusicSlot;
        private MusicMood _pendingMood = MusicMood.Day;
        private bool _moodInitialized;
        private bool _musicAllowed;
        private bool _musicInMenu;
        private int _lastStingerFrame = -1;
        private float _footstepDelay;
        private FootstepPool _previousFootstepPool;
        private int _previousFootstep = -1;
        private bool _stepOnRight;

        private float _hornTimer, _dogTimer, _metroTimer;
        private float _pendingThunderTimer = -1f, _pendingThunderPan;
        private float _portTimer, _motorbikeTimer, _roosterTimer, _emergencyTimer, _transitTimer;

        public bool Muted { get; private set; }
        public MusicMood CurrentMusicMood { get; private set; } = MusicMood.Day;
        public int CurrentTrackIndex { get; private set; }
        public int CurrentMoodPoolCount
        {
            get
            {
                int idx = (int)CurrentMusicMood;
                if ((uint)idx >= (uint)_musicPools.Length) return 0;
                var pool = _musicPools[idx];
                return pool != null ? pool.Length : 0;
            }
        }
        internal bool Enabled => _go != null;
        internal float EffectRangeMeters => _listeningMix.EffectRangeMeters;

        public XCityAudioSystem(Transform parent, AudioListener listener, bool batchPreview)
        {
            for (int i = 0; i < AmbientVoices; i++) _layer[i] = -1;
            for (int m = 0; m < MoodCount; m++)
            {
                _musicPools[m] = Array.Empty<AudioClip>();
                _musicBags[m] = new MusicShuffleBag(0);
            }

            if (batchPreview || Application.isBatchMode) return;

            _go = new GameObject("CityAudio");
            _go.transform.SetParent(parent, false);
            for (int i = 0; i < _volumes.Length; i++)
                _volumes[i] = Mathf.Clamp01(PlayerPrefs.GetFloat("xcity.audio." + VolumeKeys[i], _volumes[i]));
            Muted = PlayerPrefs.GetInt("xcity.audio.muted", 0) != 0;

            _ui = CreateSource("UI");
            _ui.bypassListenerEffects = true;
            _radioStatic = CreateSource("Radio static");
            _radioStatic.bypassListenerEffects = true;
            _stinger = CreateSource("Milestone music");
            _stinger.bypassListenerEffects = true;
            _musicDecks[0] = CreateMusicDeck("MusicA");
            _musicDecks[1] = CreateMusicDeck("MusicB");

            // The listener combines the ambience and street voices into one reverb. Music and UI bypass it.
            _cityReverb = listener.gameObject.AddComponent<AudioReverbFilter>();
            _cityReverb.enabled = false;
            _cityReverb.reverbPreset = AudioReverbPreset.User;
            _cityReverb.dryLevel = 0f;
            _cityReverb.roomHF = -1000f;
            _cityReverb.reflectionsLevel = -400f;
            _cityReverb.reflectionsDelay = .006f;
            _cityReverb.reverbLevel = -600f;
            _cityReverb.reverbDelay = .012f;
            _cityReverb.decayHFRatio = .55f;

            for (int i = 0; i < _ambience.Length; i++)
            {
                var src = CreateSource("Ambience", loop: true);
                _ambience[i] = src;
                var lpf = src.gameObject.AddComponent<AudioLowPassFilter>();
                lpf.cutoffFrequency = DefaultLowPassHz;
                lpf.lowpassResonanceQ = 1f;
                _ambienceFilters[i] = lpf;
            }
            for (int i = 0; i < _sfx.Length; i++)
            {
                var src = CreateSource("Street effect");
                _sfx[i] = src;
                var lpf = src.gameObject.AddComponent<AudioLowPassFilter>();
                lpf.enabled = false;
                lpf.lowpassResonanceQ = 1f;
                _effectFilters[i] = lpf;
            }

            _ambientClips = LoadClips("ambience", "amb_", AmbienceNames);
            int lightRain = (int)AmbienceLayer.RainLight;
            int heavyRain = (int)AmbienceLayer.RainHeavy;
            _ambientClips[lightRain] ??= _ambientClips[heavyRain] ?? (_generated[5] = CreateRainLoop());
            _ambientClips[heavyRain] ??= _ambientClips[lightRain];
            _effectClips = LoadClips("sfx", "sfx_", SoundNames);
            _radioStatic.clip = _effectClips[(int)CitySound.RadioStatic] ?? (_generated[6] = CreateRadioStatic());
            _footsteps = LoadFootsteps(FootstepNames, out _footstepCount);
            _wetFootsteps = LoadFootsteps(WetFootstepNames, out _wetFootstepCount);
            var localClips = LoadClips("ambience", "amb_", LocalLoopNames);
            for (int i = 0; i < localClips.Length; i++)
            {
                if (localClips[i] == null || (i == (int)LocalLoop.Footsteps && _footstepCount > 0)) continue;
                var source = CreateSource(LocalLoopNames[i], loop: true);
                source.clip = localClips[i];
                _localLoops[i] = source;
            }
            _uiClips = LoadClips("ui", "ui_", UiNames);
            LoadMusicPools();

            int sea = (int)AmbienceLayer.Sea;
            if (_ambientClips[sea] == null) _ambientClips[sea] = _generated[0] = CreateSurfLoop();
            if (_uiClips[(int)UiCue.Build] == null) _uiClips[(int)UiCue.Build] = _generated[1] = CreateTone(540f, 760f, .11f, .32f);
            if (_uiClips[(int)UiCue.Bulldoze] == null) _uiClips[(int)UiCue.Bulldoze] = _generated[2] = CreateNoiseBurst(.14f, .38f);
            if (_uiClips[(int)UiCue.Undo] == null) _uiClips[(int)UiCue.Undo] = _generated[3] = CreateTone(620f, 410f, .12f, .28f);
            if (_uiClips[(int)UiCue.Alert] == null) _uiClips[(int)UiCue.Alert] = _generated[4] = CreateAlertChime();

            _musicGap = InitialMusicDelaySeconds;
            _hornTimer = Between(30f, 90f);
            _dogTimer = Between(100f, 220f);
            _metroTimer = Between(12f, 30f);
            _portTimer = Between(12f, 28f);
            _motorbikeTimer = Between(9f, 22f);
            _roosterTimer = Between(18f, 35f);
            _emergencyTimer = Between(20f, 42f);
            _transitTimer = Between(14f, 30f);
            ApplyMute();
        }

        private AudioSource CreateSource(string label, bool loop = false)
        {
            var node = new GameObject(label);
            node.transform.SetParent(_go.transform, false);
            var source = node.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 0f;
            source.volume = 0f;
            return source;
        }

        private MusicDeck CreateMusicDeck(string label)
        {
            var source = CreateSource(label);
            source.bypassListenerEffects = true;
            var highPass = source.gameObject.AddComponent<AudioHighPassFilter>();
            highPass.enabled = false;
            highPass.highpassResonanceQ = 1f;
            var lowPass = source.gameObject.AddComponent<AudioLowPassFilter>();
            lowPass.enabled = false;
            lowPass.lowpassResonanceQ = 1f;
            var distortion = source.gameObject.AddComponent<AudioDistortionFilter>();
            distortion.enabled = false;
            return new MusicDeck { Source = source, HighPass = highPass, LowPass = lowPass, Distortion = distortion };
        }

        private static AudioClip[] LoadClips(string folder, string prefix, string[] names)
        {
            var clips = new AudioClip[names.Length];
            for (int i = 0; i < names.Length; i++)
                clips[i] = Resources.Load<AudioClip>("Audio/" + folder + "/" + prefix + names[i]);
            return clips;
        }

        private static AudioClip[] LoadFootsteps(string[] names, out int count)
        {
            var clips = LoadClips("sfx", "sfx_", names);
            count = 0;
            for (int i = 0; i < clips.Length; i++)
                if (clips[i] != null) clips[count++] = clips[i];
            return clips;
        }

        private void LoadMusicPools()
        {
            var buffer = new AudioClip[MaxTracksPerMood];
            for (int m = 0; m < MoodCount; m++)
            {
                var pool = LoadMusicPool(MoodPrefixes[m], buffer, MaxTracksPerMood, allowGaps: m == (int)MusicMood.Stinger);
                _musicPools[m] = pool;
                _musicBags[m] = new MusicShuffleBag(pool.Length);
                _musicAvailable[m] = pool.Length > 0;
            }
            _festivalClips = LoadMusicPool("festival", buffer, 4, allowGaps: true);
            _festivalBag = new MusicShuffleBag(_festivalClips.Length);
        }

        private static AudioClip[] LoadMusicPool(string prefix, AudioClip[] buffer, int limit, bool allowGaps)
        {
            int count = 0;
            for (int i = 1; i <= limit; i++)
            {
                var clip = Resources.Load<AudioClip>("Audio/music/music_" + prefix + "_" + i);
                if (clip == null)
                {
                    if (allowGaps) continue;
                    break;
                }
                buffer[count++] = clip;
            }
            if (count == 0) return Array.Empty<AudioClip>();
            var pool = new AudioClip[count];
            Array.Copy(buffer, pool, count);
            return pool;
        }

        internal void SetFestivalWorld(CityWorldV2 world)
        {
            if (_festivalWorld == world || _festivalClips == null || _festivalClips.Length == 0) return;
            StopFestivalStage();
            if (_festivalWorld != null)
                _festivalWorld.City.Buildings.BuildingChanged -= FestivalBuildingChanged;
            foreach (var voice in _festivalVoices.Values)
                UnityEngine.Object.Destroy(voice.Source.gameObject);
            _festivalVoices.Clear();
            _festivalWorld = world;
            if (world == null) return;

            var buildings = world.City.Buildings;
            buildings.BuildingChanged += FestivalBuildingChanged;
            var ids = new List<EntityId>();
            buildings.CopyIds(ids);
            foreach (var id in ids) FestivalBuildingChanged(id);
        }

        private void FestivalBuildingChanged(EntityId id)
        {
            if (!_festivalWorld.City.Buildings.TryGet(id, out var stage) || stage.Model != BuildingModel.FestivalStage ||
                stage.Collapsed)
            {
                if (!_festivalVoices.Remove(id, out var removed)) return;
                if (_playingFestival == removed.Source) StopFestivalStage();
                UnityEngine.Object.Destroy(removed.Source.gameObject);
                return;
            }
            if (!_festivalVoices.TryGetValue(id, out var voice))
            {
                voice.Source = CreateSource("Festival stage");
                voice.Source.spatialBlend = 1f;
                voice.Source.dopplerLevel = 0f;
                voice.Source.bypassListenerEffects = true;
                // FestivalStageMix handles attenuation. Keep Unity's rolloff flat within the audible range.
                voice.Source.rolloffMode = AudioRolloffMode.Linear;
                voice.Source.maxDistance = AudioAcoustics.FestivalStageRange + 1f;
                voice.Source.minDistance = AudioAcoustics.FestivalStageRange;
                voice.LowPass = voice.Source.gameObject.AddComponent<AudioLowPassFilter>();
                voice.LowPass.lowpassResonanceQ = 1f;
            }
            voice.Position = RoadRibbonRenderer.Vector(stage.Position) + Vector3.up * (stage.Height * .34f);
            voice.Source.transform.position = voice.Position;
            _festivalVoices[id] = voice;
        }

        internal void UpdateFestivalStage(Vector3 listener, bool live, float dt)
        {
            float musicGain = Gain(AudioVolume.Music);
            float nearestSq = AudioAcoustics.FestivalStageRange * AudioAcoustics.FestivalStageRange;
            FestivalVoice nearest = default;
            if (live && _musicAllowed && !Muted && musicGain > 0f)
            {
                foreach (var pair in _festivalVoices)
                {
                    float distanceSq = (pair.Value.Position - listener).sqrMagnitude;
                    if (distanceSq >= nearestSq || _festivalWorld.IsBuildingUnderConstruction(pair.Key)) continue;
                    nearest = pair.Value;
                    nearestSq = distanceSq;
                }
            }

            if (_playingFestival != nearest.Source) StopFestivalStage();
            float cityGain = 1f;
            if (nearest.Source != null)
            {
                var mix = AudioAcoustics.FestivalStageMix(Mathf.Sqrt(nearestSq));
                nearest.Source.volume = musicGain * mix.Volume;
                nearest.LowPass.cutoffFrequency = mix.LowPassHz;
                _playingFestival = nearest.Source;
                if (!_playingFestival.isPlaying)
                {
                    _playingFestival.mute = false;
                    _playingFestival.clip = _festivalClips[_festivalBag.Next(_random)];
                    _playingFestival.Play();
                }
                cityGain = mix.CityMusicGain;
            }
            _festivalCityMusicGain = Mathf.MoveTowards(_festivalCityMusicGain, cityGain, dt * 2.5f);
        }

        private void StopFestivalStage()
        {
            if (_playingFestival == null) return;
            _playingFestival.Stop();
            _playingFestival.clip = null;
            _playingFestival = null;
        }

        internal float Volume(AudioVolume channel) => _volumes[(int)channel];

        internal void SetVolume(AudioVolume channel, float value)
        {
            int index = (int)channel;
            _volumes[index] = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat("xcity.audio." + VolumeKeys[index], _volumes[index]);
        }

        public void ToggleMute()
        {
            Muted = !Muted;
            PlayerPrefs.SetInt("xcity.audio.muted", Muted ? 1 : 0);
            PlayerPrefs.Save();
            if (Enabled) ApplyMute();
        }

        private void ApplyMute()
        {
            _ui.mute = Muted;
            _radioStatic.mute = Muted;
            _stinger.mute = Muted;
            if (_playingFestival != null) _playingFestival.mute = Muted;
            for (int i = 0; i < _musicDecks.Length; i++)
                if (_musicDecks[i].Source != null) _musicDecks[i].Source.mute = Muted;
            for (int i = 0; i < _ambience.Length; i++) _ambience[i].mute = Muted;
            for (int i = 0; i < _sfx.Length; i++) _sfx[i].mute = Muted;
            for (int i = 0; i < _localLoops.Length; i++)
                if (_localLoops[i] != null) _localLoops[i].mute = Muted;
        }

        private float Gain(AudioVolume channel) => Volume(AudioVolume.Master) * Volume(channel);

        public void PlayBuild() => PlayUi(UiCue.Build, pitchVariance: 0.04f);

        public void PlayBuild(BuildMaterialKind material)
        {
            switch (material)
            {
                case BuildMaterialKind.Nature:
                    PlayUi(UiCue.BuildNature, UiCue.Build, 0.05f);
                    break;
                case BuildMaterialKind.SteelIndustrial:
                    PlayUi(UiCue.BuildSteel, UiCue.Build, 0.05f);
                    _ducking.Trigger(0.84f, 0.25f);
                    break;
                case BuildMaterialKind.PortConcrete:
                    PlayUi(UiCue.BuildPort, UiCue.Build, 0.05f);
                    _ducking.Trigger(0.82f, 0.28f);
                    break;
                case BuildMaterialKind.UpgradeChime:
                    PlayUi(UiCue.Upgrade, UiCue.Build, 0.05f);
                    break;
                case BuildMaterialKind.RoadAsphalt:
                    PlayUi(UiCue.Road, UiCue.Build, 0.05f);
                    break;
                default:
                    PlayUi(UiCue.Build, null, 0.05f);
                    break;
            }
        }

        public void PlayUpgrade()
        {
            PlayUi(UiCue.Upgrade, UiCue.Build, 0.04f);
            _ducking.Trigger(0.72f, 0.55f);
        }

        public void PlayLevelUp() => PlayStinger(UiCue.LevelUp);

        public void PlayRoad() => PlayUi(UiCue.Road, UiCue.Build, 0.04f);
        public void PlayBridge() => PlayRoad();
        public void PlayBulldoze() => PlayUi(UiCue.Bulldoze, pitchVariance: 0.05f);
        public void PlayUndo() => PlayUi(UiCue.Undo, pitchVariance: 0.04f);
        public void PlayAlert() => PlayUi(UiCue.Alert, pitchVariance: 0.04f);
        public void PlayClick() => PlayUi(UiCue.Click, pitchVariance: 0.04f);
        public void PlayPanel(bool open) => PlayUi(open ? UiCue.Open : UiCue.Close, pitchVariance: 0.04f);
        public void PlayTerrain() => PlayUi(UiCue.Terrain, UiCue.Build, 0.05f);
        public void PlayMoney() => PlayUi(UiCue.Money, pitchVariance: 0.04f);
        public void PlayMilestone() => PlayStinger();

        private void PlayStinger(UiCue? fallback = null)
        {
            if (!Enabled || Muted || _lastStingerFrame == Time.frameCount || _stinger.isPlaying) return;
            MusicMood mood = AudioAcoustics.SelectMusicMood(stinger: true);
            int poolIndex = AudioAcoustics.ResolveMusicPoolIndex(mood, _musicAvailable);
            AudioClip clip = poolIndex >= 0
                ? _musicPools[poolIndex][_musicBags[poolIndex].Next(_random)]
                : _uiClips[(int)UiCue.Milestone];
            if (clip == null && fallback.HasValue) clip = _uiClips[(int)fallback.Value];
            if (clip == null) return;

            _lastStingerFrame = Time.frameCount;
            _stinger.clip = clip;
            _stinger.volume = Gain(AudioVolume.Effects) * .65f;
            _stinger.Play();
            _ducking.Trigger(.55f, Mathf.Max(1.35f, clip.length));
        }

        public void SetMusicAllowed(bool allowed)
        {
            if (_musicAllowed == allowed) return;
            _musicAllowed = allowed;
            if (!Enabled) return;
            if (!allowed)
            {
                StopFestivalStage();
                _radioStatic.Stop();
                for (int i = 0; i < _musicDecks.Length; i++)
                    ClearDeck(ref _musicDecks[i]);
                CurrentTrackIndex = 0;
                _musicGap = 0f;
                return;
            }
            _musicGap = 0f;
        }

        public void SkipMusicTrack()
        {
            if (!Enabled || !_musicAllowed) return;
            if (!Muted && _listeningMode == ListeningMode.DriverCabin)
            {
                _radioStatic.Stop();
                _radioStatic.volume = Gain(AudioVolume.Music) * .55f;
                _radioStatic.Play();
            }
            _musicGap = 0f;
            StartNextTrackInMood(CurrentMusicMood, crossfade: true);
        }

        private void PlayUi(UiCue cue, UiCue? fallback = null, float pitchVariance = 0.04f)
        {
            if (!Enabled || Muted) return;
            var clip = _uiClips[(int)cue];
            if (clip == null && fallback.HasValue) clip = _uiClips[(int)fallback.Value];
            if (clip == null) return;
            _ui.volume = Gain(AudioVolume.Effects) * .65f;
            _ui.pitch = pitchVariance > 0f ? Between(1f - pitchVariance, 1f + pitchVariance) : 1f;
            _ui.PlayOneShot(clip);
        }

        internal void PlayStreet(CitySound sound, float level, float pan) =>
            PlayStreet(sound, level, pan, 0.05f);

        private void PlayStreet(CitySound sound, float level, float pan, float pitchVariance)
        {
            if (!Enabled) return;
            int idx = (int)sound;
            if ((uint)idx >= (uint)_effectClips.Length) return;
            TryPlayStreetClip(_effectClips[idx], level, pan, pitchVariance);
        }

        internal bool CanCheckTyrePass(float cooldownSeconds) => Enabled && !Muted && _listeningMode.HasValue &&
            AudioAcoustics.CanCheckTyrePass(_listeningMode.Value, cooldownSeconds) && _effectClips[(int)CitySound.TyrePass] != null;

        internal bool TryPlayTyrePass(float level, float pan) => Enabled &&
            TryPlayStreetClip(_effectClips[(int)CitySound.TyrePass], level, pan, .04f);

        private bool TryPlayStreetClip(AudioClip clip, float level, float pan, float pitchVariance)
        {
            if (clip == null || Muted || level <= .01f || _listeningMix.EffectsGain <= 0f) return false;
            for (int i = 0; i < _sfx.Length; i++)
            {
                var source = _sfx[i];
                if (source.isPlaying) continue;
                _effectLevels[i] = Mathf.Clamp01(level) * .65f;
                _effectPans[i] = Mathf.Clamp(pan, -1f, 1f);
                source.clip = clip;
                source.volume = Gain(AudioVolume.Effects) * _listeningMix.EffectsGain * _effectLevels[i];
                source.pitch = pitchVariance > 0f ? Between(1f - pitchVariance, 1f + pitchVariance) : 1f;
                source.panStereo = _effectPans[i] * _listeningMix.StereoWidth;
                source.Play();
                return true;
            }
            return false;
        }

        internal void ScheduleThunder(float delaySeconds, float pan)
        {
            if (!Enabled) return;
            _pendingThunderTimer = Mathf.Clamp(delaySeconds, 0.05f, 5f);
            _pendingThunderPan = Mathf.Clamp(pan, -1f, 1f);
        }

        private void StepPendingThunder(float dt)
        {
            if (_pendingThunderTimer < 0f) return;
            _pendingThunderTimer -= dt;
            if (_pendingThunderTimer > 0f) return;
            _pendingThunderTimer = -1f;
            PlayStreet(CitySound.Thunder1 + _random.Next(2), 0.62f, _pendingThunderPan, 0.06f);
        }

        internal void UpdateMixV2(
            in AmbienceSample sample,
            in XCity.V2.AudioSpatialAnchors anchors,
            float listenerX, float listenerZ,
            float rightX, float rightZ,
            float cameraHeight,
            FollowKind followKind,
            bool driverView,
            float followedSpeedMps,
            FollowEngine followedEngine,
            float walkingSpeedMps,
            bool menu,
            float hour,
            bool raining,
            bool morningMist,
            float dt)
        {
            if (!Enabled) return;
            if (!float.IsFinite(dt) || dt < 0f) dt = 0f;

            ListeningMode mode = AudioAcoustics.SelectListeningMode(cameraHeight, followKind, driverView, menu);
            ListeningMix target = AudioAcoustics.GetListeningMix(mode, cameraHeight, followedSpeedMps);
            if (!_listeningMode.HasValue)
                _listeningTransition = AudioAcoustics.ListeningTransitionSeconds;
            else if (_listeningMode != mode)
            {
                _previousListeningMix = _listeningMix;
                _listeningTransition = 0f;
            }
            _listeningMode = mode;
            _listeningTransition = Mathf.Min(AudioAcoustics.ListeningTransitionSeconds, _listeningTransition + dt);
            ListeningMix previous = _listeningMix;
            _listeningMix = AudioAcoustics.InterpolateListeningMix(in _previousListeningMix, in target, _listeningTransition);
            UpdateCabinEffects(in previous);

            if (sample.Active)
            {
                CityAmbienceMix.Evaluate(in sample, _gains);
                _gains[(int)AmbienceLayer.Wind] *= _listeningMix.WindGain;
                _gains[(int)AmbienceLayer.TrafficLight] *= _listeningMix.TrafficGain;
                _gains[(int)AmbienceLayer.TrafficBusy] *= _listeningMix.TrafficGain;
                _gains[(int)AmbienceLayer.MarketBustle] *= _listeningMix.MarketGain;
                CityAmbienceMix.NormalizeAmbienceEnergy(_gains);
            }
            float duckGain = _ducking.Step(dt);
            UpdateAmbience(dt, duckGain);
            UpdateMusic(dt, hour, raining, morningMist, menu, duckGain);
            UpdateEffectVolumes();
            UpdateLocalSounds(mode, followedEngine, followedSpeedMps, walkingSpeedMps, sample.Rain, raining, dt, duckGain);
            StepPendingThunder(dt);

            if (!sample.Active) return;

            float maxRange = EffectRangeMeters;

            if ((_portTimer -= dt) <= 0f)
            {
                if (anchors.HasPort &&
                    AudioAcoustics.SpatialPanAndGain(listenerX, listenerZ, rightX, rightZ,
                        anchors.PortPos.X, anchors.PortPos.Z, maxRange, out float pan, out float spatialGain) &&
                    spatialGain > 0.02f)
                {
                    int pick = _random.Next(4);
                    CitySound portSound = pick switch
                    {
                        0 => CitySound.ShipHorn,
                        1 => CitySound.PortCrane,
                        2 => CitySound.FerryBell,
                        _ => CitySound.MarinaRigging
                    };
                    PlayStreet(portSound, 0.52f * spatialGain, pan, 0.06f);
                }
                _portTimer = Between(16f, 34f);
            }

            if ((_motorbikeTimer -= dt) <= 0f)
            {
                if (anchors.HasMarket &&
                    AudioAcoustics.SpatialPanAndGain(listenerX, listenerZ, rightX, rightZ,
                        anchors.MarketPos.X, anchors.MarketPos.Z, maxRange, out float pan, out float spatialGain) &&
                    spatialGain > 0.02f)
                {
                    PlayStreet(CitySound.MotorbikeHorn, 0.44f * spatialGain, pan, 0.07f);
                }
                else if (sample.Motorbikes > 0.15f)
                {
                    PlayStreet(CitySound.MotorbikeHorn, 0.36f * Mathf.Clamp01(sample.Motorbikes), Between(-0.6f, 0.6f), 0.07f);
                }
                _motorbikeTimer = Between(9f, 22f);
            }

            if ((_roosterTimer -= dt) <= 0f)
            {
                if (sample.Rural > 0.15f && hour >= 5f && hour < 9.5f)
                    PlayStreet(CitySound.RoosterMorning, 0.42f * Mathf.Clamp01(sample.Rural), Between(-0.55f, 0.55f), 0.05f);
                _roosterTimer = Between(18f, 35f);
            }

            if ((_emergencyTimer -= dt) <= 0f)
            {
                if (anchors.HasEmergency &&
                    AudioAcoustics.SpatialPanAndGain(listenerX, listenerZ, rightX, rightZ,
                        anchors.EmergencyPos.X, anchors.EmergencyPos.Z, maxRange, out float pan, out float spatialGain) &&
                    spatialGain > 0.02f)
                {
                    CitySound siren = CitySound.Ambulance + _random.Next(3);
                    PlayStreet(siren, 0.45f * spatialGain, pan, 0.04f);
                }
                _emergencyTimer = Between(22f, 45f);
            }

            if ((_transitTimer -= dt) <= 0f)
            {
                if (anchors.HasTransit &&
                    AudioAcoustics.SpatialPanAndGain(listenerX, listenerZ, rightX, rightZ,
                        anchors.TransitPos.X, anchors.TransitPos.Z, maxRange, out float pan, out float spatialGain) &&
                    spatialGain > 0.02f)
                {
                    int pick = _random.Next(3);
                    CitySound transitSound = pick == 0 ? CitySound.Metro : (pick == 1 ? CitySound.Brake : CitySound.Door);
                    PlayStreet(transitSound, 0.42f * spatialGain, pan, 0.05f);
                }
                _transitTimer = Between(14f, 32f);
            }

            if ((_hornTimer -= dt) <= 0f)
            {
                if (sample.Traffic > 0.1f)
                    PlayStreet(CitySound.Horn1 + _random.Next(3), 0.44f * Mathf.Clamp01(sample.Traffic), Between(-0.55f, 0.55f), 0.06f);
                _hornTimer = Between(26f, 75f);
            }

            if ((_dogTimer -= dt) <= 0f)
            {
                if (sample.Residential > 0.2f)
                    PlayStreet(CitySound.Dog, 0.30f, Between(-0.5f, 0.5f), 0.06f);
                _dogTimer = Between(90f, 200f);
            }
        }

        private void UpdateLocalSounds(ListeningMode mode, FollowEngine engine, float speedMps, float walkingSpeedMps,
            float rain, bool raining, float dt, float duckGain)
        {
            bool cabin = mode == ListeningMode.DriverCabin;
            float ambience = Gain(AudioVolume.Ambience) * _listeningMix.AmbienceGain * duckGain;
            var motor = AudioAcoustics.GetEngineMix(cabin || mode == ListeningMode.FollowOutside ? engine : FollowEngine.None, speedMps);
            float engineGain = ambience * Mathf.Lerp(.65f, 1f, _listeningMix.RadioBlend);
            StepLocalLoop(LocalLoop.EngineIdle, engineGain * motor.IdleGain, motor.IdlePitch, dt);
            StepLocalLoop(LocalLoop.EngineDrive, engineGain * motor.DriveGain, motor.DrivePitch, dt);
            StepLocalLoop(LocalLoop.Bus, engineGain * motor.BusGain, motor.BusPitch, dt);
            StepLocalLoop(LocalLoop.RoofRain, cabin && raining ? ambience * rain * .8f : 0f, 1f, dt);

            float cadence = mode == ListeningMode.Pedestrian ? AudioAcoustics.FootstepsPerSecond(walkingSpeedMps) : 0f;
            FootstepPool pool = AudioAcoustics.SelectFootstepPool(raining, _footstepCount, _wetFootstepCount);
            bool useLoop = pool == FootstepPool.PavementLoop;
            StepLocalLoop(LocalLoop.Footsteps, useLoop && cadence > 0f ? ambience * .48f : 0f,
                cadence > 0f ? cadence / 2f : 1f, dt);
            if (useLoop || cadence <= 0f || Muted)
            {
                _footstepDelay = 0f;
                return;
            }
            _footstepDelay -= dt;
            if (_footstepDelay > 0f) return;

            float interval = AudioAcoustics.FootstepInterval(cadence, Between(-1f, 1f));
            _footstepDelay = Mathf.Max(interval * .5f, interval + _footstepDelay);
            bool wet = pool == FootstepPool.Wet;
            int count = wet ? _wetFootstepCount : _footstepCount;
            AudioClip[] clips = wet ? _wetFootsteps : _footsteps;
            int previous = pool == _previousFootstepPool ? _previousFootstep : -1;
            int choices = previous < 0 ? count : Mathf.Max(1, count - 1);
            int pick = AudioAcoustics.FootstepVariant(count, previous, _random.Next(choices));
            float level = .55f * Mathf.Pow(10f, Between(-2f, 2f) / 20f);
            if (TryPlayStreetClip(clips[pick], level, _stepOnRight ? .06f : -.06f, .06f))
            {
                _previousFootstepPool = pool;
                _previousFootstep = pick;
                _stepOnRight = !_stepOnRight;
            }
        }

        private void StepLocalLoop(LocalLoop loop, float gain, float pitch, float dt)
        {
            var source = _localLoops[(int)loop];
            if (source == null) return;
            if (!source.isPlaying)
            {
                if (gain <= 0f) return;
                source.pitch = pitch;
                source.volume = 0f;
                source.Play();
            }
            source.pitch = Mathf.Lerp(source.pitch, pitch, dt * 12f);
            source.volume = Mathf.MoveTowards(source.volume, gain, dt * 3f);
            if (gain <= 0f && source.volume <= 0f) source.Stop();
        }

        private void UpdateCabinEffects(in ListeningMix previous)
        {
            float radio = _listeningMix.RadioBlend;
            if (previous.RadioBlend != radio)
            {
                bool enable = radio > 0f;
                bool changed = (previous.RadioBlend > 0f) != enable;
                float outsideCutoff = Mathf.Lerp(DefaultLowPassHz, AudioAcoustics.CabinLowPassHz, radio);
                for (int i = 0; i < _effectFilters.Length; i++)
                {
                    _effectFilters[i].cutoffFrequency = outsideCutoff;
                    if (changed) _effectFilters[i].enabled = enable;
                }

                float highPass = Mathf.Lerp(10f, RadioHighPassHz, radio);
                float lowPass = Mathf.Lerp(DefaultLowPassHz, RadioLowPassHz, radio);
                for (int i = 0; i < _musicDecks.Length; i++)
                {
                    ref var deck = ref _musicDecks[i];
                    deck.HighPass.cutoffFrequency = highPass;
                    deck.LowPass.cutoffFrequency = lowPass;
                    deck.Distortion.distortionLevel = .08f * radio;
                    if (!changed) continue;
                    deck.HighPass.enabled = enable;
                    deck.LowPass.enabled = enable;
                    deck.Distortion.enabled = enable;
                }
            }

            float wet = _listeningMix.ReverbWetGain;
            if (previous.ReverbWetGain != wet || previous.ReverbDecaySeconds != _listeningMix.ReverbDecaySeconds)
            {
                _cityReverb.decayTime = _listeningMix.ReverbDecaySeconds;
                _cityReverb.room = wet > 0f ? Mathf.Max(-10000f, 2000f * Mathf.Log10(wet)) : -10000f;
                if ((previous.ReverbWetGain > 0f) != (wet > 0f)) _cityReverb.enabled = wet > 0f;
            }
        }

        private void UpdateEffectVolumes()
        {
            float effectGain = Gain(AudioVolume.Effects);
            _ui.volume = effectGain * .65f;
            if (_stinger.isPlaying) _stinger.volume = effectGain * .65f;
            effectGain *= _listeningMix.EffectsGain;
            for (int i = 0; i < _sfx.Length; i++)
            {
                if (!_sfx[i].isPlaying) continue;
                _sfx[i].volume = effectGain * _effectLevels[i];
                _sfx[i].panStereo = _effectPans[i] * _listeningMix.StereoWidth;
            }
        }

        private void UpdateAmbience(float dt, float duckGain)
        {
            Array.Clear(_wanted, 0, _wanted.Length);
            for (int slot = 0; _listeningMix.AmbienceGain > 0f && slot < _ambience.Length; slot++)
            {
                int best = -1;
                float peak = .01f;
                for (int i = 0; i < _gains.Length; i++)
                {
                    if (_wanted[i] || _ambientClips[i] == null || _gains[i] <= peak) continue;
                    best = i;
                    peak = _gains[i];
                }
                if (best >= 0) _wanted[best] = true;
            }

            float blend = 1f - Mathf.Exp(-dt * 3f / 1.5f);
            float ambienceGain = Gain(AudioVolume.Ambience) * duckGain * .55f * _listeningMix.AmbienceGain;
            for (int i = 0; i < _ambience.Length; i++)
            {
                _ambienceFilters[i].cutoffFrequency = _listeningMix.LowPassHz;

                int layer = _layer[i];
                if (layer < 0) continue;
                float target = _wanted[layer] ? _gains[layer] : 0f;
                _levels[i] = Mathf.Lerp(_levels[i], target, blend);
                _ambience[i].volume = _levels[i] * ambienceGain;
                if (target <= 0f && _levels[i] < .015f)
                {
                    _ambience[i].Stop();
                    _layer[i] = -1;
                    _levels[i] = 0f;
                }
                else _wanted[layer] = false;
            }

            bool rainPlaying = Array.IndexOf(_layer, (int)AmbienceLayer.RainLight) >= 0 ||
                Array.IndexOf(_layer, (int)AmbienceLayer.RainHeavy) >= 0;
            for (int layer = 0; layer < _wanted.Length; layer++)
            {
                if (!_wanted[layer]) continue;
                bool rain = layer == (int)AmbienceLayer.RainLight || layer == (int)AmbienceLayer.RainHeavy;
                // Let the previous rain loop finish fading before switching clips.
                if (rain && rainPlaying) continue;
                int free = Array.IndexOf(_layer, -1);
                if (free < 0) break;
                _layer[free] = layer;
                _ambience[free].clip = _ambientClips[layer];
                _ambience[free].volume = 0f;
                _ambience[free].Play();
                rainPlaying |= rain;
            }
        }

        private void UpdateMusic(float dt, float hour, bool raining, bool morningMist, bool menu, float duckGain)
        {
            MusicMood requested = AudioAcoustics.SelectMusicMood(hour, raining, morningMist, menu);
            int poolIndex = AudioAcoustics.ResolveMusicPoolIndex(requested, _musicAvailable);
            MusicMood desiredMood = poolIndex >= 0 ? (MusicMood)poolIndex : requested;
            bool menuChanged = menu != _musicInMenu;
            _musicInMenu = menu;
            if (_moodInitialized && desiredMood == CurrentMusicMood)
            {
                _pendingMood = desiredMood;
                _moodHysteresisTimer = 0f;
            }
            else
            {
                if (desiredMood != _pendingMood)
                {
                    _pendingMood = desiredMood;
                    _moodHysteresisTimer = 0f;
                }
                _moodHysteresisTimer += dt;
                if (!_moodInitialized || menuChanged || _moodHysteresisTimer >= MoodHysteresisSeconds)
                {
                    _moodInitialized = true;
                    CurrentMusicMood = _pendingMood;
                    _moodHysteresisTimer = 0f;
                    bool hasTrack = _musicDecks[_activeMusicSlot].Source.clip != null;
                    if (_musicAllowed && (hasTrack || menuChanged))
                        StartNextTrackInMood(CurrentMusicMood, crossfade: hasTrack);
                }
            }

            if (!_musicAllowed)
            {
                for (int i = 0; i < _musicDecks.Length; i++)
                    if (_musicDecks[i].Source != null) _musicDecks[i].Source.volume = 0f;
                CurrentTrackIndex = 0;
                return;
            }

            float musicMaster = Gain(AudioVolume.Music) * duckGain * _listeningMix.MusicGain * _festivalCityMusicGain;
            for (int i = 0; i < _musicDecks.Length; i++)
                StepMusicDeck(i, dt, musicMaster);

            ref var active = ref _musicDecks[_activeMusicSlot];
            if (active.Source.clip != null && !active.FadingOut)
            {
                CurrentTrackIndex = active.TrackNumber;
                return;
            }

            CurrentTrackIndex = 0;
            if ((_musicGap -= dt) > 0f) return;
            StartNextTrackInMood(CurrentMusicMood, crossfade: false);
        }

        private void StepMusicDeck(int slot, float dt, float musicMaster)
        {
            ref var deck = ref _musicDecks[slot];
            var clip = deck.Source.clip;
            if (clip == null) return;

            var loadState = clip.loadState;
            if (!deck.Started)
            {
                if (deck.FadingOut)
                {
                    ClearDeck(ref deck);
                    return;
                }

                if (loadState == AudioDataLoadState.Unloaded)
                {
                    clip.LoadAudioData();
                    return;
                }

                if (loadState == AudioDataLoadState.Loading)
                    return;

                if (loadState == AudioDataLoadState.Failed)
                {
                    ClearDeck(ref deck);
                    if (slot == _activeMusicSlot)
                    {
                        CurrentTrackIndex = 0;
                        _musicGap = InitialMusicDelaySeconds;
                    }
                    return;
                }

                if (!deck.PlayRequested)
                {
                    deck.Source.volume = 0f;
                    deck.Source.Play();
                    deck.PlayRequested = true;
                }

                if (!deck.Source.isPlaying)
                    return;

                deck.Started = true;
            }

            if (!deck.Source.isPlaying)
            {
                bool wasActive = slot == _activeMusicSlot && !deck.FadingOut;
                ClearDeck(ref deck);
                if (wasActive)
                {
                    CurrentTrackIndex = 0;
                    _musicGap = MusicShuffleBag.NextBreathingGapSeconds(_random);
                }
                return;
            }

            deck.FadeIn = Mathf.Min(MusicCrossfadeSeconds, deck.FadeIn + dt);
            float fadeGain = deck.FadeIn / MusicCrossfadeSeconds;

            if (deck.FadingOut)
            {
                deck.FadeOut = Mathf.Max(0f, deck.FadeOut - dt);
                float outGain = deck.FadeOutDuration > 0f ? (deck.FadeOut / deck.FadeOutDuration) : 0f;
                fadeGain = Mathf.Min(fadeGain, outGain);
                if (deck.FadeOut <= 0f)
                {
                    ClearDeck(ref deck);
                    return;
                }
            }

            float remaining = Mathf.Max(0f, clip.length - deck.Source.time);
            float endFade = Mathf.Clamp01(remaining / MusicCrossfadeSeconds);
            fadeGain = Mathf.Min(fadeGain, endFade);
            deck.Source.volume = musicMaster * Mathf.Clamp01(fadeGain);
        }

        private void StartNextTrackInMood(MusicMood mood, bool crossfade)
        {
            int moodIdx = (int)mood;
            var pool = _musicPools[moodIdx];
            if (pool.Length == 0)
            {
                CurrentTrackIndex = 0;
                _musicGap = 20f;
                return;
            }

            var bag = _musicBags[moodIdx];
            int pick = bag.Next(_random);
            if (pick < 0 || pick >= pool.Length || pool[pick] == null)
            {
                CurrentTrackIndex = 0;
                _musicGap = 20f;
                return;
            }

            ref var current = ref _musicDecks[_activeMusicSlot];
            if (current.Source.clip != null)
            {
                if (crossfade && current.Started && current.Source.isPlaying)
                {
                    float currentLevel = Mathf.Clamp01(current.FadeIn / MusicCrossfadeSeconds);
                    current.FadingOut = true;
                    current.FadeOutDuration = MusicCrossfadeSeconds;
                    current.FadeOut = MusicCrossfadeSeconds * Mathf.Max(0.05f, currentLevel);
                }
                else
                {
                    ClearDeck(ref current);
                }
            }

            int nextSlot = crossfade ? (1 - _activeMusicSlot) : _activeMusicSlot;
            if (nextSlot != _activeMusicSlot && _musicDecks[nextSlot].Source.clip != null)
                ClearDeck(ref _musicDecks[nextSlot]);

            _activeMusicSlot = nextSlot;
            ref var incoming = ref _musicDecks[_activeMusicSlot];
            var clip = pool[pick];
            incoming.Source.clip = clip;
            incoming.Source.volume = 0f;
            incoming.Started = false;
            incoming.PlayRequested = false;
            incoming.FadingOut = false;
            incoming.FadeIn = 0f;
            incoming.FadeOut = 0f;
            incoming.FadeOutDuration = MusicCrossfadeSeconds;
            incoming.TrackNumber = pick + 1;
            incoming.Mood = (MusicMood)moodIdx;

            var loadState = clip.loadState;
            if (loadState == AudioDataLoadState.Unloaded)
            {
                clip.LoadAudioData();
            }
            else if (loadState == AudioDataLoadState.Loaded)
            {
                incoming.Source.Play();
                incoming.PlayRequested = true;
                if (incoming.Source.isPlaying)
                    incoming.Started = true;
            }

            CurrentTrackIndex = incoming.TrackNumber;
        }

        private static void ClearDeck(ref MusicDeck deck)
        {
            if (deck.Source != null)
            {
                deck.Source.Stop();
                deck.Source.clip = null;
                deck.Source.volume = 0f;
            }
            deck.Started = false;
            deck.PlayRequested = false;
            deck.FadingOut = false;
            deck.FadeIn = 0f;
            deck.FadeOut = 0f;
            deck.FadeOutDuration = MusicCrossfadeSeconds;
            deck.TrackNumber = 0;
        }

        private float Between(float lo, float hi) => lo + (float)_random.NextDouble() * (hi - lo);

        private static AudioClip CreateSurfLoop()
        {
            const int length = SampleRate * 4;
            var samples = new float[length];
            uint state = 13579u;
            float smooth = 0f;
            for (int i = 0; i < length; i++)
            {
                state ^= state << 13;
                state ^= state >> 17;
                state ^= state << 5;
                float white = ((state & 65535u) / 32768f) - 1f;
                smooth = smooth * 0.96f + white * 0.04f;
                float wave = 0.55f + 0.45f * Mathf.Sin(i * (Mathf.PI * 2f / length) * 2f);
                samples[i] = smooth * wave * 0.7f;
            }
            var clip = AudioClip.Create("XCitySurf", length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static AudioClip CreateRainLoop()
        {
            int length = SampleRate * 3;
            var samples = new float[length];
            uint state = 3891u;
            float low = 0f, bed = 0f, taps = 0f;
            for (int i = 0; i < length; i++)
            {
                state ^= state << 13;
                state ^= state >> 17;
                state ^= state << 5;
                float noise = (state & 65535u) / 32768f - 1f;
                low += (noise - low) * 0.4f;
                bed += (noise - bed) * 0.08f;
                if ((state >> 20) > 4087) taps = 0.55f;
                taps *= 0.973f;
                float fade = Mathf.Min(1f, Mathf.Min(i, length - 1 - i) / 220f);
                samples[i] = (low * .48f + bed * .45f + (noise - low) * taps) * fade;
            }
            var clip = AudioClip.Create("XCityRain", length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static AudioClip CreateTone(float fStart, float fEnd, float duration, float gain)
        {
            int length = Mathf.Max(256, Mathf.RoundToInt(SampleRate * duration));
            var samples = new float[length];
            float phase = 0f;
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)length;
                float freq = Mathf.Lerp(fStart, fEnd, t);
                phase += freq * Mathf.PI * 2f / SampleRate;
                float env = Mathf.Sin(t * Mathf.PI) * (1f - t * 0.4f);
                samples[i] = Mathf.Sin(phase) * env * gain;
            }
            var clip = AudioClip.Create("XCityTone", length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static AudioClip CreateNoiseBurst(float duration, float gain)
        {
            int length = Mathf.Max(256, Mathf.RoundToInt(SampleRate * duration));
            var samples = new float[length];
            uint state = 24680u;
            float lp = 0f;
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)length;
                state ^= state << 13;
                state ^= state >> 17;
                state ^= state << 5;
                float white = ((state & 65535u) / 32768f) - 1f;
                lp = lp * 0.82f + white * 0.18f;
                samples[i] = lp * (1f - t) * gain;
            }
            var clip = AudioClip.Create("XCityImpact", length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static AudioClip CreateRadioStatic()
        {
            const int length = SampleRate * 3 / 10;
            var samples = new float[length];
            uint state = 57349u;
            float low = 0f, bass = 0f;
            for (int i = 0; i < length; i++)
            {
                state ^= state << 13;
                state ^= state >> 17;
                state ^= state << 5;
                float white = (state & 65535u) / 32768f - 1f;
                low += (white - low) * .6f;
                bass += (low - bass) * .075f;
                float envelope = Mathf.Min(1f, Mathf.Min(i, length - 1 - i) / 300f);
                samples[i] = (low - bass) * envelope * .55f;
            }
            var clip = AudioClip.Create("XCityRadioStatic", length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static AudioClip CreateAlertChime()
        {
            const float duration = 0.34f;
            int length = Mathf.RoundToInt(SampleRate * duration);
            var samples = new float[length];
            float phase = 0f;
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)length;
                float freq = (t < 0.5f) ? 660f : 880f;
                phase += freq * Mathf.PI * 2f / SampleRate;
                float sub = Mathf.Repeat(t * 2f, 1f);
                float env = Mathf.Sin(sub * Mathf.PI) * (1f - sub * 0.35f);
                samples[i] = Mathf.Sin(phase) * env * 0.28f;
            }
            var clip = AudioClip.Create("XCityAlert", length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        public void Dispose()
        {
            SetFestivalWorld(null);
            for (int i = 0; i < _generated.Length; i++)
                if (_generated[i] != null) UnityEngine.Object.Destroy(_generated[i]);
            if (_cityReverb != null) UnityEngine.Object.Destroy(_cityReverb);
            if (_go != null) UnityEngine.Object.Destroy(_go);
        }
    }
}
