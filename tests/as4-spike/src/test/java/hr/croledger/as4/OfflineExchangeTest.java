package hr.croledger.as4;

import static org.junit.jupiter.api.Assertions.assertArrayEquals;
import static org.junit.jupiter.api.Assertions.assertEquals;
import static org.junit.jupiter.api.Assertions.assertNull;
import static org.junit.jupiter.api.Assertions.assertTrue;

import com.helger.base.io.iface.IHasInputStream;
import com.helger.base.state.ETriState;
import com.helger.collection.commons.CommonsArrayList;
import com.helger.collection.commons.ICommonsList;
import com.helger.http.header.HttpHeaderMap;
import com.helger.mime.IMimeType;
import com.helger.phase4.attachment.IAS4IncomingAttachmentFactory;
import com.helger.phase4.attachment.WSS4JAttachment;
import com.helger.phase4.crypto.ECryptoMode;
import com.helger.phase4.ebms3header.Ebms3SignalMessage;
import com.helger.phase4.ebms3header.Ebms3UserMessage;
import com.helger.phase4.error.AS4ErrorList;
import com.helger.phase4.hredelivery.Phase4HREdeliverySender;
import com.helger.phase4.incoming.AS4IncomingMessageMetadata;
import com.helger.phase4.incoming.AS4IncomingProfileSelectorConstant;
import com.helger.phase4.incoming.AS4IncomingReceiverConfiguration;
import com.helger.phase4.incoming.AS4RequestHandler;
import com.helger.phase4.incoming.IAS4IncomingMessageMetadata;
import com.helger.phase4.incoming.IAS4IncomingMessageState;
import com.helger.phase4.incoming.IAS4ResponseAbstraction;
import com.helger.phase4.incoming.crypto.AS4IncomingSecurityConfiguration;
import com.helger.phase4.incoming.spi.AS4MessageProcessorResult;
import com.helger.phase4.incoming.spi.AS4SignalMessageProcessorResult;
import com.helger.phase4.incoming.spi.IAS4IncomingMessageProcessorSPI;
import com.helger.phase4.messaging.http.HttpRetrySettings;
import com.helger.phase4.mgr.AS4ManagerFactoryInMemory;
import com.helger.phase4.mgr.MetaAS4Manager;
import com.helger.phase4.model.pmode.IPMode;
import com.helger.phase4.model.pmode.resolve.AS4DefaultPModeResolver;
import com.helger.phase4.profile.hredelivery.Phase4HREDeliveryHttpClientSettings;
import com.helger.phase4.sender.EAS4UserMessageSendResult;
import com.helger.phase4.wss.WSSConfigManager;
import com.helger.sbdh.SBDMarshaller;
import com.helger.security.certificate.TrustedCAChecker;
import com.helger.security.revocation.ERevocationCheckMode;
import com.helger.servlet.mock.MockServletContext;
import com.helger.web.scope.mgr.WebScopeManager;
import com.sun.net.httpserver.HttpsConfigurator;
import com.sun.net.httpserver.HttpsExchange;
import com.sun.net.httpserver.HttpsServer;
import java.io.ByteArrayInputStream;
import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.UncheckedIOException;
import java.net.InetSocketAddress;
import java.net.URI;
import java.net.http.HttpClient;
import java.net.http.HttpRequest;
import java.net.http.HttpResponse;
import java.nio.charset.Charset;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.file.StandardOpenOption;
import java.security.cert.X509Certificate;
import java.time.Duration;
import java.util.ArrayList;
import java.util.List;
import java.util.Objects;
import java.util.UUID;
import java.util.concurrent.atomic.AtomicInteger;
import java.util.concurrent.atomic.AtomicReference;
import javax.xml.XMLConstants;
import javax.xml.crypto.dsig.XMLSignature;
import javax.xml.parsers.DocumentBuilderFactory;
import javax.xml.transform.TransformerFactory;
import javax.xml.transform.dom.DOMSource;
import javax.xml.transform.stream.StreamResult;
import org.apache.wss4j.dom.WSConstants;
import org.apache.wss4j.dom.engine.WSSecurityEngine;
import org.apache.wss4j.dom.engine.WSSecurityEngineResult;
import org.apache.wss4j.dom.handler.RequestData;
import org.junit.jupiter.api.Test;
import org.junit.jupiter.api.Timeout;
import org.w3c.dom.Document;
import org.w3c.dom.Element;
import org.w3c.dom.Node;

