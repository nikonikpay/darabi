<?php
/**
 * What the site says about itself, and the small builders the templates share.
 *
 * Everything in mz_defaults() can be changed in Appearance > Customize > Mazesta; the value here is what shows until then.
 *
 * @package mazesta
 */

defined( 'ABSPATH' ) || exit;

/** Settings: key => [ label, default, kind ]. A "lines" setting is one item per line, its columns parted by "|". */
function mz_defaults(): array {
	return array(
		'hero_title'   => array( 'تیتر اصلی صفحه‌ی اول', 'سیستم حرفه‌ای، ساخته‌ی دست مازستا', 'text' ),
		'hero_text'    => array( 'متن زیر تیتر', 'از سال ۸۷ برای معماران، انیماتورها، تدوینگرها و گیمرها سیستم می‌سازیم. قطعه را با نرم‌افزار شما انتخاب می‌کنیم، پیش از اسمبل بررسی می‌کنیم و پشت کارمان می‌مانیم.', 'textarea' ),
		'hero_image'   => array( 'عکس صفحه‌ی اول (نشانی؛ خالی یعنی عکس خود قالب)', '', 'url' ),
		'years'        => array( 'سال فعالیت', '18', 'text' ),
		'sold'         => array( 'تعداد سیستم فروخته‌شده', '12620', 'text' ),
		'phone'        => array( 'تلفن شرکت', '021-41139', 'text' ),
		'sales'        => array( 'موبایل فروش', '09197588700', 'text' ),
		'support'      => array( 'موبایل پشتیبانی', '09197588701', 'text' ),
		'fax'          => array( 'فکس', '88867214 / 88867207', 'text' ),
		'email'        => array( 'ایمیل', 'info@dfmrendering.com', 'text' ),
		'address'      => array( 'نشانی', 'تهران، خیابان انقلاب، خیابان بهار جنوبی، خیابان سمیه (به سمت غرب)، بن‌بست خوانساری، پلاک 6 (ساختمان فراز)، واحد 15، طبقه 4', 'textarea' ),
		'postcode'     => array( 'کد پستی', '1571837738', 'text' ),
		'hours'        => array( 'ساعت کار', "شنبه تا چهارشنبه|9:00 تا 18:00\nپنج‌شنبه، جمعه و تعطیلات رسمی|تعطیل", 'lines' ),
		'about'        => array( 'معرفی کوتاه پایین سایت', 'فروش سیستم‌های رندرینگ، تدوین، جلوه‌های ویژه، گرافیک کامپیوتری و گیمینگ حرفه‌ای، با پشتیبانی و گارانتی تعویض بدون قید و شرط. مقالات تخصصی، آموزش‌های تصویری و فروشگاه آنلاین قطعات حرفه‌ای، همه در دسترس شماست.', 'textarea' ),
		'why'          => array( 'چرا مازستا (عنوان|توضیح)', "اولین ارائه‌دهنده‌ی سیستم‌های تخصصی|سابقه‌ای طولانی در ساخت سیستم برای کار حرفه‌ای.\nگارانتی طلایی بی‌قید و شرط|با خیال آسوده از سیستم تخصصی خود استفاده کنید.\nرندرفارم تخصصی|رندرینگ سریع و باکیفیت پروژه‌های بزرگ شما.\nرندرباکس در ایران|راه‌حلی مقرون‌به‌صرفه برای رندرینگ پروژه‌های شما.\nمشاوره‌ی نرم‌افزارهای حرفه‌ای|با متخصصان ما بهترین راهکار را برای نیاز خود پیدا کنید.\nکیس‌های دست‌ساز|کیس‌های منحصربه‌فرد و متناسب با نیاز شما.\nرفع ایراد نرم‌افزارهای گرافیکی|پشتیبانی نرم‌افزارهای تخصصی گرافیک کامپیوتری.", 'lines' ),
		'price_title'  => array( 'عنوان لیست قیمت', 'قیمت سیستم‌ها در سال ۱۴۰۵', 'text' ),
		'prices'       => array( 'قیمت رندرینگ (رده|شروع قیمت|پردازنده|حافظه|گرافیک)', "پایه|269 میلیون تومان|Intel Ultra 5 / AMD R5|16 تا 64 گیگابایت DDR5|RTX سری 5000\nکاربردی|499 میلیون تومان|Intel Ultra 7 / AMD R7|32 تا 128 گیگابایت DDR5|RTX سری 5000\nحرفه‌ای|799 میلیون تومان|Intel Ultra 9 / AMD R9 / TRX|64 تا 2000 گیگابایت DDR5|یک تا چهار کارت RTX نسل 5000", 'lines' ),
		'prices_ai'    => array( 'قیمت هوش مصنوعی (همان ستون‌ها)', "پایه|999 میلیون تومان|Intel Ultra 7 / AMD R7|64 تا 128 گیگابایت DDR5|RTX سری 50 و 40\nکاربردی|3 میلیارد تومان|Intel Ultra 9 / AMD R9|64 تا 256 گیگابایت DDR5|RTX سری 5090\nحرفه‌ای|6 میلیارد تومان|AMD Threadripper|256 تا 2000 گیگابایت DDR5|یک تا چهار کارت RTX نسل 5000", 'lines' ),
		'videos'       => array( 'ویدئوها (عنوان|نشانی|عکس)', "قدرتمندترین سیستم ROG جهان به قیمت 2 میلیارد تومان|https://www.aparat.com/v/jlf6h34|/wp-content/uploads/2026/06/قدرتمندترین-سیستم-ROG-جهان-به-قیمت-2-میلیارد-تومان.jpg\nسفارش کیس مازستا|https://www.aparat.com/v/bki71c7|/wp-content/uploads/2026/06/سفارش-کیس-مازستا-.jpg\nسیستم گیمینگ سفارشی GTA 6 به سلیقه و طرح شما|https://www.aparat.com/v/kmp5z2f|/wp-content/uploads/2026/05/سیستم-گیمینگ-سفارشی-GTA-6-به-سلیقه-و-طرح-شما.jpg\nقابلیت HAGS در گیمینگ چیه؟|https://www.aparat.com/v/ohf4426|/wp-content/uploads/2026/05/قابلیت-HAGS-در-گیمینگ-چیه-؟-و-چه-کاربردی-داره؟.jpg\nCPU throttling یعنی چی؟|https://www.aparat.com/v/rej5157|/wp-content/uploads/2026/05/70485216-5651-l__2999.jpg\nکیس و سیستم سفید، زرد میشه؟|https://www.aparat.com/v/sog06be|/wp-content/uploads/2026/05/70439597-9131-l__6747.jpg\nزنده شدن مجدد RTX 3090|https://www.aparat.com/v/jue77d2|/wp-content/uploads/2026/05/زنده-شدن-مجدد-RTX-3090.jpg", 'lines' ),
		'cart_note'    => array( 'تذکر بالای سبد خرید', 'موجودی کالاها با فروش حضوری تغییر می‌کند. پیش از خرید آنلاین قطعه، با تماس با شرکت از موجود بودن آن مطمئن شوید.', 'text' ),
		'ga'           => array( 'شناسه‌ی گوگل آنالیتیکس (خالی یعنی خاموش)', 'G-M9FB095PE5', 'text' ),
		'gbp'          => array( 'کد تأیید Google Business Profile', 'mmdF__JgmAp8ubN7_muuaQf5xUv7vMIu1NGW8mqJAik', 'text' ),
		'form_pay'     => array( 'شماره‌ی فرم پرداخت آنلاین در Gravity Forms', '4', 'number' ),
		'form_quote'   => array( 'شماره‌ی فرم پیش فاکتور در Gravity Forms', '2', 'number' ),
		'social'       => array( 'شبکه‌های اجتماعی (نام|نشانی)', "اینستاگرام|https://www.instagram.com/dfm.rendering/\nتلگرام|https://t.me/DFMRendering\nواتساپ|https://wa.me/989197588700\nیوتیوب|https://www.youtube.com/channel/UCTNEAnPXK_FBlG9PUWYO7_g\nآپارات|https://www.aparat.com/DFM\nروبیکا|https://rubika.ir/mazzesta\nبله|https://ble.ir/join/DjEi5p9iS5\nچت سایت|https://goftino.com/c/URVG2q\nترب|https://torob.com/shop/22008", 'lines' ),
	);
}

