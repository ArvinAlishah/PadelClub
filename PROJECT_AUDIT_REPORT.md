# گزارش جامع بررسی فنی، دیباگ و معماری پروژه

> **محدوده و روش بررسی:** این گزارش حاصل بررسی استاتیک کامل سورس‌کد پروژه `PadelClub` (ASP.NET Core / .NET 10 / EF Core / SQL Server + تست‌های SQLite) در حالت Read-Only است. هیچ فایل سورس‌کدی تغییر داده نشده است. در محیط اجرای این بررسی، **.NET SDK نصب نبود**؛ بنابراین دستور `dotnet build` و `dotnet test` اجرا نشد و نتایج این گزارش صرفاً مبتنی بر تحلیل کد، کانفیگ و الگوهای پیاده‌سازی است.

---

## وضعیت نهایی رفع مشکلات (Final Resolution Status)

**به‌روزرسانی ۲۰۲۶-۱۲-۱۶:** موارد 🔴 بحرانی (C1 تا C9)، تمام موارد 🟡 متوسط (M1 تا M13) و مورد 🟢 پیشنهادی S1 رفع و پیاده‌سازی شده‌اند. تست‌ها با `dotnet test` اجرا شدند: ۴۵ تست موفق، ۲ تست Skip از قبل موجود (وابسته به SQL Server)، ۰ تست ناموفق.

| دسته | وضعیت | توضیح خلاصه |
|---|---|---|
| 🔴 C1–C9 | ✅ رفع شده | اعتبارسنجی JWT Secret از محیط، Fail-fast و جداسازی Sandbox/Development، اصلاح تأیید Mixed Payment، جداسازی HTTP از Transaction و Idempotency بازپرداخت، Persist-first کیف پول، محدودسازی اقدامات SuperAdmin، Migration اولیه EF Core، سرویس فایل‌های `/uploads` |
| 🟡 M1–M13 | ✅ رفع شده | Rate Limit بر اساس IP و Forwarded Headers، CORS Policy، پاک‌سازی MatchId در لغو، جلوگیری از پرداخت فعال تکراری، تراکنش Serializable در Respond/Withdraw، قفل و تراکنش Workerها، کش ActiveUserCache، اصلاح خطای آپلود، بهینه‌سازی Queryهای Slot/Player، بازپرداخت جزئی با رهگیری مبلغ و Idempotency Key، حذف csproj زائد، استخراج منطق Matches/Bookings به سرویس و استفاده از `TimeProvider` |
| 🟢 S1 | ✅ رفع شده | یکسان‌سازی پاسخ خطای Validation با `ApiBehaviorOptions.InvalidModelStateResponseFactory` و قالب `ProblemDetails` شامل `code: VALIDATION_ERROR` و `details` |
| 🟢 S2–S8 | ⏳ باقی‌مانده | موارد پیشنهادی تکمیلی (OpenAPI، Structured Logging/Tracing، CI، تست Integration روی SQL Server، Outbox، Object Storage، OTP و Pagination) توسط درخواست‌های فعلی هدف‌گذاری نشده‌اند |

---

## ۱. خلاصه وضعیت (Executive Summary)

**آمار کلی مشکلات شناسایی‌شده: ۳۰ مورد**

| شدت | تعداد | شناسه‌ها |
|---|---|---|
| 🔴 بحرانی (Critical) | ۹ | C1 تا C9 |
| 🟡 متوسط (Medium) | ۱۳ | M1 تا M13 |
| 🟢 پیشنهادی (Low / Improvement) | ۸ | S1 تا S8 |

**جمع‌بندی وضعیت:**
معماری دامنه‌ای پروژه (رزرو اسلات با قفل Serializable، کیف پول با Ledger و IdempotencyKey، Snapshot قیمت، سیاست‌های دسترسی مبتنی بر Role/Policy و مدل‌سازی تورنمنت و مچ) از نظر طراحی دامنه‌ای قوی و بالغ است. با این حال، لایه‌های **Configuration/Deployment**، **Payment Reconciliation**، **Migration پایگاه‌داده** و چند مسیر **Authorize/Concurrency** دارای حفره‌های بحرانی هستند؛ به‌ویژه `Jwt:Secret` پیش‌فرض در مخزن، پیش‌فرض بودن درگاه `Sandbox` در Production، تأیید رزرو پیش از تسویه بخش Gateway در پرداخت ترکیبی، نبود Migrations و نبود سرویس Static برای فایل‌های آپلودی. پیش از هر استقرار واقعی، رفع ۹ مورد بحرانی ضروری است.

---

## ۲. نتایج دیباگ و ریشه‌یابی خطاها (Debug Findings)

### 🔴 C1 — راز JWT پیش‌فرض و شناخته‌شده در فایل کانفیگ مخزن

- **رفتار فعلی:** اپلیکیشن با `Jwt:Secret = "YourSuperSecretKeyMustBeAtLeast32BytesLong!"` در `appsettings.json:13` بوت می‌شود. این مقدار شرط طول ۳۲ بایت را پاس می‌کند و در Production هم اعمال می‌شود. هر کسی با دسترسی به مخزن می‌تواند توکن JWT با نقش `SuperAdmin` جعل کند (Full Authentication Bypass).
- **علت ریشه‌ای:** `PadelClub/appsettings.json:13` (مقدار ثابت commit‌شده) و `PadelClub/Program.cs:37-43` (فقط طول Secret را بررسی می‌کند، نه اینکه مقدار پیش‌فرض/نمونه باشد).
- **کد پیشنهادی برای رفع:**

```json
// appsettings.json — حذف Secret از مخزن
"Jwt": { "Issuer": "PadelClub", "Audience": "PadelClubUsers" }
```

