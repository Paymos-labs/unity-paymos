using System;
using System.Collections.Generic;
using System.Text;

namespace Paymos.Unity
{
    /// <summary>
    /// Metadata for a canonical Paymos crypto settlement asset.
    /// </summary>
    public sealed class PaymosAssetInfo
    {
        /// <summary>Asset ticker symbol (e.g. <c>USDT</c>, <c>XAUT</c>).</summary>
        public string Symbol { get; }

        /// <summary>Human-readable asset name.</summary>
        public string DisplayName { get; }

        /// <summary>Asset category: <c>stablecoin</c> or <c>gold-backed</c>.</summary>
        public string Category { get; }

        /// <summary>Number of invoice decimal places for this asset.</summary>
        public int InvoiceDecimals { get; }

        /// <summary>Canonical mainnet deposit networks supporting this asset.</summary>
        public IReadOnlyList<string> DepositNetworks { get; }

        /// <summary>True if this asset is one of the 4 supported stablecoins.</summary>
        public bool IsStablecoin => string.Equals(Category, "stablecoin", StringComparison.Ordinal);

        /// <summary>True if this asset is gold-backed (<c>XAUT</c>).</summary>
        public bool IsGoldBacked => string.Equals(Category, "gold-backed", StringComparison.Ordinal);

        internal PaymosAssetInfo(
            string symbol,
            string displayName,
            string category,
            int invoiceDecimals,
            string[] depositNetworks)
        {
            Symbol = symbol;
            DisplayName = displayName;
            Category = category;
            InvoiceDecimals = invoiceDecimals;
            DepositNetworks = Array.AsReadOnly(depositNetworks);
        }
    }

    /// <summary>
    /// Metadata for a canonical Paymos mainnet blockchain network.
    /// </summary>
    public sealed class PaymosNetworkInfo
    {
        /// <summary>Canonical Merchant API network code (e.g. <c>TRC20</c>, <c>ERC20</c>, <c>NEAR</c>).</summary>
        public string Code { get; }

        /// <summary>Human-readable network name.</summary>
        public string DisplayName { get; }

        /// <summary>True if incoming deposits are supported on this network.</summary>
        public bool SupportsDeposits { get; }

        /// <summary>True if outgoing withdrawals are supported on this network (<c>NEAR</c> and <c>SUI</c> are deposit-only).</summary>
        public bool SupportsWithdrawals { get; }

        internal PaymosNetworkInfo(string code, string displayName, bool supportsDeposits, bool supportsWithdrawals)
        {
            Code = code;
            DisplayName = displayName;
            SupportsDeposits = supportsDeposits;
            SupportsWithdrawals = supportsWithdrawals;
        }
    }

    /// <summary>
    /// Canonical Paymos API constants, supported assets, networks, fiat currencies,
    /// invoice lifecycle statuses, and strict URL validators.
    /// </summary>
    public static class PaymosConstants
    {
        /// <summary>SDK identifier prefix used in the <c>User-Agent</c> header.</summary>
        public const string SdkName = "paymos-unity";

        /// <summary>Semantic version of the <c>io.paymos.unity</c> UPM package.</summary>
        public const string SdkVersion = "1.0.0";

        /// <summary>Default <c>User-Agent</c> header value.</summary>
        public const string DefaultUserAgent = SdkName + "/" + SdkVersion;

        /// <summary>
        /// Single shared Paymos Merchant API host used for BOTH Production and Sandbox.
        /// Production vs Sandbox is selected strictly by API key prefix
        /// (<c>pk_live_*</c> / <c>rk_live_*</c> vs <c>pk_test_*</c> / <c>rk_test_*</c>).
        /// </summary>
        public const string ApiBaseUrl = "https://api.paymos.io";

        /// <summary>Canonical hosted checkout host (<c>https://checkout.paymos.io/invoice/{id}</c>).</summary>
        public const string CheckoutHost = "checkout.paymos.io";

        /// <summary>Canonical short checkout host (<c>https://pay.paymos.io/i/{id}</c>).</summary>
        public const string ShortCheckoutHost = "pay.paymos.io";

