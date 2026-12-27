using HIS.BLL.Common;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.Domain;
using HIS.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace HIS.Tests.Unit;

/// <summary>
/// Regression tests for Session 1C:
/// - Part 1 fixes after 1AB review (Admin clinical bypass removal, SourceAppointmentId checks, Transfer order checks)
/// - Part 2 guards (bed maintenance/occupied, already admitted, Postgres constraint mapping, catalog negative prices)
/// </summary>
public sealed class Inpatient1CRegressionTests
{
    private static readonly DateTime Now = new(2026, 12, 27, 12, 0, 0);

    private const int AdminAccountId = 1;
    private const int BsNamAccountId = 5;
    private const int BsThuAccountId = 7;
    private const int NurseLanAccountId = 10;
    private const int NurseHoaAccountId = 11;

    private const int DeptNoiId = 1;
    private const int DeptNgoaiId = 2;

    private const int BedG01OccupiedId = 1;
    private const int BedG02AvailableId = 2;
    private const int BedG10MaintenanceId = 10;
    private const int BedG12AvailableNgoaiId = 12;

    private const int PatAdmittedId = 59;
    private const int PatFreeAId = 13;
    private const int PatFreeBId = 14;

    private static (MockAppDbContextHarness Harness, InpatientService Service, HospitalCatalogService Catalog) CreateFixture()
    {
        var clock = new FakeTimeProvider(Now);
        var h = new MockAppDbContextHarness(clock);

        var deptNoi = new Department { Id = DeptNoiId, Name = "UAT Nội tổng quát", DepartmentType = DepartmentType.Clinical };
        var deptNgoai = new Department { Id = DeptNgoaiId, Name = "UAT Ngoại tổng quát", DepartmentType = DepartmentType.Clinical };
        h.Departments.AddRange([deptNoi, deptNgoai]);

        h.Accounts.AddRange([
            new Account { Id = AdminAccountId, Username = "admin", RoleId = (int)RoleId.Admin, IsActive = true },
            new Account { Id = BsNamAccountId, Username = "bs_nam", RoleId = (int)RoleId.Doctor, IsActive = true },
            new Account { Id = BsThuAccountId, Username = "bs_thu", RoleId = (int)RoleId.Doctor, IsActive = true },
            new Account { Id = NurseLanAccountId, Username = "nurse_lan", RoleId = (int)RoleId.Nurse, IsActive = true },
            new Account { Id = NurseHoaAccountId, Username = "nurse_hoa", RoleId = (int)RoleId.Nurse, IsActive = true }
        ]);

        var docNam = new Doctor { Id = 1, AccountId = BsNamAccountId, DepartmentId = DeptNoiId, FullName = "UAT Nam", Department = deptNoi };
        var docThu = new Doctor { Id = 3, AccountId = BsThuAccountId, DepartmentId = DeptNgoaiId, FullName = "UAT Thu", Department = deptNgoai };
        h.Doctors.AddRange([docNam, docThu]);

        h.Nurses.AddRange([
            new Nurse { Id = 1, AccountId = NurseLanAccountId, DepartmentId = DeptNoiId, FullName = "UAT Lan", Department = deptNoi },
            new Nurse { Id = 2, AccountId = NurseHoaAccountId, DepartmentId = DeptNgoaiId, FullName = "UAT Hoa", Department = deptNgoai }
        ]);

        var pAdmitted = new Patient { Id = PatAdmittedId, FullName = "BN Đang Nằm", DateOfBirth = new DateOnly(1990, 1, 1), Gender = Gender.Male, PhoneNumber = "0900000059" };
        var pFreeA = new Patient { Id = PatFreeAId, FullName = "BN Tự Do A", DateOfBirth = new DateOnly(1992, 2, 2), Gender = Gender.Female, PhoneNumber = "0900000013" };
        var pFreeB = new Patient { Id = PatFreeBId, FullName = "BN Tự Do B", DateOfBirth = new DateOnly(1994, 3, 3), Gender = Gender.Male, PhoneNumber = "0900000014" };
        h.Patients.AddRange([pAdmitted, pFreeA, pFreeB]);

        var g01 = new InpatientBed { Id = BedG01OccupiedId, DepartmentId = DeptNoiId, Department = deptNoi, RoomNumber = "NT101", BedCode = "G01", DailyRate = 300_000m, Status = BedStatus.Occupied, IsActive = true };
        var g02 = new InpatientBed { Id = BedG02AvailableId, DepartmentId = DeptNoiId, Department = deptNoi, RoomNumber = "NT101", BedCode = "G02", DailyRate = 300_000m, Status = BedStatus.Available, IsActive = true };
        var g10 = new InpatientBed { Id = BedG10MaintenanceId, DepartmentId = DeptNoiId, Department = deptNoi, RoomNumber = "NT103", BedCode = "G10", DailyRate = 300_000m, Status = BedStatus.Maintenance, IsActive = true };
        var g12 = new InpatientBed { Id = BedG12AvailableNgoaiId, DepartmentId = DeptNgoaiId, Department = deptNgoai, RoomNumber = "NT201", BedCode = "G12", DailyRate = 500_000m, Status = BedStatus.Available, IsActive = true };
        h.InpatientBeds.AddRange([g01, g02, g10, g12]);

        var nt07 = new InpatientAdmission
        {
            Id = 7,
            AdmissionCode = "NT07",
            PatientId = PatAdmittedId,
            Patient = pAdmitted,
            DepartmentId = DeptNoiId,
            Department = deptNoi,
            BedId = BedG01OccupiedId,
            Bed = g01,
            AttendingDoctorId = docNam.Id,
            AttendingDoctor = docNam,
            AdmissionDate = Now.AddDays(-1),
            AdmissionReason = "Viêm phổi",
            InitialDiagnosis = "Viêm phổi",
            Status = InpatientAdmissionStatus.Admitted
        };
        g01.Admissions.Add(nt07);
        h.InpatientAdmissions.Add(nt07);

        // Outpatient appointments for source validation
        var apptNoiCompleted = new Appointment
        {
            Id = 100,
            AppointmentCode = "OP-100",
            PatientId = PatFreeAId,
            Patient = pFreeA,
            DepartmentId = DeptNoiId,
            Department = deptNoi,
            DoctorId = docNam.Id,
            StatusId = (int)AppointmentStatusId.Completed,
            Reason = "Khám Nội",
            UpdatedAt = Now.AddMinutes(-30),
            MedicalRecord = new MedicalRecord { Id = 100, AppointmentId = 100, DoctorId = docNam.Id, PrimaryDiagnosisDesc = "Sốt xuất huyết" }
        };
        var apptNgoaiOrder = new Appointment
        {
            Id = 101,
            AppointmentCode = "OP-101",
            PatientId = PatFreeAId,
            Patient = pFreeA,
            DepartmentId = DeptNoiId,
            Department = deptNoi,
            DoctorId = docNam.Id,
            StatusId = (int)AppointmentStatusId.Completed,
            Reason = "Khám Nội [ADMIT_ORDER|DEPT=2|DIAG=Viêm ruột thừa|NOTE=Chuyển mổ|AT=2026-12-27 11:30|BY=UAT Nam]",
            UpdatedAt = Now.AddMinutes(-20),
            MedicalRecord = new MedicalRecord { Id = 101, AppointmentId = 101, DoctorId = docNam.Id, PrimaryDiagnosisDesc = "Viêm ruột thừa" }
        };
        var apptDep = new Appointment
        {
            Id = 102,
            AppointmentCode = "DEP-NT07",
            PatientId = PatFreeAId,
            Patient = pFreeA,
            DepartmentId = DeptNoiId,
            StatusId = (int)AppointmentStatusId.Completed,
            Reason = "Phiếu nội trú",
            UpdatedAt = Now.AddMinutes(-20)
        };
        var apptCancelled = new Appointment
        {
            Id = 103,
            AppointmentCode = "OP-103",
            PatientId = PatFreeAId,
            Patient = pFreeA,
            DepartmentId = DeptNoiId,
            StatusId = (int)AppointmentStatusId.Cancelled,
            Reason = "Đã hủy",
            UpdatedAt = Now.AddMinutes(-20)
        };
        var apptMalformedOrder = new Appointment
        {
            Id = 104,
            AppointmentCode = "OP-104",
            PatientId = PatFreeAId,
            Patient = pFreeA,
            DepartmentId = DeptNoiId,
            StatusId = (int)AppointmentStatusId.Completed,
            Reason = "Khám Nội [ADMIT_ORDER|DIAG=Thiếu khoa đích]",
            UpdatedAt = Now.AddMinutes(-20),
            MedicalRecord = new MedicalRecord { Id = 104, AppointmentId = 104, DoctorId = docNam.Id, PrimaryDiagnosisDesc = "Thiếu khoa" }
        };
        var apptAlreadyUsed = new Appointment
        {
            Id = 105,
            AppointmentCode = "OP-105",
            PatientId = PatFreeBId,
            Patient = pFreeB,
            DepartmentId = DeptNoiId,
            StatusId = (int)AppointmentStatusId.Completed,
            Reason = "Đã nhập viện",
            UpdatedAt = Now.AddDays(-2)
        };
        h.InpatientAdmissions.Add(new InpatientAdmission
        {
            Id = 99,
            AdmissionCode = "NT09",
            PatientId = PatFreeBId,
            Patient = pFreeB,
            DepartmentId = DeptNoiId,
            Department = deptNoi,
            BedId = BedG02AvailableId,
            Bed = g02,
            AttendingDoctorId = docNam.Id,
            AttendingDoctor = docNam,
            SourceAppointmentId = 105,
            AdmissionDate = Now.AddDays(-2),
            DischargeDate = Now.AddDays(-1),
            AdmissionReason = "Lịch sử",
            InitialDiagnosis = "Cũ",
            Status = InpatientAdmissionStatus.Discharged
        });

        h.Appointments.AddRange([apptNoiCompleted, apptNgoaiOrder, apptDep, apptCancelled, apptMalformedOrder, apptAlreadyUsed]);

        h.ServiceTypes.Add(new ServiceType { Id = 1, Code = "EXAM", Name = "Khám bệnh" });

        return (h, new InpatientService(h.Context, clock), new HospitalCatalogService(h.Context));
    }

