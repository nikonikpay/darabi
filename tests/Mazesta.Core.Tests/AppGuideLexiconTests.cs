using Xunit; using Mazesta.Core.Ai;
namespace Mazesta.Core.Tests;

/// <summary>Everyday questions a user types to the assistant (written as a service-shop customer would), and what the app must do with each.
/// The words themselves are in <c>Ai/ai-lexicon.json</c>.</summary>
public class AppGuideLexiconTests
{
    private static AiRoute R(string t) => AppGuide.Route(t);
    [Theory]
    [InlineData("راهنما", "help"), InlineData("آموزش برنامه", "help"), InlineData("پیام ها", "messages"), InlineData("سرعت دانلود", "benchmarks"), InlineData("پیام جدید دارم؟", "messages"),
     InlineData("زبان برنامه رو انگلیسی کن", "settings"), InlineData("ولتاژ گرافیک رو کم کن", "tuning"), InlineData("پلن پرفورمنس رو فعال کن", "play"),
     InlineData("پاکسازی ویندوز", "tools"), InlineData("آپدیت ویندوز گیر کرده", "tools"), InlineData("پاک کردن temp", "tools"),InlineData("اینترنت وصل نیست", "tools"), InlineData("یه برنامه رو بلاک کن", "shield"), InlineData("تله متری ویندوز رو خاموش کن", "tweaks"),
     InlineData("ویندوز آپدیت رو خاموش کن", "updates"), InlineData("برنامه رو آپدیت کن", "appupdate"), InlineData("رنگ رم ها رو قرمز کن", "lights"), InlineData("نور سیستم رو خاموش کن", "lights"),
     InlineData("نمودار فن گرافیک رو میخوام", "tuning"), InlineData("فن رو نشونم بده", "fans"), InlineData("صفحه حالت بازی", "play"), InlineData("ایکس ام پی رو فعال کنم", "tuning"), InlineData("تاریخچه دما", "monitoring"), InlineData("نتیجه بررسی دستی رو بفرست به فرم سرویس", "checks"), InlineData("پورت usb ها رو تست کن", "checks"), InlineData("نمایشگر کولر دیپ کول کار نمیکنه", "lights"), InlineData("صفحه کولر رو بچرخون", "lights"), InlineData("میخوام گیف روی کولر بزارم", "lights"), InlineData("عکس کولر رو عوض کن", "lights"),
     InlineData("خروجی pdf از مشخصات بگیر", "system"), InlineData("مشخصات سیستم رو pdf کن", "system"),
     InlineData("سیستمم از اسلیپ خودش روشن میشه", "wake"), InlineData("wake on lan رو خاموش کن", "wake"), InlineData("روند سیستم رو ماه به ماه نشون بده", "trend"), InlineData("از درایورها بکاپ بگیر", "drivers"), InlineData("فایل های تکراری رو پیدا کن", "tools"), InlineData("dpc latency رو نشون بده", "tools"), InlineData("یه والپیپر متحرک میخوام", "wallpaper"), InlineData("set a live wallpaper", "wallpaper"), InlineData("کلید بازیابی درایو", "storage"), InlineData("هارد نو یا دست دوم", "storage"), InlineData("is this a used drive", "storage"),
     InlineData("فایل پاک نمیشه میگه در برنامه دیگری باز است", "tools"), InlineData("unlock a locked file", "tools"),
     InlineData("درایو سی پر شده", "tools"), InlineData("حجم پوشه ها رو ببینم", "tools"), InlineData("show me the folder size", "tools"),
     InlineData("حجم عکس ها رو کم کن", "tools"), InlineData("resize photo", "tools"),
     InlineData("اسم چند فایل رو یکجا عوض کنم", "tools"), InlineData("batch rename", "tools"),
     InlineData("کد رنگ یه نقطه از صفحه رو بگیرم", "tools"), InlineData("color picker", "tools"), InlineData("روی ریوجین عکس بذارم", "lights"), InlineData("ryujin lcd gif", "lights"), InlineData("منوی دایره‌ای", "tools"), InlineData("radial menu", "tools"), InlineData("یه pdf رو تبدیل به عکس کنم", "tools"), InlineData("تغییر فرمت عکس", "tools"), InlineData("psd to jpg", "tools"), InlineData("یه فایل رو پیدا کنم", "tools"), InlineData("سرچ فایل تو کل کامپیوتر", "tools"), InlineData("file search", "tools"), InlineData("جستجو در یک پوشه خاص", "tools"), InlineData("جستجو در درایو دی", "tools"), InlineData("search in a folder", "tools"), InlineData("صدای هر برنامه رو جدا تنظیم کنم", "tools"), InlineData("volume mixer", "tools")]
    public void An_everyday_request_shows_the_place_where_it_is_done(string text, string page) { var r = R(text); Assert.True(r.Intent == AiIntent.Navigate && r.Place?.Page == page, $"{text}: {r.Intent} {r.Place?.Page}"); }

