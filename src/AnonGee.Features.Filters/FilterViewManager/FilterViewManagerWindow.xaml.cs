using System.Diagnostics;
using System.Windows;
using AnonGee.Core.Diagnostics;
using AnonGee.Features.Filters.Resources;
using Microsoft.Win32;

namespace AnonGee.Features.Filters.FilterViewManager;

/// <summary>
/// Filter View Manager window. Behaviour is in <see cref="FilterViewManagerViewModel"/>; the
/// window answers the questions that need its own dialogs.
/// </summary>
public partial class FilterViewManagerWindow : IFilterViewPrompts
{
    /// <summary>Creates the window; <paramref name="createViewModel"/> receives the window as its prompts.</summary>
    public FilterViewManagerWindow(Func<IFilterViewPrompts, FilterViewManagerViewModel> createViewModel, string iconKey)
    {
        ArgumentNullException.ThrowIfNull(createViewModel);
        InitializeComponent();
        var viewModel = createViewModel(this);
        DataContext = viewModel;
        Icon = ToolIcons.Load(iconKey, 32);
        Loaded += async (_, _) => await viewModel.ReadModelCommand.ExecuteAsync(null).ConfigureAwait(true);
    }

    /// <inheritdoc/>
    public IReadOnlyList<long>? PickViews(IReadOnlyList<ViewEntry> views, string heading)
    {
        var picker = new ViewPickerWindow(views, heading) { Owner = this };
        return picker.ShowDialog() == true ? picker.Chosen : null;
    }

    /// <inheritdoc/>
    public string? ConfirmFilterName(string message, string name, string detail)
    {
        var dialog = new FilterNameWindow(message, name, detail) { Owner = this };
        return dialog.ShowDialog() == true ? dialog.FilterName : null;
    }

    /// <inheritdoc/>
    public string? ChooseSharedFile(string? current)
    {
        // A FILE, not a folder: several people picking the same file is what sharing one set
        // means, and the first to save creates it, so it need not exist yet.
        var dialog = new OpenFileDialog
        {
            Title = "Choose the shared rules file",
            Filter = "Filter View rules (*.json)|*.json|All files (*.*)|*.*",
            CheckFileExists = false,
            FileName = current ?? Core.Filters.FilterRuleStore.FileName,
        };
        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    /// <inheritdoc/>
    public void OpenFolder(string path)
    {
        try
        {
            using var _ = Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            FileLog.Error($"Could not open {path}", ex);
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
