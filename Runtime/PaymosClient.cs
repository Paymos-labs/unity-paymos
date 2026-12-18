using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace Paymos.Unity
{
    /// <summary>
    /// Configuration options for <see cref="PaymosClient"/>.
    /// </summary>
    public sealed class PaymosClientOptions
    {
        /// <summary>Paymos API key (<c>pk_live_*</c>, <c>pk_test_*</c>, <c>rk_live_*</c>, or <c>rk_test_*</c>).</summary>
        public string ApiKey { get; set; }

        /// <summary>Paymos HMAC-SHA256 API signing secret (<c>sk_*</c> or <c>rs_*</c>).</summary>
        public string ApiSecret { get; set; }

        /// <summary>
        /// Single shared Paymos API base URL. Defaults to <c>https://api.paymos.io</c>.
        /// Must strictly use HTTPS.
        /// </summary>
        public string BaseUrl { get; set; } = PaymosConstants.ApiBaseUrl;

        /// <summary>Per-attempt HTTP timeout (default 30 seconds).</summary>
        public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);

        /// <summary>Maximum retry attempts for retryable responses (default 2).</summary>
        public int MaxRetries { get; set; } = PaymosConstants.DefaultMaxRetries;

        /// <summary>Base exponential backoff delay (default 150 ms).</summary>
        public TimeSpan BaseRetryDelay { get; set; } = TimeSpan.FromMilliseconds(PaymosConstants.DefaultBaseRetryDelayMs);

        /// <summary>User-Agent header value (default <c>paymos-unity/1.0.0</c>).</summary>
        public string UserAgent { get; set; } = PaymosConstants.DefaultUserAgent;

        /// <summary>Optional pluggable HTTPS transport (defaults to <c>UnityWebRequest</c> in Unity or <c>HttpClient</c> in standalone .NET).</summary>
        public IPaymosTransport Transport { get; set; }

        /// <summary>Optional UTC clock delegate for deterministic testing.</summary>
        public Func<DateTimeOffset> UtcNowProvider { get; set; }

        /// <summary>Optional async delay delegate for deterministic retry testing.</summary>
        public Func<TimeSpan, CancellationToken, Task> DelayProvider { get; set; }
    }

    /// <summary>
    /// Zero-dependency asynchronous Paymos Merchant API client for Unity Dedicated Servers
    /// and Unity Editor sandbox workflows.
    /// <para>
    /// SECURITY WARNING: NEVER embed live <c>pk_live_*</c>, <c>rk_live_*</c>, <c>sk_live_*</c>,
    /// <c>rs_live_*</c>, or <c>whsec_*</c> credentials inside shipped Unity client binaries
    /// (PC, mobile, console, or WebGL). This client is intended strictly for trusted headless
    /// Unity Dedicated Servers (Linux/Windows) and Unity Editor sandbox testing (<c>pk_test_*</c>).
    /// </para>
    /// </summary>
    public sealed class PaymosClient : IDisposable
    {
        private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(3600);

        private readonly string _apiKey;
        private readonly string _apiSecret;
        private readonly Uri _baseUri;
        private readonly IPaymosTransport _transport;
        private readonly bool _ownsTransport;
        private readonly int _maxRetries;
        private readonly TimeSpan _baseRetryDelay;
        private readonly string _userAgent;
        private readonly Func<DateTimeOffset> _utcNow;
        private readonly Func<TimeSpan, CancellationToken, Task> _delayAsync;

        /// <summary>
        /// Initializes a new <see cref="PaymosClient"/> with API credentials and default options.
        /// </summary>
        public PaymosClient(string apiKey, string apiSecret)
            : this(new PaymosClientOptions { ApiKey = apiKey, ApiSecret = apiSecret })
        {
        }

        /// <summary>
        /// Initializes a new <see cref="PaymosClient"/> with custom <see cref="PaymosClientOptions"/>.
        /// </summary>
        public PaymosClient(PaymosClientOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }
            if (string.IsNullOrWhiteSpace(options.ApiKey))
            {
                throw new ArgumentException("ApiKey must not be empty.", nameof(options));
            }
            if (string.IsNullOrWhiteSpace(options.ApiSecret))
            {
                throw new ArgumentException("ApiSecret must not be empty.", nameof(options));
            }
            if (options.MaxRetries < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "MaxRetries must be non-negative.");
            }
            if (options.BaseRetryDelay < TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "BaseRetryDelay must be non-negative.");
            }
            if (options.Timeout <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "Timeout must be positive.");
            }

            _apiKey = options.ApiKey;
            _apiSecret = options.ApiSecret;
            _baseUri = PaymosConstants.ValidateApiBaseUrl(options.BaseUrl ?? PaymosConstants.ApiBaseUrl);
            _maxRetries = options.MaxRetries;
            _baseRetryDelay = options.BaseRetryDelay;
            _userAgent = string.IsNullOrWhiteSpace(options.UserAgent)
                ? PaymosConstants.DefaultUserAgent
                : options.UserAgent.Trim();
            _utcNow = options.UtcNowProvider ?? (() => DateTimeOffset.UtcNow);
            _delayAsync = options.DelayProvider ?? ((delay, ct) => Task.Delay(delay, ct));

            if (options.Transport != null)
            {
                _transport = options.Transport;
                _ownsTransport = false;
            }
            else
            {
#if UNITY_2020_1_OR_NEWER
                _transport = new PaymosUnityWebRequestTransport(options.Timeout);
#else
                _transport = new PaymosHttpClientTransport(options.Timeout);
#endif
                _ownsTransport = true;
            }
        }

        /// <summary>Returns current Paymos server time (<c>GET /v1/time</c>).</summary>
        public async Task<PaymosServerTime> GetServerTimeAsync(CancellationToken cancellationToken = default)
        {
            var json = await SendJsonObjectAsync("GET", "/v1/time", string.Empty, string.Empty, cancellationToken)
                .ConfigureAwait(false);
            return PaymosServerTime.FromJson(json);
        }

        /// <summary>Creates a hosted checkout invoice (<c>POST /v1/invoices</c>).</summary>
        public async Task<PaymosInvoice> CreateInvoiceAsync(
            PaymosCreateInvoiceRequest request,
            CancellationToken cancellationToken = default)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            var json = await SendJsonObjectAsync(
                "POST",
                "/v1/invoices",
                string.Empty,
                request.ToJsonObject().ToJson(),
                cancellationToken).ConfigureAwait(false);
            return PaymosInvoice.FromJson(json);
        }

        /// <summary>Retrieves a single invoice by identifier (<c>GET /v1/invoices/{id}</c>).</summary>
        public async Task<PaymosInvoice> GetInvoiceAsync(string invoiceId, CancellationToken cancellationToken = default)
        {
            var path = "/v1/invoices/" + PaymosSigner.EncodePathSegment(invoiceId);
            var json = await SendJsonObjectAsync("GET", path, string.Empty, string.Empty, cancellationToken)
                .ConfigureAwait(false);
            return PaymosInvoice.FromJson(json);
        }

        /// <summary>Lists invoices with keyset pagination (<c>GET /v1/invoices</c>).</summary>
        public async Task<PaymosPage<PaymosInvoiceListItem>> ListInvoicesAsync(
            PaymosInvoiceListOptions options = null,
            CancellationToken cancellationToken = default)
        {
            var query = options == null ? string.Empty : options.ToQueryString();
            var json = await SendJsonObjectAsync("GET", "/v1/invoices", query, string.Empty, cancellationToken)
                .ConfigureAwait(false);
            return PaymosPage<PaymosInvoiceListItem>.FromJson(json, PaymosInvoiceListItem.FromJson);
        }

        /// <summary>
        /// Cancels an open invoice (<c>POST /v1/invoices/{id}/cancel</c>).
        /// </summary>
        public async Task<PaymosInvoice> CancelInvoiceAsync(
            string invoiceId,
            string reason,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(reason) || reason.Length > 500)
            {
                throw new ArgumentException("Cancellation reason must contain 1 to 500 characters.", nameof(reason));
            }

            var path = "/v1/invoices/" + PaymosSigner.EncodePathSegment(invoiceId) + "/cancel";
            var payload = new PaymosJsonObject();
            payload.Set("reason", PaymosJsonValue.FromString(reason));

            var json = await SendJsonObjectAsync("POST", path, string.Empty, payload.ToJson(), cancellationToken)
                .ConfigureAwait(false);
            return PaymosInvoice.FromJson(json);
        }

        /// <summary>Confirms currency and network for an invoice (<c>POST /v1/invoices/{id}/confirm-payment</c>).</summary>
        public async Task<PaymosInvoice> ConfirmInvoicePaymentAsync(
            string invoiceId,
            string currency,
            string network,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(currency))
                throw new ArgumentException("Currency must not be empty.", nameof(currency));
            if (string.IsNullOrWhiteSpace(network))
                throw new ArgumentException("Network must not be empty.", nameof(network));

            var path = "/v1/invoices/" + PaymosSigner.EncodePathSegment(invoiceId) + "/confirm-payment";
            var payload = new PaymosJsonObject();
            payload.Set("currency", PaymosJsonValue.FromString(currency));
            payload.Set("network", PaymosJsonValue.FromString(network));

            var json = await SendJsonObjectAsync("POST", path, string.Empty, payload.ToJson(), cancellationToken)
                .ConfigureAwait(false);
            return PaymosInvoice.FromJson(json);
        }

        /// <summary>
        /// Simulates an invoice payment in Sandbox (<c>POST /v1/sandbox/invoices/{id}/simulate-payment</c>).
        /// Valid stages: <c>paid</c>, <c>overpaid</c>, <c>underpay</c>, <c>cancel</c>, <c>paid_late</c>.
        /// </summary>
        public async Task<PaymosInvoice> SimulateInvoicePaymentAsync(
            string invoiceId,
            string stage,
            CancellationToken cancellationToken = default)
        {
            if (!string.Equals(stage, "paid", StringComparison.Ordinal)
                && !string.Equals(stage, "overpaid", StringComparison.Ordinal)
                && !string.Equals(stage, "underpay", StringComparison.Ordinal)
                && !string.Equals(stage, "cancel", StringComparison.Ordinal)
                && !string.Equals(stage, "paid_late", StringComparison.Ordinal))
            {
                throw new ArgumentException("Invalid invoice simulation stage.", nameof(stage));
            }

            var path = "/v1/sandbox/invoices/" + PaymosSigner.EncodePathSegment(invoiceId) + "/simulate-payment";
            var payload = new PaymosJsonObject();
            payload.Set("stage", PaymosJsonValue.FromString(stage));

            var json = await SendJsonObjectAsync("POST", path, string.Empty, payload.ToJson(), cancellationToken)
                .ConfigureAwait(false);
            return PaymosInvoice.FromJson(json);
        }

        /// <summary>Creates or retrieves an idempotent customer payment channel (<c>POST /v1/payment-channels</c>).</summary>
        public async Task<PaymosPaymentChannel> CreatePaymentChannelAsync(
            PaymosCreatePaymentChannelRequest request,
            CancellationToken cancellationToken = default)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            var json = await SendJsonObjectAsync(
                "POST",
                "/v1/payment-channels",
                string.Empty,
                request.ToJsonObject().ToJson(),
                cancellationToken).ConfigureAwait(false);
            return PaymosPaymentChannel.FromJson(json);
        }

        /// <summary>Retrieves a payment channel by identifier (<c>GET /v1/payment-channels/{id}</c>).</summary>
        public async Task<PaymosPaymentChannel> GetPaymentChannelAsync(
            string channelId,
            CancellationToken cancellationToken = default)
        {
            var path = "/v1/payment-channels/" + PaymosSigner.EncodePathSegment(channelId);
            var json = await SendJsonObjectAsync("GET", path, string.Empty, string.Empty, cancellationToken)
                .ConfigureAwait(false);
            return PaymosPaymentChannel.FromJson(json);
        }

        /// <summary>Lists payment channels with keyset pagination (<c>GET /v1/payment-channels</c>).</summary>
        public async Task<PaymosPage<PaymosPaymentChannel>> ListPaymentChannelsAsync(
            PaymosPaymentChannelListOptions options = null,
            CancellationToken cancellationToken = default)
        {
            var query = options == null ? string.Empty : options.ToQueryString();
            var json = await SendJsonObjectAsync("GET", "/v1/payment-channels", query, string.Empty, cancellationToken)
                .ConfigureAwait(false);
            return PaymosPage<PaymosPaymentChannel>.FromJson(json, PaymosPaymentChannel.FromJson);
        }

        /// <summary>Blocks a payment channel from accepting new deposits (<c>POST /v1/payment-channels/{id}/block</c>).</summary>
        public async Task<PaymosPaymentChannel> BlockPaymentChannelAsync(
            string channelId,
            CancellationToken cancellationToken = default)
        {
            var path = "/v1/payment-channels/" + PaymosSigner.EncodePathSegment(channelId) + "/block";
            var json = await SendJsonObjectAsync("POST", path, string.Empty, string.Empty, cancellationToken)
                .ConfigureAwait(false);
            return PaymosPaymentChannel.FromJson(json);
        }

        /// <summary>Unblocks a previously blocked payment channel (<c>POST /v1/payment-channels/{id}/unblock</c>).</summary>
        public async Task<PaymosPaymentChannel> UnblockPaymentChannelAsync(
            string channelId,
            CancellationToken cancellationToken = default)
        {
            var path = "/v1/payment-channels/" + PaymosSigner.EncodePathSegment(channelId) + "/unblock";
            var json = await SendJsonObjectAsync("POST", path, string.Empty, string.Empty, cancellationToken)
                .ConfigureAwait(false);
            return PaymosPaymentChannel.FromJson(json);
        }

        /// <summary>Simulates a payment channel deposit in Sandbox (<c>POST /v1/sandbox/payment-channels/{id}/simulate-deposit</c>).</summary>
        public async Task<PaymosPaymentChannelDeposit> SimulatePaymentChannelDepositAsync(
            string channelId,
            PaymosSimulateDepositRequest request,
            CancellationToken cancellationToken = default)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            var path = "/v1/sandbox/payment-channels/" + PaymosSigner.EncodePathSegment(channelId) + "/simulate-deposit";
            var json = await SendJsonObjectAsync("POST", path, string.Empty, request.ToJsonObject().ToJson(), cancellationToken)
                .ConfigureAwait(false);
            return PaymosPaymentChannelDeposit.FromJson(json);
        }

        /// <summary>Reads one page of the continuous confirmed deposit feed (<c>GET /v1/payment-channel-deposits</c>).</summary>
        public async Task<PaymosPaymentChannelDepositFeedPage> ReadPaymentChannelDepositsAsync(
            PaymosPaymentChannelDepositFeedOptions options = null,
            CancellationToken cancellationToken = default)
        {
            var query = options == null ? string.Empty : options.ToQueryString();
            var json = await SendJsonObjectAsync("GET", "/v1/payment-channel-deposits", query, string.Empty, cancellationToken)
                .ConfigureAwait(false);
            return PaymosPaymentChannelDepositFeedPage.FromJson(json);
        }

        /// <summary>Retrieves a payment channel deposit by identifier (<c>GET /v1/payment-channel-deposits/{id}</c>).</summary>
        public async Task<PaymosPaymentChannelDeposit> GetPaymentChannelDepositAsync(
            string depositId,
            CancellationToken cancellationToken = default)
        {
            var path = "/v1/payment-channel-deposits/" + PaymosSigner.EncodePathSegment(depositId);
            var json = await SendJsonObjectAsync("GET", path, string.Empty, string.Empty, cancellationToken)
                .ConfigureAwait(false);
            return PaymosPaymentChannelDeposit.FromJson(json);
        }

        /// <summary>Creates a full or overpayment refund (<c>POST /v1/refunds</c>).</summary>
        public async Task<PaymosRefund> CreateRefundAsync(
            PaymosCreateRefundRequest request,
            CancellationToken cancellationToken = default)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            var json = await SendJsonObjectAsync(
                "POST",
                "/v1/refunds",
                string.Empty,
                request.ToJsonObject().ToJson(),
                cancellationToken).ConfigureAwait(false);
            return PaymosRefund.FromJson(json);
        }

        /// <summary>Retrieves a refund by its withdrawal identifier (<c>GET /v1/refunds/{id}</c>).</summary>
        public async Task<PaymosRefund> GetRefundAsync(
            string refundId,
            CancellationToken cancellationToken = default)
        {
            var path = "/v1/refunds/" + PaymosSigner.EncodePathSegment(refundId);
            var json = await SendJsonObjectAsync("GET", path, string.Empty, string.Empty, cancellationToken)
                .ConfigureAwait(false);
            return PaymosRefund.FromJson(json);
        }

        /// <summary>Lists refunds with keyset pagination (<c>GET /v1/refunds</c>).</summary>
        public async Task<PaymosPage<PaymosRefund>> ListRefundsAsync(
            PaymosRefundListOptions options = null,
            CancellationToken cancellationToken = default)
        {
            var query = options == null ? string.Empty : options.ToQueryString();
            var json = await SendJsonObjectAsync("GET", "/v1/refunds", query, string.Empty, cancellationToken)
                .ConfigureAwait(false);
            return PaymosPage<PaymosRefund>.FromJson(json, PaymosRefund.FromJson);
        }

        /// <summary>
        /// Simulates a refund terminal state in Sandbox (<c>POST /v1/sandbox/refunds/{id}/simulate</c>).
        /// Valid statuses: <c>completed</c>, <c>failed</c>, <c>cancelled</c>.
        /// </summary>
        public async Task<PaymosRefund> SimulateRefundAsync(
            string refundId,
            string status,
            CancellationToken cancellationToken = default)
        {
            if (!string.Equals(status, "completed", StringComparison.Ordinal)
                && !string.Equals(status, "failed", StringComparison.Ordinal)
                && !string.Equals(status, "cancelled", StringComparison.Ordinal))
            {
                throw new ArgumentException("Refund simulation status must be 'completed', 'failed', or 'cancelled'.", nameof(status));
            }

            var path = "/v1/sandbox/refunds/" + PaymosSigner.EncodePathSegment(refundId) + "/simulate";
            var payload = new PaymosJsonObject();
            payload.Set("status", PaymosJsonValue.FromString(status));

            var json = await SendJsonObjectAsync("POST", path, string.Empty, payload.ToJson(), cancellationToken)
                .ConfigureAwait(false);
            return PaymosRefund.FromJson(json);
        }

        /// <summary>Creates a withdrawal (<c>POST /v1/withdrawals</c>; requires payout key <c>rk_*</c>).</summary>
        public async Task<PaymosWithdrawal> CreateWithdrawalAsync(
            PaymosCreateWithdrawalRequest request,
            CancellationToken cancellationToken = default)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            var json = await SendJsonObjectAsync(
                "POST",
                "/v1/withdrawals",
                string.Empty,
                request.ToJsonObject().ToJson(),
                cancellationToken).ConfigureAwait(false);
            return PaymosWithdrawal.FromJson(json);
        }

        /// <summary>Retrieves a withdrawal by identifier (<c>GET /v1/withdrawals/{id}</c>).</summary>
        public async Task<PaymosWithdrawal> GetWithdrawalAsync(
            string withdrawalId,
            CancellationToken cancellationToken = default)
        {
            var path = "/v1/withdrawals/" + PaymosSigner.EncodePathSegment(withdrawalId);
            var json = await SendJsonObjectAsync("GET", path, string.Empty, string.Empty, cancellationToken)
                .ConfigureAwait(false);
            return PaymosWithdrawal.FromJson(json);
        }

        /// <summary>Lists withdrawals with keyset pagination (<c>GET /v1/withdrawals</c>).</summary>
        public async Task<PaymosPage<PaymosWithdrawal>> ListWithdrawalsAsync(
            PaymosWithdrawalListOptions options = null,
            CancellationToken cancellationToken = default)
        {
            var query = options == null ? string.Empty : options.ToQueryString();
            var json = await SendJsonObjectAsync("GET", "/v1/withdrawals", query, string.Empty, cancellationToken)
                .ConfigureAwait(false);
            return PaymosPage<PaymosWithdrawal>.FromJson(json, PaymosWithdrawal.FromJson);
        }

        /// <summary>Cancels a queued withdrawal (<c>POST /v1/withdrawals/{id}/cancel</c>).</summary>
        public async Task<PaymosWithdrawal> CancelWithdrawalAsync(
            string withdrawalId,
            string reason,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(reason) || reason.Length > 500)
            {
                throw new ArgumentException("Cancellation reason must contain 1 to 500 characters.", nameof(reason));
            }

            var path = "/v1/withdrawals/" + PaymosSigner.EncodePathSegment(withdrawalId) + "/cancel";
            var payload = new PaymosJsonObject();
            payload.Set("reason", PaymosJsonValue.FromString(reason));

            var json = await SendJsonObjectAsync("POST", path, string.Empty, payload.ToJson(), cancellationToken)
                .ConfigureAwait(false);
            return PaymosWithdrawal.FromJson(json);
        }

        /// <summary>Simulates withdrawal completion in Sandbox (<c>POST /v1/sandbox/withdrawals/{id}/simulate-completion</c>).</summary>
        public async Task<PaymosWithdrawal> SimulateWithdrawalCompletionAsync(
            string withdrawalId,
            CancellationToken cancellationToken = default)
        {
            var path = "/v1/sandbox/withdrawals/" + PaymosSigner.EncodePathSegment(withdrawalId) + "/simulate-completion";
            var json = await SendJsonObjectAsync("POST", path, string.Empty, string.Empty, cancellationToken)
                .ConfigureAwait(false);
            return PaymosWithdrawal.FromJson(json);
        }

        /// <summary>Retrieves merchant ledger balances (<c>GET /v1/balances</c>; requires payout key <c>rk_*</c>).</summary>
        public async Task<IReadOnlyList<PaymosBalance>> GetBalancesAsync(CancellationToken cancellationToken = default)
        {
            var raw = await SendRawAsync("GET", "/v1/balances", string.Empty, string.Empty, cancellationToken)
                .ConfigureAwait(false);
            PaymosJsonArray arr;
            try
            {
                arr = PaymosJson.ParseArray(raw);
            }
            catch (FormatException ex)
            {
                throw new PaymosException("Paymos API returned invalid balances JSON.", "invalid_response", ex);
            }

            var list = new List<PaymosBalance>(arr.Count);
            for (var i = 0; i < arr.Count; i++)
            {
                var itemObj = arr[i].AsObject();
                if (itemObj == null)
                {
                    throw new PaymosException("Balance item must be a JSON object.", "invalid_response");
                }
                list.Add(PaymosBalance.FromJson(itemObj));
            }
            return Array.AsReadOnly(list.ToArray());
        }

        /// <summary>
        /// Safely collects pages from any keyset-paginated list endpoint up to <paramref name="maxPages"/>
        /// (default 100) and rejects repeated cursors to prevent infinite pagination loops.
        /// </summary>
        public static async Task<IReadOnlyList<TItem>> CollectAllPagesAsync<TItem>(
            Func<string, CancellationToken, Task<PaymosPage<TItem>>> fetchPage,
            string initialCursor = null,
            int maxPages = PaymosConstants.DefaultMaxPages,
            CancellationToken cancellationToken = default)
        {
            if (fetchPage == null) throw new ArgumentNullException(nameof(fetchPage));
            if (maxPages < 1) throw new ArgumentOutOfRangeException(nameof(maxPages), "maxPages must be at least 1.");

            var results = new List<TItem>();
            var seenCursors = new HashSet<string>(StringComparer.Ordinal);
            var cursor = initialCursor;
            if (!string.IsNullOrEmpty(cursor))
            {
                seenCursors.Add(cursor);
            }

            for (var pageNumber = 0; pageNumber < maxPages; pageNumber++)
            {
#if UNITY_2020_1_OR_NEWER
                var page = await fetchPage(cursor, cancellationToken);
#else
                var page = await fetchPage(cursor, cancellationToken).ConfigureAwait(false);
#endif
                if (page == null)
                {
                    break;
                }
                for (var i = 0; i < page.Items.Count; i++)
                {
                    results.Add(page.Items[i]);
                }

                if (string.IsNullOrEmpty(page.NextCursor))
                {
                    break;
                }
                if (!seenCursors.Add(page.NextCursor))
                {
                    throw new PaymosException("Paymos API returned the same pagination cursor twice.", "repeated_cursor");
                }
                cursor = page.NextCursor;
            }

            return Array.AsReadOnly(results.ToArray());
        }

        /// <summary>Disposes owned HTTP transport resources.</summary>
        public void Dispose()
        {
            if (_ownsTransport)
            {
                _transport.Dispose();
            }
        }

        private async Task<PaymosJsonObject> SendJsonObjectAsync(
            string method,
            string path,
            string query,
            string body,
            CancellationToken cancellationToken)
        {
            var raw = await SendRawAsync(method, path, query, body, cancellationToken).ConfigureAwait(false);
            try
            {
                return PaymosJson.ParseObject(raw);
            }
            catch (FormatException ex)
            {
                throw new PaymosException("Paymos API returned invalid JSON object.", "invalid_response", ex);
            }
        }

        private async Task<string> SendRawAsync(
            string method,
            string path,
            string query,
            string body,
            CancellationToken cancellationToken)
        {
            var upperMethod = method.ToUpperInvariant();
            var fullUrl = _baseUri.AbsoluteUri.TrimEnd('/') + path + query;

            for (var attempt = 0; attempt <= _maxRetries; attempt++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var timestamp = _utcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
                var authHeader = PaymosSigner.BuildAuthorizationHeader(
                    _apiKey,
                    _apiSecret,
                    timestamp,
                    upperMethod,
                    path,
                    query,
                    body);

                var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    [PaymosConstants.AuthorizationHeader] = authHeader,
                    [PaymosConstants.RequestTimestampHeader] = timestamp,
                    ["Accept"] = "application/json",
                    ["User-Agent"] = _userAgent
                };

                var request = new PaymosHttpRequest(upperMethod, fullUrl, headers, body);

                PaymosHttpResponse response;
                try
                {
#if UNITY_2020_1_OR_NEWER
                    response = await _transport.SendAsync(request, cancellationToken);
#else
                    response = await _transport.SendAsync(request, cancellationToken).ConfigureAwait(false);
#endif
                }
                catch (PaymosTransportException ex) when (
                    attempt < _maxRetries
                    && IsSafeMethod(upperMethod)
                    && !string.Equals(ex.ErrorCode, "redirect_rejected", StringComparison.Ordinal)
                    && !string.Equals(ex.ErrorCode, "insecure_scheme", StringComparison.Ordinal)
                    && !string.Equals(ex.ErrorCode, "invalid_url", StringComparison.Ordinal))
                {
#if UNITY_2020_1_OR_NEWER
                    await _delayAsync(ComputeBackoff(attempt), cancellationToken);
#else
                    await _delayAsync(ComputeBackoff(attempt), cancellationToken).ConfigureAwait(false);
#endif
                    continue;
                }

                if (response.StatusCode >= 300 && response.StatusCode <= 399)
                {
                    throw new PaymosTransportException(
                        "Paymos API rejected redirect response (HTTP 3xx).",
                        response.StatusCode,
                        "redirect_rejected");
                }

                var retryAfter = ParseRetryAfter(response.Headers, _utcNow());
                if (attempt < _maxRetries && ShouldRetryStatus(upperMethod, response.StatusCode))
                {
                    var delay = retryAfter ?? ComputeBackoff(attempt);
#if UNITY_2020_1_OR_NEWER
                    await _delayAsync(delay, cancellationToken);
#else
                    await _delayAsync(delay, cancellationToken).ConfigureAwait(false);
#endif
                    continue;
                }

                if (response.StatusCode < 200 || response.StatusCode >= 300)
                {
                    throw new PaymosApiException(response.StatusCode, response.Body, response.Headers, retryAfter);
                }

                if (string.IsNullOrEmpty(response.Body))
                {
                    throw new PaymosException("Paymos API returned an empty response body.", "empty_response");
                }

                return response.Body;
            }

            throw new PaymosException("Unreachable retry loop termination.", "internal_error");
        }

        private TimeSpan ComputeBackoff(int attempt)
        {
            if (_baseRetryDelay <= TimeSpan.Zero)
            {
                return TimeSpan.Zero;
            }

            var cappedAttempt = attempt < 0 ? 0 : (attempt > 30 ? 30 : attempt);
            var ms = _baseRetryDelay.TotalMilliseconds * Math.Pow(2, cappedAttempt);
            if (double.IsNaN(ms) || double.IsInfinity(ms) || ms >= MaxRetryDelay.TotalMilliseconds)
            {
                return MaxRetryDelay;
            }
            return TimeSpan.FromMilliseconds(ms);
        }

        private static bool IsSafeMethod(string upperMethod)
        {
            return string.Equals(upperMethod, "GET", StringComparison.Ordinal)
                || string.Equals(upperMethod, "HEAD", StringComparison.Ordinal)
                || string.Equals(upperMethod, "OPTIONS", StringComparison.Ordinal);
        }

        private static bool ShouldRetryStatus(string upperMethod, int statusCode)
        {
            if (statusCode == 429)
            {
                return IsSafeMethod(upperMethod) || string.Equals(upperMethod, "POST", StringComparison.Ordinal);
            }
            if (statusCode >= 500)
            {
                return IsSafeMethod(upperMethod);
            }
            return false;
        }

        private static TimeSpan? ParseRetryAfter(
            IReadOnlyDictionary<string, string> headers,
            DateTimeOffset utcNow)
        {
            if (headers == null || !headers.TryGetValue("Retry-After", out var raw) || string.IsNullOrWhiteSpace(raw))
            {
                return null;
            }

            var trimmed = raw.Trim();
            if (long.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds))
            {
                if (seconds <= 0) return TimeSpan.Zero;
                return seconds >= (long)MaxRetryDelay.TotalSeconds ? MaxRetryDelay : TimeSpan.FromSeconds(seconds);
            }
            if (DateTimeOffset.TryParse(
                trimmed,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var date))
            {
                var delta = date - utcNow;
                if (delta <= TimeSpan.Zero) return TimeSpan.Zero;
                return delta > MaxRetryDelay ? MaxRetryDelay : delta;
            }
            return null;
        }
    }
}
