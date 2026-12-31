<?php
/**
 * The shop: cards, filters and the product page. WooCommerce keeps doing the selling; this only arranges its hooks.
 *
 * @package mazesta
 */

defined( 'ABSPATH' ) || exit;

/* ---------------------------------------------------------------- styles and scripts */

/* Brand addresses are /brand/… on the site; without a saved setting WooCommerce makes them from a translated word. */
add_filter(
	'register_taxonomy_product_brand',
	function ( array $args ): array {
		if ( ! get_option( 'woocommerce_brand_permalink' ) ) {
			$args['rewrite']['slug'] = 'brand';
		}
		return $args;
	}
);

add_filter( 'woocommerce_enqueue_styles', '__return_empty_array' );
add_action(
	'wp_enqueue_scripts',
	function (): void {
		wp_dequeue_style( 'wc-blocks-style' );
		wp_dequeue_style( 'brands-styles' );
		if ( is_cart() || is_checkout() || is_account_page() ) {
			return;
		}
		$product  = is_product() ? wc_get_product( get_queried_object_id() ) : null;
		$variable = $product && $product->is_type( 'variable' );
		foreach ( array( 'wc-single-product', 'wc-add-to-cart', 'wc-cart-fragments', 'woocommerce', 'wc-photoswipe-ui-default', 'wc-zoom', 'wc-flexslider' ) as $handle ) {
			if ( ! $variable || 'woocommerce' !== $handle ) {
				wp_dequeue_script( $handle );
			}
		}
	},
	99
);

/* ---------------------------------------------------------------- products without a price */

/** Whether a product is sold by quote: the shop lists many systems without a price on purpose. */
function mz_is_quote( WC_Product $product ): bool {
	return '' === $product->get_price() || (float) $product->get_price() <= 0;
}

function mz_quote_url( WC_Product $product ): string {
	return has_term( 'systems', 'product_cat', $product->get_id() ) || mz_in_category( $product->get_id(), 'systems' )
		? add_query_arg( 'mz_system', $product->get_id(), mz_url( 'factor' ) )
		: mz_url( 'pre-invoice-application-form' );
}

/** Whether a product stands in a category or anywhere below it. */
function mz_in_category( int $id, string $slug ): bool {
	$term = get_term_by( 'slug', $slug, 'product_cat' );
	if ( ! $term ) {
		return false;
	}
	foreach ( wc_get_product_term_ids( $id, 'product_cat' ) as $own ) {
		if ( $own === $term->term_id || in_array( $term->term_id, get_ancestors( $own, 'product_cat', 'taxonomy' ), true ) ) {
			return true;
		}
	}
	return false;
}

$mz_priced = fn( bool $ok, WC_Product $product ): bool => $ok && ! mz_is_quote( $product );
add_filter( 'woocommerce_is_purchasable', $mz_priced, 20, 2 );
add_filter( 'woocommerce_variation_is_purchasable', $mz_priced, 20, 2 );

add_filter(
	'woocommerce_get_price_html',
	function ( string $html, WC_Product $product ): string {
		// Asking the price is no price: a "0" or an empty place would read as one.
		return mz_is_quote( $product ) && ! is_admin() ? '<span class="call">استعلام قیمت</span>' : $html;
	},
	20,
	2
);

/* ---------------------------------------------------------------- lists */

/** The newest products of a category and what is below it, or of everything but it. */
function mz_products( int $count, string $in = '', string $not_in = '' ): array {
	$args = array( 'status' => 'publish', 'visibility' => 'catalog', 'limit' => $count, 'orderby' => 'date', 'order' => 'DESC' );
	if ( $in || $not_in ) {
		$args['tax_query'] = array( array( 'taxonomy' => 'product_cat', 'field' => 'slug', 'terms' => $in ? $in : $not_in, 'operator' => $in ? 'IN' : 'NOT IN' ) ); // phpcs:ignore WordPress.DB.SlowDBQuery -- ten rows, and the page is cached.
	}
	return wc_get_products( $args );
}
/* wc_get_products() drops an unknown "tax_query" on its own; this hands it to WP_Query. */
add_filter(
	'woocommerce_product_data_store_cpt_get_products_query',
	function ( array $query, array $vars ): array {
		if ( ! empty( $vars['tax_query'] ) ) {
			$query['tax_query'] = array_merge( $query['tax_query'] ?? array(), $vars['tax_query'] ); // phpcs:ignore WordPress.DB.SlowDBQuery
		}
		return $query;
	},
	10,
	2
);

