using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.Domain;
using HIS.Tests.Helpers;
using Xunit;

namespace HIS.Tests.Unit;

/// <summary>
/// Regression tests for Session 1A: Inpatient department scoping & role authorization
/// across doctors, department heads (clinical vs paraclinical), nurses, cashiers, and admins.
/// Covers HIS-08, HIS-10, NT-13, NT-19, UI-039..042, UI-057, UI-089, UI-091.
/// </summary>
public sealed class InpatientAuthorizationTests
{
    private static readonly DateTime Now = new(2026, 12, 27, 10, 0, 0);

    private const int AdminAccountId = 1;
    private const int HeadNoiAccountId = 2;
    private const int HeadNgoaiAccountId = 3;
    private const int HeadClsAccountId = 4;
    private const int BsNamAccountId = 5;    // Khoa Nội (Dept 1)
    private const int BsThuAccountId = 7;    // Khoa Ngoại (Dept 2)
    private const int BsClsAccountId = 9;    // Khoa CLS (Dept 3)
    private const int NurseLanAccountId = 10; // Khoa Nội (Dept 1)
    private const int NurseHoaAccountId = 11; // Khoa Ngoại (Dept 2)
    private const int CashierAccountId = 12;
    private const int InactiveNurseAccountId = 15;

    private const int DeptNoiId = 1;
    private const int DeptNgoaiId = 2;
    private const int DeptClsId = 3;

    private const int AdmNt07Id = 7; // Khoa Nội
    private const int AdmNt08Id = 8; // Khoa Ngoại

