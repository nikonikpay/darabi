<?php
// The theme's preview switch and the way back, on a local test site: old -> preview -> new -> old, seen from outside, and what the change left behind.
// php preview-test.php <path of a local test WordPress with the themes "mazesta" and "ipsum" (any other theme)>. It changes that site's active theme and leaves "mazesta" on.
$_SERVER['HTTP_HOST']='127.0.0.1:8089'; require $argv[1].'/wp-load.php'; if(!in_array(parse_url(home_url(),PHP_URL_HOST),['127.0.0.1','localhost'],true)) exit("only for a local test site
"); require_once ABSPATH.'wp-admin/includes/plugin.php'; global $wpdb;
$B='http://127.0.0.1:8089'; $bad=0; function ok($n,$v){global $bad; echo ($v?'ok  ':'FAIL'),"  $n\n"; if(!$v)$bad++;}
activate_plugin('mazesta-theme-preview/mazesta-theme-preview.php');
$ck=function($id){ $e=time()+3600; $t=WP_Session_Tokens::get_instance($id)->create($e); return [LOGGED_IN_COOKIE=>wp_generate_auth_cookie($id,$e,'logged_in',$t),AUTH_COOKIE=>wp_generate_auth_cookie($id,$e,'auth',$t),'_t'=>$t]; };
$get=function($u,$c=[]) use($B){ $h=[]; $t=$c['_t']??''; unset($c['_t']); $s=[]; foreach($c as $k=>$v)$s[]="$k=".rawurlencode($v); $x=curl_init($B.$u); curl_setopt_array($x,[CURLOPT_RETURNTRANSFER=>1,CURLOPT_HEADER=>1,CURLOPT_COOKIE=>implode('; ',$s),CURLOPT_TIMEOUT=>40]); $r=(string)curl_exec($x); $n=curl_getinfo($x,CURLINFO_HEADER_SIZE); return [substr($r,0,$n),substr($r,$n),curl_getinfo($x,CURLINFO_HTTP_CODE)]; };
$new=fn($r)=>str_contains($r[1],'themes/mazesta/assets/theme.css');
$state=fn()=>md5(serialize([$wpdb->get_results("SELECT ID,post_content,post_name,post_status,post_parent,post_type FROM $wpdb->posts WHERE post_type NOT IN ('revision','customize_changeset') ORDER BY ID"),$wpdb->get_results("SELECT term_id,slug,name FROM $wpdb->terms ORDER BY term_id"),get_option('permalink_structure'),array_diff_key((array)get_option('theme_mods_ipsum'),['sidebars_widgets'=>1]),get_option('page_on_front'),get_option('show_on_front'),get_option('page_for_posts')]));
switch_theme('ipsum'); $m=get_theme_mods(); set_theme_mod('nav_menu_locations',['main-menu'=>($wpdb->get_var("SELECT term_id FROM $wpdb->term_taxonomy WHERE taxonomy='nav_menu' LIMIT 1")?:1)]); set_theme_mod('custom_logo',7);
$before=$state(); $hb=md5($get('/')[1]);
$adm=get_user_by('login','tester')->ID; $a=$ck($adm);
$sub=wp_insert_user(['user_login'=>'prev_sub','user_pass'=>wp_generate_password(),'role'=>'shop_manager']); $s=$ck($sub);
$key=function($id,$t){ return hash_hmac('sha256',$id.'|'.$t,wp_salt('auth')); };
ok('a visitor sees the old theme',!$new($get('/'))); ok('the administrator without the switch: old',!$new($get('/',$a)));
$on=$a+['mz_theme_preview'=>$key($adm,$a['_t'])]; $r=$get('/',$on);
ok('the administrator with the switch: new',$new($r)&&$r[2]===200); ok('and that page may not be stored',(bool)preg_match('/cache-control:[^\n]*no-store/i',$r[0])); ok('with the way out in sight',str_contains($r[1],'پایان پیش‌نمایش'));
foreach(['/shop/','/contactus/','/my-account/','/product-category/cpu/'] as $u) ok("preview of $u",$new($get($u,$on)));
ok('the cookie without the sign-in: old',!$new($get('/',['mz_theme_preview'=>$on['mz_theme_preview']])));
ok('a made-up cookie: old',!$new($get('/',$a+['mz_theme_preview'=>str_repeat('a',64)])));
ok('a shop manager with a cookie of their own: old',!$new($get('/',$s+['mz_theme_preview'=>$key($sub,$s['_t'])])));
ok('switching on without a nonce is refused',$get('/wp-admin/admin-post.php?action=mz_theme_preview&do=on',$a)[2]===403);
ok('a visitor afterwards still sees the old theme',!$new($get('/'))); ok('the saved theme is still the old one',get_option('stylesheet')==='ipsum');
switch_theme('mazesta'); wp_cache_flush(); ok('changed: a visitor sees the new theme',$new($get('/')));
foreach(['/shop/','/category/dfm-news/','/cart/','/story/gen-ai-265/'] as $u) ok("new: $u is 200",$get($u)[2]===200);
switch_theme('ipsum'); wp_cache_flush(); ok('back: a visitor sees the old theme',!$new($get('/')));
ok('back: texts, slugs, terms, menus and front page as before',$state()===$before);
switch_theme('mazesta'); require_once ABSPATH.'wp-admin/includes/user.php'; wp_delete_user($sub); echo $bad?"$bad FAILED\n":"all ok\n";
