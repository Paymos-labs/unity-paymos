# Security Policy

## Supported Versions

| Version | Supported |
| ------- | --------- |
| 1.0.x   | Yes       |

## Critical Unity Integration Guidance

- **Never embed live credentials in shipped Unity client builds.** Do not include `pk_live_*`, `rk_live_*`, `sk_live_*`, `rs_live_*`, or `whsec_*` keys in desktop, mobile, console, or WebGL player builds.
- Run `PaymosClient` and `PaymosWebhookVerifier` exclusively on trusted headless Unity Dedicated Servers or backend services (or in Unity Editor using Sandbox `pk_test_*` credentials).
- Always verify `X-Webhook-Signature` against the exact raw UTF-8 request bytes before crediting player balances or inventory.
- Never expose internal exception messages to HTTP callers; use `PaymosException.ToSafeProblemDetails()` to return RFC 9457 `application/problem+json; charset=utf-8` responses.

## Reporting a Vulnerability

Please report security issues privately to `security@paymos.io` with reproduction steps, affected versions, and impact details. Do not open public GitHub issues for undisclosed vulnerabilities.
