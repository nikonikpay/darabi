<?php
/**
 * The magazine's front page: the newest, then each topic. The news page and the articles page share it; each opens with
 * its own topics.
 *
 * @package mazesta
 */

defined( 'ABSPATH' ) || exit;
$mz_news   = array( 'dfm-news', 'gaming-news', 'cg-news', 'ai', 'hardware-news' );
$mz_read   = array( 'dfm-rendering-workstations', 'archeworld', 'did-you-know', 'dfm-vip', 'multimedia' );
$mz_topics = is_page( 'articles' ) ? array_merge( $mz_read, $mz_news ) : array_merge( $mz_news, $mz_read );
$mz_first  = get_posts( array( 'numberposts' => 6, 'category_name' => implode( ',', is_page( 'articles' ) ? $mz_read : $mz_news ) ) );
get_header();
?>
<div class="h-wrap m-page">
	<?php mz_crumbs(); ?>
	<header class="m-title"><h1><?php echo esc_html( get_the_title( get_queried_object_id() ) ); ?></h1></header>
	<?php mz_post_topics(); ?>
	<div class="h-posts a-list"><?php foreach ( $mz_first as $mz_n => $mz_post ) { mz_post_card( $mz_post, $mz_n > 2 ); } ?></div>
	<?php
	foreach ( $mz_topics as $mz_slug ) :
		$mz_cat   = get_category_by_slug( $mz_slug );
		$mz_posts = $mz_cat ? get_posts( array( 'numberposts' => 4, 'category' => $mz_cat->term_id ) ) : array();
		if ( count( $mz_posts ) < 2 ) {
			continue;
		}
		?>
		<section class="h-sec">
			<?php mz_head( $mz_cat->name, get_category_link( $mz_cat ), 'همه‌ی مطالب' ); ?>
			<div class="h-posts"><?php array_map( 'mz_post_card', $mz_posts ); ?></div>
		</section>
	<?php endforeach; ?>
</div>
<?php
get_footer();