    private static (MockAppDbContextHarness Harness, InpatientService Service) CreateFixture()
    {
        var clock = new FakeTimeProvider(Now);
        var h = new MockAppDbContextHarness(clock);

        var deptNoi = new Department { Id = DeptNoiId, Name = "UAT Nội tổng quát", DepartmentType = DepartmentType.Clinical };
        var deptNgoai = new Department { Id = DeptNgoaiId, Name = "UAT Ngoại tổng quát", DepartmentType = DepartmentType.Clinical };
        var deptCls = new Department { Id = DeptClsId, Name = "UAT Xét nghiệm", DepartmentType = DepartmentType.Paraclinical };
        h.Departments.AddRange([deptNoi, deptNgoai, deptCls]);

        h.Accounts.AddRange([
            new Account { Id = AdminAccountId, Username = "admin", RoleId = (int)RoleId.Admin, IsActive = true },
            new Account { Id = HeadNoiAccountId, Username = "head_noi", RoleId = (int)RoleId.DepartmentHead, IsActive = true },
            new Account { Id = HeadNgoaiAccountId, Username = "head_ngoai", RoleId = (int)RoleId.DepartmentHead, IsActive = true },
            new Account { Id = HeadClsAccountId, Username = "head_cls", RoleId = (int)RoleId.DepartmentHead, IsActive = true },
            new Account { Id = BsNamAccountId, Username = "bs_nam", RoleId = (int)RoleId.Doctor, IsActive = true },
            new Account { Id = BsThuAccountId, Username = "bs_thu", RoleId = (int)RoleId.Doctor, IsActive = true },
            new Account { Id = BsClsAccountId, Username = "bs_cls", RoleId = (int)RoleId.Doctor, IsActive = true },
            new Account { Id = NurseLanAccountId, Username = "nurse_lan", RoleId = (int)RoleId.Nurse, IsActive = true },
            new Account { Id = NurseHoaAccountId, Username = "nurse_hoa", RoleId = (int)RoleId.Nurse, IsActive = true },
            new Account { Id = CashierAccountId, Username = "ketoan", RoleId = (int)RoleId.Cashier, IsActive = true },
            new Account { Id = InactiveNurseAccountId, Username = "uat_off", RoleId = (int)RoleId.Nurse, IsActive = false }
        ]);

        h.DepartmentHeads.AddRange([
            new DepartmentHead { Id = 1, AccountId = HeadNoiAccountId, DepartmentId = DeptNoiId, FullName = "UAT Trưởng Nội", Department = deptNoi },
            new DepartmentHead { Id = 2, AccountId = HeadNgoaiAccountId, DepartmentId = DeptNgoaiId, FullName = "UAT Trưởng Ngoại", Department = deptNgoai },
            new DepartmentHead { Id = 3, AccountId = HeadClsAccountId, DepartmentId = DeptClsId, FullName = "UAT Trưởng CLS", Department = deptCls }
        ]);

        var docHeadNoi = new Doctor { Id = 101, AccountId = HeadNoiAccountId, DepartmentId = DeptNoiId, FullName = "UAT Trưởng Nội", Department = deptNoi };
        var docHeadNgoai = new Doctor { Id = 102, AccountId = HeadNgoaiAccountId, DepartmentId = DeptNgoaiId, FullName = "UAT Trưởng Ngoại", Department = deptNgoai };
        var docNam = new Doctor { Id = 1, AccountId = BsNamAccountId, DepartmentId = DeptNoiId, FullName = "UAT Nam", Department = deptNoi };
        var docThu = new Doctor { Id = 3, AccountId = BsThuAccountId, DepartmentId = DeptNgoaiId, FullName = "UAT Thu", Department = deptNgoai };
        var docCls = new Doctor { Id = 5, AccountId = BsClsAccountId, DepartmentId = DeptClsId, FullName = "UAT An CLS", Department = deptCls };
        h.Doctors.AddRange([docHeadNoi, docHeadNgoai, docNam, docThu, docCls]);

        var nurseLan = new Nurse { Id = 1, AccountId = NurseLanAccountId, DepartmentId = DeptNoiId, FullName = "UAT Lan", Department = deptNoi };
        var nurseHoa = new Nurse { Id = 2, AccountId = NurseHoaAccountId, DepartmentId = DeptNgoaiId, FullName = "UAT Hoa", Department = deptNgoai };
        var nurseOff = new Nurse { Id = 4, AccountId = InactiveNurseAccountId, DepartmentId = DeptNoiId, FullName = "UAT Ngưng", Department = deptNoi };
        h.Nurses.AddRange([nurseLan, nurseHoa, nurseOff]);

        var p59 = new Patient { Id = 59, FullName = "TEST_BN59 Nội", DateOfBirth = new DateOnly(1992, 1, 1), Gender = Gender.Female, PhoneNumber = "0900000059" };
        var p61 = new Patient { Id = 61, FullName = "TEST_BN61 Ngoại", DateOfBirth = new DateOnly(1990, 2, 2), Gender = Gender.Male, PhoneNumber = "0900000061" };
        var p13 = new Patient { Id = 13, FullName = "TEST_BN13 Chuyển viện", DateOfBirth = new DateOnly(1988, 3, 3), Gender = Gender.Male, PhoneNumber = "0900000013" };
        h.Patients.AddRange([p59, p61, p13]);

        var g01 = new InpatientBed { Id = 1, DepartmentId = DeptNoiId, Department = deptNoi, RoomNumber = "NT101", BedCode = "G01", DailyRate = 300_000m, Status = BedStatus.Occupied, IsActive = true };
        var g02 = new InpatientBed { Id = 2, DepartmentId = DeptNoiId, Department = deptNoi, RoomNumber = "NT101", BedCode = "G02", DailyRate = 300_000m, Status = BedStatus.Available, IsActive = true };
        var g11 = new InpatientBed { Id = 11, DepartmentId = DeptNgoaiId, Department = deptNgoai, RoomNumber = "NT201", BedCode = "G11", DailyRate = 500_000m, Status = BedStatus.Occupied, IsActive = true };
        var g12 = new InpatientBed { Id = 12, DepartmentId = DeptNgoaiId, Department = deptNgoai, RoomNumber = "NT201", BedCode = "G12", DailyRate = 500_000m, Status = BedStatus.Available, IsActive = true };
        h.InpatientBeds.AddRange([g01, g02, g11, g12]);

        var nt07 = new InpatientAdmission
        {
            Id = AdmNt07Id,
            AdmissionCode = "NT07",
            PatientId = p59.Id,
            Patient = p59,
            DepartmentId = DeptNoiId,
            Department = deptNoi,
            BedId = g01.Id,
            Bed = g01,
            AttendingDoctorId = docNam.Id,
            AttendingDoctor = docNam,
            AdmissionDate = Now.AddDays(-1),
            AdmissionReason = "Theo dõi nội trú Nội",
            InitialDiagnosis = "Viêm phổi",
            Status = InpatientAdmissionStatus.Admitted
        };
        g01.Admissions.Add(nt07);

        var nt08 = new InpatientAdmission
        {
            Id = AdmNt08Id,
            AdmissionCode = "NT08",
            PatientId = p61.Id,
            Patient = p61,
            DepartmentId = DeptNgoaiId,
            Department = deptNgoai,
            BedId = g11.Id,
            Bed = g11,
            AttendingDoctorId = docThu.Id,
            AttendingDoctor = docThu,
            AdmissionDate = Now.AddDays(-1),
            AdmissionReason = "Theo dõi nội trú Ngoại",
            InitialDiagnosis = "Viêm ruột thừa",
            Status = InpatientAdmissionStatus.Admitted
        };
        g11.Admissions.Add(nt08);
        h.InpatientAdmissions.AddRange([nt07, nt08]);

        var apptTransfer = new Appointment
        {
            Id = 13,
            AppointmentCode = "UAT-OP-13",
            PatientId = p13.Id,
            Patient = p13,
            DepartmentId = DeptNoiId,
            Department = deptNoi,
            DoctorId = docNam.Id,
            Doctor = docNam,
            StatusId = (int)AppointmentStatusId.Completed,
            Reason = "Khám Nội",
            MedicalRecord = new MedicalRecord
            {
                Id = 13,
                AppointmentId = 13,
                DoctorId = docNam.Id,
                Doctor = docNam,
                PrimaryDiagnosisDesc = "Đau bụng cấp cần ngoại khoa"
            },
            UpdatedAt = Now.AddMinutes(-10)
        };
        h.Appointments.Add(apptTransfer);

        return (h, new InpatientService(h.Context, clock));
    }

