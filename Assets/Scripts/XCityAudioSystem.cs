using System;
using UnityEngine;

namespace XCity
{
    internal enum AudioVolume { Master, Effects, Ambience, Music }
    internal enum CitySound { Brake, Door, Metro, Ambulance, Fire, Police, Dog, Horn1, Horn2, Horn3, Thunder1, Thunder2 }

    internal sealed class XCityAudioSystem : IDisposable
    {
        private const int SampleRate = 22050;
        private const int AmbientVoices = 6;
        private static readonly string[] VolumeKeys = { "master", "effects", "ambience", "music" };
        private static readonly string[] AmbienceNames = {
            "traffic_light", "traffic_busy", "city_day", "birds_morning", "crickets_night", "wind_high",
            "river", "sea_waves", "rain_light", "rain_heavy", "construction"
        };
        private static readonly string[] SoundNames = {
            "bus_brake", "bus_door", "metro_pass", "siren_ambulance", "siren_fire", "siren_police",
            "dog_bark", "horn_1", "horn_2", "horn_3", "thunder_1", "thunder_2"
        };
        private enum UiCue { Click, Open, Close, Build, Road, Bulldoze, Undo, Terrain, Money, Alert, Milestone }

        private readonly GameObject _go;
        private readonly AudioSource _ui, _music;
        private readonly AudioSource[] _ambience = new AudioSource[AmbientVoices];
        private readonly AudioSource[] _sfx = new AudioSource[4];
        private readonly float[] _effectLevels = new float[4];
        private readonly int[] _layer = { -1, -1, -1, -1, -1, -1 };
        private readonly float[] _levels = new float[AmbientVoices];
        private readonly bool[] _wanted = new bool[(int)AmbienceLayer.Count];
        private readonly float[] _gains = new float[(int)AmbienceLayer.Count];
        private readonly float[] _volumes = { 1f, .75f, .70f, .45f };
        private readonly AudioClip[] _ambientClips, _effectClips, _uiClips, _tracks;
        private readonly AudioClip[] _generated = new AudioClip[6];
        private readonly System.Random _random = new System.Random();
        private float _musicGap, _fadeOut = -1f, _fadeIn, _hornTimer, _dogTimer, _thunderTimer, _metroTimer;
        private int _dayTrack, _nightTrack;
        private bool _currentNight;

        public bool Muted { get; private set; }
        internal bool Enabled => _go != null;

        public XCityAudioSystem(Transform parent, bool batchPreview)
        {
            if (batchPreview || Application.isBatchMode) return;
            _go = new GameObject("CityAudio");
            _go.transform.SetParent(parent, false);
            for (int i = 0; i < _volumes.Length; i++)
                _volumes[i] = Mathf.Clamp01(PlayerPrefs.GetFloat("xcity.audio." + VolumeKeys[i], _volumes[i]));
            Muted = PlayerPrefs.GetInt("xcity.audio.muted", 0) != 0;

            _ui = CreateSource("UI");
            _music = CreateSource("Music");
            for (int i = 0; i < _ambience.Length; i++) _ambience[i] = CreateSource("Ambience", loop: true);
            for (int i = 0; i < _sfx.Length; i++) _sfx[i] = CreateSource("Street effect");

            _ambientClips = LoadClips("ambience", "amb_", AmbienceNames);
            int lightRain = (int)AmbienceLayer.RainLight;
            int heavyRain = (int)AmbienceLayer.RainHeavy;
            _ambientClips[lightRain] ??= _ambientClips[heavyRain] ?? (_generated[5] = CreateRainLoop());
            _ambientClips[heavyRain] ??= _ambientClips[lightRain];
            _effectClips = LoadClips("sfx", "sfx_", SoundNames);
            _uiClips = LoadClips("ui", "ui_", new[] {
                "click", "open", "close", "build", "road", "bulldoze", "undo", "terrain", "money", "alert", "milestone"
            });
            _tracks = LoadClips("music", "music_", new[] { "day_1", "day_2", "day_3", "night_1", "night_2" });
            int sea = (int)AmbienceLayer.Sea;
            if (_ambientClips[sea] == null) _ambientClips[sea] = _generated[0] = CreateSurfLoop();
            if (_uiClips[(int)UiCue.Build] == null) _uiClips[(int)UiCue.Build] = _generated[1] = CreateTone(540f, 760f, .11f, .32f);
            if (_uiClips[(int)UiCue.Bulldoze] == null) _uiClips[(int)UiCue.Bulldoze] = _generated[2] = CreateNoiseBurst(.14f, .38f);
            if (_uiClips[(int)UiCue.Undo] == null) _uiClips[(int)UiCue.Undo] = _generated[3] = CreateTone(620f, 410f, .12f, .28f);
            if (_uiClips[(int)UiCue.Alert] == null) _uiClips[(int)UiCue.Alert] = _generated[4] = CreateAlertChime();
            _hornTimer = Between(30, 90);
            _dogTimer = Between(100, 220);
            _thunderTimer = Between(18, 55);
            _metroTimer = Between(12, 30);
            ApplyMute();
        }

