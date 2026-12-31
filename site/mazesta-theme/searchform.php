<?php
/**
 * Search: the shop first, since most people look for a part; the articles by the other choice.
 *
 * @package mazesta
 */

defined( 'ABSPATH' ) || exit;
$mz_id = wp_unique_id( 's-' );
?>
<form class="m-search" role="search" method="get" action="<?php echo esc_url( home_url( '/' ) ); ?>">
	<label class="screen-reader-text" for="<?php echo esc_attr( $mz_id ); ?>">جستجو در سایت</label>
	<input id="<?php echo esc_attr( $mz_id ); ?>" type="search" name="s" value="<?php echo esc_attr( get_search_query( false ) ); ?>" placeholder="نام قطعه، سیستم یا مقاله" required>
	<select name="post_type" aria-label="جستجو در"><option value="product">فروشگاه</option><option value="post"<?php selected( get_query_var( 'post_type' ), 'post' ); ?>>مقاله‌ها</option></select>
	<button class="h-btn key" type="submit">جستجو</button>
</form>
