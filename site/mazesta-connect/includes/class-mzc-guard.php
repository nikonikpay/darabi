<?php
if (!defined('ABSPATH')) { exit; }

/**
 * The site's own protection, whatever the theme: browser rules on every page, sign-in names kept in, and a brake on password guessing.
 * Strict-Transport-Security is left to the CDN, and scripts are not restricted by the policy here: the chat, statistics and payment plugins bring their own from outside.
 */
final class MZC_Guard
{
    const TRIES = 8;      // wrong passwords for one name from one address in fifteen minutes
    const TRIES_IP = 100; // and from one address for any name in an hour (many homes share an address, so not low)

    public static function boot()
    {
        add_action('send_headers', array(__CLASS__, 'headers'));
        add_filter('rest_endpoints', array(__CLASS__, 'no_user_list'));
        add_filter('request', array(__CLASS__, 'no_author_number'));
        add_filter('authenticate', array(__CLASS__, 'brake'), 99, 2);
        add_action('wp_login_failed', array(__CLASS__, 'failed'), 10, 2);
        add_filter('xmlrpc_enabled', '__return_false');
        add_filter('xmlrpc_methods', function ($m) { unset($m['pingback.ping'], $m['pingback.extensions.getPingbacks'], $m['system.multicall']); return $m; });
    }

    public static function headers()
    {
        if (headers_sent()) { return; }
        header('X-Content-Type-Options: nosniff');
        header('X-Frame-Options: SAMEORIGIN');
        header('Referrer-Policy: strict-origin-when-cross-origin');
        header('Permissions-Policy: camera=(), microphone=(), geolocation=()');
        header("Content-Security-Policy: frame-ancestors 'self'; base-uri 'self'; object-src 'none'");
    }

    /** The list of users, with their sign-in names, is for those who write on the site. */
    public static function no_user_list($r)
    {
        if (!current_user_can('edit_posts')) { foreach (array_keys($r) as $k) { if (strpos($k, '/wp/v2/users') === 0) { unset($r[$k]); } } }
        return $r;
    }

    /** ?author=1 answers with that user's sign-in name, in the address it sends to or in the page's title: asked by number, there is no such page. The authors' own pages stay where they are. */
    public static function no_author_number($vars) { return isset($_GET['author']) && !is_admin() && !current_user_can('edit_posts') ? array('error' => '404') : $vars; }

    private static function slot($name) { return 'pw:' . md5(Mazesta_Connect::client_ip() . '|' . strtolower(trim((string) $name))); }

    /** Past the limit even the right password is refused, or the answer would tell which guess was right. The same words for a wrong name and a wrong password. */
    public static function brake($user, $name)
    {
        if ((string) $name === '') { return $user; }
        if (Mazesta_Connect::hit(self::slot($name), 900, 0) >= self::TRIES || Mazesta_Connect::hit('pwip:' . md5(Mazesta_Connect::client_ip()), 3600, 0) >= self::TRIES_IP) { return new WP_Error('mzc_wait', 'رمز چند بار اشتباه وارد شده است؛ ۱۵ دقیقه دیگر دوباره امتحان کنید.'); }
        if (is_wp_error($user) && in_array($user->get_error_code(), array('invalid_username', 'invalid_email', 'incorrect_password'), true)) { return new WP_Error('incorrect_password', 'نام کاربری یا رمز عبور درست نیست.'); }
        return $user;
    }

    public static function failed($name, $error = null)
    {
        if (is_wp_error($error) && $error->get_error_code() === 'mzc_wait') { return; }
        Mazesta_Connect::hit(self::slot($name), 900); Mazesta_Connect::hit('pwip:' . md5(Mazesta_Connect::client_ip()), 3600);
    }
}
