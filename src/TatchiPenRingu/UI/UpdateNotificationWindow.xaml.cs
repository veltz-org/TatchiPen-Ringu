using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TatchiPenRingu.Core;
using TatchiPenRingu.Services;

namespace TatchiPenRingu.UI;

public enum UpdatePopupChoice
{
    Dismissed,
    UpdateNow,
    IgnoreVersion,
    DontShowAgain
}

/// <summary>
/// Silent, non-intrusive bottom-right update notification card with Update Now, Ignore, and Don't Show Again.
/// Plays ZERO notification sounds and never steals keyboard/stylus focus.
/// </summary>
public partial class UpdateNotificationWindow : Window
{
    private readonly UpdateCheckResult _check;
    private readonly AppSettings _settings;

    public UpdatePopupChoice Choice { get; private set; } = UpdatePopupChoice.Dismissed;
    public event Action<UpdatePopupChoice, UpdateCheckResult>? ChoiceSelected;

    public UpdateNotificationWindow(AppSettings settings, UpdateCheckResult check)
    {
        _settings = settings;
        _check = check;
        InitializeComponent();

        ApplyTheme();

        LblTitle.Text = $"Update v{check.LatestVersion} Available";
        LblSubtitle.Text = $"{AppPaths.AppDisplayName}  •  Installed v{check.CurrentVersion}";
        LblSummary.Text = BuildShortSummary(check.ReleaseNotes);

        Loaded += (_, _) => PositionBottomRight();
    }

    public static bool ShouldShowPopup(AppSettings settings, UpdateCheckResult check)
    {
        if (!check.Success || !check.UpdateAvailable) return false;
        if (settings.SuppressUpdatePopups) return false;
        if (!string.IsNullOrWhiteSpace(settings.IgnoredUpdateVersion) &&
            string.Equals(AutoUpdateService.NormalizeVersion(settings.IgnoredUpdateVersion),
                          AutoUpdateService.NormalizeVersion(check.LatestVersion),
                          StringComparison.OrdinalIgnoreCase))
            return false;
        return true;
    }

    private void ApplyTheme()
    {
        bool isLight = _settings.IsEffectiveAppLightTheme();
        var accent = ActionRingWindow.ParseHex(_settings.WheelAccentColorHex, Color.FromRgb(0x4C, 0x9A, 0xFF));
        bool brightAccent = AppSettings.IsBrightHex(_settings.WheelAccentColorHex);

        var bmp = DynamicIconRenderer.RenderWpfBitmapSource(_settings.WheelAccentColorHex, isLight, 64);
        PopupAppIcon.Source = bmp;
        try { Icon = bmp; } catch { }

        var bg = isLight ? Color.FromRgb(255, 255, 255) : Color.FromRgb(20, 28, 43);
        var border = isLight ? Color.FromRgb(203, 213, 225) : Color.FromRgb(56, 73, 102);
        var primary = isLight ? Color.FromRgb(15, 23, 42) : Color.FromRgb(248, 250, 252);
        var secondary = isLight ? Color.FromRgb(71, 85, 105) : Color.FromRgb(186, 200, 220);
        var secBtnBg = isLight ? Color.FromRgb(241, 245, 249) : Color.FromRgb(28, 39, 59);

        RootCard.Background = new SolidColorBrush(bg);
        RootCard.BorderBrush = new SolidColorBrush(accent);
        LblTitle.Foreground = new SolidColorBrush(primary);
        LblSubtitle.Foreground = new SolidColorBrush(accent);
        LblSummary.Foreground = new SolidColorBrush(secondary);
        BtnClose.Foreground = new SolidColorBrush(secondary);

        StylePillButton(BtnDontShow, secBtnBg, border, secondary);
        StylePillButton(BtnIgnore, secBtnBg, border, primary);
        StylePillButton(BtnUpdate, accent, accent, brightAccent ? Color.FromRgb(15, 23, 42) : Colors.White);
    }

    private static void StylePillButton(Button btn, Color bg, Color border, Color fg)
    {
        btn.Background = new SolidColorBrush(bg);
        btn.BorderBrush = new SolidColorBrush(border);
        btn.Foreground = new SolidColorBrush(fg);
        btn.BorderThickness = new Thickness(1.1);
        btn.Template = BuildRoundedTemplate();
    }

    private static ControlTemplate BuildRoundedTemplate()
    {
        var borderFactory = new FrameworkElementFactory(typeof(Border));
        borderFactory.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
        borderFactory.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
        borderFactory.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
        borderFactory.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
        borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));

        var contentFactory = new FrameworkElementFactory(typeof(ContentPresenter));
        contentFactory.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        contentFactory.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        borderFactory.AppendChild(contentFactory);

        return new ControlTemplate(typeof(Button)) { VisualTree = borderFactory };
    }

    private void PositionBottomRight()
    {
        var work = SystemParameters.WorkArea;
        Left = work.Right - ActualWidth - 14;
        Top = work.Bottom - ActualHeight - 14;
    }

    private static string BuildShortSummary(string? notes)
    {
        if (string.IsNullOrWhiteSpace(notes))
            return "A new verified release is ready to install with SHA-256 verification and automatic rollback.";

        string clean = notes.Replace("#", "").Replace("*", "").Trim();
        var firstLine = clean.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? "";
        if (firstLine.Length > 140) firstLine = firstLine[..137] + "...";
        return string.IsNullOrWhiteSpace(firstLine)
            ? "A new verified release is ready to install with SHA-256 verification and automatic rollback."
            : firstLine;
    }

    private void UpdateNow_Click(object sender, RoutedEventArgs e) => Complete(UpdatePopupChoice.UpdateNow);
    private void Ignore_Click(object sender, RoutedEventArgs e) => Complete(UpdatePopupChoice.IgnoreVersion);
    private void DontShowAgain_Click(object sender, RoutedEventArgs e) => Complete(UpdatePopupChoice.DontShowAgain);
    private void Close_Click(object sender, RoutedEventArgs e) => Complete(UpdatePopupChoice.Dismissed);

    private void Complete(UpdatePopupChoice choice)
    {
        Choice = choice;
        ChoiceSelected?.Invoke(choice, _check);
        Close();
    }
}