```csharp
// Program.cs
var jwtSecret = config["Jwt:Secret"]
    ?? Environment.GetEnvironmentVariable("JWT_SECRET")
    ?? throw new InvalidOperationException("Jwt:Secret is not configured");
if (Encoding.UTF8.GetByteCount(jwtSecret) < 32 || jwtSecret.Contains("YourSuperSecret"))
    throw new InvalidOperationException("Jwt:Secret must be a strong, non-default value");
builder.Services.Configure<JwtOptions>(o => o.Secret = jwtSecret);
```

  سپس Secret قبلی rotate شود تا توکن‌های جعل‌شده بی‌اعتبار شوند.
- **روش پیشگیری:** Secret فقط از Environment Variable یا Vault (`{{vault.JWT_SECRET}}`) خوانده شود؛ افزودن Secret Scanner در CI و تست boot در محیط Production-profile که مقدار پیش‌فرض را رد کند.

---

### 🔴 C2 — پیش‌فرض بودن درگاه پرداخت Sandbox و خالی بودن تنظیمات پرداخت

- **رفتار فعلی:** در `appsettings.json:18` مقدار `"Payment": { "Gateway": "Sandbox" }` قرار دارد و `MerchantId`، `CallbackUrl` و `FrontendResultUrl` تعریف نشده‌اند (پیش‌فرض خالی در `PaymentOptions`). در `Program.cs:78-81` هر مقداری غیر از رشته دقیق `"Zarinpal"` به `SandboxGateway` می‌رسد. همچنین `SandboxGateway.VerifyAsync` هر authority با پیشوند `SANDBOX-` را موفق اعلام می‌کند و آدرس بازگشت آن مستقیماً Callback با `Status=OK` است. نتیجه: در Production به‌صورت پیش‌فرض **پرداخت‌ها بدون انتقال پول تأیید می‌شوند** و `FrontendResultUrl` خالی باعث Redirect به آدرس نسبی/اشتباه می‌شود.
- **علت ریشه‌ای:** `PadelClub/Program.cs:77-81`؛ `PadelClub/appsettings.json:18`؛ `PadelClub/Services/Payments/PaymentServices.cs:10-18, 33-46` (Sandbox).
- **کد پیشنهادی برای رفع:**

```csharp
// Program.cs
var payment = config.GetSection("Payment").Get<PaymentOptions>() ?? new PaymentOptions();
if (!builder.Environment.IsDevelopment())
{
    if (payment.Gateway != "Zarinpal")
        throw new InvalidOperationException("Payment:Gateway must be Zarinpal in production");
    if (string.IsNullOrWhiteSpace(payment.MerchantId) ||
        !Uri.TryCreate(payment.CallbackUrl, UriKind.Absolute, out _) ||
        !Uri.TryCreate(payment.FrontendResultUrl, UriKind.Absolute, out _))
        throw new InvalidOperationException("Payment configuration is incomplete");
}
builder.Services.AddScoped<IPaymentGateway>(sp =>
    payment.Gateway == "Zarinpal" ? sp.GetRequiredService<ZarinpalGateway>() : new SandboxGateway());
```

  و انتقال `"Gateway": "Sandbox"` به `appsettings.Development.json` (فقط Development).
- **روش پیشگیری:** Validation اجباری تنظیمات در Startup (Options Validation with `ValidateOnStart`) و Smoke Test پرداخت در محیط Staging با درگاه Sandbox زرین‌پال. همچنین `SandboxGateway` تنها با `IHostEnvironment.IsDevelopment()` قابل ثبت باشد.

---

### 🔴 C3 — تأیید رزرو در پرداخت ترکیبی (Mixed) پیش از تسویه بخش درگاه

- **رفتار فعلی:** در `BookingService.PayAsync` برای `PaymentMethod.Mixed` بخشی از مبلغ از کیف پول کسر و به‌صورت `Payment` با وضعیت `Successful` ثبت می‌شود؛ سپس پیش از Redirect کاربر به درگاه و بدون منتظر ماندن برای Callback، متد `ApplyParticipantPaid` با `paid + paidNow` صدا زده می‌شود (`BookingService.cs:319-325`). همراه با شرط تأیید `paidTotal >= booking.MinimumRequiredPayment` (`BookingService.cs:506-523`، خط 515)، اگر بخش کیف پول ≥ حداقل پرداخت باشد، رزرو همان لحظه `Confirmed` می‌شود در حالی که بخش Gateway هنوز `Pending` است. کاربر می‌تواند بدون پرداخت بخش Gateway، رزرو تأییدشده را نگه دارد (تصاحب اسلات و ضرر مالی).
- **علت ریشه‌ای:** `PadelClub/Services/Bookings/BookingService.cs:294-331` (فراخوانی `ApplyParticipantPaid` در خط 325 بدون در نظر گرفتن `plan.Value.Gateway`)، و `BookingService.cs:506-523`.
- **کد پیشنهادی برای رفع:** تأیید رزرو فقط زمانی که مبلغ پرداخت‌شده واقعی (بدون Gateway در انتظار) کافی است، یا پس از Callback:

```csharp
// PayAsync — بعد از ایجاد Payment های Pending و درخواست درگاه
if (paidNow > 0 && plan.Value.Gateway == 0)
{
    ApplyParticipantPaid(booking, participant, paid + paidNow, userId, now);
}
else if (paidNow > 0)
{
    // فقط وضعیت PartiallyPaid؛ Confirmation در OnBookingPaymentVerifiedAsync
    participant.Status = BookingParticipantStatus.PartiallyPaid;
}
```

  در `ApplyParticipantPaid` نیز مبلغ `Successful` را از دیتابیس با `SumAsync` حساب کند و فقط پس از تأیید هر دو بخش، `Confirmed` شود (در حال حاضر `OnBookingPaymentVerifiedAsync` این کار را برای بخش Gateway انجام می‌دهد).
- **روش پیشگیری:** تست یکپارچه سناریوی Mixed با `MinimumRequiredPayment < WalletAmount` که انتظار دارد رزرو تا پایان Verify در وضعیت `PendingPayment` بماند.

---

