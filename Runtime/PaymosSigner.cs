using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Paymos.Unity
{
    /// <summary>
    /// Canonical Paymos Merchant API HMAC-SHA256 request signer and RFC 3986 query/path encoder.
    /// <para>
    /// Canonical signing string:
    /// <c>{timestamp}\n{UPPERCASE_METHOD}\n{path}\n{query}\n{body_hash}</c>.
    /// When the request has no body, <c>body_hash</c> is the empty string <c>""</c>
    /// (NEVER <c>sha256("")</c>).
    /// </para>
    /// </summary>
    public static class PaymosSigner
    {
        private static readonly char[] LowerHexChars = "0123456789abcdef".ToCharArray();
        private static readonly char[] UpperHexChars = "0123456789ABCDEF".ToCharArray();

        /// <summary>
        /// Computes the lowercase hex SHA-256 digest of <paramref name="bodyBytes"/>,
        /// or returns <c>""</c> when <paramref name="bodyBytes"/> is null or empty.
        /// </summary>
        public static string ComputeBodyHash(byte[] bodyBytes)
        {
            if (bodyBytes == null || bodyBytes.Length == 0)
            {
                return string.Empty;
            }

            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(bodyBytes);
                return ToLowerHex(hash);
            }
        }

        /// <summary>
        /// Computes the lowercase hex SHA-256 digest of UTF-8 <paramref name="body"/>,
        /// or returns <c>""</c> when <paramref name="body"/> is null or empty.
        /// </summary>
        public static string ComputeBodyHash(string body)
        {
            if (string.IsNullOrEmpty(body))
            {
                return string.Empty;
            }

            return ComputeBodyHash(Encoding.UTF8.GetBytes(body));
        }

        /// <summary>
        /// Builds the canonical string to sign:
        /// <c>{timestamp}\n{UPPERCASE_METHOD}\n{path}\n{query}\n{body_hash}</c>.
        /// </summary>
        public static string BuildCanonicalString(
            string timestamp,
            string method,
            string path,
            string query = "",
            string body = "")
        {
            var bodyBytes = string.IsNullOrEmpty(body) ? null : Encoding.UTF8.GetBytes(body);
            return BuildCanonicalString(timestamp, method, path, query, bodyBytes);
        }

        /// <summary>
        /// Builds the canonical string to sign from exact request body bytes.
        /// </summary>
        public static string BuildCanonicalString(
            string timestamp,
            string method,
            string path,
            string query,
            byte[] bodyBytes)
        {
            if (string.IsNullOrWhiteSpace(timestamp))
            {
                throw new ArgumentException("Timestamp must not be empty.", nameof(timestamp));
            }
            if (string.IsNullOrWhiteSpace(method))
            {
                throw new ArgumentException("HTTP method must not be empty.", nameof(method));
            }
            if (string.IsNullOrWhiteSpace(path) || path[0] != '/')
            {
                throw new ArgumentException("Request path must start with '/'.", nameof(path));
            }

            var safeQuery = query ?? string.Empty;
            var bodyHash = ComputeBodyHash(bodyBytes);
            return timestamp + "\n" + method.ToUpperInvariant() + "\n" + path + "\n" + safeQuery + "\n" + bodyHash;
        }

        /// <summary>
        /// Computes the Base64-encoded HMAC-SHA256 signature of <paramref name="canonicalString"/>.
        /// </summary>
        public static string ComputeSignature(string apiSecret, string canonicalString)
        {
            if (string.IsNullOrWhiteSpace(apiSecret))
            {
                throw new ArgumentException("API secret must not be empty.", nameof(apiSecret));
            }
            if (canonicalString == null)
            {
                throw new ArgumentNullException(nameof(canonicalString));
            }

            var keyBytes = Encoding.UTF8.GetBytes(apiSecret);
            var messageBytes = Encoding.UTF8.GetBytes(canonicalString);
            using (var hmac = new HMACSHA256(keyBytes))
            {
                return Convert.ToBase64String(hmac.ComputeHash(messageBytes));
            }
        }

        /// <summary>
        /// Builds the canonical <c>Authorization</c> header value:
        /// <c>HMAC-SHA256 {apiKey}:{base64Signature}</c>.
        /// </summary>
        public static string BuildAuthorizationHeader(
            string apiKey,
            string apiSecret,
            string timestamp,
            string method,
            string path,
            string query = "",
            string body = "")
        {
            var bodyBytes = string.IsNullOrEmpty(body) ? null : Encoding.UTF8.GetBytes(body);
            return BuildAuthorizationHeader(apiKey, apiSecret, timestamp, method, path, query, bodyBytes);
        }

        /// <summary>
        /// Builds the canonical <c>Authorization</c> header value from exact request body bytes.
        /// </summary>
        public static string BuildAuthorizationHeader(
            string apiKey,
            string apiSecret,
            string timestamp,
            string method,
            string path,
            string query,
            byte[] bodyBytes)
        {
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                throw new ArgumentException("API key must not be empty.", nameof(apiKey));
            }

            var canonical = BuildCanonicalString(timestamp, method, path, query, bodyBytes);
            var signature = ComputeSignature(apiSecret, canonical);
            return PaymosConstants.AuthorizationSchemePrefix + apiKey + ":" + signature;
        }

        /// <summary>
        /// Builds both canonical authentication headers (<c>Authorization</c> and <c>X-Request-Timestamp</c>).
        /// </summary>
        public static Dictionary<string, string> BuildSignedHeaders(
            string apiKey,
            string apiSecret,
            string timestamp,
            string method,
            string path,
            string query = "",
            string body = "")
        {
            var auth = BuildAuthorizationHeader(apiKey, apiSecret, timestamp, method, path, query, body);
            return new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [PaymosConstants.AuthorizationHeader] = auth,
                [PaymosConstants.RequestTimestampHeader] = timestamp
            };
        }

        /// <summary>
        /// Encodes a single URI path segment using strict RFC 3986 percent-encoding.
        /// Rejects dot-segments (<c>.</c>, <c>..</c>) and ASCII control characters.
        /// </summary>
        public static string EncodePathSegment(string segment)
        {
            if (string.IsNullOrWhiteSpace(segment))
            {
                throw new ArgumentException("Path segment must not be empty.", nameof(segment));
            }

            if (string.Equals(segment, ".", StringComparison.Ordinal)
                || string.Equals(segment, "..", StringComparison.Ordinal))
            {
                throw new ArgumentException("Path segment must not be a dot-segment.", nameof(segment));
            }

            for (var i = 0; i < segment.Length; i++)
            {
                var ch = segment[i];
                if (ch < 0x20 || ch == 0x7F)
                {
                    throw new ArgumentException("Path segment must not contain ASCII control characters.", nameof(segment));
                }
            }

            return EncodeRfc3986(segment);
        }

        /// <summary>
        /// Builds a canonical RFC 3986 sorted query string with leading <c>?</c>,
        /// or returns <c>""</c> when no non-null parameters are present.
        /// Keys and repeated values are sorted using ordinal byte order.
        /// </summary>
        public static string BuildQuery(IDictionary<string, object> filters)
        {
            if (filters == null || filters.Count == 0)
            {
                return string.Empty;
            }

            var keys = new List<string>(filters.Keys);
            keys.Sort(StringComparer.Ordinal);

            var parts = new List<string>();
            for (var i = 0; i < keys.Count; i++)
            {
                var key = keys[i];
                var raw = filters[key];
                if (raw == null)
                {
                    continue;
                }

                List<string> values;
                if (raw is string scalarString)
                {
                    values = new List<string> { scalarString };
                }
                else if (raw is int scalarInt)
                {
                    values = new List<string> { scalarInt.ToString(CultureInfo.InvariantCulture) };
                }
                else if (raw is long scalarLong)
                {
                    values = new List<string> { scalarLong.ToString(CultureInfo.InvariantCulture) };
                }
                else if (raw is IEnumerable<string> repeated)
                {
                    values = new List<string>(repeated);
                    values.Sort(StringComparer.Ordinal);
                }
                else
                {
                    throw new ArgumentException("Unsupported query filter type for key: " + key, nameof(filters));
                }

                if (values.Count == 0)
                {
                    throw new ArgumentException("Query filter collection must not be empty: " + key, nameof(filters));
                }

                var encodedKey = EncodeRfc3986(key);
                for (var j = 0; j < values.Count; j++)
                {
                    var val = values[j];
                    if (string.IsNullOrEmpty(val))
                    {
                        throw new ArgumentException("Query filter value must not be empty: " + key, nameof(filters));
                    }
                    parts.Add(encodedKey + "=" + EncodeRfc3986(val));
                }
            }

            return parts.Count == 0 ? string.Empty : "?" + string.Join("&", parts);
        }

        /// <summary>
        /// Strict RFC 3986 percent-encoding over UTF-8 bytes (unreserved: A-Z a-z 0-9 - . _ ~).
        /// </summary>
        public static string EncodeRfc3986(string value)
        {
            if (value == null)
            {
                throw new ArgumentNullException(nameof(value));
            }

            var bytes = Encoding.UTF8.GetBytes(value);
            var sb = new StringBuilder(bytes.Length * 2);
            for (var i = 0; i < bytes.Length; i++)
            {
                var b = bytes[i];
                if ((b >= 'A' && b <= 'Z')
                    || (b >= 'a' && b <= 'z')
                    || (b >= '0' && b <= '9')
                    || b == '-' || b == '.' || b == '_' || b == '~')
                {
                    sb.Append((char)b);
                }
                else
                {
                    sb.Append('%');
                    sb.Append(UpperHexChars[b >> 4]);
                    sb.Append(UpperHexChars[b & 0x0F]);
                }
            }
            return sb.ToString();
        }

        internal static string ToLowerHex(byte[] bytes)
        {
            var chars = new char[bytes.Length * 2];
            for (var i = 0; i < bytes.Length; i++)
            {
                var b = bytes[i];
                chars[i * 2] = LowerHexChars[b >> 4];
                chars[i * 2 + 1] = LowerHexChars[b & 0x0F];
            }
            return new string(chars);
        }
    }
}
