using System.Windows;
using AnonGee.Features.Rebar.Resources;

namespace AnonGee.Features.Rebar.CopyRebarVisibility;

/// <summary>Copy Rebar Visibility window. All behaviour is in <see cref="CopyRebarVisibilityViewModel"/>.</summary>
public partial class CopyRebarVisibilityWindow
{
    /// <summary>Tool key: ribbon button, icon folder and window key.</summary>
    public const string ToolKey = "CopyRebarVisibility";

    /// <summary>Creates the window and starts loading.</summary>
    public CopyRebarVisibilityWindow(CopyRebarVisibilityViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
        Icon = ToolIcons.Load(ToolKey, 32);
        Loaded += async (_, _) => await viewModel.LoadCommand.ExecuteAsync(null).ConfigureAwait(true);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