### 🔴 C4 — نبود Reconcile برای پرداخت‌های نامشخص (خطای شبکه در Verify)

- **رفتار فعلی:** در `ZarinpalGateway.VerifyAsync` هنگام `HttpRequestException/TaskCanceledException/JsonException` مقدار `Error = "NETWORK"` برگردانده می‌شود (`PaymentServices.cs:113-117`). در `PaymentsController.PaymentCallback` این حالت `Pending` باقی می‌ماند (فقط حالت‌های غیر NETWORK به `Failed` تبدیل می‌شوند: خطوط 35-41، 46-53، 58-65). اما هیچ Worker یا Job برای Reconcile وجود ندارد؛ `HoldExpiryWorker` فقط `ExpireStaleAsync` را اجرا می‌کند و رزرو پس از پایان Hold منقضی می‌شود. در نتیجه کاربری که پول را پرداخت کرده ولی Verify با خطای شبکه مواجه شده، رزرو از دست می‌دهد و پول تا زمانی که Callback دیگری بیاید بلوکه می‌ماند.
- **علت ریشه‌ای:** کامنت `// ... تا Reconcile شود` در `PaymentServices.cs:115` بدون پیاده‌سازی؛ `PaymentsController.cs:35-65`؛ نبود Job در `HoldExpiryWorker.cs:10-34` یا سرویس مشابه.
- **کد پیشنهادی برای رفع:** افزودن Worker دوره‌ای (هر ۱-۲ دقیقه) که Paymentهای `Pending` قدیمی‌تر از مثلاً ۲ دقیقه را با `VerifyAsync` دوباره بررسی کند و مطابق Callback عمل کند:

```csharp
public async Task ReconcilePendingAsync(CancellationToken ct)
{
    var cutoff = DateTime.UtcNow.AddMinutes(-2);
    var pending = await _db.Payments
        .Where(p => p.Status == PaymentStatus.Pending && p.CreatedAt < cutoff && p.Authority != null)
        .Take(100).ToListAsync(ct);
    foreach (var p in pending)
    {
        var v = await _gateway.VerifyAsync(p.Authority!, p.Amount, ct);
        if (v.Error == "NETWORK") continue;
        if (v.Success) await _bookings.OnBookingPaymentVerifiedAsync(p, v.RefId, ct);
        else p.Status = PaymentStatus.Failed;
    }
    await _db.SaveChangesAsync(ct);
}
```

  همین منطق برای `MatchPayments`، `WalletTopUps` و `Orders` هم اجرا شود.
- **روش پیشگیری:** مانیتورینگ تعداد Paymentهای `Pending` قدیمی‌تر از ۱۰ دقیقه و Alert روی آن؛ تست شبیه‌سازی Timeout درگاه و سپس Reconcile.

---

### 🔴 C5 — درخواست درگاه شارژ کیف پول پیش از ثبت رکورد TopUp در دیتابیس

- **رفتار فعلی:** در `WalletController.TopUp` ابتدا `_payments.RequestAsync(...)` فراخوانی می‌شود (`WalletController.cs:49`) و تنها پس از موفقیت آن، رکورد `WalletTopUp` ساخته و `SaveChangesAsync` اجرا می‌شود (خطوط 52-58). اگر در فاصله بین این دو، `SaveChangesAsync` با خطا مواجه شود یا Callback درخواست Verification زودتر برسد، `Authority` در دیتابیس وجود ندارد؛ در Callback هیچ TopUp-ای پیدا نمی‌شود و مبلغ پرداختی کاربر هرگز به کیف پول اضافه نمی‌شود (پول از دست رفته).
- **علت ریشه‌ای:** `PadelClub/Controllers/WalletController.cs:46-59`.
- **کد پیشنهادی برای رفع:** ابتدا رکورد Pending بسازید، سپس Authority را درج و به‌روزرسانی کنید (یا حداقل TopUp را پیش از RequestAsync با Authority موقت ذخیره کنید):

```csharp
var topUp = new WalletTopUp { WalletId = wallet.Id, Amount = dto.Amount, Status = TopUpStatus.Pending, CreatedAt = DateTime.UtcNow };
Db.WalletTopUps.Add(topUp);
await Db.SaveChangesAsync(ct);

var req = await _payments.RequestAsync(dto.Amount, "شارژ کیف پول", ct);
if (!req.Success) { topUp.Status = TopUpStatus.Failed; await Db.SaveChangesAsync(ct); return Error(502, "GATEWAY_ERROR", ...); }
topUp.Authority = req.Authority;
topUp.Gateway = _payments.GatewayName;
await Db.SaveChangesAsync(ct);
return new TopUpResultDto(topUp.Id, req.PaymentUrl!);
```

- **روش پیشگیری:** الگوی "Persist-first, then call external gateway" برای همه جریان‌های پرداخت (TopUp، Order، Booking همگام شوند) و تست شکست `SaveChanges` بعد از Request با InMemory/Interception.

---

### 🔴 C6 — فراخوانی HTTP به درگاه داخل Transaction با IsolationLevel.Serializable

- **رفتار فعلی:** در `PayAsync` (`BookingService.cs:294-302`)، `PayMatchShareAsync` (`BookingService.cs:340-405`) و `PaymentsController` Callback (خطوط 32-42، 46-53، 58-65) درخواست به درگاه زرین‌پال (با Timeout ۱۵ ثانیه در `PaymentServices.cs:58`) **داخل تراکنش Serializable** انجام می‌شود. این کار Connection و Lockهای ردیف/بازه را برای مدت پاسخ‌دهی شبکه نگه می‌دارد، باعث Deadlock و Timeout در بار همزمان می‌شود و در سناریوی کندی درگاه، ظرفیت Pool را اشغال می‌کند. در Callback نیز تراکنش تا پایان HTTP باز است و رکورد Payment/Ledger قفل می‌ماند.
- **علت ریشه‌ای:** `PadelClub/Services/Bookings/BookingService.cs:294-318, 340-411`؛ `PadelClub/Controllers/PaymentsController.cs:32-65`؛ `PadelClub/Services/Payments/PaymentServices.cs:54-58`.
- **کد پیشنهادی برای رفع:** تراکنش فقط برای بخش دیتابیس: ابتدا با یک تراکنش کوتاه رکورد Pending/کسر کیف پول را Commit کنید، سپس Request/Verify درگاه را **بیرون از تراکنش** انجام دهید و در تراکنش دوم نتیجه را اعمال کنید (با IdempotencyKey و بازخوانی وضعیت). برای Sample:

