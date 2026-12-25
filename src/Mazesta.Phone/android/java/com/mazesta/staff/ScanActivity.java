package com.mazesta.staff;

import android.Manifest;
import android.app.Activity;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.graphics.Color;
import android.graphics.drawable.GradientDrawable;
import android.hardware.Camera;
import android.os.Bundle;
import android.view.*;
import android.widget.*;
import java.io.IOException;
import java.util.List;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

/** The camera with a box in the middle; gives back the text of the code held in it. ponytail: the old Camera API, a fifth of the code of Camera2; move when a phone turns up that refuses it. */
@SuppressWarnings("deprecation")
public class ScanActivity extends Activity implements SurfaceHolder.Callback, Camera.PreviewCallback {
    private final ExecutorService worker = Executors.newSingleThreadExecutor(); private final Decoder decoder = new Decoder();
    private Camera camera; private SurfaceView view; private TextView say; private Button torch, settings; private View box; private int w, h; private boolean surface, light;

    @Override protected void onCreate(Bundle saved) {
        super.onCreate(saved); getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON); float dp = getResources().getDisplayMetrics().density;
        FrameLayout root = new FrameLayout(this); root.setBackgroundColor(Color.BLACK); root.setLayoutDirection(View.LAYOUT_DIRECTION_RTL); view = new SurfaceView(this); view.getHolder().addCallback(this); root.addView(view, new FrameLayout.LayoutParams(-1, -1, Gravity.CENTER));
        int wide = getResources().getDisplayMetrics().widthPixels; box = new View(this); GradientDrawable edge = new GradientDrawable(); edge.setStroke((int) (3 * dp), 0xFFFFD400); edge.setCornerRadius(16 * dp); box.setBackground(edge); root.addView(box, new FrameLayout.LayoutParams((int) (wide * Decoder.WIDE), (int) (wide * Decoder.HIGH), Gravity.CENTER));
        LinearLayout bar = new LinearLayout(this); bar.setOrientation(LinearLayout.VERTICAL); bar.setGravity(Gravity.CENTER); int pad = (int) (16 * dp); bar.setPadding(pad, pad, pad, pad); bar.setBackgroundColor(0x99000000);
        say = new TextView(this); say.setTextColor(Color.WHITE); say.setTextSize(17); say.setGravity(Gravity.CENTER); say.setText(getString(R.string.hold, getIntent().getStringExtra("title"))); bar.addView(say);
        LinearLayout keys = new LinearLayout(this); keys.setGravity(Gravity.CENTER); torch = new Button(this); torch.setText(R.string.torch); torch.setVisibility(View.GONE); torch.setOnClickListener(v -> torch()); Button back = new Button(this); back.setText(R.string.back); back.setOnClickListener(v -> finish()); keys.addView(torch); keys.addView(back);
        settings = new Button(this); settings.setText(R.string.settings); settings.setVisibility(View.GONE); keys.addView(settings);   // once refused for good, Android no longer asks: only its settings can give the right
        settings.setOnClickListener(v -> startActivity(new Intent(android.provider.Settings.ACTION_APPLICATION_DETAILS_SETTINGS, android.net.Uri.fromParts("package", getPackageName(), null)))); bar.addView(keys);
        root.addView(bar, new FrameLayout.LayoutParams(-1, -2, Gravity.BOTTOM)); root.setFitsSystemWindows(true); setContentView(root);
        if (checkSelfPermission(Manifest.permission.CAMERA) != PackageManager.PERMISSION_GRANTED) requestPermissions(new String[]{Manifest.permission.CAMERA}, 1);
    }

    @Override public void onRequestPermissionsResult(int code, String[] names, int[] got) { if (got.length > 0 && got[0] == PackageManager.PERMISSION_GRANTED) open(); else { say.setText(R.string.no_camera_right); settings.setVisibility(View.VISIBLE); } }
    @Override protected void onResume() { super.onResume(); open(); }
    @Override protected void onPause() { close(); super.onPause(); }
    @Override protected void onDestroy() { worker.shutdown(); super.onDestroy(); }
    @Override public void surfaceCreated(SurfaceHolder s) { surface = true; open(); }
    @Override public void surfaceChanged(SurfaceHolder s, int f, int a, int b) { }
    @Override public void surfaceDestroyed(SurfaceHolder s) { surface = false; close(); }

    private void open() {
        if (camera != null || !surface || checkSelfPermission(Manifest.permission.CAMERA) != PackageManager.PERMISSION_GRANTED) return;
        try {
            int back = 0; Camera.CameraInfo info = new Camera.CameraInfo(); for (int i = Camera.getNumberOfCameras() - 1; i >= 0; i--) { Camera.getCameraInfo(i, info); if (info.facing == Camera.CameraInfo.CAMERA_FACING_BACK) back = i; } Camera.getCameraInfo(back, info);
            camera = Camera.open(back); Camera.Parameters p = camera.getParameters(); Camera.Size best = null;
            for (Camera.Size s : p.getSupportedPreviewSizes()) if (s.width <= 1920 && s.height <= 1088 && (best == null || s.width * s.height > best.width * best.height)) best = s;
            if (best != null) p.setPreviewSize(best.width, best.height);
            List<String> focus = p.getSupportedFocusModes(); for (String m : new String[]{Camera.Parameters.FOCUS_MODE_CONTINUOUS_PICTURE, Camera.Parameters.FOCUS_MODE_CONTINUOUS_VIDEO}) if (focus.contains(m)) { p.setFocusMode(m); break; }
            camera.setParameters(p); Camera.Size s = camera.getParameters().getPreviewSize(); w = s.width; h = s.height;
            camera.setDisplayOrientation((info.orientation - 90 * turn() + 360) % 360); int wide = getResources().getDisplayMetrics().widthPixels; view.setLayoutParams(new FrameLayout.LayoutParams(wide, wide * w / h, Gravity.CENTER));
            List<String> flash = p.getSupportedFlashModes(); torch.setVisibility(flash != null && flash.contains(Camera.Parameters.FLASH_MODE_TORCH) ? View.VISIBLE : View.GONE);
            settings.setVisibility(View.GONE); say.setText(getString(R.string.hold, getIntent().getStringExtra("title"))); camera.setPreviewDisplay(view.getHolder()); camera.startPreview(); camera.setOneShotPreviewCallback(this);
        } catch (RuntimeException | IOException e) { close(); say.setText(R.string.camera_failed); }
    }
    private int turn() { return getWindowManager().getDefaultDisplay().getRotation(); }
    private void close() { if (camera != null) { camera.setOneShotPreviewCallback(null); camera.stopPreview(); camera.release(); camera = null; light = false; } }
    private void torch() { if (camera == null) return; try { Camera.Parameters p = camera.getParameters(); p.setFlashMode(light ? Camera.Parameters.FLASH_MODE_OFF : Camera.Parameters.FLASH_MODE_TORCH); camera.setParameters(p); light = !light; } catch (RuntimeException e) { say.setText(R.string.torch_failed); } }

    @Override public void onPreviewFrame(byte[] data, Camera c) {
        int fw = w, fh = h; if (worker.isShutdown()) return;
        worker.execute(() -> { String t = decoder.frame(data, fw, fh); runOnUiThread(() -> {
            if (t != null && !isFinishing()) { box.performHapticFeedback(HapticFeedbackConstants.VIRTUAL_KEY); setResult(RESULT_OK, new Intent().putExtra("text", t)); finish(); } else if (camera == c) c.setOneShotPreviewCallback(this); }); });
    }
}
