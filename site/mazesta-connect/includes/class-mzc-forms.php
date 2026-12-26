<?php
if (!defined('ABSPATH')) { exit; }

/**
 * The print forms people draw in the staff program (its "فرم‌های چاپ" page): one row of `meta` per form, handed out with staff/config, so nobody asks for them separately.
 * A form is data only - rows of cells of blocks - and everything in it is checked here: known kinds and blocks, numbers in range, colours, small PNG/JPEG pictures. The program
 * writes its texts as text, never as HTML. A form holds no customer's data. Changing one needs the accounting area at edit level.
 */
final class MZC_Forms
{
    const MAX = 60, SIZE = 60000, TOTAL = 900000;   // a row of `meta` holds 64 KB, and every person's settings answer carries all of them
    private static $kinds = array('invoice', 'assembly', 'receipt', 'label', 'case', 'addr', 'payment', 'purchase', 'account', 'ship', 'product');
    private static $blocks = array('field', 'text', 'image', 'logo', 'line', 'space', 'qr', 'seller', 'party', 'items', 'totals', 'pays', 'notes', 'signs', 'lines');

    public static function boot() { add_action('rest_api_init', array(__CLASS__, 'routes')); }

    public static function routes()
    {
        foreach (array('/staff/forms' => 'save', '/staff/forms/delete' => 'delete') as $p => $f) { register_rest_route(Mazesta_Connect::NS, $p, array('methods' => 'POST', 'callback' => array(__CLASS__, 'rest_' . $f), 'permission_callback' => '__return_true')); }
    }

    /** Every form, by its number. */
    public static function all()
    {
        $db = MZC_Crm_Db::db(); $out = array(); if (!$db) { return $out; }
        foreach ((array) $db->get_col('SELECT v FROM `' . MZC_Crm_Db::t('meta') . "` WHERE k LIKE 'print:%' ORDER BY LENGTH(k), k") as $v) { $f = json_decode((string) $v, true); if (is_array($f) && isset($f['id'])) { $out[] = $f; } }
        return $out;
    }

    private static function text($v, $max) { return is_string($v) ? mb_substr((string) preg_replace('/[\x00-\x08\x0B-\x1F\x7F]/u', '', wp_check_invalid_utf8($v, true)), 0, $max) : ''; }
    private static function num($v, $min, $max, $def) { return is_numeric($v) ? round(min($max, max($min, (float) $v)), 2) : $def; }
    private static function color($v) { return is_string($v) && preg_match('/^(pc|#[0-9a-fA-F]{6})$/D', $v) ? $v : ''; }
    private static function key($v) { return is_string($v) && preg_match('/^[a-z][a-z0-9_]{0,29}$/D', $v) ? $v : ''; }
    private static function rows($v, $max) { return is_array($v) ? array_slice(array_values(array_filter($v, 'is_array')), 0, $max) : array(); }

    private static function block($b)
    {
        $t = isset($b['t']) && in_array($b['t'], self::$blocks, true) ? $b['t'] : ''; if ($t === '') { return null; }
        $o = array('t' => $t);
        if (isset($b['k']) && ($x = self::key($b['k'])) !== '') { $o['k'] = $x; }
        foreach (array('c', 'bg') as $k) { if (isset($b[$k]) && ($x = self::color($b[$k])) !== '') { $o[$k] = $x; } }
        foreach (array('label' => 120, 'text' => 3000) as $k => $max) { if (isset($b[$k]) && is_string($b[$k])) { $o[$k] = self::text($b[$k], $max); } }
        foreach (array('size' => array(0.5, 6), 'h' => array(0.2, 200)) as $k => $r) { if (isset($b[$k]) && is_numeric($b[$k])) { $o[$k] = self::num($b[$k], $r[0], $r[1], 1); } }
        foreach (array('b', 'bd', 'nolabel', 'stack', 'nopays', 'nosub') as $k) { if (!empty($b[$k])) { $o[$k] = 1; } }
        if (isset($b['a']) && in_array($b['a'], array('center', 'end'), true)) { $o['a'] = $b['a']; }
        if (isset($b['src']) && is_string($b['src']) && preg_match('~^data:image/(png|jpeg);base64,[A-Za-z0-9+/]+=*$~D', $b['src'])) { $o['src'] = $b['src']; }
        if (isset($b['cols'])) {
            $o['cols'] = array();
            foreach (self::rows($b['cols'], 12) as $c) {
                $k = self::key(isset($c['k']) ? $c['k'] : ''); if ($k === '') { continue; }
                $x = array('k' => $k); if (isset($c['label']) && is_string($c['label']) && $c['label'] !== '') { $x['label'] = self::text($c['label'], 60); }
                $o['cols'][] = $x;
            }
        }
        if (isset($b['names']) && is_array($b['names'])) { $o['names'] = array(); foreach (array_slice(array_values($b['names']), 0, 6) as $n) { $o['names'][] = self::text($n, 80); } }
        return $o;
    }

