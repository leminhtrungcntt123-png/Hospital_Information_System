using System.ComponentModel.DataAnnotations;
using HIS.Domain;

namespace HIS.BLL.DTOs;

public sealed class GuestBookingRequest
{
    [Range(1, int.MaxValue)]
    public int ScheduleId { get; set; }

    public DateTime StartTime { get; set; }

    [Required, StringLength(100, MinimumLength = 2), RegularExpression(@"^[^\p{Cc}<>]+$")]
    public string FullName { get; set; } = "";

    public DateOnly DateOfBirth { get; set; }

    [Required, RegularExpression(@"^(0[0-9]{9}|\+84[0-9]{9})$")]
    public string PhoneNumber { get; set; } = "";

    [EnumDataType(typeof(Gender))]
    public Gender? Gender { get; set; }

    [StringLength(255)]
    public string? Address { get; set; }

    [StringLength(255)]
    public string? Reason { get; set; }

    [EmailAddress, StringLength(100)]
    public string? Email { get; set; }

    [StringLength(50)]
    public string? MedicalCode { get; set; }

    public string? OtpCode { get; set; }

    public int? PatientId { get; set; }

    public int? BookedByAccountId { get; set; }

    public bool ConsentAccepted { get; set; }
}

public sealed class SendBookingOtpRequest
{
    [Required, EmailAddress]
    public string Email { get; set; } = "";

    public string FullName { get; set; } = "";

    public int ScheduleId { get; set; }

    public DateTime StartTime { get; set; }
}

public sealed record GuestBookingSlot(
    int ScheduleId,
    DateTime StartTime,
    DateTime EndTime,
    string Room,
    int Remaining,
    int ShiftOnlineQuota = 0,
    int ShiftOnlineRemaining = 0);

public sealed record GuestBookingReceipt(
    string AppointmentCode,
    string PatientName,
    string DoctorName,
    string Department,
    string Room,
    DateTime StartTime,
    DateTime EndTime,
    string? QrCodeDataUri = null);
