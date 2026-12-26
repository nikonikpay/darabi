<?php
if (!defined('ABSPATH')) { exit; }

/**
 * The saved versions of a service (job), a new computer (build) and an invoice, and who has one open for editing.
 * After every save the whole record (its row and its lines) is kept as a version with who saved it and what changed since the version before; a version can be put back
 * (an invoice only while it and the version are drafts: a final one has a number and moved the stock). The first version of a record saved before 2.10 is taken when it is
 * first opened, so the change after it is still seen.
 * Lock: whoever opens a record for editing holds it for LOCK_SECONDS, renewed by the page while it stays open; nobody else may save it meanwhile (423), and it is let go
 * when the page is left. A person holds their own lock on any device.
 */
final class MZC_Rev
{
    const LOCK_SECONDS = 120;
    /** entity => [table, its lines (table => key column), staff area] */
    public static $kinds = array(
        'build' => array('builds', array('build_parts' => 'build_id'), 'builds'),
        'job' => array('jobs', array('job_parts' => 'job_id', 'job_pays' => 'job_id'), 'jobs'),
        'invoice' => array('invoices', array('invoice_items' => 'invoice_id'), 'accounting'),
        // 2.16: what an offline desk may also change (and so keep versions of): customers, stock products, warranty shipments, shortage lines
        'customer' => array('customers', array(), 'customers'),
        'product' => array('products', array(), 'stock'),
        'ship' => array('shipments', array(), 'ships'),
        'shortage' => array('shortages', array(), 'stock'),
    );
    /** "entity:id" => what an offline save is doing: at (its own time), seen (the stamp of the record the person had before them), cur (the record as the site had it, when it had changed meanwhile; else null). */
    private static $ctx = array();
    /** Set when the save just made was an offline one that met a change by someone else: sent to the program as X-MZC-Conflict. merge: both are in the record; apply / side: the same field was
     *  written by both, and this save's (apply) or the other person's (side) was the later one. */
    public static $flag = '';
    /** The fields as a person reads them in a change list; others by their column name. */
    private static $names = array(
        'customer_id' => 'مشتری', 'invoice_no' => 'شمارهٔ فاکتور', 'title' => 'عنوان', 'sold_at' => 'تاریخ فروش', 'notes' => 'یادداشت', 'status' => 'وضعیت', 'device_type' => 'نوع دستگاه', 'media' => 'لینک عکس و فیلم',
        'checks' => 'چک‌لیست', 'soft' => 'برنامه‌ها', 'report_id' => 'گزارش بعد از سرویس', 'report_pre' => 'گزارش قبل از سرویس', 'diagnosis' => 'نتیجهٔ عیب‌یابی', 'device' => 'دستگاه', 'device_serial' => 'سریال دستگاه', 'received_at' => 'تاریخ پذیرش', 'closed_at' => 'تاریخ تحویل',
        'due_at' => 'تاریخ قول', 'is_mazesta' => 'خرید از مازستا', 'has_warranty' => 'گارانتی', 'complaint' => 'مشکل', 'work_done' => 'کار انجام‌شده', 'labor_price' => 'هزینهٔ خدمات', 'discount' => 'تخفیف',
        'paid' => 'هزینهٔ پرداخت‌شده', 'paid_note' => 'توضیح هزینه', 'at' => 'تاریخ', 'valid_until' => 'اعتبار تا', 'tax_pct' => 'درصد مالیات', 'total' => 'جمع کل', 'no' => 'شماره', 'void_reason' => 'دلیل ابطال',
        'build_parts' => 'قطعات', 'job_parts' => 'قطعات', 'job_pays' => 'پرداخت‌ها', 'invoice_items' => 'ردیف‌ها',
        'name' => 'نام', 'mobile' => 'موبایل', 'mobile2' => 'موبایل دوم', 'mobiles' => 'موبایل‌های دیگر', 'phone' => 'تلفن', 'national_id' => 'کد ملی', 'email' => 'ایمیل', 'address' => 'نشانی', 'grp' => 'گروه',
        'category' => 'نوع کالا', 'brand' => 'برند', 'sku' => 'کد کالا', 'buy_price' => 'قیمت خرید', 'sell_price' => 'قیمت فروش', 'warranty_months' => 'گارانتی (ماه)',
        'part_name' => 'قطعه', 'serial' => 'سریال', 'problem' => 'خرابی', 'vendor_id' => 'گارانتی / فروشنده', 'sent_at' => 'تاریخ ارسال', 'tracking' => 'شمارهٔ ارسال', 'vendor_reply' => 'جواب شرکت', 'fix_notes' => 'کار انجام‌شده',
        'back_part' => 'قطعهٔ برگشتی', 'back_serial' => 'سریال برگشتی', 'shelf' => 'قفسه', 'picked_up' => 'تحویل شد', 'owner' => 'مالکیت', 'ref' => 'مربوط به', 'customer_reply' => 'جواب به مشتری', 'qty' => 'تعداد', 'kind' => 'نوع', 'note' => 'یادداشت',
        'ans_note' => 'یادداشت خریدار', 'accounts' => 'حساب‌های بانکی', 'grps' => 'نقش‌ها', 'ship_to' => 'نشانی ارسال', 'phone2' => 'تلفن دوم', 'warranty_type' => 'نوع گارانتی', 'job_id' => 'سرویس مربوط', 'ship_state' => 'وضعیت ارسال', 'delivered_at' => 'تاریخ تحویل',
        'shop_on' => 'نمایش در فروشگاه', 'shop_price' => 'قیمت فروشگاه', 'shop_sale_price' => 'قیمت با تخفیف فروشگاه', 'wc_id' => 'محصول سایت', 'ref_id' => 'فاکتور مرجع', 'build_id' => 'سیستم مربوط',
    );
    /** Columns that change on every save or are the record's identity: not a change, and never put back. */
    private static $fixed = array('id', 'updated', 'created', 'service_no', 'subtotal', 'tax', 'delivered', 'service_done', 'kind', 'created_by', 'wc_order_id', 'wc_id', 'wp_user_id', 'old_id', 'asked_by', 'who', 'total', 'log');
    /** Of those, what a form of this kind does write: an offline save must not undo it for somebody else. */
    private static $formed = array('product' => array('wc_id'), 'shortage' => array('kind'));
    /** Fields that only mean something together: taken from one person or the other, never mixed. */
    private static $units = array('customer' => array(array('mobile', 'mobile2', 'mobiles')), 'job' => array(array('status', 'closed_at')), 'ship' => array(array('owner', 'customer_id', 'job_id', 'ref')));
    /** Free text and its longest length: two people's texts can be put one after the other (pick()). */
    private static $texts = array('customer' => array('notes' => 4000, 'address' => 1000), 'build' => array('notes' => 4000), 'job' => array('complaint' => 4000, 'work_done' => 4000, 'notes' => 4000, 'paid_note' => 255),
        'invoice' => array('notes' => 2000), 'product' => array('notes' => 255), 'ship' => array('problem' => 2000, 'vendor_reply' => 2000, 'fix_notes' => 2000, 'customer_reply' => 2000), 'shortage' => array('note' => 255, 'ans_note' => 255));

    public static function boot()
    {
        add_action('rest_api_init', array(__CLASS__, 'routes'));
        // an offline save that met someone else's change tells the program so (header), once
        add_filter('rest_post_dispatch', function ($res) { if (self::$flag !== '' && $res instanceof WP_REST_Response) { $res->header('X-MZC-Conflict', self::$flag); } self::$flag = ''; return $res; });
        add_action('wp_ajax_mzc_lock', array(__CLASS__, 'ajax_lock'));
        add_action('admin_post_mzc_rev_restore', array(__CLASS__, 'act_restore'));
    }

