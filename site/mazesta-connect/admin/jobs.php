<?php
if (!defined('ABSPATH')) { exit; }
/** Service jobs: what the customer asked for, what was done, the parts added with their prices, the photos and the app's report. */
if (!MZC_Admin::need_crm()) { return; }

$view = isset($_GET['view']) ? (int) $_GET['view'] : 0;
$edit = isset($_GET['edit']) ? (int) $_GET['edit'] : 0;
$add = !empty($_GET['add']);
$pillOf = function ($s) { return MZC_Admin::pill(isset(MZC_Crm::$statuses[$s]) ? MZC_Crm::$statuses[$s] : $s, $s === 'delivered' ? 'ok' : ($s === 'cancelled' ? 'bad' : ($s === 'ready' ? 'info' : 'warn'))); };

if ($add || $edit) {
    $j = $edit ? MZC_Crm::job($edit) : null;
    if ($edit && !$j) { echo '<div class="mzc-notice err">سرویس پیدا نشد.</div>'; return; }
    $cid = $j ? (int) $j['customer_id'] : (isset($_GET['customer']) ? (int) $_GET['customer'] : 0);
    $customer = $cid ? MZC_Crm::customer($cid) : null;
    $v = function ($k) use ($j) { return $j && isset($j[$k]) ? esc_attr((string) $j[$k]) : ''; };
    echo '<div class="mzc-title"><div><a href="' . esc_url(MZC_Admin::url('mzc-jobs')) . '">‹ سرویس‌ها</a><h2>' . ($j ? 'ویرایش سرویس <span class="num">' . esc_html((string) $j['service_no']) . '</span>' : 'پذیرش سرویس تازه') . '</h2>' . ($j ? '' : '<small class="muted">شمارهٔ سرویس بعد از ثبت خودکار داده می‌شود.</small>') . '</div></div>' . MZC_Rev::admin_open('job', $j ? (int) $j['id'] : 0);
    echo '<div class="mzc-panel"><div class="body">' . MZC_Admin::form_open('job_save', 'class="mzc-form" enctype="multipart/form-data"') . ($j ? '<input type="hidden" name="id" value="' . (int) $j['id'] . '">' : '') . '<div class="mzc-fields">'
        . MZC_Admin::customer_picker($customer)
        . MZC_Admin::device_select($j ? $j['device_type'] : 'system', (bool) $j)
        // a customer's computer case is known by its service number; a laptop (or a part) needs its model and serial number
        . '<label data-mzc-dev>دستگاه (مدل)<input type="text" name="device" value="' . $v('device') . '" maxlength="190" placeholder="مثلاً لپ‌تاپ ASUS TUF F15"></label>'
        . '<label data-mzc-dev>شمارهٔ سریال دستگاه<input type="text" name="device_serial" value="' . $v('device_serial') . '" dir="ltr" maxlength="120"></label>'
        . '<label>تاریخ پذیرش<input type="date" name="received_at" value="' . ($j ? $v('received_at') : esc_attr(gmdate('Y-m-d'))) . '"></label>'
        . '<label>وضعیت<select name="status">';
    foreach (MZC_Crm::$statuses as $k => $l) { echo '<option value="' . esc_attr($k) . '"' . selected($j ? $j['status'] : 'received', $k, false) . '>' . esc_html($l) . '</option>'; }
    echo '</select></label><label>تاریخ تحویل<input type="date" name="closed_at" value="' . $v('closed_at') . '"><small>با وضعیت «تحویل شد» خودکار پر می‌شود.</small></label>'
        . '<label>موعد تحویل<input type="date" name="due_at" value="' . $v('due_at') . '"></label>'
        . '<label class="chk"><input type="checkbox" name="is_mazesta" value="1"' . checked($j ? (int) $j['is_mazesta'] : 0, 1, false) . '> سیستم مازستا است</label>'
        . '<label class="chk"><input type="checkbox" name="has_warranty" value="1"' . checked($j ? (int) $j['has_warranty'] : 0, 1, false) . '> گارانتی دارد</label>'
        . '<label class="wide">درخواست و مشکل مشتری<textarea name="complaint" rows="3">' . esc_textarea($j ? (string) $j['complaint'] : '') . '</textarea></label>'
        . '<label class="wide">نتیجهٔ عیب‌یابی (ایرادهایی که پیدا شد)<textarea name="diagnosis" rows="3" placeholder="مثلاً: خمیر سیلیکون خشک شده، فن پر از گردوخاک، کلید E کیبورد قطع است">' . esc_textarea($j && isset($j['diagnosis']) ? (string) $j['diagnosis'] : '') . '</textarea></label>'
        . '<label class="wide">کارهای انجام‌شده<textarea name="work_done" rows="3">' . esc_textarea($j ? (string) $j['work_done'] : '') . '</textarea></label>'
        . MZC_Admin::report_select($j && isset($j['report_pre']) ? $j['report_pre'] : '', $j ? (string) $j['service_no'] : '', 'Before')
        . MZC_Admin::report_select($j ? $j['report_id'] : '', $j ? (string) $j['service_no'] : '', 'After')
        . '<label class="wide">یادداشت داخلی<textarea name="notes" rows="2">' . esc_textarea($j ? (string) $j['notes'] : '') . '</textarea></label>' . MZC_Admin::media_field($j ? $j['media'] : '') . '</div>';
    echo '<div class="mzc-field"><span>قطعات اضافه‌شده (از انبار انتخاب کنید؛ تعداد، قیمت فروش و خرید)</span><div class="mzc-rows" id="mzc-parts" data-next="' . ($j ? count($j['parts']) : 0) . '">';
    $row = function ($n, $p) {
        return '<div class="mzc-row" data-mzc-part><input type="hidden" name="parts[' . $n . '][product_id]" value="' . esc_attr($p['product_id']) . '" data-f="pid"><input type="text" name="parts[' . $n . '][name]" value="' . esc_attr($p['name']) . '" placeholder="نام قطعه (از انبار)" maxlength="190" data-mzc-pq autocomplete="off" data-f="name"><input type="number" name="parts[' . $n . '][qty]" value="' . esc_attr($p['qty']) . '" placeholder="تعداد" min="1">'
            . '<input type="text" name="parts[' . $n . '][unit_price]" value="' . esc_attr($p['unit_price']) . '" placeholder="قیمت فروش واحد (تومان)" dir="ltr" inputmode="numeric" data-f="sell"><input type="text" name="parts[' . $n . '][buy_price]" value="' . esc_attr($p['buy_price']) . '" placeholder="قیمت خرید" dir="ltr" inputmode="numeric" data-f="buy"><input type="text" name="parts[' . $n . '][serial]" value="' . esc_attr($p['serial']) . '" placeholder="سریال" dir="ltr" maxlength="120">'
            . '<input type="number" name="parts[' . $n . '][warranty_months]" value="' . esc_attr($p['warranty_months']) . '" placeholder="گارانتی (ماه)" min="0" max="120" data-f="w"><button type="button" class="mzc-btn sm danger x" data-mzc-remove>حذف</button></div>';
    };
    if ($j) { foreach ($j['parts'] as $n => $p) { echo $row($n, $p); } }
    echo '</div><template id="mzc-parts-tpl">' . str_replace('[0]', '[__N__]', $row(0, array('product_id' => '', 'name' => '', 'qty' => 1, 'unit_price' => '', 'buy_price' => '', 'serial' => '', 'warranty_months' => ''))) . '</template>';
    echo '<p><button type="button" class="mzc-btn" data-mzc-add="mzc-parts">+ قطعهٔ تازه</button></p></div>' . MZC_Admin::product_list();
    $rrow = function ($n, $p) {
        return '<div class="mzc-row"><input type="text" name="recv[' . $n . '][name]" value="' . esc_attr($p['name']) . '" placeholder="نام قطعه" maxlength="190"><input type="text" name="recv[' . $n . '][serial]" value="' . esc_attr($p['serial']) . '" placeholder="سریال" dir="ltr" maxlength="120">'
            . '<input type="text" name="recv[' . $n . '][note]" value="' . esc_attr($p['note']) . '" placeholder="توضیح / مشکل ظاهری" maxlength="255"><label class="chk"><input type="checkbox" name="recv[' . $n . '][has_box]" value="1"' . checked((int) $p['has_box'], 1, false) . '> جعبه</label>'
            . '<label class="chk"><input type="checkbox" name="recv[' . $n . '][has_warranty]" value="1"' . checked((int) $p['has_warranty'], 1, false) . '> گارانتی</label><button type="button" class="mzc-btn sm danger x" data-mzc-remove>حذف</button></div>';
    };
    $blank = array('name' => '', 'serial' => '', 'note' => '', 'has_box' => 0, 'has_warranty' => 0);
    echo '<div class="mzc-fields">' . MZC_Admin::checks_field($j ? $j['checks'] : null, 'موارد دریافتی') . '</div>';
    echo '<div class="mzc-field"><span>قطعات دریافتی از مشتری / بازشده از کیس</span><div class="mzc-rows" id="mzc-recv" data-next="' . ($j ? count($j['recv']) : 0) . '">';
    if ($j) { foreach ($j['recv'] as $n => $p) { echo $rrow($n, $p); } }
    echo '</div><template id="mzc-recv-tpl">' . str_replace('[0]', '[__N__]', $rrow(0, $blank)) . '</template><p><button type="button" class="mzc-btn" data-mzc-add="mzc-recv">+ قطعهٔ دریافتی</button></p></div>';
    echo MZC_Admin::soft_block($j ? $j['soft'] : null);
    // the money as on the old form: what we charge (services), what the shop paid out for this job (kept apart, it is not profit), parts, discount, and the sums the page works out
    echo '<div class="mzc-field wide"><span>هزینه‌ها</span><div class="mzc-fields" data-mzc-money>'
        . '<label>هزینهٔ خدمات (تومان)<input type="text" name="labor_price" value="' . $v('labor_price') . '" dir="ltr" inputmode="numeric" data-m="labor"></label>'
        . '<label>تخفیف (تومان)<input type="text" name="discount" value="' . $v('discount') . '" dir="ltr" inputmode="numeric" data-m="discount"></label>'
        . '<label>هزینه‌های پرداخت‌شده (تومان)<input type="text" name="paid" value="' . $v('paid') . '" dir="ltr" inputmode="numeric" data-m="paid"><small>خرجی که خودمان برای این سرویس دادیم (پیک، تعمیرگاه بیرون ...)؛ مشتری آن را نمی‌بیند و از سود خدمات کم می‌شود.</small></label>'
        . '<label>توضیحات هزینهٔ پرداخت‌شده<input type="text" name="paid_note" value="' . $v('paid_note') . '" maxlength="255"></label>'
        . '<div class="mzc-sum"><span>هزینهٔ قطعات</span><b data-o="parts">۰</b></div><div class="mzc-sum"><span>سود خدمات (خدمات − تخفیف − پرداخت‌شده)</span><b data-o="svc">۰</b></div>'
        . '<div class="mzc-sum big"><span>هزینهٔ نهایی (از مشتری)</span><b data-o="total">۰</b></div><div class="mzc-sum"><span>سود قطعات (فروش − خرید)</span><b data-o="profit">۰</b></div>'
        . '<label>شمارهٔ فاکتور (حسابداری)<input type="text" name="invoice_no" value="' . $v('invoice_no') . '" dir="ltr" maxlength="60"></label></div></div>';
    $payees = MZC_Parties::vendors('payee');
    $prow = function ($n, $p) use ($payees) {
        // whose account the money went to: one of the account holders (it is then counted in their own account), or - on an old payment - the name as it was typed
        $via = (int) (isset($p['via_id']) ? $p['via_id'] : 0); $o = '<option value="">حساب خودمان</option>'; $seen = !$via;
        foreach ($payees as $v) { $seen = $seen || (int) $v['id'] === $via; $o .= '<option value="' . (int) $v['id'] . '"' . selected((int) $v['id'], $via, false) . '>به حساب ' . esc_html($v['name']) . '</option>'; }
        if (!$seen) { $o .= '<option value="' . $via . '" selected>به حساب ' . esc_html((string) $p['holder']) . '</option>'; }
        return '<div class="mzc-row"><input type="text" name="pays[' . $n . '][amount]" value="' . esc_attr($p['amount']) . '" placeholder="مبلغ واریزی (تومان)" dir="ltr" inputmode="numeric"><input type="text" name="pays[' . $n . '][account]" value="' . esc_attr($p['account']) . '" placeholder="واریز به حساب (پوز، کارت ...)" maxlength="120" list="mzc-accounts" autocomplete="off">'
            . '<input type="text" name="pays[' . $n . '][tx]" value="' . esc_attr($p['tx']) . '" placeholder="شمارهٔ تراکنش" dir="ltr" maxlength="80"><input type="date" name="pays[' . $n . '][paid_at]" value="' . esc_attr((string) $p['paid_at']) . '" aria-label="تاریخ پرداخت"><select name="pays[' . $n . '][via_id]" aria-label="پول به حساب چه کسی رفت">' . $o . '</select>'
            . ($via ? '' : '<input type="text" name="pays[' . $n . '][holder]" value="' . esc_attr((string) $p['holder']) . '" placeholder="نام صاحب حسابی که پول به آن رفت" maxlength="120">') . '<button type="button" class="mzc-btn sm danger x" data-mzc-remove>حذف</button></div>';
    };
    echo '<div class="mzc-field"><span>پرداخت‌های مشتری (مبلغ واریزی، حساب، شمارهٔ تراکنش)</span><div class="mzc-rows" id="mzc-pays" data-next="' . ($j ? count($j['pays']) : 0) . '">';
    if ($j) { foreach ($j['pays'] as $n => $p) { echo $prow($n, $p); } }
    echo '</div><datalist id="mzc-accounts">'; foreach (MZC_Crm::software_catalog('accounts') as $n) { echo '<option value="' . esc_attr($n) . '">'; }
    echo '</datalist><template id="mzc-pays-tpl">' . str_replace('[0]', '[__N__]', $prow(0, array('amount' => '', 'account' => '', 'tx' => '', 'holder' => '', 'paid_at' => MZC_Crm::ymd()))) . '</template><p><button type="button" class="mzc-btn" data-mzc-add="mzc-pays">+ پرداخت</button></p></div>';
    echo MZC_Admin::photos_block($j ? $j['photos'] : array());
    echo '<p><button class="mzc-btn primary">ذخیره</button></p></form></div></div>';
    return;
}