        /// <summary>Canonical Paymos Merchant Dashboard origin.</summary>
        public const string DashboardUrl = "https://app.paymos.io";

        /// <summary>Canonical RFC 9457 error type documentation URI prefix.</summary>
        public const string ErrorTypeBaseUrl = "https://paymos.io/docs/errors/codes#";

        /// <summary>Authorization header name.</summary>
        public const string AuthorizationHeader = "Authorization";

        /// <summary>Canonical authorization scheme prefix (including trailing space).</summary>
        public const string AuthorizationSchemePrefix = "HMAC-SHA256 ";

        /// <summary>Request Unix timestamp header name.</summary>
        public const string RequestTimestampHeader = "X-Request-Timestamp";

        /// <summary>Webhook signature header name.</summary>
        public const string WebhookSignatureHeader = "X-Webhook-Signature";

        /// <summary>Default maximum retries for retryable requests per Paymos conformance contract.</summary>
        public const int DefaultMaxRetries = 2;

        /// <summary>Default base retry delay in milliseconds per Paymos conformance contract.</summary>
        public const int DefaultBaseRetryDelayMs = 150;

        /// <summary>Default pagination safety cap per Paymos conformance contract.</summary>
        public const int DefaultMaxPages = 100;

        /// <summary>Default maximum webhook event age in seconds (5 minutes).</summary>
        public const long DefaultWebhookMaxAgeSeconds = 300;

        /// <summary>Default maximum allowed webhook future clock skew in seconds (1 minute).</summary>
        public const long DefaultWebhookMaxFutureSkewSeconds = 60;

        private const int MaxUrlLength = 2048;

        private static readonly string[] SecretPrefixes =
        {
            "sk_" + "live_",
            "sk_" + "test_",
            "rk_" + "live_",
            "rk_" + "test_",
            "rs_" + "live_",
            "rs_" + "test_",
            "wh" + "sec_"
        };

        /// <summary>
        /// Canonical Paymos <c>InvoiceStatus</c> lifecycle string values (exact set of 9).
        /// </summary>
        public static class InvoiceStatus
        {
            /// <summary>Invoice created; waiting for payer to choose coin and network.</summary>
            public const string AwaitingClient = "awaiting_client";

            /// <summary>Payment address assigned; waiting for incoming on-chain funds.</summary>
            public const string AwaitingPayment = "awaiting_payment";

            /// <summary>Transaction detected on-chain; awaiting required confirmations.</summary>
            public const string Confirming = "confirming";

            /// <summary>Partial payment received while invoice window is still open.</summary>
            public const string UnderpaidWaiting = "underpaid_waiting";

            /// <summary>Invoice paid in full (final).</summary>
            public const string Paid = "paid";

            /// <summary>Invoice paid above the requested amount (final).</summary>
            public const string PaidOver = "paid_over";

            /// <summary>Invoice expired after receiving a partial payment (final).</summary>
            public const string Underpaid = "underpaid";

            /// <summary>Invoice expired with no settled payment (final).</summary>
            public const string Expired = "expired";

            /// <summary>Invoice cancelled before settlement (final).</summary>
            public const string Cancelled = "cancelled";

            private static readonly string[] AllArray =
            {
                AwaitingClient,
                AwaitingPayment,
                Confirming,
                UnderpaidWaiting,
                Paid,
                PaidOver,
                Underpaid,
                Expired,
                Cancelled
            };

            private static readonly HashSet<string> AllSet = new HashSet<string>(AllArray, StringComparer.Ordinal);

            private static readonly HashSet<string> FinalSet = new HashSet<string>(StringComparer.Ordinal)
            {
                Paid,
                PaidOver,
                Underpaid,
                Expired,
                Cancelled
            };

            /// <summary>Ordered read-only list of all 9 canonical <c>InvoiceStatus</c> values.</summary>
            public static IReadOnlyList<string> All { get; } = Array.AsReadOnly(AllArray);