    private static function t($n) { return MZC_Crm_Db::t($n); }
    private static function now() { return gmdate('Y-m-d H:i:s'); }
    public static function who($uid) { $u = $uid ? get_userdata($uid) : null; return $u ? mb_substr($u->display_name !== '' ? $u->display_name : $u->user_login, 0, 120) : 'سیستم'; }

    /** The record as it is now: its row and its lines (without their own ids). Null when there is none. */
    public static function snap($e, $id)
    {
        $db = MZC_Crm_Db::db(); if (!$db || !isset(self::$kinds[$e])) { return null; }
        list($tb, $lines) = self::$kinds[$e];
        $row = $db->get_row($db->prepare('SELECT * FROM `' . self::t($tb) . '` WHERE id = %d', (int) $id), ARRAY_A);
        if (!$row) { return null; }
        $out = array('row' => $row);
        foreach ($lines as $lt => $key) {
            $out[$lt] = array_map(function ($x) use ($key, $lt) { unset($x['id'], $x[$key]); if ($lt === 'job_pays' && $x['via_id'] === null) { unset($x['via_id']); } return $x; }, (array) $db->get_results($db->prepare('SELECT * FROM `' . self::t($lt) . "` WHERE `$key` = %d ORDER BY " . ($lt === 'job_parts' ? 'kind, id' : 'id'), (int) $id), ARRAY_A));
        }
        return $out;
    }

    /** What changed from $a to $b, as [field name, before, after] (lines: how many rows, and the ones that differ). */
    public static function diff($a, $b, $e = '')
    {
        $ch = array();
        foreach ($b['row'] as $k => $v) {
            if (in_array($k, self::$fixed, true)) { continue; }
            $was = $a && array_key_exists($k, $a['row']) ? $a['row'][$k] : null;
            if ((string) $was !== (string) $v) { $ch[] = array(self::label($k), self::short(self::show($e, $k, $was)), self::short(self::show($e, $k, $v))); }
        }
        foreach ($b as $lt => $rows) {
            if ($lt === 'row' || $lt[0] === '_') { continue; }
            $old = $a && isset($a[$lt]) ? $a[$lt] : array();
            if (wp_json_encode($old) !== wp_json_encode($rows)) { $ch[] = array(self::label($lt), self::short(self::rows_text($old, $rows, $e)), self::short(self::rows_text($rows, $old, $e))); }
        }
        return $ch;
    }
    private static function label($k) { return isset(self::$names[$k]) ? self::$names[$k] : $k; }

    /** A list of rows as a person reads it: how many, and those the other list does not have just so. */
    private static function rows_text($rows, $other, $e)
    {
        $other = array_map('wp_json_encode', (array) $other); $out = array();
        foreach ((array) $rows as $x) {
            if (in_array(wp_json_encode($x), $other, true)) { continue; }
            $t = '?'; foreach (array('model', 'name', 'amount') as $k) { if (isset($x[$k]) && $x[$k] !== '') { $t = (string) $x[$k]; break; } }
            $more = array();
            foreach (array('qty' => 'تعداد', 'serial' => 'سریال', 'serials' => 'سریال', 'warranty_months' => 'گارانتی ماه', 'account' => 'حساب', 'holder' => 'به حساب', 'paid_at' => 'تاریخ', 'tx' => 'پیگیری', 'note' => 'یادداشت') + ($e === 'invoice' ? array('unit_price' => 'قیمت') : array()) as $k => $l) { if (!empty($x[$k])) { $more[] = $l . ' ' . ($k === 'paid_at' ? MZC_Crm::jdate($x[$k]) : $x[$k]); } }
            if (!empty($x['qc'])) { $more[] = 'QC شد'; }
            $out[] = $t . ($more ? ' (' . implode('، ', $more) . ')' : '');
        }
        return count((array) $rows) . ' ردیف' . ($out ? ': ' . implode(' | ', $out) : '');
    }

    /** A field's value as a person reads it (a status by its name, a person by theirs, a tick list as its items), not as it is stored. */
    private static function show($e, $k, $v)
    {
        $v = trim((string) $v); if ($v === '') { return ''; }
        $maps = array('build.status' => MZC_Crm::$build_statuses, 'job.status' => MZC_Crm::$statuses, 'invoice.status' => MZC_Acc::$statuses, 'shortage.status' => MZC_Desk_Api::$short_statuses, 'shortage.kind' => MZC_Desk_Api::$short_kinds,
            'device_type' => MZC_Crm::$device_types, 'category' => MZC_Crm::$categories, 'grp' => MZC_Crm::$groups, 'owner' => array('mazesta' => 'مازستا', 'customer' => 'مشتری'));
        foreach (array('is_mazesta', 'has_warranty', 'picked_up', 'shop_on') as $f) { $maps[$f] = array('خیر', 'بله'); }
        foreach (array($e . '.' . $k, $k) as $m) { if (isset($maps[$m])) { return isset($maps[$m][$v]) ? $maps[$m][$v] : $v; } }
        if (preg_match('/^\d{4}-\d\d-\d\d$/', $v)) { return MZC_Crm::jdate($v); }
        if ($k === 'customer_id' || $k === 'vendor_id') {
            $db = MZC_Crm_Db::db(); $n = (string) $db->get_var($db->prepare('SELECT name FROM `' . self::t($k === 'vendor_id' ? 'vendors' : 'customers') . '` WHERE id = %d', (int) $v));
            return $n !== '' ? $n : '#' . $v;
        }
        if ($k === 'grps') { return implode('، ', array_map(function ($r) { return isset(MZC_Parties::$roles[$r]) ? MZC_Parties::$roles[$r] : $r; }, explode(',', $v))); }
        if ($k === 'soft') { $s = MZC_Crm::soft_out($v); return trim(implode('، ', array_map(function ($x) { return $x['name'] . ($x['done'] ? ' ✓' : ''); }, $s['items'])) . ($s['note'] !== '' ? ' — ' . $s['note'] : '')); }
        if ($k === 'checks') {
            $c = MZC_Crm::checks_out($v); $o = array();
            foreach (array('recv', 'check') as $l) { $all = array(); foreach (MZC_Crm::$checklists[$l] as $list) { $all += $list; } foreach ($c[$l] as $x) { $o[] = isset($all[$x]) ? $all[$x] : $x; } }
            return trim(implode('، ', $o) . ($c['note'] !== '' ? ' — ' . $c['note'] : ''));
        }
        if (in_array($k, self::$json, true) && is_array($d = json_decode($v, true))) { return implode(' | ', array_map(function ($x) { return is_array($x) ? implode(' ', array_filter($x, 'is_scalar')) : (string) $x; }, $d)); }
        return $v;
    }
    private static function short($v) { $v = $v === null ? '—' : trim((string) $v); return $v === '' ? '—' : (mb_strlen($v) > 120 ? mb_substr($v, 0, 117) . '…' : $v); }

    /** The last version that is the record's state (a side version, kept only in the history, is not). */
    private static function last($e, $id)
    {
        $db = MZC_Crm_Db::db();
        $r = $db ? $db->get_row($db->prepare('SELECT id, snap FROM `' . self::t('revisions') . '` WHERE entity = %s AND entity_id = %d AND applied = 1 ORDER BY id DESC LIMIT 1', $e, (int) $id), ARRAY_A) : null;
        return $r ? json_decode($r['snap'], true) : null;
    }

