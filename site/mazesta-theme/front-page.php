<?php
/**
 * The home page: who Mazesta is, then the system finder, the shop, the work, the services, why Mazesta, the magazine.
 *
 * @package mazesta
 */

defined( 'ABSPATH' ) || exit;
$mz_quote  = mz_url( 'pre-invoice-application-form' );
$mz_repair = mz_url( 'dfm-vip/professional-service-maintenance-pc' );
$mz_photo  = mz_opt( 'hero_image' );
$mz_finder = mz_finder();
$mz_usual  = fn( array $tiers ): int => min( 1, count( $tiers ) - 1 );
$mz_shots  = mz_gallery_picks( 8 );
$mz_shot   = MZ_URI . '/assets/img/hero-';
if ( ! $mz_photo ) {
	add_action(
		'wp_head',
		function () use ( $mz_shot ): void {
			printf( '<link rel="preload" as="image" href="%1$s720.webp" imagesrcset="%1$s480.webp 480w, %1$s720.webp 720w, %1$s1080.webp 1080w" imagesizes="(max-width:820px) 100vw, 46vw" fetchpriority="high">' . "\n", esc_url( $mz_shot ) );
		},
		2
	);
}
get_header();
// phpcs:disable WordPress.Security.EscapeOutput.OutputNotEscaped -- mz_art(), mz_icon(), mz_tabs() return the theme's own, already escaped, markup.
?>
<section class="h-hero" id="top"><div class="h-wrap">
	<div class="words">
		<h1><?php echo esc_html( mz_opt( 'hero_title' ) ); ?></h1>
		<p><?php echo esc_html( mz_opt( 'hero_text' ) ); ?></p>
		<div class="h-acts"><a class="h-btn primary" href="#finder">سیستم مناسب کارم را پیدا کن</a><a class="h-btn" href="<?php echo esc_url( mz_tel( mz_opt( 'phone' ) ) ); ?>">مشاوره‌ی رایگان <span class="num"><?php echo esc_html( mz_opt( 'phone' ) ); ?></span></a></div>
		<ul class="facts">
			<li><b class="num"><?php echo esc_html( mz_opt( 'years' ) ); ?></b><span>سال ساخت سیستم تخصصی</span></li>
			<li><b class="num"><?php echo esc_html( number_format( (int) mz_opt( 'sold' ) ) ); ?></b><span>سیستم تحویل‌شده</span></li>
			<li><b>بدون قید و شرط</b><span>گارانتی سیستم</span></li>
		</ul>
	</div>
	<figure class="photo">
		<?php if ( $mz_photo ) : ?>
			<img src="<?php echo esc_url( $mz_photo ); ?>" alt="سیستم ساخته‌ی مازستا" width="1080" height="1198" fetchpriority="high">
		<?php else : ?>
			<img src="<?php echo esc_url( $mz_shot . '720.webp' ); ?>" srcset="<?php echo esc_attr( "{$mz_shot}480.webp 480w, {$mz_shot}720.webp 720w, {$mz_shot}1080.webp 1080w" ); ?>" sizes="(max-width:820px) 100vw, 46vw" alt="سیستم رندرینگ معماری ساخته‌ی مازستا، با لوگوی مازستا روی بدنه‌ی کیس" width="1080" height="1198" fetchpriority="high">
		<?php endif; ?>
		<figcaption>یکی از سیستم‌های تحویل‌شده، عکاسی در کارگاه مازستا</figcaption>
	</figure>
</div></section>