function mz_opt( string $key ): string {
	return trim( (string) get_theme_mod( 'mz_' . $key, mz_defaults()[ $key ][1] ) );
}

/** The rows of a "lines" setting, each padded to $columns. */
function mz_lines( string $key, int $columns = 2 ): array {
	$rows = array();
	foreach ( preg_split( '/\R/u', mz_opt( $key ), -1, PREG_SPLIT_NO_EMPTY ) as $line ) {
		$rows[] = array_slice( array_pad( array_map( 'trim', explode( '|', $line ) ), $columns, '' ), 0, $columns );
	}
	return $rows;
}

/** A page of this site by its path, so links follow the site wherever it is served from. */
function mz_url( string $path ): string {
	return home_url( user_trailingslashit( '/' . trim( $path, '/' ) ) );
}

function mz_tel( string $number ): string {
	$digits = preg_replace( '/\D/', '', $number );
	return 'tel:+98' . ltrim( $digits, '0' );
}

function mz_icon( string $name ): string {
	static $icons = array(
		'search' => '<circle cx="11" cy="11" r="6.5"/><path d="m16 16 4.5 4.5"/>',
		'menu'   => '<path d="M4 7h16M4 12h16M4 17h10"/>',
		'user'   => '<circle cx="12" cy="8" r="4"/><path d="M4 21c1-5 4-7 8-7s7 2 8 7"/>',
		'cart'   => '<path d="M5 8h14l-1 13H6zM9 8V6a3 3 0 0 1 6 0v2"/>',
		'pc'     => '<rect x="5" y="3" width="14" height="18" rx="3"/><path d="M9 8h6M9 12h6"/><circle cx="12" cy="17" r="1"/>',
		'shop'   => '<path d="M4 9l1.5-5h13L20 9M4 9h16M5 9v11h14V9M10 20v-6h4v6"/>',
		'tag'    => '<path d="M3 12V4h8l10 10-8 8z"/><circle cx="8" cy="9" r="1.4"/>',
		'tool'   => '<path d="M14.5 6.5a4.5 4.5 0 0 0-6 6L3 18l3 3 5.5-5.5a4.5 4.5 0 0 0 6-6l-3 3-3-3z"/>',
		'call'   => '<path d="M5 4h4l2 5-2.5 1.5a11 11 0 0 0 5 5L15 13l5 2v4a2 2 0 0 1-2 2A15 15 0 0 1 3 6a2 2 0 0 1 2-2z"/>',
		'pin'    => '<path d="M12 21s7-6.2 7-11.5A7 7 0 0 0 5 9.5C5 14.8 12 21 12 21z"/><circle cx="12" cy="9.5" r="2.5"/>',
		'clock'  => '<circle cx="12" cy="12" r="8.5"/><path d="M12 7v5l3.5 2"/>',
		'mail'   => '<rect x="3" y="5" width="18" height="14" rx="3"/><path d="m4 8 8 6 8-6"/>',
		'filter' => '<path d="M4 6h16M7 12h10M10 18h4"/>',
		'close'  => '<path d="M6 6l12 12M18 6 6 18"/>',
		'chev'   => '<path d="m14 6-6 6 6 6"/>',
		'doc'    => '<path d="M6 3h8l4 4v14H6zM14 3v4h4M9 12h6M9 16h6"/>',
	);
	return '<svg viewBox="0 0 24 24" aria-hidden="true">' . ( $icons[ $name ] ?? '' ) . '</svg>';
}