    // --- Part 1 #1: Admin must NOT bypass clinical inpatient admission/transfer/cancel ---

    [Fact]
    public async Task Admin_CannotAdmit_Transfer_CancelOrder_OrListUnadmittedPatients()
    {
        var (_, service, _) = CreateFixture();

        var admit = await service.AdmitPatientAsync(
            AdminAccountId,
            new CreateAdmissionRequest(PatFreeAId, DeptNoiId, BedG02AvailableId, 1, "Thử", "Test"));
        var transfer = await service.TransferOutpatientToInpatientAsync(
            AdminAccountId,
            new TransferOutpatientRequest(101, DeptNgoaiId, BedG12AvailableNgoaiId, 3, "Thử", "Test"));
        var cancel = await service.CancelOutpatientAdmissionOrderAsync(AdminAccountId, 101, "Admin hủy");
        var unadmitted = await service.GetUnadmittedPatientsAsync(AdminAccountId);

        Assert.Equal("FORBIDDEN", admit.Error.Code);
        Assert.Equal("FORBIDDEN", transfer.Error.Code);
        Assert.Equal("FORBIDDEN", cancel.Error.Code);
        Assert.Empty(unadmitted);
    }

    // --- Part 1 #2: SourceAppointmentId validation on AdmitPatientAsync ---

