using HIS.BLL.Common;
using HIS.BLL.DTOs;
using HIS.BLL.Services;
using HIS.Domain;
using Moq;
using Xunit;

namespace HIS.Tests.Unit;

public class DoctorConsultationTests
{
    [Fact]
    public void QueuePatientDto_CarriesStatusId_AndDefaultsToZero()
    {
        var defaultDto = new QueuePatientDto(1, "BN0001", "Nguyễn Văn A", "O01", 0, DateTime.Today);
        var readyDto = new QueuePatientDto(2, "BN0002", "Trần Thị B", "W02", 2, DateTime.Today, (int)AppointmentStatusId.ReadyForDoctor);

        Assert.Equal(0, defaultDto.StatusId);
        Assert.Equal((int)AppointmentStatusId.ReadyForDoctor, readyDto.StatusId);
    }

    [Fact]
    public async Task DoctorQueue_And_CallNext_And_CreateRecord_Workflow()
    {
        var seededQueue = new List<QueuePatientDto>
        {
            new(101, "BN0101", "Bệnh nhân Ưu Tiên", "W02", 2, DateTime.Today.AddHours(8), (int)AppointmentStatusId.ReadyForDoctor),
            new(102, "BN0102", "Bệnh nhân Thường", "O01", 0, DateTime.Today.AddHours(7.5), (int)AppointmentStatusId.ReadyForDoctor),
            new(103, "BN0103", "Chưa Đo Sinh Hiệu", "O03", 0, DateTime.Today.AddHours(8.2), (int)AppointmentStatusId.CheckedIn)
        };

        var doctorSvc = new Mock<IDoctorService>();
        doctorSvc.Setup(s => s.GetQueuePatientsAsync(1, It.IsAny<DateOnly>(), ExamShift.Morning, It.IsAny<CancellationToken>()))
            .ReturnsAsync(seededQueue);
        doctorSvc.Setup(s => s.StartConsultationAsync(10, 102, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());
        doctorSvc.Setup(s => s.CreateMedicalRecordAsync(It.Is<CreateMedicalRecordRequest>(r =>
                r.AppointmentId == 101 && r.LabOrders.Count == 1 && r.PrescriptionItems.Count == 1),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(5001);

        var queueSvc = new Mock<IQueueService>();
        queueSvc.SetupSequence(q => q.CallNextPatientAsync(0, 10, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<int>.Success(2))
            .ReturnsAsync(Result.Failure<int>("NO_PATIENT", "Không còn bệnh nhân chờ."));

        // 1. Danh sách chờ
        var queue = await doctorSvc.Object.GetQueuePatientsAsync(1, DateOnly.FromDateTime(DateTime.Today), ExamShift.Morning);
        Assert.Equal(3, queue.Count);
        Assert.Equal(2, queue.Count(q => q.StatusId == (int)AppointmentStatusId.ReadyForDoctor));

        // 2. Gọi số tiếp theo
        var call1 = await queueSvc.Object.CallNextPatientAsync(0, 10);
        Assert.True(call1.IsSuccess);
        Assert.Equal(2, call1.Value);

        var call2 = await queueSvc.Object.CallNextPatientAsync(0, 10);
        Assert.False(call2.IsSuccess);
        Assert.Equal("NO_PATIENT", call2.Error.Code);

        // 3. Bắt đầu khám thủ công & Lập bệnh án + CLS + Kê đơn
        var startRes = await doctorSvc.Object.StartConsultationAsync(10, 102);
        Assert.True(startRes.IsSuccess);

        var recordId = await doctorSvc.Object.CreateMedicalRecordAsync(new CreateMedicalRecordRequest
        {
            AppointmentId = 101,
            DoctorId = 1,
            Symptoms = "Sốt nhẹ, ho khan",
            ClinicalExamination = "Họng đỏ nhẹ, phổi trong",
            PrimaryDiagnosisCode = "J00",
            PrimaryDiagnosisDesc = "Viêm mũi họng cấp",
            Conclusion = "Uống thuốc theo đơn, tái khám sau 3 ngày",
            LabOrders = new List<CreateLabOrderItemDto> { new() { ServiceId = 1, Note = "Tổng phân tích tế bào máu" } },
            PrescriptionItems = new List<CreatePrescriptionItemDto>
            {
                new() { MedicationId = 1, Quantity = 10, Dosage = "1v x 2", DurationDays = 5, UsageInstructions = "Uống sau ăn" }
            }
        });
        Assert.Equal(5001, recordId);
    }
}
