# تغییرات بک‌اند (مرحله ۱)

## بعد از دریافت حتماً
```bash
dotnet ef migrations add ProfilePrefsMatchResultsCoachReviewUnique
dotnet ef database update
```
(فیلدهای جدید: PlayerProfile.DominantHand/PreferredSide، جدول‌های MatchResults/MatchResultSets/MatchResultPlayers، ایندکس یکتای CoachReviews)

## آپلود عکس
- `POST /api/uploads/{kind}` با multipart فیلد `file`؛ kind = avatar | listing | club | court | product → `{ "url": "/uploads/..." }`
- هر عکس دیکود و به WebP تبدیل می‌شود، EXIF/GPS حذف، سقف ۴۰ مگاپیکسل، فقط فریم اول، حداکثر ۵MB
- فقط آدرس‌های `/uploads/...` ساخته‌ی خود سیستم در پروفایل/باشگاه/زمین/آگهی/محصول پذیرفته می‌شود (لینک بیرونی رد می‌شود)
- `UseStaticFiles` با nosniff + CSP sandbox + کش بلندمدت
- Rate limit: ۳۰ آپلود در دقیقه برای هر IP

## پروفایل
- `dominantHand` (1=راست، 2=چپ) و `preferredSide` (1=چپ، 2=راست، 3=هر دو) به GET/PUT /api/profile اضافه شد

## نتیجه‌ی مچ (اختیاری، فقط سازنده)
- `GET /api/matches/{id}/result` وضعیت و بازیکنان قابل انتخاب
- `PUT /api/matches/{id}/result` ثبت/ویرایش `{teamA:[ids], teamB:[ids], sets:[{teamA,teamB}]}`
- `DELETE /api/matches/{id}/result`
- `GET /api/profile/stats` برد/باخت/درصد/روند و ۱۰ نتیجه‌ی اخیر

## مربی (زیرمجموعه‌ی پروفایل بازیکن)
- `GET /api/coaches`، `GET /api/coaches/{id}`
- `GET|PUT /api/coaches/me`، `GET me/students`، `POST me/slots`، `DELETE me/slots/{id}`
- `POST|DELETE /api/coaches/{id}/enroll`، `POST {id}/reviews`، `POST {id}/slots/{slotId}/reserve`
- تا تأیید ادمین در لیست عمومی نمی‌آید

## پنل تخصصی ادمین (`AdminOnly`)
- `api/admin/dashboard`، `bookings` (لیست/جزئیات/لغو)، `matches` (لیست/جزئیات/فعال‌سازی/ابطال نتیجه)،
  `coaches` (تأیید/لغو تأیید/فعال/غیرفعال)، `clubs`، `clubs/{id}/courts`، `courts/{id}/(de)activate`، `audit`، `users/{id}` (نمای کلی)
- هر اقدام دلیل می‌خواهد و در AuditLog (با IP و RequestId) ثبت می‌شود
- ادمین عادی نمی‌تواند حساب ادمین/سوپرادمین را غیرفعال/فعال کند
- `POST api/admin/users/{id}/deactivate|activate` حالا بدنه‌ی `{ "reason": "..." }` می‌خواهد (تغییر نسبت به نسخه‌ی قبل)

## نکته
این نسخه روی سیستم من build نشد (دسترسی NuGet نبود)؛ فقط بررسی نحوی انجام شد. لطفاً `dotnet build` بگیرید و خطاها را بفرستید.