    [Theory]
    [InlineData(BsNamAccountId, DeptNoiId, "NT07")]
    [InlineData(HeadNoiAccountId, DeptNoiId, "NT07")]
    [InlineData(NurseLanAccountId, DeptNoiId, "NT07")]
    [InlineData(BsThuAccountId, DeptNgoaiId, "NT08")]
    [InlineData(HeadNgoaiAccountId, DeptNgoaiId, "NT08")]
    [InlineData(NurseHoaAccountId, DeptNgoaiId, "NT08")]
    public async Task GetAdmissions_ClinicalStaff_SeesOnlyOwnDepartmentEvenWhenPassingNullFilter(
        int actorId, int expectedDeptId, string expectedCode)
    {
        var (_, service) = CreateFixture();

        var list = await service.GetAdmissionsAsync(actorId, departmentId: null);

        Assert.Single(list);
        Assert.Equal(expectedDeptId, list[0].DepartmentId);
        Assert.Equal(expectedCode, list[0].AdmissionCode);
    }

    [Theory]
    [InlineData(BsNamAccountId, DeptNgoaiId)]
    [InlineData(HeadNoiAccountId, DeptNgoaiId)]
    [InlineData(NurseLanAccountId, DeptNgoaiId)]
    [InlineData(BsThuAccountId, DeptNoiId)]
    [InlineData(HeadNgoaiAccountId, DeptNoiId)]
    [InlineData(NurseHoaAccountId, DeptNoiId)]
    public async Task GetAdmissions_AndBeds_PassingForeignDepartmentId_ReturnsEmptyAndZeroCounts(
        int actorId, int foreignDeptId)
    {
        var (_, service) = CreateFixture();

        var admissions = await service.GetAdmissionsAsync(actorId, departmentId: foreignDeptId);
        var beds = await service.GetBedsAsync(actorId, departmentId: foreignDeptId);
        var summary = await service.GetBedOccupancySummaryAsync(actorId, departmentId: foreignDeptId);

        Assert.Empty(admissions);
        Assert.Empty(beds);
        Assert.Equal(0, summary.TotalActiveBeds);
        Assert.Equal(0, summary.ActiveInpatientsCount);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(HeadClsAccountId)]
    [InlineData(BsClsAccountId)]
    [InlineData(CashierAccountId)]
    [InlineData(InactiveNurseAccountId)]
    public async Task GetAdmissions_AndBeds_MissingIdentityOrClsOrCashierOrInactive_ReturnsEmpty(int actorId)
    {
        var (_, service) = CreateFixture();

        Assert.Empty(await service.GetAdmissionsAsync(actorId));
        Assert.Empty(await service.GetBedsAsync(actorId));
        Assert.Equal(0, (await service.GetBedOccupancySummaryAsync(actorId)).TotalActiveBeds);
    }