    [Fact]
    public async Task AdmitPatient_WithDirectNoSource_Succeeds()
    {
        var (h, service, _) = CreateFixture();

        var res = await service.AdmitPatientAsync(
            NurseLanAccountId,
            new CreateAdmissionRequest(PatFreeAId, DeptNoiId, BedG02AvailableId, 1, "Cấp cứu", "Viêm phế quản"));

        Assert.True(res.IsSuccess);
        Assert.Equal(BedStatus.Occupied, h.InpatientBeds.Single(b => b.Id == BedG02AvailableId).Status);
        Assert.Contains(h.AccessLogs, l => l.Action == "ADMIT_PATIENT" && l.EntityId == res.Value);
    }

    [Fact]
    public async Task AdmitPatient_WithInvalidSourceAppointmentId_Rejected()
    {
        var (_, service, _) = CreateFixture();

        var zero = await service.AdmitPatientAsync(
            NurseLanAccountId,
            new CreateAdmissionRequest(PatFreeAId, DeptNoiId, BedG02AvailableId, 1, "Lý do", "Chẩn đoán", SourceAppointmentId: 0));
        var missing = await service.AdmitPatientAsync(
            NurseLanAccountId,
            new CreateAdmissionRequest(PatFreeAId, DeptNoiId, BedG02AvailableId, 1, "Lý do", "Chẩn đoán", SourceAppointmentId: 9999));
        var dep = await service.AdmitPatientAsync(
            NurseLanAccountId,
            new CreateAdmissionRequest(PatFreeAId, DeptNoiId, BedG02AvailableId, 1, "Lý do", "Chẩn đoán", SourceAppointmentId: 102));

        Assert.Equal("INVALID_SOURCE_APPOINTMENT", zero.Error.Code);
        Assert.Equal("APPOINTMENT_NOT_FOUND", missing.Error.Code);
        Assert.Equal("INVALID_SOURCE_APPOINTMENT", dep.Error.Code);
    }

