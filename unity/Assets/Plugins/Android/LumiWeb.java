package com.lumi.puli;

import android.app.Activity;
import android.content.Context;
import android.content.Intent;
import android.content.res.Configuration;
import android.graphics.Bitmap;
import android.graphics.Canvas;
import android.graphics.Color;
import android.net.Uri;
import android.os.Handler;
import android.os.Looper;
import android.view.View;
import android.view.ViewGroup;
import android.webkit.WebResourceRequest;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import java.nio.ByteBuffer;
import java.util.Arrays;

/** Lumi tabletjének böngészője: láthatatlan WebView, amelynek a képét a Unity rajzolja ki. Csak néz és linket követ. */
public class LumiWeb {
    static final int W = 1024, H = 768;

    // a süti- és hozzájárulási ablakot elrejti, nem fogadja el; a lap görgethető marad
    static final String TIDY = "(function(){var r=/cookie|consent|gdpr|cmp|didomi|onetrust|sp_message|privacy/i;"
        + "document.querySelectorAll('div,section,aside,dialog,iframe').forEach(function(e){"
        + "var p=getComputedStyle(e).position;if((p=='fixed'||p=='sticky'||e.tagName=='DIALOG')&&"
        + "(r.test(e.id+' '+e.className+' '+(e.title||''))||e.querySelector('[id*=cookie i],[id*=consent i],[class*=cookie i],[class*=consent i]')))"
        + "e.style.setProperty('display','none','important');});"
        + "[document.documentElement,document.body].forEach(function(e){if(e)e.style.setProperty('overflow','auto','important');});})()";

    static final String INFO = "(function(){var a=[],s={};document.querySelectorAll('a[href]').forEach(function(e){"
        + "var b=e.getBoundingClientRect(),t=(e.innerText||'').trim().replace(/\\s+/g,' ');"
        + "if(b.height>0&&b.bottom>0&&b.top<innerHeight*2&&t.length>3&&!s[t]&&a.length<40){s[t]=1;a.push(t.slice(0,110));}});"
        + "return document.title.slice(0,120)+'\\n'+location.host+'\\n'+a.join('\\n');})()";

    static final String TEXT = "(function(){var b=null,n=0;document.querySelectorAll('article,main,[role=main]').forEach(function(e){"
        + "var l=(e.innerText||'').length;if(l>n){n=l;b=e;}});return ((n>400?b:document.body).innerText||'').replace(/\\n{3,}/g,'\\n\\n').slice(0,7000);})()";

    final Activity activity;
    final Handler ui = new Handler(Looper.getMainLooper());
    WebView web;
    Bitmap bitmap;
    ByteBuffer buffer;
    int lastHash;
    byte[] ready;
    volatile boolean loading;
    volatile String info = "", text = null, error = "";

    public LumiWeb(Activity a) { activity = a; }

    /** Csak nyilvános https-cím: a belső hálózat és más alkalmazás nem érhető el. */
    public static boolean allowed(String url) {
        Uri u = Uri.parse(url == null ? "" : url);
        String h = u.getHost();
        return "https".equals(u.getScheme()) && h != null && h.contains(".") && !h.matches("[0-9.]+") && !h.contains(":")
            && !h.endsWith(".local") && !h.endsWith(".localhost") && !h.endsWith(".lan") && !h.endsWith(".internal");
    }

    void create() {
        Configuration c = new Configuration(activity.getResources().getConfiguration());
        c.densityDpi = 320;               // 512 egység széles, mobilos elrendezés: messziről is olvasható
        Context ctx = activity.createConfigurationContext(c);
        web = new WebView(ctx);
        web.setLayerType(View.LAYER_TYPE_SOFTWARE, null);
        WebSettings s = web.getSettings();
        s.setJavaScriptEnabled(true);
        s.setDomStorageEnabled(true);
        s.setAllowFileAccess(false);
        s.setAllowContentAccess(false);
        s.setGeolocationEnabled(false);
        s.setMediaPlaybackRequiresUserGesture(true);
        s.setJavaScriptCanOpenWindowsAutomatically(false);
        s.setMixedContentMode(WebSettings.MIXED_CONTENT_NEVER_ALLOW);
        web.setWebViewClient(new WebViewClient() {
            @Override public boolean shouldOverrideUrlLoading(WebView v, WebResourceRequest r) {
                String url = r.getUrl().toString();
                if (allowed(url)) return false;
                if (r.isForMainFrame() && url.startsWith("http://") && allowed("https://" + url.substring(7)))
                    v.loadUrl("https://" + url.substring(7));
                return true;
            }
            @Override public void onPageStarted(WebView v, String url, Bitmap icon) { loading = true; error = ""; }
            @Override public void onPageFinished(WebView v, String url) {
                loading = false;
                for (int ms : new int[] { 0, 800, 2500, 6000 }) ui.postDelayed(() -> { if (web != null) web.evaluateJavascript(TIDY, null); }, ms);
            }
            @Override public void onReceivedError(WebView v, WebResourceRequest r, android.webkit.WebResourceError e) {
                if (r.isForMainFrame()) { loading = false; error = String.valueOf(e.getDescription()); }
            }
            @Override public boolean onRenderProcessGone(WebView v, android.webkit.RenderProcessGoneDetail d) {
                error = "a böngésző leállt";
                destroy();
                return true;               // Lumi tovább él
            }
        });
        activity.addContentView(web, new ViewGroup.LayoutParams(W, H));
        web.setTranslationX(8000);
        bitmap = Bitmap.createBitmap(W, H, Bitmap.Config.ARGB_8888);
        buffer = ByteBuffer.allocate(W * H * 4);
    }

