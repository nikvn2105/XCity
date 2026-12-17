using System;
using System.Collections.Generic;

namespace XCity.V2
{
    public enum CityDisasterKind : byte
    {
        None = 0,
        FlashFlood = 1,
        IndustrialWildfire = 2
    }

    [Serializable]
    public struct SavedCityDisaster
    {
        public int ActiveDisaster;
        public int RemainingTicks;
        public int TotalDurationTicks;
        public int CooldownTicks;
        public uint RngState;
        public float FocusX;
        public float FocusZ;
        public float Radius;
        public float FloodWaterBoost;
        public int SpreadStage;
        public int AffectedCount;
        public int ProtectedCount;
        public SavedId PrimaryFireBuilding;
        public SavedId[] BurningBuildings;
    }

    /// <summary>
    /// Lightweight, mobile-readable disaster simulation (FlashFlood &amp; IndustrialWildfire)
    /// with EmergencyShelter protection, deterministic RNG, snapshot persistence, and 0-alloc hot paths.
    /// Defaults to disabled (Enabled = false) for backward compatibility with older saves &amp; demo city.
    /// </summary>
    public sealed class CityDisasterSystemV2
    {
        public const int DefaultFlashFloodDuration = 28;
        public const int DefaultWildfireDuration = 32;
        public const int MinAutoPopulation = 200;
        public const int InitialAutoCooldown = 200;
        public const int AutoCooldownMin = 180;
        public const int AutoCooldownSpan = 120;

        public const float DefaultFlashFloodRadius = 110f;
        public const float DefaultWildfireRadius = 85f;
        public const float MaxFloodWaterBoost = 1.65f;
        public const float FloodLowlandElevationThreshold = 2.6f;

        public const float ShelterProtectionRadius = 600f;
        public const float WildfireSpreadRadius = 56f;
        public const int WildfireSpreadIntervalTicks = 6;
        public const int MaxBurningBuildings = 8;

        private const uint DefaultSeedXor = 0xD15A57E2u;

        private uint _rngState;
        private readonly List<EntityId> _shelterIds = new List<EntityId>(16);
        private readonly List<Vec2> _shelterCenters = new List<Vec2>(16);
        private BuildingManagerV2 _shelterBuildings;
        private int _shelterBuildingVersion;
        private readonly List<EntityId> _burningBuildings = new List<EntityId>(MaxBurningBuildings);
        private readonly List<EntityId> _scratchIds = new List<EntityId>(256);

        public CityDisasterSystemV2(uint seed = 1337u)
        {
            _rngState = seed ^ DefaultSeedXor;
            if (_rngState == 0u) _rngState = DefaultSeedXor;
        }

        /// <summary>
        /// Master toggle for disasters. Defaults to false for legacy save &amp; demo city compatibility.
        /// </summary>
        public bool Enabled { get; set; }

        public CityDisasterKind ActiveDisaster { get; private set; }
        public int RemainingTicks { get; private set; }
        public int TotalDurationTicks { get; private set; }
        public int CooldownTicks { get; private set; } = InitialAutoCooldown;
        public Vec2 FocusPosition { get; private set; }
        public float Radius { get; private set; }
        public float LocalWaterLevelBoost { get; private set; }
        public int SpreadStage { get; private set; }
        public int AffectedBuildingCount { get; private set; }
        public int ProtectedBuildingCount { get; private set; }
        public EntityId PrimaryFireBuilding { get; private set; }
        public int ActiveShelterCount => _shelterCenters.Count;
        public IReadOnlyList<EntityId> BurningBuildings => _burningBuildings;

        public CityDisasterKind PendingStartedDisaster { get; private set; }
        public CityDisasterKind PendingEndedDisaster { get; private set; }
        public Vec2 PendingFocusPosition { get; private set; }
        public EntityId PendingFireDispatchBuilding { get; private set; }