if ($view) {
    $j = MZC_Crm::job($view);
    if (!$j) { echo '<div class="mzc-notice err">سرویس پیدا نشد.</div>'; return; }
    $c = MZC_Crm::customer($j['customer_id']);
    $reportLinks = function ($rid) { return $rid ? '<a target="_blank" href="' . esc_url(admin_url('admin-post.php?action=mzc_report&id=' . rawurlencode($rid))) . '">خلاصهٔ گزارش</a> · <a target="_blank" href="' . esc_url(admin_url('admin-post.php?action=mzc_report&view=full&id=' . rawurlencode($rid))) . '">گزارش کامل</a>' : '—'; };
    echo '<div class="mzc-title"><div><a href="' . esc_url(MZC_Admin::url('mzc-jobs')) . '">‹ سرویس‌ها</a><h2 dir="auto">' . esc_html($j['device'] ?: 'سرویس') . '</h2> ' . $pillOf($j['status']) . '</div><div class="mzc-actions">'
        . '<a class="mzc-btn primary" href="' . esc_url(MZC_Admin::url('mzc-jobs', array('edit' => $view))) . '">ویرایش</a>'
        . '<a class="mzc-btn danger" href="' . esc_url(MZC_Admin::post_url('job_delete', array('id' => $view))) . '" onclick="return confirm(\'این سرویس پاک شود؟\')">حذف</a></div></div>';
    echo '<div class="mzc-grid2"><div class="mzc-panel"><header><h3>مشخصات</h3></header><div class="body"><dl class="mzc-kv"><dt>مشتری</dt><dd>' . ($c ? '<a href="' . esc_url(MZC_Admin::url('mzc-customers', array('view' => (int) $c['id']))) . '">' . esc_html($c['name']) . '</a> <span class="num muted">' . esc_html($c['mobile']) . '</span>' : '—') . '</dd>'
        . '<dt>شمارهٔ سرویس</dt><dd class="num">' . esc_html($j['service_no'] ?: '—') . '</dd><dt>نوع دستگاه</dt><dd>' . esc_html(isset(MZC_Crm::$device_types[(string) $j['device_type']]) ? MZC_Crm::$device_types[$j['device_type']] : '—') . '</dd>' . ($j['device_serial'] ? '<dt>سریال دستگاه</dt><dd class="num">' . esc_html($j['device_serial']) . '</dd>' : '') . '<dt>تاریخ پذیرش</dt><dd>' . esc_html($j['received_at'] ? MZC_Crm::jdate($j['received_at']) : '—') . '</dd><dt>تاریخ تحویل</dt><dd>' . esc_html($j['closed_at'] ? MZC_Crm::jdate($j['closed_at']) : '—') . '</dd><dt>موعد تحویل</dt><dd>' . esc_html($j['due_at'] ? MZC_Crm::jdate($j['due_at']) : '—') . '</dd><dt>فاکتور</dt><dd class="num">' . esc_html($j['invoice_no'] ?: '—') . '</dd>'
        . '<dt>درخواست مشتری</dt><dd dir="auto">' . nl2br(esc_html((string) $j['complaint'])) . '</dd><dt>نتیجهٔ عیب‌یابی</dt><dd dir="auto">' . nl2br(esc_html(isset($j['diagnosis']) ? (string) $j['diagnosis'] : '')) . '</dd><dt>کارهای انجام‌شده</dt><dd dir="auto">' . nl2br(esc_html((string) $j['work_done'])) . '</dd>'
        . '<dt>گزارش قبل از سرویس</dt><dd>' . $reportLinks(isset($j['report_pre']) ? $j['report_pre'] : '') . '</dd><dt>گزارش بعد از سرویس</dt><dd>' . $reportLinks($j['report_id']) . '</dd>'
        . '<dt>یادداشت داخلی</dt><dd dir="auto">' . nl2br(esc_html((string) $j['notes'])) . '</dd><dt>عکس و فیلم (تلگرام)</dt><dd>' . MZC_Admin::media_links($j['media']) . '</dd></dl></div></div>';
    echo '<div class="mzc-panel"><header><h3>عکس‌ها</h3></header><div class="body">';
    if (!$j['photos']) { echo '<p class="muted">عکسی ثبت نشده است.</p>'; }
    echo '<div class="mzc-photos">'; foreach ($j['photos'] as $p) { $src = admin_url('admin-post.php?action=mzc_photo&id=' . (int) $p['id']); echo '<figure><a target="_blank" href="' . esc_url($src) . '"><img loading="lazy" src="' . esc_url($src) . '" alt=""></a></figure>'; }
    echo '</div></div></div></div>';
    echo '<div class="mzc-panel"><header><h3>قطعات و هزینه</h3></header><div class="body flush mzc-scroll"><table class="mzc-table"><thead><tr><th>قطعه</th><th>سریال</th><th class="n">تعداد</th><th class="n">قیمت واحد</th><th class="n">جمع</th></tr></thead><tbody>';
    if (!$j['parts']) { echo '<tr><td class="empty" colspan="5">قطعه‌ای اضافه نشده است.</td></tr>'; }
    foreach ($j['parts'] as $p) { echo '<tr><td dir="auto">' . ($p['product_id'] ? '<a href="' . esc_url(MZC_Admin::url('mzc-stock', array('view' => (int) $p['product_id']))) . '">' . esc_html($p['name']) . '</a>' : esc_html($p['name'])) . ($p['warranty_months'] ? ' ' . MZC_Admin::pill('گارانتی ' . (int) $p['warranty_months'] . ' ماه') : ($p['has_warranty'] ? ' ' . MZC_Admin::pill('گارانتی') : '')) . ($p['has_box'] ? ' ' . MZC_Admin::pill('جعبه') : '') . '</td><td class="num">' . esc_html($p['serial'] ?: '—') . '</td><td class="n">' . MZC_Admin::num($p['qty']) . '</td><td class="n">' . esc_html(number_format((int) $p['unit_price'])) . '</td><td class="n">' . esc_html(number_format((int) $p['qty'] * (int) $p['unit_price'])) . '</td></tr>'; }
    echo '<tr><td colspan="4"><strong>هزینهٔ خدمات</strong></td><td class="n">' . esc_html(number_format((int) $j['labor_price'])) . '</td></tr>'
        . ((int) $j['discount'] ? '<tr><td colspan="4"><strong>تخفیف</strong></td><td class="n">- ' . esc_html(number_format((int) $j['discount'])) . '</td></tr>' : '')
        . '<tr><td colspan="4"><strong>هزینهٔ نهایی</strong></td><td class="n"><strong>' . esc_html(MZC_Crm::money($j['total'])) . '</strong></td></tr>'
        . ((int) $j['paid'] ? '<tr class="muted"><td colspan="4">هزینه‌های پرداخت‌شده (خرج خودمان، مشتری نمی‌بیند)' . ($j['paid_note'] ? ' — <span dir="auto">' . esc_html($j['paid_note']) . '</span>' : '') . '</td><td class="n">' . esc_html(number_format((int) $j['paid'])) . '</td></tr>' : '')
        . '</tbody></table></div></div>';
    echo MZC_Admin::calls_panel($j);
    echo MZC_Admin::compare_panel(isset($j['report_pre']) ? $j['report_pre'] : '', $j['report_id']) . MZC_Admin::hands_panel($j['hands_out']);
    echo MZC_Admin::checks_view($j['checks'], (string) $j['device_type'], 'موارد دریافتی');
    $paidSum = 0; foreach ($j['pays'] as $p) { $paidSum += (int) $p['amount']; }
    if ($j['pays']) {
        $left = (int) $j['total'] - $paidSum;
        echo '<div class="mzc-panel"><header><h3>پرداخت‌ها</h3>' . MZC_Admin::pill('جمع: ' . MZC_Crm::money($paidSum), $left <= 0 ? 'ok' : 'warn') . ($left ? ' ' . MZC_Admin::pill(($left > 0 ? 'مانده: ' : 'اضافه‌دریافت: ') . MZC_Crm::money(abs($left)), 'warn') : '') . '</header><div class="body flush mzc-scroll"><table class="mzc-table"><thead><tr><th>تاریخ</th><th>حساب</th><th>تراکنش</th><th>صاحب حساب</th><th class="n">مبلغ</th></tr></thead><tbody>';
        foreach ($j['pays'] as $p) { echo '<tr><td>' . esc_html($p['paid_at'] ? MZC_Crm::jdate($p['paid_at']) : '—') . '</td><td dir="auto">' . esc_html($p['via_name'] ? 'به حساب «' . $p['via_name'] . '»' : ($p['account'] ?: '—')) . '</td><td class="num">' . esc_html($p['tx'] ?: '—') . '</td><td dir="auto">' . esc_html($p['holder'] ?: '—') . '</td><td class="n">' . esc_html(number_format((int) $p['amount'])) . '</td></tr>'; }
        echo '</tbody></table></div></div>';
    }
    if ($j['recv']) {
        echo '<div class="mzc-panel"><header><h3>قطعات دریافتی از مشتری</h3></header><div class="body flush mzc-scroll"><table class="mzc-table"><thead><tr><th>قطعه</th><th>سریال</th><th>توضیح</th><th></th></tr></thead><tbody>';
        foreach ($j['recv'] as $p) { echo '<tr><td dir="auto">' . esc_html($p['name']) . '</td><td class="num">' . esc_html($p['serial'] ?: '—') . '</td><td dir="auto">' . esc_html($p['note'] ?: '—') . '</td><td>' . ($p['has_box'] ? MZC_Admin::pill('جعبه') : '') . ($p['has_warranty'] ? MZC_Admin::pill('گارانتی') : '') . '</td></tr>'; }
        echo '</tbody></table></div></div>';
    }
    if ($j['shipping']) {
        echo '<div class="mzc-panel"><header><h3>ارسال</h3></header><div class="body"><dl class="mzc-kv">';
        foreach ($j['shipping'] as $k => $v) { echo '<dt>' . esc_html($k) . '</dt><dd dir="auto">' . esc_html((string) $v) . '</dd>'; }
        echo '</dl></div></div>';
    }
    echo MZC_Admin::soft_view($j['soft']) . MZC_Admin::more($j['more']) . MZC_Rev::panel('job', (int) $j['id']);
    return;
}