    [Fact]
    public async Task GetBeds_AdminSeesAllDepartments_ClinicalStaffSeesOnlyOwnDepartment()
    {
        var (_, service) = CreateFixture();

        var adminBeds = await service.GetBedsAsync(AdminAccountId);
        var noiBeds = await service.GetBedsAsync(HeadNoiAccountId);
        var ngoaiBeds = await service.GetBedsAsync(NurseHoaAccountId);

        Assert.Equal(4, adminBeds.Count);
        Assert.All(noiBeds, b => Assert.Equal(DeptNoiId, b.DepartmentId));
        Assert.Equal(2, noiBeds.Count);
        Assert.All(ngoaiBeds, b => Assert.Equal(DeptNgoaiId, b.DepartmentId));
        Assert.Equal(2, ngoaiBeds.Count);
    }

    [Fact]
    public async Task GetAdmissionDetail_DirectForeignAdmissionId_DeniedWithoutLeakingDetail_AndLogsFailure()
    {
        var (h, service) = CreateFixture();

        var res = await service.GetAdmissionDetailAsync(BsNamAccountId, AdmNt08Id, "127.0.0.1");

        Assert.False(res.IsSuccess);
        Assert.Equal("FORBIDDEN", res.Error.Code);
        Assert.Null(res.Value);
        Assert.DoesNotContain("TEST_BN61", res.Error.Message);
        Assert.Contains(h.AccessLogs, l => l.AccountId == BsNamAccountId && l.Action == "VIEW_INPATIENT_RECORD_DENIED" && !l.IsSuccess);
    }

    [Fact]
    public async Task GetAdmissionDetail_SameDepartment_SucceedsAndWritesAccessLog()
    {
        var (h, service) = CreateFixture();

        var res = await service.GetAdmissionDetailAsync(BsNamAccountId, AdmNt07Id, "127.0.0.1");

        Assert.True(res.IsSuccess);
        Assert.Equal("NT07", res.Value!.AdmissionCode);
        Assert.Contains(h.AccessLogs, l => l.AccountId == BsNamAccountId && l.Action == "VIEW_INPATIENT_RECORD" && l.IsSuccess && l.EntityId == AdmNt07Id);
    }