```csharp
// مرحله 1: قفل و ثبت Pending (تراکنش کوتاه)
await using (var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct))
{
    // validate, debit wallet, insert Payment(Pending) / MatchPayment(Pending)
    await _db.SaveChangesAsync(ct);
    await tx.CommitAsync(ct);
}
// مرحله 2: تماس بیرون از تراکنش
var req = await _payments.RequestAsync(gatewayAmount, description, ct);
// مرحله 3: به‌روزرسانی PaymentUrl/Authority در تراکنش کوتاه جدید یا در صورت خطا rollback دستی
```

- **روش پیشگیری:** قانون "هیچ فراخوانی شبکه‌ای داخل DbTransaction" در Code Review؛ تست بار با تأخیر مصنوعی درگاه؛ استفاده از Outbox برای Callback و Reconcile.

---

### 🔴 C7 — نبود Migration و مسیر ایجاد Schema + Connection String هاردکدشده ویندوزی

- **رفتار فعلی:** پوشه `Migrations` وجود ندارد، در `Program.cs` هیچ `Database.Migrate()` یا `EnsureCreated()` صدا زده نمی‌شود، و تنها Connection String موجود در `appsettings.json:3` عبارت `server=.;Database=PadelClub;Trusted_Connection=true;TrustServerCertificate=true` است (SQL Server با Windows Authentication). روی محیط واقعی/Linux/Docker/CI این Connection کار نمی‌کند و اساساً Schema ایجاد نمی‌شود؛ اپلیکیشن با خطای "Invalid object name" در اولین Query مواجه خواهد شد. تست‌ها نیز SQLite با `EnsureCreated` در `TestDb.cs` استفاده می‌کنند و Schema واقعی SQL Server را تست نمی‌کنند.
- **علت ریشه‌ای:** `PadelClub/appsettings.json:3`؛ نبود پوشه Migrations در `PadelClub/`؛ `PadelClub/Program.cs` (بدون فراخوانی Migrate)؛ `PadelClub.Tests/TestDb.cs`.
- **کد پیشنهادی برای رفع:**

```csharp
// Program.cs — بعد از build
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
        await db.Database.MigrateAsync();
}
```

  و ساخت Migration اولیه با `dotnet ef migrations add InitialCreate -p PadelClub` و انتقال Connection String به `ConnectionStrings__Default` در Environment (یا `appsettings.Production.json` خارج از مخزن).
- **روش پیشگیری:** افزودن CI Job برای `dotnet ef migrations has-pending-model-changes` و اجرای تست‌های integration روی SQL Server (Testcontainers)؛ Git hook/CI برای جلوگیری از commit Connection واقعی.

---

### 🔴 C8 — فایل‌های آپلودشده هرگز Serve نمی‌شوند (تصاویر پروفایل/آگهی/باشگاه 404)

- **رفتار فعلی:** `FileManager.UploadAsync` فایل‌ها را در `wwwroot/uploads/...` ذخیره و URL نسبی `/uploads/...` برمی‌گرداند (`FileManager.cs:62-75`). اما در `Program.cs` هیچ `app.UseStaticFiles()` ثبت نشده است (Middlewareها فقط ExceptionHandler، HttpsRedirection، Auth، RateLimiter، MapControllers هستند). بنابراین درخواست GET به `/uploads/...` به هیچ Endpointی نمی‌رسد و 404 می‌شود؛ همه تصاویر ثبت‌نام، پروفایل، باشگاه و آگهی از دید کاربر خراب هستند.
- **علت ریشه‌ای:** `PadelClub/Program.cs:158-181` (نبود `UseStaticFiles`)؛ `PadelClub/Services/Files/FileManager.cs:14-75`.
- **کد پیشنهادی برای رفع:**

```csharp
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(Path.Combine(app.Environment.WebRootPath, "uploads")),
    RequestPath = "/uploads",
    OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = "public,max-age=604800"
});
```

  (و در بلندمدت، انتقال به Object Storage/S3 + CDN طبق بخش معماری.)
- **روش پیشگیری:** تست E2E آپلود -> دریافت URL -> `GET` و بررسی `200 OK` و Content-Type؛ بررسی وجود فایل در `wwwroot` در تست Startup.

---

### 🔴 C9 — ادمین می‌تواند SuperAdmin یا سایر ادمین‌ها را غیرفعال کند (Privilege Escalation / DoS)

- **رفتار فعلی:** در `AdminUsersController.Deactivate` فقط غیرفعال کردن خود کاربر مسدود شده است (`user.Id == CurrentUserId`)، اما هیچ بررسی‌ای وجود ندارد که هدف SuperAdmin باشد یا Actor مجاز به غیرفعال کردن ادمین‌ها باشد (`AdminUsersController.cs:77-88`). یک ادمین عادی می‌تواند حساب‌های SuperAdmin/Admin دیگر را غیرفعال کند و `TokenVersion` آن‌ها را افزایش دهد (خروج اجباری و بی‌اثر شدن کل حساب‌ها). همچنین `Activate` نیز بدون بررسی سطح دسترسی است.
- **علت ریشه‌ای:** `PadelClub/Controllers/AdminUsersController.cs:77-99` (نبود `IsPrivileged` check برای Target و Actor).
- **کد پیشنهادی برای رفع:**

