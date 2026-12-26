using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using PadelClub.Data;

#nullable disable

namespace PadelClub.Migrations
{
    // استان‌ها و شهرهای ایران. منبع: npm iran-cities-json 2.0.0 (MIT)
    // تکرار اجرا امن است و ردیف‌های موجود (حتی ساخته‌شده توسط ادمین) دوباره ساخته نمی‌شوند
    [DbContext(typeof(AppDbContext))]
    [Migration("20261223000000_SeedIranLocations")]
    public class SeedIranLocations : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
        migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM [Provinces] WHERE [Name] = N'آذربایجان شرقی')
    INSERT INTO [Provinces] ([Name], [IsActive]) VALUES (N'آذربایجان شرقی', 1);
INSERT INTO [Cities] ([Name], [ProvinceId], [IsActive])
SELECT v.[Name], p.[Id], 1 FROM (VALUES
    (N'آبش احمد'), (N'آذرشهر'), (N'آقکند'), (N'اربطان'), (N'اسکو'), (N'اهر'), (N'اچاچی'), (N'ایلخچی'),
    (N'باسمنج'), (N'بخشایش'), (N'بستان آباد'), (N'بناب'), (N'بناب مرند'), (N'تبریز'), (N'تبریز1-'), (N'تبریز2-'),
    (N'تبریز3-'), (N'تبریز4-'), (N'ترک'), (N'ترکمانچای'), (N'تسوج'), (N'تیمورلو'), (N'تیکمه داش'), (N'جلفا'),
    (N'جوان قلعه'), (N'خاروانا'), (N'خامنه'), (N'خداجو(خراجو)'), (N'خسروشاه'), (N'خمارلو'), (N'خواجه'), (N'خوشه مهر'),
    (N'دوزدوزان'), (N'زرنق'), (N'زنوز'), (N'سراب'), (N'سردرود'), (N'سهند'), (N'سیس'), (N'سیه رود'),
    (N'شبستر'), (N'شربیان'), (N'شرفخانه'), (N'شندآباد'), (N'صوفیان'), (N'عجب شیر'), (N'قره آغاج'), (N'لیلان'),
    (N'مبارک شهر'), (N'مراغه'), (N'مرند'), (N'ملکان'), (N'ممقان'), (N'مهربان'), (N'میانه'), (N'نظرکهریزی'),
    (N'هادیشهر'), (N'هریس'), (N'هشترود'), (N'هوراند'), (N'وایقان'), (N'ورزقان'), (N'کشکسرای'), (N'کلوانق'),
    (N'کلیبر'), (N'کوزه کنان'), (N'گوگان'), (N'یامچی')) AS v([Name])
JOIN [Provinces] p ON p.[Name] = N'آذربایجان شرقی'
WHERE NOT EXISTS (SELECT 1 FROM [Cities] c WHERE c.[ProvinceId] = p.[Id] AND c.[Name] = v.[Name]);
");

        migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM [Provinces] WHERE [Name] = N'آذربایجان غربی')
    INSERT INTO [Provinces] ([Name], [IsActive]) VALUES (N'آذربایجان غربی', 1);
INSERT INTO [Cities] ([Name], [ProvinceId], [IsActive])
SELECT v.[Name], p.[Id], 1 FROM (VALUES
    (N'آواجیق'), (N'ارومیه'), (N'اشنویه'), (N'ایواوغلی'), (N'باروق'), (N'بازرگان'), (N'بوکان'), (N'تازه شهر'),
    (N'تازه کندنصرت آباد'), (N'تکاب'), (N'حاجیلار'), (N'خلیفان'), (N'خوی'), (N'دیزج دیز'), (N'ربط'), (N'زرآباد'),
    (N'سردشت'), (N'سرو'), (N'سلماس'), (N'سیلوانه'), (N'سیمینه'), (N'سیه چشمه'), (N'شاهین دژ'), (N'شوط'),
    (N'فیرورق'), (N'قره ضیاءالدین'), (N'قطور'), (N'قوشچی'), (N'لاجان'), (N'ماکو'), (N'محمدیار'), (N'محمودآباد'),
    (N'مرگنلر'), (N'مهاباد'), (N'میاندوآب'), (N'میرآباد'), (N'نازک علیا'), (N'نالوس'), (N'نقده'), (N'نلاس'),
    (N'نوشین'), (N'پلدشت'), (N'پیرانشهر'), (N'چهاربرج'), (N'کشاورز'), (N'گوگ تپه'), (N'یولاگلدی')) AS v([Name])
JOIN [Provinces] p ON p.[Name] = N'آذربایجان غربی'
WHERE NOT EXISTS (SELECT 1 FROM [Cities] c WHERE c.[ProvinceId] = p.[Id] AND c.[Name] = v.[Name]);
");

        migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM [Provinces] WHERE [Name] = N'اردبیل')
    INSERT INTO [Provinces] ([Name], [IsActive]) VALUES (N'اردبیل', 1);
INSERT INTO [Cities] ([Name], [ProvinceId], [IsActive])
SELECT v.[Name], p.[Id], 1 FROM (VALUES
    (N'آبی بیگلو'), (N'اردبیل'), (N'اردیموسی'), (N'اسلام اباد'), (N'اصلاندوز'), (N'بیله سوار'), (N'تازه کندانگوت'), (N'ثمرین'),
    (N'جعفرآباد'), (N'خلخال'), (N'رضی'), (N'زهرا'), (N'سرعین'), (N'عنبران'), (N'فخراباد'), (N'قصابه'),
    (N'لاهرود'), (N'مرادلو'), (N'مشگین شهر'), (N'مغان سر'), (N'نمین'), (N'نیر'), (N'هشتجین'), (N'هیر'),
    (N'پارس آباد'), (N'کلور'), (N'کوراییم'), (N'گرمی'), (N'گیوی')) AS v([Name])
JOIN [Provinces] p ON p.[Name] = N'اردبیل'
WHERE NOT EXISTS (SELECT 1 FROM [Cities] c WHERE c.[ProvinceId] = p.[Id] AND c.[Name] = v.[Name]);
");

        migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM [Provinces] WHERE [Name] = N'اصفهان')
    INSERT INTO [Provinces] ([Name], [IsActive]) VALUES (N'اصفهان', 1);
