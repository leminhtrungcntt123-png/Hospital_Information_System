using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace HIS.WinForms;

public sealed record GridColumnSpec(
    string ColumnNameOrHeader,
    int FillWeight,
    int MinimumWidth,
    DataGridViewContentAlignment Alignment = DataGridViewContentAlignment.MiddleLeft);

/// <summary>
/// Cấu hình DataGridView đồng bộ theo phong cách DevExpress Classic,
/// đảm bảo cột không bị cắt dấu ba chấm và header luôn rõ ràng.
/// </summary>
public static class DataGridViewHelper
{
    public static void ApplyFixedColumns(
        DataGridView grid,
        params (string Name, string Header, int Width, DataGridViewContentAlignment Alignment)[] columns)
    {
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        grid.ScrollBars = ScrollBars.Both;

        foreach (var (name, header, width, alignment) in columns)
        {
            var col = grid.Columns[name];
            if (col is null) continue;
            if (width <= 0)
            {
                col.Visible = false;
                continue;
            }

            col.Visible = true;
            col.HeaderText = header;
            col.Width = width;
            col.MinimumWidth = Math.Min(width, 60);
            col.DefaultCellStyle.Alignment = alignment;
        }
    }

    private sealed class GridHoverState
    {
        public int HoveredRowIndex = -1;
    }

    private static readonly ConditionalWeakTable<DataGridView, List<GridColumnSpec>> _customSpecs = new();
    private static readonly ConditionalWeakTable<DataGridView, GridHoverState> _hookedGrids = new();

    public static void ConfigureGrid(
        DataGridView grid,
        bool readOnly = true,
        int rowHeight = 36,
        int headerHeight = 42)
    {
        grid.ReadOnly = readOnly;
        grid.AllowUserToAddRows = false;
        grid.AllowUserToDeleteRows = false;
        grid.AllowUserToResizeRows = false;
        grid.MultiSelect = false;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grid.RowHeadersVisible = false;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        grid.ScrollBars = ScrollBars.Both;

        grid.BackgroundColor = ThemeColors.PanelBackground;
        grid.BorderStyle = BorderStyle.FixedSingle;
        grid.CellBorderStyle = DataGridViewCellBorderStyle.Single;
        grid.GridColor = ThemeColors.GridBorder;
        grid.EnableHeadersVisualStyles = false;
        grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
        grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        grid.ColumnHeadersHeight = headerHeight;
        grid.RowTemplate.Height = rowHeight;

        grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = ThemeColors.GridHeaderBackground,
            ForeColor = ThemeColors.GridHeaderText,
            SelectionBackColor = ThemeColors.GridHeaderBackground,
            SelectionForeColor = ThemeColors.GridHeaderText,
            Font = UiHelper.BodyBoldFont,
            Alignment = DataGridViewContentAlignment.MiddleLeft,
            WrapMode = DataGridViewTriState.False,
            Padding = new Padding(8, 0, 8, 0)
        };

