// Velora for Android - core/Brain.java: what the app knows and does: the paired laptop (its certificate and the places it was found), looking
// for it, pairing from a scanned code, and the answers for the app's own start screen. The only Android part is where the values are kept
// (Store) and where the app's pages are read from (Pages), so all of it is tested on a PC.
package app.velora.phone.core;

import java.nio.charset.StandardCharsets;
import java.security.SecureRandom;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Base64;
import java.util.List;

public final class Brain implements Proxy.Host {
    public interface Store { String get(String key); void put(String key, String value); }
    public interface Pages { byte[] read(String name); }        // the app's own files (assets), null when there is none
    /** One look for the laptop: its known places, then everywhere. waitMs = how long each other address may take to answer. */
    public interface Look { String find(Pin pin, List<String> known, List<String> mine, int waitMs); }

    private final Store store;
    private final Pages pages;
    private final String secret;
    private volatile String target;
    private volatile String state = "idle", message = "";
    private volatile String pending;                            // "/pair?c=..&n=.." to open once the laptop is reached
    private Thread looking;
    public List<String> mine = null;                            // tests set their own address list
    Look look = (pin, known, me, waitMs) -> pin == null ? null : Finder.find(pin, known, me, waitMs);      // tests set their own
    long pauseMs = 1500;                                        // between two looks
    // 7.6.1: one miss is not "not found" - the laptop may only just have joined, or be slow to answer the first time
    private static final int[] WAITS = { 900, 1800, 1800 };
    private volatile int round;                                 // 0 = the first look
    private boolean changed;                                    // the network changed while looking
    private int era;                                            // paired anew or forgotten: an older look's answer no longer counts

    public Brain(Store store, Pages pages) {
        this.store = store;
        this.pages = pages;
        byte[] b = new byte[24];
        new SecureRandom().nextBytes(b);
        secret = Base64.getUrlEncoder().withoutPadding().encodeToString(b);
    }

    public String secret() { return secret; }
    public String target() { return target; }
    public String state() { return state; }
    public boolean paired() { return store.get("ca") != null; }

    public Pin pin() {
        String ca = store.get("ca");
        if (ca == null) return null;
        try { return new Pin(Base64.getDecoder().decode(ca)); } catch (Exception e) { return null; }
    }

    private List<String> places() {
        String p = store.get("places");
        return p == null || p.length() == 0 ? new ArrayList<String>() : new ArrayList<String>(Arrays.asList(p.split(",")));
    }

    private void remember(String place) {
        List<String> p = places();
        p.remove(place);
        p.add(0, place);
        while (p.size() > 8) p.remove(p.size() - 1);
        StringBuilder b = new StringBuilder();
        for (String s : p) { if (b.length() > 0) b.append(','); b.append(s); }
        store.put("places", b.toString());
    }

    public void lost(String where) {
        if (where != null && where.equals(target)) { target = null; state = "idle"; search(); }
    }

    /** The phone's network changed: look again (the old address is tried first). A look already running starts over - what it
     *  has tried so far was on the network as it was. */
    public synchronized void networkChanged() {
        target = null;
        if (looking != null) { changed = true; round = 0; state = "searching"; notifyAll(); }
        else { state = "idle"; search(); }
    }

    public synchronized void search() {
        if (!paired() || looking != null) return;
        state = "searching"; message = ""; round = 0; changed = false;
        final int mineEra = era;
        looking = new Thread(() -> {
            int tries = 0;
            for (;;) {
                String found = null;
                try { found = look.find(pin(), places(), mine != null ? mine : Finder.myAddresses(), WAITS[tries]); }
                catch (RuntimeException e) { /* a damaged list of places: nothing found this time */ }
                synchronized (Brain.this) {
                    if (era != mineEra) return;
                    if (found != null) { remember(found); target = found; state = "found"; looking = null; return; }
                    if (!changed && tries + 1 >= WAITS.length) { target = null; state = "notfound"; looking = null; return; }
                    if (!changed) try { Brain.this.wait(pauseMs); } catch (InterruptedException e) { looking = null; return; }
                    if (era != mineEra) return;
                    tries = changed ? 0 : tries + 1;
                    changed = false;
                    round = tries;
                }
            }
        }, "velora-find");
        looking.setDaemon(true);
        looking.start();
    }

    /** A code read by the camera (or pasted). Checks it, fetches the laptop's certificate, and keeps it only when the mark matches. */
    public synchronized String pair(String text) {
        Net.Link link = Net.parse(text);
        if (link == null) return "That is not a Velora app code. On the laptop use Devices → Add a phone (Velora 7.2 or newer).";
        try {
            byte[] ca = Net.fetchCa(link);
            String fresh = Base64.getEncoder().encodeToString(ca);
            if (!fresh.equals(store.get("ca"))) store.put("places", "");            // another laptop: its old places mean nothing
            store.put("ca", fresh);
            String place = link.ip + ":" + link.port;
            remember(place);
            era++; looking = null;                                                   // a look for the laptop as it was before: over
            target = place; state = "found"; message = "";
            pending = "/pair?c=" + link.code + (link.name.length() > 0 ? "&n=" + link.name : "");
            return null;
        } catch (Exception e) {
            String why = e.getMessage() == null ? e.getClass().getSimpleName() : e.getMessage();
            return why.startsWith("That is not") || why.startsWith("The laptop did not") ? why
                : "Could not reach the laptop at " + link.ip + ". Is the phone on the same Wi-Fi (or is the laptop on this phone's hotspot)? (" + why + ")";
        }
    }

    public synchronized void forget() {
        era++; looking = null; notifyAll();
        store.put("ca", null);
        store.put("places", "");
        target = null; pending = null; state = "idle"; message = "";
    }

    private static String json(String s) {
        StringBuilder b = new StringBuilder("\"");
        for (char c : (s == null ? "" : s).toCharArray()) {
            if (c == '"' || c == '\\') b.append('\\').append(c);
            else if (c < 32) b.append(' ');
            else b.append(c);
        }
        return b.append('"').toString();
    }

    private static Object[] answer(String type, String body) { return new Object[] { type, body.getBytes(StandardCharsets.UTF_8) }; }

    public Object[] own(String method, String path, String query) {
        if (path.equals("/_velora/api/status") || (method.equals("POST") && path.startsWith("/_velora/api/"))) {
            if (path.equals("/_velora/api/search")) { target = null; search(); }
            else if (path.equals("/_velora/api/pair")) { String why = pair(Proxy.arg(query, "link")); message = why == null ? "" : why; }
            else if (path.equals("/_velora/api/forget")) forget();
            else if (path.equals("/_velora/api/go")) pending = null;
            List<String> m = mine != null ? mine : Finder.myAddresses();
            return answer("application/json", "{\"paired\":" + paired() + ",\"state\":" + json(state) + ",\"at\":" + json(target) + ",\"next\":" + json(pending != null ? pending : "/#/home")
                + ",\"message\":" + json(message) + ",\"networks\":" + m.size() + ",\"round\":" + round + "}");
        }
        String name = path.substring("/_velora/".length());
        if (name.equals("start")) name = "start.html";
        if (name.contains("..")) return null;
        byte[] bytes = pages.read(name);
        if (bytes == null) return null;
        String type = name.endsWith(".js") ? "text/javascript" : name.endsWith(".css") ? "text/css" : name.endsWith(".png") ? "image/png" : "text/html; charset=utf-8";
        return new Object[] { type, bytes };
    }
}