    [Fact]
    public async Task AdmitPatient_WithWrongPatientSourceAppointment_Rejected()
    {
        var (h, service, _) = CreateFixture();

        var res = await service.AdmitPatientAsync(
            NurseLanAccountId,
            new CreateAdmissionRequest(PatFreeBId, DeptNoiId, BedG02AvailableId, 1, "Lý do", "Chẩn đoán", SourceAppointmentId: 100));

        Assert.False(res.IsSuccess);
        Assert.Equal("SOURCE_APPOINTMENT_PATIENT_MISMATCH", res.Error.Code);
        Assert.Equal(BedStatus.Available, h.InpatientBeds.Single(b => b.Id == BedG02AvailableId).Status);
        Assert.DoesNotContain(h.AccessLogs, l => l.Action == "ADMIT_PATIENT");
    }

    [Fact]
    public async Task AdmitPatient_WithCancelledOrReusedSourceAppointment_Rejected()
    {
        var (_, service, _) = CreateFixture();

        var cancelled = await service.AdmitPatientAsync(
            NurseLanAccountId,
            new CreateAdmissionRequest(PatFreeAId, DeptNoiId, BedG02AvailableId, 1, "Lý do", "Chẩn đoán", SourceAppointmentId: 103));
        var reused = await service.AdmitPatientAsync(
            NurseLanAccountId,
            new CreateAdmissionRequest(PatFreeBId, DeptNoiId, BedG02AvailableId, 1, "Lý do", "Chẩn đoán", SourceAppointmentId: 105));

        Assert.Equal("INVALID_SOURCE_APPOINTMENT_STATUS", cancelled.Error.Code);
        Assert.Equal("SOURCE_APPOINTMENT_ALREADY_USED", reused.Error.Code);
    }

    [Fact]
    public async Task AdmitPatient_WithOrderTargetingOtherDept_Rejected()
    {
        var (_, service, _) = CreateFixture();

        var res = await service.AdmitPatientAsync(
            NurseLanAccountId,
            new CreateAdmissionRequest(PatFreeAId, DeptNoiId, BedG02AvailableId, 1, "Lý do", "Chẩn đoán", SourceAppointmentId: 101));

        Assert.False(res.IsSuccess);
        Assert.Equal("FORBIDDEN", res.Error.Code);
    }

