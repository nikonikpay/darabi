<?php
if (!defined('ABSPATH')) { exit; }

/**
 * The accounting part of the staff API (the staff program and, through MZC_Mcp, the AI apps): invoices, proformas and templates, payments, cheques, the accounts of a customer
 * or a supplier, and the money of a period. Reading needs the "accounting" area at view level, writing at edit level - except that whoever handles payments may see a
 * customer's account and take a customer's deposit. Buy prices (profit) follow the same rule as everywhere else (MZC_Api::cost_seen / cost_edit).
 */
final class MZC_Acc_Api
{
    public static function boot() { add_action('rest_api_init', array(__CLASS__, 'routes')); }

    public static function routes()
    {
        $r = array(
            array('/staff/invoices', 'GET', 'invoices'), array('/staff/invoices/(?P<id>\d+)', 'GET', 'invoice'), array('/staff/invoices', 'POST', 'invoice_save'),
            array('/staff/invoices/finalize', 'POST', 'finalize'), array('/staff/invoices/void', 'POST', 'void'), array('/staff/invoices/copy', 'POST', 'copy'), array('/staff/invoices/delete', 'POST', 'delete'), array('/staff/invoices/from-build', 'POST', 'from_build'),
            array('/staff/payments', 'GET', 'payments'), array('/staff/payments', 'POST', 'payment_save'), array('/staff/payments/delete', 'POST', 'payment_delete'),
            array('/staff/cheques', 'GET', 'cheques'), array('/staff/cheques', 'POST', 'cheque_save'), array('/staff/dues', 'POST', 'due_add'), array('/staff/dues/delete', 'POST', 'due_delete'),
            array('/staff/customers/(?P<id>\d+)/account', 'GET', 'customer_account'), array('/staff/suppliers/(?P<id>\d+)/account', 'GET', 'supplier_account'),
            array('/staff/payments/confirm', 'POST', 'payment_confirm'), array('/staff/purchases/settle', 'POST', 'purchase_settle'), array('/staff/outbox', 'GET', 'outbox'), array('/staff/outbox/act', 'POST', 'outbox_act'), array('/staff/acc/dash', 'GET', 'dash'), array('/staff/acc/settings', 'POST', 'acc_settings'),
            array('/staff/acc/summary', 'GET', 'summary'), array('/staff/acc/ledger', 'GET', 'ledger'), array('/staff/acc/due', 'GET', 'due'),
        );
        foreach ($r as $x) { register_rest_route(Mazesta_Connect::NS, $x[0], array('methods' => $x[1], 'callback' => array(__CLASS__, 'rest_' . $x[2]), 'permission_callback' => '__return_true')); }
    }

    private static function auth($req, $need) { return MZC_Staff::auth($req, 'accounting', $need); }
    private static function fail($m, $st = 400, $more = array()) { return MZC_Api::fail($m, $st, $more); }
    private static function jd($d) { return MZC_Api::jd($d); }
    private static function filters($req, $keys)
    {
        $f = array();
        foreach ($keys as $k) { $v = $req->get_param($k); if ($v !== null && $v !== '' && is_scalar($v)) { $f[$k] = in_array($k, array('from', 'to'), true) ? MZC_Crm::gdate((string) $v) : (string) $v; } }
        return $f;
    }

    /** What the program needs to draw the accounting screens (merged into staff/config). */
    public static function config($a)
    {
        $s = MZC_Acc::settings();
        return array('plugin' => MZC_VERSION, 'forms' => MZC_Forms::all(), 'acc' => array('accountsEdit' => true, 'kinds' => MZC_Acc::$kinds, 'statuses' => MZC_Acc::$statuses, 'methods' => MZC_Acc::$methods, 'chequeStatuses' => MZC_Acc::$cheque_statuses, 'expenses' => MZC_Acc::expense_heads(),
            'tax' => (float) $s['tax'], 'remind' => (int) $s['remind'], 'valid_days' => (int) $s['valid_days'], 'settle_remind' => (int) $s['settle_remind'], 'shop' => $s['shop'], 'phone' => $s['phone'], 'address' => $s['address'], 'foot' => $s['foot'], 'woo' => MZC_Woo::active() && !empty(MZC_Woo::settings()['on'])));
    }

    /* ---------- how records go out ---------- */

    public static function invoice_out($v, $a, $full)
    {
        $cost = MZC_Api::cost_seen($a);
        $o = array('id' => (int) $v['id'], 'kind' => $v['kind'], 'kindText' => MZC_Acc::$kinds[$v['kind']], 'no' => $v['no'] === null ? null : (int) $v['no'], 'status' => $v['status'], 'statusText' => MZC_Acc::$statuses[$v['status']],
            'customer_id' => (int) $v['customer_id'], 'customer_name' => (string) $v['customer_name'], 'customer_mobile' => (string) $v['customer_mobile'], 'title' => (string) $v['title'], 'at' => (string) $v['at'], 'at_j' => self::jd($v['at']),
            'valid_until' => (string) $v['valid_until'], 'valid_until_j' => self::jd($v['valid_until']), 'build_id' => (int) $v['build_id'], 'ref_id' => (int) $v['ref_id'], 'wc_order_id' => (int) $v['wc_order_id'],
            'subtotal' => (int) $v['subtotal'], 'discount' => (int) $v['discount'], 'tax_pct' => (float) $v['tax_pct'], 'tax' => (int) $v['tax'], 'total' => (int) $v['total'], 'paid' => (int) $v['paid'], 'remaining' => (int) $v['total'] - (int) $v['paid'],
            'void_reason' => (string) $v['void_reason'], 'updated' => $v['updated'], 'ship_state' => (string) $v['ship_state'], 'sent_at' => (string) $v['sent_at'], 'sent_at_j' => self::jd($v['sent_at']), 'delivered_at' => (string) $v['delivered_at'], 'delivered_at_j' => self::jd($v['delivered_at']), 'delivered_by' => (string) $v['delivered_by']);
        if (isset($v['line_count'])) { $o['lines'] = (int) $v['line_count']; }
        if (!$full) { return $o; }
        $o['ship_to'] = MZC_Acc::ship_of($v); $o['notes'] = (string) $v['notes']; $o['customer_address'] = (string) $v['customer_address']; $o['customer_national_id'] = (string) $v['customer_national_id']; $o['items'] = array(); $o['payments'] = array();
        foreach ($v['items'] as $l) {
            $x = array('product_id' => $l['product_id'] === null ? null : (int) $l['product_id'], 'category' => $l['category'], 'name' => $l['name'], 'qty' => (int) $l['qty'], 'unit_price' => (int) $l['unit_price'], 'line_total' => (int) $l['qty'] * (int) $l['unit_price'],
                'serials' => array_values(array_filter(explode("\n", (string) $l['serials']))), 'warranty_months' => $l['warranty_months'] === null ? null : (int) $l['warranty_months']);
            if ($cost) { $x['buy_price'] = $l['buy_price'] === null ? null : (int) $l['buy_price']; }
            $o['items'][] = $x;
        }
        foreach ($v['payments'] as $p) { $o['payments'][] = self::payment_out($p); }
        return $o;
    }

