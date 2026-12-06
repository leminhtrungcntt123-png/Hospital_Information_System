using HIS.BLL.Common;
using HIS.BLL.DTOs;

namespace HIS.BLL.Services.Interfaces;

/// <summary>
/// Quản lý đăng nhập, khóa tài khoản sau 5 lần sai, đăng ký tài khoản bệnh nhân kèm tạo Patient và link SELF trong 1 transaction.
/// </summary>
public interface IAuthService
{
    Task<Result<AuthResponse>> LoginAsync(LoginRequest request, CancellationToken ct = default);
    Task<Result<AuthResponse>> RegisterPatientAsync(RegisterPatientRequest request, CancellationToken ct = default);
    Task<Result> ChangePasswordAsync(int accountId, string oldPassword, string newPassword, CancellationToken ct = default);
    Task<Result> ResetPasswordByAdminAsync(int accountId, string newPassword, int adminAccountId, CancellationToken ct = default);
    Task<Result> SendPasswordResetOtpAsync(string emailOrUsername, CancellationToken ct = default);
    Task<Result> ResetPasswordWithOtpAsync(string emailOrUsername, string otp, string newPassword, CancellationToken ct = default);
}
