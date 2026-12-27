using HIS.WinForms.Infrastructure;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.WinForms.Pages.AdminClassic;
using System.Windows.Forms;

namespace HIS.WinForms.Pages;

public partial class DepartmentPage : OperationPage
{
    private readonly IDepartmentService _departmentService = null!;

    private ClassicPageShell _shell = null!;
    private TextBox _txtSearch = null!;
    private TextBox _txtEditName = null!;
    private TextBox _txtEditDescription = null!;
    private IReadOnlyList<DepartmentListItemDto> _allDepartments = Array.Empty<DepartmentListItemDto>();
    private bool _isLoading;

    public DepartmentPage() : this(null!) { }

    public DepartmentPage(IDepartmentService departmentService)
    {
        _departmentService = departmentService;
        BuildClassicLayout();
        Load += DepartmentPage_Load;
    }

    private void BuildClassicLayout()
    {
        Dock = DockStyle.Fill;
        _shell = new ClassicPageShell(
            "Khoa chuyên môn",
            "Danh sách khoa và phòng đang quản lý trong bệnh viện.");
        _shell.SetSectionTitles("Bảng điều khiển", "Tìm kiếm khoa", "Danh sách khoa chuyên môn");

        _txtSearch = new TextBox
        {
            Width = 280,
            Margin = new Padding(4),
            Font = UiHelper.BodyFont,
            PlaceholderText = "Tìm tên khoa, mô tả..."
        };
        _txtSearch.TextChanged += (_, _) => ApplyFilter();
        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Từ khóa:"));
        _shell.FilterPanel.Controls.Add(_txtSearch);

        _addButton = ClassicPageShell.CreateClassicButton("Thêm", 95, ClassicButtonVariant.Primary, AppIcons.Act_Add);
        _editButton = ClassicPageShell.CreateClassicButton("Sửa", 95, ClassicButtonVariant.Primary, AppIcons.Act_Edit);
        _deleteButton = ClassicPageShell.CreateClassicButton("Xóa", 95, ClassicButtonVariant.Danger, AppIcons.Act_Delete);
        _refreshButton = ClassicPageShell.CreateClassicButton("Làm mới", 110, ClassicButtonVariant.Default, AppIcons.Act_Refresh);
        var exportButton = ClassicPageShell.CreateClassicButton("Xuất Excel", 130, ClassicButtonVariant.Success, AppIcons.Act_Export);

        _addButton.Click += AddButton_Click;
        _editButton.Click += EditButton_Click;
        _deleteButton.Click += DeleteButton_Click;
        _refreshButton.Click += RefreshButton_Click;
        exportButton.Click += (_, _) => UiHelper.ExportGridToCsv(_departmentsGrid, "khoa-chuyen-mon", this);
        _shell.ToolbarPanel.Controls.AddRange(new Control[] { _addButton, _editButton, _deleteButton, _refreshButton, exportButton });

        _departmentsGrid = _shell.Grid;
        _departmentsGrid.AutoGenerateColumns = false;
        _departmentsGrid.Columns.AddRange(new DataGridViewColumn[]
        {
            new DataGridViewTextBoxColumn { Name = "colId", DataPropertyName = "Id", HeaderText = "Mã khoa", ReadOnly = true },
            new DataGridViewTextBoxColumn { Name = "colName", DataPropertyName = "Name", HeaderText = "Tên khoa", ReadOnly = true },
            new DataGridViewTextBoxColumn { Name = "colDescription", DataPropertyName = "Description", HeaderText = "Mô tả", ReadOnly = true }
        });

        _statusLabel = _shell.ConnectionStatusLabel;

        _txtEditName = new TextBox { PlaceholderText = "Nhập tên khoa chuyên môn..." };
        _txtEditDescription = new TextBox
        {
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            Height = 62,
            PlaceholderText = "Nhập mô tả khoa..."
        };
        _shell.SetInlineEditor("Thông tin khoa chuyên môn", ClassicPageShell.CreateInlineEditorGrid(
            ("Tên khoa:", _txtEditName),
            ("Mô tả:", _txtEditDescription)));

        _departmentsGrid.SelectionChanged += (_, _) => PopulateEditorFromSelection();
        Controls.Add(_shell);
    }

    private async void DepartmentPage_Load(object? sender, EventArgs e)
    {
        if (!DesignMode && _departmentService != null)
        {
            await RunPageAsync(LoadDepartmentsAsync, _statusLabel);
        }
    }

    private async void AddButton_Click(object? sender, EventArgs e) => await RunPageAsync(OnAddDepartmentAsync, _statusLabel);
    private async void EditButton_Click(object? sender, EventArgs e) => await RunPageAsync(OnEditDepartmentAsync, _statusLabel);
    private async void DeleteButton_Click(object? sender, EventArgs e) => await RunPageAsync(OnDeleteDepartmentAsync, _statusLabel);
    private async void RefreshButton_Click(object? sender, EventArgs e)
    {
        _txtEditName.Clear();
        _txtEditDescription.Clear();
        await RunPageAsync(LoadDepartmentsAsync, _statusLabel);
    }

