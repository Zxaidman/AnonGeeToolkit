using System.Windows;
using System.Windows.Threading;
using AnonGee.Features.Modeling.Resources;

namespace AnonGee.Features.Modeling.Bridge;

/// <summary>Bridge Listener window. All behaviour is in <see cref="BridgeListenerViewModel"/>.</summary>
public partial class BridgeListenerWindow
{
    /// <summary>The window's tool key (icon and single-instance key).</summary>
    public const string ToolKey = "BridgeListener";

    private readonly BridgeListenerViewModel _viewModel;
    private readonly DispatcherTimer _timer;

    /// <summary>Creates the window and starts its one-second refresh.</summary>
    public BridgeListenerWindow(BridgeListenerViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        DataContext = viewModel;
        Icon = ToolIcons.Load(ToolKey, 32);
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += OnTick;
        _timer.Start();
        Loaded += (_, _) => viewModel.RefreshCommand.Execute(null);
        Closed += OnClosed;
    }

    private void OnTick(object? sender, EventArgs e) => _viewModel.RefreshCommand.Execute(null);

    private void OnClosed(object? sender, EventArgs e)
    {
        _timer.Stop();
        _timer.Tick -= OnTick;
        _viewModel.Closing();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
