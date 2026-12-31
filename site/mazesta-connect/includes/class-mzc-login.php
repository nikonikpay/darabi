<?php
if (!defined('ABSPATH')) { exit; }

/**
 * Signing in to the site itself (the WordPress / WooCommerce account) with a mobile number and an SMS code, and the customer's CRM history in that account.
 * The theme draws it: it declares support 'mazesta-sms-login', so with a theme that does not, nothing of this answers.
 * What it holds to:
 *  - a phone number somebody typed into a profile proves nothing. The number an account is known by is the user meta META, written here only, after a code sent to it was typed back;
 *    the CRM's records are shown by that number alone;
 *  - a code is six digits, five minutes, five tries, once; it is tied to the browser that asked (the challenge), to signing in or to linking one account, and kept only as an HMAC;
 *  - whoever asks gets the same answer, account or not; limits per address, per number and for the whole site, below the SMS cap the portal shares;
 *  - people of the shop (any role but customer / subscriber) never get in by SMS: a stolen SIM must not open the site's management.
 */
final class MZC_Login
{
    const META = '_mzc_mobile';
    const MINUTES = 5;
    const PER_HOUR = 120;   // codes for the whole site; MZC_Sms::CODES_PER_HOUR is what is shared with the portal and the app

    public static function boot()
    {
        add_action('rest_api_init', array(__CLASS__, 'routes'));
        add_action('after_setup_theme', array(__CLASS__, 'offer'), 99);
        add_filter('mazesta_account', array(__CLASS__, 'account'));
        add_action('template_redirect', array(__CLASS__, 'post_software'));
        add_action('edit_user_profile', array(__CLASS__, 'admin_row'));
        add_action('edit_user_profile_update', array(__CLASS__, 'admin_unlink'));
    }

    public static function on() { $s = MZC_Sms::settings(); return current_theme_supports('mazesta-sms-login') && empty($s['no_login']) && MZC_Sms::configured(); }
    public static function offer() { if (self::on()) { add_action('mazesta_sms_login', array(__CLASS__, 'form')); } }

    public static function routes()
    {
        foreach (array('code' => 'rest_code', 'verify' => 'rest_verify') as $p => $fn) {
            register_rest_route(Mazesta_Connect::NS, '/login/' . $p, array('methods' => 'POST', 'callback' => array(__CLASS__, $fn), 'permission_callback' => array(__CLASS__, 'own_page')));
        }
    }

    /** Only a page of this site may ask: WordPress answers REST calls from any origin with credentials, and a sign-in planted from another site would put a visitor in a stranger's account. */
    public static function own_page()
    {
        $o = isset($_SERVER['HTTP_ORIGIN']) ? wp_parse_url((string) $_SERVER['HTTP_ORIGIN']) : null; $h = wp_parse_url(home_url());
        $same = is_array($o) && isset($o['host'], $o['scheme']) && $o['scheme'] === $h['scheme'] && strtolower($o['host']) === strtolower($h['host']) && (isset($o['port']) ? $o['port'] : 0) === (isset($h['port']) ? $h['port'] : 0);
        return $same ? true : new WP_Error('mzc_origin', 'این درخواست از صفحهٔ سایت نیامده است.', array('status' => 403));
    }

    private static function t() { return MZC_Crm_Db::t('login_codes'); }
    private static function at($s = 0) { return gmdate('Y-m-d H:i:s', time() + $s); }
    private static function fail($msg, $st = 400) { return Mazesta_Connect::fresh(array('error' => $msg), $st); }
    private static function hash($uid, $mobile, $challenge, $code) { return hash_hmac('sha256', 'site-login|' . $uid . '|' . $mobile . '|' . $challenge . '|' . $code, wp_salt('auth')); }
    private static function field($p, $k) { return is_array($p) && isset($p[$k]) && is_string($p[$k]) ? $p[$k] : ''; }

