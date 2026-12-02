using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace XCity
{
    internal sealed class ConstructionSystem : IDisposable
    {
        private const float BuildDuration = 3.2f;

        private static readonly Color32 DirtSlab = new Color32(158, 148, 132, 255);
        private static readonly Color32 ConcreteCore = new Color32(175, 178, 182, 255);
        private static readonly Color32 ConcreteSlab = new Color32(198, 200, 202, 255);
        private static readonly Color32 RebarSteel = new Color32(82, 86, 92, 255);
        private static readonly Color32 ScaffoldMetal = new Color32(190, 178, 154, 255);
        private static readonly Color32 SafetyNet = new Color32(58, 148, 152, 255);
        private static readonly Color32 CraneYellow = new Color32(236, 178, 36, 255);
        private static readonly Color32 CraneCab = new Color32(242, 242, 238, 255);
        private static readonly Color32 BrickRed = new Color32(182, 78, 58, 255);
        private static readonly Color32 TimberTan = new Color32(168, 124, 76, 255);
        private static readonly Color32 BarrierOrange = new Color32(235, 112, 36, 255);
        private static readonly Color32 WorkerVest = new Color32(238, 132, 34, 255);
        private static readonly Color32 WorkerPants = new Color32(48, 76, 126, 255);
        private static readonly Color32 WorkerSkin = new Color32(228, 184, 148, 255);
        private static readonly Color32 HardHatYellow = new Color32(246, 206, 44, 255);

        private sealed class Site
        {
            public int X;
            public int Z;
            public float Progress;
            public CityCell TargetCell;
            public ConstructionEnvelope Envelope;
            public float Phase;
        }

        private readonly CitySimulation _city;
        private readonly BuildingChunkRenderer _buildingRenderer;
        private readonly float _cellSize;
        private readonly CellType[,] _knownTypes = new CellType[CitySimulation.GridSize, CitySimulation.GridSize];
        private readonly int[,] _knownLevels = new int[CitySimulation.GridSize, CitySimulation.GridSize];
        private readonly bool[,] _activeMap = new bool[CitySimulation.GridSize, CitySimulation.GridSize];
        private readonly List<Site> _sites = new List<Site>(32);
        private readonly MeshBuilder _builder = new MeshBuilder();

        private readonly GameObject _go;
        private readonly Mesh _mesh;
        private float _animTime;
        private bool _meshDirty;

        public ConstructionSystem(
            CitySimulation city,
            BuildingChunkRenderer buildingRenderer,
            float cellSize,
            Material material,
            Transform parent)
        {
            _city = city;
            _buildingRenderer = buildingRenderer;
            _cellSize = cellSize;

            foreach (int index in _city.OccupiedIndices)
            {
                int x = index / CitySimulation.GridSize;
                int z = index % CitySimulation.GridSize;
                CityCell cell = _city.GetCell(x, z);
                _knownTypes[x, z] = cell.Type;
                _knownLevels[x, z] = cell.Level;
            }

            _mesh = new Mesh { name = "ConstructionSites" };
            _mesh.MarkDynamic();

            _go = new GameObject("ConstructionSites");
            _go.transform.SetParent(parent, false);
            _go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            MeshRenderer renderer = _go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.On;
            renderer.receiveShadows = true;

            _buildingRenderer.SetConstructionFilter(IsUnderConstruction);
            _city.CellChanged += OnCellChanged;
        }

        public int ActiveSiteCount => _sites.Count;

        public bool IsSiteActive(int x, int z) => _activeMap[x, z];

        private bool IsUnderConstruction(int x, int z) => _activeMap[x, z];

        private void OnCellChanged(int x, int z)
        {
            CellType prevType = _knownTypes[x, z];
            int prevLevel = _knownLevels[x, z];
            CityCell cell = _city.GetCell(x, z);
            _knownTypes[x, z] = cell.Type;
            _knownLevels[x, z] = cell.Level;

            bool plannedCompletion = cell.IsPlannedZone && prevLevel == 0;
            bool built = !cell.IsBuildingPart &&
                         ((IsZone(cell.Type) && !plannedCompletion && cell.Level > 0 && (cell.Type != prevType || cell.Level > prevLevel)) ||
                          (cell.Type == CellType.PowerPlant && prevType != CellType.PowerPlant));

            if (built)
            {
                StartOrResetSite(x, z, cell, 0f);
                return;
            }

            if (_activeMap[x, z])
            {
                RemoveSiteAt(x, z);
                _buildingRenderer.RefreshCell(x, z);
            }
        }

        private void StartOrResetSite(int x, int z, CityCell cell, float initialProgress)
        {
            Site existing = null;
            for (int i = 0; i < _sites.Count; i++)
            {
                if (_sites[i].X == x && _sites[i].Z == z)
                {
                    existing = _sites[i];
                    break;
                }
            }

            if (existing == null)
            {
                existing = new Site { X = x, Z = z };
                _sites.Add(existing);
            }

            existing.Progress = initialProgress;
            existing.TargetCell = cell;
            existing.Envelope = MeasureSiteEnvelope(x, z, cell);
            existing.Phase = (BuildingMeshFactory.Hash(x, z, 31) & 255u) / 255f * 6.283f;

            _activeMap[x, z] = true;
            _meshDirty = true;
            _buildingRenderer.RefreshCell(x, z);
        }

        private ConstructionEnvelope MeasureSiteEnvelope(int x, int z, CityCell cell)
        {
            if (_buildingRenderer.TryMeasureBuilding(x, z, cell, out ConstructionEnvelope measured))
                return measured;

            Vector3 origin = new Vector3(
                (x + 0.5f) * _cellSize,
                CityChunkRenderer.LotTopY(x, z),
                (z + 0.5f) * _cellSize);
            int turns = BuildingChunkRenderer.PickQuarterTurns(_city, x, z);
            float height = Mathf.Max(0.4f, cell.Height);
            return new ConstructionEnvelope(
                origin, _cellSize, _cellSize,
                _cellSize * 0.65f, _cellSize * 0.65f, 0f, 0f,
                height, turns, x, x, z, z);
        }

        private void RemoveSiteAt(int x, int z)
        {
            _activeMap[x, z] = false;
            for (int i = _sites.Count - 1; i >= 0; i--)
            {
                if (_sites[i].X == x && _sites[i].Z == z)
                {
                    _sites.RemoveAt(i);
                    break;
                }
            }
            _meshDirty = true;
        }

        public void SeedPreviewSites()
        {
            var anchors = new (int X, int Z, float Progress)[]
            {
                (7, 7, 0.28f),
                (20, 8, 0.52f),
                (8, 22, 0.72f),
                (14, 10, 0.40f)
            };

            for (int i = 0; i < anchors.Length; i++)
            {
                var anchor = anchors[i];
                if (TryFindDevelopedNear(anchor.X + CitySimulation.LegacyOffset, anchor.Z + CitySimulation.LegacyOffset, out int sx, out int sz, out CityCell cell))
                    StartOrResetSite(sx, sz, cell, anchor.Progress);
            }
        }

        private bool TryFindDevelopedNear(int ax, int az, out int fx, out int fz, out CityCell found)
        {
            for (int r = 0; r <= 3; r++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    for (int dz = -r; dz <= r; dz++)
                    {
                        int x = ax + dx;
                        int z = az + dz;
                        if (x < 0 || z < 0 || x >= CitySimulation.GridSize || z >= CitySimulation.GridSize) continue;
                        if (_activeMap[x, z]) continue;
                        CityCell c = _city.GetCell(x, z);
                        if (!c.IsBuildingPart && ((IsZone(c.Type) && c.Level > 0) || c.Type == CellType.PowerPlant))
                        {
                            fx = x;
                            fz = z;
                            found = c;
                            return true;
                        }
                    }
                }
            }

            fx = 0;
            fz = 0;
            found = default;
            return false;
        }

        public void SetVisible(bool visible)
        {
            if (_go.activeSelf != visible) _go.SetActive(visible);
        }

        public void Update(float dt, bool draw, WorldView view)
        {
            if (dt > 0f) _animTime += dt;

            if (_sites.Count == 0)
            {
                if (_meshDirty)
                {
                    _mesh.Clear();
                    _meshDirty = false;
                }
                return;
            }

            if (dt > 0f)
            {
                for (int i = _sites.Count - 1; i >= 0; i--)
                {
                    Site s = _sites[i];
                    s.Progress += dt / BuildDuration;
                    if (s.Progress >= 1f)
                    {
                        _activeMap[s.X, s.Z] = false;
                        _sites.RemoveAt(i);
                        _buildingRenderer.RefreshCell(s.X, s.Z);
                    }
                }
            }

            if (!draw || _sites.Count == 0)
            {
                if (_meshDirty)
                {
                    _mesh.Clear();
                    _meshDirty = false;
                }
                return;
            }

            _builder.Clear();
            for (int i = 0; i < _sites.Count; i++)
                if (IsSiteVisible(_sites[i].Envelope, view))
                    BuildSiteMesh(_sites[i]);

            _builder.ApplyTo(_mesh);
            _meshDirty = true;
        }

        private static bool IsSiteVisible(in ConstructionEnvelope env, WorldView view) =>
            view.Contains(env.MinCellX, env.MinCellZ) ||
            view.Contains(env.MaxCellX, env.MaxCellZ) ||
            view.Contains(env.MinCellX, env.MaxCellZ) ||
            view.Contains(env.MaxCellX, env.MinCellZ);

        private void BuildSiteMesh(Site s)
        {
            ConstructionEnvelope env = s.Envelope;
            int firstVertex = _builder.VertexCount;
            _builder.SetFrame(env.Origin, env.QuarterTurns);

            const float baseY = 0.04f;
            float lotW = Mathf.Max(3.2f, env.LotWidth);
            float lotD = Mathf.Max(3.2f, env.LotDepth);
            float padW = lotW - 0.30f;
            float padD = lotD - 0.30f;
            _builder.AddBox(new Vector3(0f, 0.02f, 0f), new Vector3(padW, 0.04f, padD), DirtSlab, DirtSlab);

            float targetH = Mathf.Max(0.35f, env.Height);
            float t = Mathf.Clamp01(s.Progress);
            float minCurH = Mathf.Min(0.35f, targetH * 0.25f);
            float curH = Mathf.Max(minCurH, targetH * Mathf.SmoothStep(0.08f, 1.0f, t));

            float bodyW = Mathf.Clamp(env.BodyWidth, 1.2f, padW - 0.35f);
            float bodyD = Mathf.Clamp(env.BodyDepth, 1.2f, padD - 0.35f);
            float cx0 = Mathf.Clamp(env.BodyOffsetX, -(padW - bodyW) * 0.45f, (padW - bodyW) * 0.45f);
            float cz0 = Mathf.Clamp(env.BodyOffsetZ, -(padD - bodyD) * 0.45f, (padD - bodyD) * 0.45f);

            float coreW = bodyW * 0.64f;
            float coreD = bodyD * 0.64f;
            float colHalfW = bodyW * 0.44f;
            float colHalfD = bodyD * 0.44f;
            float minBodySpan = Mathf.Min(bodyW, bodyD);
            float colThick = Mathf.Clamp(minBodySpan * 0.068f, 0.14f, 0.34f);

            // Concrete core and corner columns with rebar tips
            _builder.AddBox(new Vector3(cx0, baseY + curH * 0.5f, cz0), new Vector3(coreW, curH, coreD), ConcreteCore, ConcreteSlab);

            float colExtra = Mathf.Clamp(targetH * 0.08f, 0.12f, 0.38f);
            float colH = Mathf.Min(targetH, curH + colExtra);
            float colY = baseY + colH * 0.5f;
            float rebarH = Mathf.Clamp(targetH * 0.06f, 0.10f, 0.28f);
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    float px = cx0 + sx * colHalfW;
                    float pz = cz0 + sz * colHalfD;
                    _builder.AddBox(new Vector3(px, colY, pz), new Vector3(colThick, colH, colThick), ConcreteCore, ConcreteSlab);
                    if (t < 0.94f && colH + rebarH <= targetH + 0.25f)
                        _builder.AddBox(new Vector3(px, baseY + colH + rebarH * 0.5f, pz), new Vector3(0.05f, rebarH, 0.05f), RebarSteel, RebarSteel);
                }
            }

            // Horizontal floor slabs scaled cleanly for both low-rise and skyscrapers
            float floorStep = Mathf.Max(0.85f, targetH / 12f);
            float slabW = bodyW * 0.94f;
            float slabD = bodyD * 0.94f;
            for (float sy = floorStep; sy <= curH; sy += floorStep)
                _builder.AddBox(new Vector3(cx0, baseY + sy, cz0), new Vector3(slabW, 0.08f, slabD), ConcreteSlab, ConcreteSlab);

            // Perimeter scaffolding & safety netting aligned to building footprint and height
            float scaffMargin = 0.22f;
            float scaffHalfW = Mathf.Min(padW * 0.48f, bodyW * 0.5f + scaffMargin);
            float scaffHalfD = Mathf.Min(padD * 0.48f, bodyD * 0.5f + scaffMargin);
            float scaffH = t < 0.88f
                ? Mathf.Min(targetH, curH + Mathf.Clamp(targetH * 0.05f, 0.08f, 0.25f))
                : Mathf.Max(0.20f, curH * (1f - (t - 0.88f) * 5f));

            int postsX = Mathf.Clamp(Mathf.RoundToInt((scaffHalfW * 2f) / 1.4f), 2, 6);
            int postsZ = Mathf.Clamp(Mathf.RoundToInt((scaffHalfD * 2f) / 1.4f), 2, 6);
            for (int ix = 0; ix <= postsX; ix++)
            {
                float fx = Mathf.Lerp(-scaffHalfW, scaffHalfW, ix / (float)postsX);
                _builder.AddBox(new Vector3(cx0 + fx, baseY + scaffH * 0.5f, cz0 + scaffHalfD),
                    new Vector3(0.06f, scaffH, 0.06f), ScaffoldMetal, ScaffoldMetal);
                _builder.AddBox(new Vector3(cx0 + fx, baseY + scaffH * 0.5f, cz0 - scaffHalfD),
                    new Vector3(0.06f, scaffH, 0.06f), ScaffoldMetal, ScaffoldMetal);
            }
            for (int iz = 1; iz < postsZ; iz++)
            {
                float fz = Mathf.Lerp(-scaffHalfD, scaffHalfD, iz / (float)postsZ);
                _builder.AddBox(new Vector3(cx0 + scaffHalfW, baseY + scaffH * 0.5f, cz0 + fz),
                    new Vector3(0.06f, scaffH, 0.06f), ScaffoldMetal, ScaffoldMetal);
                _builder.AddBox(new Vector3(cx0 - scaffHalfW, baseY + scaffH * 0.5f, cz0 + fz),
                    new Vector3(0.06f, scaffH, 0.06f), ScaffoldMetal, ScaffoldMetal);
            }

            float railSpanW = scaffHalfW * 2f + 0.04f;
            float railSpanD = scaffHalfD * 2f + 0.04f;
            for (float ly = floorStep; ly <= scaffH; ly += floorStep)
            {
                _builder.AddBox(new Vector3(cx0, baseY + ly, cz0 + scaffHalfD), new Vector3(railSpanW, 0.05f, 0.05f), ScaffoldMetal, ScaffoldMetal);
                _builder.AddBox(new Vector3(cx0, baseY + ly, cz0 - scaffHalfD), new Vector3(railSpanW, 0.05f, 0.05f), ScaffoldMetal, ScaffoldMetal);
                _builder.AddBox(new Vector3(cx0 + scaffHalfW, baseY + ly, cz0), new Vector3(0.05f, 0.05f, railSpanD), ScaffoldMetal, ScaffoldMetal);
                _builder.AddBox(new Vector3(cx0 - scaffHalfW, baseY + ly, cz0), new Vector3(0.05f, 0.05f, railSpanD), ScaffoldMetal, ScaffoldMetal);
            }

            if (scaffH > 0.6f)
            {
                float netH = scaffH * 0.65f;
                float netY = baseY + netH * 0.5f + 0.15f;
                _builder.AddBox(new Vector3(cx0, netY, cz0 + scaffHalfD + 0.01f),
                    new Vector3(scaffHalfW * 1.92f, netH, 0.03f), SafetyNet, SafetyNet);
                _builder.AddBox(new Vector3(cx0 + scaffHalfW + 0.01f, netY, cz0),
                    new Vector3(0.03f, netH, scaffHalfD * 1.92f), SafetyNet, SafetyNet);
            }

            // Front-edge construction props positioned along the lot perimeter
            float frontZ = Mathf.Min(padD * 0.45f, Mathf.Max(cz0 + scaffHalfD + 0.18f, padD * 0.41f));
            float propSpan = Mathf.Min(padW * 0.34f, 1.8f);
            _builder.AddBox(new Vector3(propSpan, baseY + 0.15f, frontZ), new Vector3(0.55f, 0.30f, 0.38f), BrickRed, BrickRed);
            _builder.AddBox(new Vector3(propSpan * 0.38f, baseY + 0.10f, frontZ + 0.02f), new Vector3(0.65f, 0.20f, 0.32f), TimberTan, TimberTan);
            _builder.AddBox(new Vector3(-propSpan * 0.82f, baseY + 0.24f, frontZ - 0.03f), new Vector3(0.42f, 0.48f, 0.42f), CraneYellow, RebarSteel);
            _builder.AddBox(new Vector3(-propSpan * 0.20f, baseY + 0.16f, Mathf.Min(padD * 0.47f, frontZ + 0.12f)),
                new Vector3(0.80f, 0.32f, 0.10f), BarrierOrange, CraneCab);

            // Animated Tower Crane scaled proportionally to target height and building footprint
            if (targetH >= 1.5f)
            {
                float mastClearance = Mathf.Clamp(targetH * 0.24f, 0.65f, 2.4f);
                float mastH = targetH + mastClearance;
                float mastThick = Mathf.Clamp(0.20f + targetH * 0.012f, 0.20f, 0.44f);
                float mastX = Mathf.Max(-padW * 0.45f, cx0 - scaffHalfW - mastThick * 0.6f);
                float mastZ = Mathf.Max(-padD * 0.45f, cz0 - scaffHalfD - mastThick * 0.6f);
                Vector3 mastBase = new Vector3(mastX, baseY, mastZ);

                _builder.AddBox(new Vector3(mastBase.x, baseY + mastH * 0.5f, mastBase.z),
                    new Vector3(mastThick, mastH, mastThick), CraneYellow, CraneYellow);
                float cabSize = Mathf.Clamp(mastThick * 1.28f, 0.28f, 0.52f);
                _builder.AddBox(new Vector3(mastBase.x + mastThick * 0.72f, baseY + mastH - cabSize * 0.4f, mastBase.z),
                    new Vector3(cabSize, cabSize * 1.1f, cabSize), CraneCab, CraneYellow);

                float diag = Mathf.Sqrt(bodyW * bodyW + bodyD * bodyD);
                float jibLen = Mathf.Max(2.2f, diag * 0.92f);
                float jibThick = Mathf.Clamp(mastThick * 0.72f, 0.15f, 0.30f);
                float counterLen = Mathf.Clamp(jibLen * 0.30f, 0.70f, 1.80f);

                float jibYaw = s.Phase * Mathf.Rad2Deg + Mathf.Sin(_animTime * 1.35f + s.Phase) * 50f;
                Vector3 jibPivot = new Vector3(mastBase.x, baseY + mastH + jibThick * 0.6f, mastBase.z);
                Quaternion jibRot = Quaternion.Euler(0f, jibYaw, 0f);

                // Main jib boom (+Z in jib space) and counterweight arm (-Z)
                AddRotatedBox(jibPivot, jibRot, new Vector3(0f, 0f, jibLen * 0.44f), new Vector3(jibThick, jibThick, jibLen), CraneYellow, CraneYellow);
                AddRotatedBox(jibPivot, jibRot, new Vector3(0f, jibThick * 1.35f, 0f), new Vector3(jibThick * 0.9f, jibThick * 2.1f, jibThick * 0.9f), CraneYellow, CraneYellow);
                AddRotatedBox(jibPivot, jibRot, new Vector3(0f, 0f, -counterLen * 0.55f), new Vector3(jibThick, jibThick * 0.9f, counterLen), CraneYellow, CraneYellow);
                AddRotatedBox(jibPivot, jibRot, new Vector3(0f, -jibThick * 0.35f, -counterLen * 0.90f),
                    new Vector3(jibThick * 1.9f, jibThick * 1.6f, jibThick * 2.0f), ConcreteCore, RebarSteel);

                // Sliding trolley & oscillating hook/load scaled to crane reach and height
                float trolleyMin = jibLen * 0.28f;
                float trolleyMax = jibLen * 0.84f;
                float trolleyDist = Mathf.Lerp(trolleyMin, trolleyMax, 0.5f + 0.5f * Mathf.Sin(_animTime * 0.9f + s.Phase));
                float maxCable = Mathf.Clamp(targetH * 0.35f, 0.45f, 3.2f);
                float minCable = Mathf.Min(0.45f, maxCable * 0.45f);
                float cableLen = Mathf.Lerp(minCable, maxCable, 0.5f + 0.5f * Mathf.Cos(_animTime * 1.6f + s.Phase));

                AddRotatedBox(jibPivot, jibRot, new Vector3(0f, -jibThick * 0.62f, trolleyDist), new Vector3(0.22f, 0.10f, 0.24f), RebarSteel, RebarSteel);
                AddRotatedBox(jibPivot, jibRot, new Vector3(0f, -jibThick * 0.90f - cableLen * 0.5f, trolleyDist), new Vector3(0.03f, cableLen, 0.03f), RebarSteel, RebarSteel);

                Vector3 hookPivot = jibPivot + jibRot * new Vector3(0f, -jibThick * 0.90f - cableLen, trolleyDist);
                float loadSwing = Mathf.Sin(_animTime * 2.4f + s.Phase) * 8f;
                Quaternion loadRot = jibRot * Quaternion.Euler(0f, 0f, loadSwing);
                AddRotatedBox(hookPivot, loadRot, new Vector3(0f, -0.10f, 0f), new Vector3(0.55f, 0.12f, 0.16f), TimberTan, RebarSteel);
            }

            // Two animated on-site construction workers
            float workerGroundZ = Mathf.Min(padD * 0.36f, cz0 + scaffHalfD * 0.72f);
            AddAnimatedWorker(new Vector3(cx0 + Mathf.Min(0.55f, bodyW * 0.25f), baseY, workerGroundZ), 25f, 0);
            float elevatedY = curH >= floorStep ? baseY + floorStep : baseY;
            AddAnimatedWorker(new Vector3(cx0 - Mathf.Min(0.45f, bodyW * 0.22f), elevatedY, cz0 + Mathf.Min(0.70f, bodyD * 0.28f)), -40f, 1);
            if (s.TargetCell.Roadside.Exists)
                _builder.RotateHorizontal(firstVertex, env.Origin, s.TargetCell.Roadside.Facing);
        }

        private void AddAnimatedWorker(Vector3 pos, float facingYaw, int workerIndex)
        {
            Quaternion rootRot = Quaternion.Euler(0f, facingYaw, 0f);
            float hammer = Mathf.Sin(_animTime * 7f + workerIndex * 2f);
            float torsoPitch = 8f + hammer * 6f;
            Quaternion torsoRot = rootRot * Quaternion.Euler(torsoPitch, 0f, 0f);
            Quaternion armRot = rootRot * Quaternion.Euler(-45f + hammer * 35f, 0f, 0f);

            // Legs
            AddRotatedBox(pos, rootRot, new Vector3(-0.045f, 0.11f, 0f), new Vector3(0.07f, 0.22f, 0.08f), WorkerPants, WorkerPants);
            AddRotatedBox(pos, rootRot, new Vector3(0.045f, 0.11f, 0f), new Vector3(0.07f, 0.22f, 0.08f), WorkerPants, WorkerPants);
            // Torso + vest
            Vector3 hip = pos + Vector3.up * 0.22f;
            AddRotatedBox(hip, torsoRot, new Vector3(0f, 0.11f, 0f), new Vector3(0.19f, 0.22f, 0.11f), WorkerVest, WorkerVest);
            // Head + hard hat
            Vector3 neck = hip + torsoRot * new Vector3(0f, 0.22f, 0f);
            AddRotatedBox(neck, torsoRot, new Vector3(0f, 0.06f, 0f), new Vector3(0.13f, 0.12f, 0.13f), WorkerSkin, WorkerSkin);
            AddRotatedBox(neck, torsoRot, new Vector3(0f, 0.13f, 0f), new Vector3(0.16f, 0.06f, 0.16f), HardHatYellow, HardHatYellow);
            // Hammering right arm
            Vector3 rShoulder = hip + torsoRot * new Vector3(0.13f, 0.19f, 0f);
            AddRotatedBox(rShoulder, armRot, new Vector3(0f, -0.09f, 0f), new Vector3(0.06f, 0.18f, 0.06f), WorkerSkin, WorkerVest);
        }

        private void AddRotatedBox(Vector3 pivot, Quaternion rot, Vector3 localCenter, Vector3 size, Color32 side, Color32 top)
        {
            float hx = size.x * 0.5f;
            float hy = size.y * 0.5f;
            float hz = size.z * 0.5f;

            Vector3 c000 = pivot + rot * (localCenter + new Vector3(-hx, -hy, -hz));
            Vector3 c100 = pivot + rot * (localCenter + new Vector3(hx, -hy, -hz));
            Vector3 c101 = pivot + rot * (localCenter + new Vector3(hx, -hy, hz));
            Vector3 c001 = pivot + rot * (localCenter + new Vector3(-hx, -hy, hz));
            Vector3 c010 = pivot + rot * (localCenter + new Vector3(-hx, hy, -hz));
            Vector3 c110 = pivot + rot * (localCenter + new Vector3(hx, hy, -hz));
            Vector3 c111 = pivot + rot * (localCenter + new Vector3(hx, hy, hz));
            Vector3 c011 = pivot + rot * (localCenter + new Vector3(-hx, hy, hz));

            _builder.AddQuad(c001, c101, c111, c011, rot * Vector3.forward, side);
            _builder.AddQuad(c100, c000, c010, c110, rot * Vector3.back, side);
            _builder.AddQuad(c101, c100, c110, c111, rot * Vector3.right, side);
            _builder.AddQuad(c000, c001, c011, c010, rot * Vector3.left, side);
            _builder.AddQuad(c011, c111, c110, c010, rot * Vector3.up, top);
        }

        private static bool IsZone(CellType type) =>
            type >= CellType.Residential && type <= CellType.Industrial;

        public void Dispose()
        {
            _city.CellChanged -= OnCellChanged;
            if (_mesh != null) UnityEngine.Object.Destroy(_mesh);
            if (_go != null) UnityEngine.Object.Destroy(_go);
        }
    }
}
