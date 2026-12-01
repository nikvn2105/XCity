using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private Button _infoBuyRailTrain, _railOrderBuy, _railOrderSlot;
        private GameObject _railOrderPanel;
        private Text _railOrderTypeLabel, _railOrderRouteLabel, _railOrderEngineLabel, _railOrderWagonLabel, _railOrderQuoteLabel;
        private Text _railOrderSlotLabel, _railOrderBuyLabel;
        private readonly List<RailRoute> _railOrderRoutes = new List<RailRoute>();
        private int _railOrderStation = -1, _railOrderRouteIndex, _railOrderWagons = 2;
        private bool _railOrderFreight, _railOrderSecond;
        private RailEngine _railOrderEngine = RailEngine.Light;

        private void OpenRailPurchase()
        {
            if (!TryGetInfoActionCell(out var point)) return;
            _railOrderStation = _city.ResolveRailStation(CitySimulation.CellIndex(point.x, point.y));
            if (_railOrderStation < 0) return;
            _railOrderFreight = _city.IsFreightRailStation(_railOrderStation);
            _railOrderRouteIndex = 0;
            _railOrderSecond = false;
            _railOrderEngine = RailEngine.Light;
            _railOrderWagons = 2;
            EnsureRailPurchasePanel();
            _railOrderPanel.SetActive(true);
            RefreshRailPurchase();
        }

        private void EnsureRailPurchasePanel()
        {
            if (_railOrderPanel != null) return;
            _railOrderPanel = CreatePanel(_safeAreaRoot, "RailPurchase", Vector2.one, Vector2.one,
                new Vector2(-356, -464), new Vector2(-12, -92), UiTheme.Panel);
            Transform panel = _railOrderPanel.transform;
            BuildLabel(panel, UiText.RailBuy, UiTheme.BodySize, Vector2.zero, Vector2.one,
                new Vector2(12, 324), new Vector2(-58, -8), TextAnchor.MiddleLeft);
            Add("×", 274, 330, 317, CloseRailPurchase, out _);
            _railOrderSlot = Add("", 12, 330, 255, () =>
            {
                _railOrderSecond = !_railOrderSecond;
                RefreshRailPurchase();
            }, out _railOrderSlotLabel);
            Add("", 12, 151, 204, () =>
            {
                _railOrderFreight = !_railOrderFreight;
                _railOrderRouteIndex = 0;
                _railOrderSecond = false;
                RefreshRailPurchase();
            }, out _railOrderTypeLabel);
            Add("", 160, 330, 204, () =>
            {
                _railOrderRouteIndex++;
                _railOrderSecond = false;
                RefreshRailPurchase();
            }, out _railOrderRouteLabel);
            Add("", 12, 151, 150, () =>
            {
                _railOrderEngine = _railOrderEngine == RailEngine.Heavy ? RailEngine.Light : (RailEngine)((int)_railOrderEngine + 1);
                _railOrderWagons = Mathf.Min(_railOrderWagons, CitySimulation.RailWagonLimit(_railOrderEngine));
                RefreshRailPurchase();
            }, out _railOrderEngineLabel);
            Add("", 160, 330, 150, () =>
            {
                _railOrderWagons = _railOrderWagons % CitySimulation.RailWagonLimit(_railOrderEngine) + 1;
                RefreshRailPurchase();
            }, out _railOrderWagonLabel);
            _railOrderQuoteLabel = BuildLabel(panel, "", UiTheme.SmallSize, Vector2.zero, Vector2.one,
                new Vector2(12, 65), new Vector2(-12, -174), TextAnchor.UpperLeft);
            _railOrderBuy = Add(UiText.RailBuy, 12, 330, 12, ConfirmRailPurchase, out _railOrderBuyLabel);

            Button Add(string label, int left, int right, int bottom, UnityEngine.Events.UnityAction action, out Text text)
            {
                var button = BuildButton(panel, label, Vector2.zero, Vector2.zero,
                    new Vector2(left, bottom), new Vector2(right, bottom + UiTheme.MinTouch));
                text = BuildLabel(button.transform, label, UiTheme.TinySize + 1, Vector2.zero, Vector2.one,
                    new Vector2(4, 2), new Vector2(-4, -2));
                button.onClick.AddListener(action);
                return button;
            }
        }

        private void RefreshRailPurchase()
        {
            if (_railOrderPanel == null || !_railOrderPanel.activeSelf) return;
            if (!_city.IsRailStation(_railOrderStation))
            {
                CloseRailPurchase();
                return;
            }
            _railOrderRoutes.Clear();
            foreach (RailRoute route in _city.RailRoutes)
                if (route.Freight == _railOrderFreight && CitySimulation.RailRouteStopsAt(route, _railOrderStation))
                    _railOrderRoutes.Add(route);
            _railOrderTypeLabel.text = _railOrderFreight ? UiText.RailBuyFreight : UiText.RailBuyPassenger;
            _railOrderEngineLabel.text = UiText.RailEngineName(_railOrderEngine);
            _railOrderWagonLabel.text = $"{_railOrderWagons}/{CitySimulation.RailWagonLimit(_railOrderEngine)} toa";
            if (_railOrderRoutes.Count == 0)
            {
                _railOrderSlot.interactable = false;
                _railOrderSlotLabel.text = UiText.RailConsistLabel(false, RailEngine.None);
                _railOrderBuyLabel.text = UiText.RailBuy;
                _railOrderRouteLabel.text = UiText.RailNoRoutes;
                _railOrderQuoteLabel.text = UiText.RailBuyNeedsRoute;
                _railOrderBuy.interactable = false;
                return;
            }
            _railOrderRouteIndex %= _railOrderRoutes.Count;
            RailRoute line = _railOrderRoutes[_railOrderRouteIndex];
            _railOrderRouteLabel.text = $"Tuyến {line.Id} · {_railOrderRouteIndex + 1}/{_railOrderRoutes.Count}";
            _railOrderSlot.interactable = true;
            RailEngine existing = _railOrderSecond ? line.SecondEngine : line.Engine;
            _railOrderSlotLabel.text = UiText.RailConsistLabel(_railOrderSecond, existing);
            _railOrderBuyLabel.text = UiText.RailBuyAction(_railOrderSecond, existing);
            var quote = _city.QuoteRailTrain(_railOrderStation, line.Id, _railOrderEngine, _railOrderWagons, _railOrderSecond);
            _railOrderQuoteLabel.text = quote.Issue == RailPurchaseIssue.Route ? UiText.RailInterrupted :
                quote.Price == 0 ? UiText.RailBuyStatus(quote.Issue) :
                $"{UiText.Price(quote.Price, false)} · Vận hành {quote.OperatingCost}/lượt\n" +
                $"Sức chứa {quote.Capacity} {(_railOrderFreight ? "container" : "khách")} · Đoàn {quote.Length:0.0}/{quote.Platform:0.0} m\n" +
                UiText.RailBuyStatus(quote.Issue);
            _railOrderBuy.interactable = quote.Issue == RailPurchaseIssue.Ready;
        }

        private void ConfirmRailPurchase()
        {
            if (_railOrderRoutes.Count == 0 ||
                !_city.TryBuyRailTrain(_railOrderStation, _railOrderRoutes[_railOrderRouteIndex].Id,
                    _railOrderEngine, _railOrderWagons, _railOrderSecond))
            {
                RefreshRailPurchase();
                return;
            }
            _cityDirty = true;
            _audio?.PlayBuild();
            CloseRailPurchase();
            RefreshHUD();
        }

        private void CloseRailPurchase()
        {
            _railOrderStation = -1;
            if (_railOrderPanel != null) _railOrderPanel.SetActive(false);
        }
    }
}
