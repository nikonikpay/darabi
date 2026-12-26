<?php
/**
 * One person's money on every side: what a customer pays into someone else's account for us stands in that person's account. Against a local WordPress only, never the live site: it writes records.
 *   php site/tests/party.php <local wordpress folder> <login of an accountant> <login of one who takes payments but does not see the accounting>
 */
$_SERVER['HTTP_HOST'] = '127.0.0.1'; $_SERVER['REQUEST_URI'] = '/'; require $argv[1] . '/wp-load.php';
if (!preg_match('~^https?://(127\.0\.0\.1|localhost)([:/]|$)~', home_url())) { exit("local sites only\n"); }
$uid = get_user_by('login', $argv[2])->ID; $tok = MZC_Staff::new_session($uid, 'party-test', 1); $bad = 0; $db = MZC_Crm_Db::db(); $t = array('MZC_Crm_Db', 't');
function ok($name, $v, $got = null) { global $bad; if (!$v) { $bad++; } echo $v ? 'ok   ' : 'FAIL ', $name, $v ? '' : ' ' . wp_json_encode($got, JSON_UNESCAPED_UNICODE), "\n"; }
function call($m, $path, $body = null)
{
    global $tok; $q = explode('?', $path, 2); $r = new WP_REST_Request($m, '/mazesta/v1/' . $q[0]); if (isset($q[1])) { parse_str($q[1], $a); $r->set_query_params($a); }
    $r->set_header('X-MZC-Token', $tok); $_SERVER['HTTP_X_MZC_TOKEN'] = $tok; if ($body !== null) { $r->set_header('Content-Type', 'application/json'); $r->set_body(wp_json_encode($body)); }
    $x = rest_do_request($r); $d = json_decode(wp_json_encode($x->get_data()), true); if ($x->get_status() >= 300) { ok("$m $path " . $x->get_status(), false, $d); } return $d;
}
$n = random_int(1000000, 9999999); $S = 25321200;
$person = function ($name, $k, $roles) use ($n) { return call('POST', 'staff/customers', array('name' => "$name $n", 'mobile' => '0913' . substr((string) ($n + $k), -7), 'roles' => $roles))['id']; };
$payer = $person('پرداخت‌کننده', 1, array('customer')); $holder = $person('صاحب حساب', 2, array('warranty', 'payee')); $vid = MZC_Acc::vendors_of($holder)[0];
$acc = function ($id) { $r = call('GET', "staff/customers/$id/account"); ok('  what is open adds up to the balance', $r['open']['owes_total'] - $r['open']['owed_total'] === $r['balance'], $r['open']); return $r; };
$x = $acc($holder); ok('nothing yet', $x['balance'] === 0 && $x['received'] === array('count' => 0, 'total' => 0, 'items' => array()), $x);

$pay = call('POST', 'staff/payments', array('direction' => 'in', 'amount' => $S, 'method' => 'transfer', 'customer_id' => $payer, 'via_id' => $vid, 'via_account' => '32131321', 'tx' => '21321321321', 'at' => '2026-12-25', 'confirmed' => 0));
$x = $acc($holder); $g = $x['received'];
ok('the holder owes us that sum', $x['balance'] === $S && count($x['ledger']) === 1 && $x['ledger'][0]['debit'] === $S, $x['ledger']);
ok('how many, how much, from whom and how', $g['count'] === 1 && $g['total'] === $S && $g['items'][0]['customer_id'] === $payer && $g['items'][0]['via_account'] === '32131321' && $g['items'][0]['tx'] === '21321321321' && $g['items'][0]['method'] === 'transfer' && !$g['items'][0]['confirmed'], $g);
ok('the row says it is not confirmed', strpos($x['ledger'][0]['text'], 'تأییدنشده') !== false && strpos($x['ledger'][0]['text'], '32131321') !== false, $x['ledger'][0]);
ok('the payer is credited, and holds nothing', $acc($payer)['balance'] === -$S && $acc($payer)['received']['count'] === 0);
ok('found by the holder\'s name', array_column(call('GET', 'staff/payments?q=' . rawurlencode("صاحب حساب $n"))['items'], 'id') === array($pay['id']));
ok('among those who owe', in_array($holder, array_column(MZC_Acc::debtors(5000), 'customer_id'), true));
ok('the customer\'s own page is as it was', MZC_Acc::portal_payments($holder)['balance'] === 0 && !MZC_Acc::portal_payments($holder)['rows']);