    public static function rest_code($req)
    {
        if (!self::on() || !MZC_Crm_Db::db()) { return self::fail('ورود با پیامک فعلاً در دسترس نیست؛ با رمز عبور وارد شوید.', 503); }
        if (!Mazesta_Connect::allowed('lgc', 20)) { return self::fail('درخواست‌ها زیاد بود؛ یک ساعت دیگر دوباره امتحان کنید.', 429); }
        $mobile = MZC_Crm::mobile(self::field($req->get_json_params(), 'mobile'));
        if ($mobile === '') { return self::fail('شمارهٔ موبایل درست نیست (مثل 09121234567).'); }
        $db = MZC_Crm_Db::db(); $t = self::t();
        $db->query($db->prepare("DELETE FROM `$t` WHERE created < %s", self::at(-DAY_IN_SECONDS)));
        $n = $db->get_row($db->prepare("SELECT COUNT(*) AS day, COALESCE(SUM(created > %s), 0) AS now FROM `$t` WHERE mobile = %s", self::at(-900), $mobile), ARRAY_A);
        if (!$n || (int) $n['now'] >= 3 || (int) $n['day'] >= 10) { return self::fail('برای این شماره چند کد فرستاده شده است؛ کمی بعد دوباره امتحان کنید.', 429); }
        if (Mazesta_Connect::hit('sms:login', 3600) > self::PER_HOUR) { return self::fail('ورود با پیامک شلوغ است؛ کمی بعد امتحان کنید یا با رمز وارد شوید.', 429); }
        $code = (string) random_int(100000, 999999); $challenge = bin2hex(random_bytes(16));
        if (!$db->insert($t, array('challenge' => $challenge, 'mobile' => $mobile, 'code_hash' => self::hash(get_current_user_id(), $mobile, $challenge, $code), 'expires' => self::at(self::MINUTES * 60), 'attempts' => 0, 'created' => self::at()))) { return self::fail('ورود با پیامک فعلاً در دسترس نیست.', 503); }
        $s = MZC_Sms::settings(); $text = str_replace('{code}', $code, (string) $s['text']);
        // The last line ties the code to this site, so a phone offers it here and not on a look-alike (WebOTP / iOS). A gateway pattern carries only the code.
        if ($s['template'] === '') { $text .= "\n\n@" . wp_parse_url(home_url(), PHP_URL_HOST) . ' #' . $code; }
        $r = MZC_Sms::send($mobile, $text, $code);
        if ($r !== true) { error_log('Mazesta Connect: sign-in SMS not sent: ' . $r); return self::fail('پیامک فرستاده نشد؛ کمی بعد دوباره امتحان کنید.', 502); }
        return Mazesta_Connect::fresh(array('challenge' => $challenge, 'minutes' => self::MINUTES));
    }

    public static function rest_verify($req)
    {
        if (!self::on() || !MZC_Crm_Db::db()) { return self::fail('ورود با پیامک فعلاً در دسترس نیست؛ با رمز عبور وارد شوید.', 503); }
        if (!Mazesta_Connect::allowed('lgv', 60)) { return self::fail('درخواست‌ها زیاد بود؛ یک ساعت دیگر دوباره امتحان کنید.', 429); }
        $p = $req->get_json_params(); $mobile = MZC_Crm::mobile(self::field($p, 'mobile')); $ch = self::field($p, 'challenge');
        $code = preg_replace('/\D+/', '', MZC_Crm::digits(self::field($p, 'code')));
        if ($mobile === '' || strlen($code) !== 6 || !preg_match('/^[a-f0-9]{32}$/', $ch)) { return self::fail('کد شش‌رقمی را وارد کنید.'); }
        $db = MZC_Crm_Db::db(); $t = self::t(); $uid = get_current_user_id();
        $wrong = self::fail('کد درست نیست یا منقضی شده است.', 401);
        // the try is counted before the code is looked at, in one statement, so many calls at once cannot have more than five
        if ((int) $db->query($db->prepare("UPDATE `$t` SET attempts = attempts + 1 WHERE challenge = %s AND mobile = %s AND attempts < 5 AND expires > %s", $ch, $mobile, self::at())) !== 1) { return $wrong; }
        $h = (string) $db->get_var($db->prepare("SELECT code_hash FROM `$t` WHERE challenge = %s", $ch));
        if (!hash_equals($h, self::hash($uid, $mobile, $ch, $code))) { return $wrong; }
        if ((int) $db->query($db->prepare("UPDATE `$t` SET attempts = 99 WHERE challenge = %s AND attempts < 99", $ch)) !== 1) { return $wrong; }   // used once, by one caller
        global $wpdb; $lock = 'mzc_login_' . md5($mobile); $wpdb->get_var($wpdb->prepare('SELECT GET_LOCK(%s, 5)', $lock));   // two codes of one number at once must not make two accounts
        $r = $uid ? self::link($uid, $mobile) : self::enter($mobile, !empty($p['remember']));
        $wpdb->get_var($wpdb->prepare('SELECT RELEASE_LOCK(%s)', $lock));
        if (is_string($r)) { return self::fail($r, 409); }
        $home = function_exists('wc_get_page_permalink') ? wc_get_page_permalink('myaccount') : home_url('/');
        return Mazesta_Connect::fresh(array('go' => wp_validate_redirect(esc_url_raw(self::field($p, 'go')), $home)));
    }

