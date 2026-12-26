<?php
if (!defined('ABSPATH')) { exit; }

/**
 * The MCP endpoint (/wp-json/mazesta/v1/mcp, Streamable HTTP, JSON answers only): ChatGPT or Claude, signed in as one of the shop's people (see MZC_Oauth), search the CRM and
 * register computers, services, purchases and products for them. Every tool is a call to the staff API (MZC_Api) with the person's own session, so it can do exactly what
 * that person could do in the staff program - the same role checks, the same audit log - and nothing else. Reading photos of part labels is the AI app's job: it reads the
 * model and serial off the picture and passes them to save_system / save_purchase like any typed value.
 */
final class MZC_Mcp
{
    const VERSIONS = array('2025-06-18', '2025-03-26', '2024-11-05');

    const BATCH = 20;

    public static function boot() { add_action('rest_api_init', array(__CLASS__, 'routes')); }

    public static function routes()
    {
        register_rest_route(Mazesta_Connect::NS, '/mcp', array('methods' => array('GET', 'POST', 'DELETE'), 'callback' => array(__CLASS__, 'rest'), 'permission_callback' => '__return_true'));
    }

    /** The bearer token of the request (some hosts hand the header over only as REDIRECT_HTTP_AUTHORIZATION). */
    private static function token($req)
    {
        $h = (string) $req->get_header('authorization');
        if ($h === '') { foreach (array('HTTP_AUTHORIZATION', 'REDIRECT_HTTP_AUTHORIZATION') as $k) { if (!empty($_SERVER[$k])) { $h = (string) $_SERVER[$k]; break; } } }
        return preg_match('/^Bearer\s+([a-f0-9]{64})$/i', trim($h), $m) ? strtolower($m[1]) : '';
    }

    private static function unauthorized()
    {
        $r = Mazesta_Connect::fresh(array('error' => 'invalid_token', 'error_description' => 'Sign in first.'), 401);
        $r->header('WWW-Authenticate', 'Bearer realm="mazesta", resource_metadata="' . MZC_Oauth::resource_metadata() . '"');
        return $r;
    }

    public static function rest($req)
    {
        if ($req->get_method() !== 'POST') { $r = Mazesta_Connect::fresh(array('error' => 'Use POST.'), 405); $r->header('Allow', 'POST'); return $r; }
        $token = self::token($req);
        $who = $token !== '' ? MZC_Staff::auth(self::request('GET', array(), array(), $token)) : null;
        if (!is_array($who)) { return self::unauthorized(); }
        $body = json_decode((string) $req->get_body(), true);
        if (!is_array($body)) { return Mazesta_Connect::fresh(self::error(null, -32700, 'Parse error'), 400); }
        $batch = array_keys($body) === range(0, count($body) - 1) && $body;
        if ($batch && count($body) > self::BATCH) { return Mazesta_Connect::fresh(self::error(null, -32600, 'At most ' . self::BATCH . ' calls in one request.'), 400); }
        $out = array();
        foreach ($batch ? $body : array($body) as $msg) { $r = self::handle(is_array($msg) ? $msg : array(), $token); if ($r !== null) { $out[] = $r; } }
        if (!$out) { status_header(202); exit; }   // notifications only: nothing to answer
        return Mazesta_Connect::fresh($batch ? $out : $out[0]);
    }

    private static function error($id, $code, $msg) { return array('jsonrpc' => '2.0', 'id' => $id, 'error' => array('code' => $code, 'message' => $msg)); }
    private static function result($id, $res) { return array('jsonrpc' => '2.0', 'id' => $id, 'result' => $res); }

    private static function handle($m, $token)
    {
        $id = isset($m['id']) && (is_int($m['id']) || is_string($m['id'])) ? $m['id'] : null; $method = isset($m['method']) && is_string($m['method']) ? $m['method'] : '';
        $params = isset($m['params']) && is_array($m['params']) ? $m['params'] : array();
        if (!array_key_exists('id', $m)) { return null; }   // a notification (initialized, cancelled ...)
        if ($method === 'initialize') {
            $want = isset($params['protocolVersion']) ? (string) $params['protocolVersion'] : '';
            return self::result($id, array('protocolVersion' => in_array($want, self::VERSIONS, true) ? $want : self::VERSIONS[0], 'capabilities' => array('tools' => array('listChanged' => false)),
                'serverInfo' => array('name' => 'mazesta-crm', 'title' => 'Mazesta CRM', 'version' => MZC_VERSION), 'instructions' => self::INSTRUCTIONS));
        }
        if ($method === 'ping') { return self::result($id, new stdClass()); }
        if ($method === 'tools/list') { return self::result($id, array('tools' => self::tools($token))); }
        if ($method === 'tools/call') {
            $name = isset($params['name']) ? (string) $params['name'] : ''; $args = isset($params['arguments']) && is_array($params['arguments']) ? $params['arguments'] : array();
            $all = self::defs(); if (!isset($all[$name])) { return self::error($id, -32602, 'Unknown tool: ' . $name); }
            if (!self::allowed($name, self::perms($token))) { return self::result($id, array('content' => array(array('type' => 'text', 'text' => 'دسترسی این کار را ندارید. (Not allowed for this person\'s role; the shop\'s manager can give it on the site.)')), 'isError' => true)); }
            $bad = self::check_args($all[$name][1], $args, $all[$name][2]);
            try { list($status, $data) = $bad !== '' ? array(422, array('error' => $bad)) : call_user_func($all[$name][3], $args, $token); }
            catch (Throwable $e) {   // what went wrong inside (table names, paths) is for the site's log, not for the AI app
                MZC_Log::error('mcp', $name . ' failed', array('error' => $e->getMessage(), 'at' => basename($e->getFile()) . ':' . $e->getLine())); $status = 500; $data = array('error' => 'Internal error; the details are in the site\'s log. Nothing more is known here: read the record before trying again.');
            }
            $isErr = $status >= 400; $stamp = is_array($data) ? (isset($data['updated']) ? $data['updated'] : (isset($data['customer']['updated']) ? $data['customer']['updated'] : null)) : null;
            if (!$isErr && isset($data['items']) && $all[$name][2]) { $data = self::rows($data, $args); $stamp = null; }
            $data = self::lean($data); if (!$isErr && !$all[$name][2]) { $data = self::brief($data); }
            if (!$isErr && $stamp) { $data['updated'] = (string) $stamp; }   // sent back with a save, it proves nobody changed the record meanwhile
            if (!$isErr && !$data) { $data = array('note' => 'Nothing found.'); }
            $rest = is_array($data) ? array_diff_key($data, array('error' => 1)) : array();   // e.g. the duplicate record, the candidates, the current version
            $text = $isErr ? (is_array($data) && isset($data['error']) ? (string) $data['error'] : 'Error ' . $status) . ($rest ? ' ' . wp_json_encode($rest, JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES) : '')
                : wp_json_encode($data, JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES);
            // no structuredContent: it repeated the whole answer next to the text and doubled what the model reads
            return self::result($id, array('content' => array(array('type' => 'text', 'text' => $text)), 'isError' => $isErr));
        }
        if ($method === 'resources/list') { return self::result($id, array('resources' => array())); }
        if ($method === 'prompts/list') { return self::result($id, array('prompts' => array())); }
        return self::error($id, -32601, 'Method not found: ' . $method);
    }

