using System.Windows;
using AnonGee.Features.Rebar.Resources;

namespace AnonGee.Features.Rebar.BbsGenerator;

/// <summary>BBS Generator window. All behaviour is in <see cref="BbsGeneratorViewModel"/>.</summary>
public partial class BbsGeneratorWindow
{
    /// <summary>Tool key: ribbon button, icon folder and window key.</summary>
    public const string ToolKey = "BbsGenerator";

    /// <summary>Creates the window and starts loading the filter lists.</summary>
    public BbsGeneratorWindow(BbsGeneratorViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
        Icon = ToolIcons.Load(ToolKey, 32);
        Loaded += async (_, _) => await viewModel.InitializeCommand.ExecuteAsync(null).ConfigureAwait(true);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
