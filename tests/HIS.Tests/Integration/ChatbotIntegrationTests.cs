using System.Collections.Concurrent;
using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using HIS.BLL.Services;
using HIS.DAL;
using HIS.Domain;
using HIS.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace HIS.Tests.Integration;

[Trait("Category", "Integration")]
public sealed class ChatbotIntegrationTests : IAsyncLifetime
{
    private readonly RSA _rsa = RSA.Create(2048);
    private readonly RSA _otherRsa = RSA.Create(2048);
    private readonly string _publicKeyPem;
    private readonly FakeChatbotHandler _fakeHandler = new();
    private readonly ControllableTimeProvider _timeProvider = new(new DateTimeOffset(2026, 12, 28, 2, 0, 0, TimeSpan.Zero));
    private WebApplicationFactory<Program>? _factory;
    private WebApplicationFactory<Program> Factory =>
        _factory ?? throw new InvalidOperationException("Test host is not initialized.");

    public ChatbotIntegrationTests()
    {
        _publicKeyPem = _rsa.ExportSubjectPublicKeyInfoPem();
    }

    private int _deptId;
    private int _paraclinicalDeptId;
    private int _lockedDeptId;
    private int _roomId;
    private int _doctorAccountId;
    private int _doctorId;
    private int _scheduleId;
    private int _patientAAccountId;
    private int _patientAId;
    private int _patientBAccountId;
    private int _patientBId;
    private int _patientNoProfileAccountId;
    private int _lockedAccountId;
    private int _appointmentAId;
    private int _appointmentBId;
    private int _slotAId;
    private int _slotBId;
    private readonly DateOnly _testDate = new(2026, 12, 29);
    private readonly string _testSuffix = Guid.NewGuid().ToString("N")[..8];
    private const string TestPassword = "TestPassword123!";

