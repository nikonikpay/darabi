<?php
/**
 * Mazesta theme. Presentation only: accounts, SMS sign-in and the CRM live in the Mazesta Connect plugin, so they
 * survive a change of theme.
 *
 * @package mazesta
 */

defined( 'ABSPATH' ) || exit;

define( 'MZ_DIR', get_template_directory() );
define( 'MZ_URI', get_template_directory_uri() );

require MZ_DIR . '/inc/content.php';
require MZ_DIR . '/inc/setup.php';
require MZ_DIR . '/inc/routes.php';
require MZ_DIR . '/inc/legacy.php';
if ( class_exists( 'WooCommerce' ) ) {
	require MZ_DIR . '/inc/shop.php';
}
