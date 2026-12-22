using Mazesta.Core.Ai;
namespace Mazesta.Core.Search;

public enum QuickKind { App, Setting, Tool }

/// <summary>Something the quick search opens that is not a file: an installed program, a page of Windows, a tool of Mazesta's own.</summary>
/// <param name="Words">Other names people type for it, Persian and English, beside its title.</param>
/// <param name="Target">What is opened: a program's id in Windows' Apps folder, a settings address or a file of Windows, or a tool's id.</param>
public sealed record QuickItem(QuickKind Kind, string Title, string Words, string Target, string? Args = null, string Glyph = "")
{
    internal string TitleKey { get; } = AppGuide.Normalize(Title).Trim();
    internal string WordsKey { get; } = " " + AppGuide.Normalize(Words).Trim();
}

/// <summary>Finds those items as a person types. Unlike the assistant's matching (a whole known name inside a sentence), each typed piece only has to begin a word.</summary>
public static class QuickMatch
{
    /// <summary>0 the title itself, 1 the title starts with it, 2 every piece begins a word of the title, 3 of its other names too, 4 found inside the title; -1 no match.</summary>
    public static int Rank(QuickItem item, string text)
    {
        string q = AppGuide.Normalize(text).Trim(); if (q.Length == 0) return -1;
        if (item.TitleKey == q) return 0;
        if (item.TitleKey.StartsWith(q, StringComparison.Ordinal)) return 1;
        string title = " " + item.TitleKey; int rank = 2;
        foreach (var piece in q.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (title.Contains(" " + piece, StringComparison.Ordinal)) continue;
            if (item.WordsKey.Contains(" " + piece, StringComparison.Ordinal)) rank = Math.Max(rank, 3);
            else if (piece.Length >= 3 && title.Contains(piece, StringComparison.Ordinal)) rank = 4;   // one or two letters inside a word match nearly everything
            else return -1;
        }
        return rank;
    }

    /// <summary>The matches, best first: the title itself, then those whose title fits, the most used of them first (<paramref name="used"/>), then the closer and the shorter title.</summary>
    public static List<(int Rank, QuickItem Item)> Find(IEnumerable<QuickItem> items, string text, Func<QuickItem, double>? used = null) => Order(items.Select(i => (Rank(i, text), i)).Where(x => x.Item1 >= 0), used);

    public static List<(int Rank, QuickItem Item)> Order(IEnumerable<(int Rank, QuickItem Item)> found, Func<QuickItem, double>? used = null) =>
        [.. found.OrderBy(x => x.Rank == 0 ? 0 : x.Rank <= 2 ? 1 : 2).ThenByDescending(x => used?.Invoke(x.Item) ?? 0).ThenBy(x => x.Rank).ThenBy(x => x.Item.Title.Length)];
}

/// <summary>The pages of Windows the quick search opens: Windows' own settings addresses, and its older tools with the names <see cref="WindowsActions"/> already knows.</summary>
public static class QuickPages
{
    private sealed record Page(string Fa, string En, string Glyph, string File, string? Args, string Words);
    private static Page S(string uri, string glyph, string fa, string en, string words = "") => new(fa, en, glyph, "ms-settings:" + uri, null, words);
    // a window the assistant opens too: its target and its names come from there
    private static Page W(string id, string glyph, string fa, string en, string words = "") { var p = WindowsActions.Place(id)!; return new(fa, en, glyph, p.File, p.Arguments, string.Join(' ', p.Words) + " " + words); }

