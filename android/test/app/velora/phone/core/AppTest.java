// Velora for Android - tests on a PC (no phone): the pairing link rules, the certificate pin, finding the laptop and the app's own door,
// against the dev server's phone door (tools\dev-server.ps1; it writes a fresh pairing link to tools\.dev-pair.txt).
//   java app.velora.phone.core.AppTest <pairing link> <dist\velora.apk, or a folder of screens> [serve]
package app.velora.phone.core;

import java.io.File;
import java.nio.file.Files;
import java.util.Arrays;
import java.util.Collections;
import java.util.HashMap;
import java.util.Map;
import java.util.concurrent.atomic.AtomicInteger;
import java.util.zip.ZipEntry;
import java.util.zip.ZipFile;

public final class AppTest {
    static int pass = 0, fail = 0;
    static void ok(boolean yes, String what) { if (yes) pass++; else { fail++; System.out.println("FAIL " + what); } }

    // a folder of screens, or the built .apk read the way Android reads it: the entry "assets/web/<name>", forward slashes only
    static byte[] screen(File from, String name) throws Exception {
        if (!from.isFile()) return Files.readAllBytes(new File(from, name).toPath());
        try (ZipFile zip = new ZipFile(from)) {
            ZipEntry e = zip.getEntry("assets/web/" + name);
            if (e == null) return null;
            try (java.io.InputStream in = zip.getInputStream(e)) { return in.readAllBytes(); }
        }
    }

    static boolean becomes(Brain b, String state) throws Exception {
        for (int i = 0; i < 200; i++) { if (b.state().equals(state)) return true; Thread.sleep(20); }
        return false;
    }

    static Brain looker(final Map<String, String> m, Brain.Look look, long pauseMs) {
        m.put("ca", "x");
        Brain b = new Brain(new Brain.Store() {
            public String get(String k) { return m.get(k); }
            public void put(String k, String v) { if (v == null) m.remove(k); else m.put(k, v); }
        }, name -> null);
        b.mine = Collections.emptyList(); b.look = look; b.pauseMs = pauseMs;
        return b;
    }

    // 7.6.1: "Try again" after one look, and a tap then found it - the app must do that by itself
    static void keepsLooking() throws Exception {
        final AtomicInteger looks = new AtomicInteger();
        Brain b = looker(new HashMap<String, String>(), (p, k, me, w) -> looks.incrementAndGet() < 2 ? null : "10.0.0.2:8766", 30);
        b.search();
        ok(becomes(b, "found") && looks.get() == 2, "a laptop that answers the second look is found without a tap: " + looks.get());

        looks.set(0);
        b = looker(new HashMap<String, String>(), (p, k, me, w) -> { looks.incrementAndGet(); return null; }, 30);
        b.search();
        ok(becomes(b, "notfound") && looks.get() == 3, "three looks before it says not found: " + looks.get());

        // the Wi-Fi comes while it waits between two looks: at once, not after the wait
        final boolean[] up = { false };
        looks.set(0);
        b = looker(new HashMap<String, String>(), (p, k, me, w) -> { looks.incrementAndGet(); return up[0] ? "10.0.0.2:8766" : null; }, 60000);
        b.search();
        Thread.sleep(150);
        up[0] = true; b.networkChanged();
        ok(becomes(b, "found"), "a network that appears is looked at at once");

        // a change during the LAST look: it used to be ignored, and the app said "not found" about the network before
        looks.set(0);
        final Brain[] self = new Brain[1];
        self[0] = looker(new HashMap<String, String>(), (p, k, me, w) -> {
            int n = looks.incrementAndGet();
            if (n == 3) self[0].networkChanged();
            return n == 4 ? "10.0.0.2:8766" : null;
        }, 20);
        self[0].search();
        ok(becomes(self[0], "found") && looks.get() == 4, "a change during a look starts the looking over: " + looks.get() + " " + self[0].state());

        b = looker(new HashMap<String, String>(), (p, k, me, w) -> { try { Thread.sleep(200); } catch (InterruptedException e) { } return "10.0.0.2:8766"; }, 20);
        b.search(); Thread.sleep(50); b.forget(); Thread.sleep(400);
        ok(b.state().equals("idle") && b.target() == null, "a forgotten laptop is not brought back by a look that was running: " + b.state());
    }

