# Paymos Crypto Payments for Unity (`io.paymos.unity`)

Zero-dependency Unity UPM C# SDK for [Paymos](https://paymos.io), a custodial crypto payment processor for merchants. Built purely on .NET Standard 2.1 / C# 9.0 for **Unity 2021.3+** with zero third-party runtime packages (no Newtonsoft.Json, no external NuGet dependencies).

- **4 stablecoins:** `USDT`, `USDC`, `USD1`, `DAI` (2 invoice decimal places)
- **1 gold-backed asset:** `XAUT` (6 invoice decimal places, kept separate from stablecoins)
- **13 mainnet deposit networks:** `TRC20`, `ERC20`, `BEP20`, `POLYGON`, `ARBITRUM`, `OPTIMISM`, `BASE`, `TON`, `AVAX`, `SOL`, `NEAR`, `SUI`, `PLASMA`
- **11 mainnet withdrawal networks:** all deposit networks except `NEAR` and `SUI` (deposit-only)
- **45 ISO 4217 fiat invoicing currencies** with canonical minor-unit precisions (`0`: `JPY`, `KRW`, `VND`, `CLP`; `3`: `BHD`, `KWD`; `2`: remaining 39 currencies)
- **Pricing:** 1.0% standard incoming processing fee (configurable 0–100% payer pass-through; reduced down to 0.3% on request for high-volume merchants) and no Paymos withdrawal commission (disclosed network fee only). See [Pricing](https://paymos.io/pricing).

---

## Security Boundary: Dedicated Servers & Editor Sandbox Only

> **CRITICAL:** **NEVER** embed live `pk_live_*`, `rk_live_*`, `sk_live_*`, `rs_live_*`, or `whsec_*` credentials inside shipped Unity client binaries (Windows/macOS/Linux desktop builds, iOS, Android, consoles, or WebGL). Shipped game clients can be decompiled or memory-inspected.

This package is designed strictly for:
1. **Unity Dedicated Servers** (headless Linux/Windows authoritative game servers) creating invoices, verifying `X-Webhook-Signature` events, and crediting player inventory only on verified final payment states.
2. **Unity Editor Sandbox Testing** using test credentials (`pk_test_*` / `rk_test_*`) against sandbox simulation routes (`/v1/sandbox/...`).

For client builds, have your game client request a checkout URL from your own authoritative backend or Unity Dedicated Server, validate it with `PaymosConstants.IsValidCheckoutUrl(url)`, and open it in the player's browser (`Application.OpenURL(url)`).

---

## Installation

### Via OpenUPM CLI

```bash
openupm add io.paymos.unity
```

### Via Unity Package Manager (Git URL)

1. Open **Window → Package Manager**.
2. Click **+** → **Add package from git URL...**
3. Enter:
   ```text
   https://github.com/Paymos-labs/unity-paymos.git
   ```

Or add directly to `Packages/manifest.json`:

```json
{
  "dependencies": {
    "io.paymos.unity": "https://github.com/Paymos-labs/unity-paymos.git#v1.0.0"
  }
}
```

---

## Quick Start (Unity Dedicated Server)

Both Production and Sandbox use the single shared HTTPS API host `https://api.paymos.io`. Environment selection is determined strictly by your API key prefix (`pk_live_*` / `rk_live_*` vs `pk_test_*` / `rk_test_*`).

### Create a Hosted Checkout Invoice

```csharp
using System;
using System.Threading.Tasks;
using Paymos.Unity;

public sealed class PaymosServerBilling
{
    private readonly PaymosClient _client;

    public PaymosServerBilling()
    {
        // Load credentials from environment variables or a secret manager on your dedicated server.
        var apiKey = Environment.GetEnvironmentVariable("PAYMOS_API_KEY");
        var apiSecret = Environment.GetEnvironmentVariable("PAYMOS_API_SECRET");
        _client = new PaymosClient(apiKey, apiSecret);
    }

    public async Task<string> CreateCheckoutUrlAsync(string projectId, string orderId)
    {
        var invoice = await _client.CreateInvoiceAsync(new PaymosCreateInvoiceRequest(
            projectId: projectId,
            amount: "19.99",
            currency: "USD",
            externalOrderId: orderId,
            products: new[]
            {
                new PaymosInvoiceProduct("Season Pass", quantity: 1, unitAmount: "19.99", description: "30-day access")
            }));

        return PaymosConstants.ValidateCheckoutUrl(invoice.PaymentUrl);
    }
}
```

### Verify Incoming Webhooks (`X-Webhook-Signature`)

```csharp
using Paymos.Unity;

var verifier = new PaymosWebhookVerifier(
    secret: Environment.GetEnvironmentVariable("PAYMOS_WEBHOOK_SECRET"),
    previousSecret: Environment.GetEnvironmentVariable("PAYMOS_WEBHOOK_PREVIOUS_SECRET"),
    maxAgeSeconds: 300,
    maxFutureSkewSeconds: 60);

try
{
    PaymosWebhookEvent webhookEvent = verifier.VerifyAndParse(signatureHeader, rawUtf8BodyBytes);
    if (webhookEvent.EventType == "invoice.paid")
    {
        var invoiceId = webhookEvent.Data.GetOptionalString("invoice_id");
        // Idempotently grant items using webhookEvent.EventId as deduplication key.
    }
}
catch (PaymosException ex)
{
    // Return RFC 9457 ProblemDetails without exposing internal exception messages.
    PaymosProblemDetails problem = ex.ToSafeProblemDetails();
    string problemJson = problem.ToJson();
    // Respond with status problem.Status, Content-Type: application/problem+json; charset=utf-8,
    // X-Content-Type-Options: nosniff, Cache-Control: no-store.
}
```

### Sandbox Simulation

Use `pk_test_*` / `rk_test_*` keys against `https://api.paymos.io`:

```csharp
var simulated = await _client.SimulateInvoicePaymentAsync(invoice.InvoiceId, "paid");
```

---

## Features & Hardening

- **Canonical HMAC-SHA256 Signing (`PaymosSigner`):** Signs `{timestamp}\n{METHOD}\n{path}\n{query}\n{body_hash}` (with empty string `""` for body-less requests), emits `Authorization: HMAC-SHA256 {key}:{base64}` and `X-Request-Timestamp`, and enforces strict RFC 3986 sorted query and path encoding.
- **Fail-Closed Webhook Verification (`PaymosWebhookVerifier`):** Verifies `X-Webhook-Signature` (`t=...,v1=...[,v1=...]`) over `{t}.{raw_body}`, enforces 64-lowercase-hex signatures, constant-time comparison, replay window (`maxAgeSeconds = 300`, `maxFutureSkewSeconds = 60`), and `previousSecret` key rotation.
- **Transport Security (`PaymosTransport`):** Uses `UnityWebRequest` with `redirectLimit = 0` inside Unity (`#if UNITY_2020_1_OR_NEWER`) and `HttpClient` with `AllowAutoRedirect = false` in standalone .NET / background server threads. Enforces HTTPS-only URLs and rejects 3xx redirects without forwarding signed headers.
- **RFC 9457 Error Handling (`PaymosProblemDetails`):** Parses API problem envelopes and provides `ToSafeProblemDetails()` so server endpoints never leak raw internal exception text.
- **Credential Redaction (`PaymosRedactor`):** Scrubs API keys, secrets, `Authorization`, and `X-Webhook-Signature` headers prior to logging.
- **Zero-Dependency RFC 8259 JSON (`PaymosJson`):** Self-contained parser/serializer with depth limiting (`MaxDepth = 64`), avoiding Unity `JsonUtility` limitations without external packages.

---

## Running Tests Without Unity Editor

The standalone test harness compiles the exact `Runtime/*.cs` and `Tests/Runtime/*.cs` files with C# 9.0 and warnings treated as errors, verifying all 20/20 Paymos conformance vectors:

```bash
dotnet test Tests/Standalone~/Paymos.Unity.Tests.csproj --configuration Release
```

---

## Documentation & Links

- [Paymos Documentation Overview](https://paymos.io/docs/overview)
- [Server SDKs Reference](https://paymos.io/docs/server-sdks)
- [Webhooks Guide](https://paymos.io/docs/webhooks)
- [Webhook Verification](https://paymos.io/docs/webhooks/verify)
- [Supported Currencies & Networks](https://paymos.io/docs/supported-currencies)
- [Sandbox Testing Guide](https://paymos.io/docs/testing)
- [Error Codes (RFC 9457)](https://paymos.io/docs/errors/codes)
- [Terms of Service](https://paymos.io/terms) & [Privacy Policy](https://paymos.io/privacy)

## License

MIT — see [LICENSE.md](LICENSE.md).