INSERT INTO [Cities] ([Name], [ProvinceId], [IsActive])
SELECT v.[Name], p.[Id], 1 FROM (VALUES
    (N'آران وبیدگل'), (N'ابریشم'), (N'ابوزیدآباد'), (N'اردستان'), (N'اصغرآباد'), (N'اصفهان'), (N'افوس'), (N'انارک'),
    (N'اژیه'), (N'ایمانشهر'), (N'بادرود'), (N'باغ بهادران'), (N'باغشاد'), (N'بافران'), (N'برزک'), (N'برف انبار'),
    (N'بهاران شهر'), (N'بهارستان'), (N'بویین ومیاندشت'), (N'بیده'), (N'تودشک'), (N'تیران'), (N'جندق'), (N'جوزدان'),
    (N'جوشقان قالی'), (N'حبیب آباد'), (N'حسن اباد'), (N'حنا'), (N'خالدآباد'), (N'خمینی شهر'), (N'خوانسار'), (N'خور'),
    (N'خورزوق'), (N'داران'), (N'دامنه'), (N'درچه'), (N'دستگرد'), (N'ده سرخ'), (N'دهاقان'), (N'دهق'),
    (N'دولت آباد'), (N'دیزیچه'), (N'رزوه'), (N'رضوانشهر'), (N'زازران'), (N'زاینده رود'), (N'زرین شهر'), (N'زواره'),
    (N'زیار'), (N'زیباشهر'), (N'سجزی'), (N'سده لنجان'), (N'سفیدشهر'), (N'سمیرم'), (N'سین'), (N'شاهین شهر'),
    (N'شاپورآباد'), (N'شهرضا'), (N'طالخونچه'), (N'طرق رود'), (N'عسگران'), (N'علویجه'), (N'فتح آباد'), (N'فرخی'),
    (N'فریدونشهر'), (N'فلاورجان'), (N'فولادشهر'), (N'قمصر'), (N'قهجاورستان'), (N'قهدریجان'), (N'لای بید'), (N'مبارکه'),
    (N'مجلسی'), (N'محمدآباد'), (N'مشکات'), (N'منظریه'), (N'مهاباد'), (N'میمه'), (N'نایین'), (N'نجف آباد'),
    (N'نصرآباد'), (N'نطنز'), (N'نوش آباد'), (N'نیاسر'), (N'نیک آباد'), (N'هرند'), (N'ورزنه'), (N'ورنامخواست'),
    (N'وزوان'), (N'ونک'), (N'پیربکران'), (N'چادگان'), (N'چرمهین'), (N'چمگردان'), (N'کاشان'), (N'کامو و چوگان'),
    (N'کرکوند'), (N'کلیشادوسودرجان'), (N'کمشچه'), (N'کمه'), (N'کهریزسنگ'), (N'کوشک'), (N'کوهپایه'), (N'گرگاب'),
    (N'گزبرخوار'), (N'گلدشت'), (N'گلشن'), (N'گلشهر'), (N'گلپایگان'), (N'گوگد')) AS v([Name])
JOIN [Provinces] p ON p.[Name] = N'اصفهان'
WHERE NOT EXISTS (SELECT 1 FROM [Cities] c WHERE c.[ProvinceId] = p.[Id] AND c.[Name] = v.[Name]);
");

        migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM [Provinces] WHERE [Name] = N'البرز')
    INSERT INTO [Provinces] ([Name], [IsActive]) VALUES (N'البرز', 1);
INSERT INTO [Cities] ([Name], [ProvinceId], [IsActive])
SELECT v.[Name], p.[Id], 1 FROM (VALUES
    (N'آسارا'), (N'اشتهارد'), (N'تنکمان'), (N'شهرجدیدهشتگرد'), (N'طالقان'), (N'فردیس'), (N'ماهدشت'), (N'محمدشهر'),
    (N'مشکین دشت'), (N'نظرآباد'), (N'هشتگرد'), (N'چهارباغ'), (N'کرج'), (N'کمال شهر'), (N'کوهسار'), (N'گرمدره'),
    (N'گلسار')) AS v([Name])
JOIN [Provinces] p ON p.[Name] = N'البرز'
WHERE NOT EXISTS (SELECT 1 FROM [Cities] c WHERE c.[ProvinceId] = p.[Id] AND c.[Name] = v.[Name]);
");

        migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM [Provinces] WHERE [Name] = N'ایلام')
    INSERT INTO [Provinces] ([Name], [IsActive]) VALUES (N'ایلام', 1);
INSERT INTO [Cities] ([Name], [ProvinceId], [IsActive])
SELECT v.[Name], p.[Id], 1 FROM (VALUES
    (N'آبدانان'), (N'آسمان آباد'), (N'ارکواز'), (N'ایلام'), (N'ایوان'), (N'بدره'), (N'بلاوه'), (N'توحید'),
    (N'دره شهر'), (N'دلگشا'), (N'دهلران'), (N'زرنه'), (N'سراب باغ'), (N'سرابله'), (N'شباب'), (N'صالح آباد'),
    (N'لومار'), (N'ماژین'), (N'مهر'), (N'مهران'), (N'مورموری'), (N'موسیان'), (N'میمه'), (N'پهله'),
    (N'چشمه شیرین'), (N'چوار')) AS v([Name])
JOIN [Provinces] p ON p.[Name] = N'ایلام'
WHERE NOT EXISTS (SELECT 1 FROM [Cities] c WHERE c.[ProvinceId] = p.[Id] AND c.[Name] = v.[Name]);
");

        migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM [Provinces] WHERE [Name] = N'بوشهر')
    INSERT INTO [Provinces] ([Name], [IsActive]) VALUES (N'بوشهر', 1);
INSERT INTO [Cities] ([Name], [ProvinceId], [IsActive])
SELECT v.[Name], p.[Id], 1 FROM (VALUES
    (N'آب پخش'), (N'آباد'), (N'آبدان'), (N'امام حسن'), (N'انارستان'), (N'اهرم'), (N'بادوله'), (N'برازجان'),
    (N'بردخون'), (N'بردستان'), (N'بندردیر'), (N'بندردیلم'), (N'بندرریگ'), (N'بندرکنگان'), (N'بندرگناوه'), (N'بنک'),
    (N'بهارستان'), (N'بوشهر'), (N'بوشکان'), (N'بیدخون'), (N'تنگ ارم'), (N'جم'), (N'خارک'), (N'خورموج'),
    (N'دالکی'), (N'دلوار'), (N'دوراهک'), (N'ریز'), (N'سعد آباد'), (N'سیراف'), (N'شبانکاره'), (N'شنبه'),
    (N'عالی شهر'), (N'عسلویه'), (N'نخل تقی'), (N'وحدتیه'), (N'چاه مبارک'), (N'چغادک'), (N'کاکی'), (N'کلمه')) AS v([Name])
