using System;
using UnityEngine;
using XCity.V2;
using EntityId = XCity.V2.EntityId;

namespace XCity
{
    internal sealed partial class XCityAudioSystem
    {
        // One foreground source per family. The area mix carries the rest of the traffic.
        private enum Detail { Light, Heavy, Rail, Siren, Fire, School, Utility, Construction, Count }

        private struct Voice
        {
            internal AudioSource Source;
            internal AudioLowPassFilter Filter;
            internal AudioClip Clip;
            internal AudioVolume Channel;
            internal Vector3 Point;
            internal float Distance, Level, Pitch, Cutoff;
        }

        private readonly Voice[] _scene = new Voice[(int)Detail.Count];
        private readonly float[] _nextCue = new float[SoundNames.Length];
        private CityWorldV2 _sceneWorld;
        private Transform _listener;
        private float _sceneDelay, _lastMotorSpeed, _doorDelay;
        private Vec3 _doorPosition;
        private bool _suspended = true;

        private void InitializeSceneVoices(Transform listener)
        {
            _listener = listener;
            for (int i = 0; i < _scene.Length; i++)
            {
                ref var v = ref _scene[i];
                v.Source = CreateSource(((Detail)i).ToString(), true);
                v.Source.spatialBlend = 1f;
                v.Source.rolloffMode = AudioRolloffMode.Linear;
                v.Source.maxDistance = AudioSamplerV2.AnchorRadius;
                v.Source.minDistance = 5f;
                // Camera jumps and 3x simulation don't change the physical radial speed.
                v.Source.dopplerLevel = 0f;
                v.Filter = v.Source.gameObject.AddComponent<AudioLowPassFilter>();
                v.Filter.lowpassResonanceQ = 1f;
            }
        }

        private void BindScene(CityWorldV2 world)
        {
            if (!Enabled || _sceneWorld == world) return;
            if (_sceneWorld != null) _sceneWorld.SoundEvent -= OnSound;
            _sceneWorld = world;
            if (world != null) world.SoundEvent += OnSound;
            Array.Clear(_nextCue, 0, _nextCue.Length);
            StopScene();
            for (int i = 0; i < _ambience.Length; i++)
            {
                _ambience[i].Stop();
                _layer[i] = -1;
                _levels[i] = 0;
            }
            foreach (var source in _localLoops) if (source != null) source.Stop();
        }

        private void StopScene()
        {
            _suspended = true;
            _sceneDelay = _doorDelay = _lastMotorSpeed = 0;
            _pendingThunderTimer = -1;
            foreach (var source in _sfx) source.Stop();
            foreach (var v in _scene) v.Source.Stop();
        }

        private bool Obstructed(Vector3 point)
        {
            var start = _listener.position;
            var delta = point - start;
            float distance = delta.magnitude;
            if (distance <= 4f) return false;
            var dir = delta / distance;
            return _sceneWorld.City.Buildings.FindAlongRay(new Vec3(start.x, start.y, start.z),
                new Vec3(dir.x, dir.y, dir.z), distance - 2f, out var wall) &&
                !wall.Footprint.ContainsPoint(new Vec2(point.x, point.z));
        }

        private void OnSound(CitySound sound, Vec3 position)
        {
            float now = Time.unscaledTime;
            if (_suspended || Muted || now < _nextCue[(int)sound]) return;
            var point = RoadRibbonRenderer.Vector(position) + Vector3.up;
            var delta = point - _listener.position;
            float range = EffectRangeMeters;
            float distance = delta.magnitude;
            if (distance >= range) return;
            float level = .64f * (Obstructed(point) ? .38f : 1f);
            PlayStreet(sound, level, 0f, .04f, point);
            _nextCue[(int)sound] = now + (sound == CitySound.RailHorn || sound == CitySound.ShipHorn ? 7f : 1.6f);
            if (sound == CitySound.Brake)
            {
                _doorPosition = position;
                _doorDelay = .48f;
            }
        }

        internal void OfferSiren(CitySound sound, Vector3 point, float radial) =>
            Offer(Detail.Siren, _effectClips[(int)sound], point, .42f, 1f, radial, AudioVolume.Alerts);

        internal void OfferRail(Vector3 point, float speed, float radial)
        {
            if (speed > .1f)
                Offer(Detail.Rail, _effectClips[(int)CitySound.WheelRail], point,
                    Mathf.Min(.48f, speed * .05f), Mathf.Clamp(.56f + speed * .035f, .62f, 1.55f), radial, AudioVolume.Traffic);
        }