    public static function payment_out($p)
    {
        return array('id' => (int) $p['id'], 'direction' => $p['direction'], 'amount' => (int) $p['amount'], 'method' => $p['method'], 'methodText' => isset(MZC_Acc::$methods[$p['method']]) ? MZC_Acc::$methods[$p['method']] : $p['method'], 'account' => (string) $p['account'],
            'at' => (string) $p['at'], 'at_j' => self::jd($p['at']), 'customer_id' => (int) $p['customer_id'], 'customer_name' => isset($p['customer_name']) ? (string) $p['customer_name'] : '', 'vendor_id' => (int) $p['vendor_id'], 'vendor_name' => isset($p['vendor_name']) ? (string) $p['vendor_name'] : '', 'via_id' => (int) (isset($p['via_id']) ? $p['via_id'] : 0), 'via_name' => isset($p['via_name']) ? (string) $p['via_name'] : '',
            'via_account' => (string) (isset($p['via_account']) ? $p['via_account'] : ''), 'confirmed' => (int) (isset($p['confirmed']) ? $p['confirmed'] : 1), 'confirmed_at' => (string) (isset($p['confirmed_at']) ? $p['confirmed_at'] : ''), 'confirmed_at_j' => self::jd(isset($p['confirmed_at']) ? $p['confirmed_at'] : null), 'confirmed_by' => (string) (isset($p['confirmed_by']) ? $p['confirmed_by'] : ''),
            'invoice_id' => (int) $p['invoice_id'], 'invoice_no' => isset($p['invoice_no']) && $p['invoice_no'] !== null ? (int) $p['invoice_no'] : null, 'purchase_id' => (int) $p['purchase_id'], 'category' => (string) $p['category'], 'tx' => (string) $p['tx'], 'notes' => (string) $p['notes'],
            'cheque' => $p['cheque_id'] ? array('id' => (int) $p['cheque_id'], 'no' => (string) $p['cheque_no'], 'status' => (string) $p['cheque_status'], 'statusText' => isset(MZC_Acc::$cheque_statuses[$p['cheque_status']]) ? MZC_Acc::$cheque_statuses[$p['cheque_status']] : '', 'due_at' => (string) $p['cheque_due'], 'due_at_j' => self::jd($p['cheque_due'])) : null,
            'updated' => $p['updated']);
    }

    /** A payment written on a service, among the others: no id of its own (it is changed on the service, `job_id`). */
    private static function job_pay_out($p)
    {
        return array('id' => 0, 'job_id' => (int) $p['job_id'], 'job_no' => (string) $p['service_no'], 'direction' => 'in', 'amount' => (int) $p['amount'], 'method' => 'service', 'methodText' => 'سرویس ' . $p['service_no'], 'account' => (string) $p['account'], 'at' => (string) $p['at'], 'at_j' => self::jd($p['at']),
            'customer_id' => (int) $p['customer_id'], 'customer_name' => (string) $p['customer_name'], 'via_id' => (int) $p['via_id'], 'via_name' => (string) $p['via_name'], 'via_account' => '', 'confirmed' => 1, 'tx' => (string) $p['tx'], 'notes' => '', 'cheque' => null);
    }

    public static function cheque_out($q)
    {
        $today = MZC_Crm::ymd();
        return array('id' => (int) $q['id'], 'direction' => $q['direction'], 'directionText' => $q['direction'] === 'out' ? 'پرداختنی (چک خودمان)' : 'دریافتنی', 'no' => $q['no'], 'bank' => (string) $q['bank'], 'account' => (string) $q['account'], 'amount' => (int) $q['amount'],
            'issued_at' => (string) $q['issued_at'], 'issued_at_j' => self::jd($q['issued_at']), 'due_at' => $q['due_at'], 'due_at_j' => self::jd($q['due_at']), 'days' => (int) floor((strtotime($q['due_at']) - strtotime($today)) / 86400),
            'customer_id' => (int) $q['customer_id'], 'customer_name' => (string) $q['customer_name'], 'vendor_id' => (int) $q['vendor_id'], 'vendor_name' => (string) $q['vendor_name'], 'party' => (string) $q['party'],
            'status' => $q['status'], 'statusText' => MZC_Acc::$cheque_statuses[$q['status']], 'notes' => (string) $q['notes'], 'updated' => $q['updated']);
    }

    /* ---------- invoices ---------- */

