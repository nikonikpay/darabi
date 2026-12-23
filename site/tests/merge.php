<?php
/**
 * Two people change one record without a line: what the site makes of it (MZC_Rev). Against a local WordPress only, never the live site: it writes customers, jobs, builds, invoices.
 *   php site/tests/merge.php <local wordpress folder> <login 1> <login 2>       (both may edit customers, builds, jobs; the first also the accounting)
 */
$_SERVER['HTTP_HOST'] = '127.0.0.1'; $_SERVER['REQUEST_URI'] = '/'; require $argv[1] . '/wp-load.php';
if (!preg_match('~^https?://(127\.0\.0\.1|localhost)([:/]|$)~', home_url())) { exit("local sites only\n"); }
$tok = array(); foreach (array('A' => $argv[2], 'B' => $argv[3]) as $k => $l) { $tok[$k] = MZC_Staff::new_session(get_user_by('login', $l)->ID, 'merge-test', 1); }
$bad = 0; $flag = ''; $db = MZC_Crm_Db::db();
function ok($name, $v, $got = null) { global $bad; if (!$v) { $bad++; } echo $v ? 'ok   ' : 'FAIL ', $name, $v ? '' : ' ' . wp_json_encode($got, JSON_UNESCAPED_UNICODE), "\n"; }
function call($who, $m, $path, $body = null, $want = 0)
{
    global $tok, $flag; $q = explode('?', $path, 2); $r = new WP_REST_Request($m, '/mazesta/v1/' . $q[0]); if (isset($q[1])) { parse_str($q[1], $a); $r->set_query_params($a); }
    $r->set_header('X-MZC-Token', $tok[$who]); $_SERVER['HTTP_X_MZC_TOKEN'] = $tok[$who]; if ($body !== null) { $r->set_header('Content-Type', 'application/json'); $r->set_body(wp_json_encode($body)); }
    $x = rest_do_request($r); $flag = MZC_Rev::$flag; MZC_Rev::$flag = ''; $d = json_decode(wp_json_encode($x->get_data()), true);
    if ($want ? $x->get_status() !== $want : $x->get_status() >= 300) { ok("$m $path " . $x->get_status(), false, $d); } return $d;
}
/** An offline save: the whole form as the person had it, with their changes, pressed $ago seconds back. */
function off($who, $path, $form, $change, $ago) { return call($who, 'POST', $path, array_merge($form, $change, array('offline_at' => gmdate('Y-m-d\TH:i:s\Z', time() - $ago)))); }
function open_clashes($e, $id) { return array_values(array_filter(MZC_Rev::clashes(1000), function ($c) use ($e, $id) { return $c['entity'] === $e && $c['id'] === (int) $id; })); }
function later() { }   // no pause on purpose: the records' stamps count whole seconds, and changes within one must be told apart
$n = (string) random_int(1000000, 9999999); $mob = '0913' . $n;
$cust = function ($k) use ($mob) { $c = call('A', 'POST', 'staff/customers', array('name' => 'ادغام ' . $k, 'mobile' => substr($mob, 0, 9) . sprintf('%02d', $k), 'address' => 'نشانی', 'notes' => '')); later(); return array('id' => $c['id'], 'updated' => $c['updated'], 'name' => $c['name'], 'mobile' => $c['mobile'], 'phone' => '', 'address' => 'نشانی', 'notes' => ''); };