    public static void main(String[] args) throws Exception {
        keepsLooking();
        String link = args[0];
        final File assets = new File(args[1]);
        boolean serve = args.length > 2;

        // the name a file from the laptop is saved under: exactly the reply lines the laptop sends (1.4 saved every one of these as "get.bin")
        String get = "http://127.0.0.1:5000/api/v1/beam/get?b=abc&f=0";
        ok(Net.fileName("attachment; filename=\"Season 1 (2001 - 720p).zip\"; filename*=UTF-8''Season%201%20%282001%20-%20720p%29.zip", get).equals("Season 1 (2001 - 720p).zip"), "a zip keeps its name");
        ok(Net.fileName("attachment; filename=\"a + b, c; d.mkv\"; filename*=UTF-8''a%20%2B%20b%2C%20c%3B%20d.mkv", get).equals("a + b, c; d.mkv"), "plus, comma and semicolon stay");
        ok(Net.fileName("attachment; filename=\"______.mp4\"; filename*=UTF-8''%E0%AE%A4%E0%AE%AE%E0%AE%BF%E0%AE%B4%E0%AF%8D.mp4", get).equals("\u0ba4\u0bae\u0bbf\u0bb4\u0bcd.mp4"), "a Tamil name is not turned into underlines");
        ok(Net.fileName("attachment; filename=\"Velora.apk\"", get).equals("Velora.apk"), "the plain form");
        ok(Net.fileName("attachment; filename=\"..\\..\\x.txt\"; filename*=UTF-8''..%2F..%2Fx.txt", get).indexOf('/') < 0, "never a path");
        ok(Net.fileName("attachment; filename=\"ok.txt\"; filename*=UTF-8''%ZZ", get).equals("ok.txt"), "a broken code: the plain name");
        ok(Net.fileName(null, "http://127.0.0.1:5000/api/file/photo.jpg?x=1").equals("photo.jpg"), "no reply line: the end of the address");
        ok(Net.fileName("", "http://127.0.0.1:5000/").equals("Velora file"), "nothing to go by: still a name");

        ok(Net.parse("https://192.168.1.14:8767/pair?c=0123456789abcdef0123456789abcdef&n=x&f=" + "A".repeat(43)) != null, "a laptop code is read");
        ok(Net.parse("https://8.8.8.8:8766/pair?c=0123456789abcdef0123456789abcdef&f=" + "A".repeat(43)) == null, "a public address is refused");
        ok(Net.parse("https://192.168.1.14:8767/pair?c=0123456789abcdef0123456789abcdef") == null, "a code without the certificate mark is refused");
        ok(Net.parse("http://192.168.1.14:8767/pair?c=0123456789abcdef0123456789abcdef&f=" + "A".repeat(43)) == null, "plain http is refused");
        ok(Finder.neighbours(Arrays.asList("10.0.0.7")).size() == 253 && !Finder.neighbours(Arrays.asList("10.0.0.7")).contains("10.0.0.7"), "every other address of my network");

        ok(Net.sameNet(new byte[] { (byte) 192, (byte) 168, (byte) 137, 5 }, new byte[] { (byte) 192, (byte) 168, (byte) 137, 1 }, 24)
            && !Net.sameNet(new byte[] { 10, 1, 2, 3 }, new byte[] { (byte) 192, (byte) 168, (byte) 137, 1 }, 24), "which Wi-Fi an address belongs to");
        final int[] routed = { 0 };
        Net.route = (socket, ip) -> routed[0]++;
        Net.testLoopback = true;
        final Map<String, String> kept = new HashMap<String, String>();
        Brain brain = new Brain(new Brain.Store() {
            public String get(String k) { return kept.get(k); }
            public void put(String k, String v) { if (v == null) kept.remove(k); else kept.put(k, v); }
        }, name -> { try { return screen(assets, name); } catch (Exception e) { return null; } });
        brain.mine = Collections.emptyList();
        // the app opens to "not found" if a screen is not where Android looks for it: ask for each one, from the built app file when given it
        for (String name : new String[] { "start", "start.css", "start.js", "logo.png", "web/core/scanner.js", "web/core/dom.js", "web/lib/veloralink.js", "web/lib/qrread.js" })
            ok(brain.own("GET", "/_velora/" + name, "") != null, "the app carries the screen " + name);

        String wrongMark = link.replaceAll("f=[A-Za-z0-9_-]{43}", "f=" + "B".repeat(43));
        String why = brain.pair(wrongMark);
        ok(why != null && !brain.paired(), "a laptop whose certificate does not have the mark is refused: " + why);

        why = brain.pair(link);
        ok(why == null && brain.paired() && brain.target() != null, "the right code pairs: " + why);

        Net.Link l = Net.parse(link);
        Pin pin = brain.pin();
        try { Net.open(pin, l.ip, l.port, 3000).close(); ok(true, ""); } catch (Exception e) { ok(false, "the pinned connection: " + e); }
        ok(routed[0] > 0, "every connection to the laptop asks which network to use");
        try { new Pin(new byte[] { 1 }); ok(false, "rubbish certificate"); } catch (Exception e) { ok(true, ""); }
        ok(Finder.find(pin, Collections.singletonList(l.ip + ":" + l.port), Collections.<String>emptyList()) != null, "found again at the place it knows");
        ok(Finder.find(pin, Collections.singletonList(l.ip + ":1"), Collections.<String>emptyList()) == null, "nothing where nothing listens");

        Proxy proxy = new Proxy(brain);
        int port = proxy.start(serve ? 47811 : 0);
        java.net.HttpURLConnection c = (java.net.HttpURLConnection) new java.net.URL("http://127.0.0.1:" + port + "/_velora/api/status").openConnection();
        ok(c.getResponseCode() == 403, "another app on the phone gets nothing from the door");
        c = (java.net.HttpURLConnection) new java.net.URL("http://127.0.0.1:" + port + "/_velora/api/status").openConnection();
        c.setRequestProperty("Cookie", Proxy.GATE + "=" + brain.secret());
        ok(c.getResponseCode() == 200 && new String(c.getInputStream().readAllBytes()).contains("\"paired\":true"), "the app's own status");
        c = (java.net.HttpURLConnection) new java.net.URL("http://127.0.0.1:" + port + "/api/v1/hello").openConnection();
        c.setRequestProperty("Cookie", Proxy.GATE + "=" + brain.secret());
        c.setRequestProperty("Accept", "application/json");              // the page's own request for data, not a page
        String hello = c.getResponseCode() == 200 ? new String(c.getInputStream().readAllBytes()) : String.valueOf(c.getResponseCode());
        // on the home Wi-Fi door a phone without the pairing cookie gets no answer at all: the app's door says 503 and does NOT go looking elsewhere
        ok(hello.contains("\"app\":\"Velora\"") || hello.equals("503"), "the laptop's answers come through the door: " + hello);
        ok(brain.target() != null, "a silent door is not a lost laptop");

        long asked = System.currentTimeMillis();
        proxy.bye(Proxy.GATE + "=" + brain.secret());
        ok(System.currentTimeMillis() - asked < 2500, "closing the app is never held up by the goodbye");
        System.out.println(pass + " passed, " + fail + " failed");
        if (serve) { System.out.println("SECRET " + brain.secret()); System.out.flush(); Thread.sleep(600000); }
        proxy.stop();
        System.exit(fail == 0 ? 0 : 1);
    }
}