        private AudioSource CreateSource(string label, bool loop = false)
        {
            var node = new GameObject(label);
            node.transform.SetParent(_go.transform, false);
            var source = node.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.volume = 0;
            return source;
        }

        private static AudioClip[] LoadClips(string folder, string prefix, string[] names)
        {
            var clips = new AudioClip[names.Length];
            for (int i = 0; i < names.Length; i++)
                clips[i] = Resources.Load<AudioClip>("Audio/" + folder + "/" + prefix + names[i]);
            return clips;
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
            _ui.mute = _music.mute = Muted;
            foreach (var source in _ambience) source.mute = Muted;
            foreach (var source in _sfx) source.mute = Muted;
        }

        private float Gain(AudioVolume channel) => Volume(AudioVolume.Master) * Volume(channel);
        public void PlayBuild() => PlayUi(UiCue.Build);
        public void PlayRoad() => PlayUi(UiCue.Road, UiCue.Build);
        public void PlayBridge() => PlayRoad();
        public void PlayBulldoze() => PlayUi(UiCue.Bulldoze);
        public void PlayUndo() => PlayUi(UiCue.Undo);
        public void PlayAlert() => PlayUi(UiCue.Alert);
        public void PlayClick() => PlayUi(UiCue.Click);
        public void PlayPanel(bool open) => PlayUi(open ? UiCue.Open : UiCue.Close);
        public void PlayTerrain() => PlayUi(UiCue.Terrain, UiCue.Build);
        public void PlayMoney() => PlayUi(UiCue.Money);
        public void PlayMilestone() => PlayUi(UiCue.Milestone);

        private void PlayUi(UiCue cue, UiCue? fallback = null)
        {
            if (!Enabled || Muted) return;
            var clip = _uiClips[(int)cue];
            if (clip == null && fallback.HasValue) clip = _uiClips[(int)fallback.Value];
            if (clip == null) return;
            _ui.volume = Gain(AudioVolume.Effects) * .65f;
            _ui.PlayOneShot(clip);
        }

        internal void PlayStreet(CitySound sound, float level, float pan)
        {
            if (!Enabled || Muted || level <= .01f) return;
            var clip = _effectClips[(int)sound];
            if (clip == null) return;
            for (int i = 0; i < _sfx.Length; i++)
            {
                var source = _sfx[i];
                if (source.isPlaying) continue;
                _effectLevels[i] = Mathf.Clamp01(level) * .65f;
                source.clip = clip;
                source.volume = Gain(AudioVolume.Effects) * _effectLevels[i];
                source.pitch = Between(.95f, 1.05f);
                source.panStereo = Mathf.Clamp(pan, -1f, 1f);
                source.Play();
                break;
            }
        }

        internal void Update(float dt, in V2.AudioSourcesV2 sources, float hour, float height,
            float rain, bool metroNearby, float trafficPan)
        {
            var sample = sources.ForMix(hour, height, rain);
            Update(dt, sample, metroNearby, trafficPan);
        }