    public static function rest_invoices($req)
    {
        $a = self::auth($req, 1); if ($a instanceof WP_REST_Response) { return $a; }
        $pg = MZC_Api::page($req); $per = MZC_Api::per($req); MZC_Acc::expire();
        list($rows, $total) = MZC_Acc::invoices(self::filters($req, array('kind', 'status', 'q', 'customer', 'from', 'to')), $pg, $per);
        // a ready-made invoice or an open proforma says which of its parts the stock is short of now
        $short = MZC_Acc::short_of(array_column(array_filter($rows, array(__CLASS__, 'offers')), 'id'));
        return MZC_Api::ok(array('total' => $total, 'page' => $pg, 'per' => $per, 'items' => array_map(function ($v) use ($a, $short) { $o = self::invoice_out($v, $a, false); if (self::offers($v)) { $o['short'] = isset($short[$o['id']]) ? $short[$o['id']] : array(); } return $o; }, $rows)));
    }

    public static function rest_invoice($req)
    {
        $a = self::auth($req, 1); if ($a instanceof WP_REST_Response) { return $a; }
        MZC_Acc::expire(); $v = MZC_Acc::invoice((int) $req['id']); if (!$v) { return self::fail('فاکتور پیدا نشد.', 404); }
        $o = self::invoice_out($v, $a, true);
        if (self::offers($v)) { $short = MZC_Acc::short_of($v['id']); $o['short'] = isset($short[$o['id']]) ? $short[$o['id']] : array(); }
        return MZC_Api::ok($o);
    }

    /** Whether an invoice is an offer whose parts should be on the shelf: ready-made, or a proforma still open. */
    public static function offers($v) { return $v['kind'] === 'template' || ($v['kind'] === 'proforma' && $v['status'] === 'draft'); }

    /** The invoice of a write, after the `updated` check: array(row, null) or array(null, error response). */
    private static function current($p, $a)
    {
        $id = MZC_Api::n($p, 'id'); $v = $id ? MZC_Acc::invoice($id) : null;
        if (!$v) { return array(null, self::fail('فاکتور پیدا نشد.', 404)); }
        if ($busy = MZC_Api::locked_by_other($a, 'invoice', $id)) { return array(null, $busy); }
        if (MZC_Rev::stale('invoice', $id, $p, $v['updated'])) { return array(null, self::fail('این فاکتور در همین فاصله را کس دیگری عوض کرده است؛ دوباره بازش کنید.', 409, array('current' => self::invoice_out($v, $a, true)))); }
        return array($v, null);
    }

    /** The staff program's offline queue sends each new payment or draft with its own id (header X-MZC-Op); a second send of the same id must not book it twice. The meta table keeps id -> record. */
    public static function op_key($req) { $o = (string) $req->get_header('x_mzc_op'); return preg_match('/^[A-Za-z0-9\-]{8,64}$/', $o) ? 'op:' . substr(md5($o), 0, 32) : ''; }
    const OP_STALE = 120;   // a claim older than this (seconds) is taken to be a request that died before it finished

    /**
     * Claims an op id before the write, so two sends of one id at once (the program gave up waiting and sent it again while the first was still being saved) book it once:
     * array('go') - this request does the write; array('dup', record) - done before, here is what it made; array('busy') - another request is writing it now (answered 503,
     * which the program's queue keeps and tries later). While being written the key holds "-<time>", then the record's id.
     */
    private static function op_claim($key, $find)
    {
        $db = $key !== '' ? MZC_Crm_Db::db() : null; if (!$db) { return array('go'); }
        $tb = MZC_Crm_Db::t('meta'); $mark = '-' . time();
        if ($db->query($db->prepare("INSERT IGNORE INTO `$tb` (k, v) VALUES (%s, %s)", $key, $mark))) { return array('go'); }
        $v = (string) $db->get_var($db->prepare("SELECT v FROM `$tb` WHERE k = %s", $key));
        if ((int) $v > 0 && ($rec = $find((int) $v))) { return array('dup', $rec); }
        if ($v !== '' && $v[0] === '-' && time() - (int) substr($v, 1) < self::OP_STALE) { return array('busy'); }
        // a dead claim, or its record was deleted since: taken over, by one request only
        return $db->query($db->prepare("UPDATE `$tb` SET v = %s WHERE k = %s AND v = %s", $mark, $key, $v)) ? array('go') : array('busy');
    }
    private static function op_keep($key, $id) { $db = $key !== '' ? MZC_Crm_Db::db() : null; if ($db) { $db->query($db->prepare('REPLACE INTO `' . MZC_Crm_Db::t('meta') . '` (k, v) VALUES (%s, %s)', $key, (string) (int) $id)); } }
    private static function op_drop($key) { $db = $key !== '' ? MZC_Crm_Db::db() : null; if ($db) { $db->query($db->prepare('DELETE FROM `' . MZC_Crm_Db::t('meta') . "` WHERE k = %s AND v LIKE '-%%'", $key)); } }   // only a claim: a key already tied to a record is never dropped

    /** Runs $work (which returns a response) under the op claim: a success keeps op -> the new record's id, anything else frees the id for a later send. */
    public static function op_run($key, $find, $out, $work)
    {
        $c = self::op_claim($key, $find);
        if ($c[0] === 'dup') { return MZC_Api::ok($out($c[1]) + array('duplicate' => true), 200); }
        if ($c[0] === 'busy') { return self::fail('همین مورد همین الان در حال ثبت است؛ کمی بعد خودکار دوباره فرستاده می‌شود.', 503); }
        $r = $work(); $d = $r->get_data();
        if ($key !== '') { if ($r->get_status() < 300 && is_array($d) && !empty($d['id'])) { self::op_keep($key, (int) $d['id']); } else { self::op_drop($key); } }
        return $r;
    }

