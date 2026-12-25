package com.mazesta.staff;

import android.app.Activity;
import android.content.Intent;
import android.content.SharedPreferences;
import android.content.pm.ApplicationInfo;
import android.graphics.Insets;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.speech.RecognizerIntent;
import android.view.Gravity;
import android.view.WindowInsets;
import android.webkit.JavascriptInterface;
import android.webkit.RenderProcessGoneDetail;
import android.webkit.WebResourceRequest;
import android.webkit.WebResourceResponse;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.TextView;
import java.io.ByteArrayInputStream;
import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.net.HttpURLConnection;
import java.net.URL;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Collections;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.regex.Matcher;
import java.util.regex.Pattern;
import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

/**
 * One WebView over the pages inside the app (assets/www). The pages reach the site only through {@link Native}: the sign-in token stays on this side, and the WebView itself
 * loads nothing from anywhere else.
 */
public class MainActivity extends Activity {
    private static final String HOST = "app.mazesta.invalid", SITE = "https://www.dfmrendering.com"; private static final int SCAN = 1, LISTEN = 2, CHROME = 87;   // CHROME: the oldest engine that knows what phone.css and ui.js use (inset, flex gap)
    private final ExecutorService net = Executors.newFixedThreadPool(4);
    private WebView web; private SharedPreferences store, drafts; private int scanId, listenId;

    @Override protected void onCreate(Bundle saved) {
        super.onCreate(saved); store = getSharedPreferences("session", MODE_PRIVATE); drafts = getSharedPreferences("drafts", MODE_PRIVATE);
        Matcher engine = Pattern.compile("Chrome/(\\d+)").matcher(WebSettings.getDefaultUserAgent(this)); if (engine.find() && Integer.parseInt(engine.group(1)) < CHROME) oldEngine(); else show(saved == null ? null : saved.getString("at"));
    }

    /** The pages, opened where the person was: Android may close the app behind the scanner, a call or another app. What was typed comes back from the drafts. */
    private void show(String at) {
        web = new WebView(this); web.setBackgroundColor(getColor(R.color.ground)); web.getSettings().setJavaScriptEnabled(true); web.getSettings().setAllowFileAccess(false); web.getSettings().setAllowContentAccess(false);
        web.setWebViewClient(new Pages()); web.addJavascriptInterface(new Native(), "Native"); setContentView(web);
        // Android 15 draws the app under the bars and the keyboard: the page gets what is left between them
        web.setOnApplyWindowInsetsListener((v, all) -> {
            if (Build.VERSION.SDK_INT >= 30) { Insets i = all.getInsets(WindowInsets.Type.systemBars() | WindowInsets.Type.displayCutout() | WindowInsets.Type.ime()); android.view.ViewGroup.MarginLayoutParams p = (android.view.ViewGroup.MarginLayoutParams) v.getLayoutParams(); p.setMargins(i.left, i.top, i.right, i.bottom); v.setLayoutParams(p); return WindowInsets.CONSUMED; }
            return v.onApplyWindowInsets(all);
        });
        web.loadUrl("https://" + HOST + "/index.html" + (at == null ? "" : "#" + at));
    }
    private String at() { return web == null || web.getUrl() == null ? null : Uri.parse(web.getUrl()).getEncodedFragment(); }
    @Override protected void onSaveInstanceState(Bundle b) { super.onSaveInstanceState(b); b.putString("at", at()); }

    /** Android 8 phones can carry an engine of 2017: said in words, with the way to its update, in place of a blank page. */
    private void oldEngine() {
        android.content.pm.PackageInfo p = WebView.getCurrentWebViewPackage(); String name = p == null ? "com.google.android.webview" : p.packageName; int pad = (int) (24 * getResources().getDisplayMetrics().density);
        LinearLayout box = new LinearLayout(this); box.setOrientation(LinearLayout.VERTICAL); box.setGravity(Gravity.CENTER); box.setPadding(pad, pad, pad, pad); box.setLayoutDirection(android.view.View.LAYOUT_DIRECTION_RTL);
        TextView say = new TextView(this); say.setText(getString(R.string.old_webview, p == null ? "Android System WebView" : p.applicationInfo.loadLabel(getPackageManager()))); say.setTextDirection(android.view.View.TEXT_DIRECTION_RTL); say.setTextSize(17); say.setPadding(0, 0, 0, pad); box.addView(say);   // Android 8 draws pages with Chrome itself: the name to look for in the shop
        Button go = new Button(this); go.setText(R.string.update); box.addView(go);
        go.setOnClickListener(v -> { for (String u : new String[]{"market://details?id=", "https://play.google.com/store/apps/details?id="}) try { startActivity(new Intent(Intent.ACTION_VIEW, Uri.parse(u + name))); return; } catch (android.content.ActivityNotFoundException e) { /* no shop on this phone: its page in the browser */ } });
        setContentView(box);
    }

