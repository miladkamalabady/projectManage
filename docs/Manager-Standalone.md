# Manager standalone — نسخه اولیه
این پروژه مستقل از Vezarati است. بازپیاده‌سازی اولیه از روی قراردادها و امکانات Manager/ManagerAdmin است، نه انتقال کامل فایل‌های Vue. هیچ شناسه شخصی، توکن یا تنظیمات خصوصی از مخزن مبدأ کپی نشده است.

## IIS
.NET 8 Hosting Bundle، IIS Windows Authentication و Node.js 22 را نصب کنید.
از ریشه مخزن: `powershell -ExecutionPolicy Bypass -File deploy/Publish-Manager-IIS.ps1`
پوشه publish/manager را به مسیر سایت اختصاصی IIS (در ریشه یک hostname) منتقل کنید. App Pool روی No Managed Code و Windows Authentication فعال، Anonymous Authentication غیرفعال باشد. HTTPS تنظیم شود.
تنظیمات محیطی ConnectionStrings__Manager (SQL Server با دیتابیس مستقل جدید و حساب محدود) و Manager__AdminGroup (گروه Windows/AD مدیران) الزامی‌اند. از ثبت رمز در Git خودداری کنید. قبل از شروع سایت، با همین تنظیمات و حساب دارای مجوز ساخت جداول، در پوشه خروجی `dotnet Manager.Api.dll --init-db` را اجرا کنید. EnsureCreated فقط برای دیتابیس خالی است؛ برای ارتقا migration لازم است.
## دیتابیس مستقل
نام ثابت دیتابیس: `ManagerStandalone`. برنامه هر Connection String با نام دیتابیس متفاوت را رد می‌کند. هیچ داده اولیه یا اتصال به دیتابیس قبلی وجود ندارد.
نمونه تنظیمات در PowerShell (نام سرور و گروه را متناسب با محیط تغییر دهید):
```powershell
$env:ConnectionStrings__Manager = 'Server=localhost;Database=ManagerStandalone;Integrated Security=True;Encrypt=True;TrustServerCertificate=False'
$env:Manager__AdminGroup = 'DOMAIN\\ManagerAdmins'
dotnet Manager.Api.dll --init-db
```
دستور init با حساب دارای مجوز ایجاد دیتابیس، دیتابیس و جداول را ایجاد می‌کند. در IIS همین تنظیمات را در محیط App Pool یا تنظیمات محلی سایت ثبت کنید. برای حساب اجرای سایت فقط مجوز خواندن و نوشتن جداول این دیتابیس را بدهید، نه دسترسی به دیتابیس قدیمی. تنظیمات نمونه به SQL Server محلی با گواهی معتبر نیاز دارد؛ نام سرور را مطابق گواهی تنظیم کنید.
## وضعیت
امکانات اولیه: پروژه، وظیفه، پیشرفت، گزارش فعالیت، فیلتر تأخیر، CSV، جلسات و متن مصوبات. تاریخ‌ها در سرور میلادی و در نمایش شمسی؛ ورودی تاریخ هنوز میلادی است.
مدیر گروه Windows همه عملیات را دارد؛ سایر افراد وظایف خود یا پروژه تحت مدیریت خود را می‌بینند و فقط پیشرفت وظیفه خود را تغییر می‌دهند. این مدل جایگزین موقت نقش‌های اصلی است.
مبدأ داده‌ها رکورد Question با option3 به شکل JSON است و option1/option2 حوزه/معاونت را نگه می‌دارند. انتقال داده‌ها، نگاشت کدهای کاربری به حساب Windows، گانت، تقویم شمسی تعاملی، سلسله مراتب سازمانی، نقش معاون، گزارش‌های تخصصی و بله هنوز پیاده‌سازی نشده‌اند. نسخه اولیه برای جایگزینی تولید آماده نیست.
