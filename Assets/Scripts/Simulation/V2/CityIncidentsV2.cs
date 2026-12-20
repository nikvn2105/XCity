using System;
using System.Collections.Generic;

namespace XCity.V2
{
    [Flags]
    public enum IllnessKindV2 : byte { None = 0, Respiratory = 1, Infectious = 2, Acute = 4 }

    public sealed class CityIncidentsV2
    {
        public const float FireSeconds = 60f, MedicalSeconds = 75f, CrimeSeconds = 60f;
        public const int MinorCrime = 25, SeriousCrime = 65;
        internal const int SafetyPopulation = 500;
        private const int HealthPopulation = 200, MaxFires = 3, MaxCrimes = 3;
        private readonly BuildingManagerV2 _buildings;
        private readonly CityEconomyV2 _economy;
        private readonly List<EntityId> _active = new List<EntityId>(32);
        private readonly List<EntityId> _neighbors = new List<EntityId>(64);
        private readonly List<BuildingEntity> _cleanupChildren = new List<BuildingEntity>(16);
        private int _version = -1;
        private int _spreadSerial;
        private float _dispatchClock;
        internal IReadOnlyList<EntityId> ActiveSites => _active;
        private float _savedPatrolClock = EmergencyDispatchV2.PatrolSeconds;
        private int _savedPatrolPick;
        internal EmergencyDispatchV2 Dispatch { get; private set; }

        internal void Bind(EmergencyDispatchV2 dispatch)
        {
            Dispatch = dispatch;
            dispatch.Incidents = this;
            dispatch.RestorePatrolProgress(_savedPatrolClock, _savedPatrolPick);
        }
        internal EntityId AirStation, AirTarget;
        internal EmergencyServiceV2 AirService;
        internal float AirSeconds;
        internal bool AirReturning, AirDetaining;
        private EntityId _latestMedicalDeath;
        internal EntityId ConsumeMedicalDeath()
        {
            var id = _latestMedicalDeath;
            _latestMedicalDeath = default;
            return id;
        }

        internal CityIncidentsV2(BuildingManagerV2 buildings, CityEconomyV2 economy)
        {
            _buildings = buildings;
            _economy = economy;
        }

        internal void Capture(CitySnapshotV2 snapshot)
        {
            snapshot.IncidentAirStation = new SavedId(AirStation);
            snapshot.IncidentAirTarget = new SavedId(AirTarget);
            snapshot.IncidentAirSeconds = AirSeconds;
            snapshot.IncidentAirService = (byte)AirService;
            snapshot.IncidentAirReturning = AirReturning;
            snapshot.IncidentAirDetaining = AirDetaining;
            snapshot.IncidentDispatchClock = _dispatchClock;
            snapshot.IncidentSpreadSerial = _spreadSerial;
            if (Dispatch != null)
                Dispatch.CapturePatrolProgress(out _savedPatrolClock, out _savedPatrolPick);
            snapshot.IncidentPatrolClock = _savedPatrolClock == EmergencyDispatchV2.PatrolSeconds ? 0f : _savedPatrolClock;
            snapshot.IncidentPatrolPick = _savedPatrolPick;
        }

        internal void Restore(CitySnapshotV2 snapshot)
        {
            _dispatchClock = float.IsFinite(snapshot.IncidentDispatchClock) ? Math.Clamp(snapshot.IncidentDispatchClock, 0, 2) : 0;
            _spreadSerial = snapshot.IncidentSpreadSerial;
            if (float.IsFinite(snapshot.IncidentPatrolClock) && snapshot.IncidentPatrolClock > 0)
                _savedPatrolClock = Math.Min(snapshot.IncidentPatrolClock, EmergencyDispatchV2.PatrolSeconds);
            _savedPatrolPick = snapshot.IncidentPatrolPick;
            if (snapshot.IncidentAirService > (byte)EmergencyServiceV2.Police ||
                !float.IsFinite(snapshot.IncidentAirSeconds)) return;
            var station = snapshot.IncidentAirStation.Value;
            var target = snapshot.IncidentAirTarget.Value;
            if (!station.IsValid || !target.IsValid) return;
            AirStation = station;
            AirTarget = target;
            AirSeconds = snapshot.IncidentAirSeconds;
            AirService = (EmergencyServiceV2)snapshot.IncidentAirService;
            AirReturning = snapshot.IncidentAirReturning;
            AirDetaining = AirReturning && snapshot.IncidentAirDetaining;
        }