    /** Rows per page of the list tools: the model asks for the next page when it needs it. */
    const PER = 10;

    const INSTRUCTIONS = "This is the CRM of Mazesta, a computer shop in Iran (Persian data; all money in toman). You act for the signed-in staff member and can do only what their role allows.\n"
        . "Records: customers; 'systems' = new computers the shop built and sold (known by the accounting INVOICE number, plus the buyer's name; older ones also have a service number R-n); "
        . "'services' = repair/service jobs (known by the service number R-n, plus the owner's name); products = the stock; purchases = suppliers' invoices that brought products in.\n"
        . "When someone names a system or service by a number (e.g. \"1289\"), pass it as `number`. Before changing a record, read it (get_system / get_service) so you keep what is there. "
        . "To add parts to a system use add_parts (keeps the existing ones). Pick parts from the stock: search find_products and pass product_id, so prices and stock follow. "
        . "If the user sends photos of part labels or boxes, read the model and serial number from them and fill the fields; ask when a value is unreadable - never guess serials. "
        . "Every date (sold_at, due_at, from ...): YYYY-MM-DD, Gregorian or Persian (1405/07/25); answers give Persian dates (*_j). Empty values are left out of answers. Lists come 10 per page with `total`; `limit` (1-50) and `fields` (only these keys of each row) make them longer or narrower. To find anything start with `search`. "
        . "When you make a new record pass a `request_id` of your own: if the answer is lost, send the very same call again and it is not entered twice. When you change a record pass the `updated` you read. "
        . "Coordination: list_tasks / save_task / task_action (who does what), list_shortages / save_shortage (parts to buy), list_warranty / save_warranty (parts at warranty companies), list_followups / save_call (customers to call). "
        . "A service's money: labor_price = what we charge for the work, discount, parts (sell and buy prices); total (what the customer pays) = parts + labor - discount, never below 0. pays = what the customer paid (via_id: into whose account when not ours). A finished service (ready, delivered) is a debt in customer_account and its pays are credits; do not enter the same money again with save_payment, nor bill it again with a sale invoice. paid = what the shop itself paid out for the job (courier, outside repair; paid_note says for what): the customer never sees it, it only lowers the service profit (labor - discount - paid); parts profit = sell - buy. "
        . "For money and counts over a period (profit, how many services/systems, best sellers) call `stats` instead of paging through lists. "
        . "`software` = the programs the customer wants installed (name, done); `software_note` = their request in words. "
        . "Accounting: an invoice is made as a DRAFT (save_invoice), then invoice_action finalize gives it its number - a final invoice never changes (void it, or copy it to a return). "
        . "Ready-made invoices are kind=template: list_invoices kind=template, then invoice_action copy to_kind=sale (today's prices) and edit the draft. A proforma (پیش‌فاکتور) copies to a sale the same way. "
        . "Money received or paid is save_payment; cheques are save_cheque / list_cheques (due=soon for the reminder); customer_account shows a customer's balance. "
        . "Confirm with the user before saving anything you inferred rather than were told, and always before finalize or void.";

    /** An answer as the model reads it: no empty values, no edit stamps, the Persian date only where both are sent, and a list's number only once (fewer tokens, same facts). */
    private static function lean($v)
    {
        if (!is_array($v)) { return $v; }
        $assoc = $v && array_keys($v) !== range(0, count($v) - 1); $out = array();
        foreach ($v as $k => $x) {
            if ($assoc && ($k === 'updated' || $k === 'deviceText' || (is_string($k) && isset($v[$k . '_j'])))) { continue; }
            if ($assoc && is_string($k) && ((substr($k, -4) === 'Text' && isset($v[substr($k, 0, -4)])) || ($x === 0 && substr($k, -3) === '_id'))) { continue; }   // the label of a key that is sent too; "no record"
            if ($assoc && $k === 'mobiles' && isset($v['mobile']) && $x === array($v['mobile'])) { continue; }
            if ($assoc && ($k === 'service_no' || $k === 'invoice_no') && isset($v['number']) && $x === $v['number']) { continue; }
            $x = self::lean($x);
            if ($x === null || $x === '' || $x === array()) { continue; }
            if ($assoc) { $out[$k] = $x; } else { $out[] = $x; }
        }
        return $out;
    }

    /** A list's rows with only the asked `fields` (id always), without what only the staff program's screens need. */
    private static function rows($d, $a)
    {
        $d = array_diff_key($d, array('page' => 1, 'per' => 1, 'statuses' => 1, 'kinds' => 1, 'vendors' => 1, 'canAnswer' => 1, 'canReceive' => 1, 'uid' => 1));
        $keep = isset($a['fields']) && is_array($a['fields']) ? array_flip(array_filter($a['fields'], 'is_string')) + array('id' => 1) : null;
        $d['items'] = array_map(function ($x) use ($keep) { if (!is_array($x)) { return $x; } unset($x['history'], $x['log']); return $keep ? (array_intersect_key($x, $keep) ?: $x) : $x; }, $d['items']);
        return $d;
    }

    /** What a save answers: the record without its lists (the model has just sent them), each as a count. Warnings stay. */
    private static function brief($d)
    {
        if (!is_array($d)) { return $d; }
        foreach ($d as $k => $x) { if (is_array($x) && $x && $k !== 'warnings' && $k !== 'roles' && $k !== 'mobiles' && array_keys($x) === range(0, count($x) - 1)) { $d[$k] = count($x); } }
        unset($d['checks'], $d['ship_to']); return $d;
    }

    /** '' or what is wrong with a tool's arguments: a missing one, and for a write also one that does not exist (left out silently, the person would think it was saved). */
    private static function check_args($schema, $a, $read)
    {
        $props = (array) $schema['properties'];
        foreach (isset($schema['required']) ? $schema['required'] : array() as $k) { if (!isset($a[$k]) || $a[$k] === array()) { return 'Missing argument: ' . $k; } }
        $odd = $read ? array() : array_diff(array_keys($a), array_keys($props));
        return $odd ? 'Unknown argument: ' . implode(', ', $odd) . '. Nothing was saved. Known: ' . implode(', ', array_keys($props)) : '';
    }

    /* ---------- tools ---------- */

    /** A request as the staff API reads it, carrying the person's session. */
    private static function request($method, $query, $body, $token, $url = array())
    {
        $r = new WP_REST_Request($method);
        $r->set_header('x_mzc_token', $token); $r->set_query_params($query); $r->set_url_params($url);
        if ($method === 'POST') { $r->set_header('content-type', 'application/json'); $r->set_body(wp_json_encode($body)); }
        return $r;
    }