    /** The form as it is kept, or a sentence saying what is wrong with it. */
    public static function clean($f)
    {
        $name = trim(self::text(isset($f['name']) ? $f['name'] : '', 80)); if ($name === '') { return 'نام فرم خالی است.'; }
        if (!isset($f['kind']) || !in_array($f['kind'], self::$kinds, true)) { return 'این نوع فرم شناخته نشد.'; }
        $p = isset($f['page']) && is_array($f['page']) ? $f['page'] : array(); $page = array('paper' => isset($p['paper']) && in_array($p['paper'], array('A4', 'A5', 'custom'), true) ? $p['paper'] : 'A4');
        foreach (array('w' => array(20, 420, 70), 'h' => array(15, 420, 50), 'margin' => array(0, 30, 10), 'gap' => array(0, 15, 2.5), 'size' => array(5, 24, 10)) as $k => $r) { $page[$k] = self::num(isset($p[$k]) ? $p[$k] : null, $r[0], $r[1], $r[2]); }
        $color = self::color(isset($p['color']) ? $p['color'] : '');
        $page += array('land' => !empty($p['land']), 'fa' => !empty($p['fa']), 'font' => (string) preg_replace('/[^\p{L}\p{N} _.\-]/u', '', self::text(isset($p['font']) ? $p['font'] : '', 60)), 'color' => $color === '' || $color === 'pc' ? '#14533c' : $color);
        $rows = array(); $count = 0;
        foreach (self::rows(isset($f['rows']) ? $f['rows'] : null, 80) as $r) {
            $cells = array();
            foreach (self::rows(isset($r['cells']) ? $r['cells'] : null, 6) as $c) {
                $bs = array(); foreach (self::rows(isset($c['blocks']) ? $c['blocks'] : null, 40) as $b) { $x = self::block($b); if ($x) { $bs[] = $x; $count++; } }
                $cells[] = array('w' => self::num(isset($c['w']) ? $c['w'] : null, 3, 100, 50), 'blocks' => $bs);
            }
            if ($cells) { $rows[] = array('cells' => $cells); }
        }
        if (!$count) { return 'فرم خالی است؛ دست‌کم یک بخش در آن بگذارید.'; }
        $on = array_values(array_intersect(array('sale', 'proforma', 'return'), isset($f['on']) && is_array($f['on']) ? array_filter($f['on'], 'is_string') : array()));
        return array('name' => $name, 'kind' => $f['kind'], 'on' => $on, 'page' => $page, 'rows' => $rows);
    }

    /** One save at a time: the number of a new form and the check of the version read are only good inside this lock. */
    private static function alone($work)
    {
        $db = MZC_Crm_Db::db(); if (!$db) { return MZC_Api::fail('پایگاه داده در دسترس نیست.', 503); }
        $name = 'mzc_forms_' . md5(MZC_Crm_Db::t('meta'));
        if ((int) $db->get_var($db->prepare('SELECT GET_LOCK(%s, 8)', $name)) !== 1) { return MZC_Api::fail('یک فرم دیگر هم‌زمان در حال ذخیره است؛ دوباره بزنید.', 503); }
        try { return $work($db); } finally { $db->query($db->prepare('SELECT RELEASE_LOCK(%s)', $name)); }
    }