final class OfflineExchangeTest {
    private static final String PROFILE = "hredelivery";
    private static final String UBL = "urn:oasis:names:specification:ubl:schema:xsd:Invoice-2";
    private static final String CUSTOMIZATION =
        "urn:cen.eu:en16931:2017#compliant#urn:mfin.gov.hr:cius-2025:1.0#conformant#urn:mfin.gov.hr:ext-2025:1.0";
    private static final String DOCUMENT_TYPE = UBL + "::Invoice##" + CUSTOMIZATION + "::2.1";
    private static final String PROCESS = "urn:fdc:eracun.hr:poacc:en16931:any";
    private static final String EBMS = "http://docs.oasis-open.org/ebxml-msg/ebms/v3.0/ns/core/200704/";
    private static final String SBD = "http://www.unece.org/cefact/namespaces/StandardBusinessDocumentHeader";
    private static final String SENDER = "9934:12345123454";
    private static final String RECIPIENT = "9934:11000000004";
    private static final String INVOICE_NUMBER = "1/AS4TEST/1";

    @Test
    @Timeout(45)
    void receivesSignedInvoiceAndAcknowledgesAnExactReplay() throws Exception {
        var fixture = Objects.requireNonNull(getClass().getResourceAsStream("/synthetic-invoice.xml"));
        byte[] invoice;
        try (fixture) {
            invoice = fixture.readAllBytes();
        }

        var credentials = LocalCertificates.create();
        var evidenceRoot = Files.createDirectories(Path.of("target", "as4-proof"));
        var evidence = Files.createTempDirectory(evidenceRoot, "demo-");
        var messageId = "demo-" + UUID.randomUUID() + "@croledger.invalid";
        var archive = new InvoiceArchive(evidence, messageId, credentials.sender().certificate());
        var receivedRequest = new AtomicReference<WireRequest>();
        var responseBody = new AtomicReference<byte[]>();
        var serverFailure = new AtomicReference<Throwable>();
        var deliveries = new AtomicInteger();
        var server = HttpsServer.create(new InetSocketAddress("127.0.0.1", 0), 0);
        server.setHttpsConfigurator(new HttpsConfigurator(credentials.receiverTls()));
        server.createContext("/as4", exchange -> {
            try (exchange) {
                var request = new WireRequest(exchange.getRequestHeaders().getFirst("Content-Type"),
                    exchange.getRequestBody().readAllBytes());
                receivedRequest.compareAndSet(null, request);
                deliveries.incrementAndGet();
                var headers = new HttpHeaderMap();
                exchange.getRequestHeaders().forEach((name, values) -> values.forEach(value -> headers.addHeader(name, value)));
                var metadata = AS4IncomingMessageMetadata.createForRequest().setSecure(ETriState.TRUE);
                try (var handler = new AS4RequestHandler(metadata)) {
                    var response = new LoopbackResponse();
                    handler.setCryptoFactory(credentials.receiver().as4Crypto(credentials.trust()))
                        .setIncomingAttachmentFactory(IAS4IncomingAttachmentFactory.DEFAULT_INSTANCE)
                        .setIncomingSecurityConfiguration(AS4IncomingSecurityConfiguration.createDefaultInstance())
                        .setIncomingReceiverConfiguration(new AS4IncomingReceiverConfiguration())
                        .setPModeResolver(new AS4DefaultPModeResolver(PROFILE))
                        .setIncomingProfileSelector(new AS4IncomingProfileSelectorConstant(PROFILE))
                        .setProcessorSupplier(() -> new CommonsArrayList<>(archive))
                        .handleRequest(new ByteArrayInputStream(request.body()), headers, response);
                    responseBody.set(response.body);
                    response.writeTo((HttpsExchange) exchange);
                }
            } catch (Exception | AssertionError failure) {
                serverFailure.set(failure);
            }
        });

        WebScopeManager.onGlobalBegin(MockServletContext.create());
        try {
            MetaAS4Manager.setFactory(new AS4ManagerFactoryInMemory());
            server.start();
            var endpoint = URI.create("https://127.0.0.1:" + server.getAddress().getPort() + "/as4");
            var expectedEnvelope = new AtomicReference<byte[]>();
            var idFactory = Phase4HREdeliverySender.IF;
            var httpSettings = new Phase4HREDeliveryHttpClientSettings()
                .setSSLContext(credentials.clientTls())
                .setResponseTimeout(org.apache.hc.core5.util.Timeout.ofSeconds(10));

            var result = Phase4HREdeliverySender.builder()
                .messageID(messageId)
                .cryptoFactory(credentials.sender().as4Crypto(credentials.trust()))
                .httpClientFactory(httpSettings)
                .httpRetrySettings(new HttpRetrySettings().setMaxRetries(0))
                .apCAChecker(TrustedCAChecker.builder().checkMode(ERevocationCheckMode.NONE)
                    .trustedCACertificates(credentials.issuer()).build())
                .apRevocationCheckMode(ERevocationCheckMode.NONE)
                .documentTypeID(idFactory.createDocumentTypeIdentifierWithDefaultScheme(DOCUMENT_TYPE))
                .processID(idFactory.createProcessIdentifierWithDefaultScheme(PROCESS))
                .senderParticipantID(idFactory.createParticipantIdentifierWithDefaultScheme(SENDER))
                .receiverParticipantID(idFactory.createParticipantIdentifierWithDefaultScheme(RECIPIENT))
                .senderPartyID(credentials.sender().name())
                .receiverEndpointDetails(credentials.receiver().certificate(), endpoint.toString())
                .sbdDocumentConsumer(sbd -> expectedEnvelope.set(new SBDMarshaller().getAsBytes(sbd)))
                .payload(invoice)
                .sendMessageAndCheckForReceipt();

            assertReceiverSucceeded(serverFailure.get());
            assertEquals(EAS4UserMessageSendResult.SUCCESS, result);
            assertEquals(1, deliveries.get());
            assertEquals(1, archive.accepted.get());
            assertArrayEquals(expectedEnvelope.get(), Files.readAllBytes(evidence.resolve("received-sbd.xml")));
            var receipt = responseBody.get();
            var receiptDigests = verifyReceipt(receipt, messageId, credentials);
            Files.write(evidence.resolve("receipt.xml"), receipt);

            var original = receivedRequest.get();
            try (var client = HttpClient.newBuilder().sslContext(credentials.clientTls())
                .connectTimeout(Duration.ofSeconds(5)).build()) {
                var replay = client.send(HttpRequest.newBuilder(endpoint).timeout(Duration.ofSeconds(10))
                    .header("Content-Type", original.contentType())
                    .POST(HttpRequest.BodyPublishers.ofByteArray(original.body())).build(),
                    HttpResponse.BodyHandlers.ofByteArray());
                assertReceiverSucceeded(serverFailure.get());
                assertEquals(200, replay.statusCode());
                assertEquals(receiptDigests, verifyReceipt(replay.body(), messageId, credentials));
                Files.write(evidence.resolve("replay-receipt.xml"), replay.body());
            }
            assertEquals(2, deliveries.get());
            assertEquals(1, archive.accepted.get());
            Files.writeString(evidence.resolve("message-id.txt"), messageId);
            System.out.println("DEMO AS4 evidence: " + evidence.toAbsolutePath());
        } finally {
            server.stop(0);
            WebScopeManager.onGlobalEnd();
        }
    }

