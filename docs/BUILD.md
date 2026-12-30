# چطور بیلد بگیریم (روی هر سیستمی)

پیش‌نیاز: .NET 10 SDK، PowerShell 7 (`pwsh`) و Git. پروژه را کلون کنید و روی شاخه‌ی کاری (`slice-14/ai-assistant`) بمانید. هر چیزی که می‌سازید زیر `artifacts/` می‌رود و در git نیست.

## ساخت همه‌چیز (دستور اصلی)

```
pwsh tools/publish.ps1
```

این یک دستور پنج خروجی می‌سازد:

| خروجی | مسیر | برای چه کسی |
|---|---|---|
| نسخه‌ی مازستایی | `artifacts/Mazesta-Admin/Mazesta-Admin.exe` | خود شرکت (شماره‌ی سرویس، ارسال به سایت) |
| نسخه‌ی کاربر | `artifacts/Mazesta-Client/Mazesta.exe` | کاربران، بدون ویژگی‌های شرکت (پوشه‌ی بدون نصب) |
| **نصب‌کننده‌ی کاربر** | `artifacts/Mazesta-Setup/MazestaTestSetup.exe` | **همین فایل را به کاربر بدهید**: نصب برای همه‌ی کاربران در Program Files (دسترسی مدیر یک بار)، با قرارداد، دوزبانه، Start menu، میان‌بر دسکتاپ و ثبت در Installed apps؛ حذف از `Mazesta.exe --uninstall`؛ اگر WebView2 روی ویندوز نباشد خودش نصبش می‌کند (بوت‌استرپر مایکروسافت داخلش است؛ بدون اینترنت، فایل `MicrosoftEdgeWebView2RuntimeInstallerX64.exe` را کنارش بگذارید) |
| **نسخه‌ی پرتابل کاربر** | `artifacts/Mazesta-Portable/MazestaTest-Portable.zip` | کاربری که نصب نمی‌خواهد: زیپ را باز کند و `Mazesta.exe` را اجرا کند. فایل `portable.flag` کنار exe است و نصب‌کننده‌ی آفلاین WebView2 مایکروسافت (حدود ۲۹۵ مگابایت، بار اول ساخت دانلود و در `../Mazesta-Redist/WebView2` نگه داشته می‌شود) در پوشه‌ی `WebView2` همراهش است؛ `Data` کنار برنامه می‌ماند و Tray، شروع با ویندوز و گزینه‌های راست‌کلیک خودبه‌خود روشن نمی‌شوند |
| **برنامه‌ی منشی** | `artifacts/Mazesta-Print/MazestaPrint.exe` | سیستم منشی: فهرست گزارش‌های سایت با شماره‌ی سرویس و چاپ خلاصه (فایل جداگانه، نیازی به برنامه‌ی اصلی ندارد) |

- نصب‌کننده، نسخه‌ی کاربر (`Mazesta-Client`) را بدون پوشه‌ی `Data` داخل خودش می‌گذارد، پس همیشه **بعد از** ساخت نسخه‌ی کاربر ساخته می‌شود (خود اسکریپت این ترتیب را رعایت می‌کند).
- فقط یکی از نسخه‌ها: `pwsh tools/publish.ps1 -Only Mazesta` یا `-Only Client` (با `-Only Mazesta` نصب‌کننده ساخته نمی‌شود).
- اسکریپت قبل از هر کاری نگاه می‌کند برنامه یا `MazestaTray` از همان پوشه در حال اجرا نباشد و اگر بود **بدون تغییر** متوقف می‌شود: اول ببندیدشان (نوار کنار ساعت هم). اگر `MazestaDesk` باز باشد فقط همان بازسازی نمی‌شود (هشدار می‌دهد) و بقیه ساخته می‌شوند.
- پوشه‌ی `Data` (تنظیمات، گزارش‌ها، تاریخچه، کلید برنامه‌ی منشی) هرگز پاک نمی‌شود؛ پیش از هر ساخت یک نسخه‌ی پشتیبان بیرون از ریپو در `../Mazesta-Data-Backups` گرفته می‌شود. پوشه را دستی پاک نکنید.
- اندازه‌ها: نصب‌کننده حدود ۱۶۸ مگابایت (بستهٔ 7z برنامه‌ای که داخلش است، با 7za.exe که بازش می‌کند؛ خود نصب‌کننده چند صد کیلوبایت است، چون با ‎.NET Framework خود ویندوز ۱۰ و ۱۱ اجرا می‌شود و runtime جدا همراه ندارد)، برنامه‌ی منشی حدود ۵۰ مگابایت.

## نسخه‌ی انتشار برای سایت (به‌روزرسانی خودکار کاربران)

نسخه‌ی کاربر برای انتشار با `tools/publish-release.ps1` (خروجی `artifacts/Mazesta-Release`) و `tools/release.ps1 -App …` ساخته و امضا می‌شود؛ جزئیات و کلید امضا در [UPDATES.md](UPDATES.md).

## افزونه‌ی سایت

افزونه یک فایل است: `site/mazesta-connect/mazesta-connect.php`. برای آپلود، آن را داخل پوشه‌ای به نام `mazesta-connect` زیپ کنید (زیپ باید `mazesta-connect/mazesta-connect.php` را داشته باشد) و در وردپرس نصب کنید؛ نسخه را هم در هدر فایل و هم در `const VERSION` بالا ببرید.

