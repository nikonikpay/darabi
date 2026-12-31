<?php
/**
 * Sign in: by a code to the mobile when Mazesta Connect offers it, or by password. One way at a time.
 *
 * @package mazesta
 * @version 9.9.0
 */

defined( 'ABSPATH' ) || exit;
$mz_sms = has_action( 'mazesta_sms_login' );
$mz_new = 'yes' === get_option( 'woocommerce_enable_myaccount_registration' );
$mz_tab = array_filter( array( 'l-sms' => $mz_sms ? 'با موبایل' : '', 'l-pass' => 'با رمز عبور', 'l-new' => $mz_new ? 'ثبت نام با ایمیل' : '' ) );
$mz_on  = isset( $_POST['register'] ) && $mz_new ? 'l-new' : ( isset( $_POST['login'] ) ? 'l-pass' : array_key_first( $mz_tab ) ); // phpcs:ignore WordPress.Security.NonceVerification -- only which tab to open again.
do_action( 'woocommerce_before_customer_login_form' );
?>
<div class="l-in" id="customer_login">
	<div class="box">
		<h1>ورود به حساب مازستا</h1>
		<?php if ( count( $mz_tab ) > 1 ) : ?>
			<div class="h-seg" role="tablist" aria-label="راه ورود">
				<?php foreach ( $mz_tab as $mz_key => $mz_name ) : ?>
					<button type="button" role="tab" aria-selected="<?php echo $mz_key === $mz_on ? 'true' : 'false'; ?>" data-tab="<?php echo esc_attr( $mz_key ); ?>"><?php echo esc_html( $mz_name ); ?></button>
				<?php endforeach; ?>
			</div>
		<?php endif; ?>
		<?php if ( $mz_sms ) : ?>
			<div data-pane="l-sms"<?php echo 'l-sms' === $mz_on ? '' : ' hidden'; ?>><?php do_action( 'mazesta_sms_login' ); ?></div>
		<?php endif; ?>
		<div data-pane="l-pass"<?php echo 'l-pass' === $mz_on ? '' : ' hidden'; ?>>
			<form class="woocommerce-form woocommerce-form-login login" method="post">
				<?php do_action( 'woocommerce_login_form_start' ); ?>
				<p class="form-row form-row-wide"><label for="username">نام کاربری یا ایمیل</label><input type="text" class="input-text" name="username" id="username" autocomplete="username" value="<?php echo ! empty( $_POST['username'] ) && is_string( $_POST['username'] ) ? esc_attr( wp_unslash( $_POST['username'] ) ) : ''; // phpcs:ignore WordPress.Security ?>" required></p>
				<p class="form-row form-row-wide"><label for="password">رمز عبور</label><input class="input-text" type="password" name="password" id="password" autocomplete="current-password" required></p>
				<?php do_action( 'woocommerce_login_form' ); ?>
				<p class="form-row"><label class="woocommerce-form__label-for-checkbox"><input name="rememberme" type="checkbox" value="forever"> <span>مرا به خاطر بسپار</span></label></p>
				<?php wp_nonce_field( 'woocommerce-login', 'woocommerce-login-nonce' ); ?>
				<button type="submit" class="button woocommerce-form-login__submit" name="login" value="login">ورود</button>
				<p class="lost_password"><a href="<?php echo esc_url( wp_lostpassword_url() ); ?>">رمز را فراموش کرده‌ام</a></p>
				<?php do_action( 'woocommerce_login_form_end' ); ?>
			</form>
		</div>
		<?php if ( $mz_new ) : ?>
			<div data-pane="l-new"<?php echo 'l-new' === $mz_on ? '' : ' hidden'; ?>>
				<form method="post" class="woocommerce-form woocommerce-form-register register" <?php do_action( 'woocommerce_register_form_tag' ); ?>>
					<?php do_action( 'woocommerce_register_form_start' ); ?>
					<?php if ( 'no' === get_option( 'woocommerce_registration_generate_username' ) ) : ?>
						<p class="form-row form-row-wide"><label for="reg_username">نام کاربری</label><input type="text" class="input-text" name="username" id="reg_username" autocomplete="username" required></p>
					<?php endif; ?>
					<p class="form-row form-row-wide"><label for="reg_email">ایمیل</label><input type="email" class="input-text" name="email" id="reg_email" autocomplete="email" value="<?php echo ! empty( $_POST['email'] ) && is_string( $_POST['email'] ) ? esc_attr( wp_unslash( $_POST['email'] ) ) : ''; // phpcs:ignore WordPress.Security ?>" required></p>
					<?php if ( 'no' === get_option( 'woocommerce_registration_generate_password' ) ) : ?>
						<p class="form-row form-row-wide"><label for="reg_password">رمز عبور</label><input type="password" class="input-text" name="password" id="reg_password" autocomplete="new-password" required></p>
					<?php else : ?>
						<p>پیوند ساختن رمز به ایمیل شما فرستاده می‌شود.</p>
					<?php endif; ?>
					<?php do_action( 'woocommerce_register_form' ); ?>
					<?php wp_nonce_field( 'woocommerce-register', 'woocommerce-register-nonce' ); ?>
					<button type="submit" class="button alt" name="register" value="register">ساختن حساب</button>
					<?php do_action( 'woocommerce_register_form_end' ); ?>
				</form>
			</div>
		<?php endif; ?>
	</div>
	<div class="side"><img src="<?php echo esc_url( MZ_URI . '/assets/img/hero-720.webp' ); ?>" alt="" width="1080" height="1198" loading="lazy"><p>سفارش‌ها، فاکتورها، گارانتی و وضعیت تعمیر سیستم شما، همه در یک حساب.</p></div>
</div>
<?php do_action( 'woocommerce_after_customer_login_form' ); ?>
