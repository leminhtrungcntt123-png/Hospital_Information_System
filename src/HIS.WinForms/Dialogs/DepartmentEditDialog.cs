using System.Drawing;
using System.Windows.Forms;

namespace HIS.WinForms.Dialogs;

public class DepartmentEditDialog : Form
{
    private readonly TextBox _txtName;
    private readonly TextBox _txtDescription;
    private readonly Button _btnSave;
    private readonly Button _btnCancel;

    public string DepartmentName => _txtName.Text.Trim();
    public string Description => _txtDescription.Text.Trim();

    public DepartmentEditDialog(string? name = null, string? description = null, bool isEdit = false)
    {
        Text = isEdit ? "Chỉnh sửa khoa/phòng" : "Thêm khoa/phòng mới";
        Size = new Size(460, 310);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Color.White;
        Font = new Font("Segoe UI", 9.5F);

        var lblName = new Label
        {
            Text = "Tên khoa/phòng *",
            Location = new Point(24, 20),
            AutoSize = true,
            ForeColor = Color.FromArgb(23, 38, 59),
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold)
        };

        _txtName = new TextBox
        {
            Location = new Point(24, 46),
            Size = new Size(396, 28),
            Text = name ?? string.Empty
        };

        var lblDescription = new Label
        {
            Text = "Mô tả",
            Location = new Point(24, 88),
            AutoSize = true,
            ForeColor = Color.FromArgb(23, 38, 59),
            Font = new Font("Segoe UI", 9.5F, FontStyle.Bold)
        };

        _txtDescription = new TextBox
        {
            Location = new Point(24, 114),
            Size = new Size(396, 75),
            Multiline = true,
            Text = description ?? string.Empty
        };

        var buttonPanel = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 60,
            BackColor = Color.FromArgb(245, 247, 250)
        };

        _btnSave = new Button
        {
            Text = "Lưu",
            DialogResult = DialogResult.OK,
            Location = new Point(195, 13)
        };
        UiHelper.ApplyButtonStyle(_btnSave, ClassicButtonVariant.Primary, AppIcons.Act_Save, 34, 105);
        _btnSave.Click += (s, e) =>
        {
            if (string.IsNullOrWhiteSpace(_txtName.Text))
            {
                MessageBox.Show("Vui lòng nhập tên khoa/phòng.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                DialogResult = DialogResult.None;
                _txtName.Focus();
            }
        };

        _btnCancel = new Button
        {
            Text = "Hủy",
            DialogResult = DialogResult.Cancel,
            Location = new Point(310, 13)
        };
        UiHelper.ApplyButtonStyle(_btnCancel, ClassicButtonVariant.Default, AppIcons.Act_Reject, 34, 105);

        buttonPanel.Controls.Add(_btnSave);
        buttonPanel.Controls.Add(_btnCancel);

        Controls.Add(lblName);
        Controls.Add(_txtName);
        Controls.Add(lblDescription);
        Controls.Add(_txtDescription);
        Controls.Add(buttonPanel);

        AcceptButton = _btnSave;
        CancelButton = _btnCancel;
    }
}
