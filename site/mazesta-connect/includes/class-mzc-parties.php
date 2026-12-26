<?php
if (!defined('ABSPATH')) { exit; }

/**
 * One list of people and companies. A customer says which lists it belongs to (roles: customer, seller, warranty, payee) and keeps its bank accounts; the older `vendors` table
 * stays as the id the purchases, payments, cheques, shortages and shipments already hold, but every row of it now stands for one customer (vendors.customer_id) and takes its
 * name and phone from there. So "Avazhang" is one record: a customer, in the warranty and seller lists, with the accounts money may be paid into for us.
 */
final class MZC_Parties
{
    public static $roles = array('customer' => 'مشتری', 'seller' => 'فروشنده', 'warranty' => 'گارانتی و تعمیرگاه', 'payee' => 'دریافت پول به جای ما (صاحب حساب)');

    private static function t($n) { return MZC_Crm_Db::t($n); }

    /** The roles of a customer row; one with none set is an ordinary customer. */
    public static function roles_of($c)
    {
        $l = array_values(array_intersect(array_keys(self::$roles), array_filter(explode(',', isset($c['grps']) ? (string) $c['grps'] : ''))));
        return $l ?: array('customer');
    }

    /** The bank accounts of a customer: list of array(bank, no, holder, note). */
    public static function accounts_of($c)
    {
        $a = isset($c['accounts']) && is_string($c['accounts']) && $c['accounts'] !== '' ? json_decode($c['accounts'], true) : array();
        $out = array();
        foreach (is_array($a) ? $a : array() as $x) { if (is_array($x) && !empty($x['no'])) { $out[] = array('bank' => (string) (isset($x['bank']) ? $x['bank'] : ''), 'no' => (string) $x['no'], 'holder' => (string) (isset($x['holder']) ? $x['holder'] : ''), 'note' => (string) (isset($x['note']) ? $x['note'] : '')); } }
        return $out;
    }

    private static function clean_accounts($list)
    {
        $out = array();
        foreach (is_array($list) ? $list : array() as $x) {
            if (!is_array($x)) { continue; }
            $no = Mazesta_Connect::clip(isset($x['no']) ? (string) $x['no'] : '', 40); if ($no === '') { continue; }
            $out[] = array('bank' => Mazesta_Connect::clip(isset($x['bank']) ? (string) $x['bank'] : '', 60), 'no' => $no, 'holder' => Mazesta_Connect::clip(isset($x['holder']) ? (string) $x['holder'] : '', 80), 'note' => Mazesta_Connect::clip(isset($x['note']) ? (string) $x['note'] : '', 120));
            if (count($out) >= 20) { break; }
        }
        return $out;
    }

    /** Sets a customer's roles and accounts (either may be null: left as it is), and keeps the vendor row of a seller, warranty or payee in step. Returns '' or an error text. */
    public static function apply($cid, $roles, $accounts)
    {
        $db = MZC_Crm_Db::db(); if (!$db) { return MZC_Crm_Db::error(); }
        $set = array();
        if (is_array($roles)) {
            $r = array_values(array_intersect(array_keys(self::$roles), array_map('strval', $roles)));
            $set['grps'] = $r && $r !== array('customer') ? implode(',', $r) : null;
        }
        if (is_array($accounts)) { $a = self::clean_accounts($accounts); $set['accounts'] = $a ? wp_json_encode($a, JSON_UNESCAPED_UNICODE) : null; }
        if ($set && $db->update(self::t('customers'), $set, array('id' => (int) $cid)) === false) { return 'ذخیره نشد: ' . $db->last_error; }
        self::sync_vendor($cid);
        return '';
    }

    /** The vendor row standing for a customer (made when it has a role besides customer, or when $force), or 0. Its name and phone follow the customer. */
    public static function sync_vendor($cid, $force = false)
    {
        $db = MZC_Crm_Db::db(); $c = $db ? MZC_Crm::customer($cid) : null; if (!$c) { return 0; }
        $roles = self::roles_of($c); $other = array_diff($roles, array('customer'));
        $v = $db->get_row($db->prepare('SELECT * FROM `' . self::t('vendors') . '` WHERE customer_id = %d', (int) $cid), ARRAY_A);
        if (!$v && !$other && !$force) { return 0; }
        $phone = Mazesta_Connect::clip((string) ($c['mobile'] ?: $c['phone']), 60) ?: null; $name = Mazesta_Connect::clip((string) $c['name'], 120);
        $kind = in_array('warranty', $roles, true) && !in_array('seller', $roles, true) ? 'warranty' : 'supplier';
        if ($v) {
            $db->update(self::t('vendors'), array('name' => $name, 'phone' => $phone, 'kind' => $v['kind'] === 'repair' && $kind === 'warranty' ? 'repair' : $kind), array('id' => (int) $v['id']));
            return (int) $v['id'];
        }
        // a vendor of the same name that no customer owns yet is this one (its history stays on it)
        $same = $db->get_row($db->prepare('SELECT id FROM `' . self::t('vendors') . '` WHERE name = %s AND customer_id IS NULL LIMIT 1', $name), ARRAY_A);
        if ($same) { $db->update(self::t('vendors'), array('customer_id' => (int) $cid, 'phone' => $phone, 'kind' => $kind), array('id' => (int) $same['id'])); return (int) $same['id']; }
        return $db->insert(self::t('vendors'), array('name' => $name, 'kind' => $kind, 'phone' => $phone, 'customer_id' => (int) $cid)) ? (int) $db->insert_id : 0;
    }

