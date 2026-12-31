<?php
/**
 * The foot of every page: contact, the phone's bar, and the dialogs the header opens.
 *
 * @package mazesta
 */

defined( 'ABSPATH' ) || exit;
$mz_menu   = mz_menu_items( 'main-menu' );
$mz_anchor = is_front_page() ? '' : home_url( '/' );
// phpcs:disable WordPress.Security.EscapeOutput.OutputNotEscaped -- mz_icon() and mz_logo() return the theme's own markup.
?>
</main>
<footer class="h-footer" id="contact">
	<div class="h-wrap grid">
		<div>
			<a class="h-logo" href="<?php echo esc_url( home_url( '/' ) ); ?>"><?php echo mz_logo(); ?></a>
			<p><?php echo esc_html( mz_opt( 'about' ) ); ?></p>
			<a class="seal" href="https://trustseal.enamad.ir/?id=6940&amp;Code=0PJghKkEAXpTquQ1zS5G" target="_blank" rel="noopener" referrerpolicy="origin"><img src="<?php echo esc_url( MZ_URI . '/assets/img/enamad.png' ); ?>" alt="نماد اعتماد الکترونیک" width="84" height="84" loading="lazy"></a>
		</div>
		<nav aria-label="<?php esc_attr_e( 'دسترسی سریع', 'mazesta' ); ?>"><h2><?php esc_html_e( 'دسترسی سریع', 'mazesta' ); ?></h2><?php mz_quick(); ?></nav>
		<div>
			<h2><?php esc_html_e( 'تماس', 'mazesta' ); ?></h2>
			<a class="num big" href="<?php echo esc_url( mz_tel( mz_opt( 'phone' ) ) ); ?>"><?php echo esc_html( mz_opt( 'phone' ) ); ?></a>
			<a class="num" href="mailto:<?php echo esc_attr( antispambot( mz_opt( 'email' ) ) ); ?>"><?php echo esc_html( antispambot( mz_opt( 'email' ) ) ); ?></a>
			<p><?php echo esc_html( mz_opt( 'address' ) ); ?></p>
			<div class="h-social">
				<?php foreach ( mz_lines( 'social' ) as $mz_row ) : ?>
					<a href="<?php echo esc_url( $mz_row[1] ); ?>" target="_blank" rel="noopener"><?php echo esc_html( $mz_row[0] ); ?></a>
				<?php endforeach; ?>
			</div>
		</div>
	</div>
</footer>

<nav class="h-dock" aria-label="<?php esc_attr_e( 'دسترسی سریع در موبایل', 'mazesta' ); ?>">
	<a href="<?php echo esc_url( $mz_anchor . '#finder' ); ?>"><?php echo mz_icon( 'pc' ); ?><span>سیستم</span></a>
	<a href="<?php echo esc_url( mz_url( 'online-shopping' ) ); ?>"><?php echo mz_icon( 'shop' ); ?><span>فروشگاه</span></a>
	<button type="button" data-open="prices"><?php echo mz_icon( 'tag' ); ?><span>قیمت</span></button>
	<a href="<?php echo esc_url( mz_url( 'my-account' ) ); ?>"><?php echo mz_icon( 'user' ); ?><span>حساب</span></a>
	<a href="<?php echo esc_url( mz_tel( mz_opt( 'phone' ) ) ); ?>"><?php echo mz_icon( 'call' ); ?><span>تماس</span></a>
</nav>

<dialog class="h-dlg prices" data-dlg="prices" aria-label="<?php echo esc_attr( mz_opt( 'price_title' ) ); ?>">
	<div class="top"><h2><?php echo esc_html( mz_opt( 'price_title' ) ); ?></h2><button type="button" class="h-ico close" aria-label="بستن"><?php echo mz_icon( 'close' ); ?></button></div>
	<p class="note">شروع قیمت هر رده؛ پیکربندی نهایی با مشاوره‌ی رایگان.</p>
	<?php
	echo mz_tabs( 'نوع سیستم', array( 'pr' => 'رندرینگ', 'pa' => 'هوش مصنوعی' ) );
	foreach ( array( 'pr' => 'prices', 'pa' => 'prices_ai' ) as $mz_pane => $mz_key ) :
		?>
		<div class="h-prices" data-pane="<?php echo esc_attr( $mz_pane ); ?>"<?php echo 'pr' === $mz_pane ? '' : ' hidden'; ?>>
			<?php foreach ( mz_lines( $mz_key, 5 ) as $mz_row ) : ?>
				<div class="h-price"><h3><?php echo esc_html( $mz_row[0] ); ?></h3><p class="from">شروع قیمت <b><?php echo esc_html( $mz_row[1] ); ?></b></p>
					<ul><li><?php echo esc_html( $mz_row[2] ); ?></li><li>حافظه <?php echo esc_html( $mz_row[3] ); ?></li><li><?php echo esc_html( $mz_row[4] ); ?></li></ul>
					<a class="h-btn primary" href="<?php echo esc_url( mz_url( 'pre-invoice-application-form' ) ); ?>">درخواست پیش فاکتور</a></div>
			<?php endforeach; ?>
		</div>
	<?php endforeach; ?>
</dialog>
<dialog class="h-dlg search" data-dlg="search" aria-label="<?php esc_attr_e( 'جستجو', 'mazesta' ); ?>">
	<div class="top"><h2>جستجو</h2><button type="button" class="h-ico close" aria-label="بستن"><?php echo mz_icon( 'close' ); ?></button></div>
	<?php get_search_form(); ?>
	<div class="h-quick"><?php mz_quick(); ?></div>
</dialog>
<dialog class="h-dlg menu" data-dlg="menu" aria-label="<?php esc_attr_e( 'همه‌ی بخش‌ها', 'mazesta' ); ?>">
	<div class="top"><h2>همه‌ی بخش‌ها</h2><button type="button" class="h-ico close" aria-label="بستن"><?php echo mz_icon( 'close' ); ?></button></div>
	<div class="h-menu">
	<?php
	$mz_walk = function ( int $parent ) use ( &$mz_walk, $mz_menu ): void {
		foreach ( $mz_menu[ $parent ] ?? array() as $mz_item ) {
			if ( $mz_item->url && '#' !== $mz_item->url ) {
				printf( '<a href="%s">%s</a>', esc_url( $mz_item->url ), esc_html( $mz_item->title ) );
			}
			$mz_walk( $mz_item->ID );
		}
	};
	foreach ( $mz_menu[0] ?? array() as $mz_item ) {
		if ( empty( $mz_menu[ $mz_item->ID ] ) ) {
			printf( '<a class="solo" href="%s">%s</a>', esc_url( $mz_item->url ), esc_html( trim( str_replace( '🔧', '', $mz_item->title ) ) ) );
			continue;
		}
		echo '<details><summary>' . esc_html( $mz_item->title ) . '</summary><div>';
		if ( $mz_item->url && '#' !== $mz_item->url ) {
			printf( '<a href="%s">%s</a>', esc_url( $mz_item->url ), esc_html( $mz_item->title ) );
		}
		$mz_walk( $mz_item->ID );
		echo '</div></details>';
	}
	?>
	</div>
	<div class="h-quick"><?php mz_quick(); ?></div>
</dialog>
<?php wp_footer(); ?>
</body>
</html>