<section class="h-sec" id="finder"><div class="h-finder h-wrap">
	<div class="panel">
		<h2>سیستمتان را برای چه کاری می‌خواهید؟</h2>
		<p class="lead">نرم‌افزارتان را انتخاب کنید، پیکربندی‌های پیشنهادی را ببینید و همان‌جا پیش‌فاکتور بگیرید.</p>
		<div class="h-seg fam" role="tablist" aria-label="نوع کار">
			<?php foreach ( array_merge( $mz_finder, array( array( 'key' => 'game', 'name' => 'گیمینگ' ) ) ) as $mz_i => $mz_fam ) : ?>
				<button type="button" role="tab" aria-selected="<?php echo $mz_i ? 'false' : 'true'; ?>" data-fam="<?php echo esc_attr( $mz_fam['key'] ); ?>"><?php echo esc_html( $mz_fam['name'] ); ?></button>
			<?php endforeach; ?>
		</div>
		<?php foreach ( $mz_finder as $mz_i => $mz_fam ) : ?>
			<div class="h-apps" data-fam="<?php echo esc_attr( $mz_fam['key'] ); ?>"<?php echo $mz_i ? ' hidden' : ''; ?>>
				<?php foreach ( $mz_fam['apps'] as $mz_j => $mz_app ) : ?>
					<button type="button" aria-pressed="<?php echo $mz_i + $mz_j ? 'false' : 'true'; ?>" data-app="<?php echo esc_attr( $mz_app['app'] ); ?>" data-part="<?php echo esc_attr( $mz_app['part'] ); ?>"><?php echo esc_html( $mz_app['name'] ); ?></button>
				<?php endforeach; ?>
			</div>
		<?php endforeach; ?>
		<div class="h-cfgbox">
			<?php
			foreach ( $mz_finder as $mz_i => $mz_fam ) :
				foreach ( $mz_fam['apps'] as $mz_j => $mz_app ) :
					?>
				<div class="h-cfgs" data-app="<?php echo esc_attr( $mz_app['app'] ); ?>"<?php echo $mz_i + $mz_j ? ' hidden' : ''; ?>>
					<?php
					foreach ( $mz_app['tiers'] as $mz_t => $mz_tier ) :
						$mz_on = $mz_t === $mz_usual( $mz_app['tiers'] );
						?>
						<div class="h-cfg<?php echo $mz_on ? ' on' : ''; ?>" data-cpu="<?php echo esc_attr( $mz_tier['cpu'] ); ?>" data-gpu="<?php echo esc_attr( $mz_tier['gpu'] ); ?>" data-ram="<?php echo esc_attr( $mz_tier['ram'] ); ?>" data-quote="<?php echo esc_url( home_url( $mz_tier['quote'] ) ); ?>">
							<button type="button" class="pick" aria-pressed="<?php echo $mz_on ? 'true' : 'false'; ?>"><span class="lvl"><?php echo esc_html( $mz_tier['level'] ); ?></span><b class="num"><?php echo esc_html( $mz_tier['code'] ); ?></b><span class="spec num"><?php foreach ( array_filter( array( $mz_tier['cpu'], $mz_tier['gpu'], $mz_tier['ram'] ) ) as $mz_bit ) { echo '<i>' . esc_html( $mz_bit ) . '</i>'; } ?></span></button>
							<a class="more" href="<?php echo esc_url( home_url( $mz_tier['url'] ) ); ?>">مشخصات</a>
						</div>
					<?php endforeach; ?>
					<a class="h-custom" href="<?php echo esc_url( add_query_arg( array( 'mz_app' => $mz_app['app'], 'mz_system' => 'custom' ), mz_url( 'factor' ) ) ); ?>">سیستم سفارشی برای <?php echo esc_html( $mz_app['name'] ); ?></a>
				</div>
					<?php
				endforeach;
			endforeach;
			?>
			<div class="h-cfgs" data-app="game" hidden><p class="h-gametext">سیستم‌های گیمینگ آماده و سفارشی مازستا، با گارانتی بدون قید و شرط سیستم.</p><a class="h-btn key" href="<?php echo esc_url( mz_url( 'product-category/systems/gaming-systems' ) ); ?>">دیدن سیستم‌های گیمینگ</a><a class="h-custom" href="<?php echo esc_url( $mz_quote ); ?>">سیستم گیمینگ سفارشی</a></div>
		</div>
		<div class="h-acts"><a class="h-btn primary" id="h-quote" href="<?php echo esc_url( $mz_quote ); ?>">درخواست پیش‌فاکتور</a><button class="h-btn" type="button" data-open="prices">لیست قیمت سیستم‌ها</button></div>
	</div>
	<div class="stage">
		<div class="h-model"><?php echo mz_art( 'pc', 640, 720, 'مدل سه‌بعدی یک سیستم مازستا' ); ?></div>
		<span class="h-tag cpu num" hidden></span><span class="h-tag gpu num" hidden></span><span class="h-tag ram num" hidden></span>
		<p class="h-pickline" aria-live="polite">کیس را بکشید تا بچرخد؛ روی هر قطعه بزنید.</p>
	</div>
</div></section>

