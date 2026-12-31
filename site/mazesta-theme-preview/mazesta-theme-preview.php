<?php
/**
 * Plugin Name: Mazesta Theme Preview
 * Description: Shows the new Mazesta theme on the real site to the administrator who asks for it, and to nobody else. Visitors, search engines and the page cache keep the current theme. Remove it after the change of theme.
 * Version: 1.0.0
 * Requires PHP: 8.1
 * Author: Mazesta
 *
 * @package mazesta
 */

defined( 'ABSPATH' ) || exit;

const MZ_PREVIEW        = 'mazesta';
const MZ_PREVIEW_COOKIE = 'mz_theme_preview';

/** Whether this request is an administrator's preview. The cookie alone opens nothing: the sign-in is asked too. */
function mz_preview_on(): bool {
	static $on = null;
	return $on ??= isset( $_COOKIE[ MZ_PREVIEW_COOKIE ] ) && ( ! is_admin() || wp_doing_ajax() ) && current_user_can( 'switch_themes' )
		&& is_string( $_COOKIE[ MZ_PREVIEW_COOKIE ] ) && hash_equals( mz_preview_key(), $_COOKIE[ MZ_PREVIEW_COOKIE ] ) && wp_get_theme( MZ_PREVIEW )->exists();
}

/** The cookie's value: one person's, and dead with that person's sign-in. */
function mz_preview_key(): string {
	return hash_hmac( 'sha256', get_current_user_id() . '|' . wp_get_session_token(), wp_salt( 'auth' ) );
}

// Before the theme's files are loaded; the user functions are there since `plugins_loaded`.
add_action(
	'setup_theme',
	function (): void {
		if ( ! mz_preview_on() ) {
			return;
		}
		add_filter( 'pre_option_template', fn() => MZ_PREVIEW );
		add_filter( 'pre_option_stylesheet', fn() => MZ_PREVIEW );
		// What is made in a preview is one person's: no cache may keep it.
		defined( 'DONOTCACHEPAGE' ) || define( 'DONOTCACHEPAGE', true );
		add_action( 'send_headers', 'nocache_headers' );
		add_action( 'init', fn() => do_action( 'litespeed_control_set_nocache', 'mazesta theme preview' ) );
		add_action( 'wp_footer', 'mz_preview_bar' );
	},
	1
);

/** The way out, always in sight: a preview forgotten is a site misread. */
function mz_preview_bar(): void {
	printf(
		'<p style="position:fixed;inset-block-end:90px;inset-inline-start:14px;z-index:99999;margin:0;padding:8px 14px;border-radius:999px;background:#ffd400;color:#17160f;font:600 13px/1.6 Vazirmatn,sans-serif">پیش‌نمایش قالب جدید؛ فقط شما می‌بینید. <a style="color:inherit;text-decoration:underline" href="%s">پایان پیش‌نمایش</a></p>',
		esc_url( mz_preview_link( 'off' ) )
	);
}

/** The address that starts or ends the preview. */
function mz_preview_link( string $do ): string {
	return wp_nonce_url( admin_url( 'admin-post.php?action=mz_theme_preview&do=' . $do ), 'mz_theme_preview' );
}

add_action(
	'admin_post_mz_theme_preview',
	function (): void {
		if ( ! current_user_can( 'switch_themes' ) ) {
			wp_die( esc_html( 'اجازه‌ی این کار را ندارید.' ), '', array( 'response' => 403 ) );
		}
		check_admin_referer( 'mz_theme_preview' );
		$on = isset( $_GET['do'] ) && 'on' === $_GET['do'];
		setcookie(
			MZ_PREVIEW_COOKIE,
			$on ? mz_preview_key() : '',
			array( 'expires' => $on ? 0 : 1, 'path' => '/', 'secure' => is_ssl(), 'httponly' => true, 'samesite' => 'Lax' )
		);
		wp_safe_redirect( $on ? home_url( '/' ) : admin_url( 'themes.php' ) );
		exit;
	}
);

add_action(
	'admin_notices',
	function (): void {
		if ( 'themes' !== get_current_screen()->id || ! current_user_can( 'switch_themes' ) || get_option( 'template' ) === MZ_PREVIEW ) {
			return;
		}
		if ( ! wp_get_theme( MZ_PREVIEW )->exists() ) {
			echo '<div class="notice notice-warning"><p>قالب مازستا هنوز نصب نشده است؛ اول فایل mazesta-theme.zip را از «افزودن پوسته» بارگذاری کنید و <strong>فعال نکنید</strong>.</p></div>';
			return;
		}
		printf(
			'<div class="notice notice-info"><p>قالب جدید مازستا را روی همین سایت ببینید؛ بازدیدکننده‌ها همان قالب فعلی را می‌بینند. <a class="button button-primary" href="%s">شروع پیش‌نمایش</a> <a class="button" href="%s">پایان پیش‌نمایش</a></p></div>',
			esc_url( mz_preview_link( 'on' ) ),
			esc_url( mz_preview_link( 'off' ) )
		);
	}
);
