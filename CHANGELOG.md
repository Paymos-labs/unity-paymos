# Changelog

All notable changes to `io.paymos.unity` are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.0.0] - 2026-12-18

### Added
- Zero-dependency Unity UPM C# package (`io.paymos.unity`) targeting Unity 2021.3+ (.NET Standard 2.1 / C# 9.0).
- `PaymosConstants`: single API host (`https://api.paymos.io`), strict hosted checkout URL validator (`https://checkout.paymos.io/invoice/{id}` and `https://pay.paymos.io/i/{id}`), exact 9 `InvoiceStatus` values, 4 stablecoins (`USDT`, `USDC`, `USD1`, `DAI`) + gold-backed `XAUT`, 13 mainnet deposit / 11 withdrawal networks (`NEAR` and `SUI` deposit-only), and exact 45 ISO 4217 fiat currencies with canonical minor units.
- `PaymosSigner`: canonical HMAC-SHA256 request signing (`Authorization: HMAC-SHA256 {key}:{base64}`, `X-Request-Timestamp`, empty-string body hash for body-less requests) and RFC 3986 sorted query/path encoding.
- `PaymosWebhookVerifier`: fail-closed `X-Webhook-Signature` verification with strict 64-lower-hex validation, constant-time comparison, replay/future-skew window (`300s` / `60s`), and `previousSecret` rotation support.
- `PaymosClient` & `PaymosTransport`: dual `UnityWebRequest` (`#if UNITY_2020_1_OR_NEWER`, `redirectLimit = 0`) and `HttpClient` (`AllowAutoRedirect = false`) HTTPS-only transports covering `/v1/time`, `/v1/invoices`, `/v1/payment-channels`, `/v1/payment-channel-deposits`, `/v1/refunds`, `/v1/withdrawals`, `/v1/balances`, and `/v1/sandbox/...` endpoints.
- `PaymosProblemDetails`, `PaymosRedactor`, and zero-dependency RFC 8259 `PaymosJson`.
- NUnit conformance test suite covering all 20/20 canonical Paymos signing and webhook vectors, runnable inside Unity Test Runner and standalone via `dotnet test Tests/Standalone~/Paymos.Unity.Tests.csproj`.