        private void RefreshActive()
        {
            if (_version == _buildings.Version) return;
            _buildings.CopyIds(_active);
            int count = 0;
            for (int i = 0; i < _active.Count; i++)
            {
                var id = _active[i];
                ref var b = ref _buildings.GetSimulationRef(id);
                if (b.FireRemaining > 0 || b.SevereIllnessCount > 0 || b.ActiveCrime) _active[count++] = id;
            }
            if (count < _active.Count) _active.RemoveRange(count, _active.Count - count);
            _version = _buildings.Version;
        }

        internal void NewDay(List<EntityId> ids)
        {
            for (int i = 0; i < ids.Count; i++)
            {
                if (!_buildings.IsAlive(ids[i])) continue;
                ref var b = ref _buildings.GetSimulationRef(ids[i]);
                if (b.DetainedCount > 0)
                {
                    int release = Math.Max(2, DetentionCapacity(_buildings, in b) / 4);
                    b.DetainedCount = (ushort)Math.Max(0, b.DetainedCount - release);
                }
                if (!b.Collapsed) continue;
                if (b.CollapseCleanupDays > 0) b.CollapseCleanupDays--;
                if (b.CollapseCleanupDays == 0)
                    _buildings.RemoveCollapsedBuilding(b.Id, _neighbors, _cleanupChildren);
            }
        }

        internal static int DetentionCapacity(BuildingManagerV2 buildings, in BuildingEntity station)
        {
            if (station.Collapsed || station.Level == 0) return 0;
            return station.Model switch
            {
                BuildingModel.PolicePost => 6,
                BuildingModel.PoliceStation => 20 + 6 * buildings.CountExtensions(station.Id, BuildingExtensionKind.Garage),
                BuildingModel.ProvincialPolice => 50 + 12 * buildings.CountExtensions(station.Id, BuildingExtensionKind.Garage),
                _ => 0
            };
        }

        internal static bool CrimeSite(in BuildingEntity b) => b.Level > 0 && !b.Collapsed &&
            !b.Abandoned && !b.ParentBuildingId.IsValid &&
            b.Type is CellType.Residential or CellType.Commercial or CellType.Industrial;

        private static bool FireSite(in BuildingEntity b) => b.Level > 0 && !b.Collapsed && !b.ParentBuildingId.IsValid &&
            b.Type is CellType.Residential or CellType.Commercial or CellType.Industrial or CellType.PowerPlant;

        internal static bool HasProtectedUtilityEquipment(in BuildingEntity b) =>
            b.Type == CellType.PowerPlant || b.Model is BuildingModel.WaterPump or BuildingModel.LargeWaterPump
                or BuildingModel.SewagePlant or BuildingModel.WastewaterWorks;

        internal bool Ignite(EntityId id)
        {
            if (!_buildings.IsAlive(id)) return false;
            ref var b = ref _buildings.GetSimulationRef(id);
            if (b.Collapsed || b.FireRemaining > 0) return false;
            b.FireRemaining = FireSeconds;
            b.FireWorkRemaining = EmergencyDispatchV2.ServiceSeconds(EmergencyServiceV2.Fire);
            b.FireSpreadRemaining = 30f;
            Track(id);
            Call(EmergencyServiceV2.Fire, id);
            return true;
        }

        private void Track(EntityId id)
        {
            if (!_active.Contains(id)) _active.Add(id);
        }

