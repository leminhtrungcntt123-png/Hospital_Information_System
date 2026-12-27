using HIS.WinForms.Infrastructure;
using HIS.BLL.DTOs;
using HIS.BLL.Services;

namespace HIS.WinForms.Pages;

public sealed class LabParameterConfigPage : OperationPage
{
    private readonly IDoctorService? _doctorService;
    private readonly IHospitalCatalogService? _catalogService;
    private readonly int _actorAccountId;

    private ComboBox _cboService = null!;
    private DataGridView _grid = null!;
    private TextBox _txtName = null!;
    private TextBox _txtUnit = null!;
    private TextBox _txtRange = null!;
    private NumericUpDown _numOrder = null!;
    private CheckBox _chkActive = null!;
    private Button _btnSave = null!;
    private Button _btnNew = null!;
    private Button _btnDelete = null!;
    private Label _lblStatus = null!;

    private List<AdminServiceRow> _services = [];
    private List<LabTestParameterDto> _parameters = [];
    private int? _editingId;

    public LabParameterConfigPage(
        IDoctorService? doctorService,
        IHospitalCatalogService? catalogService,
        int actorAccountId)
    {
        _doctorService = doctorService;
        _catalogService = catalogService;
        _actorAccountId = actorAccountId;

        BuildLayout();
        Load += async (_, _) => await LoadServicesAsync();
    }

    private void BuildLayout()
    {
        Dock = DockStyle.Fill;
        BackColor = ThemeColors.ContentBackground;
        Padding = new Padding(16);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var header = new Label
        {
            Text = "Cấu hình chỉ số xét nghiệm theo loại dịch vụ (Chỉ Admin & Trưởng khoa CLS)",
            UseMnemonic = false,
            Font = new Font("Segoe UI", 13F, FontStyle.Bold),
            ForeColor = ThemeColors.Text,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 10)
        };
        root.Controls.Add(header, 0, 0);

