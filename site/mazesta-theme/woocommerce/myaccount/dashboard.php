<?php
/**
 * The customer's own page: orders of the site, and what the workshop's records hold for the number they proved
 * (filter mazesta_account, answered by the Mazesta Connect plugin; without it only the shop's part is shown).
 *
 * @package mazesta
 * @version 4.4.0
 */

defined( 'ABSPATH' ) || exit;

$mz_user = wp_get_current_user();
$mz_acc  = apply_filters( 'mazesta_account', null );
$mz_crm  = $mz_acc['crm'] ?? null;
$mz_name = $mz_crm['name'] ?? '';
$mz_name = $mz_name ? $mz_name : $mz_user->display_name;
$mz_sum  = fn( int $n ): string => '<span class="num">' . esc_html( number_format( $n ) ) . '</span> تومان';
$mz_open = $mz_crm ? array_filter( $mz_crm['jobs'], fn( array $j ): bool => ! in_array( $j['status'], array( 'delivered', 'cancelled' ), true ) ) : array();
$mz_soft = $mz_crm ? array_filter( array_merge( $mz_crm['builds'], $mz_crm['jobs'] ), fn( array $r ): bool => $r['soft_open'] && '' !== $r['number'] ) : array();

/** One line of a record: its name and value, nothing when there is no value. */
$mz_line = function ( string $name, string $value ): void {
	if ( '' !== trim( $value ) ) {
		printf( '<div><dt>%s</dt><dd>%s</dd></div>', esc_html( $name ), nl2br( esc_html( $value ) ) );
	}
};
$mz_shots = function ( array $ids ): void {
	if ( ! $ids ) {
		return;
	}
	echo '<div class="c-shots">';
	foreach ( $ids as $n => $id ) {
		$url = esc_url( home_url( '/?mzc_portal_photo=' . (int) $id ) );
		printf( '<a href="%1$s" target="_blank" rel="noopener"><img src="%1$s" alt="عکس %2$d" loading="lazy" width="120" height="90"></a>', $url, (int) $n + 1 ); // phpcs:ignore WordPress.Security.EscapeOutput.OutputNotEscaped -- escaped above.
	}
	echo '</div>';
};
$mz_report = function ( ?string $url, string $name ): void {
	if ( $url ) {
		printf( '<a class="h-btn" href="%s" target="_blank" rel="noopener">%s</a>', esc_url( $url ), esc_html( $name ) );
	}
};
?>
<div class="c-hello">
	<h2>سلام <?php echo esc_html( $mz_name ); ?></h2>
	<?php if ( ! empty( $mz_acc['mobile'] ) ) : ?>
		<p class="c-pill">موبایل تأییدشده: <span class="num"><?php echo esc_html( $mz_acc['mobile'] ); ?></span></p>
	<?php endif; ?>
</div>

<div class="c-cards">
	<a class="c-card" href="<?php echo esc_url( wc_get_account_endpoint_url( 'orders' ) ); ?>"><?php echo mz_icon( 'cart' ); // phpcs:ignore WordPress.Security.EscapeOutput.OutputNotEscaped -- own drawing. ?><b>سفارش‌های سایت</b><span><span class="num"><?php echo (int) wc_get_customer_order_count( $mz_user->ID ); ?></span> سفارش</span></a>
	<?php if ( $mz_crm ) : ?>
		<div class="c-card"><?php echo mz_icon( 'tool' ); // phpcs:ignore WordPress.Security.EscapeOutput.OutputNotEscaped -- own drawing. ?><b>سرویس در جریان</b><span><?php echo $mz_open ? '<span class="num">' . count( $mz_open ) . '</span> دستگاه نزد ماست' : 'دستگاهی نزد ما نیست'; ?></span></div>
		<div class="c-card"><?php echo mz_icon( 'tag' ); // phpcs:ignore WordPress.Security.EscapeOutput.OutputNotEscaped -- own drawing. ?><b>مانده حساب</b><span><?php echo 0 === $mz_crm['balance'] ? 'تسویه است' : ( $mz_sum( abs( $mz_crm['balance'] ) ) . ( $mz_crm['balance'] > 0 ? ' بدهکار' : ' بستانکار' ) ); // phpcs:ignore WordPress.Security.EscapeOutput.OutputNotEscaped -- built of escaped parts. ?></span></div>
	<?php else : ?>
		<a class="c-card" href="<?php echo esc_url( wc_get_account_endpoint_url( 'edit-address' ) ); ?>"><?php echo mz_icon( 'pin' ); // phpcs:ignore WordPress.Security.EscapeOutput.OutputNotEscaped -- own drawing. ?><b>نشانی‌ها</b><span>نشانی تحویل و فاکتور</span></a>
		<a class="c-card" href="<?php echo esc_url( wc_get_account_endpoint_url( 'edit-account' ) ); ?>"><?php echo mz_icon( 'user' ); // phpcs:ignore WordPress.Security.EscapeOutput.OutputNotEscaped -- own drawing. ?><b>مشخصات حساب</b><span>نام، ایمیل و رمز</span></a>
	<?php endif; ?>
