// Velora for Android - core/Pin.java: THE ONE THING THE APP TRUSTS. At pairing the camera reads the mark of the laptop's own certificate
// authority off the laptop's screen (the "&f=" in the code). The app then fetches that certificate once, checks it has exactly that mark,
// and from then on talks only to a laptop whose certificate was signed by it - for exactly the address it is connecting to.
// Nothing is added to the phone's certificate list, so banking apps see nothing. Plain Java (no Android), so it is tested on a PC.
package app.velora.phone.core;

import java.io.ByteArrayInputStream;
import java.security.MessageDigest;
import java.security.SecureRandom;
import java.security.cert.CertificateException;
import java.security.cert.CertificateFactory;
import java.security.cert.X509Certificate;
import java.util.Base64;
import java.util.Collection;
import java.util.List;
import javax.net.ssl.SSLContext;
import javax.net.ssl.TrustManager;
import javax.net.ssl.X509TrustManager;

public final class Pin {
    private final X509Certificate ca;

    public Pin(byte[] caDer) throws Exception {
        ca = (X509Certificate) CertificateFactory.getInstance("X.509").generateCertificate(new ByteArrayInputStream(caDer));
    }

    /** The mark the laptop puts in its QR code: SHA-256 of the certificate file, base64url without padding. */
    public static String mark(byte[] der) throws Exception {
        return Base64.getUrlEncoder().withoutPadding().encodeToString(MessageDigest.getInstance("SHA-256").digest(der));
    }

    /** Is this certificate chain the pinned laptop, serving this IPv4 address? */
    void check(X509Certificate[] chain, String ip) throws CertificateException {
        if (chain == null || chain.length == 0) throw new CertificateException("no certificate");
        X509Certificate leaf = chain[0];
        try { leaf.verify(ca.getPublicKey()); } catch (Exception e) { throw new CertificateException("not this laptop: signed by someone else"); }
        leaf.checkValidity();
        Collection<List<?>> names = leaf.getSubjectAlternativeNames();
        if (names != null) for (List<?> n : names) if (((Integer) n.get(0)) == 7 && ip.equals(n.get(1))) return;
        throw new CertificateException("the certificate is not for " + ip);
    }

    public SSLContext context(final String ip) throws Exception {
        return with(new X509TrustManager() {
            public void checkClientTrusted(X509Certificate[] c, String a) throws CertificateException { throw new CertificateException("no"); }
            public void checkServerTrusted(X509Certificate[] c, String a) throws CertificateException { check(c, ip); }
            public X509Certificate[] getAcceptedIssuers() { return new X509Certificate[0]; }
        });
    }

    /** ONLY for fetching the certificate at pairing: the bytes that come back are then checked against the mark from the screen. */
    static SSLContext anyForBootstrap() throws Exception {
        return with(new X509TrustManager() {
            public void checkClientTrusted(X509Certificate[] c, String a) throws CertificateException { throw new CertificateException("no"); }
            public void checkServerTrusted(X509Certificate[] c, String a) { }
            public X509Certificate[] getAcceptedIssuers() { return new X509Certificate[0]; }
        });
    }

    private static SSLContext with(X509TrustManager m) throws Exception {
        SSLContext s = SSLContext.getInstance("TLS");
        s.init(null, new TrustManager[] { m }, new SecureRandom());
        return s;
    }
}