    [Theory, InlineData("توقف آپدیت ویندوز"), InlineData("pause windows update")]
    public void Holding_updates_back_shows_the_pause_box(string text) { var r = R(text); Assert.True(r.Place is { Page: "updates", Target: "pause" }, $"{text}: {r.Intent} {r.Place?.Page}/{r.Place?.Target}"); }

    [Theory, InlineData("ویندوزم کنده چیکار کنم"), InlineData("کامپیوترم کند شده"), InlineData("سیستمم هنگ میکنه"), InlineData("چرا کامپیوترم خودش ری استارت میشه"), InlineData("چرا بازی ها لگ دارن"), InlineData("فن لپ تاپم خیلی سر و صدا میکنه")]
    public void A_complaint_is_answered_by_the_app_never_as_a_spec_or_a_page(string text) { var r = R(text); Assert.True(r.Intent == AiIntent.Complaint, $"{text}: {r.Intent} {r.Place?.Page}/{r.Part}"); }

    [Theory, InlineData("cpu چند درجه است", "cpu"), InlineData("گرم میشه سیستمم", null), InlineData("لپ تاپم خیلی داغ میکنه", null), InlineData("چقدر برق مصرف میکنه", null)]
    public void A_question_of_heat_or_power_reads_the_sensors(string text, string? part) { var r = R(text); Assert.True(r.Intent == AiIntent.Sensors && r.Part == part, $"{text}: {r.Intent} {r.Part}"); }

    [Theory, InlineData("کارت گرافیکم داغه", "heat"), InlineData("is my GPU hot", "heat"), InlineData("هات اسپات کارت گرافیک چنده", "hotspot"), InlineData("دمای هات اسپات", "hotspot"),
     InlineData("gpu hotspot temperature", "hotspot"), InlineData("what's my GPU temperature", null), InlineData("دمای کارت گرافیکم چنده", null)]
    public void The_cards_heat_and_hot_spot_read_its_sensors(string text, string? focus) { var r = R(text); Assert.True(r.Intent == AiIntent.Sensors && r.Part == "gpu" && r.Kind == "Temperature" && r.Focus == focus, $"{text}: {r.Intent} {r.Part} {r.Kind} {r.Focus}"); }

    [Theory, InlineData("بیت لاکر روشنه", AiIntent.BitLocker), InlineData("درایوم رمزگذاری شده", AiIntent.BitLocker), InlineData("is bitlocker on", AiIntent.BitLocker), InlineData("بیت لاکر", AiIntent.WinOpen),
     InlineData("کدوم هارد خرابه", AiIntent.DriveHealth), InlineData("which drive is failing", AiIntent.DriveHealth), InlineData("هارد هام سالمن", AiIntent.DriveHealth), InlineData("سلامت هاردم چطوره", AiIntent.Tests),
     InlineData("کارتم آندرولت شده", AiIntent.GpuTuning), InlineData("is my gpu overclocked", AiIntent.GpuTuning), InlineData("کارت گرافیکم اورکلاک شده", AiIntent.GpuTuning),
     InlineData("اندرولت کن", AiIntent.Navigate), InlineData("undervolt my gpu", AiIntent.Navigate)]
    public void Bitlocker_a_drives_health_and_the_cards_tuning_are_read_and_told(string text, AiIntent intent) => Assert.True(R(text).Intent == intent, $"{text}: {R(text).Intent}");