/** A picture that ships with the theme (the parts are photographs of the app's own 3D model). */
function mz_art( string $name, int $width = 240, int $height = 240, string $alt = '', bool $lazy = true ): string {
	return sprintf( '<img src="%s" alt="%s" width="%d" height="%d"%s decoding="async">', esc_url( MZ_URI . '/assets/img/' . $name . '.webp' ), esc_attr( $alt ), $width, $height, $lazy ? ' loading="lazy"' : '' );
}

function mz_logo(): string {
	$id  = (int) get_theme_mod( 'custom_logo' );
	$src = $id ? wp_get_attachment_url( $id ) : '';
	return sprintf( '<img src="%s" alt="%s" width="70" height="19">', esc_url( $src ? $src : MZ_URI . '/assets/img/logo.svg' ), esc_attr__( 'مازستا', 'mazesta' ) );
}

/** name, path */
function mz_quick_links(): array {
	return array(
		array( 'درخواست پیش فاکتور', 'pre-invoice-application-form' ),
		array( 'پیگیری سفارش', 'order-tracking' ),
		array( 'فرم پرداخت آنلاین', 'online-payment' ),
		array( 'فروش اقساطی', 'instalments' ),
		array( 'مراحل خرید سیستم', 'purchasing-steps-from-mazesta' ),
		array( 'دانلود درایورها', 'downloads' ),
		array( 'گالری تصاویر', 'image-gallery' ),
		array( 'تماس با ما', 'contactus' ),
	);
}

