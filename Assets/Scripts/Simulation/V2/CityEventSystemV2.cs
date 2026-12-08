using System;

namespace XCity.V2
{
    public enum CityEventKind : byte
    {
        None = 0,
        Heatwave = 1,
        Storm = 2,
        Festival = 3
    }

    [Serializable]
    public struct SavedCityEvent
    {
        public int ActiveEvent;
        public int RemainingTicks;
        public int CooldownTicks;
        public uint RngState;
    }

    /// <summary>
    /// Short-term periodic city events (Heatwave, Storm, Festival) with deterministic
    /// duration, cooldown, and 0-alloc per-tick stepping.
    /// </summary>
    public sealed class CityEventSystemV2
    {
        public const int DefaultHeatwaveDuration = 36;
        public const int DefaultStormDuration = 30;
        public const int DefaultFestivalDuration = 40;
        public const int MinAutoPopulation = 150;
        public const int InitialAutoCooldown = 160;
        public const int AutoCooldownMin = 120;
        public const int AutoCooldownSpan = 80;

        private uint _rngState;

        public CityEventSystemV2(uint seed = 1337u)
        {
            _rngState = (seed ^ 0x5EED1234u);
            if (_rngState == 0u) _rngState = 0x5EED1234u;
        }

        public CityEventKind ActiveEvent { get; private set; }
        public int RemainingTicks { get; private set; }
        public int CooldownTicks { get; private set; } = InitialAutoCooldown;
        public bool AutoEventsEnabled { get; set; } = true;

        public CityEventKind PendingStartedEvent { get; private set; }
        public CityEventKind PendingEndedEvent { get; private set; }

        public float PowerDemandMultiplier => ActiveEvent == CityEventKind.Heatwave ? 1.25f : 1f;
        public float WaterDemandMultiplier => ActiveEvent == CityEventKind.Heatwave ? 1.25f : 1f;
        public float TrafficCapacityMultiplier => ActiveEvent == CityEventKind.Storm ? 0.78f : 1f;
        public float CommercialRevenueMultiplier => ActiveEvent == CityEventKind.Festival ? 1.20f : 1f;
        public float PedestrianMultiplier => ActiveEvent == CityEventKind.Festival ? 1.25f : 1f;

        public void TriggerEvent(CityEventKind kind, int durationTicks)
        {
            if (kind == CityEventKind.None || durationTicks <= 0)
            {
                if (ActiveEvent != CityEventKind.None)
                    PendingEndedEvent = ActiveEvent;
                ActiveEvent = CityEventKind.None;
                RemainingTicks = 0;
                return;
            }

            ActiveEvent = kind;
            RemainingTicks = durationTicks;
            PendingStartedEvent = kind;
            PendingEndedEvent = CityEventKind.None;
        }

        public bool TryConsumeNotification(out CityEventKind started, out CityEventKind ended)
        {
            started = PendingStartedEvent;
            ended = PendingEndedEvent;
            if (started == CityEventKind.None && ended == CityEventKind.None) return false;
            PendingStartedEvent = CityEventKind.None;
            PendingEndedEvent = CityEventKind.None;
            return true;
        }

        public void Reset()
        {
            ActiveEvent = CityEventKind.None;
            RemainingTicks = 0;
            CooldownTicks = InitialAutoCooldown;
            PendingStartedEvent = CityEventKind.None;
            PendingEndedEvent = CityEventKind.None;
        }

        public SavedCityEvent Capture() => new SavedCityEvent
        {
            ActiveEvent = (int)ActiveEvent,
            RemainingTicks = RemainingTicks,
            CooldownTicks = CooldownTicks,
            RngState = _rngState
        };

        public void Restore(SavedCityEvent saved)
        {
            if (saved.RngState == 0u && saved.ActiveEvent == 0 && saved.RemainingTicks == 0 && saved.CooldownTicks == 0)
            {
                Reset();
                return;
            }
            ActiveEvent = saved.ActiveEvent >= 0 && saved.ActiveEvent <= (int)CityEventKind.Festival
                ? (CityEventKind)saved.ActiveEvent : CityEventKind.None;
            RemainingTicks = ActiveEvent == CityEventKind.None ? 0 : Math.Max(0, saved.RemainingTicks);
            CooldownTicks = Math.Max(0, saved.CooldownTicks);
            _rngState = saved.RngState != 0u ? saved.RngState : 0x5EED1234u;
            PendingStartedEvent = CityEventKind.None;
            PendingEndedEvent = CityEventKind.None;
        }

        public void Step(long tickCount, int population)
        {
            if (ActiveEvent != CityEventKind.None)
            {
                RemainingTicks--;
                if (RemainingTicks <= 0)
                {
                    PendingEndedEvent = ActiveEvent;
                    ActiveEvent = CityEventKind.None;
                    RemainingTicks = 0;
                    CooldownTicks = AutoCooldownMin + (int)(NextUInt() % AutoCooldownSpan);
                }
                return;
            }

            if (!AutoEventsEnabled || population < MinAutoPopulation || tickCount < InitialAutoCooldown)
                return;

            if (CooldownTicks > 0)
            {
                CooldownTicks--;
                return;
            }

            uint roll = NextUInt() % 3u;
            CityEventKind next = roll == 0u ? CityEventKind.Heatwave
                : roll == 1u ? CityEventKind.Storm : CityEventKind.Festival;
            int duration = next switch
            {
                CityEventKind.Heatwave => DefaultHeatwaveDuration,
                CityEventKind.Storm => DefaultStormDuration,
                _ => DefaultFestivalDuration
            };
            TriggerEvent(next, duration);
        }

        private uint NextUInt()
        {
            _rngState ^= _rngState << 13;
            _rngState ^= _rngState >> 17;
            _rngState ^= _rngState << 5;
            return _rngState;
        }
    }
}
