using System.Windows;

namespace AnonGee.UI.Windows;

/// <summary>
/// The five window types every AnonGee window is built on. A window picks one with
/// <see cref="ToolWindow.Kind"/> and never sets its own size: the type fixes the shape
/// (aspect ratio) and sizes it as a share of the screen, so a tool looks the same on a wide
/// desktop and on a laptop. Content must fit without page scrolling (cards fold, tabs split);
/// only long lists and tables scroll inside themselves.
/// </summary>
/// <remarks>
/// Agreed with Akshad, 2026-12-10; made smaller on 2026-12-12 so the model stays visible
/// beside a tool (Workspace about a fifth of a 1920×1080 screen). The numbers live in
/// <see cref="WindowKinds"/>.
/// </remarks>
public enum WindowKind
{
    /// <summary>Not chosen. A <see cref="ToolWindow"/> with this kind fails the UI tests.</summary>
    Unset,

    /// <summary>Yes/no, messages, progress. Landscape 16:10, fixed size.</summary>
    Confirm,

    /// <summary>Small portrait: a list and a few buttons. 3:4.</summary>
    Picker,

    /// <summary>Small landscape: one task with one list. 3:2.</summary>
    Panel,

    /// <summary>Standard landscape: a list next to the steps. 3:2.</summary>
    Workspace,

    /// <summary>Large landscape: several areas at once. 16:10.</summary>
    Studio,
}

/// <summary>Size rule of one <see cref="WindowKind"/>.</summary>
/// <param name="Ratio">Width divided by height.</param>
/// <param name="WidthShare">Share of the work-area width the window aims for.</param>
/// <param name="MinWidth">Smallest width in DIPs (unless the screen itself is smaller).</param>
/// <param name="MaxWidth">Largest width in DIPs.</param>
/// <param name="Resizable">Whether the user may resize it (never below the computed size's minimum).</param>
public sealed record WindowKindSpec(double Ratio, double WidthShare, double MinWidth, double MaxWidth, bool Resizable);

/// <summary>The size table and the sizing rule.</summary>
public static class WindowKinds
{
    /// <summary>Largest share of the work-area height any window may take.</summary>
    public const double MaxHeightShare = 0.85;

    /// <summary>Largest share of the work-area width any window may take.</summary>
    public const double MaxWidthShare = 0.95;

    /// <summary>The spec of <paramref name="kind"/>.</summary>
    public static WindowKindSpec Spec(WindowKind kind) => kind switch
    {
        WindowKind.Confirm => new(16.0 / 10, 0.24, 400, 520, Resizable: false),
        WindowKind.Picker => new(3.0 / 4, 0.20, 360, 440, Resizable: true),
        WindowKind.Panel => new(3.0 / 2, 0.32, 560, 760, Resizable: true),
        WindowKind.Workspace => new(3.0 / 2, 0.40, 720, 900, Resizable: true),
        WindowKind.Studio => new(16.0 / 10, 0.55, 960, 1280, Resizable: true),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Pick a WindowKind for every ToolWindow."),
    };

    /// <summary>
    /// The window size for <paramref name="kind"/> on a screen whose usable area is
    /// <paramref name="workArea"/>: the share of the width, clamped to the min/max, at the
    /// kind's ratio; if that is too tall or wide for the screen, scaled down keeping the ratio.
    /// </summary>
    public static Size SizeFor(WindowKind kind, Size workArea)
    {
        var spec = Spec(kind);
        var width = Math.Clamp(workArea.Width * spec.WidthShare, spec.MinWidth, spec.MaxWidth);
        var height = width / spec.Ratio;

        var scale = Math.Min(1.0, Math.Min(workArea.Height * MaxHeightShare / height, workArea.Width * MaxWidthShare / width));
        return new Size(Math.Round(width * scale), Math.Round(height * scale));
    }
}
