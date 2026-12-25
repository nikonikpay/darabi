package com.mazesta.staff;

import com.google.zxing.*;
import com.google.zxing.common.BitMatrix;

/** Draws codes into a camera frame lying on its side, as a phone held upright gives it, and reads them back. Run by tools/build-phone.ps1. */
public class DecoderTest {
    static final int W = 1920, H = 1080;
    /** px, py: the code's middle as the person sees it, on a picture H across and W high. */
    static byte[] shot(BarcodeFormat f, String text, int cw, int ch, int px, int py, boolean onSide, byte[] into) throws Exception {
        BitMatrix m = new MultiFormatWriter().encode(text, f, cw, ch); byte[] g = into; if (g == null) { g = new byte[W * H]; java.util.Arrays.fill(g, (byte) 200); }
        for (int y = 0; y < m.getHeight(); y++) for (int x = 0; x < m.getWidth(); x++) { int X = px + (onSide ? y - m.getHeight() / 2 : x - m.getWidth() / 2), Y = py + (onSide ? x - m.getWidth() / 2 : y - m.getHeight() / 2); g[(H - 1 - X) * W + Y] = (byte) (m.get(x, y) ? 40 : 215); } return g;
    }
    static String read(byte[] g) { Decoder d = new Decoder(); for (int i = 0; i < 4; i++) { String t = d.frame(g, W, H); if (t != null) return t; } return null; }
    static void check(String name, String want, String got) { if (!java.util.Objects.equals(want, got)) throw new AssertionError(name + ": " + got); System.out.println("ok " + name); }
    public static void main(String[] a) throws Exception {
        String card = "https://www.dfmrendering.com/?mz=b:140510077"; int x = H / 2, y = W / 2;
        check("the card of a case", card, read(shot(BarcodeFormat.QR_CODE, card, 400, 400, x, y, false, null)));
        check("a goods barcode", "8806094215045", read(shot(BarcodeFormat.EAN_13, "8806094215045", 600, 200, x, y, false, null)));
        check("a serial", "S7DNNJ0X123456", read(shot(BarcodeFormat.CODE_128, "S7DNNJ0X123456", 700, 120, x, y, false, null)));
        check("a serial held on its side", "S7DNNJ0X123456", read(shot(BarcodeFormat.CODE_128, "S7DNNJ0X123456", 500, 120, x, y, true, null)));
        check("Code 39", "SN-0042", read(shot(BarcodeFormat.CODE_39, "SN-0042", 700, 120, x, y, false, null)));
        check("only the code in the box", "RIGHT-ONE-1", read(shot(BarcodeFormat.CODE_128, "OTHER-ONE-2", 600, 100, x, 300, false, shot(BarcodeFormat.CODE_128, "RIGHT-ONE-1", 600, 100, x, y, false, null))));
        check("an empty picture", null, read(shot(BarcodeFormat.QR_CODE, card, 300, 300, x, 300, false, null)));
        byte[] first = shot(BarcodeFormat.CODE_39, "AAA111", 600, 120, x, y, false, null); Decoder d = new Decoder(); check("one reading alone is not enough", null, d.frame(first, W, H));
    }
}