        /// <summary>
        /// Normalized intensity (0..1) of the active disaster; peaks smoothly and tapers near resolution.
        /// </summary>
        public float ActiveIntensity
        {
            get
            {
                if (ActiveDisaster == CityDisasterKind.None || TotalDurationTicks <= 0 || RemainingTicks <= 0)
                    return 0f;
                float progress = 1f - (float)RemainingTicks / TotalDurationTicks;
                if (progress < 0.25f) return Math.Clamp(progress / 0.25f, 0.25f, 1f);
                if (progress > 0.70f) return Math.Clamp((1f - progress) / 0.30f, 0.15f, 1f);
                return 1f;
            }
        }

        /// <summary>
        /// City-wide traffic capacity multiplier while a disaster is active.
        /// FlashFlood slows lowland corridors until floodwater recedes.
        /// </summary>
        public float TrafficCapacityMultiplier => ActiveDisaster switch
        {
            CityDisasterKind.FlashFlood => 1f - 0.38f * Math.Clamp(LocalWaterLevelBoost / MaxFloodWaterBoost, 0.25f, 1f),
            CityDisasterKind.IndustrialWildfire => 0.86f,
            _ => 1f
        };

        public void RefreshShelters(BuildingManagerV2 buildings)
        {
            _shelterCenters.Clear();
            if (buildings == null)
            {
                _shelterBuildings = null;
                _shelterIds.Clear();
                return;
            }
            if (_shelterBuildings != buildings || _shelterBuildingVersion != buildings.Version)
            {
                _shelterBuildings = buildings;
                _shelterBuildingVersion = buildings.Version;
                _shelterIds.Clear();
                buildings.CopyIds(_scratchIds);
                for (int i = 0; i < _scratchIds.Count; i++)
                {
                    var id = _scratchIds[i];
                    if (buildings.GetSimulationRef(id).Model == BuildingModel.EmergencyShelter)
                        _shelterIds.Add(id);
                }
                if (_shelterCenters.Capacity < _shelterIds.Count)
                    _shelterCenters.Capacity = _shelterIds.Capacity;
            }

            // Power and occupancy can change without a structural version change.
            for (int i = 0; i < _shelterIds.Count; i++)
            {
                ref readonly var b = ref buildings.GetSimulationRef(_shelterIds[i]);
                if (!b.ParentBuildingId.IsValid && !b.Abandoned && b.Level > 0 && b.Powered)
                    _shelterCenters.Add(b.Footprint.Center);
            }
        }

        public bool IsProtectedByShelter(Vec2 position)
        {
            float rSq = ShelterProtectionRadius * ShelterProtectionRadius;
            for (int i = 0; i < _shelterCenters.Count; i++)
            {
                if (Vec2.DistanceSq(position, _shelterCenters[i]) <= rSq)
                    return true;
            }
            return false;
        }

        public bool IsBuildingBurning(EntityId id)
        {
            if (!id.IsValid || _burningBuildings.Count == 0) return false;
            for (int i = 0; i < _burningBuildings.Count; i++)
                if (_burningBuildings[i] == id) return true;
            return false;
        }

        public bool IsBuildingFlooded(in BuildingEntity building, ContinuousHeightmap terrain)
        {
            if (ActiveDisaster != CityDisasterKind.FlashFlood || Radius <= 0f) return false;
            var center = building.Footprint.Center;
            if (Vec2.DistanceSq(center, FocusPosition) > Radius * Radius) return false;
            float waterElevation = terrain != null ? terrain.SampleWaterElevation(center.X, center.Z) : 0f;
            float groundY = terrain != null ? terrain.SampleHeight(center.X, center.Z) : building.Position.Y;
            return groundY <= waterElevation + FloodLowlandElevationThreshold + LocalWaterLevelBoost;
        }

        public bool IsBuildingAffected(in BuildingEntity building, ContinuousHeightmap terrain)
        {
            if (ActiveDisaster == CityDisasterKind.None) return false;
            if (ActiveDisaster == CityDisasterKind.FlashFlood)
                return IsBuildingFlooded(in building, terrain);
            if (IsBuildingBurning(building.Id)) return true;
            return Radius > 0f && Vec2.DistanceSq(building.Footprint.Center, FocusPosition) <= Radius * Radius;
        }

