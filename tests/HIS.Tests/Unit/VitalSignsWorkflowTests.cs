using System.ComponentModel.DataAnnotations;
using HIS.BLL.Common;
using HIS.BLL.DTOs;
using HIS.Domain;
using Xunit;

namespace HIS.Tests.Unit;

public class VitalSignsWorkflowTests
{
    [Fact]
    public void VitalSignsRequest_ValidatesPulsePressureDifference()
    {
        var req1 = new RecordVitalSignsRequest
        {
            AppointmentId = 1,
            Pulse = 75,
            SystolicBp = 120,
            DiastolicBp = 115,
            Temperature = 36.5m,
            Weight = 60m
        };
        var results1 = new List<ValidationResult>();
        var valid1 = Validator.TryValidateObject(req1, new ValidationContext(req1), results1, true);
        Assert.False(valid1);
        Assert.Contains(results1, r => r.ErrorMessage!.Contains("Hiệu áp"));

        var req2 = new RecordVitalSignsRequest
        {
            AppointmentId = 1,
            Pulse = 75,
            SystolicBp = 80,
            DiastolicBp = 120,
            Temperature = 36.5m,
            Weight = 60m
        };
        var results2 = new List<ValidationResult>();
        var valid2 = Validator.TryValidateObject(req2, new ValidationContext(req2), results2, true);
        Assert.False(valid2);
        Assert.Contains(results2, r => r.ErrorMessage!.Contains("lớn hơn"));

        var req3 = new RecordVitalSignsRequest
        {
            AppointmentId = 1,
            Pulse = 75,
            SystolicBp = 120,
            DiastolicBp = 80,
            Temperature = 36.5m,
            Weight = 60m
        };
        var results3 = new List<ValidationResult>();
        var valid3 = Validator.TryValidateObject(req3, new ValidationContext(req3), results3, true);
        Assert.True(valid3);
        Assert.Empty(results3);
    }

    [Theory]
    [InlineData(25, 120, 80, 36.5, 60, false)]
    [InlineData(230, 120, 80, 36.5, 60, false)]
    [InlineData(75, 120, 80, 33.0, 60, false)]
    [InlineData(75, 120, 80, 44.0, 60, false)]
    [InlineData(75, 120, 80, 37.0, 0.5, false)]
    [InlineData(75, 120, 80, 37.0, 65.0, true)]
    public void VitalSignsRequest_ValidatesMedicalRanges(
        int pulse, int sys, int dia, decimal temp, decimal weight, bool expectedValid)
    {
        var req = new RecordVitalSignsRequest
        {
            AppointmentId = 10,
            Pulse = pulse,
            SystolicBp = sys,
            DiastolicBp = dia,
            Temperature = temp,
            Weight = weight
        };
        var results = new List<ValidationResult>();
        var isValid = Validator.TryValidateObject(req, new ValidationContext(req), results, true);
        Assert.Equal(expectedValid, isValid);
    }

    [Fact]
    public void AppointmentStateMachine_EnforcesStrictSequentialTransitions()
    {
        Assert.True(AppointmentStateMachine.CanTransition(AppointmentStatusId.Confirmed, AppointmentStatusId.CheckedIn));
        Assert.True(AppointmentStateMachine.CanTransition(AppointmentStatusId.CheckedIn, AppointmentStatusId.ReadyForDoctor));
        Assert.True(AppointmentStateMachine.CanTransition(AppointmentStatusId.ReadyForDoctor, AppointmentStatusId.InProgress));
        Assert.True(AppointmentStateMachine.CanTransition(AppointmentStatusId.InProgress, AppointmentStatusId.Completed));

        Assert.False(AppointmentStateMachine.CanTransition(AppointmentStatusId.CheckedIn, AppointmentStatusId.InProgress));
        Assert.False(AppointmentStateMachine.CanTransition(AppointmentStatusId.CheckedIn, AppointmentStatusId.Completed));
        Assert.False(AppointmentStateMachine.CanTransition(AppointmentStatusId.ReadyForDoctor, AppointmentStatusId.Completed));
    }
}
