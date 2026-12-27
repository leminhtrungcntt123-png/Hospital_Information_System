using System.Reflection;
using HIS.BLL.Common;
using HIS.BLL.DTOs;
using HIS.BLL.Options;
using HIS.BLL.Security;
using HIS.BLL.Services;
using HIS.DAL;
using HIS.Domain;
using HIS.WinForms;
using HIS.WinForms.Navigation;
using HIS.WinForms.Pages.NurseClassic;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;

internal static class Program
{
    private const string FixturePassword = "Synthetic-fixture-only-2026!";
    private static readonly TimeProvider Clock = new TestClock();
    private static readonly DateTime Exam = new(2026, 12, 20, 8, 0, 0);
    private static readonly string DbPassword = File.ReadAllText(
        Environment.GetEnvironmentVariable("HIS_CASHIER_AUDIT_PASSWORD_FILE")!).Trim();
    private static readonly string TestDatabase = "cashier_test_" + Guid.NewGuid().ToString("N");

    private sealed class TestClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    [STAThread]
    private static int Main()
    {
        Application.EnableVisualStyles();
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        var run = RunAsync();
        while (!run.IsCompleted)
        {
            Application.DoEvents();
            Thread.Sleep(8);
        }
        return run.GetAwaiter().GetResult();
    }

    private static NpgsqlConnectionStringBuilder Connection(string name) => new()
    {
        Host = "127.0.0.1", Port = 55439, Username = "cashier_audit",
        Password = DbPassword, Database = name
    };

    private static DbContextOptions<AppDbContext> DbOptions(string name) =>
        new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(Connection(name).ConnectionString)
            .UseSnakeCaseNamingConvention().Options;

