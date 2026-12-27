using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.Domain;
using HIS.WinForms.Pages.AdminClassic;

namespace HIS.WinForms.Pages.DepartmentHeadClassic;

public sealed class DepartmentSchedulePage : UserControl
{
    private readonly IDepartmentHeadService? _service;
    private readonly int _actorId;
    private int _deptId;

    private ClassicPageShell _shell = null!;
    private ComboBox _cmbFilterPeriod = null!;
    private DateTimePicker _dtpFrom = null!;
    private DateTimePicker _dtpTo = null!;
    private TextBox _txtSearch = null!;

    private ComboBox _cmbDoctor = null!;
    private ComboBox _cmbRoom = null!;
    private DateTimePicker _dtpWorkDate = null!;
    private ComboBox _cmbShift = null!;
    private DateTimePicker _dtpStart = null!;
    private DateTimePicker _dtpEnd = null!;
    private NumericUpDown _numSlotMinutes = null!;
    private ComboBox _cmbStatus = null!;
    private TextBox _txtNote = null!;

    private IReadOnlyList<DepartmentScheduleItemDto> _items = Array.Empty<DepartmentScheduleItemDto>();
    private IReadOnlyList<DoctorListItemDto> _doctors = Array.Empty<DoctorListItemDto>();
    private IReadOnlyList<ClinicRoomDto> _rooms = Array.Empty<ClinicRoomDto>();
    private IReadOnlyList<SchedulingPeriodDto> _periods = Array.Empty<SchedulingPeriodDto>();
    private int? _editingScheduleId;
    private bool _isLoading;
    private bool _suppressEvents;
    private readonly SemaphoreSlim _dbGate = new(1, 1);