JOIN [Provinces] p ON p.[Name] = N'بوشهر'
WHERE NOT EXISTS (SELECT 1 FROM [Cities] c WHERE c.[ProvinceId] = p.[Id] AND c.[Name] = v.[Name]);
");

        migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM [Provinces] WHERE [Name] = N'تهران')
    INSERT INTO [Provinces] ([Name], [IsActive]) VALUES (N'تهران', 1);
INSERT INTO [Cities] ([Name], [ProvinceId], [IsActive])
SELECT v.[Name], p.[Id], 1 FROM (VALUES
    (N'آبسرد'), (N'آبعلی'), (N'احمد آباد مستوفی'), (N'ارجمند'), (N'اسلامشهر'), (N'اندیشه'), (N'باغستان'), (N'باقرشهر'),
    (N'بومهن'), (N'تجریش'), (N'تهران'), (N'جوادآباد'), (N'حسن آباد'), (N'دماوند'), (N'رباطکریم'), (N'رودهن'),
    (N'ری'), (N'شاهدشهر'), (N'شریف آباد'), (N'شمشک'), (N'شهریار'), (N'صالحیه'), (N'صباشهر'), (N'صفادشت'),
    (N'فردوسیه'), (N'فرون اباد'), (N'فشم'), (N'فیروزکوه'), (N'قدس'), (N'قرچک'), (N'قلعه نو'), (N'قیام دشت'),
    (N'لواسان'), (N'ملارد'), (N'نسیم شهر'), (N'نصیرشهر'), (N'وحیدیه'), (N'ورامین'), (N'پاکدشت'), (N'پردیس'),
    (N'پرند'), (N'پیشوا'), (N'چهاردانگه'), (N'کهریزک'), (N'کیلان'), (N'گلستان')) AS v([Name])
JOIN [Provinces] p ON p.[Name] = N'تهران'
WHERE NOT EXISTS (SELECT 1 FROM [Cities] c WHERE c.[ProvinceId] = p.[Id] AND c.[Name] = v.[Name]);
");

        migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM [Provinces] WHERE [Name] = N'چهارمحال وبختیاری')
    INSERT INTO [Provinces] ([Name], [IsActive]) VALUES (N'چهارمحال وبختیاری', 1);
INSERT INTO [Cities] ([Name], [ProvinceId], [IsActive])
SELECT v.[Name], p.[Id], 1 FROM (VALUES
    (N'آلونی'), (N'اردل'), (N'باباحیدر'), (N'بازفت'), (N'بروجن'), (N'بلداجی'), (N'بن'), (N'جونقان'),
    (N'دستنا'), (N'دشتک'), (N'سامان'), (N'سرخون'), (N'سردشت'), (N'سفیددشت'), (N'سودجان'), (N'سورشجان'),
    (N'شلمزار'), (N'شهرکرد'), (N'صمصامی'), (N'طاقانک'), (N'فارسان'), (N'فرادبنه'), (N'فرخ شهر'), (N'فیل اباد'),
    (N'لردگان'), (N'مال خلیفه'), (N'منج'), (N'ناغان'), (N'نافچ'), (N'نقنه'), (N'هارونی'), (N'هفشجان'),
    (N'هوره'), (N'وردنجان'), (N'پردنجان'), (N'چلگرد'), (N'چلیچه'), (N'کاج'), (N'کیان'), (N'گندمان'),
    (N'گهرو'), (N'گوجان'), (N'یان چشمه')) AS v([Name])
JOIN [Provinces] p ON p.[Name] = N'چهارمحال وبختیاری'
WHERE NOT EXISTS (SELECT 1 FROM [Cities] c WHERE c.[ProvinceId] = p.[Id] AND c.[Name] = v.[Name]);
");

        migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM [Provinces] WHERE [Name] = N'خراسان جنوبی')
    INSERT INTO [Provinces] ([Name], [IsActive]) VALUES (N'خراسان جنوبی', 1);
INSERT INTO [Cities] ([Name], [ProvinceId], [IsActive])
SELECT v.[Name], p.[Id], 1 FROM (VALUES
    (N'آبیز'), (N'آرین شهر'), (N'آیسک'), (N'ارسک'), (N'اسدیه'), (N'اسفدن'), (N'اسلامیه'), (N'بشرویه'),
    (N'بیرجند'), (N'حاجی آباد'), (N'خضری دشت بیاض'), (N'خوسف'), (N'درح'), (N'دیهوک'), (N'زهان'), (N'سرایان'),
    (N'سربیشه'), (N'سه قلعه'), (N'شوسف'), (N'طبس'), (N'طبس مسینا'), (N'عشق آباد'), (N'فردوس'), (N'قاین'),
    (N'قهستان'), (N'محمدشهر'), (N'مود'), (N'نهبندان'), (N'نیمبلوک'), (N'گزیک')) AS v([Name])
JOIN [Provinces] p ON p.[Name] = N'خراسان جنوبی'
WHERE NOT EXISTS (SELECT 1 FROM [Cities] c WHERE c.[ProvinceId] = p.[Id] AND c.[Name] = v.[Name]);
");

        migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM [Provinces] WHERE [Name] = N'خراسان رضوی')
    INSERT INTO [Provinces] ([Name], [IsActive]) VALUES (N'خراسان رضوی', 1);
INSERT INTO [Cities] ([Name], [ProvinceId], [IsActive])
SELECT v.[Name], p.[Id], 1 FROM (VALUES
    (N'احمدابادصولت'), (N'انابد'), (N'باجگیران'), (N'باخرز'), (N'بار'), (N'بایک'), (N'بجستان'), (N'بردسکن'),
    (N'بیدخت'), (N'تایباد'), (N'تربت جام'), (N'تربت حیدریه'), (N'جغتای'), (N'جنگل'), (N'حکم اباد'), (N'خرو'),
    (N'خلیل آباد'), (N'خواف'), (N'داورزن'), (N'درود'), (N'درگز'), (N'دولت آباد'), (N'رباط سنگ'), (N'رشتخوار'),
    (N'رضویه'), (N'روداب'), (N'ریواده'), (N'ریوش'), (N'سبزوار'), (N'سرخس'), (N'سفیدسنگ'), (N'سلامی'),
    (N'سلطان آباد'), (N'سمیع آباد'), (N'سنگان'), (N'شادمهر'), (N'شاندیز'), (N'ششتمد'), (N'شهراباد'), (N'شهرزو'),
    (N'صالح آباد'), (N'طرقبه'), (N'عشق آباد'), (N'فرهادگرد'), (N'فریمان'), (N'فیروزه'), (N'فیض آباد'), (N'قاسم آباد'),
    (N'قدمگاه'), (N'قلندرآباد'), (N'قوچان'), (N'لطف آباد'), (N'مزدآوند'), (N'مشهد'), (N'مشهد ثامن'), (N'مشهدریزه'),
    (N'مشکان'), (N'ملک آباد'), (N'نشتیفان'), (N'نصرآباد'), (N'نقاب'), (N'نوخندان'), (N'نیشابور'), (N'نیل شهر'),
    (N'همت آباد'), (N'چاپشلو'), (N'چناران'), (N'چکنه'), (N'کاخک'), (N'کاریز'), (N'کاشمر'), (N'کدکن'),
    (N'کلات'), (N'کندر'), (N'گلبهار'), (N'گلمکان'), (N'گناباد'), (N'یونسی')) AS v([Name])