    public static function rest_invoice_save($req)
    {
        $a = self::auth($req, 2); if ($a instanceof WP_REST_Response) { return $a; }
        $p = MZC_Api::body($req); $id = MZC_Api::n($p, 'id');
        $out = function ($v) use ($a) { return self::invoice_out($v, $a, true); };
        return self::op_run($id ? '' : self::op_key($req), array('MZC_Acc', 'invoice'), $out, function () use ($a, $p, $id) { return self::invoice_write($a, $p, $id); });
    }

    private static function invoice_write($a, $p, $id)
    {
        if ($id) { list(, $e) = self::current($p, $a); if ($e) { return $e; } }
        $d = array();
        foreach (array('kind', 'title', 'notes') as $k) { if (array_key_exists($k, $p)) { $d[$k] = MZC_Api::s($p, $k, $k === 'notes' ? 2000 : 190); } }
        foreach (array('at', 'valid_until') as $k) { if (array_key_exists($k, $p)) { $d[$k] = MZC_Api::d($p, $k); } }
        foreach (array('customer_id', 'discount') as $k) { if (array_key_exists($k, $p)) { $d[$k] = MZC_Api::n($p, $k); } }
        if (isset($p['ship_to']) && is_array($p['ship_to'])) { $d['ship_to'] = array_map(function ($x) { return is_scalar($x) ? wp_strip_all_tags((string) $x) : ''; }, $p['ship_to']); }
        if (array_key_exists('tax_pct', $p) && is_scalar($p['tax_pct'])) { $d['tax_pct'] = (string) $p['tax_pct']; }
        if (!array_key_exists('customer_id', $p) && !empty($p['c_mobile'])) {   // a customer named by mobile (and name) is found, or made by whoever may make customers
            $m = MZC_Crm::mobile(MZC_Api::s($p, 'c_mobile', 30)); $c = $m !== '' ? MZC_Crm::customer_by_mobile($m) : null;
            if (!$c && $m !== '' && MZC_Staff::can($a['id'], 'customers', 2)) { $r = MZC_Crm::save_customer(0, MZC_Api::s($p, 'c_name', 190), $m); if (!is_int($r)) { return self::fail($r, 422); } MZC_Api::log($a, 'create', 'customer', $r, 'ثبت همراه فاکتور'); $c = array('id' => $r); }
            if (!$c) { return self::fail('این مشتری ثبت نشده است.', 404); }
            $d['customer_id'] = (int) $c['id'];
        }
        if (isset($p['items']) && is_array($p['items'])) {
            $ce = MZC_Api::cost_edit($a);
            $d['items'] = array_map(function ($x) use ($ce) { if (!is_array($x)) { return null; } if (!$ce) { unset($x['buy_price']); } return $x; }, $p['items']);
        }
        $r = MZC_Acc::save_invoice($id, $d, $a['id']);
        if (!is_int($r)) { return self::fail($r, 422); }
        $v = MZC_Acc::invoice($r);
        MZC_Api::log($a, $id ? 'update' : 'create', 'invoice', $r, $v['kind'] . ' ' . ($v['no'] ?: $v['title']));
        return MZC_Api::ok(self::invoice_out(MZC_Acc::invoice($r), $a, true), $id ? 200 : 201);
    }

    public static function rest_finalize($req)
    {
        $a = self::auth($req, 2); if ($a instanceof WP_REST_Response) { return $a; }
        $p = MZC_Api::body($req); list($v, $e) = self::current($p, $a); if ($e) { return $e; }
        $make = !empty($p['make_build']);
        if ($make && !MZC_Staff::can($a['id'], 'builds', 2)) { return self::fail('برای فرستادن سیستم به صف اسمبل دسترسی «سیستم‌های نو» لازم است.', 403); }
        $r = MZC_Acc::finalize((int) $v['id'], $make);
        if (!is_array($r)) { return self::fail($r, 422); }
        $v = MZC_Acc::invoice($r[0]);
        MZC_Api::log($a, 'final', 'invoice', $r[0], $v['kind'] . ' ' . $v['no'] . ($v['build_id'] ? ' → build ' . $v['build_id'] : ''));
        return MZC_Api::ok(self::invoice_out($v, $a, true) + array('warnings' => $r[1]));
    }

    public static function rest_void($req)
    {
        $a = self::auth($req, 2); if ($a instanceof WP_REST_Response) { return $a; }
        $p = MZC_Api::body($req); list($v, $e) = self::current($p, $a); if ($e) { return $e; }
        $r = MZC_Acc::void_invoice((int) $v['id'], MZC_Api::s($p, 'reason', 255));
        if (!is_int($r)) { return self::fail($r, 422); }
        MZC_Api::log($a, 'void', 'invoice', $r, MZC_Api::s($p, 'reason', 200));
        return MZC_Api::ok(self::invoice_out(MZC_Acc::invoice($r), $a, true));
    }

    public static function rest_copy($req)
    {
        $a = self::auth($req, 2); if ($a instanceof WP_REST_Response) { return $a; }
        $p = MZC_Api::body($req);
        $r = MZC_Acc::copy(MZC_Api::n($p, 'id'), MZC_Api::s($p, 'kind', 10), $a['id'], MZC_Api::n($p, 'customer_id'));
        if (!is_int($r)) { return self::fail($r, 422); }
        MZC_Api::log($a, 'create', 'invoice', $r, 'از ' . MZC_Api::n($p, 'id'));
        return MZC_Api::ok(self::invoice_out(MZC_Acc::invoice($r), $a, true), 201);
    }

    public static function rest_delete($req)
    {
        $a = self::auth($req, 2); if ($a instanceof WP_REST_Response) { return $a; }
        $p = MZC_Api::body($req); list($v, $e) = self::current($p, $a); if ($e) { return $e; }
        $r = MZC_Acc::delete_draft((int) $v['id']);
        if (!is_int($r)) { return self::fail($r, 422); }
        MZC_Api::log($a, 'delete', 'invoice', $r, $v['kind'] . ' ' . $v['title']);
        return MZC_Api::ok(array('deleted' => $r));
    }

