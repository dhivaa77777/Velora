// Velora for Android - core/Net.java: the pairing link, a secure connection to one address, and small HTTP reading. Plain Java (tested on a PC).
package app.velora.phone.core;

import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.InetSocketAddress;
import java.net.Socket;
import java.net.URLDecoder;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.List;
import java.util.regex.Matcher;
import java.util.regex.Pattern;
import javax.net.ssl.SSLSocket;

public final class Net {
    /** Exactly what the laptop's QR code holds (the same rules as the web app's lib/veloralink.js). */
    public static final class Link {
        public final String ip, code, name, mark;
        public final int port;
        Link(String ip, int port, String code, String name, String mark) { this.ip = ip; this.port = port; this.code = code; this.name = name; this.mark = mark; }
    }

    private static final Pattern LINK = Pattern.compile("^https://(\\d{1,3}(?:\\.\\d{1,3}){3}):(\\d{4,5})/pair\\?c=([0-9a-f]{32})(?:&n=([\\w%.~!*'()-]{0,240}))?&f=([A-Za-z0-9_-]{43})$");

    /** Sends a socket over the Wi-Fi its address is on. Android sets it: a Wi-Fi without internet (the laptop's own hotspot) is otherwise passed over for mobile data. */
    public interface Route { void use(Socket s, String ip) throws Exception; }
    public static volatile Route route;

    private static Socket socket(String ip) {
        Socket s = new Socket();
        Route r = route;
        if (r != null) try { r.use(s, ip); } catch (Exception e) { /* the phone's own choice then */ }
        return s;
    }

    /** True when the two IPv4 addresses are on the same network of that many leading bits. */
    public static boolean sameNet(byte[] a, byte[] b, int bits) {
        if (a == null || b == null || a.length != 4 || b.length != 4 || bits < 8 || bits > 32) return false;
        for (int i = 0; i < bits; i++) if (((a[i / 8] >> (7 - i % 8)) & 1) != ((b[i / 8] >> (7 - i % 8)) & 1)) return false;
        return true;
    }

    static boolean testLoopback = false;                 // tests on a PC use 127.0.0.1; never set in the app

    public static Link parse(String text) {
        Matcher m = LINK.matcher(text == null ? "" : text.trim());
        if (!m.matches() || !(privateV4(m.group(1)) || (testLoopback && m.group(1).startsWith("127.")))) return null;
        int port = Integer.parseInt(m.group(2));
        if (port < 1024 || port > 65535) return null;
        return new Link(m.group(1), port, m.group(3), m.group(4) == null ? "" : m.group(4), m.group(5));
    }

    public static boolean privateV4(String ip) {
        String[] p = ip.split("\\.");
        if (p.length != 4) return false;
        int[] o = new int[4];
        for (int i = 0; i < 4; i++) {
            try { o[i] = Integer.parseInt(p[i]); } catch (NumberFormatException e) { return false; }
            if (o[i] < 0 || o[i] > 255 || !String.valueOf(o[i]).equals(p[i])) return false;
        }
        return o[0] == 10 || (o[0] == 172 && o[1] >= 16 && o[1] <= 31) || (o[0] == 192 && o[1] == 168);
    }

    /** Connects and proves the other end is the paired laptop. Throws when it is anything else. */
    public static SSLSocket open(Pin pin, String ip, int port, int connectMs) throws Exception {
        Socket raw = socket(ip);
        boolean ok = false;
        try {
            raw.connect(new InetSocketAddress(ip, port), connectMs);
            raw.setSoTimeout(8000);
            SSLSocket s = (SSLSocket) pin.context(ip).getSocketFactory().createSocket(raw, ip, port, true);
            s.startHandshake();
            s.setSoTimeout(120000);
            s.setTcpNoDelay(true);
            ok = true;
            return s;
        } finally { if (!ok) try { raw.close(); } catch (IOException e) { /* closing */ } }
    }

    /** Reads up to and including the empty line. Null at a clean end of stream. */
    static String readHead(InputStream in) throws IOException {
        ByteArrayOutputStream b = new ByteArrayOutputStream();
        int state = 0, c;
        while ((c = in.read()) >= 0) {
            b.write(c);
            state = (c == '\r' && (state == 0 || state == 2)) ? state + 1 : (c == '\n' && (state == 1 || state == 3)) ? state + 1 : (c == '\r' ? 1 : 0);
            if (state == 4) return new String(b.toByteArray(), StandardCharsets.ISO_8859_1);
            if (b.size() > 65536) throw new IOException("headers too long");
        }
        if (b.size() == 0) return null;
        throw new IOException("cut off");
    }

    static List<String> lines(String head) {
        List<String> r = new ArrayList<String>();
        for (String l : head.split("\r\n")) if (l.length() > 0) r.add(l);
        return r;
    }

    /** The name a file from the laptop is saved under (app 1.5). Read from the laptop's own reply: Android's name guesser does not
     *  understand it and saved every file as "get.bin". */
    public static String fileName(String disposition, String url) {
        String name = null;
        if (disposition != null) {
            Matcher m = Pattern.compile("(?i)filename\\*\\s*=\\s*UTF-8''([^;]*)").matcher(disposition);    // the full name, any language
            if (m.find()) {
                try { name = URLDecoder.decode(m.group(1).trim().replace("+", "%2B"), "UTF-8"); }
                catch (Exception e) { name = null; }                                              // a broken code: the plain name below
            }
            if (name == null) {
                m = Pattern.compile("(?i)filename\\s*=\\s*(?:\"([^\"]*)\"|([^;]*))").matcher(disposition);
                if (m.find()) name = m.group(1) != null ? m.group(1) : m.group(2);
            }
        }
        if (name == null || name.trim().length() == 0) {
            int q = url.indexOf('?');
            String path = q < 0 ? url : url.substring(0, q);
            name = path.substring(path.lastIndexOf('/') + 1);
        }
        name = name.replaceAll("[\\\\/:*?\"<>|\\p{Cntrl}]", "_").trim();                               // only a name, never a path
        while (name.startsWith(".")) name = name.substring(1);
        return name.length() > 0 ? name : "Velora file";
    }