    public async Task InitializeAsync()
    {
        var testConnectionString = Environment.GetEnvironmentVariable("HIS_TEST_DB");
        if (string.IsNullOrWhiteSpace(testConnectionString))
        {
            await DisposeResourcesAsync();
            throw new InvalidOperationException(
                "HIS_TEST_DB environment variable must be set to a migrated PostgreSQL test database before running Category=Integration tests.");
        }

        var privatePem = _rsa.ExportPkcs8PrivateKeyPem();

        try
        {
            _factory = new WebApplicationFactory<Program>()
                .WithWebHostBuilder(builder =>
                {
                    builder.UseEnvironment("Development");
                    builder.ConfigureAppConfiguration((_, config) =>
                    {
                        config.AddInMemoryCollection(new Dictionary<string, string?>
                        {
                            ["ConnectionStrings:HisDb"] = testConnectionString,
                            ["Seed:Enabled"] = "false",
                            ["Chatbot:BaseUrl"] = "http://localhost:7860",
                            ["Chatbot:TimeoutSeconds"] = "5",
                            ["Chatbot:Jwt:Issuer"] = "HIS.Web",
                            ["Chatbot:Jwt:Scope"] = "chat.send hospital.chat.read",
                            ["Chatbot:Jwt:LifetimeSeconds"] = "300",
                            ["Chatbot:Jwt:PrivateKeyPem"] = privatePem
                        });
                    });
                    builder.ConfigureServices(services =>
                    {
                        services.RemoveAll<TimeProvider>();
                        services.AddSingleton<TimeProvider>(_timeProvider);
                        services.AddHttpClient("HospitalChatbot")
                            .ConfigurePrimaryHttpMessageHandler(() => _fakeHandler);
                    });
                });

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var passwordHash = BCrypt.Net.BCrypt.HashPassword(TestPassword);
        var dept = new Department
        {
            Name = $"Nội tổng quát Test {_testSuffix}",
            Description = "Khoa test chatbot",
            DepartmentType = DepartmentType.Clinical
        };
        var paraclinicalDept = new Department
        {
            Name = $"Xét nghiệm Test {_testSuffix}",
            Description = "Khoa kỹ thuật",
            DepartmentType = DepartmentType.Paraclinical
        };
        var lockedDept = new Department
        {
            Name = $"Khoa Khóa Test {_testSuffix}",
            Description = "Khoa chưa có bác sĩ hoạt động",
            DepartmentType = DepartmentType.Clinical
        };
        db.Departments.AddRange(dept, paraclinicalDept, lockedDept);
        await db.SaveChangesAsync();
        _deptId = dept.Id;
        _paraclinicalDeptId = paraclinicalDept.Id;
        _lockedDeptId = lockedDept.Id;

        var room = new ClinicRoom
        {
            DepartmentId = _deptId,
            RoomName = $"Phòng Nội Test {_testSuffix}",
            RoomNumber = $"PT{_testSuffix[..4]}",
            IsActive = true
        };
        db.ClinicRooms.Add(room);
        await db.SaveChangesAsync();
        _roomId = room.Id;

        var doctorAcc = new Account
        {
            Username = $"doc_chat_{_testSuffix}",
            Email = $"doc_chat_{_testSuffix}@test.local",
            PasswordHash = passwordHash,
            RoleId = (int)RoleId.Doctor,
            IsActive = true
        };
        var accA = new Account
        {
            Username = $"patient_a_{_testSuffix}",
            Email = $"patient_a_{_testSuffix}@test.local",
            PasswordHash = passwordHash,
            RoleId = (int)RoleId.Patient,
            IsActive = true
        };
        var accB = new Account
        {
            Username = $"patient_b_{_testSuffix}",
            Email = $"patient_b_{_testSuffix}@test.local",
            PasswordHash = passwordHash,
            RoleId = (int)RoleId.Patient,
            IsActive = true
        };
        var accNoProfile = new Account
        {
            Username = $"patient_np_{_testSuffix}",
            Email = $"patient_np_{_testSuffix}@test.local",
            PasswordHash = passwordHash,
            RoleId = (int)RoleId.Patient,
            IsActive = true
        };
        var accLocked = new Account
        {
            Username = $"patient_locked_{_testSuffix}",
            Email = $"patient_locked_{_testSuffix}@test.local",
            PasswordHash = passwordHash,
            RoleId = (int)RoleId.Patient,
            IsActive = false
        };
        db.Accounts.AddRange(doctorAcc, accA, accB, accNoProfile, accLocked);
        await db.SaveChangesAsync();

        _doctorAccountId = doctorAcc.Id;
        _patientAAccountId = accA.Id;
        _patientBAccountId = accB.Id;
        _patientNoProfileAccountId = accNoProfile.Id;
        _lockedAccountId = accLocked.Id;

        var doctor = new Doctor
        {
            AccountId = _doctorAccountId,
            DepartmentId = _deptId,
            FullName = $"BS. Test {_testSuffix}",
            Specialty = "Nội tổng quát",
            LicenseNumber = $"CCHN-T-{_testSuffix}"
        };
        db.Doctors.Add(doctor);
        await db.SaveChangesAsync();
        _doctorId = doctor.Id;

        var schedule = new DoctorSchedule
        {
            DoctorId = _doctorId,
            DepartmentId = _deptId,
            RoomId = _roomId,
            WorkDate = _testDate,
            Shift = ExamShift.Morning,
            StartTime = new TimeOnly(8, 0),
            EndTime = new TimeOnly(9, 0),
            SlotDurationMinutes = 30,
            Status = DoctorScheduleStatus.Approved
        };
        db.DoctorSchedules.Add(schedule);
        await db.SaveChangesAsync();
        _scheduleId = schedule.Id;

        var patientA = new Patient
        {
            FullName = "Nguyễn Văn A",
            DateOfBirth = new DateOnly(1992, 5, 10),
            Gender = Gender.Male,
            PhoneNumber = "0901111111"
        };
        var patientB = new Patient
        {
            FullName = "Trần Thị B",
            DateOfBirth = new DateOnly(1995, 8, 20),
            Gender = Gender.Female,
            PhoneNumber = "0902222222"
        };
        db.Patients.AddRange(patientA, patientB);
        await db.SaveChangesAsync();
        _patientAId = patientA.Id;
        _patientBId = patientB.Id;

        db.AccountPatientProfiles.AddRange(
            new AccountPatientProfile
            {
                AccountId = _patientAAccountId,
                PatientId = _patientAId,
                Relationship = PatientRelationship.Self,
                Status = LinkStatus.Active,
                CanViewRecords = true
            },
            new AccountPatientProfile
            {
                AccountId = _patientBAccountId,
                PatientId = _patientBId,
                Relationship = PatientRelationship.Self,
                Status = LinkStatus.Active,
                CanViewRecords = true
            });
        await db.SaveChangesAsync();

        var slotA = new AppointmentSlot
        {
            ScheduleId = _scheduleId,
            DoctorId = _doctorId,
            RoomId = _roomId,
            StartTime = _testDate.ToDateTime(new TimeOnly(8, 0)),
            EndTime = _testDate.ToDateTime(new TimeOnly(8, 30)),
            Capacity = 1,
            BookedCount = 1,
            Status = SlotStatus.Full
        };
        var slotB = new AppointmentSlot
        {
            ScheduleId = _scheduleId,
            DoctorId = _doctorId,
            RoomId = _roomId,
            StartTime = _testDate.ToDateTime(new TimeOnly(8, 30)),
            EndTime = _testDate.ToDateTime(new TimeOnly(9, 0)),
            Capacity = 4,
            BookedCount = 1,
            Status = SlotStatus.Available
        };
        db.AppointmentSlots.AddRange(slotA, slotB);
        await db.SaveChangesAsync();
        _slotAId = slotA.Id;
        _slotBId = slotB.Id;

        var apptA = new Appointment
        {
            AppointmentCode = $"APPA{_testSuffix}",
            PatientId = _patientAId,
            BookedBy = _patientAAccountId,
            SlotId = _slotAId,
            DoctorId = _doctorId,
            DepartmentId = _deptId,
            RoomId = _roomId,
            StatusId = (int)AppointmentStatusId.Confirmed,
            Reason = "Khám A"
        };
        var apptB = new Appointment
        {
            AppointmentCode = $"APPB{_testSuffix}",
            PatientId = _patientBId,
            BookedBy = _patientBAccountId,
            SlotId = _slotBId,
            DoctorId = _doctorId,
            DepartmentId = _deptId,
            RoomId = _roomId,
            StatusId = (int)AppointmentStatusId.Pending,
            Reason = "Khám B"
        };
        db.Appointments.AddRange(apptA, apptB);
        await db.SaveChangesAsync();
        _appointmentAId = apptA.Id;
        _appointmentBId = apptB.Id;
        }
        catch
        {
            try
            {
                await CleanupRecordsAsync();
            }
            catch
            {
                // Preserve the original initialization failure.
            }

            await DisposeResourcesAsync();
            throw;
        }
    }

