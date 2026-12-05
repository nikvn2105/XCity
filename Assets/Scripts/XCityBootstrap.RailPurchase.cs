using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private Button _railOrderBuy, _railOrderSlot, _railOrderEngineButton, _railOrderWagonButton;
        private Glass _railOrderPanel;
        private Label _railOrderQuoteLabel;
        private int _railOrderWagons = 2;
        private bool _railOrderSecond;
        private RailEngine _railOrderEngine = RailEngine.Light;

        private void OpenRailPurchase()
        {
            _railOrderSecond = false;
            _railOrderEngine = RailEngine.Light;
            _railOrderWagons = 2;
            EnsureRailPurchasePanel();
            SetShown(_railOrderPanel, true);
            RefreshRailPurchase();
        }

        private void EnsureRailPurchasePanel()
        {
            if (_railOrderPanel != null) return;
            _railOrderPanel = XUi.Panel();
            _railOrderPanel.AddToClassList("x-rail-order");
            _railOrderPanel.Add(PanelKit.Header(XUi.Text(UiText.RailBuy, XUi.Title), () => SelectTool(BuildTool.Pan)));

            var choices = PanelKit.Scroll("x-rail-order__scroll");
            _railOrderPanel.Add(choices);
            Add(UiText.RailChooseDestination, CloseRailPurchase);
            _railOrderSlot = Add("", () =>
            {
                _railOrderSecond = !_railOrderSecond;
                RefreshRailPurchase();
            });
            _railOrderEngineButton = Add("", () =>
            {
                _railOrderEngine = _railOrderEngine == RailEngine.Heavy ? RailEngine.Light : (RailEngine)((int)_railOrderEngine + 1);
                _railOrderWagons = Mathf.Min(_railOrderWagons, TransportRules.RailWagonLimit(_railOrderEngine));
                RefreshRailPurchase();
            });
            _railOrderWagonButton = Add("", () =>
            {
                _railOrderWagons = _railOrderWagons % TransportRules.RailWagonLimit(_railOrderEngine) + 1;
                RefreshRailPurchase();
            });
            _railOrderQuoteLabel = HudText("", XUi.Body, "x-inspector__wrap");
            choices.Add(_railOrderQuoteLabel);
            _railOrderBuy = XUi.Button(UiText.RailBuy, ConfirmRailPurchase, ButtonKind.Primary);
            _railOrderPanel.Add(_railOrderBuy);
            _hud.Add(_railOrderPanel);

            Button Add(string label, Action action)
            {
                var button = XUi.Button(label, action, ButtonKind.Secondary);
                choices.Add(button);
                return button;
            }
        }

        private void RefreshRailPurchase()
        {
            if (!Shown(_railOrderPanel)) return;
            var quote = _worldV2.City.QuotePassengerTrain(_actionOwnerV2, _destinationV2, _railOrderEngine,
                _railOrderWagons, _railOrderSecond, out var engine);
            _railOrderEngineButton.text = UiText.RailEngineName(_railOrderEngine);
            _railOrderWagonButton.text = UiText.PassengerWagons(_railOrderWagons, TransportRules.RailWagonLimit(_railOrderEngine));
            _railOrderSlot.text = UiText.RailConsistLabel(_railOrderSecond, engine);
            _railOrderBuy.text = UiText.RailBuyAction(_railOrderSecond, engine);
            _railOrderQuoteLabel.text = UiText.PassengerQuote(quote);
            _railOrderBuy.SetEnabled(quote.Issue == RailPurchaseIssue.Ready);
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
            SetShown(_railOrderPanel, false);
        }
    }
}
