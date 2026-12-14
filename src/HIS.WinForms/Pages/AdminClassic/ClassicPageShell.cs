using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace HIS.WinForms.Pages.AdminClassic;

/// <summary>
/// Khung bố cục WinForms Classic 5 phần chuẩn cho các màn hình quản trị dữ liệu:
/// 1. Tiêu đề màn hình
/// 2. Thanh công cụ thao tác
/// 3. Khu vực tìm kiếm và bộ lọc
/// 4. DataGridView hiển thị dữ liệu
/// 5. Khu vực phân trang và tổng số bản ghi
/// </summary>
public class ClassicPageShell : UserControl
{
    public Label TitleLabel { get; }
    public Label SubtitleLabel { get; }
    public Label ToolbarTitleLabel { get; }
    public Label FilterTitleLabel { get; }
    public Label BodyTitleLabel { get; }
    public FlowLayoutPanel ToolbarPanel { get; }
    public FlowLayoutPanel FilterPanel { get; }
    public Panel BodyPanel { get; }
    public DataGridView Grid { get; }
    public Label RecordCountLabel { get; }
    public Label ConnectionStatusLabel { get; }
    public Button PrevPageButton { get; }
    public Label PageInfoLabel { get; }
    public Button NextPageButton { get; }

    private readonly TableLayoutPanel _root;
    private readonly Panel _toolbarSection;
    private Panel? _editorSection;
    private readonly Panel _bodySection;
    private readonly TableLayoutPanel _footer;
    private readonly FlowLayoutPanel _pagingPanel;
    private bool _suppressSelectionPopulate;
    private bool _clearSelectionOnNextBind;
    private Action? _pendingClearEditor;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ShowPagination
    {
        get => _pagingPanel.Visible;
        set => _pagingPanel.Visible = value;
    }

