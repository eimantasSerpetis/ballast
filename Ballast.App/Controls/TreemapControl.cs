using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Ballast.App.ViewModels;
using Ballast.Core.Formatting;
using Ballast.Core.Scanning;
using Ballast.Core.Visualization;

namespace Ballast.App.Controls;

/// <summary>
/// Custom-rendered squarified treemap (slice 09). Draws the tile list produced by
/// <see cref="TreemapBuilder"/> via <c>DrawingContext</c>, skipping empty and out-of-view
/// rectangles; the builder's collapse rule already bounds the tile count by viewport area.
/// Owns hover tooltip (drawn in-render), click-to-zoom, right-click menu and keyboard
/// navigation; folder navigation itself goes through <see cref="TreemapTabViewModel"/>.
/// </summary>
public sealed class TreemapControl : Control
{
    private static readonly IBrush BackgroundBrush = Immutable(0x1B1B1F);
    private static readonly IBrush SeparatorBrush = Immutable(0x1B1B1F);
    private static readonly IBrush ToolTipBackBrush = Immutable(0x252530);
    private static readonly IBrush ToolTipTextBrush = Immutable(0xF2F2F2);

    private static readonly Pen FolderBorderPen = new(TreemapPalette.FolderBorder, 2);
    private static readonly Pen TileSeparatorPen = new(SeparatorBrush, 1);
    private static readonly Pen FocusPen = new(TreemapPalette.Focus, 2);

    private static readonly Typeface UiTypeface = new("Segoe UI");

    private TreemapTabViewModel? _viewModel;
    private List<TreemapTile> _tiles = [];
    private int _focusIndex = -1;
    private int _hoverIndex = -1;
    private Point _hoverPoint;

    public TreemapControl()
    {
        Focusable = true;
        PropertyChanged += (_, e) =>
        {
            if (e.Property == BoundsProperty)
            {
                Rebuild();
            }
        };
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }

