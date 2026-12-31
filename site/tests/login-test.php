<?php
/**
 * Signing in to the site by SMS code (MZC_Login) and the guard: attacks on the code, on accounts and on the CRM's records. Against a local WordPress only, never the live site: it
 * makes (and removes) users, orders and customers. The theme must be one that declares 'mazesta-sms-login'; no SMS leaves: the request to the gateway is answered here.
 *   php site/tests/login-test.php <local wordpress folder>
 */
$home = 'http://127.0.0.1:8089'; $_SERVER += array('HTTP_HOST' => '127.0.0.1:8089', 'REQUEST_URI' => '/'); $_SERVER['REMOTE_ADDR'] = '203.0.113.9'; $_SERVER['HTTP_ORIGIN'] = $home;
ob_start(); require $argv[1] . '/wp-load.php';
if (!preg_match('~^https?://(127\.0\.0\.1|localhost)([:/]|$)~', home_url())) { exit("local sites only\n"); }
$_SERVER['HTTP_ORIGIN'] = $home = home_url(); $bad = 0; $sms = array(); $mails = array(); $made = array();
function ok($name, $v, $got = null) { global $bad; if (!$v) { $bad++; } echo $v ? 'ok   ' : 'FAIL ', $name, $v ? '' : ' ' . wp_json_encode($got, JSON_UNESCAPED_UNICODE), "\n"; }
add_filter('send_auth_cookies', '__return_false');
add_filter('pre_http_request', function ($r, $a, $url) { global $sms; $sms[] = rawurldecode($url); return array('headers' => array(), 'body' => 'ok', 'response' => array('code' => 200, 'message' => 'OK'), 'cookies' => array(), 'filename' => null); }, 10, 3);
add_filter('pre_wp_mail', function ($r, $a) { global $mails; $mails[] = $a['to']; return true; }, 10, 2);
$db = MZC_Crm_Db::db(); $t = MZC_Crm_Db::t('login_codes');
function calm() { global $db; $db->query('DELETE FROM `' . MZC_Crm_Db::t('limits') . '`'); }
function wipe() { global $db, $t; $db->query("DELETE FROM `$t`"); calm(); wp_set_current_user(0); }
function call($path, $body) { $r = new WP_REST_Request('POST', '/mazesta/v1/login/' . $path); $r->set_header('Content-Type', 'application/json'); $r->set_body(wp_json_encode($body)); $x = rest_do_request($r); return array($x->get_status(), json_decode(wp_json_encode($x->get_data()), true)); }
function ask($m) { global $sms; $sms = array(); $r = call('code', array('mobile' => $m)); preg_match('/#(\d{6})$/', end($sms) ?: '', $c); return array($r[0], isset($r[1]['challenge']) ? $r[1]['challenge'] : '', isset($c[1]) ? $c[1] : ''); }
function enter($m, $ch, $c, $more = array()) { return call('verify', array('mobile' => $m, 'challenge' => $ch, 'code' => $c) + $more); }
function person($role, $phone, $order = false, $mail = '')
{
    global $made; $id = wp_insert_user(array('user_login' => 'zt' . bin2hex(random_bytes(5)), 'user_pass' => 'Right-Pass-77', 'role' => $role, 'user_email' => $mail)); $made[] = $id;
    if ($phone) { update_user_meta($id, 'billing_phone', $phone); }
    if ($order) { $o = wc_create_order(array('customer_id' => $id, 'status' => 'completed')); $o->set_billing_phone($phone); $o->save(); }
    return $id;
}

