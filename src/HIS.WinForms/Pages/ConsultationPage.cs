using System.Diagnostics;
using System.Drawing;
using System.Drawing.Printing;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.Domain;
using HIS.WinForms.Controls;
using HIS.WinForms.Dialogs;

namespace HIS.WinForms.Pages;

public sealed class ConsultationPage : UserControl
{
    private readonly IDoctorService _doctorService;
    private readonly IQueueService _queueService;
    private readonly IVitalSignsService _vitalSignsService;
    private readonly IHospitalCatalogService _catalogService;
    private readonly IDepartmentService _departmentService;
    private readonly IDepartmentHeadService _headService;
    private readonly UserSession _session;

    private IReadOnlyList<DoctorListItemDto> _doctors = [];
    private IReadOnlyList<AdminRoomRow> _rooms = [];
    private IReadOnlyList<AdminServiceRow> _services = [];
    private IReadOnlyList<AdminMedicationRow> _medications = [];
    private IReadOnlyList<DoctorLabOrderDto> _labOrders = [];

    private int _selectedDoctorId;
    private int _selectedDoctorAccountId;
    private int _selectedAppointmentId;
    private readonly List<CreateLabOrderItemDto> _pendingLabs = [];
    private readonly List<CreatePrescriptionItemDto> _pendingRx = [];

    private readonly ComboBox _cboDoctor;
    private readonly ComboBox _cboRoom;
    private readonly DateTimePicker _dtpDate;
    private readonly ComboBox _cboShift;
    private readonly TabControl _tabs;
    private readonly Label _lblStatus;

    // Tab 1: Queue & Exam
    private readonly DataGridView _gridQueue;
    private readonly Label _lblPatientBanner;
    private readonly Label _lblVitals;
    private readonly TextBox _txtSymptoms;
    private readonly TextBox _txtClinical;
    private readonly TextBox _txtAllergies;
    private readonly TextBox _txtIcd;
    private readonly TextBox _txtPrimaryDesc;
    private readonly TextBox _txtSecondaryDesc;
    private readonly TextBox _txtConclusion;
    private readonly ComboBox _cboLabService;
    private readonly TextBox _txtLabNote;
    private readonly DataGridView _gridLabPick;
    private readonly ComboBox _cboMed;
    private readonly NumericUpDown _numMedQty;
    private readonly TextBox _txtMedDosage;
    private readonly TextBox _txtRxNote;
    private readonly DataGridView _gridRxPick;

    // Tab 2: Labs
    private readonly DataGridView _gridLabOrders;

    // Tab 3: Completed Records
    private readonly DataGridView _gridCompletedRecords;

    public ConsultationPage(
        IDoctorService doctorService,
        IQueueService queueService,
        IVitalSignsService vitalSignsService,
        IHospitalCatalogService catalogService,
        IDepartmentService departmentService,
        IDepartmentHeadService headService,
        UserSession session)
    {
        _doctorService = doctorService;
        _queueService = queueService;
        _vitalSignsService = vitalSignsService;
        _catalogService = catalogService;
        _departmentService = departmentService;
        _headService = headService;
        _session = session;

        Dock = DockStyle.Fill;
        BackColor = Theme.Canvas;
        Padding = new Padding(24, 16, 24, 14);

        var header = UiHelpers.CreatePageHeader(
            "Khám bệnh & Chỉ định cận lâm sàng",
            "Gọi số thứ tự, lập bệnh án 2 giai đoạn, in phiếu chỉ định, nhận file kết quả xét nghiệm và chốt bệnh án.");

        var topBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 42,
            BackColor = Theme.Canvas,
            Padding = new Padding(0, 4, 0, 4),
            WrapContents = false
        };

        _cboDoctor = new ComboBox
        {
            Width = 210,
            DropDownStyle = ComboBoxStyle.DropDownList,
            Font = new Font("Segoe UI", 9F),
            Enabled = _session.IsAdmin || _session.IsDepartmentHead,
            Margin = new Padding(0, 2, 8, 0)
        };
        _cboDoctor.SelectedIndexChanged += async (_, _) =>
        {
            if (_cboDoctor.SelectedItem is DoctorListItemDto d)
            {
                _selectedDoctorId = d.Id;
                _selectedDoctorAccountId = d.AccountId > 0 ? d.AccountId : _session.AccountId;
                await RefreshAllTabsAsync();
            }
        };