// each another field; the later one had the first one's field empty
$f = $cust(1); off('A', 'staff/customers', $f, array('phone' => '02188'), 60); $x = off('B', 'staff/customers', $f, array('notes' => 'از همکار'), 30);
ok('two fields: both stay', $x['phone'] === '02188' && $x['notes'] === 'از همکار' && $flag === 'merge', array($x, $flag)); ok('and nothing waits for a decision', !open_clashes('customer', $f['id']));
$h = call('A', 'GET', 'staff/revisions?entity=customer&id=' . $f['id'])['items']; ok('both are in the history with their names', count(array_unique(array_column($h, 'who'))) === 2 && array_column(array_filter($h, function ($v) { return $v['current']; }), 'who') === array($argv[3]), $h);
// the older save arrives last
$f = $cust(2); off('B', 'staff/customers', $f, array('notes' => 'دیرتر'), 30); $x = off('A', 'staff/customers', $f, array('phone' => '02199'), 60); ok('the older one last: both stay', $x['phone'] === '02199' && $x['notes'] === 'دیرتر', $x);
// emptied on purpose
$f = $cust(3); off('A', 'staff/customers', $f, array('address' => ''), 60); $x = off('B', 'staff/customers', $f, array('phone' => '021'), 30); ok('a box emptied on purpose stays empty', $x['address'] === '' && $x['phone'] === '021', $x);
// the same field, both orders of arrival
foreach (array(array('A', 60, 'B', 30, 'apply'), array('B', 30, 'A', 60, 'side')) as $i => $o) {
    $f = $cust(4 + $i); $t = array('A' => 'متن اول', 'B' => 'متن دوم'); off($o[0], 'staff/customers', $f, array('notes' => $t[$o[0]], 'phone' => $o[0] === 'A' ? '111' : ''), $o[1]); $x = off($o[2], 'staff/customers', $f, array('notes' => $t[$o[2]], 'phone' => $o[2] === 'A' ? '111' : ''), $o[3]);
    ok('same field, order ' . $o[0] . $o[2] . ': the later stands, the other field stays', $x['notes'] === 'متن دوم' && $x['phone'] === '111' && $flag === $o[4], array($x, $flag));
    $c = open_clashes('customer', $f['id']); ok('only that field waits, with the text that lost', count($c) === 1 && array_column($c[0]['fields'], 'key') === array('notes') && $c[0]['fields'][0]['theirs'] === 'متن اول' && $c[0]['fields'][0]['text'] && $c[0]['who'] !== $c[0]['now_who'], $c);
    $way = $i ? 'before' : 'after'; call('A', 'POST', 'staff/revisions/pick', array('rev' => $c[0]['rev'], 'fields' => array('notes'), 'join' => array('notes' => $way), 'clash' => true)); $x = call('A', 'GET', 'staff/customers/' . $f['id'])['customer'];
    ok("both texts, $way", $x['notes'] === ($i ? "متن اول\nمتن دوم" : "متن دوم\nمتن اول") && $x['phone'] === '111' && !open_clashes('customer', $f['id']), $x);
}
$f = $cust(6); off('A', 'staff/customers', $f, array('notes' => str_repeat('الف', 1200)), 60); off('B', 'staff/customers', $f, array('notes' => str_repeat('ب', 3000)), 30); $c = open_clashes('customer', $f['id']);
$e = call('A', 'POST', 'staff/revisions/pick', array('rev' => $c[0]['rev'], 'fields' => array('notes'), 'join' => array('notes' => 'after'), 'clash' => true), 422); ok('too long together is refused with the reason', strpos($e['error'], '4000') !== false, $e);
// one person's own saves
$f = $cust(7); off('A', 'staff/customers', $f, array('notes' => 'یک'), 60); $x = off('A', 'staff/customers', $f, array('notes' => 'دو'), 30); ok('own second change stands, no clash', $x['notes'] === 'دو' && $flag === '' && !open_clashes('customer', $f['id']), array($x, $flag));
$f = $cust(8); off('A', 'staff/customers', $f, array('notes' => 'یک'), 60); $x = off('A', 'staff/customers', $f, array('notes' => ''), 30); ok('own change taken back', $x['notes'] === '', $x);
// a record changed by a page that keeps no version
$f = $cust(9); $db->update('mz_customers', array('phone' => '777', 'updated' => gmdate('Y-m-d H:i:s')), array('id' => $f['id'])); $x = off('B', 'staff/customers', $f, array('notes' => 'n'), 5); ok('a change that left no version is not lost', $x['phone'] === '777' && $x['notes'] === 'n', $x);
// the one who read it between two changes of the same second is seen to be behind (three in a row: at least two fall in one second)
$f = $cust(11); $x = call('A', 'POST', 'staff/customers', array('phone' => '1') + $f); $g = array('updated' => $x['updated'], 'phone' => '1') + $f; $x = call('B', 'POST', 'staff/customers', array('address' => 'تازه') + $g);
ok('each save has its own stamp', $x['updated'] > $g['updated'] && $g['updated'] > $f['updated'], array($f['updated'], $g['updated'], $x['updated'])); $x = off('A', 'staff/customers', $g, array('notes' => 'z'), 5); ok('same second: nothing is written over', $x['address'] === 'تازه' && $x['phone'] === '1' && $x['notes'] === 'z', $x);
call('A', 'POST', 'staff/customers', array('phone' => '2') + $g, 409);
// online it is still refused
call('A', 'POST', 'staff/customers', array('phone' => '1') + $f, 409);

