using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;

namespace Paymos.Unity
{
    /// <summary>
    /// Verified and parsed Paymos webhook event envelope.
    /// </summary>
    public sealed class PaymosWebhookEvent
    {
        /// <summary>Unique webhook event identifier (idempotency key).</summary>
        public string EventId { get; }

        /// <summary>Canonical event type (e.g. <c>invoice.paid</c>, <c>withdrawal.completed</c>, <c>payment_channel.deposit.confirmed</c>).</summary>
        public string EventType { get; }

        /// <summary>Event schema version (>= 1).</summary>
        public int Version { get; }

        /// <summary>Unix timestamp (seconds) when the event occurred.</summary>
        public long OccurredAt { get; }

        /// <summary>Structured JSON object for the event <c>data</c> payload.</summary>
        public PaymosJsonObject Data { get; }

        /// <summary>Exact verified UTF-8 raw JSON payload string.</summary>
        public string RawBody { get; }

        internal PaymosWebhookEvent(
            string eventId,
            string eventType,
            int version,
            long occurredAt,
            PaymosJsonObject data,
            string rawBody)
        {
            EventId = eventId;
            EventType = eventType;
            Version = version;
            OccurredAt = occurredAt;
            Data = data;
            RawBody = rawBody;
        }
    }

    /// <summary>
    /// Fail-closed verifier for Paymos <c>X-Webhook-Signature</c> headers.
    /// <para>
    /// Validates header grammar (<c>t=&lt;unix&gt;,v1=&lt;64-lower-hex&gt;[,v1=...]</c>),
    /// enforces replay and future clock-skew windows, computes HMAC-SHA256 over
    /// <c>{t}.{raw_utf8_body}</c> with constant-time comparison, and supports zero-downtime
    /// secret rotation via <c>previousSecret</c>.
    /// </para>
    /// <para>
    /// SECURITY: Run webhook verification exclusively on a trusted backend or Unity Dedicated Server.
    /// Never ship <c>whsec_*</c> signing secrets in Unity client builds.
    /// </para>
    /// </summary>
    public sealed class PaymosWebhookVerifier
    {
        private static readonly long MaxRepresentableUnixSeconds = DateTimeOffset.MaxValue.ToUnixTimeSeconds();
        private const int MaxSignatureHeaderLength = 4096;
        private const int MaxV1SignatureCount = 16;

        private readonly byte[] _primarySecretBytes;
        private readonly byte[] _previousSecretBytes;
        private readonly long _maxAgeSeconds;
        private readonly long _maxFutureSkewSeconds;