    public static function rest_from_build($req)
    {
        $a = self::auth($req, 2); if ($a instanceof WP_REST_Response) { return $a; }
        if (!MZC_Staff::can($a['id'], 'builds', 1)) { return self::fail('دسترسی این کار را ندارید.', 403); }
        $r = MZC_Acc::from_build(MZC_Api::n(MZC_Api::body($req), 'build_id'), $a['id']);
        if (!is_int($r)) { return self::fail($r, 422); }
        return MZC_Api::ok(self::invoice_out(MZC_Acc::invoice($r), $a, true));
    }

    /* ---------- payments ---------- */

    /** Payments are seen with the accounting area; a customer's own payments also by whoever handles payments. */
    public static function rest_payments($req)
    {
        $a = MZC_Staff::auth($req); if ($a instanceof WP_REST_Response) { return $a; }
        $f = self::filters($req, array('direction', 'customer', 'vendor', 'via', 'invoice', 'method', 'account', 'category', 'expense', 'confirmed', 'from', 'to', 'q'));
        if (!MZC_Staff::can($a['id'], 'accounting', 1) && !(MZC_Staff::can($a['id'], 'payments', 1) && !empty($f['customer']))) { return self::fail('دسترسی این کار را ندارید.', 403); }
        $pg = MZC_Api::page($req); $per = MZC_Api::per($req); list($rows, $total) = MZC_Acc::payments($f, $pg, $per);
        return MZC_Api::ok(array('total' => $total, 'page' => $pg, 'per' => $per, 'items' => array_map(array(__CLASS__, 'payment_out'), $rows)));
    }

    public static function rest_payment_save($req)
    {
        $a = MZC_Staff::auth($req); if ($a instanceof WP_REST_Response) { return $a; }
        $p = MZC_Api::body($req); $id = MZC_Api::n($p, 'id'); $old = $id ? MZC_Acc::payment($id) : null;
        if ($id && !$old) { return self::fail('پرداخت پیدا نشد.', 404); }
        $dir = isset($p['direction']) ? (string) $p['direction'] : ($old ? $old['direction'] : 'in');
        // a customer's deposit may be taken by whoever handles payments; everything else (refunds, suppliers, expenses, changing old entries) is the accountant's
        $deposit = !$old && $dir === 'in' && MZC_Api::n($p, 'customer_id') && !MZC_Api::n($p, 'vendor_id');
        if (!MZC_Staff::can($a['id'], 'accounting', 2) && !($deposit && MZC_Staff::can($a['id'], 'payments', 2))) { return self::fail('دسترسی این کار را ندارید.', 403); }
        // the right is checked first: a repeated id must not show a payment to someone who may not make it
        return self::op_run($id ? '' : self::op_key($req), array('MZC_Acc', 'payment'), array(__CLASS__, 'payment_out'), function () use ($a, $p, $id, $old, $req) { return self::payment_write($a, $p, $id, $old, $id ? '' : self::op_key($req)); });
    }

    private static function payment_write($a, $p, $id, $old, $op = '')
    {
        if ($old && isset($p['updated']) && (string) $p['updated'] !== (string) $old['updated']) { return self::fail('این پرداخت در همین فاصله را کس دیگری عوض کرده است؛ دوباره بازش کنید.', 409, array('current' => self::payment_out($old))); }
        $d = array();
        foreach (array('direction' => 3, 'method' => 10, 'account' => 120, 'via_account' => 120, 'category' => 60, 'tx' => 80, 'notes' => 255) as $k => $max) { if (array_key_exists($k, $p)) { $d[$k] = MZC_Api::s($p, $k, $max); } }
        foreach (array('amount', 'customer_id', 'vendor_id', 'invoice_id', 'purchase_id', 'via_id') as $k) { if (array_key_exists($k, $p)) { $d[$k] = MZC_Api::n($p, $k); } }
        if (array_key_exists('at', $p)) { $d['at'] = MZC_Api::d($p, 'at'); }
        if (array_key_exists('confirmed', $p)) { $d['confirmed'] = !empty($p['confirmed']) ? 1 : 0; }
        if (isset($p['cheque']) && is_array($p['cheque'])) { $c = $p['cheque']; $d['cheque'] = array('no' => MZC_Api::s($c, 'no', 40), 'bank' => MZC_Api::s($c, 'bank', 80), 'due_at' => MZC_Api::d($c, 'due_at')); if (!empty($c['account'])) { $d['cheque']['account'] = MZC_Api::s($c, 'account', 120); } }
        $r = MZC_Acc::save_payment($id, $d, $a['id'], $op);
        if (!is_int($r)) { return self::fail($r, 422); }
        $y = MZC_Acc::payment($r);
        MZC_Api::log($a, $id ? 'update' : 'create', 'payment', $r, $y['direction'] . ' ' . $y['amount']);
        return MZC_Api::ok(self::payment_out($y), $id ? 200 : 201);
    }

    public static function rest_payment_delete($req)
    {
        $a = self::auth($req, 2); if ($a instanceof WP_REST_Response) { return $a; }
        $id = MZC_Api::n(MZC_Api::body($req), 'id'); $y = MZC_Acc::payment($id);
        $r = MZC_Acc::delete_payment($id); if (!is_int($r)) { return self::fail($r, 422); }
        MZC_Api::log($a, 'delete', 'payment', $id, $y['direction'] . ' ' . $y['amount'] . ' ' . $y['at']);
        return MZC_Api::ok(array('deleted' => $id));
    }

    /* ---------- cheques ---------- */

    public static function rest_cheques($req)
    {
        $a = self::auth($req, 1); if ($a instanceof WP_REST_Response) { return $a; }
        $pg = MZC_Api::page($req); $per = MZC_Api::per($req);
        list($rows, $total) = MZC_Acc::cheques(self::filters($req, array('direction', 'status', 'due', 'customer', 'vendor', 'q', 'from', 'to')), $pg, $per);
        return MZC_Api::ok(array('total' => $total, 'page' => $pg, 'per' => $per, 'items' => array_map(array(__CLASS__, 'cheque_out'), $rows)));
    }

