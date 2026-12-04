using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private Button _railOrderBuy, _railOrderSlot;
        private GameObject _railOrderPanel;
        private Text _railOrderEngineLabel, _railOrderWagonLabel, _railOrderQuoteLabel;
        private Text _railOrderSlotLabel, _railOrderBuyLabel;
        private int _railOrderWagons = 2;
        private bool _railOrderSecond;
        private RailEngine _railOrderEngine = RailEngine.Light;

        private void OpenRailPurchase()
        {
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
            Add("×", 274, 330, 317, () => SelectTool(BuildTool.Pan), out _);
            _railOrderSlot = Add("", 12, 330, 255, () =>
            {
                _railOrderSecond = !_railOrderSecond;
                RefreshRailPurchase();
            }, out _railOrderSlotLabel);
            Add(UiText.RailChooseDestination, 12, 330, 204, CloseRailPurchase, out _);
            Add("", 12, 151, 150, () =>
            {
                _railOrderEngine = _railOrderEngine == RailEngine.Heavy ? RailEngine.Light : (RailEngine)((int)_railOrderEngine + 1);
                _railOrderWagons = Mathf.Min(_railOrderWagons, TransportRules.RailWagonLimit(_railOrderEngine));
                RefreshRailPurchase();
            }, out _railOrderEngineLabel);
            Add("", 160, 330, 150, () =>
            {
                _railOrderWagons = _railOrderWagons % TransportRules.RailWagonLimit(_railOrderEngine) + 1;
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
            var quote = _worldV2.City.QuotePassengerTrain(_actionOwnerV2, _destinationV2, _railOrderEngine,
                _railOrderWagons, _railOrderSecond, out var engine);
            _railOrderEngineLabel.text = UiText.RailEngineName(_railOrderEngine);
            _railOrderWagonLabel.text = UiText.PassengerWagons(_railOrderWagons, TransportRules.RailWagonLimit(_railOrderEngine));
            _railOrderSlotLabel.text = UiText.RailConsistLabel(_railOrderSecond, engine);
            _railOrderBuyLabel.text = UiText.RailBuyAction(_railOrderSecond, engine);
            _railOrderQuoteLabel.text = UiText.PassengerQuote(quote);
            _railOrderBuy.interactable = quote.Issue == RailPurchaseIssue.Ready;
        }

        private void ConfirmRailPurchase()
        {
            var city = _worldV2.City;
            if (!city.TryBuyPassengerTrain(_actionOwnerV2, _destinationV2, _railOrderEngine, _railOrderWagons, _railOrderSecond))
            {
                RefreshRailPurchase();
                return;
            }
            _cityDirty = true;
            _audio?.PlayBuild();
            SelectTool(BuildTool.Pan);
            if (city.Buildings.TryGet(_actionOwnerV2, out var station)) InspectV2(station.Footprint.Center);
            RefreshHUD();
        }

        private void CloseRailPurchase()
        {
            if (_railOrderPanel != null) _railOrderPanel.SetActive(false);
        }
    }
}
