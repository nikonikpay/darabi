<?php
/**
 * One article.
 *
 * @package mazesta
 */

defined( 'ABSPATH' ) || exit;
get_header();
while ( have_posts() ) :
	the_post();
	list( $mz_body, $mz_toc ) = mz_toc( apply_filters( 'the_content', get_the_content() ) );
	$mz_cats                  = get_the_category();
	$mz_mins                  = max( 1, (int) round( count( preg_split( '/\s+/u', wp_strip_all_tags( $mz_body ) ) ) / 200 ) );
	?>
	<article <?php post_class( 'h-wrap m-page' ); ?>>
		<?php mz_crumbs(); ?>
		<header class="a-top">
			<div class="m-title">
				<h1><?php the_title(); ?></h1>
				<p class="meta">
					<?php if ( $mz_cats ) : ?>
						<a href="<?php echo esc_url( get_category_link( $mz_cats[0] ) ); ?>"><?php echo esc_html( $mz_cats[0]->name ); ?></a>
					<?php endif; ?>
					<time datetime="<?php echo esc_attr( get_the_date( 'c' ) ); ?>"><?php echo esc_html( get_the_date() ); ?></time>
					<span><?php echo esc_html( $mz_mins ); ?> دقیقه مطالعه</span>
				</p>
			</div>
			<?php if ( has_post_thumbnail() ) : ?>
				<div class="shot"><?php the_post_thumbnail( 'large', array( 'loading' => 'eager', 'fetchpriority' => 'high', 'sizes' => '(max-width:900px) 94vw, 600px' ) ); ?></div>
			<?php endif; ?>
		</header>
		<div class="a-body<?php echo count( $mz_toc ) > 2 ? '' : ' solo'; ?>">
			<div>
				<div <?php echo mz_owns() ? 'class="m-prose"' : 'class="m-legacy" data-theme="light"'; ?>><?php echo $mz_body; // phpcs:ignore WordPress.Security.EscapeOutput.OutputNotEscaped -- the_content. ?></div>
				<?php
				wp_link_pages();
				the_tags( '<div class="a-tags">', '', '</div>' );
				if ( comments_open() || get_comments_number() ) {
					comments_template();
				}
				?>
			</div>
			<?php if ( count( $mz_toc ) > 2 ) : ?>
				<aside class="a-side"><h2>در این مطلب</h2><nav class="a-toc" aria-label="فهرست مطلب">
					<?php foreach ( $mz_toc as $mz_id => $mz_title ) : ?>
						<a href="#<?php echo esc_attr( $mz_id ); ?>"><?php echo esc_html( $mz_title ); ?></a>
					<?php endforeach; ?>
				</nav></aside>
			<?php endif; ?>
		</div>
		<?php
		$mz_more = get_posts( array( 'numberposts' => 4, 'exclude' => array( get_the_ID() ), 'category' => $mz_cats ? $mz_cats[0]->term_id : 0 ) );
		if ( $mz_more ) :
			?>
			<section class="h-sec"><?php mz_head( 'مطالب مرتبط' ); ?><div class="h-posts"><?php array_map( 'mz_post_card', $mz_more ); ?></div></section>
		<?php endif; ?>
	</article>
	<?php
endwhile;
get_footer();
