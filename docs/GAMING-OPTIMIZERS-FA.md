# برنامه‌های «بهینه‌سازی ویندوز برای بازی»: چه می‌کنند و کدامش ارزش دارد

تاریخ بررسی: ۲۰۲۶-۱۲-۲۳. این فقط پژوهش است: هیچ‌کدام از این ابزارها نصب یا اجرا نشد و کد برنامه تغییر نکرد. **هیچ عددی در این سند روی دستگاه ما اندازه‌گیری نشده است.**

## خلاصه

- بیشترِ تغییرهایی که این ابزارها می‌دهند به حریم خصوصی، تبلیغات و ظاهر ویندوز مربوط است، نه FPS.
- برای «کم شدن تعداد پروسس» و «آزاد شدن رم» **آزمون مستقلی که بالا رفتن FPS را نشان دهد پیدا نشد**. عددِ کمترِ پروسس یا رمِ خالیِ بیشتر، خودش سود نیست.
- خاموش کردن **VBS / Memory Integrity** از معدود تغییرهایی است که عدد دارد: چند درصد، بسته به پردازنده و بازی (آزمون تازه‌تر حدود ۲٪ میانگین، ارقام قدیمی‌تر بالاتر)، و بهایش کم شدن امنیت است.
- چند تغییر رایج بی‌اثر یا بد فهمیده شده‌اند (`SystemResponsiveness=1`، تنظیم Nagle برای بازی‌های UDP). سود timer resolution سراسری هم اثبات نشده است.
- پیشنهاد: ابزارِ «دستکاری» بیشتر اضافه نکنیم؛ **اندازه‌گیریِ قبل و بعد** اضافه کنیم.

## روش و برچسب شواهد

متن‌بازها: خود کد و پیکربندی در GitHub خوانده شد (شناسهٔ commit کنار هر کدام). بسته‌ها: صفحهٔ رسمی و بررسی‌ها. بعضی صفحه‌ها خطای ۴۰۳/۴۱۰ دادند و آن‌جا گفته‌ام.

| برچسب | معنی |
|---|---|
| **اندازه** | آزمون مستقل با عدد و سخت‌افزار مشخص |
| **سازوکار** | مستندات نشان می‌دهد چه می‌کند؛ سودش در بازی اندازه‌گیری نشده |
| **ادعا** | فقط گفتهٔ سازنده |
| **مغایر** | با مستندات رسمی نمی‌خواند |
| **نامعلوم** | منبع معتبری پیدا نشد |
| (جستجو) | فقط از خلاصهٔ نتیجهٔ جستجو؛ خود صفحه خوانده نشد. مبنای تصمیم نباشد |

---

## بخش ۱: ابزارهای متن‌باز

