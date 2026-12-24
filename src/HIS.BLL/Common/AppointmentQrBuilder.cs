using QRCoder;

namespace HIS.BLL.Common;

public static class AppointmentQrBuilder
{
    public const string PayloadPrefix = "HIS|APPT|";

    public static string BuildPayload(string appointmentCode)
    {
        if (string.IsNullOrWhiteSpace(appointmentCode))
        {
            throw new ArgumentException("Mã lịch hẹn không được để trống.", nameof(appointmentCode));
        }

        return $"{PayloadPrefix}{appointmentCode.Trim()}";
    }

    public static string BuildPngDataUri(string appointmentCode, int pixelsPerModule = 6)
    {
        var payload = BuildPayload(appointmentCode);
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
        var pngQr = new PngByteQRCode(data);
        var bytes = pngQr.GetGraphic(Math.Clamp(pixelsPerModule, 3, 20));
        return $"data:image/png;base64,{Convert.ToBase64String(bytes)}";
    }
}
