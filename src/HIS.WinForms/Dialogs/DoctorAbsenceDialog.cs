using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.DTOs;

namespace HIS.WinForms.Dialogs;

public class DoctorAbsenceDialog : Form
{
    private readonly ComboBox _cboDoctor;
    private readonly DateTimePicker _dtpDate;
    private readonly ComboBox _cboShift;
    private readonly ComboBox _cboType;
    private readonly TextBox _txtReason;
    private readonly RadioButton _radAutoBalance;
    private readonly RadioButton _radDesignate;
    private readonly ComboBox _cboReplacement;
    private readonly Label _lblImpactPreview;
    private readonly Button _btnSubmit;
    private readonly Button _btnCancel;

    public int SelectedDoctorId => _cboDoctor.SelectedValue is int id ? id : 0;
    public string SelectedDoctorName => _cboDoctor.Text;
    public DateOnly AbsenceDate => DateOnly.FromDateTime(_dtpDate.Value);
    public string SelectedShift => _cboShift.Text;
    public string AbsenceType => _cboType.Text;
    public string Reason => _txtReason.Text.Trim();
    public bool IsAutoBalance => _radAutoBalance.Checked;
    public int? ReplacementDoctorId => _radDesignate.Checked && _cboReplacement.SelectedValue is int repId ? repId : null;
    public string ReplacementDoctorName => _radDesignate.Checked ? _cboReplacement.Text : "Tự động phân bổ đều";

    public DoctorAbsenceDialog(IReadOnlyList<DoctorListItemDto> doctors, int? preselectedDoctorId = null)
    {
        Text = "Đăng ký ngoại lệ nghỉ ca & Điều chuyển bệnh nhân";
        Size = new Size(560, 620);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Color.White;
        Font = new Font("Segoe UI", 9.5F);

        int y = 20;

        // Bác sĩ xin nghỉ
        var lblDoc = new Label
        {
            Text = "Bác sĩ xin nghỉ *",
            Location = new Point(24, y),
            AutoSize = true,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            ForeColor = Color.FromArgb(23, 38, 59)
        };
        y += 24;

        _cboDoctor = new ComboBox
        {
            Location = new Point(24, y),
            Size = new Size(495, 28),
            DropDownStyle = ComboBoxStyle.DropDownList,
            DisplayMember = "FullName",
            ValueMember = "Id",
            DataSource = doctors.ToList()
        };
        if (preselectedDoctorId.HasValue)
        {
            _cboDoctor.SelectedValue = preselectedDoctorId.Value;
        }
        _cboDoctor.SelectedIndexChanged += (_, _) => UpdateImpactPreview();
        y += 40;

        // Ngày nghỉ và Ca trực (2 cột)
        var lblDate = new Label
        {
            Text = "Ngày nghỉ *",
            Location = new Point(24, y),
            AutoSize = true,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            ForeColor = Color.FromArgb(23, 38, 59)
        };

        var lblShift = new Label
        {
            Text = "Ca trực *",
            Location = new Point(280, y),
            AutoSize = true,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            ForeColor = Color.FromArgb(23, 38, 59)
        };
        y += 24;

        _dtpDate = new DateTimePicker
        {
            Location = new Point(24, y),
            Size = new Size(240, 28),
            Format = DateTimePickerFormat.Short,
            Value = DateTime.Today
        };

        _cboShift = new ComboBox
        {
            Location = new Point(280, y),
            Size = new Size(239, 28),
            DropDownStyle = ComboBoxStyle.DropDownList
        };
        _cboShift.Items.AddRange(new object[] { "Ca Sáng (07:30 - 11:30)", "Ca Chiều (13:30 - 17:00)", "Cả ngày (Sáng & Chiều)", "Ca Trực đêm (17:30 - 07:30)" });
        _cboShift.SelectedIndex = 0;
        _cboShift.SelectedIndexChanged += (_, _) => UpdateImpactPreview();
        y += 40;

        // Loại nghỉ
        var lblType = new Label
        {
            Text = "Lý do / Phân loại nghỉ *",
            Location = new Point(24, y),
            AutoSize = true,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            ForeColor = Color.FromArgb(23, 38, 59)
        };
        y += 24;

        _cboType = new ComboBox
        {
            Location = new Point(24, y),
            Size = new Size(495, 28),
            DropDownStyle = ComboBoxStyle.DropDownList
        };
        _cboType.Items.AddRange(new object[] {
            "Nghỉ phép năm (Có kế hoạch trước)",
            "Nghỉ ốm / Đột xuất (Khẩn cấp)",
            "Công tác / Hội chẩn tuyến ngoài",
            "Học tập / Đào tạo liên tục",
            "Việc gia đình có phép"
        });
        _cboType.SelectedIndex = 0;
        y += 40;

        // Lý do chi tiết
        var lblReason = new Label
        {
            Text = "Ghi chú chi tiết lý do",
            Location = new Point(24, y),
            AutoSize = true,
            ForeColor = Color.FromArgb(102, 117, 138)
        };
        y += 22;

        _txtReason = new TextBox
        {
            Location = new Point(24, y),
            Size = new Size(495, 48),
            Multiline = true
        };
        y += 60;

        // Phương án tái phân bổ bệnh nhân
        var grpPlan = new GroupBox
        {
            Text = " Phương án xử lý phiếu khám & Bệnh nhân trong ca ",
            Location = new Point(24, y),
            Size = new Size(495, 145),
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            ForeColor = Color.FromArgb(18, 53, 91)
        };

        _radAutoBalance = new RadioButton
        {
            Text = "Tự động phân bổ đều cho các BS cùng khoa có tải ít hơn (Khuyến nghị)",
            Location = new Point(16, 26),
            Size = new Size(465, 24),
            Checked = true,
            Font = new Font("Segoe UI", 9F),
            ForeColor = Color.FromArgb(23, 38, 59)
        };

        _radDesignate = new RadioButton
        {
            Text = "Chỉ định một Bác sĩ cụ thể trực thay thế toàn bộ ca:",
            Location = new Point(16, 56),
            Size = new Size(465, 24),
            Font = new Font("Segoe UI", 9F),
            ForeColor = Color.FromArgb(23, 38, 59)
        };

        _cboReplacement = new ComboBox
        {
            Location = new Point(36, 84),
            Size = new Size(440, 26),
            DropDownStyle = ComboBoxStyle.DropDownList,
            DisplayMember = "FullName",
            ValueMember = "Id",
            DataSource = doctors.ToList(),
            Enabled = false
        };

        _radDesignate.CheckedChanged += (_, _) =>
        {
            _cboReplacement.Enabled = _radDesignate.Checked;
            UpdateImpactPreview();
        };

        grpPlan.Controls.Add(_radAutoBalance);
        grpPlan.Controls.Add(_radDesignate);
        grpPlan.Controls.Add(_cboReplacement);
        y += 155;

        // Panel Preview tác động
        var pnlPreview = new Panel
        {
            Location = new Point(24, y),
            Size = new Size(495, 52),
            BackColor = Color.FromArgb(232, 242, 253),
            Padding = new Padding(10)
        };

        _lblImpactPreview = new Label
        {
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 8.5F, FontStyle.Italic),
            ForeColor = Color.FromArgb(22, 102, 177),
            Text = "ℹ Dự kiến có khoảng 12 - 16 phiếu khám sẽ được tự động đổi sang Bác sĩ khác và cập nhật lại số phòng khám tương ứng."
        };
        pnlPreview.Controls.Add(_lblImpactPreview);
        y += 62;