</div>

<?php if ( ! empty( $mz_acc['on'] ) && empty( $mz_acc['mobile'] ) ) : ?>
	<section class="c-part">
		<h2>موبایلتان را تأیید کنید</h2>
		<div class="c-box c-proof"><p>با تأیید شماره، سیستم‌هایی که خریده‌اید، گارانتی قطعه‌ها، وضعیت سرویس و فاکتورهایتان همین‌جا می‌آید و دفعه بعد بدون رمز وارد می‌شوید.</p><?php do_action( 'mazesta_sms_login' ); ?></div>
	</section>
<?php elseif ( $mz_acc && ! $mz_crm && ! empty( $mz_acc['mobile'] ) ) : ?>
	<p class="m-note">برای این شماره سابقه‌ای در مازستا ثبت نیست. اگر با شماره دیگری خرید کرده‌اید، تماس بگیرید تا شماره‌تان را اصلاح کنیم.</p>
<?php endif; ?>

<?php
if ( $mz_crm ) :
	$mz_tabs = array_filter(
		array(
			'c-pc'   => $mz_crm['builds'] ? 'سیستم‌های من' : '',
			'c-job'  => $mz_crm['jobs'] ? 'سرویس و تعمیر' : '',
			'c-pay'  => $mz_crm['invoices'] || $mz_crm['payments'] ? 'فاکتور و پرداخت' : '',
			'c-soft' => $mz_soft ? 'نرم‌افزار درخواستی' : '',
		)
	);
	$mz_on   = $mz_open ? 'c-job' : (string) array_key_first( $mz_tabs );
	$mz_pane = fn( string $key ): string => 'data-pane="' . $key . '"' . ( $key === $mz_on ? '' : ' hidden' );
	?>
	<section class="c-part">
		<?php if ( count( $mz_tabs ) > 1 ) : ?>
			<div class="h-seg" role="tablist" aria-label="سوابق شما">
				<?php foreach ( $mz_tabs as $mz_key => $mz_label ) : ?>
					<button type="button" role="tab" aria-selected="<?php echo $mz_key === $mz_on ? 'true' : 'false'; ?>" data-tab="<?php echo esc_attr( $mz_key ); ?>"><?php echo esc_html( $mz_label ); ?></button>
				<?php endforeach; ?>
			</div>
		<?php endif; ?>

		<div <?php echo $mz_pane( 'c-pc' ); // phpcs:ignore WordPress.Security.EscapeOutput.OutputNotEscaped -- fixed words. ?>>
			<?php foreach ( $mz_crm['builds'] as $mz_b ) : ?>
				<article class="c-box">
					<header><h3><?php echo esc_html( $mz_b['title'] ? $mz_b['title'] : 'سیستم' ); ?></h3><span class="c-pill"><?php echo esc_html( $mz_b['status'] ); ?></span></header>
					<dl><?php $mz_line( 'فاکتور', (string) $mz_b['invoice'] ); $mz_line( 'تاریخ خرید', $mz_b['date'] ); // phpcs:ignore Generic.Formatting.DisallowMultipleStatements ?></dl>
					<?php if ( $mz_b['parts'] ) : ?>
						<div class="c-scroll"><table>
							<thead><tr><th>قطعه</th><th>مدل</th><th>سریال</th><th>گارانتی</th></tr></thead>
							<tbody>
							<?php foreach ( $mz_b['parts'] as $mz_p ) : ?>
								<tr><td><?php echo esc_html( $mz_p['category'] ); ?></td><td><?php echo esc_html( $mz_p['model'] ); ?></td><td class="num"><?php echo esc_html( $mz_p['serial'] ? $mz_p['serial'] : '—' ); ?></td>
								<td><?php
								if ( $mz_p['until'] ) {
									echo $mz_p['left'] < 0 ? '<span class="c-off">تمام شده، ' . esc_html( $mz_p['until'] ) . '</span>' : '<span class="c-good">تا ' . esc_html( $mz_p['until'] ) . '</span>';
								} else {
									echo esc_html( $mz_p['months'] ? $mz_p['months'] . ' ماه' : ( $mz_p['warranty'] ? 'دارد' : '—' ) );
								}
								?></td></tr>
							<?php endforeach; ?>
							</tbody>
						</table></div>
					<?php endif; ?>
					<?php $mz_report( $mz_b['report'], 'گزارش تست سیستم' ); ?>
					<?php $mz_shots( $mz_b['photos'] ); ?>
				</article>
			<?php endforeach; ?>
		</div>

		<div <?php echo $mz_pane( 'c-job' ); // phpcs:ignore WordPress.Security.EscapeOutput.OutputNotEscaped -- fixed words. ?>>
			<?php
			foreach ( $mz_crm['jobs'] as $mz_j ) :
				$mz_steps = array_diff_key( $mz_crm['statuses'], array( 'cancelled' => 1 ) );
				$mz_at    = array_search( $mz_j['status'], array_keys( $mz_steps ), true );
				?>
				<article class="c-box">
					<header><h3><?php echo esc_html( $mz_j['device'] ? $mz_j['device'] : 'سرویس' ); ?></h3><span class="c-pill"><?php echo esc_html( $mz_j['statusText'] ); ?></span></header>
					<?php if ( false !== $mz_at && 'delivered' !== $mz_j['status'] ) : ?>
						<ol class="c-steps">
							<?php foreach ( array_values( $mz_steps ) as $mz_i => $mz_s ) : ?>
								<li class="<?php echo $mz_i < $mz_at ? 'done' : ( $mz_i === $mz_at ? 'now' : '' ); ?>"<?php echo $mz_i === $mz_at ? ' aria-current="step"' : ''; ?>><?php echo esc_html( $mz_s ); ?></li>
							<?php endforeach; ?>
						</ol>
					<?php endif; ?>
					<dl>
						<?php
						$mz_line( 'شماره سرویس', (string) $mz_j['service'] );
						$mz_line( 'پذیرش', $mz_j['received'] );
						$mz_line( 'موعد تحویل', $mz_j['closed'] ? '' : $mz_j['due'] );
						$mz_line( 'تحویل', $mz_j['closed'] );
						$mz_line( 'درخواست شما', (string) $mz_j['complaint'] );
						$mz_line( 'نتیجه عیب‌یابی', $mz_j['diagnosis'] );
						$mz_line( 'کارهای انجام‌شده', (string) $mz_j['work'] );
						?>
					</dl>
					<?php if ( $mz_j['total'] || $mz_j['parts'] ) : ?>
						<div class="c-scroll"><table>
							<thead><tr><th>قطعه یا کار</th><th>تعداد</th><th>جمع (تومان)</th></tr></thead>
							<tbody>
							<?php foreach ( $mz_j['parts'] as $mz_p ) : ?>
								<tr><td><?php echo esc_html( $mz_p['name'] . ( $mz_p['months'] ? ' - گارانتی ' . $mz_p['months'] . ' ماه' : '' ) ); ?></td><td class="num"><?php echo (int) $mz_p['qty']; ?></td><td class="num"><?php echo esc_html( number_format( $mz_p['qty'] * $mz_p['price'] ) ); ?></td></tr>
							<?php endforeach; ?>
							<?php foreach ( array( 'هزینه خدمات' => $mz_j['labor'], 'تخفیف' => $mz_j['discount'], 'جمع کل' => $mz_j['total'], 'پرداخت‌شده' => $mz_j['paid'], 'مانده' => max( 0, $mz_j['total'] - $mz_j['paid'] ) ) as $mz_k => $mz_v ) : ?>
								<?php if ( $mz_v ) : ?>
									<tr class="sum"><td colspan="2"><?php echo esc_html( $mz_k ); ?></td><td class="num"><?php echo esc_html( number_format( $mz_v ) ); ?></td></tr>
								<?php endif; ?>
							<?php endforeach; ?>
							</tbody>
						</table></div>
					<?php endif; ?>
					<?php if ( $mz_j['compare'] ) : ?>
						<h4>مقایسه قبل و بعد از سرویس</h4>
						<div class="c-scroll"><table>
							<thead><tr><th>مورد</th><th>قبل</th><th>بعد</th><th>تغییر</th></tr></thead>
							<tbody>
							<?php foreach ( $mz_j['compare'] as $mz_r ) : ?>
								<tr><td><?php echo esc_html( $mz_r['name'] ); ?></td><td class="num"><?php echo esc_html( $mz_r['before'] ); ?></td><td class="num"><?php echo esc_html( $mz_r['after'] ); ?></td><td class="<?php echo 1 === $mz_r['good'] ? 'c-good' : ( -1 === $mz_r['good'] ? 'c-off' : '' ); ?>"><?php echo esc_html( $mz_r['change'] ); ?></td></tr>
							<?php endforeach; ?>
							</tbody>
						</table></div>
					<?php endif; ?>
					<?php $mz_report( $mz_j['report_pre'], 'گزارش قبل از سرویس' ); ?>
					<?php $mz_report( $mz_j['report'], $mz_j['report_pre'] ? 'گزارش بعد از سرویس' : 'گزارش تست' ); ?>
					<?php $mz_shots( $mz_j['photos'] ); ?>
				</article>
			<?php endforeach; ?>
		</div>

		<div <?php echo $mz_pane( 'c-pay' ); // phpcs:ignore WordPress.Security.EscapeOutput.OutputNotEscaped -- fixed words. ?>>
			<?php foreach ( $mz_crm['invoices'] as $mz_v ) : ?>
				<details class="c-box">
					<summary><b><?php echo esc_html( $mz_v['kindText'] ); ?> <span class="num"><?php echo (int) $mz_v['no']; ?></span></b><span class="num"><?php echo esc_html( $mz_v['date'] ); ?></span><span><?php echo $mz_sum( $mz_v['total'] ); // phpcs:ignore WordPress.Security.EscapeOutput.OutputNotEscaped -- escaped inside. ?></span></summary>
					<div class="c-scroll"><table>
						<thead><tr><th>کالا</th><th>تعداد</th><th>قیمت واحد</th></tr></thead>
						<tbody>
						<?php foreach ( $mz_v['items'] as $mz_p ) : ?>
							<tr><td><?php echo esc_html( $mz_p['name'] ); ?></td><td class="num"><?php echo (int) $mz_p['qty']; ?></td><td class="num"><?php echo esc_html( number_format( $mz_p['price'] ) ); ?></td></tr>
						<?php endforeach; ?>
						<?php foreach ( array( 'تخفیف' => $mz_v['discount'], 'مالیات' => $mz_v['tax'], 'پرداخت‌شده' => $mz_v['paid'] ) as $mz_k => $mz_n ) : ?>
							<?php if ( $mz_n ) : ?>
								<tr class="sum"><td colspan="2"><?php echo esc_html( $mz_k ); ?></td><td class="num"><?php echo esc_html( number_format( $mz_n ) ); ?></td></tr>
							<?php endif; ?>
						<?php endforeach; ?>
						</tbody>
					</table></div>
				</details>
			<?php endforeach; ?>
			<?php if ( $mz_crm['payments'] ) : ?>
				<div class="c-box"><h3>پرداخت‌ها</h3><div class="c-scroll"><table>
					<thead><tr><th>تاریخ</th><th>بابت</th><th>روش</th><th>مبلغ (تومان)</th></tr></thead>
					<tbody>
					<?php foreach ( $mz_crm['payments'] as $mz_p ) : ?>
						<tr><td class="num"><?php echo esc_html( $mz_p['date'] ); ?></td><td><?php echo esc_html( ! empty( $mz_p['service'] ) ? 'سرویس ' . $mz_p['service'] : ( $mz_p['invoice'] ? 'فاکتور ' . $mz_p['invoice'] : '—' ) ); ?></td><td><?php echo esc_html( $mz_p['method'] . ( $mz_p['cheque'] ? ' ' . $mz_p['cheque']['no'] . ' - ' . $mz_p['cheque']['status'] : '' ) ); ?></td><td class="num"><?php echo esc_html( number_format( $mz_p['amount'] ) ); ?><?php echo $mz_p['in'] ? '' : ' (برگشت به شما)'; ?></td></tr>
					<?php endforeach; ?>
					</tbody>
				</table></div></div>
			<?php endif; ?>
		</div>

		<div <?php echo $mz_pane( 'c-soft' ); // phpcs:ignore WordPress.Security.EscapeOutput.OutputNotEscaped -- fixed words. ?>>
			<?php foreach ( $mz_soft as $mz_r ) : ?>
				<form class="c-box" method="post">
					<h3><?php echo esc_html( ( 'build' === $mz_r['kind'] ? 'سیستم ' : 'سرویس ' ) . $mz_r['number'] ); ?></h3>
					<p class="form-row"><label>نرم‌افزارهایی که نصب شود، هر کدام در یک خط<textarea name="items" rows="5" dir="auto"><?php echo esc_textarea( implode( "\n", array_column( $mz_r['software']['items'], 'name' ) ) ); ?></textarea></label></p>
					<p class="form-row"><label>توضیح (نسخه، زبان، تنظیمات)<textarea name="note" rows="2"><?php echo esc_textarea( (string) $mz_r['software']['note'] ); ?></textarea></label></p>
					<input type="hidden" name="kind" value="<?php echo esc_attr( $mz_r['kind'] ); ?>"><input type="hidden" name="number" value="<?php echo esc_attr( $mz_r['number'] ); ?>">
					<?php wp_nonce_field( 'mzc_soft', 'mzc_soft_nonce', false ); ?>
					<button class="button alt" name="mzc_soft" value="1">ذخیره</button>
				</form>
			<?php endforeach; ?>
		</div>
	</section>
<?php endif; ?>
<?php
do_action( 'woocommerce_account_dashboard' );