```csharp
var targetRoles = await Db.UserRoles.Where(r => r.UserId == id && r.IsActive)
    .Select(r => r.Role.Name).ToListAsync(ct);
if (targetRoles.Any(IsPrivileged) && !User.IsInRole(AppRoles.SuperAdmin))
    return Error(403, "FORBIDDEN", "فقط SuperAdmin می‌تواند حساب ادمین را غیرفعال کند");
```

  همین منطق برای `Activate`، `RemoveRole` و `AddRole` اعمال شود.
- **روش پیشگیری:** تست‌های Unit/Integration برای ماتریس نقش‌ها (Admin vs SuperAdmin vs Player) و بازبینی همه Endpointهای `[Authorize(Policy = AppRoles.Admin)]` از نظر Target-sensitive authorization.

---

### 🔴 (تکمیلی در بخش ۳) سایر مسائل مهم با شدت متوسط که ریشه‌یابی آن‌ها در جدول بخش ۳ آمده است

موارد M1 تا M13 شامل Rate Limiter Global بدون Partition، نبود CORS، عدم پاک کردن `MatchId` در Cancel، Overpayment در پرداخت‌های موازی Gateway، Race در تورنمنت، نبود Transaction/Lock در Worker، حافظه In-Memory برای Ticket لاگین، Query در هر Request در ActiveUserFilter، خطای 500 در آپلود نامعتبر، مسائل Performance، Refund تک‌مرحله‌ای، csproj زائد و مسائل خوانایی هستند.

---

## ۳. بازبینی کد، امنیت و پرفورمنس (Code Review Findings)

### ۳.۱ جدول امنیت (Security)

| شناسه | شدت | مشکل | مسیر فایل و خط | راه‌حل |
|---|---|---|---|---|
| C1 | 🔴 | JWT Secret پیش‌فرض در مخزن | `PadelClub/appsettings.json:13`؛ `Program.cs:37-43` | حذف از مخزن، خواندن از Vault/Env، rotate |
| C2 | 🔴 | پیش‌فرض Sandbox برای پرداخت‌ها و کانفیگ خالی | `Program.cs:77-81`؛ `appsettings.json:18`؛ `PaymentServices.cs:10-18,33-46` | Fail-fast در Production + تنظیم کامل درگاه |
| C9 | 🔴 | Admin می‌تواند SuperAdmin را Deactivate کند | `Controllers/AdminUsersController.cs:77-99` | بررسی `IsPrivileged` برای Target و Actor |
| M1 | 🟡 | Rate Limiter `auth` به‌صورت Global (بدون Partition بر IP) | `Program.cs:146-156` | `AddPolicy("auth", ctx => RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress...))` + `UseForwardedHeaders` |
| M2 | 🟡 | نبود CORS Policy برای Frontend مستقل | `Program.cs:158-181` | تعریف AllowedOrigins از Config و `app.UseCors(...)` |
| M7 | 🟡 | Ticket انتخاب نقش در `IMemoryCache` (تک‌نمونه‌ای) | `Controllers/AuthController.cs:19-22, 216-223` | Redis/DistributedCache برای Multi-instance و Expiry |
| M9 | 🟡 | آپلود تصویر نامعتبر در Register باعث 500 می‌شود | `Controllers/AuthController.cs:128-145`؛ `Services/Files/FileManager.cs:114-147` | Catch `ArgumentException` و برگرداندن 400 `INVALID_IMAGE` |
| S7 | 🟢 | شماره موبایل بدون OTP و امکان Enumeration با 409 | `AuthController.cs` (Register)؛ `AuthDtos.cs:11` | ثبت‌نام با OTP و پاسخ یکسان برای شماره تکراری/جدید یا تأخیر |

**جزئیات کد برای M1:**

```csharp
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.AddPolicy("auth", ctx => RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0
        }));
});
// middleware قبل از RateLimiter: app.UseForwardedHeaders(...)
```

### ۳.۲ جدول پرفورمنس (Performance / N+1 / Resource)

| شناسه | شدت | مشکل | مسیر فایل و خط | راه‌حل |
|---|---|---|---|---|
| M8 | 🟡 | `ActiveUserFilter` روی هر Request احراز هویت‌شده یک Query DB می‌زند | `Common/Filters/ActiveUserFilter.cs:9-27` | کش کوتاه‌مدت (Redis/IMemoryCache) با کلید userId+TokenVersion یا Claim version با TTL |
| M10 | 🟡 | `CreateAsync` در Loop کاندیدها `GetSlotsAsync` را صدا می‌زند؛ هر بار چند Query (N+1 درون‌سرویسی) + `PlayerService.GetCardAsync` همه ردیف‌های Rating را در حافظه می‌خواند | `Services/Bookings/BookingService.cs:73-90`؛ `Services/Bookings/SlotService.cs:83-150`؛ `Services/Players/PlayerService.cs:9-21` | یک Query مشترک برای اسلات‌ها/بلاک‌ها؛ `GroupBy` و `Select` تجمعی روی دیتابیس به‌جای `ToListAsync` روی Tags |
| C6 | 🔴 | تماس HTTP به درگاه داخل Transaction Serializable | `BookingService.cs:294-318,340-411`؛ `PaymentsController.cs:32-65` | جداسازی Transaction از I/O شبکه (بخش C6) |
| S8 | 🟢 | `Take(500)` ثابت و Pagination محدود در لیست‌ها | `Controllers/BookingsController.cs:89-92` | Cursor Pagination و سقف PageSize از Config |

### ۳.۳ جدول درستی منطق و Edge Cases (Correctness)

