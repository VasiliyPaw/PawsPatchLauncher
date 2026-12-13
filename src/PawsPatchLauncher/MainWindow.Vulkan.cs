using System.Windows;

namespace PawsPatchLauncher;

public partial class MainWindow
{
    private void RefreshVulkanControls()
    {
        VulkanCard.Visibility = _activePage == "modules" && !DataOnlyMode && VulkanRenderer.Available(_settings, _channel)
            ? Visibility.Visible : Visibility.Collapsed;
        var previous = _initializing; _initializing = true;
        try
        {
            VulkanToggle.IsChecked = _settings.ArcaneVulkan;
            VulkanToggle.IsEnabled = !_busy && VulkanCard.Visibility == Visibility.Visible;
            VulkanTitle.Text = _text["modules.vulkan"];
            VulkanDescription.Text = _text["modules.vulkan.desc"];
            System.Windows.Automation.AutomationProperties.SetName(VulkanToggle, VulkanTitle.Text);
        }
        finally { _initializing = previous; }
    }

    private void VulkanChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing || _busy || DataOnlyMode || !VulkanRenderer.Available(_settings, _channel)) return;
        var appearance = CaptureAppearance();
        _settings.ArcaneVulkan = VulkanToggle.IsChecked == true;
        _settingsStore.Save(_settings);
        InvalidateReadiness();
        RefreshStatus();
        HighlightAppearanceChanges(appearance);
    }
}
