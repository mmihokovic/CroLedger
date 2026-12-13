package hr.croledger.as4;

import com.helger.phase4.crypto.AS4CryptoFactoryInMemoryKeyStore;
import java.math.BigInteger;
import java.security.KeyPair;
import java.security.KeyPairGenerator;
import java.security.KeyStore;
import java.security.PrivateKey;
import java.security.SecureRandom;
import java.security.cert.Certificate;
import java.security.cert.X509Certificate;
import java.time.Instant;
import java.util.Date;
import java.util.UUID;
import javax.net.ssl.KeyManagerFactory;
import javax.net.ssl.SSLContext;
import javax.net.ssl.TrustManager;
import javax.net.ssl.TrustManagerFactory;
import org.bouncycastle.asn1.x500.X500Name;
import org.bouncycastle.asn1.x509.BasicConstraints;
import org.bouncycastle.asn1.x509.ExtendedKeyUsage;
import org.bouncycastle.asn1.x509.Extension;
import org.bouncycastle.asn1.x509.GeneralName;
import org.bouncycastle.asn1.x509.GeneralNames;
import org.bouncycastle.asn1.x509.KeyPurposeId;
import org.bouncycastle.asn1.x509.KeyUsage;
import org.bouncycastle.cert.jcajce.JcaX509CertificateConverter;
import org.bouncycastle.cert.jcajce.JcaX509v3CertificateBuilder;
import org.bouncycastle.operator.jcajce.JcaContentSignerBuilder;

record LocalCertificates(X509Certificate issuer, Identity sender, Identity receiver, KeyStore trust) {
    static LocalCertificates create() throws Exception {
        var generator = KeyPairGenerator.getInstance("RSA");
        generator.initialize(2048);
        var issuerKeys = generator.generateKeyPair();
        var issuerName = new X500Name("CN=CroLedger AS4 demo CA");
        var issuer = issue(issuerName, issuerKeys.getPrivate(), issuerName, issuerKeys, true);
        var trust = emptyStore();
        trust.setCertificateEntry("local-demo-ca", issuer);
        var sender = identity("CroLedger-AS4-Sender", generator.generateKeyPair(), issuerName, issuerKeys.getPrivate(), issuer);
        var receiver = identity("CroLedger-AS4-Receiver", generator.generateKeyPair(), issuerName, issuerKeys.getPrivate(), issuer);
        return new LocalCertificates(issuer, sender, receiver, trust);
    }

    SSLContext clientTls() throws Exception {
        var context = SSLContext.getInstance("TLS");
        context.init(null, trustManagers(), null);
        return context;
    }

    SSLContext receiverTls() throws Exception {
        var keys = KeyManagerFactory.getInstance(KeyManagerFactory.getDefaultAlgorithm());
        keys.init(receiver.keys(), receiver.password());
        var context = SSLContext.getInstance("TLS");
        context.init(keys.getKeyManagers(), trustManagers(), null);
        return context;
    }

    private TrustManager[] trustManagers() throws Exception {
        var managers = TrustManagerFactory.getInstance(TrustManagerFactory.getDefaultAlgorithm());
        managers.init(trust);
        return managers.getTrustManagers();
    }

    private static Identity identity(String name, KeyPair keys, X500Name issuerName, PrivateKey issuerKey, X509Certificate issuer)
        throws Exception {
        var certificate = issue(issuerName, issuerKey, new X500Name("CN=" + name), keys, false);
        var password = UUID.randomUUID().toString().toCharArray();
        var store = emptyStore();
        store.setKeyEntry(name, keys.getPrivate(), password, new Certificate[] {certificate, issuer});
        return new Identity(name, store, password, certificate);
    }

    private static X509Certificate issue(X500Name issuer, PrivateKey issuerKey, X500Name subject, KeyPair keys, boolean ca)
        throws Exception {
        var now = Instant.now();
        var serial = new BigInteger(128, new SecureRandom()).add(BigInteger.ONE);
        var certificate = new JcaX509v3CertificateBuilder(issuer, serial, Date.from(now.minusSeconds(60)),
            Date.from(now.plusSeconds(3_600)), subject, keys.getPublic());
        certificate.addExtension(Extension.basicConstraints, true, new BasicConstraints(ca));
        certificate.addExtension(Extension.keyUsage, true,
            new KeyUsage(ca ? KeyUsage.keyCertSign : KeyUsage.digitalSignature));
        if (!ca) {
            certificate.addExtension(Extension.extendedKeyUsage, false, new ExtendedKeyUsage(KeyPurposeId.id_kp_serverAuth));
            certificate.addExtension(Extension.subjectAlternativeName, false,
                new GeneralNames(new GeneralName(GeneralName.iPAddress, "127.0.0.1")));
        }
        return new JcaX509CertificateConverter().getCertificate(
            certificate.build(new JcaContentSignerBuilder("SHA256withRSA").build(issuerKey)));
    }

    private static KeyStore emptyStore() throws Exception {
        var store = KeyStore.getInstance("PKCS12");
        store.load(null, null);
        return store;
    }

    record Identity(String name, KeyStore keys, char[] password, X509Certificate certificate) {
        AS4CryptoFactoryInMemoryKeyStore as4Crypto(KeyStore trust) {
            return new AS4CryptoFactoryInMemoryKeyStore(keys, name, password, trust);
        }
    }
}
