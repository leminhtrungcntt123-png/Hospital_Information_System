using HIS.WinForms.Infrastructure;
using System.Drawing;
using System.Windows.Forms;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.WinForms.Controls;
using HIS.WinForms.Dialogs;

namespace HIS.WinForms.Pages;

public sealed class CatalogPage : OperationPage
{
    private readonly IHospitalCatalogService _catalogService;
    private readonly IDepartmentService _departmentService;

    private readonly DataGridView _gridRooms;
    private readonly DataGridView _gridServices;
    private readonly DataGridView _gridMeds;
    private readonly Label _lblStatus;

    private IReadOnlyList<DepartmentListItemDto> _departments = [];
    private IReadOnlyList<AdminOption> _serviceTypes = [];

    public CatalogPage(IHospitalCatalogService catalogService, IDepartmentService departmentService)
    {
        _catalogService = catalogService;
        _departmentService = departmentService;

        Dock = DockStyle.Fill;
        BackColor = Theme.Canvas;
        Padding = new Padding(24, 18, 24, 16);

        var header = UiHelpers.CreatePageHeader(
            "Quản lý danh mục bệnh viện",
            "Phòng khám (ClinicRooms), Dịch vụ kỹ thuật/CLS (Services) và Danh mục thuốc (Medications) phục vụ khám chữa bệnh.");

        var tabs = new TabControl { Dock = DockStyle.Fill, Font = new Font("Segoe UI", 9.5F), Padding = new Point(14, 5) };

        // Tab 1: Phòng khám
        var tabRooms = new TabPage("Phòng khám") { BackColor = Theme.Canvas, Padding = new Padding(0, 8, 0, 0) };
        _gridRooms = UiHelpers.CreateGrid();
        _gridRooms.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "ID", FillWeight = 25 });
        _gridRooms.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Số phòng", FillWeight = 50 });
        _gridRooms.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Tên phòng khám", FillWeight = 110 });
        _gridRooms.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Chuyên khoa", FillWeight = 90 });
        _gridRooms.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Lịch đang mở", FillWeight = 45 });
        BuildTabToolbar(tabRooms, _gridRooms,
            ("+ Thêm phòng", Theme.Blue, Color.White, OnAddRoomAsync),
            ("Sửa phòng", Theme.Surface, Theme.Navy, OnEditRoomAsync),
            ("Xóa phòng", Theme.Red, Color.White, OnDeleteRoomAsync),
            ("Làm mới", Theme.Surface, Theme.Navy, LoadRoomsAsync));

        // Tab 2: Dịch vụ CLS
        var tabServices = new TabPage("Dịch vụ kỹ thuật & CLS") { BackColor = Theme.Canvas, Padding = new Padding(0, 8, 0, 0) };
        _gridServices = UiHelpers.CreateGrid();
        _gridServices.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "ID", FillWeight = 25 });
        _gridServices.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Loại dịch vụ", FillWeight = 75 });
        _gridServices.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Tên dịch vụ", FillWeight = 125 });
        _gridServices.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Đơn giá (VNĐ)", FillWeight = 60 });
        _gridServices.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Trạng thái", FillWeight = 45 });
        BuildTabToolbar(tabServices, _gridServices,
            ("+ Thêm dịch vụ", Theme.Blue, Color.White, OnAddServiceAsync),
            ("Sửa dịch vụ", Theme.Surface, Theme.Navy, OnEditServiceAsync),
            ("Làm mới", Theme.Surface, Theme.Navy, LoadServicesAsync));

        // Tab 3: Thuốc
        var tabMeds = new TabPage("Danh mục thuốc") { BackColor = Theme.Canvas, Padding = new Padding(0, 8, 0, 0) };
        _gridMeds = UiHelpers.CreateGrid();
        _gridMeds.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "ID", FillWeight = 25 });
        _gridMeds.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Tên thuốc", FillWeight = 100 });
        _gridMeds.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Hoạt chất", FillWeight = 90 });
        _gridMeds.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Hàm lượng", FillWeight = 55 });
        _gridMeds.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Đơn vị", FillWeight = 45 });
        _gridMeds.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Đơn giá (VNĐ)", FillWeight = 55 });
        _gridMeds.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Trạng thái", FillWeight = 45 });
        BuildTabToolbar(tabMeds, _gridMeds,
            ("+ Thêm thuốc", Theme.Blue, Color.White, OnAddMedAsync),
            ("Sửa thuốc", Theme.Surface, Theme.Navy, OnEditMedAsync),
            ("Làm mới", Theme.Surface, Theme.Navy, LoadMedsAsync));

        tabs.TabPages.AddRange([tabRooms, tabServices, tabMeds]);

        var statusPanel = new Panel { Dock = DockStyle.Bottom, Height = 28, BackColor = Theme.Canvas };
        _lblStatus = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 8.5F), ForeColor = Theme.Muted, Text = "Đang tải..." };
        statusPanel.Controls.Add(_lblStatus);

        Controls.Add(tabs);
        Controls.Add(statusPanel);
        Controls.Add(header);

        Load += async (_, _) => await RunPageAsync(LoadAllAsync, _lblStatus);
    }

    private void BuildTabToolbar(
        TabPage tab,
        DataGridView grid,
        params (string text, Color bg, Color fg, Func<Task> action)[] buttons)
    {
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, BackColor = Theme.Canvas, Padding = new Padding(0, 4, 0, 6), WrapContents = false };
        foreach (var (text, bg, fg, action) in buttons)
        {
            var btn = UiHelpers.CreateButton(text, bg, fg, 125, 32);
            btn.Click += async (_, _) => await RunPageAsync(action, _lblStatus);
            bar.Controls.Add(btn);
        }
        tab.Controls.Add(grid);
        tab.Controls.Add(bar);
    }

    private async Task LoadAllAsync()
    {
        try
        {
            _departments = await CurrentAsync(Service(_departmentService).GetDepartmentsAsync(cancellationToken: ReadToken));
            _serviceTypes = await CurrentAsync(Service(_catalogService).GetServiceTypesAsync(ct: ReadToken));
            await LoadRoomsAsync();
            await LoadServicesAsync();
            await LoadMedsAsync();
            _lblStatus.Text = "Đã tải đầy đủ danh mục bệnh viện.";
            _lblStatus.ForeColor = Theme.Green;
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested)
        {
            _lblStatus.Text = $"Lỗi tải danh mục: {ex.Message}";
            _lblStatus.ForeColor = Theme.Red;
        }
    }

    private async Task LoadRoomsAsync()
    {
        var rooms = await CurrentAsync(Service(_catalogService).GetRoomsAsync(ct: ReadToken));
        _gridRooms.Rows.Clear();
        foreach (var r in rooms)
        {
            int idx = _gridRooms.Rows.Add(r.Id, r.RoomNumber, r.RoomName, r.DepartmentName, r.ActiveSchedulesCount);
            _gridRooms.Rows[idx].Tag = r;
        }
    }

    private async Task LoadServicesAsync()
    {
        var services = await CurrentAsync(Service(_catalogService).GetServicesAsync(ct: ReadToken));
        _gridServices.Rows.Clear();
        foreach (var s in services)
        {
            int idx = _gridServices.Rows.Add(s.Id, s.ServiceTypeName, s.Name, $"{s.Price:N0}", s.IsActive ? "Áp dụng" : "Ngưng");
            _gridServices.Rows[idx].Tag = s;
        }
    }

    private async Task LoadMedsAsync()
    {
        var meds = await CurrentAsync(Service(_catalogService).GetMedicationsAsync(ct: ReadToken));
        _gridMeds.Rows.Clear();
        foreach (var m in meds)
        {
            int idx = _gridMeds.Rows.Add(m.Id, m.Name, m.ActiveIngredient ?? "—", m.Strength ?? "—", m.Unit, $"{m.Price:N0}", m.IsActive ? "Đang dùng" : "Ngưng");
            _gridMeds.Rows[idx].Tag = m;
        }
    }

    private async Task OnAddRoomAsync()
    {
        using var dlg = new RoomEditDialog(_departments);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            await CurrentAsync(Service(_catalogService).CreateRoomAsync(new CreateRoomRequest { DepartmentId = dlg.DepartmentId, RoomNumber = dlg.RoomNumber, RoomName = dlg.RoomName }));
            await LoadRoomsAsync();
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested) { MessageBox.Show(this, ex.Message, "Lỗi thêm phòng", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private async Task OnEditRoomAsync()
    {
        if (_gridRooms.CurrentRow?.Tag is not AdminRoomRow room) return;
        using var dlg = new RoomEditDialog(_departments, room);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            await CurrentAsync(Service(_catalogService).UpdateRoomAsync(room.Id, new CreateRoomRequest { DepartmentId = dlg.DepartmentId, RoomNumber = dlg.RoomNumber, RoomName = dlg.RoomName }));
            await LoadRoomsAsync();
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested) { MessageBox.Show(this, ex.Message, "Lỗi sửa phòng", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private async Task OnDeleteRoomAsync()
    {
        if (_gridRooms.CurrentRow?.Tag is not AdminRoomRow room) return;
        if (MessageBox.Show(this, $"Xóa phòng '{room.RoomNumber} - {room.RoomName}'?", "Xác nhận", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        try
        {
            await CurrentAsync(Service(_catalogService).DeleteRoomAsync(room.Id));
            await LoadRoomsAsync();
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested) { MessageBox.Show(this, ex.Message, "Không thể xóa phòng", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private async Task OnAddServiceAsync()
    {
        using var dlg = new ServiceEditDialog(_serviceTypes);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            await CurrentAsync(Service(_catalogService).UpsertServiceAsync(new UpsertServiceRequest { ServiceTypeId = dlg.ServiceTypeId, Name = dlg.ServiceName, Price = dlg.Price, IsActive = dlg.IsServiceActive }));
            await LoadServicesAsync();
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested) { MessageBox.Show(this, ex.Message, "Lỗi thêm dịch vụ", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private async Task OnEditServiceAsync()
    {
        if (_gridServices.CurrentRow?.Tag is not AdminServiceRow svc) return;
        using var dlg = new ServiceEditDialog(_serviceTypes, svc);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            await CurrentAsync(Service(_catalogService).UpsertServiceAsync(new UpsertServiceRequest { Id = svc.Id, ServiceTypeId = dlg.ServiceTypeId, Name = dlg.ServiceName, Price = dlg.Price, IsActive = dlg.IsServiceActive }));
            await LoadServicesAsync();
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested) { MessageBox.Show(this, ex.Message, "Lỗi sửa dịch vụ", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private async Task OnAddMedAsync()
    {
        using var dlg = new MedicationEditDialog();
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            await CurrentAsync(Service(_catalogService).UpsertMedicationAsync(new UpsertMedicationRequest { Name = dlg.MedName, ActiveIngredient = dlg.ActiveIngredient, Strength = dlg.Strength, Unit = dlg.Unit, Price = dlg.Price, IsActive = dlg.IsMedActive }));
            await LoadMedsAsync();
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested) { MessageBox.Show(this, ex.Message, "Lỗi thêm thuốc", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private async Task OnEditMedAsync()
    {
        if (_gridMeds.CurrentRow?.Tag is not AdminMedicationRow med) return;
        using var dlg = new MedicationEditDialog(med);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            await CurrentAsync(Service(_catalogService).UpsertMedicationAsync(new UpsertMedicationRequest { Id = med.Id, Name = dlg.MedName, ActiveIngredient = dlg.ActiveIngredient, Strength = dlg.Strength, Unit = dlg.Unit, Price = dlg.Price, IsActive = dlg.IsMedActive }));
            await LoadMedsAsync();
        }
        catch (Exception ex) when (!ReadToken.IsCancellationRequested) { MessageBox.Show(this, ex.Message, "Lỗi sửa thuốc", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }
}
