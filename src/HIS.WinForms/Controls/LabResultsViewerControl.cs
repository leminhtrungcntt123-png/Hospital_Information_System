using System.Diagnostics;
using HIS.BLL.DTOs;
using HIS.Domain;
using HIS.WinForms.Pages.AdminClassic;

namespace HIS.WinForms.Controls;

/// <summary>
/// Hiển thị toàn bộ kết quả xét nghiệm / CĐHA của một hồ sơ bệnh án dưới dạng các khối thẻ Classic xếp dọc.
/// Dùng chung cho tab Chỉ định & Kết quả CLS và màn hình Hồ sơ đã hoàn tất.
/// </summary>
public sealed class LabResultsViewerControl : Panel
{
    private static readonly Font CompactGridFont = new("Segoe UI", 8.5F, FontStyle.Regular);
    private static readonly Font CompactGridBoldFont = new("Segoe UI", 8.5F, FontStyle.Bold);

    public LabResultsViewerControl()
    {
        Dock = DockStyle.Fill;
        AutoScroll = true;
        BackColor = ThemeColors.ContentBackground;
        Font = ClassicThemeHelper.BodyFont;
        Padding = new Padding(6);
    }

    public void BindLabOrders(IReadOnlyList<DoctorRecordLabDetailDto>? labOrders, string? patientHeader = null)
    {
        SuspendLayout();
        Controls.Clear();

        if (labOrders == null || labOrders.Count == 0)
        {
            Controls.Add(new Label
            {
                Text = "Chọn một bệnh nhân ở danh sách trên để xem toàn bộ chỉ định & kết quả cận lâm sàng.",
                Dock = DockStyle.Top,
                Height = 44,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Italic),
                ForeColor = ThemeColors.MutedText,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(4, 0, 4, 0),
                UseMnemonic = false
            });
            ResumeLayout();
            return;
        }

        // Dock.Top stacks in reverse order; add from last to first so item #1 appears at the top.
        for (int i = labOrders.Count - 1; i >= 0; i--)
        {
            Controls.Add(BuildLabCard(labOrders[i], i + 1));
        }