## بعد از ساخت

```
dotnet build Mazesta.sln -c Release
dotnet test  Mazesta.sln -c Release --no-build --filter "Category!=Hardware"
```

(هشدار = خطا؛ تست‌های `Category=Hardware` فقط روی سخت‌افزار واقعی.) هر خروجی‌ای که روی سیستم دیگری ساخته می‌شود همان پنج فایل بالاست؛ توضیح دیگری لازم نیست.

## نسخه‌ی فلش (برای تکنسین)

`pwsh tools/publish.ps1` پوشه‌ی `artifacts/Mazesta-Flash` را هم می‌سازد: فقط برنامه‌ی اصلی نسخه‌ی مازستایی (بدون Tray)، با کلید سایت در `flash.json` (از تنظیمات `Mazesta-Admin` همین سیستم برداشته می‌شود). کل پوشه را روی فلش کپی کنید و `Mazesta-Admin.exe` را از فلش اجرا کنید (دسترسی ادمین خودش گرفته می‌شود). دیتا را از برنامه‌ی نصب‌شده‌ی مشتری می‌خواند (پروفایل کاربر `%LocalAppData%\Mazesta Test\Data`، یا Data کنار نسخه‌ی تک‌کاربره‌ی قدیمی از ورودی Installed apps)؛ اگر نصب نبود، `Data` خودِ فلش را می‌سازد. لاگ و کش روی فلش (`Local`) می‌ماند و کلید هرگز در فایل‌های مشتری نوشته نمی‌شود. به‌روزرسانی خودکار در این نسخه خاموش است.

## اپ اندروید کارمندان

`pwsh tools/build-phone.ps1 -Version 1.0.0 -Code 1` فایل `artifacts/Mazesta-Phone/mazesta-staff-<نسخه>.apk` را می‌سازد (بدون Gradle و Android Studio)؛ برای اندروید ۸ به بالا، با Android System WebView نسخه‌ی ۸۷ یا تازه‌تر. برای هر نسخه‌ی بعدی `-Code` را یکی بالا ببرید. کلید امضا یک بار در `artifacts/Mazesta-Phone/Keys` ساخته می‌شود؛ در گیت نیست، **یک کپی جای دیگری نگه دارید**: بدون آن گوشی‌ها نسخه‌ی تازه را روی قبلی نصب نمی‌کنند.

**شبیه‌ساز گوشی:** شتاب‌دهنده‌ی ویندوز (Hyper-V) لازم نیست؛ درایور گوگل، [aehd 2.2](https://github.com/google/android-emulator-hypervisor-driver/releases/tag/v2.2)، بدون راه‌اندازی دوباره نصب می‌شود (`silent_install_safe.bat` با دسترسی مدیر؛ حذف با `-u`) و `emulator -accel-check` باید بگوید usable. بعد `emulator -avd mazesta35 -allow-host-audio` (اندروید ۱۵؛ بدون این گزینه، یا با `-no-audio`، میکروفن دستیار صوتی چیزی نمی‌شنود) یا `mazesta26` (اندروید ۸)، نصب نسخه‌ی `-debug` با `adb install -r`، `adb reverse tcp:8092 tcp:8092` و در صفحه‌ی ورود، نشانی سایت آزمایشی `http://127.0.0.1:8092`. موتور صفحه‌ی گوشی مجازی اندروید ۸ نسخه‌ی ۶۹ است، پس فقط پیام «قدیمی است» و اسکنر را نشان می‌دهد.

ابزارها یک بار در `%LocalAppData%\mazesta-devtools\android` باز می‌شوند:

- `jdk-17*` از https://aka.ms/download-jdk/microsoft-jdk-17-windows-x64.zip
- `build-tools/35.0.0` از https://dl.google.com/android/repository/build-tools_r35_windows.zip
- `platforms/android-35` از https://dl.google.com/android/repository/platform-35_r02.zip
- `zxing-core-3.5.3.jar` از https://repo1.maven.org/maven2/com/google/zxing/core/3.5.3/core-3.5.3.jar

صفحه‌ها در `src/Mazesta.Phone/www` هستند و در مرورگر هم با `index.html?dev=<سایت آزمایشی محلی>` باز می‌شوند؛ ظاهر همان ظاهر برنامه‌ی تست است (`DESIGN.md`)، تیره یا کرم به انتخاب خودِ گوشی. فرم‌های ذخیره‌نشده فقط روی همان گوشی و برای همان کاربر می‌مانند و با خروج از حساب پاک می‌شوند. `src/Mazesta.Phone/flow-test.js` همان‌جا همه‌ی کارهای اصلی را مثل یک کاربر انجام می‌دهد (فقط روی سایت محلی، چون رکورد می‌سازد). فرمان صوتی سرویس هوش مصنوعی بیرونی ندارد: گفتار را تشخیص گفتار خودِ گوشی به متن می‌کند و جمله‌ها با جدول `PHRASES` در `www/voice.js` فهمیده می‌شوند؛ بررسی آن `node src/Mazesta.Phone/voice-test.js` است.