    private static function keep($e, $id, $uid, $action, $at, $changes, $snap, $more = array())
    {
        $db = MZC_Crm_Db::db();
        $db->insert(self::t('revisions'), $more + array('entity' => $e, 'entity_id' => (int) $id, 'user_id' => (int) $uid, 'who' => self::who($uid), 'action' => mb_substr((string) $action, 0, 12), 'at' => $at,
            'changes' => wp_json_encode($changes, JSON_UNESCAPED_UNICODE), 'snap' => wp_json_encode($snap, JSON_UNESCAPED_UNICODE), 'applied' => 1, 'offline' => 0, 'clash' => 0));
        return (int) $db->insert_id;
    }

    /**
     * Keeps the record as it is now as a new version, when it differs from the last one. Returns the version's id, or 0 when nothing changed. An offline save (see stale()) is kept with its own
     * time; one that met somebody else's change is first merged with it, field by field (merge()), and what lost in a field both had written waits for a person (clashes()).
     */
    public static function record($e, $id, $uid, $action = 'update')
    {
        $db = MZC_Crm_Db::db(); $now = self::snap($e, $id); if (!$db || !$now) { return 0; }
        $key = $e . ':' . $id; $ctx = isset(self::$ctx[$key]) ? self::$ctx[$key] : null; unset(self::$ctx[$key]);
        $at = $ctx ? gmdate('Y-m-d H:i:s', $ctx['at']) : ($action === 'base' ? (string) $now['row']['updated'] : self::now()); $off = array('offline' => $ctx ? 1 : 0);
        if ($ctx && $ctx['cur'] && $action === 'update') {
            $m = self::merge($e, $id, $uid, $ctx, $now);
            if ($m['lost']) { self::keep($e, $id, $uid, $action, $at, self::diff($m['base'] ?: $ctx['cur'], $now, $e), $now + array('_clash' => $m['lost'], '_won' => $m['won_by']), array('applied' => 0, 'clash' => 1) + $off); }
            foreach ($m['won'] as $rev => $alts) {   // the other person's version holds what this save wrote over
                $s = json_decode((string) $db->get_var($db->prepare('SELECT snap FROM `' . self::t('revisions') . '` WHERE id = %d', $rev)), true); if (!is_array($s)) { continue; }
                $s['_clash'] = $alts + (isset($s['_clash']) ? $s['_clash'] : array()); $s['_won'] = array(self::who($uid), $at);
                $db->update(self::t('revisions'), array('clash' => 1, 'snap' => wp_json_encode($s, JSON_UNESCAPED_UNICODE)), array('id' => $rev));
            }
            self::$flag = $m['lost'] ? 'side' : ($m['won'] ? 'apply' : ($m['others'] ? 'merge' : ''));
            $err = self::write($e, $id, $m['snap'], false); $now = self::snap($e, $id);
            if ($err !== '') { MZC_Log::error('rev', 'merge failed', array('entity' => $e, 'id' => (int) $id, 'error' => $err)); }
        }
        $prev = self::last($e, $id); $ch = self::diff($prev, $now, $e);
        $moved = $action === 'base' && $prev ? self::diff(array('row' => $prev['row'] + $now['row']), array('row' => $now['row']), $e) : $ch;   // (a column the plugin has since added is no change by a person)
        // the stamp counts whole seconds: a second change within one gets the next, so whoever holds the first is seen to be behind
        if ($prev && ($least = gmdate('Y-m-d H:i:s', strtotime($prev['row']['updated'] . ' UTC') + ($moved ? 1 : 0))) > $now['row']['updated']) {
            $db->update(self::t(self::$kinds[$e][0]), array('updated' => $least), array('id' => (int) $id)); $now['row']['updated'] = $least;
        }
        $rev = $prev && !$ch ? 0 : self::keep($e, $id, $uid, $action, $at, $prev ? $ch : array(), $now, $off);
        if ($action !== 'base') { self::free($e, $id); }   // only now: the next in line looks at the versions
        return $rev;
    }

    /**
     * The check of an offline-capable save, in place of the plain "someone saved first" refusal. true: refuse (409). false: go on and save. A save that carries `offline_at` (the time the
     * person pressed save, with no line to the site) is never refused: when the record was changed meanwhile, record() puts the two together. The record as it is before any save is kept as a
     * version when it is not one yet (it was changed by a page that keeps none), so there is always a state to compare both with.
     */
    public static function stale($e, $id, $p, $cur_updated)
    {
        $known = isset(self::$kinds[$e]); $off = !empty($p['offline_at']) && $known;
        if ($known) {   // every PC of the shop sends its queue in the same second the line is back: one at a time for one record, until record() (or the end of the request)
            $db = MZC_Crm_Db::db(); $db->get_var($db->prepare('SELECT GET_LOCK(%s, 10)', self::gate($e, $id)));
            self::record($e, $id, 0, 'base');   // before the stamps are compared: a change that left no version gets its own
            $cur = self::snap($e, $id); if ($cur) { $cur_updated = $cur['row']['updated']; }
        }
        $same = !isset($p['updated']) || (string) $p['updated'] === (string) $cur_updated;
        if (!$off && !$same) { if ($known) { self::free($e, $id); } return true; }
        if (!$off) { return false; }
        $at = strtotime((string) $p['offline_at']);
        self::$ctx[$e . ':' . $id] = array('at' => $at ? min($at, time()) : time(), 'seen' => $same ? '' : (string) $p['updated'], 'cur' => $same ? null : $cur);
        return false;
    }
    private static function free($e, $id) { $db = MZC_Crm_Db::db(); $db->query($db->prepare('DO RELEASE_LOCK(%s)', self::gate($e, $id))); }
    private static function gate($e, $id) { return self::t('rev') . ':' . $e . ':' . (int) $id; }

    /** The fields an offline save sends back just as the person got them, taken out of $p: for a save whose rules look at what changed (a shortage's status and its history). */
    public static function untouched($e, $id, $p, $keys)
    {
        $ctx = isset(self::$ctx[$e . ':' . $id]) ? self::$ctx[$e . ':' . $id] : null; if (!$ctx || !$ctx['cur']) { return $p; }
        list($base) = self::since($e, $id, $ctx['seen']); if (!$base) { return $p; }
        foreach ($keys as $k) { if (isset($p[$k]) && is_scalar($p[$k]) && self::norm($p[$k]) === self::norm($base['row'][$k])) { unset($p[$k]); } }
        return $p;
    }

    /* ---------- two people's changes of one record ---------- */

    private static $json = array('soft', 'checks', 'ship_to', 'accounts');
    private static function norm($v) { return is_array($v) ? (string) wp_json_encode($v) : trim(str_replace("\r\n", "\n", (string) $v)); }
    private static function val($s, $k) { return isset($s['row']) && array_key_exists($k, $s['row']) ? $s['row'][$k] : ($s && isset($s[$k]) ? $s[$k] : null); }
    /** A field that is a list or a small form in one column, taken apart so its parts are compared one by one; and put back. */
    private static function open($k, $v)
    {
        if (is_array($v) || !in_array($k, array_merge(self::$json, array('media', 'grps')), true)) { return $v; }
        if ((string) $v === '') { return null; }
        return $k === 'media' ? explode("\n", $v) : ($k === 'grps' ? explode(',', $v) : json_decode($v, true));
    }
    private static function close($k, $v) { return !is_array($v) ? $v : (!$v ? null : ($k === 'media' ? implode("\n", $v) : ($k === 'grps' ? implode(',', $v) : wp_json_encode($v, JSON_UNESCAPED_UNICODE)))); }

