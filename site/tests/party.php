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
// a service in the customer's account: its cost once it is finished, its payments from the day they are paid, both after the discount
$cust = $person('مشتری سرویس', 4, array('customer')); $h3 = $person('حساب سرویس', 5, array('payee')); $v3 = MZC_Acc::vendors_of($h3)[0]; $day = '2026-12-20';
$bal = function ($id) use ($acc) { return $acc($id)['balance']; }; $books = function () { $b = 0; foreach (MZC_Ledger::entries('2000-01-01', '2100-01-01') as $e) { ok_quiet(MZC_Ledger::balanced($e['lines']), $e); foreach ($e['lines'] as $l) { if ($l[0] === '1100') { $b += $l[1] - $l[2]; } } } return $b; };
function ok_quiet($v, $e) { if (!$v) { ok('an entry balances', false, $e); } }
$job = array('customer_id' => $cust, 'device_type' => 'system', 'status' => 'received', 'received_at' => $day, 'labor_price' => 1000000, 'discount' => 200000, 'parts' => array(array('name' => 'رم', 'qty' => 2, 'unit_price' => 500000)), 'pays' => array(array('amount' => 300000, 'account' => 'صندوق', 'tx' => 'A1', 'paid_at' => $day, 'via_id' => 0)));
$j = call('POST', 'staff/jobs', $job); $id = $j['id']; $x = $acc($cust); ok('a deposit counts before the service is finished, its cost not yet', $x['balance'] === -300000 && count(array_filter($x['ledger'], function ($r) { return !empty($r['dead']) && !$r['debit']; })) === 1, $x['ledger']);
$save = function ($o) use ($id) { $j = call('GET', "staff/jobs/$id"); return call('POST', 'staff/jobs', $o + array('id' => $id, 'updated' => $j['updated'], 'customer_id' => $j['customer_id'], 'device_type' => 'system', 'status' => $j['status'], 'received_at' => $j['received_at'], 'labor_price' => $j['labor_price'], 'discount' => $j['discount'], 'parts' => $j['parts'], 'pays' => $j['pays'])); };
$save(array('status' => 'ready')); $x = $acc($cust); $row = array_values(array_filter($x['ledger'], function ($r) { return $r['debit'] > 0; }));
ok('finished: parts + labor - discount is owed, less the deposit', $x['balance'] === 1500000 && count($row) === 1 && $row[0]['debit'] === 1800000 && strpos($row[0]['text'], 'تخفیف') !== false, $x['ledger']);
$pays = call('GET', "staff/jobs/$id")['pays']; $save(array('pays' => array_merge($pays, array(array('amount' => 1500000, 'account' => 'بانک', 'tx' => 'A2', 'paid_at' => '2026-12-22', 'via_id' => 0))))); ok('the rest is paid: settled', $bal($cust) === 0);
$pays = call('GET', "staff/jobs/$id")['pays']; $was = array_column(call('GET', 'staff/acc/summary')['accounts'], 'balance', 'account');
$save(array('pays' => array_merge($pays, array(array('amount' => 70000, 'account' => 'بانک', 'tx' => 'A3', 'paid_at' => '2026-12-23', 'via_id' => $v3))))); $y = $acc($h3);
ok('paid too much, into someone else\'s account: owed to the customer, and owed by the holder', $bal($cust) === -70000 && $y['balance'] === 70000 && $y['received']['count'] === 1 && $y['received']['items'][0]['job_id'] === $id && $y['received']['items'][0]['customer_id'] === $cust, $y);
$now = array_column(call('GET', 'staff/acc/summary')['accounts'], 'balance', 'account'); ok('  none of our own accounts grew', $was == $now, array($was, $now));
$old = array_map(function ($p) { unset($p['via_id'], $p['paid_at']); return $p; }, call('GET', "staff/jobs/$id")['pays']); $save(array('pays' => $old)); $z = call('GET', "staff/jobs/$id")['pays'];
ok('a program that knows neither the day nor the person leaves both', array_column($z, 'paid_at') === array($day, '2026-12-22', '2026-12-23') && $z[2]['via_id'] === $v3 && $bal($h3) === 70000, $z);
$save(array('pays' => array_merge($old, array(array('amount' => 5, 'holder' => "حساب سرویس $n"))))); ok('a typed name that is one holder\'s is linked to them', $bal($h3) === 70005); $save(array('pays' => $old));
$save(array('discount' => 9000000)); ok('a discount larger than the bill: nothing owed, never less than nothing', call('GET', "staff/jobs/$id")['total'] === 0 && $bal($cust) === -1870000, $acc($cust)['ledger']);
$save(array('discount' => 0)); ok('no discount: the full price', $bal($cust) === 2000000 - 1870000);
$two = call('POST', 'staff/jobs', array('status' => 'received', 'pays' => array(array('amount' => 40000, 'account' => 'صندوق', 'paid_at' => $day, 'via_id' => 0))) + $job); $u = call('GET', 'staff/jobs/' . $two['id']); call('POST', 'staff/jobs', array('id' => $u['id'], 'updated' => $u['updated'], 'status' => 'cancelled') + array_intersect_key($u, array_flip(array('customer_id', 'device_type', 'received_at', 'labor_price', 'discount', 'parts', 'pays'))));
ok('a cancelled service: no cost, its money is still the customer\'s', $bal($cust) === 130000 - 40000, $acc($cust)['ledger']);
// an invoice in the customer's account: a draft is listed, a final one is owed after its discount, and money counts on the invoice it is for
$bc = $person('مشتری فاکتور', 6, array('customer')); $inv = function ($o = array()) use ($bc) { return call('POST', 'staff/invoices', $o + array('kind' => 'sale', 'customer_id' => $bc, 'at' => '2026-12-20', 'discount' => 100000, 'items' => array(array('category' => 'سایر', 'name' => 'کالای آزمایش', 'qty' => 1, 'unit_price' => 1100000)))); };
$fin = function ($v) { return call('POST', 'staff/invoices/finalize', array('id' => $v['id'], 'updated' => $v['updated'])); }; $see = function ($id) { $v = call('GET', "staff/invoices/$id"); return array($v['paid'], $v['remaining']); }; $bill = function ($id, $x) { return array_values(array_filter($x['invoices'], function ($v) use ($id) { return $v['id'] === $id; }))[0]; };
$get = function ($o) use ($bc) { return call('POST', 'staff/payments', $o + array('direction' => 'in', 'amount' => 400000, 'method' => 'cash', 'customer_id' => $bc, 'at' => '2026-12-21')); };
$a1 = $inv(); $x = $acc($bc); ok('a draft invoice is listed in the account, not counted', $x['balance'] === 0 && count($x['ledger']) === 1 && !empty($x['ledger'][0]['dead']) && $x['ledger'][0]['id'] === $a1['id'] && !$x['open']['owes'], $x['ledger']);
$fin($a1); $x = $acc($bc); ok('final: owed after its discount, once', $x['balance'] === 1000000 && count($x['ledger']) === 1 && strpos($x['ledger'][0]['text'], 'تخفیف') !== false && $bill($a1['id'], $x)['discount'] === 100000, $x['ledger']);
$dep = $get(array()); $x = $acc($bc); ok('a deposit without an invoice: the account falls, the invoice is still open', $x['balance'] === 600000 && $see($a1['id']) === array(0, 1000000), $x['open']);
$get(array('id' => $dep['id'], 'invoice_id' => $a1['id'])); $x = $acc($bc); ok('tied to its invoice: same account, the invoice is part paid', $x['balance'] === 600000 && $see($a1['id']) === array(400000, 600000) && $bill($a1['id'], $x)['paid'] === 400000 && count($x['open']['owes']) === 1 && $x['open']['owes'][0]['left'] === 600000, $x['open']);
$b1 = $inv(array('discount' => 0)); $fin($b1); $get(array('id' => $dep['id'], 'invoice_id' => $b1['id'])); ok('moved to another invoice: both are right', $see($a1['id']) === array(0, 1000000) && $see($b1['id']) === array(400000, 700000) && $bal($bc) === 1700000);
$held = $get(array('amount' => 1050000, 'method' => 'transfer', 'via_id' => $v3, 'via_account' => '99', 'tx' => "T$n", 'invoice_id' => $a1['id'])); $v = call('GET', 'staff/invoices/' . $a1['id']);
ok('paid too much, into someone else\'s account: the invoice says how much, whose and the number', $v['remaining'] === -50000 && $v['payments'][0]['via_name'] === "حساب سرویس $n" && $v['payments'][0]['tx'] === "T$n" && $v['payments'][0]['invoice_no'] === $v['no'] && $v['payments'][0]['customer_name'] !== '' && $bal($bc) === 650000 && $bal($h3) === 70000 + 1050000, $v['payments']);
call('POST', 'staff/payments/delete', array('id' => $dep['id'])); ok('the payment removed: its invoice is open again', $see($b1['id']) === array(0, 1100000) && $bal($bc) === 1050000);
$r1 = $inv(array('kind' => 'return', 'discount' => 0)); $fin($r1); ok('a return: we owe it', $see($r1['id']) === array(0, 1100000) && $bal($bc) === -50000); $get(array('direction' => 'out', 'amount' => 1100000, 'invoice_id' => $r1['id'])); ok('given back: the return is settled', $see($r1['id']) === array(1100000, 0) && $bal($bc) === 1050000, $see($r1['id']));
$get(array('amount' => 100000, 'invoice_id' => $b1['id'])); $u = call('GET', 'staff/invoices/' . $b1['id']); call('POST', 'staff/invoices/void', array('id' => $u['id'], 'updated' => $u['updated'], 'reason' => 'آزمایش')); $x = $acc($bc); ok('a void invoice: no debt, its money is still the customer\'s', $x['balance'] === -150000 && count(array_filter($x['ledger'], function ($r) { return strpos($r['text'], 'باطل شده') !== false; })) === 1, $x['ledger']);
$pi = MZC_Acc::portal_invoices($bc); $dr = $inv(); $x = $acc($bc); ok('the customer\'s own page: final documents only, what was paid on each, no draft', count($pi) === 2 && MZC_Acc::portal_invoices($bc) === $pi && array_sum(array_column($pi, 'paid')) === 1050000 + 1100000 && MZC_Acc::portal_payments($bc)['balance'] === $x['balance'] && strpos(json_encode(MZC_Acc::portal_payments($bc), JSON_UNESCAPED_UNICODE), 'پیش‌نویس') === false && count(array_filter($x['ledger'], function ($r) use ($dr) { return $r['id'] === $dr['id'] && !empty($r['dead']); })) === 1, $pi);
ok('the settle words', MZC_Acc::settle(MZC_Acc::invoice($a1['id']))[1] === 'info' && MZC_Acc::settle(MZC_Acc::invoice($r1['id'])) === array('تسویه', 'ok') && MZC_Acc::settle(MZC_Acc::invoice($b1['id'])) === null);
$sum = 0; foreach ($db->get_col('SELECT id FROM `' . $t('customers') . '`') as $c) { $l = MZC_Acc::ledger((int) $c); $l = isset($l['balance']) ? $l['balance'] : 0; $sum += (int) $l; } $bk = $books(); ok('the books\' receivables are the sum of the customers\' accounts', $bk === $sum, array($bk, $sum));
$deb = array_column(MZC_Acc::debtors(5000), 'balance', 'customer_id'); ok('the debtors\' list says the same', (int) $deb[$cust] === 90000 && (int) $deb[$h3] === 70000 + 1050000, array(isset($deb[$cust]) ? $deb[$cust] : null, isset($deb[$h3]) ? $deb[$h3] : null));

// someone who only takes payments sees the customer side alone
$tok = MZC_Staff::new_session(get_user_by('login', $argv[3])->ID, 'party-test', 1); $x = $acc($holder);
ok('without the accounting: no other side, no other names', !isset($x['received']) && $x['balance'] === -500 && count($x['ledger']) === 1 && count($x['payments']) === 1 && !$x['cheques'], $x);
echo $bad ? "$bad FAILED\n" : "all ok\n";