    private void PopulateEditorFromSelection()
    {
        if (_shell.IsSelectionSuppressed || _departmentsGrid.SelectedRows.Count == 0) return;
        var d = GetSelectedDepartment();
        if (d == null) return;
        _txtEditName.Text = d.Name;
        _txtEditDescription.Text = d.Description ?? string.Empty;
    }

    private DepartmentListItemDto? GetSelectedDepartment() =>
        ClassicPageShell.GetSelectedRow<DepartmentListItemDto>(_departmentsGrid);

    private async Task OnAddDepartmentAsync()
    {
        var name = _txtEditName.Text.Trim();
        var desc = _txtEditDescription.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            MessageBox.Show(this, "Vui lòng nhập Tên khoa ở khung thông tin phía trên.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _txtEditName.Focus();
            return;
        }
        try
        {
            await CurrentAsync(Service(_departmentService).CreateDepartmentAsync(name, desc));
            _statusLabel.Text = $"Đã thêm khoa/phòng '{name}' thành công.";
            _statusLabel.ForeColor = Theme.Green;
            _txtEditName.Clear();
            _txtEditDescription.Clear();
            await LoadDepartmentsAsync();
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
        {
            MessageBox.Show(ex.Message, "Lỗi thêm khoa/phòng", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task OnEditDepartmentAsync()
    {
        var selected = GetSelectedDepartment();
        if (selected == null)
        {
            MessageBox.Show("Vui lòng chọn một khoa/phòng để sửa.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var name = _txtEditName.Text.Trim();
        var desc = _txtEditDescription.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            MessageBox.Show(this, "Vui lòng nhập Tên khoa.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _txtEditName.Focus();
            return;
        }
        try
        {
            await CurrentAsync(Service(_departmentService).UpdateDepartmentAsync(selected.Id, name, desc));
            _statusLabel.Text = $"Đã cập nhật khoa/phòng '{name}' thành công.";
            _statusLabel.ForeColor = Theme.Green;
            await LoadDepartmentsAsync();
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
        {
            MessageBox.Show(ex.Message, "Lỗi cập nhật", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task OnDeleteDepartmentAsync()
    {
        var selected = GetSelectedDepartment();
        if (selected == null)
        {
            MessageBox.Show("Vui lòng chọn một khoa/phòng để xóa.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var confirm = MessageBox.Show(
            $"Bạn có chắc chắn muốn xóa khoa/phòng '{selected.Name}' (Mã: {selected.Id}) không?",
            "Xác nhận xóa",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);

        if (confirm == DialogResult.Yes)
        {
            try
            {
                await CurrentAsync(Service(_departmentService).DeleteDepartmentAsync(selected.Id));
                _statusLabel.Text = $"Đã xóa khoa/phòng '{selected.Name}' thành công.";
                _statusLabel.ForeColor = Theme.Green;
                await LoadDepartmentsAsync();
            }
            catch (Exception ex) when (!ReadToken.IsCancellationRequested)
            {
                MessageBox.Show(ex.Message, "Không thể xóa khoa/phòng", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }

    private async Task LoadDepartmentsAsync()
    {
        if (_isLoading || IsDisposed || Disposing) return;
        _isLoading = true;
        SetButtonsEnabled(false);
        Cursor = Cursors.WaitCursor;
        _statusLabel.ForeColor = ThemeColors.MutedText;
        _statusLabel.Text = "Đang tải dữ liệu...";

        try
        {
            _allDepartments = await CurrentAsync(Service(_departmentService).GetDepartmentsAsync(cancellationToken: ReadToken));
            if (IsDisposed || Disposing) return;
            _shell.BindWithoutSelection(ApplyFilter, () =>
            {
                _txtEditName.Clear();
                _txtEditDescription.Clear();
            });
            _statusLabel.Text = $"Đã tải {_allDepartments.Count} khoa/phòng lúc {DateTime.Now:HH:mm:ss}.";
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
        {
            if (IsDisposed || Disposing) return;
            _statusLabel.Text = $"Lỗi tải danh sách khoa/phòng: {ex.Message}";
            _statusLabel.ForeColor = Theme.Red;

            MessageBox.Show(
                this,
                $"Không thể tải danh sách khoa/phòng từ cơ sở dữ liệu.\n\nChi tiết: {ex.Message}",
                "Lỗi kết nối dữ liệu",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
        finally
        {
            _isLoading = false;
            if (!IsDisposed && !Disposing)
            {
                SetButtonsEnabled(true);
                Cursor = Cursors.Default;
            }
        }
    }

    private void ApplyFilter()
    {
        var kw = _txtSearch.Text.Trim();
        var filtered = string.IsNullOrEmpty(kw)
            ? _allDepartments.ToList()
            : _allDepartments.Where(d =>
                d.Name.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                (d.Description != null && d.Description.Contains(kw, StringComparison.OrdinalIgnoreCase))).ToList();
        _departmentsGrid.DataSource = filtered;
        _shell.RecordCountLabel.Text = $"Tổng số: {filtered.Count} khoa/phòng";
    }

    private void SetButtonsEnabled(bool enabled)
    {
        _addButton.Enabled = enabled;
        _editButton.Enabled = enabled;
        _deleteButton.Enabled = enabled;
        _refreshButton.Enabled = enabled;
    }
}
