<?php
/**
 * One product inside WooCommerce's own lists (related, upsells, shortcodes).
 *
 * @package mazesta
 * @version 9.4.0
 */

defined( 'ABSPATH' ) || exit;
global $product;
if ( ! is_a( $product, WC_Product::class ) || ! $product->is_visible() ) {
	return;
}
echo '<li ';
wc_product_class( '', $product );
echo '>';
mz_product_card( $product );
echo '</li>';
