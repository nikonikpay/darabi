<?php
/**
 * One product.
 *
 * @package mazesta
 * @version 1.6.4
 */

defined( 'ABSPATH' ) || exit;
get_header();
echo '<div class="h-wrap m-page m-product">';
mz_crumbs();
do_action( 'woocommerce_before_main_content' );
while ( have_posts() ) {
	the_post();
	wc_get_template_part( 'content', 'single-product' );
}
do_action( 'woocommerce_after_main_content' );
echo '</div>';
get_footer();