    private static void assertReceiverSucceeded(Throwable failure) {
        if (failure != null) {
            throw new AssertionError("The loopback AS4 receiver failed", failure);
        }
    }

    private static List<String> verifyReceipt(byte[] bytes, String messageId, LocalCertificates credentials) throws Exception {
        var doc = parse(bytes);
        var receipts = doc.getElementsByTagNameNS(EBMS, "Receipt");
        assertEquals(1, receipts.getLength());
        assertEquals(messageId, doc.getElementsByTagNameNS(EBMS, "RefToMessageId").item(0).getTextContent());

        var request = new RequestData();
        request.setSigVerCrypto(credentials.sender().as4Crypto(credentials.trust()).getCrypto(ECryptoMode.DECRYPT_VERIFY));
        var verifier = new WSSecurityEngine();
        var config = WSSConfigManager.createStaticWSSConfig();
        request.setWssConfig(config);
        verifier.setWssConfig(config);
        var signatures = verifier.processSecurityHeader(doc, request).getActionResults().get(WSConstants.SIGN);
        assertEquals(1, signatures.size());
        assertEquals(credentials.receiver().certificate(), signatures.getFirst().get(WSSecurityEngineResult.TAG_X509_CERTIFICATE));

        var digestValues = ((Element) receipts.item(0)).getElementsByTagNameNS(XMLSignature.XMLNS, "DigestValue");
        assertTrue(digestValues.getLength() > 0);
        var digests = new ArrayList<String>();
        for (int i = 0; i < digestValues.getLength(); i++) {
            digests.add(digestValues.item(i).getTextContent());
        }
        return digests;
    }

    private static Document parse(byte[] bytes) throws Exception {
        var factory = DocumentBuilderFactory.newNSInstance();
        factory.setFeature("http://apache.org/xml/features/disallow-doctype-decl", true);
        factory.setAttribute(XMLConstants.ACCESS_EXTERNAL_DTD, "");
        return factory.newDocumentBuilder().parse(new ByteArrayInputStream(bytes));
    }