    public static function rest_cheque_save($req)
    {
        $a = self::auth($req, 2); if ($a instanceof WP_REST_Response) { return $a; }
        $p = MZC_Api::body($req); $id = MZC_Api::n($p, 'id'); $old = $id ? MZC_Acc::cheque($id) : null;
        if ($id && !$old) { return self::fail('چک پیدا نشد.', 404); }
        if ($old && isset($p['updated']) && (string) $p['updated'] !== (string) $old['updated']) { return self::fail('این چک در همین فاصله را کس دیگری عوض کرده است؛ دوباره بازش کنید.', 409, array('current' => self::cheque_out($old))); }
        $d = array();
        foreach (array('direction' => 3, 'no' => 40, 'bank' => 80, 'account' => 120, 'party' => 190, 'status' => 10, 'notes' => 255) as $k => $max) { if (array_key_exists($k, $p)) { $d[$k] = MZC_Api::s($p, $k, $max); } }
        foreach (array('amount', 'customer_id', 'vendor_id') as $k) { if (array_key_exists($k, $p)) { $d[$k] = MZC_Api::n($p, $k); } }
        foreach (array('issued_at', 'due_at') as $k) { if (array_key_exists($k, $p)) { $d[$k] = MZC_Api::d($p, $k); } }
        $d['pay'] = !empty($p['pay']);
        $r = MZC_Acc::save_cheque($id, $d, $a['id']);
        if (!is_int($r)) { return self::fail($r, 422); }
        $q = MZC_Acc::cheque($r);
        MZC_Api::log($a, $id ? 'update' : 'create', 'cheque', $r, $q['no'] . ' ' . $q['status']);
        return MZC_Api::ok(self::cheque_out($q), $id ? 200 : 201);
    }

    /* ---------- debts and credits entered by hand (the accountant's) ---------- */

    public static function rest_due_add($req)
    {
        $a = self::auth($req, 2); if ($a instanceof WP_REST_Response) { return $a; }
        $p = MZC_Api::body($req);
        $r = MZC_Acc::add_due(array('customer_id' => MZC_Api::n($p, 'customer_id'), 'side' => MZC_Api::s($p, 'side', 6), 'amount' => MZC_Api::n($p, 'amount'), 'at' => MZC_Api::d($p, 'at'), 'text' => MZC_Api::s($p, 'text', 255)), $a['id']);
        if (!is_int($r)) { return self::fail($r, 422); }
        $y = MZC_Acc::due($r); MZC_Api::log($a, 'create', 'due', $r, $y['side'] . ' ' . $y['amount'] . ' customer ' . $y['customer_id'] . ' — ' . $y['text']);
        return MZC_Api::ok(array('id' => $r), 201);
    }

    public static function rest_due_delete($req)
    {
        $a = self::auth($req, 2); if ($a instanceof WP_REST_Response) { return $a; }
        $id = MZC_Api::n(MZC_Api::body($req), 'id'); $y = MZC_Acc::due($id);
        $r = MZC_Acc::delete_due($id); if (!is_int($r)) { return self::fail($r, 422); }
        // the log keeps what was removed: the row itself is gone
        MZC_Api::log($a, 'delete', 'due', $id, $y['side'] . ' ' . $y['amount'] . ' customer ' . $y['customer_id'] . ' ' . $y['at'] . ' — ' . $y['text']);
        return MZC_Api::ok(array('deleted' => $id));
    }

    /* ---------- accounts and the period ---------- */

    /**
     * A customer's whole money story: the account (running balance), every invoice and proforma, the payments and the cheques. Whoever sees the accounting also gets the person's
     * other side (seller, holder of an account customers pay into for us) in it, and `received`: what was paid into their account, from whom and how. Others get the customer side only.
     */
    public static function rest_customer_account($req)
    {
        $a = MZC_Staff::auth($req); if ($a instanceof WP_REST_Response) { return $a; }
        if (!MZC_Staff::can($a['id'], 'accounting', 1) && !MZC_Staff::can($a['id'], 'payments', 1)) { return self::fail('دسترسی این کار را ندارید.', 403); }
        $cid = (int) $req['id']; $c = MZC_Crm::customer($cid); if (!$c) { return self::fail('مشتری پیدا نشد.', 404); }
        $all = MZC_Staff::can($a['id'], 'accounting', 1); $side = array($all ? 'party' : 'customer' => $cid);
        $l = $all ? MZC_Acc::party_ledger($cid) : MZC_Acc::ledger($cid); list($inv) = MZC_Acc::invoices(array('customer' => $cid), 1, 200); list($pay) = MZC_Acc::payments($side, 1, 200); list($chq) = MZC_Acc::cheques($side, 1, 100);
        $got = array(); $via = array_filter($l['rows'], function ($r) { return !empty($r['via']); });
        if ($via) {
            $vids = MZC_Acc::vendors_of($cid); list($got) = MZC_Acc::payments(array('held_by' => $vids), 1, 200);
            $got = array_merge(array_map(array(__CLASS__, 'payment_out'), $got), array_map(array(__CLASS__, 'job_pay_out'), MZC_Acc::job_pays('y.via_id IN (' . implode(',', $vids) . ')')));
            usort($got, function ($x, $y) { return strcmp($y['at'], $x['at']); }); $got = array_slice($got, 0, 200);
        }
        foreach ($l['rows'] as &$r) { $r['at_j'] = self::jd($r['at']); } unset($r);
        $open = MZC_Acc::open($l['rows']);
        foreach (array('owes', 'owed') as $s) { foreach ($open[$s] as &$x) { $x['at_j'] = self::jd($x['at']); } unset($x); }
        return MZC_Api::ok(array('customer_id' => $cid, 'balance' => $l['balance'], 'open' => $open, 'ledger' => $l['rows'],'invoices' => array_map(function ($v) use ($a) { return self::invoice_out($v, $a, false); }, $inv),
            'payments' => array_map(array(__CLASS__, 'payment_out'), $pay), 'cheques' => array_map(array(__CLASS__, 'cheque_out'), $chq), 'site' => self::site_of($c))
            + ($all ? array('received' => array('count' => count($via), 'total' => array_sum(array_column($via, 'debit')), 'items' => $got)) : array()));
    }

