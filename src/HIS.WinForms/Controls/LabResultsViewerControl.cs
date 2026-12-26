using System.Diagnostics;
using HIS.BLL.DTOs;
using HIS.Domain;

namespace HIS.WinForms.Controls;

/// <summary>
/// Hiển thị toàn bộ kết quả xét nghiệm / CĐHA của một hồ sơ bệnh án dưới dạng các khối thẻ xếp dọc.
/// Dùng chung cho tab Chỉ định & Kết quả CLS và màn hình Hồ sơ đã hoàn tất.
/// </summary>
public sealed class LabResultsViewerControl : Panel
{
    public LabResultsViewerControl()
    {
        Dock = DockStyle.Fill;
        AutoScroll = true;
        BackColor = Theme.Canvas;
        Padding = new Padding(8);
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
                ForeColor = Theme.Muted,
                TextAlign = ContentAlignment.MiddleLeft
            });
            ResumeLayout();
            return;
        }

        // Dock.Top xếp ngược thứ tự, nên thêm từ dưới lên để xét nghiệm #1 nằm trên cùng
        for (int i = labOrders.Count - 1; i >= 0; i--)
        {
            Controls.Add(BuildLabCard(labOrders[i], i + 1));
        }

        if (!string.IsNullOrWhiteSpace(patientHeader))
        {
            Controls.Add(new Label
            {
                Text = patientHeader,
                Dock = DockStyle.Top,
                AutoSize = true,
                Font = new Font("Segoe UI", 10F, FontStyle.Bold),
                ForeColor = Theme.Navy,
                Padding = new Padding(2, 0, 2, 8)
            });
        }

        ResumeLayout();
    }

    private Control BuildLabCard(DoctorRecordLabDetailDto lab, int index)
    {
        var card = new Panel
        {
            Dock = DockStyle.Top,
            BackColor = Theme.Surface,
            Padding = new Padding(12),
            Margin = new Padding(0, 0, 0, 10),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BorderStyle = BorderStyle.FixedSingle
        };

        var stack = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 5
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        // Header row: Service name + status
        var headerFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = true,
            Margin = new Padding(0, 0, 0, 6)
        };
        headerFlow.Controls.Add(new Label
        {
            Text = $"{index}. {lab.ServiceName} ({lab.ServicePrice:N0} đ)",
            AutoSize = true,
            Font = new Font("Segoe UI", 10F, FontStyle.Bold),
            ForeColor = Theme.Navy,
            Margin = new Padding(0, 2, 10, 0)
        });

        bool isDone = lab.Status == LabOrderStatus.Completed;
        headerFlow.Controls.Add(new Label
        {
            Text = isDone
                ? $"✔ Đã trả KQ ({lab.RecordedAt:dd/MM HH:mm} · {lab.PerformedByName ?? "CLS"})"
                : "⏳ Chờ Khoa CLS thực hiện",
            AutoSize = true,
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            ForeColor = isDone ? Theme.Green : Theme.Amber,
            Margin = new Padding(0, 3, 0, 0)
        });
        stack.Controls.Add(headerFlow, 0, 0);

        if (!string.IsNullOrWhiteSpace(lab.OrderNote))
        {
            stack.Controls.Add(new Label
            {
                Text = $"Ghi chú chỉ định: {lab.OrderNote}",
                AutoSize = true,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Italic),
                ForeColor = Theme.Muted,
                Margin = new Padding(0, 0, 0, 6)
            }, 0, 1);
        }

        // Parameter table (if structured items exist)
        if (lab.Items.Count > 0)
        {
            var grid = UiHelpers.CreateGrid();
            grid.Dock = DockStyle.Top;
            grid.ReadOnly = true;
            grid.ScrollBars = ScrollBars.Vertical;
            grid.Height = Math.Min(210, 40 + lab.Items.Count * 36);
            grid.Margin = new Padding(0, 0, 0, 6);
            grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(LabResultItemDto.ParameterName), HeaderText = "Chỉ số", FillWeight = 34 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(LabResultItemDto.Value), HeaderText = "Kết quả", FillWeight = 22 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(LabResultItemDto.Unit), HeaderText = "Đơn vị", FillWeight = 14 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(LabResultItemDto.ReferenceRange), HeaderText = "Ngưỡng chuẩn", FillWeight = 20 });
            grid.Columns.Add(new DataGridViewCheckBoxColumn { DataPropertyName = nameof(LabResultItemDto.IsAbnormal), HeaderText = "Bất thường", FillWeight = 10 });
            grid.DataSource = lab.Items.ToList();
            grid.CellFormatting += (_, e) =>
            {
                if (e.RowIndex >= 0 && grid.Rows[e.RowIndex].DataBoundItem is LabResultItemDto item && item.IsAbnormal && e.CellStyle != null)
                {
                    e.CellStyle.ForeColor = Theme.Red;
                    e.CellStyle.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
                }
            };
            stack.Controls.Add(grid, 0, 2);
        }

        // Result text / CLS message
        var txtResult = new TextBox
        {
            Dock = DockStyle.Top,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Height = 56,
            BackColor = Theme.Canvas,
            Font = new Font("Segoe UI", 9F),
            Text = string.IsNullOrWhiteSpace(lab.ResultText)
                ? (isDone ? "(Không có nhận xét thêm từ Khoa CLS)" : "(Chưa có kết quả từ Khoa CLS)")
                : lab.ResultText,
            Margin = new Padding(0, 0, 0, 6)
        };
        stack.Controls.Add(txtResult, 0, 3);

        // Attachment button
        if (!string.IsNullOrWhiteSpace(lab.ResultFilePath))
        {
            var attachFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                Margin = new Padding(0)
            };
            var btnOpen = UiHelpers.CreateButton("📎 Mở file / Xem ảnh kết quả", Theme.Purple, Color.White, 215, 29);
            var stored = lab.ResultFilePath;
            btnOpen.Click += (_, _) => OpenAttachment(stored);
            attachFlow.Controls.Add(btnOpen);
            attachFlow.Controls.Add(new Label
            {
                Text = Path.GetFileName(stored),
                AutoSize = true,
                ForeColor = Theme.Muted,
                Font = new Font("Segoe UI", 8.5F),
                Margin = new Padding(8, 7, 0, 0)
            });
            stack.Controls.Add(attachFlow, 0, 4);
        }

        card.Controls.Add(stack);

        // Outer spacer panel for clean card separation with Dock.Top
        var wrapper = new Panel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(0, 0, 0, 10)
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