            /// <summary>Returns <c>true</c> if <paramref name="status"/> is one of the 9 canonical values.</summary>
            public static bool IsValid(string status)
            {
                return !string.IsNullOrEmpty(status) && AllSet.Contains(status);
            }

            /// <summary>Returns <c>true</c> if <paramref name="status"/> is a terminal invoice status.</summary>
            public static bool IsFinal(string status)
            {
                return !string.IsNullOrEmpty(status) && FinalSet.Contains(status);
            }
        }

        /// <summary>
        /// Canonical Paymos <c>WithdrawalStatus</c> lifecycle string values (also used by refunds).
        /// </summary>
        public static class WithdrawalStatus
        {
            /// <summary>Withdrawal created and queued.</summary>
            public const string Created = "created";

            /// <summary>Withdrawal awaiting operator or risk review.</summary>
            public const string PendingReview = "pending_review";

            /// <summary>Withdrawal transaction signed for broadcast.</summary>
            public const string Signed = "signed";

            /// <summary>Withdrawal cancellation in progress.</summary>
            public const string Cancelling = "cancelling";

            /// <summary>Withdrawal confirmed on-chain (final).</summary>
            public const string Completed = "completed";

            /// <summary>Withdrawal failed (final).</summary>
            public const string Failed = "failed";

            /// <summary>Withdrawal cancelled (final).</summary>
            public const string Cancelled = "cancelled";

            private static readonly string[] AllArray =
            {
                Created,
                PendingReview,
                Signed,
                Cancelling,
                Completed,
                Failed,
                Cancelled
            };

            private static readonly HashSet<string> AllSet = new HashSet<string>(AllArray, StringComparer.Ordinal);

            /// <summary>Ordered read-only list of all 7 canonical withdrawal statuses.</summary>
            public static IReadOnlyList<string> All { get; } = Array.AsReadOnly(AllArray);

            /// <summary>Returns <c>true</c> if <paramref name="status"/> is a canonical withdrawal status.</summary>
            public static bool IsValid(string status)
            {
                return !string.IsNullOrEmpty(status) && AllSet.Contains(status);
            }
        }

        /// <summary>
        /// Canonical Paymos refund modes.
        /// </summary>
        public static class RefundMode
        {
            /// <summary>Refund the full settled invoice payment back to the original sender.</summary>
            public const string Full = "full";

            /// <summary>Refund only the overpaid delta back to the original sender.</summary>
            public const string Overpayment = "overpayment";

            /// <summary>Returns <c>true</c> if <paramref name="mode"/> is <c>full</c> or <c>overpayment</c>.</summary>
            public static bool IsValid(string mode)
            {
                return string.Equals(mode, Full, StringComparison.Ordinal)
                    || string.Equals(mode, Overpayment, StringComparison.Ordinal);
            }
        }

        /// <summary>
        /// Four supported Paymos stablecoins (2 invoice decimal places).
        /// </summary>
        public static IReadOnlyList<string> Stablecoins { get; } = Array.AsReadOnly(new[]
        {
            "USDT",
            "USDC",
            "USD1",
            "DAI"
        });

        /// <summary>
        /// Supported gold-backed settlement assets (6 invoice decimal places), kept distinct from stablecoins.
        /// </summary>
        public static IReadOnlyList<string> GoldBackedAssets { get; } = Array.AsReadOnly(new[]
        {
            "XAUT"
        });

        /// <summary>
        /// All 5 supported settlement assets (4 stablecoins and gold-backed <c>XAUT</c>) keyed by uppercase symbol.
        /// </summary>
        public static IReadOnlyDictionary<string, PaymosAssetInfo> Assets { get; } = CreateAssets();

        /// <summary>
        /// All 13 canonical mainnet deposit network codes.
        /// </summary>
        public static IReadOnlyList<string> DepositNetworks { get; } = Array.AsReadOnly(new[]
        {
            "TRC20",
            "ERC20",
            "BEP20",
            "POLYGON",
            "ARBITRUM",
            "OPTIMISM",
            "BASE",
            "TON",
            "AVAX",
            "SOL",
            "NEAR",
            "SUI",
            "PLASMA"
        });

