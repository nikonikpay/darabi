<?php
/**
 * The gallery: the pictures of the DFM Light Gallery plugin as a wall, some of them large, searchable by name.
 * Every page of it is a real address, so it works without a script and is found by search engines.
 *
 * @package mazesta
 */

defined( 'ABSPATH' ) || exit;
global $wpdb;
// phpcs:disable WordPress.Security.NonceVerification.Recommended -- a public list.
$mz_ask  = isset( $_GET['g_q'] ) && is_string( $_GET['g_q'] ) ? mb_substr( sanitize_text_field( wp_unslash( $_GET['g_q'] ) ), 0, 60 ) : '';
$mz_page = max( 1, absint( $_GET['g_page'] ?? 1 ) );
// phpcs:enable
$mz_per  = 24; // With the four large ones below: 36 places, whole rows of 6, 4 and 2.
$mz_rows = array();
$mz_all  = 0;
$mz_sets = array();
if ( shortcode_exists( 'dfm_gallery' ) ) {
	$mz_from  = "FROM {$wpdb->prefix}dfm_lg_images i JOIN {$wpdb->prefix}dfm_lg_galleries g ON g.id = i.gallery_id WHERE g.status = 'publish' AND i.image_url <> ''";
	$mz_like  = '%' . $wpdb->esc_like( $mz_ask ) . '%';
	$mz_where = $mz_ask ? $wpdb->prepare( ' AND ( i.title LIKE %s OR i.alt LIKE %s OR i.caption LIKE %s )', $mz_like, $mz_like, $mz_like ) : '';
	// phpcs:disable WordPress.DB -- the plugin offers no reader; the only variable part is prepared above.
	$mz_all  = (int) $wpdb->get_var( "SELECT COUNT(*) {$mz_from}{$mz_where}" );
	$mz_rows = $wpdb->get_results( "SELECT i.title, i.alt, i.image_url, i.thumb_url, i.width, i.height {$mz_from}{$mz_where}" . $wpdb->prepare( ' ORDER BY g.id ASC, i.sort_order ASC, i.id ASC LIMIT %d OFFSET %d', $mz_per, ( $mz_page - 1 ) * $mz_per ) );
	$mz_sets = $wpdb->get_col( "SELECT i.title {$mz_from} AND i.title <> '' AND i.title NOT LIKE 'http%' GROUP BY i.title HAVING COUNT(*) > 1 ORDER BY COUNT(*) DESC LIMIT 10" );
	// phpcs:enable
}
$mz_self = mz_url( 'image-gallery' );
$mz_last = $mz_page * $mz_per >= $mz_all;
get_header();
?>
<div class="h-wrap m-page">
	<?php mz_crumbs(); ?>
	<header class="m-title g-top">
		<div><h1>گالری ساخته‌های مازستا</h1><p>سیستم‌های رندرینگ، ورک‌استیشن، تدوین و گیمینگ مازستا (DFM Rendering) از نمای کلی تا جزئیات: طراحی داخلی، خنک‌سازی، مدیریت کابل و نورپردازی RGB؛ <span class="num"><?php echo esc_html( number_format( $mz_all ) ); ?></span> عکس<?php echo $mz_ask ? ' با نام «' . esc_html( $mz_ask ) . '»' : ''; ?></p></div>
		<form role="search" method="get" action="<?php echo esc_url( $mz_self ); ?>"><label class="screen-reader-text" for="g-q">جستجو در عکس‌ها</label><input id="g-q" type="search" name="g_q" value="<?php echo esc_attr( $mz_ask ); ?>" placeholder="نام طرح یا سیستم"><button class="h-btn key" type="submit">بگرد</button></form>
	</header>
	<?php if ( count( $mz_sets ) > 1 ) : ?>
		<nav class="g-sets" aria-label="طرح‌ها"><a href="<?php echo esc_url( $mz_self ); ?>"<?php echo $mz_ask ? '' : ' class="on"'; ?>>همه</a>
			<?php foreach ( $mz_sets as $mz_set ) : ?>
				<a href="<?php echo esc_url( add_query_arg( 'g_q', rawurlencode( $mz_set ), $mz_self ) ); ?>"<?php echo $mz_ask === $mz_set ? ' class="on"' : ''; ?>><?php echo esc_html( $mz_set ); ?></a>
			<?php endforeach; ?>
		</nav>
	<?php endif; ?>
	<?php if ( $mz_rows ) : ?>
		<div class="g-wall">
			<?php
			foreach ( $mz_rows as $mz_n => $mz_row ) :
				$mz_big  = in_array( $mz_n, array( 0, 5, 12, 19 ), true );
				$mz_name = str_starts_with( $mz_row->title, 'http' ) ? '' : $mz_row->title;
				$mz_src  = $mz_big || ! $mz_row->thumb_url ? $mz_row->image_url : $mz_row->thumb_url;
				?>
				<a class="g-pic<?php echo $mz_big ? ' big' : ''; ?>" href="<?php echo esc_url( $mz_row->image_url ); ?>" data-name="<?php echo esc_attr( $mz_name ); ?>"><img src="<?php echo esc_url( $mz_src ); ?>" alt="<?php echo esc_attr( $mz_row->alt ? $mz_row->alt : ( $mz_name ? $mz_name : 'سیستم ساخته‌ی مازستا' ) ); ?>" loading="<?php echo $mz_n < 5 && 1 === $mz_page ? 'eager' : 'lazy'; ?>" decoding="async"><?php echo $mz_name ? '<span>' . esc_html( $mz_name ) . '</span>' : ''; ?></a>
			<?php endforeach; ?>
		</div>
		<?php if ( ! $mz_last ) : ?>
			<p class="g-foot"><a class="h-btn g-more" href="<?php echo esc_url( add_query_arg( array_filter( array( 'g_page' => $mz_page + 1, 'g_q' => rawurlencode( $mz_ask ) ) ), $mz_self ) ); ?>">عکس‌های بیشتر</a></p>
		<?php endif; ?>
	<?php else : ?>
		<div class="m-empty"><h2>عکسی با این نام پیدا نشد</h2><p>نام دیگری را بنویسید یا همه‌ی عکس‌ها را ببینید.</p><a class="h-btn" href="<?php echo esc_url( $mz_self ); ?>">همه‌ی عکس‌ها</a></div>
	<?php endif; ?>
	<div class="h-lab"><div><h2>طرح خودتان را دارید؟</h2><p>ایده یا عکس نمونه را بفرستید؛ کیس را با همان طرح می‌سازیم.</p></div><a class="h-btn primary" href="<?php echo esc_url( mz_url( 'pre-invoice-application-form' ) ); ?>">سفارش طرح</a></div>
</div>
<?php
get_footer();