// a job: a status and what follows from it, lists row by row
$f0 = $cust(10); $j = call('A', 'POST', 'staff/jobs', array('customer_id' => $f0['id'], 'device' => 'لپ‌تاپ', 'device_type' => 'laptop', 'complaint' => 'روشن نمی‌شود', 'status' => 'received', 'received_at' => '2026-12-02', 'checks' => array('recv' => array('bag'), 'check' => array(), 'note' => ''), 'parts' => array(array('name' => 'رم', 'qty' => 1, 'unit_price' => '100')))); later();
$jf = array('id' => $j['id'], 'updated' => $j['updated'], 'device' => 'لپ‌تاپ', 'complaint' => 'روشن نمی‌شود', 'status' => 'received', 'closed_at' => '', 'notes' => '', 'checks' => array('recv' => array('bag'), 'check' => array(), 'note' => ''));
off('A', 'staff/jobs', $jf, array('status' => 'delivered', 'checks' => array('recv' => array('bag', 'charger'), 'check' => array('usb'), 'note' => ''), 'parts' => array(array('name' => 'رم', 'qty' => 1, 'unit_price' => '100', 'serial' => 'S1'), array('name' => 'فن', 'qty' => 1, 'unit_price' => '50'))), 60);
$x = off('B', 'staff/jobs', $jf, array('notes' => 'یادداشت', 'checks' => array('recv' => array('bag'), 'check' => array('audio'), 'note' => 'ن'), 'parts' => array(array('name' => 'رم', 'qty' => 2, 'unit_price' => '100'))), 30); $r = $db->get_row('SELECT * FROM mz_jobs WHERE id = ' . (int) $j['id'], ARRAY_A);
ok('job: delivered stays, with its date and mark', $r['status'] === 'delivered' && $r['closed_at'] && (int) $r['service_done'] === 1 && $r['notes'] === 'یادداشت', $r); ok('the answer is the merged record', $x['status'] === 'delivered', $x['status']);
ok('ticks of both', MZC_Crm::checks_out($r['checks']) === array('recv' => array('charger', 'bag'), 'check' => array('usb', 'audio'), 'note' => 'ن'), $r['checks']);
$ps = $db->get_results('SELECT name, qty, serial FROM mz_job_parts WHERE job_id = ' . (int) $j['id'] . ' ORDER BY id', ARRAY_A); ok('rows of both, a row changed by both keeps both changes', $ps == array(array('name' => 'رم', 'qty' => 2, 'serial' => 'S1'), array('name' => 'فن', 'qty' => 1, 'serial' => null)), $ps); ok('job: no clash', !open_clashes('job', $j['id']));