        internal void OfferMotor(in VehicleAgent agent, Vector3 point, float radial)
        {
            bool heavy = agent.Role is VehicleRole.Bus or VehicleRole.Garbage or VehicleRole.Freight ||
                agent.Role == VehicleRole.OutsideTraffic && agent.VisualVariant == VehicleScaleCatalog.OutsideCoachVariant;
            bool scooter = agent.Role == VehicleRole.Car && VehicleScaleCatalog.IsResidentScooterVariant(agent.VisualVariant);
            var loop = heavy ? LocalLoop.Bus : agent.Speed < 1f ? LocalLoop.EngineIdle : LocalLoop.EngineDrive;
            var source = _localLoops[(int)loop];
            if (source == null) return;
            float speed = Mathf.Clamp01(agent.Speed / 18f);
            Offer(heavy ? Detail.Heavy : Detail.Light, source.clip, point, .18f + .21f * speed,
                (scooter ? 1.13f : .78f) + .52f * speed, radial, AudioVolume.Traffic);
        }

        private void Offer(Detail kind, AudioClip clip, Vector3 point, float level, float pitch, float radial, AudioVolume channel)
        {
            ref var v = ref _scene[(int)kind];
            float distance = Vector3.Distance(point, _listener.position);
            if (clip == null || distance >= v.Distance || distance >= EffectRangeMeters) return;
            v.Clip = clip;
            v.Distance = distance;
            v.Point = point + Vector3.up;
            v.Level = level / (1f + distance * .017f);
            v.Pitch = pitch * (343f / (343f + Mathf.Clamp(radial, -32f, 32f)));
            v.Channel = channel;
        }

        internal void UpdateScene(CityWorldV2 world, Transform camera, EntityId followed, in AudioSpatialAnchors anchors,
            float hour, bool paused, float dt)
        {
            if (paused || Muted)
            {
                if (!_suspended) StopScene();
                return;
            }
            _suspended = false;
            if (_doorDelay > 0f && (_doorDelay -= dt) <= 0f) OnSound(CitySound.Door, _doorPosition);
            if ((_sceneDelay -= dt) <= 0f)
            {
                _sceneDelay = .1f;
                for (int i = 0; i < _scene.Length; i++)
                {
                    _scene[i].Distance = float.MaxValue;
                    _scene[i].Level = 0;
                }
                if (_listeningMode != ListeningMode.Overview)
                {
                    world.SampleMovingSounds(this, camera.position, followed);
                    if (anchors.HasFire) Offer(Detail.Fire, _effectClips[(int)CitySound.FireCrackle],
                        RoadRibbonRenderer.Vector(anchors.Fire), .39f, 1f, 0, AudioVolume.Alerts);
                    if (anchors.HasSchool && hour >= 7 && hour < 17) Offer(Detail.School, _effectClips[(int)CitySound.SchoolYard],
                        RoadRibbonRenderer.Vector(anchors.School), .19f, 1f, 0, AudioVolume.Ambience);
                    if (anchors.HasUtility) Offer(Detail.Utility, _ambientClips[(int)AmbienceLayer.IndustrialHum],
                        RoadRibbonRenderer.Vector(anchors.Utility), .24f, .81f, 0, AudioVolume.Works);
                    if (anchors.HasConstruction) Offer(Detail.Construction, _ambientClips[(int)AmbienceLayer.Construction],
                        RoadRibbonRenderer.Vector(anchors.Construction), .43f, 1f, 0, AudioVolume.Works);
                }
                for (int i = 0; i < _scene.Length; i++)
                {
                    ref var v = ref _scene[i];
                    if (v.Level <= 0) continue;
                    bool blocked = Obstructed(v.Point);
                    if (blocked) v.Level *= .38f;
                    v.Cutoff = blocked ? 1350f : Mathf.Lerp(15500f, 3050f, v.Distance / AudioSamplerV2.AnchorRadius);
                }
            }
            for (int i = 0; i < _scene.Length; i++)
            {
                ref var v = ref _scene[i];
                var src = v.Source;
                float gain = v.Level * Gain(v.Channel) * _listeningMix.EffectsGain;
                if (src.isPlaying && src.clip != v.Clip) gain = 0f;
                if (!src.isPlaying)
                {
                    if (gain <= 0f) continue;
                    src.clip = v.Clip;
                    src.transform.position = v.Point;
                    src.volume = 0;
                    src.pitch = v.Pitch;
                    src.time = Between(0, src.clip.length * .85f);
                    src.Play();
                }
                float blend = 1f - Mathf.Exp(-dt * 12f);
                src.transform.position = Vector3.Lerp(src.transform.position, v.Point, blend);
                src.pitch = Mathf.Lerp(src.pitch, v.Pitch, blend);
                v.Filter.cutoffFrequency = Mathf.Lerp(v.Filter.cutoffFrequency, Mathf.Min(_listeningMix.LowPassHz, v.Cutoff), blend);
                src.volume = Mathf.MoveTowards(src.volume, gain, dt * 1.9f);
                if (src.volume <= 0 && gain <= 0) src.Stop();
            }
        }
    }
}