    [Fact]
    public async Task AdmitPatient_WithUnorderedForeignDeptAppointment_Rejected()
    {
        var (_, service, _) = CreateFixture();

        var res = await service.AdmitPatientAsync(
            NurseHoaAccountId,
            new CreateAdmissionRequest(PatFreeAId, DeptNgoaiId, BedG12AvailableNgoaiId, 3, "Lý do", "Chẩn đoán", SourceAppointmentId: 100));

        Assert.False(res.IsSuccess);
        Assert.Equal("FORBIDDEN", res.Error.Code);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(60)]
    public async Task AdmitPatient_AfterCancelledOrder_Rejected(int secondsUntilUnrelatedEdit)
    {
        var (h, service, _) = CreateFixture();

        var cancel = await service.CancelOutpatientAdmissionOrderAsync(NurseHoaAccountId, 101, "Đổi ý");
        Assert.True(cancel.IsSuccess);
        var source = h.Appointments.Single(a => a.Id == 101);
        source.UpdatedAt = source.UpdatedAt.AddSeconds(secondsUntilUnrelatedEdit);

        var admit = await service.AdmitPatientAsync(
            NurseLanAccountId,
            new CreateAdmissionRequest(PatFreeAId, DeptNoiId, BedG02AvailableId, 1, "Lý do", "Chẩn đoán", SourceAppointmentId: 101));

        Assert.False(admit.IsSuccess);
        Assert.Equal("ADMISSION_ORDER_CANCELLED", admit.Error.Code);
    }

    // --- Part 1 #3: TransferOutpatientToInpatientAsync order validation ---

    [Fact]
    public async Task Transfer_MissingOrMalformedOrCancelledOrder_Rejected()
    {
        var (_, service, _) = CreateFixture();

        var missingOrder = await service.TransferOutpatientToInpatientAsync(
            NurseLanAccountId,
            new TransferOutpatientRequest(100, DeptNoiId, BedG02AvailableId, 1, "Thử", "Chẩn đoán"));
        var malformedOrder = await service.TransferOutpatientToInpatientAsync(
            NurseLanAccountId,
            new TransferOutpatientRequest(104, DeptNoiId, BedG02AvailableId, 1, "Thử", "Chẩn đoán"));

        Assert.Equal("ADMISSION_ORDER_NOT_FOUND", missingOrder.Error.Code);
        Assert.Equal("INVALID_ADMISSION_ORDER", malformedOrder.Error.Code);

        var cancel = await service.CancelOutpatientAdmissionOrderAsync(BsNamAccountId, 101, "Hủy chỉ định");
        Assert.True(cancel.IsSuccess);

        var afterCancel = await service.TransferOutpatientToInpatientAsync(
            NurseHoaAccountId,
            new TransferOutpatientRequest(101, DeptNgoaiId, BedG12AvailableNgoaiId, 3, "Thử", "Chẩn đoán"));
        Assert.Equal("ADMISSION_ORDER_NOT_FOUND", afterCancel.Error.Code);
    }

    [Fact]
    public async Task Transfer_ValidOrder_SucceedsAndStripsOrderTag()
    {
        var (h, service, _) = CreateFixture();

        var res = await service.TransferOutpatientToInpatientAsync(
            NurseHoaAccountId,
            new TransferOutpatientRequest(101, DeptNgoaiId, BedG12AvailableNgoaiId, 3, "Nhận chuyển khoa"));

        Assert.True(res.IsSuccess);
        var appt = h.Appointments.Single(a => a.Id == 101);
        Assert.DoesNotContain("[ADMIT_ORDER|", appt.Reason);
        Assert.Equal(BedStatus.Occupied, h.InpatientBeds.Single(b => b.Id == BedG12AvailableNgoaiId).Status);
    }

    // --- Part 2: Bed & patient guards ---

    [Fact]
    public async Task AdmitPatient_OccupiedBed_MaintenanceBed_AndAlreadyAdmitted_Rejected()
    {
        var (_, service, _) = CreateFixture();

        var occupied = await service.AdmitPatientAsync(
            NurseLanAccountId,
            new CreateAdmissionRequest(PatFreeAId, DeptNoiId, BedG01OccupiedId, 1, "Lý do", "Chẩn đoán"));
        var maintenance = await service.AdmitPatientAsync(
            NurseLanAccountId,
            new CreateAdmissionRequest(PatFreeAId, DeptNoiId, BedG10MaintenanceId, 1, "Lý do", "Chẩn đoán"));
        var dupPatient = await service.AdmitPatientAsync(
            NurseLanAccountId,
            new CreateAdmissionRequest(PatAdmittedId, DeptNoiId, BedG02AvailableId, 1, "Lý do", "Chẩn đoán"));

        Assert.Equal("BED_UNAVAILABLE", occupied.Error.Code);
        Assert.Equal("BED_MAINTENANCE", maintenance.Error.Code);
        Assert.Equal("ALREADY_ADMITTED", dupPatient.Error.Code);
    }

