using System;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.UIElements;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private const int CrashLogVisibleLines = 50;
        private const int CrashLogVisibleColumns = 240;
        private ModalScreen _crashLogScreen;
        private Label _crashLogBody;
        private ScrollView _crashLogScroll;

        private void OpenCrashLog()
        {
            if (_crashLogScreen == null) BuildCrashLogPanel();
            _settingsScreen?.Hide();
            _crashLogScreen.Show();
            _toastRoot?.BringToFront();
            _crashLogBody.text = !CrashLog.TryRead(out string log, CrashLogVisibleLines)
                ? UiText.CrashLogReadFailed : string.IsNullOrEmpty(log) ? UiText.CrashLogEmpty : FormatCrashLogPreview(log);
            _crashLogScroll.scrollOffset = Vector2.zero;
        }

        private void CloseCrashLog()
        {
            _crashLogScreen?.Hide();
            if (SettingsOpen) _settingsScreen.Show();
            _toastRoot?.BringToFront();
        }

        private static string FormatCrashLogPreview(string log)
        {
            using var reader = new StringReader(log);
            var result = new StringBuilder();
            for (string line = reader.ReadLine(); line != null; line = reader.ReadLine())
            {
                if (line.Length <= CrashLogVisibleColumns) result.AppendLine(line);
                else
                {
                    int end = CrashLogVisibleColumns;
                    if (char.IsHighSurrogate(line[end - 1])) end--;
                    result.Append(line, 0, end).AppendLine("…");
                }
            }
            return result.ToString();
        }

        private void BuildCrashLogPanel()
        {
            _crashLogScreen = new ModalScreen(_ui, "x-crash-log", CloseCrashLog);
            var panel = _crashLogScreen.Panel;
            panel.Add(PanelKit.Header(XUi.Text(UiText.CrashLogTitle, XUi.Title), CloseCrashLog));
            panel.Add(XUi.Text(UiText.CrashLogRecent, XUi.Secondary));
            _crashLogScroll = PanelKit.Scroll("x-crash-log__scroll");
            _crashLogBody = HudText("", XUi.Body, "x-crash-log__text");
            _crashLogBody.enableRichText = false;
            _crashLogScroll.Add(_crashLogBody);
            panel.Add(_crashLogScroll);
        }

        private void CopyCrashLog()
        {
            try
            {
                if (CrashLog.TryRead(out string log) && !string.IsNullOrEmpty(log))
                {
                    GUIUtility.systemCopyBuffer = log;
                    ShowCrashLogToast(UiText.CrashLogCopied, ChipKind.Good);
                    return;
                }
            }
            catch (Exception)
            {
                // Clipboard access can depend on the platform.
            }
            ShowCrashLogToast(UiText.CrashLogCopyFailed, ChipKind.Warning);
        }

        private void ClearCrashLog()
        {
            if (!CrashLog.TryClear()) ShowCrashLogToast(UiText.CrashLogClearFailed, ChipKind.Warning);
            RefreshCrashLogCount();
        }

        private void ShowCrashLogToast(string text, ChipKind accent)
        {
            if (_toastRoot == null) return;
            _toastRoot.BringToFront();
            ShowToast(text, accent, UiIcon.Info);
        }
    }
}