function mz_quick(): void {
	foreach ( mz_quick_links() as $link ) {
		printf( '<a href="%s">%s</a>', esc_url( mz_url( $link[1] ) ), esc_html( $link[0] ) );
	}
}

/** The shop's shelves: name, picture, product category slug. */
function mz_shelves(): array {
	return array(
		array( 'سیستم‌های آماده', 'tower', 'systems' ),
		array( 'پردازنده', 'cpu', 'cpu' ),
		array( 'کارت گرافیک', 'gpu', 'graphic-card' ),
		array( 'مادربرد', 'board', 'motherboard' ),
		array( 'حافظه رم', 'ram', 'ram-memory' ),
		array( 'حافظه SSD', 'drive', 'ssd-drive' ),
		array( 'خنک‌کننده', 'fan', 'cooling-systems' ),
		array( 'منبع تغذیه', 'psu', 'power-supply' ),
		array( 'کیس', 'chassis', 'case' ),
		array( 'مانیتور', 'monitor', 'monitor' ),
		array( 'قلم نوری', 'tablet', 'pen-tablet' ),
		array( 'لوازم جانبی', 'cable', 'accessory' ),
	);
}

function mz_shelf_grid(): void {
	echo '<div class="h-cats">';
	foreach ( mz_shelves() as $shelf ) {
		printf( '<a class="h-cat" href="%s">%s<span>%s</span></a>', esc_url( mz_url( 'product-category/' . $shelf[2] ) ), mz_art( $shelf[1] ), esc_html( $shelf[0] ) ); // phpcs:ignore WordPress.Security.EscapeOutput.OutputNotEscaped -- mz_art escapes.
	}
	echo '</div>';
}

/** A section's title with its ruler, and where it leads. */
function mz_head( string $title, string $url = '', string $more = '', string $between = '' ): void {
	echo '<div class="h-head"><h2>' . esc_html( $title ) . '</h2>' . $between; // phpcs:ignore WordPress.Security.EscapeOutput.OutputNotEscaped -- $between is the caller's own markup.
	if ( $url ) {
		printf( '<a class="h-more" href="%s">%s</a>', esc_url( $url ), esc_html( $more ) );
	}
	echo '</div>';
}