$q = isset($_GET['s']) ? sanitize_text_field(wp_unslash($_GET['s'])) : '';
$st = isset($_GET['st']) ? sanitize_key($_GET['st']) : '';
$paged = max(1, isset($_GET['paged']) ? (int) $_GET['paged'] : 1); $per = 30;
list($rows, $total) = MZC_Crm::jobs($q, $st, $paged, $per);
$linkOf = function ($j) { return MZC_Admin::url('mzc-jobs', array('view' => (int) $j['id'])); };
$defs = array(
    'service_no' => array('شمارهٔ سرویس', 1, function ($j) use ($linkOf) { return '<a class="num" href="' . esc_url($linkOf($j)) . '"><strong>' . esc_html($j['service_no'] ?: '—') . '</strong></a>'; }),
    'customer' => array('نام مشتری', 1, function ($j) { return '<span dir="auto">' . esc_html($j['customer_name']) . '</span>'; }),
    'status' => array('وضعیت', 1, function ($j) use ($pillOf) { return $pillOf($j['status']); }),
    'received' => array('تاریخ دریافت', 1, function ($j) { return esc_html($j['received_at'] ? MZC_Crm::jdate($j['received_at']) : '—'); }),
    'total' => array('هزینه', 1, function ($j) { return esc_html(number_format((int) $j['total'])); }, 'n'),
    // the last call to the customer and how many there were: who knows their device is ready and who has still to be reached
    'call' => array('تماس', 1, function ($j) { return !empty($j['last_call']) ? MZC_Admin::pill((isset(MZC_Crm::$call_results[$j['last_call']]) ? MZC_Crm::$call_results[$j['last_call']] : $j['last_call']) . ((int) $j['calls'] > 1 ? ' (' . (int) $j['calls'] . ')' : ''), in_array($j['last_call'], MZC_Crm::$call_reached, true) ? 'ok' : 'warn') : '<span class="muted">—</span>'; }),
    'report' => array('گزارش', 1, function ($j) { return (!empty($j['report_pre']) ? '<span class="muted">قبل:</span> ' . MZC_Admin::report_link($j['report_pre']) . ' <span class="muted">بعد:</span> ' : '') . MZC_Admin::report_link($j['report_id']); }),
    'mobile' => array('موبایل', 0, function ($j) { return '<span class="num">' . esc_html($j['customer_mobile']) . '</span>'; }),
    'device' => array('دستگاه', 0, function ($j) { return '<span dir="auto">' . esc_html($j['device'] ?: '—') . '</span>'; }),
    'dtype' => array('نوع دستگاه', 0, function ($j) { return esc_html(isset(MZC_Crm::$device_types[(string) $j['device_type']]) ? MZC_Crm::$device_types[$j['device_type']] : '—'); }),
    'complaint' => array('مشکل', 0, function ($j) { return '<span dir="auto">' . esc_html(mb_substr((string) $j['complaint'], 0, 90)) . '</span>'; }),
    'invoice' => array('شمارهٔ فاکتور', 0, function ($j) { return '<span class="num">' . esc_html($j['invoice_no'] ?: '—') . '</span>'; }),
    'due' => array('موعد تحویل', 0, function ($j) { return esc_html($j['due_at'] ? MZC_Crm::jdate($j['due_at']) : '—'); }),
    'closed' => array('تاریخ تحویل', 0, function ($j) { return esc_html($j['closed_at'] ? MZC_Crm::jdate($j['closed_at']) : '—'); }),
);
echo '<div class="mzc-title"><h2>سرویس‌ها</h2><a class="mzc-btn primary" href="' . esc_url(MZC_Admin::url('mzc-jobs', array('add' => 1))) . '">+ پذیرش سرویس</a></div>';
echo '<form method="get" class="mzc-filter"><input type="hidden" name="page" value="mzc-jobs"><input type="search" name="s" value="' . esc_attr($q) . '" placeholder="شمارهٔ سرویس، دستگاه، مشکل، نام یا موبایل مشتری" class="mzc-search"><select name="st"><option value="">همهٔ وضعیت‌ها</option>';
foreach (MZC_Crm::$statuses as $k => $l) { echo '<option value="' . esc_attr($k) . '"' . selected($st, $k, false) . '>' . esc_html($l) . '</option>'; }
echo '</select><button class="mzc-btn primary">اعمال</button><span class="muted">' . esc_html(number_format_i18n($total)) . ' سرویس</span><span class="mzc-bar-actions">' . MZC_Admin::cols_ui('mzc-jobs', $defs) . '</span></form>';
echo MZC_Admin::table('mzc-jobs', $defs, $rows, $linkOf, 'سرویسی پیدا نشد.', function ($j) { return '<a class="mzc-btn sm" href="' . esc_url(MZC_Admin::url('mzc-jobs', array('edit' => (int) $j['id']))) . '">ویرایش</a>'; }) . MZC_Admin::pager($total, $per, $paged);
