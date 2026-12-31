<?php
/**
 * The head of every page. Nothing personal is printed here (no name, no cart count): the page is cached for everyone.
 *
 * @package mazesta
 */

defined( 'ABSPATH' ) || exit;
$mz_menu = mz_menu_items( 'main-menu' );
$mz_home = is_front_page() ? '' : home_url( '/' );
?>
<!doctype html>
<html <?php language_attributes(); ?> class="no-js" data-theme="dark">
<head>
<meta charset="<?php bloginfo( 'charset' ); ?>">
<meta name="viewport" content="width=device-width,initial-scale=1,viewport-fit=cover">
<?php wp_head(); ?>
</head>
<body <?php body_class(); ?>>
<?php wp_body_open(); ?>
<a class="m-skip" href="#content"><?php esc_html_e( 'رفتن به محتوا', 'mazesta' ); ?></a>
<header class="h-header">
	<div class="h-wrap bar">
		<a class="h-logo" href="<?php echo esc_url( home_url( '/' ) ); ?>" aria-label="<?php esc_attr_e( 'مازستا، صفحه‌ی اول', 'mazesta' ); ?>"><?php echo mz_logo(); // phpcs:ignore WordPress.Security.EscapeOutput.OutputNotEscaped ?></a>
		<nav class="h-nav" aria-label="<?php esc_attr_e( 'منوی اصلی', 'mazesta' ); ?>">
			<ul>
			<?php
			foreach ( $mz_menu[0] ?? array() as $mz_item ) :
				$mz_subs  = $mz_menu[ $mz_item->ID ] ?? array();
				$mz_title = trim( str_replace( '🔧', '', $mz_item->title ) );
				$mz_link  = in_array( $mz_item->url, array( '', '#', 'http://', 'https://' ), true ) ? '' : $mz_item->url;
				?>
				<li<?php echo $mz_subs ? ' class="has"' : ''; ?>>
				<?php if ( $mz_link ) : ?>
					<a href="<?php echo esc_url( $mz_link ); ?>"><?php echo esc_html( $mz_title ); ?></a>
				<?php else : ?>
					<button type="button" aria-expanded="false"><?php echo esc_html( $mz_title ); ?></button>
				<?php endif; ?>
				<?php if ( $mz_subs ) : ?>
					<div class="h-drop">
					<?php
					foreach ( $mz_subs as $mz_sub ) {
						$mz_deep = $mz_menu[ $mz_sub->ID ] ?? array();
						$mz_own  = in_array( $mz_sub->url, array( '', '#', 'http://', 'https://' ), true ) ? '' : $mz_sub->url;
						if ( $mz_own ) {
							printf( '<a href="%s">%s</a>', esc_url( $mz_own ), esc_html( $mz_sub->title ) );
						}
						foreach ( $mz_deep as $mz_leaf ) {
							if ( isset( $mz_menu[ $mz_leaf->ID ][0] ) ) {
								$mz_leaf->url = $mz_leaf->url && '#' !== $mz_leaf->url ? $mz_leaf->url : $mz_menu[ $mz_leaf->ID ][0]->url;
							}
							if ( $mz_leaf->url ) {
								printf( '<a class="deep" href="%s">%s</a>', esc_url( $mz_leaf->url ), esc_html( $mz_leaf->title ) );
							}
						}
					}
					?>
					</div>
				<?php endif; ?>
				</li>
			<?php endforeach; ?>
			</ul>
		</nav>
		<div class="tools">
			<button class="h-ico" type="button" data-open="search" aria-label="<?php esc_attr_e( 'جستجو', 'mazesta' ); ?>"><?php echo mz_icon( 'search' ); // phpcs:ignore WordPress.Security.EscapeOutput.OutputNotEscaped ?></button>
			<button class="h-ico h-theme" type="button" aria-label="<?php esc_attr_e( 'تغییر تم روشن و تیره', 'mazesta' ); ?>"><span></span></button>
			<a class="h-ico account" href="<?php echo esc_url( mz_url( 'my-account' ) ); ?>" aria-label="<?php esc_attr_e( 'حساب کاربری', 'mazesta' ); ?>"><?php echo mz_icon( 'user' ); // phpcs:ignore WordPress.Security.EscapeOutput.OutputNotEscaped ?></a>
			<a class="h-ico cart" href="<?php echo esc_url( mz_url( 'cart' ) ); ?>" aria-label="<?php esc_attr_e( 'سبد خرید', 'mazesta' ); ?>"><?php echo mz_icon( 'cart' ); // phpcs:ignore WordPress.Security.EscapeOutput.OutputNotEscaped ?></a>
			<button class="h-ico burger" type="button" data-open="menu" aria-label="<?php esc_attr_e( 'همه‌ی بخش‌های سایت', 'mazesta' ); ?>"><?php echo mz_icon( 'menu' ); // phpcs:ignore WordPress.Security.EscapeOutput.OutputNotEscaped ?></button>
			<a class="h-btn primary quote" href="<?php echo esc_url( mz_url( 'pre-invoice-application-form' ) ); ?>"><?php esc_html_e( 'پیش فاکتور', 'mazesta' ); ?></a>
		</div>
	</div>
</header>
<main id="content">