    private static readonly Page[] All =
    [
        S("", "\uE713", "تنظیمات ویندوز", "Windows Settings", "ستینگ"),
        S("display", "\uE7F4", "نمایشگر", "Display", "صفحه نمایش مانیتور رزولوشن وضوح مقیاس screen resolution scale monitor hdr"),
        S("nightlight", "\uE708", "نور شب", "Night light", "فیلتر آبی blue light"),
        S("display-advanced", "\uE7F4", "نمایشگر پیشرفته (نرخ نوسازی)", "Advanced display (refresh rate)", "هرتز رفرش ریت hz hertz"),
        S("display-advancedgraphics", "\uE7F4", "گرافیک برنامه‌ها", "Graphics settings", "کارت گرافیک gpu"),
        S("sound", "\uE767", "صدا", "Sound", "بلندگو اسپیکر ولوم میکروفون speaker volume microphone audio output"),
        S("apps-volume", "\uE767", "میکسر صدای ویندوز", "Volume mixer", "صدای برنامه ها sound"),
        W("sound", "\uE767", "دستگاه‌های پخش و ضبط صدا", "Sound devices (classic)", "پلی بک playback recording speaker"),
        S("notifications", "\uEA8F", "اعلان‌ها", "Notifications", "نوتیفیکیشن"),
        S("quiethours", "\uE708", "تمرکز (مزاحم نشوید)", "Focus (do not disturb)", "فوکوس"),
        S("powersleep", "\uE7E8", "برق و خواب", "Power & sleep", "پاور اسلیپ باتری خاموش battery screen off"),
        W("poweroptions", "\uE7E8", "طرح‌های برق", "Power Options", "انرژی پلن plan"),
        S("storagesense", "\uEDA2", "فضای ذخیره‌سازی", "Storage", "هارد دیسک حافظه پاکسازی disk space clean"),
        S("multitasking", "\uE7C4", "چندوظیفگی", "Multitasking", "اسنپ snap دسکتاپ مجازی virtual desktops"),
        S("clipboard", "\uE77F", "کلیپ‌بورد", "Clipboard", "کپی تاریخچه history copy"),
        S("remotedesktop", "\uE8AF", "ریموت دسکتاپ", "Remote Desktop", "اتصال از راه دور rdp"),
        S("bluetooth", "\uE702", "بلوتوث و دستگاه‌ها", "Bluetooth & devices", "هدفون headphone"),
        S("printers", "\uE749", "چاپگر و اسکنر", "Printers & scanners", "پرینتر"),
        S("mousetouchpad", "\uE962", "ماوس", "Mouse", "موس نشانگر سرعت pointer speed"),
        S("devices-touchpad", "\uE962", "تاچ‌پد", "Touchpad", "صفحه لمسی"),
        S("typing", "\uE765", "تایپ", "Typing", "کیبورد صفحه کلید keyboard"),
        S("usb", "\uE88E", "USB", "USB", "یو اس بی فلش"),
        S("autoplay", "\uE768", "پخش خودکار", "AutoPlay", "اتوپلی فلش usb"),
        S("network-status", "\uE774", "شبکه و اینترنت", "Network & internet", "نتورک وضعیت"),
        S("network-wifi", "\uE701", "وای‌فای", "Wi-Fi", "وایفای بی سیم wifi wireless"),
        S("network-ethernet", "\uE839", "شبکهٔ کابلی", "Ethernet", "اترنت lan"),
        S("network-vpn", "\uE705", "وی‌پی‌ان", "VPN", "فیلترشکن"),
        S("network-proxy", "\uE774", "پروکسی", "Proxy", "پراکسی"),
        S("network-mobilehotspot", "\uE88A", "هات‌اسپات", "Mobile hotspot", "اشتراک اینترنت tethering"),
        S("network-airplanemode", "\uE709", "حالت پرواز", "Airplane mode", "هواپیما"),
        S("datausage", "\uE774", "مصرف داده", "Data usage", "اینترنت حجم"),
        W("netconn", "\uE839", "اتصالات و کارت‌های شبکه", "Network Connections", "ip dns adapter آی پی"),
        S("personalization", "\uE771", "شخصی‌سازی", "Personalization", "ظاهر تم"),
        S("personalization-background", "\uE8B9", "پس‌زمینهٔ دسکتاپ", "Desktop background", "والپیپر عکس زمینه wallpaper"),
        S("personalization-colors", "\uE790", "رنگ‌ها و حالت تاریک", "Colors & dark mode", "دارک مود تیره روشن light theme"),
        S("themes", "\uE771", "تم‌ها", "Themes", "پوسته آیکون دسکتاپ icons"),
        S("lockscreen", "\uE72E", "صفحهٔ قفل", "Lock screen", "لاک اسکرین"),
        S("personalization-start", "\uE8FC", "منوی استارت", "Start menu", "شروع"),
        S("taskbar", "\uE90E", "نوار وظیفه", "Taskbar", "تسکبار تسک بار"),
        S("fonts", "\uE8D2", "فونت‌ها", "Fonts", "قلم"),
        S("appsfeatures", "\uE71D", "برنامه‌های نصب‌شده", "Installed apps", "حذف برنامه اناینستال uninstall remove"),
        W("programs", "\uE71D", "حذف برنامه (کنترل پنل)", "Programs and Features"),
        S("defaultapps", "\uE71D", "برنامه‌های پیش‌فرض", "Default apps", "دیفالت مرورگر browser"),
        S("optionalfeatures", "\uE710", "قابلیت‌های اختیاری", "Optional features", "ویژگی"),
        S("startupapps", "\uE7B5", "برنامه‌های شروع خودکار", "Startup apps", "استارتاپ استارت آپ autorun"),
        S("yourinfo", "\uE77B", "حساب کاربری", "Your account", "اکانت کاربر پروفایل user profile"),
        S("signinoptions", "\uE72E", "روش‌های ورود (رمز و PIN)", "Sign-in options (password, PIN)", "پسورد عبور پین اثر انگشت hello fingerprint"),
        S("otherusers", "\uE716", "کاربران دیگر", "Other users", "خانواده family accounts"),
        S("dateandtime", "\uE823", "تاریخ و ساعت", "Date & time", "زمان منطقه clock zone"),
        S("regionlanguage", "\uE774", "زبان و منطقه", "Language & region", "کیبورد فارسی انگلیسی صفحه کلید keyboard persian"),
        S("speech", "\uE720", "گفتار", "Speech", "تشخیص صدا voice"),
        S("gaming-gamemode", "\uE7FC", "حالت بازی", "Game Mode", "گیم مود"),
        S("gaming-gamebar", "\uE7FC", "نوار بازی", "Game Bar", "گیم بار xbox ایکس باکس"),
        S("easeofaccess-display", "\uE776", "اندازهٔ متن", "Text size", "بزرگ نوشته دسترسی accessibility"),
        S("easeofaccess-mousepointer", "\uE776", "نشانگر ماوس", "Mouse pointer", "موس دسترسی accessibility cursor"),
        S("easeofaccess-magnifier", "\uE776", "ذره‌بین", "Magnifier", "بزرگنمایی accessibility"),
        S("privacy", "\uEA18", "حریم خصوصی", "Privacy & security", "امنیت"),
        S("privacy-location", "\uE707", "دسترسی به مکان", "Location access", "لوکیشن موقعیت gps"),
        S("privacy-webcam", "\uE722", "دسترسی به دوربین", "Camera access", "وبکم webcam"),
        S("privacy-microphone", "\uE720", "دسترسی به میکروفون", "Microphone access", "میکروفن"),
        S("cortana-windowssearch", "\uE721", "جستجوی ویندوز", "Searching Windows", "ایندکس index"),
        S("windowsupdate", "\uE895", "به‌روزرسانی ویندوز", "Windows Update", "آپدیت بروزرسانی"),
        S("windowsupdate-history", "\uE81C", "تاریخچهٔ به‌روزرسانی", "Update history", "آپدیت بروزرسانی حذف uninstall updates"),
        S("recovery", "\uE777", "بازیابی و ریست ویندوز", "Recovery & reset", "ریکاوری تعویض this pc"),
        S("troubleshoot", "\uE90F", "عیب‌یابی", "Troubleshoot", "مشکل تعمیر fix"),
        S("activation", "\uE73E", "فعال‌سازی ویندوز", "Activation", "اکتیو لایسنس license product key"),
        S("developers", "\uEC7A", "برنامه‌نویسان", "For developers", "توسعه دهنده mode"),
        S("about", "\uE946", "دربارهٔ سیستم", "About this PC", "مشخصات نام کامپیوتر specs rename"),
        W("defender", "\uE83D", "امنیت ویندوز", "Windows Security", "آنتی ویروس antivirus virus"),
        W("firewall", "\uE83D", "فایروال ویندوز", "Windows Firewall", "دیوار آتش"),
        W("bitlocker", "\uE72E", "بیت‌لاکر", "BitLocker", "رمزگذاری encryption"),
        W("thispc", "\uE7F8", "این کامپیوتر", "This PC"),
        W("downloads", "\uE896", "پوشهٔ دانلودها", "Downloads", "دانلود"),
        W("recycle", "\uE74D", "سطل بازیافت", "Recycle Bin", "حذف شده deleted"),
        W("control", "\uE713", "کنترل پنل", "Control Panel"),
        W("devmgr", "\uE772", "مدیریت دستگاه‌ها", "Device Manager", "درایور driver"),
        W("taskmgr", "\uE9D9", "تسک منیجر", "Task Manager", "مدیریت وظایف برنامه های باز process"),
        W("diskmgmt", "\uEDA2", "مدیریت دیسک", "Disk Management", "پارتیشن partition"),
        W("services", "\uE713", "سرویس‌ها", "Services"),
        W("events", "\uE7BA", "نمایش رویدادها", "Event Viewer", "خطا لاگ error log"),
        W("reliability", "\uE9D9", "تاریخچهٔ پایداری", "Reliability Monitor", "خطا کرش crash"),
        W("dxdiag", "\uE9D9", "ابزار تشخیص DirectX", "DirectX Diagnostic Tool"),
        W("msinfo", "\uE946", "اطلاعات سیستم", "System Information", "مشخصات specs"),
        W("winver", "\uE946", "نسخهٔ ویندوز", "About Windows"),
    ];

    /// <summary>The pages titled in one language, found by their names in both.</summary>
    public static IReadOnlyList<QuickItem> Items(bool fa) => [.. All.Select(p => new QuickItem(QuickKind.Setting, fa ? p.Fa : p.En, (fa ? p.En : p.Fa) + " " + p.Words, p.File, p.Args, p.Glyph))];
}
