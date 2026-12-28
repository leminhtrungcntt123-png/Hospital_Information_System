using System.Diagnostics;
using HIS.WinForms.Infrastructure;
using HIS.BLL;
using HIS.DAL;
using HIS.DAL.Seed;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace HIS.WinForms;

static class Program
{
    [STAThread]
    static void Main()
    {
        AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
        {
            Trace.TraceError("WinForms ThreadException: {0}", e.Exception);
            MessageBox.Show(
                "Đã xảy ra lỗi ngoài dự kiến trên giao diện. Chi tiết đã được ghi nhận.\nVui lòng kiểm tra lại thao tác vừa thực hiện.",
                "Lỗi ứng dụng",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            Trace.TraceError("AppDomain UnhandledException (IsTerminating={0}): {1}", e.IsTerminating, e.ExceptionObject);
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Trace.TraceError("TaskScheduler UnobservedTaskException: {0}", e.Exception);
            e.SetObserved();
        };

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
        while (true)
        {
            try
            {
                using var seedScope = host.Services.CreateScope();
                var db = seedScope.ServiceProvider.GetRequiredService<AppDbContext>();
                var clock = seedScope.ServiceProvider.GetRequiredService<TimeProvider>();
                SystemConfigurationSeeder.EnsureSeededAsync(db, clock).GetAwaiter().GetResult();
                break;
            }
            catch (Exception ex)
            {
                var isDbError = ex is NpgsqlException or TimeoutException || ex.InnerException is NpgsqlException;
                Trace.TraceError("Startup seeding failed: {0}", ex);
                var message = isDbError
                    ? "Không thể kết nối hoặc truy vấn cơ sở dữ liệu PostgreSQL để tải cấu hình hệ thống.\nBạn có muốn thử lại không?"
                    : $"Không thể khởi tạo cấu hình hệ thống ({ex.GetType().Name}).\nBạn có muốn thử lại không?";
                var choice = MessageBox.Show(
                    message,
                    "Lỗi khởi động hệ thống",
                    MessageBoxButtons.RetryCancel,
                    MessageBoxIcon.Error);
                if (choice != DialogResult.Retry)
                {
                    return;
                }
            }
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
