<?php
/**
 * Which file draws which address.
 *
 * Pages keep their content and their saved Elementor template untouched (that is what makes going back possible); the
 * ones this theme draws itself are named here by slug and win over Elementor's templates because this filter runs last.
 *
 * @package mazesta
 */

defined( 'ABSPATH' ) || exit;

/** Page slug => view. Every other page goes through page.php, or stays with Elementor if it was built there. */
function mz_views(): array {
	return array(
		'online-shopping' => 'store',
		'news'            => 'magazine',
		'articles'        => 'magazine',
		'contactus'       => 'contact',
		'online-payment'               => 'form',
		'factor'                       => 'form',
		'pre-invoice-application-form' => 'form',
		'image-gallery'   => 'gallery',
		'links'           => 'links',
		'login'           => 'login',
		'request-invoice' => 'proforma',
	);
}

function mz_view(): string {
	return is_page() ? ( mz_views()[ urldecode( (string) get_post_field( 'post_name', get_queried_object_id() ) ) ] ?? '' ) : '';
}

/** Whether a post's text was made with Elementor, and so needs Elementor's own styles. */
function mz_built( int $id ): bool {
	return $id && did_action( 'elementor/loaded' ) && 'builder' === get_post_meta( $id, '_elementor_edit_mode', true );
}

/** Whether this theme draws the whole page, i.e. no page builder has a part in it. */
function mz_owns(): bool {
	static $owns = null;
	if ( null === $owns ) {
		$owns = is_front_page() || mz_view() || ! is_singular() || mz_is_shop_page() || ! mz_built( get_queried_object_id() );
	}
	return $owns;
}

function mz_is_shop_page(): bool {
	return function_exists( 'is_cart' ) && ( is_cart() || is_checkout() || is_account_page() );
}

add_filter(
	'template_include',
	function ( string $template ): string {
		if ( is_embed() || isset( $_GET['elementor-preview'] ) ) { // phpcs:ignore WordPress.Security.NonceVerification -- only read to stay out of the editor's way.
			return $template;
		}
		$ours = '';
		if ( is_front_page() ) {
			$ours = 'front-page.php';
		} elseif ( mz_view() ) {
			$ours = 'views/' . mz_view() . '.php';
		} elseif ( function_exists( 'is_product' ) && is_product() ) {
			$ours = 'woocommerce/single-product.php';
		} elseif ( function_exists( 'is_shop' ) && ( is_shop() || is_product_taxonomy() ) ) {
			$ours = 'woocommerce/archive-product.php';
		} elseif ( mz_is_shop_page() ) {
			$ours = 'page.php';
		} elseif ( is_page() && ! str_starts_with( (string) get_page_template_slug(), 'elementor_' ) ) {
			$ours = 'page.php'; // Elementor Pro has a "single" template for every ordinary page; it belongs to the previous look.
		} elseif ( is_singular() && ! is_page() && ! is_attachment() ) {
			$ours = 'single.php';
		} elseif ( is_404() ) {
			$ours = '404.php';
		} elseif ( is_home() || is_search() || is_archive() ) {
			$ours = is_search() && 'product' === get_query_var( 'post_type' ) ? 'woocommerce/archive-product.php' : 'index.php';
		}
		return $ours ? MZ_DIR . '/' . $ours : $template;
	},
	99
);

/* Elementor Pro puts its own header and footer in place of a theme's unless the theme says it has both. */
add_action(
	'elementor/theme/register_locations',
	function ( $manager ): void {
		$manager->register_core_location( 'header' );
		$manager->register_core_location( 'footer' );
	}
);

/* On a page this theme draws, a page builder's styles and scripts have nothing to do. */
add_action(
	'wp_enqueue_scripts',
	function (): void {
		if ( ! mz_owns() || is_user_logged_in() && isset( $_GET['elementor-preview'] ) ) { // phpcs:ignore WordPress.Security.NonceVerification
			return;
		}
		foreach ( array( wp_styles(), wp_scripts() ) as $list ) {
			foreach ( $list->queue as $handle ) {
				if ( preg_match( '/^(elementor|e-|element-pack|ep-|bdt-|widget-|swiper$|pro-elements|mzst-)/', $handle ) ) {
					$list->dequeue( $handle );
				}
			}
		}
	},
	9999
);

/* Elementor Pro's popups would print here without the styles that hide them; the one on the cart is a setting of this theme now. */
add_action(
	'wp_footer',
	function (): void {
		foreach ( mz_owns() ? $GLOBALS['wp_filter']['wp_footer']->callbacks : array() as $priority => $calls ) {
			foreach ( $calls as $call ) {
				if ( is_array( $call['function'] ) && 'print_popups' === $call['function'][1] ) {
					remove_action( 'wp_footer', $call['function'], $priority );
				}
			}
		}
	},
	0
);
add_filter( 'elementor/frontend/print_google_fonts', fn( bool $fonts ): bool => $fonts && ! mz_owns() );

add_filter(
	'body_class',
	function ( array $classes ): array {
		$classes[] = mz_owns() ? 'm-own' : 'm-built';
		return $classes;
	}
);

/* An address with a filter in it is a view of a list, not a page of its own. */
function mz_is_filtered(): bool {
	return ! empty( array_intersect( array_keys( $_GET ), array( 'm_brand', 'm_stock', 'orderby', 'min_price', 'max_price' ) ) ) || (bool) preg_grep( '/^filter_/', array_map( 'strval', array_keys( $_GET ) ) ); // phpcs:ignore WordPress.Security.NonceVerification -- names only.
}
/** A filtered list, the sign-in page and a buyer's own proforma: open to people, not entries of a search engine. */
function mz_not_for_search(): bool {
	return mz_is_filtered() && ! is_singular() || in_array( mz_view(), array( 'login', 'proforma' ), true );
}
add_filter(
	'rank_math/frontend/robots',
	function ( $robots ) {
		if ( mz_not_for_search() ) {
			$robots['index']  = 'noindex';
			$robots['follow'] = 'follow';
		}
		return $robots;
	}
);
add_filter(
	'wp_robots',
	function ( array $robots ): array {
		if ( mz_not_for_search() ) {
			unset( $robots['index'], $robots['nofollow'] );
			$robots['noindex'] = true;
			$robots['follow']  = true;
		}
		return $robots;
	}
);
