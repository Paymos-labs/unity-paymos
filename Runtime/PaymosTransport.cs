using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
#if UNITY_2020_1_OR_NEWER
using UnityEngine.Networking;
#endif

namespace Paymos.Unity
{
    /// <summary>
    /// Outbound HTTP request descriptor passed to <see cref="IPaymosTransport"/>.
    /// </summary>
    public sealed class PaymosHttpRequest
    {
        /// <summary>Uppercase HTTP verb (<c>GET</c>, <c>POST</c>, etc.).</summary>
        public string Method { get; }

        /// <summary>Absolute HTTPS target URL (including canonical path and query).</summary>
        public string Url { get; }

        /// <summary>Request headers including <c>Authorization</c> and <c>X-Request-Timestamp</c>.</summary>
        public IReadOnlyDictionary<string, string> Headers { get; }

        /// <summary>Exact UTF-8 JSON body string, or empty string when body-less.</summary>
        public string Body { get; }

        /// <summary>Creates an outbound request descriptor.</summary>
        public PaymosHttpRequest(
            string method,
            string url,
            IReadOnlyDictionary<string, string> headers,
            string body)
        {
            Method = method;
            Url = url;
            Headers = headers;
            Body = body ?? string.Empty;
        }
    }

    /// <summary>
    /// Raw HTTP response returned by <see cref="IPaymosTransport"/>.
    /// </summary>
    public sealed class PaymosHttpResponse
    {
        /// <summary>HTTP status code.</summary>
        public int StatusCode { get; }

        /// <summary>Raw UTF-8 response body text.</summary>
        public string Body { get; }

        /// <summary>Case-insensitive response headers.</summary>
        public IReadOnlyDictionary<string, string> Headers { get; }

