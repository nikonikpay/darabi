<?php
/**
 * Plugin Name: Mazesta Lean
 * Description: برنامه‌ی کارمندان وقتی چیزی از سایت می‌خواند، فقط Mazesta Connect بالا می‌آید، نه همه‌ی افزونه‌ها و پوسته. برای خاموش کردن، همین فایل را پاک کنید.
 * Version: 1.0.0
 *
 * Goes in wp-content/mu-plugins (plugins there load before the list of active plugins is read).
 * Only reading (GET) of /wp-json/mazesta/v1/staff/...: a write may move the stock, which MZC_Woo sends to the WooCommerce product in the same request,
 * and the sign-in may have other plugins' checks on it. Everything else loads the site as always.
 */
if (!defined('ABSPATH')) { exit; }

(static function () {
    // WordPress lets ?_method= / X-HTTP-Method-Override turn a GET into a write and ?rest_route= turn the address into another one: those load the whole site
    if (!isset($_SERVER['REQUEST_METHOD'], $_SERVER['REQUEST_URI']) || $_SERVER['REQUEST_METHOD'] !== 'GET' || isset($_GET['_method']) || isset($_GET['rest_route']) || isset($_SERVER['HTTP_X_HTTP_METHOD_OVERRIDE'])
        || !preg_match('#^/wp-json/mazesta/v1/staff/[A-Za-z0-9/_-]+(\?|$)#', $_SERVER['REQUEST_URI'])) { return; }

    add_filter('option_active_plugins', static function ($on) {
        $keep = array_values(array_intersect((array) $on, array('mazesta-connect/mazesta-connect.php')));
        return $keep ?: $on;
    });
    $none = static function () { return __DIR__ . '/no-theme'; };   // a folder that is not there: no functions.php to run
    add_filter('template_directory', $none); add_filter('stylesheet_directory', $none);

    // what is worked out without the other plugins must never be kept: the shop's and the pages' addresses would be lost for the whole site
    foreach (array('rewrite_rules', 'active_plugins') as $o) { add_filter('pre_update_option_' . $o, static function ($new, $old) { return $old; }, PHP_INT_MAX, 2); }

    // LiteSpeed's plugin is not there to be told: the server itself is, before anything can answer
    header('X-LiteSpeed-Cache-Control: no-cache'); header('X-Mazesta-Lean: 1');
})();