    /** The rows of a list by what they are (the same name twice is told apart by its order), so a row is compared with itself. */
    private static function keyed($rows)
    {
        $out = array(); $n = array();
        foreach ((array) $rows as $x) {
            $k = implode('|', array_map('strval', array_intersect_key($x, array_flip(array('kind', 'category', 'model', 'name', 'amount', 'no'))))); $n[$k] = isset($n[$k]) ? $n[$k] + 1 : 0;
            $out[$k . '#' . $n[$k]] = $x;
        }
        return $out;
    }

    /** One value of two, both made from $b: whoever changed it is taken; when both did, differently, $hit is set and $mine says whose. Lists and small forms part by part. */
    private static function three($b, $t, $m, $mine, &$hit)
    {
        $nt = self::norm($t); $nm = self::norm($m); $nb = self::norm($b);
        if ($nt === $nm || $nm === $nb) { return $t; }
        if ($nt === $nb) { return $m; }
        if (is_array($t) && is_array($m)) {
            $b = is_array($b) ? $b : array(); $list = function ($x) { return $x === array_values($x); };
            if ($list($t) && $list($m) && $list($b)) {
                if (array_filter(array_merge($t, $m, $b), 'is_array')) { return array_values(self::three(self::keyed($b), self::keyed($t), self::keyed($m), $mine, $hit)); }
                return array_values(array_unique(array_merge(array_diff($t, array_diff($b, $m)), array_diff($m, $b))));
            }
            $out = array();
            foreach (array_keys($t + $m) as $k) {
                $v = self::three(isset($b[$k]) ? $b[$k] : null, isset($t[$k]) ? $t[$k] : null, isset($m[$k]) ? $m[$k] : null, $mine, $hit);
                if ($v !== null) { $out[$k] = $v; }
            }
            return $out;
        }
        $hit = true; return $mine ? $m : $t;
    }

    /** array(the record as it was at the stamp $seen, or null; the versions made since, oldest first). */
    private static function since($e, $id, $seen)
    {
        $db = MZC_Crm_Db::db(); $after = array();
        foreach ((array) $db->get_results($db->prepare('SELECT id, user_id, who, at, offline, snap FROM `' . self::t('revisions') . '` WHERE entity = %s AND entity_id = %d AND applied = 1 ORDER BY id DESC LIMIT 100', $e, (int) $id), ARRAY_A) as $r) {
            $r['snap'] = json_decode($r['snap'], true); if (!is_array($r['snap'])) { continue; }
            if ((string) $r['snap']['row']['updated'] <= $seen) { return array($r['snap'], $after); }
            array_unshift($after, $r);
        }
        return array(null, $after);
    }

    /**
     * An offline save ($mine: the record as its form wrote it) and what others made of the record since the person got it ($ctx cur), put together from the state both began with. A field only
     * one of them changed is that person's, so a form sent with an empty box never empties what somebody else filled, and a box emptied on purpose stays empty. A field both changed goes to
     * the later of the two by the time each was made. Returns snap (what the record becomes), lost (field => this save's value that did not get in), won (version id => field => the other's
     * value that was written over), won_by (who and when, for lost), others (somebody else changed something), base.
     */
    private static function merge($e, $id, $uid, $ctx, $mine)
    {
        list($base, $after) = self::since($e, $id, $ctx['seen']); $theirs = $ctx['cur'];
        $out = $theirs; $r = array('lost' => array(), 'won' => array(), 'won_by' => null, 'others' => false, 'base' => $base);
        $skip = array_diff(self::$fixed, isset(self::$formed[$e]) ? self::$formed[$e] : array());
        $lines = array_keys(self::$kinds[$e][1]); $groups = isset(self::$units[$e]) ? self::$units[$e] : array(); $in = $groups ? array_merge(...$groups) : array();
        foreach (array_merge(array_diff(array_keys($theirs['row']), $skip), $lines) as $k) { if (!in_array($k, $in, true)) { $groups[] = array($k); } }
        foreach ($groups as $g) {
            $get = function ($s) use ($g) { $v = array(); foreach ($g as $k) { $v[$k] = self::open($k, self::val($s, $k)); } return $v; };
            $same = function ($a, $b) { return array_map(array(__CLASS__, 'norm'), $a) === array_map(array(__CLASS__, 'norm'), $b); };
            $b = $get($base); $t = $get($theirs); $m = $get($mine);
            // who changed it since, the last of them being whose value stands now
            $eds = array(); $was = $b; foreach ($after as $v) { $x = $get($v['snap']); if (!$same($x, $was)) { $eds[] = $v; } $was = $x; }
            $ed = $eds ? $eds[count($eds) - 1] : null; $own = $ed && (int) $ed['user_id'] === (int) $uid; $foreign = array_filter($eds, function ($v) use ($uid) { return (int) $v['user_id'] !== (int) $uid; });
            if ($foreign) { $r['others'] = true; }
            if ($same($t, $m)) { continue; }
            $later = !$ed || $ctx['at'] >= strtotime($ed['at'] . ' UTC'); $hit = false;
            if ($own && !$foreign) { $v = $later && ($ed['offline'] || !$same($m, $b)) ? $m : $t; }   // the person's own two saves, one after the other: the later one, whatever it says
            elseif (count($g) > 1) { $hit = !$same($m, $b) && !$same($t, $b); $v = $same($m, $b) || ($hit && !$later) ? $t : $m; }
            else { $k = $g[0]; $v = array($k => self::three($b[$k], $t[$k], $m[$k], $later, $hit)); }
            $alt = array();
            if ($hit && !$own) { $no = false; $alt = count($g) > 1 ? ($later ? $t : $m) : array($g[0] => self::three($b[$g[0]], $t[$g[0]], $m[$g[0]], !$later, $no)); }
            foreach ($g as $k) {
                $line = in_array($k, $lines, true); $shut = function ($x) use ($k, $line, $theirs, $mine, $t, $m) { return $x === $t[$k] ? self::val($theirs, $k) : ($x === $m[$k] ? self::val($mine, $k) : ($line ? $x : self::close($k, $x))); };
                if ($line) { $out[$k] = $shut($v[$k]); } else { $out['row'][$k] = $shut($v[$k]); }
                if (!$alt || self::norm($alt[$k]) === self::norm($v[$k])) { continue; }
                if ($later) { $r['won'][$ed ? (int) $ed['id'] : ($after ? (int) $after[count($after) - 1]['id'] : 0)][$k] = $shut($alt[$k]); }
                else { $r['lost'][$k] = $shut($alt[$k]); $r['won_by'] = array($ed['who'], $ed['at']); }
            }
        }
        if (isset($out['row']['checks'])) { $out['row']['checks'] = MZC_Crm::checks_in(MZC_Crm::checks_out($out['row']['checks']), (string) $out['row']['device_type']); }   // in the lists' own order
        // a computer's name follows its parts, unless someone gave it another
        if ($e === 'build' && $theirs['row']['title'] === MZC_Crm::build_title($theirs['build_parts']) && $mine['row']['title'] === MZC_Crm::build_title($mine['build_parts'])) { $out['row']['title'] = MZC_Crm::build_title($out['build_parts']); unset($r['lost']['title']); foreach ($r['won'] as $i => $x) { unset($r['won'][$i]['title']); } }
        $r['won'] = array_filter($r['won']);
        // later than the stamp the others have, even within one second: their open copies must be seen to be old. With nothing of this save in it, the record is as it was, stamp and all
        $out['row']['updated'] = self::content($out) === self::content($theirs) ? $theirs['row']['updated'] : gmdate('Y-m-d H:i:s', max(time(), strtotime($theirs['row']['updated'] . ' UTC') + 1));
        $r['snap'] = $out; return $r;
    }
    private static function content($s) { unset($s['row']['updated']); return wp_json_encode($s); }