JOIN [Provinces] p ON p.[Name] = N'خراسان رضوی'
WHERE NOT EXISTS (SELECT 1 FROM [Cities] c WHERE c.[ProvinceId] = p.[Id] AND c.[Name] = v.[Name]);
");

        migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM [Provinces] WHERE [Name] = N'خراسان شمالی')
    INSERT INTO [Provinces] ([Name], [IsActive]) VALUES (N'خراسان شمالی', 1);
INSERT INTO [Cities] ([Name], [ProvinceId], [IsActive])
SELECT v.[Name], p.[Id], 1 FROM (VALUES
    (N'آشخانه'), (N'آوا'), (N'اسفراین'), (N'ایور'), (N'بجنورد'), (N'تیتکانلو'), (N'جاجرم'), (N'حصارگرمخان'),
    (N'درق'), (N'راز'), (N'زیارت'), (N'سنخواست'), (N'شوقان'), (N'شیروان'), (N'صفی آباد'), (N'غلامان'),
    (N'فاروج'), (N'قاضی'), (N'قوشخانه'), (N'لوجلی'), (N'پیش قلعه'), (N'چناران شهر'), (N'گرمه'), (N'یکه سعود')) AS v([Name])
JOIN [Provinces] p ON p.[Name] = N'خراسان شمالی'
WHERE NOT EXISTS (SELECT 1 FROM [Cities] c WHERE c.[ProvinceId] = p.[Id] AND c.[Name] = v.[Name]);
");

        migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM [Provinces] WHERE [Name] = N'خوزستان')
    INSERT INTO [Provinces] ([Name], [IsActive]) VALUES (N'خوزستان', 1);
INSERT INTO [Cities] ([Name], [ProvinceId], [IsActive])
SELECT v.[Name], p.[Id], 1 FROM (VALUES
    (N'آبادان'), (N'آبژدان'), (N'آزادی'), (N'آغاجاری'), (N'ابوحمیظه'), (N'اروندکنار'), (N'الهایی'), (N'الوان'),
    (N'امیدیه'), (N'اندیمشک'), (N'اهواز'), (N'ایذه'), (N'باغ ملک'), (N'بستان'), (N'بندرامام خمینی'), (N'بندرماهشهر'),
    (N'بهبهان'), (N'بیدروبه'), (N'ترکالکی'), (N'تشان'), (N'جایزان'), (N'جنت مکان'), (N'جولکی'), (N'حر'),
    (N'حسینیه'), (N'حمزه'), (N'حمیدیه'), (N'خرمشهر'), (N'خنافره'), (N'دارخوین'), (N'دزفول'), (N'دهدز'),
    (N'رامشیر'), (N'رامهرمز'), (N'رفیع'), (N'رود زرد ماشین'), (N'زاووت'), (N'زهره'), (N'سالند'), (N'سرداران'),
    (N'سردشت'), (N'سلطان آباد'), (N'سماله'), (N'سوسنگرد'), (N'سیاه منصور'), (N'شادگان'), (N'شاوور'), (N'شرافت'),
    (N'شمس آباد'), (N'شهر امام'), (N'شهیون'), (N'شوش'), (N'شوشتر'), (N'شیبان'), (N'صالح شهر'), (N'صفی آباد'),
    (N'صیدون'), (N'عنبر'), (N'فتح المبین'), (N'قلعه تل'), (N'قلعه خواجه'), (N'لالی'), (N'مسجدسلیمان'), (N'مشراگه'),
    (N'مقاومت'), (N'ملاثانی'), (N'منصوریه'), (N'میانرود'), (N'میداود'), (N'مینوشهر'), (N'هفتگل'), (N'هندیجان'),
    (N'هویزه'), (N'ویس'), (N'چغامیش'), (N'چم گلک'), (N'چمران'), (N'چویبده'), (N'کوت سیدنعیم'), (N'کوت عبداله'),
    (N'گتوند'), (N'گلگیر'), (N'گوریه')) AS v([Name])
JOIN [Provinces] p ON p.[Name] = N'خوزستان'
WHERE NOT EXISTS (SELECT 1 FROM [Cities] c WHERE c.[ProvinceId] = p.[Id] AND c.[Name] = v.[Name]);
");

        migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM [Provinces] WHERE [Name] = N'زنجان')
    INSERT INTO [Provinces] ([Name], [IsActive]) VALUES (N'زنجان', 1);
INSERT INTO [Cities] ([Name], [ProvinceId], [IsActive])
SELECT v.[Name], p.[Id], 1 FROM (VALUES
    (N'آب بر'), (N'ابهر'), (N'ارمغانخانه'), (N'حلب'), (N'خرمدره'), (N'دندی'), (N'زرین آباد'), (N'زرین رود'),
    (N'زنجان'), (N'سجاس'), (N'سلطانیه'), (N'سهرورد'), (N'صایین قلعه'), (N'قیدار'), (N'ماه نشان'), (N'نوربهار'),
    (N'نیک پی'), (N'هیدج'), (N'چورزق'), (N'کرسف'), (N'گرماب')) AS v([Name])
JOIN [Provinces] p ON p.[Name] = N'زنجان'
WHERE NOT EXISTS (SELECT 1 FROM [Cities] c WHERE c.[ProvinceId] = p.[Id] AND c.[Name] = v.[Name]);
");

        migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM [Provinces] WHERE [Name] = N'سمنان')
    INSERT INTO [Provinces] ([Name], [IsActive]) VALUES (N'سمنان', 1);
INSERT INTO [Cities] ([Name], [ProvinceId], [IsActive])
SELECT v.[Name], p.[Id], 1 FROM (VALUES
    (N'آرادان'), (N'امیریه'), (N'ایوانکی'), (N'بسطام'), (N'بیارجمند'), (N'دامغان'), (N'درجزین'), (N'دیباج'),
    (N'رودیان'), (N'سرخه'), (N'سمنان'), (N'شاهرود'), (N'شهمیرزاد'), (N'مجن'), (N'مهدی شهر'), (N'میامی'),
    (N'کلاته'), (N'کلاته خیج'), (N'کهن آباد'), (N'گرمسار')) AS v([Name])