    public DepartmentSchedulePage(IDepartmentHeadService? service, int actorId)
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
            "Lịch khám mẫu & Phân công",
            "Thiết lập lịch khám của bác sĩ theo ngày, ca, phòng khám và thời lượng slot.");
        _shell.SetSectionTitles(body: "Danh sách lịch khám trong khoa");

        var btnNew = ClassicPageShell.CreateClassicButton("Thêm mới", 110, ClassicButtonVariant.Primary, AppIcons.Act_Add);
        var btnSave = ClassicPageShell.CreateClassicButton("Lưu lịch", 105, ClassicButtonVariant.Success, AppIcons.Act_Approve);
        var btnDelete = ClassicPageShell.CreateClassicButton("Hủy lịch", 105, ClassicButtonVariant.Danger, AppIcons.Act_Delete);
        var btnRefresh = ClassicPageShell.CreateClassicButton("Làm mới", 110, ClassicButtonVariant.Default, AppIcons.Act_Refresh);

        btnNew.Click += (_, _) => ClearEditor();
        btnSave.Click += async (_, _) => await DepartmentHeadPageHelper.RunExclusiveAsync(this, _dbGate, SaveScheduleAsync, _shell.ConnectionStatusLabel);
        btnDelete.Click += async (_, _) => await DepartmentHeadPageHelper.RunExclusiveAsync(this, _dbGate, DeleteSelectedAsync, _shell.ConnectionStatusLabel);
        btnRefresh.Click += async (_, _) => await DepartmentHeadPageHelper.RunExclusiveAsync(this, _dbGate, LoadSchedulesAsync, _shell.ConnectionStatusLabel);
        _shell.ToolbarPanel.Controls.AddRange(new Control[] { btnNew, btnSave, btnDelete, btnRefresh });

        _cmbFilterPeriod = new ComboBox { Width = 190, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(4) };
        _cmbFilterPeriod.SelectedIndexChanged += async (_, _) =>
        {
            if (_suppressEvents) return;
            await DepartmentHeadPageHelper.RunExclusiveAsync(this, _dbGate, LoadSchedulesAsync, _shell.ConnectionStatusLabel);
        };

        _dtpFrom = new DateTimePicker { Format = DateTimePickerFormat.Short, Width = 120, Value = DateTime.Today.AddDays(-7), Margin = new Padding(4) };
        _dtpTo = new DateTimePicker { Format = DateTimePickerFormat.Short, Width = 120, Value = DateTime.Today.AddDays(30), Margin = new Padding(4) };
        var btnFilterDate = ClassicPageShell.CreateClassicButton("Lọc", 75, ClassicButtonVariant.Primary, AppIcons.Act_Filter);
        btnFilterDate.Click += async (_, _) => await DepartmentHeadPageHelper.RunExclusiveAsync(this, _dbGate, LoadSchedulesAsync, _shell.ConnectionStatusLabel);

        _txtSearch = new TextBox { Width = 190, Margin = new Padding(4), PlaceholderText = "Tìm bác sĩ, phòng..." };
        _txtSearch.TextChanged += (_, _) => BindFiltered();

        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Kỳ lịch:"));
        _shell.FilterPanel.Controls.Add(_cmbFilterPeriod);
        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Từ:"));
        _shell.FilterPanel.Controls.Add(_dtpFrom);
        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Đến:"));
        _shell.FilterPanel.Controls.Add(_dtpTo);
        _shell.FilterPanel.Controls.Add(btnFilterDate);
        _shell.FilterPanel.Controls.Add(ClassicPageShell.CreateFilterLabel("Từ khóa:"));
        _shell.FilterPanel.Controls.Add(_txtSearch);

        _cmbDoctor = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        _cmbRoom = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        _dtpWorkDate = new DateTimePicker { Format = DateTimePickerFormat.Short, Value = DateTime.Today };
        _cmbShift = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        _cmbShift.Items.AddRange(new object[]
        {
            new ComboItem<ExamShift>(ExamShift.Morning, "Ca sáng"),
            new ComboItem<ExamShift>(ExamShift.Afternoon, "Ca chiều")
        });
        _cmbShift.SelectedIndex = 0;
        _cmbShift.SelectedIndexChanged += (_, _) => ApplyDefaultShiftHours();

        _dtpStart = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "HH:mm", ShowUpDown = true };
        _dtpEnd = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "HH:mm", ShowUpDown = true };
        ApplyDefaultShiftHours();

        _numSlotMinutes = new NumericUpDown { Minimum = 5, Maximum = 120, Increment = 5, Value = 15 };
        _cmbStatus = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        _cmbStatus.Items.AddRange(new object[]
        {
            new ComboItem<DoctorScheduleStatus>(DoctorScheduleStatus.Approved, "Đã duyệt"),
            new ComboItem<DoctorScheduleStatus>(DoctorScheduleStatus.Bidding, "Chờ duyệt"),
            new ComboItem<DoctorScheduleStatus>(DoctorScheduleStatus.Rejected, "Từ chối"),
            new ComboItem<DoctorScheduleStatus>(DoctorScheduleStatus.Reallocated, "Đã điều chuyển"),
            new ComboItem<DoctorScheduleStatus>(DoctorScheduleStatus.Cancelled, "Đã hủy")
        });
        _cmbStatus.SelectedIndex = 0;
        _txtNote = new TextBox { Multiline = true, Height = 76, WordWrap = true, ScrollBars = ScrollBars.Vertical };

        _shell.SetInlineEditor("Thông tin lịch khám", ClassicPageShell.CreateInlineEditorGrid(
            ("Bác sĩ:", _cmbDoctor),
            ("Phòng khám:", _cmbRoom),
            ("Ngày làm việc:", _dtpWorkDate),
            ("Ca khám:", _cmbShift),
            ("Giờ bắt đầu:", _dtpStart),
            ("Giờ kết thúc:", _dtpEnd),
            ("Thời lượng slot (phút):", _numSlotMinutes),
            ("Trạng thái:", _cmbStatus),
            ("Ghi chú:", _txtNote)));

        _shell.Grid.SelectionChanged += (_, _) => PopulateEditor();
        Controls.Add(_shell);
    }

    private void ApplyDefaultShiftHours()
    {
        if (_editingScheduleId.HasValue) return;
        var shift = (_cmbShift.SelectedItem as ComboItem<ExamShift>)?.Value ?? ExamShift.Morning;
        _dtpStart.Value = DateTime.Today.Add(shift == ExamShift.Morning ? new TimeSpan(7, 30, 0) : new TimeSpan(13, 30, 0));
        _dtpEnd.Value = DateTime.Today.Add(shift == ExamShift.Morning ? new TimeSpan(11, 30, 0) : new TimeSpan(17, 0, 0));
    }

    private async Task InitializeAsync()
    {
        if (_service == null || _actorId <= 0)
        {
            _shell.ConnectionStatusLabel.Text = "[Chưa kết nối BLL: IDepartmentHeadService]";
            return;
        }

        try
        {
            _deptId = await DepartmentHeadPageHelper.ResolveDepartmentIdAsync(_service, _actorId);
            if (_deptId <= 0)
            {
                _shell.ConnectionStatusLabel.Text = "Tài khoản chưa được gán khoa phụ trách.";
                return;
            }

            _doctors = await _service.GetDoctorsInDepartmentAsync(_deptId);
            _rooms = await _service.GetRoomsInDepartmentAsync(_deptId);
            _periods = await _service.GetSchedulingPeriodsAsync(_deptId);

            _cmbDoctor.Items.Clear();
            foreach (var d in _doctors) _cmbDoctor.Items.Add(new ComboItem<int>(d.Id, d.FullName));
            if (_cmbDoctor.Items.Count > 0) _cmbDoctor.SelectedIndex = 0;

            _cmbRoom.Items.Clear();
            _cmbRoom.Items.Add(new ComboItem<int?>(null, "-- Chưa gán phòng --"));
            foreach (var r in _rooms) _cmbRoom.Items.Add(new ComboItem<int?>(r.Id, $"{r.RoomNumber} - {r.RoomName}"));
            _cmbRoom.SelectedIndex = 0;

            _suppressEvents = true;
            try
            {
                _cmbFilterPeriod.Items.Clear();
                _cmbFilterPeriod.Items.Add(new ComboItem<int?>(null, "Tất cả kỳ lịch"));
                foreach (var p in _periods) _cmbFilterPeriod.Items.Add(new ComboItem<int?>(p.Id, p.Name));
                _cmbFilterPeriod.SelectedIndex = 0;
            }
            finally
            {
                _suppressEvents = false;
            }

            await LoadSchedulesAsync();
        }
        catch (Exception ex)
        {
            if (!IsDisposed && !Disposing)
                _shell.ConnectionStatusLabel.Text = $"Lỗi khởi tạo: {ex.Message}";
        }
    }

    private async Task LoadSchedulesAsync()
    {
        if (_service == null || _deptId <= 0 || _isLoading || IsDisposed || Disposing) return;
        _isLoading = true;
        try
        {
            int? periodId = (_cmbFilterPeriod.SelectedItem as ComboItem<int?>)?.Value;
            DateOnly? from = periodId.HasValue ? null : DateOnly.FromDateTime(_dtpFrom.Value.Date);
            DateOnly? to = periodId.HasValue ? null : DateOnly.FromDateTime(_dtpTo.Value.Date);
            _items = await _service.GetSchedulesAsync(_deptId, periodId, from, to);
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
                (x.RoomNumber ?? "").Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();

        _shell.Grid.DataSource = filtered.Select(x => new
        {
            x.Id,
            Ngay = x.WorkDate.ToString("dd/MM/yyyy"),
            Ca = DepartmentHeadPageHelper.FormatShift(x.Shift),
            BacSi = x.DoctorName,
            Phong = x.RoomNumber ?? "-",
            Gio = $"{x.StartTime:HH:mm} - {x.EndTime:HH:mm}",
            SlotPhut = x.SlotDurationMinutes,
            TrangThai = DepartmentHeadPageHelper.FormatScheduleStatus(x.Status),
            DaDat = x.BookedAppointmentsCount,
            DaTiepNhan = x.ReceivedPatientsCount,
            GhiChu = x.DoctorNote ?? ""
        }).ToList();

        if (_shell.Grid.Columns["Id"] != null) _shell.Grid.Columns["Id"]!.Visible = false;
        _shell.RecordCountLabel.Text = $"Tổng số: {filtered.Count} lịch khám";
    }

    private void PopulateEditor()
    {
        if (!DepartmentHeadPageHelper.TryGetSelectedRowId(_shell.Grid, "Id", out int id)) return;
        var row = _items.FirstOrDefault(x => x.Id == id);
        if (row == null) return;

        _editingScheduleId = row.Id;
        SelectComboValue(_cmbDoctor, row.DoctorId);
        SelectComboValue(_cmbRoom, row.RoomId);
        _dtpWorkDate.Value = row.WorkDate.ToDateTime(TimeOnly.MinValue);
        SelectComboValue(_cmbShift, row.Shift);
        _dtpStart.Value = DateTime.Today.Add(row.StartTime.ToTimeSpan());
        _dtpEnd.Value = DateTime.Today.Add(row.EndTime.ToTimeSpan());
        _numSlotMinutes.Value = Math.Clamp(row.SlotDurationMinutes, (int)_numSlotMinutes.Minimum, (int)_numSlotMinutes.Maximum);
        SelectComboValue(_cmbStatus, row.Status);
        _txtNote.Text = row.DoctorNote ?? "";
    }

    private void ClearEditor()
    {
        _editingScheduleId = null;
        if (_cmbDoctor.Items.Count > 0) _cmbDoctor.SelectedIndex = 0;
        if (_cmbRoom.Items.Count > 0) _cmbRoom.SelectedIndex = 0;
        _dtpWorkDate.Value = DateTime.Today;
        _cmbShift.SelectedIndex = 0;
        ApplyDefaultShiftHours();
        _numSlotMinutes.Value = 15;
        _cmbStatus.SelectedIndex = 0;
        _txtNote.Clear();
    }

    private async Task SaveScheduleAsync()
    {
        if (_service == null || _deptId <= 0) return;
        if (_cmbDoctor.SelectedItem is not ComboItem<int> doc)
        {
            MessageBox.Show(this, "Vui lòng chọn bác sĩ.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        int? periodId = (_cmbFilterPeriod.SelectedItem as ComboItem<int?>)?.Value;
        int? roomId = (_cmbRoom.SelectedItem as ComboItem<int?>)?.Value;
        var shift = (_cmbShift.SelectedItem as ComboItem<ExamShift>)?.Value ?? ExamShift.Morning;
        var status = (_cmbStatus.SelectedItem as ComboItem<DoctorScheduleStatus>)?.Value ?? DoctorScheduleStatus.Approved;

        var req = new UpsertDoctorScheduleRequest(
            _editingScheduleId,
            periodId,
            doc.Value,
            _deptId,
            roomId,
            DateOnly.FromDateTime(_dtpWorkDate.Value.Date),
            shift,
            TimeOnly.FromDateTime(_dtpStart.Value),
            TimeOnly.FromDateTime(_dtpEnd.Value),
            (int)_numSlotMinutes.Value,
            status,
            string.IsNullOrWhiteSpace(_txtNote.Text) ? null : _txtNote.Text.Trim(),
            _actorId);

        var res = await _service.UpsertDoctorScheduleAsync(req);
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        await LoadSchedulesAsync();
    }

    private async Task DeleteSelectedAsync()
    {
        if (_service == null || _deptId <= 0) return;
        if (!DepartmentHeadPageHelper.TryGetSelectedRowId(_shell.Grid, "Id", out int id))
        {
            MessageBox.Show(this, "Vui lòng chọn lịch khám cần hủy.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var impact = await _service.GetScheduleCancelImpactAsync(id);
        if (!impact.CanCancel)
        {
            MessageBox.Show(this, impact.Message ?? "Không thể hủy lịch đang có bệnh nhân khám.", "Cảnh báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        string msg = impact.AffectedAppointmentsCount > 0
            ? $"Lịch này có {impact.AffectedAppointmentsCount} lịch hẹn bị ảnh hưởng. Bạn có chắc chắn muốn hủy?"
            : "Bạn có chắc chắn muốn hủy lịch khám này?";
        if (MessageBox.Show(this, msg, "Xác nhận hủy lịch", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;

        var res = await _service.DeleteDoctorScheduleAsync(id, _deptId, _actorId);
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        await LoadSchedulesAsync();
    }

    private static void SelectComboValue<T>(ComboBox cmb, T value)
    {
        for (int i = 0; i < cmb.Items.Count; i++)
        {
            if (cmb.Items[i] is ComboItem<T> item && EqualityComparer<T>.Default.Equals(item.Value, value))
            {
                cmb.SelectedIndex = i;
                return;
            }
        }
    }

    private sealed record ComboItem<T>(T Value, string Text)
    {
        public override string ToString() => Text;
    }
}
