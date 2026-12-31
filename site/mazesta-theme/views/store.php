<?php
/**
 * The shop's front page.
 *
 * @package mazesta
 */

defined( 'ABSPATH' ) || exit;
get_header();
?>
<div class="h-wrap m-page">
	<?php mz_crumbs(); ?>
	<header class="m-title s-top"><h1>فروشگاه مازستا</h1>
		<p>سیستم آماده و قطعه، با بررسی نو و پلمپ بودن پیش از تحویل.</p>
		<form role="search" method="get" action="<?php echo esc_url( home_url( '/' ) ); ?>"><label class="screen-reader-text" for="s-store">جستجو در فروشگاه</label><input id="s-store" type="search" name="s" placeholder="نام قطعه یا سیستم" required><input type="hidden" name="post_type" value="product"><button class="h-btn key" type="submit">جستجو</button></form>
	</header>
	<?php if ( function_exists( 'mz_product_card' ) ) : ?>
		<?php mz_shelf_grid(); ?>
		<?php
		$mz_rows = array(
			array( 'سیستم‌های آماده', 'systems', mz_products( 10, 'systems' ) ),
			array( 'تازه‌های فروشگاه', '', mz_products( 10, '', 'systems' ) ),
			array( 'کارت گرافیک', 'graphic-card', mz_products( 10, 'graphic-card' ) ),
			array( 'پردازنده', 'cpu', mz_products( 10, 'cpu' ) ),
		);
		$mz_sale = wc_get_product_ids_on_sale();
		if ( $mz_sale ) {
			array_unshift( $mz_rows, array( 'فروش ویژه', '', wc_get_products( array( 'include' => $mz_sale, 'limit' => 10, 'status' => 'publish', 'visibility' => 'catalog' ) ) ) );
		}
		foreach ( $mz_rows as $mz_row ) :
			if ( ! $mz_row[2] ) {
				continue;
			}
			?>
			<section class="h-sec">
				<?php mz_head( $mz_row[0], $mz_row[1] ? mz_url( 'product-category/' . $mz_row[1] ) : '', 'دیدن همه' ); ?>
				<div class="h-shelf" tabindex="0" role="region" aria-label="<?php echo esc_attr( $mz_row[0] ); ?>"><?php array_map( 'mz_product_card', $mz_row[2] ); ?></div>
			</section>
		<?php endforeach; ?>
	<?php endif; ?>
	<div class="h-lab"><div><h2>قطعه‌ای که می‌خواهید در سایت نیست؟</h2><p>مدل را بنویسید؛ قیمت روز و زمان تحویل را اعلام می‌کنیم.</p></div><a class="h-btn key" href="<?php echo esc_url( mz_url( 'pre-invoice-application-form' ) ); ?>">درخواست پیش فاکتور</a></div>
</div>
<?php
get_footer();