    /** The account(s) that proved this number. */
    private static function owners($mobile) { return get_users(array('meta_key' => self::META, 'meta_value' => $mobile, 'number' => 2, 'fields' => 'ID')); }

    private static function plain_customer($uid) { $u = get_userdata($uid); return $u && !array_diff($u->roles, array('customer', 'subscriber')) && !user_can($u, 'edit_posts') && !user_can($u, 'manage_options'); }

    private static function link($uid, $mobile)
    {
        $o = self::owners($mobile);
        if ($o && (int) $o[0] !== (int) $uid) { return 'این شماره به حساب دیگری وصل است؛ از حساب خارج شوید و با همین شماره وارد شوید.'; }
        update_user_meta($uid, self::META, $mobile);
        return true;
    }

    /** Signs the owner of a proven number in: their account, the one old account that surely is theirs, or a new one. True, or what to tell them. */
    private static function enter($mobile, $remember)
    {
        $o = self::owners($mobile);
        if (!$o) {
            $old = self::old_accounts($mobile);
            if (count($old) > 1) { return 'چند حساب قدیمی با این شماره خرید کرده‌اند. یک بار با رمز وارد حساب خودتان شوید و همان‌جا شماره را تأیید کنید.'; }
            $id = $old ? $old[0] : wp_insert_user(array('user_login' => 'mz' . bin2hex(random_bytes(6)), 'user_pass' => wp_generate_password(40, true, true), 'display_name' => 'مشتری مازستا', 'role' => get_role('customer') ? 'customer' : 'subscriber'));
            if (is_wp_error($id)) { error_log('Mazesta Connect: account not made: ' . $id->get_error_message()); return 'حساب ساخته نشد؛ لطفاً با ما تماس بگیرید.'; }
            $o = array((int) $id);
            if (!self::plain_customer($id)) { return 'برای این حساب با رمز عبور وارد شوید.'; }
            update_user_meta($id, self::META, $mobile);
            if ($old) {   // whoever was signed in there signs in again, and the owner of the e-mail hears of it
                WP_Session_Tokens::get_instance($id)->destroy_all(); $m = get_userdata($id)->user_email;
                if ($m) { wp_mail($m, 'ورود با موبایل به حساب مازستا', 'ورود با پیامک برای شمارهٔ ' . substr($mobile, 0, 4) . '***' . substr($mobile, -3) . " به حساب شما در سایت مازستا وصل شد.\nاگر این کار شما نبوده است با ما تماس بگیرید: 021-41139"); }
            } else { update_user_meta($id, 'billing_phone', $mobile); }
        }
        if (count($o) > 1 || !self::plain_customer((int) $o[0])) { return 'برای این حساب با رمز عبور وارد شوید.'; }
        $u = get_userdata((int) $o[0]);
        wp_set_current_user($u->ID); wp_set_auth_cookie($u->ID, $remember);
        do_action('wp_login', $u->user_login, $u);
        return true;
    }

    /**
     * Old accounts that are surely this number's: a customer's own account with an order that was completed with this phone. A phone merely written in a profile is not enough -
     * anybody can write yours there, wait for you to sign in, and read what you add.
     */
    private static function old_accounts($mobile)
    {
        if (!function_exists('wc_get_orders')) { return array(); }
        $m = substr($mobile, 1); $out = array();
        foreach (get_users(array('meta_key' => 'billing_phone', 'meta_value' => array($mobile, $m, '98' . $m, '+98' . $m, '0098' . $m), 'meta_compare' => 'IN', 'number' => 10, 'fields' => 'ID')) as $id) {
            if (get_user_meta($id, self::META, true) || !self::plain_customer((int) $id)) { continue; }
            foreach (wc_get_orders(array('customer_id' => (int) $id, 'status' => array('wc-completed'), 'limit' => 20)) as $order) { if (MZC_Crm::mobile($order->get_billing_phone()) === $mobile) { $out[] = (int) $id; break; } }
        }
        return $out;
    }

