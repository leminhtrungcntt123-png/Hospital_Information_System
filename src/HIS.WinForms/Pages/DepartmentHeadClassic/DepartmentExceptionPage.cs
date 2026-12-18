using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.Domain;
using HIS.WinForms.Pages.AdminClassic;

namespace HIS.WinForms.Pages.DepartmentHeadClassic;

public sealed class DepartmentExceptionPage : UserControl
{
    private readonly IDepartmentHeadService? _service;
    private readonly int _actorId;
    private int _deptId;

    private ClassicPageShell _shell = null!;
    private ComboBox _cmbStatus = null!;
    private TextBox _txtSearch = null!;

    private TextBox _txtDoctor = null!;
    private TextBox _txtDateShift = null!;
    private TextBox _txtTypeStatus = null!;
    private TextBox _txtAffected = null!;
    private ComboBox _cmbReplacement = null!;
    private TextBox _txtReason = null!;

    private IReadOnlyList<DepartmentExceptionItemDto> _items = Array.Empty<DepartmentExceptionItemDto>();
    private bool _isLoading;
    private bool _suppressSelection;
    private readonly SemaphoreSlim _dbGate = new(1, 1);

    public DepartmentExceptionPage(IDepartmentHeadService? service, int actorId)
    {
        _service = service;
        _actorId = actorId;
        BuildLayout();
        Load += async (_, _) => await DepartmentHeadPageHelper.RunExclusiveAsync(this, _dbGate, InitializeAsync, _shell.ConnectionStatusLabel);
    }

    private void BuildLayout()
    {
        Dock = DockStyle.Fill;
        _shell = new ClassicPageShell(
            "Duyệt nghỉ phép & Đổi ca",
            "Xem xét, kiểm tra ảnh hưởng lịch hẹn và phân công bác sĩ thay thế.");
        _shell.SetSectionTitles(body: "Danh sách đề nghị ngoại lệ của khoa");

        var btnApprove = ClassicPageShell.CreateClassicButton("Phê duyệt", 110, ClassicButtonVariant.Success, AppIcons.Act_Approve);
        var btnReject = ClassicPageShell.CreateClassicButton("Từ chối", 105, ClassicButtonVariant.Danger, AppIcons.Act_Reject);
        var btnRefresh = ClassicPageShell.CreateClassicButton("Làm mới", 110, ClassicButtonVariant.Primary, AppIcons.Act_Refresh);

        btnApprove.Click += async (_, _) => await DepartmentHeadPageHelper.RunExclusiveAsync(this, _dbGate, ApproveSelectedAsync, _shell.ConnectionStatusLabel);
        btnReject.Click += async (_, _) => await DepartmentHeadPageHelper.RunExclusiveAsync(this, _dbGate, RejectSelectedAsync, _shell.ConnectionStatusLabel);
        btnRefresh.Click += async (_, _) => await DepartmentHeadPageHelper.RunExclusiveAsync(this, _dbGate, LoadDataAsync, _shell.ConnectionStatusLabel);
        _shell.ToolbarPanel.Controls.AddRange(new Control[] { btnApprove, btnReject, btnRefresh });

        _txtSearch = new TextBox { Width = 230, Margin = new Padding(4), PlaceholderText = "Tìm bác sĩ, lý do..." };
        _txtSearch.TextChanged += (_, _) => BindFiltered();

        _cmbStatus = new ComboBox { Width = 175, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(4) };
        _cmbStatus.Items.AddRange(new object[] { "Tất cả", "Chờ duyệt", "Đã duyệt", "Từ chối" });
        _cmbStatus.SelectedIndex = 0;
        _cmbStatus.SelectedIndexChanged += async (_, _) => await DepartmentHeadPageHelper.RunExclusiveAsync(this, _dbGate, LoadDataAsync, _shell.ConnectionStatusLabel);

        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Từ khóa:"));
        _shell.FilterPanel.Controls.Add(_txtSearch);
        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Trạng thái:"));
        _shell.FilterPanel.Controls.Add(_cmbStatus);

        _txtDoctor = new TextBox { ReadOnly = true };
        _txtDateShift = new TextBox { ReadOnly = true };
        _txtTypeStatus = new TextBox { ReadOnly = true };
        _txtAffected = new TextBox { ReadOnly = true };
        _cmbReplacement = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        _txtReason = new TextBox { ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical, Height = 56 };

        _shell.SetInlineEditor("Chi tiết đề nghị & Bác sĩ thay thế", ClassicPageShell.CreateInlineEditorGrid(
            ("Bác sĩ đề nghị:", _txtDoctor),
            ("Ngày / Ca:", _txtDateShift),
            ("Loại / Trạng thái:", _txtTypeStatus),
            ("Lịch hẹn ảnh hưởng:", _txtAffected),
            ("Bác sĩ thay thế:", _cmbReplacement),
            ("Lý do:", _txtReason)));

        _shell.Grid.SelectionChanged += async (_, _) =>
        {
            if (_suppressSelection) return;
            await DepartmentHeadPageHelper.RunExclusiveAsync(this, _dbGate, ShowSelectedPreviewAsync, _shell.ConnectionStatusLabel);
        };
        Controls.Add(_shell);
    }