        grid.DefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = ThemeColors.GridRowBackground,
            ForeColor = ThemeColors.Text,
            SelectionBackColor = ThemeColors.GridSelectedRow,
            SelectionForeColor = ThemeColors.GridSelectedRowText,
            Font = UiHelper.BodyFont,
            WrapMode = DataGridViewTriState.False,
            Padding = new Padding(8, 0, 8, 0)
        };

        grid.AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = ThemeColors.GridAlternatingRow,
            ForeColor = ThemeColors.Text,
            SelectionBackColor = ThemeColors.GridSelectedRow,
            SelectionForeColor = ThemeColors.GridSelectedRowText,
            Font = UiHelper.BodyFont,
            WrapMode = DataGridViewTriState.False,
            Padding = new Padding(8, 0, 8, 0)
        };

        if (!_hookedGrids.TryGetValue(grid, out var hoverState))
        {
            hoverState = new GridHoverState();
            _hookedGrids.Add(grid, hoverState);

            grid.CellMouseEnter += (_, e) =>
            {
                if (e.RowIndex < 0 || e.RowIndex == hoverState.HoveredRowIndex) return;
                int prev = hoverState.HoveredRowIndex;
                hoverState.HoveredRowIndex = e.RowIndex;
                if (prev >= 0 && prev < grid.RowCount) grid.InvalidateRow(prev);
                if (e.RowIndex < grid.RowCount) grid.InvalidateRow(e.RowIndex);
            };
            grid.MouseLeave += (_, _) =>
            {
                int prev = hoverState.HoveredRowIndex;
                hoverState.HoveredRowIndex = -1;
                if (prev >= 0 && prev < grid.RowCount) grid.InvalidateRow(prev);
            };
            grid.CellPainting += (_, e) =>
            {
                if (e.RowIndex == -1 && e.ColumnIndex >= 0 && e.Graphics is Graphics g && e.CellBounds.Width > 0 && e.CellBounds.Height > 0)
                {
                    ThemeColors.PaintVerticalGradient(
                        g,
                        e.CellBounds,
                        ThemeColors.GridHeaderGradientTop,
                        ThemeColors.GridHeaderGradientBottom);

                    using var pen = new Pen(ThemeColors.GridHeaderBorder, 1);
                    g.DrawLine(pen, e.CellBounds.Right - 1, e.CellBounds.Top, e.CellBounds.Right - 1, e.CellBounds.Bottom - 1);
                    using var bottomPen = new Pen(ThemeColors.HeaderBorder, 2);
                    g.DrawLine(bottomPen, e.CellBounds.Left, e.CellBounds.Bottom - 1, e.CellBounds.Right - 1, e.CellBounds.Bottom - 1);

                    var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
                    var align = e.CellStyle?.Alignment ?? DataGridViewContentAlignment.MiddleLeft;
                    flags |= align switch
                    {
                        DataGridViewContentAlignment.MiddleCenter or DataGridViewContentAlignment.TopCenter or DataGridViewContentAlignment.BottomCenter => TextFormatFlags.HorizontalCenter,
                        DataGridViewContentAlignment.MiddleRight or DataGridViewContentAlignment.TopRight or DataGridViewContentAlignment.BottomRight => TextFormatFlags.Right,
                        _ => TextFormatFlags.Left
                    };

                    var textRect = new Rectangle(
                        e.CellBounds.X + 8,
                        e.CellBounds.Y,
                        Math.Max(1, e.CellBounds.Width - 16),
                        e.CellBounds.Height);
                    TextRenderer.DrawText(
                        g,
                        e.FormattedValue?.ToString() ?? string.Empty,
                        e.CellStyle?.Font ?? UiHelper.BodyBoldFont,
                        textRect,
                        ThemeColors.GridHeaderText,
                        flags);
                    e.Handled = true;
                    return;
                }

                if (e.RowIndex >= 0 && e.ColumnIndex >= 0 && e.Graphics is Graphics cellG && e.CellBounds.Width > 0 && e.CellBounds.Height > 0)
                {
                    if ((e.State & DataGridViewElementStates.Selected) != 0)
                    {
                        e.Paint(e.ClipBounds, DataGridViewPaintParts.All);
                        using var selPen = new Pen(ThemeColors.GridSelectedCellBorder, 1);
                        cellG.DrawRectangle(selPen, e.CellBounds.X, e.CellBounds.Y, e.CellBounds.Width - 1, e.CellBounds.Height - 1);
                        e.Handled = true;
                    }
                    else if (e.RowIndex == hoverState.HoveredRowIndex && e.CellStyle != null)
                    {
                        e.CellStyle.BackColor = ThemeColors.GridHoverRow;
                    }
                }
            };
            grid.DataError += (_, e) => e.ThrowException = false;
            grid.DataBindingComplete += (_, _) =>
            {
                if (grid.IsHandleCreated && !grid.IsDisposed)
                    grid.BeginInvoke(() => ApplySmartColumnSizing(grid));
                else
                    ApplySmartColumnSizing(grid);
            };
        }
    }

    public static void SetColumnSpecs(DataGridView grid, params GridColumnSpec[] specs)
    {
        _customSpecs.AddOrUpdate(grid, new List<GridColumnSpec>(specs));
        if (grid.Columns.Count > 0)
            ApplySmartColumnSizing(grid);
    }

    public static void ApplySmartColumnSizing(DataGridView grid)
    {
        if (grid is null || grid.IsDisposed || grid.Disposing || !grid.IsHandleCreated || grid.Columns.Count == 0) return;
        if (grid.AutoSizeColumnsMode == DataGridViewAutoSizeColumnsMode.None) return;

        _customSpecs.TryGetValue(grid, out var specs);
        var headerFont = grid.ColumnHeadersDefaultCellStyle?.Font ?? UiHelper.BodyBoldFont;
        var cols = grid.Columns.Cast<DataGridViewColumn>().ToArray();

        static void ApplySizing(
            DataGridView grid,
            DataGridViewColumn col,
            float fillWeight,
            int minWidth,
            DataGridViewContentAlignment? alignment = null)
        {
            if (grid.IsDisposed || grid.Disposing || col.DataGridView != grid) return;
            try
            {
                if (col.AutoSizeMode != DataGridViewAutoSizeColumnMode.Fill)
                    col.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                if (Math.Abs(col.FillWeight - fillWeight) > 0.01f)
                    col.FillWeight = fillWeight;
                int safeMin = Math.Clamp(minWidth, 20, 600);
                if (col.MinimumWidth != safeMin)
                    col.MinimumWidth = safeMin;
                if (alignment.HasValue && col.DefaultCellStyle != null)
                    col.DefaultCellStyle.Alignment = alignment.Value;
            }
            catch (NullReferenceException) { }
            catch (InvalidOperationException) { }
        }

        grid.SuspendLayout();
        try
        {
            foreach (DataGridViewColumn col in cols)
            {
                if (grid.IsDisposed || grid.Disposing || col.DataGridView != grid || !col.Visible) continue;

                GridColumnSpec? matched = null;
                if (specs is not null)
                {
                    foreach (var s in specs)
                    {
                        if (string.Equals(col.Name, s.ColumnNameOrHeader, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(col.HeaderText, s.ColumnNameOrHeader, StringComparison.OrdinalIgnoreCase))
                        {
                            matched = s;
                            break;
                        }
                    }
                }

                if (matched is not null)
                {
                    ApplySizing(
                        grid,
                        col,
                        matched.FillWeight,
                        Math.Max(matched.MinimumWidth, MeasureHeaderWidth(grid, col.HeaderText, headerFont)),
                        matched.Alignment);
                    continue;
                }

                var key = $"{col.Name} {col.HeaderText}".ToLowerInvariant();
                int headerMin = MeasureHeaderWidth(grid, col.HeaderText, headerFont);

                if (key.Contains("stt") || key.Equals("id") || key.Contains("mã") || key.Contains("code"))
                {
                    ApplySizing(grid, col, 55, Math.Max(70, headerMin));
                }
                else if (key.Contains("tiền") || key.Contains("doanh thu") || key.Contains("amount") || key.Contains("price") || key.Contains("tổng"))
                {
                    ApplySizing(grid, col, 100, Math.Max(110, headerMin), DataGridViewContentAlignment.MiddleRight);
                }
                else if (key.Contains("số") || key.Contains("lượt") || key.Contains("count") || key.Contains("slot"))
                {
                    ApplySizing(grid, col, 70, Math.Max(80, headerMin), DataGridViewContentAlignment.MiddleRight);
                }
                else if (key.Contains("ngày") || key.Contains("giờ") || key.Contains("thời gian") || key.Contains("date") || key.Contains("time"))
                {
                    ApplySizing(grid, col, 95, Math.Max(105, headerMin));
                }
                else if (key.Contains("trạng thái") || key.Contains("status") || key.Contains("vai trò") || key.Contains("role"))
                {
                    ApplySizing(grid, col, 95, Math.Max(105, headerMin));
                }
                else if (key.Contains("mô tả") || key.Contains("chi tiết") || key.Contains("ghi chú") || key.Contains("lý do") || key.Contains("hành động") || key.Contains("action"))
                {
                    ApplySizing(grid, col, 180, Math.Max(160, headerMin));
                }
                else if (key.Contains("tên") || key.Contains("khoa") || key.Contains("phòng") || key.Contains("bác sĩ") || key.Contains("bệnh nhân") || key.Contains("nhân viên") || key.Contains("name") || key.Contains("department") || key.Contains("email"))
                {
                    ApplySizing(grid, col, 155, Math.Max(140, headerMin));
                }
                else
                {
                    ApplySizing(grid, col, 110, Math.Max(95, headerMin));
                }
            }
        }
        finally
        {
            if (!grid.IsDisposed && !grid.Disposing)
                grid.ResumeLayout(false);
        }
    }

    private static int MeasureHeaderWidth(DataGridView grid, string headerText, Font font)
    {
        if (string.IsNullOrWhiteSpace(headerText)) return 44;
        return TextRenderer.MeasureText(headerText, font).Width + 26;
    }

    /// <summary>
    /// Wraps a DataGridView in a 2px project-blue border frame with a themed blue vertical scrollbar.
    /// </summary>
    public static Control CreateBlueGridFrame(DataGridView grid)
    {
        grid.BorderStyle = BorderStyle.None;
        grid.ScrollBars = ScrollBars.Horizontal;
        grid.Dock = DockStyle.Fill;

        var frame = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(3),
            BackColor = ThemeColors.PanelBackground,
            Margin = new Padding(0)
        };
        ClassicThemeHelper.AttachPanelBorder(frame, ThemeColors.TopNavGradientBottom, 3);

        var vbar = new BlueGridVScrollBar(grid) { Dock = DockStyle.Right, Width = 14 };
        frame.Controls.Add(grid);
        frame.Controls.Add(vbar);
        return frame;
    }

    private sealed class BlueGridVScrollBar : Control
    {
        private readonly DataGridView _grid;
        private bool _dragging;
        private bool _hovered;
        private int _dragOffsetY;

        public BlueGridVScrollBar(DataGridView grid)
        {
            _grid = grid;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Default;
            Visible = false;

            _grid.Scroll += (_, _) => SyncState();
            _grid.RowsAdded += (_, _) => SyncState();
            _grid.RowsRemoved += (_, _) => SyncState();
            _grid.DataSourceChanged += (_, _) => SyncState();
            _grid.SizeChanged += (_, _) => SyncState();
            _grid.VisibleChanged += (_, _) => SyncState();
            _grid.ColumnHeadersHeightChanged += (_, _) => SyncState();
            _grid.MouseWheel += HandleMouseWheel;
            MouseWheel += HandleMouseWheel;
        }

        private void HandleMouseWheel(object? sender, MouseEventArgs e)
        {
            if (_grid.RowCount <= 0) return;
            int visible = Math.Max(1, _grid.DisplayedRowCount(false));
            int maxFirst = Math.Max(0, _grid.RowCount - visible);
            if (maxFirst <= 0) return;

            int lines = SystemInformation.MouseWheelScrollLines;
            int step = -(e.Delta / 120) * (lines > 0 ? lines : 3);
            if (step == 0) step = e.Delta > 0 ? -1 : 1;

            int next = Math.Clamp(_grid.FirstDisplayedScrollingRowIndex + step, 0, maxFirst);
            if (next != _grid.FirstDisplayedScrollingRowIndex)
                _grid.FirstDisplayedScrollingRowIndex = next;

            if (e is HandledMouseEventArgs hme) hme.Handled = true;
            SyncState();
        }

        private void SyncState()
        {
            if (IsDisposed || _grid.IsDisposed) return;
            int total = _grid.RowCount;
            int visible = _grid.DisplayedRowCount(false);
            bool need = total > 0 && visible > 0 && visible < total;
            if (Visible != need) Visible = need;
            if (need) Invalidate();
        }

        private Rectangle GetThumbRect()
        {
            int total = Math.Max(1, _grid.RowCount);
            int visible = Math.Max(1, _grid.DisplayedRowCount(false));
            int trackH = Math.Max(20, Height - 4);
            int thumbH = Math.Clamp((int)Math.Round(trackH * (visible / (double)total)), 24, trackH);
            int maxFirst = Math.Max(1, total - visible);
            int first = Math.Clamp(_grid.FirstDisplayedScrollingRowIndex, 0, maxFirst);
            int thumbY = 2 + (int)Math.Round((trackH - thumbH) * (first / (double)maxFirst));
            return new Rectangle(2, thumbY, Math.Max(6, Width - 4), thumbH);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            using var trackBrush = new SolidBrush(ThemeColors.SoftBlueSurface);
            e.Graphics.FillRectangle(trackBrush, ClientRectangle);

            using var sepPen = new Pen(ThemeColors.TopNavSeparator, 1);
            e.Graphics.DrawLine(sepPen, 0, 0, 0, Height);

            if (_grid.RowCount <= 0) return;
            var thumb = GetThumbRect();
            var thumbColor = _dragging || _hovered ? ThemeColors.PrimaryBlue : ThemeColors.TopNavBackground;
            using var thumbBrush = new SolidBrush(thumbColor);
            e.Graphics.FillRectangle(thumbBrush, thumb);
        }

        protected override void OnMouseEnter(EventArgs e) { _hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hovered = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || _grid.RowCount <= 0) return;
            var thumb = GetThumbRect();
            if (thumb.Contains(e.Location))
            {
                _dragging = true;
                _dragOffsetY = e.Y - thumb.Y;
                Capture = true;
                Invalidate();
            }
            else
            {
                JumpToY(e.Y - thumb.Height / 2);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_dragging) return;
            JumpToY(e.Y - _dragOffsetY);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (_dragging)
            {
                _dragging = false;
                Capture = false;
                Invalidate();
            }
            base.OnMouseUp(e);
        }

        private void JumpToY(int thumbTop)
        {
            int total = _grid.RowCount;
            int visible = Math.Max(1, _grid.DisplayedRowCount(false));
            int maxFirst = Math.Max(0, total - visible);
            if (maxFirst <= 0) return;
            var thumb = GetThumbRect();
            int usable = Math.Max(1, (Height - 4) - thumb.Height);
            double ratio = Math.Clamp((thumbTop - 2) / (double)usable, 0, 1);
            int target = (int)Math.Round(ratio * maxFirst);
            if (target != _grid.FirstDisplayedScrollingRowIndex && target >= 0 && target < total)
                _grid.FirstDisplayedScrollingRowIndex = target;
        }
    }
}
