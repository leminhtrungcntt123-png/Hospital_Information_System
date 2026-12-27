using HIS.WinForms.Infrastructure;
using HIS.BLL;
using HIS.DAL;
using HIS.DAL.Seed;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace HIS.WinForms;

static class Program
{
    [STAThread]
    static void Main()
    {
        AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
        ApplicationConfiguration.Initialize();

        var host = Host.CreateDefaultBuilder()
            .ConfigureAppConfiguration((_, config) =>
            {
                config.SetBasePath(AppContext.BaseDirectory);
                config.AddJsonFile("appsettings.json", optional: true, reloadOnChange: true);
                config.AddJsonFile("appsettings.Development.json", optional: true, reloadOnChange: true);
                config.AddEnvironmentVariables();
            })
            .ConfigureServices((context, services) =>
            {
                services.AddHisDataAccess(context.Configuration);
                services.AddHisBusiness(context.Configuration);

                services.AddScoped<UserSession>();
                services.AddSingleton<IUiOperationRunner, UiOperationRunner>();
                services.AddTransient<LoginForm>();
                services.AddTransient<MainForm>();
            })
            .Build();

        // Khởi tạo cấu hình nghiệp vụ mặc định trong PostgreSQL (idempotent, không ghi đè giá trị Admin đã sửa).
        using (var seedScope = host.Services.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<AppDbContext>();
            var clock = seedScope.ServiceProvider.GetRequiredService<TimeProvider>();
            SystemConfigurationSeeder.EnsureSeededAsync(db, clock).GetAwaiter().GetResult();
        }

        // Mỗi phiên đăng nhập dùng một DI scope riêng để DbContext và UserSession được làm mới.
        while (true)
        {
            using var scope = host.Services.CreateScope();

            var loginForm = scope.ServiceProvider.GetRequiredService<LoginForm>();
            if (loginForm.ShowDialog() != DialogResult.OK)
            {
                break;
            }

            var mainForm = scope.ServiceProvider.GetRequiredService<MainForm>();
            Application.Run(mainForm);

            if (!mainForm.LogoutRequested)
            {
                break;
            }
        }
    }
}
