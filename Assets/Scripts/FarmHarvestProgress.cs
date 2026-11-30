using System;

namespace XCity
{
    internal enum CropGrowthStage : byte
    {
        Prepared = 0,
        Seedling = 1,
        Growing = 2,
        Ripe = 3,
        Harvested = 4
    }

    internal enum HarvestPhase : byte
    {
        Idle,
        ApproachingField,
        HarvestingRow,
        HeadlandTurn,
        UnloadingToTrailer,
        Completed,
        Cancelled
    }

    /// <summary>
    /// Pure C# crop growth & row-by-row harvester state machine for Rice and Leafy Vegetables.
    /// Drives visual stages, cutter/reel/conveyor states, and warehouse crate/sack stock tiers
    /// without mutating simulation economy or inventory.
    /// </summary>
    internal sealed class FarmHarvestCycle
    {
        public int RowCount { get; private set; }
        public int CurrentRow { get; private set; }
        public float RowProgress { get; private set; }
        public HarvestPhase Phase { get; private set; } = HarvestPhase.Idle;
        public bool IsRice { get; private set; }
        public float PhaseElapsed { get; private set; }
        public float PhaseDuration { get; private set; }

        public bool IsActive => Phase != HarvestPhase.Idle && Phase != HarvestPhase.Completed && Phase != HarvestPhase.Cancelled;
        public bool ReelOrConveyorActive => Phase == HarvestPhase.HarvestingRow;
        public bool HeaderLowered => Phase == HarvestPhase.HarvestingRow;
        public bool IsUnloading => Phase == HarvestPhase.UnloadingToTrailer;

        public float HarvestedFraction
        {
            get
            {
                if (RowCount <= 0 || Phase == HarvestPhase.Idle || Phase == HarvestPhase.ApproachingField) return 0f;
                if (Phase == HarvestPhase.UnloadingToTrailer || Phase == HarvestPhase.Completed) return 1f;
                float doneRows = CurrentRow + (Phase == HarvestPhase.HarvestingRow ? RowProgress : 1f);
                return Clamp01(doneRows / RowCount);
            }
        }

        public static CropGrowthStage StageFromProgress(float normalizedProgress)
        {
            float p = Clamp01(normalizedProgress);
            if (p < 0.18f) return CropGrowthStage.Prepared;
            if (p < 0.42f) return CropGrowthStage.Seedling;
            if (p < 0.70f) return CropGrowthStage.Growing;
            if (p < 0.92f) return CropGrowthStage.Ripe;
            return CropGrowthStage.Harvested;
        }

        public static CropGrowthStage StageForPlotSeed(uint seed)
        {
            // Weighted toward lush growing & golden ripe crops with natural prepared/harvested plots.
            uint bucket = seed % 10u;
            if (bucket == 0u) return CropGrowthStage.Prepared;
            if (bucket <= 2u) return CropGrowthStage.Seedling;
            if (bucket <= 5u) return CropGrowthStage.Growing;
            if (bucket <= 8u) return CropGrowthStage.Ripe;
            return CropGrowthStage.Harvested;
        }

        /// <summary>
        /// Maps warehouse stock to 5 discrete visual crate/sack pile tiers (0..4)
        /// to avoid per-unit mesh rebuilds.
        /// </summary>
        public static int WarehouseStockTier(int stock, int capacity)
        {
            if (stock <= 0 || capacity <= 0) return 0;
            float ratio = (float)stock / capacity;
            if (ratio < 0.25f) return 1;
            if (ratio < 0.55f) return 2;
            if (ratio < 0.85f) return 3;
            return 4;
        }

        public void Start(bool isRice, int rowCount)
        {
            IsRice = isRice;
            RowCount = Math.Max(1, rowCount);
            CurrentRow = 0;
            RowProgress = 0f;
            EnterPhase(HarvestPhase.ApproachingField, 0.8f);
        }

        public void Cancel()
        {
            if (Phase == HarvestPhase.Idle || Phase == HarvestPhase.Cancelled) return;
            Phase = HarvestPhase.Cancelled;
            PhaseElapsed = 0f;
            PhaseDuration = 0f;
        }

        public void Advance(float dt, bool fieldValid, bool warehouseValid)
        {
            if (!IsActive) return;
            if (!fieldValid || !warehouseValid)
            {
                Cancel();
                return;
            }
            if (dt <= 0f) return;

            float remaining = dt;
            while (remaining > 0f && IsActive)
            {
                float needed = PhaseDuration - PhaseElapsed;
                if (remaining < needed)
                {
                    PhaseElapsed += remaining;
                    remaining = 0f;
                }
                else
                {
                    remaining -= needed;
                    PhaseElapsed = PhaseDuration;
                    CompletePhase();
                }
                if (Phase == HarvestPhase.HarvestingRow)
                    RowProgress = PhaseDuration > 0f ? Clamp01(PhaseElapsed / PhaseDuration) : 1f;
            }
        }

        private void EnterPhase(HarvestPhase phase, float duration)
        {
            Phase = phase;
            PhaseElapsed = 0f;
            PhaseDuration = duration;
            if (phase == HarvestPhase.HarvestingRow) RowProgress = 0f;
        }

        private void CompletePhase()
        {
            switch (Phase)
            {
                case HarvestPhase.ApproachingField:
                    EnterPhase(HarvestPhase.HarvestingRow, IsRice ? 1.4f : 1.2f);
                    break;
                case HarvestPhase.HarvestingRow:
                    RowProgress = 1f;
                    if (CurrentRow + 1 < RowCount)
                        EnterPhase(HarvestPhase.HeadlandTurn, 0.7f);
                    else
                        EnterPhase(HarvestPhase.UnloadingToTrailer, 1.1f);
                    break;
                case HarvestPhase.HeadlandTurn:
                    CurrentRow++;
                    EnterPhase(HarvestPhase.HarvestingRow, IsRice ? 1.4f : 1.2f);
                    break;
                case HarvestPhase.UnloadingToTrailer:
                    Phase = HarvestPhase.Completed;
                    break;
            }
        }

        private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    }
}
