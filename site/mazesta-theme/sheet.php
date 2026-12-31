<?php
/**
 * A page whose text is a complete layout of its own (the test program's page): full width, no crumbs, no second heading.
 *
 * @package mazesta
 */

defined( 'ABSPATH' ) || exit;
get_header();
while ( have_posts() ) {
	the_post();
	the_content();
}
get_footer();
