using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using AnonGee.Core.Levels;

namespace AnonGee.Features.Structural.AutoLevel;

/// <summary>
/// The level stack drawn to scale. A table tells you the numbers; the drawing tells you the
/// shape of the building, which is how you spot the level someone typed as 35000 instead of 3500.
/// </summary>
/// <remarks>
/// Ported from <c>draw_stack</c> and the canvas handlers in AutoLevel's <c>script.py</c>; the
/// camera maths is <see cref="StackCamera"/>. Drawing reads the live <see cref="LevelRow"/>
/// behind each item, so a drag redraws without rebuilding the table. Colours come from the
/// theme's brushes, never from literals here.
/// </remarks>
public sealed class LevelStackView : FrameworkElement
{
    /// <summary>The rows to draw.</summary>
    public static readonly DependencyProperty ItemsProperty = DependencyProperty.Register(
        nameof(Items), typeof(IReadOnlyList<LevelRowItem>), typeof(LevelStackView),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Bump to redraw (ticks changed).</summary>
    public static readonly DependencyProperty VersionProperty = DependencyProperty.Register(
        nameof(Version), typeof(int), typeof(LevelStackView),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Drag snap step in millimetres; Shift while dragging ignores it.</summary>
    public static readonly DependencyProperty SnapMmProperty = DependencyProperty.Register(
        nameof(SnapMm), typeof(double), typeof(LevelStackView), new PropertyMetadata(10.0));

    // The drawing looks its brushes up itself, so WPF does not know that it depends on them.
    // This one follows the theme and redraws the view when light and dark are switched.
    private static readonly DependencyProperty InkProperty = DependencyProperty.Register(
        "Ink", typeof(Brush), typeof(LevelStackView),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly DependencyPropertyKey HintTextKey = DependencyProperty.RegisterReadOnly(
        nameof(HintText), typeof(string), typeof(LevelStackView), new PropertyMetadata(string.Empty));

    private static readonly DependencyPropertyKey BadgeTextKey = DependencyProperty.RegisterReadOnly(
        nameof(BadgeText), typeof(string), typeof(LevelStackView), new PropertyMetadata("—"));

    /// <summary>The line under the drawing.</summary>
    public static readonly DependencyProperty HintTextProperty = HintTextKey.DependencyProperty;

    /// <summary>Overall height (and zoom) for the card header.</summary>
    public static readonly DependencyProperty BadgeTextProperty = BadgeTextKey.DependencyProperty;

    private const double TextSize = 11.0;

    private readonly StackCamera _camera = new();
    private readonly List<(LevelRowItem Item, double Y)> _hits = [];
    private bool _dragging;
    private double _dragStartY;
    private double _dragStartMm;
    private double? _panStartY;
    private double? _panStartCenter;

    /// <summary>Creates the view; it takes keyboard-free mouse input only.</summary>
    public LevelStackView()
    {
        ClipToBounds = true;
        Focusable = false;

        SetResourceReference(InkProperty, "AG.Brush.Text.Primary");
    }

    /// <summary>Raised on a double-click on a level: the window edits its name in the table.</summary>
    public event EventHandler<LevelRowItem>? LevelDoubleClicked;

    /// <summary>The view model that owns the rows: selection and drags go through it.</summary>
    public AutoLevelViewModel? Host { get; set; }

    /// <inheritdoc cref="ItemsProperty"/>
    public IReadOnlyList<LevelRowItem>? Items
    {
        get => (IReadOnlyList<LevelRowItem>?)GetValue(ItemsProperty);
        set => SetValue(ItemsProperty, value);
    }

    /// <inheritdoc cref="VersionProperty"/>
    public int Version
    {
        get => (int)GetValue(VersionProperty);
        set => SetValue(VersionProperty, value);
    }

    /// <inheritdoc cref="SnapMmProperty"/>
    public double SnapMm
    {
        get => (double)GetValue(SnapMmProperty);
        set => SetValue(SnapMmProperty, value);
    }

    /// <inheritdoc cref="HintTextProperty"/>
    public string HintText => (string)GetValue(HintTextProperty);

    /// <inheritdoc cref="BadgeTextProperty"/>
    public string BadgeText => (string)GetValue(BadgeTextProperty);

    /// <summary>Zooms in about the middle.</summary>
    public void ZoomIn() => ZoomAbout(ActualHeight / 2.0, StackCamera.ZoomStep);

    /// <summary>Zooms out about the middle.</summary>
    public void ZoomOut() => ZoomAbout(ActualHeight / 2.0, 1.0 / StackCamera.ZoomStep);

    /// <summary>Shows the whole stack.</summary>
    public void Fit()
    {
        _camera.Fit();
        InvalidateVisual();
    }

    private double Usable => ActualHeight - StackCamera.TopPad - StackCamera.BottomPad;

    private List<double> Elevations() => (Items ?? []).Select(i => i.Row.ElevationMm).ToList();

    private ElevationWindow? CurrentWindow() => _camera.Window(Elevations());

    private void ZoomAbout(double y, double factor)
    {
        if (_camera.ZoomAbout(y, factor, Elevations(), Math.Max(0.0, Usable)))
        {
            InvalidateVisual();
        }
    }

    // ── drawing ──────────────────────────────────────────────────────

    /// <inheritdoc />
    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        _hits.Clear();
        var width = ActualWidth;
        var height = ActualHeight;

        // Transparent fill so empty space takes clicks (pan) and the wheel.
        drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, width, height));
        var usable = Usable;
        if (width < 20 || usable < 10)
        {
            return;
        }

        var text = GetValue(InkProperty) as Brush ?? SystemColors.ControlTextBrush;
        var muted = Brush("AG.Brush.Text.Secondary");
        var newBrush = Brush("AG.Brush.Status.Success");
        var edit = Brush("AG.Brush.Status.Info");
        var ghost = Brush("AG.Brush.Text.Disabled");
        var mark = Brush("AG.Brush.Select.Mark");
        var rule = Brush("AG.Brush.Line.Default");
        var font = new Typeface(TryFindResource("FontSans") as FontFamily ?? new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        var items = Items ?? [];
        if (items.Count == 0)
        {
            DrawText(drawingContext, "No levels yet.", font, TextSize, muted, dpi, new Point(12.0, (height / 2.0) - 8.0));
            SetValue(BadgeTextKey, "—");
            SetValue(HintTextKey, string.Empty);
            return;
        }

        var elevations = Elevations();
        if (_camera.Window(elevations) is not { } window)
        {
            return;
        }

        // Ground line, when zero is in view.
        if (window.Low <= 0.0 && window.High >= 0.0)
        {
            var groundY = StackCamera.YAt(0.0, window, usable);
            drawingContext.DrawLine(new Pen(rule, 6.0), new Point(4.0, groundY), new Point(width - 4.0, groundY));
        }

        double? previousY = null;
        double? previousElevation = null;
        double? lastLabelY = null;
        var hidden = 0;

        foreach (var item in items)
        {
            var row = item.Row;
            var y = StackCamera.YAt(row.ElevationMm, window, usable);
            if (!StackCamera.Visible(y, height))
            {
                (previousY, previousElevation) = (y, row.ElevationMm);
                continue;
            }

            var brush = row.State switch
            {
                LevelState.New => newBrush,
                LevelState.Rename or LevelState.Move or LevelState.Edit => edit,
                LevelState.Delete => ghost,
                _ => text,
            };
            var selected = item.IsChecked;
            _hits.Add((item, y));

            var pen = new Pen(brush, row.IsNew || selected ? 2.5 : 1.2);
            if (row.State == LevelState.Delete)
            {
                pen.DashStyle = new DashStyle([3.0, 2.0], 0.0);
            }

            drawingContext.DrawLine(pen, new Point(8.0, y), new Point(width - 8.0, y));

            if (selected)
            {
                drawingContext.DrawRectangle(mark, null, new Rect(0.0, y - 6.0, 3.0, 12.0));
            }

            // Names are dropped rather than overprinted when levels crowd together; the count
            // goes in the hint, because the fix is to zoom and the user should be told so.
            var room = lastLabelY is null || (lastLabelY.Value - y) >= StackCamera.LabelGap;
            if (room || selected)
            {
                var name = row.Name.Length > 0 ? row.Name : "(unnamed)";
                DrawText(drawingContext, name, font, TextSize, brush, dpi, new Point(10.0, y - 16.0), Math.Max(60.0, width - 78.0));
                DrawText(drawingContext, ElevationText.FormatMetres(row.ElevationMm), font, TextSize, muted, dpi, new Point(Math.Max(10.0, width - 56.0), y - 16.0));
                lastLabelY = y;
            }
            else
            {
                hidden++;
            }

            // The gap to the level below, written in the middle of it.
            if (previousY is { } py && previousElevation is { } pe && py - y > 44.0)
            {
                DrawText(drawingContext, (row.ElevationMm - pe).ToString("F0", CultureInfo.InvariantCulture), font, TextSize, ghost, dpi, new Point(12.0, ((y + py) / 2.0) - 8.0));
            }

            (previousY, previousElevation) = (y, row.ElevationMm);
        }

        if (_camera.Zoom > StackCamera.ZoomMin + 0.001)
        {
            SetValue(BadgeTextKey, string.Create(CultureInfo.InvariantCulture, $"{window.Span / 1000.0:F3} m · {_camera.Zoom:F1}×"));
        }
        else if (StackCamera.Bounds(elevations) is { } bounds)
        {
            SetValue(BadgeTextKey, string.Create(CultureInfo.InvariantCulture, $"{bounds.Span / 1000.0:F3} m"));
        }

        var hint = hidden > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{hidden} name{(hidden == 1 ? string.Empty : "s")} hidden")
            : string.Empty;

        SetValue(HintTextKey, hint);
    }

    private Brush Brush(string key) => TryFindResource(key) as Brush ?? SystemColors.ControlTextBrush;

    private static void DrawText(DrawingContext dc, string value, Typeface font, double size, Brush brush, double dpi, Point at, double maxWidth = 0)
    {
        var formatted = new FormattedText(value, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, font, size, brush, dpi);
        if (maxWidth > 0)
        {
            formatted.MaxTextWidth = maxWidth;
            formatted.MaxLineCount = 1;
            formatted.Trimming = TextTrimming.CharacterEllipsis;
        }

        dc.DrawText(formatted, at);
    }

    // ── mouse ────────────────────────────────────────────────────────

    /// <inheritdoc />
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnMouseWheel(e);
        if (CurrentWindow() is not { } window)
        {
            return;
        }

        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            _camera.Nudge(e.Delta > 0 ? 0.15 : -0.15, window);
            InvalidateVisual();
        }
        else
        {
            ZoomAbout(e.GetPosition(this).Y, e.Delta > 0 ? StackCamera.ZoomStep : 1.0 / StackCamera.ZoomStep);
        }

        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnMouseLeftButtonDown(e);
        var point = e.GetPosition(this);
        var item = StackCamera.Nearest(_hits, point.Y);

