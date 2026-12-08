using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public enum AircraftPhase : byte
    {
        ParkedAtGate = 0,
        TaxiToRunway = 1,
        TakeoffRoll = 2,
        ClimbOut = 3,
        Approach = 4,
        LandingRoll = 5,
        TaxiToGate = 6
    }

    public struct AircraftAgentV2
    {
        public EntityId AirportId;
        public byte SlotIndex;
        public byte LiveryIndex;
        public AircraftPhase Phase;
        public float PhaseTime;
        public float PhaseDuration;
        public Vec3 Position;
        public float YawRadians;
        public float PitchRadians;
        public float RollRadians;
        public float Speed;
        public bool Active;
        public bool LightsOn;
    }

    /// <summary>
    /// Unity-free, deterministic, zero-allocation commercial aircraft simulation for RegionalAirport hubs.
    /// Each active airport cycles up to two staggered commercial jets through boarding, taxiing,
    /// takeoff roll, climb to sky edge, approach, landing roll, and taxi back to the terminal apron.
    /// </summary>
    public sealed class AircraftSimulationV2
    {
        public const int SlotsPerAirport = 2;
        public const int MaxAirports = 8;
        public const int MaxAircraft = MaxAirports * SlotsPerAirport;

        // Shared local-space airport layout (144m x 72m footprint, +Z terminal/road frontage, -Z runway).
        public const float RunwayCenterZ = -18f;
        public const float RunwayWestX = -56f;
        public const float RunwayEastX = 52f;
        public const float TakeoffLiftOffX = 48f;
        public const float TaxiwayZ = -4f;
        public const float GateZ = 8f;
        public const float GateLeftX = -22f;
        public const float GateRightX = 22f;
        public const float GroundClearanceY = 0.14f;
        public const float SkyEdgeDistance = 680f;
        public const float SkyCruiseAltitude = 210f;

        private const float ParkedDuration = 10f;
        private const float TaxiOutDuration = 10f;
        private const float TakeoffRollDuration = 7f;
        private const float ClimbOutDuration = 14f;
        private const float ApproachDuration = 14f;
        private const float LandingRollDuration = 7f;
        private const float TaxiInDuration = 10f;

        private readonly BuildingManagerV2 _buildings;
        private readonly AircraftAgentV2[] _agents = new AircraftAgentV2[MaxAircraft];
        private readonly EntityId[] _airportIds = new EntityId[MaxAirports];
        private readonly List<EntityId> _scratchIds = new List<EntityId>(64);
        private int _airportCount;
        private int _activeCount;
        private int _buildingVersion = -1;

        public int ActiveCount => _activeCount;
        public int AirportCount => _airportCount;
        public int CompletedFlights { get; private set; }
        public float SimulationTime { get; private set; }

        public AircraftSimulationV2(BuildingManagerV2 buildings)
        {
            _buildings = buildings ?? throw new ArgumentNullException(nameof(buildings));
        }

        public AircraftAgentV2 GetAgent(int index) =>
            (uint)index < (uint)_activeCount ? _agents[index] : default;

        public bool TryGetAgent(int index, out AircraftAgentV2 agent)
        {
            if ((uint)index < (uint)_activeCount)
            {
                agent = _agents[index];
                return true;
            }
            agent = default;
            return false;
        }

        public void Tick(float dt)
        {
            if (_buildings.Version != _buildingVersion)
                SyncAirports();

            if (dt <= 0f || _activeCount == 0) return;
            SimulationTime += dt;

            for (int i = 0; i < _activeCount; i++)
            {
                ref var a = ref _agents[i];
                if (!a.Active) continue;
                if (!_buildings.TryGet(a.AirportId, out var airport) || !BuildingRules.IsAirport(airport.Model))
                {
                    a.Active = false;
                    continue;
                }

                bool operational = airport.NetworkId != 0 || airport.Access.IsValid;
                if (!operational)
                {
                    // Keep aircraft parked at the terminal gate when disconnected.
                    a.Phase = AircraftPhase.ParkedAtGate;
                    a.PhaseTime = 0f;
                    a.PhaseDuration = ParkedDuration;
                    a.Speed = 0f;
                    a.PitchRadians = 0f;
                    a.RollRadians = 0f;
                    a.LightsOn = false;
                    PlaceAtLocal(ref a, in airport, GateX(a.SlotIndex), GroundClearanceY, GateZ, 0f, -1f);
                    continue;
                }

                AdvancePhase(ref a, dt);
                EvaluatePose(ref a, in airport);
            }
        }

        private void SyncAirports()
        {
            _buildingVersion = _buildings.Version;
            _scratchIds.Clear();
            _buildings.CopyIds(_scratchIds);

            // Preserve existing agents whose airports still exist.
            int prevActive = _activeCount;
            _airportCount = 0;

            int write = 0;
            for (int i = 0; i < _scratchIds.Count && _airportCount < MaxAirports; i++)
            {
                var id = _scratchIds[i];
                if (!_buildings.TryGet(id, out var b) || b.ParentBuildingId.IsValid || !BuildingRules.IsAirport(b.Model))
                    continue;

                _airportIds[_airportCount++] = id;

                for (byte slot = 0; slot < SlotsPerAirport; slot++)
                {
                    int existingIdx = FindExistingAgent(id, slot, prevActive);
                    if (existingIdx >= 0 && existingIdx >= write)
                    {
                        var kept = _agents[existingIdx];
                        if (existingIdx != write)
                            _agents[existingIdx] = _agents[write];
                        _agents[write] = kept;
                    }
                    else if (existingIdx >= 0)
                    {
                        // Already placed earlier (should not happen for unique (id, slot)).
                        continue;
                    }
                    else
                    {
                        var created = CreateAgent(in b, slot);
                        EvaluatePose(ref created, in b);
                        _agents[write] = created;
                    }
                    write++;
                }
            }

            for (int i = write; i < _activeCount; i++)
                _agents[i] = default;
            _activeCount = write;
        }

        private int FindExistingAgent(EntityId airportId, byte slot, int count)
        {
            for (int i = 0; i < count; i++)
            {
                if (_agents[i].Active && _agents[i].AirportId == airportId && _agents[i].SlotIndex == slot)
                    return i;
            }
            return -1;
        }

        private static AircraftAgentV2 CreateAgent(in BuildingEntity airport, byte slot)
        {
            // Stagger slot 0 (starts at gate/taxi) and slot 1 (starts on final approach)
            // so active airports display both departing and arriving traffic quickly.
            AircraftPhase initialPhase = slot == 0 ? AircraftPhase.ParkedAtGate : AircraftPhase.Approach;
            float duration = DurationOf(initialPhase);
            uint hash = (uint)(airport.Id.Index * 37 + slot * 13);
            return new AircraftAgentV2
            {
                AirportId = airport.Id,
                SlotIndex = slot,
                LiveryIndex = (byte)(hash % 3u),
                Phase = initialPhase,
                PhaseTime = slot == 0 ? 4f : 2f,
                PhaseDuration = duration,
                Active = true,
                LightsOn = initialPhase != AircraftPhase.ParkedAtGate
            };
        }

        private void AdvancePhase(ref AircraftAgentV2 a, float dt)
        {
            a.PhaseTime += dt;
            int guard = 0;
            while (a.PhaseDuration > 0f && a.PhaseTime >= a.PhaseDuration && guard++ < 8)
            {
                a.PhaseTime -= a.PhaseDuration;
                a.Phase = NextPhase(a.Phase);
                if (a.Phase == AircraftPhase.ParkedAtGate)
                    CompletedFlights++;
                a.PhaseDuration = DurationOf(a.Phase);
            }
            a.LightsOn = a.Phase != AircraftPhase.ParkedAtGate;
        }

        private static AircraftPhase NextPhase(AircraftPhase phase) => phase switch
        {
            AircraftPhase.ParkedAtGate => AircraftPhase.TaxiToRunway,
            AircraftPhase.TaxiToRunway => AircraftPhase.TakeoffRoll,
            AircraftPhase.TakeoffRoll => AircraftPhase.ClimbOut,
            AircraftPhase.ClimbOut => AircraftPhase.Approach,
            AircraftPhase.Approach => AircraftPhase.LandingRoll,
            AircraftPhase.LandingRoll => AircraftPhase.TaxiToGate,
            _ => AircraftPhase.ParkedAtGate
        };

        private static float DurationOf(AircraftPhase phase) => phase switch
        {
            AircraftPhase.ParkedAtGate => ParkedDuration,
            AircraftPhase.TaxiToRunway => TaxiOutDuration,
            AircraftPhase.TakeoffRoll => TakeoffRollDuration,
            AircraftPhase.ClimbOut => ClimbOutDuration,
            AircraftPhase.Approach => ApproachDuration,
            AircraftPhase.LandingRoll => LandingRollDuration,
            _ => TaxiInDuration
        };

        private static float GateX(byte slot) => slot == 0 ? GateLeftX : GateRightX;

        private static float SmoothStep(float t)
        {
            t = Math.Clamp(t, 0f, 1f);
            return t * t * (3f - 2f * t);
        }

        private static void EvaluatePose(ref AircraftAgentV2 a, in BuildingEntity airport)
        {
            float t = a.PhaseDuration > 0f ? Math.Clamp(a.PhaseTime / a.PhaseDuration, 0f, 1f) : 0f;
            float gateX = GateX(a.SlotIndex);
            float lx, ly, lz;
            float dirX = 1f, dirZ = 0f;
            a.PitchRadians = 0f;
            a.RollRadians = 0f;

            switch (a.Phase)
            {
                case AircraftPhase.ParkedAtGate:
                    lx = gateX;
                    ly = GroundClearanceY;
                    lz = GateZ;
                    dirX = 0f;
                    dirZ = -1f;
                    a.Speed = 0f;
                    break;

                case AircraftPhase.TaxiToRunway:
                    EvaluatePolyline3(
                        gateX, GateZ,
                        gateX, TaxiwayZ,
                        RunwayWestX, TaxiwayZ,
                        RunwayWestX, RunwayCenterZ,
                        SmoothStep(t),
                        out lx, out lz, out dirX, out dirZ);
                    ly = GroundClearanceY;
                    a.Speed = 9f;
                    break;

                case AircraftPhase.TakeoffRoll:
                {
                    float ease = t * t;
                    lx = RunwayWestX + (TakeoffLiftOffX - RunwayWestX) * ease;
                    ly = GroundClearanceY;
                    lz = RunwayCenterZ;
                    dirX = 1f;
                    dirZ = 0f;
                    a.Speed = 6f + 64f * t;
                    if (t > 0.68f)
                    {
                        float rot = (t - 0.68f) / 0.32f;
                        a.PitchRadians = 0.21f * SmoothStep(rot);
                    }
                    break;
                }

                case AircraftPhase.ClimbOut:
                {
                    float climbX = TakeoffLiftOffX + (SkyEdgeDistance - TakeoffLiftOffX) * t;
                    float altT = MathF.Pow(t, 1.18f);
                    lx = climbX;
                    ly = GroundClearanceY + SkyCruiseAltitude * altT;
                    // Gentle scenic lateral drift as the aircraft clears the airport corridor.
                    float lateral = (a.SlotIndex == 0 ? 1f : -1f) * 34f * t * t;
                    lz = RunwayCenterZ + lateral;
                    dirX = 1f;
                    dirZ = (a.SlotIndex == 0 ? 1f : -1f) * 0.10f * t;
                    a.PitchRadians = 0.22f * (1f - 0.55f * t);
                    a.RollRadians = (a.SlotIndex == 0 ? -0.14f : 0.14f) * MathF.Sin(t * MathF.PI);
                    a.Speed = 70f + 55f * t;
                    break;
                }

                case AircraftPhase.Approach:
                {
                    float inv = 1f - t;
                    lx = -SkyEdgeDistance + (RunwayWestX - (-SkyEdgeDistance)) * t;
                    ly = GroundClearanceY + SkyCruiseAltitude * MathF.Pow(inv, 1.35f);
                    lz = RunwayCenterZ;
                    dirX = 1f;
                    dirZ = 0f;
                    // Gentle descent attitude transitioning into pre-touchdown flare.
                    a.PitchRadians = t < 0.85f ? -0.09f * (1f - t * 0.3f) : (-0.06f + 0.11f * ((t - 0.85f) / 0.15f));
                    a.Speed = 95f - 35f * t;
                    break;
                }

                case AircraftPhase.LandingRoll:
                {
                    float decel = 1f - (1f - t) * (1f - t);
                    lx = RunwayWestX + (RunwayEastX - RunwayWestX) * decel;
                    ly = GroundClearanceY;
                    lz = RunwayCenterZ;
                    dirX = 1f;
                    dirZ = 0f;
                    a.PitchRadians = t < 0.25f ? 0.05f * (1f - t / 0.25f) : 0f;
                    a.Speed = 60f * (1f - t) + 7f;
                    break;
                }

                default: // TaxiToGate
                    EvaluatePolyline3(
                        RunwayEastX, RunwayCenterZ,
                        RunwayEastX, TaxiwayZ,
                        gateX, TaxiwayZ,
                        gateX, GateZ,
                        SmoothStep(t),
                        out lx, out lz, out dirX, out dirZ);
                    ly = GroundClearanceY;
                    a.Speed = 8f;
                    break;
            }

            PlaceAtLocal(ref a, in airport, lx, ly, lz, dirX, dirZ);
        }

        private static void EvaluatePolyline3(
            float x0, float z0,
            float x1, float z1,
            float x2, float z2,
            float x3, float z3,
            float t,
            out float x, out float z, out float dirX, out float dirZ)
        {
            float l0 = MathF.Sqrt((x1 - x0) * (x1 - x0) + (z1 - z0) * (z1 - z0));
            float l1 = MathF.Sqrt((x2 - x1) * (x2 - x1) + (z2 - z1) * (z2 - z1));
            float l2 = MathF.Sqrt((x3 - x2) * (x3 - x2) + (z3 - z2) * (z3 - z2));
            float total = Math.Max(0.001f, l0 + l1 + l2);
            float d = Math.Clamp(t, 0f, 1f) * total;

            if (d <= l0)
            {
                float u = l0 > 0.001f ? d / l0 : 0f;
                x = x0 + (x1 - x0) * u;
                z = z0 + (z1 - z0) * u;
                dirX = x1 - x0;
                dirZ = z1 - z0;
            }
            else if (d <= l0 + l1)
            {
                float u = l1 > 0.001f ? (d - l0) / l1 : 0f;
                x = x1 + (x2 - x1) * u;
                z = z1 + (z2 - z1) * u;
                dirX = x2 - x1;
                dirZ = z2 - z1;
            }
            else
            {
                float u = l2 > 0.001f ? (d - l0 - l1) / l2 : 0f;
                x = x2 + (x3 - x2) * u;
                z = z2 + (z3 - z2) * u;
                dirX = x3 - x2;
                dirZ = z3 - z2;
            }

            float len = MathF.Sqrt(dirX * dirX + dirZ * dirZ);
            if (len > 1e-4f)
            {
                dirX /= len;
                dirZ /= len;
            }
            else
            {
                dirX = 1f;
                dirZ = 0f;
            }
        }

        private static void PlaceAtLocal(ref AircraftAgentV2 a, in BuildingEntity airport,
            float lx, float ly, float lz, float localDirX, float localDirZ)
        {
            float cos = MathF.Cos(airport.YawRadians);
            float sin = MathF.Sin(airport.YawRadians);
            float wx = airport.Position.X + lx * cos + lz * sin;
            float wz = airport.Position.Z - lx * sin + lz * cos;
            float wy = airport.Position.Y + ly;
            a.Position = new Vec3(wx, wy, wz);

            float wdx = localDirX * cos + localDirZ * sin;
            float wdz = -localDirX * sin + localDirZ * cos;
            a.YawRadians = MathF.Atan2(wdx, wdz);
        }
    }
}