    /** The two-step form; the theme's script drives every [data-sms]. */
    public static function form()
    {
        $in = is_user_logged_in(); $go = !$in && isset($_GET['redirect_to']) && is_string($_GET['redirect_to']) ? wp_validate_redirect(esc_url_raw(wp_unslash($_GET['redirect_to'])), '') : '';
        echo '<form class="l-form" data-sms="' . esc_url(rest_url(Mazesta_Connect::NS . '/login/')) . '" data-nonce="' . ($in ? esc_attr(wp_create_nonce('wp_rest')) : '') . '" data-go="' . esc_url($go) . '" novalidate>'
            . '<div data-step="mobile"><p class="form-row"><label for="mz-mobile">شماره موبایل</label><input class="input-text num" type="tel" id="mz-mobile" name="mobile" inputmode="numeric" autocomplete="tel-national" placeholder="09121234567" dir="ltr" maxlength="16" required></p>'
            . ($in ? '' : '<p class="form-row"><label class="woocommerce-form__label-for-checkbox"><input type="checkbox" name="remember"> <span>مرا به خاطر بسپار</span></label></p>')
            . '<button type="submit" class="button alt">فرستادن کد</button></div>'
            . '<div data-step="code" hidden><p class="form-row"><label for="mz-code">کد شش‌رقمی فرستاده‌شده به <span class="num" data-to></span></label><input class="input-text code" type="text" id="mz-code" name="code" inputmode="numeric" autocomplete="one-time-code" dir="ltr" maxlength="6"></p>'
            . '<button type="submit" class="button alt">' . ($in ? 'تأیید شماره' : 'ورود') . '</button><button type="button" class="again" data-again>فرستادن دوبارهٔ کد</button><button type="button" class="again" data-back>شمارهٔ دیگر</button></div>'
            . '<p class="say" role="status" aria-live="polite"></p><noscript>برای ورود با پیامک، جاوااسکریپت مرورگر باید روشن باشد.</noscript></form>';
    }

    /** The CRM customer of the signed-in user, by the number they proved; 0 without one. */
    public static function customer_id()
    {
        $m = is_user_logged_in() ? (string) get_user_meta(get_current_user_id(), self::META, true) : '';
        $c = $m !== '' && MZC_Crm_Db::db() ? MZC_Crm::customer_by_mobile($m) : null;
        return $c ? (int) $c['id'] : 0;
    }

    /** What the theme's account page shows: the proven number and the CRM's records of it (the same as the portal's, nothing more). */
    public static function account($x)
    {
        if (!is_user_logged_in()) { return $x; }
        $cid = self::customer_id();
        return array('on' => (bool) self::on(), 'mobile' => (string) get_user_meta(get_current_user_id(), self::META, true), 'crm' => $cid ? MZC_Portal::data($cid) : null);
    }

    /** The programs asked for on an open record, from the account page. */
    public static function post_software()
    {
        if (!isset($_POST['mzc_soft'])) { return; }
        if (!is_user_logged_in() || !isset($_POST['mzc_soft_nonce']) || !wp_verify_nonce(sanitize_text_field(wp_unslash($_POST['mzc_soft_nonce'])), 'mzc_soft')) { wp_die('این فرم کهنه شده است؛ به حساب برگردید و دوباره بفرستید.', '', array('response' => 403, 'back_link' => true)); }
        $cid = self::customer_id(); $g = function ($k) { return isset($_POST[$k]) && is_string($_POST[$k]) ? sanitize_textarea_field(wp_unslash($_POST[$k])) : ''; };
        $r = $cid ? MZC_Portal::soft_save($cid, $g('kind'), $g('number'), array_filter(array_map('trim', preg_split('/[\r\n,،]+/u', $g('items')))), $g('note')) : 'پرونده‌ای برای شما پیدا نشد.';
        if (function_exists('wc_add_notice')) { is_string($r) ? wc_add_notice(esc_html($r), 'error') : wc_add_notice('نرم‌افزارهای درخواستی ذخیره شد.'); }
        wp_safe_redirect(function_exists('wc_get_page_permalink') ? wc_get_page_permalink('myaccount') : home_url('/')); exit;
    }

    /** On a user's page in the dashboard: the proven number, and taking it off (a number that changed hands must not open its last owner's account). */
    public static function admin_row($u)
    {
        $m = (string) get_user_meta($u->ID, self::META, true); if ($m === '') { return; }
        echo '<h2>ورود با موبایل</h2><table class="form-table"><tr><th>شمارهٔ تأییدشده</th><td><code dir="ltr">' . esc_html($m) . '</code> <label><input type="checkbox" name="mzc_unlink" value="1"> جدا کردن از این حساب</label></td></tr></table>';
    }

    public static function admin_unlink($uid)
    {
        if (empty($_POST['mzc_unlink']) || !current_user_can('edit_user', $uid)) { return; }   // user-edit.php has checked its nonce before this hook
        delete_user_meta($uid, self::META); WP_Session_Tokens::get_instance($uid)->destroy_all();
    }
}