/** One product in a list. */
function mz_product_card( WC_Product $product ): void {
	$url    = $product->get_permalink();
	$system = mz_in_category( $product->get_id(), 'systems' );
	$sold   = ! $product->is_in_stock();
	?>
	<article class="h-prod<?php echo $system ? ' system' : ''; ?><?php echo $sold ? ' out' : ''; ?>">
		<a href="<?php echo esc_url( $url ); ?>" class="go"><span class="shot"><?php echo $product->get_image( 'woocommerce_thumbnail', array( 'alt' => '', 'loading' => 'lazy', 'sizes' => '(max-width:640px) 46vw, 240px' ) ); // phpcs:ignore WordPress.Security.EscapeOutput.OutputNotEscaped ?></span><h3><?php echo esc_html( $product->get_name() ); ?></h3></a>
		<?php if ( $product->is_on_sale() && ! mz_is_quote( $product ) ) : ?>
			<span class="off">فروش ویژه</span>
		<?php endif; ?>
		<p class="cost"><?php echo $sold ? '<span class="none">ناموجود</span>' : wp_kses_post( $product->get_price_html() ); ?></p>
		<?php if ( $product->is_type( 'simple' ) && $product->is_purchasable() && ! $sold ) : ?>
			<a class="h-ico add" href="<?php echo esc_url( $product->add_to_cart_url() ); ?>" data-add="<?php echo esc_attr( $product->get_id() ); ?>" rel="nofollow" aria-label="<?php echo esc_attr( 'افزودن به سبد خرید: ' . $product->get_name() ); ?>"><?php echo mz_icon( 'cart' ); // phpcs:ignore WordPress.Security.EscapeOutput.OutputNotEscaped ?></a>
		<?php endif; ?>
	</article>
	<?php
}

/* ---------------------------------------------------------------- filters: brand, stock, and WooCommerce's own filter_* */

add_action(
	'woocommerce_product_query',
	function ( WP_Query $query ): void {
		// phpcs:disable WordPress.Security.NonceVerification.Recommended -- a public list's filter changes nothing.
		$brand = sanitize_title( wp_unslash( is_string( $_GET['m_brand'] ?? null ) ? $_GET['m_brand'] : '' ) ); // phpcs:ignore WordPress.Security.ValidatedSanitizedInput
		if ( $brand && taxonomy_exists( 'product_brand' ) ) {
			$query->set( 'tax_query', array_merge( (array) $query->get( 'tax_query' ), array( array( 'taxonomy' => 'product_brand', 'field' => 'slug', 'terms' => $brand ) ) ) );
		}
		if ( ! empty( $_GET['m_stock'] ) ) {
			$query->set( 'meta_query', array_merge( (array) $query->get( 'meta_query' ), array( array( 'key' => '_stock_status', 'value' => 'instock' ) ) ) );
		}
		// phpcs:enable
	}
);
/* On a change of theme WooCommerce queues every picture of the site to be cut again, tens of thousands here, on the very day the site must be quick. A size that is missing is still made when first asked for. */
add_filter( 'woocommerce_background_image_regeneration', '__return_false' );
/* As many as before: with more on a page, the last numbers of /page/N, which search engines know, would be gone. */
add_filter( 'loop_shop_per_page', fn(): int => 12, 99 );

/**
 * What the products of a category can be told apart by: param => [ label, [ slug => [ name, count ] ] ].
 * One query, kept until a product changes.
 */