JOIN [Provinces] p ON p.[Name] = N'سمنان'
WHERE NOT EXISTS (SELECT 1 FROM [Cities] c WHERE c.[ProvinceId] = p.[Id] AND c.[Name] = v.[Name]);
");

        migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM [Provinces] WHERE [Name] = N'سیستان وبلوچستان')
    INSERT INTO [Provinces] ([Name], [IsActive]) VALUES (N'سیستان وبلوچستان', 1);
INSERT INTO [Cities] ([Name], [ProvinceId], [IsActive])
SELECT v.[Name], p.[Id], 1 FROM (VALUES
    (N'آشار'), (N'ادیمی'), (N'اسپکه'), (N'ایرانشهر'), (N'بزمان'), (N'بمپور'), (N'بنت'), (N'بنجار'),
    (N'جالق'), (N'خاش'), (N'ده رییس'), (N'دوست محمد'), (N'راسک'), (N'ریگ ملک'), (N'زابل'), (N'زاهدان'),
    (N'زرآباد'), (N'زهک'), (N'ساربوک'), (N'سراوان'), (N'سرباز'), (N'سوران'), (N'سیرکان'), (N'شهرک سرجنگل'),
    (N'شهرک علی اکبر'), (N'فنوج'), (N'قرقری'), (N'قصرقند'), (N'محمدآباد'), (N'محمدان'), (N'محمدی'), (N'مهرستان'),
    (N'میرجاوه'), (N'نصرت آباد'), (N'نوک آباد'), (N'نگور'), (N'نیک شهر'), (N'هیدوچ'), (N'پارود'), (N'پلان'),
    (N'پیشین'), (N'چابهار'), (N'چگرد'), (N'کتیج'), (N'کنارک'), (N'گشت'), (N'گلمورتی')) AS v([Name])
JOIN [Provinces] p ON p.[Name] = N'سیستان وبلوچستان'
WHERE NOT EXISTS (SELECT 1 FROM [Cities] c WHERE c.[ProvinceId] = p.[Id] AND c.[Name] = v.[Name]);
");

        migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM [Provinces] WHERE [Name] = N'فارس')
    INSERT INTO [Provinces] ([Name], [IsActive]) VALUES (N'فارس', 1);
INSERT INTO [Cities] ([Name], [ProvinceId], [IsActive])
SELECT v.[Name], p.[Id], 1 FROM (VALUES
    (N'آباده'), (N'آباده طشک'), (N'ارد'), (N'اردکان'), (N'ارسنجان'), (N'استهبان'), (N'اسیر'), (N'اشکنان'),
    (N'افزر'), (N'اقلید'), (N'امام شهر'), (N'اهل'), (N'اوز'), (N'ایج'), (N'ایزدخواست'), (N'باب انار'),
    (N'بابامنیر'), (N'بالاده'), (N'بنارویه'), (N'بهمن'), (N'بوانات'), (N'بیرم'), (N'بیضا'), (N'جنت شهر'),
    (N'جهرم'), (N'جویم'), (N'حاجی آباد'), (N'حسامی'), (N'حسن اباد'), (N'خانه زنیان'), (N'خانیمن'), (N'خاوران'),
    (N'خرامه'), (N'خشت'), (N'خنج'), (N'خور'), (N'خوزی'), (N'خومه زار'), (N'داراب'), (N'داریان'),
    (N'دبیران'), (N'دهرم'), (N'دوبرجی'), (N'دوزه'), (N'دژکرد'), (N'رامجرد'), (N'رستاق'), (N'رونیز'),
    (N'زاهدشهر'), (N'زرقان'), (N'سده'), (N'سروستان'), (N'سعادت شهر'), (N'سلطان شهر'), (N'سورمق'), (N'سیدان'),
    (N'ششده'), (N'شهرصدرا'), (N'شهرپیر'), (N'شیراز'), (N'صغاد'), (N'صفاشهر'), (N'طسوج'), (N'علامرودشت'),
    (N'عماد شهر'), (N'فدامی'), (N'فراشبند'), (N'فسا'), (N'فیروزآباد'), (N'قادراباد'), (N'قایمیه'), (N'قره بلاغ'),
    (N'قطب آباد'), (N'قطرویه'), (N'قیر'), (N'لار'), (N'لامرد'), (N'لطیفی'), (N'لپویی'), (N'مادرسلیمان'),
    (N'مبارک آباددیز'), (N'محمله'), (N'مرودشت'), (N'مزایجان'), (N'مشکان'), (N'مصیری'), (N'مهر'), (N'میانشهر'),
    (N'میمند'), (N'نوبندگان'), (N'نوجین'), (N'نودان'), (N'نورآباد'), (N'نی ریز'), (N'هماشهر'), (N'وراوی'),
    (N'چاه ورز'), (N'کارزین (فتح آباد)'), (N'کازرون'), (N'کامفیروز'), (N'کره ای'), (N'کنارتخته'), (N'کوار'), (N'کوهنجان'),
    (N'کوپن'), (N'گراش'), (N'گله دار')) AS v([Name])
JOIN [Provinces] p ON p.[Name] = N'فارس'
WHERE NOT EXISTS (SELECT 1 FROM [Cities] c WHERE c.[ProvinceId] = p.[Id] AND c.[Name] = v.[Name]);
");

        migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM [Provinces] WHERE [Name] = N'قزوین')
    INSERT INTO [Provinces] ([Name], [IsActive]) VALUES (N'قزوین', 1);
INSERT INTO [Cities] ([Name], [ProvinceId], [IsActive])
SELECT v.[Name], p.[Id], 1 FROM (VALUES
    (N'آبگرم'), (N'آبیک'), (N'آوج'), (N'ارداق'), (N'اسفرورین'), (N'اقبالیه'), (N'الوند'), (N'بویین زهرا'),
    (N'بیدستان'), (N'تاکستان'), (N'خاکعلی'), (N'خرمدشت'), (N'دانسفهان'), (N'رازمیان'), (N'سگزآباد'), (N'سیردان'),
    (N'شال'), (N'شریفیه'), (N'ضیاآباد'), (N'قزوین'), (N'محمدیه'), (N'محمودآبادنمونه'), (N'معلم کلایه'), (N'نرجه'),
    (N'کوهین')) AS v([Name])
