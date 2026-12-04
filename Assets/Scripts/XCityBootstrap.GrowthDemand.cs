using UnityEngine;
using UnityEngine.UI;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private GameObject _growthOutlook;
        private const int DemandSectors = 3;
        private readonly int?[] _growthDisplayedScores = new int?[DemandSectors];
        private readonly Text[] _growthScores = new Text[DemandSectors];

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
                var name = BuildLabel(row, UiText.GrowthSectorName((GrowthSector)i), UiTheme.SmallSize, topLeft, Vector2.one,
                    new Vector2(0, -20), new Vector2(-78, 0), TextAnchor.MiddleLeft);
                name.fontStyle = FontStyle.Bold;
                name.color = accents[i];
                _growthScores[i] = BuildLabel(row, "", UiTheme.SmallSize, topLeft, Vector2.one,
                    new Vector2(0, -20), Vector2.zero, TextAnchor.MiddleRight);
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
            if (economy == null) return;
            for (int i = 0; i < _growthScores.Length; i++)
            {
                int score = (GrowthSector)i switch
                {
                    GrowthSector.Housing => economy.ResidentialDemand,
                    GrowthSector.Retail => economy.CommercialDemand,
                    GrowthSector.Office => economy.OfficeDemand,
                    _ => economy.IndustrialDemand
                };
                _growthScores[i].color = score > 0 ? UiTheme.Residential :
                    score < 0 ? new Color(1f, .55f, .55f) : UiTheme.TextMuted;
                if (_growthDisplayedScores[i] != score)
                {
                    _growthScores[i].text = score.ToString("+#,##0;-#,##0;0");
                    _growthDisplayedScores[i] = score;
                }
            }
        }
    }
}