        internal bool RequiresEvacuation(in BuildingEntity home, ContinuousHeightmap terrain) =>
            (ActiveDisaster == CityDisasterKind.FlashFlood ? IsBuildingFlooded(in home, terrain) : IsBuildingBurning(home.Id)) &&
            !IsProtectedByShelter(home.Footprint.Center);

        /// <summary>
        /// Effective output/tax efficiency multiplier for a building during an active disaster.
        /// Buildings inside an EmergencyShelter coverage radius suffer drastically less disruption.
        /// </summary>
        public float BuildingEfficiencyMultiplier(in BuildingEntity building, ContinuousHeightmap terrain)
        {
            if (ActiveDisaster == CityDisasterKind.None) return 1f;
            if (building.Model == BuildingModel.EmergencyShelter) return 1f;

            bool sheltered = IsProtectedByShelter(building.Footprint.Center);
            if (ActiveDisaster == CityDisasterKind.FlashFlood)
            {
                if (!IsBuildingFlooded(in building, terrain)) return 1f;
                return sheltered ? 0.85f : 0.45f;
            }

            if (ActiveDisaster == CityDisasterKind.IndustrialWildfire)
            {
                if (IsBuildingBurning(building.Id))
                    return sheltered ? 0.72f : 0.25f;
                if (Radius > 0f && Vec2.DistanceSq(building.Footprint.Center, FocusPosition) <= Radius * Radius)
                    return sheltered ? 0.90f : 0.65f;
            }
            return 1f;
        }

        /// <summary>
        /// Happiness delta (0 or negative) applied to a residential building during an active disaster.
        /// EmergencyShelter coverage keeps residents calm and protected.
        /// </summary>
        public int HappinessPenalty(in BuildingEntity building, ContinuousHeightmap terrain)
        {
            if (ActiveDisaster == CityDisasterKind.None) return 0;
            bool sheltered = IsProtectedByShelter(building.Footprint.Center);
            bool affected = IsBuildingAffected(in building, terrain);
            if (affected)
            {
                if (ActiveDisaster == CityDisasterKind.FlashFlood)
                    return sheltered ? -5 : -22;
                return sheltered ? -6 : -26;
            }
            return sheltered ? 0 : -4;
        }

        public bool TriggerFlashFlood(Vec2 focus, float radius = DefaultFlashFloodRadius,
            int durationTicks = DefaultFlashFloodDuration, BuildingManagerV2 buildings = null,
            ContinuousHeightmap terrain = null)
        {
            if (durationTicks <= 0 || radius <= 0f || !float.IsFinite(focus.X) || !float.IsFinite(focus.Z))
                return false;

            _burningBuildings.Clear();
            PrimaryFireBuilding = default;
            PendingFireDispatchBuilding = default;
            ActiveDisaster = CityDisasterKind.FlashFlood;
            TotalDurationTicks = durationTicks;
            RemainingTicks = durationTicks;
            FocusPosition = focus;
            Radius = radius;
            SpreadStage = 0;
            LocalWaterLevelBoost = MaxFloodWaterBoost * 0.45f;
            PendingStartedDisaster = CityDisasterKind.FlashFlood;
            PendingEndedDisaster = CityDisasterKind.None;
            PendingFocusPosition = focus;
            RefreshShelters(buildings);
            UpdateImpactCounts(buildings, terrain);
            return true;
        }

        public bool TriggerIndustrialWildfire(EntityId targetBuilding, BuildingManagerV2 buildings,
            float radius = DefaultWildfireRadius, int durationTicks = DefaultWildfireDuration)
        {
            if (buildings == null || !targetBuilding.IsValid || !buildings.TryGet(targetBuilding, out var b) ||
                durationTicks <= 0 || radius <= 0f)
                return false;

            _burningBuildings.Clear();
            _burningBuildings.Add(targetBuilding);
            PrimaryFireBuilding = targetBuilding;
            PendingFireDispatchBuilding = targetBuilding;
            ActiveDisaster = CityDisasterKind.IndustrialWildfire;
            TotalDurationTicks = durationTicks;
            RemainingTicks = durationTicks;
            FocusPosition = b.Footprint.Center;
            Radius = radius;
            LocalWaterLevelBoost = 0f;
            SpreadStage = 0;
            PendingStartedDisaster = CityDisasterKind.IndustrialWildfire;
            PendingEndedDisaster = CityDisasterKind.None;
            PendingFocusPosition = FocusPosition;
            RefreshShelters(buildings);
            UpdateImpactCounts(buildings, buildings.Terrain);
            return true;
        }