    public async Task DisposeAsync()
    {
        try
        {
            await CleanupRecordsAsync();
        }
        finally
        {
            await DisposeResourcesAsync();
        }
    }

    private async Task CleanupRecordsAsync()
    {
        if (_factory == null)
        {
            return;
        }

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var appointmentIds = new[] { _appointmentAId, _appointmentBId }.Where(id => id > 0).ToArray();
        if (appointmentIds.Length > 0)
            await db.Appointments.Where(a => appointmentIds.Contains(a.Id)).ExecuteDeleteAsync();

        var slotIds = new[] { _slotAId, _slotBId }.Where(id => id > 0).ToArray();
        if (slotIds.Length > 0)
            await db.AppointmentSlots.Where(s => slotIds.Contains(s.Id)).ExecuteDeleteAsync();

        if (_scheduleId > 0)
            await db.DoctorSchedules.Where(s => s.Id == _scheduleId).ExecuteDeleteAsync();

        var linkedAccountIds = new[] { _patientAAccountId, _patientBAccountId }.Where(id => id > 0).ToArray();
        if (linkedAccountIds.Length > 0)
            await db.AccountPatientProfiles.Where(l => linkedAccountIds.Contains(l.AccountId)).ExecuteDeleteAsync();

        var patientIds = new[] { _patientAId, _patientBId }.Where(id => id > 0).ToArray();
        if (patientIds.Length > 0)
            await db.Patients.Where(p => patientIds.Contains(p.Id)).ExecuteDeleteAsync();

        if (_doctorId > 0)
            await db.Doctors.Where(d => d.Id == _doctorId).ExecuteDeleteAsync();

        if (_roomId > 0)
            await db.ClinicRooms.Where(r => r.Id == _roomId).ExecuteDeleteAsync();

        var deptIds = new[] { _deptId, _paraclinicalDeptId, _lockedDeptId }.Where(id => id > 0).ToArray();
        if (deptIds.Length > 0)
            await db.Departments.Where(d => deptIds.Contains(d.Id)).ExecuteDeleteAsync();

        var accountIds = new[]
        {
            _doctorAccountId, _patientAAccountId, _patientBAccountId,
            _patientNoProfileAccountId, _lockedAccountId
        }.Where(id => id > 0).ToArray();
        if (accountIds.Length > 0)
            await db.Accounts.Where(a => accountIds.Contains(a.Id)).ExecuteDeleteAsync();
    }

    private async Task DisposeResourcesAsync()
    {
        if (_factory != null)
        {
            await _factory.DisposeAsync();
            _factory = null;
        }

        _rsa.Dispose();
        _otherRsa.Dispose();
    }

    [Fact]
    public async Task PostChat_ValidPatientSession_CallsUpstreamWithRs256JwtAndReturnsJson()
    {
        _fakeHandler.Reset();
        _fakeHandler.Responder = async (req, _) =>
        {
            var body = await req.Content!.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("Xem lịch của tôi", body.GetProperty("message").GetString());
            return JsonResponse(HttpStatusCode.OK, new
            {
                answer = "Bạn có 1 lịch hẹn vào ngày mai.",
                suggested_actions = Array.Empty<object>(),
                related_document = Array.Empty<object>(),
                private_data = new { user_id = _patientAAccountId }
            });
        };

        var (client, antiforgery) = await CreateAuthenticatedClientAsync($"patient_a_{_testSuffix}");
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/chat")
        {
            Content = JsonContent.Create(new { message = "Xem lịch của tôi" })
        };
        request.Headers.Add("RequestVerificationToken", antiforgery);

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString() ?? string.Empty);

        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Bạn có 1 lịch hẹn vào ngày mai.", json.GetProperty("answer").GetString());