function mz_facets( int $category ): array {
	global $wpdb;
	$key    = 'mz_facets_' . $category . '_' . WC_Cache_Helper::get_transient_version( 'product' );
	$facets = get_transient( $key );
	if ( is_array( $facets ) ) {
		return $facets;
	}
	$labels = array( 'product_brand' => 'برند' );
	foreach ( wc_get_attribute_taxonomies() as $attribute ) {
		$labels[ wc_attribute_taxonomy_name( $attribute->attribute_name ) ] = $attribute->attribute_label;
	}
	$labels = array_filter( $labels, 'taxonomy_exists', ARRAY_FILTER_USE_KEY );
	$terms  = $category ? array_merge( array( $category ), get_term_children( $category, 'product_cat' ) ) : array();
	$facets = array();
	if ( $labels ) {
		$sql  = "SELECT tt.taxonomy, t.slug, t.name, COUNT( DISTINCT p.ID ) AS n FROM {$wpdb->posts} p
			JOIN {$wpdb->term_relationships} r ON r.object_id = p.ID
			JOIN {$wpdb->term_taxonomy} tt ON tt.term_taxonomy_id = r.term_taxonomy_id
			JOIN {$wpdb->terms} t ON t.term_id = tt.term_id
			WHERE p.post_type = 'product' AND p.post_status = 'publish' AND tt.taxonomy IN (" . implode( ',', array_fill( 0, count( $labels ), '%s' ) ) . ')';
		$args = array_keys( $labels );
		if ( $terms ) {
			$sql .= " AND p.ID IN ( SELECT r2.object_id FROM {$wpdb->term_relationships} r2 JOIN {$wpdb->term_taxonomy} t2 ON t2.term_taxonomy_id = r2.term_taxonomy_id WHERE t2.taxonomy = 'product_cat' AND t2.term_id IN (" . implode( ',', array_fill( 0, count( $terms ), '%d' ) ) . ') )';
			$args = array_merge( $args, $terms );
		}
		$rows = $wpdb->get_results( $wpdb->prepare( $sql . ' GROUP BY tt.taxonomy, t.term_id ORDER BY n DESC', $args ) ); // phpcs:ignore WordPress.DB -- placeholders are made above, the result is kept in a transient.
		foreach ( $rows as $row ) {
			$param = 'product_brand' === $row->taxonomy ? 'm_brand' : 'filter_' . substr( $row->taxonomy, 3 );
			$facets[ $param ][0] = $labels[ $row->taxonomy ];
			if ( count( $facets[ $param ][1] ?? array() ) < 24 ) {
				$facets[ $param ][1][ $row->slug ] = array( $row->name, (int) $row->n );
			}
		}
		// A filter with one choice sorts nothing out.
		$facets = array_slice( array_filter( $facets, fn( array $f ): bool => count( $f[1] ) > 1 ), 0, 8, true );
	}
	set_transient( $key, $facets, DAY_IN_SECONDS );
	return $facets;
}

/** The filters as plain links: they work without a script, and only these addresses exist. */
function mz_filters( int $category ): void {
	// phpcs:disable WordPress.Security.NonceVerification.Recommended -- links to a public list.
	$base = remove_query_arg( array( 'paged', 'product-page' ), preg_replace( '#/page/\d+#', '', esc_url_raw( wp_unslash( $_SERVER['REQUEST_URI'] ?? '' ) ) ) );
	$link = function ( string $param, string $value, string $name, ?int $count, bool $on ) use ( $base ): void {
		printf( '<a href="%s" rel="nofollow"%s>%s%s</a>', esc_url( $on ? remove_query_arg( $param, $base ) : add_query_arg( $param, $value, $base ) ), $on ? ' class="on" aria-current="true"' : '', esc_html( $name ), null === $count ? '' : ' <small class="num">' . (int) $count . '</small>' );
	};
	echo '<div class="s-facet"><h3>موجودی</h3><div>';
	$link( 'm_stock', '1', 'فقط کالاهای موجود', null, ! empty( $_GET['m_stock'] ) );
	echo '</div></div>';
	foreach ( mz_facets( $category ) as $param => $facet ) {
		$now = isset( $_GET[ $param ] ) && is_string( $_GET[ $param ] ) ? sanitize_title( wp_unslash( $_GET[ $param ] ) ) : '';
		echo '<details class="s-facet"' . ( $now || 'm_brand' === $param ? ' open' : '' ) . '><summary>' . esc_html( $facet[0] ) . '</summary><div>';
		foreach ( $facet[1] as $slug => $term ) {
			$link( $param, urldecode( $slug ), $term[0], $term[1], sanitize_title( urldecode( $slug ) ) === $now );
		}
		echo '</div></details>';
	}
	// phpcs:enable
}

/* ---------------------------------------------------------------- the product page */

add_action(
	'wp',
	function (): void {
		remove_action( 'woocommerce_before_main_content', 'woocommerce_output_content_wrapper', 10 );
		remove_action( 'woocommerce_before_main_content', 'woocommerce_breadcrumb', 20 );
		remove_action( 'woocommerce_after_main_content', 'woocommerce_output_content_wrapper_end', 10 );
		remove_action( 'woocommerce_sidebar', 'woocommerce_get_sidebar', 10 );
		remove_action( 'woocommerce_before_single_product_summary', 'woocommerce_show_product_sale_flash', 10 );
		remove_action( 'woocommerce_before_single_product_summary', 'woocommerce_show_product_images', 20 );
		remove_action( 'woocommerce_after_single_product_summary', 'woocommerce_output_product_data_tabs', 10 );
		add_action( 'woocommerce_before_single_product_summary', 'mz_product_gallery', 20 );
		add_action( 'woocommerce_after_single_product_summary', 'mz_product_sections', 10 );
	}
);

/** The product's pictures: the big one, its row, and the full size in a dialog. */
function mz_product_gallery(): void {
	global $product;
	$ids  = array_values( array_unique( array_filter( array_merge( array( (int) $product->get_image_id() ), array_map( 'intval', $product->get_gallery_image_ids() ) ) ) ) );
	$name = $product->get_name();
	echo '<div class="p-shots woocommerce-product-gallery">';
	if ( ! $ids ) {
		echo '<div class="p-big">' . wc_placeholder_img( 'woocommerce_single' ) . '</div></div>'; // phpcs:ignore WordPress.Security.EscapeOutput.OutputNotEscaped
		return;
	}
	printf(
		'<a class="p-big woocommerce-product-gallery__image" href="%s" data-zoom>%s</a>',
		esc_url( wp_get_attachment_image_url( $ids[0], 'full' ) ),
		wp_get_attachment_image( $ids[0], 'woocommerce_single', false, array( 'class' => 'wp-post-image', 'alt' => mz_alt( $ids[0], $name ), 'loading' => 'eager', 'fetchpriority' => 'high', 'sizes' => '(max-width:900px) 92vw, 560px' ) )
	);
	if ( count( $ids ) > 1 ) {
		echo '<div class="p-row">';
		foreach ( $ids as $n => $id ) {
			$big = wp_get_attachment_image_src( $id, 'woocommerce_single' );
			if ( $big ) {
				printf( '<button type="button" aria-pressed="%s" data-src="%s" data-full="%s" aria-label="%s">%s</button>', $n ? 'false' : 'true', esc_url( $big[0] ), esc_url( wp_get_attachment_image_url( $id, 'full' ) ), esc_attr( sprintf( 'عکس %d از %d', $n + 1, count( $ids ) ) ), wp_get_attachment_image( $id, 'woocommerce_gallery_thumbnail', false, array( 'alt' => '' ) ) );
			}
		}
		echo '</div>';
	}
	echo '</div>';
}

function mz_alt( int $image, string $fallback ): string {
	$alt = trim( (string) get_post_meta( $image, '_wp_attachment_image_alt', true ) );
	return $alt ? $alt : $fallback;
}

/* The subtitle, the good and the bad: fields of the previous theme that the shop's staff filled in. */
add_action(
	'woocommerce_single_product_summary',
	function (): void {
		$line = get_post_meta( get_the_ID(), '_product_subtitle', true );
		if ( is_string( $line ) && trim( $line ) ) {
			echo '<p class="p-sub">' . esc_html( wp_strip_all_tags( $line ) ) . '</p>';
		}
	},
	6
);

/* What to do when it cannot be put in the cart. */
add_action(
	'woocommerce_single_product_summary',
	function (): void {
		global $product;
		if ( ! $product->is_type( array( 'simple', 'variable' ) ) || $product->is_purchasable() && $product->is_in_stock() ) {
			return;
		}
		$ask = mz_is_quote( $product );
		echo '<div class="p-ask"><p>' . esc_html( $ask ? 'قیمت این محصول با مشاوره و بر اساس پیکربندی شما اعلام می‌شود.' : 'این محصول الان موجود نیست. برای زمان رسیدن یا مدل جایگزین با ما تماس بگیرید.' ) . '</p><div class="h-acts">';
		if ( $ask ) {
			printf( '<a class="h-btn primary" href="%s">درخواست پیش فاکتور</a>', esc_url( mz_quote_url( $product ) ) );
		}
		printf( '<a class="h-btn%s" href="%s">تماس با فروش <span class="num">%s</span></a></div></div>', $ask ? '' : ' primary', esc_url( mz_tel( mz_opt( 'phone' ) ) ), esc_html( mz_opt( 'phone' ) ) );
	},
	31
);
add_action(
	'woocommerce_single_product_summary',
	function (): void {
		echo '<ul class="p-trust"><li>بررسی نو و پلمپ بودن قطعه پیش از تحویل</li><li>مشاوره‌ی رایگان پیش از خرید</li><li><a href="' . esc_url( mz_url( 'instalments' ) ) . '">امکان خرید اقساطی</a></li></ul>';
	},
	35
);

/** Description, specifications, comments and whatever a plugin adds: one after the other, so all of it is read and indexed. */
function mz_product_sections(): void {
	global $product;
	$tabs = array_filter( (array) apply_filters( 'woocommerce_product_tabs', array() ), fn( $tab ): bool => isset( $tab['callback'], $tab['title'] ) );
	$html = array();
	foreach ( $tabs as $key => $tab ) {
		ob_start();
		call_user_func( $tab['callback'], $key, $tab );
		$body = trim( (string) ob_get_clean() );
		if ( '' !== $body ) {
			$html[ $key ] = array( wp_strip_all_tags( apply_filters( 'woocommerce_product_' . $key . '_tab_title', $tab['title'], $key ) ), $body );
		}
	}
	$sides = array_filter( array( 'good' => mz_meta_lines( 'mweb_product_review_good' ), 'bad' => mz_meta_lines( 'mweb_product_review_bad' ) ) );
	if ( $sides ) {
		$list = '';
		foreach ( $sides as $side => $lines ) {
			$list .= '<div class="' . $side . '"><h3>' . ( 'good' === $side ? 'نقاط قوت' : 'نقاط ضعف' ) . '</h3><ul><li>' . implode( '</li><li>', array_map( 'esc_html', $lines ) ) . '</li></ul></div>';
		}
		$html = array_slice( $html, 0, 1, true ) + array( 'sides' => array( 'نقاط قوت و ضعف', '<div class="p-sides">' . $list . '</div>' ) ) + $html;
	}
	if ( ! $html ) {
		return;
	}
	echo '<div class="p-parts"><nav class="p-nav" aria-label="بخش‌های این محصول">';
	foreach ( $html as $key => $part ) {
		printf( '<a href="#tab-%s">%s</a>', esc_attr( $key ), esc_html( $part[0] ) );
	}
	echo '</nav>';
	foreach ( $html as $key => $part ) {
		$plate = 'description' === $key && mz_built( $product->get_id() );
		printf( '<section class="p-part %s" id="tab-%s"%s>%s</section>', $plate ? 'm-legacy' : 'm-prose', esc_attr( $key ), $plate ? ' data-theme="light"' : '', $part[1] ); // phpcs:ignore WordPress.Security.EscapeOutput.OutputNotEscaped -- WooCommerce's and the plugins' own panels.
	}
	echo '</div>';
}

function mz_meta_lines( string $key ): array {
	$value = get_post_meta( get_the_ID(), $key, true );
	$lines = is_array( $value ) ? array_filter( $value, 'is_scalar' ) : preg_split( '/\R|<br\s*\/?>/u', (string) $value );
	return array_values( array_filter( array_map( fn( $line ): string => trim( wp_strip_all_tags( (string) $line ) ), $lines ) ) );
}

/* Four, in one row. */
add_filter( 'woocommerce_output_related_products_args', fn( array $args ): array => array_merge( $args, array( 'posts_per_page' => 5, 'columns' => 5 ) ) );
add_filter( 'woocommerce_upsell_display_args', fn( array $args ): array => array_merge( $args, array( 'posts_per_page' => 5, 'columns' => 5 ) ) );
/* The cart: a word about stock above it, and its printable proforma. */
add_action(
	'woocommerce_before_cart',
	function (): void {
		if ( mz_opt( 'cart_note' ) ) {
			printf( '<div class="m-hint"><p>%s</p><a class="num" href="%s">%s</a></div>', esc_html( mz_opt( 'cart_note' ) ), esc_url( mz_tel( mz_opt( 'phone' ) ) ), esc_html( mz_opt( 'phone' ) ) );
		}
	}
);
add_action( 'woocommerce_proceed_to_checkout', fn() => printf( '<a class="h-btn" href="%s">پیش‌فاکتور قابل چاپ</a>', esc_url( mz_url( 'request-invoice' ) ) ), 30 );
add_filter( 'woocommerce_cross_sells_total', fn(): int => 4 );

/* The page titles are the templates' own. */
add_filter( 'woocommerce_show_page_title', '__return_false' );
