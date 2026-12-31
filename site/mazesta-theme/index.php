<?php
/**
 * Lists of posts: the blog, a category, a tag, an author, a month, or a search in the articles.
 *
 * @package mazesta
 */

defined( 'ABSPATH' ) || exit;
$mz_head = is_search() ? 'جستجوی «' . get_search_query( false ) . '»' : ( is_archive() ? wp_strip_all_tags( get_the_archive_title() ) : ( single_post_title( '', false ) ? single_post_title( '', false ) : 'مجله‌ی مازستا' ) );
if ( is_category() || is_tag() || is_tax() ) {
	$mz_head = single_term_title( '', false );
}
get_header();
?>
<div class="h-wrap m-page">
	<?php mz_crumbs(); ?>
	<header class="m-title"><h1><?php echo esc_html( $mz_head ); ?></h1>
		<?php echo is_archive() && ! is_paged() && get_the_archive_description() ? '<div class="m-prose">' . wp_kses_post( get_the_archive_description() ) . '</div>' : ''; ?>
	</header>
	<?php mz_post_topics(); ?>
	<?php if ( have_posts() ) : ?>
		<div class="h-posts a-list">
		<?php
		$mz_n = 0;
		while ( have_posts() ) {
			the_post();
			mz_post_card( $post, $mz_n++ > 2 );
		}
		?>
		</div>
		<?php mz_pages(); ?>
	<?php else : ?>
		<div class="m-empty"><h2>چیزی پیدا نشد</h2><p>املای دیگری را امتحان کنید، یا در فروشگاه بگردید.</p><?php get_search_form(); ?></div>
	<?php endif; ?>
</div>
<?php
get_footer();