<?php if ( function_exists( 'mz_product_card' ) ) : ?>
<section class="h-sec" id="shop"><div class="h-wrap">
	<?php
	mz_head( 'فروشگاه', mz_url( 'online-shopping' ), 'همه‌ی محصولات' );
	mz_shelf_grid();
	?>
	<div class="h-shelfbar"><?php echo mz_tabs( 'ویترین', array( 'parts' => 'تازه‌های فروشگاه', 'systems' => 'سیستم‌های آماده' ) ); ?>
		<div class="h-pager"><button type="button" class="h-ico prev" aria-label="قبلی">›</button><button type="button" class="h-ico next" aria-label="بعدی">‹</button></div></div>
	<div class="h-shelf" data-pane="parts" tabindex="0" role="region" aria-label="تازه‌های فروشگاه"><?php array_map( 'mz_product_card', mz_products( 10, '', 'systems' ) ); ?></div>
	<div class="h-shelf" data-pane="systems" tabindex="0" role="region" aria-label="سیستم‌های آماده" hidden><?php array_map( 'mz_product_card', mz_products( 10, 'systems' ) ); ?></div>
</div></section>
<?php endif; ?>

<section class="h-sec" id="work"><div class="h-wrap">
	<?php mz_head( 'ساخته‌ی دست مازستا', mz_url( 'image-gallery' ), 'گالری تصاویر' ); ?>
	<?php if ( $mz_shots ) : ?>
	<div class="h-work">
		<figure class="h-screen"><img id="h-big" src="<?php echo esc_url( $mz_shots[0]['big'] ); ?>" data-thumb="<?php echo esc_url( $mz_shots[0]['thumb'] ); ?>" alt="<?php echo esc_attr( $mz_shots[0]['name'] ); ?>" width="1080" height="1198" loading="lazy" decoding="async"><figcaption><b><?php echo esc_html( $mz_shots[0]['name'] ); ?></b></figcaption></figure>
		<div class="side">
			<p>کیس‌های دست‌ساز، طرح‌های اختصاصی و سیستم‌های تحویل‌شده. هر طرح را انتخاب کنید تا بزرگ ببینید.</p>
			<div class="h-thumbs">
				<?php foreach ( $mz_shots as $mz_i => $mz_pic ) : ?>
					<button type="button" class="h-thumb" aria-pressed="<?php echo $mz_i ? 'false' : 'true'; ?>" data-big="<?php echo esc_url( $mz_pic['big'] ); ?>" data-title="<?php echo esc_attr( $mz_pic['name'] ); ?>"><img src="<?php echo esc_url( $mz_pic['thumb'] ); ?>" alt="<?php echo esc_attr( $mz_pic['name'] ); ?>" loading="lazy" decoding="async"></button>
				<?php endforeach; ?>
			</div>
			<a class="h-btn key" href="<?php echo esc_url( $mz_quote ); ?>">طرح خودتان را سفارش دهید</a>
		</div>
	</div>
	<?php endif; ?>
	<h3 class="h-mini">ویدئوها</h3>
	<div class="h-shelf videos" tabindex="0" role="region" aria-label="ویدئوها">
		<?php foreach ( mz_lines( 'videos', 3 ) as $mz_row ) : ?>
			<a class="h-video" href="<?php echo esc_url( $mz_row[1] ); ?>" target="_blank" rel="noopener"><img src="<?php echo esc_url( str_starts_with( $mz_row[2], '/' ) ? home_url( $mz_row[2] ) : $mz_row[2] ); ?>" alt="" loading="lazy" decoding="async"><b><?php echo esc_html( $mz_row[0] ); ?></b><i aria-hidden="true"></i></a>
		<?php endforeach; ?>
	</div>
</div></section>