ok('a cheque never goes to someone else\'s account (it could bounce there unseen)', is_string(MZC_Acc::save_payment(0, array('direction' => 'in', 'amount' => 5, 'method' => 'cheque', 'customer_id' => $payer, 'via_id' => $vid, 'cheque' => array('no' => '1', 'due_at' => '2026-12-30')), $uid)));

// what we bought from them and paid them is set off against it
$db->insert($t('purchases'), array('vendor_id' => $vid, 'invoice_no' => "P$n", 'bought_at' => '2026-12-25', 'created' => gmdate('Y-m-d H:i:s'), 'updated' => gmdate('Y-m-d H:i:s'))); $pu = (int) $db->insert_id;
$db->insert($t('purchase_items'), array('purchase_id' => $pu, 'product_id' => 0, 'qty' => 2, 'unit_cost' => 20000000)); ok('a purchase is written', $pu && $db->insert_id, $db->last_error);
$x = $acc($holder); ok('a purchase: we owe the rest', $x['balance'] === $S - 40000000, $x['ledger']);
$out = call('POST', 'staff/payments', array('direction' => 'out', 'amount' => 14678800, 'method' => 'cash', 'vendor_id' => $vid, 'at' => '2026-12-26')); $x = $acc($holder); ok('paid: settled, and in the list', $x['balance'] === 0 && in_array($out['id'], array_column($x['payments'], 'id'), true), $x['balance']);
$q = call('POST', 'staff/payments', array('direction' => 'out', 'amount' => 777, 'method' => 'cheque', 'vendor_id' => $vid, 'at' => '2026-12-26', 'cheque' => array('no' => "C$n", 'due_at' => '2026-12-30')));
MZC_Acc::save_cheque($q['cheque']['id'], array('status' => 'bounced'), $uid); $x = $acc($holder);
ok('a bounced cheque is listed, not counted', $x['balance'] === 0 && count($x['cheques']) === 1 && count(array_filter($x['ledger'], function ($r) { return !empty($r['dead']); })) === 1, $x['balance']);
// the same person twice among the vendors; and a person who pays into their own account
$db->insert($t('vendors'), array('name' => "دوم $n", 'kind' => 'supplier', 'customer_id' => $holder)); $v2 = (int) $db->insert_id;
call('POST', 'staff/payments', array('direction' => 'in', 'amount' => 1000, 'method' => 'card', 'customer_id' => $payer, 'via_id' => $v2)); $x = $acc($holder); ok('both of the person\'s vendor rows count', $x['received']['count'] === 2 && $x['received']['total'] === $S + 1000 && $x['balance'] === 1000, $x['received']);
call('POST', 'staff/payments', array('direction' => 'in', 'amount' => 500, 'method' => 'card', 'customer_id' => $holder, 'via_id' => $vid)); ok('into their own account: nothing changes hands', $acc($holder)['balance'] === 1000);
// moved to another holder, then removed
$h2 = $person('صاحب دیگر', 3, array('payee')); call('POST', 'staff/payments', array('id' => $pay['id'], 'via_id' => MZC_Acc::vendors_of($h2)[0]));
ok('corrected to another person: it moves', $acc($h2)['balance'] === $S && $acc($holder)['balance'] === 1000 - $S); call('POST', 'staff/payments/delete', array('id' => $pay['id'])); ok('removed: gone from both', $acc($h2)['balance'] === 0 && $acc($payer)['balance'] === -1000);
// someone who only takes payments sees the customer side alone
$tok = MZC_Staff::new_session(get_user_by('login', $argv[3])->ID, 'party-test', 1); $x = $acc($holder);
ok('without the accounting: no other side, no other names', !isset($x['received']) && $x['balance'] === -500 && count($x['ledger']) === 1 && count($x['payments']) === 1 && !$x['cheques'], $x);
echo $bad ? "$bad FAILED\n" : "all ok\n";
