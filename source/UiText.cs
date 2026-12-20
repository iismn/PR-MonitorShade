using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace MonitorShade
{
    internal static class UiText
    {
        internal static string Language = "KO";
        internal static readonly Dictionary<string, string> English = Read();
        private static readonly Regex Fragments = new Regex(string.Join("|", English.Keys.Where(k => k.Length > 1 && Regex.IsMatch(k, "[가-힣]")).OrderByDescending(k => k.Length).Select(Regex.Escape)), RegexOptions.Compiled);
        private static Dictionary<string, string> Read()
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("MonitorShade.Web.en.json"))
            using (var reader = new StreamReader(stream)) return new JavaScriptSerializer().Deserialize<Dictionary<string, string>>(reader.ReadToEnd());
        }
        internal static string Translate(string text)
        {
            if (Language != "EN" || string.IsNullOrEmpty(text)) return text;
            string value;
            return English.TryGetValue(text, out value) ? value : Fragments.Replace(text, m => English[m.Value]);
        }
    }

    internal sealed class TrayMenuRenderer : ToolStripRenderer
    {
        internal NativePalette Palette;
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        { e.Graphics.Clear(Palette.Background); }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using (var pen = new Pen(Palette.Focus))
                e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
        }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected) return;
            using (var brush = new SolidBrush(Palette.Hover))
                e.Graphics.FillRectangle(brush, new Rectangle(Point.Empty, e.Item.Size));
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = !e.Item.Enabled ? Palette.Muted : e.Item.Selected ? Palette.SelectedText : Palette.Text;
            base.OnRenderItemText(e);
        }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using (var pen = new Pen(Palette.Line)) e.Graphics.DrawLine(pen, 8, y, e.Item.Width - 9, y);
        }
    }

    internal sealed partial class SettingsForm
    {
        private void ApplyTrayTheme(bool light)
        {
            var menu = tray.ContextMenuStrip;
            var renderer = menu.Renderer as TrayMenuRenderer;
            var palette = NativePalette.Resolve(light);
            if (renderer == null)
            {
                renderer = new TrayMenuRenderer { Palette = palette };
                menu.Renderer = renderer;
            }
            else
            {
                if (renderer.Palette.Background == palette.Background && renderer.Palette.Focus == palette.Focus &&
                    renderer.Palette.Text == palette.Text && renderer.Palette.Hover == palette.Hover &&
                    renderer.Palette.SelectedText == palette.SelectedText) return;
                renderer.Palette = palette;
            }
            menu.BackColor = palette.Background;
            menu.ForeColor = palette.Text;
            menu.Invalidate(true);
        }

        private void LocalizeTray()
        {
            if (tray == null) return;
            tray.ContextMenuStrip.Items[0].Text = UiText.Translate("설정 열기");
            tray.ContextMenuStrip.Items[3].Text = UiText.Translate("종료");
            pauseItem.Text = UiText.Translate(watchEnabled ? "감시 일시정지" : "감시 시작 / 다시 시작");
            tray.Text = Program.ProductName;
        }
    }
}
