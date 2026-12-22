using CommunityToolkit.Mvvm.ComponentModel;

namespace AnonGee.UI.Appearance;

/// <summary>The Settings window. A choice applies and saves at once, so there is nothing to confirm.</summary>
public sealed class SettingsViewModel : ObservableObject
{
    private readonly AppearanceService _appearance;

    /// <summary>Creates the view model over the add-in's one appearance service.</summary>
    public SettingsViewModel(AppearanceService appearance) =>
        _appearance = appearance ?? throw new ArgumentNullException(nameof(appearance));

    /// <inheritdoc cref="AppearanceService.Theme"/>
    public AppearanceMode Theme
    {
        get => _appearance.Theme;
        set => SetProperty(_appearance.Theme, value, _appearance, static (service, theme) => service.Theme = theme);
    }
}
