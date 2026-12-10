using System.Windows;
using System.Windows.Interop;
using AnonGee.Core.Results;
using AnonGee.UI.Dialogs;
using AnonGee.UI.Lists;
using Microsoft.Win32;

namespace AnonGee.UI.Windows;

/// <summary>Themed dialogs owned by the focused tool window, or by Revit when none has focus.</summary>
/// <remarks>
/// Revit has no WPF <c>Application.Current</c>, so ownership comes from the window manager
/// (AnonGee windows) and the owner provider (Revit's main window).
/// </remarks>
public sealed class DialogService : IDialogService
{
    private static readonly string[] OkButton = ["OK"];

    private readonly IWindowManager _windows;
    private readonly IOwnerWindowProvider _owner;

    /// <summary>Creates the service.</summary>
    public DialogService(IWindowManager windows, IOwnerWindowProvider owner)
    {
        _windows = windows ?? throw new ArgumentNullException(nameof(windows));
        _owner = owner ?? throw new ArgumentNullException(nameof(owner));
    }

    /// <inheritdoc />
    public void Alert(string title, string message, MessageKind kind = MessageKind.Info) =>
        ShowModal(new MessageWindow(title, message, kind, OkButton, cancelIndex: 0));

    /// <inheritdoc />
    public bool Confirm(string title, string message, string confirmText = "OK", MessageKind kind = MessageKind.Info)
    {
        var window = new MessageWindow(title, message, kind, ["Cancel", confirmText], cancelIndex: 0);
        ShowModal(window);
        return window.ChosenIndex == 1;
    }

    /// <inheritdoc />
    public bool ConfirmWarning(string title, string message)
    {
        var window = new MessageWindow(title, message, MessageKind.Warning, ["No", "Yes"], cancelIndex: 0);
        ShowModal(window);
        return window.ChosenIndex == 1;
    }

    /// <inheritdoc />
    public int Choose(string title, string message, IReadOnlyList<string> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var window = new ChoiceWindow(title, message, options);
        ShowModal(window);
        return window.ChosenIndex;
    }

    /// <inheritdoc />
    public IReadOnlyList<T>? Pick<T>(PickListRequest<T> request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var list = new CheckList<T>();
        list.Reset(request.Items, request.KeepOrder);
        if (!request.AllowMultiple)
        {
            KeepSingleTick(list);
        }

        var window = new PickListWindow(request.Title, request.Prompt, request.ConfirmText, list, () => list.CheckedCount > 0);
        return ShowModal(window) ? list.CheckedValues : null;
    }

    /// <inheritdoc />
    public void ShowReport(RunReport report) => ShowModal(new ReportWindow(report));

    /// <inheritdoc />
    public string? OpenFile(string title, string filter, string? initialDirectory = null)
    {
        var dialog = new OpenFileDialog { Title = title, Filter = filter, CheckFileExists = true, Multiselect = false };
        if (!string.IsNullOrEmpty(initialDirectory))
        {
            dialog.InitialDirectory = initialDirectory;
        }

        return dialog.ShowDialog(OwnerWindow()) == true ? dialog.FileName : null;
    }

    /// <inheritdoc />
    public string? SaveFile(string title, string filter, string defaultFileName, string? initialDirectory = null)
    {
        var dialog = new SaveFileDialog { Title = title, Filter = filter, FileName = defaultFileName, OverwritePrompt = true, AddExtension = true };
        if (!string.IsNullOrEmpty(initialDirectory))
        {
            dialog.InitialDirectory = initialDirectory;
        }

        return dialog.ShowDialog(OwnerWindow()) == true ? dialog.FileName : null;
    }

    /// <inheritdoc />
    public string? PickFolder(string title, string? initialDirectory = null)
    {
        var dialog = new OpenFolderDialog { Title = title, Multiselect = false };
        if (!string.IsNullOrEmpty(initialDirectory))
        {
            dialog.InitialDirectory = initialDirectory;
        }

        return dialog.ShowDialog(OwnerWindow()) == true ? dialog.FolderName : null;
    }

    /// <summary>Ticking a row unticks the others, turning the check list into a single pick.</summary>
    private static void KeepSingleTick<T>(CheckList<T> list)
    {
        var updating = false;
        foreach (var row in list.Items)
        {
            row.PropertyChanged += (sender, e) =>
            {
                if (updating || e.PropertyName != nameof(SelectableItem<T>.IsChecked) || sender is not SelectableItem<T> { IsChecked: true } ticked)
                {
                    return;
                }

                updating = true;
                foreach (var other in list.Items.Where(r => !ReferenceEquals(r, ticked)))
                {
                    other.IsChecked = false;
                }

                updating = false;
            };
        }
    }

    private bool ShowModal(Window window)
    {
        var owner = _windows.ActiveWindow;
        if (owner is not null)
        {
            window.Owner = owner;
        }
        else if (_owner.OwnerHandle != IntPtr.Zero)
        {
            _ = new WindowInteropHelper(window) { Owner = _owner.OwnerHandle };
        }
        else
        {
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        return window.ShowDialog() == true;
    }

    /// <summary>A WPF owner for the Win32 file dialogs, or null (they then use the active window).</summary>
    private Window? OwnerWindow() => _windows.ActiveWindow;
}