        var captured = Assert.Single(_fakeHandler.CapturedRequests);
        Assert.Equal(HttpMethod.Post, captured.Method);
        Assert.Equal("/api/v1/chat", captured.Path);
        Assert.Equal("Bearer", captured.AuthScheme);

        var jwt = ValidateJwt(captured.AuthToken!, expectedAudience: "HospitalChatbot");
        Assert.Equal(_patientAAccountId.ToString(CultureInfo.InvariantCulture), jwt.Subject);
        Assert.Equal("PATIENT", jwt.Claims.First(c => c.Type == "role").Value);
        Assert.Equal("HIS.Web", jwt.Issuer);
        Assert.Contains("HospitalChatbot", jwt.Audiences);
        Assert.Contains("HospitalChatData", jwt.Audiences);
        Assert.Equal("chat.send hospital.chat.read", jwt.Claims.First(c => c.Type == "scope").Value);
        var iat = long.Parse(jwt.Claims.First(c => c.Type == "iat").Value, CultureInfo.InvariantCulture);
        var exp = long.Parse(jwt.Claims.First(c => c.Type == "exp").Value, CultureInfo.InvariantCulture);
        Assert.Equal(300, exp - iat);
    }

    [Fact]
    public async Task PostChat_ConcurrentPatientsAAndB_IsolatesSubjectsAndResponses()
    {
        _fakeHandler.Reset();
        _fakeHandler.Responder = async (req, _) =>
        {
            var token = req.Headers.Authorization!.Parameter!;
            var jwt = ValidateJwt(token, "HospitalChatbot");
            await Task.Delay(30);
            return JsonResponse(HttpStatusCode.OK, new
            {
                answer = $"Xin chào tài khoản {jwt.Subject}",
                suggested_actions = Array.Empty<object>(),
                related_document = Array.Empty<object>(),
                private_data = new { sub = jwt.Subject }
            });
        };

        var (clientA, tokenA) = await CreateAuthenticatedClientAsync($"patient_a_{_testSuffix}");
        var (clientB, tokenB) = await CreateAuthenticatedClientAsync($"patient_b_{_testSuffix}");

        var taskA = SendChatAsync(clientA, tokenA, "Lịch của A");
        var taskB = SendChatAsync(clientB, tokenB, "Lịch của B");
        var results = await Task.WhenAll(taskA, taskB);

        await AssertStatusOkAsync(results[0], "Patient A");
        await AssertStatusOkAsync(results[1], "Patient B");

        var jsonA = await results[0].Content.ReadFromJsonAsync<JsonElement>();
        var jsonB = await results[1].Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal($"Xin chào tài khoản {_patientAAccountId}", jsonA.GetProperty("answer").GetString());
        Assert.Equal($"Xin chào tài khoản {_patientBAccountId}", jsonB.GetProperty("answer").GetString());
        Assert.Equal(2, _fakeHandler.CapturedRequests.Count);
    }

    [Fact]
    public async Task PostChat_Unauthenticated_WrongRole_MissingAntiforgery_DoNotCallUpstream()
    {
        _fakeHandler.Reset();

        // 1. Unauthenticated / expired session -> 401
        using var anonClient = Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var (_, anonToken) = await GetLoginAntiforgeryAsync(anonClient);
        var reqAnon = new HttpRequestMessage(HttpMethod.Post, "/api/chat")
        {
            Content = JsonContent.Create(new { message = "Xin chào" })
        };
        reqAnon.Headers.Add("RequestVerificationToken", anonToken);
        var resAnon = await anonClient.SendAsync(reqAnon);
        Assert.Equal(HttpStatusCode.Unauthorized, resAnon.StatusCode);

        // 2. Wrong role (Doctor) -> 403
        var (docClient, docToken) = await CreateAuthenticatedClientAsync($"doc_chat_{_testSuffix}");
        var resDoc = await SendChatAsync(docClient, docToken, "Xin chào");
        Assert.Equal(HttpStatusCode.Forbidden, resDoc.StatusCode);

        // 3. Missing antiforgery -> 400
        var (patientClient, _) = await CreateAuthenticatedClientAsync($"patient_a_{_testSuffix}");
        var resNoCsrf = await patientClient.PostAsJsonAsync("/api/chat", new { message = "Xin chào" });
        Assert.Equal(HttpStatusCode.BadRequest, resNoCsrf.StatusCode);

        Assert.Empty(_fakeHandler.CapturedRequests);
    }

    [Fact]
    public async Task PostChat_UpstreamErrors_MapTo504_503_502()
    {
        var (client, token) = await CreateAuthenticatedClientAsync($"patient_a_{_testSuffix}");

        _fakeHandler.Responder = (_, ct) => throw new TaskCanceledException("Simulated timeout");
        var timeoutRes = await SendChatAsync(client, token, "Timeout test");
        Assert.Equal(HttpStatusCode.GatewayTimeout, timeoutRes.StatusCode);

        _fakeHandler.Responder = (_, _) => throw new HttpRequestException("Connection refused");
        var unreachableRes = await SendChatAsync(client, token, "Unreachable test");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, unreachableRes.StatusCode);

        _fakeHandler.Responder = (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError));
        var badGatewayRes = await SendChatAsync(client, token, "500 test");
        Assert.Equal(HttpStatusCode.BadGateway, badGatewayRes.StatusCode);
    }

    [Fact]
    public async Task FourGetEndpoints_WithValidJwt_ReturnExpectedContractAndIsolateAAndB()
    {
        var jwtA = CreateSignedJwt(_rsa, _patientAAccountId, "PATIENT", ["HospitalChatbot", "HospitalChatData"], "chat.send hospital.chat.read");
        var jwtB = CreateSignedJwt(_rsa, _patientBAccountId, "PATIENT", ["HospitalChatbot", "HospitalChatData"], "chat.send hospital.chat.read");

        using var client = Factory.CreateClient();

        // 1. /api/triage-rules
        var rulesRes = await SendBearerGetAsync(client, "/api/triage-rules", jwtA);
        Assert.Equal(HttpStatusCode.OK, rulesRes.StatusCode);
        var rules = await rulesRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(JsonValueKind.Array, rules.ValueKind);
        Assert.True(rules.GetArrayLength() > 0);
        Assert.DoesNotContain(rules.EnumerateArray(), r => r.GetProperty("keyword").GetString() == "quy tắc ngừng dùng");
        var firstRule = rules[0];
        Assert.True(firstRule.TryGetProperty("keyword", out _));
        Assert.True(firstRule.TryGetProperty("is_emergency", out _));
        Assert.True(firstRule.TryGetProperty("department_id", out _));
        Assert.True(firstRule.TryGetProperty("department_name", out _));
        Assert.True(firstRule.TryGetProperty("weight", out _));

        // 2. /api/doctors/available
        var dateStr = _testDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var doctorsRes = await SendBearerGetAsync(client, $"/api/doctors/available?departmentId={_deptId}&date={dateStr}", jwtA);
        Assert.Equal(HttpStatusCode.OK, doctorsRes.StatusCode);
        var doctors = await doctorsRes.Content.ReadFromJsonAsync<JsonElement>();
        var doc = Assert.Single(doctors.EnumerateArray());
        Assert.Equal(_doctorId, doc.GetProperty("doctor_id").GetInt32());
        var slots = doc.GetProperty("slots");
        var slot = Assert.Single(slots.EnumerateArray());
        Assert.Equal(_scheduleId, slot.GetProperty("slot_id").GetInt32());
        Assert.Equal("08:30", slot.GetProperty("start_time").GetString());
        Assert.Equal("09:00", slot.GetProperty("end_time").GetString());

        using (var verifyScope = Factory.Services.CreateScope())
        {
            var bookingSvc = verifyScope.ServiceProvider.GetRequiredService<IGuestBookingService>();
            var remaining = await bookingSvc.GetSlotRemainingAsync(
                slot.GetProperty("slot_id").GetInt32(),
                _testDate.ToDateTime(new TimeOnly(8, 30)));
            Assert.True(remaining.IsSuccess);
            Assert.True(remaining.Value > 0);
        }

        // Bad query -> 400
        var badDoctorsRes = await SendBearerGetAsync(client, "/api/doctors/available?departmentId=0&date=invalid", jwtA);
        Assert.Equal(HttpStatusCode.BadRequest, badDoctorsRes.StatusCode);

        // 3. /api/me/profile (with spoofed query param trying to read B)
        var profileARes = await SendBearerGetAsync(client, $"/api/me/profile?userId={_patientBAccountId}", jwtA);
        Assert.Equal(HttpStatusCode.OK, profileARes.StatusCode);
        Assert.Contains("no-store", profileARes.Headers.CacheControl?.ToString() ?? string.Empty);
        var profileA = await profileARes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(_patientAAccountId, profileA.GetProperty("user_id").GetInt32());
        Assert.Equal("Nguyễn Văn A", profileA.GetProperty("full_name").GetString());
        Assert.Equal("1992-05-10", profileA.GetProperty("date_of_birth").GetString());
        Assert.Equal("Male", profileA.GetProperty("gender").GetString());

        // Missing profile -> 404
        var jwtNoProfile = CreateSignedJwt(_rsa, _patientNoProfileAccountId, "PATIENT", ["HospitalChatData"], "hospital.chat.read");
        var missingProfileRes = await SendBearerGetAsync(client, "/api/me/profile", jwtNoProfile);
        Assert.Equal(HttpStatusCode.NotFound, missingProfileRes.StatusCode);

        // 4. /api/me/appointments (A and B isolated)
        var apptARes = await SendBearerGetAsync(client, $"/api/me/appointments?date={dateStr}&userId={_patientBAccountId}", jwtA);
        Assert.Equal(HttpStatusCode.OK, apptARes.StatusCode);
        Assert.Contains("no-store", apptARes.Headers.CacheControl?.ToString() ?? string.Empty);
        var apptsA = await apptARes.Content.ReadFromJsonAsync<JsonElement>();
        var itemA = Assert.Single(apptsA.EnumerateArray());
        Assert.Equal(_patientAAccountId, itemA.GetProperty("user_id").GetInt32());
        Assert.Equal("08:00", itemA.GetProperty("appointment_time").GetString());

        var apptBRes = await SendBearerGetAsync(client, $"/api/me/appointments?date={dateStr}", jwtB);
        Assert.Equal(HttpStatusCode.OK, apptBRes.StatusCode);
        var apptsB = await apptBRes.Content.ReadFromJsonAsync<JsonElement>();
        var itemB = Assert.Single(apptsB.EnumerateArray());
        Assert.Equal(_patientBAccountId, itemB.GetProperty("user_id").GetInt32());
        Assert.Equal("08:30", itemB.GetProperty("appointment_time").GetString());

        // Empty date -> []
        var emptyApptRes = await SendBearerGetAsync(client, "/api/me/appointments?date=2026-12-31", jwtA);
        Assert.Equal(HttpStatusCode.OK, emptyApptRes.StatusCode);
        var emptyAppts = await emptyApptRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(0, emptyAppts.GetArrayLength());

        // Bad date -> 400
        var badApptRes = await SendBearerGetAsync(client, "/api/me/appointments?date=29-12-2026", jwtA);
        Assert.Equal(HttpStatusCode.BadRequest, badApptRes.StatusCode);
    }

    [Fact]
    public async Task FourGetEndpoints_InvalidJwtCases_Return401Or403()
    {
        using var client = Factory.CreateClient();
        var endpoints = new[]
        {
            "/api/triage-rules",
            $"/api/doctors/available?departmentId={_deptId}&date={_testDate:yyyy-MM-dd}",
            "/api/me/profile",
            $"/api/me/appointments?date={_testDate:yyyy-MM-dd}"
        };

        var wrongSig = CreateSignedJwt(_otherRsa, _patientAAccountId, "PATIENT", ["HospitalChatData"], "hospital.chat.read");
        var expired = CreateSignedJwt(_rsa, _patientAAccountId, "PATIENT", ["HospitalChatData"], "hospital.chat.read", offsetSeconds: -600);
        var wrongAud = CreateSignedJwt(_rsa, _patientAAccountId, "PATIENT", ["HospitalChatbot"], "hospital.chat.read");
        var lockedAcc = CreateSignedJwt(_rsa, _lockedAccountId, "PATIENT", ["HospitalChatData"], "hospital.chat.read");
        var missingScope = CreateSignedJwt(_rsa, _patientAAccountId, "PATIENT", ["HospitalChatData"], "chat.send");
        var wrongRole = CreateSignedJwt(_rsa, _doctorAccountId, "DOCTOR", ["HospitalChatData"], "hospital.chat.read");

        foreach (var ep in endpoints)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await SendBearerGetAsync(client, ep, wrongSig)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await SendBearerGetAsync(client, ep, expired)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await SendBearerGetAsync(client, ep, wrongAud)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await SendBearerGetAsync(client, ep, lockedAcc)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await SendBearerGetAsync(client, ep, missingScope)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await SendBearerGetAsync(client, ep, wrongRole)).StatusCode);
        }
    }

    [Fact]
    public async Task PostChat_SessionId_IsStablePerSession_DifferentAcrossTabsAndRelogin_AndRejectsForgery()
    {
        _fakeHandler.Reset();
        var capturedSessions = new ConcurrentQueue<(string SessionId, string Message)>();
        _fakeHandler.Responder = async (req, _) =>
        {
            var body = await req.Content!.ReadFromJsonAsync<JsonElement>();
            capturedSessions.Enqueue((
                body.GetProperty("session_id").GetString()!,
                body.GetProperty("message").GetString()!));
            return JsonResponse(HttpStatusCode.OK, new
            {
                answer = "OK",
                suggested_actions = Array.Empty<object>(),
                related_document = Array.Empty<object>(),
                private_data = new { }
            });
        };

        var (clientA1, csrfA1, sessionA1) = await CreateAuthenticatedClientWithSessionAsync($"patient_a_{_testSuffix}");
        var (clientA2, csrfA2, sessionA2) = await CreateAuthenticatedClientWithSessionAsync($"patient_a_{_testSuffix}");

        // Two turns in the same tab/session share identical session_id
        Assert.Equal(HttpStatusCode.OK, (await SendChatAsync(clientA1, csrfA1, "Khoa Mắt ngày mai", sessionA1)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendChatAsync(clientA1, csrfA1, "Buổi sáng thì sao?", sessionA1)).StatusCode);

        // New chat session in same tab gets a new session_id
        var newSessReq = new HttpRequestMessage(HttpMethod.Post, "/api/chat/session");
        newSessReq.Headers.Add("RequestVerificationToken", csrfA1);
        var newSessRes = await clientA1.SendAsync(newSessReq);
        Assert.Equal(HttpStatusCode.OK, newSessRes.StatusCode);
        var sessionA1New = (await newSessRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("session_token").GetString()!;
        Assert.Equal(HttpStatusCode.OK, (await SendChatAsync(clientA1, csrfA1, "Phiên mới", sessionA1New)).StatusCode);

        // Separate login session (relogin / second tab) gets a different session_id
        Assert.Equal(HttpStatusCode.OK, (await SendChatAsync(clientA2, csrfA2, "Tab khác", sessionA2)).StatusCode);

        // Forged or cross-user session_token -> 403 and no upstream call
        var countBeforeForgery = _fakeHandler.CapturedRequests.Count;
        var forgedRes = await SendChatAsync(clientA1, csrfA1, "Giả mạo", "tampered-session-token");
        Assert.Equal(HttpStatusCode.Forbidden, forgedRes.StatusCode);
        var crossLoginRes = await SendChatAsync(clientA1, csrfA1, "Dùng token phiên login khác", sessionA2);
        Assert.Equal(HttpStatusCode.Forbidden, crossLoginRes.StatusCode);
        Assert.Equal(countBeforeForgery, _fakeHandler.CapturedRequests.Count);

        var list = capturedSessions.ToArray();
        Assert.Equal(4, list.Length);
        Assert.Matches("^[A-Za-z0-9_-]{1,128}$", list[0].SessionId);
        Assert.Equal(list[0].SessionId, list[1].SessionId);
        Assert.NotEqual(list[0].SessionId, list[2].SessionId);
        Assert.NotEqual(list[0].SessionId, list[3].SessionId);
        Assert.NotEqual(_patientAAccountId.ToString(CultureInfo.InvariantCulture), list[0].SessionId);
    }

    [Fact]
    public async Task GetDepartments_PublicEndpoint_FiltersParaclinicalAndLocked_ReturnsCleanArray()
    {
        using var anonClient = Factory.CreateClient();
        var res = await anonClient.GetAsync("/api/departments");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);

        var items = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(JsonValueKind.Array, items.ValueKind);
        var list = items.EnumerateArray().ToList();

        Assert.Contains(list, d => d.GetProperty("department_id").GetInt32() == _deptId
            && d.GetProperty("department_name").GetString() == $"Nội tổng quát Test {_testSuffix}");
        Assert.DoesNotContain(list, d => d.GetProperty("department_id").GetInt32() == _paraclinicalDeptId);
        Assert.DoesNotContain(list, d => d.GetProperty("department_id").GetInt32() == _lockedDeptId);

        var sample = list.First(d => d.GetProperty("department_id").GetInt32() == _deptId);
        Assert.Equal(2, sample.EnumerateObject().Count());
    }

    private async Task<(HttpClient Client, string AntiforgeryToken, string SessionToken)> CreateAuthenticatedClientWithSessionAsync(string username)
    {
        var client = Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var (_, loginToken) = await GetLoginAntiforgeryAsync(client);

        var loginForm = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Username"] = username,
            ["Password"] = TestPassword,
            ["__RequestVerificationToken"] = loginToken
        });
        var loginRes = await client.PostAsync("/Account/Login", loginForm);
        Assert.Equal(HttpStatusCode.Redirect, loginRes.StatusCode);

        var bookingPage = await client.GetStringAsync("/Booking");
        var tokenMatch = Regex.Match(bookingPage, @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""");
        Assert.True(tokenMatch.Success);
        var sessionMatch = Regex.Match(bookingPage, @"data-session-token=""([^""]+)""");
        return (client, tokenMatch.Groups[1].Value, sessionMatch.Success ? sessionMatch.Groups[1].Value : string.Empty);
    }

    private async Task<(HttpClient Client, string AntiforgeryToken)> CreateAuthenticatedClientAsync(string username)
    {
        var (client, csrf, _) = await CreateAuthenticatedClientWithSessionAsync(username);
        return (client, csrf);
    }

    private static async Task<(string Html, string Token)> GetLoginAntiforgeryAsync(HttpClient client)
    {
        var html = await client.GetStringAsync("/Account/Login");
        var match = Regex.Match(html, @"name=""__RequestVerificationToken""[^>]*value=""([^""]+)""");
        Assert.True(match.Success);
        return (html, match.Groups[1].Value);
    }

    private static Task<HttpResponseMessage> SendChatAsync(HttpClient client, string antiforgeryToken, string message, string? sessionToken = null)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/chat")
        {
            Content = JsonContent.Create(new { message, session_token = sessionToken })
        };
        req.Headers.Add("RequestVerificationToken", antiforgeryToken);
        return client.SendAsync(req);
    }

    private static Task<HttpResponseMessage> SendBearerGetAsync(HttpClient client, string url, string jwt)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        return client.SendAsync(req);
    }

    private JwtSecurityToken ValidateJwt(string token, string expectedAudience)
    {
        using var publicRsa = RSA.Create();
        publicRsa.ImportFromPem(_publicKeyPem);
        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
        handler.ValidateToken(token, new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new RsaSecurityKey(publicRsa),
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            ValidateIssuer = true,
            ValidIssuer = "HIS.Web",
            ValidateAudience = true,
            ValidAudience = expectedAudience,
            ValidateLifetime = false
        }, out var validated);
        return (JwtSecurityToken)validated;
    }

    private string CreateSignedJwt(
        RSA key,
        int accountId,
        string role,
        IEnumerable<string> audiences,
        string scope,
        int offsetSeconds = 0)
    {
        var now = _timeProvider.GetUtcNow().AddSeconds(offsetSeconds);
        var credentials = new SigningCredentials(new RsaSecurityKey(key), SecurityAlgorithms.RsaSha256)
        {
            CryptoProviderFactory = new CryptoProviderFactory { CacheSignatureProviders = false }
        };
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, accountId.ToString(CultureInfo.InvariantCulture)),
            new("role", role),
            new(JwtRegisteredClaimNames.Iat, now.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture), ClaimValueTypes.Integer64),
            new("scope", scope)
        };
        foreach (var aud in audiences)
        {
            claims.Add(new Claim(JwtRegisteredClaimNames.Aud, aud));
        }

        var jwt = new JwtSecurityToken(
            issuer: "HIS.Web",
            claims: claims,
            notBefore: now.UtcDateTime,
            expires: now.UtcDateTime.AddSeconds(300),
            signingCredentials: credentials);
        return new JwtSecurityTokenHandler { MapInboundClaims = false }.WriteToken(jwt);
    }

    private static HttpResponseMessage JsonResponse(HttpStatusCode statusCode, object payload) =>
        new(statusCode)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };

    private static async Task AssertStatusOkAsync(HttpResponseMessage response, string label)
    {
        if (response.StatusCode == HttpStatusCode.OK)
        {
            return;
        }

        var body = await response.Content.ReadAsStringAsync();
        var snippet = body.Length > 300 ? body[..300] : body;
        Assert.Fail($"{label} expected HTTP 200 OK but got {(int)response.StatusCode} {response.StatusCode}. Body: {snippet}");
    }

    private sealed class ControllableTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        private static readonly TimeZoneInfo VietnamTimeZone = ResolveVietnamTimeZone();

        public override DateTimeOffset GetUtcNow() => utcNow;
        public override TimeZoneInfo LocalTimeZone => VietnamTimeZone;

        private static TimeZoneInfo ResolveVietnamTimeZone()
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById("SE Asia Standard Time");
            }
            catch (TimeZoneNotFoundException)
            {
                return TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");
            }
        }
    }

    private sealed record CapturedUpstreamRequest(HttpMethod Method, string Path, string? AuthScheme, string? AuthToken);

    private sealed class FakeChatbotHandler : HttpMessageHandler
    {
        public ConcurrentQueue<CapturedUpstreamRequest> CapturedRequests { get; } = new();
        public Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? Responder { get; set; }

        public void Reset()
        {
            while (CapturedRequests.TryDequeue(out _)) { }
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CapturedRequests.Enqueue(new CapturedUpstreamRequest(
                request.Method,
                request.RequestUri?.AbsolutePath ?? string.Empty,
                request.Headers.Authorization?.Scheme,
                request.Headers.Authorization?.Parameter));

            if (Responder == null)
            {
                return Task.FromResult(JsonResponse(HttpStatusCode.OK, new
                {
                    answer = "OK",
                    suggested_actions = Array.Empty<object>(),
                    related_document = Array.Empty<object>(),
                    private_data = new { }
                }));
            }

            return Responder(request, cancellationToken);
        }
    }
}
