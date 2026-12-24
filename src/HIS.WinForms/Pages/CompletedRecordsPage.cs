using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.WinForms.Controls;

namespace HIS.WinForms.Pages;

public sealed class CompletedRecordsPage : UserControl
{
    private readonly IDoctorService _doctorService;
    private readonly IDepartmentHeadService _headService;
    private readonly UserSession _session;

    private IReadOnlyList<DoctorListItemDto> _doctors = [];
    private IReadOnlyList<DoctorCompletedRecordDto> _allRecords = [];
    private int _selectedDoctorId;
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
                await _dbGate.RunAsync(LoadRecordsAsync);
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
        btnRefresh.Click += async (_, _) => await _dbGate.RunAsync(LoadRecordsAsync);

        topBar.Controls.AddRange([
            new Label { Text = "Bác sĩ:", AutoSize = true, Margin = new Padding(0, 7, 6, 0), Font = new Font("Segoe UI", 9F, FontStyle.Bold) },
            _cboDoctor,
            _txtSearch,
            btnRefresh
        ]);

        _gridRecords = UiHelpers.CreateGrid();
        _gridRecords.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "ID", FillWeight = 25 });
        _gridRecords.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Mã phiếu", FillWeight = 55 });
        _gridRecords.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Bệnh nhân", FillWeight = 85 });
        _gridRecords.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Triệu chứng", FillWeight = 95 });
        _gridRecords.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "ICD-10", FillWeight = 40 });
        _gridRecords.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Chẩn đoán chính", FillWeight = 100 });
        _gridRecords.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Kết luận", FillWeight = 100 });
        _gridRecords.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Hoàn tất", FillWeight = 60 });
        _gridRecords.CellDoubleClick += (_, _) =>
        {
            if (_gridRecords.CurrentRow?.Tag is not DoctorCompletedRecordDto r) return;
            MessageBox.Show(
                this,
                $"Mã phiếu: {r.AppointmentCode}\n" +
                $"Bệnh nhân: {r.PatientName}\n" +
                $"Triệu chứng: {r.Symptoms ?? "—"}\n" +
                $"ICD-10: {r.PrimaryDiagnosisCode ?? "—"}\n" +
                $"Chẩn đoán chính: {r.PrimaryDiagnosisDesc ?? "—"}\n" +
                $"Kết luận: {r.Conclusion ?? "—"}\n" +
                $"Hoàn tất lúc: {r.UpdatedAt:dd/MM/yyyy HH:mm}",
                $"Chi tiết bệnh án #{r.RecordId}",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        };

        var statusPanel = new Panel { Dock = DockStyle.Bottom, Height = 26, BackColor = Theme.Canvas };
        _lblStatus = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 8.5F),
            ForeColor = Theme.Muted,
            Text = "Đang tải..."
        };
        statusPanel.Controls.Add(_lblStatus);

        Controls.Add(_gridRecords);
        Controls.Add(statusPanel);
        Controls.Add(topBar);
        Controls.Add(header);

        Load += async (_, _) => await _dbGate.RunAsync(InitializeAsync);
    }

    private readonly UiDbGate _dbGate = new();

    private async Task InitializeAsync()
    {
        _isInitializing = true;
        try
        {
            if (_session.IsAdmin)
            {
                _doctors = await _doctorService.GetDoctorsAsync();
            }
            else if (_session.IsDepartmentHead)
            {
                var deptId = await _headService.ResolveDepartmentIdByAccountIdAsync(_session.AccountId);
                if (deptId <= 0)
                {
                    _doctors = [];
                    _cboDoctor.DataSource = _doctors.ToList();
                    _cboDoctor.Enabled = false;
                    _lblStatus.Text = "Tài khoản Trưởng khoa chưa được gán khoa phụ trách.";
                    _lblStatus.ForeColor = Theme.Red;
                    return;
                }
                _doctors = await _headService.GetDoctorsInDepartmentAsync(deptId);
            }
            else
            {
                var deptId = await _headService.ResolveDepartmentIdByAccountIdAsync(_session.AccountId);
                var allDoctors = deptId > 0
                    ? await _headService.GetDoctorsInDepartmentAsync(deptId)
                    : await _doctorService.GetDoctorsAsync();
                _doctors = allDoctors.Where(d => d.AccountId == _session.AccountId).ToList();
            }

            _cboDoctor.DisplayMember = "FullName";
            _cboDoctor.ValueMember = "Id";
            _cboDoctor.DataSource = _doctors.ToList();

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

            await LoadRecordsAsync();
        }
        catch (Exception ex)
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
        if (_selectedDoctorId <= 0)
        {
            _allRecords = [];
            BindFilteredRows();
            return;
        }

        try
        {
            _allRecords = await _doctorService.GetCompletedMedicalRecordsAsync(_selectedDoctorId);
            BindFilteredRows();
        }
        catch (Exception ex)
        {
            _lblStatus.Text = $"Lỗi tải hồ sơ bệnh án: {ex.Message}";
            _lblStatus.ForeColor = Theme.Red;
        }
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
