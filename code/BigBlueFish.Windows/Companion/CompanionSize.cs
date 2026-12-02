using System;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace BigBlueFish.Windows;

// 「大小…」 on the first level of the right-click menu: her size typed in as a percentage (50–200 %, the same range as the
// size slider in the settings), nudged by 5 % with − / +, the arrow keys or the mouse wheel, or picked from a few presets.
// She keeps her feet where they were. While she is still growing up, a size chosen here is her size from then on.
internal static class CompanionSize
{
    internal const int Min = 50, Max = 200, Step = 5;
    internal static readonly int[] Presets = [50, 75, 100, 125, 150, 200];

    internal static int Percent(double scale) => (int)Math.Round(scale * 100);

    // What the owner typed, as a percentage (not yet clamped): "120", "120%", "１２０％", "120 %" → 120; a factor such as "1.5",
    // "1.5倍" or "2x" → 150 / 200 (a bare number up to 4 is read as a factor: nobody wants her at 2 %). Null when it is no size.
    internal static double? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        string s = text.Normalize(NormalizationForm.FormKC).Trim().Replace(" ", "").Replace("百分之", "");
        bool percent = s.EndsWith('%'), times = s.EndsWith('倍') || s.EndsWith('x') || s.EndsWith('X') || s.EndsWith('×');
        if (percent || times) s = s[..^1];
        if (s.Length == 0 || !double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) || !double.IsFinite(value) || value <= 0)
            return null;
        if (times || !percent && value <= 4) value *= 100;
        return value;
    }

    internal static int Clamp(double percent) => (int)Math.Clamp(Math.Round(percent), Min, Max);
}

public partial class MainWindow
{
    // A new size that keeps her feet where they were (growing up and the owner's own sizes both go through here).
    private void ResizeKeepingFeet(double scale)
    {
        double bottom = Top + Height, center = Left + Width / 2;
        preferences.Scale = scale;
        ApplyCompanionScale(false);
        Left = center - Width / 2;
        Top = bottom - Height;
        ClampCompanion();
        anchor = new Point(Left, Top);
        SaveCompanion();
    }

    // The owner's size, from the 「大小…」 panel. While she grows up it ends the growing: she stays at the chosen size.
    private void SetOwnerSize(int percent)
    {
        if (EggActive) return;
        double scale = CompanionSize.Clamp(percent) / 100.0;
        if (Math.Abs(scale - preferences.Scale) < .001) return;
        ResizeKeepingFeet(scale);
        if (Growing)
        {
            bond.Stage = CompanionGrowth.Grown;
            bond.Growth = 100;
            growthPending = 0;
            SaveBondSoon();
            Say("鱼鱼就长到主人选的这么大啦～");
        }
    }

    private void ShowSizePanel()
    {
        if (EggActive) { EggPoked(); return; }
        var blue = new SolidColorBrush(global::BigBlueFish.Windows.CompanionBubble.HairBlue);
        var body = new StackPanel();
        var note = new TextBlock { Foreground = Brushes.SlateGray, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
        body.Children.Add(note);

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        Button Small(string text, string name)
        {
            var button = new Button { Content = text, MinWidth = 32, MinHeight = 30, Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 0, 6, 0) };
            System.Windows.Automation.AutomationProperties.SetName(button, name);
            return button;
        }
        var smaller = Small("−", "缩小 5%");
        var input = new TextBox { Width = 64, MinHeight = 30, FontSize = 14, Padding = new Thickness(6, 3, 6, 3), Foreground = blue,
            HorizontalContentAlignment = HorizontalAlignment.Right, VerticalContentAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(input, "大小（百分比）");
        var unit = new TextBlock { Text = "%", Foreground = blue, FontSize = 14, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 8, 0) };
        var bigger = Small("+", "放大 5%");
        var apply = BigBlueFish.Deployment.ModernUI.Button("应用", () => { }, true);
        apply.MinHeight = 30;
        row.Children.Add(smaller);
        row.Children.Add(input);
        row.Children.Add(unit);
        row.Children.Add(bigger);
        row.Children.Add(apply);
        body.Children.Add(row);

        var presets = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        body.Children.Add(presets);
        var status = new TextBlock { Foreground = Brushes.SlateGray, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
        body.Children.Add(status);

        void Show()
        {
            int now = CompanionSize.Percent(preferences.Scale);
            note.Text = Growing
                ? $"鱼鱼正在长大（{bond.Growth:0}%）。在这里改大小，她就停在你选的大小，不再自己长。"
                : $"直接输入 {CompanionSize.Min}–{CompanionSize.Max} 之间的数（也可以写 1.5 倍），按回车或点「应用」；方向键 ↑ ↓、鼠标滚轮每次 {CompanionSize.Step}%。";
            input.Text = now.ToString(CultureInfo.InvariantCulture);
            input.SelectAll();
            smaller.IsEnabled = now > CompanionSize.Min;
            bigger.IsEnabled = now < CompanionSize.Max;
        }
        void Set(int percent, string? why = null)
        {
            SetOwnerSize(percent);
            Show();
            status.Text = why ?? $"现在是 {CompanionSize.Percent(preferences.Scale)}%。";
            if (petPanel != null) PlacePanel(petPanel);
        }
        void Typed()
        {
            if (CompanionSize.Parse(input.Text) is not { } wanted)
            {
                status.Text = $"没看懂「{input.Text.Trim()}」：写个数就好，比如 80 或 150。";
                input.SelectAll();
                return;
            }
            int percent = CompanionSize.Clamp(wanted);
            Set(percent, Math.Abs(percent - wanted) >= .5
                ? $"最小 {CompanionSize.Min}%、最大 {CompanionSize.Max}%，就按 {percent}% 啦。"
                : null);
        }
        void Nudge(int sign)
        {
            int now = CompanionSize.Percent(preferences.Scale);
            // from 103 % the first step up lands on 105 %, then on in steps of 5
            int next = sign > 0 ? (now / CompanionSize.Step + 1) * CompanionSize.Step : (now + CompanionSize.Step - 1) / CompanionSize.Step * CompanionSize.Step - CompanionSize.Step;
            Set(next);
        }
        smaller.Click += (_, _) => Nudge(-1);
        bigger.Click += (_, _) => Nudge(1);
        apply.Click += (_, _) => Typed();
        input.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { e.Handled = true; Typed(); }
            else if (e.Key == Key.Up) { e.Handled = true; Nudge(1); }
            else if (e.Key == Key.Down) { e.Handled = true; Nudge(-1); }
        };
        input.PreviewMouseWheel += (_, e) => { e.Handled = true; Nudge(e.Delta > 0 ? 1 : -1); };
        foreach (int preset in CompanionSize.Presets)
        {
            int value = preset;
            var button = new Button { Content = $"{value}%", MinHeight = 0, MinWidth = 0, FontSize = 12, Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 0, 6, 6) };
            button.Click += (_, _) => Set(value);
            presets.Children.Add(button);
        }

        Show();
        status.Text = $"现在是 {CompanionSize.Percent(preferences.Scale)}%。设置 → 陪伴与外观 里的「缩放」是同一个大小。";
        ShowPetPanel("鱼鱼的大小", body, 330, false);
        input.Focus();
        input.SelectAll();
    }
}