        /// <summary>
        /// All 11 canonical mainnet withdrawal network codes (<c>NEAR</c> and <c>SUI</c> are deposit-only).
        /// </summary>
        public static IReadOnlyList<string> WithdrawalNetworks { get; } = Array.AsReadOnly(new[]
        {
            "TRC20",
            "ERC20",
            "BEP20",
            "POLYGON",
            "ARBITRUM",
            "OPTIMISM",
            "BASE",
            "TON",
            "AVAX",
            "SOL",
            "PLASMA"
        });

        /// <summary>
        /// Canonical metadata for all 13 Paymos mainnet networks keyed by uppercase code.
        /// </summary>
        public static IReadOnlyDictionary<string, PaymosNetworkInfo> Networks { get; } = CreateNetworks();

        /// <summary>
        /// Exact 45 supported ISO 4217 fiat invoicing currencies mapped to minor-unit decimal places
        /// (<c>0</c>: JPY, KRW, VND, CLP; <c>3</c>: BHD, KWD; <c>2</c>: remaining 39 currencies).
        /// </summary>
        public static IReadOnlyDictionary<string, int> FiatCurrencyMinorUnits { get; } = CreateFiatCurrencies();

        /// <summary>Returns <c>true</c> if <paramref name="network"/> is one of the 13 supported deposit networks.</summary>
        public static bool IsDepositNetwork(string network)
        {
            if (string.IsNullOrWhiteSpace(network))
            {
                return false;
            }
            return Networks.TryGetValue(network.Trim().ToUpperInvariant(), out var info) && info.SupportsDeposits;
        }

        /// <summary>Returns <c>true</c> if <paramref name="network"/> is one of the 11 supported withdrawal networks.</summary>
        public static bool IsWithdrawalNetwork(string network)
        {
            if (string.IsNullOrWhiteSpace(network))
            {
                return false;
            }
            return Networks.TryGetValue(network.Trim().ToUpperInvariant(), out var info) && info.SupportsWithdrawals;
        }