### WinUtil (Chris Titus) — MIT، commit `aae45786e5`
فایل: [config/tweaks.json](https://github.com/ChrisTitusTech/winutil/blob/aae45786e5/config/tweaks.json)، پیش‌فرض‌ها: [preset.json](https://github.com/ChrisTitusTech/winutil/blob/aae45786e5/config/preset.json)

پیش‌فرض Standard: تاریخچهٔ فعالیت، برنامه‌های تبلیغی، تشخیص خودکار نوع پوشه، WPBT، موقعیت مکانی، سرویس‌ها، تله‌متری، Delivery Optimization، پاک‌سازی دیسک و temp، End Task، نقطهٔ بازیابی. **یعنی انتخاب پیش‌فرض یک قدم برگشت‌ناپذیر دارد:** پاک‌سازی دیسک `StartComponentCleanup /ResetBase` را اجرا می‌کند و بعد از آن آپدیت‌های قبلی را نمی‌شود حذف کرد.

| مورد | دقیقاً چه می‌کند |
|---|---|
| Services | `CscService`، `SharedAccess` و `DiagTrack` غیرفعال؛ `MapsBroker` و `StorSvc` دستی |
| Telemetry | سرویس‌های `diagtrack` و `WerSvc` غیرفعال، `AllowTelemetry=0`، شناسهٔ تبلیغاتی و چند کلید ورودی/گفتار، ارسال نمونهٔ Defender خاموش |
| Location | سرویس `lfsvc` غیرفعال، `ConsentStore\location=Deny`، `SYSTEM\Maps\AutoUpdateEnabled=0` |
| Delivery Optimization | `DODownloadMode=0` |
| Visual Effects | `VisualFXSetting=3`، انیمیشن‌ها و Aero Peek خاموش (اسکریپت برگشت دارد) |
| svchost Splitting | آستانه را از رم بالاتر می‌برد تا سرویس‌ها در svchost مشترک جمع شوند: پروسس کمتر، جداسازی خطا کمتر |
| Background Apps | `GlobalUserDisabled=1` |
| Search Indexing | `WSearch` غیرفعال |
| IPv6 / Teredo | `DisabledComponents` = 32 (اولویت IPv4)، 1 (Teredo، همراه `netsh`) یا 255 (IPv6 خاموش) |
| Game Mode | `AllowAutoGameMode=1` و `AutoGameModeEnabled=1` |
| Mouse Acceleration | `MouseSpeed`، `MouseThreshold1/2` |
| حذف‌ها | Edge، OneDrive، Widgets، اجزای AI؛ `DisableBitLocker` درایو را رمزگشایی می‌کند |

در فهرست این commit **مورد Game DVR، پاک‌سازی standby، timer resolution و تنظیم Nagle دیده نشد.** برگشت: بیشتر کلیدها `OriginalValue` دارند و چند مورد `UndoScript`؛ حذف برنامه‌ها و پاک‌سازی (`StartComponentCleanup /ResetBase`) برنمی‌گردد.

### Sophia Script — MIT، commit `b333eb3b71`
فایل: [Sophia.psm1 (Windows 11)](https://github.com/farag2/Sophia-Script-for-Windows/blob/b333eb3b71/src/Sophia_Script_for_Windows_11/Module/Sophia.psm1). ۱۲۰ تابع؛ تغییرها معمولاً دو سوی Enable/Disable دارند. تابع‌های مرتبط با کارایی:

- `XBOXGameBar -Disable`: `AppCaptureEnabled=0` و `GameDVR_Enabled=0`
- `XBOXGameTips`: `ShowStartupPanel=0`
- `GPUScheduling`: HAGS را تنظیم می‌کند (با بررسی کارت گرافیک و ماشین مجازی)
- `PowerPlan -High/-Balanced`: `powercfg /SETACTIVE`
- `NetworkAdaptersSavePower -Disable`: اجازهٔ ویندوز برای خاموش کردن کارت شبکه را برمی‌دارد (برای لپ‌تاپ توصیه نشده)
- `DiagTrackService -Disable`: سرویس غیرفعال و قانون فایروال برای مسدود کردن آن
- `DeliveryOptimization -Disable`: `DownloadMode=0`

بقیه حریم خصوصی، ظاهر، نصب برنامه و امنیت است.

### Atlas OS — GPL-3.0، commit `b0b090c5eb`
یک playbook که ویندوزِ تازه‌نصب‌شده را تغییر می‌دهد. منابع: [فهرست تغییرها](https://github.com/Atlas-OS/Atlas/blob/b0b090c5eb/docs/catalog/tweaks.md)، [کلیدهای روشن/خاموش](https://github.com/Atlas-OS/Atlas/blob/b0b090c5eb/docs/catalog/toggles.md)، [سیاست سرویس‌ها](https://github.com/Atlas-OS/Atlas/blob/b0b090c5eb/docs/services-startup-policy.md)، [سیاست برق](https://github.com/Atlas-OS/Atlas/blob/b0b090c5eb/docs/power-saving-policy.md)، [گزینه‌های نصب](https://github.com/Atlas-OS/Atlas/blob/b0b090c5eb/package/atlas.json)

- **سرویس‌ها:** اکثراً دست‌نخورده می‌مانند (سیاست صریح پروژه). `DiagTrack`، `PcaSvc` و در حالت پیش‌فرض نصب تازه `NetBT`، `lfsvc`، `MapsBroker` غیرفعال می‌شوند.
- **MMCSS:** سهم رزرو پس‌زمینه از ۲۰٪ به ۱۰٪.
- **`Win32PrioritySeparation=0x26`:** خود Atlas می‌نویسد همان پیش‌فرض ویندوز است و فقط مقدار خراب‌شده توسط ابزارهای دیگر را درست می‌کند.
- **برق:** طرح «Atlas Power Scheme» (کپی Balanced با سه تغییر در حالت وصل به برق) و جلوگیری از خاموش شدن دستگاه‌ها؛ در نصب تازه از پیش تیک دارد.
- **VBS:** گزینهٔ «خاموش کردن VBS» **پیش‌فرض روشن** است.
- **Defender و mitigationها:** پیش‌فرض نگه داشته می‌شوند؛ حذفشان اختیاری است. گزینهٔ mitigation فقط مربوط به نقص پردازنده نیست: SEHOP، CFG، DEP و ماسک‌های کرنل را هم خاموش می‌کند. **با هر انتخابی برای Defender**، Smart App Control، Enhanced Phishing Protection و Find my device خاموش می‌شوند.
- **آپدیت:** پیش‌فرض نصب «خودم آپدیت را نصب می‌کنم» است (`auto-updates-disable`)، یعنی آپدیت خودکار ویندوز خاموش می‌شود؛ ویندوز هم روی نسخهٔ فعلی نگه داشته می‌شود.
- **شبکه:** ویژگی‌های صرفه‌جوییِ کارت (`AutoDisableGigabit`، `ApCompatMode`، `SipsEnabled`، `ReduceSpeedOnPowerDown`، `DMACoalescing`) صفر می‌شوند.
- **اختیاری:** timer resolution سراسری (**پیش‌فرض خاموش**؛ خود پروژه می‌گوید سودش به بار کاری بستگی دارد)، خاموش کردن FSO/Game Bar، ایندکس (پیش‌فرض Minimal)، قطع کامل Windows Update.
- دیگر: برنامه‌های پس‌زمینه و Fault Tolerant Heap خاموش، شتاب ماوس خاموش، محدودیت پهنای باند SMB خاموش.

برگشت: برای خیلی از موارد فایلِ برعکس در پوشهٔ AtlasDesktop هست؛ ولی **برگشت کاملِ کل playbook را در آنچه خواندم پیدا نکردم** و به نظر من برای برگشت مطمئن باید روی نصب دوبارهٔ ویندوز حساب کرد.

### ReviOS (playbook شرکت Revision) — CC-BY-SA-4.0، commit `c9cdbd1b7d`
منابع: [services.yml](https://github.com/meetrevision/playbook/blob/c9cdbd1b7d/src/Configuration/Tasks/services.yml)، [پوشهٔ registry](https://github.com/meetrevision/playbook/tree/c9cdbd1b7d/src/Configuration/Tasks/registry)، [final.yml](https://github.com/meetrevision/playbook/blob/c9cdbd1b7d/src/Configuration/Tasks/final.yml)، [playbook.conf](https://github.com/meetrevision/playbook/blob/c9cdbd1b7d/src/playbook.conf)

تهاجمی‌تر از Atlas:
- سرویس‌های غیرفعال: `dam`، `GpuEnergyDrv`، `NetBT`، `Telemetry`، `diagnosticshub.standardcollector.service`، `WerSvc`، `DiagTrack`، `wisvc`، `PcaSvc`، `WdiServiceHost`، `WdiSystemHost`، `tcpipreg`، `Wecsvc`، `UCPD`
- **Defender پیش‌فرض غیرفعال** (گزینهٔ `disable-defender`)
- تنظیمات SmartScreen سست می‌شود: `EnableWebContentEvaluation=0`، `PhishingFilter\EnabledV9=0` (Edge قدیمی) و `ConfigureAppInstallControl=Anywhere`
- **VBS و Memory Integrity خاموش**
- **فشرده‌سازی حافظه خاموش** (`Disable-MMAgent -mc`)
- چند فایل اجرایی تله‌متری با کلید IFEO به `taskkill.exe` هدایت می‌شوند
- اولویت چند پروسس سیستمی با `PerfOptions` عوض می‌شود
- Intel TSX **روشن** می‌شود
- `service-grouping set recommended`: جدا شدن svchost برای فهرستی از سرویس‌ها خاموش می‌شود تا پروسس کمتر شود ([performance_service.dart](https://github.com/meetrevision/revision-tool/blob/5fc8a0bc86d1fc953fa58253270a780e10fe05dd/src/lib/features/tweaks/performance/performance_service.dart)؛ نسخهٔ همراه playbook ممکن است فرق کند)
- NTFS: ثبت زمان آخرین دسترسی و نام‌های 8.3 خاموش
- `NetworkThrottlingIndex=10` (منابع ثانویه همین را پیش‌فرض می‌دانند)، `Win32PrioritySeparation=38` (همان `0x26`)
- بسته‌های سیستمی WinSxS حذف می‌شوند

برگشت: `revert.yml` برای جمع کردن تغییرهای نسخه‌های **قبلیِ خود playbook** است، نه برگرداندن ویندوز اصلی. حذف بسته‌ها عملاً نصب دوباره می‌خواهد (استنباط من).

### Win11Debloat (Raphire) — MIT، commit `068c59c9f6`
منابع: [Regfiles](https://github.com/Raphire/Win11Debloat/tree/068c59c9f6/Regfiles)، [Features.json](https://github.com/Raphire/Win11Debloat/blob/068c59c9f6/Config/Features.json). ۱۱۲ گزینه، عمدتاً حذف برنامه و تمیز کردن رابط.

- DVR: `GameDVR_Enabled=0`، `AppCaptureEnabled=0`، `AllowGameDVR=0`
- Game Bar: `UseNexusForGameBarEnabled=0` و هدایت پروتکل `ms-gamebar` به `systray.exe`
- Telemetry: کلیدهای حریم خصوصی + `DiagTrack` و `WerSvc` با `Start=4`
- شتاب ماوس خاموش؛ Delivery Optimization خاموش؛ شبکه در Modern Standby خاموش

برگشت: پوشهٔ `Regfiles/Undo` با ۷۰ فایل؛ برنامه‌های حذف‌شده باید دوباره نصب شوند.

### Optimizer (hellzerg) — GPL-3.0، commit `a01ddd969f`
فایل: [OptimizeHelper.cs](https://github.com/hellzerg/optimizer/blob/a01ddd969f/Optimizer/OptimizeHelper.cs)

| گزینه | تغییر | نظر |
|---|---|---|
| Performance | `AutoEndTasks=1`، `HungAppTimeout=1000`، `WaitToKillAppTimeout=2000`، `LowLevelHooksTimeout=1000`، `WaitToKillServiceTimeout=2000`، چند سرویس تله‌متری غیرفعال | خطر از دست رفتن کار ذخیره‌نشده هنگام خاموش کردن |
| همان | `SystemResponsiveness=1` | **مغایر:** [مایکروسافت](https://learn.microsoft.com/en-us/windows/win32/procthread/multimedia-class-scheduler-service) می‌گوید مقدار زیر ۱۰ به ۲۰ برمی‌گردد |
| همان | `Tasks\Games`: `GPU Priority=8`، `Priority=6`، `High` | سود اندازه‌گیری‌شده‌ای پیدا نشد |
| Network Throttling | `NetworkThrottlingIndex=0xFFFFFFFF`، `NonBestEffortLimit=0` | سود در بازی نامعلوم |
| SuperFetch | `SysMain` غیرفعال، `EnableSuperfetch=0`، `EnablePrefetcher=0` | ممکن است باز شدن برنامه‌ها کندتر شود |
| HPET | `bcdedit /deletevalue useplatformclock`، `disabledynamictick yes` | تنظیم بوت؛ سود نامعلوم |
| Gaming Mode | Game Mode روشن، `GameDVR_FSEBehaviorMode=2` | |
| Defender telemetry | علاوه بر ارسال نمونه، `DisableBlockAtFirstSeen=1` و `MpEnablePus=0` | **محافظت آنتی‌ویروس کم می‌شود**، با اینکه نامش «تله‌متری» است |

برگشت: بیشتر گزینه‌ها تابع Enable دارند که در موارد دیده‌شده کلید را پاک می‌کند یا مقدار ثابت می‌گذارد، نه لزوماً مقدار قبلیِ همان دستگاه.

### Mem Reduct — GPL-3.0، commit `80531d8d38`
فایل‌ها: [main.c](https://github.com/henrypp/memreduct/blob/80531d8d38/src/main.c)، [main.h](https://github.com/henrypp/memreduct/blob/80531d8d38/src/main.h). با `NtSetSystemInformation` حافظه را خالی می‌کند.

| ناحیه | در انتخاب پیش‌فرض |
|---|---|
| Working set همهٔ پروسس‌ها | بله |
| کش فایل سیستم، کش فایل تغییریافته، کش رجیستری | بله |
| Standby کم‌اولویت | بله |
| ترکیب صفحه‌های تکراری | بله |
| **کل Standby list** و Modified list | **خیر** (در کد با نام `MASK_FREEZES` جدا شده و پاک‌سازی خودکار انجامشان نمی‌دهد) |

پاک‌سازی خودکار به‌طور پیش‌فرض خاموش است (مقدار آستانهٔ آماده ۹۰٪).

سود: **نامعلوم**. خالی کردن working set یعنی صفحه‌ها دوباره با page fault برمی‌گردند ([مایکروسافت](https://learn.microsoft.com/en-us/windows/win32/memory/working-set))؛ عددِ «رم مصرفی» پایین می‌آید ولی برنامه‌ها همان داده را دوباره لازم دارند.

---

## بخش ۲: ابزارهای بسته

چون کدشان بسته است، کلید رجیستری‌هایشان را حدس نزده‌ام. آنچه سازنده نگفته، «نامعلوم» است.

### ISLC (Wagnardsoft)
وقتی دو شرط با هم برقرار شوند (standby بزرگ‌تر از یک حد **و** حافظهٔ آزاد کمتر از حدی) standby list را خالی می‌کند؛ گزینهٔ timer resolution هم دارد. (جستجو) — صفحهٔ سازنده و ghacks هر دو ۴۰۳ دادند. آزمون کنترل‌شده‌ای از اثرش بر frame time پیدا نشد؛ فقط گزارش کاربران. با بستن برنامه برمی‌گردد.

### Process Lasso (Bitsum)
- **ProBalance** ([مستند](https://bitsum.com/apps/process-lasso/docs/algorithms/probalance/)): اولویت پروسس پس‌زمینه‌ای که CPU را قبضه کرده موقتاً پایین می‌آورد (معمولاً Below Normal) و بعد برمی‌گرداند. پیش‌فرض روشن. بهبود پاسخ‌دهی **ادعا** است و عدد و روشی ندارد.
- **Timer resolution** ([مستند](https://bitsum.com/apps/process-lasso/docs/rules/timer-resolution/)): خود سازنده می‌نویسد دربارهٔ اثربخشی کلی‌اش نمی‌تواند چیزی بگوید.
- Performance Mode: هنگام اجرای بازی طرح برق پرکارایی می‌گذارد. (جستجو)
- خطر کم، برگشت‌پذیر. اولویت Realtime خطرناک است.

### Razer Cortex
[صفحهٔ رسمی](https://www.razer.com/cortex/booster): هنگام بازی برنامه‌ها و پروسس‌های «غیرضروری» را می‌بندد، رم آزاد می‌کند، CPU sleep را خاموش و یک هسته را ترجیحاً به بازی می‌دهد، و بعد برمی‌گرداند. فهرست دقیق سرویس‌ها و کلیدها **نامعلوم**. ادعای بالا رفتن FPS بدون عدد است.

**اندازه** ([XDA، ۲۰۲۵-۱۱-۱۸](https://www.xda-developers.com/i-tested-multiple-pc-game-modes-heres-what-works-best/): Ryzen 5 7600X، RTX 4070 Ti Super، ۳۲GB، 1440p؛ نسخهٔ ویندوز و تعداد اجرا گفته نشده):

| بازی | بدون | با Cortex | 1% low |
|---|---|---|---|
| Fortnite | 165 | 152 (‎−7.9%) | — |
| The Last of Us Part II | 150 | 153 (‎+2.0%) | ‎+10.1% |
| Hogwarts Legacy | 183 | 206 (‎+12.6%) | ‎+13.0% |

یعنی نتیجه بسته به بازی است و می‌تواند منفی باشد.

### ExitLag (و سرویس‌های مشابه)
طبق گفتهٔ شرکت، ترافیک بازی را از چند مسیر از سرورهای خودش می‌فرستد و «FPS Boost» هم دارد. (جستجو؛ سایت رسمی ۴۰۳ داد.) آزمون مستقل معتبری برای پینگ یا FPS پیدا نشد. منطقاً فقط وقتی مسیر ISP تا سرور بازی بد باشد می‌تواند کمک کند. **خطرها:** ترافیک از شرکت سوم می‌گذرد، اشتراک پولی است، و «FPS Boost»ش نامعلوم است. با قطع آن برمی‌گردد.

### SG TCP Optimizer
[مستندات SpeedGuide](https://www.speedguide.net/articles/tcp-optimizer-4-documentation-windows-7-8-10-2012-5821) (نسخهٔ ۴.۱.۱، ۲۰۲۱): auto-tuning/RWIN، MTU، congestion provider، RSS، RSC (خاموش برای بازی)، ECN، offloadها، LSO، timestamps، `NetworkThrottlingIndex`، `SystemResponsiveness`، Nagle (`TcpAckFrequency`، `TcpNoDelay`، `TcpDelAckTicks`)، پورت‌ها و حافظهٔ شبکه. آزمون رسمی ندارد. خطر: تنظیم غلط سرعت یا پایداری شبکه را خراب می‌کند؛ قبلش از تنظیمات پشتیبان بگیرید.

---

## بخش ۳: جدول اصلی تغییرها

| تغییر | ابزارها | شواهد سود | خطر | برگشت |
|---|---|---|---|---|
| خاموش کردن VBS / Memory Integrity | Atlas (پیش‌فرض)، ReviOS | **اندازه** ولی کم و متغیر؛ پایین‌تر | **زیاد**: حفاظت کرنل کم می‌شود؛ نیاز ضدتقلب‌ها به آن بررسی نشد | بله (با UEFI lock سخت‌تر) |
| حذف/خاموش کردن Defender | ReviOS (پیش‌فرض)، Atlas (اختیاری) | نامعلوم | **بسیار زیاد** | سخت |
| خاموش کردن mitigationها (پردازنده، SEHOP، CFG، DEP) | Atlas (اختیاری) | نامعلوم برای بازی | **زیاد** | بله |
| خاموش کردن آپدیت خودکار / Windows Update | Atlas (آپدیت خودکار: پیش‌فرض)، برنامهٔ ما (Game mode موقت؛ پروفایل «Disabled» دائمی) | فقط جلوگیری از دانلود و نصب وسط بازی | زیاد اگر دائمی بماند | بله |
| خاموش کردن فشرده‌سازی حافظه | ReviOS | نامعلوم | دستگاه کم‌رم زودتر به دیسک می‌رود (استنباط) | بله |
| خاموش کردن سرویس‌ها (`SysMain`، `WSearch`، تله‌متری) | اغلب آن‌ها | **نامعلوم** برای FPS | متوسط: جستجو و باز شدن برنامه کند می‌شود | بله |
| ادغام svchost | WinUtil، ReviOS | نامعلوم | متوسط | بله |
| پاک‌سازی standby | ISLC؛ Mem Reduct (پیش‌فرض فقط کم‌اولویت) | نامعلوم؛ فقط گزارش کاربر | کم تا متوسط: داده دوباره از دیسک خوانده می‌شود | خودبه‌خود |
| خالی کردن working set | Mem Reduct؛ احتمالاً Cortex («آزاد کردن رم»، روشش گفته نشده) | نامعلوم | مکث بعد از پاک‌سازی (page fault) | خودبه‌خود |
| Timer resolution بالا | ISLC، Process Lasso، Atlas (اختیاری) | **سازوکار**، سود بازی اثبات‌نشده. از ویندوز ۱۰ نسخهٔ 2004 درخواستِ معمولی دیگر سراسری نیست ([مایکروسافت](https://learn.microsoft.com/en-us/windows/win32/api/timeapi/nf-timeapi-timebeginperiod))؛ Atlas (و طبق جستجو ISLC) می‌توانند رفتار سراسری را برگردانند | مصرف برق بیشتر | بله |
| `SystemResponsiveness` | Optimizer (1)، Atlas (10)، TCP Optimizer | مقدار زیر ۱۰ **مغایر**؛ مقدار ۱۰ **سازوکار** | کم | بله |
| `NetworkThrottlingIndex=FFFFFFFF` | Optimizer، TCP Optimizer | نامعلوم (مستند رسمی برایش پیدا نشد) | کم تا متوسط | بله |
| Nagle / `TcpAckFrequency=1` | TCP Optimizer | **سازوکار** فقط برای TCP؛ بازی‌های UDP اثر نمی‌گیرند (دانش عمومی). [مایکروسافت](https://learn.microsoft.com/en-us/troubleshoot/windows-server/networking/registry-entry-control-tcp-acknowledgment-behavior) تغییرِ پیش‌فرض را بدون مطالعه توصیه نمی‌کند | متوسط | بله |
| خاموش کردن صرفه‌جویی کارت شبکه | Atlas، Sophia | **سازوکار**؛ پینگ اندازه‌گیری نشده | کم؛ باتری لپ‌تاپ | بله |
| تغییر DNS | ابزار ما و بسیاری دیگر | فقط سرعت ترجمهٔ نام؛ **انتظار نداشته باشید پینگ داخل بازی عوض شود** (سازوکار، دانش عمومی) | کم | بله |
| مسیر دیگر (ExitLag) | ExitLag | **ادعا** | حریم خصوصی، هزینه | بله |
| طرح برق High/Ultimate | Sophia، Process Lasso | **سازوکار**؛ سود FPS بررسی نشد | برق و دما | بله |
| HAGS | Sophia | **سازوکار**: [مایکروسافت](https://devblogs.microsoft.com/directx/hardware-accelerated-gpu-scheduling/) گفته کاربر نباید تغییر محسوسی ببیند (۲۰۲۰)؛ Frame Generation انویدیا آن را لازم دارد (دانش عمومی) | کم | بله + ری‌استارت |
| Game Mode | WinUtil، Optimizer | سود کوچک، بیشتر در ثبات فریم (جستجو) | کم | بله |
| خاموش کردن Game DVR | Sophia، Win11Debloat، Atlas | **نامعلوم**؛ آزمون اندازه‌گیری‌شده‌ای پیدا نشد (منطقاً وقتی ضبط پس‌زمینه روشن است هزینه دارد) | ضبط از دست می‌رود | بله |
| خاموش کردن FSO | Atlas (اختیاری) | نامعلوم | متوسط | بله |
| `Win32PrioritySeparation=0x26` | Atlas، ReviOS | همان پیش‌فرض (طبق Atlas) | — | بله |
| اولویت پایین برای پس‌زمینه | Process Lasso | **ادعا** | کم | خودبه‌خود |
| شتاب ماوس خاموش | WinUtil، Atlas، Win11Debloat، ما | ثبات نشانه‌گیری (سلیقه)؛ دلیلی برای کم شدن تأخیر نیست | ندارد | بله |
| `bcdedit`: `useplatformclock`، `disabledynamictick` (HPET) | Optimizer | نامعلوم | متوسط: تنظیم بوت | بله |
| MMCSS `Tasks\Games` | Optimizer | نامعلوم | کم | بله (کلید پاک می‌شود) |
| خاموش کردن برنامه‌های پس‌زمینه | WinUtil، Atlas، ما | نامعلوم برای FPS | اعلان‌ها و همگام‌سازی برنامه‌ها قطع می‌شود | بله |
| خاموش کردن Delivery Optimization | WinUtil، Sophia، Win11Debloat، ما | فقط جلوگیری از اشتراک آپلود؛ برای FPS نامعلوم | کم | بله |
| کم کردن جلوه‌های تصویری | WinUtil، ما | نامعلوم در بازی تمام‌صفحه | ظاهر | بله |
| IPv6 / Teredo | WinUtil، ما | نامعلوم برای پینگ | متوسط: بعضی سرویس‌های Xbox/IPv6 (استنباط) | بله |
| حذف برنامه‌ها و اجزای ویندوز | WinUtil، Win11Debloat، Atlas، ReviOS | نامعلوم | زیاد برای اجزای سیستمی | سخت؛ نصب دوباره |
| خاموش کردن Fault Tolerant Heap | Atlas | **سازوکار** فقط برای برنامه‌ای که بارها crash کرده | برنامهٔ ناپایدار بیشتر می‌افتد (استنباط) | بله |
| مسدود کردن exe با IFEO و تغییر `PerfOptions` | ReviOS | نامعلوم | متوسط: رفتار پنهان و سخت برای عیب‌یابی | بله (پاک کردن کلید) |
| خاموش کردن زمان آخرین دسترسی NTFS و نام 8.3 | ReviOS | نامعلوم برای بازی | برنامه‌های خیلی قدیمی (استنباط) | بله |
| RSC، LSO، MTU، auto-tuning | TCP Optimizer | نامعلوم | متوسط: سرعت و پایداری شبکه | بله، اگر قبلش پشتیبان بگیرید |
| کوتاه کردن timeoutهای بستن برنامه | Optimizer | ربطی به FPS ندارد | از دست رفتن کار ذخیره‌نشده | بله |

### دربارهٔ عدد VBS
**اندازه** ([XDA، ۲۰۲۶-۰۹-۱۴](https://www.xda-developers.com/windows-11-is-flipping-a-hidden-setting-next-month-that-costs-gamers-real-performance-heres-how-much/): یک دستگاه با Ryzen 5 7600X و RTX 4070 Ti Super، ‏1080p Low، میانگین سه اجرا؛ نسخهٔ ویندوز و درایور گفته نشده):

| بازی | میانگین FPS: روشن ← خاموش | 1% low: روشن ← خاموش |
|---|---|---|
| Counter-Strike 2 | 398.2 ← 404.8 (‎+1.7%) | 167.3 ← 158.6 (‎−5.2%) |
| Cyberpunk 2077 | 183.1 ← 186.5 (‎+1.9%) | 116.8 ← 124.5 (‎+6.6%) |

یعنی میانگین کمی بهتر می‌شود، ولی 1% low در این دو بازی در دو جهت مخالف رفت؛ نویسنده هم توصیه کرده روشن بماند.

- [مستند مایکروسافت](https://learn.microsoft.com/en-us/windows/security/hardware-security/enable-virtualization-based-protection-of-code-integrity): روی پردازنده‌های قدیمی‌تر از Intel Kaby Lake و AMD Zen 2 (بدون MBEC/GMET) اثرش بیشتر است.
- ارقام قدیمی‌تر و بالاتر (تا حدود ۱۰٪) از Tom's Hardware است؛ متن آن مقاله‌ها باز نشد و مبنای این گزارش نیست.

### دربارهٔ Atlas/ReviOS در مجموع
آزمون مستقل، دقیق و تازه‌ای از مقایسه‌شان با ویندوز ۱۱ استاندارد پیدا نشد؛ آنچه هست تک‌نفره و متناقض است (جستجو).

---

## بخش ۴: مقایسه با Mazesta Test

### آنچه داریم

| قابلیت | توضیح |
|---|---|
| Game mode (`GameBoost`) | ۹ سرویس (`wuauserv`، `UsoSvc`، `BITS`، `DoSvc`، `DiagTrack`، `MapsBroker`، `WerSvc`، `WSearch`، `SysMain`) + `Spooler` اختیاری؛ متوقف و غیرفعال می‌کند، وضعیت قبلی ذخیره و برگردانده می‌شود. **دستی** است، با اجرای بازی خودکار نمی‌شود |
| Tweaks | برگرفته از WinUtil، بدون حذف برنامه و اجزای ویندوز: تله‌متری، Delivery Optimization، Widgets، Game DVR، برنامه‌های پس‌زمینه، جلوه‌ها، IPv4، Teredo، Game Mode، شتاب ماوس و … (نقطهٔ بازیابی و پاک‌سازی temp کارِ یک‌باره‌اند و برگشت ندارند) |
| Windows Update | سه پروفایل: پیش‌فرض، «پیشنهادی» (آپدیت ویژگی ۳۶۵ و کیفی ۴ روز عقب) و **«غیرفعال»** که آپدیت خودکار را خاموش و `wuauserv`/`UsoSvc` را **دائمی** غیرفعال می‌کند (برگشت با انتخاب پیش‌فرض) |
| طرح برق | فهرست، تعویض، افزودن Ultimate Performance |
| HAGS | فقط نمایش + باز کردن تنظیمات ویندوز |
| VBS / HVCI | وضعیت در مشخصات سیستم خوانده و نشان داده می‌شود |
| شبکه | آزمون و انتخاب DNS، عیب‌یابی و تعمیر اتصال، سنجش کیفیت اینترنت (پینگ، jitter، افت بسته) |
| شروع خودکار | خاموش/روشن کردن برنامه‌ها و سرویس‌های startup |
| فریم | `FrameRateMonitor` با ETW: ‏FPS، ‏1% و 0.1% low، بدون تزریق (برای نمایش زنده در overlay) |

آزاد کردن رم نداریم. `EmptyWorkingSet` در `MemoryProbe` فقط پیش از **تست رم** است تا تست به حافظهٔ بیشتری برسد، نه برای بازی.

نسبت به ابزارهای تهاجمی محافظه‌کارتریم: اجزای ویندوز را حذف نمی‌کنیم و حفاظت آنتی‌ویروس یا کرنل را خاموش نمی‌کنیم. این را نگه داریم. تنها استثنای امنیتی، پروفایل «غیرفعال» Windows Update است که وصله‌های امنیتی را هم متوقف می‌کند.

### نکته‌هایی دربارهٔ خود برنامه (کد تغییر نکرد)
1. متن `Tweak_GameDvr_Note` با قطعیت می‌گوید ضبط پس‌زمینه «هزینهٔ فریم» دارد. منبع اندازه‌گیری‌شده‌ای پیدا نکردم؛ بهتر است «می‌تواند» باشد یا خودمان اندازه بگیریم.
2. متن `Pref_GameMode_Note` («اولویت به بازی و عقب انداختن آپدیت») در این بررسی با مستند مایکروسافت تطبیق داده نشد.
3. تا وقتی Game mode روشن است Windows Update غیرفعال است. چون دستی است، کاربر ممکن است فراموش کند؛ یک یادآور ارزش دارد.
4. WinUtil برای Game Mode کلید `AllowAutoGameMode` را هم می‌نویسد؛ ما فقط `AutoGameModeEnabled`. اثرش بررسی نشد.
5. Tweakهای «Location» و «Telemetry» ما سبک‌تر از WinUtilِ امروزند (سرویس را غیرفعال نمی‌کنند). اگر عمدی است، اشکالی نیست.

## بخش ۵: پیشنهاد

### ارزش اضافه کردن (به ترتیب)
1. **سنجش قبل و بعد:** ضبط مثلاً ۶۰ ثانیه از فریمِ بازی (میانگین، 1% و 0.1% low)، تغییر، ضبط دوباره، و گزارش اختلاف همراه با نوسانِ دو اجرای یکسان. اگر اختلاف داخل نوسان بود بنویسیم «تفاوتی دیده نشد». اندازه‌گیر فریم را داریم و امروز فقط overlay از آن استفاده می‌کند؛ ضبط و مقایسه باید ساخته شود. در ابزارهای بررسی‌شده چنین اثباتی ندیدم. قدم اول می‌تواند روی همان Game mode باشد.
2. **کارت «چه چیزی الان منابع می‌گیرد»:** پروسس‌های پرمصرف CPU/رم/دیسک/شبکه با عدد واقعی (فهرست پروسسی که صفحهٔ Shield دارد برای فایروال است، نه مصرف منابع؛ کارت مصرف منابع پیدا نکردم)؛ بستن به انتخاب خود کاربر.
3. **کارت VBS/Memory Integrity** کنار تنظیمات بازی: وضعیت فعلی (داریم)، توضیح صادقانهٔ سود و خطر، دکمهٔ باز کردن صفحهٔ Windows Security. خودمان خاموشش نکنیم.
4. **یادآور Game mode** (مثلاً بعد از ری‌استارت اگر هنوز روشن است). خودکار شدن با اجرای بازی فقط اگر سنجش بند ۱ سودی نشان داد.
5. در صفحهٔ شبکه توضیح کوتاه: «DNS سرعت پیدا کردن نشانی است، نه پینگ داخل بازی».

### فقط پس از اندازه‌گیری خودمان
- خاموش کردن صرفه‌جویی کارت شبکه (برگشت‌پذیر، با ذخیرهٔ مقدار قبلی)
- اولویت پایین برای پس‌زمینه هنگام بازی

### اضافه نکنیم
پاک‌سازی رم و standby، timer resolution سراسری، دستکاری `SystemResponsiveness`/`NetworkThrottlingIndex`/Nagle، دستکاری HPET و `bcdedit`، خاموش کردن Defender یا mitigationها، حذف اجزای ویندوز. دلیل: یا سود اثبات‌شده ندارند یا خطرشان بزرگ‌تر از سود است.

## آنچه بررسی نشد
- هیچ ابزاری اجرا نشد؛ رفتار واقعی ممکن است با کد یا مستند فرق داشته باشد.
- از پروژه‌های متن‌باز فقط فایل‌ها و موارد مرتبط با کارایی خوانده شد، نه همهٔ خط‌ها. برای Atlas بیشتر به فهرستِ تولیدشده از کد (`docs/catalog`) تکیه شد. ابزار داخلی ReviOS‏ (`revitool`) خوانده نشد.
- صفحه‌های ExitLag، ISLC/Wagnardsoft، ghacks و BetterFPS باز نشدند؛ متن مقاله‌های Tom's Hardware هم.
- سازگاری ضدتقلب‌ها با این تغییرها بررسی نشد.