        internal void Evaluate(List<EntityId> ids, int population)
        {
            RefreshActive();
            int fires = 0, crimes = 0;
            for (int i = 0; i < _active.Count; i++)
            {
                ref var active = ref _buildings.GetSimulationRef(_active[i]);
                if (active.FireRemaining > 0) fires++;
                if (active.ActiveCrime) crimes++;
            }
            long tick = _economy.TickCount;
            bool healthCycle = tick % 8 == 0;
            bool fireCycle = population >= SafetyPopulation && tick % 8 == 0 && fires < MaxFires;
            bool crimeEnabled = population >= SafetyPopulation;
            float sum = 0;
            EntityId fireCandidate = default;
            for (int i = 0; i < ids.Count; i++)
            {
                ref var b = ref _buildings.GetSimulationRef(ids[i]);
                if (b.Collapsed || b.ParentBuildingId.IsValid) continue;
                if (b.HealthPenaltyTicks > 0)
                {
                    b.HealthPenaltyTicks--;
                    if (b.HealthPenaltyTicks == 0) b.HealthPenaltyLevel = 0;
                    else if (b.HealthPenaltyTicks == 4 && b.HealthPenaltyLevel == 2) b.HealthPenaltyLevel = 1;
                }
                if (b.CrimeLossTicks > 0) b.CrimeLossTicks--;
                if (healthCycle && b.Type == CellType.Residential && b.ResidentCount > 0)
                    EvaluateHealth(ref b, population >= HealthPopulation, tick);
                if (CrimeSite(in b)) EvaluateCrime(ref b, crimeEnabled, ref crimes);
                else if (b.CrimeRisk > 0 && !b.ActiveCrime) b.CrimeRisk--;
                if (!fireCycle || b.FireRemaining > 0 || !FireSite(in b)) continue;
                float weight = b.Type switch
                {
                    CellType.Industrial when b.IsSmallIndustrialWorkshop => 1.6f,
                    CellType.Industrial => b.Density == Density.High ? 3f : 2.4f,
                    CellType.PowerPlant => 1.8f,
                    _ => 1f
                };
                if ((b.Coverage & CoverageV2.Fire) == 0) weight *= 2f;
                sum += weight;
                if (Roll(b.Id, tick, 1) * sum < weight) fireCandidate = b.Id;
            }
            float weather = _economy.Events.ActiveEvent switch
            {
                CityEventKind.Heatwave => 1.75f,
                CityEventKind.Storm => .25f,
                _ => 1f
            };
            if (fireCandidate.IsValid && Roll(default, tick, 2) < Math.Min(.22f, sum * .0008f) * weather)
                Ignite(fireCandidate);
        }

        private void EvaluateHealth(ref BuildingEntity b, bool canGenerate, long tick)
        {
            ClampPatients(ref b);
            var center = b.Footprint.Center;
            float airAndNoise = _economy.Fields.SampleAirPollution(center) + .5f * _economy.Fields.SampleNoisePollution(center);
            int sanitation = (!ServiceCoverageV2.HasGarbageService(in b) ? 1 : 0) +
                (!b.Sewered ? 1 : 0) + (b.DirtyWater ? 2 : 0);
            var ages = b.ResidentAges(healthcare: false);
            bool care = (b.Coverage & CoverageV2.Health) != 0;
            if (b.MildIllnessCount > 0)
            {
                if (b.IllnessTickProgress < byte.MaxValue) b.IllnessTickProgress++;
                if (care)
                {
                    float efficiency = _buildings.ServiceEfficiency(BudgetService.Health);
                    float expected = Math.Max(1, (int)b.HealthcareTier) * efficiency;
                    int capacity = (int)expected;
                    if (Roll(b.Id, tick, 4) < expected - capacity) capacity++;
                    b.MildIllnessCount = (ushort)Math.Max(0, b.MildIllnessCount - capacity);
                }
                else if (b.IllnessTickProgress >= 3)
                {
                    float progression = Math.Clamp(.15f + .018f * sanitation + .0005f * airAndNoise +
                        .10f * ages.Seniors / b.ResidentCount, .15f, .30f);
                    int worsened = 0;
                    for (int i = 0; i < b.MildIllnessCount; i++)
                        if (Roll(b.Id, tick, 30 + i) < progression) worsened++;
                    if (worsened < b.MildIllnessCount) ApplyHealthPenalty(ref b, 1);
                    b.MildIllnessCount = 0;
                    AddSevere(ref b, worsened);
                }
                if (b.MildIllnessCount == 0) b.IllnessTickProgress = 0;
            }
            if (canGenerate && b.MildIllnessCount + b.SevereIllnessCount < b.ResidentCount)
            {
                float susceptible = MathF.Sqrt(b.ResidentCount - b.MildIllnessCount - b.SevereIllnessCount);
                float respiratory = Math.Min(.2f, (.0006f + airAndNoise * .0005f) * susceptible);
                float infectious = Math.Min(.25f, sanitation * .010f * susceptible);
                float industrialShare = _economy.IndustryEmploymentShare;
                float acute = Math.Min(.035f, .0003f * (1 + ages.Seniors + industrialShare * ages.Workers));
                float draw = Roll(b.Id, tick, 3);
                if (draw < acute)
                {
                    AddSevere(ref b, 1);
                    b.IllnessKindMask |= (byte)IllnessKindV2.Acute;
                }
                else if (draw < acute + respiratory) AddMild(ref b, IllnessKindV2.Respiratory);
                else if (draw < acute + respiratory + infectious) AddMild(ref b, IllnessKindV2.Infectious);
            }
            if (canGenerate && !care && b.IllnessTickProgress >= 1 && b.MildIllnessCount > 0 &&
                (b.IllnessKindMask & (byte)IllnessKindV2.Infectious) != 0)
                Spread(in b, fire: false, tick);
            if (b.MildIllnessCount + b.SevereIllnessCount == 0) b.IllnessKindMask = 0;
            _economy.SyncResidence(ref b);
        }

