using HIS.BLL.Common;
using HIS.BLL.Services;
using HIS.Domain;
using HIS.Tests.Helpers;
using Moq;
using Xunit;

namespace HIS.Tests.Unit;

public class StaffAndSession1DTests
{
    private static (MockAppDbContextHarness Harness, StaffService Service, FakeTimeProvider Clock) CreateHarness()
    {
        var clock = new FakeTimeProvider(new DateTime(2026, 12, 27, 13, 30, 0));
        var harness = new MockAppDbContextHarness(clock);

        var roleAdmin = new Role { Id = 1, Code = "ADMIN", Name = "Quản trị viên" };
        var roleDoctor = new Role { Id = 2, Code = "DOCTOR", Name = "Bác sĩ" };
        var roleNurse = new Role { Id = 3, Code = "NURSE", Name = "Điều dưỡng" };
        var roleHead = new Role { Id = 4, Code = "DEPARTMENT_HEAD", Name = "Trưởng khoa" };
        var roleCashier = new Role { Id = 5, Code = "CASHIER", Name = "Thu ngân" };
        harness.Roles.AddRange([roleAdmin, roleDoctor, roleNurse, roleHead, roleCashier]);

        var deptNoi = new Department { Id = 1, Name = "UAT Nội tổng quát", DepartmentType = DepartmentType.Clinical };
        var deptNgoai = new Department { Id = 2, Name = "UAT Ngoại tổng quát", DepartmentType = DepartmentType.Clinical };
        var deptCls = new Department { Id = 3, Name = "UAT Cận lâm sàng", DepartmentType = DepartmentType.Paraclinical };
        harness.Departments.AddRange([deptNoi, deptNgoai, deptCls]);

        harness.Accounts.Add(new Account
        {
            Id = 1,
            Username = "admin",
            PasswordHash = "hash",
            RoleId = 1,
            Role = roleAdmin,
            IsActive = true
        });

        var headNoiAcc = new Account
        {
            Id = 2,
            Username = "head_noi",
            PasswordHash = "hash",
            RoleId = 4,
            Role = roleHead,
            IsActive = true
        };
        var headNoi = new DepartmentHead { Id = 1, AccountId = 2, Account = headNoiAcc, DepartmentId = 1, Department = deptNoi, FullName = "Trưởng khoa Nội" };
        headNoiAcc.DepartmentHead = headNoi;
        harness.Accounts.Add(headNoiAcc);
        harness.DepartmentHeads.Add(headNoi);

        var service = new StaffService(harness.Context, Mock.Of<IDoctorService>(), clock);
        return (harness, service, clock);
    }

    [Fact]
    public async Task CreateStaff_DoctorInNonFirstDepartment_UsesSelectedDepartmentAndSpecialty()
    {
        var (harness, service, _) = CreateHarness();

        var created = await service.CreateStaffAsync(
            "bs_cls_test",
            "Pass1234!",
            "BS Cận Lâm Sàng",
            roleId: 2,
            isActive: true,
            departmentId: 3,
            specialty: "Chẩn đoán hình ảnh",
            licenseNumber: "CCHN-999",
            actorId: 1);

        Assert.Equal(3, created.DepartmentId);
        Assert.Equal("UAT Cận lâm sàng", created.DepartmentName);
        Assert.Equal("Chẩn đoán hình ảnh", created.Specialty);
        Assert.Equal("CCHN-999", created.LicenseNumber);
        Assert.Single(harness.Doctors, d => d.DepartmentId == 3 && d.Specialty == "Chẩn đoán hình ảnh");
    }

    [Theory]
    [InlineData(2)] // DOCTOR
    [InlineData(3)] // NURSE
    [InlineData(4)] // DEPARTMENT_HEAD
    public async Task CreateStaff_ClinicalRolesWithoutDepartment_Throws(int roleId)
    {
        var (_, service, _) = CreateHarness();

        await Assert.ThrowsAsync<AdminOperationException>(() =>
            service.CreateStaffAsync("staff_nodept", "Pass1234!", "NV Thiếu Khoa", roleId, true, departmentId: null, actorId: 1));
    }

