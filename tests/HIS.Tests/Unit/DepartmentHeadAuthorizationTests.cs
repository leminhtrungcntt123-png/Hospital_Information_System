using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.Domain;
using HIS.Tests.Helpers;
using Xunit;

namespace HIS.Tests.Unit;

/// <summary>
/// Regression tests for Session 1B: Department head supervision scoping,
/// blocking paraclinical (CLS) access to full clinical medical records,
/// grouping inpatient progress notes per admission without losing history,
/// and enforcing caller-verified department boundaries on scheduling commands (SCH-17, UI-030).
/// </summary>
public sealed class DepartmentHeadAuthorizationTests
{
    private static readonly DateTime Now = new(2026, 12, 27, 10, 0, 0);

    private const int AdminAccountId = 1;
    private const int HeadNoiAccountId = 2;
    private const int HeadNgoaiAccountId = 3;
    private const int HeadClsAccountId = 4;
    private const int BsNamAccountId = 5;
    private const int BsHuyAccountId = 6;
    private const int BsMaiAccountId = 8;

    private const int DeptNoiId = 1;
    private const int DeptNgoaiId = 2;
    private const int DeptClsId = 3;

    private static (MockAppDbContextHarness Harness, DepartmentHeadService Service) CreateFixture()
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
            new Account { Id = BsHuyAccountId, Username = "bs_huy", RoleId = (int)RoleId.Doctor, IsActive = true },
            new Account { Id = BsMaiAccountId, Username = "bs_mai", RoleId = (int)RoleId.Doctor, IsActive = true }
        ]);

        h.DepartmentHeads.AddRange([
            new DepartmentHead { Id = 1, AccountId = HeadNoiAccountId, DepartmentId = DeptNoiId, FullName = "UAT Trưởng Nội", Department = deptNoi },
            new DepartmentHead { Id = 2, AccountId = HeadNgoaiAccountId, DepartmentId = DeptNgoaiId, FullName = "UAT Trưởng Ngoại", Department = deptNgoai },
            new DepartmentHead { Id = 3, AccountId = HeadClsAccountId, DepartmentId = DeptClsId, FullName = "UAT Trưởng CLS", Department = deptCls }
        ]);

        var docNam = new Doctor { Id = 1, AccountId = BsNamAccountId, DepartmentId = DeptNoiId, FullName = "UAT Nam", Department = deptNoi };
        var docHuy = new Doctor { Id = 2, AccountId = BsHuyAccountId, DepartmentId = DeptNoiId, FullName = "UAT Huy", Department = deptNoi };
        var docMai = new Doctor { Id = 4, AccountId = BsMaiAccountId, DepartmentId = DeptNgoaiId, FullName = "UAT Mai", Department = deptNgoai };
        h.Doctors.AddRange([docNam, docHuy, docMai]);

        var roomP101 = new ClinicRoom { Id = 1, DepartmentId = DeptNoiId, RoomNumber = "P101", RoomName = "Phòng Nội 1", IsActive = true };
        var roomP202 = new ClinicRoom { Id = 4, DepartmentId = DeptNgoaiId, RoomNumber = "P202", RoomName = "Phòng Ngoại 2", IsActive = true };
        h.ClinicRooms.AddRange([roomP101, roomP202]);

        var p1 = new Patient { Id = 1, FullName = "TEST_BN01", DateOfBirth = new DateOnly(2000, 1, 1), Gender = Gender.Female, PhoneNumber = "0900000001" };
        var p12 = new Patient { Id = 12, FullName = "TEST_BN12", DateOfBirth = new DateOnly(1995, 5, 5), Gender = Gender.Male, PhoneNumber = "0900000012" };
        h.Patients.AddRange([p1, p12]);

        var apptNoi = new Appointment
        {
            Id = 1,
            AppointmentCode = "UAT-OP-1",
            PatientId = p1.Id,
            Patient = p1,
            DepartmentId = DeptNoiId,
            Department = deptNoi,
            DoctorId = docHuy.Id,
            Doctor = docHuy,
            StatusId = (int)AppointmentStatusId.Completed,
            CreatedAt = Now.AddHours(-2)
        };
        var apptNgoai = new Appointment
        {
            Id = 2,
            AppointmentCode = "UAT-OP-2",
            PatientId = p12.Id,
            Patient = p12,
            DepartmentId = DeptNgoaiId,
            Department = deptNgoai,
            DoctorId = docMai.Id,
            Doctor = docMai,
            StatusId = (int)AppointmentStatusId.Completed,
            CreatedAt = Now.AddHours(-1)
        };
        p1.Appointments.Add(apptNoi);
        p12.Appointments.Add(apptNgoai);
        h.Appointments.AddRange([apptNoi, apptNgoai]);

        var mrNoi = new MedicalRecord
        {
            Id = 10,
            AppointmentId = apptNoi.Id,
            Appointment = apptNoi,
            DoctorId = docHuy.Id,
            Doctor = docHuy,
            PrimaryDiagnosisCode = "J06.9",
            PrimaryDiagnosisDesc = "Viêm đường hô hấp trên",
            Conclusion = "Uống thuốc theo đơn",
            CreatedAt = Now.AddHours(-2)
        };
        mrNoi.LabOrders.Add(new LabOrder { Id = 1, MedicalRecordId = mrNoi.Id, ServiceId = 2, Status = LabOrderStatus.Completed });
        apptNoi.MedicalRecord = mrNoi;

        var mrNgoai = new MedicalRecord
        {
            Id = 11,
            AppointmentId = apptNgoai.Id,
            Appointment = apptNgoai,
            DoctorId = docMai.Id,
            Doctor = docMai,
            PrimaryDiagnosisCode = "K35.8",
            PrimaryDiagnosisDesc = "Theo dõi ruột thừa",
            Conclusion = "Chờ kết quả CLS",
            CreatedAt = Now.AddHours(-1)
        };
        mrNgoai.LabOrders.Add(new LabOrder { Id = 2, MedicalRecordId = mrNgoai.Id, ServiceId = 2, Status = LabOrderStatus.Pending });
        apptNgoai.MedicalRecord = mrNgoai;
        h.MedicalRecords.AddRange([mrNoi, mrNgoai]);

        var admNt01 = new InpatientAdmission
        {
            Id = 1,
            AdmissionCode = "NT01",
            PatientId = p1.Id,
            Patient = p1,
            DepartmentId = DeptNoiId,
            Department = deptNoi,
            AttendingDoctorId = docNam.Id,
            AttendingDoctor = docNam,
            AdmissionDate = Now.AddDays(-2),
            InitialDiagnosis = "Viêm phổi",
            Status = InpatientAdmissionStatus.Admitted
        };
        h.InpatientAdmissions.Add(admNt01);

        var rec1 = new InpatientRecord
        {
            Id = 101,
            AdmissionId = admNt01.Id,
            Admission = admNt01,
            DoctorId = docNam.Id,
            Doctor = docNam,
            ExamDateTime = Now.AddDays(-2).AddHours(2),
            RecordedAt = Now.AddDays(-2).AddHours(2),
            Symptoms = "Sốt cao ngày 1",
            ClinicalExamination = "Ran ẩm đáy phổi",
            PrimaryDiagnosisCode = "J18.9",
            PrimaryDiagnosisDesc = "Viêm phổi ngày 1",
            ProgressNotes = "Nhập viện truyền dịch",
            TreatmentPlan = "Kháng sinh đường tĩnh mạch"
        };
        var rec2 = new InpatientRecord
        {
            Id = 102,
            AdmissionId = admNt01.Id,
            Admission = admNt01,
            DoctorId = docNam.Id,
            Doctor = docNam,
            ExamDateTime = Now.AddDays(-1).AddHours(2),
            RecordedAt = Now.AddDays(-1).AddHours(2),
            Symptoms = "Giảm sốt ngày 2",
            ClinicalExamination = "Phổi đỡ ran",
            PrimaryDiagnosisCode = "J18.9",
            PrimaryDiagnosisDesc = "Viêm phổi ổn định dần",
            ProgressNotes = "Đáp ứng tốt",
            TreatmentPlan = "Tiếp tục kháng sinh"
        };
        h.InpatientRecords.AddRange([rec1, rec2]);

        var exNoi = new ScheduleException
        {
            Id = 50,
            DoctorId = docHuy.Id,
            Doctor = docHuy,
            Date = DateOnly.FromDateTime(Now.AddDays(5)),
            Shift = ExamShift.Morning,
            Type = ScheduleExceptionType.Leave,
            Status = ScheduleExceptionStatus.Pending,
            Reason = "Nghỉ phép cá nhân"
        };
        h.ScheduleExceptions.Add(exNoi);

        var schedNoi = new DoctorSchedule
        {
            Id = 60,
            DoctorId = docHuy.Id,
            Doctor = docHuy,
            DepartmentId = DeptNoiId,
            RoomId = roomP101.Id,
            WorkDate = DateOnly.FromDateTime(Now.AddDays(2)),
            Shift = ExamShift.Morning,
            StartTime = new TimeOnly(7, 30),
            EndTime = new TimeOnly(11, 30),
            Status = DoctorScheduleStatus.Approved
        };
        h.DoctorSchedules.Add(schedNoi);

        var dutyNoi = new DutyShift
        {
            Id = 70,
            AccountId = BsHuyAccountId,
            DepartmentId = DeptNoiId,
            StartTime = Now.AddDays(2).Date.AddHours(20),
            EndTime = Now.AddDays(3).Date.AddHours(6),
            Status = DutyShiftStatus.Approved
        };
        h.DutyShifts.Add(dutyNoi);

        return (h, new DepartmentHeadService(h.Context, clock));
    }

    [Fact]
    public async Task HeadCls_CannotReadClinicalMedicalRecordsOrPatients_EvenWhenRecordsHaveLabOrders()
    {
        var (h, service) = CreateFixture();

        var ownClsRecords = await service.GetMedicalRecordsAsync(DeptClsId, HeadClsAccountId, "127.0.0.1");
        var spoofedNoiRecords = await service.GetMedicalRecordsAsync(DeptNoiId, HeadClsAccountId, "127.0.0.1");
        var clsPatients = await service.GetPatientsAsync(DeptClsId, HeadClsAccountId);
        var spoofedNoiPatients = await service.GetPatientsAsync(DeptNoiId, HeadClsAccountId);

        Assert.Empty(ownClsRecords);
        Assert.Empty(spoofedNoiRecords);
        Assert.Empty(clsPatients);
        Assert.Empty(spoofedNoiPatients);
        Assert.Contains(h.AccessLogs, l => l.AccountId == HeadClsAccountId && l.Action == "VIEW_RECORD_DENIED" && !l.IsSuccess);
    }

    [Fact]
    public async Task HeadNoi_SeesOwnClinicalRecords_AndGroupsInpatientNotesPerAdmissionWithoutLosingHistory()
    {
        var (h, service) = CreateFixture();

        var records = await service.GetMedicalRecordsAsync(DeptNoiId, HeadNoiAccountId, "127.0.0.1");

        // 1 outpatient record (UAT-OP-1) + 1 grouped inpatient admission (NT01, representing 2 inpatient records)
        Assert.Equal(2, records.Count);
        Assert.DoesNotContain(records, r => r.AppointmentCode == "UAT-OP-2");

        var nt01 = Assert.Single(records, r => r.AppointmentCode == "NT01");
        Assert.Equal("Nội trú", nt01.RecordType);
        Assert.Contains("2 tờ điều trị", nt01.Conclusion);
        Assert.Contains("#101", nt01.ClinicalExamination);
        Assert.Contains("#102", nt01.ClinicalExamination);
        Assert.Contains("Sốt cao ngày 1", nt01.Symptoms);
        Assert.Contains("Giảm sốt ngày 2", nt01.Symptoms);

        Assert.Contains(h.AccessLogs, l => l.AccountId == HeadNoiAccountId && l.Action == "VIEW_RECORD" && l.IsSuccess);
    }

    [Fact]
    public async Task HeadNgoai_CannotReadNoiRecords_WhenPassingDeptNoiId()
    {
        var (h, service) = CreateFixture();

        var records = await service.GetMedicalRecordsAsync(DeptNoiId, HeadNgoaiAccountId, "127.0.0.1");

        Assert.Empty(records);
        Assert.Contains(h.AccessLogs, l => l.AccountId == HeadNgoaiAccountId && l.Action == "VIEW_RECORD_DENIED" && !l.IsSuccess);
    }

    [Fact]
    public async Task Sch17_HeadNgoai_CannotManageNoiExceptionsSchedulesOrDutyShifts_EvenWhenSpoofingDepartmentId()
    {
        var (_, service) = CreateFixture();

        var approveEx = await service.ApproveExceptionAsync(new ApproveExceptionRequest(50, HeadNgoaiAccountId, DeptNoiId));
        var rejectEx = await service.RejectExceptionAsync(new RejectExceptionRequest(50, HeadNgoaiAccountId, "Test", DeptNoiId));
        var upsertSched = await service.UpsertDoctorScheduleAsync(new UpsertDoctorScheduleRequest(
            null, null, 2, DeptNoiId, 1, DateOnly.FromDateTime(Now.AddDays(3)), ExamShift.Afternoon,
            new TimeOnly(13, 0), new TimeOnly(16, 30), 15, DoctorScheduleStatus.Approved, null, HeadNgoaiAccountId));
        var deleteSched = await service.DeleteDoctorScheduleAsync(60, DeptNoiId, HeadNgoaiAccountId);
        var assignDuty = await service.AssignDutyShiftAsync(new AssignDutyShiftRequest(
            BsHuyAccountId, DeptNoiId, Now.AddDays(4).Date.AddHours(20), Now.AddDays(5).Date.AddHours(6), "Test", HeadNgoaiAccountId));
        var deleteDuty = await service.DeleteDutyShiftAsync(70, DeptNoiId, HeadNgoaiAccountId);
        var createPeriod = await service.CreateSchedulingPeriodAsync(new CreateSchedulingPeriodRequest(
            DeptNoiId, "Kỳ giả mạo", DateOnly.FromDateTime(Now.AddDays(1)), DateOnly.FromDateTime(Now.AddDays(6)),
            Now, Now.AddDays(1), HeadNgoaiAccountId));

        Assert.Equal("FORBIDDEN", approveEx.Error.Code);
        Assert.Equal("FORBIDDEN", rejectEx.Error.Code);
        Assert.Equal("FORBIDDEN", upsertSched.Error.Code);
        Assert.Equal("FORBIDDEN", deleteSched.Error.Code);
        Assert.Equal("FORBIDDEN", assignDuty.Error.Code);
        Assert.Equal("FORBIDDEN", deleteDuty.Error.Code);
        Assert.Equal("FORBIDDEN", createPeriod.Error.Code);
    }

    [Fact]
    public async Task Sch17_RegularDoctor_CannotManageDepartmentSchedules_WhileOwnDepartmentHeadAndAdminCan()
    {
        var (_, service) = CreateFixture();

        var doctorAttempt = await service.UpsertDoctorScheduleAsync(new UpsertDoctorScheduleRequest(
            null, null, 2, DeptNoiId, 1, DateOnly.FromDateTime(Now.AddDays(3)), ExamShift.Afternoon,
            new TimeOnly(13, 0), new TimeOnly(16, 30), 15, DoctorScheduleStatus.Approved, null, BsNamAccountId));
        Assert.Equal("FORBIDDEN", doctorAttempt.Error.Code);

        var headNoiValid = await service.UpsertDoctorScheduleAsync(new UpsertDoctorScheduleRequest(
            null, null, 2, DeptNoiId, 1, DateOnly.FromDateTime(Now.AddDays(3)), ExamShift.Afternoon,
            new TimeOnly(13, 0), new TimeOnly(16, 30), 15, DoctorScheduleStatus.Approved, null, HeadNoiAccountId));
        Assert.True(headNoiValid.IsSuccess);

        var adminDutyDelete = await service.DeleteDutyShiftAsync(70, DeptNoiId, AdminAccountId);
        Assert.True(adminDutyDelete.IsSuccess);
    }
}
