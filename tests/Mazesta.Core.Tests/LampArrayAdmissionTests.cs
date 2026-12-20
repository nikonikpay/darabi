using Xunit; using Mazesta.Core.Rgb;
namespace Mazesta.Core.Tests;

public class LampArrayAdmissionTests
{
    private const string Lenovo = @"\\?\HID#VID_048D&PID_C195&MI_00#8&2a1b&0&0000#{ad5acd2c-7c5e-4d8c-bb5b-4f1a6dd2c5f1}";
    private const string Asus = @"\\?\HID#VID_0B05&PID_19B6&MI_02#7&1c&0&0000#{ad5acd2c-7c5e-4d8c-bb5b-4f1a6dd2c5f1}";

    [Fact] public void Ids_come_from_a_hid_path() => Assert.Equal(((ushort)0x048D, (ushort)0xC195), LampArrayAdmission.ParseIds(Lenovo));
    [Fact] public void A_path_that_is_not_a_usb_hid_has_no_ids() { Assert.Null(LampArrayAdmission.ParseIds(@"\\?\ACPI#PNP0303#4&1")); Assert.Null(LampArrayAdmission.ParseIds(null)); Assert.Null(LampArrayAdmission.ParseIds(@"\\?\HID#VID_ZZZZ&PID_0001#x")); }
    [Fact] public void A_legion_keyboard_on_a_lenovo_is_admitted() => Assert.Equal(LampFamily.Lenovo, LampArrayAdmission.Match(Lenovo, "LENOVO", "82JU Legion 5 15ACH6H"));
    [Fact] public void A_loq_is_admitted() => Assert.Equal(LampFamily.Lenovo, LampArrayAdmission.Match(Lenovo, "LENOVO", "83DV LOQ 15IRH8"));
    [Fact] public void A_lenovo_that_is_not_a_legion_is_not() => Assert.Null(LampArrayAdmission.Match(Lenovo, "LENOVO", "ThinkPad X1 Carbon"));
    [Fact] public void An_unlisted_lenovo_keyboard_id_is_not() => Assert.Null(LampArrayAdmission.Match(@"\\?\HID#VID_048D&PID_1234&MI_00#x", "LENOVO", "Legion 5"));
    [Fact] public void A_rog_or_tuf_on_an_asustek_is_admitted() { Assert.Equal(LampFamily.Asus, LampArrayAdmission.Match(Asus, "ASUSTeK COMPUTER INC.", "ROG Strix G513QM")); Assert.Equal(LampFamily.Asus, LampArrayAdmission.Match(Asus, "ASUSTeK COMPUTER INC.", "TUF Gaming A15 FA507NV")); }
    [Fact] public void An_asus_that_is_neither_is_not() => Assert.Null(LampArrayAdmission.Match(Asus, "ASUSTeK COMPUTER INC.", "VivoBook S 15"));
    [Fact] public void The_keyboards_id_and_the_makers_name_must_agree() { Assert.Null(LampArrayAdmission.Match(Asus, "LENOVO", "ROG Legion")); Assert.Null(LampArrayAdmission.Match(Lenovo, "ASUSTeK COMPUTER INC.", "ROG Legion")); }
    [Fact] public void A_word_inside_a_longer_one_does_not_count() => Assert.Null(LampArrayAdmission.Match(Asus, "ASUSTeK COMPUTER INC.", "STROGANOFF"));
    [Fact] public void Per_key_needs_many_lamps_and_the_letters() { Assert.True(LampArrayAdmission.PerKey(104, 26)); Assert.False(LampArrayAdmission.PerKey(4, 0)); Assert.False(LampArrayAdmission.PerKey(104, 10)); }
    [Fact] public void The_period_is_never_below_the_keyboards_own() { Assert.Equal(34, LampArrayAdmission.PeriodMs(0)); Assert.Equal(34, LampArrayAdmission.PeriodMs(10)); Assert.Equal(50, LampArrayAdmission.PeriodMs(49.2)); }
}