        public void StopDisaster()
        {
            if (ActiveDisaster != CityDisasterKind.None)
            {
                PendingEndedDisaster = ActiveDisaster;
                PendingFocusPosition = FocusPosition;
            }
            ActiveDisaster = CityDisasterKind.None;
            RemainingTicks = 0;
            TotalDurationTicks = 0;
            Radius = 0f;
            LocalWaterLevelBoost = 0f;
            SpreadStage = 0;
            AffectedBuildingCount = 0;
            ProtectedBuildingCount = 0;
            PrimaryFireBuilding = default;
            PendingFireDispatchBuilding = default;
            _burningBuildings.Clear();
        }

        /// <summary>
        /// Notifies the disaster system that emergency responders (fire engine / helicopter)
        /// extinguished a burning building. When all burning sites are extinguished, the wildfire ends early.
        /// </summary>
        public bool NotifyFireExtinguished(EntityId buildingId)
        {
            if (ActiveDisaster != CityDisasterKind.IndustrialWildfire || !buildingId.IsValid)
                return false;
            bool removed = false;
            for (int i = _burningBuildings.Count - 1; i >= 0; i--)
            {
                if (_burningBuildings[i] == buildingId)
                {
                    _burningBuildings.RemoveAt(i);
                    removed = true;
                }
            }
            if (!removed) return false;

            if (_burningBuildings.Count == 0)
            {
                StopDisaster();
                CooldownTicks = AutoCooldownMin + (int)(NextUInt() % AutoCooldownSpan);
                return true;
            }

            PrimaryFireBuilding = _burningBuildings[0];
            PendingFireDispatchBuilding = PrimaryFireBuilding;
            return true;
        }

        public bool TryConsumeNotification(out CityDisasterKind started, out CityDisasterKind ended, out Vec2 focus)
        {
            started = PendingStartedDisaster;
            ended = PendingEndedDisaster;
            focus = PendingFocusPosition;
            if (started == CityDisasterKind.None && ended == CityDisasterKind.None)
                return false;
            PendingStartedDisaster = CityDisasterKind.None;
            PendingEndedDisaster = CityDisasterKind.None;
            return true;
        }

        public bool TryConsumeFireDispatchTarget(out EntityId buildingId)
        {
            buildingId = PendingFireDispatchBuilding;
            if (!buildingId.IsValid) return false;
            PendingFireDispatchBuilding = default;
            return true;
        }

        public void Reset()
        {
            ActiveDisaster = CityDisasterKind.None;
            RemainingTicks = 0;
            TotalDurationTicks = 0;
            CooldownTicks = InitialAutoCooldown;
            FocusPosition = default;
            Radius = 0f;
            LocalWaterLevelBoost = 0f;
            SpreadStage = 0;
            AffectedBuildingCount = 0;
            ProtectedBuildingCount = 0;
            PrimaryFireBuilding = default;
            PendingStartedDisaster = CityDisasterKind.None;
            PendingEndedDisaster = CityDisasterKind.None;
            PendingFocusPosition = default;
            PendingFireDispatchBuilding = default;
            _burningBuildings.Clear();
            RefreshShelters(null);
        }

