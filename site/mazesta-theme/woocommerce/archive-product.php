<?php
/**
 * A list of products: the shop, a category, a brand, a tag, or a product search.
 *
 * @package mazesta
 * @version 8.6.0
 */

defined( 'ABSPATH' ) || exit;
$mz_term = is_product_taxonomy() ? get_queried_object() : null;
$mz_cat  = $mz_term && 'product_cat' === $mz_term->taxonomy ? (int) $mz_term->term_id : 0;
$mz_subs = is_search() ? array() : get_terms( array( 'taxonomy' => 'product_cat', 'parent' => $mz_cat, 'hide_empty' => true ) );
$mz_subs = is_wp_error( $mz_subs ) || $mz_term && ! $mz_cat ? array() : $mz_subs;
get_header();
?>
<div class="h-wrap m-page">
	<?php mz_crumbs(); ?>
	<header class="m-title"><h1><?php echo esc_html( is_search() ? 'جستجوی «' . get_search_query( false ) . '» در فروشگاه' : woocommerce_page_title( false ) ); ?></h1></header>
	<?php if ( $mz_subs ) : ?>
		<nav class="s-subs" aria-label="دسته‌های زیرمجموعه">
			<?php foreach ( $mz_subs as $mz_sub ) : ?>
				<a href="<?php echo esc_url( get_term_link( $mz_sub ) ); ?>"><?php echo esc_html( $mz_sub->name ); ?> <small class="num"><?php echo (int) $mz_sub->count; ?></small></a>
			<?php endforeach; ?>
		</nav>
	<?php endif; ?>
	<?php do_action( 'woocommerce_before_main_content' ); ?>
	<div class="s-shop">
		<aside class="s-side" aria-label="فیلترها">
			<details class="s-all"><summary class="h-btn"><?php echo mz_icon( 'filter' ); // phpcs:ignore WordPress.Security.EscapeOutput.OutputNotEscaped ?> فیلترها</summary><div class="s-facets"><?php mz_filters( $mz_cat ); ?></div></details>
		</aside>
		<div class="s-list">
			<?php if ( woocommerce_product_loop() ) : ?>
				<div class="s-bar"><?php do_action( 'woocommerce_before_shop_loop' ); ?></div>
				<ul class="products">
				<?php
				while ( have_posts() ) {
					the_post();
					do_action( 'woocommerce_shop_loop' );
					wc_get_template_part( 'content', 'product' );
				}
				?>
				</ul>
				<?php mz_pages(); ?>
			<?php else : ?>
				<div class="m-empty"><h2>محصولی با این مشخصات پیدا نشد</h2><p>یکی از فیلترها را بردارید، یا قطعه‌ای را که می‌خواهید به ما بگویید تا تهیه کنیم.</p><div class="h-acts"><a class="h-btn" href="<?php echo esc_url( mz_url( 'online-shopping' ) ); ?>">همه‌ی دسته‌ها</a><a class="h-btn primary" href="<?php echo esc_url( mz_url( 'pre-invoice-application-form' ) ); ?>">درخواست قطعه</a></div></div>
			<?php endif; ?>
		</div>
	</div>
	<?php
	do_action( 'woocommerce_after_main_content' );
	if ( $mz_term && $mz_term->description && ! is_paged() ) {
		echo '<section class="m-prose s-about">' . wc_format_content( wp_kses_post( $mz_term->description ) ) . '</section>'; // phpcs:ignore WordPress.Security.EscapeOutput.OutputNotEscaped
	}
	?>
</div>
<?php
get_footer();
