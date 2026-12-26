<?php
/**
 * The print forms' store: what is kept of a form, who may change one, two people changing the same one. Against a local WordPress only, never the live site: it writes (and removes) forms.
 *   php site/tests/forms.php <local wordpress folder> <login of an accountant> <login of one without the accounting>
 */
$_SERVER['HTTP_HOST'] = '127.0.0.1'; $_SERVER['REQUEST_URI'] = '/'; require $argv[1] . '/wp-load.php';
if (!preg_match('~^https?://(127\.0\.0\.1|localhost)([:/]|$)~', home_url())) { exit("local sites only\n"); }
$bad = 0; $toks = array(); foreach (array(2, 3) as $i) { $toks[$i] = MZC_Staff::new_session(get_user_by('login', $argv[$i])->ID, 'forms-test', 1); }
function ok($name, $v, $got = null) { global $bad; if (!$v) { $bad++; } echo $v ? 'ok   ' : 'FAIL ', $name, $v ? '' : ' ' . wp_json_encode($got, JSON_UNESCAPED_UNICODE), "\n"; }
function call($who, $m, $path, $body = null)
{
    global $toks; $r = new WP_REST_Request($m, '/mazesta/v1/' . $path); $r->set_header('X-MZC-Token', $toks[$who]); $_SERVER['HTTP_X_MZC_TOKEN'] = $toks[$who];
    if ($body !== null) { $r->set_header('Content-Type', 'application/json'); $r->set_body(wp_json_encode($body)); }
    $x = rest_do_request($r); return array($x->get_status(), json_decode(wp_json_encode($x->get_data()), true));
}
$png = 'data:image/png;base64,iVBORw0KGgo='; $text = "خط یک\nخط دو <img src=x onerror=alert(1)> \"نقل\" \\ 😀";
$form = array('name' => 'فرم آزمون', 'kind' => 'invoice', 'on' => array('proforma', 'x'), 'junk' => 1, 'page' => array('paper' => 'B9', 'size' => 900, 'margin' => 'x', 'color' => 'red;}', 'font' => 'Tahoma";}<', 'fa' => 1),
    'rows' => array('x', array('cells' => array(array('w' => 500, 'blocks' => array(array('t' => 'text', 'text' => $text, 'onclick' => 'x', 'c' => 'pc', 'bg' => 'url(x)', 'size' => 99), array('t' => 'script'), array('t' => 'image', 'src' => 'https://evil.example/x.png'), array('t' => 'image', 'src' => $png), array('t' => 'image', 'src' => 'data:image/svg+xml;base64,AAAA'),
        array('t' => 'items', 'cols' => array(array('k' => 'name', 'label' => 'شرح'), array('k' => '../x')))))))));
list($st, $f) = call(2, 'POST', 'staff/forms', array('form' => $form)); ok('saved', $st === 200 && $f['id'] > 0, $f); $b = $f['rows'][0]['cells'][0]['blocks'];
ok('texts come back as typed', $b[0]['text'] === $text, $b[0]);
ok('only what is known is kept', count($b) === 5 && !isset($f['junk']) && !isset($b[0]['onclick']) && !isset($b[0]['bg']) && !isset($b[1]['src']) && !isset($b[3]['src']) && $b[2]['src'] === $png && $b[4]['cols'] === array(array('k' => 'name', 'label' => 'شرح')) && $f['on'] === array('proforma'), $f);
ok('numbers in range, safe look', $f['page']['paper'] === 'A4' && $f['page']['size'] == 24 && $f['page']['margin'] == 10 && $f['page']['color'] === '#14533c' && $f['page']['font'] === 'Tahoma' && $b[0]['size'] == 6 && $f['rows'][0]['cells'][0]['w'] == 100, $f['page']);
list(, $c) = call(3, 'GET', 'staff/config'); $mine = array_values(array_filter($c['forms'], function ($x) use ($f) { return $x['id'] === $f['id']; })); ok('everyone gets it with the settings', $mine && $mine[0] == $f, $c['forms']);
ok('no accounting right: no change', call(3, 'POST', 'staff/forms', array('form' => $form))[0] === 403 && call(3, 'POST', 'staff/forms/delete', array('id' => $f['id']))[0] === 403);
list($st, $g) = call(2, 'POST', 'staff/forms', array('id' => $f['id'], 'updated' => $f['updated'], 'form' => array('name' => 'نام تازه') + $form)); ok('changed', $st === 200 && $g['id'] === $f['id'] && $g['name'] === 'نام تازه' && $g['updated'] !== $f['updated'], $g);
list($st, $x) = call(2, 'POST', 'staff/forms', array('id' => $f['id'], 'updated' => $f['updated'], 'form' => $form)); ok('the older copy does not overwrite it', $st === 409 && $x['form']['name'] === 'نام تازه', $x);
ok('no name, no kind, nothing in it', call(2, 'POST', 'staff/forms', array('form' => array('name' => ' ') + $form))[0] === 400 && call(2, 'POST', 'staff/forms', array('form' => array('kind' => 'x') + $form))[0] === 400 && call(2, 'POST', 'staff/forms', array('form' => array('rows' => array()) + $form))[0] === 400);
$big = $form; $big['rows'][1]['cells'][0]['blocks'] = array(array('t' => 'image', 'src' => 'data:image/png;base64,' . str_repeat('A', 70000))); list($st, $x) = call(2, 'POST', 'staff/forms', array('form' => $big)); ok('too big is refused, not cut', $st === 400, array($st, $x));
ok('removed', call(2, 'POST', 'staff/forms/delete', array('id' => $f['id']))[0] === 200 && !array_filter(MZC_Forms::all(), function ($x) use ($f) { return $x['id'] === $f['id']; }) && call(2, 'POST', 'staff/forms', array('id' => $f['id'], 'updated' => $g['updated'], 'form' => $form))[0] === 404);
echo $bad ? "$bad FAILED\n" : "all ok\n"; exit($bad ? 1 : 0);