        if (e.ClickCount >= 2)
        {
            if (item is not null)
            {
                Host?.TickOnly(item);
                LevelDoubleClicked?.Invoke(this, item);
            }

            e.Handled = true;
            return;
        }

        if (item is not null)
        {
            Host?.TickOnly(item);
            if (Host?.BeginDrag(item) == true)
            {
                _dragging = true;
                _dragStartY = point.Y;
                _dragStartMm = item.Row.ElevationMm;
                CaptureMouse();
            }
        }
        else if (CurrentWindow() is not null)
        {
            _panStartY = point.Y;
            _panStartCenter = _camera.CenterMm;
            CaptureMouse();
        }

        InvalidateVisual();
        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnMouseMove(MouseEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnMouseMove(e);
        if (!_dragging && _panStartY is null)
        {
            return;
        }

        var usable = Usable;
        if (usable < 10 || CurrentWindow() is not { } window)
        {
            return;
        }

        var point = e.GetPosition(this);
        if (_dragging)
        {
            var value = _dragStartMm - ((point.Y - _dragStartY) * StackCamera.MmPerPixel(window, usable));
            if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
            {
                value = StackCamera.Snap(value, SnapMm);
            }

            Host?.DragTo(value);
        }
        else if (_panStartY is { } startY)
        {
            _camera.PanPixels(point.Y - startY, window, usable, _panStartCenter);
        }

        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnMouseLeftButtonUp(e);
        var wasDragging = _dragging;
        _dragging = false;
        _panStartY = null;
        _panStartCenter = null;
        ReleaseMouseCapture();
        if (wasDragging)
        {
            Host?.EndDrag();
        }

        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);

        // Alt-Tab mid-drag: settle the drag rather than leave a checkpoint hanging.
        if (_dragging)
        {
            _dragging = false;
            Host?.EndDrag();
        }

        _panStartY = null;
        _panStartCenter = null;
    }
}
