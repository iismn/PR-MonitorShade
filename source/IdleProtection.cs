using System;
using System.Globalization;
using System.Linq;
using C = System.Windows.Controls;

namespace MonitorShade
{
    internal sealed partial class SettingsForm
    {
        private int idleDimSeconds;
        private int idleDimPercent;
        private bool idleDimEnabled;
        private void InitializeIdleProtection(Preferences preferences)
        {
            idleDimSeconds = preferences.IdleDimSeconds; idleDimEnabled = preferences.IdleDimEnabled;
            idleDimPercent = preferences.IdleDimPercent;
            brightnessPage.IdleCoverHold = watcher.HoldIdle;
            var percent = Find<C.TextBox>("IdleDimPercent");
            percent.Text = idleDimPercent.ToString(CultureInfo.InvariantCulture);
            percent.TextChanged += delegate { SaveIdleProtection(); };
            var enabled = Find<C.CheckBox>("IdleDimEnabled"); var delay = Find<C.TextBox>("IdleDimSeconds");
            enabled.IsChecked = idleDimEnabled; delay.Text = idleDimSeconds.ToString(CultureInfo.InvariantCulture);
            enabled.Checked += delegate { SaveIdleProtection(); }; enabled.Unchecked += delegate { SaveIdleProtection(); };
            delay.TextChanged += delegate { SaveIdleProtection(); };
            ApplyIdleProtection();
        }
        private void SaveIdleProtection()
        {
            bool enabled = Find<C.CheckBox>("IdleDimEnabled").IsChecked == true;
            int delay; bool valid = int.TryParse(Find<C.TextBox>("IdleDimSeconds").Text, NumberStyles.None, CultureInfo.InvariantCulture, out delay) && delay >= 1 && delay <= 86400;
            var message = Find<C.TextBlock>("IdleDimStatus");
            int percent;
            bool validPercent = int.TryParse(Find<C.TextBox>("IdleDimPercent").Text, NumberStyles.None, CultureInfo.InvariantCulture, out percent) && percent <= 100;
            if (!validPercent && enabled) { message.Text = "밝기는 0~100 사이의 정수로 입력하세요."; return; }
            if (!valid && enabled) { message.Text = "대기 시간은 1~86400초로 입력하세요."; return; }
            try {
                if (!preview) {
                    var saved = Preferences.Read(preferencesPath);
                    saved.IdleDimEnabled = enabled;
                    if (valid) saved.IdleDimSeconds = delay;
                    if (validPercent) saved.IdleDimPercent = percent;
                    saved.Write(preferencesPath);
                }
                if (validPercent) idleDimPercent = percent;
                idleDimEnabled = enabled; if (valid) idleDimSeconds = delay;
                message.Text = ""; ApplyIdleProtection();
            }
            catch (Exception) { message.Text = "자동 밝기 설정을 저장하지 못했습니다."; }
        }
        private void ApplyIdleProtection()
        {
            if (brightnessPage == null || displaySelection == null) return;
            brightnessPage.ConfigureIdle(idleDimEnabled && watchEnabled && !diagnosing, idleDimSeconds, idleDimPercent,
                displaySelection.Resolve(connectedDisplays).Select(d => d.DeviceName).ToArray());
        }
        internal void VerifyIdleFeature(Action<bool, string> check) { brightnessPage.VerifyIdleBehavior(check); }
    }
}