    /** The customer's account on the site, when one is linked (an order made it, or the mobile matched). */
    private static function site_of($c)
    {
        if (empty($c['wp_user_id']) || !($u = get_userdata((int) $c['wp_user_id']))) { return null; }
        return array('id' => (int) $u->ID, 'login' => $u->user_login, 'name' => $u->display_name);
    }

    public static function rest_supplier_account($req)
    {
        $a = self::auth($req, 1); if ($a instanceof WP_REST_Response) { return $a; }
        $l = MZC_Acc::vendor_ledger((int) $req['id']); list($pay) = MZC_Acc::payments(array('vendor' => (int) $req['id']), 1, 200); list($chq) = MZC_Acc::cheques(array('vendor' => (int) $req['id']), 1, 100);
        foreach ($l['rows'] as &$r) { $r['at_j'] = self::jd($r['at']); } unset($r);
        return MZC_Api::ok(array('vendor_id' => (int) $req['id'], 'balance' => $l['balance'], 'ledger' => $l['rows'], 'payments' => array_map(array(__CLASS__, 'payment_out'), $pay), 'cheques' => array_map(array(__CLASS__, 'cheque_out'), $chq)));
    }

    /** ?from=&to= (Gregorian or Persian; default this Persian month) or ?period= as staff/stats. Profit only for those who see buy prices. */
    public static function rest_summary($req)
    {
        $a = self::auth($req, 1); if ($a instanceof WP_REST_Response) { return $a; }
        $per = MZC_Report::periods(); $k = (string) $req->get_param('period'); $def = isset($per[$k]) ? $per[$k] : $per['month'];
        $from = MZC_Crm::gdate((string) $req->get_param('from')) ?: $def[1]; $to = MZC_Crm::gdate((string) $req->get_param('to')) ?: $def[2];
        if ($from > $to) { list($from, $to) = array($to, $from); }
        $s = MZC_Acc::summary($from, $to); if (!$s) { return self::fail(MZC_Crm_Db::error(), 503); }
        if (!MZC_Api::cost_seen($a)) { unset($s['profit'], $s['missing_cost']); }
        $s['from_j'] = self::jd($from); $s['to_j'] = self::jd($to); $s['cheques'] = array_map(array(__CLASS__, 'cheque_out'), $s['cheques']);
        $s['periods'] = array_map(function ($x) { return array('label' => $x[0], 'from' => $x[1], 'to' => $x[2]); }, $per);
        return MZC_Api::ok($s);
    }

    /** The trial balance (and the entries when ?entries=1) up to ?to= (default today), from ?from= (default the start). Its own area: "ledger". */
    public static function rest_ledger($req)
    {
        $a = MZC_Staff::auth($req, 'ledger', 1); if ($a instanceof WP_REST_Response) { return $a; }
        $from = MZC_Crm::gdate((string) $req->get_param('from')) ?: null; $to = MZC_Crm::gdate((string) $req->get_param('to')) ?: MZC_Crm::ymd();
        $e = MZC_Ledger::entries($from, $to); if ($e === null) { return self::fail(MZC_Crm_Db::error(), 503); }
        $o = MZC_Ledger::trial($e); $o['to_j'] = self::jd($to); $o['from_j'] = $from ? self::jd($from) : '';
        if ($req->get_param('entries')) { $o['entries'] = array_map(function ($x) { $x['at_j'] = MZC_Acc_Api::jd($x['at']); return $x; }, array_slice($e, -300)); }
        return MZC_Api::ok($o);
    }

    /** The accountant confirms that a received sum has reached the bank (or takes it back). */
    public static function rest_payment_confirm($req)
    {
        $a = self::auth($req, 2); if ($a instanceof WP_REST_Response) { return $a; }
        $p = MZC_Api::body($req); $id = MZC_Api::n($p, 'id');
        $r = MZC_Acc::confirm_payment($id, !empty($p['on']), (string) $a['user']->display_name); if (!is_int($r)) { return self::fail($r, 422); }
        MZC_Api::log($a, 'update', 'payment', $id, !empty($p['on']) ? 'تأیید نشستن پول' : 'برگشت تأیید');
        return MZC_Api::ok(self::payment_out(MZC_Acc::payment($id)));
    }

    /** A purchase invoice paid in full (or reopened) without a payment entered against it. */
    public static function rest_purchase_settle($req)
    {
        $a = MZC_Staff::auth($req); if ($a instanceof WP_REST_Response) { return $a; }
        if (!MZC_Staff::can($a['id'], 'accounting', 2) && !MZC_Staff::can($a['id'], 'stock', 2)) { return self::fail('دسترسی این کار را ندارید.', 403); }
        $p = MZC_Api::body($req); $id = MZC_Api::n($p, 'id'); $u = MZC_Stock::purchase($id); if (!$u) { return self::fail('فاکتور خرید پیدا نشد.', 404); }
        $db = MZC_Crm_Db::db(); $db->update(MZC_Crm_Db::t('purchases'), array('settled_at' => !empty($p['on']) ? MZC_Crm::ymd() : null, 'updated' => gmdate('Y-m-d H:i:s')), array('id' => $id));
        MZC_Api::log($a, 'update', 'purchase', $id, !empty($p['on']) ? 'تسویه شد' : 'تسویه برگشت');
        return MZC_Api::ok(array('id' => $id));
    }

