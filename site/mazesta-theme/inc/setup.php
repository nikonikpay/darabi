<?php
/**
 * Supports, menus and the one stylesheet and one script of the whole site.
 *
 * @package mazesta
 */

defined( 'ABSPATH' ) || exit;

add_action(
	'after_setup_theme',
	function (): void {
		load_theme_textdomain( 'mazesta', MZ_DIR . '/languages' );
		add_theme_support( 'title-tag' );
		add_theme_support( 'post-thumbnails' );
		add_theme_support( 'automatic-feed-links' );
		add_theme_support( 'responsive-embeds' );
		add_theme_support( 'align-wide' );
		add_theme_support( 'custom-logo' );
		add_theme_support( 'rank-math-breadcrumbs' );
		add_theme_support( 'mazesta-sms-login' ); // Mazesta Connect then offers signing in by SMS.
		add_theme_support( 'html5', array( 'comment-form', 'comment-list', 'gallery', 'caption', 'style', 'script', 'navigation-widgets' ) );
		// The image widths of the previous theme, so no picture of the shop has to be made again.
		add_theme_support( 'woocommerce', array( 'thumbnail_image_width' => 450, 'single_image_width' => 595 ) );
		// The previous theme's own location names: WordPress then keeps the menus where they are.
		register_nav_menus(
			array(
				'main-menu'   => 'منوی اصلی',
				'foot-menu-1' => 'منوی پایین سایت',
				'user-menu'   => 'منوی کاربر',
			)
		);
		$GLOBALS['content_width'] = 860;
	}
);

/** The menu of a location; while the theme is only being previewed, the one the previous theme had there. */
function mz_menu_items( string $location ): array {
	$menu = get_nav_menu_locations()[ $location ] ?? 0;
	if ( ! $menu ) {
		$old  = get_option( 'theme_mods_mweb-digiland-pro-child' );
		$menu = $old['nav_menu_locations'][ $location ] ?? 0;
	}
	$items = $menu ? wp_get_nav_menu_items( $menu ) : array();
	$tree  = array();
	foreach ( $items ? $items : array() as $item ) {
		$tree[ (int) $item->menu_item_parent ][] = $item;
	}
	return $tree;
}

add_action(
	'wp_enqueue_scripts',
	function (): void {
		$file = fn( string $path ): string => MZ_URI . '/assets/' . $path;
		$made = fn( string $path ): string => (string) filemtime( MZ_DIR . '/assets/' . $path );
		wp_enqueue_style( 'mazesta', $file( 'theme.css' ), array(), $made( 'theme.css' ) );
		wp_enqueue_script( 'mazesta', $file( 'theme.js' ), array(), $made( 'theme.js' ), array( 'strategy' => 'defer', 'in_footer' => true ) );
		wp_localize_script(
			'mazesta',
			'MZ',
			array(
				'model' => $file( 'model3d.js' ) . '?ver=' . $made( 'model3d.js' ),
				'shop'  => mz_url( 'product-category' ),
				'cart'  => class_exists( 'WC_AJAX' ) ? WC_AJAX::get_endpoint( 'add_to_cart' ) : '',
			)
		);
		if ( is_singular() && comments_open() && get_option( 'thread_comments' ) ) {
			wp_enqueue_script( 'comment-reply' );
		}
	},
	20
);

/* Before the first paint: the theme the visitor chose, else the system's. In the page, so a cached page serves both. */
add_action(
	'wp_head',
	function (): void {
		echo '<script data-no-optimize="1" data-no-defer="1">(function(d){var t=null;try{t=localStorage.getItem("mz-theme")}catch(e){}d.setAttribute("data-theme",t||(matchMedia("(prefers-color-scheme: light)").matches?"light":"dark"));d.className=d.className.replace("no-js","js")})(document.documentElement)</script>' . "\n";
		printf( '<link rel="preload" href="%s" as="font" type="font/woff2" crossorigin>' . "\n", esc_url( MZ_URI . '/assets/fonts/Vazirmatn-Variable.woff2' ) );
		echo '<meta name="theme-color" content="#141413" media="(prefers-color-scheme: dark)"><meta name="theme-color" content="#eae7df" media="(prefers-color-scheme: light)">' . "\n";
		if ( ! has_site_icon() ) {
			printf( '<link rel="icon" href="%s">' . "\n", esc_url( MZ_URI . '/assets/img/logo.svg' ) );
		}
	},
	1
);

