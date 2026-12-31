<?php
/**
 * How buying a system goes, step by step, and the delivery and return terms.
 *
 * @package mazesta
 */

defined( 'ABSPATH' ) || exit;
get_header();
$mz_wa    = 'https://wa.me/98' . ltrim( preg_replace( '/\D/', '', mz_opt( 'sales' ) ), '0' );
$mz_steps = array(
	array( 'مشاوره رایگان و دریافت پیش فاکتور', 'پیش فاکتور را از همین سایت، یا از طریق واتس اپ و تلگرام بگیرید.', array( array( 'فرم پیش فاکتور', mz_url( 'pre-invoice-application-form' ) ), array( 'واتس اپ', $mz_wa ), array( 'تلگرام', 'https://t.me/DFMRendering' ) ) ),
	array( 'بررسی و تایید نهایی پیش فاکتور', 'تمامی قطعات فاکتور با توجه به درخواست شما قابل تغییر هستند.', array() ),
	array( 'واریز 50% از مبلغ فاکتور و ثبت فاکتور نهایی', 'مبلغ را به حساب‌های اعلام شده واریز کنید یا تا سقف 100 میلیون روزانه از درگاه پرداخت سایت بپردازید. خرید اقساطی از 3 تا 24 ماه هم ممکن است.', array( array( 'پرداخت آنلاین', mz_url( 'online-payment' ) ), array( 'شرایط خرید اقساط', mz_url( 'instalments' ) ) ) ),
	array( 'تست، اسمبل و گارانتی سیستم', 'تست اولیه و چک قطعات، اسمبل سیستم، تست کامل و اورکلاک، نصب نرم افزارهای درخواستی شما و تست نهایی با همان نرم افزارها. زمان انتظار به زمان خرید و نوع سیستم بستگی دارد.', array() ),
	array( 'تسویه حساب و ارسال به سراسر ایران', 'سیستم با گارانتی یک ساله ارسال می‌شود. تمام جعبه‌ها، کارت‌های گارانتی و قطعات استفاده نشده هم به شما تحویل داده خواهد شد.', array() ),
);
?>
<div class="h-wrap m-page">
	<?php mz_crumbs(); ?>
	<header class="m-title"><h1>مراحل خرید سیستم های تخصصی مازستا</h1><p>از مشاوره تا تحویل، در پنج مرحله.</p></header>
	<ol class="m-buy">
		<?php foreach ( $mz_steps as $mz_i => $mz_step ) : ?>
			<li>
				<img src="<?php echo esc_url( content_url( 'uploads/2020/11/Purchasing-steps-0' . ( $mz_i + 1 ) . '.png' ) ); ?>" width="1250" height="724" alt=""<?php echo $mz_i ? ' loading="lazy"' : ''; ?>>
				<div>
					<h2><?php echo esc_html( $mz_step[0] ); ?></h2>
					<p><?php echo esc_html( $mz_step[1] ); ?></p>
					<?php if ( $mz_step[2] ) : ?>
						<div class="h-acts"><?php foreach ( $mz_step[2] as $mz_j => $mz_link ) { printf( '<a class="h-btn%s" href="%s">%s</a>', $mz_j ? '' : ' key', esc_url( $mz_link[1] ), esc_html( $mz_link[0] ) ); } ?></div>
					<?php endif; ?>
				</div>
			</li>
		<?php endforeach; ?>
	</ol>
	<div class="m-two h-sec">
		<section class="m-card m-prose">
			<h2>شرایط ارسال، تحویل حضوری و مرجوعی مازستا</h2>
			<p>ارسال با پست و تیپاکس رایگان است. زمان تحویل از ثبت سفارش محاسبه می‌شود. تحویل با پست در سراسر ایران ۲ روز و با تیپاکس ۳ روز زمان می‌برد. سفارش‌های تحویل حضوری ظرف ۱ روز از ثبت سفارش برای دریافت از فروشگاه آماده می‌شوند.</p>
			<p>درخواست مرجوعی تا ۴۸ ساعت پس از تحویل کالا پذیرفته می‌شود، به شرطی که کالا باز نشده باشد و پلمپ آن سالم بماند. پیش از ارسال یا تحویل حضوری کالای مرجوعی، خریدار باید با فروشگاه هماهنگ کند و تأیید آن را بگیرد. پس از تأیید، کالا را می‌توان با پست، تیپاکس یا حضوری به فروشگاه برگرداند. هزینهٔ ارسال برگشتی با خریدار است.</p>
		</section>
		<section class="m-card">
			<h2>درباره مازستا بدانید</h2>
			<p>قبل از مشاوره و خرید بهتر است بیشتر با مازستا آشنا شوید تا با خیال آسوده خرید کنید.</p>
			<div class="h-acts"><a class="h-btn" href="<?php echo esc_url( home_url( '/%da%86%d8%b1%d8%a7-%d8%a7%d9%86%d8%aa%d8%ae%d8%a7%d8%a8-%d8%ae%d8%af%d9%85%d8%a7%d8%aa-%d9%85%d8%a7%d8%b2%d8%b3%d8%aa%d8%a7-%d8%af%d8%b1-%d8%ae%d8%b1%db%8c%d8%af-%d8%b3%db%8c%d8%b3%d8%aa%d9%85/' ) ); ?>">چرا سیستم و خدمات مازستا</a><a class="h-btn" href="<?php echo esc_url( mz_url( 'image-gallery' ) ); ?>">گالری تصاویر</a><a class="h-btn" href="<?php echo esc_url( mz_url( 'gallery-video-systems-mazesta' ) ); ?>">گالری فیلم‌ها</a></div>
		</section>
	</div>
</div>
<?php
get_footer();