| شناسه | شدت | مشکل | مسیر فایل و خط | راه‌حل |
|---|---|---|---|---|
| C3 | 🔴 | تأیید رزرو پیش از تسویه Gateway در Mixed | `Services/Bookings/BookingService.cs:294-331, 506-523` | عدم Confirmation تا Verify کامل (بخش C3) |
| C4 | 🔴 | نبود Reconcile برای Pending در خطای شبکه | `Services/Payments/PaymentServices.cs:113-117`؛ `PaymentsController.cs:35-65` | Worker Reconcile (بخش C4) |
| C5 | 🔴 | ثبت TopUp بعد از Request درگاه | `Controllers/WalletController.cs:46-59` | Persist-first (بخش C5) |
| C7 | 🔴 | نبود Migration / Connection String ناسازگار | `appsettings.json:3`؛ نبود `Migrations/` | افزودن Migration و Config محیطی (بخش C7) |
| C8 | 🔴 | نبود `UseStaticFiles` | `Program.cs:158-181`؛ `FileManager.cs:62-75` | افزودن StaticFile middleware (بخش C8) |
| M3 | 🟡 | `CancelAsync` مقدار `MatchId` را پاک نمی‌کند (برخلاف Expire) => پس از لغو، `match.CourtBooking is not null` و رزرو مجدد مچ با 409 `MATCH_HAS_BOOKING` رد می‌شود | `BookingService.cs:103-104, 575, 586-645` | در Cancel هم مانند Expire مقدار `booking.MatchId = null` (یا بررسی وضعیت booking در شرط 103) |
| M4 | 🟡 | دو Session پرداخت موازی Gateway برای یک سهم می‌توانند هر دو Verify شوند و مبلغ اضافه بدون بازپرداخت ثبت شود | `BookingService.cs:265-331, 430-453, 506-523` | محدودکردن یک Authority فعال به ازای Participant (`Any(Pending)`) و بازپرداخت مازاد در `OnBookingPaymentVerifiedAsync` |
| M5 | 🟡 | `RespondAsync` و `WithdrawAsync` تورنمنت بدون Transaction/Concurrency Token هستند؛ پذیرش و لغو همزمان می‌تواند تیم را Registered کند در حالی که Refund انجام شده | `Services/Tournaments/TournamentRegistrationService.cs:73-126` | تراکنش Serializable + شرط وضعیت در UPDATE یا RowVersion روی `TournamentTeam` |
| M6 | 🟡 | `ExpireStaleAsync` تراکنش واحد ندارد و Worker قفل توزیع‌شده ندارد (در چند Instance همزمان اجرا می‌شود) | `BookingService.cs:530-543`؛ `Services/Workers/HoldExpiryWorker.cs:10-34` | تراکنش به ازای هر Booking یا Batch + Lock (SQL `sp_getapplock`/Redis) و کلید Idempotency (موجود) |
| M11 | 🟡 | `RefundSingleAsync` مبلغ را حتی برای Refund جزئی نهایی و Payment را `Refunded` می‌کند و IdempotencyKey دائمی است؛ اصلاح/تکمیل بعدی ممکن نیست | `BookingService.cs` (RefundSingleAsync ~خطوط 700 به بعد) | ثبت RefundReason/Amount جداگانه و اجازه مبلغ باقیمانده (اگر سیاست کسب‌وکار اجازه می‌دهد) |

### ۳.۴ خوانایی و نگهداری کد (Readability / Maintainability)

| شناسه | شدت | مشکل | مسیر فایل و خط | راه‌حل |
|---|---|---|---|---|
| M12 | 🟡 | فایل `.csproj` تکراری داخل پوشه سرویس‌ها | `PadelClub/Services/Payments/PadelClub.csproj` | حذف فایل زائد؛ ممکن است Glob پروژه اصلی را آلوده کند |
| M13 | 🟡 | Controllerهای چاق (منطق دامنه مستقیم در Controller، مثلاً `MatchesController` 522 خط و `BookingsController` Query دستی EF) + دو سبک پاسخ خطا (`ServiceResult` vs `Error()`) + استفاده ناهمگون `DateTime.UtcNow` در برابر `TimeProvider.System` | `Controllers/MatchesController.cs`؛ `Controllers/BookingsController.cs`؛ `Program.cs:26`؛ `BookingService.cs` (UtcNow) | انتقال منطق به Service، استفاده یکسان از `TimeProvider`, استانداردسازی Error Contract |
| S1 | 🟢 | ناهماهنگی قالب خطای Validation پیش‌فرض (`ProblemDetails`) با `Error()` سفارشی (`{error:{code,message}}`) | `Common/ControllerBases.cs:21-30` | `ApiBehaviorOptions.InvalidModelStateResponseFactory` یکسان‌سازی |
| S2 | 🟢 | نبود API Versioning و خروجی OpenAPI commit‌شده | `Program.cs:126-145` | Versioning در Route و تولید `openapi.json` در CI |
| S3 | 🟢 | تست‌ها فقط SQLite هستند؛ CI و تست SQL Server وجود ندارد | `PadelClub.Tests/TestDb.cs`؛ `.github/` موجود نیست | Testcontainers SQL Server + GitHub Actions |
| S4 | 🟢 | نبود Structured Logging، CorrelationId، Metrics و Alert | `Program.cs` | Serilog/OpenTelemetry + RequestId + Health Metrics |
| S5 | 🟢 | `Notifier` فقط DB را ثبت می‌کند و Worker ارسال Push/Email/Outbox وجود ندارد | `Services/Wallet/WalletService.cs:5-12` (Notifier) | Outbox Pattern + Worker جداگانه |
| S6 | 🟢 | ذخیره‌سازی فایل روی دیسک محلی (`wwwroot/uploads`) مقیاس‌پذیر نیست | `Services/Files/FileManager.cs:14-75` | Object Storage (S3/MinIO) + CDN و Re-encode تصویر با ImageSharp |

### ۳.۵ نقاط قوت کد فعلی

