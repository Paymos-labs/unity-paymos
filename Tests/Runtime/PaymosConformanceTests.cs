using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace Paymos.Unity.Tests
{
    [TestFixture]
    public sealed class PaymosConformanceTests
    {
        private sealed class TonVector
        {
            public string Name;
            public string EventId;
            public string EventType;
            public int Version;
            public string Header;
            public string RawBody;
            public Tuple<string[], object>[] Expectations;
        }

        private sealed class MockTransport : IPaymosTransport
        {
            private readonly Queue<Func<PaymosHttpRequest, PaymosHttpResponse>> _handlers =
                new Queue<Func<PaymosHttpRequest, PaymosHttpResponse>>();

            public List<PaymosHttpRequest> Requests { get; } = new List<PaymosHttpRequest>();

            public void EnqueueResponse(int statusCode, string body, IDictionary<string, string> headers = null)
            {
                var copy = headers == null
                    ? null
                    : new Dictionary<string, string>(headers, StringComparer.OrdinalIgnoreCase);
                _handlers.Enqueue(_ => new PaymosHttpResponse(statusCode, body, copy));
            }

            public void EnqueueHandler(Func<PaymosHttpRequest, PaymosHttpResponse> handler)
            {
                _handlers.Enqueue(handler);
            }

            public Task<PaymosHttpResponse> SendAsync(PaymosHttpRequest request, CancellationToken cancellationToken)
            {
                Requests.Add(request);
                if (_handlers.Count == 0)
                {
                    throw new InvalidOperationException("No stubbed response for " + request.Method + " " + request.Url);
                }
                return Task.FromResult(_handlers.Dequeue()(request));
            }

            public void Dispose()
            {
            }
        }

        private sealed class ThrowingIOHandler : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                throw new IOException("Simulated underlying socket reset.");
            }
        }

        private static PaymosClient CreateMockClient(
            MockTransport transport,
            int maxRetries = PaymosConstants.DefaultMaxRetries,
            string apiKey = "pk_test_key",
            string apiSecret = "sk_test_secret",
            TimeSpan? baseRetryDelay = null,
            Func<TimeSpan, CancellationToken, Task> delayProvider = null)
        {
            return new PaymosClient(new PaymosClientOptions
            {
                ApiKey = apiKey,
                ApiSecret = apiSecret,
                BaseUrl = PaymosConstants.ApiBaseUrl,
                MaxRetries = maxRetries,
                BaseRetryDelay = baseRetryDelay ?? TimeSpan.Zero,
                Transport = transport,
                UtcNowProvider = () => DateTimeOffset.FromUnixTimeSeconds(1700000000L),
                DelayProvider = delayProvider ?? ((_, __) => Task.CompletedTask)
            });
        }

        // =========================================================================
        // 1. Canonical Contract Vectors 1-3: Request Signing (contract.json)
        // =========================================================================

        [Test]
        public void ConformanceVector01_PostSigning_MatchesContract()
        {
            const string body = "{\"amount\":\"10.00\"}";
            var bodyHash = PaymosSigner.ComputeBodyHash(body);
            Assert.That(bodyHash, Is.EqualTo("e9eb495accbce2a0e95bbe079b9f9e42ccae20371c1516e3ed3036d2a787cf53"));

            var canonical = PaymosSigner.BuildCanonicalString(
                "1700000000", "POST", "/v1/invoices", "", body);
            var sig = PaymosSigner.ComputeSignature("sk_test_secret", canonical);
            Assert.That(sig, Is.EqualTo("AS+pbf8GlSGee9Oh5XhpasBpXB488AGEoqjDMx+dwak="));

            var auth = PaymosSigner.BuildAuthorizationHeader(
                "pk_test_key", "sk_test_secret", "1700000000", "POST", "/v1/invoices", "", body);
            Assert.That(auth, Is.EqualTo("HMAC-SHA256 pk_test_key:AS+pbf8GlSGee9Oh5XhpasBpXB488AGEoqjDMx+dwak="));
        }

        [Test]
        public void ConformanceVector02_PostEmptyBodySigning_UsesEmptyBodyHashNeverSha256Empty()
        {
            Assert.That(PaymosSigner.ComputeBodyHash(string.Empty), Is.EqualTo(string.Empty));
            Assert.That(PaymosSigner.ComputeBodyHash((byte[])null), Is.EqualTo(string.Empty));
            Assert.That(PaymosSigner.ComputeBodyHash(new byte[0]), Is.EqualTo(string.Empty));

            var canonical = PaymosSigner.BuildCanonicalString(
                "1700000000",
                "POST",
                "/v1/invoices/inv_74BPZFhr9qy9Uz2fbRkdJX/cancel",
                "",
                "");
            Assert.That(canonical, Is.EqualTo("1700000000\nPOST\n/v1/invoices/inv_74BPZFhr9qy9Uz2fbRkdJX/cancel\n\n"));

            var sig = PaymosSigner.ComputeSignature("sk_test_secret", canonical);
            Assert.That(sig, Is.EqualTo("3vOr/bIyVDPQWapX33E1H5tdzAseP+orHIX0q/HNuR8="));

            var auth = PaymosSigner.BuildAuthorizationHeader(
                "pk_test_key",
                "sk_test_secret",
                "1700000000",
                "POST",
                "/v1/invoices/inv_74BPZFhr9qy9Uz2fbRkdJX/cancel",
                "",
                "");
            Assert.That(auth, Is.EqualTo("HMAC-SHA256 pk_test_key:3vOr/bIyVDPQWapX33E1H5tdzAseP+orHIX0q/HNuR8="));
        }

        [Test]
        public void ConformanceVector03_GetQuerySigning_MatchesContractAndSorting()
        {
            var query = PaymosSigner.BuildQuery(new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["status"] = new[] { "paid_over", "paid" },
                ["project_id"] = "prj/a",
                ["limit"] = 50
            });
            Assert.That(query, Is.EqualTo("?limit=50&project_id=prj%2Fa&status=paid&status=paid_over"));

            var optionsQuery = new PaymosInvoiceListOptions
            {
                Limit = 50,
                ProjectId = "prj/a",
                Status = new[] { PaymosConstants.InvoiceStatus.PaidOver, PaymosConstants.InvoiceStatus.Paid }
            }.ToQueryString();
            Assert.That(optionsQuery, Is.EqualTo(query));

            var canonical = PaymosSigner.BuildCanonicalString(
                "1700000000", "GET", "/v1/invoices", query, "");
            var sig = PaymosSigner.ComputeSignature("sk_test_secret", canonical);
            Assert.That(sig, Is.EqualTo("O8M5GGSzzJAgj5w1jDViIWS4njJvohvnZi7+twuG+e0="));

            var headers = PaymosSigner.BuildSignedHeaders(
                "pk_test_key", "sk_test_secret", "1700000000", "GET", "/v1/invoices", query, "");
            Assert.That(headers[PaymosConstants.RequestTimestampHeader], Is.EqualTo("1700000000"));
            Assert.That(
                headers[PaymosConstants.AuthorizationHeader],
                Is.EqualTo("HMAC-SHA256 pk_test_key:O8M5GGSzzJAgj5w1jDViIWS4njJvohvnZi7+twuG+e0="));
        }

        [Test]
        public void Signer_EncodePathSegment_RejectsDotSegmentsAndControlChars()
        {
            Assert.That(PaymosSigner.EncodePathSegment("inv/1 2"), Is.EqualTo("inv%2F1%202"));
            Assert.Throws<ArgumentException>(() => PaymosSigner.EncodePathSegment("."));
            Assert.Throws<ArgumentException>(() => PaymosSigner.EncodePathSegment(".."));
            Assert.Throws<ArgumentException>(() => PaymosSigner.EncodePathSegment("inv\n1"));
            Assert.Throws<ArgumentException>(() => PaymosSigner.EncodePathSegment("inv\u00001"));
            Assert.Throws<ArgumentException>(() => PaymosSigner.EncodePathSegment("inv\u007f1"));
        }

        // =========================================================================
        // 2. Canonical Contract Vector 4: Primary Webhook Vector
        // =========================================================================

        [Test]
        public void ConformanceVector04_PrimaryWebhook_MatchesContractAndRejectsDuplicateTimestamp()
        {
            const string secret = "whsec_test_secret";
            const string rawBody =
                "{\"event_id\":\"evt_123\",\"event_type\":\"invoice.paid\",\"version\":1,\"occurred_at\":1700000000,\"data\":{\"invoice_id\":\"inv_123\"}}";
            const string header =
                "t=1700000000,v1=ffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffffff,v1=8f62822925c2d12af1b822edcc1e9392ce064c20d003cbbc11f131485348005b";
            var now = DateTimeOffset.FromUnixTimeSeconds(1700000000L);

            var verifier = new PaymosWebhookVerifier(secret, maxAgeSeconds: 300, maxFutureSkewSeconds: 60);
            Assert.That(verifier.Verify(header, rawBody, now), Is.True);

            var evt = verifier.VerifyAndParse(header, rawBody, now);
            Assert.That(evt.EventId, Is.EqualTo("evt_123"));
            Assert.That(evt.EventType, Is.EqualTo("invoice.paid"));
            Assert.That(evt.Version, Is.EqualTo(1));
            Assert.That(evt.OccurredAt, Is.EqualTo(1700000000L));
            Assert.That(evt.Data.GetOptionalString("invoice_id"), Is.EqualTo("inv_123"));

            // Duplicate t= must fail closed.
            Assert.That(verifier.Verify(header + ",t=1700000000", rawBody, now), Is.False);
        }

        // =========================================================================
        // 3. Canonical Contract Vectors 5-20: All 16 TON Webhook Vectors
        // =========================================================================

        private static IEnumerable<TestCaseData> GetAll16TonWebhookVectors()
        {
            const string rawAddr = "0:ca6e321c7cce9ecedf0a8ca2492ec8592494aa5fb5ce0387dff96ef6af982a3e";
            const string rawContract = "0:b113a994b5024a16719f69139328eb759596c38a25f59028b146fecdc3621dfe";
            const string friendlyAddr = "UQDKbjIcfM6ezt8KjKJJLshZJJSqX7XOA4ff-W72r5gqPuwA";
            const string friendlyContract = "EQCxE6mUtQJKFnGfaROTKOt1lZbDiiX1kCixRv7Nw2Id_sDs";

            var vectors = new[]
            {
                // Vector 5: invoice_raw
                new TonVector
                {
                    Name = "invoice_raw",
                    EventId = "evt_invoice_raw",
                    EventType = "invoice.paid",
                    Version = 1,
                    Header = "t=1700000000,v1=a4fa25190387f446a419bb30ab7e77845a420ca711044b55c4e2cc9cb0face4c",
                    RawBody = "{\"event_id\":\"evt_invoice_raw\",\"event_type\":\"invoice.paid\",\"version\":1,\"occurred_at\":1700000000,\"data\":{\"invoice_id\":\"inv_1\",\"status\":\"paid\",\"is_test\":false,\"payment\":{\"network\":\"TON\",\"currency\":\"USDT\",\"address\":\"" + rawAddr + "\",\"contract_address\":\"" + rawContract + "\",\"expected\":\"10.50\"}}}",
                    Expectations = new[]
                    {
                        Tuple.Create(new[] { "payment", "address" }, (object)rawAddr),
                        Tuple.Create(new[] { "payment", "contract_address" }, (object)rawContract),
                        Tuple.Create(new[] { "payment", "expected" }, (object)"10.50"),
                        Tuple.Create(new[] { "payment", "network" }, (object)"TON"),
                        Tuple.Create(new[] { "is_test" }, (object)false)
                    }
                },
                // Vector 6: withdrawal_raw
                new TonVector
                {
                    Name = "withdrawal_raw",
                    EventId = "evt_withdrawal_raw",
                    EventType = "withdrawal.completed",
                    Version = 1,
                    Header = "t=1700000000,v1=d2ddcc287aa77e0270f4a75af04e9f4008306ad8bb6f57803e6dc706875eac26",
                    RawBody = "{\"event_id\":\"evt_withdrawal_raw\",\"event_type\":\"withdrawal.completed\",\"version\":1,\"occurred_at\":1700000000,\"data\":{\"withdrawal_id\":\"wdr_1\",\"status\":\"completed\",\"is_test\":false,\"network\":\"TON\",\"currency\":\"USDT\",\"amount\":\"10.50\",\"destination_address\":\"" + rawAddr + "\"}}",
                    Expectations = new[]
                    {
                        Tuple.Create(new[] { "destination_address" }, (object)rawAddr),
                        Tuple.Create(new[] { "amount" }, (object)"10.50"),
                        Tuple.Create(new[] { "network" }, (object)"TON"),
                        Tuple.Create(new[] { "is_test" }, (object)false)
                    }
                },
                // Vector 7: refund_raw
                new TonVector
                {
                    Name = "refund_raw",
                    EventId = "evt_refund_raw",
                    EventType = "withdrawal.completed",
                    Version = 1,
                    Header = "t=1700000000,v1=624a1fe24a1af4dbc4937b739dd56e858f38f9077b1424ada3ddcef8e77bf649",
                    RawBody = "{\"event_id\":\"evt_refund_raw\",\"event_type\":\"withdrawal.completed\",\"version\":1,\"occurred_at\":1700000000,\"data\":{\"withdrawal_id\":\"wdr_2\",\"invoice_id\":\"inv_1\",\"mode\":\"overpayment\",\"external_order_id\":\"refund-order-1\",\"status\":\"completed\",\"is_final\":true,\"is_test\":false,\"amount\":\"10.50\",\"currency\":\"USDT\",\"network\":\"TON\",\"destination_address\":\"" + rawAddr + "\",\"first_sender\":\"" + rawAddr + "\",\"created_at\":1700000000,\"completed_at\":1700000000}}",
                    Expectations = new[]
                    {
                        Tuple.Create(new[] { "destination_address" }, (object)rawAddr),
                        Tuple.Create(new[] { "first_sender" }, (object)rawAddr),
                        Tuple.Create(new[] { "amount" }, (object)"10.50"),
                        Tuple.Create(new[] { "network" }, (object)"TON"),
                        Tuple.Create(new[] { "is_test" }, (object)false),
                        Tuple.Create(new[] { "invoice_id" }, (object)"inv_1"),
                        Tuple.Create(new[] { "mode" }, (object)"overpayment"),
                        Tuple.Create(new[] { "external_order_id" }, (object)"refund-order-1"),
                        Tuple.Create(new[] { "is_final" }, (object)true),
                        Tuple.Create(new[] { "created_at" }, (object)1700000000L),
                        Tuple.Create(new[] { "completed_at" }, (object)1700000000L)
                    }
                },
                // Vector 8: channel_deposit_raw
                new TonVector
                {
                    Name = "channel_deposit_raw",
                    EventId = "evt_channel_deposit_raw",
                    EventType = "payment_channel.deposit.confirmed",
                    Version = 1,
                    Header = "t=1700000000,v1=65304a7b178cf3585bd4dbf8896e7819539aa23a66b566f12142cc0f601e304b",
                    RawBody = "{\"event_id\":\"evt_channel_deposit_raw\",\"event_type\":\"payment_channel.deposit.confirmed\",\"version\":1,\"occurred_at\":1700000000,\"data\":{\"id\":\"pcd_1\",\"status\":\"confirmed\",\"is_test\":false,\"network\":\"TON\",\"currency\":\"USDT\",\"gross\":\"10.50\",\"contract_address\":\"" + rawContract + "\",\"source_address\":\"" + rawAddr + "\",\"destination_address\":\"" + rawAddr + "\"}}",
                    Expectations = new[]
                    {
                        Tuple.Create(new[] { "contract_address" }, (object)rawContract),
                        Tuple.Create(new[] { "source_address" }, (object)rawAddr),
                        Tuple.Create(new[] { "destination_address" }, (object)rawAddr),
                        Tuple.Create(new[] { "gross" }, (object)"10.50"),
                        Tuple.Create(new[] { "network" }, (object)"TON"),
                        Tuple.Create(new[] { "is_test" }, (object)false)
                    }
                },
                // Vector 9: invoice_friendly
                new TonVector
                {
                    Name = "invoice_friendly",
                    EventId = "evt_invoice_friendly",
                    EventType = "invoice.paid",
                    Version = 1,
                    Header = "t=1700000000,v1=443f23a357da0190dbe80a62a3543cbe31d901d94a56fbb02164b9670755b4e3",
                    RawBody = "{\"event_id\":\"evt_invoice_friendly\",\"event_type\":\"invoice.paid\",\"version\":1,\"occurred_at\":1700000000,\"data\":{\"invoice_id\":\"inv_1\",\"status\":\"paid\",\"is_test\":false,\"payment\":{\"network\":\"TON\",\"currency\":\"USDT\",\"address\":\"" + friendlyAddr + "\",\"contract_address\":\"" + friendlyContract + "\",\"expected\":\"10.50\"}}}",
                    Expectations = new[]
                    {
                        Tuple.Create(new[] { "payment", "address" }, (object)friendlyAddr),
                        Tuple.Create(new[] { "payment", "contract_address" }, (object)friendlyContract),
                        Tuple.Create(new[] { "payment", "expected" }, (object)"10.50"),
                        Tuple.Create(new[] { "payment", "network" }, (object)"TON"),
                        Tuple.Create(new[] { "is_test" }, (object)false)
                    }
                },
                // Vector 10: withdrawal_friendly
                new TonVector
                {
                    Name = "withdrawal_friendly",
                    EventId = "evt_withdrawal_friendly",
                    EventType = "withdrawal.completed",
                    Version = 1,
                    Header = "t=1700000000,v1=db8ec30417aa24b9f9a1fef4029d6ee9783b9c4d51fa910552f3f69f3e85f76e",
                    RawBody = "{\"event_id\":\"evt_withdrawal_friendly\",\"event_type\":\"withdrawal.completed\",\"version\":1,\"occurred_at\":1700000000,\"data\":{\"withdrawal_id\":\"wdr_1\",\"status\":\"completed\",\"is_test\":false,\"network\":\"TON\",\"currency\":\"USDT\",\"amount\":\"10.50\",\"destination_address\":\"" + friendlyAddr + "\"}}",
                    Expectations = new[]
                    {
                        Tuple.Create(new[] { "destination_address" }, (object)friendlyAddr),
                        Tuple.Create(new[] { "amount" }, (object)"10.50"),
                        Tuple.Create(new[] { "network" }, (object)"TON"),
                        Tuple.Create(new[] { "is_test" }, (object)false)
                    }
                },
                // Vector 11: refund_friendly
                new TonVector
                {
                    Name = "refund_friendly",
                    EventId = "evt_refund_friendly",
                    EventType = "withdrawal.completed",
                    Version = 1,
                    Header = "t=1700000000,v1=12091805f2b1ef4272463081317ebe8397d0f435f7cc614b28f621dd76af3a1b",
                    RawBody = "{\"event_id\":\"evt_refund_friendly\",\"event_type\":\"withdrawal.completed\",\"version\":1,\"occurred_at\":1700000000,\"data\":{\"withdrawal_id\":\"wdr_2\",\"invoice_id\":\"inv_1\",\"mode\":\"overpayment\",\"external_order_id\":\"refund-order-1\",\"status\":\"completed\",\"is_final\":true,\"is_test\":false,\"amount\":\"10.50\",\"currency\":\"USDT\",\"network\":\"TON\",\"destination_address\":\"" + friendlyAddr + "\",\"first_sender\":\"" + friendlyAddr + "\",\"created_at\":1700000000,\"completed_at\":1700000000,\"type\":\"refund\",\"project_id\":\"prj_1\"}}",
                    Expectations = new[]
                    {
                        Tuple.Create(new[] { "destination_address" }, (object)friendlyAddr),
                        Tuple.Create(new[] { "first_sender" }, (object)friendlyAddr),
                        Tuple.Create(new[] { "amount" }, (object)"10.50"),
                        Tuple.Create(new[] { "network" }, (object)"TON"),
                        Tuple.Create(new[] { "is_test" }, (object)false),
                        Tuple.Create(new[] { "invoice_id" }, (object)"inv_1"),
                        Tuple.Create(new[] { "mode" }, (object)"overpayment"),
                        Tuple.Create(new[] { "external_order_id" }, (object)"refund-order-1"),
                        Tuple.Create(new[] { "is_final" }, (object)true),
                        Tuple.Create(new[] { "created_at" }, (object)1700000000L),
                        Tuple.Create(new[] { "completed_at" }, (object)1700000000L),
                        Tuple.Create(new[] { "type" }, (object)"refund"),
                        Tuple.Create(new[] { "project_id" }, (object)"prj_1")
                    }
                },
                // Vector 12: channel_deposit_friendly
                new TonVector
                {
                    Name = "channel_deposit_friendly",
                    EventId = "evt_channel_deposit_friendly",
                    EventType = "payment_channel.deposit.confirmed",
                    Version = 1,
                    Header = "t=1700000000,v1=71d49447016c1f340b666a1b9098d8389347898e1bbf0eb43dda2b72ae0908c3",
                    RawBody = "{\"event_id\":\"evt_channel_deposit_friendly\",\"event_type\":\"payment_channel.deposit.confirmed\",\"version\":1,\"occurred_at\":1700000000,\"data\":{\"id\":\"pcd_1\",\"status\":\"confirmed\",\"is_test\":false,\"network\":\"TON\",\"currency\":\"USDT\",\"gross\":\"10.50\",\"contract_address\":\"" + friendlyContract + "\",\"source_address\":\"" + friendlyAddr + "\",\"destination_address\":\"" + friendlyAddr + "\"}}",
                    Expectations = new[]
                    {
                        Tuple.Create(new[] { "contract_address" }, (object)friendlyContract),
                        Tuple.Create(new[] { "source_address" }, (object)friendlyAddr),
                        Tuple.Create(new[] { "destination_address" }, (object)friendlyAddr),
                        Tuple.Create(new[] { "gross" }, (object)"10.50"),
                        Tuple.Create(new[] { "network" }, (object)"TON"),
                        Tuple.Create(new[] { "is_test" }, (object)false)
                    }
                },
                // Vector 13: invoice_v1
                new TonVector
                {
                    Name = "invoice_v1",
                    EventId = "evt_invoice_v1",
                    EventType = "invoice.paid",
                    Version = 1,
                    Header = "t=1700000000,v1=5c3feef93b8332f1d0bb4b66f5bfca34e9d45d6a798ecf195877c3eeefe71196",
                    RawBody = "{\"event_id\":\"evt_invoice_v1\",\"event_type\":\"invoice.paid\",\"version\":1,\"occurred_at\":1700000000,\"data\":{\"invoice_id\":\"inv_1\",\"status\":\"paid\",\"is_test\":false,\"payment\":{\"network\":\"TON\",\"currency\":\"USDT\",\"address\":\"" + rawAddr + "\",\"contract_address\":\"" + rawContract + "\",\"expected\":\"10.50\"}}}",
                    Expectations = new[]
                    {
                        Tuple.Create(new[] { "payment", "address" }, (object)rawAddr),
                        Tuple.Create(new[] { "payment", "contract_address" }, (object)rawContract),
                        Tuple.Create(new[] { "payment", "expected" }, (object)"10.50"),
                        Tuple.Create(new[] { "payment", "network" }, (object)"TON"),
                        Tuple.Create(new[] { "is_test" }, (object)false)
                    }
                },
                // Vector 14: withdrawal_v1
                new TonVector
                {
                    Name = "withdrawal_v1",
                    EventId = "evt_withdrawal_v1",
                    EventType = "withdrawal.completed",
                    Version = 1,
                    Header = "t=1700000000,v1=fdbbc099095180b35f8939c8021bf73158cb3d2c99cf478b89ce7fd860447c63",
                    RawBody = "{\"event_id\":\"evt_withdrawal_v1\",\"event_type\":\"withdrawal.completed\",\"version\":1,\"occurred_at\":1700000000,\"data\":{\"withdrawal_id\":\"wdr_1\",\"status\":\"completed\",\"is_test\":false,\"network\":\"TON\",\"currency\":\"USDT\",\"amount\":\"10.50\",\"destination_address\":\"" + rawAddr + "\"}}",
                    Expectations = new[]
                    {
                        Tuple.Create(new[] { "destination_address" }, (object)rawAddr),
                        Tuple.Create(new[] { "amount" }, (object)"10.50"),
                        Tuple.Create(new[] { "network" }, (object)"TON"),
                        Tuple.Create(new[] { "is_test" }, (object)false)
                    }
                },
                // Vector 15: refund_v1
                new TonVector
                {
                    Name = "refund_v1",
                    EventId = "evt_refund_v1",
                    EventType = "withdrawal.completed",
                    Version = 1,
                    Header = "t=1700000000,v1=64ea37ea6428a281e13bc1edb5965f9b826f7fdbce04e859548cbf0f5989dbba",
                    RawBody = "{\"event_id\":\"evt_refund_v1\",\"event_type\":\"withdrawal.completed\",\"version\":1,\"occurred_at\":1700000000,\"data\":{\"withdrawal_id\":\"wdr_2\",\"invoice_id\":\"inv_1\",\"type\":\"refund\",\"status\":\"completed\",\"is_test\":false,\"network\":\"TON\",\"currency\":\"USDT\",\"amount\":\"10.50\",\"destination_address\":\"" + rawAddr + "\",\"first_sender\":\"" + rawAddr + "\"}}",
                    Expectations = new[]
                    {
                        Tuple.Create(new[] { "destination_address" }, (object)rawAddr),
                        Tuple.Create(new[] { "first_sender" }, (object)rawAddr),
                        Tuple.Create(new[] { "amount" }, (object)"10.50"),
                        Tuple.Create(new[] { "network" }, (object)"TON"),
                        Tuple.Create(new[] { "is_test" }, (object)false),
                        Tuple.Create(new[] { "type" }, (object)"refund"),
                        Tuple.Create(new[] { "invoice_id" }, (object)"inv_1")
                    }
                },
                // Vector 16: channel_deposit_v1
                new TonVector
                {
                    Name = "channel_deposit_v1",
                    EventId = "evt_channel_deposit_v1",
                    EventType = "payment_channel.deposit.confirmed",
                    Version = 1,
                    Header = "t=1700000000,v1=26171784044cbce51177d844f98bd4dff1ccb33f7ea9be273ee5a266eb396557",
                    RawBody = "{\"event_id\":\"evt_channel_deposit_v1\",\"event_type\":\"payment_channel.deposit.confirmed\",\"version\":1,\"occurred_at\":1700000000,\"data\":{\"id\":\"pcd_1\",\"status\":\"confirmed\",\"is_test\":false,\"network\":\"TON\",\"currency\":\"USDT\",\"gross\":\"10.50\",\"contract_address\":\"" + rawContract + "\",\"source_address\":\"" + rawAddr + "\",\"destination_address\":\"" + rawAddr + "\"}}",
                    Expectations = new[]
                    {
                        Tuple.Create(new[] { "contract_address" }, (object)rawContract),
                        Tuple.Create(new[] { "source_address" }, (object)rawAddr),
                        Tuple.Create(new[] { "destination_address" }, (object)rawAddr),
                        Tuple.Create(new[] { "gross" }, (object)"10.50"),
                        Tuple.Create(new[] { "network" }, (object)"TON"),
                        Tuple.Create(new[] { "is_test" }, (object)false)
                    }
                },
                // Vector 17: invoice_v2
                new TonVector
                {
                    Name = "invoice_v2",
                    EventId = "evt_invoice_v2",
                    EventType = "invoice.paid",
                    Version = 2,
                    Header = "t=1700000000,v1=b8aab224da702b154a069dd39a1c0ffa2bc3b5670436f577fe46e7a7d57e7bea",
                    RawBody = "{\"event_id\":\"evt_invoice_v2\",\"event_type\":\"invoice.paid\",\"version\":2,\"occurred_at\":1700000000,\"data\":{\"invoice_id\":\"inv_1\",\"status\":\"paid\",\"is_test\":false,\"payment\":{\"network\":\"TON\",\"currency\":\"USDT\",\"address\":\"" + friendlyAddr + "\",\"contract_address\":\"" + friendlyContract + "\",\"expected\":\"10.50\"}}}",
                    Expectations = new[]
                    {
                        Tuple.Create(new[] { "payment", "address" }, (object)friendlyAddr),
                        Tuple.Create(new[] { "payment", "contract_address" }, (object)friendlyContract),
                        Tuple.Create(new[] { "payment", "expected" }, (object)"10.50"),
                        Tuple.Create(new[] { "payment", "network" }, (object)"TON"),
                        Tuple.Create(new[] { "is_test" }, (object)false)
                    }
                },
                // Vector 18: withdrawal_v2
                new TonVector
                {
                    Name = "withdrawal_v2",
                    EventId = "evt_withdrawal_v2",
                    EventType = "withdrawal.completed",
                    Version = 2,
                    Header = "t=1700000000,v1=188597aa50246e9c4906d31728643cc9c539c1e4bdec083cd0a312a305882fc5",
                    RawBody = "{\"event_id\":\"evt_withdrawal_v2\",\"event_type\":\"withdrawal.completed\",\"version\":2,\"occurred_at\":1700000000,\"data\":{\"withdrawal_id\":\"wdr_1\",\"status\":\"completed\",\"is_test\":false,\"network\":\"TON\",\"currency\":\"USDT\",\"amount\":\"10.50\",\"destination_address\":\"" + friendlyAddr + "\"}}",
                    Expectations = new[]
                    {
                        Tuple.Create(new[] { "destination_address" }, (object)friendlyAddr),
                        Tuple.Create(new[] { "amount" }, (object)"10.50"),
                        Tuple.Create(new[] { "network" }, (object)"TON"),
                        Tuple.Create(new[] { "is_test" }, (object)false)
                    }
                },
                // Vector 19: refund_v2
                new TonVector
                {
                    Name = "refund_v2",
                    EventId = "evt_refund_v2",
                    EventType = "withdrawal.completed",
                    Version = 2,
                    Header = "t=1700000000,v1=7a9ebb281ce92c8e2e3860f5111ba39400ca62b7ca1433d83d541381c1508276",
                    RawBody = "{\"event_id\":\"evt_refund_v2\",\"event_type\":\"withdrawal.completed\",\"version\":2,\"occurred_at\":1700000000,\"data\":{\"withdrawal_id\":\"wdr_2\",\"invoice_id\":\"inv_1\",\"type\":\"refund\",\"status\":\"completed\",\"is_test\":false,\"network\":\"TON\",\"currency\":\"USDT\",\"amount\":\"10.50\",\"destination_address\":\"" + friendlyAddr + "\",\"first_sender\":\"" + friendlyAddr + "\"}}",
                    Expectations = new[]
                    {
                        Tuple.Create(new[] { "destination_address" }, (object)friendlyAddr),
                        Tuple.Create(new[] { "first_sender" }, (object)friendlyAddr),
                        Tuple.Create(new[] { "amount" }, (object)"10.50"),
                        Tuple.Create(new[] { "network" }, (object)"TON"),
                        Tuple.Create(new[] { "is_test" }, (object)false),
                        Tuple.Create(new[] { "type" }, (object)"refund"),
                        Tuple.Create(new[] { "invoice_id" }, (object)"inv_1")
                    }
                },
                // Vector 20: channel_deposit_v2
                new TonVector
                {
                    Name = "channel_deposit_v2",
                    EventId = "evt_channel_deposit_v2",
                    EventType = "payment_channel.deposit.confirmed",
                    Version = 2,
                    Header = "t=1700000000,v1=97136e2e98719857858cae4a2db9cdc3a4592b8fd45d0b064f81192ecc1d732f",
                    RawBody = "{\"event_id\":\"evt_channel_deposit_v2\",\"event_type\":\"payment_channel.deposit.confirmed\",\"version\":2,\"occurred_at\":1700000000,\"data\":{\"id\":\"pcd_1\",\"status\":\"confirmed\",\"is_test\":false,\"network\":\"TON\",\"currency\":\"USDT\",\"gross\":\"10.50\",\"contract_address\":\"" + friendlyContract + "\",\"source_address\":\"" + friendlyAddr + "\",\"destination_address\":\"" + friendlyAddr + "\"}}",
                    Expectations = new[]
                    {
                        Tuple.Create(new[] { "contract_address" }, (object)friendlyContract),
                        Tuple.Create(new[] { "source_address" }, (object)friendlyAddr),
                        Tuple.Create(new[] { "destination_address" }, (object)friendlyAddr),
                        Tuple.Create(new[] { "gross" }, (object)"10.50"),
                        Tuple.Create(new[] { "network" }, (object)"TON"),
                        Tuple.Create(new[] { "is_test" }, (object)false)
                    }
                }
            };

            Assert.That(vectors.Length, Is.EqualTo(16));
            for (var i = 0; i < vectors.Length; i++)
            {
                yield return new TestCaseData(vectors[i]).SetName("ConformanceVector" + (i + 5).ToString("D2") + "_TonWebhook_" + vectors[i].Name);
            }
        }

        [TestCaseSource(nameof(GetAll16TonWebhookVectors))]
        public void TonWebhookVectors_VerifyAndParseAll16(object vectorObj)
        {
            var vec = (TonVector)vectorObj;
            var verifier = new PaymosWebhookVerifier("whsec_sdk_fixture", maxAgeSeconds: 300, maxFutureSkewSeconds: 60);
            var now = DateTimeOffset.FromUnixTimeSeconds(1700000000L);

            Assert.That(verifier.Verify(vec.Header, vec.RawBody, now), Is.True);
            var evt = verifier.VerifyAndParse(vec.Header, vec.RawBody, now);

            Assert.That(evt.EventId, Is.EqualTo(vec.EventId));
            Assert.That(evt.EventType, Is.EqualTo(vec.EventType));
            Assert.That(evt.Version, Is.EqualTo(vec.Version));

            foreach (var exp in vec.Expectations)
            {
                var node = evt.Data.GetByPath(exp.Item1);
                Assert.That(node, Is.Not.Null, "Missing expected path: " + string.Join(".", exp.Item1));
                if (exp.Item2 is string s)
                {
                    Assert.That(node.AsString(), Is.EqualTo(s));
                }
                else if (exp.Item2 is bool b)
                {
                    Assert.That(node.TryGetBoolean(out var actualBool), Is.True);
                    Assert.That(actualBool, Is.EqualTo(b));
                }
                else if (exp.Item2 is long l)
                {
                    Assert.That(node.TryGetInt64(out var actualLong), Is.True);
                    Assert.That(actualLong, Is.EqualTo(l));
                }
            }
        }

        // =========================================================================
        // 4. Webhook Security, Strict Grammar & Rotation Hardening
        // =========================================================================

        [Test]
        public void WebhookVerifier_RotationWindowStrictHexAndGrammar_FailClosed()
        {
            var oldSecret = "wh" + "sec_old_rotation_fixture";
            var newSecret = "wh" + "sec_new_rotation_fixture";
            const string body = "{\"event_id\":\"evt_rot\",\"event_type\":\"invoice.paid\",\"version\":1,\"occurred_at\":1700000000,\"data\":{\"invoice_id\":\"inv_1\"}}";
            var now = DateTimeOffset.FromUnixTimeSeconds(1700000000L);

            var verifier = new PaymosWebhookVerifier(newSecret, previousSecret: oldSecret, maxAgeSeconds: 300, maxFutureSkewSeconds: 60);

            var signedOld = PaymosWebhookVerifier.ComputeSignatureHeader(oldSecret, 1700000000L, body);
            var signedNew = PaymosWebhookVerifier.ComputeSignatureHeader(newSecret, 1700000000L, body);
            Assert.That(verifier.Verify(signedOld, body, now), Is.True);
            Assert.That(verifier.Verify(signedNew, body, now), Is.True);

            // Replay window edges: maxAgeSeconds = 300, maxFutureSkewSeconds = 60.
            var atOldEdge = PaymosWebhookVerifier.ComputeSignatureHeader(newSecret, 1700000000L - 300L, body);
            var tooOld = PaymosWebhookVerifier.ComputeSignatureHeader(newSecret, 1700000000L - 301L, body);
            var atFutureEdge = PaymosWebhookVerifier.ComputeSignatureHeader(newSecret, 1700000000L + 60L, body);
            var tooFuture = PaymosWebhookVerifier.ComputeSignatureHeader(newSecret, 1700000000L + 61L, body);

            Assert.That(verifier.Verify(atOldEdge, body, now), Is.True);
            Assert.That(verifier.Verify(atFutureEdge, body, now), Is.True);
            Assert.Throws<PaymosWebhookTimestampException>(() => verifier.AssertValid(tooOld, body, now));
            Assert.Throws<PaymosWebhookTimestampException>(() => verifier.AssertValid(tooFuture, body, now));

            // Strict 64-lower-hex validation: reject uppercase hex and short signatures.
            var eqIdx = signedNew.IndexOf("v1=", StringComparison.Ordinal) + 3;
            var upperSigHeader = signedNew.Substring(0, eqIdx) + signedNew.Substring(eqIdx).ToUpperInvariant();
            Assert.Throws<PaymosWebhookSignatureException>(() => verifier.AssertValid(upperSigHeader, body, now));
            Assert.Throws<PaymosWebhookSignatureException>(() => verifier.AssertValid("t=1700000000,v1=abcd", body, now));

            // Strict grammar: reject leading zero t=, whitespace padding, CR/LF/control chars, >16 v1 entries, >4096 chars.
            var validHex = signedNew.Substring(eqIdx);
            Assert.Throws<PaymosWebhookSignatureException>(() => verifier.AssertValid("t=01700000000,v1=" + validHex, body, now));
            Assert.Throws<PaymosWebhookSignatureException>(() => verifier.AssertValid("t=1700000000, v1=" + validHex, body, now));
            Assert.Throws<PaymosWebhookSignatureException>(() => verifier.AssertValid(" t=1700000000,v1=" + validHex, body, now));
            Assert.Throws<PaymosWebhookSignatureException>(() => verifier.AssertValid("t=1700000000,v1=" + validHex + "\r\n", body, now));
            Assert.Throws<PaymosWebhookSignatureException>(() => verifier.AssertValid("t=1700000000,v1=" + validHex + "\x00", body, now));

            var seventeenV1 = "t=1700000000" + string.Concat(Enumerable.Repeat(",v1=" + validHex, 17));
            Assert.Throws<PaymosWebhookSignatureException>(() => verifier.AssertValid(seventeenV1, body, now));

            var oversized = "t=1700000000,v1=" + validHex + "," + new string('x', 4100) + "=1";
            Assert.Throws<PaymosWebhookSignatureException>(() => verifier.AssertValid(oversized, body, now));

            // Overflow timestamps fail cleanly as PaymosWebhookTimestampException, never ArgumentOutOfRangeException.
            var fakeSig = new string('a', 64);
            Assert.Throws<PaymosWebhookTimestampException>(() => verifier.AssertValid("t=9223372036854775807,v1=" + fakeSig, body, now));
            Assert.Throws<PaymosWebhookSignatureException>(() => verifier.AssertValid("t=-1,v1=" + fakeSig, body, now));
            Assert.Throws<PaymosWebhookSignatureException>(() => verifier.AssertValid("", body, now));
            Assert.Throws<PaymosWebhookSignatureException>(() => verifier.AssertValid(null, body, now));
        }

        // =========================================================================
        // 5. ProblemDetails (RFC 9457) & Safe Non-Leaking Projections
        // =========================================================================

        [Test]
        public void ProblemDetails_FlatMultiMalformedAndInvalidCode_DoNotLeakInternals()
        {
            const string flatJson = "{\"type\":\"about:blank\",\"title\":\"Conflict\",\"status\":409,\"detail\":\"Conflict.\",\"code\":\"conflict\",\"field\":\"client_request_id\"}";
            const string multiJson = "{\"type\":\"about:blank\",\"title\":\"Bad Request\",\"status\":400,\"detail\":\"Validation failed.\",\"code\":\"validation_failed\",\"errors\":[{\"code\":\"field_required\",\"field\":\"address\",\"message\":\"Required.\"}]}";
            const string badCodeJson = "{\"type\":\"about:blank\",\"title\":\"Bad Request\",\"status\":400,\"detail\":\"Validation failed.\",\"code\":\"BAD CODE#INJECT/../../etc\"}";

            var transport = new MockTransport();
            transport.EnqueueResponse(409, flatJson);
            transport.EnqueueResponse(400, multiJson);
            transport.EnqueueResponse(400, "{\"type\":\"x\",\"title\":\"x\",\"status\":\"400\",\"detail\":\"secret internal stack trace\",\"code\":\"x\"}");
            transport.EnqueueResponse(400, badCodeJson);

            using (var client = CreateMockClient(transport, maxRetries: 0))
            {
                var exFlat = Assert.Throws<PaymosApiException>(() => client.GetServerTimeAsync().GetAwaiter().GetResult());
                Assert.That(exFlat.StatusCode, Is.EqualTo(409));
                Assert.That(exFlat.Kind, Is.EqualTo("conflict"));
                Assert.That(exFlat.Code, Is.EqualTo("conflict"));
                Assert.That(exFlat.Field, Is.EqualTo("client_request_id"));

                var exMulti = Assert.Throws<PaymosApiException>(() => client.GetServerTimeAsync().GetAwaiter().GetResult());
                Assert.That(exMulti.StatusCode, Is.EqualTo(400));
                Assert.That(exMulti.Kind, Is.EqualTo("validation"));
                Assert.That(exMulti.Code, Is.EqualTo("validation_failed"));
                Assert.That(exMulti.Errors.Count, Is.EqualTo(1));
                Assert.That(exMulti.Errors[0].Code, Is.EqualTo("field_required"));
                Assert.That(exMulti.Errors[0].Field, Is.EqualTo("address"));

                var exMalformed = Assert.Throws<PaymosApiException>(() => client.GetServerTimeAsync().GetAwaiter().GetResult());
                Assert.That(exMalformed.StatusCode, Is.EqualTo(400));
                Assert.That(exMalformed.Problem, Is.Null);
                Assert.That(exMalformed.Code, Is.EqualTo(string.Empty));

                var safeProblem = exMalformed.ToSafeProblemDetails();
                var safeJson = safeProblem.ToJson();
                Assert.That(safeProblem.Type, Is.EqualTo("https://paymos.io/docs/errors/codes#validation"));
                Assert.That(safeJson.Contains("secret internal stack trace"), Is.False);
                Assert.That(safeJson.Contains("\"error\""), Is.False);

                // Invalid upstream ProblemDetails.Code must fall back to Kind ("validation").
                var exBadCode = Assert.Throws<PaymosApiException>(() => client.GetServerTimeAsync().GetAwaiter().GetResult());
                var safeFromBadCode = exBadCode.ToSafeProblemDetails();
                Assert.That(safeFromBadCode.Code, Is.EqualTo("validation"));
                Assert.That(safeFromBadCode.Type, Is.EqualTo("https://paymos.io/docs/errors/codes#validation"));

                // Direct CreateSafe with invalid code falls back to "internal_error".
                var fallbackSafe = PaymosProblemDetails.CreateSafe(500, "INVALID CODE#1", "Error", "Safe detail.");
                Assert.That(fallbackSafe.Code, Is.EqualTo("internal_error"));
                Assert.That(fallbackSafe.Type, Is.EqualTo("https://paymos.io/docs/errors/codes#internal_error"));
                var tooLongCode = PaymosProblemDetails.CreateSafe(500, new string('a', 65), "Error", "Safe detail.");
                Assert.That(tooLongCode.Code, Is.EqualTo("internal_error"));

                var headers = PaymosProblemDetails.CreateSafeResponseHeaders();
                Assert.That(headers["Content-Type"], Is.EqualTo("application/problem+json; charset=utf-8"));
                Assert.That(headers["X-Content-Type-Options"], Is.EqualTo("nosniff"));
                Assert.That(headers["Cache-Control"], Is.EqualTo("no-store"));
            }
        }

        // =========================================================================
        // 6. Canonical Client Routes, Products, Refunds, Channels, Retries, Security
        // =========================================================================

        [Test]
        public void Client_AllCanonicalRoutesAndEncoding_MatchContract()
        {
            var transport = new MockTransport();
            const string invJson = "{\"invoice_id\":\"inv_1\",\"project_id\":\"prj_1\",\"status\":\"awaiting_payment\",\"is_final\":false,\"is_test\":true,\"payment_url\":\"https://pay.paymos.io/i/inv_1\",\"order\":{\"external_id\":\"order_1\",\"amount\":\"10.00\",\"currency\":\"USD\"},\"created_at\":1700000000,\"updated_at\":1700000000}";
            const string wdrJson = "{\"withdrawal_id\":\"wdr_1\",\"external_order_id\":\"payout_1\",\"status\":\"created\",\"is_final\":false,\"is_test\":true,\"amount\":\"5.00\",\"currency\":\"USDT\",\"network\":\"TRC20\",\"destination_address\":\"TAddr1\",\"created_at\":1700000000}";
            const string refundJson = "{\"type\":\"refund\",\"project_id\":\"prj_1\",\"withdrawal_id\":\"wdr_r1\",\"invoice_id\":\"inv_1\",\"mode\":\"full\",\"external_order_id\":\"refund-order-1\",\"status\":\"created\",\"is_final\":false,\"is_test\":true,\"amount\":\"10.00\",\"currency\":\"USDT\",\"network\":\"TRC20\",\"destination_address\":\"TAddr1\",\"first_sender\":\"TAddr1\",\"created_at\":1700000000}";
            const string channelJson = "{\"id\":\"pc_1\",\"project_id\":\"prj_1\",\"external_id\":\"customer-42\",\"status\":\"active\",\"is_accepting_payments\":true,\"is_fully_provisioned\":true,\"is_test\":true,\"applied_fee_percent\":1.0,\"customer_fee_percent\":0,\"networks\":[{\"network\":\"TRC20\",\"status\":\"active\",\"address\":\"TWd4Wr\",\"tokens\":[{\"symbol\":\"USDT\",\"minimum_deposit\":\"1.00\"},{\"symbol\":\"USDC\"}]}],\"created_at\":1700000000,\"updated_at\":1700000000}";
            const string depositJson = "{\"id\":\"pcd_1\",\"payment_channel_id\":\"pc_1\",\"project_id\":\"prj_1\",\"payment_channel_external_id\":\"customer-42\",\"status\":\"confirmed\",\"is_final\":true,\"is_test\":true,\"currency\":\"USDT\",\"network\":\"TRC20\",\"chain_id\":728126428,\"gross\":\"100.00\",\"fee\":\"1.00\",\"net\":\"99.00\",\"applied_fee_percent\":1.0,\"customer_fee_percent\":0,\"tx_hash\":\"9f1c\",\"transfer_id\":\"trf_1\",\"destination_address\":\"TWd4Wr\",\"block_height\":64000000,\"created_at\":1700000000,\"updated_at\":1700000005,\"confirmed_at\":1700000005}";

            transport.EnqueueResponse(200, "{\"server_time\":1700000000}");
            transport.EnqueueResponse(201, invJson);
            transport.EnqueueResponse(200, invJson);
            transport.EnqueueResponse(200, "{\"items\":[],\"next_cursor\":null}");
            transport.EnqueueResponse(200, invJson);
            transport.EnqueueResponse(200, invJson);
            transport.EnqueueResponse(200, invJson);
            transport.EnqueueResponse(201, channelJson);
            transport.EnqueueResponse(200, channelJson);
            transport.EnqueueResponse(200, "{\"items\":[],\"next_cursor\":null}");
            transport.EnqueueResponse(200, channelJson);
            transport.EnqueueResponse(200, channelJson);
            transport.EnqueueResponse(200, depositJson);
            transport.EnqueueResponse(200, "{\"items\":[],\"next_cursor\":\"cur_2\"}");
            transport.EnqueueResponse(200, depositJson);
            transport.EnqueueResponse(201, refundJson);
            transport.EnqueueResponse(200, refundJson);
            transport.EnqueueResponse(200, "{\"items\":[],\"next_cursor\":null}");
            transport.EnqueueResponse(200, refundJson);
            transport.EnqueueResponse(201, wdrJson);
            transport.EnqueueResponse(200, wdrJson);
            transport.EnqueueResponse(200, "{\"items\":[],\"next_cursor\":null}");
            transport.EnqueueResponse(200, wdrJson);
            transport.EnqueueResponse(200, wdrJson);
            transport.EnqueueResponse(200, "[{\"currency\":\"USDT\",\"available\":\"125.50\"}]");

            using (var client = CreateMockClient(transport, maxRetries: 0))
            {
                var time = client.GetServerTimeAsync().GetAwaiter().GetResult();
                Assert.That(time.ServerTimeSeconds, Is.EqualTo(1700000000L));

                client.CreateInvoiceAsync(new PaymosCreateInvoiceRequest("prj_1", "10.00", "USD", "order_1")).GetAwaiter().GetResult();
                client.GetInvoiceAsync("inv/1 2").GetAwaiter().GetResult();
                client.ListInvoicesAsync(new PaymosInvoiceListOptions { Limit = 1 }).GetAwaiter().GetResult();
                client.CancelInvoiceAsync("inv_1", "customer requested").GetAwaiter().GetResult();
                client.ConfirmInvoicePaymentAsync("inv_1", "USDT", "TRC20").GetAwaiter().GetResult();
                client.SimulateInvoicePaymentAsync("inv_1", "paid").GetAwaiter().GetResult();

                client.CreatePaymentChannelAsync(new PaymosCreatePaymentChannelRequest("prj_1", "customer-42")).GetAwaiter().GetResult();
                client.GetPaymentChannelAsync("pc_1").GetAwaiter().GetResult();
                client.ListPaymentChannelsAsync(new PaymosPaymentChannelListOptions { Limit = 2, Status = new[] { "blocked", "active" } }).GetAwaiter().GetResult();
                client.BlockPaymentChannelAsync("pc_1").GetAwaiter().GetResult();
                client.UnblockPaymentChannelAsync("pc_1").GetAwaiter().GetResult();
                client.SimulatePaymentChannelDepositAsync("pc_1", new PaymosSimulateDepositRequest("100.00", "USDT", "TRC20")).GetAwaiter().GetResult();
                var feed = client.ReadPaymentChannelDepositsAsync(new PaymosPaymentChannelDepositFeedOptions { Limit = 5, ConfirmedFrom = 1700000000L }).GetAwaiter().GetResult();
                Assert.That(feed.NextCursor, Is.EqualTo("cur_2"));
                client.GetPaymentChannelDepositAsync("pcd_1").GetAwaiter().GetResult();

                client.CreateRefundAsync(new PaymosCreateRefundRequest("inv_1", PaymosConstants.RefundMode.Full, "refund-order-1")).GetAwaiter().GetResult();
                client.GetRefundAsync("wdr_r1").GetAwaiter().GetResult();
                client.ListRefundsAsync(new PaymosRefundListOptions { InvoiceId = "inv_1" }).GetAwaiter().GetResult();
                client.SimulateRefundAsync("wdr_r1", "completed").GetAwaiter().GetResult();

                client.CreateWithdrawalAsync(new PaymosCreateWithdrawalRequest("TAddr1", "TRC20", "USDT", "5.00", "payout_1")).GetAwaiter().GetResult();
                client.GetWithdrawalAsync("wdr_1").GetAwaiter().GetResult();
                client.ListWithdrawalsAsync(new PaymosWithdrawalListOptions { Limit = 1 }).GetAwaiter().GetResult();
                client.CancelWithdrawalAsync("wdr_1", "operator requested").GetAwaiter().GetResult();
                client.SimulateWithdrawalCompletionAsync("wdr_1").GetAwaiter().GetResult();

                var balances = client.GetBalancesAsync().GetAwaiter().GetResult();
                Assert.That(balances.Count, Is.EqualTo(1));
                Assert.That(balances[0].Currency, Is.EqualTo("USDT"));
                Assert.That(balances[0].Available, Is.EqualTo("125.50"));

                // CancelInvoiceAsync requires non-empty 1..500 char reason.
                Assert.Throws<ArgumentException>(() => client.CancelInvoiceAsync("inv_1", null).GetAwaiter().GetResult());
                Assert.Throws<ArgumentException>(() => client.CancelInvoiceAsync("inv_1", "   ").GetAwaiter().GetResult());
                Assert.Throws<ArgumentException>(() => client.CancelInvoiceAsync("inv_1", new string('a', 501)).GetAwaiter().GetResult());
            }

            // Confirm CancelInvoiceAsync sent {"reason":"customer requested"}
            Assert.That(transport.Requests[4].Body, Is.EqualTo("{\"reason\":\"customer requested\"}"));

            var actualEndpoints = transport.Requests.Select(r => r.Method + " " + r.Url).ToArray();
            var expectedEndpoints = new[]
            {
                "GET https://api.paymos.io/v1/time",
                "POST https://api.paymos.io/v1/invoices",
                "GET https://api.paymos.io/v1/invoices/inv%2F1%202",
                "GET https://api.paymos.io/v1/invoices?limit=1",
                "POST https://api.paymos.io/v1/invoices/inv_1/cancel",
                "POST https://api.paymos.io/v1/invoices/inv_1/confirm-payment",
                "POST https://api.paymos.io/v1/sandbox/invoices/inv_1/simulate-payment",
                "POST https://api.paymos.io/v1/payment-channels",
                "GET https://api.paymos.io/v1/payment-channels/pc_1",
                "GET https://api.paymos.io/v1/payment-channels?limit=2&status=active&status=blocked",
                "POST https://api.paymos.io/v1/payment-channels/pc_1/block",
                "POST https://api.paymos.io/v1/payment-channels/pc_1/unblock",
                "POST https://api.paymos.io/v1/sandbox/payment-channels/pc_1/simulate-deposit",
                "GET https://api.paymos.io/v1/payment-channel-deposits?confirmed_from=1700000000&limit=5",
                "GET https://api.paymos.io/v1/payment-channel-deposits/pcd_1",
                "POST https://api.paymos.io/v1/refunds",
                "GET https://api.paymos.io/v1/refunds/wdr_r1",
                "GET https://api.paymos.io/v1/refunds?invoice_id=inv_1",
                "POST https://api.paymos.io/v1/sandbox/refunds/wdr_r1/simulate",
                "POST https://api.paymos.io/v1/withdrawals",
                "GET https://api.paymos.io/v1/withdrawals/wdr_1",
                "GET https://api.paymos.io/v1/withdrawals?limit=1",
                "POST https://api.paymos.io/v1/withdrawals/wdr_1/cancel",
                "POST https://api.paymos.io/v1/sandbox/withdrawals/wdr_1/simulate-completion",
                "GET https://api.paymos.io/v1/balances"
            };
            Assert.That(actualEndpoints, Is.EqualTo(expectedEndpoints));
            Assert.That(transport.Requests.All(r => r.Headers["User-Agent"] == PaymosConstants.DefaultUserAgent), Is.True);
        }

        [Test]
        public void Client_InvoiceProductsAndRefundWire_MatchesContract()
        {
            var transport = new MockTransport();
            const string multiResponse =
                "{\"invoice_id\":\"inv_prod_2\",\"project_id\":\"prj_1\",\"status\":\"awaiting_client\",\"is_final\":false,\"is_test\":true,\"payment_url\":\"https://pay.paymos.io/i/inv_prod_2\",\"order\":{\"external_id\":\"order-product-multi\",\"amount\":\"59.00\",\"currency\":\"USD\",\"products\":[{\"title\":\"Studio Pro\",\"description\":\"One-month access\",\"quantity\":2,\"unit_amount\":\"24.50\"},{\"title\":\"Priority Support\",\"quantity\":1,\"unit_amount\":\"12.00\"}]},\"created_at\":1700000000,\"updated_at\":1700000000,\"paid_late_at\":1700007200}";
            const string refundResponse =
                "{\"type\":\"refund\",\"project_id\":\"prj_1\",\"withdrawal_id\":\"wdr_2\",\"invoice_id\":\"inv_74BPZFhr9qy9Uz2fbRkdJX\",\"mode\":\"overpayment\",\"external_order_id\":\"refund-order-2\",\"status\":\"created\",\"is_final\":false,\"is_test\":true,\"amount\":\"1.50\",\"currency\":\"USDT\",\"network\":\"TRC20\",\"destination_address\":\"TSender1\",\"first_sender\":\"TSender1\",\"created_at\":1700000000}";

            transport.EnqueueResponse(201, multiResponse);
            transport.EnqueueResponse(201, refundResponse);

            using (var client = CreateMockClient(transport, maxRetries: 0))
            {
                var inv = client.CreateInvoiceAsync(new PaymosCreateInvoiceRequest(
                    "prj_1",
                    "59.00",
                    "USD",
                    "order-product-multi",
                    products: new[]
                    {
                        new PaymosInvoiceProduct("Studio Pro", 2, "24.50", "One-month access"),
                        new PaymosInvoiceProduct("Priority Support", 1, "12.00")
                    })).GetAwaiter().GetResult();

                var sentInvBody = PaymosJson.ParseObject(transport.Requests[0].Body);
                Assert.That(sentInvBody.TryGetArray("products", out var prods), Is.True);
                Assert.That(prods.Count, Is.EqualTo(2));
                Assert.That(prods[1].AsObject().ContainsKey("description"), Is.False);
                Assert.That(inv.PaidLateAt, Is.EqualTo(1700007200L));
                Assert.That(inv.Order.Products.Count, Is.EqualTo(2));
                Assert.That(inv.Order.Products[1].Description, Is.Null);

                client.CreateRefundAsync(new PaymosCreateRefundRequest(
                    "inv_74BPZFhr9qy9Uz2fbRkdJX",
                    PaymosConstants.RefundMode.Overpayment,
                    "refund-order-2")).GetAwaiter().GetResult();

                var sentRefundBody = PaymosJson.ParseObject(transport.Requests[1].Body);
                Assert.That(sentRefundBody.Count, Is.EqualTo(3));
                Assert.That(sentRefundBody.ContainsKey("amount"), Is.False);
                Assert.That(sentRefundBody.ContainsKey("currency"), Is.False);
                Assert.That(sentRefundBody.ContainsKey("network"), Is.False);
                Assert.That(sentRefundBody.ContainsKey("destination_address"), Is.False);
            }
        }

        [Test]
        public void Client_RedirectsHttpsAuthorityNonRootBaseAndRetryClamping_BehavePerContract()
        {
            // HTTPS-only, bare '@' authority, and root-path base URL enforcement.
            Assert.Throws<ArgumentException>(() => new PaymosClient(new PaymosClientOptions
            {
                ApiKey = "pk_test_key",
                ApiSecret = "sk_test_secret",
                BaseUrl = "http://api.paymos.io"
            }));
            Assert.Throws<ArgumentException>(() => new PaymosClient(new PaymosClientOptions
            {
                ApiKey = "pk_test_key",
                ApiSecret = "sk_test_secret",
                BaseUrl = "https://user:pass@api.paymos.io"
            }));
            Assert.Throws<ArgumentException>(() => new PaymosClient(new PaymosClientOptions
            {
                ApiKey = "pk_test_key",
                ApiSecret = "sk_test_secret",
                BaseUrl = "https://@api.paymos.io"
            }));
            Assert.Throws<ArgumentException>(() => new PaymosClient(new PaymosClientOptions
            {
                ApiKey = "pk_test_key",
                ApiSecret = "sk_test_secret",
                BaseUrl = "https://api.paymos.io/proxy"
            }));
            Assert.Throws<PaymosTransportException>(() => PaymosHttpClientTransport.ValidateRequestHttpsUri("http://api.paymos.io/v1/time"));
            Assert.Throws<PaymosTransportException>(() => PaymosHttpClientTransport.ValidateRequestHttpsUri("https://@api.paymos.io/v1/time"));

            // HttpClient transport clamps large timeouts (<= int.MaxValue ms) and catches IOException cleanly.
            using (var maxTimeoutTransport = new PaymosHttpClientTransport(TimeSpan.MaxValue))
            using (var ioHttp = new HttpClient(new ThrowingIOHandler()))
            using (var ioTransport = new PaymosHttpClientTransport(ioHttp, TimeSpan.FromDays(365)))
            {
                Assert.That(maxTimeoutTransport, Is.Not.Null);
                var ioEx = Assert.Throws<PaymosTransportException>(() =>
                    ioTransport.SendAsync(new PaymosHttpRequest("GET", "https://api.paymos.io/v1/time", null, ""), CancellationToken.None)
                        .GetAwaiter().GetResult());
                Assert.That(ioEx.ErrorCode, Is.EqualTo("transport_error"));
            }

            // Redirect 3xx must be rejected immediately and never retried.
            var redirectTransport = new MockTransport();
            redirectTransport.EnqueueResponse(302, "", new Dictionary<string, string> { ["Location"] = "https://evil.example/" });
            using (var redirectClient = CreateMockClient(redirectTransport, maxRetries: 2))
            {
                var ex = Assert.Throws<PaymosTransportException>(() => redirectClient.GetServerTimeAsync().GetAwaiter().GetResult());
                Assert.That(ex.StatusCode, Is.EqualTo(302));
                Assert.That(ex.ErrorCode, Is.EqualTo("redirect_rejected"));
                Assert.That(redirectTransport.Requests.Count, Is.EqualTo(1));
            }

            // 429 retries on POST honoring Retry-After; 503 does NOT retry on POST; 503 retries on GET.
            var retryTransport = new MockTransport();
            retryTransport.EnqueueResponse(429, "{\"type\":\"about:blank\",\"title\":\"Too Many Requests\",\"status\":429,\"detail\":\"slow down\",\"code\":\"rate_limited\"}", new Dictionary<string, string> { ["Retry-After"] = "0" });
            retryTransport.EnqueueResponse(201, "{\"invoice_id\":\"inv_1\",\"project_id\":\"prj_1\",\"status\":\"awaiting_client\",\"is_final\":false,\"is_test\":true,\"payment_url\":\"https://pay.paymos.io/i/inv_1\",\"order\":{\"external_id\":\"o1\",\"amount\":\"10.00\",\"currency\":\"USD\"},\"created_at\":1700000000,\"updated_at\":1700000000}");
            retryTransport.EnqueueResponse(503, "{\"type\":\"about:blank\",\"title\":\"Service Unavailable\",\"status\":503,\"detail\":\"busy\",\"code\":\"unavailable\"}");
            retryTransport.EnqueueResponse(503, "{\"type\":\"about:blank\",\"title\":\"Service Unavailable\",\"status\":503,\"detail\":\"busy\",\"code\":\"unavailable\"}");
            retryTransport.EnqueueResponse(200, "{\"server_time\":1700000000}");

            using (var retryClient = CreateMockClient(retryTransport, maxRetries: 2))
            {
                var inv = retryClient.CreateInvoiceAsync(new PaymosCreateInvoiceRequest("prj_1", "10.00", "USD", "o1")).GetAwaiter().GetResult();
                Assert.That(inv.InvoiceId, Is.EqualTo("inv_1"));
                Assert.That(retryTransport.Requests.Count, Is.EqualTo(2));

                var ex503 = Assert.Throws<PaymosApiException>(() =>
                    retryClient.CreateInvoiceAsync(new PaymosCreateInvoiceRequest("prj_1", "10.00", "USD", "o2")).GetAwaiter().GetResult());
                Assert.That(ex503.Kind, Is.EqualTo("unavailable"));
                Assert.That(retryTransport.Requests.Count, Is.EqualTo(3));

                var time = retryClient.GetServerTimeAsync().GetAwaiter().GetResult();
                Assert.That(time.ServerTimeSeconds, Is.EqualTo(1700000000L));
                Assert.That(retryTransport.Requests.Count, Is.EqualTo(5));
            }

            // Extreme Retry-After and huge backoff must clamp to <= 3600s without OverflowException.
            var recordedDelays = new List<TimeSpan>();
            var clampTransport = new MockTransport();
            clampTransport.EnqueueResponse(429, "{}", new Dictionary<string, string> { ["Retry-After"] = "999999999999" });
            clampTransport.EnqueueResponse(429, "{}", new Dictionary<string, string> { ["Retry-After"] = "Wed, 01 Jan 2099 00:00:00 GMT" });
            clampTransport.EnqueueResponse(503, "{}");
            clampTransport.EnqueueResponse(200, "{\"server_time\":1700000000}");

            using (var clampClient = CreateMockClient(
                clampTransport,
                maxRetries: 5,
                baseRetryDelay: TimeSpan.FromHours(10),
                delayProvider: (delay, _) =>
                {
                    recordedDelays.Add(delay);
                    return Task.CompletedTask;
                }))
            {
                var clampedTime = clampClient.GetServerTimeAsync().GetAwaiter().GetResult();
                Assert.That(clampedTime.ServerTimeSeconds, Is.EqualTo(1700000000L));
                Assert.That(recordedDelays.Count, Is.EqualTo(3));
                Assert.That(recordedDelays.All(d => d == TimeSpan.FromSeconds(3600)), Is.True);
            }
        }

        [Test]
        public void Pagination_CollectAllPages_StopsOnNullAndRejectsRepeatedCursor()
        {
            var pages = new Queue<PaymosPage<string>>(new[]
            {
                new PaymosPage<string>(new[] { "a", "b" }, "cur_2"),
                new PaymosPage<string>(new[] { "c" }, null)
            });
            var all = PaymosClient.CollectAllPagesAsync((cursor, ct) => Task.FromResult(pages.Dequeue()))
                .GetAwaiter().GetResult();
            Assert.That(all, Is.EqualTo(new[] { "a", "b", "c" }));

            var looping = new Queue<PaymosPage<string>>(new[]
            {
                new PaymosPage<string>(new[] { "a" }, "cur_same"),
                new PaymosPage<string>(new[] { "b" }, "cur_same")
            });
            var ex = Assert.Throws<PaymosException>(() =>
                PaymosClient.CollectAllPagesAsync((cursor, ct) => Task.FromResult(looping.Dequeue()))
                    .GetAwaiter().GetResult());
            Assert.That(ex.ErrorCode, Is.EqualTo("repeated_cursor"));
        }

        // =========================================================================
        // 7. Constants, Catalogs, Checkout URLs, Redactor & JSON Parser
        // =========================================================================

        [Test]
        public void Constants_HostAssetsNetworksStatusesAnd45Fiats_AreCanonical()
        {
            Assert.That(PaymosConstants.ApiBaseUrl, Is.EqualTo("https://api.paymos.io"));

            // Exact 9 InvoiceStatus values
            Assert.That(PaymosConstants.InvoiceStatus.All.Count, Is.EqualTo(9));
            Assert.That(PaymosConstants.InvoiceStatus.All, Is.EqualTo(new[]
            {
                "awaiting_client",
                "awaiting_payment",
                "confirming",
                "underpaid_waiting",
                "paid",
                "paid_over",
                "underpaid",
                "expired",
                "cancelled"
            }));
            Assert.That(PaymosConstants.InvoiceStatus.IsFinal("paid"), Is.True);
            Assert.That(PaymosConstants.InvoiceStatus.IsFinal("confirming"), Is.False);
            Assert.That(PaymosConstants.InvoiceStatus.IsValid("pending"), Is.False);

            // Exact 4 stablecoins + separate gold-backed XAUT
            Assert.That(PaymosConstants.Stablecoins, Is.EqualTo(new[] { "USDT", "USDC", "USD1", "DAI" }));
            Assert.That(PaymosConstants.GoldBackedAssets, Is.EqualTo(new[] { "XAUT" }));
            Assert.That(PaymosConstants.Assets.Count, Is.EqualTo(5));
            Assert.That(PaymosConstants.Assets["USDT"].IsStablecoin, Is.True);
            Assert.That(PaymosConstants.Assets["USDT"].InvoiceDecimals, Is.EqualTo(2));
            Assert.That(PaymosConstants.Assets["XAUT"].IsStablecoin, Is.False);
            Assert.That(PaymosConstants.Assets["XAUT"].IsGoldBacked, Is.True);
            Assert.That(PaymosConstants.Assets["XAUT"].InvoiceDecimals, Is.EqualTo(6));

            // Exact 13 deposit networks and 11 withdrawal networks (NEAR and SUI deposit-only)
            Assert.That(PaymosConstants.DepositNetworks.Count, Is.EqualTo(13));
            Assert.That(PaymosConstants.WithdrawalNetworks.Count, Is.EqualTo(11));
            Assert.That(PaymosConstants.IsDepositNetwork("NEAR"), Is.True);
            Assert.That(PaymosConstants.IsWithdrawalNetwork("NEAR"), Is.False);
            Assert.That(PaymosConstants.IsDepositNetwork("SUI"), Is.True);
            Assert.That(PaymosConstants.IsWithdrawalNetwork("SUI"), Is.False);
            Assert.That(PaymosConstants.IsWithdrawalNetwork("PLASMA"), Is.True);
            Assert.That(PaymosConstants.IsAssetSupportedOnDepositNetwork("XAUT", "ERC20"), Is.True);
            Assert.That(PaymosConstants.IsAssetSupportedOnDepositNetwork("XAUT", "TRC20"), Is.False);

            // Exact 45 ISO 4217 fiat currencies & minor units
            Assert.That(PaymosConstants.FiatCurrencyMinorUnits.Count, Is.EqualTo(45));
            var zeroDecimals = PaymosConstants.FiatCurrencyMinorUnits.Where(kv => kv.Value == 0).Select(kv => kv.Key).OrderBy(k => k).ToArray();
            var threeDecimals = PaymosConstants.FiatCurrencyMinorUnits.Where(kv => kv.Value == 3).Select(kv => kv.Key).OrderBy(k => k).ToArray();
            var twoDecimalsCount = PaymosConstants.FiatCurrencyMinorUnits.Count(kv => kv.Value == 2);
            Assert.That(zeroDecimals, Is.EqualTo(new[] { "CLP", "JPY", "KRW", "VND" }));
            Assert.That(threeDecimals, Is.EqualTo(new[] { "BHD", "KWD" }));
            Assert.That(twoDecimalsCount, Is.EqualTo(39));
        }

        [Test]
        public void CheckoutUrlValidator_AllowsOnlyCanonicalHostsAndBlocksAttacks()
        {
            Assert.That(PaymosConstants.IsValidCheckoutUrl("https://checkout.paymos.io/invoice/inv_123-ABC"), Is.True);
            Assert.That(PaymosConstants.IsValidCheckoutUrl("https://checkout.paymos.io/invoice/inv_123?lang=en"), Is.True);
            Assert.That(PaymosConstants.IsValidCheckoutUrl("https://pay.paymos.io/i/inv_123"), Is.True);

            var syntheticSecret = "sk_" + "live_" + "synthetic0123456789";
            var invalidUrls = new[]
            {
                "",
                null,
                "http://checkout.paymos.io/invoice/inv_123",
                "https://paymos.io/docs/overview",
                "https://checkout.paymos.io/i/inv_123",
                "https://pay.paymos.io/invoice/inv_123",
                "https://evil.example/invoice/inv_123",
                "https://user@checkout.paymos.io/invoice/inv_123",
                "https://checkout.paymos.io:443/invoice/inv_123",
                "https://checkout.paymos.io/invoice/inv_123/extra",
                "https://checkout.paymos.io/invoice/..",
                "https://checkout.paymos.io/invoice/inv.123",
                "https://checkout.paymos.io/invoice/inv;123",
                "https://checkout.paymos.io/invoice/inv@123",
                "https://checkout.paymos.io/invoice/inv:123",
                "https://checkout.paymos.io/invoice/inv%2520123",
                "https://checkout.paymos.io/invoice/" + new string('a', 129),
                "https://checkout.paymos.io/invoice/inv%2f123",
                "https://checkout.paymos.io/invoice/inv%2e123",
                "https://checkout.paymos.io/invoice/inv%00123",
                "https://checkout.paymos.io/invoice/inv_123?k=" + syntheticSecret,
                "https://checkout.paymos.io/invoice/inv_123?k=" + Uri.EscapeDataString(syntheticSecret)
            };

            foreach (var bad in invalidUrls)
            {
                Assert.That(PaymosConstants.IsValidCheckoutUrl(bad), Is.False, "Expected rejection for: " + bad);
            }
        }

        [Test]
        public void Redactor_ScrubsKeysSecretsBase64PaddingAuthAndWebhookHeaders()
        {
            var pk = "pk_" + "live_" + "synthetic0123456789";
            var sk = "sk_" + "live_" + "syntheticBase64==";
            var rk = "rk_" + "live_" + "syntheticabcdef1234=";
            var wh = "wh" + "sec_" + "syntheticsecret5678==";

            var rawLog = "Authorization: HMAC-SHA256 " + pk + ":abc123== secret=" + sk + " payout=" + rk + " wh=" + wh
                + " sig=\"t=1700000000, v1=" + new string('b', 64) + "\"";
            var scrubbed = PaymosRedactor.Redact(rawLog);

            Assert.That(scrubbed.Contains(pk), Is.False);
            Assert.That(scrubbed.Contains(sk), Is.False);
            Assert.That(scrubbed.Contains("=="), Is.False);
            Assert.That(scrubbed.Contains(rk), Is.False);
            Assert.That(scrubbed.Contains(wh), Is.False);
            Assert.That(scrubbed.Contains("abc123"), Is.False);
            Assert.That(scrubbed.Contains(new string('b', 64)), Is.False);
            Assert.That(scrubbed.Contains(PaymosRedactor.RedactedPlaceholder), Is.True);

            var headers = PaymosRedactor.RedactHeaders(new Dictionary<string, string>
            {
                ["Authorization"] = "HMAC-SHA256 " + pk + ":sig==",
                ["X-Webhook-Signature"] = "t=1700000000,v1=" + new string('a', 64),
                ["X-Request-Timestamp"] = "1700000000"
            });
            Assert.That(headers["Authorization"], Is.EqualTo(PaymosRedactor.RedactedPlaceholder));
            Assert.That(headers["X-Webhook-Signature"], Is.EqualTo(PaymosRedactor.RedactedPlaceholder));
            Assert.That(headers["X-Request-Timestamp"], Is.EqualTo("1700000000"));
        }

        [Test]
        public void JsonParserAndSerializer_HandlesEscapesUnicodeAndDepthGuards()
        {
            var parsed = PaymosJson.ParseObject("{\"msg\":\"hello\\n\\\"world\\\" \\u0041\",\"n\":42,\"b\":true,\"z\":null}");
            Assert.That(parsed.GetOptionalString("msg"), Is.EqualTo("hello\n\"world\" A"));
            Assert.That(parsed.GetOptionalInt32("n"), Is.EqualTo(42));
            Assert.That(parsed.TryGetBoolean("b", out var bVal) && bVal, Is.True);
            Assert.That(parsed.GetOptionalString("z"), Is.Null);

            Assert.Throws<FormatException>(() => PaymosJson.Parse("{\"a\":01}"));
            Assert.Throws<FormatException>(() => PaymosJson.Parse("{\"a\":1} trailing"));
            Assert.Throws<FormatException>(() => PaymosJson.Parse("{\"a\":\"\n\"}"));

            var deep = new string('[', PaymosJson.MaxDepth + 5) + new string(']', PaymosJson.MaxDepth + 5);
            Assert.Throws<FormatException>(() => PaymosJson.Parse(deep));

            // Cyclic JSON graphs must fail with FormatException instead of StackOverflowException.
            var cyclicObj = new PaymosJsonObject();
            cyclicObj.Set("self", PaymosJsonValue.FromObject(cyclicObj));
            Assert.Throws<FormatException>(() => cyclicObj.ToJson());

            var cyclicArr = new PaymosJsonArray();
            cyclicArr.Add(PaymosJsonValue.FromArray(cyclicArr));
            Assert.Throws<FormatException>(() => cyclicArr.ToJson());
        }
    }
}
