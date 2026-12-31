<?php
/**
 * Any page. One that is still built with a page builder is shown as it was made, on a light plate, with its own styles.
 *
 * @package mazesta
 */

defined( 'ABSPATH' ) || exit;
$mz_built = ! mz_owns();
$mz_class = 'h-wrap m-page';
if ( function_exists( 'is_cart' ) ) {
	$mz_class .= is_cart() ? ' m-cart' : '';
	$mz_class .= is_checkout() ? ' m-checkout' : '';
	$mz_class .= is_account_page() ? ' m-account ' . ( is_user_logged_in() ? 'in' : 'out' ) : '';
}
// On the page after buying (and the other steps of checkout and account) the heading names that step.
$mz_step = function_exists( 'WC' ) ? WC()->query->get_endpoint_title( WC()->query->get_current_endpoint() ) : '';
$mz_bare = str_contains( $mz_class, 'm-account' );
get_header();
while ( have_posts() ) :
	the_post();
	ob_start();
	the_content();
	$mz_body = ob_get_clean();
	?>
	<div class="<?php echo esc_attr( $mz_class ); ?>">
		<?php
		if ( ! $mz_bare ) {
			mz_crumbs();
		}
		if ( $mz_bare ) {
			echo is_user_logged_in() ? '<h1 class="screen-reader-text">' . esc_html( $mz_step ? $mz_step : get_the_title() ) . '</h1>' : '';
		} elseif ( ! str_contains( $mz_body, '<h1' ) ) {
			echo '<header class="m-title"><h1>' . esc_html( $mz_step ? $mz_step : get_the_title() ) . '</h1></header>';
		}
		if ( $mz_built ) {
			echo '<div class="m-legacy" data-theme="light">' . $mz_body . '</div>'; // phpcs:ignore WordPress.Security.EscapeOutput.OutputNotEscaped -- the_content().
		} elseif ( mz_is_shop_page() ) {
			echo $mz_body; // phpcs:ignore WordPress.Security.EscapeOutput.OutputNotEscaped -- the_content().
		} else {
			echo '<div class="m-prose">' . $mz_body . '</div>'; // phpcs:ignore WordPress.Security.EscapeOutput.OutputNotEscaped -- the_content().
			wp_link_pages();
		}
		if ( comments_open() && ! mz_is_shop_page() ) {
			comments_template();
		}
		?>
	</div>
	<?php
endwhile;
get_footer();