        private void EvaluateCrime(ref BuildingEntity b, bool enabled, ref int activeCrimes)
        {
            if (!enabled)
            {
                if (!b.ActiveCrime && b.CrimeRisk > 0) b.CrimeRisk--;
                return;
            }
            bool police = (b.Coverage & CoverageV2.Police) != 0;
            int happiness = b.Type == CellType.Residential ? _economy.HomeHappiness(b) : _economy.Happiness;
            int commercialFootfall = b.Type == CellType.Commercial && b.Access.IsValid
                ? Math.Min(14, 4 + ServiceCatalog.Jobs(UtilitiesV2.Facts(b)) / 6) : 0;
            int target = 6 + _economy.UnemploymentPercent * 42 / 100 + Math.Max(0, 50 - happiness) / 2 +
                ((b.Coverage & CoverageV2.Education) == 0 ? 10 : 0) +
                (DayRhythmV2.IsNightAt(_economy.Hour) ? 8 : 0) + commercialFootfall +
                (police ? -16 : 14);
            b.CrimeRisk = (byte)Math.Clamp(b.CrimeRisk + Math.Clamp(target - b.CrimeRisk, -3, 3), 0, 100);
            if (b.ActiveCrime || b.CrimeLossTicks > 0 || b.CrimeRisk < SeriousCrime || activeCrimes >= MaxCrimes) return;
            b.ActiveCrime = true;
            b.CrimeWaitRemaining = CrimeSeconds;
            activeCrimes++;
            Track(b.Id);
            Call(EmergencyServiceV2.Police, b.Id);
        }

        internal void AddSevere(ref BuildingEntity b, int count)
        {
            count = Math.Min(count, b.ResidentCount - b.MildIllnessCount - b.SevereIllnessCount);
            if (count <= 0) return;
            bool first = b.SevereIllnessCount == 0;
            if (first) b.SevereWaitRemaining = MedicalSeconds;
            b.SevereIllnessCount += (ushort)count;
            _economy.SyncResidence(ref b);
            Track(b.Id);
            if (first) Call(EmergencyServiceV2.Medical, b.Id);
        }

        private void AddMild(ref BuildingEntity b, IllnessKindV2 kind)
        {
            if (b.MildIllnessCount + b.SevereIllnessCount >= b.ResidentCount) return;
            b.MildIllnessCount++;
            b.IllnessKindMask |= (byte)kind;
            _economy.SyncResidence(ref b);
        }

        internal static void ClampPatients(ref BuildingEntity b)
        {
            b.SevereIllnessCount = Math.Min(b.SevereIllnessCount, b.ResidentCount);
            b.MildIllnessCount = (ushort)Math.Min(b.MildIllnessCount, b.ResidentCount - b.SevereIllnessCount);
        }

        private static void ApplyHealthPenalty(ref BuildingEntity b, byte level)
        {
            b.HealthPenaltyLevel = Math.Max(b.HealthPenaltyLevel, level);
            b.HealthPenaltyTicks = 12;
        }

