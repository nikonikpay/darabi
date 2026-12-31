<?php
/**
 * A page around one Gravity Form: the online payment (ZarinPal's add-on works inside the form) and the quote request.
 * The form itself, its fields, its messages and its entries stay in Gravity Forms.
 *
 * @package mazesta
 */

defined( 'ABSPATH' ) || exit;
$mz_pay  = is_page( 'online-payment' );
$mz_form = (int) mz_opt( $mz_pay ? 'form_pay' : 'form_quote' );
$mz_live = $mz_form && function_exists( 'gravity_form' );
// A form carries tokens and a customer's words: never from the cache.
defined( 'DONOTCACHEPAGE' ) || define( 'DONOTCACHEPAGE', true );
do_action( 'litespeed_control_set_nocache', 'mazesta form' );
nocache_headers();
if ( $mz_live ) {
	add_action( 'wp_enqueue_scripts', fn() => gravity_form_enqueue_scripts( $mz_form, false ) );
}
$mz_steps = $mz_pay
	? array( 'مشخصات و مبلغ را وارد کنید؛ مبلغ به تومان است.', 'به درگاه بانک می‌روید و با هر کارت عضو شتاب پرداخت می‌کنید.', 'کد پیگیری را نگه دارید؛ واریز شما به نام همین فرم ثبت می‌شود.' )
	: array( 'نوع کار، نرم‌افزار و بودجه را بنویسید.', 'کارشناس ما پیکربندی مناسب را آماده می‌کند و با شما تماس می‌گیرد.', 'پیش فاکتور را می‌گیرید؛ بدون هیچ تعهدی برای خرید.' );
get_header();
?>
<div class="h-wrap m-page">
	<?php mz_crumbs(); ?>
	<header class="m-title"><h1><?php echo esc_html( $mz_pay ? 'پرداخت آنلاین' : 'درخواست پیش فاکتور' ); ?></h1>
		<p><?php echo esc_html( $mz_pay ? 'واریز وجه برای خرید سیستم، قطعه یا خدمات، با کارت‌های عضو شتاب.' : 'مشاوره رایگان است و قیمت روز را همراه پیکربندی پیشنهادی می‌گیرید.' ); ?></p></header>
	<div class="a-body">
		<div class="m-card">
			<?php
			if ( $mz_live ) {
				gravity_form( $mz_form, false, false, false, null, false );
			} else {
				printf( '<p>فرم در این لحظه در دسترس نیست. با شماره‌ی <a class="num" href="%s">%s</a> تماس بگیرید.</p>', esc_url( mz_tel( mz_opt( 'phone' ) ) ), esc_html( mz_opt( 'phone' ) ) );
			}
			?>
		</div>
		<aside class="a-side">
			<h2>چطور پیش می‌رود</h2>
			<ol class="m-steps"><?php foreach ( $mz_steps as $mz_step ) : ?><li><?php echo esc_html( $mz_step ); ?></li><?php endforeach; ?></ol>
			<a class="h-btn" href="<?php echo esc_url( mz_tel( mz_opt( 'phone' ) ) ); ?>"><span>سؤال دارید؟</span> <span class="num"><?php echo esc_html( mz_opt( 'phone' ) ); ?></span></a>
		</aside>
	</div>
</div>
<?php
get_footer();