        if (!string.IsNullOrWhiteSpace(patientHeader))
        {
            var headerBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 32,
                Padding = new Padding(10, 0, 10, 0),
                Margin = new Padding(0, 0, 0, 6),
                BackColor = ThemeColors.GridHeaderBackground
            };
            UiHelper.AttachGradientBackground(headerBar, ThemeColors.RibbonLight, ThemeColors.StatusBarDark);
            ClassicThemeHelper.AttachPanelBorder(headerBar, ThemeColors.PrimaryBlue, 1);
            headerBar.Controls.Add(new Label
            {
                Text = patientHeader,
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                ForeColor = ThemeColors.DarkBlue,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                UseMnemonic = false
            });
            var spacer = new Panel { Dock = DockStyle.Top, Height = 6, BackColor = Color.Transparent };
            Controls.Add(spacer);
            Controls.Add(headerBar);
        }

        ResumeLayout();
    }

    private Control BuildLabCard(DoctorRecordLabDetailDto lab, int index)
    {
        var (statusText, statusColor, performedMeta) = lab.Status switch
        {
            LabOrderStatus.Completed => (
                "Đã trả KQ",
                ThemeColors.Success,
                $"Đã trả kết quả lúc {lab.RecordedAt:dd/MM/yyyy HH:mm} · Người thực hiện: {lab.PerformedByName ?? "Khoa CLS"}"),
            LabOrderStatus.InProgress => ("Đang thực hiện", ThemeColors.PrimaryBlue, null),
            LabOrderStatus.NotPerformed => ("Không thực hiện", ThemeColors.Danger, null),
            _ => ("Chờ Khoa CLS", ThemeColors.Warning, null)
        };

        var card = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            BackColor = ThemeColors.PanelBackground,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(1),
            Margin = new Padding(0)
        };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        card.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        ClassicThemeHelper.AttachPanelBorder(card, ThemeColors.PrimaryBlue, 1);

        var cardHeader = new Panel
        {
            Dock = DockStyle.Top,
            Height = 30,
            Padding = new Padding(10, 0, 10, 0),
            BackColor = ThemeColors.GridHeaderBackground
        };
        UiHelper.AttachGradientBackground(cardHeader, ThemeColors.RibbonLight, ThemeColors.StatusBarDark);
        cardHeader.Paint += (_, e) =>
        {
            using var pen = new Pen(ThemeColors.GridBorder);
            e.Graphics.DrawLine(pen, 0, cardHeader.Height - 1, cardHeader.Width, cardHeader.Height - 1);
        };

        var lblStatus = new Label
        {
            Text = statusText,
            Dock = DockStyle.Right,
            AutoSize = true,
            Font = new Font("Segoe UI", 8.75F, FontStyle.Bold),
            ForeColor = statusColor,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleRight,
            Padding = new Padding(8, 0, 0, 0),
            UseMnemonic = false
        };
        var lblTitle = new Label
        {
            Text = $"{index}. {lab.ServiceName} ({lab.ServicePrice:N0} đ)",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            ForeColor = ThemeColors.DarkBlue,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            UseMnemonic = false
        };
        cardHeader.Controls.Add(lblTitle);
        cardHeader.Controls.Add(lblStatus);

        var body = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 0,
            Padding = new Padding(10, 6, 10, 10),
            BackColor = ThemeColors.PanelBackground
        };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        void AddBodyRow(Control c, int? fixedHeight = null)
        {
            int r = body.RowCount++;
            body.RowStyles.Add(fixedHeight.HasValue
                ? new RowStyle(SizeType.Absolute, fixedHeight.Value)
                : new RowStyle(SizeType.AutoSize));
            body.Controls.Add(c, 0, r);
        }

        if (!string.IsNullOrWhiteSpace(performedMeta))
        {
            AddBodyRow(new Label
            {
                Text = performedMeta,
                AutoSize = true,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Regular),
                ForeColor = ThemeColors.Success,
                Margin = new Padding(0, 0, 0, 4),
                UseMnemonic = false
            });
        }

        if (!string.IsNullOrWhiteSpace(lab.OrderNote))
        {
            AddBodyRow(new Label
            {
                Text = $"Ghi chú chỉ định: {lab.OrderNote}",
                AutoSize = true,
                Font = new Font("Segoe UI", 8.75F, FontStyle.Italic),
                ForeColor = ThemeColors.MutedText,
                Margin = new Padding(0, 0, 0, 5),
                UseMnemonic = false
            });
        }

        if (lab.Items.Count > 0)
        {
            var grid = ClassicPageShell.CreateClassicGrid();
            grid.AutoGenerateColumns = false;
            grid.ReadOnly = true;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            grid.ScrollBars = ScrollBars.Vertical;
            grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(LabResultItemDto.ParameterName), HeaderText = "Chỉ số", FillWeight = 34, MinimumWidth = 90 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(LabResultItemDto.Value), HeaderText = "Kết quả", FillWeight = 16, MinimumWidth = 52 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(LabResultItemDto.Unit), HeaderText = "ĐV", FillWeight = 12, MinimumWidth = 40 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(LabResultItemDto.ReferenceRange), HeaderText = "Ngưỡng", FillWeight = 22, MinimumWidth = 68 });
            grid.Columns.Add(new DataGridViewCheckBoxColumn { DataPropertyName = nameof(LabResultItemDto.IsAbnormal), HeaderText = "BT", ToolTipText = "Bất thường", FillWeight = 10, MinimumWidth = 36 });
            grid.DefaultCellStyle.Font = CompactGridFont;
            grid.AlternatingRowsDefaultCellStyle.Font = CompactGridFont;
            grid.ColumnHeadersDefaultCellStyle.Font = CompactGridBoldFont;
            grid.RowTemplate.Height = 26;
            grid.ColumnHeadersHeight = 28;
            grid.DataSource = lab.Items.ToList();
            grid.CellFormatting += (_, e) =>
            {
                if (e.RowIndex >= 0 && grid.Rows[e.RowIndex].DataBoundItem is LabResultItemDto item && item.IsAbnormal && e.CellStyle != null)
                {
                    e.CellStyle.ForeColor = ThemeColors.Danger;
                    e.CellStyle.Font = CompactGridBoldFont;
                }
            };

            var gridFrame = DataGridViewHelper.CreateBlueGridFrame(grid);
            gridFrame.Dock = DockStyle.Top;
            gridFrame.Height = Math.Min(180, 34 + lab.Items.Count * 28);
            gridFrame.MinimumSize = new Size(0, gridFrame.Height);
            gridFrame.Margin = new Padding(0, 0, 0, 6);
            AddBodyRow(gridFrame, gridFrame.Height + 6);
        }

        bool isDone = lab.Status == LabOrderStatus.Completed;
        var resultBack = isDone ? ThemeColors.PanelBackground : ThemeColors.ContentBackground;
        int resultH = lab.Items.Count > 0 ? 54 : 66;
        var txtResult = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            BorderStyle = BorderStyle.None,
            ScrollBars = ScrollBars.Vertical,
            BackColor = resultBack,
            ForeColor = isDone ? ThemeColors.Text : ThemeColors.MutedText,
            Font = ClassicThemeHelper.BodyFont,
            Text = string.IsNullOrWhiteSpace(lab.ResultText)
                ? (isDone ? "(Không có nhận xét thêm từ Khoa CLS)" : "(Chưa có kết quả từ Khoa CLS)")
                : lab.ResultText
        };
        var txtResultWrap = new Panel
        {
            Dock = DockStyle.Top,
            Height = resultH,
            MinimumSize = new Size(0, resultH),
            BackColor = resultBack,
            Padding = new Padding(6, 5, 6, 5),
            Margin = new Padding(0, 0, 0, 4)
        };
        ClassicThemeHelper.AttachPanelBorder(txtResultWrap, ThemeColors.GridBorder, 1);
        txtResultWrap.Controls.Add(txtResult);
        AddBodyRow(txtResultWrap, resultH + 4);

        if (!string.IsNullOrWhiteSpace(lab.ResultFilePath))
        {
            var attachFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                WrapContents = true,
                Margin = new Padding(0, 2, 0, 0)
            };
            var btnOpen = ClassicPageShell.CreateClassicButton("Mở file / Xem ảnh kết quả", 240, ClassicButtonVariant.Primary, AppIcons.Act_View);
            var stored = lab.ResultFilePath;
            btnOpen.Click += (_, _) => OpenAttachment(stored);
            attachFlow.Controls.Add(btnOpen);
            attachFlow.Controls.Add(new Label
            {
                Text = Path.GetFileName(stored),
                AutoSize = true,
                ForeColor = ThemeColors.MutedText,
                Font = new Font("Segoe UI", 8.75F),
                Margin = new Padding(8, 7, 0, 0),
                UseMnemonic = false
            });
            AddBodyRow(attachFlow);
        }

        cardHeader.Margin = new Padding(0);
        body.Margin = new Padding(0);
        card.Controls.Add(cardHeader, 0, 0);
        card.Controls.Add(body, 0, 1);

        var wrapper = new Panel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(0, 0, 0, 8),
            BackColor = Color.Transparent
        };
        wrapper.Controls.Add(card);
        return wrapper;
    }

    private void OpenAttachment(string storedPath)
    {
        try
        {
            var fullPath = Path.IsPathRooted(storedPath)
                ? storedPath
                : Path.Combine(AppContext.BaseDirectory, storedPath);
            if (!File.Exists(fullPath))
            {
                MessageBox.Show(this, $"Không tìm thấy tệp đính kèm:\n{fullPath}", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            Process.Start(new ProcessStartInfo(fullPath) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Không mở được tệp: {ex.Message}", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
