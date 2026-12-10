using System.Windows;

namespace AnonGee.Features.Rebar.BbsGenerator;

/// <summary>Modal editor for one candidate-parameter list. Behaviour is in <see cref="ParameterListViewModel"/>.</summary>
public partial class ParameterListWindow
{
    /// <summary>Creates the window.</summary>
    public ParameterListWindow(ParameterListViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
    }

    private void OnSaveClick(object sender, RoutedEventArgs e) => DialogResult = true;
}