// a computer
$b = call('A', 'POST', 'staff/builds', array('customer_id' => $f0['id'], 'invoice_no' => 'M' . $n, 'status' => 'testing', 'device_type' => 'system', 'parts' => array(array('category' => 'cpu', 'model' => 'C' . $n), array('category' => 'ram', 'model' => 'R'), array('category' => 'ram', 'model' => 'R')))); later();
$bp = array(array('category' => 'cpu', 'model' => 'C' . $n), array('category' => 'ram', 'model' => 'R'), array('category' => 'ram', 'model' => 'R')); $bf = array('id' => $b['id'], 'updated' => $b['updated'], 'invoice_no' => 'M' . $n, 'status' => $b['status'], 'device_type' => 'system', 'notes' => '');   // (a workflow may have set the first status)
$p1 = $bp; $p1[2]['serial'] = 'SR2-' . $n; $p1[] = array('category' => 'gpu', 'model' => 'G' . $n); $p2 = $bp; $p2[0]['qc'] = 1;
off('A', 'staff/builds', $bf, array('parts' => $p1, 'status' => 'delivered'), 60); $x = off('B', 'staff/builds', $bf, array('parts' => $p2), 30); $r = $db->get_row('SELECT * FROM mz_builds WHERE id = ' . (int) $b['id'], ARRAY_A); $ps = $db->get_results('SELECT model, serial, qc FROM mz_build_parts WHERE build_id = ' . (int) $b['id'] . ' ORDER BY id', ARRAY_A);
ok('computer: parts, name and state of both', count($ps) === 4 && (int) $ps[0]['qc'] === 1 && $ps[2]['serial'] === 'SR2-' . $n && $r['title'] === 'سیستم G' . $n && $r['status'] === 'delivered' && (int) $r['delivered'] === 1, array($r['title'], $r['status'], $r['delivered'], $ps));

// an invoice's money follows its merged rows
$v = call('A', 'POST', 'staff/invoices', array('kind' => 'sale', 'customer_id' => $f0['id'], 'tax_pct' => '0', 'discount' => '0', 'items' => array(array('name' => 'الف', 'qty' => 1, 'unit_price' => 1000)))); later(); $vf = array('id' => $v['id'], 'updated' => $v['updated']); $B = get_user_by('login', $argv[2])->ID;
off('A', 'staff/invoices', $vf, array('discount' => '100'), 60); $db->query("UPDATE mz_revisions SET user_id = 99999, who = 'دیگری' WHERE entity = 'invoice' AND entity_id = " . (int) $v['id']);
$x = off('A', 'staff/invoices', $vf, array('discount' => '0', 'items' => array(array('name' => 'الف', 'qty' => 2, 'unit_price' => 1000), array('name' => 'ب', 'qty' => 1, 'unit_price' => 500))), 30); ok('invoice total worked out again', (int) $x['total'] === 2400 && (int) $x['discount'] === 100, array($x['total'], $x['discount']));

// a shortage: a form sent back with the old status is not an answer
$s = call('A', 'POST', 'staff/shortages', array('name' => 'قطعهٔ ' . $n, 'qty' => 1)); later(); $sf = array('id' => $s['id'], 'updated' => $s['updated'], 'status' => 'open', 'ans_note' => '', 'name' => $s['name'], 'note' => '');
off('A', 'staff/shortages', $sf, array('status' => 'bought', 'ans_note' => 'خریدم'), 60); $db->query("UPDATE mz_revisions SET user_id = 99999 WHERE entity = 'shortage' AND entity_id = " . (int) $s['id']); $x = off('A', 'staff/shortages', $sf, array('note' => 'مشکی'), 30); $log = $db->get_var('SELECT log FROM mz_shortages WHERE id = ' . (int) $s['id']);
ok('shortage: answer and note stay, the history has no false step', $x['status'] === 'bought' && $x['ans_note'] === 'خریدم' && $x['note'] === 'مشکی' && substr_count($log, 'open') === 1, array($x, $log));
echo $bad ? "$bad FAILED\n" : "ALL OK\n"; exit($bad ? 1 : 0);