        var filterPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            WrapContents = true,
            Margin = new Padding(0, 0, 0, 10)
        };
        filterPanel.Controls.Add(new Label
        {
            Text = "Dịch vụ cận lâm sàng:",
            AutoSize = true,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            Margin = new Padding(0, 7, 8, 0)
        });
        _cboService = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 360,
            Font = new Font("Segoe UI", 9.5F)
        };
        _cboService.SelectionChangeCommitted += async (_, _) => await LoadParametersAsync();
        filterPanel.Controls.Add(_cboService);

        var btnRefresh = new Button
        {
            Text = "Làm mới",
            Width = 96,
            Height = 30,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.White,
            Margin = new Padding(8, 1, 0, 0)
        };
        btnRefresh.Click += async (_, _) => await LoadParametersAsync();
        filterPanel.Controls.Add(btnRefresh);
        root.Controls.Add(filterPanel, 0, 1);

        var body = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            FixedPanel = FixedPanel.Panel2
        };
        bool splitterSized = false;
        body.SizeChanged += (_, _) =>
        {
            if (splitterSized || body.Width < 700) return;
            splitterSized = true;
            body.SplitterDistance = Math.Clamp((int)(body.Width * 0.56), 420, 660);
        };

        _grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            AutoGenerateColumns = false,
            BackgroundColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
            RowHeadersVisible = false,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
            ColumnHeadersHeight = 32,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
        };
        _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(LabTestParameterDto.DisplayOrder), HeaderText = "TT", FillWeight = 10 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(LabTestParameterDto.Name), HeaderText = "Tên chỉ số", FillWeight = 35 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(LabTestParameterDto.Unit), HeaderText = "Đơn vị", FillWeight = 18 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(LabTestParameterDto.ReferenceRange), HeaderText = "Ngưỡng bình thường", FillWeight = 25 });
        _grid.Columns.Add(new DataGridViewCheckBoxColumn { DataPropertyName = nameof(LabTestParameterDto.IsActive), HeaderText = "Dùng", FillWeight = 12 });
        _grid.SelectionChanged += (_, _) => BindSelectedParameter();
        body.Panel1.Controls.Add(_grid);

        var editor = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.White,
            Padding = new Padding(14),
            ColumnCount = 2,
            RowCount = 8
        };
        editor.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 118));
        editor.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        void AddField(int row, string label, Control ctrl)
        {
            editor.Controls.Add(new Label
            {
                Text = label,
                AutoSize = true,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                Margin = new Padding(0, 8, 8, 8)
            }, 0, row);
            ctrl.Dock = DockStyle.Fill;
            ctrl.Margin = new Padding(0, 4, 0, 8);
            editor.Controls.Add(ctrl, 1, row);
        }

        editor.Controls.Add(new Label
        {
            Text = "Thông tin chỉ số",
            Font = new Font("Segoe UI", 11F, FontStyle.Bold),
            ForeColor = ThemeColors.PrimaryBlue,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 10)
        }, 0, 0);
        editor.SetColumnSpan(editor.GetControlFromPosition(0, 0)!, 2);

        _txtName = new TextBox { Font = new Font("Segoe UI", 9.5F), PlaceholderText = "Ví dụ: Glucose máu, Hồng cầu (RBC)..." };
        _txtUnit = new TextBox { Font = new Font("Segoe UI", 9.5F), PlaceholderText = "Ví dụ: mmol/L, 10^9/L, g/L..." };
        _txtRange = new TextBox { Font = new Font("Segoe UI", 9.5F), PlaceholderText = "Ví dụ: 3.9 - 6.4" };
        _numOrder = new NumericUpDown { Minimum = 0, Maximum = 999, Value = 1, Font = new Font("Segoe UI", 9.5F) };
        _chkActive = new CheckBox { Text = "Đang sử dụng cho phiếu mới", Checked = true, AutoSize = false, Height = 28, Font = new Font("Segoe UI", 9.5F) };

        AddField(1, "Tên chỉ số *", _txtName);
        AddField(2, "Đơn vị", _txtUnit);
        AddField(3, "Ngưỡng chuẩn", _txtRange);
        AddField(4, "Thứ tự hiển thị", _numOrder);
        AddField(5, "Trạng thái", _chkActive);

        var btnFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            Margin = new Padding(0, 10, 0, 0)
        };
        _btnSave = new Button
        {
            Text = "Lưu chỉ số",
            Width = 110,
            Height = 34,
            BackColor = ThemeColors.PrimaryBlue,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold)
        };
        _btnSave.FlatAppearance.BorderSize = 0;
        _btnSave.Click += async (_, _) => await SaveParameterAsync();

        _btnNew = new Button
        {
            Text = "+ Thêm mới",
            Width = 100,
            Height = 34,
            BackColor = Color.White,
            FlatStyle = FlatStyle.Flat
        };
        _btnNew.Click += (_, _) => ClearEditor();

        _btnDelete = new Button
        {
            Text = "Xóa chỉ số",
            Width = 96,
            Height = 34,
            BackColor = ThemeColors.SoftDangerSurface,
            ForeColor = ThemeColors.Danger,
            FlatStyle = FlatStyle.Flat
        };
        _btnDelete.Click += async (_, _) => await DeleteParameterAsync();

        btnFlow.Controls.AddRange([_btnSave, _btnNew, _btnDelete]);
        editor.Controls.Add(btnFlow, 0, 6);
        editor.SetColumnSpan(btnFlow, 2);

        body.Panel2.Controls.Add(editor);
        root.Controls.Add(body, 0, 2);

        _lblStatus = new Label
        {
            AutoSize = true,
            ForeColor = ThemeColors.MutedText,
            Font = new Font("Segoe UI", 9F),
            Margin = new Padding(0, 8, 0, 0)
        };
        root.Controls.Add(_lblStatus, 0, 3);

        Controls.Add(root);
    }

    private Task LoadServicesAsync() => RunPageAsync(async () =>
    {
        if (_catalogService == null) return;
        try
        {
            var all = await CurrentAsync(Service(_catalogService).GetServicesAsync(ct: ReadToken));
            _services = all.Where(s => s.IsActive).OrderBy(s => s.Name).ToList();
            _cboService.DataSource = _services;
            _cboService.DisplayMember = nameof(AdminServiceRow.Name);
            _cboService.ValueMember = nameof(AdminServiceRow.Id);
            if (_services.Count > 0)
            {
                await LoadParametersCoreAsync();
            }
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
        {
            _lblStatus.Text = $"Lỗi tải danh sách dịch vụ: {ex.Message}";
            _lblStatus.ForeColor = ThemeColors.Danger;
        }
    }, _lblStatus);

    private Task LoadParametersAsync() => RunPageAsync(LoadParametersCoreAsync, _lblStatus);

    private async Task LoadParametersCoreAsync()
    {
        if (_doctorService == null || _cboService.SelectedValue is not int serviceId) return;
        try
        {
            _parameters = (await CurrentAsync(Service(_doctorService).GetLabTestParametersAsync(serviceId, activeOnly: false, cancellationToken: ReadToken))).ToList();
            _grid.DataSource = null;
            _grid.DataSource = _parameters;
            _lblStatus.Text = $"Tìm thấy {_parameters.Count} chỉ số cho dịch vụ đang chọn.";
            _lblStatus.ForeColor = ThemeColors.MutedText;
            if (_parameters.Count == 0)
            {
                ClearEditor();
            }
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
        {
            _lblStatus.Text = $"Lỗi tải chỉ số: {ex.Message}";
            _lblStatus.ForeColor = ThemeColors.Danger;
        }
    }

    private void BindSelectedParameter()
    {
        if (_grid.CurrentRow?.DataBoundItem is not LabTestParameterDto dto)
        {
            return;
        }

        _editingId = dto.Id;
        _txtName.Text = dto.Name;
        _txtUnit.Text = dto.Unit ?? string.Empty;
        _txtRange.Text = dto.ReferenceRange ?? string.Empty;
        _numOrder.Value = Math.Clamp(dto.DisplayOrder, 0, 999);
        _chkActive.Checked = dto.IsActive;
    }

    private void ClearEditor()
    {
        _editingId = null;
        _txtName.Clear();
        _txtUnit.Clear();
        _txtRange.Clear();
        _numOrder.Value = _parameters.Count + 1;
        _chkActive.Checked = true;
        _txtName.Focus();
    }

    private Task SaveParameterAsync() => RunPageAsync(async () =>
    {
        if (_doctorService == null || _cboService.SelectedValue is not int serviceId) return;
        var res = await CurrentAsync(Service(_doctorService).SaveLabTestParameterAsync(
            _actorAccountId,
            new SaveLabTestParameterRequest(
                _editingId,
                serviceId,
                _txtName.Text,
                _txtUnit.Text,
                _txtRange.Text,
                (int)_numOrder.Value,
                _chkActive.Checked)));

        if (!res.IsSuccess)
        {
            MessageBox.Show(res.Error.Message, "Không thể lưu chỉ số", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _lblStatus.Text = "Đã lưu cấu hình chỉ số xét nghiệm.";
        _lblStatus.ForeColor = ThemeColors.Success;
        await LoadParametersCoreAsync();
        ClearEditor();
    }, _lblStatus);

    private Task DeleteParameterAsync() => RunPageAsync(async () =>
    {
        if (_doctorService == null || _editingId is null)
        {
            MessageBox.Show("Vui lòng chọn chỉ số cần xóa.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (MessageBox.Show("Bạn có chắc muốn xóa chỉ số này khỏi danh mục?", "Xác nhận xóa", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
        {
            return;
        }

        var res = await CurrentAsync(Service(_doctorService).DeleteLabTestParameterAsync(_actorAccountId, _editingId.Value));
        if (!res.IsSuccess)
        {
            MessageBox.Show(res.Error.Message, "Không thể xóa chỉ số", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _lblStatus.Text = "Đã xóa chỉ số xét nghiệm.";
        _lblStatus.ForeColor = ThemeColors.Success;
        ClearEditor();
        await LoadParametersCoreAsync();
    }, _lblStatus);
}