        public SavedCityDisaster Capture()
        {
            // A disabled, inactive system has no disaster state to save.
            if (!Enabled && ActiveDisaster == CityDisasterKind.None)
                return default;

            SavedId[] burningBuildings = _burningBuildings.Count == 0 ? null : new SavedId[_burningBuildings.Count];
            for (int i = 0; i < _burningBuildings.Count; i++)
                burningBuildings[i] = new SavedId(_burningBuildings[i]);

            return new SavedCityDisaster
            {
                ActiveDisaster = (int)ActiveDisaster,
                RemainingTicks = RemainingTicks,
                TotalDurationTicks = TotalDurationTicks,
                CooldownTicks = CooldownTicks,
                RngState = _rngState,
                FocusX = CitySnapshotV2.Quantize(FocusPosition.X),
                FocusZ = CitySnapshotV2.Quantize(FocusPosition.Z),
                Radius = CitySnapshotV2.Quantize(Radius),
                FloodWaterBoost = CitySnapshotV2.Quantize(LocalWaterLevelBoost),
                SpreadStage = SpreadStage,
                AffectedCount = AffectedBuildingCount,
                ProtectedCount = ProtectedBuildingCount,
                PrimaryFireBuilding = new SavedId(PrimaryFireBuilding),
                BurningBuildings = burningBuildings
            };
        }

        public void Restore(bool enabled, SavedCityDisaster saved, uint fallbackSeed = 1337u)
        {
            Enabled = enabled;
            if (!enabled && saved.ActiveDisaster == 0 && saved.RngState == 0u)
            {
                Reset();
                _rngState = fallbackSeed ^ DefaultSeedXor;
                if (_rngState == 0u) _rngState = DefaultSeedXor;
                return;
            }

            ActiveDisaster = saved.ActiveDisaster >= 0 && saved.ActiveDisaster <= (int)CityDisasterKind.IndustrialWildfire
                ? (CityDisasterKind)saved.ActiveDisaster
                : CityDisasterKind.None;
            TotalDurationTicks = ActiveDisaster == CityDisasterKind.None ? 0 : Math.Max(1, saved.TotalDurationTicks);
            RemainingTicks = ActiveDisaster == CityDisasterKind.None ? 0 : Math.Clamp(saved.RemainingTicks, 0, TotalDurationTicks);
            CooldownTicks = Math.Max(0, saved.CooldownTicks);
            _rngState = saved.RngState != 0u ? saved.RngState : (fallbackSeed ^ DefaultSeedXor);
            if (_rngState == 0u) _rngState = DefaultSeedXor;
            FocusPosition = float.IsFinite(saved.FocusX) && float.IsFinite(saved.FocusZ)
                ? new Vec2(saved.FocusX, saved.FocusZ)
                : default;
            Radius = float.IsFinite(saved.Radius) && saved.Radius > 0f ? saved.Radius : 0f;
            LocalWaterLevelBoost = ActiveDisaster == CityDisasterKind.FlashFlood && float.IsFinite(saved.FloodWaterBoost)
                ? Math.Clamp(saved.FloodWaterBoost, 0f, MaxFloodWaterBoost)
                : 0f;
            SpreadStage = Math.Max(0, saved.SpreadStage);
            AffectedBuildingCount = Math.Max(0, saved.AffectedCount);
            ProtectedBuildingCount = Math.Max(0, saved.ProtectedCount);

            _burningBuildings.Clear();
            PrimaryFireBuilding = default;
            if (ActiveDisaster == CityDisasterKind.IndustrialWildfire)
            {
                var fires = saved.BurningBuildings;
                if (fires != null)
                {
                    for (int i = 0; i < fires.Length && _burningBuildings.Count < MaxBurningBuildings; i++)
                    {
                        EntityId id = fires[i].Value;
                        if (id.IsValid && !IsBuildingBurning(id)) _burningBuildings.Add(id);
                    }
                }
                if (_burningBuildings.Count == 0 && saved.PrimaryFireBuilding.Value.IsValid)
                    _burningBuildings.Add(saved.PrimaryFireBuilding.Value);
                if (_burningBuildings.Count > 0) PrimaryFireBuilding = _burningBuildings[0];
            }

            PendingStartedDisaster = CityDisasterKind.None;
            PendingEndedDisaster = CityDisasterKind.None;
            PendingFocusPosition = default;
            PendingFireDispatchBuilding = default;
            RefreshShelters(null);
        }