/* What the previous theme's "header code" box held: the visitor statistics and Google's proof of ownership. */
add_action(
	'wp_head',
	function (): void {
		if ( mz_opt( 'gbp' ) ) {
			printf( '<meta name="business-profile-verification" content="%s">' . "\n", esc_attr( mz_opt( 'gbp' ) ) );
		}
		if ( preg_match( '/^[A-Z]{1,3}-[A-Z0-9-]+$/', mz_opt( 'ga' ) ) ) {
			printf( '<script async src="%s"></script><script>window.dataLayer=window.dataLayer||[];function gtag(){dataLayer.push(arguments)}gtag("js",new Date());gtag("config","%s")</script>' . "\n", esc_url( 'https://www.googletagmanager.com/gtag/js?id=' . mz_opt( 'ga' ) ), esc_js( mz_opt( 'ga' ) ) ); // phpcs:ignore WordPress.WP.EnqueuedResources.NonEnqueuedScript -- Google's own snippet.
		}
	}
);

/* Emoji detection script and its styles: every system this site is read on draws emoji by itself. */
remove_action( 'wp_head', 'print_emoji_detection_script', 7 );
remove_action( 'wp_print_styles', 'print_emoji_styles' );
remove_action( 'wp_head', 'wp_generator' );

add_filter( 'excerpt_length', fn(): int => 28 );
add_filter( 'excerpt_more', fn(): string => '…' );

/** Pages of a list, the same look for posts and products. */
function mz_pages(): void {
	the_posts_pagination(
		array(
			'mid_size'           => 1,
			'prev_text'          => 'قبلی',
			'next_text'          => 'بعدی',
			'screen_reader_text' => 'صفحه‌بندی',
		)
	);
}

/** One post in a list. The first of a list is told to load at once: it is on the first screen. */
function mz_post_card( WP_Post $post, bool $lazy = true, string $size = 'medium_large' ): void {
	$cats  = get_the_category( $post->ID );
	$image = get_the_post_thumbnail( $post, $size, array( 'alt' => '', 'loading' => $lazy ? 'lazy' : 'eager' ) );
	printf(
		'<a class="h-post" href="%s"><span class="shot">%s</span><h3>%s</h3><p><span>%s</span><time datetime="%s">%s</time></p></a>',
		esc_url( get_permalink( $post ) ),
		$image, // phpcs:ignore WordPress.Security.EscapeOutput.OutputNotEscaped -- core built it.
		esc_html( get_the_title( $post ) ),
		esc_html( $cats ? $cats[0]->name : '' ),
		esc_attr( get_the_date( 'c', $post ) ),
		esc_html( get_the_date( '', $post ) )
	);
}

/** The magazine's topics, the one being read marked. */
function mz_post_topics(): void {
	$cats = get_categories( array( 'orderby' => 'count', 'order' => 'DESC', 'number' => 12, 'hide_empty' => true ) );
	if ( count( $cats ) < 2 || is_search() ) {
		return;
	}
	echo '<nav class="s-subs" aria-label="دسته‌های مجله">';
	foreach ( $cats as $cat ) {
		printf( '<a href="%s"%s>%s</a>', esc_url( get_category_link( $cat ) ), is_category( $cat->term_id ) ? ' class="on" aria-current="page"' : '', esc_html( $cat->name ) );
	}
	echo '</nav>';
}

