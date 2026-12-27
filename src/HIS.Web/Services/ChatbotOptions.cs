namespace HIS.Web.Services;

public sealed class ChatbotOptions
{
    public const string SectionName = "Chatbot";

    public string BaseUrl { get; set; } = "http://localhost:7860";
    public int TimeoutSeconds { get; set; } = 15;
    public ChatbotJwtOptions Jwt { get; set; } = new();
}

public sealed class ChatbotJwtOptions
{
    public string Issuer { get; set; } = "HIS.Web";
    public string[] Audiences { get; set; } = ["HospitalChatbot", "HospitalChatData"];
    public string Scope { get; set; } = "chat.send hospital.chat.read";
    public int LifetimeSeconds { get; set; } = 300;
    public string? PrivateKeyPem { get; set; }
    public string? PublicKeyPem { get; set; }
}
