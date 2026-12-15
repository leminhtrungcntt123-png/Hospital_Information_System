using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.WinForms.Controls;
using HIS.WinForms.Dialogs;

namespace HIS.WinForms.Pages;

public sealed class DepartmentPage : UserControl
{
    private readonly IDepartmentService _departmentService;
    private readonly DataGridView _grid;
    private readonly Label _lblStatus;

    public DepartmentPage(IDepartmentService departmentService)
    {
        _departmentService = departmentService;

        Dock = DockStyle.Fill;
        BackColor = Theme.Canvas;
        Padding = new Padding(24, 18, 24, 16);

        var header = UiHelpers.CreatePageHeader(
            "Quản lý Khoa & Chuyên khoa",
            "Danh sách chuyên khoa trong bệnh viện (dùng cho Bác sĩ, Phòng khám và Điều phối lịch trực).");

        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 46,
            BackColor = Theme.Canvas,
            Padding = new Padding(0, 6, 0, 6),
            WrapContents = false
        };

        var btnAdd = UiHelpers.CreateButton("+ Thêm khoa", Theme.Blue, Color.White, 120, 32);
        var btnEdit = UiHelpers.CreateButton("Sửa khoa", Theme.Surface, Theme.Navy, 105, 32);
        var btnDelete = UiHelpers.CreateButton("Xóa khoa", Theme.Red, Color.White, 105, 32);
        var btnRefresh = UiHelpers.CreateButton("Làm mới", Theme.Surface, Theme.Navy, 95, 32);

        btnAdd.Click += async (_, _) => await OnAddAsync();
        btnEdit.Click += async (_, _) => await OnEditAsync();
        btnDelete.Click += async (_, _) => await OnDeleteAsync();
        btnRefresh.Click += async (_, _) => await LoadAsync();

        toolbar.Controls.AddRange([btnAdd, btnEdit, btnDelete, btnRefresh]);

        _grid = UiHelpers.CreateGrid();
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Id", HeaderText = "Mã", FillWeight = 25 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "Tên chuyên khoa", FillWeight = 90 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Description", HeaderText = "Mô tả", FillWeight = 160 });

        var statusPanel = new Panel { Dock = DockStyle.Bottom, Height = 28, BackColor = Theme.Canvas };
        _lblStatus = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 8.5F),
            ForeColor = Theme.Muted,
            Text = "Đang tải..."
        };
        statusPanel.Controls.Add(_lblStatus);

        Controls.Add(_grid);
        Controls.Add(statusPanel);
        Controls.Add(toolbar);
        Controls.Add(header);

        Load += async (_, _) => await LoadAsync();
    }

    private async Task LoadAsync()
    {
        try
        {
            var items = await _departmentService.GetDepartmentsAsync();
            _grid.Rows.Clear();
            foreach (var d in items)
            {
                int idx = _grid.Rows.Add(d.Id, d.Name, d.Description);
                _grid.Rows[idx].Tag = d;
            }
            _lblStatus.Text = $"Đã tải {items.Count} chuyên khoa.";
            _lblStatus.ForeColor = Theme.Green;
        }
        catch (Exception ex)
        {
            _lblStatus.Text = $"Lỗi tải khoa: {ex.Message}";
            _lblStatus.ForeColor = Theme.Red;
        }
    }

    private DepartmentListItemDto? GetSelected() => _grid.CurrentRow?.Tag as DepartmentListItemDto;

    private async Task OnAddAsync()
    {
        using var dlg = new DepartmentEditDialog();
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            await _departmentService.CreateDepartmentAsync(dlg.DepartmentName, dlg.Description);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Lỗi thêm khoa", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task OnEditAsync()
    {
        var selected = GetSelected();
        if (selected == null)
        {
            MessageBox.Show(this, "Vui lòng chọn chuyên khoa cần sửa.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var dlg = new DepartmentEditDialog(selected.Name, selected.Description, isEdit: true);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            await _departmentService.UpdateDepartmentAsync(selected.Id, dlg.DepartmentName, dlg.Description);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Lỗi cập nhật khoa", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task OnDeleteAsync()
    {
        var selected = GetSelected();
        if (selected == null)
        {
            MessageBox.Show(this, "Vui lòng chọn chuyên khoa cần xóa.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (MessageBox.Show(this, $"Xóa khoa '{selected.Name}'?", "Xác nhận", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
        {
            return;
        }

        try
        {
            await _departmentService.DeleteDepartmentAsync(selected.Id);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Không thể xóa khoa", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