// ---- the code
wipe(); $m = '09120000001'; list($st, $ch, $c) = ask('۰۹۱۲ ۰۰۰ ۰۰۰۱');
ok('a code goes out, Persian digits too', $st === 200 && strlen($ch) === 32 && strlen($c) === 6, array($st, $ch, $c));
ok('the text names this site for the phone', strpos($sms[0], "\n\n@127.0.0.1 #" . $c) !== false, $sms);
$row = $db->get_row("SELECT * FROM `$t`", ARRAY_A); ok('the code itself is not stored', strpos(wp_json_encode($row), $c) === false, $row);
ok('another number with this code', enter('09120000002', $ch, $c)[0] === 401); ok('another browser (challenge)', enter($m, str_repeat('a', 32), $c)[0] === 401);
$wrong = $c === '111111' ? '222222' : '111111'; $n = array(); for ($i = 0; $i < 5; $i++) { $n[] = enter($m, $ch, $wrong)[0]; }
ok('five wrong tries', $n === array(401, 401, 401, 401, 401), $n); ok('then the right code is dead too', enter($m, $ch, $c)[0] === 401);
wipe(); list(, $ch, $c) = ask($m); $db->query("UPDATE `$t` SET expires = '2001-01-01'"); ok('an old code', enter($m, $ch, $c)[0] === 401);
wipe(); $_SERVER['HTTP_ORIGIN'] = 'https://evil.example'; ok('another site cannot ask', ask($m)[0] === 403 && !$sms); unset($_SERVER['HTTP_ORIGIN']); ok('no origin: refused', ask($m)[0] === 403); $_SERVER['HTTP_ORIGIN'] = $home;
ok('not a mobile', ask('02141139')[0] === 400 && ask('')[0] === 400 && call('code', array('mobile' => array('x')))[0] === 400);
wipe(); $n = array(ask($m)[0], ask($m)[0], ask($m)[0], ask($m)[0]); ok('a fourth code in fifteen minutes', $n === array(200, 200, 200, 429), $n);
wipe(); for ($i = 0; $i < 20; $i++) { ask('0913000' . sprintf('%04d', $i)); } ok('a twenty-first number from one address', ask('09139999999')[0] === 429);
wipe(); Mazesta_Connect::hit('sms:login', 3600, 120); $st = ask($m)[0]; ok('the whole site has a cap, below the portal\'s', $st === 429 && !$sms && Mazesta_Connect::hit('sms:codes', 3600, 0) === 0, $st);

// ---- a new person, and the same one again
wipe(); list(, $ch, $c) = ask($m); list($st, $j) = enter($m, $ch, $c, array('go' => 'https://evil.example/x')); $u1 = get_current_user_id(); $made[] = $u1;
ok('a new account, signed in', $st === 200 && $u1 && get_user_meta($u1, MZC_Login::META, true) === $m, array($st, $j)); ok('never sent to another site', strpos($j['go'], $home) === 0, $j);
$u = get_userdata($u1); ok('the number is not in the sign-in name or the public name', strpos($u->user_login . $u->user_nicename . $u->display_name, '912') === false && $u->roles === array('customer'), $u->data);
wp_set_current_user(0); ok('the same code again', enter($m, $ch, $c)[0] === 401 && !get_current_user_id());
list(, $ch, $c) = ask($m); enter($m, $ch, $c); ok('the same account next time', get_current_user_id() === $u1);

// ---- old accounts
wipe(); $m = '09120000003'; $a = person('customer', $m); list($st, $ch, $c) = ask($m); enter($m, $ch, $c); $made[] = $new = get_current_user_id();
ok('a number only typed in a profile opens nothing', $st === 200 && $new && $new !== $a, array($a, $new));
wipe(); $m = '09120000004'; $a = person('customer', $m, true, 'old@example.com'); WP_Session_Tokens::get_instance($a)->create(time() + 999); $mails = array(); list(, $ch, $c) = ask($m); enter($m, $ch, $c);
ok('an account that bought with it is theirs; its owner is told', get_current_user_id() === $a && $mails === array('old@example.com'), array($a, get_current_user_id(), $mails));
ok('whoever was signed in there is out', count(WP_Session_Tokens::get_instance($a)->get_all()) === 1, count(WP_Session_Tokens::get_instance($a)->get_all()));
wipe(); $m = '09120000005'; person('customer', $m, true); person('customer', '+989120000005', true); list($st, $ch, $c) = ask($m); $r = enter($m, $ch, $c); ok('two such accounts: neither', $st === 200 && $r[0] === 409 && !get_current_user_id(), $r);
foreach (array('administrator', 'shop_manager', 'editor') as $i => $role) {
    wipe(); $m = '0912000010' . $i; $a = person($role, $m, true); update_user_meta($a, MZC_Login::META, $m); list($st, $ch, $c) = ask($m); $r = enter($m, $ch, $c); ok("$role never by SMS", $st === 200 && $r[0] === 409 && !get_current_user_id(), $r);
}
wipe(); $m = '09120000201'; $a = person('administrator', $m, true); list($st, $ch, $c) = ask($m); enter($m, $ch, $c); $made[] = get_current_user_id(); ok('a manager\'s number, not linked: a plain account', $st === 200 && get_current_user_id() !== $a && !current_user_can('edit_posts'));