JOIN [Provinces] p ON p.[Name] = N'قزوین'
WHERE NOT EXISTS (SELECT 1 FROM [Cities] c WHERE c.[ProvinceId] = p.[Id] AND c.[Name] = v.[Name]);
");

        migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM [Provinces] WHERE [Name] = N'قم')
    INSERT INTO [Provinces] ([Name], [IsActive]) VALUES (N'قم', 1);
INSERT INTO [Cities] ([Name], [ProvinceId], [IsActive])
SELECT v.[Name], p.[Id], 1 FROM (VALUES
    (N'جعفریه'), (N'دستجرد'), (N'سلفچگان'), (N'قم'), (N'قنوات'), (N'کهک')) AS v([Name])
JOIN [Provinces] p ON p.[Name] = N'قم'
WHERE NOT EXISTS (SELECT 1 FROM [Cities] c WHERE c.[ProvinceId] = p.[Id] AND c.[Name] = v.[Name]);
");

        migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM [Provinces] WHERE [Name] = N'کردستان')
    INSERT INTO [Provinces] ([Name], [IsActive]) VALUES (N'کردستان', 1);
INSERT INTO [Cities] ([Name], [ProvinceId], [IsActive])
SELECT v.[Name], p.[Id], 1 FROM (VALUES
    (N'آرمرده'), (N'اورامان تخت'), (N'بابارشانی'), (N'بانه'), (N'برده رشه'), (N'بلبان آباد'), (N'بویین سفلی'), (N'بیجار'),
    (N'توپ آغاج'), (N'حسین آباد'), (N'دزج'), (N'دلبران'), (N'دهگلان'), (N'دیواندره'), (N'زرینه'), (N'سروآباد'),
    (N'سریش آباد'), (N'سقز'), (N'سنته'), (N'سنندج'), (N'شویشه'), (N'صاحب'), (N'قروه'), (N'مریوان'),
    (N'موچش'), (N'هزارکانیان'), (N'پیرتاج'), (N'چناره'), (N'کامیاران'), (N'کانی دینار'), (N'کانی سور'), (N'یاسوکند')) AS v([Name])
JOIN [Provinces] p ON p.[Name] = N'کردستان'
WHERE NOT EXISTS (SELECT 1 FROM [Cities] c WHERE c.[ProvinceId] = p.[Id] AND c.[Name] = v.[Name]);
");

        migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM [Provinces] WHERE [Name] = N'کرمان')
    INSERT INTO [Provinces] ([Name], [IsActive]) VALUES (N'کرمان', 1);
INSERT INTO [Cities] ([Name], [ProvinceId], [IsActive])
SELECT v.[Name], p.[Id], 1 FROM (VALUES
    (N'اختیارآباد'), (N'ارزوییه'), (N'امین شهر'), (N'انار'), (N'اندوهجرد'), (N'باغین'), (N'بافت'), (N'بردسیر'),
    (N'بروات'), (N'بزنجان'), (N'بلورد'), (N'بلوک'), (N'بم'), (N'بهرمان'), (N'جبالبارز'), (N'جوزم'),
    (N'جوپار'), (N'جیرفت'), (N'خاتون اباد'), (N'خانوک'), (N'خواجو شهر'), (N'خورسند'), (N'درب بهشت'), (N'دشتکار'),
    (N'دهج'), (N'دوساری'), (N'رابر'), (N'راور'), (N'راین'), (N'رفسنجان'), (N'رودبار'), (N'ریحان'),
    (N'زرند'), (N'زنگی آباد'), (N'زهکلوت'), (N'زیدآباد'), (N'سیرجان'), (N'شهداد'), (N'شهربابک'), (N'صفاییه'),
    (N'عنبرآباد'), (N'فاریاب'), (N'فهرج'), (N'قلعه گنج'), (N'لاله زار'), (N'ماهان'), (N'محمدآباد'), (N'محی آباد'),
    (N'مردهک'), (N'مس سرچشمه'), (N'منوجان'), (N'نجف شهر'), (N'نرماشیر'), (N'نظام شهر'), (N'نودژ'), (N'نگار'),
    (N'هجدک'), (N'هماشهر'), (N'هنزا'), (N'پاریز'), (N'چاه دادخدا'), (N'چترود'), (N'کاظم آباد'), (N'کرمان'),
    (N'کشکوییه'), (N'کهنوج'), (N'کوهبنان'), (N'کیانشهر'), (N'گلباف'), (N'گلزار'), (N'گنبکی'), (N'یزدان شهر')) AS v([Name])
JOIN [Provinces] p ON p.[Name] = N'کرمان'
WHERE NOT EXISTS (SELECT 1 FROM [Cities] c WHERE c.[ProvinceId] = p.[Id] AND c.[Name] = v.[Name]);
");

        migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM [Provinces] WHERE [Name] = N'کرمانشاه')
    INSERT INTO [Provinces] ([Name], [IsActive]) VALUES (N'کرمانشاه', 1);
INSERT INTO [Cities] ([Name], [ProvinceId], [IsActive])
SELECT v.[Name], p.[Id], 1 FROM (VALUES
    (N'ازگله'), (N'اسلام آبادغرب'), (N'بانوره'), (N'باینگان'), (N'بیستون'), (N'تازه آباد'), (N'جوانرود'), (N'حمیل'),
    (N'رباط'), (N'روانسر'), (N'ریجاب'), (N'سرمست'), (N'سرپل ذهاب'), (N'سطر'), (N'سنقر'), (N'سومار'),
    (N'شاهو'), (N'شروینه'), (N'صحنه'), (N'قصرشیرین'), (N'قلعه'), (N'میان راهان'), (N'نودشه'), (N'نوسود'),
    (N'هرسین'), (N'هلشی'), (N'پاوه'), (N'کرمانشاه'), (N'کرند'), (N'کنگاور'), (N'کوزران'), (N'گهواره'),
    (N'گودین'), (N'گیلانغرب')) AS v([Name])
JOIN [Provinces] p ON p.[Name] = N'کرمانشاه'
WHERE NOT EXISTS (SELECT 1 FROM [Cities] c WHERE c.[ProvinceId] = p.[Id] AND c.[Name] = v.[Name]);
");

        migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM [Provinces] WHERE [Name] = N'کهگیلویه وبویراحمد')
    INSERT INTO [Provinces] ([Name], [IsActive]) VALUES (N'کهگیلویه وبویراحمد', 1);