    [Fact]
    public async Task HeadNgoai_CannotDischargeOrWriteRecordForNoiAdmission_NT07()
    {
        var (h, service) = CreateFixture();

        var discharge = await service.DischargePatientAsync(
            HeadNgoaiAccountId,
            new DischargeInpatientRequest(AdmNt07Id, "Ổn định", "Cho ra viện"));
        var saveRec = await service.SaveInpatientRecordAsync(
            HeadNgoaiAccountId,
            new SaveInpatientRecordRequest(AdmNt07Id, 1, Now, "Ho", null, "J18.9", "Viêm phổi", "Tiến triển tốt", "Thuốc"));
        var charge = await service.RecordInpatientChargeAsync(
            HeadNgoaiAccountId,
            new RecordInpatientChargeRequest(AdmNt07Id, InvoiceCategory.Medication, "Paracetamol", 2, 5000m));

        Assert.False(discharge.IsSuccess);
        Assert.Equal("FORBIDDEN", discharge.Error.Code);
        Assert.False(saveRec.IsSuccess);
        Assert.Equal("FORBIDDEN", saveRec.Error.Code);
        Assert.False(charge.IsSuccess);
        Assert.Equal("FORBIDDEN", charge.Error.Code);
        Assert.Equal(InpatientAdmissionStatus.Admitted, h.InpatientAdmissions.Single(a => a.Id == AdmNt07Id).Status);
        Assert.Equal(BedStatus.Occupied, h.InpatientBeds.Single(b => b.Id == 1).Status);
    }

    [Fact]
    public async Task Nurse_CannotWriteRecord_Charge_OrDischarge_EvenInOwnDepartment_ButCanRecordVitalsInOwnDeptOnly()
    {
        var (h, service) = CreateFixture();

        // Denied clinical doctor actions for Nurse
        var saveRec = await service.SaveInpatientRecordAsync(
            NurseLanAccountId,
            new SaveInpatientRecordRequest(AdmNt07Id, 1, Now, "Ho", null, "J18.9", "Viêm phổi", "Tốt", "Thuốc"));
        var charge = await service.RecordInpatientChargeAsync(
            NurseLanAccountId,
            new RecordInpatientChargeRequest(AdmNt07Id, InvoiceCategory.Medication, "Paracetamol", 1, 5000m));
        var discharge = await service.DischargePatientAsync(
            NurseLanAccountId,
            new DischargeInpatientRequest(AdmNt07Id, "Ổn định", "Xuất viện"));

        Assert.Equal("FORBIDDEN", saveRec.Error.Code);
        Assert.Equal("FORBIDDEN", charge.Error.Code);
        Assert.Equal("FORBIDDEN", discharge.Error.Code);

        // Denied vitals in foreign department (NT08)
        var foreignVital = await service.RecordInpatientVitalSignAsync(
            NurseLanAccountId,
            new RecordInpatientVitalSignRequest(AdmNt08Id, 2, 80, 120, 80, 36.8m, 18, 98, 60m, "Test"));
        Assert.Equal("FORBIDDEN", foreignVital.Error.Code);

        // Allowed vitals in own department (NT07), forcing NurseId to actor's own NurseId (1), ignoring spoofed NurseId (2)
        var ownVital = await service.RecordInpatientVitalSignAsync(
            NurseLanAccountId,
            new RecordInpatientVitalSignRequest(AdmNt07Id, 2, 78, 120, 75, 36.7m, 18, 99, 55m, "Ổn định"));

        Assert.True(ownVital.IsSuccess);
        var saved = Assert.Single(h.InpatientVitalSigns);
        Assert.Equal(1, saved.RecordedByNurseId); // Must be UAT Lan (1), not spoofed 2
    }

    [Fact]
    public async Task Doctor_CannotRecordVitals_AndOwnRecordForcesActorDoctorId()
    {
        var (h, service) = CreateFixture();

        var vitalByDoc = await service.RecordInpatientVitalSignAsync(
            BsNamAccountId,
            new RecordInpatientVitalSignRequest(AdmNt07Id, 1, 78, 120, 78, 36.8m, 18, 98, 60m, "BS đo"));
        Assert.Equal("FORBIDDEN", vitalByDoc.Error.Code);

        // Doctor in own dept writes record — even if request passes spoofed DoctorId=3 (UAT Thu), BLL locks to actor's DoctorId=1
        var rec = await service.SaveInpatientRecordAsync(
            BsNamAccountId,
            new SaveInpatientRecordRequest(AdmNt07Id, 3, Now, "Giảm ho", "Phổi trong", "J18.9", "Viêm phổi", "Ổn", "Tiếp tục thuốc"));

        Assert.True(rec.IsSuccess);
        var saved = Assert.Single(h.InpatientRecords);
        Assert.Equal(1, saved.DoctorId);
    }