    /** Writes a snapshot as the record's state (its row, and its lines when it has them). $stamp true: updated = now; false: the snapshot's own stamp is kept (nobody's open copy becomes stale). $formed: also what $formed names (not when a whole old version is put back). '' or an error text. */
    private static function write($e, $id, $snap, $stamp, $formed = true)
    {
        $db = MZC_Crm_Db::db(); if (!$db || !isset(self::$kinds[$e]) || !is_array($snap)) { return 'پرونده پیدا نشد.'; }
        list($tb, $lines) = self::$kinds[$e]; $cur = self::snap($e, $id); if (!$cur) { return 'این پرونده دیگر وجود ندارد.'; }
        $row = array_diff_key($snap['row'], array_flip(array_diff(self::$fixed, $formed && isset(self::$formed[$e]) ? self::$formed[$e] : array()))); $row['updated'] = $stamp ? max(self::now(), gmdate('Y-m-d H:i:s', strtotime($cur['row']['updated'] . ' UTC') + 1)) : $snap['row']['updated'];
        $row = array_intersect_key($row, $cur['row']);   // a column dropped since is not written
        if (isset($row['status']) && ($e === 'build' || $e === 'job')) { $row['delivered'] = $row['status'] === 'delivered' ? 1 : 0; $row['service_done'] = in_array($row['status'], array('ready', 'delivered'), true) ? 1 : 0; $row = array_intersect_key($row, $cur['row']); }   // these two only repeat the status
        $db->query('START TRANSACTION');
        $ok = $db->update(self::t($tb), $row, array('id' => (int) $id)) !== false;
        foreach ($lines as $lt => $key) {
            if (!$ok) { break; }
            $ok = $db->delete(self::t($lt), array($key => (int) $id)) !== false;
            foreach (isset($snap[$lt]) ? $snap[$lt] : array() as $x) { if (!$ok) { break; } $x[$key] = (int) $id; $ok = (bool) $db->insert(self::t($lt), $x); }
        }
        $err = $db->last_error; $db->query($ok ? 'COMMIT' : 'ROLLBACK');
        if ($ok && $e === 'invoice') {   // an invoice's money is worked out from its lines, never copied
            $v = $db->get_row($db->prepare('SELECT discount, tax_pct FROM `' . self::t('invoices') . '` WHERE id = %d', (int) $id), ARRAY_A);
            $t = MZC_Acc::totals((array) $db->get_results($db->prepare('SELECT qty, unit_price FROM `' . self::t('invoice_items') . '` WHERE invoice_id = %d', (int) $id), ARRAY_A), $v['discount'], $v['tax_pct']);
            $db->update(self::t('invoices'), array('subtotal' => $t['subtotal'], 'discount' => $t['discount'], 'tax' => $t['tax'], 'total' => $t['total']), array('id' => (int) $id));
            if ($cur['row']['kind'] === 'sale') { MZC_Acc::sync_shortages((int) $id); }
        }
        if ($ok && $e === 'customer') { MZC_Parties::sync_vendor((int) $id); }   // what follows from a save of these follows here too
        if ($ok && $e === 'product') { MZC_Woo::touch(array((int) $id)); }
        return $ok ? '' : 'نوشته نشد: ' . $err;
    }

    /** A record saved before versions were kept gets its first one (as it is) when it is opened, so the next save shows what it changed. */
    public static function baseline($e, $id) { if (!self::last($e, $id)) { self::record($e, $id, 0, 'base'); } }

    /** The versions, newest first, without the whole records. */
    public static function versions($e, $id, $limit = 100)
    {
        $db = MZC_Crm_Db::db(); if (!$db) { return array(); }
        // newest by the time each was saved (an offline save carries its own time); `current` is the one the record is in now
        $rows = (array) $db->get_results($db->prepare('SELECT id, user_id, who, action, at, changes, applied, offline FROM `' . self::t('revisions') . '` WHERE entity = %s AND entity_id = %d ORDER BY at DESC, id DESC LIMIT %d', $e, (int) $id, (int) $limit), ARRAY_A);
        $cur = (int) $db->get_var($db->prepare('SELECT id FROM `' . self::t('revisions') . '` WHERE entity = %s AND entity_id = %d AND applied = 1 ORDER BY id DESC LIMIT 1', $e, (int) $id));
        return array_map(function ($r) use ($cur) { return array('id' => (int) $r['id'], 'who' => $r['who'], 'user_id' => (int) $r['user_id'], 'action' => $r['action'], 'at' => $r['at'], 'changes' => json_decode((string) $r['changes'], true) ?: array(),
            'offline' => (bool) $r['offline'], 'applied' => (bool) $r['applied'], 'current' => (int) $r['id'] === $cur); }, $rows);
    }

    /**
     * The fields in which a version differs from the record now: key, label, now, theirs (as a person reads them, whole), group (a list of rows), text (free text: the two can also be put one after
     * the other). $clash: only the fields two people wrote at once, with the value that did not get in. Null when either is gone.
     */
    public static function compare($rev, $clash = false)
    {
        $db = MZC_Crm_Db::db(); $r = $db ? $db->get_row($db->prepare('SELECT * FROM `' . self::t('revisions') . '` WHERE id = %d', (int) $rev), ARRAY_A) : null;
        if (!$r || !isset(self::$kinds[$r['entity']])) { return null; }
        $e = $r['entity']; $cur = self::snap($e, (int) $r['entity_id']); $snap = json_decode($r['snap'], true); if (!$cur || !is_array($snap)) { return null; }
        $only = $clash && isset($snap['_clash']) ? $snap['_clash'] : null; $fields = array(); $full = function ($t) { $t = trim((string) $t); return $t === '' ? '—' : mb_substr($t, 0, 4000); };
        foreach ($snap['row'] as $k => $v) {
            if ($only !== null ? !array_key_exists($k, $only) : in_array($k, self::$fixed, true)) { continue; }
            if ($only !== null) { $v = $only[$k]; }
            if (!array_key_exists($k, $cur['row']) || self::norm($cur['row'][$k]) === self::norm($v)) { continue; }
            $fields[] = array('key' => $k, 'label' => self::label($k), 'now' => $full(self::show($e, $k, $cur['row'][$k])), 'theirs' => $full(self::show($e, $k, $v)), 'group' => false, 'text' => isset(self::$texts[$e][$k]) && self::norm($cur['row'][$k]) !== '' && self::norm($v) !== '');
        }
        foreach (array_keys(self::$kinds[$e][1]) as $lt) {
            if ($only !== null && !isset($only[$lt])) { continue; }
            $was = $only !== null ? $only[$lt] : (isset($snap[$lt]) ? $snap[$lt] : array());
            if (wp_json_encode($cur[$lt]) === wp_json_encode($was)) { continue; }
            $fields[] = array('key' => $lt, 'label' => self::label($lt), 'now' => $full(self::rows_text($cur[$lt], $was, $e)), 'theirs' => $full(self::rows_text($was, $cur[$lt], $e)), 'group' => true, 'text' => false);
        }
        return array('entity' => $e, 'id' => (int) $r['entity_id'], 'who' => $r['who'], 'at' => $r['at'], 'offline' => (bool) $r['offline'], 'won' => isset($snap['_won']) ? $snap['_won'] : null, 'fields' => $fields);
    }

