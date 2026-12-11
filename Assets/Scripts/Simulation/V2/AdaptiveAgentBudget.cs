using System;

namespace XCity.V2
{
    public readonly struct AgentRenderBudget
    {
        public readonly int MaxVisibleVehicles;
        public readonly int MaxVisibleCitizens;
        public readonly float VehicleCullDistance;
        public readonly float VehicleCullDistanceSq;
        public readonly float CitizenCullDistance;
        public readonly float CitizenCullDistanceSq;
        public readonly int VehicleSampleStride;
        public readonly int CitizenSampleStride;
        public readonly bool DrawVehicleLights;

        public AgentRenderBudget(
            int maxVisibleVehicles,
            int maxVisibleCitizens,
            float vehicleCullDistance,
            float citizenCullDistance,
            int vehicleSampleStride,
            int citizenSampleStride,
            bool drawVehicleLights)
        {
            MaxVisibleVehicles = maxVisibleVehicles;
            MaxVisibleCitizens = maxVisibleCitizens;
            VehicleCullDistance = vehicleCullDistance;
            VehicleCullDistanceSq = vehicleCullDistance * vehicleCullDistance;
            CitizenCullDistance = citizenCullDistance;
            CitizenCullDistanceSq = citizenCullDistance * citizenCullDistance;
            VehicleSampleStride = vehicleSampleStride < 1 ? 1 : vehicleSampleStride;
            CitizenSampleStride = citizenSampleStride < 1 ? 1 : citizenSampleStride;
            DrawVehicleLights = drawVehicleLights;
        }
    }

    // Pure C# adaptive culling and render budget calculator for 100K+ megacities on mobile/tablet GPUs.
    // Keeps per-frame instancing matrices and dynamic headlight meshes bounded with zero allocations.
    public static class AdaptiveAgentBudget
    {
        public const float CloseCameraDistance = 140f;
        public const float MediumCameraDistance = 280f;
        public const float OverviewCameraDistance = 460f;
        public const float CitizenHideDistance = 320f;
        public const float LightsCullDistance = 300f;

        public const int MegacityTier1Population = 20_000;
        public const int MegacityTier2Population = 50_000;
        public const int MegacityTier3Population = 100_000;

        public static readonly AgentRenderBudget Unlimited = new AgentRenderBudget(
            int.MaxValue, int.MaxValue, 100_000f, 100_000f, 1, 1, true);

        public static AgentRenderBudget Evaluate(
            float cameraDistance,
            int population,
            int activeVehicleCount,
            int activeCitizenCount,
            int graphicsLevel = 2,
            float detailScale = 1f)
        {
            if (cameraDistance <= 0f)
                return Unlimited;

            float qualityScale = graphicsLevel switch
            {
                0 => 0.55f,
                1 => 0.75f,
                2 => 1.00f,
                _ => 1.25f
            };

            // Base caps and cull radii by camera zoom tier.
            int baseVehicles;
            int baseCitizens;
            float vehicleCullDist;
            float citizenCullDist;
            int vehicleStride = 1;
            int citizenStride = 1;

            if (cameraDistance < CloseCameraDistance)
            {
                baseVehicles = 1600;
                baseCitizens = 900;
                vehicleCullDist = 340f;
                citizenCullDist = 200f;
            }
            else if (cameraDistance < MediumCameraDistance)
            {
                baseVehicles = 1200;
                baseCitizens = 520;
                vehicleCullDist = 480f;
                citizenCullDist = 230f;
                if (activeCitizenCount > 600) citizenStride = 2;
            }
            else if (cameraDistance < OverviewCameraDistance)
            {
                baseVehicles = 820;
                baseCitizens = cameraDistance >= CitizenHideDistance ? 0 : 220;
                vehicleCullDist = 660f;
                citizenCullDist = 190f;
                vehicleStride = activeVehicleCount > 1200 ? 2 : 1;
                citizenStride = 3;
            }
            else
            {
                baseVehicles = 480;
                baseCitizens = 0;
                vehicleCullDist = 920f;
                citizenCullDist = 0f;
                vehicleStride = activeVehicleCount > 2400 ? 4 : (activeVehicleCount > 900 ? 3 : 2);
                citizenStride = 4;
            }

            // Megacity population pressure smoothly tightens caps and increases stride when zoomed out.
            float popScale = 1f;
            if (population >= MegacityTier3Population)
            {
                popScale = 0.72f;
                if (cameraDistance >= MediumCameraDistance && vehicleStride < 3) vehicleStride++;
                if (cameraDistance >= CloseCameraDistance && citizenStride < 4) citizenStride++;
            }
            else if (population >= MegacityTier2Population)
            {
                popScale = 0.82f;
                if (cameraDistance >= OverviewCameraDistance && vehicleStride < 3) vehicleStride++;
            }
            else if (population >= MegacityTier1Population)
            {
                popScale = 0.90f;
            }

            int maxVehicles = Math.Max(120, (int)(baseVehicles * qualityScale * popScale));
            int maxCitizens = baseCitizens == 0 ? 0 : Math.Max(40, (int)(baseCitizens * qualityScale * popScale));

            // If active fleet vastly exceeds our draw budget, raise deterministic stride so coverage stays evenly spread across the city.
            if (activeVehicleCount > maxVehicles * 2)
            {
                int neededStride = (activeVehicleCount + maxVehicles - 1) / maxVehicles;
                if (neededStride > vehicleStride) vehicleStride = Math.Min(6, neededStride);
            }
            if (maxCitizens > 0 && activeCitizenCount > maxCitizens * 2)
            {
                int neededStride = (activeCitizenCount + maxCitizens - 1) / maxCitizens;
                if (neededStride > citizenStride) citizenStride = Math.Min(6, neededStride);
            }

            detailScale = Math.Clamp(detailScale, 0.75f, 2.2f);
            bool drawLights = cameraDistance < LightsCullDistance && graphicsLevel > 0;
            return new AgentRenderBudget(
                maxVehicles,
                maxCitizens,
                vehicleCullDist * detailScale,
                citizenCullDist * detailScale,
                vehicleStride,
                citizenStride,
                drawLights);
        }

        // Deterministic, allocation-free per-agent culling & decimation check.
        public static bool ShouldRenderAgent(
            int agentIdIndex,
            float dx,
            float dz,
            float maxDistanceSq,
            int sampleStride,
            int alreadyDrawn,
            int maxBudget)
        {
            if (alreadyDrawn >= maxBudget) return false;
            if (dx * dx + dz * dz > maxDistanceSq) return false;
            if (sampleStride > 1 && ((agentIdIndex & 0x7FFFFFFF) % sampleStride) != 0) return false;
            return true;
        }
    }
}