    /** Makes sure a vendor row has its customer (found by name or by phone, else made), with the role its kind says. Returns the customer id or 0. */
    public static function link_vendor($vid)
    {
        $db = MZC_Crm_Db::db(); if (!$db) { return 0; }
        $v = $db->get_row($db->prepare('SELECT * FROM `' . self::t('vendors') . '` WHERE id = %d', (int) $vid), ARRAY_A); if (!$v) { return 0; }
        $role = $v['kind'] === 'supplier' ? 'seller' : 'warranty';
        if ($v['customer_id'] && ($c = MZC_Crm::customer((int) $v['customer_id']))) { return (int) $c['id']; }
        $c = $db->get_row($db->prepare('SELECT * FROM `' . self::t('customers') . '` WHERE name = %s ORDER BY id LIMIT 1', (string) $v['name']), ARRAY_A);
        $m = MZC_Crm::mobile((string) $v['phone']);
        if (!$c && $m !== '') { $c = MZC_Crm::customer_by_mobile($m); }
        if ($c) { $roles = self::roles_of($c); if (!in_array($role, $roles, true)) { $roles[] = $role; } $cid = (int) $c['id']; }
        else {
            $now = gmdate('Y-m-d H:i:s');
            if (!$db->insert(self::t('customers'), array('name' => (string) $v['name'], 'mobile' => $m !== '' ? $m : null, 'phone' => $m === '' && $v['phone'] ? (string) $v['phone'] : null, 'notes' => $v['notes'] ?: null, 'grp' => 'general', 'created' => $now, 'updated' => $now))) { return 0; }
            $cid = (int) $db->insert_id; $roles = array($role);
        }
        $db->update(self::t('vendors'), array('customer_id' => $cid), array('id' => (int) $vid));
        $db->update(self::t('customers'), array('grps' => implode(',', array_unique($roles))), array('id' => $cid));
        return $cid;
    }

    /** Schema 26: every vendor gets its customer, and a customer filed in the old "warranty" group gets the role and a vendor row. */
    public static function migrate($db)
    {
        foreach ((array) $db->get_col('SELECT id FROM `' . self::t('vendors') . '` WHERE customer_id IS NULL') as $vid) { self::link_vendor((int) $vid); }
        foreach ((array) $db->get_results('SELECT * FROM `' . self::t('customers') . "` WHERE grp = 'warranty' AND (grps IS NULL OR grps = '')", ARRAY_A) as $c) {
            $db->update(self::t('customers'), array('grps' => 'customer,warranty'), array('id' => (int) $c['id'])); self::sync_vendor((int) $c['id']);
        }
    }

    /** The vendor row of the one account holder (role payee) with exactly this name; 0 when there is none or more than one. */
    public static function payee_named($name)
    {
        $db = MZC_Crm_Db::db(); $name = trim((string) $name); if (!$db || $name === '') { return 0; }
        $ids = $db->get_col($db->prepare('SELECT v.id FROM `' . self::t('vendors') . '` v JOIN `' . self::t('customers') . "` c ON c.id = v.customer_id WHERE v.name = %s AND FIND_IN_SET('payee', c.grps)", $name));
        return count((array) $ids) === 1 ? (int) $ids[0] : 0;
    }

    /** The vendors a picker offers for a role (seller, warranty, payee; '' for all), with their customer's accounts. */
    public static function vendors($role = '')
    {
        $db = MZC_Crm_Db::db(); if (!$db) { return array(); }
        $rows = $db->get_results('SELECT v.*, c.grps AS c_grps, c.accounts AS c_accounts, (SELECT COUNT(*) FROM `' . self::t('purchases') . '` u WHERE u.vendor_id = v.id) AS purchases, (SELECT MAX(u.bought_at) FROM `' . self::t('purchases') . '` u WHERE u.vendor_id = v.id) AS last_at
            FROM `' . self::t('vendors') . '` v LEFT JOIN `' . self::t('customers') . '` c ON c.id = v.customer_id ORDER BY v.name', ARRAY_A) ?: array();
        $out = array();
        foreach ($rows as $v) {
            $roles = $v['customer_id'] ? self::roles_of(array('grps' => $v['c_grps'])) : array($v['kind'] === 'supplier' ? 'seller' : 'warranty');
            if ($role !== '' && !in_array($role, $roles, true)) { continue; }
            $v['roles'] = $roles; $v['accounts'] = self::accounts_of(array('accounts' => $v['c_accounts'])); $out[] = $v;
        }
        return $out;
    }
}
