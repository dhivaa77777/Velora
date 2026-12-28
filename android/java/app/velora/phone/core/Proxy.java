// Velora for Android - core/Proxy.java: THE APP'S OWN SMALL DOOR. The screens run at http://127.0.0.1:47811 inside the app and never change
// address, whatever the laptop's address is today; this door passes each request to the paired laptop over the pinned secure connection,
// telling it the address it expects (Host, Origin). Only the app's own screens may use it (a secret cookie), and it listens on the phone
// only. It also serves the app's own pages (/_velora/...): finding the laptop and reading its code. Plain Java (tested on a PC).
package app.velora.phone.core;

import java.io.BufferedInputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.InetAddress;
import java.net.ServerSocket;
import java.net.Socket;
import java.net.URLDecoder;
import java.nio.charset.StandardCharsets;
import java.util.List;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import javax.net.ssl.SSLSocket;

public final class Proxy {
    public static final String GATE = "velora_app";

    public interface Host {
        String secret();                                   // the gate cookie's value
        String target();                                   // "ip:port" of the laptop, or null
        Pin pin();                                         // null before pairing
        void lost(String target);                          // the laptop stopped answering there
        /** The app's own pages: returns {content type, bytes} or null (404). */
        Object[] own(String method, String path, String query);
    }

    private final Host host;
    private ServerSocket server;
    private final ExecutorService pool = Executors.newCachedThreadPool();
    public Proxy(Host host) { this.host = host; }

    public int start(int port) throws IOException {
        server = new ServerSocket(port, 50, InetAddress.getByName("127.0.0.1"));
        Thread t = new Thread(() -> {
            while (!server.isClosed()) {
                try { final Socket c = server.accept(); pool.execute(() -> serve(c)); }
                catch (IOException e) { /* closed */ }
            }
        }, "velora-door");
        t.setDaemon(true);
        t.start();
        return server.getLocalPort();
    }

    /** Velora is being closed by its owner: the laptop is told, so the folder locks now and not after the away time. It goes through this
     *  door like any other request; 2 seconds at most, and nothing depends on it getting there. */
    public void bye(String cookies) {
        final ServerSocket door = server;
        if (door == null || door.isClosed() || cookies == null) return;
        final String here = "127.0.0.1:" + door.getLocalPort();
        Thread t = new Thread(() -> {
            try (Socket s = new Socket(InetAddress.getByName("127.0.0.1"), door.getLocalPort())) {
                s.setSoTimeout(1800);
                s.getOutputStream().write(("POST /api/v1/phone/bye HTTP/1.1\r\nHost: " + here + "\r\nOrigin: http://" + here + "\r\nCookie: " + cookies
                        + "\r\nX-Velora: 1\r\nContent-Length: 0\r\nConnection: close\r\n\r\n").getBytes(StandardCharsets.ISO_8859_1));
                s.getInputStream().read();                  // the first byte of the answer: the laptop has it
            } catch (IOException e) { /* the laptop is not there: its auto-lock time locks the folder */ }
        });
        t.start();
        try { t.join(2000); } catch (InterruptedException e) { Thread.currentThread().interrupt(); }
    }

    public void stop() {
        try { if (server != null) server.close(); } catch (IOException e) { /* closing */ }
        pool.shutdownNow();
    }

    private static final long KEEP_MS = 5000;

    private static final class Upstream {
        SSLSocket socket; InputStream in; String target; long used;
        void close() { if (socket != null) try { socket.close(); } catch (IOException e) { /* closing */ } socket = null; }
    }

    private void serve(Socket client) {
        Upstream up = new Upstream();
        try {
            client.setSoTimeout(120000);
            InputStream in = new BufferedInputStream(client.getInputStream());
            OutputStream out = client.getOutputStream();
            String head;
            while ((head = Net.readHead(in)) != null) if (!one(head, in, out, up)) break;
        } catch (Exception e) { /* the page went away or the laptop did: the connection ends */ }
        finally {
            up.close();
            try { client.close(); } catch (IOException e) { /* closing */ }
        }
    }

