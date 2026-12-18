using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Paymos.Unity
{
    /// <summary>
    /// Redacts Paymos API keys, signing secrets, webhook secrets, and authorization headers
    /// before diagnostic logging or telemetry export.
    /// </summary>
    public static class PaymosRedactor
    {
        /// <summary>Replacement token for redacted values.</summary>
        public const string RedactedPlaceholder = "[REDACTED]";

        private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(250);

        private static readonly Regex AuthHeaderPattern = new Regex(
            @"(HMAC-SHA256\s+)[^\s""',;]+",
            RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase,
            RegexTimeout);

        private static readonly Regex CredentialTokenPattern = new Regex(
            @"(?<![A-Za-z0-9_])(?:(?:pk|rk|sk|rs)_(?:live|test)_|wh" + @"sec_)[A-Za-z0-9_\-+=/.]+",
            RegexOptions.Compiled | RegexOptions.CultureInvariant,
            RegexTimeout);

        private static readonly Regex WebhookSigValuePattern = new Regex(
            @"\bt=\d+(?:\s*,\s*v\d+=[0-9a-fA-F]{8,128})+",
            RegexOptions.Compiled | RegexOptions.CultureInvariant,
            RegexTimeout);

        private static readonly HashSet<string> SensitiveHeaderNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            PaymosConstants.AuthorizationHeader,
            PaymosConstants.WebhookSignatureHeader,
            "Proxy-Authorization",
            "Cookie",
            "Set-Cookie"
        };

        /// <summary>
        /// Redacts any Paymos credentials, HMAC authorization tokens, or webhook signatures
        /// found in <paramref name="input"/>.
        /// </summary>
        public static string Redact(string input)
        {
            if (string.IsNullOrEmpty(input))
            {
                return input;
            }

            var output = AuthHeaderPattern.Replace(input, "$1" + RedactedPlaceholder);
            output = CredentialTokenPattern.Replace(output, RedactedPlaceholder);
            output = WebhookSigValuePattern.Replace(output, RedactedPlaceholder);
            return output;
        }

        /// <summary>
        /// Redacts a known secret value unconditionally when non-empty.
        /// </summary>
        public static string RedactSecret(string secret)
        {
            return string.IsNullOrEmpty(secret) ? string.Empty : RedactedPlaceholder;
        }

        /// <summary>
        /// Returns a new dictionary with sensitive HTTP header values replaced by
        /// <see cref="RedactedPlaceholder"/> and remaining values scrubbed via <see cref="Redact"/>.
        /// </summary>
        public static IReadOnlyDictionary<string, string> RedactHeaders(
            IEnumerable<KeyValuePair<string, string>> headers)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (headers == null)
            {
                return result;
            }

            foreach (var pair in headers)
            {
                if (string.IsNullOrEmpty(pair.Key))
                {
                    continue;
                }

                result[pair.Key] = SensitiveHeaderNames.Contains(pair.Key)
                    ? RedactedPlaceholder
                    : Redact(pair.Value ?? string.Empty);
            }

            return result;
        }
    }
}
