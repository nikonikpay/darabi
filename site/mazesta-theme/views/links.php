<?php
/**
 * The page behind the link in the social networks' profiles.
 *
 * @package mazesta
 */

defined( 'ABSPATH' ) || exit;
get_header();
?>
<div class="h-wrap m-page"><div class="k-list">
	<header class="m-title"><h1>مازستا</h1><p>همه‌ی راه‌های ارتباط با ما</p></header>
	<a class="h-btn primary" href="<?php echo esc_url( mz_url( 'pre-invoice-application-form' ) ); ?>">درخواست پیش فاکتور</a>
	<a class="h-btn key" href="<?php echo esc_url( mz_url( 'online-shopping' ) ); ?>">فروشگاه</a>
	<?php foreach ( mz_lines( 'social' ) as $mz_row ) : ?>
		<a class="h-btn" href="<?php echo esc_url( $mz_row[1] ); ?>" target="_blank" rel="noopener"><?php echo esc_html( $mz_row[0] ); ?></a>
	<?php endforeach; ?>
</div></div>
<?php
get_footer();