        /// <summary>Creates a response container.</summary>
        public PaymosHttpResponse(
            int statusCode,
            string body,
            IReadOnlyDictionary<string, string> headers = null)
        {
            StatusCode = statusCode;
            Body = body ?? string.Empty;
            if (headers == null)
            {
                Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }
            else
            {
                var copy = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var pair in headers)
                {
                    if (!string.IsNullOrEmpty(pair.Key))
                    {
                        copy[pair.Key] = pair.Value ?? string.Empty;
                    }
                }
                Headers = copy;
            }
        }
    }

    /// <summary>
    /// Pluggable HTTPS transport abstraction for <see cref="PaymosClient"/>.
    /// Implementations MUST disable automatic HTTP redirects and enforce HTTPS-only URLs.
    /// </summary>
    public interface IPaymosTransport : IDisposable
    {
        /// <summary>Sends one signed HTTPS request and returns the raw HTTP response.</summary>
        Task<PaymosHttpResponse> SendAsync(PaymosHttpRequest request, CancellationToken cancellationToken);
    }

    /// <summary>
    /// Standalone .NET / Unity Dedicated Server background-thread HTTPS transport built on
    /// <see cref="HttpClient"/> with <c>AllowAutoRedirect = false</c>, strict HTTPS-only
    /// validation, and per-attempt timeout covering both headers and response body read.
    /// </summary>
    public sealed class PaymosHttpClientTransport : IPaymosTransport
    {
        private static readonly TimeSpan MaxHttpClientTimeout = TimeSpan.FromMilliseconds(int.MaxValue);

        private readonly HttpClient _httpClient;
        private readonly bool _ownsClient;
        private readonly TimeSpan _timeout;

        /// <summary>
        /// Creates a new <see cref="HttpClient"/>-backed transport with redirects disabled.
        /// </summary>
        public PaymosHttpClientTransport(TimeSpan timeout)
        {
            _timeout = ClampTimeout(timeout);
            var handler = new HttpClientHandler
            {
                AllowAutoRedirect = false
            };
            _httpClient = new HttpClient(handler)
            {
                Timeout = Timeout.InfiniteTimeSpan
            };
            _ownsClient = true;
        }

        /// <summary>
        /// Wraps an existing <see cref="HttpClient"/> (caller should configure <c>AllowAutoRedirect = false</c>).
        /// </summary>
        public PaymosHttpClientTransport(HttpClient httpClient, TimeSpan timeout)
        {
            if (httpClient == null)
            {
                throw new ArgumentNullException(nameof(httpClient));
            }

            _httpClient = httpClient;
            _timeout = ClampTimeout(timeout);
            _ownsClient = false;
        }

        private static TimeSpan ClampTimeout(TimeSpan timeout)
        {
            if (timeout <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(timeout), "Timeout must be positive.");
            }
            return timeout > MaxHttpClientTimeout ? MaxHttpClientTimeout : timeout;
        }

        /// <inheritdoc />
        public async Task<PaymosHttpResponse> SendAsync(
            PaymosHttpRequest request,
            CancellationToken cancellationToken)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            var targetUri = ValidateRequestHttpsUri(request.Url);

            using (var httpRequest = new HttpRequestMessage(new HttpMethod(request.Method), targetUri))
            {
                if (!string.IsNullOrEmpty(request.Body))
                {
                    httpRequest.Content = new StringContent(request.Body, Encoding.UTF8, "application/json");
                }

                if (request.Headers != null)
                {
                    foreach (var header in request.Headers)
                    {
                        if (string.Equals(header.Key, "Content-Type", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }
                        httpRequest.Headers.TryAddWithoutValidation(header.Key, header.Value);
                    }
                }

                using (var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                {
                    attemptCts.CancelAfter(_timeout);

                    HttpResponseMessage response;
                    try
                    {
                        response = await _httpClient
                            .SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, attemptCts.Token)
                            .ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                    {
                        throw new PaymosTransportException("Paymos API request timed out.", null, "request_timeout");
                    }
                    catch (IOException ex)
                    {
                        if (cancellationToken.IsCancellationRequested)
                        {
                            throw new OperationCanceledException(cancellationToken);
                        }
                        if (attemptCts.IsCancellationRequested)
                        {
                            throw new PaymosTransportException("Paymos API request timed out.", null, "request_timeout", ex);
                        }
                        throw new PaymosTransportException("Paymos API I/O transport error.", null, "transport_error", ex);
                    }
                    catch (HttpRequestException ex)
                    {
                        throw new PaymosTransportException("Paymos API transport request failed.", null, "transport_error", ex);
                    }

                    using (response)
                    {
                        string responseBody;
                        using (attemptCts.Token.Register(() =>
                        {
                            try { response.Dispose(); }
                            catch { }
                        }))
                        {
                            try
                            {
                                responseBody = response.Content == null
                                    ? string.Empty
                                    : await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                            }
                            catch (ObjectDisposedException) when (attemptCts.IsCancellationRequested)
                            {
                                if (cancellationToken.IsCancellationRequested)
                                {
                                    throw new OperationCanceledException(cancellationToken);
                                }
                                throw new PaymosTransportException("Paymos API response body read timed out.", null, "request_timeout");
                            }
                            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                            {
                                throw new PaymosTransportException("Paymos API response body read timed out.", null, "request_timeout");
                            }
                            catch (IOException ex)
                            {
                                if (cancellationToken.IsCancellationRequested)
                                {
                                    throw new OperationCanceledException(cancellationToken);
                                }
                                if (attemptCts.IsCancellationRequested)
                                {
                                    throw new PaymosTransportException("Paymos API response body read timed out.", null, "request_timeout", ex);
                                }
                                throw new PaymosTransportException("Paymos API response body I/O error.", null, "transport_error", ex);
                            }
                            catch (HttpRequestException ex)
                            {
                                throw new PaymosTransportException("Paymos API response body read failed.", null, "transport_error", ex);
                            }
                        }

                        var responseHeaders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        foreach (var header in response.Headers)
                        {
                            responseHeaders[header.Key] = string.Join(", ", header.Value);
                        }
                        if (response.Content != null)
                        {
                            foreach (var header in response.Content.Headers)
                            {
                                responseHeaders[header.Key] = string.Join(", ", header.Value);
                            }
                        }

                        return new PaymosHttpResponse((int)response.StatusCode, responseBody, responseHeaders);
                    }
                }
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (_ownsClient)
            {
                _httpClient.Dispose();
            }
        }

        internal static Uri ValidateRequestHttpsUri(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                throw new PaymosTransportException("Request URL must be an absolute HTTPS URI.", null, "invalid_url");
            }
            if (PaymosConstants.HasAtSignInAuthority(url))
            {
                throw new PaymosTransportException("Request URL must not contain userinfo credentials.", null, "invalid_url");
            }
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            {
                throw new PaymosTransportException("Request URL must be an absolute HTTPS URI.", null, "invalid_url");
            }
            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                throw new PaymosTransportException("Plain HTTP requests are prohibited; HTTPS is required.", null, "insecure_scheme");
            }
            if (!string.IsNullOrEmpty(uri.UserInfo))
            {
                throw new PaymosTransportException("Request URL must not contain userinfo credentials.", null, "invalid_url");
            }
            return uri;
        }
    }

