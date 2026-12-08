using System.Text;
using System.Text.Json;
using HIS.BLL.Options;
using HIS.BLL.Security;
using HIS.BLL.Services;
using HIS.DAL;
using HIS.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HIS.Tests;

public class WinFormsServicesTests
{
    private static AppDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options, TimeProvider.System);
    }

    private static DateTime LocalNow() =>
        DateTime.SpecifyKind(TimeProvider.System.GetLocalNow().DateTime, DateTimeKind.Unspecified);

    [Theory]
    [InlineData("ADMIN", true, true, true, true, true, true, true, true)]
    [InlineData("RECEPTIONIST", true, true, false, true, false, false, false, false)]
    [InlineData("DOCTOR", true, false, false, true, true, false, false, false)]
    [InlineData("DEPARTMENT_HEAD", true, false, false, true, true, false, true, false)]
    [InlineData("DEPT_HEAD", true, false, false, true, true, false, true, false)]
    [InlineData("NURSE", true, true, true, true, false, false, false, false)]
    [InlineData("ACCOUNTANT", true, false, false, false, false, true, false, false)]
    [InlineData("CASHIER", true, false, false, false, false, true, false, false)]
    [InlineData("UNKNOWN", false, false, false, false, false, false, false, false)]
    [InlineData(null, false, false, false, false, false, false, false, false)]
    public void RolePermissions_MapsExpectedModulesForWinFormsRoles(
        string? roleCode,
        bool dashboard,
        bool reception,
        bool vitalSigns,
        bool patients,
        bool examination,
        bool cashier,
        bool reports,
        bool admin)
    {
        var perms = RolePermissions.For(roleCode);
        Assert.Equal(dashboard, perms.Contains(RolePermissions.Dashboard));
        Assert.Equal(reception, perms.Contains(RolePermissions.Reception));
        Assert.Equal(vitalSigns, perms.Contains(RolePermissions.VitalSigns));
        Assert.Equal(patients, perms.Contains(RolePermissions.Patients));
        Assert.Equal(examination, perms.Contains(RolePermissions.Examination));
        Assert.Equal(cashier, perms.Contains(RolePermissions.Cashier));
        Assert.Equal(reports, perms.Contains(RolePermissions.Reports));
        Assert.Equal(admin, perms.Contains(RolePermissions.Admin));
    }

    [Fact]
    public async Task DepartmentAndStaffServices_CreateAndList_WorksEndToEnd()
    {
        await using var db = CreateDbContext();
        var deptSvc = new DepartmentService(db);
        var doctorSvc = new DoctorService(db, TimeProvider.System);
        var staffSvc = new StaffService(db, doctorSvc, TimeProvider.System);

        var role = new Role { Id = (int)RoleId.Doctor, Code = "DOCTOR", Name = "Bác sĩ" };
        db.Roles.Add(role);
        await db.SaveChangesAsync();

        var createdDept = await deptSvc.CreateDepartmentAsync("Khoa Nội", "Khám nội tổng quát");
        var departments = await deptSvc.GetDepartmentsAsync();
        Assert.Single(departments);
        Assert.Equal("Khoa Nội", createdDept.Name);

        var createdStaff = await staffSvc.CreateStaffAsync("bs.an", "Secret123!", "BS. Nguyễn Văn An", role.Id);
        var staffList = await staffSvc.GetStaffAsync();
        Assert.Single(staffList);
        Assert.Equal("bs.an", createdStaff.Username);
        Assert.Equal("DOCTOR", createdStaff.RoleCode);

        var updatedDept = await deptSvc.UpdateDepartmentAsync(createdDept.Id, "Khoa Nội Tổng Hợp", "Updated");
        Assert.Equal("Khoa Nội Tổng Hợp", updatedDept.Name);
        await Assert.ThrowsAsync<InvalidOperationException>(() => deptSvc.DeleteDepartmentAsync(createdDept.Id));

        var emptyDept = await deptSvc.CreateDepartmentAsync("Khoa Tạm", null);
        Assert.True(await deptSvc.DeleteDepartmentAsync(emptyDept.Id));
        Assert.Single(await deptSvc.GetDepartmentsAsync());
    }

    [Fact]
    public async Task AdminReportService_ComputesRevenueDepartmentStatsAndCsv_AndBlocksNonAdmin()
    {
        await using var db = CreateDbContext();
        var now = LocalNow();
        var today = DateOnly.FromDateTime(now);

        var adminRole = new Role { Id = (int)RoleId.Admin, Code = "ADMIN", Name = "Admin" };
        var docRole = new Role { Id = (int)RoleId.Doctor, Code = "DOCTOR", Name = "Doctor" };
        var adminAcc = new Account { Id = 1, Username = "admin", PasswordHash = "x", Role = adminRole, RoleId = adminRole.Id, IsActive = true };
        var docAcc = new Account { Id = 2, Username = "doc", PasswordHash = "x", Role = docRole, RoleId = docRole.Id, IsActive = true };
        var dept = new Department { Id = 10, Name = "Khoa Tim Mạch" };
        var doctor = new Doctor { Id = 20, Account = docAcc, AccountId = docAcc.Id, Department = dept, DepartmentId = dept.Id, FullName = "BS. Bình" };
        var patient = new Patient { Id = 30, FullName = "Trần Thị Hoa", PhoneNumber = "0901234567", DateOfBirth = new DateOnly(1990, 1, 1) };
        var status = new AppointmentStatus { Id = (int)AppointmentStatusId.Completed, Code = "COMPLETED", Name = "Hoàn thành" };
        var appt = new Appointment
        {
            Id = 40,
            AppointmentCode = "AP-001",
            Patient = patient,
            PatientId = patient.Id,
            Doctor = doctor,
            DoctorId = doctor.Id,
            Department = dept,
            DepartmentId = dept.Id,
            Status = status,
            StatusId = status.Id,
            CheckedInAt = now,
            CreatedAt = now,
            UpdatedAt = now
        };
        var invoice = new Invoice
        {
            Id = 50,
            Appointment = appt,
            AppointmentId = appt.Id,
            Patient = patient,
            PatientId = patient.Id,
            TotalAmount = 500_000m,
            PatientAmount = 400_000m,
            InsuranceCoveredAmount = 100_000m,
            Status = InvoiceStatus.Paid,
            CreatedAt = now
        };
        var payment = new Payment
        {
            Id = 60,
            Invoice = invoice,
            InvoiceId = invoice.Id,
            Amount = 400_000m,
            PaymentType = PaymentType.Payment,
            PaymentMethod = PaymentMethod.Cash,
            PaidAt = now
        };

        db.AddRange(adminRole, docRole, adminAcc, docAcc, dept, doctor, patient, status, appt, invoice, payment);
        await db.SaveChangesAsync();

        var reportSvc = new AdminReportService(db);

        var revenue = await reportSvc.GetRevenueAsync(adminAcc.Id, today, today);
        Assert.Equal(400_000m, revenue.Revenue);
        Assert.Equal(400_000m, revenue.Payments);

        var deptStats = await reportSvc.GetDepartmentStatsAsync(adminAcc.Id, today, today);
        var row = Assert.Single(deptStats);
        Assert.Equal("Khoa Tim Mạch", row.DepartmentName);
        Assert.Equal(1, row.Visits);
        Assert.Equal(400_000m, row.Revenue);

        var csv = Encoding.UTF8.GetString(await reportSvc.ExportRevenueAsync(adminAcc.Id, today, today));
        Assert.Contains("400000", csv);

        await Assert.ThrowsAnyAsync<Exception>(() => reportSvc.GetRevenueAsync(docAcc.Id, today, today));
    }

    [Fact]
    public async Task ReceptionAndVitalSignsServices_NurseGetsDepartmentQueueAndDesk_NonNurseForbidden()
    {
        await using var db = CreateDbContext();
        var now = LocalNow();

        var nurseRole = new Role { Id = (int)RoleId.Nurse, Code = "NURSE", Name = "Điều dưỡng" };
        var docRole = new Role { Id = (int)RoleId.Doctor, Code = "DOCTOR", Name = "Bác sĩ" };
        var nurseAcc = new Account { Id = 1, Username = "nurse1", PasswordHash = "x", Role = nurseRole, RoleId = nurseRole.Id, IsActive = true };
        var docAcc = new Account { Id = 2, Username = "doc1", PasswordHash = "x", Role = docRole, RoleId = docRole.Id, IsActive = true };
        var dept = new Department { Id = 5, Name = "Khoa Nhi" };
        var nurse = new Nurse { Id = 11, Account = nurseAcc, AccountId = nurseAcc.Id, Department = dept, DepartmentId = dept.Id, FullName = "ĐD. Lan" };
        var doctor = new Doctor { Id = 12, Account = docAcc, AccountId = docAcc.Id, Department = dept, DepartmentId = dept.Id, FullName = "BS. Minh" };
        var patient = new Patient { Id = 13, FullName = "Bé An", PhoneNumber = "0988777666", DateOfBirth = new DateOnly(2020, 5, 5) };
        var checkedIn = new AppointmentStatus { Id = (int)AppointmentStatusId.CheckedIn, Code = "CHECKED_IN", Name = "Đã tiếp nhận" };
        var appt = new Appointment
        {
            Id = 14,
            AppointmentCode = "AP-100",
            Patient = patient,
            PatientId = patient.Id,
            Doctor = doctor,
            DoctorId = doctor.Id,
            Department = dept,
            DepartmentId = dept.Id,
            Status = checkedIn,
            StatusId = checkedIn.Id,
            CheckedInAt = now,
            CreatedAt = now,
            UpdatedAt = now
        };

        db.AddRange(nurseRole, docRole, nurseAcc, docAcc, dept, nurse, doctor, patient, checkedIn, appt);
        await db.SaveChangesAsync();

        var receptionSvc = new ReceptionService(db, TimeProvider.System, Options.Create(new BookingOptions()));
        var deskOk = await receptionSvc.GetDeskAsync(nurseAcc.Id, null);
        Assert.True(deskOk.IsSuccess);
        Assert.Equal("Khoa Nhi", deskOk.Value!.Department);
        Assert.Single(deskOk.Value.Visits);

        var deskForbidden = await receptionSvc.GetDeskAsync(docAcc.Id, null);
        Assert.False(deskForbidden.IsSuccess);

        var vitalsSvc = new VitalSignsService(db, TimeProvider.System);
        var queueOk = await vitalsSvc.GetQueueAsync(nurseAcc.Id);
        Assert.True(queueOk.IsSuccess);
        Assert.Single(queueOk.Value!);
        Assert.Equal("Bé An", queueOk.Value![0].PatientName);

        var queueForbidden = await vitalsSvc.GetQueueAsync(docAcc.Id);
        Assert.False(queueForbidden.IsSuccess);
    }

    [Fact]
    public async Task DoctorBillingAndCashierShiftServices_QueryMethodsWorkWithInMemoryDb()
    {
        await using var db = CreateDbContext();
        var now = LocalNow();
        var today = DateOnly.FromDateTime(now);

        var docRole = new Role { Id = (int)RoleId.Doctor, Code = "DOCTOR", Name = "Bác sĩ" };
        var cashRole = new Role { Id = (int)RoleId.Nurse, Code = "CASHIER", Name = "Thu ngân" };
        var docAcc = new Account { Id = 1, Username = "doc2", PasswordHash = "x", Role = docRole, RoleId = docRole.Id, IsActive = true };
        var cashAcc = new Account { Id = 2, Username = "cashier1", PasswordHash = "x", Role = cashRole, RoleId = cashRole.Id, IsActive = true };
        var dept = new Department { Id = 3, Name = "Khoa Mắt" };
        var room = new ClinicRoom { Id = 4, Department = dept, DepartmentId = dept.Id, RoomName = "Phòng Mắt 1", RoomNumber = "101" };
        var doctor = new Doctor { Id = 7, Account = docAcc, AccountId = docAcc.Id, Department = dept, DepartmentId = dept.Id, FullName = "BS. Cường", Specialty = "Mắt" };
        var patient = new Patient { Id = 8, FullName = "Lê Văn Tùng", PhoneNumber = "0912345678", DateOfBirth = new DateOnly(1985, 2, 2) };
        var slot = new AppointmentSlot
        {
            Id = 9,
            Doctor = doctor,
            DoctorId = doctor.Id,
            Room = room,
            RoomId = room.Id,
            StartTime = today.ToDateTime(new TimeOnly(8, 0)),
            EndTime = today.ToDateTime(new TimeOnly(8, 30))
        };
        var readyStatus = new AppointmentStatus { Id = (int)AppointmentStatusId.ReadyForDoctor, Code = "READY_FOR_DOCTOR", Name = "Chờ khám" };
        var completedStatus = new AppointmentStatus { Id = (int)AppointmentStatusId.Completed, Code = "COMPLETED", Name = "Hoàn thành" };

        var queuedAppt = new Appointment
        {
            Id = 15,
            AppointmentCode = "AP-201",
            Patient = patient,
            PatientId = patient.Id,
            Doctor = doctor,
            DoctorId = doctor.Id,
            Department = dept,
            DepartmentId = dept.Id,
            Slot = slot,
            SlotId = slot.Id,
            Status = readyStatus,
            StatusId = readyStatus.Id,
            QueueNumber = "A01",
            CheckedInAt = now.AddMinutes(-10),
            CreatedAt = now,
            UpdatedAt = now
        };
        var unpaidAppt = new Appointment
        {
            Id = 16,
            AppointmentCode = "AP-202",
            Patient = patient,
            PatientId = patient.Id,
            Doctor = doctor,
            DoctorId = doctor.Id,
            Department = dept,
            DepartmentId = dept.Id,
            Slot = slot,
            SlotId = slot.Id,
            Status = completedStatus,
            StatusId = completedStatus.Id,
            CreatedAt = now,
            UpdatedAt = now
        };
        var unpaidInvoice = new Invoice
        {
            Id = 17,
            Appointment = unpaidAppt,
            AppointmentId = unpaidAppt.Id,
            Patient = patient,
            PatientId = patient.Id,
            TotalAmount = 200_000m,
            PatientAmount = 200_000m,
            Status = InvoiceStatus.Unpaid,
            CreatedAt = now
        };
        var openShiftLog = new AccessLog
        {
            Id = 18,
            EntityName = CashierShiftService.ShiftEntityName,
            EntityId = 18,
            AccountId = cashAcc.Id,
            Action = CashierShiftService.ActionOpen,
            OccurredAt = now,
            Details = JsonSerializer.Serialize(new { OpeningCash = 1_000_000m, Note = "Ca sáng" })
        };

        db.AddRange(docRole, cashRole, docAcc, cashAcc, dept, room, doctor, patient, slot, readyStatus, completedStatus, queuedAppt, unpaidAppt, unpaidInvoice, openShiftLog);
        await db.SaveChangesAsync();

        var doctorSvc = new DoctorService(db, TimeProvider.System);
        var doctors = await doctorSvc.GetDoctorsAsync();
        Assert.Single(doctors);
        var queue = await doctorSvc.GetQueuePatientsAsync(doctor.Id, today, ExamShift.Morning);
        Assert.Single(queue);
        Assert.Equal("A01", queue[0].QueueNumber);

        var billingSvc = new BillingService(db, TimeProvider.System);
        var pending = await billingSvc.GetPendingInvoicesAsync();
        Assert.Equal(2, pending.Count);
        Assert.Contains(pending, p => p.AppointmentCode == "AP-202" && p.TotalAmount == 200_000m);
        var matchedPatients = await billingSvc.SearchPatientsAsync("Tùng");
        Assert.Single(matchedPatients);

        var shiftSvc = new CashierShiftService(db, TimeProvider.System);
        var currentShift = await shiftSvc.GetCurrentShiftAsync(cashAcc.Id);
        Assert.NotNull(currentShift);
        Assert.Equal(1_000_000m, currentShift.OpeningCash);
        var shifts = await shiftSvc.GetShiftsAsync(today, cashAcc.Id);
        Assert.Single(shifts);
    }
}
