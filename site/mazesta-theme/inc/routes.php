<?php
/**
 * Which file draws which address.
 *
 * Nothing here needs Elementor: pages keep their saved text, layout and template untouched (that is what makes going back
 * possible), and while the plugin is still active it is kept out of every page, so switching it off changes nothing.
 *
 * @package mazesta
 */

defined( 'ABSPATH' ) || exit;

/** Page slug => view. Every other page goes through page.php. */
function mz_views(): array {
	return array(
		'online-shopping' => 'store',
		'shop-2'          => 'store',
		'news'            => 'magazine',
		'articles'        => 'magazine',
		'contactus'       => 'contact',
		'online-payment'               => 'form',
		'factor'                       => 'form',
		'pre-invoice-application-form' => 'form',
		'image-gallery'   => 'gallery',
		'links'           => 'links',
		'login'           => 'login',
		'register'        => 'login',
		'request-invoice' => 'proforma',
		'purchasing-steps-from-mazesta' => 'steps',
	);
}

function mz_view(): string {
	return is_page() ? ( mz_views()[ urldecode( (string) get_post_field( 'post_name', get_queried_object_id() ) ) ] ?? '' ) : '';
}

/** Whether a page was laid out with Elementor. Read from the page's own record, so it holds with the plugin gone. */
function mz_built( int $id ): bool {
	return $id && 'builder' === get_post_meta( $id, '_elementor_edit_mode', true );
}

/** A page that brings its own whole layout as HTML and only wants the header and footer around it. */
function mz_sheet(): bool {
	return is_page() && 'elementor_header_footer' === get_page_template_slug() && ! mz_built( get_queried_object_id() );
}

/** Elementor's own editor, for someone signed in; the theme stays out of its way. */
function mz_editing(): bool {
	return is_user_logged_in() && isset( $_GET['elementor-preview'] ); // phpcs:ignore WordPress.Security.NonceVerification -- only read to stay out of the editor's way.
}

/* Elementor's names for these stay valid without it: otherwise saving such a page in the editor would reset its template. */
add_filter(
	'theme_page_templates',
	fn( array $list ): array => $list + array(
		'elementor_header_footer' => 'تمام‌عرض (HTML خود صفحه)',
		'elementor_canvas'        => 'بدون قالب (قدیمی)',
	)
);

function mz_is_shop_page(): bool {
	return function_exists( 'is_cart' ) && ( is_cart() || is_checkout() || is_account_page() );
}

add_filter(
	'template_include',
	function ( string $template ): string {
		if ( is_embed() || mz_editing() ) {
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
		} elseif ( mz_sheet() ) {
			$ours = 'sheet.php';
		} elseif ( is_page() ) {
			$ours = 'page.php';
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

/* Elementor swaps a page's text for its own layout; the theme prints the text WordPress keeps. */
add_action(
	'wp',
	function (): void {
		if ( class_exists( '\Elementor\Plugin' ) && ! mz_editing() ) {
			\Elementor\Plugin::$instance->frontend->remove_content_filter();
		}
	}
);

/**
 * The text Elementor leaves in a page has lost its layout: icons without a size, links around nothing, buttons without a
 * look. Runs before wpautop, which then makes paragraphs of the loose lines.
 */
function mz_plain( string $html ): string {
	if ( ! mz_built( (int) get_the_ID() ) || mz_editing() ) {
		return $html;
	}
	$html = preg_replace( '~<svg\b.*?</svg>~is', '', $html ) ?? $html;
	$html = preg_replace( '~<a\b(?![^>]*\bhref=)[^>]*>.*?</a>|<a\b[^>]*>\s*</a>~is', '', $html ) ?? $html;
	$html = preg_replace( '~<a\b(?=[^>]*\brole="button")~i', '<a class="h-btn"', $html ) ?? $html;
	$html = preg_replace( '~(<a\b[^>]*>)\s+|\s+(</a>)~i', '$1$2', $html ) ?? $html;
	$html = preg_replace( '~\h*\R\s*~u', "\n\n", $html ) ?? $html;
	/* a slider was saved with every turn of its pictures: once is enough */
	$seen = array();
	$html = preg_replace_callback(
		'~(<figure\b[^>]*>.*?</figure>)(\s*[^\s<][^<\n]*)?~is',
		function ( array $m ) use ( &$seen ): string {
			$again         = isset( $seen[ $m[1] ] );
			$seen[ $m[1] ] = true;
			return $again ? '' : $m[0];
		},
		$html
	) ?? $html;
	return preg_replace_callback(
		'~(?:(?:<a\b[^>]*>\s*)?<img\b[^>]*>(?:\s*</a>)?\s*){2,}~i',
		fn( array $m ): string => '<div class="m-shots">' . preg_replace( '~\s*\R\s*~u', ' ', trim( $m[0] ) ) . "</div>\n\n",
		$html
	) ?? $html;
}
add_filter( 'the_content', 'mz_plain', 5 );

/* These pages keep a dead copy of a form, or "logged in as …" with a user's name, as their stored text. Rank Math would describe them with it. */
add_filter(
	'rank_math/replacements',
	function ( $found ) {
		$lead = array(
			'login' => 'ورود و ساختن حساب در مازستا، با شماره‌ی موبایل یا رمز عبور.',
			'form'  => is_page( 'online-payment' ) ? 'واریز آنلاین وجه برای خرید سیستم، قطعه یا خدمات مازستا، با کارت‌های عضو شتاب.' : 'درخواست پیش فاکتور سیستم و قطعه از مازستا، با مشاوره‌ی رایگان.',
		)[ mz_view() ] ?? '';
		if ( $lead && is_array( $found ) && isset( $found['%excerpt%'] ) && ! has_excerpt( get_queried_object_id() ) ) {
			$found['%excerpt%'] = $lead;
		}
		return $found;
	}
);

/* /shop-2/ was an empty page; it shows the shop, so search engines are told which address is the real one. */
add_filter( 'rank_math/frontend/canonical', fn( $url ) => is_page( 'shop-2' ) ? mz_url( 'online-shopping' ) : $url );

/* The review form of /add-review/ came with the old theme. Without it the page would show the bare shortcode. */
add_action(
	'init',
	function (): void {
		if ( ! shortcode_exists( 'order_review_form' ) ) {
			add_shortcode( 'order_review_form', fn(): string => '<p>برای نوشتن دیدگاه، سفارش خود را باز کنید و از صفحه‌ی همان محصول دیدگاهتان را بفرستید.</p><p><a class="h-btn" href="' . esc_url( mz_url( 'my-account/orders' ) ) . '">سفارش‌های من</a></p>' );
		}
	},
	99
);

/* A page builder's styles and scripts have nothing to do here. */
add_action(
	'wp_enqueue_scripts',
	function (): void {
		if ( mz_editing() ) {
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
		foreach ( $GLOBALS['wp_filter']['wp_footer']->callbacks as $priority => $calls ) {
			foreach ( $calls as $call ) {
				if ( is_array( $call['function'] ) && 'print_popups' === $call['function'][1] ) {
					remove_action( 'wp_footer', $call['function'], $priority );
				}
			}
		}
	},
	0
);
add_filter( 'elementor/frontend/print_google_fonts', '__return_false' );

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
