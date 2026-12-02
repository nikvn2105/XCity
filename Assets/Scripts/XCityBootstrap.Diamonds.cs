using UnityEngine;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private Vector2Int? _diamondAnchor;
        private DiamondQuote _diamondQuote;
        private DiamondInterchange _diamondPlan;
        private int _diamondPreviewCount;

        private void PreviewDiamond(Vector2 screen)
        {
            if (!TryGetCell(screen, out var rawCell, allowWater: true)) { ClearDiamondPreview(); return; }
            _city.TrySnapDiamond(rawCell.x, rawCell.y, searchRadius: 4, slideRadius: 3,
                out int snapX, out int snapZ, out DiamondQuote quote, out DiamondInterchange plan);
            var cell = new Vector2Int(snapX, snapZ);
            if (_diamondAnchor == cell && _diamondQuote == quote && _diamondPlan != null == (plan != null)) return;
            ShowDiamondPlan(cell, quote, plan);
            RefreshHUD();
        }

        private void NudgeDiamond(int step)
        {
            if (_buildViewOnly || _pendingBuild != PendingBuild.Diamond || !_diamondAnchor.HasValue) return;
            var cur = _diamondAnchor.Value;
            if (!_city.TrySlideDiamond(cur.x, cur.y, step, out int nextX, out int nextZ)) return;
            var next = new Vector2Int(nextX, nextZ);
            DiamondQuote quote = _city.QuoteDiamond(next.x, next.y, out var plan);
            ShowDiamondPlan(next, quote, plan);
            RefreshBuildReview();
            RefreshHUD();
        }

        private void ShowDiamondPlan(Vector2Int cell, DiamondQuote quote, DiamondInterchange plan)
        {
            ClearDiamondPreview();
            _diamondAnchor = cell;
            _diamondQuote = quote;
            _diamondPlan = plan;
            bool ready = quote == DiamondQuote.Ready;
            if (plan == null)
            {
                ShowStreetPreview(_diamondPreviewCount++, cell, _invalidPreviewMat, PreviewRise(cell));
                return;
            }

            foreach (int key in plan.Tiles)
            {
                var tile = new Vector2Int(key / GridSize, key % GridSize);
                bool blocked = plan.BlockedTiles.Contains(key);
                Material material = ready || !blocked ? _roadPreviewMat : _invalidPreviewMat;
                float height = plan.TryBridgeProfile(tile.x, tile.y, out var deck) ? deck.Middle : PreviewRise(tile);
                ShowStreetPreview(_diamondPreviewCount++, tile, material, height);
            }
            ShowDiamondGhost(plan, ready);
        }

        private void ShowDiamondGhost(DiamondInterchange plan, bool valid)
        {
            EnsureConstructionGhost();
            var mesh = _constructionGhost;
            mesh.Clear();
            Color32 color = valid
                ? new Color32(82, 212, 140, 145)
                : new Color32(236, 92, 82, 135);
            const int ghostSteps = 20;
            for (int r = 0; r < plan.Ramps.Length; r++)
            {
                DiamondRamp ramp = plan.Ramps[r];
                for (int i = 0; i < ghostSteps; i++)
                {
                    float d0 = ramp.Length * i / ghostSteps;
                    float d1 = ramp.Length * (i + 1) / ghostSteps;
                    RoadPoint p0 = ramp.Sample(d0, out var t0, out float h0, out _);
                    RoadPoint p1 = ramp.Sample(d1, out var t1, out float h1, out _);
                    float w = DiamondRamp.HalfWidth * CellSize;
                    Vector3 a = new Vector3(p0.X * CellSize, h0 + 0.14f, p0.Z * CellSize);
                    Vector3 b = new Vector3(p1.X * CellSize, h1 + 0.14f, p1.Z * CellSize);
                    Vector3 r0 = new Vector3(t0.Right.X * w, 0f, t0.Right.Z * w);
                    Vector3 r1 = new Vector3(t1.Right.X * w, 0f, t1.Right.Z * w);
                    mesh.AddQuad(a - r0, a + r0, b + r1, b - r1, Vector3.up, color);
                }
            }
            mesh.ApplyTo(_constructionGhostMesh);
            _constructionGhostRenderer.enabled = mesh.VertexCount != 0;
        }

        private void ClearDiamondPreview()
        {
            if (_diamondPreviewCount != 0) HideStreetPreview();
            _diamondPreviewCount = 0;
            _diamondAnchor = null;
            _diamondPlan = null;
            if (_constructionGhostRenderer != null && _pendingBuild == PendingBuild.Diamond)
                _constructionGhostRenderer.enabled = false;
        }
    }
}