/** A tab bar; each tab shows the [data-pane] of its key. */
function mz_tabs( string $label, array $tabs ): string {
	$html = '<div class="h-seg" role="tablist" aria-label="' . esc_attr( $label ) . '">';
	$on   = true;
	foreach ( $tabs as $key => $name ) {
		$html .= sprintf( '<button type="button" role="tab" aria-selected="%s" data-tab="%s">%s</button>', $on ? 'true' : 'false', esc_attr( $key ), esc_html( $name ) );
		$on    = false;
	}
	return $html . '</div>';
}

/** The systems offered per kind of work and software (data/finder.json: product paths and quote links of the live shop). */
function mz_finder(): array {
	static $data = null;
	return $data ??= (array) wp_json_file_decode( MZ_DIR . '/data/finder.json', array( 'associative' => true ) );
}

/** The newest pictures of the DFM Light Gallery plugin, one per system. */
function mz_gallery_picks( int $count ): array {
	global $wpdb;
	if ( ! class_exists( 'DFM_Light_Gallery' ) && ! shortcode_exists( 'dfm_gallery' ) ) {
		return array();
	}
	$rows  = $wpdb->get_results( "SELECT i.title, i.alt, i.image_url, i.thumb_url FROM {$wpdb->prefix}dfm_lg_images i JOIN {$wpdb->prefix}dfm_lg_galleries g ON g.id = i.gallery_id WHERE g.status = 'publish' AND i.image_url <> '' ORDER BY g.id ASC, i.sort_order ASC, i.id ASC LIMIT 200" ); // phpcs:ignore WordPress.DB.DirectDatabaseQuery -- the plugin offers no reader; the page cache holds the result.
	$picks = array();
	foreach ( (array) $rows as $row ) {
		$name = trim( preg_replace( '/\s*\(?\d+\)?$/u', '', $row->title ) );
		if ( '' === $name || str_starts_with( $name, 'http' ) || isset( $picks[ $name ] ) ) {
			continue;
		}
		$picks[ $name ] = array(
			'name'  => $name,
			'thumb' => $row->thumb_url ? $row->thumb_url : $row->image_url,
			'big'   => $row->image_url,
		);
		if ( count( $picks ) === $count ) {
			break;
		}
	}
	return array_values( $picks );
}

/** Breadcrumbs: Rank Math's (it owns the BreadcrumbList data), else WooCommerce's inside the shop. */
function mz_crumbs(): void {
	if ( function_exists( 'rank_math_the_breadcrumbs' ) && class_exists( '\RankMath\Helper' ) && \RankMath\Helper::is_breadcrumbs_enabled() ) {
		echo '<div class="m-crumbs">';
		rank_math_the_breadcrumbs();
		echo '</div>';
	} elseif ( function_exists( 'woocommerce_breadcrumb' ) ) {
		woocommerce_breadcrumb(
			array(
				'delimiter'   => '<i aria-hidden="true">/</i>',
				'wrap_before' => '<nav class="m-crumbs" aria-label="' . esc_attr__( 'مسیر صفحه', 'mazesta' ) . '">',
				'wrap_after'  => '</nav>',
				'home'        => __( 'مازستا', 'mazesta' ),
			)
		);
	}
}

add_action(
	'customize_register',
	function ( WP_Customize_Manager $customize ): void {
		$customize->add_section( 'mz', array( 'title' => 'مازستا', 'priority' => 20, 'description' => 'در فهرست‌ها هر مورد یک سطر است و ستون‌ها با | جدا می‌شوند.' ) );
		foreach ( mz_defaults() as $key => $item ) {
			$customize->add_setting( 'mz_' . $key, array( 'default' => $item[1], 'sanitize_callback' => 'url' === $item[2] ? 'esc_url_raw' : ( 'text' === $item[2] ? 'sanitize_text_field' : 'sanitize_textarea_field' ) ) );
			$customize->add_control( 'mz_' . $key, array( 'section' => 'mz', 'label' => $item[0], 'type' => 'lines' === $item[2] ? 'textarea' : $item[2] ) );
		}
	}
);
