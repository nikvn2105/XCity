using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Rendering;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private static bool IsTerraformAction(BuildTool tool) =>
            tool is BuildTool.RaiseTerrain or BuildTool.LowerTerrain or BuildTool.LevelTerrain or
                BuildTool.SlopeTerrain or BuildTool.SoftenTerrain;

        private TerrainTool SelectedTerrainTool => _activeTool switch
        {
            BuildTool.RaiseTerrain => TerrainTool.Raise,
            BuildTool.LowerTerrain => TerrainTool.Lower,
            BuildTool.SlopeTerrain => TerrainTool.Slope,
            BuildTool.SoftenTerrain => TerrainTool.Soften,
            _ => TerrainTool.Level
        };

        private static readonly int[] TerrainBrushRadii = { 1, 3, 5 };
        private bool _terrainBrushCircle = true;
        private int _terrainBrushSizeIndex = 1;
        private int TerrainBrushRadius => TerrainBrushRadii[_terrainBrushSizeIndex];
        private Vector2Int _terrainSlopeStart, _terrainSlopeEnd;
        private Text _terrainShapeLabel, _terrainSizeLabel;

        private const int MaxTerraformSide = 16;
        private bool _terrainPending;
        private byte _terrainTarget;
        private int _terrainQuoteRevision;
        private readonly List<(int X, int Z)> _terrainSelection = new List<(int, int)>(MaxTerraformSide * MaxTerraformSide);
        private TerraformPlan _terrainPlan = new TerraformPlan();
        private TerraformPlan _terrainScratch = new TerraformPlan();
        private RectTransform _terrainPanel;
        private Text _terrainLabel;
        private readonly MeshBuilder _terrainGhost = new MeshBuilder();
        private Mesh _terrainGhostMesh;
        private MeshRenderer _terrainGhostRenderer;
        private Material _terrainGhostMaterial;
        private RectTransform _terrainDelta;
        private Text _terrainDeltaText;
        private Vector3 _terrainDeltaPoint;

        private void AddTerraformRectangle(Vector2Int origin, Vector2Int corner)
        {
            if (_stroke.Count == 0)
            {
                _stroke.Add(origin);
                _terrainSelection.Clear();
                byte tier = WorldTerrain.Tier(origin.x, origin.y);
                _terrainTarget = CitySimulation.TerraformTarget(SelectedTerrainTool, tier, tier);
            }
            else if (_lastStrokeSample == corner) return;

            _lastStrokeSample = corner;
            if (_activeTool == BuildTool.SlopeTerrain)
            {
                _terrainSlopeStart = origin;
                _terrainSlopeEnd = corner;
                RequoteTerrainSelection();
            }
            else if (_terrainBrushCircle || _activeTool == BuildTool.SoftenTerrain)
            {
                int r = TerrainBrushRadius;
                int rSq = r * r;
                for (int dx = -r; dx <= r; dx++)
                for (int dz = -r; dz <= r; dz++)
                {
                    if (dx * dx + dz * dz > rSq) continue;
                    int x = corner.x + dx, z = corner.y + dz;
                    if (CitySimulation.IsInBounds(x, z) && _terrainSelection.Count < MaxTerraformSide * MaxTerraformSide)
                        _terrainSelection.Add((x, z));
                }
                RequoteTerrainSelection();
            }
            else
            {
                corner.x = Mathf.Clamp(corner.x, origin.x - MaxTerraformSide + 1, origin.x + MaxTerraformSide - 1);
                corner.y = Mathf.Clamp(corner.y, origin.y - MaxTerraformSide + 1, origin.y + MaxTerraformSide - 1);
                _terrainSelection.Clear();
                int stepX = corner.x >= origin.x ? 1 : -1, stepZ = corner.y >= origin.y ? 1 : -1;
                for (int x = origin.x; x != corner.x + stepX; x += stepX)
                for (int z = origin.y; z != corner.y + stepZ; z += stepZ)
                    if (CitySimulation.IsInBounds(x, z)) _terrainSelection.Add((x, z));
                RequoteTerrainSelection();
            }

            ShowTerrainGhost();
            _strokeCost = _terrainPlan.Cost;
            _strokeOverBudget = _terrainPlan.Issue == TerrainIssue.Funds;
            UpdateStrokeCost();
        }

        private void BeginTerrainSelection()
        {
            _terrainPending = _terrainSelection.Count != 0;
        }

        private void RefreshTerrainSelection()
        {
            if (_terrainPanel == null) SetupTerrainPanel();
            _terrainPanel.gameObject.SetActive(true);
            StageBuild(PendingBuild.Terrain);
        }

        private void RequoteTerrainSelection()
        {
            if (_activeTool == BuildTool.SlopeTerrain)
                _city.QuoteTerraformSlope((_terrainSlopeStart.x, _terrainSlopeStart.y),
                    (_terrainSlopeEnd.x, _terrainSlopeEnd.y), Mathf.Min(TerrainBrushRadius, 3), _terrainScratch, _terrainSelection);
            else if (_activeTool == BuildTool.SoftenTerrain)
                _city.QuoteTerraformSoften(_terrainSelection, _terrainScratch);
            else
                _city.QuoteTerraform(_terrainSelection, TerrainTool.Level, _terrainTarget, _terrainScratch);
            if (!_terrainPlan.Matches(_terrainScratch)) _terrainQuoteRevision++;
            (_terrainPlan, _terrainScratch) = (_terrainScratch, _terrainPlan);
        }

        private void StepTerrainTarget(int delta)
        {
            if (_buildViewOnly || !_terrainPending) return;
            int next = Mathf.Clamp(_terrainTarget + delta, 0, 3);
            if (next == _terrainTarget) return;
            _terrainTarget = (byte)next;
            RefreshTerrainSelection();
        }

        private void ApplyTerrainSelection()
        {
            if (_city.ApplyTerraform(_terrainPlan))
            {
                _cityDirty = true;
                _audio?.PlayTerrain();
            }
            EndTerrainSelection();
        }

        private void EndTerrainSelection()
        {
            if (!_terrainPending) return;
            _terrainPending = false;
            _terrainSelection.Clear();
            CancelGesture();
            RefreshHUD();
        }

        private void HideTerrainGhost()
        {
            if (_terrainPanel != null) _terrainPanel.gameObject.SetActive(false);
            if (_terrainGhostRenderer != null) _terrainGhostRenderer.enabled = false;
            if (_terrainDelta != null) _terrainDelta.gameObject.SetActive(false);
        }

        private void SetupTerrainPanel()
        {
            var panel = CreatePanel(_safeAreaRoot, "TerrainPanel", Vector2.zero, Vector2.zero,
                new Vector2(16f, BuildBarTop + 111f), new Vector2(448f, BuildBarTop + 111f + UiTheme.MinTouch + 16f),
                UiTheme.PanelSolid).GetComponent<Image>();
            UiTheme.Float(panel);
            _terrainPanel = panel.rectTransform;
            var row = panel.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset(8, 8, 8, 8);
            row.spacing = 6f;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = false;

            var shapeBtn = DistrictButton(_terrainPanel, "", () =>
            {
                _terrainBrushCircle = !_terrainBrushCircle;
                RefreshTerrainBrushButtons();
            });
            _terrainShapeLabel = shapeBtn.GetComponentInChildren<Text>();
            shapeBtn.gameObject.GetComponent<LayoutElement>().minWidth = 84f;

            var sizeBtn = DistrictButton(_terrainPanel, "", () =>
            {
                _terrainBrushSizeIndex = (_terrainBrushSizeIndex + 1) % TerrainBrushRadii.Length;
                RefreshTerrainBrushButtons();
                if (_terrainPending && _activeTool == BuildTool.SlopeTerrain) RefreshTerrainSelection();
            });
            _terrainSizeLabel = sizeBtn.GetComponentInChildren<Text>();
            sizeBtn.gameObject.GetComponent<LayoutElement>().minWidth = 56f;

            DistrictButton(_terrainPanel, "▼", () => StepTerrainTarget(-1));
            _terrainLabel = BuildLabel(_terrainPanel, "", UiTheme.SmallSize, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var labelLayout = _terrainLabel.gameObject.AddComponent<LayoutElement>();
            labelLayout.minWidth = 86f;
            labelLayout.flexibleWidth = 2f;
            DistrictButton(_terrainPanel, "▲", () => StepTerrainTarget(1));
            RefreshTerrainBrushButtons();
        }

        private void RefreshTerrainBrushButtons()
        {
            if (_terrainShapeLabel != null)
                _terrainShapeLabel.text = _terrainBrushCircle ? UiText.TerrainBrushCircle : UiText.TerrainBrushRect;
            if (_terrainSizeLabel != null)
                _terrainSizeLabel.text = _terrainBrushSizeIndex == 0 ? UiText.TerrainSizeSmall :
                    _terrainBrushSizeIndex == 1 ? UiText.TerrainSizeMedium : UiText.TerrainSizeLarge;
        }

        private void EnsureTerrainGhost()
        {
            if (_terrainGhostRenderer != null) return;
            var root = new GameObject("TerrainPreview");
            root.transform.SetParent(transform, false);
            _terrainGhostMesh = new Mesh { name = "Terrain preview surface" };
            _terrainGhostMesh.MarkDynamic();
            root.AddComponent<MeshFilter>().sharedMesh = _terrainGhostMesh;
            _terrainGhostRenderer = root.AddComponent<MeshRenderer>();
            _terrainGhostMaterial = new Material(Resources.Load<Shader>("XCityOverlay"));
            _terrainGhostMaterial.SetFloat("_UseVertexAlpha", 1f);
            // A cut must remain visible through the terrain that will be removed.
            _terrainGhostMaterial.SetFloat("_OverlayZTest", (float)CompareFunction.Always);
            _terrainGhostRenderer.sharedMaterial = _terrainGhostMaterial;
            _terrainGhostRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _terrainGhostRenderer.receiveShadows = false;

            var pill = CreatePanel(_safeAreaRoot, "TerrainHeightChange", Vector2.one * .5f, Vector2.one * .5f,
                new Vector2(-80f, 0f), new Vector2(80f, 26f), UiTheme.PanelSolid).GetComponent<Image>();
            pill.raycastTarget = false;
            UiTheme.Round(pill, 10f);
            _terrainDelta = pill.rectTransform;
            _terrainDeltaText = BuildLabel(_terrainDelta, "", UiTheme.SmallSize, Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero);
        }

        private void ShowTerrainGhost()
        {
            EnsureTerrainGhost();
            var mesh = _terrainGhost;
            mesh.Clear();
            int minX = GridSize, maxX = 0, maxZ = 0;
            int minDelta = int.MaxValue, maxDelta = int.MinValue;
            float labelY = 0f;
            foreach (var point in _terrainSelection)
            {
                int x = point.X, z = point.Z;
                int index = CitySimulation.CellIndex(x, z);
                if (!_terrainPlan.Cells.TryGetValue(index, out TerrainIssue issue)) continue;
                TerrainPatch before = WorldTerrain.GetSurface(x, z);
                TerrainPatch after = _terrainPlan.SurfaceAt(x, z);
                Color32 tint;
                if (_terrainPlan.Tiers.TryGetValue(index, out byte tier))
                {
                    int delta = tier - WorldTerrain.Tier(x, z);
                    minDelta = Mathf.Min(minDelta, delta);
                    maxDelta = Mathf.Max(maxDelta, delta);
                    tint = delta > 0 ? new Color32(55, 221, 191, 107) : new Color32(255, 174, 88, 111);
                    // An edge wall connects the proposed surface to ground level where the two differ.
                    if (!_terrainPlan.Tiers.ContainsKey(index - GridSize) || x == 0) Edge(0f, 0f, 0f, 1f);
                    if (!_terrainPlan.Tiers.ContainsKey(index + GridSize) || x == GridSize - 1) Edge(1f, 0f, 1f, 1f);
                    if (!_terrainPlan.Tiers.ContainsKey(index - 1) || z == 0) Edge(0f, 0f, 1f, 0f);
                    if (!_terrainPlan.Tiers.ContainsKey(index + 1) || z == GridSize - 1) Edge(0f, 1f, 1f, 1f);
                }
                else if (issue == TerrainIssue.Unchanged)
                    tint = new Color32(152, 176, 192, 51);
                else
                {
                    tint = new Color32(255, 84, 102, 115);
                    after = before;
                }

                if (issue == TerrainIssue.Water && !WorldTerrain.IsLand(x, z))
                {
                    float water = WorldTerrain.IsFreshWater(x, z) ? before.MaxY : BridgeProfile.WaterSurface;
                    after = new TerrainPatch(water, water, water, water);
                }

                int subdivisions = after.IsSlope ? TerrainPatch.GroundSubdivisions : 1;
                float step = 1f / subdivisions;
                for (int u = 0; u < subdivisions; u++)
                for (int v = 0; v < subdivisions; v++)
                    Quad(u * step, v * step, (u + 1) * step, (v + 1) * step, .045f, tint);

                var line = tint;
                line.a = 193;
                const float grid = .023f;
                Quad(0f, 0f, grid, 1f, .055f, line);
                Quad(1f - grid, 0f, 1f, 1f, .055f, line);
                Quad(grid, 0f, 1f - grid, grid, .055f, line);
                Quad(grid, 1f - grid, 1f - grid, 1f, .055f, line);
                minX = Mathf.Min(minX, x);
                maxX = Mathf.Max(maxX, x);
                maxZ = Mathf.Max(maxZ, z);
                labelY = Mathf.Max(labelY, Mathf.Max(before.MaxY, after.MaxY));

                void Edge(float u0, float v0, float u1, float v1)
                {
                    var side = tint;
                    side.a = 65;
                    for (int i = 0; i < 2; i++)
                    {
                        float a = i * .5f, b = (i + 1) * .5f;
                        float ua = Mathf.Lerp(u0, u1, a), va = Mathf.Lerp(v0, v1, a);
                        float ub = Mathf.Lerp(u0, u1, b), vb = Mathf.Lerp(v0, v1, b);
                        mesh.AddQuad(Point(ua, va, before, 0f), Point(ub, vb, before, 0f),
                            Point(ub, vb, after, 0f), Point(ua, va, after, 0f), Vector3.up, side);
                    }
                }

                void Quad(float u0, float v0, float u1, float v1, float lift, Color32 color) =>
                    mesh.AddQuad(Point(u0, v0, after, lift), Point(u0, v1, after, lift),
                        Point(u1, v1, after, lift), Point(u1, v0, after, lift), Vector3.up, color);

                Vector3 Point(float u, float v, TerrainPatch surface, float lift) =>
                    new Vector3((x + u) * CellSize, surface.Sample(u, v) + lift, (z + v) * CellSize);
            }

            mesh.ApplyTo(_terrainGhostMesh);
            _terrainGhostRenderer.enabled = mesh.VertexCount != 0;
            if (_terrainPlan.Tiers.Count == 0)
            {
                _terrainDeltaText.text = "";
                _terrainDelta.gameObject.SetActive(false);
                return;
            }

            _terrainDeltaPoint = new Vector3((minX + maxX + 1) * .5f * CellSize, labelY + .3f,
                (maxZ + 1) * CellSize);
            _terrainDeltaText.text = UiText.TerrainHeightChange(minDelta * WorldTerrain.TerraceStep, maxDelta * WorldTerrain.TerraceStep);
            PositionTerrainDelta();
        }

        private void PositionTerrainDelta()
        {
            if (_terrainDelta == null || !_terrainGhostRenderer.enabled || string.IsNullOrEmpty(_terrainDeltaText.text)) return;
            Vector3 point = _cam.WorldToScreenPoint(_terrainDeltaPoint);
            bool visible = point.z > 0f && point.x >= 0 && point.y >= 0 && point.x < Screen.width && point.y < Screen.height;
            _terrainDelta.gameObject.SetActive(visible);
            if (visible && RectTransformUtility.ScreenPointToLocalPointInRectangle(_safeAreaRoot, point, null, out Vector2 local))
                _terrainDelta.anchoredPosition = local + new Vector2(0f, 20f);
        }

        private void DisposeTerrainGhost()
        {
            if (_terrainGhostMesh != null) Destroy(_terrainGhostMesh);
            if (_terrainGhostMaterial != null) Destroy(_terrainGhostMaterial);
        }
    }
}
