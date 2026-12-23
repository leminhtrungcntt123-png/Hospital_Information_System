using System.Security.Claims;
using HIS.BLL.Security;
using HIS.BLL.Services;
using HIS.Web.Controllers;
using HIS.Web.Workers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace HIS.Tests.Unit;

public class RolePermissionsTests
{
    [Theory]
    [InlineData("ADMIN", true)]
    [InlineData("DEPARTMENT_HEAD", true)]
    [InlineData("DOCTOR", true)]
    [InlineData("NURSE", true)]
    [InlineData("CASHIER", true)]
    [InlineData("PATIENT", false)]
    [InlineData("UNKNOWN", false)]
    [InlineData(null, false)]
    public void IsStaffRole_AllowsOnlyHospitalStaffRoles(string? role, bool expected)
    {
        Assert.Equal(expected, RolePermissions.IsStaffRole(role));
    }

    [Fact]
    public void PatientRole_HasNoWinFormsPermissions()
    {
        Assert.Empty(RolePermissions.For("PATIENT"));
    }

    [Fact]
    public void NurseAndCashierRoles_AreDistinctAndStrictlyScoped()
    {
        var nursePerms = RolePermissions.For("NURSE", "nurse_lan");
        Assert.Contains(RolePermissions.Reception, nursePerms);
        Assert.Contains(RolePermissions.Nurse, nursePerms);
        Assert.DoesNotContain(RolePermissions.Cashier, nursePerms);
        Assert.False(RolePermissions.IsCashierAccount("NURSE", "nurse_lan"));
        Assert.False(RolePermissions.IsCashierAccount("NURSE", "ketoan"));

        var cashierPerms = RolePermissions.For("CASHIER", "ketoan");
        Assert.Contains(RolePermissions.Cashier, cashierPerms);
        Assert.DoesNotContain(RolePermissions.Nurse, cashierPerms);
        Assert.DoesNotContain(RolePermissions.Reception, cashierPerms);
        Assert.True(RolePermissions.IsCashierAccount("CASHIER", "ketoan"));
        Assert.True(RolePermissions.IsCashierAccount("CASHIER", "thungan_moi"));
        Assert.Equal("Thu ngân / Kế toán", RolePermissions.GetRoleDisplayName("CASHIER", "thungan_moi"));
    }

    [Fact]
    public void AuthResponse_PreservesDepartmentIdAndType_IndependentlyOfName()
    {
        var clinical = new HIS.BLL.DTOs.AuthResponse(1, "bs_nam", "DOCTOR", "BS. Nam", "Nội tổng quát", 1, HIS.Domain.DepartmentType.Clinical);
        var paraclinical = new HIS.BLL.DTOs.AuthResponse(2, "bs_cls", "DOCTOR", "BS. Hà", "Trung tâm Xét nghiệm", 11, HIS.Domain.DepartmentType.Paraclinical);

        Assert.Equal(1, clinical.DepartmentId);
        Assert.Equal(HIS.Domain.DepartmentType.Clinical, clinical.DepartmentType);
        Assert.Equal(11, paraclinical.DepartmentId);
        Assert.Equal(HIS.Domain.DepartmentType.Paraclinical, paraclinical.DepartmentType);
    }

    [Theory]
    [InlineData("PATIENT", "Booking", "Patient")]
    [InlineData("ADMIN", "Index", null)]
    [InlineData("DEPARTMENT_HEAD", "Index", null)]
    [InlineData("DOCTOR", "Index", null)]
    [InlineData("NURSE", "Index", null)]
    [InlineData("CASHIER", "Index", null)]
    public void WebAccountDashboard_RoutesPatientsToPortalAndStaffToPublicHome(string role, string expectedAction, string? expectedArea)
    {
        var services = new ServiceCollection().BuildServiceProvider();
        var queue = new PasswordResetQueue(
            services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<PasswordResetQueue>.Instance);

        var controller = new AccountController(
            Mock.Of<IAuthService>(),
            NullLogger<AccountController>.Instance,
            queue)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                    [
                        new Claim(ClaimTypes.NameIdentifier, "1"),
                        new Claim(ClaimTypes.Name, "user1"),
                        new Claim(ClaimTypes.Role, role)
                    ], "Cookies"))
                }
            }
        };

        var redirect = Assert.IsType<RedirectToActionResult>(controller.Dashboard());
        Assert.Equal(expectedAction == "Booking" ? "Index" : expectedAction, redirect.ActionName);
        Assert.Equal(expectedAction == "Booking" ? "Booking" : "Home", redirect.ControllerName);
        if (expectedArea is not null)
        {
            Assert.Equal(expectedArea, redirect.RouteValues?["area"]);
        }
    }
}
