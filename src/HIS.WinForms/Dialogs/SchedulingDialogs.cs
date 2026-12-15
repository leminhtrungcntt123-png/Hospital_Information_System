using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.Domain;
using HIS.WinForms.Controls;

namespace HIS.WinForms.Dialogs;

internal sealed class CreatePeriodDialog : Form
{
    private readonly TextBox _txtName;
    private readonly DateTimePicker _dtpStart;
    private readonly DateTimePicker _dtpEnd;
    private readonly DateTimePicker _dtpBidOpen;
    private readonly DateTimePicker _dtpBidClose;

    public string PeriodName => _txtName.Text.Trim();
    public DateOnly StartDate => DateOnly.FromDateTime(_dtpStart.Value);
    public DateOnly EndDate => DateOnly.FromDateTime(_dtpEnd.Value);
    public DateTime BiddingOpensAt => _dtpBidOpen.Value;
    public DateTime BiddingClosesAt => _dtpBidClose.Value;

    public CreatePeriodDialog(string? defaultDeptName = null)
    {
        Text = "Tạo kỳ lập lịch trực mới";
        Size = new Size(460, 390);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Theme.Surface;
        Font = new Font("Segoe UI", 9.5F);

        int y = 18;
        Controls.Add(new Label { Text = "Tên kỳ lập lịch *", Location = new Point(22, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        _txtName = new TextBox
        {
            Location = new Point(22, y + 22),
            Size = new Size(400, 27),
            Text = $"Lịch trực {(string.IsNullOrWhiteSpace(defaultDeptName) ? "Toàn viện" : defaultDeptName)} {DateTime.Today:MM/yyyy}"
        };
        Controls.Add(_txtName);
        y += 60;

        Controls.Add(new Label { Text = "Từ ngày *", Location = new Point(22, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        Controls.Add(new Label { Text = "Đến ngày *", Location = new Point(230, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        _dtpStart = new DateTimePicker { Location = new Point(22, y + 22), Size = new Size(190, 27), Format = DateTimePickerFormat.Short, Value = DateTime.Today.AddDays(1) };
        _dtpEnd = new DateTimePicker { Location = new Point(230, y + 22), Size = new Size(192, 27), Format = DateTimePickerFormat.Short, Value = DateTime.Today.AddDays(14) };
        Controls.Add(_dtpStart);
        Controls.Add(_dtpEnd);
        y += 60;

        Controls.Add(new Label { Text = "Mở đăng ký ca từ", Location = new Point(22, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        Controls.Add(new Label { Text = "Đóng đăng ký ca lúc", Location = new Point(230, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        _dtpBidOpen = new DateTimePicker { Location = new Point(22, y + 22), Size = new Size(190, 27), Format = DateTimePickerFormat.Custom, CustomFormat = "dd/MM/yy HH:mm", Value = DateTime.Now };
        _dtpBidClose = new DateTimePicker { Location = new Point(230, y + 22), Size = new Size(192, 27), Format = DateTimePickerFormat.Custom, CustomFormat = "dd/MM/yy HH:mm", Value = DateTime.Now.AddDays(7) };
        Controls.Add(_dtpBidOpen);
        Controls.Add(_dtpBidClose);

        var footer = new Panel { Dock = DockStyle.Bottom, Height = 54, BackColor = Theme.Canvas };
        var btnSave = UiHelpers.CreateButton("Tạo kỳ", Theme.Blue, Color.White, 96, 32);
        btnSave.Location = new Point(226, 11);
        btnSave.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(PeriodName) || EndDate < StartDate)
            {
                MessageBox.Show(this, "Vui lòng nhập tên kỳ và chọn khoảng ngày hợp lệ.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            DialogResult = DialogResult.OK;
        };
        var btnCancel = UiHelpers.CreateButton("Hủy", Theme.Surface, Theme.Navy, 90, 32);
        btnCancel.Location = new Point(330, 11);
        btnCancel.Click += (_, _) => DialogResult = DialogResult.Cancel;
        footer.Controls.AddRange([btnSave, btnCancel]);
        Controls.Add(footer);
        AcceptButton = btnSave;
        CancelButton = btnCancel;
    }
}

internal sealed class UpsertScheduleDialog : Form
{
    private readonly ComboBox _cboDoctor;
    private readonly ComboBox _cboRoom;
    private readonly DateTimePicker _dtpDate;
    private readonly ComboBox _cboShift;
    private readonly NumericUpDown _numSlotMinutes;
    private readonly ComboBox _cboStatus;

    public int DoctorId => _cboDoctor.SelectedItem is DoctorListItemDto d ? d.Id : 0;
    public int? RoomId => _cboRoom.SelectedItem is ClinicRoomDto r && r.Id > 0 ? r.Id : null;
    public DateOnly WorkDate => DateOnly.FromDateTime(_dtpDate.Value);
    public ExamShift Shift => _cboShift.SelectedIndex == 0 ? ExamShift.Morning : ExamShift.Afternoon;
    public int SlotMinutes => (int)_numSlotMinutes.Value;
    public DoctorScheduleStatus ScheduleStatus => (DoctorScheduleStatus)(_cboStatus.SelectedItem ?? DoctorScheduleStatus.Approved);

    public UpsertScheduleDialog(
        IReadOnlyList<DoctorListItemDto> doctors,
        IReadOnlyList<ClinicRoomDto> rooms,
        DepartmentScheduleItemDto? existing = null)
    {
        Text = existing == null ? "Thêm lịch khám mẫu" : $"Sửa lịch #{existing.Id}";
        Size = new Size(460, 400);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Theme.Surface;
        Font = new Font("Segoe UI", 9.5F);

        int y = 18;
        Controls.Add(new Label { Text = "Bác sĩ *", Location = new Point(22, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        _cboDoctor = new ComboBox { Location = new Point(22, y + 22), Size = new Size(400, 28), DropDownStyle = ComboBoxStyle.DropDownList, DisplayMember = "FullName", ValueMember = "Id", DataSource = doctors.ToList() };
        if (existing != null)
        {
            var m = doctors.FirstOrDefault(d => d.Id == existing.DoctorId);
            if (m != null) _cboDoctor.SelectedItem = m;
        }
        Controls.Add(_cboDoctor);
        y += 58;

        Controls.Add(new Label { Text = "Phòng khám", Location = new Point(22, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        var roomList = new List<ClinicRoomDto> { new(0, 0, "-- Chưa gán phòng --", "") };
        roomList.AddRange(rooms);
        _cboRoom = new ComboBox { Location = new Point(22, y + 22), Size = new Size(400, 28), DropDownStyle = ComboBoxStyle.DropDownList, DisplayMember = "RoomNumber", ValueMember = "Id", DataSource = roomList };
        if (existing?.RoomId is int rid)
        {
            var rm = roomList.FirstOrDefault(r => r.Id == rid);
            if (rm != null) _cboRoom.SelectedItem = rm;
        }
        Controls.Add(_cboRoom);
        y += 58;

        Controls.Add(new Label { Text = "Ngày làm việc *", Location = new Point(22, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        Controls.Add(new Label { Text = "Ca khám *", Location = new Point(230, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        _dtpDate = new DateTimePicker { Location = new Point(22, y + 22), Size = new Size(192, 27), Format = DateTimePickerFormat.Short, Value = existing?.WorkDate.ToDateTime(TimeOnly.MinValue) ?? DateTime.Today.AddDays(1) };
        _cboShift = new ComboBox { Location = new Point(230, y + 22), Size = new Size(192, 28), DropDownStyle = ComboBoxStyle.DropDownList };
        _cboShift.Items.AddRange(["Ca Sáng (07:30 - 11:30)", "Ca Chiều (13:30 - 17:00)"]);
        _cboShift.SelectedIndex = existing?.Shift == ExamShift.Afternoon ? 1 : 0;
        Controls.Add(_dtpDate);
        Controls.Add(_cboShift);
        y += 58;

        Controls.Add(new Label { Text = "Phút / Slot", Location = new Point(22, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        Controls.Add(new Label { Text = "Trạng thái", Location = new Point(230, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        _numSlotMinutes = new NumericUpDown { Location = new Point(22, y + 22), Size = new Size(192, 27), Minimum = 5, Maximum = 120, Value = existing?.SlotDurationMinutes ?? 15 };
        _cboStatus = new ComboBox { Location = new Point(230, y + 22), Size = new Size(192, 28), DropDownStyle = ComboBoxStyle.DropDownList };
        _cboStatus.Items.AddRange([DoctorScheduleStatus.Approved, DoctorScheduleStatus.Bidding]);
        _cboStatus.SelectedItem = existing?.Status ?? DoctorScheduleStatus.Approved;
        Controls.Add(_numSlotMinutes);
        Controls.Add(_cboStatus);

        var footer = new Panel { Dock = DockStyle.Bottom, Height = 54, BackColor = Theme.Canvas };
        var btnSave = UiHelpers.CreateButton("Lưu lịch", Theme.Blue, Color.White, 96, 32);
        btnSave.Location = new Point(226, 11);
        btnSave.Click += (_, _) =>
        {
            if (DoctorId <= 0)
            {
                MessageBox.Show(this, "Vui lòng chọn bác sĩ.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            DialogResult = DialogResult.OK;
        };
        var btnCancel = UiHelpers.CreateButton("Hủy", Theme.Surface, Theme.Navy, 90, 32);
        btnCancel.Location = new Point(330, 11);
        btnCancel.Click += (_, _) => DialogResult = DialogResult.Cancel;
        footer.Controls.AddRange([btnSave, btnCancel]);
        Controls.Add(footer);
        AcceptButton = btnSave;
        CancelButton = btnCancel;
    }
}

internal sealed class CreateExceptionRequestDialog : Form
{
    private readonly DateTimePicker _dtpDate;
    private readonly ComboBox _cboShift;
    private readonly ComboBox _cboType;
    private readonly ComboBox _cboReplacement;
    private readonly TextBox _txtReason;

    public DateOnly Date => DateOnly.FromDateTime(_dtpDate.Value);
    public ExamShift? Shift => _cboShift.SelectedIndex switch { 0 => ExamShift.Morning, 1 => ExamShift.Afternoon, _ => null };
    public ScheduleExceptionType ExceptionType => _cboType.SelectedIndex == 0 ? ScheduleExceptionType.Leave : ScheduleExceptionType.ShiftSwap;
    public int? ReplacementDoctorId => _cboReplacement.SelectedItem is DoctorListItemDto d && d.Id > 0 ? d.Id : null;
    public string Reason => _txtReason.Text.Trim();

    public CreateExceptionRequestDialog(IReadOnlyList<DoctorListItemDto> colleagues)
    {
        Text = "Gửi đơn xin nghỉ phép / đổi ca trực";
        Size = new Size(470, 390);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Theme.Surface;
        Font = new Font("Segoe UI", 9.5F);

        int y = 18;
        Controls.Add(new Label { Text = "Ngày *", Location = new Point(22, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        Controls.Add(new Label { Text = "Ca *", Location = new Point(230, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        _dtpDate = new DateTimePicker { Location = new Point(22, y + 22), Size = new Size(192, 27), Format = DateTimePickerFormat.Short, Value = DateTime.Today.AddDays(1) };
        _cboShift = new ComboBox { Location = new Point(230, y + 22), Size = new Size(200, 28), DropDownStyle = ComboBoxStyle.DropDownList };
        _cboShift.Items.AddRange(["Ca Sáng", "Ca Chiều", "Cả ngày"]);
        _cboShift.SelectedIndex = 0;
        Controls.Add(_dtpDate);
        Controls.Add(_cboShift);
        y += 58;

        Controls.Add(new Label { Text = "Loại yêu cầu *", Location = new Point(22, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        _cboType = new ComboBox { Location = new Point(22, y + 22), Size = new Size(408, 28), DropDownStyle = ComboBoxStyle.DropDownList };
        _cboType.Items.AddRange(["Xin nghỉ phép / Báo vắng (Leave)", "Đề nghị đổi ca trực (ShiftSwap)"]);
        _cboType.SelectedIndex = 0;
        Controls.Add(_cboType);
        y += 58;

        Controls.Add(new Label { Text = "Gợi ý bác sĩ thay thế cùng khoa (tùy chọn)", Location = new Point(22, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        var list = new List<DoctorListItemDto> { new(0, "-- Hệ thống tự điều phối --", "", "", "") };
        list.AddRange(colleagues);
        _cboReplacement = new ComboBox { Location = new Point(22, y + 22), Size = new Size(408, 28), DropDownStyle = ComboBoxStyle.DropDownList, DisplayMember = "FullName", ValueMember = "Id", DataSource = list };
        Controls.Add(_cboReplacement);
        y += 58;

        Controls.Add(new Label { Text = "Lý do chi tiết *", Location = new Point(22, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        _txtReason = new TextBox { Location = new Point(22, y + 22), Size = new Size(408, 56), Multiline = true };
        Controls.Add(_txtReason);

        var footer = new Panel { Dock = DockStyle.Bottom, Height = 54, BackColor = Theme.Canvas };
        var btnSave = UiHelpers.CreateButton("Gửi đơn", Theme.Amber, Color.White, 100, 32);
        btnSave.Location = new Point(232, 11);
        btnSave.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(Reason))
            {
                MessageBox.Show(this, "Vui lòng nhập lý do.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            DialogResult = DialogResult.OK;
        };
        var btnCancel = UiHelpers.CreateButton("Hủy", Theme.Surface, Theme.Navy, 90, 32);
        btnCancel.Location = new Point(340, 11);
        btnCancel.Click += (_, _) => DialogResult = DialogResult.Cancel;
        footer.Controls.AddRange([btnSave, btnCancel]);
        Controls.Add(footer);
        AcceptButton = btnSave;
        CancelButton = btnCancel;
    }
}

internal sealed class AssignDutyShiftDialog : Form
{
    private readonly ComboBox _cboStaff;
    private readonly DateTimePicker _dtpStart;
    private readonly DateTimePicker _dtpEnd;
    private readonly TextBox _txtNote;

    public int StaffAccountId => _cboStaff.SelectedItem is StaffListItemDto s ? s.Id : 0;
    public DateTime StartTime => _dtpStart.Value;
    public DateTime EndTime => _dtpEnd.Value;
    public string? Note => string.IsNullOrWhiteSpace(_txtNote.Text) ? null : _txtNote.Text.Trim();

    public AssignDutyShiftDialog(IReadOnlyList<StaffListItemDto> staff)
    {
        Text = "Phân công ca trực đêm";
        Size = new Size(460, 350);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Theme.Surface;
        Font = new Font("Segoe UI", 9.5F);

        int y = 18;
        Controls.Add(new Label { Text = "Nhân sự trực (Bác sĩ / Điều dưỡng) *", Location = new Point(22, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        _cboStaff = new ComboBox { Location = new Point(22, y + 22), Size = new Size(400, 28), DropDownStyle = ComboBoxStyle.DropDownList, DisplayMember = "FullName", ValueMember = "Id", DataSource = staff.ToList() };
        Controls.Add(_cboStaff);
        y += 58;

        Controls.Add(new Label { Text = "Bắt đầu *", Location = new Point(22, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        Controls.Add(new Label { Text = "Kết thúc *", Location = new Point(230, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        _dtpStart = new DateTimePicker { Location = new Point(22, y + 22), Size = new Size(190, 27), Format = DateTimePickerFormat.Custom, CustomFormat = "dd/MM/yy HH:mm", Value = DateTime.Today.AddHours(17.5) };
        _dtpEnd = new DateTimePicker { Location = new Point(230, y + 22), Size = new Size(192, 27), Format = DateTimePickerFormat.Custom, CustomFormat = "dd/MM/yy HH:mm", Value = DateTime.Today.AddDays(1).AddHours(7.5) };
        Controls.Add(_dtpStart);
        Controls.Add(_dtpEnd);
        y += 58;

        Controls.Add(new Label { Text = "Ghi chú phân công", Location = new Point(22, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        _txtNote = new TextBox { Location = new Point(22, y + 22), Size = new Size(400, 48), Multiline = true };
        Controls.Add(_txtNote);

        var footer = new Panel { Dock = DockStyle.Bottom, Height = 54, BackColor = Theme.Canvas };
        var btnSave = UiHelpers.CreateButton("Phân công", Theme.Blue, Color.White, 100, 32);
        btnSave.Location = new Point(222, 11);
        btnSave.Click += (_, _) =>
        {
            if (StaffAccountId <= 0 || EndTime <= StartTime)
            {
                MessageBox.Show(this, "Vui lòng chọn nhân sự và thời gian trực hợp lệ.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            DialogResult = DialogResult.OK;
        };
        var btnCancel = UiHelpers.CreateButton("Hủy", Theme.Surface, Theme.Navy, 90, 32);
        btnCancel.Location = new Point(330, 11);
        btnCancel.Click += (_, _) => DialogResult = DialogResult.Cancel;
        footer.Controls.AddRange([btnSave, btnCancel]);
        Controls.Add(footer);
        AcceptButton = btnSave;
        CancelButton = btnCancel;
    }
}