    /**
     * Takes the chosen fields (and line lists) of a version over the record, keeps that as a new version. $join: field => 'after' or 'before', for a free text of which both are right: the version's
     * text goes after or before the one there now. $clash: the values compare(…, true) showed. Returns array(entity, id) or an error text.
     */
    public static function pick($rev, $keys, $uid, $join = array(), $clash = false)
    {
        $db = MZC_Crm_Db::db(); $r = $db ? $db->get_row($db->prepare('SELECT * FROM `' . self::t('revisions') . '` WHERE id = %d', (int) $rev), ARRAY_A) : null;
        if (!$r || !isset(self::$kinds[$r['entity']])) { return 'این نسخه پیدا نشد.'; }
        $e = $r['entity']; $id = (int) $r['entity_id']; $cur = self::snap($e, $id); $snap = json_decode($r['snap'], true);
        if (!$cur || !is_array($snap)) { return 'این پرونده دیگر وجود ندارد.'; }
        if ($h = self::blocker($e, $id, $uid)) { return self::busy_text($h); }
        if ($e === 'invoice' && $cur['row']['status'] !== 'draft') { return 'فقط پیش‌نویس فاکتور تغییر می‌کند.'; }
        $keys = array_values(array_filter((array) $keys, 'is_string')); if (!$keys) { return 'هیچ فیلدی انتخاب نشد.'; }
        $only = $clash && isset($snap['_clash']) ? $snap['_clash'] : array();
        $merged = $cur; $n = 0;
        foreach ($keys as $k) {
            $v = array_key_exists($k, $only) ? $only[$k] : self::val($snap, $k);
            if (isset(self::$kinds[$e][1][$k])) { if (is_array($v)) { $merged[$k] = $v; $n++; } continue; }
            if (!array_key_exists($k, $snap['row']) || !array_key_exists($k, $cur['row']) || (in_array($k, self::$fixed, true) && !array_key_exists($k, $only))) { continue; }
            $here = trim((string) $cur['row'][$k]); $way = isset($join[$k]) ? $join[$k] : '';
            if (isset(self::$texts[$e][$k]) && ($way === 'after' || $way === 'before') && $here !== '' && trim((string) $v) !== '') {
                $max = self::$texts[$e][$k]; $two = $way === 'after' ? array($here, trim($v)) : array(trim($v), $here); $v = implode($max > 255 ? "\n" : '، ', $two);
                if (mb_strlen($v) > $max) { return 'دو متن «' . self::label($k) . '» روی هم از ' . $max . ' نویسه بیشتر می‌شود؛ یکی را بردارید و بقیه را دستی بنویسید.'; }
            }
            $merged['row'][$k] = $v; $n++;
        }
        if (!$n) { return 'فیلد انتخاب‌شده درست نیست.'; }
        $err = self::write($e, $id, $merged, true); if ($err !== '') { return $err; }
        self::record($e, $id, $uid, 'pick');
        self::resolve($rev);
        return array($e, $id);
    }

    /** An overlap has been looked at: the record is as someone decided it should be. */
    public static function resolve($rev) { $db = MZC_Crm_Db::db(); if ($db) { $db->query($db->prepare('UPDATE `' . self::t('revisions') . '` SET clash = 2 WHERE id = %d AND clash = 1', (int) $rev)); } }

    /** The overlaps nobody has decided yet, oldest first, each with the record's name and the fields in which the marked version differs from the record now (an overlap with no difference is closed by itself). */
    public static function clashes($limit = 100)
    {
        $db = MZC_Crm_Db::db(); if (!$db) { return array(); }
        $out = array();
        foreach ((array) $db->get_results($db->prepare('SELECT id, entity, entity_id, who, at, offline, applied FROM `' . self::t('revisions') . '` WHERE clash = 1 ORDER BY id LIMIT %d', (int) $limit), ARRAY_A) as $r) {
            $c = self::compare((int) $r['id'], true);
            if (!$c || !$c['fields']) { self::resolve((int) $r['id']); continue; }
            $e = $r['entity']; $row = self::snap($e, (int) $r['entity_id'])['row'];
            $name = ''; foreach (array('invoice_no', 'service_no', 'name', 'part_name', 'title', 'no') as $k) { if (!empty($row[$k])) { $name = (string) $row[$k]; break; } }
            $cur = $db->get_row($db->prepare('SELECT who, at FROM `' . self::t('revisions') . '` WHERE entity = %s AND entity_id = %d AND applied = 1 ORDER BY id DESC LIMIT 1', $e, (int) $r['entity_id']), ARRAY_A);
            if ($c['won']) { $cur = array('who' => $c['won'][0], 'at' => $c['won'][1]); }   // whose value stands in these fields, not who saved the record last
            $out[] = array('rev' => (int) $r['id'], 'entity' => $e, 'id' => (int) $r['entity_id'], 'name' => $name, 'who' => $r['who'], 'at' => MZC_Crm::jtime(strtotime($r['at'] . ' UTC')), 'offline' => (bool) $r['offline'], 'older' => !$r['applied'],
                'now_who' => $cur ? $cur['who'] : '', 'now_at' => $cur ? MZC_Crm::jtime(strtotime($cur['at'] . ' UTC')) : '', 'fields' => $c['fields'], 'area' => self::$kinds[$e][2]);
        }
        return $out;
    }

    /** Puts a version back as the record's current state (and keeps that as a new version). Returns array(entity, id) or an error text. */
    public static function restore($rev, $uid)
    {
        $db = MZC_Crm_Db::db(); if (!$db) { return MZC_Crm_Db::error(); }
        $r = $db->get_row($db->prepare('SELECT * FROM `' . self::t('revisions') . '` WHERE id = %d', (int) $rev), ARRAY_A);
        if (!$r || !isset(self::$kinds[$r['entity']])) { return 'این نسخه پیدا نشد.'; }
        $e = $r['entity']; $id = (int) $r['entity_id']; $snap = json_decode($r['snap'], true); $cur = self::snap($e, $id);
        if (!$cur || !is_array($snap)) { return 'این پرونده دیگر وجود ندارد.'; }
        if ($h = self::blocker($e, $id, $uid)) { return self::busy_text($h); }
        if ($e === 'invoice' && ($cur['row']['status'] !== 'draft' || $snap['row']['status'] !== 'draft')) { return 'فقط پیش‌نویس فاکتور به نسخهٔ پیش‌نویس قبلی برمی‌گردد؛ فاکتور قطعی یا باطل شماره گرفته و انبار را جابه‌جا کرده است.'; }
        $err = self::write($e, $id, $snap, true, false);
        if ($err !== '') { MZC_Log::error('rev', 'restore failed', array('rev' => (int) $rev, 'error' => $err)); return 'برنگشت: ' . $err; }
        self::record($e, $id, $uid, 'restore');
        self::resolve($rev);
        MZC_Log::info('rev', 'restored', array('entity' => $e, 'id' => $id, 'rev' => (int) $rev, 'user' => (int) $uid));
        return array($e, $id);
    }