        internal void Step(float dt)
        {
            if (!float.IsFinite(dt) || dt <= 0) return;
            RefreshActive();
            bool returning = AirReturning;
            StepAir(dt);
            _dispatchClock -= dt;
            // Landing can open the last viable departure window between periodic retries.
            bool retry = _dispatchClock <= 0 || returning && !AirStation.IsValid;
            if (retry) _dispatchClock = 2f;
            EntityId fireStation = default, fireTarget = default;
            float deadline = float.PositiveInfinity;
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                var id = _active[i];
                ref var b = ref _buildings.GetSimulationRef(id);
                if (!b.Collapsed && b.FireRemaining > 0)
                {
                    int engines = Dispatch?.Responders(EmergencyServiceV2.Fire, id, true) ?? 0;
                    bool air = AirOnScene(EmergencyServiceV2.Fire, id);
                    if (engines > 0 || air)
                    {
                        b.FireWorkRemaining -= dt * (engines >= 2 || air ? 2f : 1f);
                        if (b.FireWorkRemaining <= 0) EndFire(ref b);
                    }
                    else
                    {
                        b.FireRemaining -= dt;
                        if (b.FireRemaining <= 0)
                        {
                            // Containment protects the utility equipment if the fire burns out before help arrives.
                            if (HasProtectedUtilityEquipment(in b)) EndFire(ref b);
                            else Collapse(ref b);
                        }
                        else
                        {
                            b.FireSpreadRemaining -= dt;
                            if (b.FireSpreadRemaining <= 0 && _economy.Population >= SafetyPopulation)
                            {
                                b.FireSpreadRemaining += 10f;
                                Spread(in b, fire: true, ++_spreadSerial);
                            }
                            if (retry)
                            {
                                // Retry every ground call, but award the free helicopter by
                                // reachable deadline rather than reverse order of ignition.
                                var station = DispatchAndFindAir(EmergencyServiceV2.Fire, id);
                                if (station.IsValid && b.FireRemaining < deadline &&
                                    AirTravelSeconds(station, id) <= b.FireRemaining)
                                {
                                    fireStation = station;
                                    fireTarget = id;
                                    deadline = b.FireRemaining;
                                }
                            }
                        }
                    }
                }
                if (!b.Collapsed && b.SevereIllnessCount > 0)
                {
                    ClampPatients(ref b);
                    if (!AirOnScene(EmergencyServiceV2.Medical, id) &&
                        (Dispatch?.Responders(EmergencyServiceV2.Medical, id, true) ?? 0) == 0)
                    {
                        b.SevereWaitRemaining -= dt;
                        if (b.SevereWaitRemaining <= 0) LosePatients(ref b);
                        else if (retry) Call(EmergencyServiceV2.Medical, id);
                    }
                }
                if (!b.Collapsed && b.ActiveCrime &&
                    !AirOnScene(EmergencyServiceV2.Police, id) &&
                    (Dispatch?.Responders(EmergencyServiceV2.Police, id, true) ?? 0) == 0)
                {
                    b.CrimeWaitRemaining -= dt;
                    if (b.CrimeWaitRemaining <= 0)
                    {
                        b.ActiveCrime = false;
                        b.CrimeWaitRemaining = 0;
                        b.CrimeLossTicks = 12;
                        // Occupied homes follow the housing migration rules after a crime.
                        if (b.Type != CellType.Residential || b.ResidentCount == 0)
                        {
                            b.AbandonmentCounter = (byte)Math.Min(255, b.AbandonmentCounter + 3);
                            if (b.Type != CellType.Industrial && b.AbandonmentCounter >= 6) b.Abandoned = true;
                        }
                        Dispatch?.Cancel(EmergencyServiceV2.Police, id);
                    }
                    else if (retry) Call(EmergencyServiceV2.Police, id);
                }
                if (!(b.FireRemaining > 0 || b.SevereIllnessCount > 0 || b.ActiveCrime)) _active.RemoveAt(i);
            }
            if (fireStation.IsValid && !AirStation.IsValid)
                LaunchAir(EmergencyServiceV2.Fire, fireStation, fireTarget);
        }

        internal bool FinishScene(EmergencyServiceV2 service, EntityId id)
        {
            if (!_buildings.IsAlive(id)) return false;
            ref var b = ref _buildings.GetSimulationRef(id);
            if (service == EmergencyServiceV2.Medical && b.SevereIllnessCount > 0)
            {
                b.SevereIllnessCount = 0;
                b.SevereWaitRemaining = 0;
                if (b.MildIllnessCount == 0) b.IllnessKindMask = 0;
                _economy.SyncResidence(ref b);
                return true;
            }
            if (service != EmergencyServiceV2.Police || !b.ActiveCrime) return false;
            b.ActiveCrime = false;
            b.CrimeWaitRemaining = 0;
            b.CrimeRisk = (byte)Math.Max(0, b.CrimeRisk - 35);
            return true;
        }