- **مدل‌سازی دامنه دقیق:** رزرو با `CourtTimeSlot` و یکتایی `(CourtId, StartTime)`، `BookingPriceSnapshot` و `BookingExtras` برای حفظ قیمت تاریخی، سیاست لغو پله‌ای.
- **کنترل همزمانی درست در Spotهای اصلی:** استفاده از `IsolationLevel.Serializable` در `BookingService`، `RowVersion` روی Wallet/Product/Ledger، ترجمه `DbUpdateConcurrencyException` به 409 در `ConcurrencyExceptionFilter` و ترجمه خطای Duplicate موبایل در `DatabaseErrors`.
- **Ledger و Idempotency:** کلید یکتای `IdempotencyKey` در `LedgerEntry` و متد `CreditOnceAsync` مانع Credit دوباره در Retry/Concurrency می‌شود؛ `TryDebit` موجودی منفی را رد می‌کند.
- **امنیت هویتی پایه خوب:** `PasswordHasher` با Dummy Hash برای کاربر ناموجود (کاهش User Enumeration/Timing)، `TokenVersion` برای ابطال توکن، Ticket یک‌بارمصرف برای انتخاب نقش، و سیاست‌های متمرکز `Policies.cs`.
- **اعتبارسنجی و کنترل دسترسی:** Attributeهای `[Range]`, `[RegularExpression]`, بررسی مالکیت باشگاه/مچ در Controllerها، کنترل Path Traversal و Magic Byte در `FileManager`.
- **پرداخت و Refund:** بررسی وضعیت `Pending` در Callback، Refund خودکار پرداخت‌های دیرهنگام به کیف پول، ثبت Notification درون‌برنامه.
- **تست‌های موجود:** پوشش `BookingHoldTests`, `SlotOccupancyTests`, `TimezoneTests`, `RegistrationTests` (هرچند به‌دلیل نبود SDK در این بررسی اجرا نشدند).

---

## ۴. تحلیل معماری و بدهی‌های فنی (Architecture & ADR)

### ۴.۱ ساختار لایه‌ها و وابستگی‌ها

```
Controllers (HTTP, Validation, Authorization)
  ├── Services (Auth, Bookings, Payments, Wallet, Store, Tournaments, Profiles, Cards, Clubs)
  │     └── AppDbContext (EF Core) + Entities/Configurations
  ├── Data/Interceptors (AuditInterceptor) + Filters (ActiveUserFilter, ConcurrencyExceptionFilter)
  └── Common (Policies, ServiceResult, ControllerBases, Error helpers)
Workers: HoldExpiryWorker -> BookingService.ExpireStaleAsync
External: ZarinpalGateway (HttpClient), FileManager (Local Disk), IMemoryCache (Ticket)
DB: SQL Server (Production config) — اما بدون Migrations
```

**مشاهدات معماری:**
- پروژه یک **Modular Monolith** است؛ مرزهای ماژول‌ها با پوشه‌های `Services/<Domain>` مشخص‌اند اما وابستگی مستقیم Controllerها به `AppDbContext` و منطق ترکیب‌شده در Controller (مثلاً `MatchesController`) مرز Application Layer را نازک کرده است.
- `ActiveUserFilter` به‌صورت سراسری روی هر Request وابستگی Synchronous به DB اضافه می‌کند.
- وضعیت Shared در حافظه (`IMemoryCache` برای Login Ticket) و فایل‌های محلی (`wwwroot/uploads`) با Horizontal Scaling سازگار نیست.
- Workerها (Expire/Complete) تک‌نمونه‌ای فرض شده‌اند و قفل توزیع‌شده ندارند.
- لایه پرداخت به `Payment` / `MatchPayment` / `WalletTopUp` / `Order` چهار جدول موازی دارد و Reconcile واحد ندارد؛ این باعث پیچیدگی و ریسک ناهمگامی می‌شود.

### ۴.۲ گلوگاه‌های مقیاس‌پذیری (Scalability)

1. **Transaction طولانی + I/O شبکه** در پرداخت‌ها (C6) — گلوگاه اصلی در بار همزمان.
2. **Query در هر Request در ActiveUserFilter** (M8) — افزایش مستقیم بار DB با ترافیک.
3. **نبود Partition در Rate Limiter** (M1) — هم DoS و هم ناکارآمدی در Multi-instance.
4. **Query تکراری اسلات‌ها در CreateAsync** (M10) — افزایش Latency و Connection Pool.
5. **Worker بدون Lock و پردازش Batch** (M6) — در Multi-instance تضاد و Duplicate Processing.
6. **ذخیره فایل محلی** (S6) — نیاز به Shared Storage در چند Instance.
7. **In-Memory Ticket** (M7) — شکست عملکرد در Load Balancer چندگانه.

### ۴.۳ جدول تحلیل Trade-off تصمیمات معماری

| موضوع | گزینه A | گزینه B | انتخاب پیشنهادی و دلیل |
|---|---|---|---|
| **چگونگی تراکنش پرداخت + درگاه** | نگه‌داشتن Transaction دور HTTP (وضعیت فعلی) | تفکیک: Transaction کوتاه برای رزرو/کسر + تماس بیرون از Tx + Reconcile Worker | **گزینه B**: جلوگیری از قفل طولانی، سازگار با Latency متغیر درگاه؛ هزینه: نیاز به State Machine و Job |
| **ذخیره Ticket و Rate Limit** | `IMemoryCache` + FixedWindow Global (فعلی) | Redis/DistributedCache + Partition بر IP | **Redis**: پشتیبانی Multi-instance و کنترل Brute-force؛ هزینه: زیرساخت اضافه |
| **مدیریت فایل‌ها** | دیسک محلی `wwwroot/uploads` (فعلی) | Object Storage (S3/MinIO) + CDN + ImageSharp Re-encode | **Object Storage**: مقیاس‌پذیری و امنیت بهتر؛ هزینه: وابستگی بیرونی و پیکربندی |
| **نحوه ایجاد Schema** | `EnsureCreated` (فعلی ضمنی در تست) | EF Core Migrations + CI Check | **Migrations**: Versioned Schema و Rollback؛ هزینه: Discipline در توسعه مدل |
| **هماهنگی Workerها** | اجرای ساده تک‌نمونه‌ای | Distributed Lock + Batch/Queue | **Distributed Lock + Outbox**: ایمنی Multi-instance؛ هزینه: پیچیدگی عملیاتی |
| **جداسازی ماژول‌ها** | Monolith با Controllerهای چاق (فعلی) | Modular Monolith با Application Service và مرز صریح ماژول‌ها | **Refactor تدریجی در همان Monolith**: کم‌ریسک؛ Split به Microservice فعلاً توجیه ندارد |
| **درگاه پرداخت** | Sandbox پیش‌فرض (فعلی) | Strategy صریح + Fail-fast + Config Validation در Startup | **Strategy + Fail-fast**: جلوگیری از تأیید پرداخت جعلی؛ هزینه: نیاز به Secrets مدیریت‌شده |