    [Fact]
    public async Task CreateStaff_DuplicateDepartmentHead_Throws()
    {
        var (_, service, _) = CreateHarness();

        await Assert.ThrowsAsync<AdminOperationException>(() =>
            service.CreateStaffAsync("head_noi_2", "Pass1234!", "Trưởng khoa Nội 2", roleId: 4, isActive: true, departmentId: 1, actorId: 1));
    }

    [Fact]
    public async Task UpdateStaff_ChangeRoleFromNurseToDoctor_PreservesNurseHistoryAndLinksDoctorInNewDept()
    {
        var (harness, service, _) = CreateHarness();

        var nurse = await service.CreateStaffAsync("nv_switch", "Pass1234!", "NV Đổi Vai Trò", roleId: 3, isActive: true, departmentId: 1, actorId: 1);
        Assert.Single(harness.Nurses);

        var updated = await service.UpdateStaffAsync(
            nurse.Id,
            password: null,
            fullName: "BS Đổi Vai Trò",
            roleId: 2,
            isActive: true,
            departmentId: 2,
            specialty: "Ngoại khoa",
            actorId: 1);

        Assert.Equal("DOCTOR", updated.RoleCode);
        Assert.Equal(2, updated.DepartmentId);
        Assert.Single(harness.Nurses); // lịch sử điều dưỡng cũ vẫn được giữ nguyên
        Assert.Single(harness.Doctors, d => d.AccountId == nurse.Id && d.DepartmentId == 2 && d.Specialty == "Ngoại khoa");
    }

    [Fact]
    public async Task SessionValidation_DistinguishesDeactivationRoleChangeDeptChangeAndTempLock()
    {
        var (harness, service, clock) = CreateHarness();

        var created = await service.CreateStaffAsync("uat_lock_test", "Pass1234!", "BS Test", roleId: 2, isActive: true, departmentId: 1, actorId: 1);
        var acc = harness.Accounts.Single(a => a.Id == created.Id);

        // 1. Active bình thường
        Assert.True(await service.IsSessionActiveAsync(acc.Id, "DOCTOR"));
        Assert.True(await service.IsDesktopSessionValidAsync(acc.Id, "DOCTOR", 1));

        // 2. Khóa tạm 15 phút: không tự thu hồi phiên cũ, nhưng GetStaffAsync hiển thị rõ LockedUntil
        acc.LockedUntil = clock.GetLocalNow().DateTime.AddMinutes(15);
        acc.FailedLoginCount = 5;
        Assert.True(await service.IsSessionActiveAsync(acc.Id, "DOCTOR"));
        Assert.True(await service.IsDesktopSessionValidAsync(acc.Id, "DOCTOR", 1));
        var staffRow = (await service.GetStaffAsync()).Single(s => s.Id == acc.Id);
        Assert.NotNull(staffRow.LockedUntil);
        Assert.Equal(5, staffRow.FailedLoginCount);

        // 3. Đổi khoa -> Desktop session hết hiệu lực
        Assert.False(await service.IsDesktopSessionValidAsync(acc.Id, "DOCTOR", 2));

        // 4. Đổi vai trò -> cả Web và Desktop hết hiệu lực với role cũ
        Assert.False(await service.IsSessionActiveAsync(acc.Id, "NURSE"));
        Assert.False(await service.IsDesktopSessionValidAsync(acc.Id, "NURSE", 1));

        // 5. Vô hiệu hóa -> cả Web và Desktop hết hiệu lực
        acc.IsActive = false;
        Assert.False(await service.IsSessionActiveAsync(acc.Id, "DOCTOR"));
        Assert.False(await service.IsDesktopSessionValidAsync(acc.Id, "DOCTOR", 1));
    }

    [Fact]
    public async Task DeactivatedAdmin_CannotMutateStaff()
    {
        var (harness, service, _) = CreateHarness();
        harness.Accounts.Single(a => a.Id == 1).IsActive = false;

        await Assert.ThrowsAsync<AdminOperationException>(() =>
            service.CreateStaffAsync("new_cashier", "Pass1234!", "Thu ngân mới", roleId: 5, isActive: true, actorId: 1));
    }
}