        private void LosePatients(ref BuildingEntity b)
        {
            int deaths = _economy.RecordIncidentDeaths(ref b);
            if (b.MildIllnessCount == 0) b.IllnessKindMask = 0;
            if (deaths == 0) return;
            b.PendingDeceased = (ushort)Math.Min(ushort.MaxValue, b.PendingDeceased + deaths);
            ApplyHealthPenalty(ref b, 2);
            _latestMedicalDeath = b.Id;
            Dispatch?.Cancel(EmergencyServiceV2.Medical, b.Id);
        }

        internal void TrackRelocatedPatients(ref BuildingEntity b)
        {
            if (b.SevereIllnessCount == 0 || b.SevereWaitRemaining > 0) return;
            b.SevereWaitRemaining = MedicalSeconds;
            Track(b.Id);
            Call(EmergencyServiceV2.Medical, b.Id);
        }

        private void EndFire(ref BuildingEntity b)
        {
            b.FireRemaining = b.FireWorkRemaining = b.FireSpreadRemaining = 0;
            Dispatch?.Cancel(EmergencyServiceV2.Fire, b.Id);
        }

        private void Collapse(ref BuildingEntity b)
        {
            EndFire(ref b);
            _economy.DisplaceResidents(ref b);
            b.Collapsed = true;
            b.CollapseCleanupDays = 3;
            b.MildIllnessCount = b.SevereIllnessCount = 0;
            b.PendingDeceased = 0;
            b.DeceasedWaitTicks = 0;
            b.IllnessKindMask = b.IllnessTickProgress = 0;
            b.ActiveCrime = false;
            b.SevereWaitRemaining = b.CrimeWaitRemaining = 0;
            b.Coverage = CoverageV2.None;
            b.Powered = b.Watered = b.Sewered = b.DirtyWater = false;
            Dispatch?.Cancel(EmergencyServiceV2.Medical, b.Id);
            Dispatch?.Cancel(EmergencyServiceV2.Police, b.Id);
            _buildings.IncidentBuildingChanged(b.Id);
        }

        private void Spread(in BuildingEntity from, bool fire, long tick)
        {
            float reach = fire ? 8f : 16f;
            _buildings.QueryBuildings(from.Footprint.GetBounds().Expand(reach), _neighbors);
            _neighbors.Sort();
            int fireCount = 0;
            if (fire)
                for (int i = 0; i < _active.Count; i++)
                    if (_buildings.GetSimulationRef(_active[i]).FireRemaining > 0) fireCount++;
            for (int i = 0; i < _neighbors.Count; i++)
            {
                ref var b = ref _buildings.GetSimulationRef(_neighbors[i]);
                if (fire && fireCount >= MaxFires) break;
                if (b.Id == from.Id || b.Collapsed || b.ParentBuildingId.IsValid ||
                    (fire ? !FireSite(in b) || b.FireRemaining > 0 : b.Type != CellType.Residential ||
                        b.MildIllnessCount + b.SevereIllnessCount >= b.ResidentCount)) continue;
                if (!Within(in from.Footprint, in b.Footprint, reach)) continue;
                float chance = fire ? ((b.Coverage & CoverageV2.Fire) != 0 ? .025f : .06f) :
                    (b.Coverage & CoverageV2.Health) != 0 && ServiceCoverageV2.HasGarbageService(in b) ? .0165f : .055f;
                if (fire && _economy.Events.ActiveEvent == CityEventKind.Storm) chance *= .5f;
                if (fire && _economy.Events.ActiveEvent == CityEventKind.Heatwave) chance *= 1.2f;
                if (Roll(b.Id, tick, from.Id.Index + (fire ? 7 : 11)) >= chance) continue;
                if (fire)
                {
                    if (Ignite(b.Id)) fireCount++;
                }
                else AddMild(ref b, IllnessKindV2.Infectious);
            }
        }