    private static function stored($db, $id) { $v = $db->get_var($db->prepare('SELECT v FROM `' . MZC_Crm_Db::t('meta') . '` WHERE k = %s', 'print:' . $id)); $f = is_string($v) ? json_decode($v, true) : null; return is_array($f) ? $f : null; }

    public static function rest_save($req)
    {
        $a = MZC_Staff::auth($req, 'accounting', 2); if ($a instanceof WP_REST_Response) { return $a; }
        $p = MZC_Api::body($req); $f = self::clean(isset($p['form']) && is_array($p['form']) ? $p['form'] : array()); if (is_string($f)) { return MZC_Api::fail($f); }
        $id = MZC_Api::n($p, 'id'); $was = isset($p['updated']) && is_string($p['updated']) ? $p['updated'] : '';
        return self::alone(function ($db) use ($a, $f, $id, $was) {
            $all = self::all(); $size = 0; $top = 0;
            foreach ($all as $x) { $top = max($top, (int) $x['id']); if ((int) $x['id'] !== $id) { $size += strlen(wp_json_encode($x, JSON_UNESCAPED_UNICODE)); } }
            if ($id) {
                $old = self::stored($db, $id); if (!$old) { return MZC_Api::fail('این فرم پاک شده است؛ می‌توانید آن را به‌عنوان فرم تازه ذخیره کنید.', 404); }
                if ($old['updated'] !== $was) { return MZC_Api::fail('این فرم را «' . $old['by'] . '» در این فاصله تغییر داده است.', 409, array('form' => $old)); }
            } elseif (count($all) >= self::MAX) { return MZC_Api::fail('بیشتر از ' . self::MAX . ' فرم نمی‌شود ساخت؛ فرم‌های بی‌استفاده را پاک کنید.'); }
            // the number of a deleted form is not given out again: a PC may still remember it as its last template
            $u = $a['user']; $f = array('id' => $id ?: max($top + 1, time())) + $f + array('updated' => uniqid('', true), 'by' => mb_substr($u->display_name !== '' ? $u->display_name : $u->user_login, 0, 80));
            $v = wp_json_encode($f, JSON_UNESCAPED_UNICODE);
            if (strlen($v) > self::SIZE) { return MZC_Api::fail('فرم بزرگ‌تر از اندازهٔ مجاز است؛ تصویرهایش را کوچک‌تر یا کمتر کنید.'); }
            if ($size + strlen($v) > self::TOTAL) { return MZC_Api::fail('جای فرم‌ها پر شده است؛ فرم‌های بی‌استفاده یا تصویردار را پاک کنید.'); }
            if ($db->query($db->prepare('REPLACE INTO `' . MZC_Crm_Db::t('meta') . '` (k, v) VALUES (%s, %s)', 'print:' . $f['id'], $v)) === false) { return MZC_Api::fail('فرم ذخیره نشد.', 500); }
            MZC_Api::log($a, $id ? 'update' : 'create', 'form', $f['id'], $f['name']);
            return MZC_Api::ok($f);
        });
    }

    public static function rest_delete($req)
    {
        $a = MZC_Staff::auth($req, 'accounting', 2); if ($a instanceof WP_REST_Response) { return $a; }
        $id = MZC_Api::n(MZC_Api::body($req), 'id');
        return self::alone(function ($db) use ($a, $id) {
            $old = self::stored($db, $id); if (!$old) { return MZC_Api::ok(array('id' => $id)); }
            if (!$db->query($db->prepare('DELETE FROM `' . MZC_Crm_Db::t('meta') . '` WHERE k = %s', 'print:' . $id))) { return MZC_Api::fail('فرم پاک نشد.', 500); }
            MZC_Api::log($a, 'delete', 'form', $id, (string) $old['name']); return MZC_Api::ok(array('id' => $id));
        });
    }
}
