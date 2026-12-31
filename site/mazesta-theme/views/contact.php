<?php
/**
 * Contact.
 *
 * @package mazesta
 */

defined( 'ABSPATH' ) || exit;
get_header();
$mz_phones = array( array( 'تلفن شرکت', 'phone' ), array( 'فروش', 'sales' ), array( 'پشتیبانی', 'support' ) );
// phpcs:disable WordPress.Security.EscapeOutput.OutputNotEscaped -- mz_icon() returns the theme's own markup.
?>
<div class="h-wrap m-page">
	<?php mz_crumbs(); ?>
	<header class="m-title"><h1>تماس با مازستا</h1><p>برای مشاوره‌ی خرید، پیگیری سفارش و سرویس سیستم. سریع‌ترین راه تلفن است. برای آمدن به مازستا هم وقت قبلی لازم نیست؛ در ساعت کاری هر وقت خواستید تشریف بیاورید.</p></header>
	<div class="m-two">
		<div class="m-card">
			<?php foreach ( $mz_phones as $mz_row ) : ?>
				<div class="m-line"><?php echo mz_icon( 'call' ); ?><div><b><?php echo esc_html( $mz_row[0] ); ?></b><a class="num" href="<?php echo esc_url( mz_tel( mz_opt( $mz_row[1] ) ) ); ?>"><?php echo esc_html( mz_opt( $mz_row[1] ) ); ?></a></div></div>
			<?php endforeach; ?>
			<div class="m-line"><?php echo mz_icon( 'doc' ); ?><div><b>فکس</b><span class="num"><?php echo esc_html( mz_opt( 'fax' ) ); ?></span></div></div>
			<div class="m-line"><?php echo mz_icon( 'mail' ); ?><div><b>ایمیل</b><a class="num" href="mailto:<?php echo esc_attr( antispambot( mz_opt( 'email' ) ) ); ?>"><?php echo esc_html( antispambot( mz_opt( 'email' ) ) ); ?></a></div></div>
		</div>
		<div class="m-card">
			<div class="m-line"><?php echo mz_icon( 'clock' ); ?><div><b>ساعت کار</b><?php foreach ( mz_lines( 'hours' ) as $mz_row ) : ?><span class="plain"><?php echo esc_html( $mz_row[0] ); ?>: <strong><?php echo esc_html( $mz_row[1] ); ?></strong></span><?php endforeach; ?></div></div>
			<div class="m-line"><?php echo mz_icon( 'pin' ); ?><div><b>نشانی</b><span class="plain"><?php echo esc_html( mz_opt( 'address' ) ); ?></span><span class="plain">کد پستی <strong class="num"><?php echo esc_html( mz_opt( 'postcode' ) ); ?></strong></span></div></div>
			<div class="h-acts"><a class="h-btn key" href="https://maps.google.com/maps?q=DFM%20Rendering" target="_blank" rel="noopener">مسیریابی روی نقشه</a><a class="h-btn" href="https://wa.me/98<?php echo esc_attr( ltrim( preg_replace( '/\D/', '', mz_opt( 'sales' ) ), '0' ) ); ?>" target="_blank" rel="noopener">گفتگو در واتساپ</a></div>
			<div class="h-social"><?php foreach ( mz_lines( 'social' ) as $mz_row ) : ?><a href="<?php echo esc_url( $mz_row[1] ); ?>" target="_blank" rel="noopener"><?php echo esc_html( $mz_row[0] ); ?></a><?php endforeach; ?></div>
		</div>
	</div>
	<section class="h-sec"><?php mz_head( 'شاید همین را بخواهید' ); ?><div class="h-quick"><?php mz_quick(); ?></div></section>
</div>
<?php
get_footer();
