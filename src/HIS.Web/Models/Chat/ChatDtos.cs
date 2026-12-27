using System.Text.Json;
using System.Text.Json.Serialization;

namespace HIS.Web.Models.Chat;

public sealed record TriageRuleDto(
    [property: JsonPropertyName("keyword")] string Keyword,
    [property: JsonPropertyName("is_emergency")] bool IsEmergency,
    [property: JsonPropertyName("department_id")] int DepartmentId,
    [property: JsonPropertyName("department_name")] string DepartmentName,
    [property: JsonPropertyName("weight")] int Weight);

public sealed record AvailableSlotDto(
    [property: JsonPropertyName("slot_id")] int SlotId,
    [property: JsonPropertyName("start_time")] string StartTime,
    [property: JsonPropertyName("end_time")] string EndTime);

public sealed record AvailableDoctorDto(
    [property: JsonPropertyName("doctor_id")] int DoctorId,
    [property: JsonPropertyName("doctor_name")] string DoctorName,
    [property: JsonPropertyName("department_name")] string DepartmentName,
    [property: JsonPropertyName("slots")] IReadOnlyList<AvailableSlotDto> Slots);

public sealed record PatientChatProfileDto(
    [property: JsonPropertyName("user_id")] int UserId,
    [property: JsonPropertyName("full_name")] string FullName,
    [property: JsonPropertyName("date_of_birth")] string DateOfBirth,
    [property: JsonPropertyName("gender")] string Gender);

public sealed record PatientChatAppointmentDto(
    [property: JsonPropertyName("user_id")] int UserId,
    [property: JsonPropertyName("appointment_date")] string AppointmentDate,
    [property: JsonPropertyName("appointment_time")] string AppointmentTime,
    [property: JsonPropertyName("department_name")] string DepartmentName,
    [property: JsonPropertyName("doctor_name")] string DoctorName,
    [property: JsonPropertyName("room_name")] string RoomName,
    [property: JsonPropertyName("status_name")] string StatusName);

public sealed record DepartmentPublicChatDto(
    [property: JsonPropertyName("department_id")] int DepartmentId,
    [property: JsonPropertyName("department_name")] string DepartmentName);

public sealed record ChatSendRequest(
    [property: JsonPropertyName("message")] string? Message,
    [property: JsonPropertyName("session_token")] string? SessionToken = null);

public sealed record ChatSendResponse(
    [property: JsonPropertyName("answer")] string Answer,
    [property: JsonPropertyName("suggested_actions")] IReadOnlyList<JsonElement> SuggestedActions,
    [property: JsonPropertyName("related_document")] IReadOnlyList<JsonElement> RelatedDocument,
    [property: JsonPropertyName("private_data")] JsonElement PrivateData);