INSERT INTO [Cities] ([Name], [ProvinceId], [IsActive])
SELECT v.[Name], p.[Id], 1 FROM (VALUES
    (N'باشت'), (N'بوستان'), (N'دهدشت'), (N'دوگنبدان'), (N'دیشموک'), (N'سرفاریاب'), (N'سوق'), (N'سی سخت'),
    (N'قلعه رییسی'), (N'لنده'), (N'لیکک'), (N'مادوان'), (N'مارگون'), (N'پاتاوه'), (N'چرام'), (N'چیتاب'),
    (N'گراب سفلی'), (N'یاسوج')) AS v([Name])
JOIN [Provinces] p ON p.[Name] = N'کهگیلویه وبویراحمد'
WHERE NOT EXISTS (SELECT 1 FROM [Cities] c WHERE c.[ProvinceId] = p.[Id] AND c.[Name] = v.[Name]);
");

        migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM [Provinces] WHERE [Name] = N'گلستان')
    INSERT INTO [Provinces] ([Name], [IsActive]) VALUES (N'گلستان', 1);
INSERT INTO [Cities] ([Name], [ProvinceId], [IsActive])
SELECT v.[Name], p.[Id], 1 FROM (VALUES
    (N'آزادشهر'), (N'آق قلا'), (N'انبارآلوم'), (N'اینچه برون'), (N'بندرترکمن'), (N'بندرگز'), (N'تاتارعلیا'), (N'جلین'),
    (N'خان ببین'), (N'دلند'), (N'دوزین'), (N'رامیان'), (N'سرخنکلاته'), (N'سنگدوین'), (N'سیمین شهر'), (N'صادق اباد'),
    (N'علی اباد'), (N'فاضل آباد'), (N'فراغی'), (N'قرق'), (N'مراوه'), (N'مزرعه'), (N'مینودشت'), (N'نوده خاندوز'),
    (N'نوکنده'), (N'نگین شهر'), (N'کردکوی'), (N'کلاله'), (N'گالیکش'), (N'گرگان'), (N'گلیداغ'), (N'گمیش تپه'),
    (N'گنبدکاووس')) AS v([Name])
JOIN [Provinces] p ON p.[Name] = N'گلستان'
WHERE NOT EXISTS (SELECT 1 FROM [Cities] c WHERE c.[ProvinceId] = p.[Id] AND c.[Name] = v.[Name]);
");

        migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM [Provinces] WHERE [Name] = N'گیلان')
    INSERT INTO [Provinces] ([Name], [IsActive]) VALUES (N'گیلان', 1);
INSERT INTO [Cities] ([Name], [ProvinceId], [IsActive])
SELECT v.[Name], p.[Id], 1 FROM (VALUES
    (N'آستارا'), (N'آستانه اشرفیه'), (N'احمدسرگوراب'), (N'اسالم'), (N'اطاقور'), (N'املش'), (N'بازار جمعه'), (N'بره سر'),
    (N'بندرانزلی'), (N'توتکابن'), (N'جیرنده'), (N'حویق'), (N'خشکبیجار'), (N'خمام'), (N'دیلمان'), (N'رانکوه'),
    (N'رحیم آباد'), (N'رستم آباد'), (N'رشت'), (N'رضوانشهر'), (N'رودبار'), (N'رودبنه'), (N'رودسر'), (N'سنگر'),
    (N'سیاهکل'), (N'شفت'), (N'شلمان'), (N'صومعه سرا'), (N'فومن'), (N'لاهیجان'), (N'لشت نشاء'), (N'لنگرود'),
    (N'لوشان'), (N'لولمان'), (N'لوندویل'), (N'لیسار'), (N'ماسال'), (N'ماسوله'), (N'ماکلوان'), (N'مرجقل'),
    (N'منجیل'), (N'هشتپر (تالش)'), (N'واجارگاه'), (N'پره سر'), (N'چابکسر'), (N'چاف و چمخاله'), (N'چوبر'), (N'کلاچای'),
    (N'کومله'), (N'کوچصفهان'), (N'کیاشهر'), (N'گوراب زرمیخ')) AS v([Name])
JOIN [Provinces] p ON p.[Name] = N'گیلان'
WHERE NOT EXISTS (SELECT 1 FROM [Cities] c WHERE c.[ProvinceId] = p.[Id] AND c.[Name] = v.[Name]);
");

        migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM [Provinces] WHERE [Name] = N'لرستان')
    INSERT INTO [Provinces] ([Name], [IsActive]) VALUES (N'لرستان', 1);
INSERT INTO [Cities] ([Name], [ProvinceId], [IsActive])
SELECT v.[Name], p.[Id], 1 FROM (VALUES
    (N'ازنا'), (N'اشترینان'), (N'الشتر'), (N'الیگودرز'), (N'بروجرد'), (N'بیران شهر'), (N'خرم آباد'), (N'درب گنبد'),
    (N'دورود'), (N'زاغه'), (N'سراب دوره'), (N'سپیددشت'), (N'شاهپوراباد'), (N'شول آباد'), (N'فیروزآباد'), (N'معمولان'),
    (N'مومن آباد'), (N'نورآباد'), (N'هفت چشمه'), (N'ویسیان'), (N'پلدختر'), (N'چالانچولان'), (N'چقابل'), (N'چمن سلطان'),
    (N'کوهدشت'), (N'کوهنانی'), (N'گراب')) AS v([Name])
JOIN [Provinces] p ON p.[Name] = N'لرستان'
WHERE NOT EXISTS (SELECT 1 FROM [Cities] c WHERE c.[ProvinceId] = p.[Id] AND c.[Name] = v.[Name]);
");

        migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM [Provinces] WHERE [Name] = N'مازندران')
    INSERT INTO [Provinces] ([Name], [IsActive]) VALUES (N'مازندران', 1);
INSERT INTO [Cities] ([Name], [ProvinceId], [IsActive])
SELECT v.[Name], p.[Id], 1 FROM (VALUES
    (N'آلاشت'), (N'آمل'), (N'ارطه'), (N'امامزاده عبدالله'), (N'امیرکلا'), (N'ایزدشهر'), (N'بابل'), (N'بابلسر'),
    (N'بابکان'), (N'بلده'), (N'بهشهر'), (N'بهنمیر'), (N'تنکابن'), (N'جویبار'), (N'خرم آباد'), (N'خلیل شهر'),
    (N'خوش رودپی'), (N'دابودشت'), (N'رامسر'), (N'رستمکلا'), (N'رویان'), (N'رینه'), (N'زرگرمحله'), (N'زیرآب'),
    (N'ساری'), (N'سرخرود'), (N'سلمان شهر'), (N'سورک'), (N'شیرود'), (N'شیرگاه'), (N'طبقده'), (N'عباس اباد'),
    (N'فرح آباد'), (N'فریدونکنار'), (N'فریم'), (N'قایم شهر'), (N'محمودآباد'), (N'مرزن آباد'), (N'مرزیکلا'), (N'نشتارود'),
    (N'نور'), (N'نوشهر'), (N'نکا'), (N'هادی شهر'), (N'هچیرود'), (N'پایین هولار'), (N'پل سفید'), (N'پول'),
    (N'چالوس'), (N'چمستان'), (N'کتالم وسادات شهر'), (N'کجور'), (N'کلارآباد'), (N'کلاردشت'), (N'کوهی خیل'), (N'کیاسر'),
    (N'کیاکلا'), (N'گتاب'), (N'گزنک'), (N'گلوگاه')) AS v([Name])