        internal static bool Within(in Obb2D a, in Obb2D b, float distance)
        {
            if (Geometry2D.Overlaps(a, b)) return true;
            Span<Vec2> corners = stackalloc Vec2[4];
            float sq = distance * distance;
            a.GetCorners(corners);
            for (int i = 0; i < corners.Length; i++) if (b.DistanceSqToPoint(corners[i]) <= sq) return true;
            b.GetCorners(corners);
            for (int i = 0; i < corners.Length; i++) if (a.DistanceSqToPoint(corners[i]) <= sq) return true;
            return false;
        }

        // Key rolls to simulation time and the building identity so save/load needs no random-generator objects.
        private static float Roll(EntityId id, long tick, int salt)
        {
            unchecked
            {
                uint x = (uint)tick * 0x9e3779b9u ^ (uint)id.Index * 0x85ebca6bu ^ id.Generation ^ (uint)salt * 0xc2b2ae35u;
                x ^= x >> 16; x *= 0x7feb352du;
                x ^= x >> 15; x *= 0x846ca68bu;
                return ((x ^ (x >> 16)) >> 8) * (1f / 16777216f);
            }
        }

        private EntityId DispatchAndFindAir(EmergencyServiceV2 service, EntityId id)
        {
            if (Dispatch == null || service == EmergencyServiceV2.Police && AirTarget == id &&
                AirService == service && !AirReturning) return default;
            var ground = Dispatch.FindResponse(service, id);
            if (ground == null) ground = Dispatch.DispatchIncident(service, id);
            if (AirStation.IsValid || service == EmergencyServiceV2.Police && ground != null) return default;
            return Dispatch.HelicopterStation(service, id, ground);
        }

        private void Call(EmergencyServiceV2 service, EntityId id)
        {
            var station = DispatchAndFindAir(service, id);
            if (station.IsValid) LaunchAir(service, station, id);
        }

        private void LaunchAir(EmergencyServiceV2 service, EntityId station, EntityId id)
        {
            AirStation = station;
            AirTarget = id;
            AirService = service;
            AirSeconds = AirTravelSeconds(station, id);
        }

        private float AirTravelSeconds(EntityId station, EntityId target)
        {
            if (!_buildings.IsAlive(station) || !_buildings.IsAlive(target)) return 5f;
            return 3f + (_buildings.GetSimulationRef(station).Position - _buildings.GetSimulationRef(target).Position).Length / 58f;
        }

        internal bool AirOnScene(EmergencyServiceV2 service, EntityId id) =>
            AirStation.IsValid && AirTarget == id && AirService == service && !AirReturning && AirSeconds <= 0f;

        private void StepAir(float dt)
        {
            if (!AirStation.IsValid) return;
            AirSeconds -= dt;
            if (AirReturning)
            {
                if (AirSeconds > 0f) return;
                if (AirDetaining && Dispatch != null && !Dispatch.AdmitAirDetainee(AirStation, AirTarget) &&
                    Dispatch.HasDetentionStation())
                {
                    AirSeconds = 2f;
                    return;
                }
                AirStation = AirTarget = default;
                AirService = default;
                AirSeconds = 0f;
                AirReturning = AirDetaining = false;
                return;
            }
            bool needed = false;
            if (_buildings.IsAlive(AirTarget))
            {
                ref var b = ref _buildings.GetSimulationRef(AirTarget);
                needed = !b.Collapsed && (AirService == EmergencyServiceV2.Fire ? b.FireRemaining > 0 :
                    AirService == EmergencyServiceV2.Medical ? b.SevereIllnessCount > 0 : b.ActiveCrime);
            }
            if (!_buildings.IsAlive(AirStation)) needed = false;
            if (needed && (AirService == EmergencyServiceV2.Fire || AirSeconds > -EmergencyDispatchV2.ServiceSeconds(AirService))) return;
            if (needed && FinishScene(AirService, AirTarget))
            {
                AirDetaining = AirService == EmergencyServiceV2.Police;
                Dispatch?.Cancel(AirService, AirTarget);
            }
            AirSeconds = AirTravelSeconds(AirStation, AirTarget);
            AirReturning = true;
        }

        internal bool ReservesAirDetention(EntityId station) =>
            AirService == EmergencyServiceV2.Police && AirStation == station && (!AirReturning || AirDetaining);
    }
}