    [Theory, InlineData("کیس گیمینگ پیشنهاد بده"), InlineData("یه کامپیوتر بخرم برای رندرینگ"), InlineData("قیمت چنده"), InlineData("شماره تماس مازستا"), InlineData("سلام"), InlineData("مرسی"), InlineData("تو کی هستی؟")]
    public void The_shop_and_small_talk_are_the_models(string text) => Assert.Equal(AiIntent.None, R(text).Intent);

    [Fact] public void A_state_question_is_not_a_how_to_and_the_highest_temperature_ever_is_the_reports()
    {
        Assert.True(R("سلامت هاردم چطوره").Intent == AiIntent.Tests, "سلامت هاردم چطوره: " + R("سلامت هاردم چطوره").Intent);
        Assert.True(R("چطوری سلامت رممو بررسی کنم؟").Intent == AiIntent.HowTo, "چطوری سلامت رممو بررسی کنم؟: " + R("چطوری سلامت رممو بررسی کنم؟").Intent);
        Assert.True(R("بالاترین دما چقدر بود").Intent == AiIntent.Report, "بالاترین دما چقدر بود: " + R("بالاترین دما چقدر بود").Intent);
        Assert.True(R("دمای cpu الان چنده").Intent == AiIntent.Sensors, "دمای cpu الان چنده: " + R("دمای cpu الان چنده").Intent);
        Assert.True(R("بنچمارک گرافیک").Intent == AiIntent.Benchmarks, "بنچمارک گرافیک: " + R("بنچمارک گرافیک").Intent);
        Assert.True(R("تست پایداری سیستم").Intent == AiIntent.Checkup, "تست پایداری سیستم: " + R("تست پایداری سیستم").Intent);
    }
    [Fact] public void A_battery_question_reads_the_battery_and_a_shop_question_makes_the_model_call_its_tools()
    {
        var r = R("باتری چند درصده"); Assert.True(r is { Intent: AiIntent.Feature, Feature: "battery", Place.Target: "battery" }, r.Intent.ToString());
        Assert.All(new[] { "مازستا چیه", "شماره تماس مازستا", "یه کامپیوتر بخرم برای رندرینگ", "قیمت چنده" }, t => Assert.True(AiAssistantPolicy.AsksToAct(t), t));
        Assert.False(AiAssistantPolicy.AsksToAct("سلام"));
        Assert.True(R("آی پی من چنده").Place?.Page == "network" && R("آی پی من چنده").Intent == AiIntent.Navigate);
    }
    [Theory, InlineData("سلامت باتری لپ تاپم چطوره", "battery"), InlineData("باتری رو چک کن", "battery"), InlineData("what is my battery health", "battery"), InlineData("پورت های usb رو بررسی کن", "usb"),
     InlineData("حالت بازی روشنه", "game_mode"), InlineData("پاور پلن چیه", "power_plan"), InlineData("what is my power plan", "power_plan"), InlineData("پروفایل فن چیه", "fans"), InlineData("هارد دست دوم هست", "drive_age"),
     InlineData("چی بیدارش کرد", "wake"), InlineData("هایبرنیت روشنه", "hibernate_and_page_file"), InlineData("حافظه مجازی چقدره", "hibernate_and_page_file"), InlineData("آپدیت ویندوز خاموشه", "windows_update"),
     InlineData("برنامه های استارتاپ چیه", "startup"), InlineData("روند سلامت چطوره", "trend"), InlineData("تاخیر درایور چقدره", "driver_latency"), InlineData("نسخه برنامه چنده", "app_update")]
    public void A_question_of_a_features_state_is_read(string text, string feature) { var r = R(text); Assert.True(r.Intent == AiIntent.Feature && r.Feature == feature, $"{text}: {r.Intent} {r.Feature} {r.Place?.Page}/{r.Place?.Target}"); }

