<?php
/**
 * The cart as a proforma to print. An empty cart goes back to the cart, as it always did at this address.
 *
 * @package mazesta
 */

defined( 'ABSPATH' ) || exit;
$mz_cart = function_exists( 'WC' ) ? WC()->cart : null;
if ( ! $mz_cart || $mz_cart->is_empty() ) {
	nocache_headers();
	wp_safe_redirect( function_exists( 'wc_get_cart_url' ) ? wc_get_cart_url() : home_url( '/' ) );
	exit;
}
// One buyer's cart: never from the cache.
defined( 'DONOTCACHEPAGE' ) || define( 'DONOTCACHEPAGE', true );
do_action( 'litespeed_control_set_nocache', 'mazesta proforma' );
nocache_headers();
$mz_cart->calculate_totals();
$mz_sums = array_filter(
	array(
		'تخفیف'     => (float) $mz_cart->get_discount_total(),
		'هزینه‌ی ارسال' => (float) $mz_cart->get_shipping_total(),
		'مالیات'    => (float) $mz_cart->get_taxes_total(),
	)
);
get_header();
?>
<div class="h-wrap m-page m-proforma">
	<header class="m-title"><h1>پیش‌فاکتور</h1><p>تاریخ: <?php echo esc_html( mz_jalali( ...array_map( 'intval', explode( '-', wp_date( 'Y-n-j' ) ) ) ) ); ?></p></header>
	<div class="m-card">
		<p><b><?php bloginfo( 'name' ); ?></b><br><?php echo esc_html( mz_opt( 'address' ) ); ?><br>کد پستی: <span class="num"><?php echo esc_html( mz_opt( 'postcode' ) ); ?></span> &nbsp; تلفن: <span class="num"><?php echo esc_html( mz_opt( 'phone' ) ); ?></span></p>
		<table class="shop_table shop_table_responsive">
			<thead><tr><th>ردیف</th><th>محصول</th><th>تعداد</th><th>مبلغ واحد</th><th>مبلغ کل</th></tr></thead>
			<tbody>
			<?php $mz_row = 0; ?>
			<?php foreach ( $mz_cart->get_cart() as $mz_item ) : ?>
				<tr>
					<td data-title="ردیف"><?php echo esc_html( number_format_i18n( ++$mz_row ) ); ?></td>
					<td data-title="محصول" class="product-name"><?php echo esc_html( $mz_item['data']->get_name() ) . wp_kses_post( wc_get_formatted_cart_item_data( $mz_item ) ); ?></td>
					<td data-title="تعداد"><?php echo esc_html( number_format_i18n( $mz_item['quantity'] ) ); ?></td>
					<td data-title="مبلغ واحد"><?php echo wp_kses_post( wc_price( $mz_item['line_subtotal'] / max( 1, $mz_item['quantity'] ) ) ); ?></td>
					<td data-title="مبلغ کل"><?php echo wp_kses_post( wc_price( $mz_item['line_subtotal'] ) ); ?></td>
				</tr>
			<?php endforeach; ?>
			</tbody>
			<tfoot>
			<?php foreach ( $mz_sums as $mz_name => $mz_sum ) : ?>
				<tr><th colspan="4"><?php echo esc_html( $mz_name ); ?></th><td><?php echo wp_kses_post( wc_price( $mz_sum ) ); ?></td></tr>
			<?php endforeach; ?>
				<tr class="order-total"><th colspan="4">جمع کل</th><td><?php echo wp_kses_post( wc_price( $mz_cart->get_total( 'edit' ) ) ); ?></td></tr>
			</tfoot>
		</table>
	</div>
	<div class="h-acts no-print"><button class="h-btn primary" type="button" onclick="print()">چاپ یا ذخیره‌ی PDF</button> <a class="h-btn" href="<?php echo esc_url( wc_get_cart_url() ); ?>">بازگشت به سبد خرید</a></div>
</div>
<?php
get_footer();
