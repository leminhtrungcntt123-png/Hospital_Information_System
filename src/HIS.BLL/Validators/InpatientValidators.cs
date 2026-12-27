using FluentValidation;
using HIS.BLL.DTOs;

namespace HIS.BLL.Validators;

public class CreateAdmissionRequestValidator : AbstractValidator<CreateAdmissionRequest>
{
    public CreateAdmissionRequestValidator()
    {
        RuleFor(x => x.PatientId).GreaterThan(0).WithMessage("Vui lòng chọn bệnh nhân.");
        RuleFor(x => x.DepartmentId).GreaterThan(0).WithMessage("Vui lòng chọn khoa điều trị.");
        RuleFor(x => x.BedId).GreaterThan(0).WithMessage("Vui lòng chọn giường bệnh.");
        RuleFor(x => x.AttendingDoctorId).GreaterThan(0).WithMessage("Vui lòng chọn bác sĩ phụ trách.");
        RuleFor(x => x.AdmissionReason).NotEmpty().MaximumLength(500).WithMessage("Vui lòng nhập lý do nhập viện (tối đa 500 ký tự).");
        RuleFor(x => x.InitialDiagnosis).NotEmpty().MaximumLength(500).WithMessage("Vui lòng nhập chẩn đoán ban đầu (tối đa 500 ký tự).");
    }
}

public class SaveInpatientRecordRequestValidator : AbstractValidator<SaveInpatientRecordRequest>
{
    public SaveInpatientRecordRequestValidator()
    {
        RuleFor(x => x.AdmissionId).GreaterThan(0).WithMessage("Hồ sơ nhập viện không hợp lệ.");
        RuleFor(x => x.DoctorId).GreaterThan(0).WithMessage("Vui lòng chọn bác sĩ khám.");
        RuleFor(x => x.PrimaryDiagnosisCode).MaximumLength(20);
        RuleFor(x => x.PrimaryDiagnosisDesc).MaximumLength(255);
        RuleFor(x => x)
            .Must(x => !string.IsNullOrWhiteSpace(x.Symptoms)
                    || !string.IsNullOrWhiteSpace(x.ClinicalExamination)
                    || !string.IsNullOrWhiteSpace(x.PrimaryDiagnosisDesc)
                    || !string.IsNullOrWhiteSpace(x.ProgressNotes)
                    || !string.IsNullOrWhiteSpace(x.TreatmentPlan))
            .WithMessage("Vui lòng nhập ít nhất một nội dung khám, chẩn đoán hoặc diễn biến.");
    }
}

public class DischargeInpatientRequestValidator : AbstractValidator<DischargeInpatientRequest>
{
    public DischargeInpatientRequestValidator()
    {
        RuleFor(x => x.AdmissionId).GreaterThan(0).WithMessage("Hồ sơ nhập viện không hợp lệ.");
        RuleFor(x => x.DischargeDiagnosis).NotEmpty().MaximumLength(500).WithMessage("Vui lòng nhập chẩn đoán ra viện.");
        RuleFor(x => x.DischargeSummary).NotEmpty().WithMessage("Vui lòng nhập tóm tắt quá trình điều trị.");
        RuleFor(x => x.DischargeType).NotEmpty().MaximumLength(100).WithMessage("Vui lòng chọn hình thức ra viện.");
    }
}

public class RecordInpatientDepositRequestValidator : AbstractValidator<RecordInpatientDepositRequest>
{
    public RecordInpatientDepositRequestValidator()
    {
        RuleFor(x => x.AdmissionId).GreaterThan(0).WithMessage("Hồ sơ nhập viện không hợp lệ.");
        RuleFor(x => x.Amount).GreaterThan(0).WithMessage("Số tiền tạm ứng phải lớn hơn 0.");
    }
}