JOIN [Provinces] p ON p.[Name] = N'مازندران'
WHERE NOT EXISTS (SELECT 1 FROM [Cities] c WHERE c.[ProvinceId] = p.[Id] AND c.[Name] = v.[Name]);
");

        migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM [Provinces] WHERE [Name] = N'مرکزی')
    INSERT INTO [Provinces] ([Name], [IsActive]) VALUES (N'مرکزی', 1);
INSERT INTO [Cities] ([Name], [ProvinceId], [IsActive])
SELECT v.[Name], p.[Id], 1 FROM (VALUES
    (N'آستانه'), (N'آشتیان'), (N'آوه'), (N'اراک'), (N'تفرش'), (N'تلخاب'), (N'توره'), (N'جاورسیان'),
    (N'خشکرود'), (N'خمین'), (N'خنجین'), (N'خنداب'), (N'داودآباد'), (N'دلیجان'), (N'رازقان'), (N'زاویه'),
    (N'ساروق'), (N'ساوه'), (N'شازند'), (N'شهباز'), (N'غرق آباد'), (N'فرمهین'), (N'قورچی باشی'), (N'مامونیه'),
    (N'محلات'), (N'مهاجران'), (N'میلاجرد'), (N'نراق'), (N'نوبران'), (N'نیمور'), (N'هندودر'), (N'پرندک'),
    (N'کارچان'), (N'کمیجان')) AS v([Name])
JOIN [Provinces] p ON p.[Name] = N'مرکزی'
WHERE NOT EXISTS (SELECT 1 FROM [Cities] c WHERE c.[ProvinceId] = p.[Id] AND c.[Name] = v.[Name]);
");

        migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM [Provinces] WHERE [Name] = N'هرمزگان')
    INSERT INTO [Provinces] ([Name], [IsActive]) VALUES (N'هرمزگان', 1);
INSERT INTO [Cities] ([Name], [ProvinceId], [IsActive])
SELECT v.[Name], p.[Id], 1 FROM (VALUES
    (N'ابوموسی'), (N'بالاشهر'), (N'بستک'), (N'بندرجاسک'), (N'بندرعباس'), (N'بندرلنگه'), (N'بندزرک'), (N'بیکاء'),
    (N'تازیان پایین'), (N'تخت'), (N'تیرور'), (N'جناح'), (N'حاجی اباد'), (N'خمیر'), (N'درگهان'), (N'دشتی'),
    (N'دهبارز'), (N'رویدر'), (N'زیارتعلی'), (N'سردشت'), (N'سرگز'), (N'سندرک'), (N'سوزا'), (N'سیریک'),
    (N'فارغان'), (N'فین'), (N'قشم'), (N'قلعه قاضی'), (N'لمزان'), (N'لیردف'), (N'میناب'), (N'هرمز'),
    (N'هشتبندی'), (N'پارسیان'), (N'پل'), (N'چارک'), (N'کنگ'), (N'کوشکنار'), (N'کوهستک'), (N'کیش'),
    (N'گروک'), (N'گوهران')) AS v([Name])
JOIN [Provinces] p ON p.[Name] = N'هرمزگان'
WHERE NOT EXISTS (SELECT 1 FROM [Cities] c WHERE c.[ProvinceId] = p.[Id] AND c.[Name] = v.[Name]);
");

        migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM [Provinces] WHERE [Name] = N'همدان')
    INSERT INTO [Provinces] ([Name], [IsActive]) VALUES (N'همدان', 1);
INSERT INTO [Cities] ([Name], [ProvinceId], [IsActive])
SELECT v.[Name], p.[Id], 1 FROM (VALUES
    (N'آجین'), (N'ازندریان'), (N'اسدآباد'), (N'اسلام شهر آق گل'), (N'برزول'), (N'بهار'), (N'تویسرکان'), (N'جورقان'),
    (N'جوکار'), (N'دمق'), (N'رزن'), (N'زنگنه'), (N'سامن'), (N'سرکان'), (N'شیرین سو'), (N'صالح آباد'),
    (N'فامنین'), (N'فرسفج'), (N'فیروزان'), (N'قروه درجزین'), (N'قهاوند'), (N'لالجین'), (N'مریانج'), (N'ملایر'),
    (N'مهاجران'), (N'نهاوند'), (N'همدان'), (N'کبودرآهنگ'), (N'کرفس'), (N'گل تپه'), (N'گیان')) AS v([Name])
JOIN [Provinces] p ON p.[Name] = N'همدان'
WHERE NOT EXISTS (SELECT 1 FROM [Cities] c WHERE c.[ProvinceId] = p.[Id] AND c.[Name] = v.[Name]);
");

        migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM [Provinces] WHERE [Name] = N'یزد')
    INSERT INTO [Provinces] ([Name], [IsActive]) VALUES (N'یزد', 1);
INSERT INTO [Cities] ([Name], [ProvinceId], [IsActive])
SELECT v.[Name], p.[Id], 1 FROM (VALUES
    (N'ابرکوه'), (N'احمدآباد'), (N'اردکان'), (N'اشکذر'), (N'بافق'), (N'بفروییه'), (N'بهاباد'), (N'تفت'),
    (N'حمیدیا'), (N'خضرآباد'), (N'زارچ'), (N'شاهدیه'), (N'عقدا'), (N'مروست'), (N'مهردشت'), (N'مهریز'),
    (N'میبد'), (N'ندوشن'), (N'نیر'), (N'هرات'), (N'یزد')) AS v([Name])
JOIN [Provinces] p ON p.[Name] = N'یزد'
WHERE NOT EXISTS (SELECT 1 FROM [Cities] c WHERE c.[ProvinceId] = p.[Id] AND c.[Name] = v.[Name]);
");
        }

        // داده حذف نمی‌شود، چون کاربران و باشگاه‌ها به شهرها ارجاع دارند
        protected override void Down(MigrationBuilder migrationBuilder) { }
    }
}