    /** What the staff program may change itself: the company's money accounts, how long a saved invoice stays valid, and how many days before a purchase invoice's due day it is reminded. */
    public static function rest_acc_settings($req)
    {
        $a = self::auth($req, 2); if ($a instanceof WP_REST_Response) { return $a; }
        $p = MZC_Api::body($req); $s = MZC_Acc::settings();
        if (array_key_exists('valid_days', $p)) { $s['valid_days'] = MZC_Api::n($p, 'valid_days'); }
        if (array_key_exists('settle_remind', $p)) { $s['settle_remind'] = MZC_Api::n($p, 'settle_remind'); }
        MZC_Acc::save_settings($s); $n = MZC_Acc::settings();
        if (isset($p['accounts']) && is_array($p['accounts'])) { MZC_Acc::save_accounts($p['accounts']); }
        MZC_Api::log($a, 'update', 'settings', 0, 'اعتبار فاکتور ' . $n['valid_days'] . ' روز، یادآوری موعد تسویه ' . $n['settle_remind'] . ' روز' . (isset($p['accounts']) ? '، فهرست حساب‌ها' : ''));
        return MZC_Api::ok(array('valid_days' => (int) $n['valid_days'], 'settle_remind' => (int) $n['settle_remind'], 'accounts' => MZC_Crm::software_catalog('accounts')));
    }

    /** What the accountant's home asks once: cheques and purchase invoices near their due day, parts nobody has taken up yet, receipts not yet seen in the bank. */
    public static function rest_dash($req)
    {
        $a = self::auth($req, 1); if ($a instanceof WP_REST_Response) { return $a; }
        $s = MZC_Acc::settings(); MZC_Acc::expire();
        $db = MZC_Crm_Db::db(); $pay = (int) $db->get_var('SELECT COUNT(*) FROM `' . MZC_Crm_Db::t('payments') . "` WHERE direction = 'in' AND confirmed = 0");
        $buy = array_map(function ($u) { return array('id' => (int) $u['id'], 'vendor_id' => (int) $u['vendor_id'], 'vendor_name' => (string) $u['vendor_name'], 'invoice_no' => (string) $u['invoice_no'], 'due_at' => $u['due_at'], 'due_at_j' => self::jd($u['due_at']), 'days' => (int) $u['days'], 'total' => (int) $u['total'], 'paid' => (int) $u['paid'], 'remaining' => (int) $u['remaining']); }, MZC_Acc::purchases_due((int) $s['settle_remind']));
        return MZC_Api::ok(array('remind' => (int) $s['remind'], 'settle_remind' => (int) $s['settle_remind'], 'cheques' => array_map(array(__CLASS__, 'cheque_out'), MZC_Acc::due_soon()), 'purchases' => $buy, 'unconfirmed' => $pay));
    }

    /** What is waiting to be sent or just delivered, for the secretary and the accountants (the area "payments" is the secretary's). */
    private static function outer($req)
    {
        $a = MZC_Staff::auth($req); if ($a instanceof WP_REST_Response) { return $a; }
        if (!MZC_Staff::can($a['id'], 'accounting', 1) && !MZC_Staff::can($a['id'], 'payments', 1)) { return self::fail('دسترسی این کار را ندارید.', 403); }
        return $a;
    }

    public static function rest_outbox($req)
    {
        $a = self::outer($req); if ($a instanceof WP_REST_Response) { return $a; }
        $s = MZC_Acc::settings();
        return MZC_Api::ok(array('shop' => array('name' => $s['shop'], 'phone' => $s['phone'], 'address' => $s['address']), 'items' => array_map(function ($v) use ($a) {
            $o = self::invoice_out($v + array('items' => array(), 'payments' => array()), $a, false); $o['customer_address'] = (string) $v['customer_address']; $o['ship_to'] = MZC_Acc::ship_of($v);
            if (!MZC_Api::money_seen($a)) { foreach (array('subtotal', 'discount', 'tax', 'total', 'paid', 'remaining') as $k) { unset($o[$k]); } }
            return $o; }, MZC_Acc::outbox())));
    }

    public static function rest_outbox_act($req)
    {
        $a = self::outer($req); if ($a instanceof WP_REST_Response) { return $a; }
        if (!MZC_Staff::can($a['id'], 'accounting', 2) && !MZC_Staff::can($a['id'], 'payments', 2)) { return self::fail('دسترسی این کار را ندارید.', 403); }
        $p = MZC_Api::body($req); $id = MZC_Api::n($p, 'id');
        $act = MZC_Api::s($p, 'action', 12);
        $r = $act === 'address' ? MZC_Acc::set_ship_to($id, isset($p['ship_to']) && is_array($p['ship_to']) ? $p['ship_to'] : array()) : MZC_Acc::set_ship($id, $act, MZC_Api::d($p, 'at'), (string) $a['user']->display_name); if (!is_int($r)) { return self::fail($r, 422); }
        MZC_Api::log($a, 'update', 'invoice', $id, 'ارسال: ' . MZC_Api::s($p, 'action', 12));
        $v = MZC_Acc::invoice($id); return MZC_Api::ok(array('id' => $id, 'ship_state' => $v['ship_state'], 'sent_at' => (string) $v['sent_at'], 'delivered_at' => (string) $v['delivered_at']));
    }

    /** The cheques to remind of (the home screen asks this once a sign-in). */
    public static function rest_due($req)
    {
        $a = self::auth($req, 1); if ($a instanceof WP_REST_Response) { return $a; }
        return MZC_Api::ok(array('remind' => (int) MZC_Acc::settings()['remind'], 'items' => array_map(array(__CLASS__, 'cheque_out'), MZC_Acc::due_soon())));
    }
}