        /// <summary>Returns <c>true</c> if <paramref name="asset"/> is accepted for deposits on <paramref name="network"/>.</summary>
        public static bool IsAssetSupportedOnDepositNetwork(string asset, string network)
        {
            if (string.IsNullOrWhiteSpace(asset) || string.IsNullOrWhiteSpace(network))
            {
                return false;
            }
            if (!Assets.TryGetValue(asset.Trim().ToUpperInvariant(), out var info))
            {
                return false;
            }
            var normalizedNet = network.Trim().ToUpperInvariant();
            for (var i = 0; i < info.DepositNetworks.Count; i++)
            {
                if (string.Equals(info.DepositNetworks[i], normalizedNet, StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Returns <c>true</c> if <paramref name="currency"/> is one of the 45 supported ISO 4217 fiat currencies.</summary>
        public static bool IsSupportedFiatCurrency(string currency)
        {
            return !string.IsNullOrWhiteSpace(currency)
                && FiatCurrencyMinorUnits.ContainsKey(currency.Trim().ToUpperInvariant());
        }

        /// <summary>Gets minor-unit decimals for one of the 45 supported ISO 4217 fiat currencies.</summary>
        public static bool TryGetFiatMinorUnits(string currency, out int minorUnits)
        {
            minorUnits = 0;
            if (string.IsNullOrWhiteSpace(currency))
            {
                return false;
            }
            return FiatCurrencyMinorUnits.TryGetValue(currency.Trim().ToUpperInvariant(), out minorUnits);
        }

        /// <summary>Gets invoice decimal precision for any supported fiat currency or settlement crypto asset.</summary>
        public static bool TryGetCurrencyMinorUnits(string currency, out int minorUnits)
        {
            minorUnits = 0;
            if (string.IsNullOrWhiteSpace(currency))
            {
                return false;
            }
            var normalized = currency.Trim().ToUpperInvariant();
            if (FiatCurrencyMinorUnits.TryGetValue(normalized, out minorUnits))
            {
                return true;
            }
            if (Assets.TryGetValue(normalized, out var asset))
            {
                minorUnits = asset.InvoiceDecimals;
                return true;
            }
            return false;
        }

        /// <summary>
        /// Validates that <paramref name="url"/> is strictly a Paymos Hosted Checkout URL:
        /// <c>https://checkout.paymos.io/invoice/{id}</c> or <c>https://pay.paymos.io/i/{id}</c>.
        /// </summary>
        public static bool IsValidCheckoutUrl(string url)
        {
            return TryValidateCheckoutUrl(url, out _);
        }

        /// <summary>
        /// Strictly validates a Paymos Hosted Checkout URL and returns a safe error description on failure.
        /// </summary>
        public static bool TryValidateCheckoutUrl(string url, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(url))
            {
                error = "Checkout URL must not be empty.";
                return false;
            }
            if (url.Length > MaxUrlLength)
            {
                error = "Checkout URL exceeds maximum permitted length (2048 characters).";
                return false;
            }

            for (var i = 0; i < url.Length; i++)
            {
                var ch = url[i];
                if (ch < 0x21 || ch > 0x7E
                    || ch == '"' || ch == '\'' || ch == '<' || ch == '>'
                    || ch == '\\' || ch == '^' || ch == '`' || ch == '{'
                    || ch == '|' || ch == '}')
                {
                    error = "Checkout URL contains forbidden whitespace, control characters, or unsafe delimiters.";
                    return false;
                }
            }

            if (HasMalformedOrControlPercentEncoding(url))
            {
                error = "Checkout URL contains malformed or control-byte percent-encoding.";
                return false;
            }

            if (ContainsSecretPrefix(url))
            {
                error = "Checkout URL must not contain Paymos secret, payout, or webhook keys.";
                return false;
            }

            if (!url.StartsWith("https://", StringComparison.Ordinal))
            {
                error = "Checkout URL must use the lowercase https:// scheme.";
                return false;
            }

            var rest = url.Substring(8);
            if (rest.Length == 0)
            {
                error = "Checkout URL is missing a hostname.";
                return false;
            }

            var slashIdx = rest.IndexOf('/');
            var queryIdx = rest.IndexOf('?');
            var hashIdx = rest.IndexOf('#');

            var authEnd = rest.Length;
            if (slashIdx >= 0 && slashIdx < authEnd) authEnd = slashIdx;
            if (queryIdx >= 0 && queryIdx < authEnd) authEnd = queryIdx;
            if (hashIdx >= 0 && hashIdx < authEnd) authEnd = hashIdx;

            var authority = rest.Substring(0, authEnd);
            if (authority.IndexOf('@') >= 0)
            {
                error = "Checkout URL must not contain userinfo credentials.";
                return false;
            }

            var host = authority.ToLowerInvariant();
            string expectedPrefix;
            if (string.Equals(host, CheckoutHost, StringComparison.Ordinal))
            {
                expectedPrefix = "invoice";
            }
            else if (string.Equals(host, ShortCheckoutHost, StringComparison.Ordinal))
            {
                expectedPrefix = "i";
            }
            else
            {
                error = "Checkout URL host must be strictly checkout.paymos.io or pay.paymos.io.";
                return false;
            }

            if (slashIdx < 0 || slashIdx != authEnd)
            {
                error = "Checkout URL must include a canonical invoice path.";
                return false;
            }

            var afterHost = rest.Substring(authEnd);
            var pathEnd = afterHost.Length;
            var qInAfter = afterHost.IndexOf('?');
            var hInAfter = afterHost.IndexOf('#');
            if (qInAfter >= 0 && qInAfter < pathEnd) pathEnd = qInAfter;
            if (hInAfter >= 0 && hInAfter < pathEnd) pathEnd = hInAfter;

            var path = afterHost.Substring(0, pathEnd);
            if (HasDangerousPathPercentEncoding(path))
            {
                error = "Checkout URL path must not contain percent-encoded dots, slashes, or backslashes.";
                return false;
            }

            var segments = path.Substring(1).Split('/');
            if (segments.Length != 2)
            {
                error = "Checkout URL path must contain exactly two segments.";
                return false;
            }

            if (!string.Equals(segments[0], expectedPrefix, StringComparison.Ordinal))
            {
                error = "Checkout URL path prefix does not match host.";
                return false;
            }

            var idSegment = segments[1];
            if (idSegment.Length < 1 || idSegment.Length > 128)
            {
                error = "Checkout URL invoice identifier must be between 1 and 128 characters.";
                return false;
            }

            for (var i = 0; i < idSegment.Length; i++)
            {
                var ch = idSegment[i];
                var valid = (ch >= 'A' && ch <= 'Z')
                    || (ch >= 'a' && ch <= 'z')
                    || (ch >= '0' && ch <= '9')
                    || ch == '_'
                    || ch == '-';
                if (!valid)
                {
                    error = "Checkout URL invoice identifier must contain only ASCII letters, digits, underscores, or hyphens.";
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Strictly validates a Paymos Hosted Checkout URL and throws <see cref="ArgumentException"/> if invalid.
        /// </summary>
        public static string ValidateCheckoutUrl(string url)
        {
            if (!TryValidateCheckoutUrl(url, out var error))
            {
                throw new ArgumentException(error, nameof(url));
            }
            return url;
        }

        /// <summary>
        /// Validates and normalizes an HTTPS Paymos API base URL (strips trailing slash).
        /// Rejects non-HTTPS schemes, userinfo, query strings, fragments, and control characters.
        /// </summary>
        public static Uri ValidateApiBaseUrl(string baseUrl)
        {
            if (string.IsNullOrWhiteSpace(baseUrl))
            {
                throw new ArgumentException("API base URL must not be empty.", nameof(baseUrl));
            }

            var trimmed = baseUrl.Trim();
            if (trimmed.Length > MaxUrlLength)
            {
                throw new ArgumentException("API base URL exceeds maximum length.", nameof(baseUrl));
            }

            for (var i = 0; i < trimmed.Length; i++)
            {
                var ch = trimmed[i];
                if (ch < 0x21 || ch > 0x7E)
                {
                    throw new ArgumentException("API base URL contains invalid characters.", nameof(baseUrl));
                }
            }

            if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
            {
                throw new ArgumentException("API base URL must be an absolute URI.", nameof(baseUrl));
            }

            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException("API base URL must use HTTPS.", nameof(baseUrl));
            }

            if (HasAtSignInAuthority(trimmed) || !string.IsNullOrEmpty(uri.UserInfo))
            {
                throw new ArgumentException("API base URL must not contain userinfo credentials.", nameof(baseUrl));
            }

            if (!string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            {
                throw new ArgumentException("API base URL must not contain query or fragment components.", nameof(baseUrl));
            }

            if (!string.Equals(uri.AbsolutePath, "/", StringComparison.Ordinal))
            {
                throw new ArgumentException("API base URL must not contain a non-root path.", nameof(baseUrl));
            }

            if (string.IsNullOrEmpty(uri.Host))
            {
                throw new ArgumentException("API base URL must contain a valid host.", nameof(baseUrl));
            }

            var normalized = trimmed.TrimEnd('/');
            return new Uri(normalized, UriKind.Absolute);
        }

        internal static bool HasAtSignInAuthority(string url)
        {
            if (string.IsNullOrEmpty(url))
            {
                return false;
            }

            var schemeSep = url.IndexOf("://", StringComparison.Ordinal);
            if (schemeSep < 0)
            {
                return false;
            }

            var start = schemeSep + 3;
            var end = url.Length;
            var slash = url.IndexOf('/', start);
            var query = url.IndexOf('?', start);
            var hash = url.IndexOf('#', start);
            if (slash >= 0 && slash < end) end = slash;
            if (query >= 0 && query < end) end = query;
            if (hash >= 0 && hash < end) end = hash;

            for (var i = start; i < end; i++)
            {
                if (url[i] == '@')
                {
                    return true;
                }
            }

            return false;
        }

        internal static bool ContainsSecretPrefix(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return false;
            }

            var candidate = value.ToLowerInvariant();
            if (MatchesAnySecretPrefix(candidate))
            {
                return true;
            }

            // Decode up to 3 bounded passes to catch single/double percent-encoded secrets.
            for (var pass = 0; pass < 3; pass++)
            {
                var next = DecodeAsciiPercentOnce(candidate);
                if (MatchesAnySecretPrefix(next))
                {
                    return true;
                }
                if (string.Equals(next, candidate, StringComparison.Ordinal))
                {
                    break;
                }
                candidate = next;
            }

            return false;
        }

        private static bool MatchesAnySecretPrefix(string lower)
        {
            for (var i = 0; i < SecretPrefixes.Length; i++)
            {
                if (lower.IndexOf(SecretPrefixes[i], StringComparison.Ordinal) >= 0)
                {
                    return true;
                }
            }
            return false;
        }

        private static bool HasMalformedOrControlPercentEncoding(string value)
        {
            for (var i = 0; i < value.Length; i++)
            {
                if (value[i] != '%')
                {
                    continue;
                }
                if (i + 2 >= value.Length)
                {
                    return true;
                }
                var hi = HexValue(value[i + 1]);
                var lo = HexValue(value[i + 2]);
                if (hi < 0 || lo < 0)
                {
                    return true;
                }
                var code = (hi << 4) | lo;
                if (code <= 0x1F || code == 0x7F)
                {
                    return true;
                }
                i += 2;
            }
            return false;
        }

        private static bool HasDangerousPathPercentEncoding(string path)
        {
            for (var i = 0; i < path.Length; i++)
            {
                if (path[i] != '%' || i + 2 >= path.Length)
                {
                    continue;
                }
                var hi = HexValue(path[i + 1]);
                var lo = HexValue(path[i + 2]);
                if (hi < 0 || lo < 0)
                {
                    return true;
                }
                var code = (hi << 4) | lo;
                if (code == 0x2E || code == 0x2F || code == 0x5C)
                {
                    return true;
                }
                i += 2;
            }
            return false;
        }

        private static string DecodeAsciiPercentOnce(string lower)
        {
            if (lower.IndexOf('%') < 0)
            {
                return lower;
            }
            var sb = new StringBuilder(lower.Length);
            for (var i = 0; i < lower.Length; i++)
            {
                if (lower[i] == '%' && i + 2 < lower.Length)
                {
                    var hi = HexValue(lower[i + 1]);
                    var lo = HexValue(lower[i + 2]);
                    if (hi >= 0 && lo >= 0)
                    {
                        var code = (hi << 4) | lo;
                        if (code >= 0x20 && code <= 0x7E)
                        {
                            sb.Append(char.ToLowerInvariant((char)code));
                            i += 2;
                            continue;
                        }
                    }
                }
                sb.Append(lower[i]);
            }
            return sb.ToString();
        }

        private static int HexValue(char ch)
        {
            if (ch >= '0' && ch <= '9') return ch - '0';
            if (ch >= 'a' && ch <= 'f') return ch - 'a' + 10;
            if (ch >= 'A' && ch <= 'F') return ch - 'A' + 10;
            return -1;
        }

        private static IReadOnlyDictionary<string, PaymosAssetInfo> CreateAssets()
        {
            return new Dictionary<string, PaymosAssetInfo>(StringComparer.Ordinal)
            {
                ["USDT"] = new PaymosAssetInfo(
                    "USDT",
                    "Tether USD",
                    "stablecoin",
                    2,
                    new[] { "TRC20", "ERC20", "BEP20", "POLYGON", "ARBITRUM", "OPTIMISM", "TON", "AVAX", "SOL", "NEAR", "PLASMA" }),
                ["USDC"] = new PaymosAssetInfo(
                    "USDC",
                    "USD Coin",
                    "stablecoin",
                    2,
                    new[] { "ERC20", "BEP20", "POLYGON", "ARBITRUM", "OPTIMISM", "BASE", "AVAX", "SOL", "NEAR", "SUI" }),
                ["USD1"] = new PaymosAssetInfo(
                    "USD1",
                    "World Liberty Financial USD",
                    "stablecoin",
                    2,
                    new[] { "ERC20", "SOL" }),
                ["DAI"] = new PaymosAssetInfo(
                    "DAI",
                    "Dai",
                    "stablecoin",
                    2,
                    new[] { "ERC20" }),
                ["XAUT"] = new PaymosAssetInfo(
                    "XAUT",
                    "Tether Gold",
                    "gold-backed",
                    6,
                    new[] { "ERC20" })
            };
        }

        private static IReadOnlyDictionary<string, PaymosNetworkInfo> CreateNetworks()
        {
            return new Dictionary<string, PaymosNetworkInfo>(StringComparer.Ordinal)
            {
                ["TRC20"] = new PaymosNetworkInfo("TRC20", "Tron", true, true),
                ["ERC20"] = new PaymosNetworkInfo("ERC20", "Ethereum", true, true),
                ["BEP20"] = new PaymosNetworkInfo("BEP20", "BNB Smart Chain", true, true),
                ["POLYGON"] = new PaymosNetworkInfo("POLYGON", "Polygon", true, true),
                ["ARBITRUM"] = new PaymosNetworkInfo("ARBITRUM", "Arbitrum", true, true),
                ["OPTIMISM"] = new PaymosNetworkInfo("OPTIMISM", "Optimism", true, true),
                ["BASE"] = new PaymosNetworkInfo("BASE", "Base", true, true),
                ["TON"] = new PaymosNetworkInfo("TON", "TON", true, true),
                ["AVAX"] = new PaymosNetworkInfo("AVAX", "Avalanche", true, true),
                ["SOL"] = new PaymosNetworkInfo("SOL", "Solana", true, true),
                ["NEAR"] = new PaymosNetworkInfo("NEAR", "NEAR", true, false),
                ["SUI"] = new PaymosNetworkInfo("SUI", "Sui", true, false),
                ["PLASMA"] = new PaymosNetworkInfo("PLASMA", "Plasma", true, true)
            };
        }

        private static IReadOnlyDictionary<string, int> CreateFiatCurrencies()
        {
            return new Dictionary<string, int>(StringComparer.Ordinal)
            {
                // Zero-decimal currencies (4)
                ["JPY"] = 0,
                ["KRW"] = 0,
                ["VND"] = 0,
                ["CLP"] = 0,
                // Three-decimal currencies (2)
                ["BHD"] = 3,
                ["KWD"] = 3,
                // Two-decimal currencies (39)
                ["USD"] = 2,
                ["EUR"] = 2,
                ["GBP"] = 2,
                ["CHF"] = 2,
                ["CAD"] = 2,
                ["AUD"] = 2,
                ["NZD"] = 2,
                ["PLN"] = 2,
                ["CZK"] = 2,
                ["DKK"] = 2,
                ["SEK"] = 2,
                ["NOK"] = 2,
                ["HUF"] = 2,
                ["RUB"] = 2,
                ["UAH"] = 2,
                ["GEL"] = 2,
                ["CNY"] = 2,
                ["HKD"] = 2,
                ["INR"] = 2,
                ["IDR"] = 2,
                ["MYR"] = 2,
                ["PHP"] = 2,
                ["THB"] = 2,
                ["PKR"] = 2,
                ["SGD"] = 2,
                ["BRL"] = 2,
                ["MXN"] = 2,
                ["ARS"] = 2,
                ["TRY"] = 2,
                ["AED"] = 2,
                ["ILS"] = 2,
                ["NGN"] = 2,
                ["ZAR"] = 2,
                ["BDT"] = 2,
                ["BMD"] = 2,
                ["LKR"] = 2,
                ["MMK"] = 2,
                ["SAR"] = 2,
                ["TWD"] = 2
            };
        }
    }
}