    /* ---------- who has a record open ---------- */

    /** Takes or renews the lock for $uid. Null when it is theirs now, else the holder (who, since). */
    public static function lock($e, $id, $uid)
    {
        $db = MZC_Crm_Db::db(); if (!$db || !$id || !isset(self::$kinds[$e])) { return null; }
        $tb = self::t('edit_locks'); $t = time();
        $db->query($db->prepare("DELETE FROM `$tb` WHERE entity = %s AND entity_id = %d AND (until < %d OR user_id = %d)", $e, (int) $id, $t, (int) $uid));
        $db->query($db->prepare("INSERT IGNORE INTO `$tb` (entity, entity_id, user_id, who, since, until) VALUES (%s, %d, %d, %s, %d, %d)", $e, (int) $id, (int) $uid, self::who($uid), $t, $t + self::LOCK_SECONDS));
        return self::blocker($e, $id, $uid);
    }

    public static function unlock($e, $id, $uid)
    {
        $db = MZC_Crm_Db::db(); if ($db) { $db->delete(self::t('edit_locks'), array('entity' => $e, 'entity_id' => (int) $id, 'user_id' => (int) $uid)); }
    }

    /** The other person who has the record open (array who, since), or null. */
    public static function blocker($e, $id, $uid)
    {
        $db = MZC_Crm_Db::db(); if (!$db || !$id) { return null; }
        $h = $db->get_row($db->prepare('SELECT user_id, who, since FROM `' . self::t('edit_locks') . '` WHERE entity = %s AND entity_id = %d AND until >= %d AND user_id <> %d', $e, (int) $id, time(), (int) $uid), ARRAY_A);
        return $h ? array('who' => $h['who'], 'since' => gmdate('Y-m-d H:i:s', (int) $h['since'])) : null;
    }

    public static function busy_text($h) { return '«' . $h['who'] . '» این پرونده را برای ویرایش باز کرده است؛ تا وقتی از آن بیرون نرفته، تغییر داده نمی‌شود.'; }

    /* ---------- the staff apps ---------- */

    public static function routes()
    {
        foreach (array(array('/staff/lock', 'POST', 'lock'), array('/staff/revisions', 'GET', 'versions'), array('/staff/revisions/restore', 'POST', 'restore'), array('/staff/revisions/compare', 'GET', 'compare'), array('/staff/revisions/pick', 'POST', 'pick'),
            array('/staff/conflicts', 'GET', 'clashes'), array('/staff/conflicts/resolve', 'POST', 'resolve')) as $x) {
            register_rest_route(Mazesta_Connect::NS, $x[0], array('methods' => $x[1], 'callback' => array(__CLASS__, 'rest_' . $x[2]), 'permission_callback' => '__return_true'));
        }
    }

    private static function target($p, $req, $need)
    {
        $e = isset($p['entity']) ? (string) $p['entity'] : ''; $id = isset($p['id']) ? (int) $p['id'] : 0;
        if (!isset(self::$kinds[$e]) || !$id) { return array(null, 0, MZC_Api::fail('پرونده مشخص نیست.')); }
        $a = self::allowed($req, $e, $need);
        return $a instanceof WP_REST_Response ? array(null, 0, $a) : array($e, $id, $a);
    }

    /** The record's own area, or the manager who decides overlaps. */
    private static function allowed($req, $e, $need)
    {
        $a = MZC_Staff::auth($req); if ($a instanceof WP_REST_Response || MZC_Staff::can($a['id'], 'manage', 2)) { return $a; }
        return MZC_Staff::auth($req, self::$kinds[$e][2], $need);
    }

    public static function rest_clashes($req)
    {
        $a = MZC_Staff::auth($req, 'manage', 2); if ($a instanceof WP_REST_Response) { return $a; }
        if ($req->get_param('count')) { $db = MZC_Crm_Db::db(); return MZC_Api::ok(array('count' => $db ? (int) $db->get_var('SELECT COUNT(*) FROM `' . self::t('revisions') . '` WHERE clash = 1') : 0)); }
        return MZC_Api::ok(array('items' => self::clashes()));
    }

    /** {rev}: the record stays as it is now; the overlap is closed (both versions stay in its history). */
    public static function rest_resolve($req)
    {
        $a = MZC_Staff::auth($req, 'manage', 2); if ($a instanceof WP_REST_Response) { return $a; }
        $p = MZC_Api::body($req); $rev = isset($p['rev']) ? (int) $p['rev'] : 0; if (!isset(self::$kinds[self::rev_entity($rev)])) { return MZC_Api::fail('این نسخه پیدا نشد.', 404); }
        self::resolve($rev); MZC_Api::log($a, 'resolve', 'conflict', $rev);
        return MZC_Api::ok(array('ok' => true));
    }

    /** {entity, id} takes or renews the lock (423 with the holder when someone else has it); {release: true} lets it go. Opening also takes the first version of an old record. */
    public static function rest_lock($req)
    {
        $p = MZC_Api::body($req); list($e, $id, $a) = self::target($p, $req, 2); if (!$e) { return $a; }
        if (!empty($p['release'])) { self::unlock($e, $id, $a['id']); return MZC_Api::ok(array('ok' => true)); }
        self::baseline($e, $id);
        $h = self::lock($e, $id, $a['id']);
        if ($h) { return MZC_Api::fail(self::busy_text($h), 423, array('holder' => $h)); }
        $s = self::snap($e, $id);   // `updated`: a program showing its own copy sees whether it is the current one
        return MZC_Api::ok(array('ok' => true, 'seconds' => self::LOCK_SECONDS, 'updated' => $s ? (string) $s['row']['updated'] : ''));
    }

    /** The money fields this person does not see on the record itself: not in its history either. */
    private static function hidden($a, $e)
    {
        $no = MZC_Api::cost_seen($a) ? array() : array('buy_price');
        return $e === 'job' && !MZC_Api::money_seen($a) ? array_merge($no, array('labor_price', 'discount', 'paid', 'paid_note', 'job_pays')) : $no;
    }

    public static function rest_versions($req)
    {
        list($e, $id, $a) = self::target($req->get_params(), $req, 1); if (!$e) { return $a; }
        $no = array_map(array(__CLASS__, 'label'), self::hidden($a, $e));
        return MZC_Api::ok(array('items' => array_map(function ($v) use ($no) { $v['changes'] = array_values(array_filter($v['changes'], function ($c) use ($no) { return !in_array($c[0], $no, true); })); $v['at'] = MZC_Crm::jtime(strtotime($v['at'] . ' UTC')); return $v; }, self::versions($e, $id))));
    }

    public static function rest_restore($req)
    {
        $a = MZC_Staff::auth($req); if ($a instanceof WP_REST_Response) { return $a; }   // before anything is looked up: a stranger is not told which versions exist
        $p = MZC_Api::body($req); $db = MZC_Crm_Db::db();
        $e = $db ? (string) $db->get_var($db->prepare('SELECT entity FROM `' . self::t('revisions') . '` WHERE id = %d', isset($p['rev']) ? (int) $p['rev'] : 0)) : '';
        if (!isset(self::$kinds[$e])) { return MZC_Api::fail('این نسخه پیدا نشد.', 404); }
        $a = self::allowed($req, $e, 2); if ($a instanceof WP_REST_Response) { return $a; }
        $r = self::restore((int) $p['rev'], $a['id']);
        if (!is_array($r)) { return MZC_Api::fail($r, 422); }
        MZC_Api::log($a, 'restore', $r[0], $r[1], 'نسخهٔ ' . (int) $p['rev']);
        return MZC_Api::ok(array('entity' => $r[0], 'id' => $r[1]));
    }

