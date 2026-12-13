using System.Drawing;
using System.Windows.Forms;

namespace HIS.WinForms.Pages;

partial class DoctorPage
{
    private System.ComponentModel.IContainer components = null;

    protected override void Dispose(bool disposing)
    {
        if (disposing && (components != null))
        {
            components.Dispose();
        }
        base.Dispose(disposing);
    }

    #region Component Designer generated code

    private void InitializeComponent()
    {
        DataGridViewCellStyle dataGridViewCellStyle8 = new DataGridViewCellStyle();
        DataGridViewCellStyle dataGridViewCellStyle9 = new DataGridViewCellStyle();
        DataGridViewCellStyle dataGridViewCellStyle10 = new DataGridViewCellStyle();
        DataGridViewCellStyle dataGridViewCellStyle11 = new DataGridViewCellStyle();
        DataGridViewCellStyle dataGridViewCellStyle12 = new DataGridViewCellStyle();
        DataGridViewCellStyle dataGridViewCellStyle13 = new DataGridViewCellStyle();
        DataGridViewCellStyle dataGridViewCellStyle14 = new DataGridViewCellStyle();
        headerPanel = new Panel();
        lblTitle = new Label();
        toolbar = new FlowLayoutPanel();
        lblDeptFilter = new Label();
        _cboDepartment = new ComboBox();
        _txtSearch = new TextBox();
        pnlWeekNav = new FlowLayoutPanel();
        _btnPrevWeek = new Button();
        _lblWeekDisplay = new Label();
        _btnNextWeek = new Button();
        _btnRegisterAbsence = new Button();
        _btnRequestSwap = new Button();
        _btnRefresh = new Button();
        _tabControl = new TabControl();
        tabSchedule = new TabPage();
        splitSchedule = new SplitContainer();
        _gridDoctorsMaster = new DataGridView();
        colDocId = new DataGridViewTextBoxColumn();
        colDocName = new DataGridViewTextBoxColumn();
        colDocDept = new DataGridViewTextBoxColumn();
        colDocSpecialty = new DataGridViewTextBoxColumn();
        pnlMasterHeader = new Panel();
        lblMasterTitle = new Label();
        _gridScheduleMatrix = new DataGridView();
        matrixToolbar = new FlowLayoutPanel();
        _btnActionAbsenceForShift = new Button();
        _btnActionSwapForShift = new Button();
        _btnActionViewPatients = new Button();
        pnlDetailHeader = new Panel();
        _lblSelectedDoctorHeader = new Label();
        _lblDoctorWorkloadBadge = new Label();
        tabAbsence = new TabPage();
        splitAbsence = new SplitContainer();
        _gridAbsences = new DataGridView();
        colAbsCode = new DataGridViewTextBoxColumn();
        colAbsDate = new DataGridViewTextBoxColumn();
        colAbsShift = new DataGridViewTextBoxColumn();
        colAbsDoctor = new DataGridViewTextBoxColumn();
        colAbsDept = new DataGridViewTextBoxColumn();
        colAbsType = new DataGridViewTextBoxColumn();
        colAbsPlan = new DataGridViewTextBoxColumn();
        colAbsStatus = new DataGridViewTextBoxColumn();
        colAbsApprover = new DataGridViewTextBoxColumn();
        pnlAbsenceHeader = new Panel();
        lblAbsenceTitle = new Label();
        _gridReallocatedPatients = new DataGridView();
        colPatTicket = new DataGridViewTextBoxColumn();
        colPatName = new DataGridViewTextBoxColumn();
        colPatOldDoc = new DataGridViewTextBoxColumn();
        colPatNewDoc = new DataGridViewTextBoxColumn();
        colPatTime = new DataGridViewTextBoxColumn();
        colPatStatus = new DataGridViewTextBoxColumn();
        pnlReallocHeader = new Panel();
        lblReallocTitle = new Label();
        tabSwap = new TabPage();
        _gridShiftSwaps = new DataGridView();
        colSwapCode = new DataGridViewTextBoxColumn();
        colSwapDocA = new DataGridViewTextBoxColumn();
        colSwapShiftA = new DataGridViewTextBoxColumn();
        colSwapDocB = new DataGridViewTextBoxColumn();
        colSwapShiftB = new DataGridViewTextBoxColumn();
        colSwapReason = new DataGridViewTextBoxColumn();
        colSwapStatus = new DataGridViewTextBoxColumn();
        pnlSwapHeader = new Panel();
        lblSwapTitle = new Label();
        _btnApproveSwap = new Button();
        _btnRejectSwap = new Button();
        statusPanel = new Panel();
        _statusLabel = new Label();
        headerPanel.SuspendLayout();
        toolbar.SuspendLayout();
        pnlWeekNav.SuspendLayout();
        _tabControl.SuspendLayout();
        tabSchedule.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)splitSchedule).BeginInit();
        splitSchedule.Panel1.SuspendLayout();
        splitSchedule.Panel2.SuspendLayout();
        splitSchedule.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)_gridDoctorsMaster).BeginInit();
        pnlMasterHeader.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)_gridScheduleMatrix).BeginInit();
        matrixToolbar.SuspendLayout();
        pnlDetailHeader.SuspendLayout();
        tabAbsence.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)splitAbsence).BeginInit();
        splitAbsence.Panel1.SuspendLayout();
        splitAbsence.Panel2.SuspendLayout();
        splitAbsence.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)_gridAbsences).BeginInit();
        pnlAbsenceHeader.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)_gridReallocatedPatients).BeginInit();
        pnlReallocHeader.SuspendLayout();
        tabSwap.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)_gridShiftSwaps).BeginInit();
        pnlSwapHeader.SuspendLayout();
        statusPanel.SuspendLayout();
        SuspendLayout();
        // 
        // headerPanel
        // 
        headerPanel.BackColor = Color.FromArgb(245, 247, 250);
        headerPanel.Controls.Add(lblTitle);
        headerPanel.Dock = DockStyle.Top;
        headerPanel.Location = new Point(32, 24);
        headerPanel.Name = "headerPanel";
        headerPanel.Size = new Size(1136, 72);
        headerPanel.TabIndex = 0;
        // 
        // lblTitle
        // 
        lblTitle.AutoSize = true;
        lblTitle.Font = new Font("Segoe UI", 20F, FontStyle.Bold);
        lblTitle.ForeColor = Color.FromArgb(23, 38, 59);
        lblTitle.Location = new Point(16, 10);
        lblTitle.Name = "lblTitle";
        lblTitle.Size = new Size(427, 46);
        lblTitle.TabIndex = 0;
        lblTitle.Text = "Quản lý Bác sĩ & Lịch trực";
        lblTitle.UseMnemonic = false;
        // 
        // toolbar
        // 
        toolbar.AutoSize = true;
        toolbar.BackColor = Color.FromArgb(245, 247, 250);
        toolbar.Controls.Add(lblDeptFilter);
        toolbar.Controls.Add(_cboDepartment);
        toolbar.Controls.Add(_txtSearch);
        toolbar.Controls.Add(pnlWeekNav);
        toolbar.Controls.Add(_btnRegisterAbsence);
        toolbar.Controls.Add(_btnRequestSwap);
        toolbar.Controls.Add(_btnRefresh);
        toolbar.Dock = DockStyle.Top;
        toolbar.Location = new Point(32, 96);
        toolbar.Name = "toolbar";
        toolbar.Padding = new Padding(0, 8, 0, 10);
        toolbar.Size = new Size(1136, 54);
        toolbar.TabIndex = 1;
        // 
        // lblDeptFilter
        // 
        lblDeptFilter.AutoSize = true;
        lblDeptFilter.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        lblDeptFilter.ForeColor = Color.FromArgb(23, 38, 59);
        lblDeptFilter.Location = new Point(0, 15);
        lblDeptFilter.Margin = new Padding(0, 7, 6, 0);
        lblDeptFilter.Name = "lblDeptFilter";
        lblDeptFilter.Size = new Size(49, 20);
        lblDeptFilter.TabIndex = 0;
        lblDeptFilter.Text = "Khoa:";
        // 
        // _cboDepartment
        // 
        _cboDepartment.DropDownStyle = ComboBoxStyle.DropDownList;
        _cboDepartment.Font = new Font("Segoe UI", 9F);
        _cboDepartment.Location = new Point(55, 11);
        _cboDepartment.Margin = new Padding(0, 3, 10, 3);
        _cboDepartment.Name = "_cboDepartment";
        _cboDepartment.Size = new Size(180, 28);
        _cboDepartment.TabIndex = 1;
        // 
        // _txtSearch
        // 
        _txtSearch.Font = new Font("Segoe UI", 9F);
        _txtSearch.Location = new Point(245, 11);
        _txtSearch.Margin = new Padding(0, 3, 10, 3);
        _txtSearch.Name = "_txtSearch";
        _txtSearch.PlaceholderText = "Tìm theo tên, CCHN...";
        _txtSearch.Size = new Size(170, 27);
        _txtSearch.TabIndex = 2;
        // 
        // pnlWeekNav
        // 
        pnlWeekNav.AutoSize = true;
        pnlWeekNav.Controls.Add(_btnPrevWeek);
        pnlWeekNav.Controls.Add(_lblWeekDisplay);
        pnlWeekNav.Controls.Add(_btnNextWeek);
        pnlWeekNav.Location = new Point(425, 8);
        pnlWeekNav.Margin = new Padding(0, 0, 12, 0);
        pnlWeekNav.Name = "pnlWeekNav";
        pnlWeekNav.Size = new Size(248, 34);
        pnlWeekNav.TabIndex = 3;
        pnlWeekNav.WrapContents = false;
        // 
        // _btnPrevWeek
        // 
        _btnPrevWeek.Cursor = Cursors.Hand;
        _btnPrevWeek.FlatStyle = FlatStyle.Flat;
        _btnPrevWeek.Font = new Font("Segoe UI", 8F);
        _btnPrevWeek.Location = new Point(0, 3);
        _btnPrevWeek.Margin = new Padding(0, 3, 4, 3);
        _btnPrevWeek.Name = "_btnPrevWeek";
        _btnPrevWeek.Size = new Size(32, 28);
        _btnPrevWeek.TabIndex = 0;
        _btnPrevWeek.Text = "◀";
        _btnPrevWeek.UseVisualStyleBackColor = true;
        // 
        // _lblWeekDisplay
        // 
        _lblWeekDisplay.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        _lblWeekDisplay.ForeColor = Color.FromArgb(18, 53, 91);
        _lblWeekDisplay.Location = new Point(40, 6);
        _lblWeekDisplay.Margin = new Padding(4, 6, 4, 0);
        _lblWeekDisplay.Name = "_lblWeekDisplay";
        _lblWeekDisplay.Size = new Size(168, 23);
        _lblWeekDisplay.TabIndex = 1;
        _lblWeekDisplay.Text = "Tuần 44: 27/10 - 02/11";
        _lblWeekDisplay.TextAlign = ContentAlignment.MiddleCenter;
        // 
        // _btnNextWeek
        // 
        _btnNextWeek.Cursor = Cursors.Hand;
        _btnNextWeek.FlatStyle = FlatStyle.Flat;
        _btnNextWeek.Font = new Font("Segoe UI", 8F);
        _btnNextWeek.Location = new Point(216, 3);
        _btnNextWeek.Margin = new Padding(4, 3, 0, 3);
        _btnNextWeek.Name = "_btnNextWeek";
        _btnNextWeek.Size = new Size(32, 28);
        _btnNextWeek.TabIndex = 2;
        _btnNextWeek.Text = "▶";
        _btnNextWeek.UseVisualStyleBackColor = true;
        // 
        // _btnRegisterAbsence
        // 
        _btnRegisterAbsence.AutoSize = true;
        _btnRegisterAbsence.BackColor = Color.FromArgb(176, 107, 8);
        _btnRegisterAbsence.Cursor = Cursors.Hand;
        _btnRegisterAbsence.FlatAppearance.BorderSize = 0;
        _btnRegisterAbsence.FlatStyle = FlatStyle.Flat;
        _btnRegisterAbsence.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        _btnRegisterAbsence.ForeColor = Color.White;
        _btnRegisterAbsence.Location = new Point(685, 10);
        _btnRegisterAbsence.Margin = new Padding(0, 2, 8, 2);
        _btnRegisterAbsence.Name = "_btnRegisterAbsence";
        _btnRegisterAbsence.Padding = new Padding(12, 0, 12, 0);
        _btnRegisterAbsence.Size = new Size(172, 30);
        _btnRegisterAbsence.TabIndex = 4;
        _btnRegisterAbsence.Text = "+ Báo vắng / Nghỉ";
        _btnRegisterAbsence.UseVisualStyleBackColor = false;
        // 
        // _btnRequestSwap
        // 
        _btnRequestSwap.AutoSize = true;
        _btnRequestSwap.BackColor = Color.FromArgb(22, 102, 177);
        _btnRequestSwap.Cursor = Cursors.Hand;
        _btnRequestSwap.FlatAppearance.BorderSize = 0;
        _btnRequestSwap.FlatStyle = FlatStyle.Flat;
        _btnRequestSwap.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        _btnRequestSwap.ForeColor = Color.White;
        _btnRequestSwap.Location = new Point(865, 10);
        _btnRequestSwap.Margin = new Padding(0, 2, 8, 2);
        _btnRequestSwap.Name = "_btnRequestSwap";
        _btnRequestSwap.Padding = new Padding(12, 0, 12, 0);
        _btnRequestSwap.Size = new Size(138, 30);
        _btnRequestSwap.TabIndex = 5;
        _btnRequestSwap.Text = "⇄ Đổi ca trực";
        _btnRequestSwap.UseVisualStyleBackColor = false;
        // 
        // _btnRefresh
        // 
        _btnRefresh.AutoSize = true;
        _btnRefresh.BackColor = Color.White;
        _btnRefresh.Cursor = Cursors.Hand;
        _btnRefresh.FlatAppearance.BorderColor = Color.FromArgb(212, 219, 228);
        _btnRefresh.FlatStyle = FlatStyle.Flat;
        _btnRefresh.Font = new Font("Segoe UI", 9F);
        _btnRefresh.ForeColor = Color.FromArgb(23, 38, 59);
        _btnRefresh.Location = new Point(1011, 10);
        _btnRefresh.Margin = new Padding(0, 2, 0, 2);
        _btnRefresh.Name = "_btnRefresh";
        _btnRefresh.Padding = new Padding(10, 0, 10, 0);
        _btnRefresh.Size = new Size(116, 32);
        _btnRefresh.TabIndex = 6;
        _btnRefresh.Text = "↻ Làm mới";
        _btnRefresh.UseVisualStyleBackColor = false;
        // 
        // _tabControl
        // 
        _tabControl.Controls.Add(tabSchedule);
        _tabControl.Controls.Add(tabAbsence);
        _tabControl.Controls.Add(tabSwap);
        _tabControl.Dock = DockStyle.Fill;
        _tabControl.Font = new Font("Segoe UI", 9.5F);
        _tabControl.Location = new Point(32, 150);
        _tabControl.Name = "_tabControl";
        _tabControl.Padding = new Point(16, 6);
        _tabControl.SelectedIndex = 0;
        _tabControl.Size = new Size(1136, 518);
        _tabControl.TabIndex = 2;
        // 
        // tabSchedule
        // 
        tabSchedule.BackColor = Color.FromArgb(245, 247, 250);
        tabSchedule.Controls.Add(splitSchedule);
        tabSchedule.Location = new Point(4, 36);
        tabSchedule.Name = "tabSchedule";
        tabSchedule.Padding = new Padding(0, 10, 0, 0);
        tabSchedule.Size = new Size(1128, 478);
        tabSchedule.TabIndex = 0;
        tabSchedule.Text = "Lịch trực & Phân ca";
        // 
        // splitSchedule
        // 
        splitSchedule.BackColor = Color.FromArgb(212, 219, 228);
        splitSchedule.Dock = DockStyle.Fill;
        splitSchedule.FixedPanel = FixedPanel.Panel1;
        splitSchedule.Location = new Point(0, 10);
        splitSchedule.Name = "splitSchedule";
        // 
        // splitSchedule.Panel1
        // 
        splitSchedule.Panel1.BackColor = Color.White;
        splitSchedule.Panel1.Controls.Add(_gridDoctorsMaster);
        splitSchedule.Panel1.Controls.Add(pnlMasterHeader);
        splitSchedule.Panel1.Padding = new Padding(10);
        splitSchedule.Panel1MinSize = 250;
        // 
        // splitSchedule.Panel2
        // 
        splitSchedule.Panel2.BackColor = Color.White;
        splitSchedule.Panel2.Controls.Add(_gridScheduleMatrix);
        splitSchedule.Panel2.Controls.Add(matrixToolbar);
        splitSchedule.Panel2.Controls.Add(pnlDetailHeader);
        splitSchedule.Panel2.Padding = new Padding(12);
        splitSchedule.Panel2MinSize = 450;
        splitSchedule.Size = new Size(1128, 468);
        splitSchedule.SplitterDistance = 310;
        splitSchedule.SplitterWidth = 6;
        splitSchedule.TabIndex = 0;
        // 
        // _gridDoctorsMaster
        // 
        _gridDoctorsMaster.AllowUserToAddRows = false;
        _gridDoctorsMaster.AllowUserToDeleteRows = false;
        _gridDoctorsMaster.AllowUserToResizeRows = false;
        dataGridViewCellStyle8.BackColor = Color.FromArgb(250, 251, 253);
        dataGridViewCellStyle8.Font = new Font("Segoe UI", 9F);
        dataGridViewCellStyle8.ForeColor = Color.FromArgb(23, 38, 59);
        dataGridViewCellStyle8.SelectionBackColor = Color.FromArgb(232, 242, 253);
        dataGridViewCellStyle8.SelectionForeColor = Color.FromArgb(18, 53, 91);
        _gridDoctorsMaster.AlternatingRowsDefaultCellStyle = dataGridViewCellStyle8;
        _gridDoctorsMaster.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _gridDoctorsMaster.BackgroundColor = Color.White;
        _gridDoctorsMaster.BorderStyle = BorderStyle.None;
        _gridDoctorsMaster.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        _gridDoctorsMaster.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        dataGridViewCellStyle9.Alignment = DataGridViewContentAlignment.MiddleLeft;
        dataGridViewCellStyle9.BackColor = Color.FromArgb(245, 247, 250);
        dataGridViewCellStyle9.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        dataGridViewCellStyle9.ForeColor = Color.FromArgb(18, 53, 91);
        _gridDoctorsMaster.ColumnHeadersDefaultCellStyle = dataGridViewCellStyle9;
        _gridDoctorsMaster.ColumnHeadersHeight = 36;
        _gridDoctorsMaster.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        _gridDoctorsMaster.Columns.AddRange(new DataGridViewColumn[] { colDocId, colDocName, colDocDept, colDocSpecialty });
        dataGridViewCellStyle10.Alignment = DataGridViewContentAlignment.MiddleLeft;
        dataGridViewCellStyle10.BackColor = Color.White;
        dataGridViewCellStyle10.Font = new Font("Segoe UI", 9F);
        dataGridViewCellStyle10.ForeColor = Color.FromArgb(23, 38, 59);
        dataGridViewCellStyle10.SelectionBackColor = Color.FromArgb(232, 242, 253);
        dataGridViewCellStyle10.SelectionForeColor = Color.FromArgb(18, 53, 91);
        dataGridViewCellStyle10.WrapMode = DataGridViewTriState.False;
        _gridDoctorsMaster.DefaultCellStyle = dataGridViewCellStyle10;
        _gridDoctorsMaster.Dock = DockStyle.Fill;
        _gridDoctorsMaster.EnableHeadersVisualStyles = false;
        _gridDoctorsMaster.GridColor = Color.FromArgb(238, 242, 246);
        _gridDoctorsMaster.Location = new Point(10, 42);
        _gridDoctorsMaster.MultiSelect = false;
        _gridDoctorsMaster.Name = "_gridDoctorsMaster";
        _gridDoctorsMaster.ReadOnly = true;
        _gridDoctorsMaster.RowHeadersVisible = false;
        _gridDoctorsMaster.RowHeadersWidth = 51;
        _gridDoctorsMaster.RowTemplate.Height = 36;
        _gridDoctorsMaster.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _gridDoctorsMaster.Size = new Size(290, 416);
        _gridDoctorsMaster.TabIndex = 1;
        // 
        // colDocId
        // 
        colDocId.HeaderText = "ID";
        colDocId.MinimumWidth = 6;
        colDocId.Name = "colDocId";
        colDocId.ReadOnly = true;
        colDocId.Visible = false;
        // 
        // colDocName
        // 
        colDocName.FillWeight = 55F;
        colDocName.HeaderText = "Bác sĩ";
        colDocName.MinimumWidth = 6;
        colDocName.Name = "colDocName";
        colDocName.ReadOnly = true;
        // 
        // colDocDept
        // 
        colDocDept.FillWeight = 45F;
        colDocDept.HeaderText = "Khoa";
        colDocDept.MinimumWidth = 6;
        colDocDept.Name = "colDocDept";
        colDocDept.ReadOnly = true;
        // 
        // colDocSpecialty
        // 
        colDocSpecialty.HeaderText = "Chuyên môn";
        colDocSpecialty.MinimumWidth = 6;
        colDocSpecialty.Name = "colDocSpecialty";
        colDocSpecialty.ReadOnly = true;
        colDocSpecialty.Visible = false;
        // 
        // pnlMasterHeader
        // 
        pnlMasterHeader.Controls.Add(lblMasterTitle);
        pnlMasterHeader.Dock = DockStyle.Top;
        pnlMasterHeader.Location = new Point(10, 10);
        pnlMasterHeader.Name = "pnlMasterHeader";
        pnlMasterHeader.Size = new Size(290, 32);
        pnlMasterHeader.TabIndex = 0;
        // 
        // lblMasterTitle
        // 
        lblMasterTitle.AutoSize = true;
        lblMasterTitle.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
        lblMasterTitle.ForeColor = Color.FromArgb(18, 53, 91);
        lblMasterTitle.Location = new Point(0, 4);
        lblMasterTitle.Name = "lblMasterTitle";
        lblMasterTitle.Size = new Size(171, 21);
        lblMasterTitle.TabIndex = 0;
        lblMasterTitle.Text = "Danh sách Bác sĩ trực";
        // 
        // _gridScheduleMatrix
        // 
        _gridScheduleMatrix.AllowUserToAddRows = false;
        _gridScheduleMatrix.AllowUserToDeleteRows = false;
        _gridScheduleMatrix.AllowUserToResizeRows = false;
        _gridScheduleMatrix.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _gridScheduleMatrix.BackgroundColor = Color.White;
        _gridScheduleMatrix.BorderStyle = BorderStyle.None;
        _gridScheduleMatrix.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
        _gridScheduleMatrix.ColumnHeadersDefaultCellStyle = dataGridViewCellStyle9;
        _gridScheduleMatrix.ColumnHeadersHeight = 36;
        _gridScheduleMatrix.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        dataGridViewCellStyle11.Alignment = DataGridViewContentAlignment.MiddleLeft;
        dataGridViewCellStyle11.BackColor = Color.White;
        dataGridViewCellStyle11.Font = new Font("Segoe UI", 9F);
        dataGridViewCellStyle11.ForeColor = Color.FromArgb(23, 38, 59);
        dataGridViewCellStyle11.SelectionBackColor = Color.FromArgb(232, 242, 253);
        dataGridViewCellStyle11.SelectionForeColor = Color.FromArgb(18, 53, 91);
        dataGridViewCellStyle11.WrapMode = DataGridViewTriState.False;
        _gridScheduleMatrix.DefaultCellStyle = dataGridViewCellStyle11;
        _gridScheduleMatrix.Dock = DockStyle.Fill;
        _gridScheduleMatrix.EnableHeadersVisualStyles = false;
        _gridScheduleMatrix.GridColor = Color.FromArgb(220, 226, 234);
        _gridScheduleMatrix.Location = new Point(12, 48);
        _gridScheduleMatrix.MultiSelect = false;
        _gridScheduleMatrix.Name = "_gridScheduleMatrix";
        _gridScheduleMatrix.ReadOnly = true;
        _gridScheduleMatrix.RowHeadersVisible = false;
        _gridScheduleMatrix.RowHeadersWidth = 51;
        _gridScheduleMatrix.RowTemplate.Height = 75;
        _gridScheduleMatrix.SelectionMode = DataGridViewSelectionMode.CellSelect;
        _gridScheduleMatrix.Size = new Size(788, 360);
        _gridScheduleMatrix.TabIndex = 1;
        // 
        // matrixToolbar
        // 
        matrixToolbar.AutoSize = true;
        matrixToolbar.Controls.Add(_btnActionAbsenceForShift);
        matrixToolbar.Controls.Add(_btnActionSwapForShift);
        matrixToolbar.Controls.Add(_btnActionViewPatients);
        matrixToolbar.Dock = DockStyle.Bottom;
        matrixToolbar.Location = new Point(12, 408);
        matrixToolbar.Name = "matrixToolbar";
        matrixToolbar.Padding = new Padding(0, 8, 0, 0);
        matrixToolbar.Size = new Size(788, 48);
        matrixToolbar.TabIndex = 2;
        // 
        // _btnActionAbsenceForShift
        // 
        _btnActionAbsenceForShift.AutoSize = true;
        _btnActionAbsenceForShift.BackColor = Color.FromArgb(176, 107, 8);
        _btnActionAbsenceForShift.Cursor = Cursors.Hand;
        _btnActionAbsenceForShift.FlatAppearance.BorderSize = 0;
        _btnActionAbsenceForShift.FlatStyle = FlatStyle.Flat;
        _btnActionAbsenceForShift.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        _btnActionAbsenceForShift.ForeColor = Color.White;
        _btnActionAbsenceForShift.Location = new Point(0, 8);
        _btnActionAbsenceForShift.Margin = new Padding(0, 0, 8, 0);
        _btnActionAbsenceForShift.Name = "_btnActionAbsenceForShift";
        _btnActionAbsenceForShift.Padding = new Padding(12, 4, 12, 4);
        _btnActionAbsenceForShift.Size = new Size(230, 38);
        _btnActionAbsenceForShift.TabIndex = 0;
        _btnActionAbsenceForShift.Text = "Báo vắng ca & Điều chuyển";
        _btnActionAbsenceForShift.UseVisualStyleBackColor = false;
        // 
        // _btnActionSwapForShift
        // 
        _btnActionSwapForShift.AutoSize = true;
        _btnActionSwapForShift.BackColor = Color.FromArgb(22, 102, 177);
        _btnActionSwapForShift.Cursor = Cursors.Hand;
        _btnActionSwapForShift.FlatAppearance.BorderSize = 0;
        _btnActionSwapForShift.FlatStyle = FlatStyle.Flat;
        _btnActionSwapForShift.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        _btnActionSwapForShift.ForeColor = Color.White;
        _btnActionSwapForShift.Location = new Point(238, 8);
        _btnActionSwapForShift.Margin = new Padding(0, 0, 8, 0);
        _btnActionSwapForShift.Name = "_btnActionSwapForShift";
        _btnActionSwapForShift.Padding = new Padding(12, 4, 12, 4);
        _btnActionSwapForShift.Size = new Size(185, 38);
        _btnActionSwapForShift.TabIndex = 1;
        _btnActionSwapForShift.Text = "Đổi ca trực này";
        _btnActionSwapForShift.UseVisualStyleBackColor = false;
        // 
        // _btnActionViewPatients
        // 
        _btnActionViewPatients.AutoSize = true;
        _btnActionViewPatients.BackColor = Color.FromArgb(245, 247, 250);
        _btnActionViewPatients.Cursor = Cursors.Hand;
        _btnActionViewPatients.FlatAppearance.BorderColor = Color.FromArgb(212, 219, 228);
        _btnActionViewPatients.FlatStyle = FlatStyle.Flat;
        _btnActionViewPatients.Font = new Font("Segoe UI", 9F);
        _btnActionViewPatients.ForeColor = Color.FromArgb(18, 53, 91);
        _btnActionViewPatients.Location = new Point(431, 8);
        _btnActionViewPatients.Margin = new Padding(0);
        _btnActionViewPatients.Name = "_btnActionViewPatients";
        _btnActionViewPatients.Padding = new Padding(10, 4, 10, 4);
        _btnActionViewPatients.Size = new Size(205, 40);
        _btnActionViewPatients.TabIndex = 2;
        _btnActionViewPatients.Text = "Xem phiếu khám đã đặt";
        _btnActionViewPatients.UseVisualStyleBackColor = false;
        // 
        // pnlDetailHeader
        // 
        pnlDetailHeader.Controls.Add(_lblSelectedDoctorHeader);
        pnlDetailHeader.Controls.Add(_lblDoctorWorkloadBadge);
        pnlDetailHeader.Dock = DockStyle.Top;
        pnlDetailHeader.Location = new Point(12, 12);
        pnlDetailHeader.Name = "pnlDetailHeader";
        pnlDetailHeader.Size = new Size(788, 36);
        pnlDetailHeader.TabIndex = 0;
        // 
        // _lblSelectedDoctorHeader
        // 
        _lblSelectedDoctorHeader.AutoSize = true;
        _lblSelectedDoctorHeader.Font = new Font("Segoe UI", 11F, FontStyle.Bold);
        _lblSelectedDoctorHeader.ForeColor = Color.FromArgb(18, 53, 91);
        _lblSelectedDoctorHeader.Location = new Point(0, 4);
        _lblSelectedDoctorHeader.Name = "_lblSelectedDoctorHeader";
        _lblSelectedDoctorHeader.Size = new Size(227, 25);
        _lblSelectedDoctorHeader.TabIndex = 0;
        _lblSelectedDoctorHeader.Text = "Lịch trực: BS. Chưa chọn";
        // 
        // _lblDoctorWorkloadBadge
        // 
        _lblDoctorWorkloadBadge.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _lblDoctorWorkloadBadge.AutoSize = true;
        _lblDoctorWorkloadBadge.BackColor = Color.FromArgb(231, 245, 239);
        _lblDoctorWorkloadBadge.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        _lblDoctorWorkloadBadge.ForeColor = Color.FromArgb(22, 128, 92);
        _lblDoctorWorkloadBadge.Location = new Point(540, 6);
        _lblDoctorWorkloadBadge.Name = "_lblDoctorWorkloadBadge";
        _lblDoctorWorkloadBadge.Padding = new Padding(6, 2, 6, 2);
        _lblDoctorWorkloadBadge.Size = new Size(240, 24);
        _lblDoctorWorkloadBadge.TabIndex = 1;
        _lblDoctorWorkloadBadge.Text = "Tải tuần: 18/20 BN (90% - Tốt)";
        // 
        // tabAbsence
        // 
        tabAbsence.BackColor = Color.FromArgb(245, 247, 250);
        tabAbsence.Controls.Add(splitAbsence);
        tabAbsence.Location = new Point(4, 36);
        tabAbsence.Name = "tabAbsence";
        tabAbsence.Padding = new Padding(0, 10, 0, 0);
        tabAbsence.Size = new Size(1128, 478);
        tabAbsence.TabIndex = 1;
        tabAbsence.Text = "Ngoại lệ & Nghỉ phép";
        // 
        // splitAbsence
        // 
        splitAbsence.BackColor = Color.FromArgb(212, 219, 228);
        splitAbsence.Dock = DockStyle.Fill;
        splitAbsence.Location = new Point(0, 10);
        splitAbsence.Name = "splitAbsence";
        splitAbsence.Orientation = Orientation.Horizontal;
        // 
        // splitAbsence.Panel1
        // 
        splitAbsence.Panel1.BackColor = Color.White;
        splitAbsence.Panel1.Controls.Add(_gridAbsences);
        splitAbsence.Panel1.Controls.Add(pnlAbsenceHeader);
        splitAbsence.Panel1.Padding = new Padding(10);
        splitAbsence.Panel1MinSize = 140;
        // 
        // splitAbsence.Panel2
        // 
        splitAbsence.Panel2.BackColor = Color.White;
        splitAbsence.Panel2.Controls.Add(_gridReallocatedPatients);
        splitAbsence.Panel2.Controls.Add(pnlReallocHeader);
        splitAbsence.Panel2.Padding = new Padding(10);
        splitAbsence.Panel2MinSize = 140;
        splitAbsence.Size = new Size(1128, 468);
        splitAbsence.SplitterDistance = 229;
        splitAbsence.SplitterWidth = 6;
        splitAbsence.TabIndex = 0;
        // 
        // _gridAbsences
        // 
        _gridAbsences.AllowUserToAddRows = false;
        _gridAbsences.AllowUserToDeleteRows = false;
        _gridAbsences.AllowUserToResizeRows = false;
        _gridAbsences.AlternatingRowsDefaultCellStyle = dataGridViewCellStyle8;
        _gridAbsences.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _gridAbsences.BackgroundColor = Color.White;
        _gridAbsences.BorderStyle = BorderStyle.None;
        _gridAbsences.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        _gridAbsences.ColumnHeadersDefaultCellStyle = dataGridViewCellStyle9;
        _gridAbsences.ColumnHeadersHeight = 34;
        _gridAbsences.Columns.AddRange(new DataGridViewColumn[] { colAbsCode, colAbsDate, colAbsShift, colAbsDoctor, colAbsDept, colAbsType, colAbsPlan, colAbsStatus, colAbsApprover });
        dataGridViewCellStyle12.Alignment = DataGridViewContentAlignment.MiddleLeft;
        dataGridViewCellStyle12.BackColor = Color.White;
        dataGridViewCellStyle12.Font = new Font("Segoe UI", 9F);
        dataGridViewCellStyle12.ForeColor = Color.FromArgb(23, 38, 59);
        dataGridViewCellStyle12.SelectionBackColor = Color.FromArgb(232, 242, 253);
        dataGridViewCellStyle12.SelectionForeColor = Color.FromArgb(18, 53, 91);
        dataGridViewCellStyle12.WrapMode = DataGridViewTriState.False;
        _gridAbsences.DefaultCellStyle = dataGridViewCellStyle12;
        _gridAbsences.Dock = DockStyle.Fill;
        _gridAbsences.EnableHeadersVisualStyles = false;
        _gridAbsences.GridColor = Color.FromArgb(238, 242, 246);
        _gridAbsences.Location = new Point(10, 40);
        _gridAbsences.MultiSelect = false;
        _gridAbsences.Name = "_gridAbsences";
        _gridAbsences.ReadOnly = true;
        _gridAbsences.RowHeadersVisible = false;
        _gridAbsences.RowHeadersWidth = 51;
        _gridAbsences.RowTemplate.Height = 34;
        _gridAbsences.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _gridAbsences.Size = new Size(1108, 179);
        _gridAbsences.TabIndex = 1;
        // 
        // colAbsCode
        // 
        colAbsCode.FillWeight = 35F;
        colAbsCode.HeaderText = "Mã";
        colAbsCode.MinimumWidth = 6;
        colAbsCode.Name = "colAbsCode";
        colAbsCode.ReadOnly = true;
        // 
        // colAbsDate
        // 
        colAbsDate.FillWeight = 45F;
        colAbsDate.HeaderText = "Ngày nghỉ";
        colAbsDate.MinimumWidth = 6;
        colAbsDate.Name = "colAbsDate";
        colAbsDate.ReadOnly = true;
        // 
        // colAbsShift
        // 
        colAbsShift.FillWeight = 45F;
        colAbsShift.HeaderText = "Ca trực";
        colAbsShift.MinimumWidth = 6;
        colAbsShift.Name = "colAbsShift";
        colAbsShift.ReadOnly = true;
        // 
        // colAbsDoctor
        // 
        colAbsDoctor.FillWeight = 75F;
        colAbsDoctor.HeaderText = "Bác sĩ xin nghỉ";
        colAbsDoctor.MinimumWidth = 6;
        colAbsDoctor.Name = "colAbsDoctor";
        colAbsDoctor.ReadOnly = true;
        // 
        // colAbsDept
        // 
        colAbsDept.FillWeight = 50F;
        colAbsDept.HeaderText = "Khoa";
        colAbsDept.MinimumWidth = 6;
        colAbsDept.Name = "colAbsDept";
        colAbsDept.ReadOnly = true;
        // 
        // colAbsType
        // 
        colAbsType.FillWeight = 75F;
        colAbsType.HeaderText = "Phân loại nghỉ";
        colAbsType.MinimumWidth = 6;
        colAbsType.Name = "colAbsType";
        colAbsType.ReadOnly = true;
        // 
        // colAbsPlan
        // 
        colAbsPlan.FillWeight = 110F;
        colAbsPlan.HeaderText = "Phương án điều chuyển";
        colAbsPlan.MinimumWidth = 6;
        colAbsPlan.Name = "colAbsPlan";
        colAbsPlan.ReadOnly = true;
        // 
        // colAbsStatus
        // 
        colAbsStatus.FillWeight = 45F;
        colAbsStatus.HeaderText = "Trạng thái";
        colAbsStatus.MinimumWidth = 6;
        colAbsStatus.Name = "colAbsStatus";
        colAbsStatus.ReadOnly = true;
        // 
        // colAbsApprover
        // 
        colAbsApprover.FillWeight = 55F;
        colAbsApprover.HeaderText = "Người duyệt";
        colAbsApprover.MinimumWidth = 6;
        colAbsApprover.Name = "colAbsApprover";
        colAbsApprover.ReadOnly = true;
        // 
        // pnlAbsenceHeader
        // 
        pnlAbsenceHeader.Controls.Add(lblAbsenceTitle);
        pnlAbsenceHeader.Dock = DockStyle.Top;
        pnlAbsenceHeader.Location = new Point(10, 10);
        pnlAbsenceHeader.Name = "pnlAbsenceHeader";
        pnlAbsenceHeader.Size = new Size(1108, 30);
        pnlAbsenceHeader.TabIndex = 0;
        // 
        // lblAbsenceTitle
        // 
        lblAbsenceTitle.AutoSize = true;
        lblAbsenceTitle.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
        lblAbsenceTitle.ForeColor = Color.FromArgb(18, 53, 91);
        lblAbsenceTitle.Location = new Point(0, 4);
        lblAbsenceTitle.Name = "lblAbsenceTitle";
        lblAbsenceTitle.Size = new Size(347, 21);
        lblAbsenceTitle.TabIndex = 0;
        lblAbsenceTitle.Text = "Danh sách đơn xin nghỉ phép & Báo vắng ca";
        lblAbsenceTitle.UseMnemonic = false;
        // 
        // _gridReallocatedPatients
        // 
        _gridReallocatedPatients.AllowUserToAddRows = false;
        _gridReallocatedPatients.AllowUserToDeleteRows = false;
        _gridReallocatedPatients.AllowUserToResizeRows = false;
        _gridReallocatedPatients.AlternatingRowsDefaultCellStyle = dataGridViewCellStyle8;
        _gridReallocatedPatients.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _gridReallocatedPatients.BackgroundColor = Color.White;
        _gridReallocatedPatients.BorderStyle = BorderStyle.None;
        _gridReallocatedPatients.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        _gridReallocatedPatients.ColumnHeadersDefaultCellStyle = dataGridViewCellStyle9;
        _gridReallocatedPatients.ColumnHeadersHeight = 34;
        _gridReallocatedPatients.Columns.AddRange(new DataGridViewColumn[] { colPatTicket, colPatName, colPatOldDoc, colPatNewDoc, colPatTime, colPatStatus });
        dataGridViewCellStyle13.Alignment = DataGridViewContentAlignment.MiddleLeft;
        dataGridViewCellStyle13.BackColor = Color.White;
        dataGridViewCellStyle13.Font = new Font("Segoe UI", 9F);
        dataGridViewCellStyle13.ForeColor = Color.FromArgb(23, 38, 59);
        dataGridViewCellStyle13.SelectionBackColor = Color.FromArgb(232, 242, 253);
        dataGridViewCellStyle13.SelectionForeColor = Color.FromArgb(18, 53, 91);
        dataGridViewCellStyle13.WrapMode = DataGridViewTriState.False;
        _gridReallocatedPatients.DefaultCellStyle = dataGridViewCellStyle13;
        _gridReallocatedPatients.Dock = DockStyle.Fill;
        _gridReallocatedPatients.EnableHeadersVisualStyles = false;
        _gridReallocatedPatients.GridColor = Color.FromArgb(238, 242, 246);
        _gridReallocatedPatients.Location = new Point(10, 40);
        _gridReallocatedPatients.MultiSelect = false;
        _gridReallocatedPatients.Name = "_gridReallocatedPatients";
        _gridReallocatedPatients.ReadOnly = true;
        _gridReallocatedPatients.RowHeadersVisible = false;
        _gridReallocatedPatients.RowHeadersWidth = 51;
        _gridReallocatedPatients.RowTemplate.Height = 34;
        _gridReallocatedPatients.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _gridReallocatedPatients.Size = new Size(1108, 183);
        _gridReallocatedPatients.TabIndex = 1;
        // 
        // colPatTicket
        // 
        colPatTicket.FillWeight = 45F;
        colPatTicket.HeaderText = "Mã phiếu";
        colPatTicket.MinimumWidth = 6;
        colPatTicket.Name = "colPatTicket";
        colPatTicket.ReadOnly = true;
        // 
        // colPatName
        // 
        colPatName.FillWeight = 75F;
        colPatName.HeaderText = "Bệnh nhân";
        colPatName.MinimumWidth = 6;
        colPatName.Name = "colPatName";
        colPatName.ReadOnly = true;
        // 
        // colPatOldDoc
        // 
        colPatOldDoc.FillWeight = 95F;
        colPatOldDoc.HeaderText = "Bác sĩ cũ (Phòng cũ)";
        colPatOldDoc.MinimumWidth = 6;
        colPatOldDoc.Name = "colPatOldDoc";
        colPatOldDoc.ReadOnly = true;
        // 
        // colPatNewDoc
        // 
        colPatNewDoc.FillWeight = 95F;
        colPatNewDoc.HeaderText = "Bác sĩ mới (Phòng mới)";
        colPatNewDoc.MinimumWidth = 6;
        colPatNewDoc.Name = "colPatNewDoc";
        colPatNewDoc.ReadOnly = true;
        // 
        // colPatTime
        // 
        colPatTime.FillWeight = 55F;
        colPatTime.HeaderText = "Khung giờ";
        colPatTime.MinimumWidth = 6;
        colPatTime.Name = "colPatTime";
        colPatTime.ReadOnly = true;
        // 
        // colPatStatus
        // 
        colPatStatus.FillWeight = 75F;
        colPatStatus.HeaderText = "Trạng thái cập nhật phiếu";
        colPatStatus.MinimumWidth = 6;
        colPatStatus.Name = "colPatStatus";
        colPatStatus.ReadOnly = true;
        // 
        // pnlReallocHeader
        // 
        pnlReallocHeader.Controls.Add(lblReallocTitle);
        pnlReallocHeader.Dock = DockStyle.Top;
        pnlReallocHeader.Location = new Point(10, 10);
        pnlReallocHeader.Name = "pnlReallocHeader";
        pnlReallocHeader.Size = new Size(1108, 30);
        pnlReallocHeader.TabIndex = 0;
        // 
        // lblReallocTitle
        // 
        lblReallocTitle.AutoSize = true;
        lblReallocTitle.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
        lblReallocTitle.ForeColor = Color.FromArgb(22, 102, 177);
        lblReallocTitle.Location = new Point(0, 4);
        lblReallocTitle.Name = "lblReallocTitle";
        lblReallocTitle.Size = new Size(528, 21);
        lblReallocTitle.TabIndex = 0;
        lblReallocTitle.Text = "Chi tiết bệnh nhân được tự động đổi sang Bác sĩ & Phòng khám mới";
        lblReallocTitle.UseMnemonic = false;
        // 
        // tabSwap
        // 
        tabSwap.BackColor = Color.FromArgb(245, 247, 250);
        tabSwap.Controls.Add(_gridShiftSwaps);
        tabSwap.Controls.Add(pnlSwapHeader);
        tabSwap.Location = new Point(4, 36);
        tabSwap.Name = "tabSwap";
        tabSwap.Padding = new Padding(12);
        tabSwap.Size = new Size(1128, 478);
        tabSwap.TabIndex = 2;
        tabSwap.Text = "Yêu cầu đổi ca";
        // 
        // _gridShiftSwaps
        // 
        _gridShiftSwaps.AllowUserToAddRows = false;
        _gridShiftSwaps.AllowUserToDeleteRows = false;
        _gridShiftSwaps.AllowUserToResizeRows = false;
        _gridShiftSwaps.AlternatingRowsDefaultCellStyle = dataGridViewCellStyle8;
        _gridShiftSwaps.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _gridShiftSwaps.BackgroundColor = Color.White;
        _gridShiftSwaps.BorderStyle = BorderStyle.None;
        _gridShiftSwaps.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        _gridShiftSwaps.ColumnHeadersDefaultCellStyle = dataGridViewCellStyle9;
        _gridShiftSwaps.ColumnHeadersHeight = 36;
        _gridShiftSwaps.Columns.AddRange(new DataGridViewColumn[] { colSwapCode, colSwapDocA, colSwapShiftA, colSwapDocB, colSwapShiftB, colSwapReason, colSwapStatus });
        dataGridViewCellStyle14.Alignment = DataGridViewContentAlignment.MiddleLeft;
        dataGridViewCellStyle14.BackColor = Color.White;
        dataGridViewCellStyle14.Font = new Font("Segoe UI", 9F);
        dataGridViewCellStyle14.ForeColor = Color.FromArgb(23, 38, 59);
        dataGridViewCellStyle14.SelectionBackColor = Color.FromArgb(232, 242, 253);
        dataGridViewCellStyle14.SelectionForeColor = Color.FromArgb(18, 53, 91);
        dataGridViewCellStyle14.WrapMode = DataGridViewTriState.False;
        _gridShiftSwaps.DefaultCellStyle = dataGridViewCellStyle14;
        _gridShiftSwaps.Dock = DockStyle.Fill;
        _gridShiftSwaps.EnableHeadersVisualStyles = false;
        _gridShiftSwaps.GridColor = Color.FromArgb(238, 242, 246);
        _gridShiftSwaps.Location = new Point(12, 58);
        _gridShiftSwaps.MultiSelect = false;
        _gridShiftSwaps.Name = "_gridShiftSwaps";
        _gridShiftSwaps.ReadOnly = true;
        _gridShiftSwaps.RowHeadersVisible = false;
        _gridShiftSwaps.RowHeadersWidth = 51;
        _gridShiftSwaps.RowTemplate.Height = 36;
        _gridShiftSwaps.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _gridShiftSwaps.Size = new Size(1104, 408);
        _gridShiftSwaps.TabIndex = 1;
        // 
        // colSwapCode
        // 
        colSwapCode.FillWeight = 35F;
        colSwapCode.HeaderText = "Mã";
        colSwapCode.MinimumWidth = 6;
        colSwapCode.Name = "colSwapCode";
        colSwapCode.ReadOnly = true;
        // 
        // colSwapDocA
        // 
        colSwapDocA.FillWeight = 85F;
        colSwapDocA.HeaderText = "Bác sĩ đề xuất (A)";
        colSwapDocA.MinimumWidth = 6;
        colSwapDocA.Name = "colSwapDocA";
        colSwapDocA.ReadOnly = true;
        // 
        // colSwapShiftA
        // 
        colSwapShiftA.FillWeight = 65F;
        colSwapShiftA.HeaderText = "Ca A đổi";
        colSwapShiftA.MinimumWidth = 6;
        colSwapShiftA.Name = "colSwapShiftA";
        colSwapShiftA.ReadOnly = true;
        // 
        // colSwapDocB
        // 
        colSwapDocB.FillWeight = 85F;
        colSwapDocB.HeaderText = "Bác sĩ nhận đổi (B)";
        colSwapDocB.MinimumWidth = 6;
        colSwapDocB.Name = "colSwapDocB";
        colSwapDocB.ReadOnly = true;
        // 
        // colSwapShiftB
        // 
        colSwapShiftB.FillWeight = 75F;
        colSwapShiftB.HeaderText = "Ca B bù / Trực thay";
        colSwapShiftB.MinimumWidth = 6;
        colSwapShiftB.Name = "colSwapShiftB";
        colSwapShiftB.ReadOnly = true;
        // 
        // colSwapReason
        // 
        colSwapReason.FillWeight = 95F;
        colSwapReason.HeaderText = "Lý do hoán đổi";
        colSwapReason.MinimumWidth = 6;
        colSwapReason.Name = "colSwapReason";
        colSwapReason.ReadOnly = true;
        // 
        // colSwapStatus
        // 
        colSwapStatus.FillWeight = 50F;
        colSwapStatus.HeaderText = "Trạng thái";
        colSwapStatus.MinimumWidth = 6;
        colSwapStatus.Name = "colSwapStatus";
        colSwapStatus.ReadOnly = true;
        // 
        // pnlSwapHeader
        // 
        pnlSwapHeader.BackColor = Color.White;
        pnlSwapHeader.Controls.Add(lblSwapTitle);
        pnlSwapHeader.Controls.Add(_btnApproveSwap);
        pnlSwapHeader.Controls.Add(_btnRejectSwap);
        pnlSwapHeader.Dock = DockStyle.Top;
        pnlSwapHeader.Location = new Point(12, 12);
        pnlSwapHeader.Name = "pnlSwapHeader";
        pnlSwapHeader.Padding = new Padding(8);
        pnlSwapHeader.Size = new Size(1104, 46);
        pnlSwapHeader.TabIndex = 0;
        // 
        // lblSwapTitle
        // 
        lblSwapTitle.AutoSize = true;
        lblSwapTitle.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
        lblSwapTitle.ForeColor = Color.FromArgb(18, 53, 91);
        lblSwapTitle.Location = new Point(8, 12);
        lblSwapTitle.Name = "lblSwapTitle";
        lblSwapTitle.Size = new Size(366, 21);
        lblSwapTitle.TabIndex = 0;
        lblSwapTitle.Text = "Danh sách yêu cầu hoán đổi ca trực giữa Bác sĩ";
        // 
        // _btnApproveSwap
        // 
        _btnApproveSwap.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _btnApproveSwap.AutoSize = true;
        _btnApproveSwap.BackColor = Color.FromArgb(22, 128, 92);
        _btnApproveSwap.Cursor = Cursors.Hand;
        _btnApproveSwap.FlatAppearance.BorderSize = 0;
        _btnApproveSwap.FlatStyle = FlatStyle.Flat;
        _btnApproveSwap.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        _btnApproveSwap.ForeColor = Color.White;
        _btnApproveSwap.Location = new Point(741, 7);
        _btnApproveSwap.Name = "_btnApproveSwap";
        _btnApproveSwap.Padding = new Padding(12, 0, 12, 0);
        _btnApproveSwap.Size = new Size(212, 32);
        _btnApproveSwap.TabIndex = 1;
        _btnApproveSwap.Text = "✔ Duyệt & Đổi số phòng";
        _btnApproveSwap.UseVisualStyleBackColor = false;
        // 
        // _btnRejectSwap
        // 
        _btnRejectSwap.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _btnRejectSwap.AutoSize = true;
        _btnRejectSwap.BackColor = Color.FromArgb(197, 61, 70);
        _btnRejectSwap.Cursor = Cursors.Hand;
        _btnRejectSwap.FlatAppearance.BorderSize = 0;
        _btnRejectSwap.FlatStyle = FlatStyle.Flat;
        _btnRejectSwap.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        _btnRejectSwap.ForeColor = Color.White;
        _btnRejectSwap.Location = new Point(980, 7);
        _btnRejectSwap.Name = "_btnRejectSwap";
        _btnRejectSwap.Padding = new Padding(10, 0, 10, 0);
        _btnRejectSwap.Size = new Size(117, 32);
        _btnRejectSwap.TabIndex = 2;
        _btnRejectSwap.Text = "✖ Từ chối";
        _btnRejectSwap.UseVisualStyleBackColor = false;
        // 
        // statusPanel
        // 
        statusPanel.BackColor = Color.FromArgb(245, 247, 250);
        statusPanel.Controls.Add(_statusLabel);
        statusPanel.Dock = DockStyle.Bottom;
        statusPanel.Location = new Point(32, 668);
        statusPanel.Name = "statusPanel";
        statusPanel.Size = new Size(1136, 32);
        statusPanel.TabIndex = 3;
        // 
        // _statusLabel
        // 
        _statusLabel.AutoSize = true;
        _statusLabel.Font = new Font("Segoe UI", 8.5F);
        _statusLabel.ForeColor = Color.FromArgb(102, 117, 138);
        _statusLabel.Location = new Point(0, 8);
        _statusLabel.Name = "_statusLabel";
        _statusLabel.Size = new Size(135, 20);
        _statusLabel.TabIndex = 0;
        _statusLabel.Text = "Hệ thống sẵn sàng.";
        // 
        // DoctorPage
        // 
        AutoScaleDimensions = new SizeF(8F, 20F);
        AutoScaleMode = AutoScaleMode.Font;
        BackColor = Color.FromArgb(245, 247, 250);
        Controls.Add(_tabControl);
        Controls.Add(statusPanel);
        Controls.Add(toolbar);
        Controls.Add(headerPanel);
        Name = "DoctorPage";
        Padding = new Padding(32, 24, 32, 16);
        Size = new Size(1200, 716);
        headerPanel.ResumeLayout(false);
        headerPanel.PerformLayout();
        toolbar.ResumeLayout(false);
        toolbar.PerformLayout();
        pnlWeekNav.ResumeLayout(false);
        _tabControl.ResumeLayout(false);
        tabSchedule.ResumeLayout(false);
        splitSchedule.Panel1.ResumeLayout(false);
        splitSchedule.Panel2.ResumeLayout(false);
        splitSchedule.Panel2.PerformLayout();
        ((System.ComponentModel.ISupportInitialize)splitSchedule).EndInit();
        splitSchedule.ResumeLayout(false);
        ((System.ComponentModel.ISupportInitialize)_gridDoctorsMaster).EndInit();
        pnlMasterHeader.ResumeLayout(false);
        pnlMasterHeader.PerformLayout();
        ((System.ComponentModel.ISupportInitialize)_gridScheduleMatrix).EndInit();
        matrixToolbar.ResumeLayout(false);
        matrixToolbar.PerformLayout();
        pnlDetailHeader.ResumeLayout(false);
        pnlDetailHeader.PerformLayout();
        tabAbsence.ResumeLayout(false);
        splitAbsence.Panel1.ResumeLayout(false);
        splitAbsence.Panel2.ResumeLayout(false);
        ((System.ComponentModel.ISupportInitialize)splitAbsence).EndInit();
        splitAbsence.ResumeLayout(false);
        ((System.ComponentModel.ISupportInitialize)_gridAbsences).EndInit();
        pnlAbsenceHeader.ResumeLayout(false);
        pnlAbsenceHeader.PerformLayout();
        ((System.ComponentModel.ISupportInitialize)_gridReallocatedPatients).EndInit();
        pnlReallocHeader.ResumeLayout(false);
        pnlReallocHeader.PerformLayout();
        tabSwap.ResumeLayout(false);
        ((System.ComponentModel.ISupportInitialize)_gridShiftSwaps).EndInit();
        pnlSwapHeader.ResumeLayout(false);
        pnlSwapHeader.PerformLayout();
        statusPanel.ResumeLayout(false);
        statusPanel.PerformLayout();
        ResumeLayout(false);
        PerformLayout();
    }

    #endregion

    private Panel headerPanel;
    private Label lblTitle;

    private FlowLayoutPanel toolbar;
    private Label lblDeptFilter;
    private ComboBox _cboDepartment;
    private TextBox _txtSearch;
    private FlowLayoutPanel pnlWeekNav;
    private Button _btnPrevWeek;
    private Label _lblWeekDisplay;
    private Button _btnNextWeek;
    private Button _btnRegisterAbsence;
    private Button _btnRequestSwap;
    private Button _btnRefresh;

    private TabControl _tabControl;
    private TabPage tabSchedule;
    private SplitContainer splitSchedule;
    private Panel pnlMasterHeader;
    private Label lblMasterTitle;
    private DataGridView _gridDoctorsMaster;
    private DataGridViewTextBoxColumn colDocId;
    private DataGridViewTextBoxColumn colDocName;
    private DataGridViewTextBoxColumn colDocDept;
    private DataGridViewTextBoxColumn colDocSpecialty;

    private Panel pnlDetailHeader;
    private Label _lblSelectedDoctorHeader;
    private Label _lblDoctorWorkloadBadge;
    private DataGridView _gridScheduleMatrix;
    private FlowLayoutPanel matrixToolbar;
    private Button _btnActionAbsenceForShift;
    private Button _btnActionSwapForShift;
    private Button _btnActionViewPatients;

    private TabPage tabAbsence;
    private SplitContainer splitAbsence;
    private Panel pnlAbsenceHeader;
    private Label lblAbsenceTitle;
    private DataGridView _gridAbsences;
    private DataGridViewTextBoxColumn colAbsCode;
    private DataGridViewTextBoxColumn colAbsDate;
    private DataGridViewTextBoxColumn colAbsShift;
    private DataGridViewTextBoxColumn colAbsDoctor;
    private DataGridViewTextBoxColumn colAbsDept;
    private DataGridViewTextBoxColumn colAbsType;
    private DataGridViewTextBoxColumn colAbsPlan;
    private DataGridViewTextBoxColumn colAbsStatus;
    private DataGridViewTextBoxColumn colAbsApprover;

    private Panel pnlReallocHeader;
    private Label lblReallocTitle;
    private DataGridView _gridReallocatedPatients;
    private DataGridViewTextBoxColumn colPatTicket;
    private DataGridViewTextBoxColumn colPatName;
    private DataGridViewTextBoxColumn colPatOldDoc;
    private DataGridViewTextBoxColumn colPatNewDoc;
    private DataGridViewTextBoxColumn colPatTime;
    private DataGridViewTextBoxColumn colPatStatus;

    private TabPage tabSwap;
    private Panel pnlSwapHeader;
    private Label lblSwapTitle;
    private Button _btnApproveSwap;
    private Button _btnRejectSwap;
    private DataGridView _gridShiftSwaps;
    private DataGridViewTextBoxColumn colSwapCode;
    private DataGridViewTextBoxColumn colSwapDocA;
    private DataGridViewTextBoxColumn colSwapShiftA;
    private DataGridViewTextBoxColumn colSwapDocB;
    private DataGridViewTextBoxColumn colSwapShiftB;
    private DataGridViewTextBoxColumn colSwapReason;
    private DataGridViewTextBoxColumn colSwapStatus;

    private Panel statusPanel;
    private Label _statusLabel;
}

