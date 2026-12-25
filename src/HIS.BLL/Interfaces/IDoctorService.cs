using HIS.BLL.Common;
using HIS.BLL.DTOs;
using HIS.Domain;

namespace HIS.BLL.Services;

public interface IDoctorService
{
    // Lấy danh sách bác sĩ
    Task<IReadOnlyList<DoctorListItemDto>> GetDoctorsAsync(CancellationToken cancellationToken = default);

    // Lấy danh sách bác sĩ hiển thị trang chủ (Public Showcase)
    Task<IReadOnlyList<DoctorPublicDto>> GetPublicFeaturedDoctorsAsync(int count = 8, CancellationToken cancellationToken = default);

    // Lấy danh sách bệnh nhân chờ khám theo bác sĩ và ca khám
    Task<IReadOnlyList<QueuePatientDto>> GetQueuePatientsAsync(int doctorId, DateOnly date, ExamShift shift, CancellationToken cancellationToken = default);

    // Bắt đầu khám bệnh cho lượt khám (ReadyForDoctor -> InProgress)
    Task<Result> StartConsultationAsync(int doctorAccountId, int appointmentId, CancellationToken cancellationToken = default);

    // Tạo hồ sơ bệnh án cho lượt khám
    Task<int> CreateMedicalRecordAsync(CreateMedicalRecordRequest request, CancellationToken cancellationToken = default);

    // Cập nhật kết quả cận lâm sàng cho chỉ định
    Task<Result> SaveLabResultAsync(int doctorAccountId, int labOrderId, string resultText, string? resultFilePath = null, CancellationToken cancellationToken = default);

    // Chẩn đoán tiếp, kê đơn và hoàn tất ca khám sau khi có kết quả cận lâm sàng
    Task<Result> CompleteRecordAfterLabsAsync(CompleteRecordAfterLabsRequest request, CancellationToken cancellationToken = default);

    // Lấy danh sách chỉ định cận lâm sàng của bác sĩ
    Task<IReadOnlyList<DoctorLabOrderDto>> GetLabOrdersAsync(int doctorId, LabOrderStatus? status = null, CancellationToken cancellationToken = default);

    // Lấy danh sách hồ sơ bệnh án đã hoàn tất của bác sĩ (hoặc cả khoa nếu doctorId = 0 và có departmentId)
    Task<IReadOnlyList<DoctorCompletedRecordDto>> GetCompletedMedicalRecordsAsync(int doctorId, int? departmentId = null, CancellationToken cancellationToken = default);

    // Lấy chi tiết đầy đủ một hồ sơ bệnh án (chẩn đoán + toàn bộ chỉ định/chỉ số CLS + đơn thuốc)
    Task<DoctorMedicalRecordDetailDto?> GetMedicalRecordDetailAsync(int medicalRecordId, CancellationToken cancellationToken = default);

    // Khoa Cận lâm sàng: danh sách phiếu chỉ định liên khoa (lọc theo tên bệnh nhân, trạng thái)
    Task<IReadOnlyList<ParaclinicalOrderDto>> GetParaclinicalOrdersAsync(string? patientSearch = null, LabOrderStatus? status = null, CancellationToken cancellationToken = default);

    // Lấy chi tiết bảng chỉ số kết quả của một phiếu chỉ định
    Task<IReadOnlyList<LabResultItemDto>> GetLabResultItemsAsync(int labOrderId, CancellationToken cancellationToken = default);

    // Khoa Cận lâm sàng: tiếp nhận, lưu kết quả hoặc xác nhận không thực hiện
    Task<Result> AcceptLabOrderAsync(int orderId, int performerAccountId, CancellationToken cancellationToken = default);
    Task<Result> MarkLabOrderNotPerformedAsync(int orderId, int actorAccountId, string reason, CancellationToken cancellationToken = default);
    Task<Result> SaveParaclinicalResultAsync(SaveParaclinicalResultRequest request, CancellationToken cancellationToken = default);

    // Cấu hình chỉ số xét nghiệm theo dịch vụ (chỉ Admin & Trưởng khoa CLS)
    Task<IReadOnlyList<LabTestParameterDto>> GetLabTestParametersAsync(int? serviceId = null, bool activeOnly = false, CancellationToken cancellationToken = default);
    Task<Result<int>> SaveLabTestParameterAsync(int actorAccountId, SaveLabTestParameterRequest request, CancellationToken cancellationToken = default);
    Task<Result> DeleteLabTestParameterAsync(int actorAccountId, int parameterId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tiếp nhận bệnh nhân cấp cứu khẩn trực tiếp vào hàng đợi đang khám của bác sĩ.
    /// </summary>
    Task<Result<int>> AdmitEmergencyPatientAsync(int doctorAccountId, AdmitEmergencyRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lấy danh sách hồ sơ phẫu thuật và theo dõi hồi phục theo bệnh án hoặc khoa.
    /// </summary>
    Task<IReadOnlyList<SurgeryRecordDto>> GetSurgeryRecordsAsync(int? medicalRecordId = null, int? departmentId = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tạo mới hoặc cập nhật hồ sơ phẫu thuật và trạng thái hồi phục hậu phẫu.
    /// </summary>
    Task<Result<int>> SaveSurgeryRecordAsync(int actorAccountId, SaveSurgeryRecordRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tra cứu tổng hợp lịch sử khám ngoại trú và điều trị nội trú của bệnh nhân (chỉ đọc) từ một lượt khám.
    /// </summary>
    Task<Result<PatientClinicalHistoryDto>> GetPatientClinicalHistoryByAppointmentAsync(int appointmentId, CancellationToken cancellationToken = default);
}