        /// <summary>
        /// Initializes a fail-closed Paymos webhook verifier.
        /// </summary>
        /// <param name="secret">Active webhook signing secret (<c>whsec_*</c>).</param>
        /// <param name="previousSecret">Optional previous signing secret accepted during rotation.</param>
        /// <param name="maxAgeSeconds">Maximum allowed event age in seconds (default <c>300</c>).</param>
        /// <param name="maxFutureSkewSeconds">Maximum allowed future clock skew in seconds (default <c>60</c>).</param>
        public PaymosWebhookVerifier(
            string secret,
            string previousSecret = null,
            long maxAgeSeconds = PaymosConstants.DefaultWebhookMaxAgeSeconds,
            long maxFutureSkewSeconds = PaymosConstants.DefaultWebhookMaxFutureSkewSeconds)
        {
            if (string.IsNullOrWhiteSpace(secret))
            {
                throw new ArgumentException("Webhook secret must not be empty.", nameof(secret));
            }
            if (previousSecret != null && string.IsNullOrWhiteSpace(previousSecret))
            {
                throw new ArgumentException("Previous webhook secret must be null or non-whitespace.", nameof(previousSecret));
            }
            if (maxAgeSeconds < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxAgeSeconds), "Maximum age must be non-negative.");
            }
            if (maxFutureSkewSeconds < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxFutureSkewSeconds), "Maximum future skew must be non-negative.");
            }

            _primarySecretBytes = Encoding.UTF8.GetBytes(secret);
            _previousSecretBytes = previousSecret != null ? Encoding.UTF8.GetBytes(previousSecret) : null;
            _maxAgeSeconds = maxAgeSeconds;
            _maxFutureSkewSeconds = maxFutureSkewSeconds;
        }

        /// <summary>
        /// Returns <c>true</c> if the <c>X-Webhook-Signature</c> header is valid for <paramref name="rawBody"/>;
        /// otherwise returns <c>false</c> (fail-closed).
        /// </summary>
        public bool Verify(string signatureHeader, byte[] rawBody, DateTimeOffset? now = null)
        {
            try
            {
                AssertValid(signatureHeader, rawBody, now);
                return true;
            }
            catch (PaymosWebhookException)
            {
                return false;
            }
        }

        /// <summary>
        /// Returns <c>true</c> if the <c>X-Webhook-Signature</c> header is valid for UTF-8 <paramref name="rawBody"/>;
        /// otherwise returns <c>false</c> (fail-closed).
        /// </summary>
        public bool Verify(string signatureHeader, string rawBody, DateTimeOffset? now = null)
        {
            if (rawBody == null)
            {
                return false;
            }
            return Verify(signatureHeader, Encoding.UTF8.GetBytes(rawBody), now);
        }

        /// <summary>
        /// Verifies the <c>X-Webhook-Signature</c> header against exact raw UTF-8 body bytes,
        /// throwing <see cref="PaymosWebhookSignatureException"/> or <see cref="PaymosWebhookTimestampException"/>
        /// on any violation.
        /// </summary>
        public void AssertValid(string signatureHeader, byte[] rawBody, DateTimeOffset? now = null)
        {
            if (rawBody == null)
            {
                throw new PaymosWebhookSignatureException("Webhook raw body is missing.");
            }

            ParseHeader(signatureHeader, out var timestamp, out var signatureBytesList);

            if (timestamp < 0 || timestamp > MaxRepresentableUnixSeconds)
            {
                throw new PaymosWebhookTimestampException("Webhook timestamp is outside the representable range.");
            }

            var nowUnix = (now ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds();
            if (nowUnix <= long.MaxValue - _maxFutureSkewSeconds && timestamp > nowUnix + _maxFutureSkewSeconds)
            {
                throw new PaymosWebhookTimestampException(
                    "Webhook timestamp exceeds allowed future clock skew.",
                    "webhook_timestamp_future");
            }
            if (nowUnix >= long.MinValue + _maxAgeSeconds && timestamp < nowUnix - _maxAgeSeconds)
            {
                throw new PaymosWebhookTimestampException(
                    "Webhook timestamp exceeds allowed replay window.",
                    "webhook_timestamp_expired");
            }

            var prefix = Encoding.ASCII.GetBytes(timestamp.ToString(CultureInfo.InvariantCulture) + ".");
            var signedPayload = new byte[prefix.Length + rawBody.Length];
            Buffer.BlockCopy(prefix, 0, signedPayload, 0, prefix.Length);
            Buffer.BlockCopy(rawBody, 0, signedPayload, prefix.Length, rawBody.Length);

            var expectedPrimary = ComputeHmac(_primarySecretBytes, signedPayload);
            var expectedPrevious = _previousSecretBytes != null
                ? ComputeHmac(_previousSecretBytes, signedPayload)
                : null;

            var matched = false;
            for (var i = 0; i < signatureBytesList.Count; i++)
            {
                var candidate = signatureBytesList[i];
                if (FixedTimeEquals(expectedPrimary, candidate))
                {
                    matched = true;
                }
                if (expectedPrevious != null && FixedTimeEquals(expectedPrevious, candidate))
                {
                    matched = true;
                }
            }

            if (!matched)
            {
                throw new PaymosWebhookSignatureException("Webhook signature does not match payload.");
            }
        }

        /// <summary>
        /// Verifies the <c>X-Webhook-Signature</c> header against UTF-8 <paramref name="rawBody"/>.
        /// </summary>
        public void AssertValid(string signatureHeader, string rawBody, DateTimeOffset? now = null)
        {
            if (rawBody == null)
            {
                throw new PaymosWebhookSignatureException("Webhook raw body is missing.");
            }
            AssertValid(signatureHeader, Encoding.UTF8.GetBytes(rawBody), now);
        }

        /// <summary>
        /// Verifies the signature and parses the canonical Paymos webhook event envelope.
        /// </summary>
        public PaymosWebhookEvent VerifyAndParse(string signatureHeader, byte[] rawBody, DateTimeOffset? now = null)
        {
            AssertValid(signatureHeader, rawBody, now);
            var rawString = Encoding.UTF8.GetString(rawBody);
            return ParseEnvelope(rawString);
        }

        /// <summary>
        /// Verifies the signature and parses the canonical Paymos webhook event envelope.
        /// </summary>
        public PaymosWebhookEvent VerifyAndParse(string signatureHeader, string rawBody, DateTimeOffset? now = null)
        {
            if (rawBody == null)
            {
                throw new PaymosWebhookSignatureException("Webhook raw body is missing.");
            }
            var rawBytes = Encoding.UTF8.GetBytes(rawBody);
            AssertValid(signatureHeader, rawBytes, now);
            return ParseEnvelope(rawBody);
        }

        /// <summary>
        /// Computes a canonical <c>X-Webhook-Signature</c> header value (<c>t={timestamp},v1={64-lower-hex}</c>)
        /// for test fixtures and local simulation harnesses.
        /// </summary>
        public static string ComputeSignatureHeader(string secret, long timestamp, byte[] rawBody)
        {
            if (string.IsNullOrWhiteSpace(secret))
            {
                throw new ArgumentException("Webhook secret must not be empty.", nameof(secret));
            }
            if (timestamp < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(timestamp), "Timestamp must be non-negative.");
            }
            if (rawBody == null)
            {
                throw new ArgumentNullException(nameof(rawBody));
            }

            var prefix = Encoding.ASCII.GetBytes(timestamp.ToString(CultureInfo.InvariantCulture) + ".");
            var signedPayload = new byte[prefix.Length + rawBody.Length];
            Buffer.BlockCopy(prefix, 0, signedPayload, 0, prefix.Length);
            Buffer.BlockCopy(rawBody, 0, signedPayload, prefix.Length, rawBody.Length);

            var hash = ComputeHmac(Encoding.UTF8.GetBytes(secret), signedPayload);
            return "t=" + timestamp.ToString(CultureInfo.InvariantCulture) + ",v1=" + PaymosSigner.ToLowerHex(hash);
        }

        /// <summary>
        /// Computes a canonical <c>X-Webhook-Signature</c> header value for a UTF-8 body string.
        /// </summary>
        public static string ComputeSignatureHeader(string secret, long timestamp, string rawBody)
        {
            if (rawBody == null)
            {
                throw new ArgumentNullException(nameof(rawBody));
            }
            return ComputeSignatureHeader(secret, timestamp, Encoding.UTF8.GetBytes(rawBody));
        }

        /// <summary>
        /// Constant-time byte array comparison without short-circuiting on mismatched bytes.
        /// </summary>
        [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization)]
        public static bool FixedTimeEquals(byte[] left, byte[] right)
        {
            if (left == null || right == null || left.Length != right.Length)
            {
                return false;
            }

            var diff = 0;
            for (var i = 0; i < left.Length; i++)
            {
                diff |= left[i] ^ right[i];
            }
            return diff == 0;
        }

        private static byte[] ComputeHmac(byte[] secretBytes, byte[] payload)
        {
            using (var hmac = new HMACSHA256(secretBytes))
            {
                return hmac.ComputeHash(payload);
            }
        }

        private static void ParseHeader(string header, out long timestamp, out List<byte[]> signatures)
        {
            timestamp = -1;
            signatures = new List<byte[]>();

            if (string.IsNullOrEmpty(header))
            {
                throw new PaymosWebhookSignatureException("Webhook signature header is missing.");
            }

            if (header.Length > MaxSignatureHeaderLength)
            {
                throw new PaymosWebhookSignatureException("Webhook signature header exceeds maximum permitted length.");
            }

            for (var i = 0; i < header.Length; i++)
            {
                var ch = header[i];
                if (ch < 0x20 || ch == 0x7F)
                {
                    throw new PaymosWebhookSignatureException("Webhook signature header contains forbidden control characters.");
                }
            }

            var hasTimestamp = false;
            var parts = header.Split(',');
            for (var i = 0; i < parts.Length; i++)
            {
                var token = parts[i];
                if (token.Length == 0 || ContainsWhitespace(token))
                {
                    throw new PaymosWebhookSignatureException("Webhook signature header contains an empty or whitespace-padded segment.");
                }

                var eqIdx = token.IndexOf('=');
                if (eqIdx <= 0 || eqIdx == token.Length - 1)
                {
                    throw new PaymosWebhookSignatureException("Webhook signature header contains a malformed segment.");
                }

                var key = token.Substring(0, eqIdx);
                var value = token.Substring(eqIdx + 1);

                if (string.Equals(key, "t", StringComparison.Ordinal))
                {
                    if (hasTimestamp)
                    {
                        throw new PaymosWebhookSignatureException("Webhook signature header contains duplicate timestamp.");
                    }
                    if (!IsAllAsciiDigits(value)
                        || (value.Length > 1 && value[0] == '0')
                        || !long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out timestamp))
                    {
                        throw new PaymosWebhookSignatureException("Webhook signature header contains an invalid timestamp.");
                    }
                    hasTimestamp = true;
                }
                else if (string.Equals(key, "v1", StringComparison.Ordinal))
                {
                    if (signatures.Count >= MaxV1SignatureCount)
                    {
                        throw new PaymosWebhookSignatureException("Webhook signature header exceeds maximum v1 signature count.");
                    }
                    if (!TryDecodeStrictLowerHex64(value, out var sigBytes))
                    {
                        throw new PaymosWebhookSignatureException("Webhook signature v1 must be 64 lowercase hex characters.");
                    }
                    signatures.Add(sigBytes);
                }
            }

            if (!hasTimestamp || signatures.Count == 0)
            {
                throw new PaymosWebhookSignatureException("Webhook signature header is missing required t or v1 fields.");
            }
        }

        private static bool ContainsWhitespace(string value)
        {
            for (var i = 0; i < value.Length; i++)
            {
                if (char.IsWhiteSpace(value[i]))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool IsAllAsciiDigits(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return false;
            }
            for (var i = 0; i < value.Length; i++)
            {
                var ch = value[i];
                if (ch < '0' || ch > '9')
                {
                    return false;
                }
            }
            return true;
        }

        private static bool TryDecodeStrictLowerHex64(string hex, out byte[] bytes)
        {
            bytes = null;
            if (hex == null || hex.Length != 64)
            {
                return false;
            }

            var output = new byte[32];
            for (var i = 0; i < 32; i++)
            {
                var hi = LowerHexNibble(hex[i * 2]);
                var lo = LowerHexNibble(hex[i * 2 + 1]);
                if (hi < 0 || lo < 0)
                {
                    return false;
                }
                output[i] = (byte)((hi << 4) | lo);
            }

            bytes = output;
            return true;
        }

        private static int LowerHexNibble(char ch)
        {
            if (ch >= '0' && ch <= '9') return ch - '0';
            if (ch >= 'a' && ch <= 'f') return ch - 'a' + 10;
            return -1;
        }

        private static PaymosWebhookEvent ParseEnvelope(string rawBody)
        {
            PaymosJsonObject root;
            try
            {
                root = PaymosJson.ParseObject(rawBody);
            }
            catch (FormatException ex)
            {
                throw new PaymosWebhookException("Webhook payload is not valid JSON.", "invalid_webhook_json", ex);
            }

            if (!root.TryGetString("event_id", out var eventId) || string.IsNullOrEmpty(eventId)
                || !root.TryGetString("event_type", out var eventType) || string.IsNullOrEmpty(eventType)
                || !root.TryGetInt32("version", out var version) || version < 1
                || !root.TryGetInt64("occurred_at", out var occurredAt) || occurredAt < 0
                || !root.TryGetObject("data", out var data))
            {
                throw new PaymosWebhookException("Webhook event envelope is missing required fields.", "invalid_webhook_envelope");
            }

            return new PaymosWebhookEvent(eventId, eventType, version, occurredAt, data, rawBody);
        }
    }
}