    /** handler => the route MZC_Api::once() knows it by (the others look at the id themselves). */
    private static $once = array('customer_save' => 'customers', 'product_save' => 'products', 'build_save' => 'builds', 'job_save' => 'jobs', 'purchase_save' => 'purchases', 'cheque_save' => 'cheques', 'ship_save' => 'ships', 'shortage_save' => 'shortages');

    /** Runs one staff API handler; array(status, data). */
    private static function api($fn, $token, $method = 'GET', $query = array(), $body = array(), $url = array())
    {
        foreach (array('MZC_Api', 'MZC_Acc_Api', 'MZC_Desk_Api', 'MZC_Tasks') as $c) { if (method_exists($c, 'rest_' . $fn)) { break; } }
        $once = isset($body['request_id']) && is_scalar($body['request_id']) ? (string) $body['request_id'] : ''; unset($body['request_id']);
        $req = self::request($method, $query, $body, $token, $url); $res = null;
        if ($once !== '') {   // the same id sent again (the answer was lost) gives the record already made; the id counts for this person and this tool only
            $req->set_header('x_mzc_op', 'ai' . md5($token . '|' . $fn . '|' . $once));
            if (isset(self::$once[$fn])) { $res = MZC_Api::once(null, $req, '/' . Mazesta_Connect::NS . '/staff/' . self::$once[$fn], array('callback' => array($c, 'rest_' . $fn))); }
        }
        if ($res === null) { $res = call_user_func(array($c, 'rest_' . $fn), $req); }
        return array($res->status, $res->data);
    }

    private static function pick($a, $keys) { $o = array(); foreach ($keys as $k) { if (array_key_exists($k, $a)) { $o[$k] = $a[$k]; } } return $o; }

    /** The id a tool's arguments name: `id`, or `number` (invoice or service number) looked up. 0 when neither finds one record. */
    private static function rid($kind, $a)
    {
        if (!empty($a['id'])) { return (int) $a['id']; }
        return isset($a['number']) && is_scalar($a['number']) ? MZC_Crm::find_number($kind, (string) $a['number']) : 0;
    }

    private static function not_found($what, $a) { return array(404, array('error' => $what . (isset($a['number']) ? ' ' . $a['number'] : '') . ' not found (or the number matches several records; search first).')); }

    /** save_system / save_service: the customer by id or mobile + name, `add_parts` appended to the record's current parts, `id`/`number` for an existing record. */
    private static function save_record($kind, $a, $token)
    {
        $id = self::rid($kind, $a);
        if (isset($a['number']) && empty($a['id']) && !$id && $kind === 'job') { return self::not_found('Service', $a); }
        $body = $a; unset($body['number'], $body['add_parts']); $body['id'] = $id;
        if (isset($a['customer_mobile'])) { $body['c_mobile'] = $a['customer_mobile']; } if (isset($a['customer_name'])) { $body['c_name'] = $a['customer_name']; }
        if ($kind === 'build' && !$id && isset($a['number']) && !isset($body['invoice_no'])) { $body['invoice_no'] = (string) $a['number']; }   // "register system 1289" = a new one with that invoice number
        if (!empty($a['add_parts']) && is_array($a['add_parts'])) {
            $cur = array();
            if ($id) { list($st, $d) = self::api($kind, $token, 'GET', array(), array(), array('id' => $id)); if ($st >= 400) { return array($st, $d); } $cur = isset($d['parts']) ? $d['parts'] : array(); if (!isset($body['updated'])) { $body['updated'] = $d['updated']; } }   // a part someone else adds between this read and the save is not lost
            $body['parts'] = array_merge(isset($body['parts']) && is_array($body['parts']) ? $body['parts'] : $cur, $a['add_parts']);
        }
        return self::api($kind . '_save', $token, 'POST', array(), $body);
    }

    private static function obj($props, $req = array())
    {
        $o = array('type' => 'object', 'properties' => $props ? $props : new stdClass());
        if ($req) { $o['required'] = $req; }
        return $o;
    }