#if UNITY_2020_1_OR_NEWER
    /// <summary>
    /// Unity Engine HTTPS transport built on <see cref="UnityWebRequest"/> with
    /// <c>redirectLimit = 0</c>, strict HTTPS-only enforcement, and main-thread lifecycle safety.
    /// All <see cref="UnityWebRequest"/> property reads, aborts, and disposal occur strictly on
    /// Unity's main thread.
    /// </summary>
    public sealed class PaymosUnityWebRequestTransport : IPaymosTransport
    {
        private readonly int _timeoutSeconds;
        private SynchronizationContext _mainThreadContext;

        /// <summary>Creates a <see cref="UnityWebRequest"/> transport with the given timeout.</summary>
        public PaymosUnityWebRequestTransport(TimeSpan timeout)
        {
            if (timeout <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(timeout), "Timeout must be positive.");
            }

            var ceiling = Math.Ceiling(timeout.TotalSeconds);
            if (double.IsNaN(ceiling) || ceiling < 1d)
            {
                _timeoutSeconds = 1;
            }
            else if (ceiling >= int.MaxValue)
            {
                _timeoutSeconds = int.MaxValue;
            }
            else
            {
                _timeoutSeconds = (int)ceiling;
            }

            _mainThreadContext = SynchronizationContext.Current;
        }

        /// <inheritdoc />
        public Task<PaymosHttpResponse> SendAsync(
            PaymosHttpRequest request,
            CancellationToken cancellationToken)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            PaymosHttpClientTransport.ValidateRequestHttpsUri(request.Url);
            if (cancellationToken.IsCancellationRequested)
            {
                return Task.FromCanceled<PaymosHttpResponse>(cancellationToken);
            }

            var syncContext = _mainThreadContext ?? SynchronizationContext.Current;
            if (_mainThreadContext == null && syncContext != null)
            {
                _mainThreadContext = syncContext;
            }

            var tcs = new TaskCompletionSource<PaymosHttpResponse>(TaskCreationOptions.RunContinuationsAsynchronously);

            void DispatchOnMainThread()
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    tcs.TrySetCanceled(cancellationToken);
                    return;
                }

                UnityWebRequest webRequest = null;
                var completed = 0;
                CancellationTokenRegistration cancelRegistration = default;

                void CompleteOnMainThread()
                {
                    if (Interlocked.Exchange(ref completed, 1) != 0)
                    {
                        return;
                    }

                    PaymosHttpResponse httpResponse = null;
                    Exception failure = null;
                    var wasCanceled = false;

                    try
                    {
                        cancelRegistration.Dispose();

                        if (cancellationToken.IsCancellationRequested)
                        {
                            wasCanceled = true;
                        }
                        else
                        {
                            var statusCode = (int)webRequest.responseCode;
                            var result = webRequest.result;
                            var errorText = webRequest.error ?? string.Empty;

                            if (statusCode >= 300 && statusCode <= 399)
                            {
                                failure = new PaymosTransportException(
                                    "Paymos API rejected redirect response (HTTP 3xx).",
                                    statusCode,
                                    "redirect_rejected");
                            }
                            else if (result == UnityWebRequest.Result.ConnectionError
                                || result == UnityWebRequest.Result.DataProcessingError)
                            {
                                var nullableStatus = statusCode > 0 ? (int?)statusCode : null;
                                failure = ClassifyUnityError(
                                    errorText,
                                    nullableStatus,
                                    "UnityWebRequest transport failed.");
                            }
                            else if (statusCode <= 0)
                            {
                                failure = ClassifyUnityError(
                                    errorText,
                                    null,
                                    "UnityWebRequest returned an invalid HTTP status code.");
                            }
                            else
                            {
                                var responseHeaders = webRequest.GetResponseHeaders()
                                    ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                                var responseBody = webRequest.downloadHandler != null
                                    ? webRequest.downloadHandler.text
                                    : string.Empty;
                                httpResponse = new PaymosHttpResponse(statusCode, responseBody, responseHeaders);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        failure = new PaymosTransportException(
                            "UnityWebRequest completion failed.",
                            null,
                            "transport_error",
                            ex);
                    }
                    finally
                    {
                        if (webRequest != null)
                        {
                            try { webRequest.Dispose(); }
                            catch { }
                        }
                    }

                    if (wasCanceled)
                    {
                        tcs.TrySetCanceled(cancellationToken);
                    }
                    else if (failure != null)
                    {
                        tcs.TrySetException(failure);
                    }
                    else
                    {
                        tcs.TrySetResult(httpResponse);
                    }
                }

                void CancelOnMainThread()
                {
                    if (Interlocked.Exchange(ref completed, 1) != 0)
                    {
                        return;
                    }

                    try
                    {
                        if (webRequest != null)
                        {
                            try { webRequest.Abort(); }
                            catch { }
                            try { webRequest.Dispose(); }
                            catch { }
                        }
                    }
                    finally
                    {
                        tcs.TrySetCanceled(cancellationToken);
                    }
                }

                try
                {
                    webRequest = new UnityWebRequest(request.Url, request.Method);
                    webRequest.redirectLimit = 0;
                    webRequest.timeout = _timeoutSeconds;
                    webRequest.downloadHandler = new DownloadHandlerBuffer();

                    if (!string.IsNullOrEmpty(request.Body))
                    {
                        var bodyBytes = Encoding.UTF8.GetBytes(request.Body);
                        webRequest.uploadHandler = new UploadHandlerRaw(bodyBytes)
                        {
                            contentType = "application/json"
                        };
                    }

                    if (request.Headers != null)
                    {
                        foreach (var header in request.Headers)
                        {
                            if (string.Equals(header.Key, "Content-Type", StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }
#if UNITY_WEBGL
                            if (string.Equals(header.Key, "User-Agent", StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }
#endif
                            webRequest.SetRequestHeader(header.Key, header.Value);
                        }
                    }

                    var operation = webRequest.SendWebRequest();
                    if (operation.isDone)
                    {
                        CompleteOnMainThread();
                    }
                    else
                    {
                        operation.completed += _ => CompleteOnMainThread();
                        if (cancellationToken.CanBeCanceled)
                        {
                            cancelRegistration = cancellationToken.Register(() =>
                            {
                                if (Volatile.Read(ref completed) != 0)
                                {
                                    return;
                                }
                                if (syncContext != null)
                                {
                                    syncContext.Post(_ => CancelOnMainThread(), null);
                                }
                                else
                                {
                                    CancelOnMainThread();
                                }
                            });
                            if (Volatile.Read(ref completed) != 0)
                            {
                                cancelRegistration.Dispose();
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    if (Interlocked.Exchange(ref completed, 1) == 0)
                    {
                        try { cancelRegistration.Dispose(); }
                        catch { }
                        if (webRequest != null)
                        {
                            try { webRequest.Dispose(); }
                            catch { }
                        }
                        tcs.TrySetException(new PaymosTransportException(
                            "UnityWebRequest dispatch failed.",
                            null,
                            "transport_error",
                            ex));
                    }
                }
            }

            if (syncContext != null && !ReferenceEquals(SynchronizationContext.Current, syncContext))
            {
                syncContext.Post(_ => DispatchOnMainThread(), null);
            }
            else
            {
                DispatchOnMainThread();
            }

            return tcs.Task;
        }

        private static PaymosTransportException ClassifyUnityError(
            string errorText,
            int? statusCode,
            string fallbackMessage)
        {
            if (errorText.IndexOf("redirect", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return new PaymosTransportException(
                    "Paymos API rejected redirect response.",
                    statusCode,
                    "redirect_rejected");
            }
            if (errorText.IndexOf("timeout", StringComparison.OrdinalIgnoreCase) >= 0
                || errorText.IndexOf("timed out", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return new PaymosTransportException(
                    "UnityWebRequest timed out.",
                    statusCode,
                    "request_timeout");
            }
            return new PaymosTransportException(
                fallbackMessage,
                statusCode,
                "transport_error");
        }

        /// <inheritdoc />
        public void Dispose()
        {
        }
    }
#endif
}