    // --- Part 2: PostgreSQL constraint exception mapping (no raw SQL leakage) ---

    [Theory]
    [InlineData("23505", "uq_inpatient_admissions_active_bed", "BED_UNAVAILABLE")]
    [InlineData("23505", "uq_inpatient_admissions_active_patient", "ALREADY_ADMITTED")]
    [InlineData("23505", "uq_inpatient_admissions_source_appointment", "SOURCE_APPOINTMENT_ALREADY_USED")]
    [InlineData("23505", "uq_inpatient_admissions_code", "ADMISSION_CODE_CONFLICT")]
    [InlineData("23505", "uq_inpatient_beds_dept_code", "DUPLICATE_BED")]
    [InlineData("23514", "ck_inpatient_beds_daily_rate_non_negative", "INVALID_RATE")]
    [InlineData("40P01", null, "CONCURRENCY_CONFLICT")]
    [InlineData("40001", null, "CONCURRENCY_CONFLICT")]
    public void TryMapInpatientDbException_MapsPostgresConstraintsCleanly(string sqlState, string? constraintName, string expectedCode)
    {
        var pgEx = new PostgresException("DETAIL: raw SQL leak test SELECT * FROM secrets", "ERROR", "ERROR", sqlState, constraintName: constraintName);
        var wrapped = new DbUpdateException("Save failed", pgEx);

        var mapped = InpatientService.TryMapInpatientDbException(wrapped, out var error);

        Assert.True(mapped);
        Assert.Equal(expectedCode, error.Code);
        Assert.DoesNotContain("SELECT", error.Message);
        Assert.DoesNotContain("secrets", error.Message);
    }

    // --- ADM-11: Catalog price validation (negative rejected, zero and positive allowed) ---

    [Fact]
    public async Task CatalogService_UpsertService_RejectsNegative_AcceptsZeroAndPositive()
    {
        var (_, _, catalog) = CreateFixture();

        await Assert.ThrowsAsync<AdminOperationException>(() =>
            catalog.UpsertServiceAsync(new UpsertServiceRequest { ServiceTypeId = 1, Name = "DV Âm", Price = -1m }));

        var zeroId = await catalog.UpsertServiceAsync(new UpsertServiceRequest { ServiceTypeId = 1, Name = "DV Miễn Phí", Price = 0m });
        var posId = await catalog.UpsertServiceAsync(new UpsertServiceRequest { ServiceTypeId = 1, Name = "DV Dương", Price = 150_000m });

        Assert.True(zeroId > 0);
        Assert.True(posId > 0);

        await Assert.ThrowsAsync<AdminOperationException>(() =>
            catalog.UpsertServiceAsync(new UpsertServiceRequest { Id = posId, ServiceTypeId = 1, Name = "DV Dương", Price = -5000m }));
    }

    [Fact]
    public async Task CatalogService_UpsertMedication_RejectsNegative_AcceptsZeroAndPositive()
    {
        var (_, _, catalog) = CreateFixture();

        await Assert.ThrowsAsync<AdminOperationException>(() =>
            catalog.UpsertMedicationAsync(new UpsertMedicationRequest { Name = "Thuốc Âm", Unit = "Viên", Price = -100m }));

        var zeroId = await catalog.UpsertMedicationAsync(new UpsertMedicationRequest { Name = "Thuốc 0đ", Unit = "Viên", Price = 0m });
        var posId = await catalog.UpsertMedicationAsync(new UpsertMedicationRequest { Name = "Thuốc Dương", Unit = "Viên", Price = 5000m });

        Assert.True(zeroId > 0);
        Assert.True(posId > 0);

        await Assert.ThrowsAsync<AdminOperationException>(() =>
            catalog.UpsertMedicationAsync(new UpsertMedicationRequest { Id = posId, Name = "Thuốc Dương", Unit = "Viên", Price = -1m }));
    }
}
