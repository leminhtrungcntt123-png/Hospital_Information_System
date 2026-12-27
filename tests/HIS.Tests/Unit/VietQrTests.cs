using HIS.BLL.Common;
using HIS.BLL.Options;
using QRCoder;
using Xunit;

namespace HIS.Tests.Unit;

public class VietQrTests
{
    private static BillingOptions CreateUatBillingOptions() => new()
    {
        BankCode = "ICB",
        BankName = "VietinBank",
        AccountNumber = "0000000000",
        AccountName = "UAT KHONG CHUYEN TIEN"
    };

    [Fact]
    public void GetBankBin_KnownCodes_ReturnsCorrectBin()
    {
        Assert.Equal("970415", VietQrBuilder.GetBankBin("ICB"));
        Assert.Equal("970415", VietQrBuilder.GetBankBin("VIETINBANK"));
        Assert.Equal("970436", VietQrBuilder.GetBankBin("VCB"));
        Assert.Equal("970436", VietQrBuilder.GetBankBin("VIETCOMBANK"));
        Assert.Equal("970422", VietQrBuilder.GetBankBin("MB"));
        Assert.Equal("970407", VietQrBuilder.GetBankBin("TCB"));
        Assert.Equal("970418", VietQrBuilder.GetBankBin("BIDV"));
        Assert.Equal("970405", VietQrBuilder.GetBankBin("AGRIBANK"));
        // Direct BIN
        Assert.Equal("970415", VietQrBuilder.GetBankBin("970415"));
    }

    [Fact]
    public void SanitizeMessage_RemovesVietnameseAccentsAndSpecialCharacters()
    {
        var input = "Thanh toán viện phí: HD-000123!";
        var clean = VietQrBuilder.SanitizeMessage(input);
        Assert.Equal("Thanh toan vien phi HD 00", clean[..Math.Min(25, clean.Length)]);
    }

    [Fact]
    public void GeneratePayload_ValidParameters_ProducesValidEmvQrString()
    {
        var payload = VietQrBuilder.GeneratePayload("VIETINBANK", "119002953584", 150000m, "HIS HD0001");

        Assert.NotNull(payload);
        Assert.StartsWith("000201010212", payload);
        Assert.Contains("0010A000000727", payload); // Napas GUID
        Assert.Contains("970415", payload);          // VietinBank BIN
        Assert.Contains("119002953584", payload);    // Account
        Assert.Contains("5303704", payload);         // VND
        Assert.Contains("5406150000", payload);      // Amount 150000
        Assert.Contains("5802VN", payload);          // VN
        Assert.Contains("6304", payload);            // CRC indicator
        Assert.True(payload.Length > 80);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("0.1")]
    [InlineData("10000000000")]
    public void GeneratePayload_RejectsAmountsThatCannotBeCollected(string input)
    {
        var amount = decimal.Parse(input, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            VietQrBuilder.GeneratePayload("ICB", "000000000000", amount, "TT NG 42"));
    }

    [Theory]
    [InlineData(150000, "TT UAT-OP-10", "TT UAT OP 10")]
    [InlineData(2000000, "TU NT01", "TU NT01")]
    [InlineData(1500000, "QT NT01", "QT NT01")]
    public void TryGeneratePayload_AndParsePayload_MatchesUatOutpatientT1T2Offline(
        decimal amount, string rawMessage, string expectedPurpose)
    {
        var options = CreateUatBillingOptions();
        bool ok = VietQrBuilder.TryGeneratePayload(options, amount, rawMessage, out var payload, out var error);

        Assert.True(ok, error);
        Assert.Null(error);
        Assert.NotNull(payload);

        var parsed = VietQrBuilder.ParsePayload(payload);
        Assert.NotNull(parsed);
        Assert.True(parsed!.CrcValid);
        Assert.Equal("970415", parsed.BankBin);
        Assert.Equal("0000000000", parsed.AccountNumber);
        Assert.Equal(amount, parsed.Amount);
        Assert.Equal(expectedPurpose, parsed.Purpose);

        // Verify offline QRCoder PNG generation produces valid PNG bytes
        using var qrGenerator = new QRCodeGenerator();
        using var qrCodeData = qrGenerator.CreateQrCode(payload!, QRCodeGenerator.ECCLevel.M);
        using var qrCode = new PngByteQRCode(qrCodeData);
        var bytes = qrCode.GetGraphic(10);
        Assert.True(bytes.Length > 100);
        Assert.Equal(0x89, bytes[0]);
        Assert.Equal((byte)'P', bytes[1]);
        Assert.Equal((byte)'N', bytes[2]);
        Assert.Equal((byte)'G', bytes[3]);
    }

    [Theory]
    [InlineData("UNKNOWN", "0000000000", "UAT", 150000, "TT OP1")]
    [InlineData("ICB", "", "UAT", 150000, "TT OP1")]
    [InlineData("ICB", "0000000000", "", 150000, "TT OP1")]
    [InlineData("ICB", "0000000000", "UAT", 0, "TT OP1")]
    [InlineData("ICB", "0000000000", "UAT", -5000, "TT OP1")]
    [InlineData("ICB", "0000000000", "UAT", 150000, "")]
    public void TryGeneratePayload_InvalidConfigOrAmount_BlocksGeneration(
        string bankCode, string accountNo, string accountName, decimal amount, string message)
    {
        var options = new BillingOptions
        {
            BankCode = bankCode,
            AccountNumber = accountNo,
            AccountName = accountName
        };

        bool ok = VietQrBuilder.TryGeneratePayload(options, amount, message, out var payload, out var error);

        Assert.False(ok);
        Assert.Null(payload);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void TryGeneratePayload_NullOptions_BlocksGeneration()
    {
        bool ok = VietQrBuilder.TryGeneratePayload(null, 150000m, "TT UAT-OP-10", out var payload, out var error);
        Assert.False(ok);
        Assert.Null(payload);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void QRCoder_GeneratesValidPngBytes()
    {
        var payload = VietQrBuilder.GeneratePayload("ICB", "119002953584", 250000m, "HIS APP01");
        using var qrGenerator = new QRCodeGenerator();
        using var qrCodeData = qrGenerator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
        using var qrCode = new PngByteQRCode(qrCodeData);
        var bytes = qrCode.GetGraphic(20);

        Assert.NotNull(bytes);
        Assert.NotEmpty(bytes);
        // PNG magic header: 0x89, 'P', 'N', 'G'
        Assert.Equal(0x89, bytes[0]);
        Assert.Equal((byte)'P', bytes[1]);
        Assert.Equal((byte)'N', bytes[2]);
        Assert.Equal((byte)'G', bytes[3]);
    }
}