    private boolean one(String head, InputStream in, OutputStream out, Upstream up) throws Exception {
        List<String> lines = Net.lines(head);
        String[] first = lines.get(0).split(" ");
        String method = first[0], full = first[1];
        int q = full.indexOf('?');
        String path = q < 0 ? full : full.substring(0, q), query = q < 0 ? "" : full.substring(q + 1);
        String lenText = Net.header(lines, "Content-Length");
        long length = lenText == null ? 0 : Long.parseLong(lenText);
        if (Net.header(lines, "Transfer-Encoding") != null) { reply(out, 411, "text/plain", "no".getBytes()); return false; }
        String cookie = Net.header(lines, "Cookie");
        if (cookie == null || !("; " + cookie + ";").contains("; " + GATE + "=" + host.secret() + ";")) { reply(out, 403, "text/plain", "Velora app only".getBytes()); return false; }

        if (path.startsWith("/_velora/")) {
            Net.copy(in, new OutputStream() { public void write(int b) { } public void write(byte[] b, int o, int l) { } }, length);
            Object[] r = host.own(method, path, query);
            if (r == null) reply(out, 404, "text/plain", "not found".getBytes());
            else reply(out, 200, (String) r[0], (byte[]) r[1]);
            return true;
        }

        String target = host.target();
        boolean page = method.equals("GET") && String.valueOf(Net.header(lines, "Accept")).contains("text/html");
        if (target == null || host.pin() == null) { gone(out, page); return false; }
        String self = "https://" + target;

        StringBuilder req = new StringBuilder(method + " " + full + " HTTP/1.1\r\nHost: " + target + "\r\n");
        for (int i = 1; i < lines.size(); i++) {
            String l = lines.get(i); int k = l.indexOf(':');
            if (k < 0) continue;
            String name = l.substring(0, k).trim(), value = l.substring(k + 1).trim();
            if (name.equalsIgnoreCase("Host") || name.equalsIgnoreCase("Connection") || name.equalsIgnoreCase("Accept-Encoding")) continue;
            if (name.equalsIgnoreCase("Origin")) value = self;
            if (name.equalsIgnoreCase("Referer")) value = value.replaceFirst("^http://127\\.0\\.0\\.1:\\d+", self);
            if (name.equalsIgnoreCase("Cookie")) { value = withoutGate(value); if (value.length() == 0) continue; }
            req.append(name).append(": ").append(value).append("\r\n");
        }
        req.append("Connection: keep-alive\r\n\r\n");

        byte[] body = null;
        if (length > 0 && length <= 1 << 20) {
            java.io.ByteArrayOutputStream b = new java.io.ByteArrayOutputStream();
            Net.copy(in, b, length);
            body = b.toByteArray();
        }

        String answer = null;
        for (int attempt = 0; attempt < 2 && answer == null; attempt++) {
            // The laptop closes a connection that has been quiet for 20 s. A GET is simply tried again, but something SENT (a password)
            // is never sent twice, so it goes down an old connection only when that one was in use a moment ago.
            boolean reused = up.socket != null && target.equals(up.target) && (method.equals("GET") || System.currentTimeMillis() - up.used < KEEP_MS), connected = reused;
            try {
                if (!reused) {
                    up.close();
                    int k = target.indexOf(':');
                    up.socket = Net.open(host.pin(), target.substring(0, k), Integer.parseInt(target.substring(k + 1)), 4000);
                    up.in = new BufferedInputStream(up.socket.getInputStream());
                    up.target = target;
                    connected = true;                                  // the laptop's certificate was checked: it is there
                }
                OutputStream to = up.socket.getOutputStream();
                to.write(req.toString().getBytes(StandardCharsets.ISO_8859_1));
                if (body != null) to.write(body);
                else if (length > 0) Net.copy(in, to, length);          // a big upload is streamed (never repeated)
                to.flush();
                answer = Net.readHead(up.in);
                if (answer == null) throw new IOException("closed");
            } catch (Exception e) {
                up.close();
                // a connection that sat idle may have been closed by the laptop: once more on a fresh one, only when nothing can happen twice
                if (reused && method.equals("GET")) continue;
                // The home Wi-Fi door hangs up without a word on a phone it does not let in. That is not a lost laptop: searching again would
                // only knock again and again (and the laptop would pause this address).
                if (connected) refused(out, page);
                else { host.lost(target); gone(out, page); }
                return false;
            }
        }
        if (answer == null) { gone(out, page); return false; }

        List<String> a = Net.lines(answer);
        int status = Integer.parseInt(a.get(0).split(" ")[1]);
        String size = Net.header(a, "Content-Length"), enc = Net.header(a, "Transfer-Encoding");
        boolean chunked = enc != null && enc.toLowerCase().contains("chunked");
        boolean none = method.equals("HEAD") || status == 204 || status == 304 || status < 200;
        boolean untilClose = !none && !chunked && size == null;
        StringBuilder res = new StringBuilder(a.get(0)).append("\r\n");
        boolean upstreamCloses = false;
        for (int i = 1; i < a.size(); i++) {
            String l = a.get(i); int k = l.indexOf(':');
            if (k < 0) continue;
            String name = l.substring(0, k).trim(), value = l.substring(k + 1).trim();
            if (name.equalsIgnoreCase("Connection")) { upstreamCloses = value.equalsIgnoreCase("close"); continue; }
            // the page reaches this door without TLS (on the phone itself), so the cookie must not be marked "secure connections only"
            if (name.equalsIgnoreCase("Set-Cookie")) value = value.replaceAll("(?i);\\s*Secure(?=;|$)", "");
            if (name.equalsIgnoreCase("Location") && value.startsWith(self)) value = value.substring(self.length());
            res.append(name).append(": ").append(value).append("\r\n");
        }
        if (untilClose || upstreamCloses) res.append("Connection: close\r\n");
        out.write(res.append("\r\n").toString().getBytes(StandardCharsets.ISO_8859_1));
        out.flush();
        if (!none) {
            if (chunked) Net.copyChunked(up.in, out);
            else if (size != null) Net.copy(up.in, out, Long.parseLong(size));
            else { byte[] buf = new byte[65536]; int n; while ((n = up.in.read(buf)) >= 0) { out.write(buf, 0, n); out.flush(); } }
        }
        up.used = System.currentTimeMillis();
        if (upstreamCloses || untilClose) up.close();
        return !(untilClose || upstreamCloses);
    }

