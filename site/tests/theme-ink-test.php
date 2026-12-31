<?php
// php site/tests/theme-ink-test.php : the colours of old texts in the theme's own (site/mazesta-theme/inc/legacy.php).
define( 'ABSPATH', __DIR__ );
function add_action() {}
function add_filter() {}
require __DIR__ . '/../mazesta-theme/inc/legacy.php';
$cases = array(
	'color:#334155!important'                       => 'color:var(--paper)!important',
	'color: #64748b; margin:0'                      => 'color: var(--paper-2); margin:0',
	'background:#f8faff!important;color:#151a22'    => 'background:var(--ink-2)!important;color:var(--paper)',
	'background:#1e3a8a;color:#fff'                 => 'background:#1e3a8a;color:#fff',
	'background:#fecd08;color:#111'                 => 'background:#fecd08;color:#17160f',
	'background:#1e3a8a'                            => 'background:#1e3a8a;color:#fff',
	'border:1px solid #e1e8f0'                      => 'border:1px solid var(--rule-2)',
	'background:url(data:image/png;base64,AA) #fff' => 'background:url(data:image/png;base64,AA) #fff',
	'color:inherit;text-align:center'               => 'color:inherit;text-align:center',
);
foreach ( $cases as $in => $want ) {
	$got = mz_ink_css( $in );
	if ( $got !== $want ) {
		fwrite( STDERR, "$in\n  want $want\n  got  $got\n" );
		exit( 1 );
	}
}
echo count( $cases ), " ok\n";
