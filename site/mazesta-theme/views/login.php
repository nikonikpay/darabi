<?php
/**
 * The sign-in page. Signing in itself is WooCommerce's form and the Mazesta Connect plugin's mobile sign-in.
 *
 * @package mazesta
 */

defined( 'ABSPATH' ) || exit;
if ( is_user_logged_in() ) {
	wp_safe_redirect( mz_url( 'my-account' ) );
	exit;
}
defined( 'DONOTCACHEPAGE' ) || define( 'DONOTCACHEPAGE', true );
do_action( 'litespeed_control_set_nocache', 'mazesta login' );
nocache_headers();
get_header();
echo '<div class="h-wrap m-page m-account out"><div class="woocommerce">';
if ( function_exists( 'wc_get_template' ) ) {
	wc_print_notices();
	wc_get_template( 'myaccount/form-login.php' );
} else {
	wp_login_form();
}
echo '</div></div>';
get_footer();