    final Runnable draw = new Runnable() {
        @Override public void run() {
            if (web == null) return;
            try {
                web.measure(View.MeasureSpec.makeMeasureSpec(W, View.MeasureSpec.EXACTLY), View.MeasureSpec.makeMeasureSpec(H, View.MeasureSpec.EXACTLY));
                web.layout(0, 0, W, H);
                Canvas c = new Canvas(bitmap);
                c.drawColor(Color.WHITE);
                c.translate(0, H);
                c.scale(1, -1);                        // a Unity alulról felfelé tárolja a sorokat
                c.translate(-web.getScrollX(), -web.getScrollY());
                web.draw(c);
                buffer.rewind();
                bitmap.copyPixelsToBuffer(buffer);
                int hash = Arrays.hashCode(buffer.array());
                if (hash != lastHash) {
                    lastHash = hash;
                    byte[] copy = buffer.array().clone();
                    synchronized (LumiWeb.this) { ready = copy; }
                }
                web.evaluateJavascript(INFO, v -> info = unquote(v));
            } catch (Throwable t) { error = String.valueOf(t); }
            ui.postDelayed(this, 450);
        }
    };

    static String unquote(String json) {
        try { return new org.json.JSONArray("[" + json + "]").optString(0, ""); } catch (org.json.JSONException e) { return ""; }
    }

    void destroy() {
        ui.removeCallbacks(draw);
        if (web == null) return;
        WebView w = web;
        web = null;
        if (w.getParent() != null) ((ViewGroup) w.getParent()).removeView(w);
        w.destroy();
        info = "";
        loading = false;
        lastHash = 0;
        synchronized (this) { ready = null; }
    }

    // ---- a Unity hívja
    public void open(String url) {
        if (!allowed(url)) { error = "nem megnyitható cím"; return; }
        loading = true;
        error = "";
        ui.post(() -> {
            if (web == null) { create(); ui.post(draw); }
            web.loadUrl(url);
        });
    }

    public void close() { ui.post(this::destroy); }
    public boolean isLoading() { return loading; }
    public String getInfo() { return info; }
    public String getError() { return error; }

    public synchronized byte[] takeFrame() { byte[] r = ready; ready = null; return r; }

    public void scroll(float screens) {
        ui.post(() -> { if (web != null) web.evaluateJavascript(screens <= -50 ? "window.scrollTo({top:0})"
            : "window.scrollBy({top:innerHeight*" + screens + ",behavior:'smooth'})", null); });
    }

    public void back() { ui.post(() -> { if (web != null && web.canGoBack()) web.goBack(); }); }

    /** A megadott szövegű linket követi; gombot, űrlapot nem nyom meg. */
    public void link(String words) {
        String js = "(function(q){function n(s){return s.toLowerCase().normalize('NFD').replace(/[\\u0300-\\u036f]/g,'').match(/[a-z0-9]+/g)||[];}"
            + "var w=n(q),best=null,top=0;document.querySelectorAll('a[href]').forEach(function(e){var t=n(e.innerText||'');if(!t.length)return;"
            + "var k=0;w.forEach(function(x){if(t.indexOf(x)>=0)k++;});var s=k/w.length+k/(t.length+w.length);"
            + "if(s>top&&/^http/.test(e.href)){top=s;best=e;}});if(best&&top>=0.6){location.href=best.href;return true;}return false;})("
            + org.json.JSONObject.quote(words) + ")";
        ui.post(() -> { if (web != null) web.evaluateJavascript(js, v -> { if (!"true".equals(v)) error = "nincs ilyen link"; else loading = true; }); });
    }

    public void requestText() { text = null; ui.post(() -> { if (web == null) text = ""; else web.evaluateJavascript(TEXT, v -> text = unquote(v)); }); }
    public String getText() { return text; }

    public void clearError() { error = ""; }
}
