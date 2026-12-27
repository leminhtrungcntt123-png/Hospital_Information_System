using HIS.WinForms.Infrastructure;
using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.WinForms.Controls;

namespace HIS.WinForms.Pages;

public sealed class CompletedRecordsPage : OperationPage
{
    private readonly IDoctorService _doctorService;
    private readonly IDepartmentHeadService _headService;
    private readonly UserSession _session;

    private IReadOnlyList<DoctorListItemDto> _doctors = [];
    private IReadOnlyList<DoctorCompletedRecordDto> _allRecords = [];
    private int _selectedDoctorId;
    private int? _departmentId;
    private bool _isInitializing;

    private readonly ComboBox _cboDoctor;
    private readonly TextBox _txtSearch;
    private readonly DataGridView _gridRecords;
    private readonly Label _lblStatus;

    public CompletedRecordsPage(
        IDoctorService doctorService,
        IDepartmentHeadService headService,
        UserSession session)
    {
        _doctorService = doctorService;
        _headService = headService;
        _session = session;
        _lblStatus = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 8.5F),
            ForeColor = Theme.Muted,
            Text = "Đang tải..."
        };


        Dock = DockStyle.Fill;
        BackColor = Theme.Canvas;
        Padding = new Padding(24, 16, 24, 14);

        var header = UiHelpers.CreatePageHeader(
            "Hồ sơ bệnh án đã hoàn tất",
            "Tra cứu danh sách bệnh án đã hoàn tất theo bác sĩ trong phạm vi quyền phụ trách.");

        var topBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 44,
            BackColor = Theme.Canvas,
            Padding = new Padding(0, 6, 0, 6),
            WrapContents = false
        };

        _cboDoctor = new ComboBox
        {
            Width = 230,
            DropDownStyle = ComboBoxStyle.DropDownList,
            Font = new Font("Segoe UI", 9F),
            Enabled = _session.IsAdmin || _session.IsDepartmentHead,
            Margin = new Padding(0, 2, 10, 0)
        };
        _cboDoctor.SelectedIndexChanged += async (_, _) =>
        {
            if (_isInitializing) return;
            if (_cboDoctor.SelectedItem is DoctorListItemDto d)
            {
                _selectedDoctorId = d.Id;
                await RunPageAsync(LoadRecordsAsync, _lblStatus);
            }
        };

        _txtSearch = new TextBox
        {
            Width = 260,
            Font = new Font("Segoe UI", 9F),
            PlaceholderText = "Tìm mã phiếu, bệnh nhân, ICD-10, chẩn đoán...",
            Margin = new Padding(0, 2, 8, 0)
        };
        _txtSearch.TextChanged += (_, _) => BindFilteredRows();

        var btnRefresh = UiHelpers.CreateButton("Làm mới", Theme.Surface, Theme.Navy, 95, 29);
        btnRefresh.Click += async (_, _) => await RunPageAsync(LoadRecordsAsync, _lblStatus);

        _gridRecords = UiHelpers.CreateGrid();
        var btnViewDetail = UiHelpers.CreateButton("Xem chi tiết hồ sơ & KQ CLS", Theme.Blue, Color.White, 210, 29);
        btnViewDetail.Click += async (_, _) =>
        {
            if (_gridRecords.CurrentRow?.Tag is DoctorCompletedRecordDto r)
            {
                await RunPageAsync(() => OpenRecordDetailAsync(r.RecordId), _lblStatus);
            }
        };

        topBar.Controls.AddRange([
            new Label { Text = "Bác sĩ:", AutoSize = true, Margin = new Padding(0, 7, 6, 0), Font = new Font("Segoe UI", 9F, FontStyle.Bold) },
            _cboDoctor,
            _txtSearch,
            btnRefresh,
            btnViewDetail
        ]);

        _gridRecords.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "ID", FillWeight = 25 });
        _gridRecords.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Mã phiếu", FillWeight = 55 });
        _gridRecords.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Bệnh nhân", FillWeight = 85 });
        _gridRecords.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Triệu chứng", FillWeight = 95 });
        _gridRecords.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "ICD-10", FillWeight = 40 });
        _gridRecords.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Chẩn đoán chính", FillWeight = 100 });
        _gridRecords.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Kết luận", FillWeight = 100 });
        _gridRecords.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Hoàn tất", FillWeight = 60 });
        _gridRecords.CellDoubleClick += async (_, _) =>
        {
            if (_gridRecords.CurrentRow?.Tag is not DoctorCompletedRecordDto r) return;
            await RunPageAsync(() => OpenRecordDetailAsync(r.RecordId), _lblStatus);
        };

        var statusPanel = new Panel { Dock = DockStyle.Bottom, Height = 26, BackColor = Theme.Canvas };
        statusPanel.Controls.Add(_lblStatus);

        Controls.Add(_gridRecords);
        Controls.Add(statusPanel);
        Controls.Add(topBar);
        Controls.Add(header);

        Load += async (_, _) => await RunPageAsync(InitializeAsync, _lblStatus);
    }

    private async Task InitializeAsync()
    {
        _isInitializing = true;
        try
        {
            if (_session.IsAdmin)
            {
                var list = new List<DoctorListItemDto> { new(0, "-- Tất cả bác sĩ --", "", "", "") };
                list.AddRange(await CurrentAsync(Service(_doctorService).GetDoctorsAsync(cancellationToken: ReadToken)));
                _doctors = list;
            }
            else if (_session.IsDepartmentHead)
            {
                var deptId = await CurrentAsync(Service(_headService).ResolveDepartmentIdByAccountIdAsync(_session.AccountId, ct: ReadToken));
                if (deptId <= 0)
                {
                    _doctors = [];
                    _cboDoctor.DataSource = _doctors.ToList();
                    _cboDoctor.Enabled = false;
                    _lblStatus.Text = "Tài khoản Trưởng khoa chưa được gán khoa phụ trách.";
                    _lblStatus.ForeColor = Theme.Red;
                    return;
                }
                _departmentId = deptId;
                var list = new List<DoctorListItemDto> { new(0, "-- Tất cả bác sĩ trong khoa --", "", "", "") };
                list.AddRange(await CurrentAsync(Service(_headService).GetDoctorsInDepartmentAsync(deptId, ct: ReadToken)));
                _doctors = list;
            }
            else
            {
                var deptId = await CurrentAsync(Service(_headService).ResolveDepartmentIdByAccountIdAsync(_session.AccountId, ct: ReadToken));
                var allDoctors = deptId > 0
                    ? await CurrentAsync(Service(_headService).GetDoctorsInDepartmentAsync(deptId, ct: ReadToken))
                    : await CurrentAsync(Service(_doctorService).GetDoctorsAsync(cancellationToken: ReadToken));
                _doctors = allDoctors.Where(d => d.AccountId == _session.AccountId).ToList();
            }

            _cboDoctor.DisplayMember = "FullName";
            _cboDoctor.ValueMember = "Id";
            _cboDoctor.DataSource = _doctors.ToList();

            if (_session.IsDepartmentHead || _session.IsAdmin)
            {
                _selectedDoctorId = 0;
                if (_doctors.Count > 0) _cboDoctor.SelectedIndex = 0;
            }
            else
            {
                var mine = _doctors.FirstOrDefault(d => d.AccountId == _session.AccountId) ?? _doctors.FirstOrDefault();
                if (mine != null)
                {
                    _cboDoctor.SelectedItem = mine;
                    _selectedDoctorId = mine.Id;
                }
                else
                {
                    _selectedDoctorId = 0;
                }
            }

            await LoadRecordsAsync();
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
        {
            _lblStatus.Text = $"Lỗi tải hồ sơ bệnh án: {ex.Message}";
            _lblStatus.ForeColor = Theme.Red;
        }
        finally
        {
            _isInitializing = false;
        }
    }

    private async Task LoadRecordsAsync()
    {
        if (_selectedDoctorId <= 0 && !_session.IsDepartmentHead && !_session.IsAdmin)
        {
            _allRecords = [];
            BindFilteredRows();
            return;
        }

        try
        {
            _allRecords = await CurrentAsync(Service(_doctorService).GetCompletedMedicalRecordsAsync(_selectedDoctorId, _departmentId, cancellationToken: ReadToken));
            BindFilteredRows();
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
        {
            _lblStatus.Text = $"Lỗi tải hồ sơ bệnh án: {ex.Message}";
            _lblStatus.ForeColor = Theme.Red;
        }
    }

    private async Task OpenRecordDetailAsync(int recordId)
    {
        var detail = await CurrentAsync(Service(_doctorService).GetMedicalRecordDetailAsync(recordId, cancellationToken: ReadToken));
        if (detail == null)
        {
            MessageBox.Show(this, "Không tìm thấy chi tiết hồ sơ bệnh án.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        using var dlg = new Form
        {
            Text = $"Hồ sơ bệnh án #{detail.RecordId} — {detail.PatientName} ({detail.AppointmentCode})",
            Size = new Size(1180, 720),
            StartPosition = FormStartPosition.CenterParent,
            BackColor = Theme.Canvas
        };

        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            SplitterWidth = 6
        };
        bool sized = false;
        split.SizeChanged += (_, _) =>
        {
            if (sized || split.Width < 700) return;
            sized = true;
            split.Panel1MinSize = 350;
            split.Panel2MinSize = 350;
            split.SplitterDistance = Math.Clamp((int)(split.Width * 0.52), 420, 720);
        };

        var labViewer = new LabResultsViewerControl();
        labViewer.BindLabOrders(
            detail.LabOrders,
            $"Kết quả cận lâm sàng ({detail.LabOrders.Count} chỉ định)");
        split.Panel1.Controls.Add(labViewer);

        var rightPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Padding = new Padding(14), AutoScroll = true };
        var rightStack = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, RowCount = 5 };
        rightStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        rightStack.Controls.Add(new Label
        {
            Text = $"Hồ sơ khám & Chẩn đoán cuối — {detail.PatientName}",
            AutoSize = true,
            Font = new Font("Segoe UI", 11F, FontStyle.Bold),
            ForeColor = Theme.Navy,
            Margin = new Padding(0, 0, 0, 8)
        }, 0, 0);

        var txtSummary = new TextBox
        {
            Dock = DockStyle.Top,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Height = 200,
            BackColor = Theme.Canvas,
            Font = new Font("Segoe UI", 9.5F),
            Text =
                $"Mã phiếu: {detail.AppointmentCode}  |  BS khám: {detail.DoctorName}\r\n" +
                $"Ngày sinh: {detail.PatientDateOfBirth:dd/MM/yyyy}  |  Giới tính: {detail.PatientGender ?? "—"}\r\n" +
                $"Triệu chứng: {detail.Symptoms ?? "—"}\r\n" +
                $"Khám lâm sàng: {detail.ClinicalExamination ?? "—"}\r\n" +
                $"ICD-10: {detail.PrimaryDiagnosisCode ?? "—"}  |  Chẩn đoán chính: {detail.PrimaryDiagnosisDesc ?? "—"}\r\n" +
                $"Chẩn đoán phụ: {detail.SecondaryDiagnosis ?? "—"}\r\n" +
                $"Kết luận cuối cùng: {detail.Conclusion ?? "—"}\r\n" +
                $"Hoàn tất lúc: {detail.UpdatedAt:dd/MM/yyyy HH:mm}"
        };
        rightStack.Controls.Add(txtSummary, 0, 1);

        rightStack.Controls.Add(new Label
        {
            Text = $"Đơn thuốc đã kê ({detail.PrescriptionItems.Count} loại)" +
                   (string.IsNullOrWhiteSpace(detail.PrescriptionNote) ? "" : $" — Lời dặn: {detail.PrescriptionNote}"),
            AutoSize = true,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            ForeColor = Theme.Green,
            Margin = new Padding(0, 12, 0, 6)
        }, 0, 2);

        var gridRx = UiHelpers.CreateGrid();
        gridRx.Dock = DockStyle.Top;
        gridRx.ReadOnly = true;
        gridRx.Height = 240;
        gridRx.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(DoctorRecordPrescriptionItemDto.MedicationName), HeaderText = "Thuốc", FillWeight = 36 });
        gridRx.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(DoctorRecordPrescriptionItemDto.Unit), HeaderText = "ĐVT", FillWeight = 14 });
        gridRx.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(DoctorRecordPrescriptionItemDto.Quantity), HeaderText = "SL", FillWeight = 10 });
        gridRx.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(DoctorRecordPrescriptionItemDto.Dosage), HeaderText = "Liều dùng", FillWeight = 20 });
        gridRx.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(DoctorRecordPrescriptionItemDto.UsageInstructions), HeaderText = "Cách dùng", FillWeight = 20 });
        gridRx.DataSource = detail.PrescriptionItems.ToList();
        rightStack.Controls.Add(gridRx, 0, 3);

        rightPanel.Controls.Add(rightStack);
        split.Panel2.Controls.Add(rightPanel);
        dlg.Controls.Add(split);
        dlg.ShowDialog(this);
    }

    private void BindFilteredRows()
    {
        var kw = _txtSearch.Text.Trim();
        var filtered = string.IsNullOrWhiteSpace(kw)
            ? _allRecords
            : _allRecords.Where(r =>
                r.AppointmentCode.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                r.PatientName.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                (r.PrimaryDiagnosisCode?.Contains(kw, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (r.PrimaryDiagnosisDesc?.Contains(kw, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (r.Symptoms?.Contains(kw, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (r.Conclusion?.Contains(kw, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();

        _gridRecords.Rows.Clear();
        foreach (var r in filtered)
        {
            var row = new DataGridViewRow { Tag = r };
            row.CreateCells(
                _gridRecords,
                r.RecordId,
                r.AppointmentCode,
                r.PatientName,
                r.Symptoms ?? "—",
                r.PrimaryDiagnosisCode ?? "—",
                r.PrimaryDiagnosisDesc ?? "—",
                r.Conclusion ?? "—",
                r.UpdatedAt.ToString("dd/MM HH:mm"));
            _gridRecords.Rows.Add(row);
        }

        _lblStatus.Text = $"Hiển thị {filtered.Count}/{_allRecords.Count} hồ sơ bệnh án đã hoàn tất.";
        _lblStatus.ForeColor = Theme.Green;
    }
}