    @Override public void onBackPressed() { if (web == null) { super.onBackPressed(); return; } web.evaluateJavascript("window.phoneBack ? phoneBack() : false", v -> { if (!"true".equals(v)) moveTaskToBack(true); }); }
    @Override protected void onDestroy() { net.shutdown(); if (web != null) web.destroy(); super.onDestroy(); }
    @Override protected void onActivityResult(int request, int result, Intent data) {
        if (request == SCAN) reply(scanId, JSONObject.quote(result == RESULT_OK && data != null ? data.getStringExtra("text") : ""));
        if (request == LISTEN) { ArrayList<String> said = result == RESULT_OK && data != null ? data.getStringArrayListExtra(RecognizerIntent.EXTRA_RESULTS) : null; reply(listenId, said == null ? "[]" : new JSONArray(said).toString()); }
    }

    private void reply(int id, String json) { runOnUiThread(() -> { if (!isDestroyed() && web != null) web.evaluateJavascript("nativeReply(" + id + "," + json + ")", null); }); }
    private boolean debug() { return (getApplicationInfo().flags & ApplicationInfo.FLAG_DEBUGGABLE) != 0; }
    private String server() { return store.getString("server", SITE); }

    /** The app's own files under one https address; anything else gets an empty 404. Telephone links open the dialler. */
    private class Pages extends WebViewClient {
        /** The engine was stopped (short of memory, or a crash): without this the whole app would be closed with it. */
        @Override public boolean onRenderProcessGone(WebView v, RenderProcessGoneDetail d) { if (v != web || isDestroyed()) return true; String at = at(); ((android.view.ViewGroup) v.getParent()).removeView(v); v.destroy(); show(at); return true; }
        @Override public WebResourceResponse shouldInterceptRequest(WebView v, WebResourceRequest r) {
            Uri u = r.getUrl(); String path = u.getPath() == null ? "" : u.getPath();
            if (HOST.equals(u.getHost()) && !path.contains("..")) try { return new WebResourceResponse(type(path), "utf-8", getAssets().open("www" + path)); } catch (IOException e) { /* not a file of the app */ }
            return new WebResourceResponse("text/plain", "utf-8", 404, "Not Found", Collections.emptyMap(), new ByteArrayInputStream(new byte[0]));
        }
        private String type(String p) { return p.endsWith(".html") ? "text/html" : p.endsWith(".js") ? "text/javascript" : p.endsWith(".css") ? "text/css" : p.endsWith(".woff2") ? "font/woff2" : p.endsWith(".ttf") ? "font/ttf" : p.endsWith(".svg") ? "image/svg+xml" : "application/octet-stream"; }
        @Override public boolean shouldOverrideUrlLoading(WebView v, WebResourceRequest r) {
            Uri u = r.getUrl(); if (HOST.equals(u.getHost())) return false;
            if ("tel".equals(u.getScheme())) try { startActivity(new Intent(Intent.ACTION_DIAL, u)); } catch (android.content.ActivityNotFoundException e) { /* a tablet with no telephone */ }
            if ("https".equals(u.getScheme())) try { startActivity(new Intent(Intent.ACTION_VIEW, u)); } catch (android.content.ActivityNotFoundException e) { /* no browser */ }   // a service's photo links
            return true;
        }
    }

    /** What the pages may call; every answer goes back through nativeReply(id, …). */
    private class Native {
        @JavascriptInterface public String session() { try { return new JSONObject().put("server", server()).put("signedIn", !store.getString("token", "").isEmpty()).toString(); } catch (JSONException e) { throw new IllegalStateException(e); } }

        /** Another site: https only (a test site on this machine in a debug build), and the token of the old one is dropped, never sent to the new one. */
        @JavascriptInterface public boolean setServer(String s) {
            Uri u = Uri.parse(s.trim().replaceAll("/+$", "")); String host = u.getHost(); boolean local = debug() && ("10.0.2.2".equals(host) || "127.0.0.1".equals(host));
            if (host == null || host.isEmpty() || u.getUserInfo() != null || u.getQuery() != null || u.getFragment() != null || !("https".equals(u.getScheme()) || local && "http".equals(u.getScheme()))) return false;
            store.edit().putString("server", u.toString()).remove("token").apply(); return true;
        }

        @JavascriptInterface public void api(int id, String method, String path, String body, String op) {
            boolean post = "POST".equals(method);
            if (!path.matches("staff/[A-Za-z0-9/_-]*(\\?[^\\s#]*)?") || !op.matches("[A-Za-z0-9-]{0,64}")) { reply(id, "{\"status\":0,\"data\":null}"); return; }
            net.execute(() -> reply(id, call(post, path, post && body.isEmpty() ? "{}" : body, op, null)));
        }