    private static final class InvoiceArchive implements IAS4IncomingMessageProcessorSPI {
        private final Path evidence;
        private final String expectedMessageId;
        private final X509Certificate expectedSigner;
        private final AtomicInteger accepted = new AtomicInteger();

        InvoiceArchive(Path evidence, String expectedMessageId, X509Certificate expectedSigner) {
            this.evidence = evidence;
            this.expectedMessageId = expectedMessageId;
            this.expectedSigner = expectedSigner;
        }

        @Override
        public AS4MessageProcessorResult processAS4UserMessage(IAS4IncomingMessageMetadata metadata, HttpHeaderMap headers,
            Ebms3UserMessage message, IPMode mode, Node payload, ICommonsList<WSS4JAttachment> attachments,
            IAS4IncomingMessageState state, AS4ErrorList errors) {
            assertEquals(expectedSigner, state.getSigningCertificate());
            assertEquals(expectedMessageId, message.getMessageInfo().getMessageId());
            assertEquals(PROCESS, message.getCollaborationInfo().getService().getValue());
            assertEquals("cenbii-procid-ubl", message.getCollaborationInfo().getService().getType());
            assertEquals("busdox-docid-qns::" + DOCUMENT_TYPE, message.getCollaborationInfo().getAction());
            assertNull(payload);
            assertEquals(1, attachments.size());
            try (var input = attachments.getFirst().getSourceStream()) {
                var sbDocument = input.readAllBytes();
                var doc = parse(sbDocument);
                assertEquals(SBD, doc.getDocumentElement().getNamespaceURI());
                var embedded = doc.getElementsByTagNameNS(UBL, "Invoice");
                assertEquals(1, embedded.getLength());
                var invoice = (Element) embedded.item(0);
                assertEquals(INVOICE_NUMBER, invoice.getElementsByTagNameNS(
                    "urn:oasis:names:specification:ubl:schema:xsd:CommonBasicComponents-2", "ID").item(0).getTextContent());
                var output = new ByteArrayOutputStream();
                var factory = TransformerFactory.newDefaultInstance();
                factory.setAttribute(XMLConstants.ACCESS_EXTERNAL_DTD, "");
                factory.setAttribute(XMLConstants.ACCESS_EXTERNAL_STYLESHEET, "");
                factory.newTransformer().transform(new DOMSource(invoice), new StreamResult(output));
                Files.write(evidence.resolve("received-sbd.xml"), sbDocument, StandardOpenOption.CREATE_NEW);
                Files.write(evidence.resolve("received-invoice.xml"), output.toByteArray(), StandardOpenOption.CREATE_NEW);
                accepted.incrementAndGet();
                return AS4MessageProcessorResult.createSuccess();
            } catch (Exception failure) {
                throw new IllegalStateException("Could not archive the verified synthetic invoice", failure);
            }
        }

        @Override
        public AS4SignalMessageProcessorResult processAS4SignalMessage(IAS4IncomingMessageMetadata metadata, HttpHeaderMap headers,
            Ebms3SignalMessage signal, IPMode mode, IAS4IncomingMessageState state, AS4ErrorList errors) {
            return AS4SignalMessageProcessorResult.createFailure();
        }

        @Override
        public void processAS4ResponseMessage(IAS4IncomingMessageMetadata metadata, IAS4IncomingMessageState state,
            String responseMessageId, byte[] body, boolean hasPayload, AS4ErrorList errors) {
        }
    }

    private record WireRequest(String contentType, byte[] body) {
    }

    private static final class LoopbackResponse implements IAS4ResponseAbstraction {
        private int status = 200;
        private byte[] body = new byte[0];
        private final HttpHeaderMap headers = new HttpHeaderMap();

        @Override
        public void setContent(byte[] bytes, Charset charset) {
            body = bytes;
        }

        @Override
        public void setContent(HttpHeaderMap mimeHeaders, IHasInputStream content) {
            headers.addAllHeaders(mimeHeaders);
            try (var stream = content.getInputStream()) {
                body = stream.readAllBytes();
            } catch (IOException failure) {
                throw new UncheckedIOException(failure);
            }
        }

        @Override
        public void setMimeType(IMimeType type) {
            headers.removeHeaders("Content-Type");
            headers.addHeader("Content-Type", type.getAsString());
        }

        @Override
        public void setStatus(int statusCode) {
            status = statusCode;
        }

        void writeTo(HttpsExchange exchange) throws IOException {
            headers.getAllHeaders().forEach((name, values) -> values.forEach(value -> exchange.getResponseHeaders().add(name, value)));
            exchange.sendResponseHeaders(status, body.length);
            exchange.getResponseBody().write(body);
        }
    }
}