    [Theory, InlineData("فن رو روی سایلنت بذار", "fans", "silent"), InlineData("فن گرافیک رو روی فول بذار", "gpu_fan", "full"), InlineData("set fans to auto please, do it", "fans", "auto"),
     InlineData("حالت بازی رو روشن کن", "game_mode", "on"), InlineData("حالت بازی رو غیرفعال کن", "game_mode", "off")]
    public void A_state_with_a_name_is_set_after_a_yes(string text, string feature, string value) { var r = R(text); Assert.True(r.Intent == AiIntent.FeatureSet && r.Feature == feature && r.FeatureValue == value, $"{text}: {r.Intent} {r.Feature} {r.FeatureValue}"); }
    [Theory, InlineData("فن رو روی سایلنت نذار، فقط توضیح بده"), InlineData("سرعت فن رو زیاد کن"), InlineData("دور فن ها چنده")]
    public void A_fan_with_no_profile_named_sets_nothing(string text) => Assert.NotEqual(AiIntent.FeatureSet, R(text).Intent);
    [Fact] public void Every_features_place_is_in_the_guide() => Assert.All(AppGuide.Features.Where(f => f.Page is not null), f => Assert.Contains(AppGuide.Places, p => p.Page == f.Page && (f.Target is null or "*" || p.Target == f.Target)));

    [Theory, InlineData("شبیه سازی سیالات"), InlineData("بنچمارک سیالات رو نشونم بده"), InlineData("cfd benchmark"), InlineData("fluid simulation")]
    public void A_question_of_fluid_simulation_shows_the_processors_water(string text) { var r = R(text); Assert.True(r.Place?.Target == "bench.cpu.water", $"{text}: {r.Intent} {r.Place?.Page}/{r.Place?.Target}"); }

    [Theory, InlineData("شبیه سازی انفجار", "bench.cpu.blast"), InlineData("بنچمارک انفجار کجاست", "bench.cpu.blast"), InlineData("شبیه سازی آب", "bench.cpu.water"), InlineData("water simulation", "bench.cpu.water")]
    public void Each_heavy_simulation_is_found_by_its_name(string text, string target) { var r = R(text); Assert.True(r.Place?.Target == target, $"{text}: {r.Intent} {r.Place?.Page}/{r.Place?.Target}"); }

    [Theory, InlineData("روشنایی والپیپر رو کم کن"), InlineData("والپیپر تصادفی میخوام"), InlineData("shuffle wallpaper")]
    public void The_live_wallpapers_options_are_found_by_name(string text) { var r = R(text); Assert.True(r.Place is { Page: "wallpaper", Target: "settings" }, $"{text}: {r.Intent} {r.Place?.Page}/{r.Place?.Target}"); }

    [Fact] public void A_drive_test_asked_for_by_name_runs_alone()
    {
        var r = R("تست نوشتن طولانی هارد رو انجام بده");
        Assert.Equal(AiIntent.Tests, r.Intent); Assert.Equal(["storage.sustained"], r.TestIds); Assert.DoesNotContain("storage", r.Areas ?? []);
        Assert.Null(R("تست هارد رو انجام بده").TestIds);
    }
    [Theory, InlineData("تنظیمات mcp کجاست؟"), InlineData("چطور هوش مصنوعی رو وصل کنم به برنامه؟"), InlineData("کلاد رو چطور به مازستا وصل کنم"), InlineData("how do I connect claude to this app")]
    public void The_ai_connection_is_found_by_name(string text) { var r = R(text); Assert.True(r.Place is { Page: "settings", Target: "mcp" }, $"{text}: {r.Intent} {r.Place?.Page}/{r.Place?.Target}"); }
    [Fact] public void Every_place_has_words_in_the_lexicon_and_no_word_is_blank()
    {
        Assert.All(AppGuide.Places, p => Assert.All(p.Words, w => Assert.False(string.IsNullOrWhiteSpace(w))));
    }
}
