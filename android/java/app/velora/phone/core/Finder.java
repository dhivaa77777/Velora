// Velora for Android - core/Finder.java: WHERE IS THE LAPTOP NOW? Its address changes (home Wi-Fi, the phone's own hotspot, a new hotspot
// session), so the app looks: first the places it has found it before, then every address of the networks the phone is on (never the mobile
// network). Only a computer that proves it is the paired laptop counts - anything else is ignored. Nothing leaves the local network.
package app.velora.phone.core;

import java.net.Inet4Address;
import java.net.InterfaceAddress;
import java.net.NetworkInterface;
import java.util.ArrayList;
import java.util.Collections;
import java.util.Enumeration;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Set;
import java.util.concurrent.CompletionService;
import java.util.concurrent.ExecutorCompletionService;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.Future;
import javax.net.ssl.SSLSocket;

public final class Finder {
    /** The doors Velora normally uses (hotspot, home, and their neighbours when those were busy on the laptop). */
    public static final int[] DOORS = { 8766, 8767, 8768 };

    /** The phone's own private IPv4 addresses on Wi-Fi and hotspot (never mobile data or a VPN). */
    public static List<String> myAddresses() {
        List<String> r = new ArrayList<String>();
        try {
            Enumeration<NetworkInterface> all = NetworkInterface.getNetworkInterfaces();
            while (all != null && all.hasMoreElements()) {
                NetworkInterface n = all.nextElement();
                String name = n.getName().toLowerCase();
                if (!n.isUp() || n.isLoopback() || name.startsWith("rmnet") || name.startsWith("ccmni") || name.startsWith("tun") || name.startsWith("ppp") || name.startsWith("dummy")
                    || name.startsWith("v4-")) continue;
                for (InterfaceAddress a : n.getInterfaceAddresses())
                    if (a.getAddress() instanceof Inet4Address && Net.privateV4(a.getAddress().getHostAddress())) r.add(a.getAddress().getHostAddress());
            }
        } catch (Exception e) { /* no network list: only the known places are tried */ }
        return r;
    }

    /** Every other address of the /24 each of my addresses is in. */
    public static List<String> neighbours(List<String> mine) {
        Set<String> r = new LinkedHashSet<String>();
        for (String me : mine) {
            String net = me.substring(0, me.lastIndexOf('.') + 1);
            for (int i = 1; i < 255; i++) if (!mine.contains(net + i)) r.add(net + i);
        }
        return new ArrayList<String>(r);
    }

    /** "ip:port" of the paired laptop, or null. */
    public static String find(Pin pin, List<String> known, List<String> mine) { return find(pin, known, mine, 900); }

    public static String find(Pin pin, List<String> known, List<String> mine, int waitMs) {
        Set<Integer> ports = new LinkedHashSet<Integer>();
        for (String k : known) ports.add(Integer.parseInt(k.substring(k.indexOf(':') + 1)));
        for (int p : DOORS) ports.add(p);
        String found = first(pin, known, 2500, Math.max(1, known.size()));
        if (found != null) return found;
        List<String> all = new ArrayList<String>();
        List<String> near = neighbours(mine);
        for (int p : ports) for (String ip : near) all.add(ip + ":" + p);       // every address on the usual door first: found sooner
        return first(pin, all, waitMs, 96);
    }

    private static String first(final Pin pin, List<String> places, final int connectMs, int threads) {
        if (places.isEmpty()) return null;
        ExecutorService pool = Executors.newFixedThreadPool(Math.min(threads, places.size()));
        CompletionService<String> done = new ExecutorCompletionService<String>(pool);
        try {
            for (final String place : places) done.submit(() -> {
                int k = place.indexOf(':');
                try {
                    SSLSocket s = Net.open(pin, place.substring(0, k), Integer.parseInt(place.substring(k + 1)), connectMs);
                    s.close();
                    return place;
                } catch (Exception e) { return null; }                       // nothing there, or not our laptop
            });
            for (int i = 0; i < places.size(); i++) {
                Future<String> f = done.take();
                if (f.get() != null) return f.get();
            }
        } catch (Exception e) { return null; }
        finally { pool.shutdownNow(); }
        return null;
    }

    static List<String> only(String one) { return Collections.singletonList(one); }
}