    public ClassicPageShell(string title, string subtitle, bool includeGrid = true)
    {
        Dock = DockStyle.Fill;
        AutoScroll = true;
        BackColor = ThemeColors.ContentBackground;
        ForeColor = ThemeColors.Text;
        Font = ClassicThemeHelper.BodyFont;
        Padding = new Padding(4);

        _root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = ThemeColors.ContentBackground
        };
        _root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        _root.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // 1. Toolbar
        _root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F)); // 2. Body/Filter/Grid
        _root.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // 3. Footer/Pagination

        // Giữ thuộc tính TitleLabel/SubtitleLabel để tương thích ngược, không hiển thị lên giao diện
        TitleLabel = new Label { Text = title, UseMnemonic = false };
        SubtitleLabel = new Label { Text = subtitle, UseMnemonic = false };

        // 1. Toolbar bar (dải công cụ classic gọn nhẹ, nền gradient xanh nhạt, nút phẳng có vạch phân cách)
        ToolbarTitleLabel = new Label();
        ToolbarPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Padding = new Padding(10, 2, 6, 2),
            Margin = new Padding(0),
            BackColor = ThemeColors.GridHeaderBackground
        };
        UiHelper.AttachGradientBackground(ToolbarPanel, ThemeColors.RibbonLight, ThemeColors.StatusBarDark);
        ToolbarPanel.Paint += (_, e) => UiHelper.PaintCompactToolbarChrome(e.Graphics, ToolbarPanel);
        ToolbarPanel.ControlAdded += (_, e) =>
        {
            if (e.Control is Button btn) UiHelper.StyleCompactToolbarButton(btn);
            else if (e.Control is Label lbl)
            {
                lbl.BackColor = Color.Transparent;
                lbl.Anchor = AnchorStyles.Left;
                lbl.Margin = new Padding(2, 4, 6, 4);
            }
            else if (e.Control != null) UiHelper.StyleInputControl(e.Control);
        };
        UiHelper.AttachInputBorders(ToolbarPanel);

        _toolbarSection = new Panel
        {
            Dock = DockStyle.Fill,
            AutoSize = false,
            Height = 40,
            Padding = new Padding(2),
            Margin = new Padding(0, 0, 0, 6),
            BackColor = ThemeColors.RibbonLight
        };
        ClassicThemeHelper.AttachPanelBorder(_toolbarSection, ThemeColors.TopNavGradientBottom, 2);
        _toolbarSection.Controls.Add(ToolbarPanel);
        ToolbarPanel.VisibleChanged += (_, _) => _toolbarSection.Visible = ToolbarPanel.Visible;
        ToolbarPanel.SizeChanged += (_, _) =>
        {
            _toolbarSection.Height = ToolbarPanel.Height + _toolbarSection.Padding.Vertical;
            _root.PerformLayout();
        };

        // 3. Body / Grid section (with integrated FilterPanel at the top)
        FilterTitleLabel = new Label();
        FilterPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Padding = new Padding(10, 5, 10, 5),
            Margin = new Padding(0),
            BackColor = ThemeColors.PanelBackground
        };
        FilterPanel.Paint += (_, e) =>
        {
            using var pen = new Pen(ThemeColors.Divider, 1);
            int y = FilterPanel.ClientSize.Height - 1;
            if (y >= 0) e.Graphics.DrawLine(pen, 0, y, FilterPanel.ClientSize.Width, y);
        };
        FilterPanel.ControlAdded += (_, e) =>
        {
            if (e.Control is Button btn)
            {
                btn.Anchor = AnchorStyles.Left;
                btn.Margin = new Padding(0, 1, 8, 1);
                btn.Padding = new Padding(8, 1, 8, 1);
                int targetH = TextRenderer.MeasureText("Ag", btn.Font).Height + 8;
                if (btn.Height > targetH) btn.Height = targetH;
                if (btn.Image != null && btn.Image.Height > 18)
                    btn.Image = UiHelper.ResizeIcon(btn.Image, 18);
            }
            else if (e.Control != null)
            {
                UiHelper.StyleInputControl(e.Control);
                if (e.Control is Label)
                    e.Control.Margin = new Padding(2, 2, 4, 2);
                else
                    e.Control.Margin = new Padding(0, 1, 10, 1);
            }
        };
        KeepFilterPairsTogether(FilterPanel);
        UiHelper.AttachInputBorders(FilterPanel);

        BodyPanel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = ThemeColors.PanelBackground,
            Padding = new Padding(10, 6, 10, 10),
            Margin = new Padding(0)
        };
        (_bodySection, BodyTitleLabel) = CreateSectionBox("Danh sách dữ liệu", BodyPanel, fillBody: true);
        _bodySection.MinimumSize = new Size(0, 220);
        _bodySection.Controls.Add(FilterPanel);
        _bodySection.Controls.SetChildIndex(FilterPanel, 1); // Between headerHost (0) and BodyPanel (2)

        Grid = CreateClassicGrid();
        if (includeGrid)
        {
            BodyPanel.Controls.Add(DataGridViewHelper.CreateBlueGridFrame(Grid));
        }

        Grid.DataBindingComplete += (_, _) =>
        {
            if (!_clearSelectionOnNextBind) return;
            _clearSelectionOnNextBind = false;
            ClearGridAndEditorNow();
            if (Grid.IsHandleCreated)
            {
                Grid.BeginInvoke((Action)ClearGridAndEditorNow);
            }
        };

        // 5. Footer / Pagination
        _footer = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            AutoSize = true,
            Padding = new Padding(0, 4, 0, 0)
        };
        _footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        _footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        RecordCountLabel = new Label
        {
            Text = "Tổng số: 0 bản ghi",
            AutoSize = true,
            Font = new Font("Segoe UI", 10F, FontStyle.Bold),
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 6, 12, 4)
        };

        ConnectionStatusLabel = new Label
        {
            Text = "",
            AutoSize = true,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Regular),
            ForeColor = SystemColors.GrayText,
            Anchor = AnchorStyles.None,
            Margin = new Padding(8, 6, 8, 0)
        };

        _pagingPanel = new FlowLayoutPanel
        {
            AutoSize = true,
            Anchor = AnchorStyles.Right,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0),
            Visible = false
        };
        PrevPageButton = CreateClassicButton("Trước", 85);
        PageInfoLabel = new Label
        {
            Text = "Trang 1 / 1",
            AutoSize = true,
            Font = new Font("Segoe UI", 10F, FontStyle.Bold),
            Margin = new Padding(10, 8, 10, 4)
        };
        NextPageButton = CreateClassicButton("Sau", 85);
        _pagingPanel.Controls.Add(PrevPageButton);
        _pagingPanel.Controls.Add(PageInfoLabel);
        _pagingPanel.Controls.Add(NextPageButton);

        _footer.Controls.Add(RecordCountLabel, 0, 0);
        _footer.Controls.Add(ConnectionStatusLabel, 1, 0);
        _footer.Controls.Add(_pagingPanel, 2, 0);

        _root.Controls.Add(_toolbarSection, 0, 0);
        _root.Controls.Add(_bodySection, 0, 1);
        _root.Controls.Add(_footer, 0, 2);

        Controls.Add(_root);
    }

    public void SetInlineEditor(string title, Control editorContent)
    {
        _root.SuspendLayout();
        if (_editorSection != null)
        {
            _root.Controls.Remove(_editorSection);
            _editorSection.Dispose();
        }

        (_editorSection, _) = CreateSectionBox(title, editorContent, fillBody: false);
        _root.Controls.Remove(_bodySection);
        _root.Controls.Remove(_footer);
        _root.RowCount = 4;
        _root.RowStyles.Clear();
        _root.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // 0. Toolbar
        _root.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // 1. Inline Editor
        _root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F)); // 2. Body/Filter/Grid
        _root.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // 3. Footer/Pagination
        _root.Controls.Add(_editorSection, 0, 1);
        _root.Controls.Add(_bodySection, 0, 2);
        _root.Controls.Add(_footer, 0, 3);
        _root.ResumeLayout(true);
    }

    public bool IsSelectionSuppressed => _suppressSelectionPopulate;

    public static T? GetSelectedRow<T>(DataGridView grid) where T : class
    {
        if (grid.SelectedRows.Count > 0 && grid.SelectedRows[0].DataBoundItem is T selected)
            return selected;
        if (grid.CurrentRow?.DataBoundItem is T current)
            return current;
        return null;
    }

    private void ClearGridAndEditorNow()
    {
        _suppressSelectionPopulate = true;
        try
        {
            Grid.ClearSelection();
            Grid.CurrentCell = null;
            _pendingClearEditor?.Invoke();
        }
        finally
        {
            _suppressSelectionPopulate = false;
        }
    }

    /// <summary>
    /// Binds grid data without auto-populating the inline editor, then clears selection and editor inputs.
    /// </summary>
    public void BindWithoutSelection(Action bindAction, Action clearEditor)
    {
        _pendingClearEditor = clearEditor;
        _suppressSelectionPopulate = true;
        _clearSelectionOnNextBind = true;
        try
        {
            bindAction();
            Grid.ClearSelection();
            Grid.CurrentCell = null;
            clearEditor();
        }
        finally
        {
            _suppressSelectionPopulate = false;
        }
    }

    /// <summary>
    /// Builds a responsive 2-column (wide) / 1-column (narrow) inline editor grid for section boxes.
    /// </summary>
    public static TableLayoutPanel CreateInlineEditorGrid(params (string Label, Control Input)[] fields)
    {
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(24, 14, 24, 14),
            Margin = new Padding(0),
            BackColor = ThemeColors.PanelBackground
        };
        UiHelper.AttachInputBorders(grid);

        var pairs = new (Label Label, Control Input, bool IsMulti, int BaseWidth)[fields.Length];
        for (int i = 0; i < fields.Length; i++)
        {
            var input = fields[i].Input;
            bool isMulti = input is TextBox tb && tb.Multiline;
            var lbl = CreateFilterLabel(fields[i].Label);
            lbl.Anchor = isMulti ? (AnchorStyles.Left | AnchorStyles.Top) : AnchorStyles.Left;
            lbl.Margin = isMulti ? new Padding(0, 10, 14, 6) : new Padding(0, 8, 14, 8);

            UiHelper.StyleInputControl(input);
            if (input is CheckBox)
            {
                input.AutoSize = true;
                input.Anchor = AnchorStyles.Left;
            }
            else
            {
                input.Dock = DockStyle.None;
                input.Anchor = AnchorStyles.Left;
            }

            pairs[i] = (lbl, input, isMulti, isMulti ? 300 : 260);
        }

        bool? currentTwoCol = null;
        void ApplyLayout()
        {
            int w = grid.ClientSize.Width;
            bool twoCol = w <= 0 || w >= 840;
            if (currentTwoCol == twoCol && grid.Controls.Count > 0)
            {
                ClampSingleColWidths(twoCol, w);
                return;
            }

            currentTwoCol = twoCol;
            grid.SuspendLayout();
            grid.Controls.Clear();
            grid.ColumnStyles.Clear();
            grid.RowStyles.Clear();

            if (twoCol)
            {
                int rows = (pairs.Length + 1) / 2;
                grid.ColumnCount = 4;
                grid.RowCount = rows;
                grid.Padding = new Padding(24, 14, 24, 14);
                grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
                for (int r = 0; r < rows; r++)
                    grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

                for (int i = 0; i < pairs.Length; i++)
                {
                    int row = i / 2;
                    int col = (i % 2) * 2;
                    int rightGap = (i % 2) == 0 ? 56 : 8;
                    var (lbl, input, _, baseW) = pairs[i];
                    input.Margin = input is CheckBox ? new Padding(0, 8, rightGap, 8) : new Padding(0, 6, rightGap, 6);
                    if (input is not CheckBox) input.Width = baseW;
                    grid.Controls.Add(lbl, col, row);
                    grid.Controls.Add(input, col + 1, row);
                }
            }
            else
            {
                grid.ColumnCount = 2;
                grid.RowCount = pairs.Length;
                grid.Padding = new Padding(14, 10, 14, 10);
                grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
                for (int r = 0; r < pairs.Length; r++)
                    grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

                for (int i = 0; i < pairs.Length; i++)
                {
                    var (lbl, input, _, _) = pairs[i];
                    input.Margin = input is CheckBox ? new Padding(0, 6, 8, 6) : new Padding(0, 5, 8, 5);
                    grid.Controls.Add(lbl, 0, i);
                    grid.Controls.Add(input, 1, i);
                }
                ClampSingleColWidths(false, w);
            }

            grid.ResumeLayout(true);
        }

        void ClampSingleColWidths(bool twoCol, int totalW)
        {
            if (twoCol || totalW <= 0) return;
            int maxLabelW = pairs.Max(p => p.Label.PreferredWidth);
            int maxInputW = Math.Max(150, totalW - grid.Padding.Horizontal - maxLabelW - 36);
            foreach (var (_, input, _, baseW) in pairs)
            {
                if (input is not CheckBox) input.Width = Math.Min(baseW, maxInputW);
            }
        }

        ApplyLayout();
        grid.SizeChanged += (_, _) => ApplyLayout();
        return grid;
    }

    public void SetSectionTitles(string? toolbar = null, string? filter = null, string? body = null)
    {
        if (!string.IsNullOrWhiteSpace(toolbar)) ToolbarTitleLabel.Text = toolbar;
        if (!string.IsNullOrWhiteSpace(filter)) FilterTitleLabel.Text = filter;
        if (!string.IsNullOrWhiteSpace(body)) BodyTitleLabel.Text = body;
    }

    private static (Panel Box, Label HeaderLabel) CreateSectionBox(string title, Control content, bool fillBody)
    {
        var box = new Panel
        {
            Dock = DockStyle.Fill,
            AutoSize = !fillBody,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = ThemeColors.PanelBackground,
            Padding = new Padding(3),
            Margin = new Padding(0, 0, 0, 8)
        };
        AttachThickBorder(box, 3);

        int headerH = Math.Max(28, TextRenderer.MeasureText("Ág", ClassicThemeHelper.GroupHeaderFont).Height + 10);
        var headerHost = new Panel
        {
            Dock = DockStyle.Top,
            Height = headerH,
            BackColor = ThemeColors.TopNavBackground
        };
        UiHelper.AttachGradientBackground(headerHost, ThemeColors.TopNavGradientTop, ThemeColors.TopNavGradientBottom, ThemeColors.HeaderBorder);
        var header = new Label
        {
            Text = title,
            Dock = DockStyle.Fill,
            Font = ClassicThemeHelper.GroupHeaderFont,
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(8, 0, 8, 0),
            UseMnemonic = false
        };
        headerHost.Controls.Add(header);

        content.Dock = fillBody ? DockStyle.Fill : DockStyle.Top;
        box.Controls.Add(content);
        box.Controls.Add(headerHost);
        return (box, header);
    }

    public static void AttachThickBorder(Control control, int thickness = 2)
    {
        ClassicThemeHelper.AttachPanelBorder(control, ThemeColors.TopNavGradientBottom, thickness);
    }

    public static Button CreateClassicButton(
        string text,
        int minWidth = 110,
        ClassicButtonVariant variant = ClassicButtonVariant.Default,
        Image? icon = null)
    {
        var btn = new Button
        {
            Text = text,
            AutoSize = false,
            Margin = new Padding(0, 2, 6, 2)
        };
        UiHelper.ApplyButtonStyle(btn, variant, icon, height: 36, minWidth: minWidth);
        return btn;
    }

    private static void KeepFilterPairsTogether(FlowLayoutPanel panel)
    {
        bool updating = false;
        void Relayout()
        {
            if (updating || !panel.IsHandleCreated || panel.Controls.Count < 2 || panel.ClientSize.Width <= 0) return;
            updating = true;
            try
            {
                panel.SuspendLayout();
                for (int i = 0; i < panel.Controls.Count; i++)
                    panel.SetFlowBreak(panel.Controls[i], false);
                panel.ResumeLayout(true);

                for (int pass = 0; pass < 3; pass++)
                {
                    bool changed = false;
                    for (int i = 1; i < panel.Controls.Count - 1; i++)
                    {
                        if (panel.Controls[i] is Label && panel.Controls[i + 1].Top >= panel.Controls[i].Bottom)
                        {
                            panel.SetFlowBreak(panel.Controls[i - 1], true);
                            changed = true;
                            break;
                        }
                    }
                    if (!changed) break;
                    panel.PerformLayout();
                }
            }
            finally
            {
                updating = false;
            }
        }
        panel.HandleCreated += (_, _) => Relayout();
        panel.SizeChanged += (_, _) => Relayout();
        panel.ControlAdded += (_, _) => Relayout();
    }

    public static Label CreateFilterLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Font = UiHelper.BodyBoldFont,
        ForeColor = ThemeColors.DarkBlue,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(2, 2, 4, 2)
    };

    public static DataGridView CreateClassicGrid()
    {
        var grid = new DataGridView { Dock = DockStyle.Fill };
        DataGridViewHelper.ConfigureGrid(grid);
        return grid;
    }
}