        public void Step(long tickCount, int population, CityEventKind activeEvent,
            BuildingManagerV2 buildings, ContinuousHeightmap terrain)
        {
            RefreshShelters(buildings);

            if (!Enabled)
            {
                if (ActiveDisaster != CityDisasterKind.None)
                    StopDisaster();
                return;
            }

            if (ActiveDisaster != CityDisasterKind.None)
            {
                StepActiveDisaster(buildings, terrain);
                return;
            }

            if (population < MinAutoPopulation || tickCount < InitialAutoCooldown)
                return;

            if (CooldownTicks > 0)
            {
                // Heavy rainstorm accelerates flash-flood buildup.
                int decrement = activeEvent == CityEventKind.Storm ? 3 : 1;
                CooldownTicks = Math.Max(0, CooldownTicks - decrement);
                if (CooldownTicks > 0) return;
            }

            if (activeEvent == CityEventKind.Storm && TryFindFloodFocus(buildings, terrain, out var stormFocus))
            {
                TriggerFlashFlood(stormFocus, DefaultFlashFloodRadius, DefaultFlashFloodDuration, buildings, terrain);
                return;
            }

            bool tryWildfireFirst = (NextUInt() & 1u) == 0u;
            if (tryWildfireFirst && TryFindWildfireTarget(buildings, out var fireTarget))
            {
                TriggerIndustrialWildfire(fireTarget, buildings, DefaultWildfireRadius, DefaultWildfireDuration);
                return;
            }

            if (TryFindFloodFocus(buildings, terrain, out var floodFocus))
            {
                TriggerFlashFlood(floodFocus, DefaultFlashFloodRadius, DefaultFlashFloodDuration, buildings, terrain);
                return;
            }

            if (TryFindWildfireTarget(buildings, out var fallbackFire))
            {
                TriggerIndustrialWildfire(fallbackFire, buildings, DefaultWildfireRadius, DefaultWildfireDuration);
                return;
            }

            CooldownTicks = 40;
        }

        private void StepActiveDisaster(BuildingManagerV2 buildings, ContinuousHeightmap terrain)
        {
            RemainingTicks--;
            if (RemainingTicks <= 0)
            {
                StopDisaster();
                CooldownTicks = AutoCooldownMin + (int)(NextUInt() % AutoCooldownSpan);
                return;
            }

            if (ActiveDisaster == CityDisasterKind.FlashFlood)
            {
                LocalWaterLevelBoost = MaxFloodWaterBoost * ActiveIntensity;
                UpdateImpactCounts(buildings, terrain);
                return;
            }

            if (ActiveDisaster == CityDisasterKind.IndustrialWildfire)
            {
                // Prune any demolished buildings from the burning list.
                if (buildings != null)
                {
                    for (int i = _burningBuildings.Count - 1; i >= 0; i--)
                    {
                        if (!buildings.TryGet(_burningBuildings[i], out _))
                            _burningBuildings.RemoveAt(i);
                    }
                }

                if (_burningBuildings.Count == 0)
                {
                    StopDisaster();
                    CooldownTicks = AutoCooldownMin + (int)(NextUInt() % AutoCooldownSpan);
                    return;
                }
                PrimaryFireBuilding = _burningBuildings[0];

                int elapsed = Math.Max(0, TotalDurationTicks - RemainingTicks);
                int targetStage = elapsed / WildfireSpreadIntervalTicks;
                if (targetStage > SpreadStage && _burningBuildings.Count < MaxBurningBuildings)
                {
                    SpreadStage = targetStage;
                    if (TrySpreadWildfire(buildings, out var newlyIgnited))
                    {
                        _burningBuildings.Add(newlyIgnited);
                        PendingFireDispatchBuilding = newlyIgnited;
                    }
                }
                UpdateImpactCounts(buildings, terrain);
            }
        }