    private static String withoutGate(String cookie) {
        StringBuilder b = new StringBuilder();
        for (String c : cookie.split(";")) {
            String t = c.trim();
            if (t.length() == 0 || t.startsWith(GATE + "=")) continue;
            if (b.length() > 0) b.append("; ");
            b.append(t);
        }
        return b.toString();
    }

    /** The laptop is there but hung up without answering: a page goes to the app's own screen, which says so and waits for the person. */
    private void refused(OutputStream out, boolean page) throws IOException {
        if (page) {
            out.write("HTTP/1.1 302 Found\r\nLocation: /_velora/start?refused\r\nContent-Length: 0\r\nConnection: close\r\n\r\n".getBytes(StandardCharsets.ISO_8859_1));
            out.flush();
        } else reply(out, 503, "application/json", "{\"error\":\"The laptop did not answer.\"}".getBytes());
    }

    /** The laptop is not there: a page goes to the app's "looking for your laptop" screen, anything else gets a plain 503. */
    private void gone(OutputStream out, boolean page) throws IOException {
        if (page) {
            out.write("HTTP/1.1 302 Found\r\nLocation: /_velora/start\r\nContent-Length: 0\r\nConnection: close\r\n\r\n".getBytes(StandardCharsets.ISO_8859_1));
            out.flush();
        } else reply(out, 503, "application/json", "{\"error\":\"The laptop is not reachable.\"}".getBytes());
    }

    private static void reply(OutputStream out, int status, String type, byte[] body) throws IOException {
        String head = "HTTP/1.1 " + status + " OK\r\nContent-Type: " + type + "\r\nContent-Length: " + body.length + "\r\nCache-Control: no-store\r\n\r\n";
        out.write(head.getBytes(StandardCharsets.ISO_8859_1));
        out.write(body);
        out.flush();
    }

    public static String arg(String query, String name) {
        for (String part : query.split("&")) {
            int k = part.indexOf('=');
            if (k > 0 && part.substring(0, k).equals(name)) try { return URLDecoder.decode(part.substring(k + 1), "UTF-8"); } catch (Exception e) { return ""; }
        }
        return "";
    }
}