        @JavascriptInterface public void login(int id, String user, String pass) {
            net.execute(() -> { try { reply(id, call(true, "staff/login", new JSONObject().put("username", user).put("password", pass).put("device", Build.MANUFACTURER + " " + Build.MODEL).toString(), "", "login")); } catch (JSONException e) { reply(id, "{\"status\":0,\"data\":null}"); } });
        }

        /** Forms not saved yet, kept on this phone only: written at each pause in typing, so they outlive the app being closed. An empty text removes one, an empty key all. */
        @JavascriptInterface public void draft(String key, String text) { SharedPreferences.Editor e = drafts.edit(); if (key.isEmpty()) e.clear(); else if (text.isEmpty()) e.remove(key); else e.putString(key, text); e.apply(); }
        @JavascriptInterface public String drafts() { return new JSONObject(drafts.getAll()).toString(); }

        /** Signs out on the site too; with no network the token is still gone from the phone. */
        @JavascriptInterface public void logout(int id) { net.execute(() -> { call(true, "staff/logout", "{}", "", null); store.edit().remove("token").apply(); reply(id, "null"); }); }

        @JavascriptInterface public void scan(int id, String title) { runOnUiThread(() -> { scanId = id; startActivityForResult(new Intent(MainActivity.this, ScanActivity.class).putExtra("title", title), SCAN); }); }

        /** The phone's own speech recognition (its dialog asks for the microphone, this app does not); null when the phone has none. */
        @JavascriptInterface public void listen(int id, String ask) {
            runOnUiThread(() -> {
                listenId = id; Intent i = new Intent(RecognizerIntent.ACTION_RECOGNIZE_SPEECH).putExtra(RecognizerIntent.EXTRA_LANGUAGE_MODEL, RecognizerIntent.LANGUAGE_MODEL_FREE_FORM).putExtra(RecognizerIntent.EXTRA_LANGUAGE, "fa-IR").putExtra(RecognizerIntent.EXTRA_MAX_RESULTS, 5).putExtra(RecognizerIntent.EXTRA_PROMPT, ask.isEmpty() ? getString(R.string.say) : ask);
                try { startActivityForResult(i, LISTEN); } catch (android.content.ActivityNotFoundException e) { reply(id, "null"); }
            });
        }
    }

    /** One request to the site: {"status":…,"data":…}, status 0 when it was not reached. Redirects are not followed, so the token goes to the chosen address only. */
    private String call(boolean post, String path, String body, String op, String login) {
        HttpURLConnection c = null; int status = 0; JSONObject data = null; String token = login == null ? store.getString("token", "") : "";
        try {
            c = (HttpURLConnection) new URL(server() + "/wp-json/mazesta/v1/" + path).openConnection(); c.setInstanceFollowRedirects(false); c.setUseCaches(false); c.setConnectTimeout(15000); c.setReadTimeout(40000);
            c.setRequestProperty("User-Agent", "MazestaPhone/1"); c.setRequestProperty("Accept", "application/json"); if (!token.isEmpty()) c.setRequestProperty("X-MZC-Token", token); if (!op.isEmpty()) c.setRequestProperty("X-MZC-Op", op);
            if (post) { byte[] b = body.getBytes(StandardCharsets.UTF_8); c.setRequestMethod("POST"); c.setDoOutput(true); c.setRequestProperty("Content-Type", "application/json; charset=utf-8"); c.setFixedLengthStreamingMode(b.length); c.getOutputStream().write(b); }
            int got = c.getResponseCode(); InputStream in = got >= 400 ? c.getErrorStream() : c.getInputStream(); String text = in == null ? "" : read(in); status = got;
            try { data = new JSONObject(text); } catch (JSONException e) { /* not the site's own answer: the page says so by its status */ }
            if (login != null && status == 200 && data != null) { String t = data.optString("token"); data.remove("token"); store.edit().putString("token", t).apply(); }
            // only the token that was refused: a new sign-in may have replaced it meanwhile
            if (status == 401 && login == null && token.equals(store.getString("token", ""))) store.edit().remove("token").apply();
        } catch (IOException e) { status = 0; data = null; }
        finally { if (c != null) c.disconnect(); }
        return "{\"status\":" + status + ",\"data\":" + data + "}";
    }
    private static String read(InputStream in) throws IOException { ByteArrayOutputStream out = new ByteArrayOutputStream(); byte[] b = new byte[16384]; for (int n; (n = in.read(b)) > 0; ) out.write(b, 0, n); return new String(out.toByteArray(), StandardCharsets.UTF_8); }
}
