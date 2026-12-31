// Velora for Android - MainActivity.java: the logo, then Velora. One screen: the laptop's own pages, shown through the app's small door
// (core/Proxy.java), plus the app's "looking for your laptop" page. The camera is used only to read the laptop's code; files go to the
// phone's Downloads folder; nothing else is stored, and nothing goes to the internet.
package app.velora.phone;

import android.Manifest;
import android.annotation.SuppressLint;
import android.app.Activity;
import android.app.PendingIntent;
import android.app.PictureInPictureParams;
import android.content.res.Configuration;
import android.util.Rational;
import android.window.OnBackInvokedDispatcher;
import android.content.pm.PackageInstaller;
import android.content.pm.PackageInfo;
import android.view.WindowInsets;
import android.view.WindowManager;
import android.webkit.JavascriptInterface;
import android.webkit.RenderProcessGoneDetail;
import android.content.ContentValues;
import android.content.Intent;
import android.content.SharedPreferences;
import android.content.pm.PackageManager;
import android.graphics.Color;
import android.net.ConnectivityManager;
import android.net.LinkAddress;
import android.net.LinkProperties;
import android.net.Network;
import android.net.NetworkRequest;
import android.net.NetworkCapabilities;
import android.net.Uri;
import android.os.Bundle;
import android.os.Environment;
import android.os.Handler;
import android.os.Looper;
import android.provider.MediaStore;
import android.view.View;
import android.view.ViewGroup;
import android.webkit.CookieManager;
import android.webkit.DownloadListener;
import android.webkit.PermissionRequest;
import android.webkit.ValueCallback;
import android.webkit.WebChromeClient;
import android.webkit.WebResourceRequest;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.widget.FrameLayout;
import android.widget.TextView;
import android.widget.Toast;

import java.io.ByteArrayOutputStream;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.Inet4Address;
import java.net.InetAddress;
import java.util.ArrayList;
import java.util.List;
import java.util.Map;
import java.util.concurrent.ConcurrentHashMap;
import org.json.JSONObject;
import app.velora.phone.core.Net;
import java.net.HttpURLConnection;
import java.net.URL;

import app.velora.phone.core.Brain;
import app.velora.phone.core.Proxy;

public final class MainActivity extends Activity {
    private static final int PORT = 47811;
    private static final String BASE = "http://127.0.0.1:" + PORT;
    private static final String INSTALL = "app.velora.phone.INSTALL";
    private static final String LOCAL_NETWORK = "android.permission.ACCESS_LOCAL_NETWORK";   // Android 17 (API 37)
    private boolean floatWanted, floatPossible;                 // Settings > This phone > Floating window, and a photo / slideshow is open

    private WebView web;
    private FrameLayout root;
    private Brain brain;
    private Proxy proxy;
    private ValueCallback<Uri[]> chooser;
    private PermissionRequest cameraAsk;
    // 7.6.3 (Safe "delete from phone after verified transfer"): the content URIs Android handed back for a chosen set of
    // Beam files, kept ONLY so a later, explicit "remove from this phone" can find them again - never written anywhere,
    // never read back into a byte, dropped once the picker's page is left. At most the last few picks are kept.
    private int pickSeq = 0, pendingTrashPick = -1;
    private final Map<Integer, Uri[]> picks = new java.util.LinkedHashMap<Integer, Uri[]>() {
        protected boolean removeEldestEntry(Map.Entry<Integer, Uri[]> e) { return size() > 12; }
    };
    private View fullView;
    private WebChromeClient.CustomViewCallback fullBack;
    private ConnectivityManager.NetworkCallback network;
    private final Handler ui = new Handler(Looper.getMainLooper());