/** An article with an id on each of its second-level headings, and the list of them: [ html, [ id => title ] ]. */
function mz_toc( string $html ): array {
	$list = array();
	$html = preg_replace_callback(
		'/<h2\b([^>]*)>(.*?)<\/h2>/su',
		function ( array $m ) use ( &$list ): string {
			$title = trim( wp_strip_all_tags( html_entity_decode( $m[2] ) ) );
			if ( '' === $title ) {
				return $m[0];
			}
			if ( preg_match( '/\bid=(["\'])(.+?)\1/', $m[1], $own ) ) {
				$list[ $own[2] ] = $title;
				return $m[0];
			}
			$id          = 'part-' . ( count( $list ) + 1 );
			$list[ $id ] = $title;
			return '<h2 id="' . $id . '"' . $m[1] . '>' . $m[2] . '</h2>';
		},
		$html
	);
	return array( $html, $list );
}

/** A Gregorian day as the shop's readers know it: "10 آذر 1405". */
function mz_jalali( int $year, int $month, int $day ): string {
	$names = array( 'فروردین', 'اردیبهشت', 'خرداد', 'تیر', 'مرداد', 'شهریور', 'مهر', 'آبان', 'آذر', 'دی', 'بهمن', 'اسفند' );
	$leap  = $month > 2 ? $year + 1 : $year;
	$days  = 355666 + 365 * $year + intdiv( $leap + 3, 4 ) - intdiv( $leap + 99, 100 ) + intdiv( $leap + 399, 400 ) + $day + array( 0, 31, 59, 90, 120, 151, 181, 212, 243, 273, 304, 334 )[ $month - 1 ];
	$to    = -1595 + 33 * intdiv( $days, 12053 );
	$days %= 12053;
	$to   += 4 * intdiv( $days, 1461 );
	$days %= 1461;
	if ( $days > 365 ) {
		$to  += intdiv( $days - 1, 365 );
		$days = ( $days - 1 ) % 365;
	}
	$first = $days < 186;
	return ( 1 + ( $first ? $days % 31 : ( $days - 186 ) % 30 ) ) . ' ' . $names[ $first ? intdiv( $days, 31 ) : 6 + intdiv( $days - 186, 30 ) ] . ' ' . $to;
}

// What a reader sees is Persian, as on the previous theme; the machine's own date (a named format) stays as it is.
add_filter( 'get_the_date', fn( $text, $format, $post ) => '' === $format && $post ? mz_jalali( ...array_map( 'intval', explode( '-', substr( $post->post_date, 0, 10 ) ) ) ) : $text, 20, 3 );
add_filter( 'get_comment_date', fn( $text, $format, $comment ) => '' === $format && $comment ? mz_jalali( ...array_map( 'intval', explode( '-', substr( $comment->comment_date, 0, 10 ) ) ) ) : $text, 20, 3 );
// The shop's own dates (orders, the receipt, its letters); only in the format shown to people, so no machine's date is touched.
add_filter( 'date_i18n', fn( $text, $format, $time ) => function_exists( 'wc_date_format' ) && wc_date_format() === $format && ! is_admin() ? mz_jalali( ...array_map( 'intval', explode( '-', gmdate( 'Y-n-j', (int) $time ) ) ) ) : $text, 20, 3 );

// The words on the page only: the path in Rank Math's schema stays as search engines already know it.
add_filter( 'rank_math/frontend/breadcrumb/html', fn( $html ) => str_replace( array( '>Home<', '>Shop<', '>Results for ', '>404 Error: page not found<' ), array( '>خانه<', '>فروشگاه<', '>جستجوی ', '>صفحه پیدا نشد<' ), $html ) );

// Forms wear the theme's own clothes: neither Gravity Forms' stylesheet nor the old theme's form style on top of it.
add_filter( 'gform_disable_css', '__return_true' );
add_filter( 'gform_disable_form_theme_css', '__return_true' );
add_action(
	'wp_print_styles',
	function (): void {
		foreach ( wp_styles()->queue as $handle ) {
			if ( str_contains( (string) ( wp_styles()->registered[ $handle ]->src ?? '' ), '/mazesta-form-style/' ) ) {
				wp_dequeue_style( $handle );
			}
		}
	},
	100
);
