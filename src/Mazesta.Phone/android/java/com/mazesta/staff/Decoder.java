package com.mazesta.staff;

import com.google.zxing.*;
import com.google.zxing.common.HybridBinarizer;
import java.util.*;

/** Finds the code inside the box drawn on the camera's picture. No Android in here, so tools/build-phone.ps1 tests it on the PC at every build. */
final class Decoder {
    /** The box: this share of the picture's narrow side across, and this share of it high. Only what is inside is read: a carton carries several barcodes. */
    static final float WIDE = 0.86f, HIGH = 0.55f;
    private final MultiFormatReader reader = new MultiFormatReader(); private boolean turned; private String last = "";

    Decoder() {
        Map<DecodeHintType, Object> h = new EnumMap<>(DecodeHintType.class); h.put(DecodeHintType.TRY_HARDER, true);
        h.put(DecodeHintType.POSSIBLE_FORMATS, EnumSet.of(BarcodeFormat.QR_CODE, BarcodeFormat.DATA_MATRIX, BarcodeFormat.EAN_13, BarcodeFormat.EAN_8, BarcodeFormat.UPC_A, BarcodeFormat.UPC_E, BarcodeFormat.CODE_128, BarcodeFormat.CODE_39)); reader.setHints(h);
    }

    /** One camera frame (its grey plane, lying on its side as sensors give it). The text once two frames agree, for Code 39 has no check digit; else null. */
    String frame(byte[] grey, int w, int h) {
        int across = (int) (h * WIDE), high = (int) (h * HIGH), left = (w - high) / 2, top = (h - across) / 2; LuminanceSource s;
        if (turned = !turned) { // upright, as the person sees it: barcodes are read along rows
            byte[] up = new byte[across * high]; for (int y = 0; y < high; y++) for (int x = 0; x < across; x++) up[y * across + x] = grey[(top + across - 1 - x) * w + left + y];
            s = new PlanarYUVLuminanceSource(up, across, high, 0, 0, across, high, false);
        } else s = new PlanarYUVLuminanceSource(grey, w, h, left, top, high, across, false);
        try { String t = reader.decodeWithState(new BinaryBitmap(new HybridBinarizer(s))).getText().trim(); boolean sure = !t.isEmpty() && t.equals(last); last = t; return sure ? t : null; }
        catch (NotFoundException e) { return null; } finally { reader.reset(); }
    }
}