### ۴.۴ تصمیمات ثبت‌شده به‌صورت ADR (خلاصه)

- **ADR-001 — تفکیک تماس درگاه از تراکنش دیتابیس و افزودن Reconcile Worker:** به‌دلیل قفل طولانی و ریسک گم‌شدن پرداخت؛ پیامد: State Machine برای Payment/MatchPayment/TopUp/Order و Idempotent Handler.
- **ADR-002 — Fail-fast برای JWT و Payment Config:** به‌دلیل ریسک امنیتی Secret پیش‌فرض و درگاه Sandbox؛ پیامد: نیاز به Vault/Env در Deployment و شکست سریع Boot در صورت نقص Config.
- **ADR-003 — Migrations و SQL Server Integration Tests:** به‌دلیل نبود Schema قابل استقرار؛ پیامد: CI باید Migration را validate کند.
- **ADR-004 — Redis برای Ticket/RateLimit/کش ActiveUserFilter:** به‌دلیل نیاز Horizontal Scaling؛ پیامد: معرفی Dependency زیرساختی.
- **ADR-005 — Object Storage برای فایل‌ها:** به‌دلیل نبود Static Serving و مقیاس‌پذیری؛ پیامد: مسیر جدید Upload و محدودسازی دسترسی.

### ۴.۵ ریسک‌آمیزترین فرض برای اثبات اولیه (Spike)

ریسک‌آمیزترین فرض این است که «جریان پرداخت ترکیبی + Callback + Reconcile با یک State Machine ساده و تراکنش‌های کوتاه می‌تواند بدون پرداخت مضاعف/گم‌شدن پول کار کند». پیشنهاد: یک Spike کوتاه با شبیه‌سازی درگاه کند/Timeout و تست سناریوهای Mixed، Retry Callback و Expire همزمان، قبل از هر بازطراحی بزرگ.

---

## ۵. نقشه راه و اولویت‌بندی اقدامات (Action Plan)

### فوری (۰ تا ۷ روز) — قبل از هر استقرار

1. **C1:** حذف `Jwt:Secret` از مخزن، اجبار به خواندن از Vault/Env، rotate Secret و ابطال توکن‌های فعلی.
2. **C2:** Fail-fast در Production برای درگاه غیر Zarinpal و تکمیل `MerchantId`, `CallbackUrl`, `FrontendResultUrl`؛ انتقال Sandbox به Development.
3. **C3:** اصلاح تأیید رزرو در `PayAsync` تا بخش Gateway تأیید نشده، رزرو را `Confirmed` نکند.
4. **C5:** Persist-first در `WalletController.TopUp` و همگام‌سازی همه جریان‌های پرداخت.
5. **C9:** محدود کردن `Deactivate`/`Activate`/`AddRole`/`RemoveRole` برای محافظت از SuperAdmin.
6. **C7:** افزودن Migration اولیه و Config محیطی Connection String؛ تست Boot روی SQL Server.
7. **C8:** افزودن `UseStaticFiles` برای `/uploads` (یا انتقال فوری به Object Storage).
8. **C6 + C4:** جداسازی HTTP از Transaction و پیاده‌سازی حداقلی Reconcile Worker.

### کوتاه‌مدت (۲ تا ۶ هفته)

1. **M1/M2:** Rate Limiting مبتنی بر IP با Partition و `UseForwardedHeaders`؛ افزودن CORS Policy محدود.
2. **M3/M4/M5/M6:** رفع Raceها (MatchId در Cancel، Authority فعال یکتا، تراکنش Respond/Withdraw، قفل/تراکنش Worker).
3. **M7/M8:** انتقال Ticket و کش ActiveUserFilter به Redis/DistributedCache.
4. **M9/M10:** اصلاح پاسخ 500 آپلود نامعتبر و بهینه‌سازی Queryهای اسلات و PlayerCard.
5. **M11/M12/M13:** شفاف‌سازی سیاست Refund، حذف csproj زائد، انتقال منطق Controllerها به Service و یکسان‌سازی Error Contract.
6. **S3:** افزودن CI (build + test + migration check) و تست‌های Integration روی SQL Server.

### بلندمدت (۱ تا ۳ ماه)

1. **S5:** پیاده‌سازی Outbox Pattern و Worker ارسال Notification/Push/Email.
2. **S6:** انتقال فایل‌ها به Object Storage + CDN و Re-encode امن تصاویر.
3. **S1/S2/S4:** OpenAPI Versioned، Structured Logging/Tracing/Metrics و Dashboard/Alert.
4. **S7/S8:** بهبود احراز هویت موبایل با OTP و Pagination استاندارد Cursor-based.
5. **بازآرایی Modular Monolith:** مرزهای صریح ماژول‌ها، حذف `DbContext` از Controllerها و آماده‌سازی برای مقیاس افقی.

---

*پایان گزارش — تهیه‌شده در حالت Read-Only؛ هیچ فایل سورسکدی تغییر نیافته است. اجرای Build/Test به‌دلیل نبود .NET SDK در محیط بررسی انجام نشد.*
