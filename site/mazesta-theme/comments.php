<?php
/**
 * Comments under an article.
 *
 * @package mazesta
 */

defined( 'ABSPATH' ) || exit;
if ( post_password_required() ) {
	return;
}
?>
<section id="comments" class="h-sec">
	<?php
	mz_head( get_comments_number() ? sprintf( 'دیدگاه‌ها (%d)', get_comments_number() ) : 'دیدگاه‌ها' );
	if ( have_comments() ) {
		echo '<ol class="commentlist">';
		wp_list_comments( array( 'avatar_size' => 40, 'style' => 'ol' ) );
		echo '</ol>';
		the_comments_pagination();
	}
	comment_form( array( 'title_reply' => 'دیدگاه خود را بنویسید', 'class_submit' => 'submit button', 'comment_notes_before' => '' ) );
	?>
</section>
