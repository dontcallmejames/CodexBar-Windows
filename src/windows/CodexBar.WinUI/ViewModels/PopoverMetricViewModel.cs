namespace CodexBar.WinUI.ViewModels;

public sealed record PopoverMetricViewModel(
    string Title,
    double PercentValue,
    string PercentText,
    string ResetText)
{
    public Microsoft.UI.Xaml.Visibility CaptionVisibility => string.IsNullOrEmpty(ResetText)
        ? Microsoft.UI.Xaml.Visibility.Collapsed : Microsoft.UI.Xaml.Visibility.Visible;
}