    /** name => description, input schema, read-only?, run(args, token) => array(status, data). */
    private static function defs()
    {
        $str = array('type' => 'string'); $int = array('type' => 'integer'); $bool = array('type' => 'boolean');
        $page = array('type' => 'integer'); $list = array('page' => $page, 'limit' => $int, 'fields' => array('type' => 'array', 'items' => $str));
        $save = array('updated' => $str); $new = array('request_id' => $str);
        $money = $int;
        $date = $str;
        $num = $str;
        $dtype = array('type' => 'string', 'enum' => array_keys(MZC_Crm::$device_types));
        $media = array('type' => 'array', 'items' => $str, 'description' => 'https links to the photos/videos (Telegram channel posts). Replaces the list.');
        $soft = array('software' => array('type' => 'array', 'description' => 'Programs to install; replaces the list.', 'items' => self::obj(array('name' => $str, 'done' => array('type' => 'boolean', 'description' => 'Installed and runs.')), array('name'))),
            'software_note' => array('type' => 'string', 'description' => 'The customer\'s software requests in words.'));
        $cats = array('type' => 'string', 'enum' => array_keys(MZC_Crm::$categories));
        $keys = array('type' => 'array', 'items' => $str);
        $checks = array('checks' => array('description' => 'Replaces the ticks (keys: checklist_keys). Tick only what the person confirmed.') + self::obj(array('recv' => $keys + array('description' => 'What came in with the device (services).'), 'check' => $keys + array('description' => 'Checks before it leaves.'), 'note' => $str)));
        $bpart = self::obj(array('product_id' => array('type' => 'integer', 'description' => 'From find_products; sets the price and takes it out of stock.'), 'category' => $cats, 'model' => $str, 'serial' => $str, 'warranty_months' => $int,
            'sell_price' => $money, 'buy_price' => $money, 'vendor' => array('type' => 'string', 'description' => 'Warranty company.'), 'note' => $str, 'has_box' => $bool, 'qc' => $bool), array('model'));
        $jpart = self::obj(array('product_id' => $int, 'name' => $str, 'qty' => $int, 'unit_price' => $money, 'buy_price' => $money, 'serial' => $str, 'warranty_months' => $int, 'note' => $str), array('name'));
        $ikind = array('type' => 'string', 'enum' => array_keys(MZC_Acc::$kinds), 'description' => 'sale, return, proforma, template (ready-made invoice).');
        $cust = array('customer_id' => $int, 'customer_mobile' => array('type' => 'string', 'description' => 'Finds the customer, or makes a new one with customer_name.'), 'customer_name' => $str);
        return array(
            'whoami' => array('Who is signed in and what their role lets them do (levels per area: 0 none, 1 view, 2 edit).', self::obj(array()), true,
                function ($a, $t) { $r = MZC_Staff::rest_me(self::request('GET', array(), array(), $t)); return array($r->status, $r->data); }),
            'search' => array('The fastest way to find something: customers, systems, services, products and serial numbers in one call (short rows; read the one you need by its id).', self::obj(array('query' => $str), array('query')), true,
                function ($a, $t) {
                    $q = isset($a['query']) ? (string) $a['query'] : ''; list($st, $d) = self::api('find', $t, 'GET', array('q' => $q)); if ($st >= 400) { return array($st, $d); }
                    $cut = function ($rows, $keys) { return array_map(function ($x) use ($keys) { return self::pick($x, $keys); }, $rows); };
                    $d = array('customers' => $cut($d['customers'], array('id', 'name', 'mobile', 'mobile2', 'phone')), 'systems' => $cut($d['builds'], array('id', 'number', 'title', 'status', 'customer_name')), 'services' => $cut($d['jobs'], array('id', 'number', 'device', 'status', 'customer_name', 'total')));
                    list($s2, $p) = self::api('products', $t, 'GET', array('q' => $q, 'per' => 8)); if ($s2 < 400) { $d['products'] = $cut($p['items'], array('id', 'name', 'category', 'stock', 'sell_price')); }
                    if (mb_strlen($q) >= 3) { list($s3, $sr) = self::api('serial', $t, 'GET', array('q' => $q)); if ($s3 < 400 && array_filter($sr)) { $d['serial'] = $sr; } }
                    return array(200, $d);
                }),
            'list_customers' => array('List or search customers.', self::obj(array('query' => $str, 'group' => $str) + $list), true,
                function ($a, $t) { return self::api('customers', $t, 'GET', self::only($a, array('query' => 'q', 'group' => 'group', 'page' => 'page')) + self::per($a)); }),
            'get_customer' => array('One customer with their systems and services.', self::obj(array('id' => $int), array('id')), true,
                function ($a, $t) { return self::api('customer', $t, 'GET', array(), array(), array('id' => (int) $a['id'])); }),
            'save_customer' => array('Create (no id) or update a customer (fields left out keep their value).', self::obj($save + $new + array('id' => $int, 'name' => $str, 'mobiles' => array('type' => 'array', 'items' => $str, 'description' => 'Every mobile number, the main one first; replaces the list.'), 'mobile' => $str, 'mobile2' => $str, 'phone' => $str, 'national_id' => $str, 'email' => $str, 'address' => $str, 'notes' => $str, 'group' => array('type' => 'string', 'enum' => array_keys(MZC_Crm::$groups)))), false,
                function ($a, $t) {
                    if (!empty($a['id'])) { list($st, $d) = self::api('customer', $t, 'GET', array(), array(), array('id' => (int) $a['id'])); if ($st >= 400) { return array($st, $d); } $mine = isset($a['mobiles']); $a += $d['customer']; if (!$mine) { unset($a['mobiles']); } }   // the stored list would override a mobile the model changed
                    return self::api('customer_save', $t, 'POST', array(), $a);
                }),
            'list_systems' => array('List new computers (sales).', self::obj(array('query' => $str, 'status' => array('type' => 'string', 'enum' => array_keys(MZC_Crm::$build_statuses))) + $list), true,
                function ($a, $t) { return self::api('builds', $t, 'GET', self::only($a, array('query' => 'q', 'status' => 'status', 'page' => 'page')) + self::per($a)); }),
            'get_system' => array('One new computer with its parts, by id or by its invoice / service number.', self::obj(array('id' => $int, 'number' => $num)), true,
                function ($a, $t) { $id = self::rid('build', $a); return $id ? self::api('build', $t, 'GET', array(), array(), array('id' => $id)) : self::not_found('System', $a); }),
            'save_system' => array('Register a new computer (needs the invoice number and the customer) or update one (id or number). `parts` replaces the part list; `add_parts` appends to it. A serial already used elsewhere comes back as a warning.',
                self::obj($save + $new + $cust + $soft + $checks + array('id' => $int, 'number' => $num, 'invoice_no' => $str, 'sold_at' => $date, 'device_type' => $dtype, 'status' => array('type' => 'string', 'enum' => array_keys(MZC_Crm::$build_statuses)), 'notes' => $str,
                    'parts' => array('type' => 'array', 'items' => $bpart), 'add_parts' => array('type' => 'array', 'items' => $bpart), 'force' => array('type' => 'boolean', 'description' => 'Save although the invoice number is already used (only when the user confirms).'))), false,
                function ($a, $t) { return self::save_record('build', $a, $t); }),
            'set_system_status' => array('Move a new computer to another step.', self::obj(array('id' => $int, 'number' => $num, 'status' => array('type' => 'string', 'enum' => array_keys(MZC_Crm::$build_statuses))), array('status')), false,
                function ($a, $t) { $id = self::rid('build', $a); return $id ? self::api('build_status', $t, 'POST', array(), array('id' => $id, 'status' => $a['status'])) : self::not_found('System', $a); }),
            'list_services' => array('List service jobs.', self::obj(array('query' => $str, 'status' => array('type' => 'string', 'enum' => array_keys(MZC_Crm::$statuses))) + $list), true,
                function ($a, $t) { return self::api('jobs', $t, 'GET', self::only($a, array('query' => 'q', 'status' => 'status', 'page' => 'page')) + self::per($a)); }),
            'get_service' => array('One service job with parts and payments, by id or service number.', self::obj(array('id' => $int, 'number' => $num)), true,
                function ($a, $t) { $id = self::rid('job', $a); return $id ? self::api('job', $t, 'GET', array(), array(), array('id' => $id)) : self::not_found('Service', $a); }),
            'save_service' => array('Receive a new service job (gets the next service number) or update one. `parts` = parts the shop added (replaces), `add_parts` appends, `recv` = what the customer handed in.',
                self::obj($save + $new + $cust + $soft + $checks + array('id' => $int, 'number' => $num, 'device' => array('type' => 'string', 'description' => 'A laptop\'s or part\'s model, e.g. "ASUS TUF F15".'), 'device_serial' => $str, 'device_type' => $dtype, 'complaint' => $str, 'work_done' => $str, 'status' => array('type' => 'string', 'enum' => array_keys(MZC_Crm::$statuses)),
                    'received_at' => $date, 'due_at' => $date, 'invoice_no' => $str, 'is_mazesta' => $bool, 'has_warranty' => $bool, 'labor_price' => $money, 'discount' => $money, 'paid' => array('type' => 'integer', 'description' => 'Toman the shop itself paid out for this job (courier, outside repair ...); internal, not on the customer\'s bill.'), 'paid_note' => $str, 'notes' => $str, 'media' => $media,
                    'parts' => array('type' => 'array', 'items' => $jpart), 'add_parts' => array('type' => 'array', 'items' => $jpart), 'recv' => array('type' => 'array', 'items' => self::obj(array('name' => $str, 'serial' => $str, 'note' => $str, 'has_box' => $bool), array('name'))))), false,
                function ($a, $t) { return self::save_record('job', $a, $t); }),
            'set_service_status' => array('Move a service job to another status.', self::obj(array('id' => $int, 'number' => $num, 'status' => array('type' => 'string', 'enum' => array_keys(MZC_Crm::$statuses))), array('status')), false,
                function ($a, $t) { $id = self::rid('job', $a); return $id ? self::api('job_status', $t, 'POST', array(), array('id' => $id, 'status' => $a['status'])) : self::not_found('Service', $a); }),
            'find_products' => array('Search the stock (name, brand, part number) with stock count and prices.', self::obj(array('query' => $str, 'category' => $cats, 'in_stock' => $bool) + $list), true,
                function ($a, $t) { return self::api('products', $t, 'GET', self::only($a, array('query' => 'q', 'category' => 'category', 'in_stock' => 'instock', 'page' => 'page')) + self::per($a)); }),
            'product_report' => array('A product\'s history: which suppliers it was bought from, when, how many and at what cost; which customers it went to (system or service), when and at what price; the stock now.', self::obj(array('id' => $int, 'query' => array('type' => 'string', 'description' => 'A name to find the product when the id is not known.'))), true,
                function ($a, $t) {
                    $id = isset($a['id']) ? (int) $a['id'] : 0;
                    if (!$id && !empty($a['query'])) { list($st, $d) = self::api('products', $t, 'GET', array('q' => (string) $a['query'], 'per' => 5)); if ($st >= 400) { return array($st, $d); } if (count($d['items']) !== 1) { return array(count($d['items']) ? 422 : 404, array('error' => count($d['items']) ? 'Several products match; pick an id.' : 'No product matches.', 'candidates' => $d['items'])); } $id = $d['items'][0]['id']; }
                    return self::api('product', $t, 'GET', array(), array(), array('id' => $id));
                }),
            'save_product' => array('Create (no id) or update a stock product. Stock is never set by hand: it comes from purchases and from the parts used.', self::obj($save + $new + array('id' => $int, 'name' => $str, 'category' => $cats, 'brand' => $str, 'sku' => array('type' => 'string', 'description' => 'Part number / barcode.'), 'sell_price' => $money, 'buy_price' => $money, 'warranty_months' => $int, 'notes' => $str)), false,
                function ($a, $t) { return self::api('product_save', $t, 'POST', array(), $a); }),
            'list_suppliers' => array('The suppliers (and warranty companies) a purchase can name, with their invoice counts.', self::obj(array()), true,
                function ($a, $t) { return self::api('suppliers', $t); }),
            'save_supplier' => array('Add or update a supplier.', self::obj(array('id' => $int, 'name' => $str, 'phone' => $str, 'notes' => $str), array('name')), false,
                function ($a, $t) {
                    if (!empty($a['id'])) { list($st, $d) = self::api('suppliers', $t); foreach ($st < 400 ? $d['items'] : array() as $v) { if ($v['id'] === (int) $a['id']) { $a += $v; } } }
                    return self::api('supplier_save', $t, 'POST', array(), $a);
                }),
            'list_purchases' => array('List purchase invoices (search by invoice number, supplier, product or serial).', self::obj(array('query' => $str, 'supplier_id' => $int) + $list), true,
                function ($a, $t) { return self::api('purchases', $t, 'GET', self::only($a, array('query' => 'q', 'supplier_id' => 'vendor', 'page' => 'page')) + self::per($a)); }),
            'get_purchase' => array('One purchase invoice with its lines.', self::obj(array('id' => $int), array('id')), true,
                function ($a, $t) { return self::api('purchase', $t, 'GET', array(), array(), array('id' => (int) $a['id'])); }),
            'save_purchase' => array('Enter (no id) or replace a supplier\'s purchase invoice. Each line names a product by product_id, or by name (+category) - an unknown name becomes a new product. Serial numbers: one per unit.',
                self::obj($save + $new + array('id' => $int, 'supplier_id' => $int, 'supplier_name' => array('type' => 'string', 'description' => 'When the supplier is not in list_suppliers (becomes a new one).'), 'invoice_no' => $str, 'bought_at' => $date, 'notes' => $str, 'force' => $bool,
                    'items' => array('type' => 'array', 'items' => self::obj(array('product_id' => $int, 'name' => $str, 'category' => $cats, 'qty' => $int, 'unit_cost' => $money, 'sell_price' => array('type' => 'integer', 'description' => 'Optional new selling price of the product.'), 'serials' => array('type' => 'array', 'items' => $str)), array('qty')))), array('items')), false,
                function ($a, $t) { $b = $a; if (isset($a['supplier_id'])) { $b['vendor_id'] = $a['supplier_id']; } if (isset($a['supplier_name'])) { $b['vendor_name'] = $a['supplier_name']; } return self::api('purchase_save', $t, 'POST', array(), $b); }),
            'stats' => array('Money and counts of a period: services (by day received: count per status, labor, parts, paid-out costs, discount, total, received, profit) and new computers (by day sold: count, sales, cost, profit), month by month, and the best-selling parts. Default: this Persian month.',
                self::obj(array('period' => array('type' => 'string', 'enum' => array('month', 'last', 'd30', 'year'), 'description' => 'this month, last month, last 30 days, this year (Persian calendar).'), 'from' => $date, 'to' => $date)), true,
                function ($a, $t) { $r = self::api('stats', $t, 'GET', self::only($a, array('period' => 'period', 'from' => 'from', 'to' => 'to'))); if (isset($r[1]['periods'])) { unset($r[1]['periods']); } return $r; }),
            'trace_serial' => array('Where a serial number has been: bought on which invoice from whom, in which system or service, sent to which warranty company.', self::obj(array('serial' => $str), array('serial')), true,
                function ($a, $t) { return self::api('serial', $t, 'GET', array('q' => (string) $a['serial'])); }),
            'list_test_reports' => array('The Mazesta Test app\'s reports sent to the site (newest first); those of the given service number first.', self::obj(array('query' => $str, 'number' => $str)), true,
                function ($a, $t) { return self::api('reports', $t, 'GET', self::only($a, array('query' => 'q', 'number' => 'service'))); }),
            'attach_test_report' => array('Attach a test report to a system or a service (empty report_id removes it).', self::obj(array('kind' => array('type' => 'string', 'enum' => array('build', 'job')), 'id' => $int, 'number' => $num, 'report_id' => $str), array('kind', 'report_id')), false,
                function ($a, $t) { $id = self::rid($a['kind'] === 'build' ? 'build' : 'job', $a); return $id ? self::api('attach', $t, 'POST', array(), array('kind' => $a['kind'], 'id' => $id, 'report_id' => (string) $a['report_id'])) : self::not_found('Record', $a); }),
            'checklist_keys' => array('The keys and labels of the checklists: recv (what came in with the device) and check (before it leaves).', self::obj(array('device_type' => $dtype), array('device_type')), true,
                function ($a, $t) { $o = array(); foreach (MZC_Crm::$checklists as $l => $x) { if (isset($x[$a['device_type']])) { $o[$l] = $x[$a['device_type']]; } } return array(200, $o); }),
            'overview' => array('How many systems and services are in each status, and the customers due for a call today.', self::obj(array()), true,
                function ($a, $t) { list($st, $d) = self::api('counts', $t); if ($st >= 400) { return array($st, $d); } foreach ($d as $k => $x) { $d[$k] = array_filter($x); } list($s2, $f) = self::api('followups', $t); if ($s2 < 400) { $d['followups_due'] = count($f['items']); } return array(200, $d); }),
            // ---- the shop's coordination ----
            'list_followups' => array('Customers who are due for a call (their record, what was said last, the day).', self::obj($list), true,
                function ($a, $t) { return self::slice(self::api('followups', $t), $a, null); }),
            'save_call' => array('Write down a call with the customer of a service or a system; next_at = the day to call again.', self::obj($new + array('kind' => array('type' => 'string', 'enum' => array('job', 'build')), 'id' => $int, 'number' => $num, 'reason' => array('type' => 'string', 'enum' => array_keys(MZC_Crm::$call_reasons)), 'result' => array('type' => 'string', 'enum' => array_keys(MZC_Crm::$call_results)), 'note' => $str, 'next_at' => $date), array('kind', 'result')), false,
                function ($a, $t) { $id = self::rid($a['kind'] === 'build' ? 'build' : 'job', $a); if (!$id) { return self::not_found('Record', $a); } unset($a['id'], $a['number']); return self::api('call_save', $t, 'POST', array(), array('ref' => $id) + $a); }),
            'list_tasks' => array('Tasks of the team. box: mine (my turn now), review (waiting for my approval), sent (I gave), done, all (open ones). Or the tasks of one record (kind + id or number).', self::obj(array('box' => array('type' => 'string', 'enum' => array('mine', 'review', 'sent', 'done', 'all')), 'query' => $str, 'kind' => array('type' => 'string', 'enum' => array('job', 'build')), 'id' => $int, 'number' => $num) + $list), true,
                function ($a, $t) {
                    $q = self::only($a, array('box' => 'box', 'query' => 'q')) + array('box' => 'mine');
                    if (!empty($a['kind'])) { $id = self::rid($a['kind'] === 'build' ? 'build' : 'job', $a); if (!$id) { return self::not_found('Record', $a); } $q += array('ref_kind' => $a['kind'] === 'build' ? 'build' : 'job', 'ref_id' => $id); }
                    return self::slice(self::api('tasks', $t, 'GET', $q), $a, function ($x) {
                        $s = isset($x['steps'][$x['step']]) ? $x['steps'][$x['step']] : null;
                        return self::pick($x, array('id', 'title', 'status', 'percent', 'due_at', 'due_at_j', 'ref_label', 'customer_name', 'mine')) + ($x['priority'] ? array('urgent' => true) : array())
                            + ($s ? array('step' => $s['title'], 'turn' => implode(', ', array_merge(array_column($s['users'], 'name'), array_column($s['roles'], 'label')))) : array());
                    });
                }),
            'get_task' => array('One task with its steps and history.', self::obj(array('id' => $int), array('id')), true,
                function ($a, $t) { return self::api('task', $t, 'GET', array(), array(), array('id' => (int) $a['id'])); }),
            'task_options' => array('Who and what a task can name: people (id), roles (key), ready-made workflows (flow id).', self::obj(array()), true,
                function ($a, $t) {
                    list($st, $d) = self::api('flows', $t); if ($st >= 400) { return array($st, $d); }
                    return array(200, array('people' => array_map(function ($p) { return self::pick($p, array('id', 'name', 'roles')); }, MZC_Tasks::team()), 'roles' => array_map(function ($r) { return $r['label']; }, MZC_Staff::roles()),
                        'flows' => array_map(function ($f) { return self::pick($f, array('id', 'name', 'kind')); }, array_values(array_filter($d['items'], function ($f) { return !empty($f['active']); })))));
                }),
            'save_task' => array('Give a task (no id) or change one you made. A new one needs title + steps, or flow_id (a ready-made workflow). `steps` replaces the list; each step is for people (ids) and/or roles (task_options).',
                self::obj($save + $new + array('id' => $int, 'title' => $str, 'body' => $str, 'due_at' => $date, 'urgent' => $bool, 'confirm' => array('type' => 'boolean', 'description' => 'I approve it at the end.'), 'flow_id' => $int, 'customer_id' => $int, 'record_kind' => array('type' => 'string', 'enum' => array('job', 'build')), 'record_id' => $int, 'number' => $num,
                    'steps' => array('type' => 'array', 'items' => self::obj(array('title' => $str, 'users' => array('type' => 'array', 'items' => $int), 'roles' => array('type' => 'array', 'items' => $str), 'hint' => $str), array('title'))))), false,
                function ($a, $t) {
                    $b = array_diff_key($a, array('urgent' => 1, 'record_kind' => 1, 'record_id' => 1, 'number' => 1)); if (isset($a['urgent'])) { $b['priority'] = $a['urgent'] ? 1 : 0; }
                    if (!empty($a['record_kind'])) { $k = $a['record_kind'] === 'build' ? 'build' : 'job'; $id = self::rid($k, array('id' => isset($a['record_id']) ? $a['record_id'] : 0) + $a); if (!$id) { return self::not_found('Record', $a); } $b['ref_kind'] = $k; $b['ref_id'] = $id; }
                    return self::api('task_save', $t, 'POST', array(), $b);
                }),
            'task_action' => array('Move a task: done (this step is finished), progress (percent), fail (needs a note), resume, back (needs a note), note, confirm / reject (approval), cancel, reopen.', self::obj($new + array('id' => $int, 'action' => array('type' => 'string', 'enum' => array('done', 'progress', 'fail', 'resume', 'back', 'note', 'confirm', 'reject', 'cancel', 'reopen')), 'note' => $str, 'progress' => $int, 'step' => array('type' => 'integer', 'description' => 'The step number you read (get_task.step): refused if the task has moved on.')), array('id', 'action')), false,
                function ($a, $t) { $a['task'] = (int) $a['id']; unset($a['id']); return self::api('act', $t, 'POST', array(), $a); }),
            'list_shortages' => array('Parts the shop needs to buy (asked by the staff or an invoice). Default: the ones still pending.', self::obj(array('status' => array('type' => 'string', 'enum' => array_merge(array('pending', 'active', 'all'), array_keys(MZC_Desk_Api::$short_statuses))), 'query' => $str) + $list), true,
                function ($a, $t) { $a += array('status' => 'pending'); return self::api('shortages', $t, 'GET', self::only($a, array('status' => 'status', 'query' => 'q', 'page' => 'page')) + self::per($a)); }),
            'save_shortage' => array('Ask for a part to be bought (no id) or answer / move a request (id). answer = the buyer\'s reply.', self::obj($save + $new + array('id' => $int, 'name' => $str, 'qty' => $int, 'kind' => array('type' => 'string', 'enum' => array_keys(MZC_Desk_Api::$short_kinds)), 'ref' => array('type' => 'string', 'description' => 'The invoice / service number it is for.'), 'customer_id' => $int, 'note' => $str, 'status' => array('type' => 'string', 'enum' => array_keys(MZC_Desk_Api::$short_statuses)), 'answer' => $str, 'supplier_id' => $int)), false,
                function ($a, $t) { if (isset($a['answer'])) { $a['ans_note'] = $a['answer']; } if (isset($a['supplier_id'])) { $a['vendor_id'] = $a['supplier_id']; } unset($a['answer'], $a['supplier_id']); return self::api('shortage_save', $t, 'POST', array(), $a); }),
            'list_warranty' => array('Parts sent to warranty companies. status: open (not handed over yet), sent (still there), back (came back).', self::obj(array('status' => array('type' => 'string', 'enum' => array('open', 'sent', 'back')), 'query' => $str) + $list), true,
                function ($a, $t) { return self::api('ships', $t, 'GET', self::only($a, array('status' => 'status', 'query' => 'q', 'page' => 'page')) + self::per($a)); }),
            'save_warranty' => array('Enter a part sent to a warranty company (no id) or change one: fields left out keep their value.', self::obj($save + $new + array('id' => $int, 'part_name' => $str, 'serial' => $str, 'problem' => $str, 'company_id' => $int, 'company_name' => array('type' => 'string', 'description' => 'When it is not in list_suppliers.'), 'sent_at' => $date, 'tracking' => $str, 'vendor_reply' => $str, 'received_at' => $date,
                    'fix_notes' => $str, 'back_part' => $str, 'back_serial' => $str, 'shelf' => $str, 'picked_up' => $bool, 'owner' => array('type' => 'string', 'enum' => array('mazesta', 'customer')), 'customer_id' => $int, 'ref' => array('type' => 'string', 'description' => 'Service number.'), 'customer_reply' => $str)), false,
                function ($a, $t) { if (isset($a['company_id'])) { $a['vendor_id'] = $a['company_id']; } if (isset($a['company_name'])) { $a['vendor_new'] = $a['company_name']; } unset($a['company_id'], $a['company_name']); return self::api('ship_save', $t, 'POST', array(), $a); }),
            // ---- accounting ----
            'list_invoices' => array('List sales invoices, returns and proformas (kind), or the ready-made invoice templates (kind=template). Search by number, customer, product or serial.', self::obj(array('kind' => $ikind, 'status' => array('type' => 'string', 'enum' => array_keys(MZC_Acc::$statuses)), 'query' => $str, 'customer_id' => $int, 'from' => $date, 'to' => $date) + $list), true,
                function ($a, $t) { return self::api('invoices', $t, 'GET', self::only($a, array('kind' => 'kind', 'status' => 'status', 'query' => 'q', 'customer_id' => 'customer', 'from' => 'from', 'to' => 'to', 'page' => 'page')) + self::per($a)); }),
            'get_invoice' => array('One invoice with its lines and payments, by id, or by its number and kind (default sale).', self::obj(array('id' => $int, 'number' => $int, 'kind' => $ikind)), true,
                function ($a, $t) { $id = self::iid($a); return $id ? self::api('invoice', $t, 'GET', array(), array(), array('id' => $id)) : self::not_found('Invoice', $a); }),
            'save_invoice' => array('Make (no id) or change a DRAFT invoice, proforma or template. A final invoice cannot change (void it or make a return). Lines name stock products by product_id (find_products) so price, cost and stock follow; free lines (assembly, Windows install) need name and unit_price. `items` replaces all lines. Then call invoice_action finalize to give it a number.',
                self::obj($save + $new + $cust + array('id' => $int, 'kind' => $ikind, 'title' => array('type' => 'string', 'description' => 'Template name, or a short description.'), 'at' => $date, 'valid_until' => $date, 'discount' => $money, 'tax_pct' => array('type' => 'number', 'description' => 'VAT percent; default from settings.'), 'notes' => $str,
                    'items' => array('type' => 'array', 'items' => self::obj(array('product_id' => $int, 'name' => $str, 'qty' => $int, 'unit_price' => $money, 'serials' => array('type' => 'array', 'items' => $str), 'warranty_months' => $int)))), array()), false,
                function ($a, $t) { $b = $a; if (isset($a['customer_mobile'])) { $b['c_mobile'] = $a['customer_mobile']; } if (isset($a['customer_name'])) { $b['c_name'] = $a['customer_name']; } if (!empty($a['id'])) { list($st, $d) = self::api('invoice', $t, 'GET', array(), array(), array('id' => (int) $a['id'])); if ($st >= 400) { return array($st, $d); } } return self::api('invoice_save', $t, 'POST', array(), $b); }),
            'invoice_action' => array('finalize: a draft sale/return gets its number and moves the stock (make_build: also queue a new computer for assembly from its parts). void: cancel a final invoice or a proforma (reason needed). copy: a new draft of `to_kind` from this one (template or proforma -> sale, sale -> return or template).',
                self::obj(array('id' => $int, 'number' => $int, 'kind' => $ikind, 'action' => array('type' => 'string', 'enum' => array('finalize', 'void', 'copy')), 'make_build' => $bool, 'reason' => $str, 'to_kind' => $ikind, 'customer_id' => $int), array('action')), false,
                function ($a, $t) {
                    $id = self::iid($a); if (!$id) { return self::not_found('Invoice', $a); }
                    if ($a['action'] === 'copy') { return self::api('copy', $t, 'POST', array(), array('id' => $id, 'kind' => isset($a['to_kind']) ? $a['to_kind'] : 'sale', 'customer_id' => isset($a['customer_id']) ? (int) $a['customer_id'] : 0)); }
                    return self::api($a['action'] === 'void' ? 'void' : 'finalize', $t, 'POST', array(), array('id' => $id, 'make_build' => !empty($a['make_build']), 'reason' => isset($a['reason']) ? (string) $a['reason'] : ''));
                }),
            'save_payment' => array('Record money: direction in (received: a customer\'s deposit, set customer_id and invoice_id if it pays one) or out (paid: to a supplier vendor_id, back to a customer, or an expense with category and no party). A customer\'s deposit into the account of another person for us: via_id (that person\'s supplier id) and via_account. method cheque needs cheque {no, bank, due_at}.',
                self::obj($save + $new + array('id' => $int, 'direction' => array('type' => 'string', 'enum' => array('in', 'out')), 'amount' => $money, 'method' => array('type' => 'string', 'enum' => array_keys(MZC_Acc::$methods)), 'account' => array('type' => 'string', 'description' => 'Which cash box / bank account / POS.'), 'at' => $date,
                    'customer_id' => $int, 'vendor_id' => $int, 'via_id' => $int, 'via_account' => $str, 'invoice_id' => $int, 'purchase_id' => $int, 'category' => array('type' => 'string', 'description' => 'Expense heading: ' . implode('، ', MZC_Acc::expense_heads())), 'tx' => $str, 'notes' => $str,
                    'cheque' => self::obj(array('no' => $str, 'bank' => $str, 'due_at' => $date))), array('amount')), false,
                function ($a, $t) { return self::api('payment_save', $t, 'POST', array(), $a); }),
            'list_payments' => array('Payments received and paid (filter by customer, supplier, invoice, direction, method, account, expense=true for expenses only, dates).', self::obj(array('customer_id' => $int, 'vendor_id' => $int, 'invoice_id' => $int, 'direction' => array('type' => 'string', 'enum' => array('in', 'out')), 'method' => $str, 'account' => $str, 'expense' => $bool, 'from' => $date, 'to' => $date, 'query' => $str) + $list), true,
                function ($a, $t) { return self::api('payments', $t, 'GET', self::only($a, array('customer_id' => 'customer', 'vendor_id' => 'vendor', 'invoice_id' => 'invoice', 'direction' => 'direction', 'method' => 'method', 'account' => 'account', 'expense' => 'expense', 'from' => 'from', 'to' => 'to', 'query' => 'q', 'page' => 'page')) + self::per($a)); }),
            'list_cheques' => array('Cheques received (direction in) and written by the shop (out). due=soon: pending ones due within the reminder days; due=late: pending and past due.', self::obj(array('due' => array('type' => 'string', 'enum' => array('soon', 'late')), 'status' => array('type' => 'string', 'enum' => array_keys(MZC_Acc::$cheque_statuses)), 'direction' => array('type' => 'string', 'enum' => array('in', 'out')), 'query' => $str) + $list), true,
                function ($a, $t) { return self::api('cheques', $t, 'GET', self::only($a, array('due' => 'due', 'status' => 'status', 'direction' => 'direction', 'query' => 'q', 'page' => 'page')) + self::per($a)); }),
            'save_cheque' => array('Enter a cheque or change one (e.g. status cleared / bounced). pay=true also records it as a payment of that customer or supplier.', self::obj($save + $new + array('id' => $int, 'direction' => array('type' => 'string', 'enum' => array('in', 'out')), 'no' => $str, 'bank' => $str, 'amount' => $money, 'issued_at' => $date, 'due_at' => $date, 'customer_id' => $int, 'vendor_id' => $int, 'party' => $str, 'status' => array('type' => 'string', 'enum' => array_keys(MZC_Acc::$cheque_statuses)), 'notes' => $str, 'pay' => $bool)), false,
                function ($a, $t) { return self::api('cheque_save', $t, 'POST', array(), $a); }),
            'customer_account' => array('A person\'s whole account: running balance (positive = they owe us), invoices, payments, cheques, purchases from them, and received: what customers paid into their account for us.', self::obj(array('customer_id' => $int), array('customer_id')), true,
                function ($a, $t) { return self::api('customer_account', $t, 'GET', array(), array(), array('id' => (int) $a['customer_id'])); }),
            'accounting_summary' => array('The money of a period: sales, returns, profit, money in/out by method, expenses by heading; and now: account balances, cheques due soon, the customers who owe most.', self::obj(array('period' => array('type' => 'string', 'enum' => array('month', 'last', 'd30', 'year')), 'from' => $date, 'to' => $date)), true,
                function ($a, $t) { $r = self::api('summary', $t, 'GET', self::only($a, array('period' => 'period', 'from' => 'from', 'to' => 'to'))); if (isset($r[1]['periods'])) { unset($r[1]['periods']); } return $r; }),
        );
    }