    @Override
    @SuppressLint("SetJavaScriptEnabled")
    protected void onCreate(Bundle saved) {
        super.onCreate(saved);
        root = new FrameLayout(this);
        root.setBackgroundColor(Color.parseColor("#0b0910"));
        setContentView(root);
        keepClearOfTheEdges();

        final SharedPreferences p = getSharedPreferences("velora", MODE_PRIVATE);
        brain = new Brain(new Brain.Store() {
            public String get(String k) { return p.getString(k, null); }
            public void put(String k, String v) { if (v == null) p.edit().remove(k).apply(); else p.edit().putString(k, v).apply(); }
        }, name -> {
            try (InputStream in = getAssets().open("web/" + name)) {
                ByteArrayOutputStream b = new ByteArrayOutputStream();
                byte[] buf = new byte[8192]; int n;
                while ((n = in.read(buf)) >= 0) b.write(buf, 0, n);
                return b.toByteArray();
            } catch (Exception e) { return null; }
        });
        proxy = new Proxy(brain);
        try { proxy.start(PORT); }
        catch (Exception e) {
            TextView t = new TextView(this);
            t.setTextColor(Color.WHITE);
            t.setPadding(48, 96, 48, 48);
            t.setText("Velora could not start: something else on this phone is using its door (port " + PORT + "). Close other apps or restart the phone.");
            root.addView(t);
            return;
        }

        ClosedService.onClosed = this::sayGoodbye;          // swiped away from the recent apps: the folder locks at once

        web = new WebView(this);
        root.addView(web, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT));
        web.setBackgroundColor(Color.parseColor("#0b0910"));
        WebSettings s = web.getSettings();
        s.setJavaScriptEnabled(true);
        s.setDomStorageEnabled(true);
        s.setDatabaseEnabled(true);
        s.setMediaPlaybackRequiresUserGesture(true);
        s.setAllowFileAccess(false);
        s.setAllowContentAccess(false);
        // the laptop's pages know they are inside the app, and which version (to offer a newer one)
        s.setUserAgentString(s.getUserAgentString() + " VeloraApp/" + versionName() + " (code " + versionCode() + ")");
        web.addJavascriptInterface(new Bridge(), "VeloraApp");

        CookieManager c = CookieManager.getInstance();
        c.setAcceptCookie(true);
        c.setCookie(BASE, Proxy.GATE + "=" + brain.secret() + "; Path=/; SameSite=Strict");

