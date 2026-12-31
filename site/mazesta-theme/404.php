<?php
/**
 * Nothing at this address.
 *
 * @package mazesta
 */

defined( 'ABSPATH' ) || exit;
get_header();
?>
<div class="h-wrap m-page">
	<header class="m-title"><h1>این صفحه پیدا نشد</h1><p>نشانی عوض شده یا صفحه برداشته شده است. نام قطعه، سیستم یا مقاله را جستجو کنید.</p></header>
	<div class="m-card"><?php get_search_form(); ?><div class="h-quick"><?php mz_quick(); ?></div></div>
	<section class="h-sec"><?php mz_head( 'فروشگاه', mz_url( 'online-shopping' ), 'همه‌ی محصولات' ); mz_shelf_grid(); ?></section>
</div>
<?php
get_footer();