    /** The invoice a tool names: `id`, or `number` of `kind` (default sale). 0 when not found. */
    private static function iid($a)
    {
        if (!empty($a['id'])) { return (int) $a['id']; }
        if (empty($a['number'])) { return 0; }
        $db = MZC_Crm_Db::db(); return $db ? (int) $db->get_var($db->prepare('SELECT id FROM `' . MZC_Crm_Db::t('invoices') . '` WHERE kind = %s AND no = %d', isset($a['kind'], MZC_Acc::$kinds[$a['kind']]) ? $a['kind'] : 'sale', (int) MZC_Crm::digits((string) $a['number']))) : 0;
    }

    /** The area and level each tool needs (the API checks again; this keeps tools the person may not use out of the model's sight). Tools not listed need only a sign-in. */
    private static $need = array(
        'list_customers' => array('customers', 1), 'get_customer' => array('customers', 1), 'save_customer' => array('customers', 2),
        'list_systems' => array('builds', 1), 'get_system' => array('builds', 1), 'save_system' => array('builds', 2), 'set_system_status' => array('builds', 1),
        'list_services' => array('jobs', 1), 'get_service' => array('jobs', 1), 'save_service' => array('jobs', 2), 'set_service_status' => array('jobs', 2),
        'save_product' => array('stock', 2), 'list_suppliers' => array('stock', 1), 'save_supplier' => array('stock', 2),
        'list_purchases' => array('stock', 1), 'get_purchase' => array('stock', 1), 'save_purchase' => array('stock', 2),
        'list_warranty' => array('ships', 1), 'save_warranty' => array('ships', 2),
        'stats' => array('reports', 1), 'list_test_reports' => array('tests', 1), 'attach_test_report' => array('tests', 2),
        'list_invoices' => array('accounting', 1), 'get_invoice' => array('accounting', 1), 'save_invoice' => array('accounting', 2), 'invoice_action' => array('accounting', 2), 'list_payments' => array('accounting', 1),
        'save_payment' => array('payments', 2), 'list_cheques' => array('accounting', 1), 'save_cheque' => array('accounting', 2), 'customer_account' => array('payments', 1), 'accounting_summary' => array('accounting', 1),
    );

