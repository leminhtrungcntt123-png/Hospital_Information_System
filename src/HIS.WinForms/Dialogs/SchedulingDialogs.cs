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

        int daysSinceMonday = ((int)DateTime.Today.DayOfWeek - (int)DayOfWeek.Monday + 7) % 7;
        var currentMonday = DateTime.Today.AddDays(-daysSinceMonday);
        var nextMonday = currentMonday.AddDays(7);
        var nextSunday = currentMonday.AddDays(13);

        Controls.Add(new Label { Text = "Từ ngày *", Location = new Point(22, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        Controls.Add(new Label { Text = "Đến ngày *", Location = new Point(230, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        _dtpStart = new DateTimePicker { Location = new Point(22, y + 22), Size = new Size(190, 27), Format = DateTimePickerFormat.Short, MinDate = currentMonday, MaxDate = nextSunday, Value = nextMonday };
        _dtpEnd = new DateTimePicker { Location = new Point(230, y + 22), Size = new Size(192, 27), Format = DateTimePickerFormat.Short, MinDate = currentMonday, MaxDate = nextSunday, Value = nextSunday };
        Controls.Add(_dtpStart);
        Controls.Add(_dtpEnd);
        y += 52;
        Controls.Add(new Label
        {
            Text = $"Phạm vi hợp lệ: {currentMonday:dd/MM/yyyy} – {nextSunday:dd/MM/yyyy} (tối đa hết CN tuần sau)",
            Location = new Point(22, y),
            AutoSize = true,
            Font = new Font("Segoe UI", 8F, FontStyle.Italic),
            ForeColor = Theme.Muted
        });
        y += 22;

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

        var footer = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(4),
            FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Canvas
        };
        var btnSave = UiHelpers.CreateButton("Lưu lịch", Theme.Blue, Color.White, 96, 32);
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
        btnCancel.Click += (_, _) => DialogResult = DialogResult.Cancel;
        footer.Controls.AddRange([btnCancel, btnSave]);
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
    private readonly TextBox _txtReason;

    public DateOnly Date => DateOnly.FromDateTime(_dtpDate.Value);
    public ExamShift? Shift => _cboShift.SelectedIndex switch { 0 => ExamShift.Morning, 1 => ExamShift.Afternoon, _ => null };
    public ScheduleExceptionType ExceptionType => _cboType.SelectedIndex == 0 ? ScheduleExceptionType.Leave : ScheduleExceptionType.ShiftSwap;
    public string Reason => _txtReason.Text.Trim();

    public CreateExceptionRequestDialog()
    {
        Text = "Gửi đơn xin nghỉ phép / đổi ca trực";
        Size = new Size(470, 330);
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

        Controls.Add(new Label { Text = "Lý do chi tiết *", Location = new Point(22, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        _txtReason = new TextBox { Location = new Point(22, y + 22), Size = new Size(408, 64), Multiline = true };
        Controls.Add(_txtReason);

        var footer = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(4),
            FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Canvas
        };
        var btnSave = UiHelpers.CreateButton("Gửi đơn", Theme.Amber, Color.White, 100, 32);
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
        btnCancel.Click += (_, _) => DialogResult = DialogResult.Cancel;
        footer.Controls.AddRange([btnCancel, btnSave]);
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

internal enum ShiftDecisionAction
{
    None,
    Approve,
    Reallocate
}

internal sealed class ShiftDecisionDetailDialog : Form
{
    private readonly ComboBox _cboRoom;
    private readonly DateTimePicker _dtpTargetDate;
    private readonly ComboBox _cboTargetShift;

    public ShiftDecisionAction Action { get; private set; } = ShiftDecisionAction.None;
    public int SelectedRoomId => _cboRoom.SelectedItem is ClinicRoomDto r ? r.Id : 0;
    public DateOnly TargetDate => DateOnly.FromDateTime(_dtpTargetDate.Value);
    public ExamShift TargetShift => _cboTargetShift.SelectedIndex == 0 ? ExamShift.Morning : ExamShift.Afternoon;

    public ShiftDecisionDetailDialog(
        DecisionMatrixCandidateDto candidate,
        DateOnly workDate,
        ExamShift shift,
        IReadOnlyList<ClinicRoomDto> rooms)
    {
        Text = $"Chi tiết đăng ký ca #{candidate.ScheduleId}";
        Size = new Size(540, 510);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Theme.Surface;
        Font = new Font("Segoe UI", 9.5F);

        int y = 16;
        var title = new Label
        {
            Text = $"{candidate.DoctorName}" + (string.IsNullOrWhiteSpace(candidate.AcademicTitle) ? "" : $" ({candidate.AcademicTitle})"),
            Location = new Point(22, y),
            AutoSize = true,
            Font = new Font("Segoe UI", 12F, FontStyle.Bold),
            ForeColor = Theme.Navy
        };
        Controls.Add(title);
        y += 28;

        var sub = new Label
        {
            Text = $"Ngày {workDate:dd/MM/yyyy} · {(shift == ExamShift.Morning ? "Ca Sáng" : "Ca Chiều")} · Trạng thái: {candidate.Status}",
            Location = new Point(22, y),
            AutoSize = true,
            Font = new Font("Segoe UI", 9F),
            ForeColor = Theme.Muted
        };
        Controls.Add(sub);
        y += 28;

        var infoBox = new Panel
        {
            Location = new Point(22, y),
            Size = new Size(480, 118),
            BackColor = Theme.Canvas,
            BorderStyle = BorderStyle.FixedSingle,
            Padding = new Padding(10)
        };
        var infoLines =
            $"• Chuyên khoa: {candidate.Specialty ?? "—"}\r\n" +
            $"• Ưu tiên luân phiên: {candidate.RotationBadgeText} (Điểm: {candidate.RotationPriorityScore})\r\n" +
            $"• Số ca đã duyệt trong kỳ: {candidate.ApprovedShiftsThisPeriod} (Định mức tuần: {candidate.MinShiftsPerWeek} – {candidate.MaxShiftsPerWeek})\r\n" +
            $"• Trùng ca trực đêm liền kề: {(candidate.HasNightDutyConflict ? "⚠ Có trùng trực đêm" : "Không")}\r\n" +
            $"• Bệnh nhân tái khám đang theo: {candidate.ContinuityOfCareFollowUpCount}";
        infoBox.Controls.Add(new Label
        {
            Text = infoLines,
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 9F),
            ForeColor = Theme.Navy
        });
        Controls.Add(infoBox);
        y += 130;

        Controls.Add(new Label { Text = "Nguyện vọng / Ghi chú của bác sĩ", Location = new Point(22, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        var txtNote = new TextBox
        {
            Location = new Point(22, y + 22),
            Size = new Size(480, 56),
            Multiline = true,
            ReadOnly = true,
            BackColor = Color.White,
            Text = string.IsNullOrWhiteSpace(candidate.DoctorNote) ? "(Không có ghi chú)" : candidate.DoctorNote
        };
        Controls.Add(txtNote);
        y += 88;

        Controls.Add(new Label { Text = "Phòng khám gán *", Location = new Point(22, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        _cboRoom = new ComboBox
        {
            Location = new Point(22, y + 22),
            Size = new Size(480, 28),
            DropDownStyle = ComboBoxStyle.DropDownList,
            DisplayMember = "RoomNumber",
            ValueMember = "Id",
            DataSource = rooms.ToList()
        };
        if (candidate.RoomId.HasValue)
        {
            var matched = rooms.FirstOrDefault(r => r.Id == candidate.RoomId.Value);
            if (matched != null) _cboRoom.SelectedItem = matched;
        }
        Controls.Add(_cboRoom);
        y += 58;

        Controls.Add(new Label { Text = "Nếu điều chuyển: Ngày mới", Location = new Point(22, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        Controls.Add(new Label { Text = "Ca mới", Location = new Point(270, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        _dtpTargetDate = new DateTimePicker { Location = new Point(22, y + 22), Size = new Size(230, 27), Format = DateTimePickerFormat.Short, Value = workDate.ToDateTime(TimeOnly.MinValue) };
        _cboTargetShift = new ComboBox { Location = new Point(270, y + 22), Size = new Size(232, 27), DropDownStyle = ComboBoxStyle.DropDownList };
        _cboTargetShift.Items.AddRange(["Ca Sáng", "Ca Chiều"]);
        _cboTargetShift.SelectedIndex = shift == ExamShift.Morning ? 0 : 1;
        Controls.Add(_dtpTargetDate);
        Controls.Add(_cboTargetShift);

        var footer = new Panel { Dock = DockStyle.Bottom, Height = 56, BackColor = Theme.Canvas };
        var btnApprove = UiHelpers.CreateButton("✔ Duyệt & Gán phòng", Theme.Green, Color.White, 160, 34);
        btnApprove.Location = new Point(22, 11);
        btnApprove.Click += (_, _) =>
        {
            if (SelectedRoomId <= 0)
            {
                MessageBox.Show(this, "Vui lòng chọn phòng khám để duyệt ca.", "Thiếu phòng", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            Action = ShiftDecisionAction.Approve;
            DialogResult = DialogResult.OK;
        };

        var btnRealloc = UiHelpers.CreateButton("⇄ Điều chuyển ca", Theme.Amber, Color.White, 150, 34);
        btnRealloc.Location = new Point(192, 11);
        btnRealloc.Click += (_, _) =>
        {
            if (SelectedRoomId <= 0)
            {
                MessageBox.Show(this, "Vui lòng chọn phòng khám khi điều chuyển.", "Thiếu phòng", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            Action = ShiftDecisionAction.Reallocate;
            DialogResult = DialogResult.OK;
        };

        var btnClose = UiHelpers.CreateButton("Đóng", Theme.Surface, Theme.Navy, 90, 34);
        btnClose.Location = new Point(412, 11);
        btnClose.Click += (_, _) => DialogResult = DialogResult.Cancel;

        footer.Controls.AddRange([btnApprove, btnRealloc, btnClose]);
        Controls.Add(footer);
        CancelButton = btnClose;
    }
}

internal enum ExceptionReviewAction
{
    None,
    Approve,
    Reject
}

internal sealed class ExceptionReviewDialog : Form
{
    private readonly ComboBox _cboReplacement;
    private readonly TextBox _txtRejectReason;

    public ExceptionReviewAction Action { get; private set; } = ExceptionReviewAction.None;
    public int? SelectedReplacementDoctorId => _cboReplacement.SelectedItem is AdminOption opt && opt.Id > 0 ? opt.Id : null;
    public string? RejectReason => string.IsNullOrWhiteSpace(_txtRejectReason.Text) ? null : _txtRejectReason.Text.Trim();

    public ExceptionReviewDialog(DepartmentExceptionItemDto ex, ExceptionApprovalPreviewDto? preview)
    {
        Text = $"Chi tiết đơn xin nghỉ / đổi ca #{ex.Id}";
        Size = new Size(540, 500);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Theme.Surface;
        Font = new Font("Segoe UI", 9.5F);

        int y = 16;
        Controls.Add(new Label
        {
            Text = $"{ex.DoctorName} — {ex.Type} ({ex.Status})",
            Location = new Point(22, y),
            AutoSize = true,
            Font = new Font("Segoe UI", 12F, FontStyle.Bold),
            ForeColor = Theme.Navy
        });
        y += 28;

        Controls.Add(new Label
        {
            Text = $"Ngày nghỉ/đổi: {ex.Date:dd/MM/yyyy} · Ca: {(ex.Shift?.ToString() ?? "Cả ngày")} · Gửi lúc: {ex.CreatedAt:dd/MM/yyyy HH:mm}",
            Location = new Point(22, y),
            AutoSize = true,
            Font = new Font("Segoe UI", 9F),
            ForeColor = Theme.Muted
        });
        y += 26;

        var affectedCount = preview?.AffectedAppointmentsCount ?? ex.AffectedAppointmentsCount;
        var replacements = preview?.AvailableReplacements ?? ex.AvailableReplacements ?? [];

        var impactBanner = new Label
        {
            Text = preview != null
                ? $"Tác động dự kiến: {affectedCount} lịch hẹn bị ảnh hưởng · {replacements.Count} bác sĩ cùng khoa khả dụng thay thế"
                : $"BS đề xuất: {ex.ReplacementDoctorName ?? "Không chỉ định"}" + (ex.ApprovedByName != null ? $" · Người duyệt: {ex.ApprovedByName}" : ""),
            Location = new Point(22, y),
            Size = new Size(480, 28),
            TextAlign = ContentAlignment.MiddleLeft,
            BackColor = affectedCount > 0 ? Color.FromArgb(255, 244, 229) : Color.FromArgb(236, 253, 245),
            ForeColor = affectedCount > 0 ? Theme.Amber : Theme.Green,
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            Padding = new Padding(8, 0, 8, 0)
        };
        Controls.Add(impactBanner);
        y += 38;

        Controls.Add(new Label { Text = "Lý do bác sĩ gửi", Location = new Point(22, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        var txtReason = new TextBox
        {
            Location = new Point(22, y + 22),
            Size = new Size(480, 62),
            Multiline = true,
            ReadOnly = true,
            BackColor = Color.White,
            Text = ex.Reason
        };
        Controls.Add(txtReason);
        y += 94;

        Controls.Add(new Label
        {
            Text = $"Bác sĩ thay thế (Đề xuất từ BS: {ex.ReplacementDoctorName ?? "Không"})",
            Location = new Point(22, y),
            AutoSize = true,
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            ForeColor = Theme.Navy
        });
        var repOptions = new List<AdminOption> { new(0, "-- Tự động phân bổ đều trong khoa --") };
        repOptions.AddRange(replacements);
        _cboReplacement = new ComboBox
        {
            Location = new Point(22, y + 22),
            Size = new Size(480, 28),
            DropDownStyle = ComboBoxStyle.DropDownList,
            DisplayMember = "Name",
            ValueMember = "Id",
            DataSource = repOptions
        };
        if (ex.ReplacementDoctorId.HasValue)
        {
            var matched = repOptions.FirstOrDefault(r => r.Id == ex.ReplacementDoctorId.Value);
            if (matched != null) _cboReplacement.SelectedItem = matched;
        }
        Controls.Add(_cboReplacement);
        y += 58;

        Controls.Add(new Label { Text = "Ghi chú từ chối (nếu từ chối)", Location = new Point(22, y), AutoSize = true, Font = new Font("Segoe UI", 9F, FontStyle.Bold), ForeColor = Theme.Navy });
        _txtRejectReason = new TextBox
        {
            Location = new Point(22, y + 22),
            Size = new Size(480, 48),
            Multiline = true,
            PlaceholderText = "Nhập lý do từ chối đơn (tùy chọn)..."
        };
        Controls.Add(_txtRejectReason);

        bool canReview = ex.Status == ScheduleExceptionStatus.Pending;
        _cboReplacement.Enabled = canReview;
        _txtRejectReason.Enabled = canReview;

        var footer = new Panel { Dock = DockStyle.Bottom, Height = 56, BackColor = Theme.Canvas };
        var btnApprove = UiHelpers.CreateButton("✔ Phê duyệt & Điều phối", Theme.Green, Color.White, 175, 34);
        btnApprove.Location = new Point(22, 11);
        btnApprove.Enabled = canReview;
        btnApprove.Click += (_, _) =>
        {
            Action = ExceptionReviewAction.Approve;
            DialogResult = DialogResult.OK;
        };

        var btnReject = UiHelpers.CreateButton("✖ Từ chối", Theme.Red, Color.White, 110, 34);
        btnReject.Location = new Point(207, 11);
        btnReject.Enabled = canReview;
        btnReject.Click += (_, _) =>
        {
            Action = ExceptionReviewAction.Reject;
            DialogResult = DialogResult.OK;
        };

        var btnClose = UiHelpers.CreateButton("Đóng", Theme.Surface, Theme.Navy, 90, 34);
        btnClose.Location = new Point(412, 11);
        btnClose.Click += (_, _) => DialogResult = DialogResult.Cancel;

        footer.Controls.AddRange([btnApprove, btnReject, btnClose]);
        Controls.Add(footer);
        CancelButton = btnClose;
    }
}
