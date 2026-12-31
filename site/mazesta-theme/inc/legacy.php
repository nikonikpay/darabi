<?php
/**
 * What years of content bring with them: addresses that the previous theme made, and colours typed into the texts.
 * Nothing here writes to the database.
 *
 * @package mazesta
 */

defined( 'ABSPATH' ) || exit;

/* The previous theme itself registered these. Search engines know their addresses, so they have to go on answering. */
add_action(
	'init',
	function (): void {
		$types = array(
			'brand'      => array( 'label' => 'برند همکار', 'menu_icon' => 'dashicons-awards', 'has_archive' => true, 'rewrite' => array( 'slug' => 'partner' ) ),
			'slider'     => array( 'label' => 'اسلاید', 'menu_icon' => 'dashicons-image-flip-horizontal' ),
			'mweb_story' => array( 'label' => 'استوری', 'menu_icon' => 'dashicons-format-status', 'rewrite' => array( 'slug' => 'story' ) ),
		);
		foreach ( $types as $type => $args ) {
			if ( ! post_type_exists( $type ) ) {
				register_post_type( $type, $args + array( 'public' => true, 'supports' => array( 'title', 'thumbnail' ) ) ); // phpcs:ignore WordPress.NamingConventions.ValidPostTypeSlug
			}
		}
		if ( ! taxonomy_exists( 'slider_category' ) ) {
			register_taxonomy( 'slider_category', 'slider', array( 'label' => 'دسته‌ی اسلاید', 'hierarchical' => true, 'show_admin_column' => true, 'rewrite' => array( 'slug' => 'slider-category' ) ) );
		}
	},
	20
);

/** Lightness of a CSS colour, 0 to 1, and how colourful it is; null for one this does not read. */
function mz_light( string $value ): ?array {
	$named = array( 'black' => '000', 'white' => 'fff', 'gray' => '808080', 'grey' => '808080' );
	$value = strtolower( $value );
	if ( preg_match( '/#([0-9a-f]{8}|[0-9a-f]{6}|[0-9a-f]{3,4})\b/', $value, $m ) ) {
		$hex = $m[1];
	} elseif ( preg_match( '/\b(black|white|gray|grey)\b/', $value, $m ) ) {
		$hex = $named[ $m[1] ];
	} elseif ( preg_match( '/rgba?\(\s*(\d+)[\s,]+(\d+)[\s,]+(\d+)(?:[\s,\/]+([\d.]+%?))?/', $value, $m ) ) {
		if ( isset( $m[4] ) && (float) $m[4] < 0.5 && ! str_contains( $m[4], '%' ) ) {
			return null;
		}
		$hex = sprintf( '%02x%02x%02x', min( 255, (int) $m[1] ), min( 255, (int) $m[2] ), min( 255, (int) $m[3] ) );
	} else {
		return null;
	}
	if ( strlen( $hex ) < 6 ) {
		$hex = $hex[0] . $hex[0] . $hex[1] . $hex[1] . $hex[2] . $hex[2];
	}
	list( $r, $g, $b ) = array_map( 'hexdec', str_split( substr( $hex, 0, 6 ), 2 ) );
	return array( ( 0.299 * $r + 0.587 * $g + 0.114 * $b ) / 255, ( max( $r, $g, $b ) - min( $r, $g, $b ) ) / 255 );
}

/**
 * Declarations written for a white page, in the theme's own colours: dark ink, pale plates and pale lines follow the
 * light or dark theme; a real colour stays, and what stands on it gets a readable ink.
 */
function mz_ink_css( string $css ): string {
	$plate = null;
	$ink   = false;
	$parts = array();
	foreach ( preg_split( '/;(?![^(]*\))/', $css ) as $part ) {
		if ( preg_match( '/^(\s*)(color|background|background-color|border(?:-[a-z]+)*)(\s*:\s*)(.+?)(\s*!important)?\s*$/is', $part, $m ) ) {
			$name  = strtolower( $m[2] );
			$light = str_contains( $m[4], 'url(' ) ? null : mz_light( $m[4] );
			$new   = '';
			if ( $light && 'color' === $name ) {
				$ink = $light[0] >= 0.62;
				$new = $light[0] < 0.3 ? 'var(--paper)' : ( $light[0] < 0.62 && $light[1] < 0.25 ? 'var(--paper-2)' : ( $light[0] < 0.62 ? 'var(--accent)' : '' ) );
			} elseif ( $light && str_starts_with( $name, 'background' ) ) {
				$plate = $light[0] > 0.86 ? null : $light[0];
				$new   = $light[0] > 0.86 ? 'var(--ink-2)' : '';
			} elseif ( $light && $light[0] > 0.7 ) {
				$new = preg_replace( '/#[0-9a-f]{3,8}\b|rgba?\([^)]*\)|\bwhite\b/i', 'var(--rule-2)', $m[4] );
			}
			$part = $new ? $m[1] . $m[2] . $m[3] . $new . ( $m[5] ?? '' ) : $part;
			if ( 'color' === $name ) {
				$parts['color'] = $part;
				continue;
			}
		}
		$parts[] = $part;
	}
	if ( null !== $plate && ! ( $ink && $plate < 0.62 ) ) {
		$parts['color'] = 'color:' . ( $plate < 0.55 ? '#fff' : '#17160f' );
	}
	return implode( ';', $parts );
}

/** The same over a text: its style attributes and its own style blocks. */
function mz_ink( string $html ): string {
	if ( is_feed() || is_admin() || defined( 'REST_REQUEST' ) || ! str_contains( $html, 'style' ) || mz_built( (int) get_the_ID() ) ) {
		return $html;
	}
	$html = preg_replace_callback( '/(\sstyle=)(["\'])(.*?)\2/is', fn( array $m ): string => $m[1] . $m[2] . mz_ink_css( $m[3] ) . $m[2], $html ) ?? $html;
	return preg_replace_callback(
		'/(<style\b[^>]*>)(.*?)(<\/style>)/is',
		fn( array $m ): string => $m[1] . preg_replace_callback( '/\{([^{}]*)\}/', fn( array $r ): string => '{' . mz_ink_css( $r[1] ) . '}', $m[2] ) . $m[3],
		$html
	) ?? $html;
}
foreach ( array( 'the_content', 'term_description', 'woocommerce_short_description' ) as $mz_hook ) {
	add_filter( $mz_hook, 'mz_ink', 999 );
}