        web.setWebViewClient(new WebViewClient() {
            // the page's own process can be stopped by Android (low memory): start the screen again instead of closing the app
            @Override
            public boolean onRenderProcessGone(WebView v, RenderProcessGoneDetail detail) {
                root.removeView(v);
                v.destroy();
                web = null;
                recreate();
                return true;
            }

            @Override
            public boolean shouldOverrideUrlLoading(WebView v, WebResourceRequest r) {
                Uri u = r.getUrl();
                if ("127.0.0.1".equals(u.getHost()) && u.getPort() == PORT) return false;
                brain.search();                                             // a laptop address from a "places" button: the app finds it itself
                if (u.toString().startsWith("https://") && u.getHost() != null) v.loadUrl(BASE + "/_velora/start");
                return true;                                                // nothing else ever opens inside the app
            }
        });
        web.setWebChromeClient(new Chrome());
        web.setDownloadListener(new Saver());
        web.loadUrl(BASE + "/_velora/start");
        watchNetwork();
        if (android.os.Build.VERSION.SDK_INT >= 33)
            getOnBackInvokedDispatcher().registerOnBackInvokedCallback(OnBackInvokedDispatcher.PRIORITY_DEFAULT, this::back);
        askLocalNetwork();
    }

    private boolean localNetworkAllowed() {
        return android.os.Build.VERSION.SDK_INT < 37 || checkSelfPermission(LOCAL_NETWORK) == PackageManager.PERMISSION_GRANTED;
    }

    private void askLocalNetwork() {
        if (!localNetworkAllowed()) requestPermissions(new String[] { LOCAL_NETWORK }, 3);
    }

    /** Android 15 draws under the status and navigation bars: the screens keep clear of them, and of the keyboard. */
    private void keepClearOfTheEdges() {
        root.setOnApplyWindowInsetsListener((v, in) -> {
            if (android.os.Build.VERSION.SDK_INT >= 30) {
                android.graphics.Insets i = in.getInsets(WindowInsets.Type.systemBars() | WindowInsets.Type.displayCutout() | WindowInsets.Type.ime());
                if (fullView == null) v.setPadding(i.left, i.top, i.right, i.bottom); else v.setPadding(0, 0, 0, 0);
                return WindowInsets.CONSUMED;
            }
            v.setPadding(in.getSystemWindowInsetLeft(), in.getSystemWindowInsetTop(), in.getSystemWindowInsetRight(), in.getSystemWindowInsetBottom());
            return in.consumeSystemWindowInsets();
        });
    }

    private String versionName() {
        try { return getPackageManager().getPackageInfo(getPackageName(), 0).versionName; } catch (Exception e) { return "1"; }
    }

    private long versionCode() {
        try { PackageInfo i = getPackageManager().getPackageInfo(getPackageName(), 0); return i.getLongVersionCode(); } catch (Exception e) { return 1; }
    }

    /** What the pages may ask of the app: only to keep the screen on (a gallery slideshow, a Beam transfer). */
    private final class Bridge {
        /** false only on Android 17+ while "local network" has not been allowed: the start screen says so and offers to ask again. */
        @JavascriptInterface
        public boolean localAllowed() { return localNetworkAllowed(); }

        @JavascriptInterface
        public void askLocal() { ui.post(() -> askLocalNetwork()); }

        /** 7.6.1: the pages may wait for "velora-saved", and only then say a file is saved. */
        @JavascriptInterface
        public boolean tellsSaves() { return true; }

        /** The floating window: wanted = the owner's switch, possible = a photo or slideshow is on screen. */
        @JavascriptInterface
        public void setFloat(final boolean wanted, final boolean possible) {
            ui.post(() -> { floatWanted = wanted; floatPossible = possible; updateFloat(); });
        }

        @JavascriptInterface
        public void keepOn(boolean on) {
            ui.post(() -> { if (on) getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON); else getWindow().clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON); });
        }

        /** 7.6.3: the id of the set of files most recently chosen with the system picker (Beam's "Choose files to send").
         *  The page reads this right after its own file input's change event, before anything else can choose again. */
        @JavascriptInterface
        public int lastPickId() { return pickSeq; }

        /** 7.6.3: whether this phone's Android can ask to remove a file with its own confirmation (API 30+). Below that,
         *  the page never offers "Remove from this phone" at all - there is no silent way to do it instead. */
        @JavascriptInterface
        public boolean canTrash() { return android.os.Build.VERSION.SDK_INT >= 30; }

        /** Asks Android to remove the files of that pick at those positions (comma-separated), ONE system question for all of
         *  them. The answer arrives as 'velora-trashed' ({ pickId, ok }); never removes anything without that question. */
        @JavascriptInterface
        public void trash(int pickId, String indices) {
            ui.post(() -> {
                if (android.os.Build.VERSION.SDK_INT < 30) { trashDone(false); return; }
                Uri[] arr = picks.get(pickId);
                List<Uri> list = new ArrayList<>();
                if (arr != null) for (String s : indices.split(",")) {
                    try { int i = Integer.parseInt(s.trim()); if (i >= 0 && i < arr.length && arr[i] != null) list.add(arr[i]); } catch (Exception e) { /* skip it */ }
                }
                if (list.isEmpty()) { trashDone(false); return; }
                try {
                    pendingTrashPick = pickId;
                    PendingIntent pi = MediaStore.createTrashRequest(getContentResolver(), list, true);
                    startIntentSenderForResult(pi.getIntentSender(), 3, null, 0, 0, 0);
                } catch (Exception e) { pendingTrashPick = -1; trashDone(false); }
            });
        }
    }

    private PictureInPictureParams floatShape() {
        PictureInPictureParams.Builder b = new PictureInPictureParams.Builder().setAspectRatio(new Rational(9, 16));
        if (android.os.Build.VERSION.SDK_INT >= 31) b.setAutoEnterEnabled(floatWanted && floatPossible);
        return b.build();
    }

    private void updateFloat() {
        if (!getPackageManager().hasSystemFeature(PackageManager.FEATURE_PICTURE_IN_PICTURE)) return;
        try { setPictureInPictureParams(floatShape()); } catch (Exception e) { /* this phone has no floating window */ }
    }

    // Android 12+ floats the window by itself when Home is swiped (setAutoEnterEnabled); older phones are asked here
    @Override
    protected void onUserLeaveHint() {
        super.onUserLeaveHint();
        if (android.os.Build.VERSION.SDK_INT < 31 && floatWanted && floatPossible && getPackageManager().hasSystemFeature(PackageManager.FEATURE_PICTURE_IN_PICTURE))
            try { enterPictureInPictureMode(floatShape()); } catch (Exception e) { /* not available */ }
    }

    @Override
    public void onPictureInPictureModeChanged(boolean in, Configuration config) {
        super.onPictureInPictureModeChanged(in, config);
        if (web != null) web.evaluateJavascript("document.documentElement.classList.toggle('in-pip', " + in + ")", null);
        if (in) root.setPadding(0, 0, 0, 0); else root.requestApplyInsets();
    }

    /** Back: leave full screen, else the page before, else put Velora aside (it stays as it was). */
    private void back() {
        if (fullView != null) { new Chrome().onHideCustomView(); return; }
        if (web != null && web.canGoBack() && !String.valueOf(web.getUrl()).contains("/_velora/")) web.goBack();
        else moveTaskToBack(true);
    }

    private void sayGoodbye() {
        if (proxy != null) proxy.bye(CookieManager.getInstance().getCookie(BASE));
    }

    /** A newer app, handed over by the laptop: Android checks it is signed like this one and asks the owner before installing it. */
    private void update(final String url, final String cookies) {
        Toast.makeText(this, "Getting the newer Velora…", Toast.LENGTH_SHORT).show();
        new Thread(() -> {
            try {
                HttpURLConnection c = (HttpURLConnection) new URL(url).openConnection();
                c.setRequestProperty("Cookie", cookies);
                if (c.getResponseCode() != 200) throw new Exception("the laptop said " + c.getResponseCode());
                PackageInstaller installer = getPackageManager().getPackageInstaller();
                PackageInstaller.SessionParams params = new PackageInstaller.SessionParams(PackageInstaller.SessionParams.MODE_FULL_INSTALL);
                params.setAppPackageName(getPackageName());
                int id = installer.createSession(params);
                try (PackageInstaller.Session session = installer.openSession(id)) {
                    try (InputStream in = c.getInputStream(); OutputStream out = session.openWrite("velora.apk", 0, -1)) {
                        byte[] buf = new byte[65536]; int n;
                        while ((n = in.read(buf)) >= 0) out.write(buf, 0, n);
                        session.fsync(out);
                    }
                    Intent back = new Intent(this, MainActivity.class).setAction(INSTALL);
                    int flags = PendingIntent.FLAG_UPDATE_CURRENT | (android.os.Build.VERSION.SDK_INT >= 31 ? PendingIntent.FLAG_MUTABLE : 0);
                    session.commit(PendingIntent.getActivity(this, 0, back, flags).getIntentSender());
                }
            } catch (Exception e) {
                ui.post(() -> Toast.makeText(MainActivity.this, "Could not get the update: " + e.getMessage(), Toast.LENGTH_LONG).show());
            }
        }, "velora-update").start();
    }

    @Override
    protected void onNewIntent(Intent intent) {
        super.onNewIntent(intent);
        if (!INSTALL.equals(intent.getAction())) return;
        int status = intent.getIntExtra(PackageInstaller.EXTRA_STATUS, PackageInstaller.STATUS_FAILURE);
        if (status == PackageInstaller.STATUS_PENDING_USER_ACTION) {
            Intent ask = intent.getParcelableExtra(Intent.EXTRA_INTENT);
            if (ask != null) startActivity(ask);                       // Android's own "Update this app?" (and "allow installs" the first time)
        } else if (status != PackageInstaller.STATUS_SUCCESS)
            Toast.makeText(this, "The update was not installed: " + intent.getStringExtra(PackageInstaller.EXTRA_STATUS_MESSAGE), Toast.LENGTH_LONG).show();
    }

    private final class Chrome extends WebChromeClient {
        @Override
        public void onPermissionRequest(final PermissionRequest request) {
            ui.post(() -> {
                boolean camera = false;
                for (String res : request.getResources()) if (PermissionRequest.RESOURCE_VIDEO_CAPTURE.equals(res)) camera = true;
                if (!camera || !"127.0.0.1".equals(request.getOrigin().getHost())) { request.deny(); return; }
                if (checkSelfPermission(Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED) { request.grant(new String[] { PermissionRequest.RESOURCE_VIDEO_CAPTURE }); return; }
                cameraAsk = request;
                requestPermissions(new String[] { Manifest.permission.CAMERA }, 1);
            });
        }

        @Override
        public boolean onShowFileChooser(WebView v, ValueCallback<Uri[]> callback, FileChooserParams params) {
            if (chooser != null) chooser.onReceiveValue(null);
            chooser = callback;
            Intent i = new Intent(Intent.ACTION_OPEN_DOCUMENT);
            i.addCategory(Intent.CATEGORY_OPENABLE);
            i.setType("*/*");
            i.putExtra(Intent.EXTRA_ALLOW_MULTIPLE, params.getMode() == FileChooserParams.MODE_OPEN_MULTIPLE);
            try { startActivityForResult(i, 2); } catch (Exception e) { chooser = null; return false; }
            return true;
        }

        @Override
        public void onShowCustomView(View view, CustomViewCallback callback) {
            if (fullView != null) { callback.onCustomViewHidden(); return; }
            fullView = view; fullBack = callback;
            root.addView(view);
            root.setPadding(0, 0, 0, 0);
            getWindow().getDecorView().setSystemUiVisibility(View.SYSTEM_UI_FLAG_FULLSCREEN | View.SYSTEM_UI_FLAG_HIDE_NAVIGATION | View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY);
        }

        @Override
        public void onHideCustomView() {
            if (fullView == null) return;
            root.removeView(fullView);
            fullView = null;
            getWindow().getDecorView().setSystemUiVisibility(0);
            root.requestApplyInsets();
            fullBack.onCustomViewHidden();
        }
    }

    /** A file the laptop sends (Beam, "save original"): into the phone's Downloads folder. */
    private final class Saver implements DownloadListener {
        @Override
        public void onDownloadStart(final String url, String agent, final String disposition, final String type, long length) {
            if (!url.startsWith(BASE + "/")) return;
            final String cookies = CookieManager.getInstance().getCookie(BASE);
            if ("/velora.apk".equals(Uri.parse(url).getPath())) { update(url, cookies); return; }
            new Thread(() -> {
                String name = Net.fileName(disposition, url), done, failed = null;
                Uri where = null;
                try {
                    HttpURLConnection c = (HttpURLConnection) new URL(url).openConnection();
                    c.setRequestProperty("Cookie", cookies);
                    c.setRequestProperty("User-Agent", agent);             // still the app asking, not an unknown browser
                    if (c.getResponseCode() != 200) throw new Exception("the laptop said " + c.getResponseCode());
                    // the laptop's reply names the file; what the screen hands over here is not always the whole of it
                    String said = c.getHeaderField("Content-Disposition");
                    name = Net.fileName(said != null ? said : disposition, url);
                    final String saving = "Saving " + name + "…";
                    ui.post(() -> Toast.makeText(MainActivity.this, saving, Toast.LENGTH_SHORT).show());
                    ContentValues v = new ContentValues();
                    v.put(MediaStore.Downloads.DISPLAY_NAME, name);
                    v.put(MediaStore.Downloads.RELATIVE_PATH, Environment.DIRECTORY_DOWNLOADS);
                    v.put(MediaStore.Downloads.IS_PENDING, 1);
                    where = getContentResolver().insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI, v);
                    try (InputStream in = c.getInputStream(); OutputStream out = getContentResolver().openOutputStream(where)) {
                        byte[] buf = new byte[65536]; int n; long got = 0, want = c.getContentLengthLong();
                        while ((n = in.read(buf)) >= 0) { out.write(buf, 0, n); got += n; }
                        if (want >= 0 && got != want) throw new Exception("only part of it arrived");
                    }
                    v.clear();
                    v.put(MediaStore.Downloads.IS_PENDING, 0);
                    getContentResolver().update(where, v, null, null);
                    done = "Saved to Downloads: " + name;
                } catch (Exception e) {
                    if (where != null) getContentResolver().delete(where, null, null);
                    done = "Could not save " + name + ": " + e.getMessage();
                    failed = String.valueOf(e.getMessage());
                }
                final String say = done, told = told(url, name, failed);
                ui.post(() -> {
                    Toast.makeText(MainActivity.this, say, Toast.LENGTH_LONG).show();
                    if (web != null && told != null) web.evaluateJavascript("window.dispatchEvent(new CustomEvent('velora-saved', { detail: " + told + " }))", null);
                });
            }, "velora-save").start();
        }
    }

    /** How a save ended, for the page that asked for the file. */
    private static String told(String url, String name, String failed) {
        try { return new JSONObject().put("path", Uri.parse(url).getPath()).put("name", name).put("ok", failed == null).put("error", failed == null ? "" : failed).toString(); }
        catch (Exception e) { return null; }
    }

    /** Only the IPv4 addresses matter here: the others change by themselves all day. */
    private static List<LinkAddress> v4(LinkProperties p) {
        List<LinkAddress> r = new ArrayList<LinkAddress>();
        for (LinkAddress a : p.getLinkAddresses()) if (a.getAddress() instanceof Inet4Address) r.add(a);
        return r;
    }

    /** Wi-Fi or the hotspot changed: look for the laptop again. */
    private void watchNetwork() {
        ConnectivityManager m = (ConnectivityManager) getSystemService(CONNECTIVITY_SERVICE);
        // the Wi-Fi networks and their addresses, so a connection to the laptop goes over the right one: a Wi-Fi without internet (the
        // laptop's own hotspot) is otherwise passed over for mobile data, where the laptop cannot be found
        final Map<Network, List<LinkAddress>> wifi = new ConcurrentHashMap<Network, List<LinkAddress>>();
        Net.route = (socket, ip) -> {
            byte[] target = InetAddress.getByName(ip).getAddress();
            for (Map.Entry<Network, List<LinkAddress>> e : wifi.entrySet())
                for (LinkAddress a : e.getValue())
                    if (Net.sameNet(a.getAddress().getAddress(), target, a.getPrefixLength())) { e.getKey().bindSocket(socket); return; }
        };
        // what is connected NOW, before the first look: the callbacks below arrive a moment later, and until then a look for a laptop
        // on a Wi-Fi without internet went out over mobile data and found nothing
        try {
            for (Network n : m.getAllNetworks()) {
                NetworkCapabilities c = m.getNetworkCapabilities(n);
                LinkProperties p = m.getLinkProperties(n);
                if (c != null && p != null && c.hasTransport(NetworkCapabilities.TRANSPORT_WIFI)) wifi.put(n, v4(p));
            }
        } catch (Exception e) { /* the callbacks say it a moment later */ }
        network = new ConnectivityManager.NetworkCallback() {
            @Override public void onAvailable(Network n) { if (!wifi.containsKey(n)) brain.networkChanged(); }
            @Override public void onLost(Network n) { wifi.remove(n); brain.networkChanged(); }
            @Override public void onLinkPropertiesChanged(Network n, LinkProperties p) {
                List<LinkAddress> now = v4(p), before = wifi.put(n, now);
                if (!now.equals(before)) brain.networkChanged();
            }
        };
        try { m.registerNetworkCallback(new NetworkRequest.Builder().addTransportType(NetworkCapabilities.TRANSPORT_WIFI).build(), network); }
        catch (Exception e) { network = null; }
    }

    @Override
    protected void onResume() {
        super.onResume();
        // started while the app is in front (Android allows nothing else); Android may stop it again after a while in the background
        try { startService(new Intent(this, ClosedService.class)); } catch (Exception e) { /* the laptop's auto-lock time still locks */ }
        // the hotspot switching on or off is not always announced: a quick look when the app comes back costs nothing when the laptop is where it was
        if (brain != null && !"found".equals(brain.state())) brain.search();
    }

    @Override
    public void onRequestPermissionsResult(int code, String[] permissions, int[] results) {
        if (code == 3) { if (localNetworkAllowed()) brain.networkChanged(); return; }
        if (code != 1 || cameraAsk == null) return;
        if (results.length > 0 && results[0] == PackageManager.PERMISSION_GRANTED) cameraAsk.grant(new String[] { PermissionRequest.RESOURCE_VIDEO_CAPTURE });
        else cameraAsk.deny();
        cameraAsk = null;
    }

    @Override
    protected void onActivityResult(int code, int result, Intent data) {
        if (code == 3) { trashDone(result == RESULT_OK); return; }                    // the "remove from this phone" confirmation
        if (code != 2 || chooser == null) return;
        Uri[] picked = null;
        if (result == RESULT_OK && data != null) {
            if (data.getClipData() != null) {
                picked = new Uri[data.getClipData().getItemCount()];
                for (int i = 0; i < picked.length; i++) picked[i] = data.getClipData().getItemAt(i).getUri();
            } else if (data.getData() != null) picked = new Uri[] { data.getData() };
        }
        picks.put(++pickSeq, picked != null ? picked : new Uri[0]);                   // 7.6.3: kept for a later "remove from this phone", nothing else
        chooser.onReceiveValue(picked);
        chooser = null;
    }

    /** 7.6.3: Android's own confirmation (MediaStore.createTrashRequest) answered - told to whichever page asked. */
    private void trashDone(boolean ok) {
        int id = pendingTrashPick; pendingTrashPick = -1;
        if (web == null || id < 0) return;
        web.evaluateJavascript("window.dispatchEvent(new CustomEvent('velora-trashed', { detail: { pickId: " + id + ", ok: " + ok + " } }))", null);
    }

    @Override
    public void onBackPressed() { back(); }          // Android 12 and older; newer ones use the callback registered above

    @Override
    protected void onDestroy() {
        if (isFinishing()) sayGoodbye();                  // closed by its owner (not Android tidying up, not a turned screen)
        if (network != null) ((ConnectivityManager) getSystemService(CONNECTIVITY_SERVICE)).unregisterNetworkCallback(network);
        if (proxy != null) proxy.stop();
        if (web != null) web.destroy();
        super.onDestroy();
    }
}