    [Fact]
    public async Task CrossDepartmentTransferFlow_DoctorNoiOrdersToNgoai_OnlyNurseNgoaiSeesAndAdmits()
    {
        var (_, service) = CreateFixture();

        // BS Nam (Nội) chỉ định nhập viện chuyển sang Khoa Ngoại (Dept 2)
        var orderRes = await service.CreateOutpatientAdmissionOrderAsync(
            BsNamAccountId,
            new CreateOutpatientAdmissionOrderRequest(13, DeptNgoaiId, "Viêm ruột thừa nghi ngờ", "Chuyển Ngoại mổ"));
        Assert.True(orderRes.IsSuccess);

        // Điều dưỡng Nội (nurse_lan) không thấy phiếu đích là Khoa Ngoại
        var noiPending = await service.GetPendingOutpatientAdmissionOrdersAsync(NurseLanAccountId);
        Assert.Empty(noiPending);

        // Điều dưỡng Ngoại (nurse_hoa) thấy đúng phiếu chuyển sang Ngoại
        var ngoaiPending = await service.GetPendingOutpatientAdmissionOrdersAsync(NurseHoaAccountId);
        Assert.Single(ngoaiPending);
        Assert.Equal(13, ngoaiPending[0].AppointmentId);

        // Điều dưỡng Nội cố tiếp nhận phiếu chuyển sang Ngoại -> bị chặn
        var illegalTransfer = await service.TransferOutpatientToInpatientAsync(
            NurseLanAccountId,
            new TransferOutpatientRequest(13, DeptNoiId, 2, 1, "Thử nhận sai khoa"));
        Assert.False(illegalTransfer.IsSuccess);
        Assert.Equal("FORBIDDEN", illegalTransfer.Error.Code);

        // Điều dưỡng Ngoại tiếp nhận vào giường G12 (Khoa Ngoại) với BS Thu (Khoa Ngoại) -> thành công
        var validTransfer = await service.TransferOutpatientToInpatientAsync(
            NurseHoaAccountId,
            new TransferOutpatientRequest(13, DeptNgoaiId, 12, 3, "Tiếp nhận chuyển từ Nội"));
        Assert.True(validTransfer.IsSuccess);
    }

    [Fact]
    public async Task BillingAndBedAdminEndpoints_EnforceRoleBoundaries()
    {
        var (_, service) = CreateFixture();

        // Nurse / Doctor cannot read inpatient cashier deposit/settlement lists or manage beds
        Assert.Empty(await service.GetInpatientDepositListAsync(NurseLanAccountId));
        Assert.Empty(await service.GetDischargeSettlementsAsync(BsNamAccountId));
        Assert.Equal("FORBIDDEN", (await service.CreateBedAsync(NurseLanAccountId, DeptNoiId, "NT109", "G99", 200_000m)).Error.Code);
        Assert.Equal("FORBIDDEN", (await service.UpdateBedAsync(HeadNoiAccountId, new UpdateBedRequest(2, "NT101", 320_000m, BedStatus.Available))).Error.Code);

        // Cashier can read inpatient billing lists
        var cashierDeposits = await service.GetInpatientDepositListAsync(CashierAccountId);
        Assert.Equal(2, cashierDeposits.Count);

        // Admin can create bed
        var adminBed = await service.CreateBedAsync(AdminAccountId, DeptNoiId, "NT109", "G99", 250_000m);
        Assert.True(adminBed.IsSuccess);
    }
}