    static String header(List<String> lines, String name) {
        for (int i = 1; i < lines.size(); i++) {
            String l = lines.get(i); int k = l.indexOf(':');
            if (k > 0 && l.substring(0, k).trim().equalsIgnoreCase(name)) return l.substring(k + 1).trim();
        }
        return null;
    }

    static void copy(InputStream in, OutputStream out, long count) throws IOException {
        byte[] buf = new byte[65536];
        while (count > 0) {
            int n = in.read(buf, 0, (int) Math.min(buf.length, count));
            if (n < 0) throw new IOException("cut off");
            out.write(buf, 0, n); count -= n;
        }
        out.flush();
    }

    /** A chunked body, passed through exactly. */
    static void copyChunked(InputStream in, OutputStream out) throws IOException {
        for (;;) {
            String size = line(in);
            out.write((size + "\r\n").getBytes(StandardCharsets.ISO_8859_1));
            long n = Long.parseLong(size.split(";")[0].trim(), 16);
            if (n == 0) {
                for (;;) { String t = line(in); out.write((t + "\r\n").getBytes(StandardCharsets.ISO_8859_1)); if (t.length() == 0) { out.flush(); return; } }
            }
            copy(in, out, n);
            String end = line(in);
            out.write((end + "\r\n").getBytes(StandardCharsets.ISO_8859_1));
            out.flush();
        }
    }

    private static String line(InputStream in) throws IOException {
        StringBuilder b = new StringBuilder();
        int c;
        while ((c = in.read()) >= 0) {
            if (c == '\n') return b.length() > 0 && b.charAt(b.length() - 1) == '\r' ? b.substring(0, b.length() - 1) : b.toString();
            b.append((char) c);
            if (b.length() > 8192) throw new IOException("line too long");
        }
        throw new IOException("cut off");
    }

    /** One GET on an already proven connection (pairing and tests). Returns the body; cookies set by the answer are added to "jar". */
    static byte[] get(SSLSocket s, String ip, int port, String path, List<String> jar, int[] status) throws IOException {
        StringBuilder req = new StringBuilder("GET " + path + " HTTP/1.1\r\nHost: " + ip + ":" + port + "\r\nConnection: close\r\n");
        if (!jar.isEmpty()) req.append("Cookie: ").append(join(jar)).append("\r\n");
        s.getOutputStream().write(req.append("\r\n").toString().getBytes(StandardCharsets.ISO_8859_1));
        s.getOutputStream().flush();
        InputStream in = s.getInputStream();
        String head = readHead(in);
        if (head == null) throw new IOException("no answer");
        List<String> l = lines(head);
        status[0] = Integer.parseInt(l.get(0).split(" ")[1]);
        for (int i = 1; i < l.size(); i++)
            if (l.get(i).regionMatches(true, 0, "Set-Cookie:", 0, 11)) jar.add(l.get(i).substring(11).trim().split(";")[0]);
        ByteArrayOutputStream body = new ByteArrayOutputStream();
        String len = header(l, "Content-Length");
        if (len != null) copy(in, body, Long.parseLong(len));
        else { byte[] buf = new byte[8192]; int n; while ((n = in.read(buf)) >= 0) { body.write(buf, 0, n); if (body.size() > 1 << 20) break; } }
        return body.toByteArray();
    }

    static String join(List<String> jar) {
        StringBuilder b = new StringBuilder();
        for (String c : jar) { if (b.length() > 0) b.append("; "); b.append(c); }
        return b.toString();
    }

    /** At pairing: fetch the laptop's certificate and accept it only if it has the mark the camera read off the laptop's screen. */
    public static byte[] fetchCa(Link link) throws Exception {
        List<String> jar = new ArrayList<String>();
        int[] status = new int[1];
        // the home door gives the certificate only after the pairing link itself was opened (a short cookie); the code is not used up by this
        SSLSocket a = bootstrap(link);
        try { get(a, link.ip, link.port, "/pair?c=" + link.code, jar, status); } finally { a.close(); }
        if (status[0] != 303) throw new IOException("The laptop did not accept this code. Make a new one on the laptop.");
        SSLSocket b = bootstrap(link);
        byte[] ca;
        try { ca = get(b, link.ip, link.port, "/ca.crt", jar, status); } finally { b.close(); }
        if (status[0] != 200 || !Pin.mark(ca).equals(link.mark)) throw new IOException("That is not the laptop whose code you scanned.");
        return ca;
    }

    private static SSLSocket bootstrap(Link link) throws Exception {
        Socket raw = socket(link.ip);
        raw.connect(new InetSocketAddress(link.ip, link.port), 5000);
        raw.setSoTimeout(10000);
        SSLSocket s = (SSLSocket) Pin.anyForBootstrap().getSocketFactory().createSocket(raw, link.ip, link.port, true);
        s.startHandshake();
        return s;
    }
}
