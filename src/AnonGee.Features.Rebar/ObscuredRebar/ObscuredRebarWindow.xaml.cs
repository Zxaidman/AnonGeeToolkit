using System.Windows;
using AnonGee.Features.Rebar.Resources;

namespace AnonGee.Features.Rebar.ObscuredRebar;

/// <summary>Obscured Rebar window. All behaviour is in <see cref="ObscuredRebarViewModel"/>.</summary>
public partial class ObscuredRebarWindow
{
    /// <summary>Tool key: ribbon button, icon folder and window key.</summary>
    public const string ToolKey = "ObscuredRebar";

    /// <summary>Creates the window and starts loading.</summary>
    public ObscuredRebarWindow(ObscuredRebarViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
        Icon = ToolIcons.Load(ToolKey, 32);
        Loaded += async (_, _) => await viewModel.LoadCommand.ExecuteAsync(null).ConfigureAwait(true);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
