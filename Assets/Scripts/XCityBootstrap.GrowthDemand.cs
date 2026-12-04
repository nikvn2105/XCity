using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private GameObject _growthOutlook;
        private readonly RectTransform[] _growthRows = new RectTransform[(int)GrowthSector.Count];
        private readonly int?[] _growthDisplayedScores = new int?[(int)GrowthSector.Count];
        private readonly Text[] _growthScores = new Text[(int)GrowthSector.Count];
        private readonly Text[] _growthReasons = new Text[(int)GrowthSector.Count];

        private void ToggleGrowthOutlook()
        {
            if (MainMenuOpen || BudgetOpen || SettingsOpen) return;
            if (_growthOutlook == null) BuildGrowthOutlook();
            else _growthOutlook.SetActive(!_growthOutlook.activeSelf);
            if (_growthOutlook.activeSelf)
            {
                CloseBuildPicker();
                _growthOutlook.transform.SetAsLastSibling();
                RefreshGrowthOutlook();
            }
            _audio?.PlayPanel(_growthOutlook.activeSelf);
        }

        private void BuildGrowthOutlook()
        {
            var topLeft = new Vector2(0, 1);
            _growthOutlook = CreatePanel(_safeAreaRoot, "GrowthDemand", topLeft, topLeft,
                new Vector2(14, -444), new Vector2(444, -72), UiTheme.Panel);
            Transform panel = _growthOutlook.transform;
            UiTheme.Float(_growthOutlook.GetComponent<Image>(), UiTheme.PanelRadius);

            var title = BuildLabel(panel, UiText.GrowthDemandTitle, UiTheme.TitleSize, topLeft, Vector2.one,
                new Vector2(16, -49), new Vector2(-62, -7), TextAnchor.MiddleLeft);
            title.fontStyle = FontStyle.Bold;
            Button close = CreateIconButton(panel, UiIcon.Close, "CloseGrowthDemand", 18);
            Place((RectTransform)close.transform, Vector2.one, Vector2.one,
                new Vector2(-UiTheme.MinTouch - 8, -UiTheme.MinTouch - 6), new Vector2(-8, -6));
            close.onClick.AddListener(ToggleGrowthOutlook);

            Color[] accents = { UiTheme.Residential, UiTheme.Commercial, UiTheme.Industrial, UiTheme.Sky };
            for (int i = 0; i < _growthScores.Length; i++)
            {
                float top = -53 - i * 77;
                var row = BuildRect(panel, "GrowthSector", topLeft, Vector2.one,
                    new Vector2(16, top - 72), new Vector2(-16, top));
                _growthRows[i] = row;
                var name = BuildLabel(row, UiText.GrowthSectorName((GrowthSector)i), UiTheme.SmallSize, topLeft, Vector2.one,
                    new Vector2(0, -20), new Vector2(-78, 0), TextAnchor.MiddleLeft);
                name.fontStyle = FontStyle.Bold;
                name.color = accents[i];
                _growthScores[i] = BuildLabel(row, "", UiTheme.SmallSize, topLeft, Vector2.one,
                    new Vector2(0, -20), Vector2.zero, TextAnchor.MiddleRight);
                _growthReasons[i] = BuildLabel(row, "", UiTheme.TinySize + 1, Vector2.zero, Vector2.one,
                    new Vector2(0, 0), new Vector2(0, -21), TextAnchor.UpperLeft);
                _growthReasons[i].color = UiTheme.TextSoft;
                _growthReasons[i].supportRichText = true;
            }
        }

        private void RefreshGrowthOutlook()
        {
            if (_growthOutlook == null || !_growthOutlook.activeSelf) return;
            if (MainMenuOpen || BudgetOpen || SettingsOpen)
            {
                _growthOutlook.SetActive(false);
                return;
            }

            var economy = _worldV2?.City.Economy;
            for (int i = 0; i < _growthScores.Length; i++)
            {
                int score;
                string reasons;
                var sector = (GrowthSector)i;
                bool visible = economy == null || sector != GrowthSector.Office;
                if (_growthRows[i].gameObject.activeSelf != visible) _growthRows[i].gameObject.SetActive(visible);
                if (!visible) continue;
                if (economy == null)
                {
                    GrowthOutlook outlook = _city.GrowthDemand(sector);
                    score = outlook.Score;
                    reasons = outlook.First.Reason == GrowthReason.None ? UiText.GrowthNoFactors :
                        FormatGrowthFactor(outlook.First) + FormatNextFactor(outlook.Second) + FormatNextFactor(outlook.Third);
                }
                else
                {
                    score = sector switch
                    {
                        GrowthSector.Housing => economy.ResidentialDemand,
                        GrowthSector.Retail => economy.CommercialDemand,
                        _ => economy.IndustrialDemand
                    };
                    reasons = string.Empty;
                }
                _growthScores[i].color = score > 0 ? UiTheme.Residential :
                    score < 0 ? new Color(1f, .55f, .55f) : UiTheme.TextMuted;
                if (_growthDisplayedScores[i] != score)
                {
                    _growthScores[i].text = score.ToString("+#,##0;-#,##0;0");
                    _growthDisplayedScores[i] = score;
                }
                _growthReasons[i].text = reasons;
            }
        }

        private static string FormatGrowthFactor(GrowthFactor factor)
        {
            string marker = factor.Points > 0 ? "<color=#7ddfa9>+</color> " : "<color=#ffa0a0>−</color> ";
            return marker + UiText.GrowthFactorText(factor);
        }

        private static string FormatNextFactor(GrowthFactor factor) =>
            factor.Reason == GrowthReason.None ? "" : "\n" + FormatGrowthFactor(factor);
    }
}