    private async Task InitializeAsync()
    {
        if (_service == null || _actorId <= 0)
        {
            _shell.ConnectionStatusLabel.Text = "[Chưa kết nối BLL: IDepartmentHeadService]";
            return;
        }

        _deptId = await DepartmentHeadPageHelper.ResolveDepartmentIdAsync(_service, _actorId);
        if (_deptId <= 0)
        {
            _shell.ConnectionStatusLabel.Text = "Tài khoản chưa được gán khoa phụ trách.";
            return;
        }

        await LoadDataAsync();
    }

    private async Task LoadDataAsync()
    {
        if (_service == null || _deptId <= 0 || _isLoading || IsDisposed || Disposing) return;
        _isLoading = true;
        try
        {
            ScheduleExceptionStatus? filter = _cmbStatus.SelectedIndex switch
            {
                1 => ScheduleExceptionStatus.Pending,
                2 => ScheduleExceptionStatus.Approved,
                3 => ScheduleExceptionStatus.Rejected,
                _ => null
            };

            _items = await _service.GetExceptionsAsync(_deptId, filter);
            if (IsDisposed || Disposing) return;

            _shell.ConnectionStatusLabel.Text = "Đã kết nối BLL (IDepartmentHeadService)";
            _shell.BindWithoutSelection(BindFiltered, ClearEditor);
        }
        catch (Exception ex)
        {
            if (!IsDisposed && !Disposing) _shell.ConnectionStatusLabel.Text = $"Lỗi: {ex.Message}";
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void BindFiltered()
    {
        string q = _txtSearch.Text.Trim();
        var filtered = string.IsNullOrEmpty(q)
            ? _items
            : _items.Where(x =>
                x.DoctorName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                x.Reason.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();

        _suppressSelection = true;
        try
        {
            _shell.Grid.DataSource = filtered.Select(x => new
            {
                x.Id,
                BacSi = x.DoctorName,
                Ngay = x.Date.ToString("dd/MM/yyyy"),
                Ca = x.Shift.HasValue ? DepartmentHeadPageHelper.FormatShift(x.Shift.Value) : "Cả ngày",
                Loai = DepartmentHeadPageHelper.FormatExceptionType(x.Type),
                TrangThai = DepartmentHeadPageHelper.FormatExceptionStatus(x.Status),
                ThayThe = x.ReplacementDoctorName ?? "-",
                LyDo = x.Reason,
                NgayTao = x.CreatedAt.ToString("dd/MM/yyyy HH:mm")
            }).ToList();

            if (_shell.Grid.Columns["Id"] != null) _shell.Grid.Columns["Id"]!.Visible = false;
            _shell.RecordCountLabel.Text = $"Tổng số: {filtered.Count} đề nghị";
        }
        finally
        {
            _suppressSelection = false;
        }
    }

    private async Task ShowSelectedPreviewAsync()
    {
        if (_service == null || _deptId <= 0 || !DepartmentHeadPageHelper.TryGetSelectedRowId(_shell.Grid, "Id", out int id)) return;
        var item = _items.FirstOrDefault(x => x.Id == id);
        if (item == null) return;

        _txtDoctor.Text = item.DoctorName;
        _txtDateShift.Text = $"{item.Date:dd/MM/yyyy} - {(item.Shift.HasValue ? DepartmentHeadPageHelper.FormatShift(item.Shift.Value) : "Cả ngày")}";
        _txtTypeStatus.Text = $"{DepartmentHeadPageHelper.FormatExceptionType(item.Type)} | {DepartmentHeadPageHelper.FormatExceptionStatus(item.Status)}";
        _txtReason.Text = item.Reason;

        _cmbReplacement.Items.Clear();
        _cmbReplacement.Items.Add(new OptionItem(null, "-- Không chỉ định thay thế --"));

        var preview = await _service.GetExceptionApprovalPreviewAsync(id, _deptId);
        if (IsDisposed || Disposing) return;

        if (preview.IsSuccess && preview.Value != null)
        {
            _txtAffected.Text = $"{preview.Value.AffectedAppointmentsCount} lịch hẹn";
            foreach (var opt in preview.Value.AvailableReplacements)
                _cmbReplacement.Items.Add(new OptionItem(opt.Id, opt.Name));
        }
        else
        {
            _txtAffected.Text = $"{item.AffectedAppointmentsCount} lịch hẹn";
        }

        int targetIdx = 0;
        if (item.ReplacementDoctorId.HasValue)
        {
            for (int i = 1; i < _cmbReplacement.Items.Count; i++)
            {
                if (_cmbReplacement.Items[i] is OptionItem o && o.Id == item.ReplacementDoctorId)
                {
                    targetIdx = i;
                    break;
                }
            }
        }
        _cmbReplacement.SelectedIndex = targetIdx;
    }

    private void ClearEditor()
    {
        _txtDoctor.Clear();
        _txtDateShift.Clear();
        _txtTypeStatus.Clear();
        _txtAffected.Clear();
        _cmbReplacement.Items.Clear();
        _txtReason.Clear();
    }

    private async Task ApproveSelectedAsync()
    {
        if (_service == null || _deptId <= 0) return;
        if (!DepartmentHeadPageHelper.TryGetSelectedRowId(_shell.Grid, "Id", out int id))
        {
            MessageBox.Show(this, "Vui lòng chọn đề nghị cần phê duyệt.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        int? replacementId = (_cmbReplacement.SelectedItem as OptionItem)?.Id;
        var res = await _service.ApproveExceptionAsync(new ApproveExceptionRequest(id, _actorId, _deptId, replacementId));
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        await LoadDataAsync();
    }

    private async Task RejectSelectedAsync()
    {
        if (_service == null || _deptId <= 0) return;
        if (!DepartmentHeadPageHelper.TryGetSelectedRowId(_shell.Grid, "Id", out int id))
        {
            MessageBox.Show(this, "Vui lòng chọn đề nghị cần từ chối.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        string? reason = PromptRejectReason();
        if (reason == null) return;

        var res = await _service.RejectExceptionAsync(new RejectExceptionRequest(id, _actorId, reason, _deptId));
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        await LoadDataAsync();
    }

    private string? PromptRejectReason()
    {
        using var dlg = new Form
        {
            Text = "Lý do từ chối đề nghị",
            ClientSize = new Size(380, 145),
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            BackColor = ThemeColors.ContentBackground,
            Font = UiHelper.BodyFont
        };
        var txt = new TextBox { Left = 16, Top = 36, Width = 348, PlaceholderText = "Nhập lý do từ chối (tùy chọn)" };
        var btnOk = new Button { Text = "Xác nhận", Left = 180, Top = 90, DialogResult = DialogResult.OK };
        var btnCancel = new Button { Text = "Hủy", Left = 276, Top = 90, DialogResult = DialogResult.Cancel };
        UiHelper.ApplyButtonStyle(btnOk, ClassicButtonVariant.Danger, height: 32, minWidth: 88);
        UiHelper.ApplyButtonStyle(btnCancel, ClassicButtonVariant.Default, height: 32, minWidth: 88);
        dlg.Controls.AddRange(new Control[]
        {
            new Label { Text = "Lý do từ chối:", Left = 16, Top = 12, AutoSize = true },
            txt, btnOk, btnCancel
        });
        dlg.AcceptButton = btnOk;
        dlg.CancelButton = btnCancel;
        return dlg.ShowDialog(this) == DialogResult.OK ? txt.Text.Trim() : null;
    }

    private sealed record OptionItem(int? Id, string Name)
    {
        public override string ToString() => Name;
    }
}