    private static function rev_entity($rev) { $db = MZC_Crm_Db::db(); return $db ? (string) $db->get_var($db->prepare('SELECT entity FROM `' . self::t('revisions') . '` WHERE id = %d', (int) $rev)) : ''; }

    /** ?rev=: the fields in which that version differs from the record now (to choose from). */
    public static function rest_compare($req)
    {
        $a = MZC_Staff::auth($req); if ($a instanceof WP_REST_Response) { return $a; }
        $rev = (int) $req->get_param('rev'); $e = self::rev_entity($rev); if (!isset(self::$kinds[$e])) { return MZC_Api::fail('این نسخه پیدا نشد.', 404); }
        $a = self::allowed($req, $e, 1); if ($a instanceof WP_REST_Response) { return $a; }
        $c = self::compare($rev); if (!$c) { return MZC_Api::fail('این نسخه یا پرونده پیدا نشد.', 404); }
        $c['at'] = MZC_Crm::jtime(strtotime($c['at'] . ' UTC')); $no = self::hidden($a, $e); unset($c['won']);
        $c['fields'] = array_values(array_filter($c['fields'], function ($f) use ($no) { return !in_array($f['key'], $no, true); }));
        return MZC_Api::ok($c);
    }

    /** {rev, fields: [keys], join: {key: after|before}, clash}: the chosen fields of that version become the record's, or (free text) are put after or before what is there (pick()). */
    public static function rest_pick($req)
    {
        $a = MZC_Staff::auth($req); if ($a instanceof WP_REST_Response) { return $a; }
        $p = MZC_Api::body($req); $rev = isset($p['rev']) ? (int) $p['rev'] : 0; $e = self::rev_entity($rev);
        if (!isset(self::$kinds[$e])) { return MZC_Api::fail('این نسخه پیدا نشد.', 404); }
        $a = self::allowed($req, $e, 2); if ($a instanceof WP_REST_Response) { return $a; }
        $keys = array_diff(array_filter(isset($p['fields']) ? (array) $p['fields'] : array(), 'is_string'), self::hidden($a, $e));
        $r = self::pick($rev, $keys, $a['id'], isset($p['join']) && is_array($p['join']) ? $p['join'] : array(), !empty($p['clash'])); if (!is_array($r)) { return MZC_Api::fail($r, 422); }
        MZC_Api::log($a, 'pick', $r[0], $r[1], 'نسخهٔ ' . $rev);
        return MZC_Api::ok(array('entity' => $r[0], 'id' => $r[1]));
    }

    /* ---------- the plugin's own pages ---------- */

    /** On an edit page: takes the lock (and the first version of an old record). Returns '' when the page may save, else the notice that says who has it. */
    public static function admin_open($e, $id)
    {
        if (!$id) { return ''; }
        self::baseline($e, $id);
        $h = self::lock($e, $id, get_current_user_id());
        $ping = '<span class="mzc-lock" data-entity="' . esc_attr($e) . '" data-id="' . (int) $id . '" data-nonce="' . esc_attr(wp_create_nonce('mzc_lock')) . '" data-ajax="' . esc_url(admin_url('admin-ajax.php')) . '" hidden></span>';
        return $h ? '<div class="mzc-notice err mzc-locked">' . esc_html(self::busy_text($h)) . ' این صفحه فقط خواندنی است.</div>' : $ping;
    }

    /** The page renews its lock while it is open and lets it go when it is left (admin.js). */
    public static function ajax_lock()
    {
        check_ajax_referer('mzc_lock');
        $e = isset($_POST['entity']) ? sanitize_key($_POST['entity']) : ''; $id = isset($_POST['id']) ? (int) $_POST['id'] : 0;
        if (!isset(self::$kinds[$e]) || !current_user_can('manage_options') && !MZC_Staff::can(get_current_user_id(), self::$kinds[$e][2], 2)) { wp_send_json_error(null, 403); }
        if (!empty($_POST['release'])) { self::unlock($e, $id, get_current_user_id()); wp_send_json_success(); }
        $h = self::lock($e, $id, get_current_user_id());
        $h ? wp_send_json_error(array('message' => self::busy_text($h)), 423) : wp_send_json_success();
    }

    /** The versions of a record on its page, each with what changed and a button that puts it back. */
    public static function panel($e, $id)
    {
        $list = self::versions($e, $id, 50); if (!$list) { return ''; }
        $page = array('build' => 'mzc-builds', 'job' => 'mzc-jobs', 'invoice' => 'mzc-acc'); $acts = array('create' => 'ثبت', 'update' => 'ویرایش', 'status' => 'وضعیت', 'restore' => 'بازگشت', 'base' => 'نسخهٔ اولیه', 'final' => 'قطعی', 'void' => 'ابطال', 'pick' => 'انتخاب فیلد');
        $o = '<div class="mzc-panel"><header><h3>تاریخچهٔ تغییرات</h3></header><div class="body"><table class="mzc-table"><thead><tr><th>زمان</th><th>کاربر</th><th>کار</th><th>تغییرات</th><th></th></tr></thead><tbody>';
        foreach ($list as $v) {
            $ch = array(); foreach ($v['changes'] as $c) { $ch[] = '<b>' . esc_html($c[0]) . '</b>: ' . esc_html($c[1]) . ' ← ' . esc_html($c[2]); }
            $url = wp_nonce_url(admin_url('admin-post.php?action=mzc_rev_restore&rev=' . $v['id'] . '&page_back=' . $page[$e]), 'mzc_rev_restore');
            $o .= '<tr><td>' . esc_html(MZC_Crm::jtime(strtotime($v['at'] . ' UTC'))) . '</td><td>' . esc_html($v['who']) . '</td><td>' . esc_html(isset($acts[$v['action']]) ? $acts[$v['action']] : $v['action']) . '</td><td>' . ($ch ? implode('<br>', $ch) : '—') . '</td><td>'
                . (!$v['current'] ? '<a class="mzc-btn sm" href="' . esc_url($url) . '" onclick="return confirm(\'پرونده به همین نسخه برگردد؟ حالت فعلی هم به‌عنوان یک نسخه می‌ماند.\')">بازگشت به این نسخه</a>' : '<small>نسخهٔ فعلی</small>') . '</td></tr>';
        }
        return $o . '</tbody></table></div></div>';
    }

    public static function act_restore()
    {
        check_admin_referer('mzc_rev_restore');
        $page = isset($_GET['page_back']) ? sanitize_key($_GET['page_back']) : 'mzc-jobs'; $rev = isset($_GET['rev']) ? (int) $_GET['rev'] : 0;
        $db = MZC_Crm_Db::db(); $e = $db ? (string) $db->get_var($db->prepare('SELECT entity FROM `' . self::t('revisions') . '` WHERE id = %d', $rev)) : '';
        if (!isset(self::$kinds[$e]) || !current_user_can('manage_options') && !MZC_Staff::can(get_current_user_id(), self::$kinds[$e][2], 2)) { wp_die('اجازه این کار را ندارید.', '', array('response' => 403)); }
        $r = self::restore($rev, get_current_user_id());
        is_array($r) ? MZC_Admin::back($page, 'ok:پرونده به نسخهٔ انتخاب‌شده برگشت.', array('view' => $r[1])) : MZC_Admin::back($page, 'err:' . $r);
    }
}
