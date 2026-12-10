using System.Windows;
using AnonGee.Features.Modeling.Resources;

namespace AnonGee.Features.Modeling.Inp;

/// <summary>The window of BIM Generation and FramewinToBIM. All behaviour is in <see cref="InpBuildViewModel"/>.</summary>
public partial class InpBuildWindow
{
    /// <summary>Creates the window; it reads the model's types once it is shown.</summary>
    public InpBuildWindow(InpBuildViewModel viewModel, string toolKey)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
        Icon = ToolIcons.Load(toolKey, 32);
        Loaded += (_, _) => viewModel.LoadCommand.Execute(null);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
