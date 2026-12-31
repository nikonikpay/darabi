<?php
// php elementor-pro-test.php <local test WordPress> <its address>. Elementor Pro swaps the template of every page without one of its own (at 11), takes the header and footer of a theme
// that registers neither, and prints its popups in the footer. A stand-in does the same three things here; nothing of it may reach a page of the theme, and nothing of the real Elementor either, if it is on: run it once with the plugin on and once off. "mazesta" must be the active theme.
[ , $wp, $url ] = $argv;
$plugin = $wp . '/wp-content/mu-plugins/zz-fake-elementor-pro.php';
$stub   = $wp . '/wp-content/zz-fake-pro-template.php';
file_put_contents( $stub, '<?php get_header(); echo "FAKEPRO-TEMPLATE"; get_footer();' );
file_put_contents( $plugin, <<<'PHP'
<?php
class Fake_Pro {
	public $has = array();
	public function __construct() {
		add_filter( 'template_include', fn( $t ) => is_singular() && ! in_array( get_post_meta( get_the_ID(), '_wp_page_template', true ), array( '', 'default' ), true ) ? $t : WP_CONTENT_DIR . '/zz-fake-pro-template.php', 11 );
		add_action( 'template_redirect', function () { do_action( 'elementor/theme/register_locations', $this ); foreach ( array( 'header', 'footer' ) as $l ) { if ( ! isset( $this->has[ $l ] ) ) { add_action( 'get_' . $l, fn() => print 'FAKEPRO-' . strtoupper( $l ) ); } } } );
		add_action( 'wp_footer', array( $this, 'print_popups' ) );
	}
	public function register_core_location( $l, $a = array() ) { $this->has[ $l ] = 1; }
	public function print_popups() { echo 'FAKEPRO-POPUP'; }
}
new Fake_Pro();
PHP
);
sleep( 3 );
$bad = 0;
try {
	$pages = json_decode( (string) file_get_contents( $url . '/wp-json/wp/v2/pages?per_page=100&_fields=link' ), true );
	$links = array_column( $pages, 'link' );
	foreach ( array( 'posts', 'product', 'categories', 'product_cat', 'product_brand' ) as $type ) {
		$links = array_merge( $links, array_column( json_decode( (string) file_get_contents( "$url/wp-json/wp/v2/$type?per_page=1&_fields=link" ), true ), 'link' ) );
	}
	foreach ( $links as $link ) {
		$html = (string) file_get_contents( preg_replace_callback( "/[^\x20-\x7e]+/", fn( $m ) => rawurlencode( $m[0] ), $link ) );
		if ( preg_match( '~FAKEPRO-|data-elementor-type|plugins/(elementor|bdthemes-element-pack)|uploads/elementor/css~', $html ) || 1 !== substr_count( $html, 'class="h-header"' ) || 1 !== substr_count( $html, '<h1' ) ) {
			echo 'BAD ', rawurldecode( $link ), "\n";
			++$bad;
		}
	}
	echo count( $links ), ' addresses, ', $bad, " taken over\n";
} finally {
	unlink( $plugin );
	unlink( $stub );
}
exit( $bad || count( $links ) < 10 ? 1 : 0 );
