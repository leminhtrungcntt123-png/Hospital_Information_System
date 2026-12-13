using System.ComponentModel.DataAnnotations;
using HIS.BLL.Common;
using HIS.BLL.DTOs;
using Xunit;

namespace HIS.Tests.Unit;

public class ReviewRegressionTests
{
    private static readonly DateTime Now = new(2026, 11, 6, 9, 0, 0);

    [Fact]
    public void ParallelIncorrectOtpAttempts_StopAtFive()
    {
        var challenge = new PasswordResetChallenge("123456", Now.AddMinutes(5));
        Parallel.For(0, 64, _ => Assert.False(challenge.TryConsume("000000", Now)));
        Assert.Equal(5, challenge.Attempts);
        Assert.False(challenge.TryConsume("123456", Now));
    }

    [Fact]
    public void ParallelCorrectOtpAttempts_SucceedExactlyOnce()
    {
        var challenge = new PasswordResetChallenge("123456", Now.AddMinutes(5));
        var successes = 0;
        Parallel.For(0, 64, _ =>
        {
            if (challenge.TryConsume("123456", Now)) Interlocked.Increment(ref successes);
        });
        Assert.Equal(1, successes);
        Assert.Equal(1, challenge.Attempts);
    }

    [Fact]
    public void Otp_AllowsTheFifthAttemptButCannotBeReused()
    {
        var challenge = new PasswordResetChallenge("123456", Now.AddMinutes(5));
        for (var attempt = 0; attempt < 4; attempt++) Assert.False(challenge.TryConsume("000000", Now));
        Assert.True(challenge.TryConsume("123456", Now));
        Assert.False(challenge.TryConsume("123456", Now));
        Assert.Equal(5, challenge.Attempts);
    }

    [Fact]
    public void Otp_ExpiresAtTheFiveMinuteBoundary()
    {
        var challenge = new PasswordResetChallenge("123456", Now.AddMinutes(5));
        Assert.False(challenge.TryConsume("123456", Now.AddMinutes(5)));
        Assert.Equal(0, challenge.Attempts);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void OptionalEmail_BlankValuesValidateAsNull(string? email)
    {
        var request = new CreateAdminAccountRequest { Username = "qa_admin", Password = "QA_password_2026!", RoleId = 1, Email = email };
        Assert.Null(request.Email);
        Assert.True(Validator.TryValidateObject(request, new ValidationContext(request), [], true));
    }

    [Theory]
    [InlineData("missing-at-sign")]
    [InlineData("@")]
    public void OptionalEmail_InvalidNonBlankValuesRemainInvalid(string email)
    {
        var request = new CreateAdminAccountRequest { Username = "qa_admin", Password = "QA_password_2026!", RoleId = 1, Email = email };
        Assert.False(Validator.TryValidateObject(request, new ValidationContext(request), [], true));
    }
}