        _cboRoom = new ComboBox { Width = 140, DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 9F), Margin = new Padding(0, 2, 8, 0) };
        _dtpDate = new DateTimePicker { Width = 110, Format = DateTimePickerFormat.Short, Value = DateTime.Today, Margin = new Padding(0, 2, 8, 0) };
        _cboShift = new ComboBox { Width = 100, DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 9F), Margin = new Padding(0, 2, 8, 0) };
        _cboShift.Items.AddRange(["Cả ngày", "Ca Sáng", "Ca Chiều"]);
        _cboShift.SelectedIndex = 0;

        var btnRefresh = UiHelpers.CreateButton("Làm mới", Theme.Surface, Theme.Navy, 88, 30);
        var btnCallNext = UiHelpers.CreateButton("Gọi BN tiếp theo", Theme.Blue, Color.White, 130, 30);
        var btnStartExam = UiHelpers.CreateButton("Bắt đầu khám", Theme.Green, Color.White, 115, 30);

        btnRefresh.Click += async (_, _) => await RefreshAllTabsAsync();
        btnCallNext.Click += async (_, _) => await OnCallNextAsync();
        btnStartExam.Click += async (_, _) => await OnStartExamAsync();

        topBar.Controls.AddRange([
            new Label { Text = "BS:", AutoSize = true, Margin = new Padding(0, 7, 4, 0), Font = new Font("Segoe UI", 9F, FontStyle.Bold) },
            _cboDoctor,
            new Label { Text = "Phòng:", AutoSize = true, Margin = new Padding(0, 7, 4, 0), Font = new Font("Segoe UI", 9F, FontStyle.Bold) },
            _cboRoom, _dtpDate, _cboShift, btnRefresh, btnCallNext, btnStartExam
        ]);

        _tabs = new TabControl { Dock = DockStyle.Fill, Font = new Font("Segoe UI", 9.5F), Padding = new Point(12, 5) };

        // --- TAB 1: Khám bệnh & Hàng đợi ---
        var tabConsult = new TabPage("Khám bệnh & Hàng đợi") { BackColor = Theme.Canvas, Padding = new Padding(0, 8, 0, 0) };
        var splitConsult = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            FixedPanel = FixedPanel.Panel1,
            SplitterWidth = 6
        };
        bool splitInitialized = false;
        splitConsult.SizeChanged += (_, _) =>
        {
            if (!splitInitialized && splitConsult.Width > 820)
            {
                splitConsult.Panel1MinSize = 260;
                splitConsult.Panel2MinSize = 520;
                splitConsult.SplitterDistance = Math.Clamp((int)(splitConsult.Width * 0.28), 270, 340);
                splitInitialized = true;
            }
        };

        // Left: Queue + Vitals
        var pnlLeft = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Padding = new Padding(10) };
        _gridQueue = UiHelpers.CreateGrid();
        _gridQueue.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "STT", FillWeight = 35 });
        _gridQueue.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Mã phiếu", FillWeight = 55 });
        _gridQueue.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Bệnh nhân", FillWeight = 95 });
        _gridQueue.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Ưu tiên", FillWeight = 40 });
        _gridQueue.SelectionChanged += async (_, _) => await OnQueueSelectedAsync();

        var pnlVitals = new Panel { Dock = DockStyle.Bottom, Height = 120, BackColor = Theme.BlueSoft, Padding = new Padding(10) };
        _lblVitals = new Label { Dock = DockStyle.Fill, ForeColor = Theme.Navy, Font = new Font("Segoe UI", 8.5F), Text = "Chọn bệnh nhân để xem sinh hiệu..." };
        pnlVitals.Controls.Add(_lblVitals);

        pnlLeft.Controls.Add(_gridQueue);
        pnlLeft.Controls.Add(pnlVitals);

        // Right: Scrollable Medical Record Form
        var pnlRight = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, AutoScroll = true, Padding = new Padding(14) };
        _lblPatientBanner = new Label
        {
            Text = "Chưa chọn bệnh nhân",
            Font = new Font("Segoe UI", 11F, FontStyle.Bold),
            ForeColor = Theme.Navy,
            Location = new Point(14, 10),
            Size = new Size(680, 26)
        };
        pnlRight.Controls.Add(_lblPatientBanner);

        int y = 42;
        TextBox AddBox(string label, int x, int w, int h = 27, bool multi = false)
        {
            pnlRight.Controls.Add(new Label { Text = label, Location = new Point(x, y), AutoSize = true, Font = new Font("Segoe UI", 8.5F, FontStyle.Bold), ForeColor = Theme.Navy });
            var tb = new TextBox { Location = new Point(x, y + 19), Size = new Size(w, h), Multiline = multi, ScrollBars = multi ? ScrollBars.Vertical : ScrollBars.None };
            pnlRight.Controls.Add(tb);
            return tb;
        }

        _txtSymptoms = AddBox("Triệu chứng *", 14, 330, 48, true);
        _txtClinical = AddBox("Khám lâm sàng", 356, 330, 48, true);
        y += 74;

        _txtIcd = AddBox("Mã ICD-10", 14, 100);
        _txtPrimaryDesc = AddBox("Chẩn đoán chính", 124, 270);
        _txtAllergies = AddBox("Tiền sử dị ứng", 404, 282);
        y += 52;

        _txtSecondaryDesc = AddBox("Chẩn đoán phụ", 14, 330);
        _txtConclusion = AddBox("Kết luận / Hướng xử trí", 356, 330);
        y += 54;

        // Chỉ định CLS
        pnlRight.Controls.Add(new Label { Text = "Chỉ định cận lâm sàng (nếu có -> chuyển chờ kết quả):", Location = new Point(14, y), AutoSize = true, Font = new Font("Segoe UI", 8.5F, FontStyle.Bold), ForeColor = Theme.Blue });
        y += 20;
        _cboLabService = new ComboBox { Location = new Point(14, y), Size = new Size(270, 28), DropDownStyle = ComboBoxStyle.DropDownList };
        _txtLabNote = new TextBox { Location = new Point(292, y), Size = new Size(285, 27), PlaceholderText = "Ghi chú chỉ định..." };
        var btnAddLab = UiHelpers.CreateButton("+ Chỉ định", Theme.Blue, Color.White, 100, 28);
        btnAddLab.Location = new Point(585, y);
        btnAddLab.Click += (_, _) => OnAddLabOrder();
        pnlRight.Controls.AddRange([_cboLabService, _txtLabNote, btnAddLab]);
        y += 32;

        _gridLabPick = UiHelpers.CreateGrid();
        _gridLabPick.Dock = DockStyle.None;
        _gridLabPick.Location = new Point(14, y);
        _gridLabPick.Size = new Size(672, 82);
        _gridLabPick.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Dịch vụ CLS", FillWeight = 110 });
        _gridLabPick.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Đơn giá", FillWeight = 50 });
        _gridLabPick.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Ghi chú", FillWeight = 90 });
        pnlRight.Controls.Add(_gridLabPick);
        y += 90;

        // Kê đơn thuốc
        pnlRight.Controls.Add(new Label { Text = "Kê đơn thuốc:", Location = new Point(14, y), AutoSize = true, Font = new Font("Segoe UI", 8.5F, FontStyle.Bold), ForeColor = Theme.Green });
        y += 20;
        _cboMed = new ComboBox { Location = new Point(14, y), Size = new Size(240, 28), DropDownStyle = ComboBoxStyle.DropDownList };
        _numMedQty = new NumericUpDown { Location = new Point(262, y), Size = new Size(65, 27), Minimum = 1, Maximum = 999, Value = 10 };
        _txtMedDosage = new TextBox { Location = new Point(335, y), Size = new Size(242, 27), PlaceholderText = "Liều dùng: Sáng 1, Chiều 1..." };
        var btnAddRx = UiHelpers.CreateButton("+ Thêm thuốc", Theme.Green, Color.White, 100, 28);
        btnAddRx.Location = new Point(585, y);
        btnAddRx.Click += (_, _) => OnAddPrescriptionItem();
        pnlRight.Controls.AddRange([_cboMed, _numMedQty, _txtMedDosage, btnAddRx]);
        y += 32;

        _gridRxPick = UiHelpers.CreateGrid();
        _gridRxPick.Dock = DockStyle.None;
        _gridRxPick.Location = new Point(14, y);
        _gridRxPick.Size = new Size(672, 86);
        _gridRxPick.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Thuốc", FillWeight = 110 });
        _gridRxPick.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "SL", FillWeight = 35 });
        _gridRxPick.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Liều dùng", FillWeight = 105 });
        pnlRight.Controls.Add(_gridRxPick);
        y += 92;

        _txtRxNote = AddBox("Lời dặn đơn thuốc", 14, 480);
        var btnSaveRecord = UiHelpers.CreateButton("Lưu bệnh án", Theme.Blue, Color.White, 180, 34);
        btnSaveRecord.Location = new Point(506, y + 14);
        btnSaveRecord.Click += async (_, _) => await OnSaveMedicalRecordAsync();
        pnlRight.Controls.Add(btnSaveRecord);

        splitConsult.Panel1.Controls.Add(pnlLeft);
        splitConsult.Panel2.Controls.Add(pnlRight);
        tabConsult.Controls.Add(splitConsult);

        // --- TAB 2: Chỉ định & Chờ kết quả CLS ---
        var tabLabs = new TabPage("Chỉ định & Kết quả CLS") { BackColor = Theme.Canvas, Padding = new Padding(0, 8, 0, 0) };
        var labBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, BackColor = Theme.Surface, Padding = new Padding(8, 6, 8, 6), WrapContents = false };
        var btnPrintSlip = UiHelpers.CreateButton("In phiếu chỉ định", Theme.Surface, Theme.Navy, 135, 29);
        var btnEnterLab = UiHelpers.CreateButton("Nhập / Đính kèm file KQ", Theme.Blue, Color.White, 175, 29);
        var btnOpenLabFile = UiHelpers.CreateButton("Mở file kết quả", Theme.Purple, Color.White, 130, 29);
        var btnCompleteAfterLab = UiHelpers.CreateButton("Chẩn đoán tiếp & Chốt ca", Theme.Green, Color.White, 185, 29);

        btnPrintSlip.Click += (_, _) => OnPrintLabSlip();
        btnEnterLab.Click += async (_, _) => await OnEnterLabResultAsync();
        btnOpenLabFile.Click += (_, _) => OnOpenLabFile();
        btnCompleteAfterLab.Click += async (_, _) => await OnCompleteAfterLabsAsync();
        labBar.Controls.AddRange([btnPrintSlip, btnEnterLab, btnOpenLabFile, btnCompleteAfterLab]);

        _gridLabOrders = UiHelpers.CreateGrid();
        _gridLabOrders.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "ID", FillWeight = 25 });
        _gridLabOrders.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Mã phiếu", FillWeight = 55 });
        _gridLabOrders.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Bệnh nhân", FillWeight = 85 });
        _gridLabOrders.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Dịch vụ CLS", FillWeight = 95 });
        _gridLabOrders.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Giá (VNĐ)", FillWeight = 45 });
        _gridLabOrders.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Trạng thái", FillWeight = 50 });
        _gridLabOrders.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Kết quả", FillWeight = 110 });
        _gridLabOrders.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "File KQ", FillWeight = 65 });
        tabLabs.Controls.Add(_gridLabOrders);
        tabLabs.Controls.Add(labBar);

        // --- TAB 3: Bệnh án đã hoàn tất ---
        var tabRecords = new TabPage("Hồ sơ bệnh án đã hoàn tất") { BackColor = Theme.Canvas, Padding = new Padding(0, 8, 0, 0) };
        _gridCompletedRecords = UiHelpers.CreateGrid();
        _gridCompletedRecords.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "ID", FillWeight = 25 });
        _gridCompletedRecords.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Mã phiếu", FillWeight = 55 });
        _gridCompletedRecords.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Bệnh nhân", FillWeight = 85 });
        _gridCompletedRecords.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Triệu chứng", FillWeight = 90 });
        _gridCompletedRecords.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "ICD-10", FillWeight = 40 });
        _gridCompletedRecords.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Chẩn đoán chính", FillWeight = 100 });
        _gridCompletedRecords.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Kết luận", FillWeight = 100 });
        _gridCompletedRecords.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Hoàn tất", FillWeight = 60 });
        tabRecords.Controls.Add(_gridCompletedRecords);

        _tabs.TabPages.AddRange([tabConsult, tabLabs, tabRecords]);

        var statusPanel = new Panel { Dock = DockStyle.Bottom, Height = 26, BackColor = Theme.Canvas };
        _lblStatus = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 8.5F), ForeColor = Theme.Muted, Text = "Đang tải..." };
        statusPanel.Controls.Add(_lblStatus);

        Controls.Add(_tabs);
        Controls.Add(statusPanel);
        Controls.Add(topBar);
        Controls.Add(header);

        Load += async (_, _) => await InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        try
        {
            var allDoctors = await _doctorService.GetDoctorsAsync();
            if (_session.IsDepartmentHead)
            {
                var deptId = await _headService.ResolveDepartmentIdByAccountIdAsync(_session.AccountId);
                _doctors = await _headService.GetDoctorsInDepartmentAsync(deptId);
            }
            else
            {
                _doctors = allDoctors;
            }

            _cboDoctor.DisplayMember = "FullName";
            _cboDoctor.ValueMember = "Id";
            _cboDoctor.DataSource = _doctors.ToList();

            var mine = _doctors.FirstOrDefault(d => d.AccountId == _session.AccountId) ?? _doctors.FirstOrDefault();
            if (mine != null)
            {
                _cboDoctor.SelectedItem = mine;
                _selectedDoctorId = mine.Id;
                _selectedDoctorAccountId = mine.AccountId > 0 ? mine.AccountId : _session.AccountId;
            }

            _rooms = await _catalogService.GetRoomsAsync();
            _cboRoom.DisplayMember = "RoomNumber";
            _cboRoom.ValueMember = "Id";
            _cboRoom.DataSource = _rooms.ToList();

            _services = await _catalogService.GetServicesAsync();
            _cboLabService.DisplayMember = "Name";
            _cboLabService.ValueMember = "Id";
            _cboLabService.DataSource = _services.Where(s => s.IsActive).ToList();

            _medications = await _catalogService.GetMedicationsAsync();
            _cboMed.DisplayMember = "Name";
            _cboMed.ValueMember = "Id";
            _cboMed.DataSource = _medications.Where(m => m.IsActive).ToList();

            await RefreshAllTabsAsync();
        }
        catch (Exception ex)
        {
            _lblStatus.Text = $"Lỗi khởi tạo khám bệnh: {ex.Message}";
            _lblStatus.ForeColor = Theme.Red;
        }
    }

    private async Task RefreshAllTabsAsync()
    {
        if (_selectedDoctorId <= 0) return;
        try
        {
            var date = DateOnly.FromDateTime(_dtpDate.Value);
            IReadOnlyList<QueuePatientDto> queue;
            if (_cboShift.SelectedIndex == 0)
            {
                var morning = await _doctorService.GetQueuePatientsAsync(_selectedDoctorId, date, ExamShift.Morning);
                var afternoon = await _doctorService.GetQueuePatientsAsync(_selectedDoctorId, date, ExamShift.Afternoon);
                queue = morning.Concat(afternoon)
                    .GroupBy(q => q.AppointmentId)
                    .Select(g => g.First())
                    .OrderByDescending(q => q.PriorityLevel)
                    .ThenBy(q => q.QueueNumber)
                    .ToList();
            }
            else
            {
                var shift = _cboShift.SelectedIndex == 1 ? ExamShift.Morning : ExamShift.Afternoon;
                queue = await _doctorService.GetQueuePatientsAsync(_selectedDoctorId, date, shift);
            }
            _gridQueue.Rows.Clear();
            foreach (var q in queue)
            {
                int idx = _gridQueue.Rows.Add(q.QueueNumber ?? "—", q.AppointmentCode, q.PatientName, q.PriorityLevel);
                _gridQueue.Rows[idx].Tag = q;
            }

            _labOrders = await _doctorService.GetLabOrdersAsync(_selectedDoctorId);
            _gridLabOrders.Rows.Clear();
            foreach (var o in _labOrders)
            {
                int idx = _gridLabOrders.Rows.Add(
                    o.LabOrderId,
                    o.AppointmentCode,
                    o.PatientName,
                    o.ServiceName,
                    $"{o.ServicePrice:N0}",
                    o.Status,
                    o.ResultText ?? "—",
                    string.IsNullOrWhiteSpace(o.ResultFilePath) ? "—" : Path.GetFileName(o.ResultFilePath));
                _gridLabOrders.Rows[idx].Tag = o;
            }

            var records = await _doctorService.GetCompletedMedicalRecordsAsync(_selectedDoctorId);
            _gridCompletedRecords.Rows.Clear();
            foreach (var r in records)
            {
                _gridCompletedRecords.Rows.Add(
                    r.RecordId,
                    r.AppointmentCode,
                    r.PatientName,
                    r.Symptoms ?? "—",
                    r.PrimaryDiagnosisCode ?? "—",
                    r.PrimaryDiagnosisDesc ?? "—",
                    r.Conclusion ?? "—",
                    r.UpdatedAt.ToString("dd/MM HH:mm"));
            }

            _lblStatus.Text = $"Hàng đợi: {queue.Count} ca · Chỉ định CLS: {_labOrders.Count} · Bệnh án hoàn tất: {records.Count}.";
            _lblStatus.ForeColor = Theme.Green;
        }
        catch (Exception ex)
        {
            _lblStatus.Text = $"Lỗi tải dữ liệu khám: {ex.Message}";
            _lblStatus.ForeColor = Theme.Red;
        }
    }

    private async Task OnQueueSelectedAsync()
    {
        if (_gridQueue.CurrentRow?.Tag is not QueuePatientDto q) return;
        _selectedAppointmentId = q.AppointmentId;
        _lblPatientBanner.Text = $"Đang chọn: {q.PatientName} · Mã phiếu: {q.AppointmentCode} · STT: {q.QueueNumber ?? "—"}";

        var vitals = await _vitalSignsService.GetDetailAsync(_session.AccountId, q.AppointmentId);
        if (vitals.IsSuccess && vitals.Value != null)
        {
            var v = vitals.Value;
            _lblVitals.Text = $"SINH HIỆU (ĐD {v.RecordedByNurseName ?? "—"}):\n" +
                              $"• Mạch: {v.Pulse?.ToString() ?? "—"} l/p   |   Huyết áp: {v.SystolicBp}/{v.DiastolicBp} mmHg\n" +
                              $"• Nhiệt độ: {v.Temperature?.ToString("0.0") ?? "—"} °C   |   SpO2: {v.Spo2?.ToString() ?? "—"}%\n" +
                              $"• Cân nặng: {v.Weight?.ToString("0.0") ?? "—"} kg   |   Chiều cao: {v.Height?.ToString("0.0") ?? "—"} cm";
        }
        else
        {
            _lblVitals.Text = "Chưa ghi nhận sinh hiệu cho lượt khám này.";
        }
    }

    private async Task OnCallNextAsync()
    {
        if (_cboRoom.SelectedItem is not AdminRoomRow room) return;
        var res = await _queueService.CallNextPatientAsync(room.Id, _selectedDoctorAccountId);
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Gọi bệnh nhân", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        MessageBox.Show(this, $"Đã gọi bệnh nhân tiếp theo (Appointment #{res.Value}) vào phòng {room.RoomNumber}.", "Gọi khám", MessageBoxButtons.OK, MessageBoxIcon.Information);
        await RefreshAllTabsAsync();
    }

    private async Task OnStartExamAsync()
    {
        if (_selectedAppointmentId <= 0)
        {
            MessageBox.Show(this, "Vui lòng chọn bệnh nhân trong hàng đợi.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var res = await _doctorService.StartConsultationAsync(_selectedDoctorAccountId, _selectedAppointmentId);
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Không thể bắt đầu khám", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        await RefreshAllTabsAsync();
    }

    private void OnAddLabOrder()
    {
        if (_cboLabService.SelectedItem is not AdminServiceRow svc) return;
        _pendingLabs.Add(new CreateLabOrderItemDto { ServiceId = svc.Id, Note = _txtLabNote.Text.Trim() });
        _gridLabPick.Rows.Add(svc.Name, $"{svc.Price:N0}", _txtLabNote.Text.Trim());
        _txtLabNote.Clear();
    }

    private void OnAddPrescriptionItem()
    {
        if (_cboMed.SelectedItem is not AdminMedicationRow med) return;
        _pendingRx.Add(new CreatePrescriptionItemDto
        {
            MedicationId = med.Id,
            Quantity = (int)_numMedQty.Value,
            Dosage = _txtMedDosage.Text.Trim(),
            UsageInstructions = _txtMedDosage.Text.Trim()
        });
        _gridRxPick.Rows.Add(med.Name, (int)_numMedQty.Value, _txtMedDosage.Text.Trim());
        _txtMedDosage.Clear();
    }

    private async Task OnSaveMedicalRecordAsync()
    {
        if (_selectedAppointmentId <= 0 || _selectedDoctorId <= 0)
        {
            MessageBox.Show(this, "Vui lòng chọn bệnh nhân đang khám.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (string.IsNullOrWhiteSpace(_txtSymptoms.Text))
        {
            MessageBox.Show(this, "Vui lòng nhập triệu chứng lâm sàng.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        try
        {
            bool hasLabs = _pendingLabs.Count > 0;
            var req = new CreateMedicalRecordRequest
            {
                AppointmentId = _selectedAppointmentId,
                DoctorId = _selectedDoctorId,
                Symptoms = _txtSymptoms.Text.Trim(),
                ClinicalExamination = _txtClinical.Text.Trim(),
                Allergies = _txtAllergies.Text.Trim(),
                PrimaryDiagnosisCode = _txtIcd.Text.Trim(),
                PrimaryDiagnosisDesc = _txtPrimaryDesc.Text.Trim(),
                SecondaryDiagnosis = _txtSecondaryDesc.Text.Trim(),
                Conclusion = _txtConclusion.Text.Trim(),
                PrescriptionNote = _txtRxNote.Text.Trim(),
                IpAddress = "127.0.0.1",
                LabOrders = [.. _pendingLabs],
                PrescriptionItems = [.. _pendingRx]
            };

            int recordId = await _doctorService.CreateMedicalRecordAsync(req);

            _pendingLabs.Clear();
            _pendingRx.Clear();
            _gridLabPick.Rows.Clear();
            _gridRxPick.Rows.Clear();
            _txtSymptoms.Clear();
            _txtClinical.Clear();
            _txtIcd.Clear();
            _txtPrimaryDesc.Clear();
            _txtSecondaryDesc.Clear();
            _txtConclusion.Clear();
            _txtRxNote.Clear();

            MessageBox.Show(
                this,
                hasLabs
                    ? $"Đã lưu bệnh án #{recordId} và tạo chỉ định CLS.\nVui lòng in phiếu chỉ định ở tab 'Chỉ định & Kết quả CLS'."
                    : $"Đã lưu bệnh án #{recordId} và hoàn tất ca khám!",
                "Lưu bệnh án thành công",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);

            await RefreshAllTabsAsync();
            if (hasLabs) _tabs.SelectedIndex = 1;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Lỗi lưu bệnh án", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void OnPrintLabSlip()
    {
        if (_gridLabOrders.CurrentRow?.Tag is not DoctorLabOrderDto selected)
        {
            MessageBox.Show(this, "Vui lòng chọn một phiếu chỉ định để in.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var ordersOfVisit = _labOrders.Where(o => o.MedicalRecordId == selected.MedicalRecordId).ToList();
        decimal total = ordersOfVisit.Sum(o => o.ServicePrice);
        string doctorName = (_cboDoctor.SelectedItem as DoctorListItemDto)?.FullName ?? _session.FullName;

        using var doc = new PrintDocument();
        doc.PrintPage += (_, e) =>
        {
            if (e.Graphics == null) return;
            using var fTitle = new Font("Segoe UI", 14F, FontStyle.Bold);
            using var fBold = new Font("Segoe UI", 10F, FontStyle.Bold);
            using var fNorm = new Font("Segoe UI", 10F);

            float y = 40;
            e.Graphics.DrawString("PHIẾU CHỈ ĐỊNH CẬN LÂM SÀNG", fTitle, Brushes.Black, 60, y); y += 36;
            e.Graphics.DrawString($"Mã phiếu khám: {selected.AppointmentCode}    |    Ngày in: {DateTime.Now:dd/MM/yyyy HH:mm}", fNorm, Brushes.Black, 60, y); y += 24;
            e.Graphics.DrawString($"Bệnh nhân: {selected.PatientName} (Mã BN: {selected.PatientId})", fBold, Brushes.Black, 60, y); y += 24;
            e.Graphics.DrawString($"Bác sĩ chỉ định: {doctorName}", fNorm, Brushes.Black, 60, y); y += 32;

            e.Graphics.DrawString("Danh sách dịch vụ chỉ định:", fBold, Brushes.Black, 60, y); y += 24;
            foreach (var o in ordersOfVisit)
            {
                e.Graphics.DrawString($"• {o.ServiceName}  —  {o.ServicePrice:N0} VNĐ   {(string.IsNullOrWhiteSpace(o.Note) ? "" : $"({o.Note})")}", fNorm, Brushes.Black, 70, y);
                y += 22;
            }
            y += 14;
            e.Graphics.DrawString($"Tổng tiền dự kiến: {total:N0} VNĐ", fBold, Brushes.Black, 60, y);
            y += 28;
            e.Graphics.DrawString("Ghi chú: Vui lòng mang phiếu này sang quầy Thu ngân để đóng tạm ứng trước khi thực hiện CLS.", fNorm, Brushes.Gray, 60, y);
        };

        using var preview = new PrintPreviewDialog { Document = doc, Width = 800, Height = 600 };
        preview.ShowDialog(this);
    }

    private async Task OnEnterLabResultAsync()
    {
        if (_gridLabOrders.CurrentRow?.Tag is not DoctorLabOrderDto order)
        {
            MessageBox.Show(this, "Vui lòng chọn chỉ định cần nhập kết quả.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var dlg = new LabResultEditDialog(order);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        var res = await _doctorService.SaveLabResultAsync(_selectedDoctorAccountId, order.LabOrderId, dlg.ResultText, dlg.ResultFilePath);
        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Lỗi lưu kết quả", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        await RefreshAllTabsAsync();
    }

    private void OnOpenLabFile()
    {
        if (_gridLabOrders.CurrentRow?.Tag is not DoctorLabOrderDto order || string.IsNullOrWhiteSpace(order.ResultFilePath))
        {
            MessageBox.Show(this, "Chỉ định này chưa có tệp kết quả đính kèm.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(order.ResultFilePath) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Không mở được tệp: {ex.Message}", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task OnCompleteAfterLabsAsync()
    {
        if (_gridLabOrders.CurrentRow?.Tag is not DoctorLabOrderDto order)
        {
            MessageBox.Show(this, "Vui lòng chọn chỉ định đã có kết quả để chẩn đoán tiếp.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var dlg = new CompleteAfterLabsDialog(order, _medications);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        var res = await _doctorService.CompleteRecordAfterLabsAsync(new CompleteRecordAfterLabsRequest
        {
            MedicalRecordId = order.MedicalRecordId,
            DoctorId = _selectedDoctorId,
            PrimaryDiagnosisCode = dlg.IcdCode,
            PrimaryDiagnosisDesc = dlg.PrimaryDesc,
            SecondaryDiagnosis = dlg.SecondaryDesc,
            Conclusion = dlg.Conclusion,
            PrescriptionNote = dlg.RxNote,
            ReplaceExistingPrescriptions = dlg.ReplaceExistingPrescriptions,
            PrescriptionItems = dlg.PrescriptionItems,
            IpAddress = "127.0.0.1"
        });

        if (!res.IsSuccess)
        {
            MessageBox.Show(this, res.Error.Message, "Không thể chốt ca khám", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        MessageBox.Show(this, "Đã hoàn tất chẩn đoán cuối cùng và chốt ca khám!", "Hoàn tất", MessageBoxButtons.OK, MessageBoxIcon.Information);
        await RefreshAllTabsAsync();
    }
}