        internal void Update(float dt, in AmbienceSample sample, bool metroNearby, float trafficPan)
        {
            if (!Enabled) return;
            CityAmbienceMix.Evaluate(sample, _gains);
            UpdateAmbience(dt);
            UpdateMusic(dt, sample.Hour);
            _ui.volume = Gain(AudioVolume.Effects) * .65f;
            for (int i = 0; i < _sfx.Length; i++)
                if (_sfx[i].isPlaying) _sfx[i].volume = Gain(AudioVolume.Effects) * _effectLevels[i];
            if (!sample.Active || sample.Height > 145f) return;
            if ((_hornTimer -= dt) <= 0)
            {
                if (sample.Traffic > 0) PlayStreet(CitySound.Horn1 + _random.Next(3), .48f, trafficPan);
                _hornTimer = Between(30, 90);
            }
            if ((_dogTimer -= dt) <= 0)
            {
                if (sample.Residential > .2f) PlayStreet(CitySound.Dog, .30f, Between(-.5f, .5f));
                _dogTimer = Between(100, 220);
            }
            if (metroNearby && (_metroTimer -= dt) <= 0)
            {
                PlayStreet(CitySound.Metro, .36f, 0f);
                _metroTimer = Between(14, 36);
            }
            if (sample.Rain >= .7f && (_thunderTimer -= dt) <= 0)
            {
                PlayStreet(CitySound.Thunder1 + _random.Next(2), .55f, Between(-.4f, .4f));
                _thunderTimer = Between(18, 55);
            }
        }

        private void UpdateAmbience(float dt)
        {
            Array.Clear(_wanted, 0, _wanted.Length);
            for (int slot = 0; slot < _ambience.Length; slot++)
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
            for (int i = 0; i < _ambience.Length; i++)
            {
                int layer = _layer[i];
                if (layer < 0) continue;
                float target = _wanted[layer] ? _gains[layer] : 0f;
                _levels[i] = Mathf.Lerp(_levels[i], target, blend);
                _ambience[i].volume = _levels[i] * Gain(AudioVolume.Ambience) * .55f;
                if (target <= 0 && _levels[i] < .015f)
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

        private void UpdateMusic(float dt, float hour)
        {
            bool night = hour < 6f || hour >= 19f;
            // A clip can vanish under a playing source (Android audio focus); treat that as stopped.
            if (_music.isPlaying && _music.clip != null)
            {
                if (_currentNight != night && _fadeOut < 0) _fadeOut = 4f;
                if (_fadeOut >= 0) _fadeOut = Mathf.Max(0f, _fadeOut - dt);
                _fadeIn = Mathf.Min(4f, _fadeIn + dt);
                float end = Mathf.Min(_fadeOut < 0 ? 4f : _fadeOut, _music.clip.length - _music.time);
                _music.volume = Gain(AudioVolume.Music) * Mathf.Clamp01(Mathf.Min(_fadeIn, end) / 4f);
                if (_fadeOut != 0f) return;
                _music.Stop();
            }
            if (_music.clip != null)
            {
                _music.clip = null;
                _musicGap = Between(20, 60);
            }
            if ((_musicGap -= dt) > 0) return;
            int count = night ? 2 : 3;
            ref int cursor = ref (night ? ref _nightTrack : ref _dayTrack);
            for (int i = 0; i < count; i++)
            {
                var next = _tracks[(night ? 3 : 0) + cursor];
                cursor = (cursor + 1) % count;
                if (next == null) continue;
                _music.clip = next;
                _music.volume = 0f;
                _music.Play();
                _currentNight = night;
                _fadeIn = 0f;
                _fadeOut = -1f;
                return;
            }
            _musicGap = 20f;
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
            foreach (var clip in _generated)
                if (clip != null) UnityEngine.Object.Destroy(clip);
            if (_go != null) UnityEngine.Object.Destroy(_go);
        }
    }
}