<section class="h-sec" id="services"><div class="h-wrap">
	<?php mz_head( 'خدمات مازستا', $mz_repair, 'سرویس و تعمیرات' ); ?>
	<div class="h-svcs">
		<?php
		$mz_services = array(
			array( 'repair', 'laptop board', 'سرویس و عیب‌یابی کامپیوتر و لپ‌تاپ', 'سرویس دوره‌ای، تمیزکاری و خمیر سیلیکون، ارتقای رم و SSD، پیدا کردن علت داغی، خاموشی و صفحه‌ی آبی؛ برای دسکتاپ و لپ‌تاپ، از هر کجا که خریده باشید.', $mz_repair, 'درخواست سرویس' ),
			array( 'test', 'pc', 'نرم‌افزار تست و عیب‌یابی مازستا', 'وضعیت زنده‌ی قطعات، سلامت باتری لپ‌تاپ، تست قطعه‌به‌قطعه، بنچمارک و گزارش تحویل؛ روی کامپیوتر و لپ‌تاپ.', mz_url( 'mazesta-test' ), 'معرفی و دانلود' ),
			array( 'tune', 'gpu', 'اورکلاک و آندرولت', 'تنظیم ولتاژ، دما و صدای سیستم.', $mz_repair, 'مشاوره بگیرید' ),
			array( 'cool', 'fan', 'کاستوم واترکولینگ', 'سیستم خنک‌کننده‌ی آبی سفارشی، همراه با گارانتی.', mz_url( 'product-category/cooling-systems' ), 'دیدن خنک‌کننده‌ها' ),
			array( 'farm', 'tower tower tower', 'رندرباکس و رندرفارم', 'توان پردازشی اضافه برای پروژه‌های بزرگ؛ رندرباکس تا ۳۲ واحد تجمیع می‌شود.', mz_url( 'renderfarm-cluster-rendering-render-farm-solution' ), 'آشنایی با رندرفارم' ),
			array( 'case', 'chassis', 'کیس سفارشی و قابل حمل', 'کیس دست‌ساز با ایده و سلیقه‌ی شما، و کیس قابل حمل رندرینگ.', $mz_quote, 'سفارش کیس' ),
		);
		foreach ( $mz_services as $mz_row ) :
			?>
			<article class="h-svc <?php echo esc_attr( $mz_row[0] ); ?>"><div class="art"><?php foreach ( explode( ' ', $mz_row[1] ) as $mz_pic ) { echo 'pc' === $mz_pic ? mz_art( 'pc', 640, 720 ) : mz_art( $mz_pic ); } ?></div>
				<div class="txt"><h3><?php echo esc_html( $mz_row[2] ); ?></h3><p><?php echo esc_html( $mz_row[3] ); ?></p><a class="h-go" href="<?php echo esc_url( $mz_row[4] ); ?>"><?php echo esc_html( $mz_row[5] ); ?></a></div></article>
		<?php endforeach; ?>
	</div>
</div></section>

<section class="h-sec" id="why"><div class="h-wrap">
	<?php mz_head( 'چرا مازستا؟', mz_url( 'purchasing-steps-from-mazesta' ), 'مراحل خرید' ); ?>
	<ul class="h-why">
		<?php foreach ( mz_lines( 'why' ) as $mz_row ) : ?>
			<li><b><?php echo esc_html( $mz_row[0] ); ?></b><span><?php echo esc_html( $mz_row[1] ); ?></span></li>
		<?php endforeach; ?>
	</ul>
</div></section>

<section class="h-sec" id="mag"><div class="h-wrap">
	<?php
	$mz_mag = array_filter(
		array(
			'news' => get_posts( array( 'numberposts' => 4 ) ),
			'arch' => get_posts( array( 'numberposts' => 4, 'category_name' => 'archeworld' ) ),
		)
	);
	mz_head( 'مجله‌ی مازستا', mz_url( 'news' ), 'همه‌ی مطالب', count( $mz_mag ) > 1 ? mz_tabs( 'دسته‌ی مطالب', array( 'news' => 'تازه‌ها', 'arch' => 'معماری' ) ) : '' );
	foreach ( $mz_mag as $mz_pane => $mz_posts ) :
		?>
		<div class="h-posts" data-pane="<?php echo esc_attr( $mz_pane ); ?>"<?php echo 'news' === $mz_pane ? '' : ' hidden'; ?>><?php array_map( 'mz_post_card', $mz_posts ); ?></div>
	<?php endforeach; ?>
	<?php if ( shortcode_exists( 'mazesta_benchmark' ) ) : ?>
		<div class="h-lab"><div><h3>Performance Lab</h3><p>مقایسه‌ی پردازنده و کارت گرافیک با اعداد دیتابیس بنچمارک مازستا، برای Blender، Revit، Premiere و نرم‌افزارهای دیگر.</p></div><a class="h-btn key" href="<?php echo esc_url( mz_url( '70180-2' ) ); ?>">مقایسه‌ی قطعات</a></div>
	<?php endif; ?>
</div></section>
<?php
get_footer();