    private static async Task<int> RunAsync()
    {
        await using var admin = new NpgsqlConnection(Connection("postgres").ConnectionString);
        await admin.OpenAsync();
        // Never reset a pre-existing database, even if its name matches by accident.
        await using var create = new NpgsqlCommand($"CREATE DATABASE {TestDatabase}", admin) { CommandTimeout = 180 };
        await create.ExecuteNonQueryAsync();
        try { return await RunCasesAsync(); }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using var drop = new NpgsqlCommand($"DROP DATABASE {TestDatabase}", admin) { CommandTimeout = 180 };
            await drop.ExecuteNonQueryAsync();
            Console.WriteLine("Test database removed.");
        }
    }

    private static async Task<int> RunCasesAsync()
    {
        await using (var db = new AppDbContext(DbOptions(TestDatabase), Clock))
        {
            await db.Database.MigrateAsync();
            Console.WriteLine("APPLIED | " + string.Join(", ", await db.Database.GetAppliedMigrationsAsync()));
            Check(!(await db.Database.GetPendingMigrationsAsync()).Any(), "Pending migration");
        }
        NpgsqlConnection.ClearAllPools();
        var passed = 0;
        int first = Environment.GetCommandLineArgs().Contains("--extra") ? 37 : 1;
        const int last = 42;
        for (var number = first; number <= last; number++)
        {
            try
            {
                var f = await Fixture.CreateAsync(number);
                await using var db = f.Database;
                var evidence = await CaseAsync(number, f);
                Console.WriteLine($"TC-{number:D2} PASS | {evidence}");
                passed++;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"TC-{number:D2} FAIL | {ex.GetBaseException().Message}");
            }
        }
        int count = last - first + 1;
        Console.WriteLine($"TOTAL={count} PASS={passed} FAIL={count-passed}");
        return passed == count ? 0 : 1;
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static T Good<T>(Result<T> result)
    {
        Check(result.IsSuccess, result.IsSuccess ? "" : result.Error.Code + ": " + result.Error.Message);
        return result.Value!;
    }

    private static void Reject<T>(Result<T> result, string code) =>
        Check(!result.IsSuccess && result.Error.Code == code, $"Expected {code}, got {(result.IsSuccess ? "success" : result.Error.Code)}");

    private static FieldInfo Property(Control c, string key) =>
        c.GetType().GetField(key, BindingFlags.Instance | BindingFlags.NonPublic)!;
    private static T Read<T>(Control c, string key) => (T)Property(c, key).GetValue(c)!;
    private static void Write(Control c, string key, object value) => Property(c, key).SetValue(c, value);
    private static object? Invoke(Control c, string method) =>
        c.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(c, null);
    private static void Select(DataGridView grid, string key, int id)
    {
        grid.Columns.Clear();
        grid.Columns.Add(key,key);
        grid.Rows.Add(new object[]{id});
        grid.CurrentCell = grid.Rows[0].Cells[0];
        grid.Rows[0].Selected = true;
    }

    private sealed record Fixture(AppDbContext Database, DbContextOptions<AppDbContext> Options, int Actor,
        UserSession Session, Appointment A, Appointment B, Appointment C, InpatientAdmission Stay, InpatientAdmission Other)
    {
        internal BillingService Billing => new(Database,Clock,Microsoft.Extensions.Options.Options.Create(
            new BillingOptions { DefaultExamPrice=150_000, ExamFeeServiceId=-1 }));
        internal InpatientService Inpatient => new(Database,Clock);
        internal CashierShiftService Shifts => new(Database,Clock);
        internal NurseCashierPage OutPage()=>new(Billing,Shifts,Actor);
        internal InpatientCashierPage InPage()=>new(Inpatient,Shifts,Actor);
        internal async Task<CashierShiftDto> Open()=>Good(await Shifts.OpenShiftAsync(new(Actor,0,null)));
        internal CheckoutInvoiceRequest Request(Appointment visit, PaymentMethod method = PaymentMethod.Cash) =>
            new(visit.Id,method,method==PaymentMethod.BankTransfer?"TEST-REF":null,null,Actor,RequireCompletedVisit:true);
        internal async Task<int> Collect(decimal amount,bool supplemental=false,PaymentMethod method=PaymentMethod.Cash)
        {
            var result=Good(await Inpatient.RecordInpatientDepositAsync(Actor,new(Stay.Id,amount,method,
                supplemental?"Tạm ứng bổ sung":"Tạm ứng nhập viện",method==PaymentMethod.BankTransfer?"TEST-REF":null,null,Guid.NewGuid())));
            Database.ChangeTracker.Clear();
            return result;
        }
        internal async Task<int> Charge(Appointment visit,PaymentMethod method=PaymentMethod.Cash)
        {
            var result=Good(await Billing.CheckoutInvoiceAsync(Request(visit,method)));
            Database.ChangeTracker.Clear();
            return result;
        }
        internal async Task Discharge(int days=1)
        {
            await Database.InpatientAdmissions.Where(x=>x.Id==Stay.Id).ExecuteUpdateAsync(
                s=>s.SetProperty(x=>x.Status,InpatientAdmissionStatus.Discharged).SetProperty(x=>x.DischargeDate,Exam.AddDays(days).AddHours(-1)));
            Database.ChangeTracker.Clear();
        }
        internal async Task Card(int patient,int from,int to,bool active=true)
        {
            await Database.InsuranceCards.Where(x=>x.PatientId==patient).ExecuteDeleteAsync();
            var day=DateOnly.FromDateTime(Exam);
            Database.InsuranceCards.Add(new InsuranceCard{PatientId=patient,CardNumber=$"FIXTURE-{patient}",IsActive=active,IsRegisteredHere=true,
                InsurancePlan=new InsurancePlan{Name="Fixture 80%",CoveragePct=80,ReferralType=ReferralType.InNetwork},ValidFrom=day.AddDays(from),ValidTo=day.AddDays(to)});
            await Database.SaveChangesAsync();
            Database.ChangeTracker.Clear();
        }
        internal async Task<InpatientDepositSummaryDto> DepositRow()=>(await Inpatient.GetInpatientDepositListAsync(Actor)).Single(x=>x.AdmissionId==Stay.Id);
        internal async Task<InpatientDischargeSettlementItemDto> Preview(bool include=false)=>(await Inpatient.GetDischargeSettlementsAsync(Actor,includeSettled:include)).Single(x=>x.AdmissionId==Stay.Id);

        internal static async Task<Fixture> CreateAsync(int number)
        {
            var options = DbOptions(TestDatabase);
            var db = new AppDbContext(options, Clock);
            // Keep only the migration seed tables. Independent contexts must see real commits.
            await db.Database.ExecuteSqlRawAsync(
                "TRUNCATE accounts, departments, patients, services, medications, insurance_plans, access_logs RESTART IDENTITY CASCADE");
            var cashierRole=await db.Roles.SingleAsync(r=>r.Code=="CASHIER");
            var actor=new Account { Username="ketoan", RoleId=cashierRole.Id, PasswordHash=BCrypt.Net.BCrypt.HashPassword(FixturePassword) };
            var department=new Department{Name="Khoa thử"};
            var doctor=new Doctor{FullName="BS thử", Department=department,
                Account=new Account{Username="doctor",RoleId=(int)RoleId.Doctor,PasswordHash="synthetic"}};
            Appointment CreateVisit(int i)=>new()
            {
                AppointmentCode=$"VISIT-{i}",Patient=new Patient{FullName=$"BN thử {i}",PhoneNumber=$"090000000{i}",
                    NationalId=$"07900000000{i}",DateOfBirth=new(1990,1,1),Allergies=i==1?"Dị ứng kiểm thử":null},
                Department=department,Doctor=doctor,CreatedAt=Exam,UpdatedAt=Exam,StatusId=(int)AppointmentStatusId.Completed
            };
            var a=CreateVisit(1);var b=CreateVisit(2);var c=CreateVisit(3);
            a.MedicalRecord=new MedicalRecord{Doctor=doctor,
                LabOrders=[new LabOrder{Service=new Service{Name="CLS thử",ServiceTypeId=(int)ServiceTypeId.LabTest,Price=100_000}}],
                Prescriptions=[new Prescription{PrescribedDate=DateOnly.FromDateTime(Exam),PrescriptionItems=[new PrescriptionItem{
                    Quantity=2,Medication=new Medication{Name="Thuốc thử",Unit="viên",Price=25_000}}]}]};
            InpatientAdmission Admit(Patient patient,string code)=>new(){AdmissionCode=code,Department=department,Patient=patient,
                AttendingDoctor=doctor,AdmissionDate=Exam,AdmissionReason="Fixture",InitialDiagnosis="Fixture",
                Bed=new InpatientBed{Department=department,RoomNumber="01",BedCode=code,DailyRate=300_000}};
            var stay=Admit(a.Patient,"NT-001");var other=Admit(b.Patient,"NT-002");
            if(number==19)stay.SourceAppointment=a;
            db.AddRange(actor,a,b,c,stay,other);
            if (number is 10 or 11 or 12)
                db.Accounts.Add(new Account { Username = "quota_admin", RoleId = (int)RoleId.Admin, PasswordHash = "fixture" });
            await db.SaveChangesAsync();db.ChangeTracker.Clear();
            Check((await db.Patients.AsNoTracking().SingleAsync(x=>x.Id==a.PatientId)).Allergies=="Dị ứng kiểm thử","Allergies round-trip failed");
            var session=new UserSession();
            session.SignIn(number==4
                ? Good(await new AuthService(db,Clock).LoginAsync(new("ketoan",FixturePassword)))
                : new AuthResponse(actor.Id,"ketoan","CASHIER"));
            return new(db,options,actor.Id,session,a,b,c,stay,other);
        }
    }

    private static (string Text,bool Enabled) T2(Fixture f, InpatientDischargeSettlementItemDto row)
    {
        using var page=f.InPage();
        Write(page,"_settlementList",new List<InpatientDischargeSettlementItemDto>{row});
        Select(Read<DataGridView>(page,"_gridSettlements"),"AdmissionId",row.AdmissionId);
        Invoke(page,"OnSettlementRowSelected");
        return (Read<Label>(page,"_lblT2NetDelta").Text,Read<Button>(page,"_btnSettle").Enabled);
    }

    private static async Task<string> CaseAsync(int n,Fixture f)
    {
        var db=f.Database;
        var shift=n==1?null:await f.Open();
        var qr=new CashierQrService(db,f.Billing,f.Inpatient,Options.Create(new BillingOptions
        {
            BankCode = "MB", BankName = "MB", AccountName = "HIS TEST", AccountNumber = "0000000000"
        }));
        async Task Save(CashierQrPurpose purpose,int id,decimal amount)
        {
            var q=Good(await qr.PrepareAsync(f.Actor,purpose,id,f.A.PatientId,amount));
            var bytes=(byte[])typeof(NurseCashierPage).Assembly.GetType("HIS.WinForms.Pages.NurseClassic.CashierQrAndPrintHelper")!
                .GetMethod("RenderQr",BindingFlags.NonPublic|BindingFlags.Static)!.Invoke(null,[q])!;
            Check(bytes.Length > 100, "Empty QR bitmap");
        }
        var depositRequest = new CreateDepositRequest(f.A.PatientId,f.A.Id,100000,PaymentMethod.Cash,null,null,null,f.Actor);
        var settleRequest = new SettleDischargeRequest(f.A.Id,PaymentMethod.Cash,null,null,f.Actor,RequireCompletedVisit:true);
        switch(n)
        {
            case 1:
                Reject(await f.Billing.CheckoutInvoiceAsync(f.Request(f.A)),"SHIFT_REQUIRED");
                Reject(await f.Inpatient.RecordInpatientDepositAsync(f.Actor,new(f.Stay.Id,100000,PaymentMethod.Cash)),"SHIFT_REQUIRED");
                Check(await db.Payments.CountAsync()==0,"Unexpected payment");return "Hai quầy chặn khi chưa mở ca.";
            case 2:
                using(var outp=f.OutPage())using(var inp=f.InPage())
                {
                    await (Task)Invoke(outp,"LoadShiftAsync")!;
                    await (Task)Invoke(inp,"CheckShiftAsync")!;
                    var outer=Read<Label>(outp,"_lblShiftInfo").Text;var inner=Read<Label>(inp,"_lblShiftBanner").Text;
                    Check(new[]{$"#{shift!.Id}","12:00","ketoan"}.All(x=>outer.Contains(x)&&inner.Contains(x)),outer+" | "+inner);
                    return "Hai banner có mã, giờ mở và tên thu ngân.";
                }
            case 3:
                await f.Charge(f.A);await f.Charge(f.B);
                Check((await f.Shifts.GetCurrentShiftAsync(f.Actor))!.ExpectedCash==450000,"Wrong preview cash");
                var close=Good(await f.Shifts.CloseShiftAsync(new(shift!.Id,f.Actor,445000,null)));
                Check(close.ExpectedCash==450000&&close.CountedCash==445000&&close.Difference==-5000,"Wrong reconciliation");
                Reject(await f.Billing.CheckoutInvoiceAsync(f.Request(f.C)),"SHIFT_REQUIRED");
                return "Dự kiến 450.000đ, đếm 445.000đ, lệch -5.000đ; khóa thu tiếp.";
            case 4:
                var nav=DepartmentNavigationBuilder.BuildGroups(f.Session,null).SelectMany(g=>g.Items).Select(i=>i.Key).Order().ToArray();
                Check(f.Session.RoleCode=="CASHIER"&&f.Session.IsCashierAccount&&
                    f.Session.Permissions.SequenceEqual(new[]{RolePermissions.Cashier})&&
                    nav.SequenceEqual(new[]{"nurse-cashier","nurse-inpatient-cashier"}),$"Wrong CASHIER scope: {string.Join(", ",nav)}");
                var nurse=new Account{Username="nurse_test",RoleId=(int)RoleId.Nurse,PasswordHash="fixture"};
                db.Accounts.Add(nurse);
                await db.SaveChangesAsync();
                var nurseSession=new UserSession();
                nurseSession.SignIn(new AuthResponse(nurse.Id,nurse.Username,"NURSE"));
                var nurseItems=DepartmentNavigationBuilder.BuildGroups(nurseSession,null).SelectMany(g=>g.Items).Select(i=>i.Key).ToList();
                Check(nurseItems.Contains("nurse-reception")&&!nurseItems.Any(key=>key.Contains("cashier")),"Wrong NURSE navigation");
                Reject(await f.Shifts.OpenShiftAsync(new(nurse.Id,0,null)),"FORBIDDEN");
                db.AccessLogs.Add(new AccessLog{AccountId=nurse.Id,EntityName=CashierShiftService.ShiftEntityName,
                    Action=CashierShiftService.ActionOpen,OccurredAt=Exam,Details="{}"});
                await db.SaveChangesAsync();
                Reject(await f.Billing.CheckoutInvoiceAsync(f.Request(f.A) with {CashierAccountId=nurse.Id}),"FORBIDDEN");
                Reject(await f.Billing.CreateDepositAsync(new(f.A.PatientId,f.A.Id,70000,PaymentMethod.Cash,null,null,null,nurse.Id)),"FORBIDDEN");
                Reject(await f.Billing.ProcessPaymentAsync(1,70000,"Cash",null,nurse.Id),"FORBIDDEN");
                Reject(await f.Inpatient.RecordInpatientDepositAsync(nurse.Id,new(f.Stay.Id,70000,PaymentMethod.Cash)),"FORBIDDEN");
                Reject(await f.Inpatient.SettleInpatientDischargeAsync(nurse.Id,new(f.Stay.Id,PaymentMethod.Cash)),"FORBIDDEN");
                Check(await db.Payments.CountAsync()==0,"NURSE created a payment.");
                return "CASHIER chỉ hai màn thu ngân. NURSE có tiếp đón, bị chặn thu tiền dù có ca mở cũ.";
            case 5:
                var bill=Good(await f.Billing.GetInvoiceDetailAsync(f.A.Id));
                Check(bill.Items.Count==3&&bill.TotalAmount==300000&&bill.InsuranceCoveredAmount==0,"Bad charge split");
                var invoiceId=await f.Charge(f.A);
                Check(await db.Invoices.AnyAsync(i=>i.Id==invoiceId&&i.Status==InvoiceStatus.Paid)&&
                    await db.Payments.AnyAsync(p=>p.InvoiceId==invoiceId&&p.Amount==300000&&p.PaymentMethod==PaymentMethod.Cash),"Invalid paid invoice");
                return "Khám + CLS + thuốc 300.000đ, BHYT 0đ, tiền mặt, Paid.";
            case 6:
                await f.Card(f.A.PatientId,0,10);await f.Card(f.B.PatientId,-10,0);
                foreach(var visit in new[]{f.A,f.B})
                {
                    var quote=Good(await f.Billing.GetInvoiceDetailAsync(visit.Id));
                    Check(quote.HasInsurance&&quote.InsuranceCoveredAmount==quote.TotalAmount*.8m&&quote.PatientAmount==quote.TotalAmount*.2m,"Wrong boundary calculation");
                    await f.Charge(visit);
                }
                return "Đúng ngày bắt đầu và kết thúc; hưởng 80%, lưu thu phí.";
            case 7:
                using(var page=f.OutPage())
                {
                    foreach(var (from,to,active,expected) in new[]{(-9,-1,true,"hết hạn"),(1,9,true,"chưa có hiệu lực"),(-9,9,false,"bị khóa")})
                    {
                        await f.Card(f.A.PatientId,from,to,active);
                        var quote=Good(await f.Billing.GetInvoiceDetailAsync(f.A.Id));
                        Check(quote.InsuranceCoveredAmount==0&&quote.PatientAmount==300000&&quote.InsuranceValidity==
                            (from>0?InsuranceCardValidity.NotYetValid:active?InsuranceCardValidity.Expired:InsuranceCardValidity.Inactive),expected);
                        using var bmp = new Bitmap(900,1400);
                        using var graphics = Graphics.FromImage(bmp);
                        typeof(NurseCashierPage).Assembly.GetType("HIS.WinForms.Pages.NurseClassic.CashierQrAndPrintHelper")!
                            .GetMethod("DrawHospitalInvoiceDocument")!.Invoke(null,[graphics,new Rectangle(0,0,900,1400),quote,"test"]);
                    }
                }
                return "Ba trạng thái BHYT, dựng mẫu in, bệnh nhân trả 100%.";
            case 8:
                await f.Charge(f.A);var bank=await f.Charge(f.B,PaymentMethod.BankTransfer);
                var expectedCash=Good(await f.Shifts.CloseShiftAsync(new(shift!.Id,f.Actor,300000,null))).ExpectedCash;
                Check(expectedCash==300000&&await db.Payments.AnyAsync(x=>x.InvoiceId==bank&&x.PaymentMethod==PaymentMethod.BankTransfer),"Wrong bank treatment");
                return "BankTransfer lưu đúng, không vào tiền mặt dự kiến.";
            case 9:
                await f.Charge(f.B);
                foreach(var text in new[]{f.A.AppointmentCode,f.A.Patient.FullName,f.A.Patient.PhoneNumber,f.A.Patient.NationalId!})
                    Check((await f.Billing.GetPendingInvoicesAsync(text,InvoiceStatus.Unpaid)).Single().AppointmentId==f.A.Id,"Wrong search");
                Check((await f.Billing.GetPendingInvoicesAsync(null,InvoiceStatus.Paid)).Single().AppointmentId==f.B.Id&&
                    (await f.Billing.GetPendingInvoicesAsync(null,InvoiceStatus.Unpaid)).All(x=>x.AppointmentId!=f.B.Id),"Wrong filtering");
                return "Tìm mã/tên/SĐT/CCCD và lọc Paid/Unpaid đúng.";
            case 10:
                Good(await f.Inpatient.SaveDepositQuotaAsync((await db.Accounts.SingleAsync(x => x.Username == "quota_admin")).Id,f.Stay.DepartmentId,2000000,800000));await f.Card(f.B.PatientId,-20,20);
                using(var page=f.InPage())
                {
                    Write(page,"_depositList",(await f.Inpatient.GetInpatientDepositListAsync(f.Actor)).ToList());
                    foreach(var (stay,amount) in new[]{(f.Stay.Id,2000000),(f.Other.Id,800000)})
                    {
                        Write(page,"_suppressSelection",true);Select(Read<DataGridView>(page,"_gridDeposits"),"AdmissionId",stay);Write(page,"_suppressSelection",false);
                        await (Task)Invoke(page,"OnDepositRowSelectedAsync")!;
                        Check(Read<NumericUpDown>(page,"_numDepositAmount").Value==amount,"Wrong quota");
                    }
                }
                return "T1 điền 2.000.000đ và 800.000đ theo viện phí/BHYT.";
            case 11:
                Good(await f.Inpatient.SaveDepositQuotaAsync((await db.Accounts.SingleAsync(x => x.Username == "quota_admin")).Id,f.Stay.DepartmentId,2000000,800000));
                var paymentId=await f.Collect(2000000,method:PaymentMethod.BankTransfer);
                var payment=await db.Payments.AsNoTracking().SingleAsync(x=>x.Id==paymentId);
                Check(payment.PaymentType==PaymentType.Deposit&&payment.CashierId==f.Actor&&payment.Note!.Contains("TEST-REF")&&
                    (await f.DepositRow()).DepositStatus=="Đã tạm ứng đủ"&&(await f.Inpatient.GetInpatientDepositHistoryAsync(f.Actor,f.Stay.Id)).Count==1,"Wrong deposit receipt");
                return "Phiếu Deposit, thu ngân/mã tham chiếu đúng, lịch sử và trạng thái đúng.";
            case 12:
                Good(await f.Inpatient.SaveDepositQuotaAsync((await db.Accounts.SingleAsync(x => x.Username == "quota_admin")).Id,f.Stay.DepartmentId,2000000,800000));await f.Collect(1000000);
                Check((await f.DepositRow()).TotalDeposited==1000000,"Wrong initial deposit");
                await f.Collect(1000000,true);
                Check((await f.DepositRow()).TotalDeposited==2000000&&(await f.DepositRow()).DepositStatus=="Đã tạm ứng đủ"&&
                    (await f.Inpatient.GetInpatientDepositHistoryAsync(f.Actor,f.Stay.Id)).Count==2,"Wrong supplemental deposit");
                return "Cộng 2 phiếu thành 2.000.000đ.";
            case 13:
                foreach(var amount in new[]{0,-1}) Reject(await f.Inpatient.RecordInpatientDepositAsync(f.Actor,new(f.Stay.Id,amount,PaymentMethod.Cash)),"VALIDATION_ERROR");
                await f.Discharge();
                Reject(await f.Inpatient.RecordInpatientDepositAsync(f.Actor,new(f.Stay.Id,100,PaymentMethod.Cash)),"ADMISSION_CLOSED");
                Check(await db.Payments.CountAsync()==0,"Invalid request wrote to DB");
                return "0đ, âm và hồ sơ đã xuất viện đều bị chặn.";
            case 14:
                Check((await f.Inpatient.GetDischargeSettlementsAsync(f.Actor)).Count==0,"Active stays visible");
                Reject(await f.Inpatient.SettleInpatientDischargeAsync(f.Actor,new(f.Stay.Id,PaymentMethod.Cash)),"NOT_DISCHARGED");
                await f.Discharge();Check((await f.Preview()).AdmissionId==f.Stay.Id,"Discharged stay missing");
                return "T2 chỉ hiện hồ sơ đã xuất viện.";
            case 15:return await SettleAsync(f,3,500000,400000);
            case 16:return await SettleAsync(f,1,2000000,-1700000);
            case 17:return await SettleAsync(f,1,300000,0);
            case 18:
                await SettleAsync(f,1,300000,0);
                Check((await f.Inpatient.GetDischargeSettlementsAsync(f.Actor)).Count==0&&!T2(f,await f.Preview(true)).Enabled,"Settled button not disabled");
                Reject(await f.Inpatient.SettleInpatientDischargeAsync(f.Actor,new(f.Stay.Id,PaymentMethod.Cash)),"ALREADY_SETTLED");
                return "Nút chốt khóa; BLL trả ALREADY_SETTLED.";
            case 19:
                Good(await f.Billing.CreateDepositAsync(new(f.A.PatientId,f.A.Id,70000,PaymentMethod.Cash,null,null,null,f.Actor)));
                db.ChangeTracker.Clear();var inpatientDeposit=await f.Collect(100000);
                Check((await f.Billing.GetPatientDepositSummaryAsync(f.A.PatientId)).AvailableBalance==70000,"Mixed outpatient balance");
                Reject(await f.Billing.CheckoutInvoiceAsync(f.Request(f.A) with{DepositId=inpatientDeposit,DepositDeductAmount=50000}),"DEPOSIT_NOT_FOUND");
                db.ChangeTracker.Clear();await f.Discharge();
                Check((await f.Preview()).TotalDeposited==100000&&Good(await f.Inpatient.SettleInpatientDischargeAsync(f.Actor,new(f.Stay.Id,PaymentMethod.Cash))).SettledDelta==200000,"Mixed inpatient balance");
                return "Tách 70.000đ ngoại trú với 100.000đ nội trú trên cùng bệnh nhân.";
            case 20:
                var req=new RecordInpatientDepositRequest(f.Stay.Id,100000,PaymentMethod.Cash,OperationId:Guid.NewGuid());
                await using(var other=new AppDbContext(f.Options,Clock))
                {
                    var receipts=await Task.WhenAll(f.Inpatient.RecordInpatientDepositAsync(f.Actor,req),new InpatientService(other,Clock).RecordInpatientDepositAsync(f.Actor,req));
                    Check(Good(receipts[0])==Good(receipts[1])&&await db.Payments.CountAsync()==1,"Double deposit");
                }
                await f.Discharge();
                await using(var other=new AppDbContext(f.Options,Clock))
                {
                    var settlements=await Task.WhenAll(f.Inpatient.SettleInpatientDischargeAsync(f.Actor,new(f.Stay.Id,PaymentMethod.Cash)),new InpatientService(other,Clock).SettleInpatientDischargeAsync(f.Actor,new(f.Stay.Id,PaymentMethod.Cash)));
                    Check(settlements.Count(x=>x.IsSuccess)==1&&settlements.Any(x=>!x.IsSuccess&&x.Error.Code=="ALREADY_SETTLED")&&await db.Payments.CountAsync()==2,"Double settlement");
                }
                return "Hai DbContext đồng thời, một phiếu T1 và một giao dịch T2.";
            case 21:
                await SettleAsync(f,1,200000,100000);
                var logs=await db.AccessLogs.AsNoTracking().Include(x=>x.Account).Where(x=>x.Action=="COLLECT_INPATIENT_DEPOSIT"||x.Action=="SETTLE_INPATIENT_DISCHARGE").ToListAsync();
                Check(logs.Count==2&&logs.All(x=>x.Account?.Username=="ketoan"&&x.Details!.Contains(f.Stay.AdmissionCode))&&
                    logs.Single(x=>x.Action=="COLLECT_INPATIENT_DEPOSIT").Details!.Contains($"{200000:N0}")&&
                    logs.Single(x=>x.Action=="SETTLE_INPATIENT_DISCHARGE").Details!.Contains($"{100000:N0}"),"Missing audit amounts");
                return "Log T1/T2 ghi ketoan, mã đợt và số tiền.";
            case 22:
                await Save(CashierQrPurpose.OutpatientDeposit,f.A.Id,50000);
                Check(!await db.Payments.AnyAsync(),"QR alone posted");
                var dep=new CreateDepositRequest(f.A.PatientId,f.A.Id,50000,PaymentMethod.BankTransfer,null,"OUT-001",null,f.Actor);
                Good(await f.Billing.CreateDepositAsync(dep));
                Reject(await f.Billing.CreateDepositAsync(dep),"DUPLICATE_REFERENCE");
                Good(await f.Billing.CreateDepositAsync(dep with {Amount=75000,ReferenceCode="OUT-002"}));
                await Save(CashierQrPurpose.OutpatientPayment,f.A.Id,175000);
                Reject(await qr.PrepareAsync(f.Actor,CashierQrPurpose.OutpatientPayment,f.A.Id,f.A.PatientId,1),"QUOTE_CHANGED");
                var pay=new SettleDischargeRequest(f.A.Id,PaymentMethod.BankTransfer,"OUT-003",null,f.Actor,RequireCompletedVisit:true,ExpectedPatientAmount:300000,ExpectedDepositBalance:125000);
                Reject(await f.Billing.SettleDischargeAsync(pay with {ExpectedDepositBalance=1}),"QUOTE_CHANGED");
                var result=Good(await f.Billing.SettleDischargeAsync(pay));
                Check(result.AdditionalPaid==175000 && result.DepositDeducted==125000,"Incorrect amount");
                Reject(await qr.PrepareAsync(f.Actor,CashierQrPurpose.OutpatientPayment,f.A.Id,f.A.PatientId,175000),"INVALID_RECORD");
                Reject(await f.Billing.CreateDepositAsync(dep with {ReferenceCode="NEW"}),"NOT_FOUND");
                return "2 deposits, 175000 due, stale/paid/duplicate rejected";
            case 23:
                await Save(CashierQrPurpose.InpatientDeposit,f.Stay.Id,100000);
                await f.Collect(100000,method:PaymentMethod.BankTransfer);
                await f.Discharge();
                await Save(CashierQrPurpose.InpatientSettlement,f.Stay.Id,200000);
                Reject(await qr.PrepareAsync(f.Actor,CashierQrPurpose.InpatientDeposit,f.Stay.Id,f.A.PatientId,1),"INVALID_RECORD");
                Reject(await f.Inpatient.SettleInpatientDischargeAsync(f.Actor,new(f.Stay.Id,PaymentMethod.BankTransfer,ExpectedDelta:1,ReferenceCode:"T2")),"QUOTE_CHANGED");
                Check(!db.ChangeTracker.HasChanges(),"Changes left after stale quote");
                Good(await f.Inpatient.SettleInpatientDischargeAsync(f.Actor,new(f.Stay.Id,PaymentMethod.BankTransfer,ExpectedDelta:200000,ReferenceCode:"T2")));
                Reject(await qr.PrepareAsync(f.Actor,CashierQrPurpose.InpatientSettlement,f.Stay.Id,f.A.PatientId,200000),"INVALID_RECORD");
                Check((await f.Shifts.GetCurrentShiftAsync(f.Actor))!.ExpectedCash==0,"Cash changed");
                return "T1 100000 T2 200000, stale/closed/settled rejected, cash 0";
            case 24:
                foreach(var amount in new[]{0m,-1m,0.2m})
                    Reject(await qr.PrepareAsync(f.Actor,CashierQrPurpose.OutpatientDeposit,f.A.Id,f.A.PatientId,amount),"INVALID_AMOUNT");
                foreach(var patient in new[]{999999,f.B.PatientId})
                    Reject(await qr.PrepareAsync(f.Actor,CashierQrPurpose.OutpatientDeposit,f.A.Id,patient,1),"INVALID_RECORD");
                Reject(await f.Billing.CreateDepositAsync(new(f.B.PatientId,f.A.Id,50000,PaymentMethod.BankTransfer,null,"X",null,f.Actor)),"NOT_FOUND");
                Good(await f.Shifts.CloseShiftAsync(new(shift!.Id,f.Actor,0,null)));
                Reject(await qr.PrepareAsync(f.Actor,CashierQrPurpose.OutpatientDeposit,f.A.Id,f.A.PatientId,50000),"SHIFT_REQUIRED");
                return "Invalid patient, amount, closed shift rejected";
            case 25:
            case 26:
                var pre=n==25?300000:500000;
                await f.Collect(pre);await f.Discharge();
                Reject(await qr.PrepareAsync(f.Actor,CashierQrPurpose.InpatientSettlement,f.Stay.Id,f.A.PatientId,1),"INVALID_AMOUNT");
                Good(await f.Billing.CreateDepositAsync(new(f.A.PatientId,f.A.Id,pre,PaymentMethod.Cash,null,null,null,f.Actor)));
                Reject(await qr.PrepareAsync(f.Actor,CashierQrPurpose.OutpatientPayment,f.A.Id,f.A.PatientId,1),"INVALID_AMOUNT");
                var final=Good(await f.Billing.SettleDischargeAsync(new(f.A.Id,PaymentMethod.Cash,null,null,f.Actor)));
                Check(final.RefundedToPatient==pre-300000,"Refund");
                return "No QR on zero or refund";
            case 27:
                await db.Appointments.Where(a=>a.Id==f.B.Id).ExecuteUpdateAsync(x=>x.SetProperty(a=>a.PatientId,f.A.PatientId));
                var operation=new CreateDepositRequest(f.A.PatientId,f.A.Id,50000,PaymentMethod.BankTransfer,null,"REF-777",null,f.Actor);
                await using(var parallel=new AppDbContext(f.Options,Clock))
                {
                    var attempts=await Task.WhenAll(f.Billing.CreateDepositAsync(operation),new BillingService(parallel,Clock).CreateDepositAsync(operation));
                    Check(attempts.Count(x=>x.IsSuccess)==1 && attempts.Any(x=>x.Error.Code=="DUPLICATE_REFERENCE"),"Duplicate deposit race");
                }
                Check(Good(await f.Billing.GetInvoiceDetailAsync(f.B.Id)).AvailableDepositBalance==0,"Mixed visits");
                Reject(await f.Inpatient.RecordInpatientDepositAsync(f.Actor,new(f.Stay.Id,50000,PaymentMethod.BankTransfer,ReferenceCode:"ref-777")),"DUPLICATE_REFERENCE");
                return "Concurrent duplicate, cross-visit and cross-desk protection";
            case 28:
                using(var owner=new Form())
                using(var timer=new System.Windows.Forms.Timer { Interval=100 })
                {
                    var modal = typeof(NurseCashierPage).Assembly.GetType("HIS.WinForms.Pages.NurseClassic.CashierQrAndPrintHelper")!
                        .GetMethod("ConfirmTransferAsync",BindingFlags.NonPublic|BindingFlags.Static)!;
                    bool rendered=false;
                    timer.Tick += (_,_)=>{
                        var form=Application.OpenForms.Cast<Form>().FirstOrDefault(w=>w.Text.StartsWith("VietQR"));
                        if(form==null)return;
                        timer.Stop();
                        var controls=form.Controls.OfType<TableLayoutPanel>().Single();
                        var button=controls.Controls.OfType<FlowLayoutPanel>().Single().Controls.OfType<Button>().First();
                        var box=controls.Controls.OfType<Panel>().SelectMany(c=>c.Controls.OfType<PictureBox>()).Single();
                        rendered=box.Image!=null&&!button.Enabled && form.ClientRectangle.Contains(controls.Bounds) && box.Width>=box.Image.Width && box.Height>=box.Image.Height;
                        using var shot=new Bitmap(form.Width,form.Height);
                        form.DrawToBitmap(shot,new Rectangle(Point.Empty,form.Size));
                        form.Close();
                    };
                    timer.Start();
                    var answer=await (Task<string?>)modal.Invoke(null,[owner,qr,f.Actor,CashierQrPurpose.OutpatientPayment,f.A.Id,f.A.PatientId,300000m,"QA",null])!;
                    timer.Stop();
                    Check(answer==null && rendered && !await db.Payments.AnyAsync(),"Modal cancel or layout");
                }
                return "WinForms QR rendered, confirm disabled, cancel posts no payment";
            case 29:
            {
                await db.LabOrders.ExecuteUpdateAsync(x=>x.SetProperty(a=>a.Status,LabOrderStatus.NotPerformed).SetProperty(a=>a.NotPerformedReason,"QA"));
                var d=Good(await f.Billing.GetInvoiceDetailAsync(f.A.Id));
                var paid=Good(await f.Billing.SettleDischargeAsync(settleRequest));
                Check(paid.AdditionalPaid==200000,$"NotPerformed 100000: expected 200000, quote {d.PatientAmount}, collected {paid.AdditionalPaid}");
                return "Excluded unperformed order";
            }
            case 30:
            {
                Good(await f.Billing.SettleDischargeAsync(settleRequest));
                await db.Medications.ExecuteUpdateAsync(x=>x.SetProperty(a=>a.Price,50000m));
                db.ChangeTracker.Clear();
                var d=Good(await f.Billing.GetInvoiceDetailAsync(f.A.Id));
                Check(d.TotalAmount==d.Items.Sum(x=>x.Total),$"Reprint: saved {d.TotalAmount}, lines {d.Items.Sum(x=>x.Total)}");
                return "Reprint unchanged";
            }
            case 31:
            {
                var slip=Good(await f.Billing.CreateDepositAsync(depositRequest));
                var refund=new RefundDepositRequest(slip.Id,100000,"QA",PaymentMethod.Cash,null,f.Actor);
                await using var other=new AppDbContext(f.Options,Clock);
                Good(await new BillingService(other,Clock).RefundDepositAsync(refund));
                var duplicate=await f.Billing.RefundDepositAsync(refund);
                var sum=await db.Payments.AsNoTracking().Where(x=>x.PaymentType==PaymentType.Refund).SumAsync(x=>x.Amount);
                Check(!duplicate.IsSuccess&&sum==100000,$"Deposit 100000, two contexts refunded {sum}");
                return "No duplicate refund";
            }
            case 32:
            {
                await f.Collect(500000);await f.Discharge();
                var r=await f.Inpatient.SettleInpatientDischargeAsync(f.Actor,new(f.Stay.Id,PaymentMethod.BankTransfer,ExpectedDelta:-200000));
                Check(!r.IsSuccess,$"Bank refund without reference accepted, refund rows {await db.Payments.CountAsync(x=>x.PaymentType==PaymentType.Refund)}");
                return "Missing reference blocked";
            }
            case 33:
            {
                await f.Collect(100000);
                Good(await f.Inpatient.DischargePatientAsync(f.A.Doctor!.AccountId,new(f.Stay.Id,"Ổn định","Hoàn thành điều trị",Exam.AddHours(23))));
                await db.InpatientBeds.ExecuteUpdateAsync(x=>x.SetProperty(b=>b.DailyRate,400000m));
                db.ChangeTracker.Clear();
                var row=await f.Preview();
                var r=await f.Inpatient.SettleInpatientDischargeAsync(f.Actor,new(f.Stay.Id,PaymentMethod.Cash,ExpectedDelta:row.NetPayableOrRefund));
                Check(r.IsSuccess,$"After rate change 300k to 400k, refreshed due {row.NetPayableOrRefund}, commit {r.Error.Code}");
                return "Consistent bed price";
            }
            case 34:
            {
                await using var other=new AppDbContext(f.Options,Clock);
                Good(await new CashierShiftService(other,Clock).CloseShiftAsync(new(shift!.Id,f.Actor,0,null)));
                var duplicate=await f.Shifts.CloseShiftAsync(new(shift.Id,f.Actor,100000,null));
                Check(!duplicate.IsSuccess,$"Second close succeeded, counted {duplicate.Value?.CountedCash}");
                return "Second close rejected";
            }
            case 35:
            {
                Good(await f.Billing.CreateDepositAsync(depositRequest with {Amount=300000}));
                await db.Invoices.ExecuteUpdateAsync(x=>x.SetProperty(i=>i.CreatedAt,Exam));
                db.ChangeTracker.Clear();
                var paid=Good(await f.Billing.SettleDischargeAsync(settleRequest));
                var d=Good(await f.Billing.GetInvoiceDetailAsync(f.A.Id));
                Check(d.PaidAt==paid.SettledAt && d.CashierName=="ketoan",$"Exact offset: settled {paid.SettledAt:s}, receipt time {d.PaidAt:s}, cashier {d.CashierName??"null"}");
                return "Correct receipt time and cashier";
            }
            case 36:
            {
                Good(await f.Billing.CreateDepositAsync(depositRequest));
                await using var other=new AppDbContext(f.Options,Clock);
                var service=new BillingService(other,Clock,Options.Create(new BillingOptions{DefaultExamPrice=150000,ExamFeeServiceId=-1}));
                Good(await service.SettleDischargeAsync(settleRequest));
                var slip=await f.Billing.RefundDepositAsync(new((await db.Payments.SingleAsync(p=>p.PaymentType==PaymentType.Deposit)).Id,100000,"QA",PaymentMethod.Cash,null,f.Actor));
                Check(!slip.IsSuccess,"Refunded 100000 after full deduction at another desk");
                return "Used deposit locked";
            }
            case 37:
            {
                var request = depositRequest with { OperationId = Guid.NewGuid() };
                var slip = Good(await f.Billing.CreateDepositAsync(request));
                Reject(await f.Billing.CreateDepositAsync(request), "ALREADY_RECORDED");
                var partial = new RefundDepositRequest(slip.Id, 25000, "QA", PaymentMethod.BankTransfer, "BANK-01", f.Actor, Guid.NewGuid());
                Good(await f.Billing.RefundDepositAsync(partial));
                Reject(await f.Billing.RefundDepositAsync(partial), "ALREADY_RECORDED");
                Reject(await f.Billing.RefundDepositAsync(partial with { OperationId = Guid.NewGuid() }), "DUPLICATE_REFERENCE");
                Check((await f.Billing.GetPatientDepositSummaryAsync(f.A.PatientId)).AvailableBalance == 75000, "Wrong partial balance");
                Check((await f.Shifts.GetCurrentShiftAsync(f.Actor))!.ExpectedCash == 100000, "Transfer changed cash");
                return "Partial refund and retry";
            }
            case 38:
            {
                await f.Collect(500000);
                await f.Discharge();
                Good(await f.Inpatient.SettleInpatientDischargeAsync(f.Actor, new(f.Stay.Id, PaymentMethod.BankTransfer,
                    ExpectedDelta: -200000, ReferenceCode: "RETURN-123")));
                var row = await f.Preview(true);
                Check(row.CashierName == "ketoan" && row.SettledAt != null && row.NetPayableOrRefund == -200000, "Missing T2 data");
                Check(await db.Payments.AnyAsync(p => p.PaymentType == PaymentType.Refund && p.ReceiptEmail == "#REF=RETURN-123#"), "Missing reference");
                var display = T2(f, row);
                Check(!display.Enabled && display.Item1.Contains("ĐÃ HOÀN TRẢ") && display.Item1.Contains("ketoan"), "Misleading paid status");
                return "Bank refund and T2 reprint data";
            }
            case 39:
            {
                var slip = Good(await f.Billing.CreateDepositAsync(depositRequest));
                var refund = new RefundDepositRequest(slip.Id, 100000, "QA", PaymentMethod.Cash, null, f.Actor);
                await using var other = new AppDbContext(f.Options, Clock);
                var results = await Task.WhenAll(f.Billing.RefundDepositAsync(refund), new BillingService(other, Clock).RefundDepositAsync(refund));
                Check(results.Count(r => r.IsSuccess) == 1 && await db.Payments.CountAsync(p => p.PaymentType == PaymentType.Refund) == 1, "Duplicate refund");
                return "Concurrent refunds";
            }
            case 40:
            {
                var slip = Good(await f.Billing.CreateDepositAsync(depositRequest));
                await using var other = new AppDbContext(f.Options, Clock);
                var refund = new BillingService(other, Clock).RefundDepositAsync(new(slip.Id, 100000, "QA", PaymentMethod.Cash, null, f.Actor));
                var settle = f.Billing.SettleDischargeAsync(settleRequest with { ExpectedDepositBalance = 100000 });
                await Task.WhenAll(refund, settle);
                Check(refund.Result.IsSuccess != settle.Result.IsSuccess, "Refund and offset should conflict");
                Check((await f.Billing.GetPatientDepositSummaryAsync(f.A.PatientId)).AvailableBalance == 0, "Residual credit");
                return "Refund vs settlement";
            }
            case 41:
            {
                await using var other = new AppDbContext(f.Options, Clock);
                var charge = f.Billing.CreateDepositAsync(depositRequest);
                var closeShift = new CashierShiftService(other, Clock).CloseShiftAsync(new(shift!.Id, f.Actor, 0, null));
                await Task.WhenAll(charge, closeShift);
                Check(Good(closeShift.Result).ExpectedCash == (charge.Result.IsSuccess ? 100000 : 0), "Shift totals diverged");
                return "Collect vs close";
            }
            case 42:
            {
                await using var other = new AppDbContext(f.Options, Clock);
                var closeShift = new CloseShiftRequest(shift!.Id, f.Actor, 0, null);
                var results = await Task.WhenAll(f.Shifts.CloseShiftAsync(closeShift), new CashierShiftService(other, Clock).CloseShiftAsync(closeShift));
                Check(results.Count(r => r.IsSuccess) == 1 && results.Any(r => !r.IsSuccess && r.Error.Code == "ALREADY_CLOSED"), "Duplicate close");
                return "Concurrent closes";
            }
            default: throw new ArgumentOutOfRangeException(nameof(n));
        }
    }

    private static async Task<string> SettleAsync(Fixture f,int days,int amount,int delta)
    {
        var id=await f.Collect(amount);
        await f.Discharge(days);
        var row=await f.Preview();
        var (text,enabled)=T2(f,row);
        Check(row.DaysStayed==days&&row.NetPayableOrRefund==delta&&enabled&&text.Contains(delta>0?"THU THÊM":delta<0?"HOÀN TRẢ":"Đã đủ"),text);
        var result=Good(await f.Inpatient.SettleInpatientDischargeAsync(f.Actor,new(f.Stay.Id,PaymentMethod.Cash)));
        Check(result.SettledDelta==Math.Abs(delta)&&result.IsRefund==(delta<0),"Wrong settlement");
        var invoice=await f.Database.Payments.AsNoTracking().Where(p=>p.Id==id).Select(p=>p.Invoice).SingleAsync();
        var rows=await f.Database.Payments.Where(p=>p.InvoiceId==invoice.Id&&p.PaymentType!=PaymentType.Deposit).ToListAsync();
        Check(invoice.Status==InvoiceStatus.Paid&&(delta==0?rows.Count==0:rows.Count==1&&rows[0].Amount==Math.Abs(delta)&&rows[0].PaymentType==(delta<0?PaymentType.Refund:PaymentType.Payment)),"Wrong saved settlement");
        return text+" · Paid.";
    }
}