        // Buttons
        _btnSubmit = new Button
        {
            Text = "Xác nhận báo nghỉ",
            Location = new Point(265, y),
            Size = new Size(150, 36),
            BackColor = Color.FromArgb(22, 102, 177),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        _btnSubmit.FlatAppearance.BorderSize = 0;
        _btnSubmit.Click += OnSubmit;

        _btnCancel = new Button
        {
            Text = "Hủy bỏ",
            Location = new Point(425, y),
            Size = new Size(94, 36),
            BackColor = Color.FromArgb(238, 242, 246),
            ForeColor = Color.FromArgb(40, 54, 74),
            FlatStyle = FlatStyle.Flat,
            Cursor = Cursors.Hand
        };
        _btnCancel.FlatAppearance.BorderSize = 0;
        _btnCancel.Click += (_, _) => DialogResult = DialogResult.Cancel;

        Controls.Add(lblDoc);
        Controls.Add(_cboDoctor);
        Controls.Add(lblDate);
        Controls.Add(_dtpDate);
        Controls.Add(lblShift);
        Controls.Add(_cboShift);
        Controls.Add(lblType);
        Controls.Add(_cboType);
        Controls.Add(lblReason);
        Controls.Add(_txtReason);
        Controls.Add(grpPlan);
        Controls.Add(pnlPreview);
        Controls.Add(_btnSubmit);
        Controls.Add(_btnCancel);

        AcceptButton = _btnSubmit;
        CancelButton = _btnCancel;

        UpdateImpactPreview();
    }

    private void UpdateImpactPreview()
    {
        string docName = _cboDoctor.Text;
        if (string.IsNullOrWhiteSpace(docName)) return;

        if (_radAutoBalance.Checked)
        {
            _lblImpactPreview.Text = $"ℹ Toàn bộ phiếu khám ca {SelectedShift} của {docName} sẽ được chia đều sang các bác sĩ cùng khoa đang còn chỗ trống. Số phòng khám trên phiếu của bệnh nhân sẽ được cập nhật đồng bộ.";
        }
        else
        {
            _lblImpactPreview.Text = $"ℹ Toàn bộ phiếu khám ca {SelectedShift} của {docName} sẽ được chuyển giao toàn bộ sang {_cboReplacement.Text}. Phòng khám sẽ chuyển về phòng của bác sĩ thay thế.";
        }
    }

    private void OnSubmit(object? sender, EventArgs e)
    {
        if (_radDesignate.Checked && SelectedDoctorId == (_cboReplacement.SelectedValue is int repId ? repId : 0))
        {
            MessageBox.Show("Bác sĩ trực thay không được trùng với bác sĩ xin nghỉ.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        DialogResult = DialogResult.OK;
    }
}