        private bool TrySpreadWildfire(BuildingManagerV2 buildings, out EntityId candidate)
        {
            candidate = default;
            if (buildings == null || _burningBuildings.Count == 0) return false;

            float maxDistSq = WildfireSpreadRadius * WildfireSpreadRadius;
            float bestDistSq = float.PositiveInfinity;
            buildings.CopyIds(_scratchIds);

            for (int i = 0; i < _scratchIds.Count; i++)
            {
                var id = _scratchIds[i];
                if (IsBuildingBurning(id) || !buildings.TryGet(id, out var b)) continue;
                if (b.ParentBuildingId.IsValid || b.Level == 0 || b.Model == BuildingModel.EmergencyShelter) continue;
                if (b.Type is not (CellType.Industrial or CellType.Commercial or CellType.Residential)) continue;

                // Sheltered buildings resist fire spread on odd spread stages.
                if ((SpreadStage & 1) == 1 && IsProtectedByShelter(b.Footprint.Center)) continue;

                for (int j = 0; j < _burningBuildings.Count; j++)
                {
                    if (!buildings.TryGet(_burningBuildings[j], out var src)) continue;
                    float distSq = Vec2.DistanceSq(src.Footprint.Center, b.Footprint.Center);
                    if (distSq <= maxDistSq && distSq < bestDistSq)
                    {
                        bestDistSq = distSq;
                        candidate = id;
                    }
                }
            }
            return candidate.IsValid;
        }

        private void UpdateImpactCounts(BuildingManagerV2 buildings, ContinuousHeightmap terrain)
        {
            AffectedBuildingCount = 0;
            ProtectedBuildingCount = 0;
            if (buildings == null || ActiveDisaster == CityDisasterKind.None) return;

            buildings.CopyIds(_scratchIds);
            for (int i = 0; i < _scratchIds.Count; i++)
            {
                if (!buildings.TryGet(_scratchIds[i], out var b)) continue;
                if (b.ParentBuildingId.IsValid || b.Level == 0 || b.Model == BuildingModel.EmergencyShelter) continue;
                if (!IsBuildingAffected(in b, terrain)) continue;
                AffectedBuildingCount++;
                if (IsProtectedByShelter(b.Footprint.Center))
                    ProtectedBuildingCount++;
            }
        }

        private bool TryFindFloodFocus(BuildingManagerV2 buildings, ContinuousHeightmap terrain, out Vec2 focus)
        {
            focus = default;
            if (buildings == null || terrain == null) return false;
            buildings.CopyIds(_scratchIds);
            float lowestMargin = float.PositiveInfinity;
            bool found = false;
            for (int i = 0; i < _scratchIds.Count; i++)
            {
                if (!buildings.TryGet(_scratchIds[i], out var b)) continue;
                if (b.ParentBuildingId.IsValid || b.Level == 0 || b.Model == BuildingModel.EmergencyShelter) continue;
                var center = b.Footprint.Center;
                float waterY = terrain.SampleWaterElevation(center.X, center.Z);
                float margin = terrain.SampleHeight(center.X, center.Z) - waterY;
                if (margin <= FloodLowlandElevationThreshold && margin < lowestMargin)
                {
                    lowestMargin = margin;
                    focus = center;
                    found = true;
                }
            }
            return found;
        }

        private bool TryFindWildfireTarget(BuildingManagerV2 buildings, out EntityId target)
        {
            target = default;
            if (buildings == null) return false;
            buildings.CopyIds(_scratchIds);
            int industrialSeen = 0;
            EntityId industrialPick = default;
            int fallbackSeen = 0;
            EntityId fallbackPick = default;

            for (int i = 0; i < _scratchIds.Count; i++)
            {
                var id = _scratchIds[i];
                if (!buildings.TryGet(id, out var b)) continue;
                if (b.ParentBuildingId.IsValid || b.Level == 0 || b.Model == BuildingModel.EmergencyShelter) continue;
                if (b.Type == CellType.Industrial)
                {
                    industrialSeen++;
                    if ((NextUInt() % (uint)industrialSeen) == 0u)
                        industrialPick = id;
                }
                else if (b.Type is CellType.Commercial or CellType.Residential)
                {
                    fallbackSeen++;
                    if ((NextUInt() % (uint)fallbackSeen) == 0u)
                        fallbackPick = id;
                }
            }

            if (industrialPick.IsValid)
            {
                target = industrialPick;
                return true;
            }
            if (fallbackPick.IsValid)
            {
                target = fallbackPick;
                return true;
            }
            return false;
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