        _viewModel = DataContext as TreemapTabViewModel;
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        }

        Rebuild();
    }

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TreemapTabViewModel.CurrentFolder))
        {
            Rebuild();
        }
    }

    private TreemapTabViewModel? ViewModel => _viewModel;

    /// <summary>Recomputes the tile set for the current folder and viewport.</summary>
    private void Rebuild()
    {
        _focusIndex = -1;
        _hoverIndex = -1;
        if (_viewModel is null || Bounds.Width < TreemapBuilder.MinTilePixelSize || Bounds.Height < TreemapBuilder.MinTilePixelSize)
        {
            _tiles = [];
        }
        else
        {
            _tiles = [.. TreemapBuilder.Build(_viewModel.CurrentFolder, Bounds.Width, Bounds.Height)];
        }

        if (_tiles.Count > 0)
        {
            _focusIndex = 0;
        }

        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        context.FillRectangle(BackgroundBrush, bounds);

        // Painter's order from the builder: folders before their children; skip anything
        // empty or fully outside the viewport (virtualization by visibility).
        foreach (var tile in _tiles)
        {
            var rect = tile.Rect;
            if (rect.IsEmpty || rect.X >= bounds.Right || rect.Y >= bounds.Bottom)
            {
                continue;
            }

            var avRect = new Rect(rect.X, rect.Y, rect.Width, rect.Height);
            context.FillRectangle(BrushFor(tile), avRect);
            context.DrawRectangle(null, tile.IsFolder ? FolderBorderPen : TileSeparatorPen, avRect);

            if (tile.IsOtherTile && rect.Width > 70 && rect.Height > 30)
            {
                DrawCenteredText(context, $"Other ({tile.ChildCount.ToString(CultureInfo.CurrentCulture)})", avRect);
            }
        }

        if (_focusIndex >= 0 && _focusIndex < _tiles.Count)
        {
            context.DrawRectangle(null, FocusPen, ToRect(_tiles[_focusIndex].Rect));
        }

        if (_hoverIndex >= 0 && _hoverIndex < _tiles.Count)
        {
            DrawToolTip(context, _tiles[_hoverIndex], bounds);
        }
    }

    private static IBrush BrushFor(TreemapTile tile) =>
        tile.IsOtherTile ? TreemapPalette.OtherFill
        : tile.IsFolder ? TreemapPalette.FolderFill
        : TreemapPalette.For(tile.Category);

    private static void DrawCenteredText(DrawingContext context, string text, Rect rect)
    {
        var formatted = new FormattedText(
            text,
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            UiTypeface,
            12,
            ToolTipTextBrush);
        var origin = new Point(
            rect.X + ((rect.Width - formatted.Width) / 2),
            rect.Y + ((rect.Height - formatted.Height) / 2));
        context.DrawText(formatted, origin);
    }

    private void DrawToolTip(DrawingContext context, TreemapTile tile, Rect bounds)
    {
        var lines = ToolTipLines(tile);
        var width = 0d;
        var height = 0d;
        foreach (var line in lines)
        {
            var formatted = FormatToolTipLine(line, bold: ReferenceEquals(line, lines[0]));
            width = Math.Max(width, formatted.Width);
            height += formatted.Height + 2;
        }

        var box = new Rect(_hoverPoint.X + 12, _hoverPoint.Y + 12, width + 16, height + 10);
        // Keep the box inside the control instead of clipping it.
        if (box.Right > bounds.Right)
        {
            box = box.WithX(Math.Max(0, bounds.Right - box.Width - 2));
        }

        if (box.Bottom > bounds.Bottom)
        {
            box = box.WithY(Math.Max(0, bounds.Bottom - box.Height - 2));
        }

        context.FillRectangle(ToolTipBackBrush, box);
        context.DrawRectangle(null, TileSeparatorPen, box);
        var y = box.Y + 5;
        for (var i = 0; i < lines.Length; i++)
        {
            var formatted = FormatToolTipLine(lines[i], bold: i == 0);
            context.DrawText(formatted, new Point(box.X + 8, y));
            y += formatted.Height + 2;
        }
    }

    private string[] ToolTipLines(TreemapTile tile)
    {
        if (tile.IsOtherTile)
        {
            return
            [
                "Other",
                $"{tile.ChildCount.ToString(CultureInfo.CurrentCulture)} smaller items — {DisplayFormat.FormatSize(tile.Bytes)}",
            ];
        }

        var node = tile.Node;
        var percent = node.Parent is { } parent && parent.TotalSize > 0
            ? (double)node.TotalSize / parent.TotalSize * 100d
            : 0;
        var percentText = percent.ToString("0.#", CultureInfo.CurrentCulture) + "% of " + (node.Parent?.Name ?? "?");
        return
        [
            node.Name,
            $"{DisplayFormat.FormatSize(node.TotalSize)} ({percentText})",
        ];
    }

    private static FormattedText FormatToolTipLine(string line, bool bold) => new(
        line,
        CultureInfo.CurrentCulture,
        FlowDirection.LeftToRight,
        bold ? new Typeface(UiTypeface.FontFamily, FontStyle.Normal, FontWeight.SemiBold, FontStretch.Normal) : UiTypeface,
        12,
        ToolTipTextBrush);

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var position = e.GetPosition(this);
        _hoverPoint = position;
        var index = HitTest(position);
        if (index != _hoverIndex)
        {
            _hoverIndex = index;
            InvalidateVisual();
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_hoverIndex != -1)
        {
            _hoverIndex = -1;
            InvalidateVisual();
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var properties = e.GetCurrentPoint(this).Properties;
        if (properties.IsRightButtonPressed)
        {
            var index = HitTest(e.GetPosition(this));
            if (index >= 0)
            {
                OpenContextMenu(_tiles[index]);
                e.Handled = true;
            }
        }
    }

    protected override void OnTapped(TappedEventArgs e)
    {
        base.OnTapped(e);
        var index = HitTest(e.GetPosition(this));
        if (index < 0)
        {
            return;
        }

        _focusIndex = index;
        var tile = _tiles[index];
        if (!tile.IsOtherTile && tile.IsFolder && _viewModel is not null)
        {
            _viewModel.ZoomInto(tile.Node);
        }

        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_viewModel is null || _tiles.Count == 0)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Left:
                MoveFocus(-1, 0);
                break;
            case Key.Right:
                MoveFocus(1, 0);
                break;
            case Key.Up:
                MoveFocus(0, -1);
                break;
            case Key.Down:
                MoveFocus(0, 1);
                break;
            case Key.Home:
                SetFocus(0);
                break;
            case Key.End:
                SetFocus(_tiles.Count - 1);
                break;
            case Key.Enter or Key.Space:
                ZoomFocused();
                break;
            case Key.Escape:
                _viewModel.NavigateUp();
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    /// <summary>Arrow-key navigation: nearest tile center in the given direction.</summary>
    private void MoveFocus(int dirX, int dirY)
    {
        var current = _focusIndex >= 0 && _focusIndex < _tiles.Count
            ? Center(_tiles[_focusIndex].Rect)
            : new Point(Bounds.Width / 2, Bounds.Height / 2);
        var bestIndex = -1;
        var bestScore = double.MaxValue;
        for (var i = 0; i < _tiles.Count; i++)
        {
            if (i == _focusIndex)
            {
                continue;
            }

            var center = Center(_tiles[i].Rect);
            var dx = center.X - current.X;
            var dy = center.Y - current.Y;
            var along = (dx * dirX) + (dy * dirY);
            if (along <= 1)
            {
                continue;
            }

            var cross = Math.Abs((dx * dirY) + (dy * dirX));
            var score = along + (3 * cross);
            if (score < bestScore)
            {
                bestScore = score;
                bestIndex = i;
            }
        }

        if (bestIndex >= 0)
        {
            SetFocus(bestIndex);
        }
    }

    private void SetFocus(int index)
    {
        _focusIndex = index;
        InvalidateVisual();
    }

    private void ZoomFocused()
    {
        if (_focusIndex < 0 || _focusIndex >= _tiles.Count)
        {
            return;
        }

        var tile = _tiles[_focusIndex];
        if (!tile.IsOtherTile && tile.IsFolder && _viewModel is not null)
        {
            _viewModel.ZoomInto(tile.Node);
        }
    }

    private int HitTest(Point position)
    {
        // Reverse order: children are emitted after (and inside) their parent folders,
        // so the deepest tile containing the point is found first.
        for (var i = _tiles.Count - 1; i >= 0; i--)
        {
            if (_tiles[i].Rect.Contains(position.X, position.Y))
            {
                return i;
            }
        }

        return -1;
    }

    private void OpenContextMenu(TreemapTile tile)
    {
        if (tile.IsOtherTile)
        {
            return;
        }

        var path = tile.Node.FullPath;
        var menu = new ContextMenu
        {
            Items =
            {
                new MenuItem
                {
                    Header = "Open in Explorer",
                    Command = new RelayCommand(() => OpenInExplorer(tile.Node)),
                },
                new MenuItem
                {
                    Header = "Copy path",
                    Command = new RelayCommand(() => CopyPath(path)),
                },
            },
        };
        menu.Open(this);
    }

    private static void OpenInExplorer(SizeNode node)
    {
        try
        {
            // Folders open directly; files are selected in their parent folder.
            var argument = node.IsDirectory ? $"\"{node.FullPath}\"" : $"/select,\"{node.FullPath}\"";
            System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo("explorer.exe", argument) { UseShellExecute = true });
        }
        catch
        {
            // No shell (e.g. headless) — non-fatal.
        }
    }

    private async void CopyPath(string path)
    {
        try
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            if (clipboard is not null)
            {
                await clipboard.SetTextAsync(path);
            }
        }
        catch
        {
            // Clipboard unavailable — non-fatal.
        }
    }

    private static Point Center(TreemapRect rect) => new(rect.X + (rect.Width / 2), rect.Y + (rect.Height / 2));

    private static Rect ToRect(TreemapRect rect) => new(rect.X, rect.Y, rect.Width, rect.Height);

    private static ImmutableSolidColorBrush Immutable(uint rgb) =>
        new(0xFF000000u | rgb);
}