    /** The signed-in person's level per area (empty when the token is no longer good). */
    private static function perms($token)
    {
        $a = MZC_Staff::auth(self::request('GET', array(), array(), $token));
        return $a instanceof WP_REST_Response ? array() : MZC_Staff::perms_of($a['id']);
    }

    private static function allowed($name, $perms)
    {
        if (!isset(self::$need[$name])) { return (bool) array_filter($perms); }
        list($area, $lvl) = self::$need[$name];
        return isset($perms[$area]) && $perms[$area] >= $lvl;
    }

    private static function tools($token)
    {
        $out = array(); $perms = self::perms($token);
        foreach (self::defs() as $name => $d) { if (!self::allowed($name, $perms)) { continue; } $out[] = array('name' => $name, 'description' => $d[0], 'inputSchema' => $d[1], 'annotations' => $d[2] ? array('readOnlyHint' => true) : array('destructiveHint' => $name === 'invoice_action')); }
        return $out;
    }

    private static function per($a) { return array('per' => isset($a['limit']) ? max(1, min(50, (int) $a['limit'])) : self::PER); }

    /** A page of an answer that comes whole (tasks, follow-ups), each row through $cut. */
    private static function slice($r, $a, $cut)
    {
        if ($r[0] >= 400) { return $r; }
        $per = self::per($a)['per']; $rows = array_slice($r[1]['items'], (max(1, isset($a['page']) ? (int) $a['page'] : 1) - 1) * $per, $per);
        return array(200, array('total' => count($r[1]['items']), 'items' => $cut ? array_map($cut, $rows) : $rows));
    }

    /** The tool arguments renamed to the API's query names, empty ones left out. */
    private static function only($a, $map) { $o = array(); foreach ($map as $k => $q) { if (isset($a[$k]) && $a[$k] !== '' && is_scalar($a[$k])) { $o[$q] = is_bool($a[$k]) ? (int) $a[$k] : $a[$k]; } } return $o; }
}