// ---- proving a number from the account
wipe(); $m = '09120000006'; $a = person('customer', ''); wp_set_current_user($a); list(, $ch, $c) = ask($m); wp_set_current_user(0); ok('a code for linking does not sign in', enter($m, $ch, $c)[0] === 401 && !get_current_user_id());
wp_set_current_user($a); ok('linked', enter($m, $ch, $c)[0] === 200 && get_user_meta($a, MZC_Login::META, true) === $m); $b = person('customer', ''); wp_set_current_user($b); list(, $ch, $c) = ask($m); $r = enter($m, $ch, $c);
ok('a number of another account', $r[0] === 409 && !get_user_meta($b, MZC_Login::META, true), $r);

// ---- the CRM's records in the account
wipe(); MZC_Crm::save_customer(0, 'مشتری یک', '09120000006'); MZC_Crm::save_customer(0, 'مشتری دو', '09120000007');
$id = function ($x) { $r = MZC_Crm::customer_by_mobile($x); return $r ? (int) $r['id'] : 0; }; $i1 = $id('09120000006'); $i2 = $id('09120000007'); $now = current_time('mysql');
$db->insert(MZC_Crm_Db::t('jobs'), array('customer_id' => $i2, 'service_no' => 'ZT-2', 'device' => 'دستگاه دو', 'status' => 'received', 'created' => $now, 'updated' => $now)); $job = (int) $db->insert_id;
wp_set_current_user($a); $x = apply_filters('mazesta_account', null); ok('their own records', $i1 && $i2 && $job && $x['mobile'] === '09120000006' && $x['crm']['name'] === 'مشتری یک' && !$x['crm']['jobs'], $x);
update_user_meta($b, 'billing_phone', '09120000007'); wp_set_current_user($b); $x = apply_filters('mazesta_account', null); ok('writing another\'s number in the profile shows nothing', $x['crm'] === null && MZC_Login::customer_id() === 0, $x);
$st = 0; ok('nor changes another\'s record', is_string(MZC_Portal::soft_save($i1, 'job', 'ZT-2', array('x'), '', $st)) && $st === 404); wp_set_current_user(0); ok('signed out: nothing', MZC_Login::customer_id() === 0 && apply_filters('mazesta_account', null) === null);

// ---- the guard
wipe(); $a = person('customer', ''); $login = get_userdata($a)->user_login; $try = function ($n, $p) { $r = wp_authenticate($n, $p); return is_wp_error($r) ? $r->get_error_code() . '|' . $r->get_error_message() : $r->ID; };
ok('a wrong name and a wrong password sound the same', $try('nobody-here', 'x') === $try($login, 'x')); calm(); for ($i = 0; $i < 8; $i++) { $try($login, 'x' . $i); }
ok('after eight wrong ones the right one waits', strpos((string) $try($login, 'Right-Pass-77'), 'mzc_wait') === 0);
$_SERVER['REMOTE_ADDR'] = '203.0.113.10'; ok('the owner at another address gets in', $try($login, 'Right-Pass-77') === $a, $try($login, 'Right-Pass-77')); $_SERVER['REMOTE_ADDR'] = '203.0.113.9';
wp_set_current_user(0); ok('the list of users is closed', rest_do_request(new WP_REST_Request('GET', '/wp/v2/users'))->get_status() === 404 && rest_do_request(new WP_REST_Request('GET', '/wp/v2/users/1'))->get_status() === 404);

// ---- tidy: only what this run made
wipe(); require_once ABSPATH . 'wp-admin/includes/user.php';
foreach (array_unique($made) as $u) { if ($u > 1) { foreach (wc_get_orders(array('customer_id' => $u, 'limit' => 50)) as $o) { $o->delete(true); } wp_delete_user($u); } }
$db->delete(MZC_Crm_Db::t('jobs'), array('id' => $job)); foreach (array($i1, $i2) as $i) { if ($i) { $db->delete(MZC_Crm_Db::t('customers'), array('id' => $i)); } }
echo $bad ? "$bad FAILED\n" : "all ok\n"; exit($bad ? 1 : 0);
