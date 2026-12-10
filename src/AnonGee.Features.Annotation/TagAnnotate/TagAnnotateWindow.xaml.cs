using System.Windows;
using AnonGee.Features.Annotation.Resources;

namespace AnonGee.Features.Annotation.TagAnnotate;

/// <summary>Tag and Annotate window. All behaviour is in <see cref="TagAnnotateViewModel"/>.</summary>
public partial class TagAnnotateWindow
{
    /// <summary>Creates the window and reads the active view.</summary>
    public TagAnnotateWindow(TagAnnotateViewModel viewModel, string iconKey)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
        Icon = ToolIcons.Load(iconKey, 32);
        Loaded += async (_, _) => await viewModel.LoadCommand.ExecuteAsync(null).ConfigureAwait(true);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
