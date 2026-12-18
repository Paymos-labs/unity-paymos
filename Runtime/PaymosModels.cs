using System;
using System.Collections.Generic;
using System.Globalization;

namespace Paymos.Unity
{
    /// <summary>
    /// Response from <c>GET /v1/time</c>.
    /// </summary>
    public sealed class PaymosServerTime
    {
        /// <summary>Current Paymos server time in Unix seconds.</summary>
        public long ServerTimeSeconds { get; }

        /// <summary>Creates a server time response model.</summary>
        public PaymosServerTime(long serverTimeSeconds)
        {
            ServerTimeSeconds = serverTimeSeconds;
        }

        internal static PaymosServerTime FromJson(PaymosJsonObject obj)
        {
            return new PaymosServerTime(RequireInt64(obj, "server_time"));
        }

        internal static long RequireInt64(PaymosJsonObject obj, string key)
        {
            if (obj == null || !obj.TryGetInt64(key, out var val))
            {
                throw new PaymosException("Missing or invalid integer field: " + key, "invalid_response");
            }
            return val;
        }

        internal static int RequireInt32(PaymosJsonObject obj, string key)
        {
            if (obj == null || !obj.TryGetInt32(key, out var val))
            {
                throw new PaymosException("Missing or invalid int32 field: " + key, "invalid_response");
            }
            return val;
        }

        internal static decimal RequireDecimal(PaymosJsonObject obj, string key)
        {
            if (obj == null || !obj.TryGetDecimal(key, out var val))
            {
                throw new PaymosException("Missing or invalid decimal field: " + key, "invalid_response");
            }
            return val;
        }

        internal static bool RequireBoolean(PaymosJsonObject obj, string key)
        {
            if (obj == null || !obj.TryGetBoolean(key, out var val))
            {
                throw new PaymosException("Missing or invalid boolean field: " + key, "invalid_response");
            }
            return val;
        }

        internal static string RequireString(PaymosJsonObject obj, string key)
        {
            if (obj == null || !obj.TryGetString(key, out var val))
            {
                throw new PaymosException("Missing or invalid string field: " + key, "invalid_response");
            }
            return val;
        }

        internal static PaymosJsonObject RequireObject(PaymosJsonObject obj, string key)
        {
            if (obj == null || !obj.TryGetObject(key, out var val))
            {
                throw new PaymosException("Missing or invalid object field: " + key, "invalid_response");
            }
            return val;
        }

        internal static PaymosJsonArray RequireArray(PaymosJsonObject obj, string key)
        {
            if (obj == null || !obj.TryGetArray(key, out var val))
            {
                throw new PaymosException("Missing or invalid array field: " + key, "invalid_response");
            }
            return val;
        }
    }

    /// <summary>
    /// Merchant balance entry returned by <c>GET /v1/balances</c>.
    /// </summary>
    public sealed class PaymosBalance
    {
        /// <summary>Settlement asset symbol (e.g. <c>USDT</c>, <c>USDC</c>, <c>XAUT</c>).</summary>
        public string Currency { get; }

        /// <summary>Available balance as an exact decimal string.</summary>
        public string Available { get; }

        /// <summary>Creates a balance model.</summary>
        public PaymosBalance(string currency, string available)
        {
            Currency = currency;
            Available = available;
        }

        internal static PaymosBalance FromJson(PaymosJsonObject obj)
        {
            return new PaymosBalance(
                PaymosServerTime.RequireString(obj, "currency"),
                PaymosServerTime.RequireString(obj, "available"));
        }
    }

    /// <summary>
    /// Optional line item attached to a Paymos invoice (<c>products[]</c>).
    /// </summary>
    public sealed class PaymosInvoiceProduct
    {
        /// <summary>Product or item display title.</summary>
        public string Title { get; set; }

        /// <summary>Optional short item description; omitted from JSON when null.</summary>
        public string Description { get; set; }

        /// <summary>Item quantity (integer >= 1).</summary>
        public int Quantity { get; set; }

        /// <summary>Unit amount as an exact decimal string (e.g. <c>"24.50"</c>).</summary>
        public string UnitAmount { get; set; }

        /// <summary>Creates an empty invoice product.</summary>
        public PaymosInvoiceProduct()
        {
        }

        /// <summary>Creates an invoice product line item.</summary>
        public PaymosInvoiceProduct(string title, int quantity, string unitAmount, string description = null)
        {
            Title = title;
            Quantity = quantity;
            UnitAmount = unitAmount;
            Description = description;
        }

        internal PaymosJsonObject ToJsonObject()
        {
            if (string.IsNullOrWhiteSpace(Title))
            {
                throw new ArgumentException("Product title must not be empty.");
            }
            if (Quantity < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(Quantity), "Product quantity must be at least 1.");
            }
            if (string.IsNullOrWhiteSpace(UnitAmount))
            {
                throw new ArgumentException("Product unit amount must not be empty.");
            }

            var obj = new PaymosJsonObject();
            obj.Set("title", PaymosJsonValue.FromString(Title));
            if (Description != null)
            {
                obj.Set("description", PaymosJsonValue.FromString(Description));
            }
            obj.Set("quantity", PaymosJsonValue.FromInt64(Quantity));
            obj.Set("unit_amount", PaymosJsonValue.FromString(UnitAmount));
            return obj;
        }

        internal static PaymosInvoiceProduct FromJson(PaymosJsonObject obj)
        {
            return new PaymosInvoiceProduct
            {
                Title = PaymosServerTime.RequireString(obj, "title"),
                Description = obj.GetOptionalString("description"),
                Quantity = PaymosServerTime.RequireInt32(obj, "quantity"),
                UnitAmount = PaymosServerTime.RequireString(obj, "unit_amount")
            };
        }
    }

    /// <summary>
    /// Request payload for <c>POST /v1/invoices</c>.
    /// </summary>
    public sealed class PaymosCreateInvoiceRequest
    {
        /// <summary>Paymos project identifier (e.g. <c>prj_1</c>).</summary>
        public string ProjectId { get; set; }

        /// <summary>Invoice amount as an exact decimal string (e.g. <c>"47.00"</c>).</summary>
        public string Amount { get; set; }

        /// <summary>Invoice currency code (45 ISO 4217 fiats, 4 stablecoins, or <c>XAUT</c>).</summary>
        public string Currency { get; set; }

        /// <summary>Merchant idempotent external order identifier.</summary>
        public string ExternalOrderId { get; set; }

        /// <summary>Optional pre-selected deposit network code.</summary>
        public string Network { get; set; }

        /// <summary>Optional fee pass-through percentage (0-100).</summary>
        public byte? CustomerFeePercent { get; set; }

        /// <summary>Optional merchant customer identifier.</summary>
        public string ClientId { get; set; }

        /// <summary>Optional structured line items (1 to 50 items when non-null; omitted when null).</summary>
        public IReadOnlyList<PaymosInvoiceProduct> Products { get; set; }

        /// <summary>Creates a new invoice request.</summary>
        public PaymosCreateInvoiceRequest(
            string projectId,
            string amount,
            string currency,
            string externalOrderId,
            string network = null,
            byte? customerFeePercent = null,
            string clientId = null,
            IReadOnlyList<PaymosInvoiceProduct> products = null)
        {
            ProjectId = projectId;
            Amount = amount;
            Currency = currency;
            ExternalOrderId = externalOrderId;
            Network = network;
            CustomerFeePercent = customerFeePercent;
            ClientId = clientId;
            Products = products;
        }

        internal PaymosJsonObject ToJsonObject()
        {
            if (string.IsNullOrWhiteSpace(ProjectId))
                throw new ArgumentException("ProjectId must not be empty.", nameof(ProjectId));
            if (string.IsNullOrWhiteSpace(Amount))
                throw new ArgumentException("Amount must not be empty.", nameof(Amount));
            if (string.IsNullOrWhiteSpace(Currency))
                throw new ArgumentException("Currency must not be empty.", nameof(Currency));
            if (string.IsNullOrWhiteSpace(ExternalOrderId))
                throw new ArgumentException("ExternalOrderId must not be empty.", nameof(ExternalOrderId));
            if (CustomerFeePercent.HasValue && CustomerFeePercent.Value > 100)
                throw new ArgumentOutOfRangeException(nameof(CustomerFeePercent), "CustomerFeePercent must be between 0 and 100.");

            var obj = new PaymosJsonObject();
            obj.Set("project_id", PaymosJsonValue.FromString(ProjectId));
            obj.Set("amount", PaymosJsonValue.FromString(Amount));
            obj.Set("currency", PaymosJsonValue.FromString(Currency));
            obj.Set("external_order_id", PaymosJsonValue.FromString(ExternalOrderId));
            obj.SetIfNotNull("network", Network);
            if (CustomerFeePercent.HasValue)
            {
                obj.Set("customer_fee_percent", PaymosJsonValue.FromInt64(CustomerFeePercent.Value));
            }
            obj.SetIfNotNull("client_id", ClientId);

            if (Products != null)
            {
                if (Products.Count < 1 || Products.Count > 50)
                {
                    throw new ArgumentOutOfRangeException(nameof(Products), "Products must contain between 1 and 50 items when specified.");
                }
                var arr = new PaymosJsonArray();
                for (var i = 0; i < Products.Count; i++)
                {
                    if (Products[i] == null)
                    {
                        throw new ArgumentException("Products must not contain null items.", nameof(Products));
                    }
                    arr.Add(PaymosJsonValue.FromObject(Products[i].ToJsonObject()));
                }
                obj.Set("products", PaymosJsonValue.FromArray(arr));
            }

            return obj;
        }
    }

    /// <summary>
    /// Filter and pagination options for <c>GET /v1/invoices</c>.
    /// </summary>
    public sealed class PaymosInvoiceListOptions
    {
        /// <summary>Maximum items per page.</summary>
        public int? Limit { get; set; }

        /// <summary>Opaque pagination cursor from a previous page.</summary>
        public string Cursor { get; set; }

        /// <summary>One or more canonical <see cref="PaymosConstants.InvoiceStatus"/> values.</summary>
        public IReadOnlyList<string> Status { get; set; }

        /// <summary>Filter by external order identifier.</summary>
        public string ExternalOrderId { get; set; }

        /// <summary>Filter by project identifier.</summary>
        public string ProjectId { get; set; }

        /// <summary>Filter invoices created at or after this Unix timestamp (seconds).</summary>
        public long? CreatedFrom { get; set; }

        /// <summary>Filter invoices created at or before this Unix timestamp (seconds).</summary>
        public long? CreatedTo { get; set; }

        internal string ToQueryString()
        {
            return PaymosSigner.BuildQuery(new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["limit"] = Limit,
                ["cursor"] = Cursor,
                ["status"] = Status,
                ["external_order_id"] = ExternalOrderId,
                ["project_id"] = ProjectId,
                ["created_from"] = CreatedFrom,
                ["created_to"] = CreatedTo
            });
        }
    }

    /// <summary>
    /// Order details nested inside a <see cref="PaymosInvoice"/>.
    /// </summary>
    public sealed class PaymosInvoiceOrder
    {
        /// <summary>Merchant external order identifier.</summary>
        public string ExternalId { get; set; }

        /// <summary>Optional merchant customer identifier.</summary>
        public string ClientId { get; set; }

        /// <summary>Order amount as an exact decimal string.</summary>
        public string Amount { get; set; }

        /// <summary>Order currency code.</summary>
        public string Currency { get; set; }

        /// <summary>Optional pre-selected network code.</summary>
        public string Network { get; set; }

        /// <summary>Optional product line items (<c>null</c> when omitted or JSON null).</summary>
        public IReadOnlyList<PaymosInvoiceProduct> Products { get; set; }

        internal static PaymosInvoiceOrder FromJson(PaymosJsonObject obj)
        {
            IReadOnlyList<PaymosInvoiceProduct> products = null;
            if (obj.TryGetArray("products", out var prodArr))
            {
                var list = new List<PaymosInvoiceProduct>(prodArr.Count);
                for (var i = 0; i < prodArr.Count; i++)
                {
                    var itemObj = prodArr[i].AsObject();
                    if (itemObj == null)
                    {
                        throw new PaymosException("Invoice product entry must be a JSON object.", "invalid_response");
                    }
                    list.Add(PaymosInvoiceProduct.FromJson(itemObj));
                }
                products = Array.AsReadOnly(list.ToArray());
            }

            return new PaymosInvoiceOrder
            {
                ExternalId = PaymosServerTime.RequireString(obj, "external_id"),
                ClientId = obj.GetOptionalString("client_id"),
                Amount = PaymosServerTime.RequireString(obj, "amount"),
                Currency = PaymosServerTime.RequireString(obj, "currency"),
                Network = obj.GetOptionalString("network"),
                Products = products
            };
        }
    }

    /// <summary>
    /// On-chain transfer record inside <see cref="PaymosInvoicePayment"/>.
    /// </summary>
    public sealed class PaymosTransfer
    {
        /// <summary>Blockchain transaction hash.</summary>
        public string TxHash { get; set; }

        /// <summary>Transferred amount as a decimal string.</summary>
        public string Amount { get; set; }

        /// <summary>Transfer status.</summary>
        public string Status { get; set; }

        /// <summary>Detection Unix timestamp (seconds).</summary>
        public long CreatedAt { get; set; }

        /// <summary>Optional confirmation Unix timestamp (seconds).</summary>
        public long? ConfirmedAt { get; set; }

        /// <summary>Optional required block confirmations.</summary>
        public int? RequiredConfirmations { get; set; }

        /// <summary>Optional estimated confirmation Unix timestamp.</summary>
        public long? EstimatedConfirmationAt { get; set; }

        /// <summary>Optional block explorer URL.</summary>
        public string ExplorerUrl { get; set; }

        internal static PaymosTransfer FromJson(PaymosJsonObject obj)
        {
            return new PaymosTransfer
            {
                TxHash = PaymosServerTime.RequireString(obj, "tx_hash"),
                Amount = PaymosServerTime.RequireString(obj, "amount"),
                Status = PaymosServerTime.RequireString(obj, "status"),
                CreatedAt = PaymosServerTime.RequireInt64(obj, "created_at"),
                ConfirmedAt = obj.GetOptionalInt64("confirmed_at"),
                RequiredConfirmations = obj.GetOptionalInt32("required_confirmations"),
                EstimatedConfirmationAt = obj.GetOptionalInt64("estimated_confirmation_at"),
                ExplorerUrl = obj.GetOptionalString("explorer_url")
            };
        }
    }

    /// <summary>
    /// Payment rail details inside a <see cref="PaymosInvoice"/>.
    /// </summary>
    public sealed class PaymosInvoicePayment
    {
        /// <summary>Settlement asset symbol.</summary>
        public string Currency { get; set; }

        /// <summary>Blockchain network code.</summary>
        public string Network { get; set; }

        /// <summary>Optional numeric chain identifier.</summary>
        public long? ChainId { get; set; }

        /// <summary>Optional token contract address.</summary>
        public string ContractAddress { get; set; }

        /// <summary>Expected payment amount as a decimal string.</summary>
        public string Expected { get; set; }

        /// <summary>Optional assigned deposit address.</summary>
        public string Address { get; set; }

        /// <summary>Optional exchange rate string.</summary>
        public string ExchangeRate { get; set; }

        /// <summary>Optional paid amount string.</summary>
        public string Paid { get; set; }

        /// <summary>Optional remaining amount string.</summary>
        public string Remaining { get; set; }

        /// <summary>Optional processing fee string.</summary>
        public string Fee { get; set; }

        /// <summary>Optional net merchant credit string.</summary>
        public string Net { get; set; }

        /// <summary>Optional list of observed on-chain transfers.</summary>
        public IReadOnlyList<PaymosTransfer> Transfers { get; set; }

        internal static PaymosInvoicePayment FromJson(PaymosJsonObject obj)
        {
            IReadOnlyList<PaymosTransfer> transfers = null;
            if (obj.TryGetArray("transfers", out var arr))
            {
                var list = new List<PaymosTransfer>(arr.Count);
                for (var i = 0; i < arr.Count; i++)
                {
                    var tObj = arr[i].AsObject();
                    if (tObj != null)
                    {
                        list.Add(PaymosTransfer.FromJson(tObj));
                    }
                }
                transfers = Array.AsReadOnly(list.ToArray());
            }

            return new PaymosInvoicePayment
            {
                Currency = PaymosServerTime.RequireString(obj, "currency"),
                Network = PaymosServerTime.RequireString(obj, "network"),
                ChainId = obj.GetOptionalInt64("chain_id"),
                ContractAddress = obj.GetOptionalString("contract_address"),
                Expected = PaymosServerTime.RequireString(obj, "expected"),
                Address = obj.GetOptionalString("address"),
                ExchangeRate = obj.GetOptionalString("exchange_rate"),
                Paid = obj.GetOptionalString("paid"),
                Remaining = obj.GetOptionalString("remaining"),
                Fee = obj.GetOptionalString("fee"),
                Net = obj.GetOptionalString("net"),
                Transfers = transfers
            };
        }
    }

    /// <summary>
    /// Full Paymos invoice resource returned by <c>/v1/invoices</c> endpoints.
    /// </summary>
    public sealed class PaymosInvoice
    {
        /// <summary>Unique invoice identifier.</summary>
        public string InvoiceId { get; set; }

        /// <summary>Paymos project identifier.</summary>
        public string ProjectId { get; set; }

        /// <summary>Canonical <see cref="PaymosConstants.InvoiceStatus"/> string.</summary>
        public string Status { get; set; }

        /// <summary>True when the invoice has reached a terminal status.</summary>
        public bool IsFinal { get; set; }

        /// <summary>True for sandbox invoices.</summary>
        public bool IsTest { get; set; }

        /// <summary>Hosted Checkout URL (<c>https://checkout.paymos.io/invoice/{id}</c> or <c>https://pay.paymos.io/i/{id}</c>).</summary>
        public string PaymentUrl { get; set; }

        /// <summary>Order details.</summary>
        public PaymosInvoiceOrder Order { get; set; }

        /// <summary>Optional payment rail details once asset and network are chosen.</summary>
        public PaymosInvoicePayment Payment { get; set; }

        /// <summary>Creation Unix timestamp (seconds).</summary>
        public long CreatedAt { get; set; }

        /// <summary>Last update Unix timestamp (seconds).</summary>
        public long UpdatedAt { get; set; }

        /// <summary>Optional expiration Unix timestamp (seconds).</summary>
        public long? ExpiresAt { get; set; }

        /// <summary>Optional completion Unix timestamp (seconds).</summary>
        public long? CompletedAt { get; set; }

        /// <summary>Optional late-payment marker (Unix seconds) when funds arrived after expiration.</summary>
        public long? PaidLateAt { get; set; }

        internal static PaymosInvoice FromJson(PaymosJsonObject obj)
        {
            PaymosInvoicePayment payment = null;
            if (obj.TryGetObject("payment", out var paymentObj))
            {
                payment = PaymosInvoicePayment.FromJson(paymentObj);
            }

            return new PaymosInvoice
            {
                InvoiceId = PaymosServerTime.RequireString(obj, "invoice_id"),
                ProjectId = PaymosServerTime.RequireString(obj, "project_id"),
                Status = PaymosServerTime.RequireString(obj, "status"),
                IsFinal = PaymosServerTime.RequireBoolean(obj, "is_final"),
                IsTest = PaymosServerTime.RequireBoolean(obj, "is_test"),
                PaymentUrl = PaymosServerTime.RequireString(obj, "payment_url"),
                Order = PaymosInvoiceOrder.FromJson(PaymosServerTime.RequireObject(obj, "order")),
                Payment = payment,
                CreatedAt = PaymosServerTime.RequireInt64(obj, "created_at"),
                UpdatedAt = PaymosServerTime.RequireInt64(obj, "updated_at"),
                ExpiresAt = obj.GetOptionalInt64("expires_at"),
                CompletedAt = obj.GetOptionalInt64("completed_at"),
                PaidLateAt = obj.GetOptionalInt64("paid_late_at")
            };
        }
    }

    /// <summary>
    /// Summary invoice entry returned by <c>GET /v1/invoices</c>.
    /// </summary>
    public sealed class PaymosInvoiceListItem
    {
        /// <summary>Unique invoice identifier.</summary>
        public string InvoiceId { get; set; }

        /// <summary>Paymos project identifier.</summary>
        public string ProjectId { get; set; }

        /// <summary>Merchant external order identifier.</summary>
        public string ExternalOrderId { get; set; }

        /// <summary>Optional merchant customer identifier.</summary>
        public string ClientId { get; set; }

        /// <summary>Canonical <see cref="PaymosConstants.InvoiceStatus"/> string.</summary>
        public string Status { get; set; }

        /// <summary>True when terminal.</summary>
        public bool IsFinal { get; set; }

        /// <summary>True for sandbox invoices.</summary>
        public bool IsTest { get; set; }

        /// <summary>Amount as a decimal string.</summary>
        public string Amount { get; set; }

        /// <summary>Currency code.</summary>
        public string Currency { get; set; }

        /// <summary>Optional network code.</summary>
        public string Network { get; set; }

        /// <summary>Creation Unix timestamp (seconds).</summary>
        public long CreatedAt { get; set; }

        /// <summary>Optional expiration Unix timestamp (seconds).</summary>
        public long? ExpiresAt { get; set; }

        /// <summary>Optional completion Unix timestamp (seconds).</summary>
        public long? CompletedAt { get; set; }

        /// <summary>Optional late-payment Unix timestamp (seconds).</summary>
        public long? PaidLateAt { get; set; }

        internal static PaymosInvoiceListItem FromJson(PaymosJsonObject obj)
        {
            return new PaymosInvoiceListItem
            {
                InvoiceId = PaymosServerTime.RequireString(obj, "invoice_id"),
                ProjectId = PaymosServerTime.RequireString(obj, "project_id"),
                ExternalOrderId = PaymosServerTime.RequireString(obj, "external_order_id"),
                ClientId = obj.GetOptionalString("client_id"),
                Status = PaymosServerTime.RequireString(obj, "status"),
                IsFinal = PaymosServerTime.RequireBoolean(obj, "is_final"),
                IsTest = PaymosServerTime.RequireBoolean(obj, "is_test"),
                Amount = PaymosServerTime.RequireString(obj, "amount"),
                Currency = PaymosServerTime.RequireString(obj, "currency"),
                Network = obj.GetOptionalString("network"),
                CreatedAt = PaymosServerTime.RequireInt64(obj, "created_at"),
                ExpiresAt = obj.GetOptionalInt64("expires_at"),
                CompletedAt = obj.GetOptionalInt64("completed_at"),
                PaidLateAt = obj.GetOptionalInt64("paid_late_at")
            };
        }
    }

    /// <summary>
    /// Request payload for <c>POST /v1/withdrawals</c>. Requires a payout key (<c>rk_live_*</c> or <c>rk_test_*</c>).
    /// </summary>
    public sealed class PaymosCreateWithdrawalRequest
    {
        /// <summary>Destination blockchain wallet address.</summary>
        public string DestinationAddress { get; set; }

        /// <summary>One of the 11 withdrawal networks (<c>NEAR</c> and <c>SUI</c> are deposit-only).</summary>
        public string Network { get; set; }

        /// <summary>Settlement asset symbol.</summary>
        public string Currency { get; set; }

        /// <summary>Withdrawal amount as an exact decimal string.</summary>
        public string Amount { get; set; }

        /// <summary>Idempotent external payout identifier.</summary>
        public string ExternalOrderId { get; set; }

        /// <summary>Creates a withdrawal request.</summary>
        public PaymosCreateWithdrawalRequest(
            string destinationAddress,
            string network,
            string currency,
            string amount,
            string externalOrderId)
        {
            DestinationAddress = destinationAddress;
            Network = network;
            Currency = currency;
            Amount = amount;
            ExternalOrderId = externalOrderId;
        }

        internal PaymosJsonObject ToJsonObject()
        {
            if (string.IsNullOrWhiteSpace(DestinationAddress))
                throw new ArgumentException("DestinationAddress must not be empty.", nameof(DestinationAddress));
            if (string.IsNullOrWhiteSpace(Network))
                throw new ArgumentException("Network must not be empty.", nameof(Network));
            if (string.IsNullOrWhiteSpace(Currency))
                throw new ArgumentException("Currency must not be empty.", nameof(Currency));
            if (string.IsNullOrWhiteSpace(Amount))
                throw new ArgumentException("Amount must not be empty.", nameof(Amount));
            if (string.IsNullOrWhiteSpace(ExternalOrderId))
                throw new ArgumentException("ExternalOrderId must not be empty.", nameof(ExternalOrderId));

            var obj = new PaymosJsonObject();
            obj.Set("destination_address", PaymosJsonValue.FromString(DestinationAddress));
            obj.Set("network", PaymosJsonValue.FromString(Network));
            obj.Set("currency", PaymosJsonValue.FromString(Currency));
            obj.Set("amount", PaymosJsonValue.FromString(Amount));
            obj.Set("external_order_id", PaymosJsonValue.FromString(ExternalOrderId));
            return obj;
        }
    }

    /// <summary>
    /// Filter and pagination options for <c>GET /v1/withdrawals</c>.
    /// </summary>
    public sealed class PaymosWithdrawalListOptions
    {
        /// <summary>Maximum items per page.</summary>
        public int? Limit { get; set; }

        /// <summary>Opaque pagination cursor.</summary>
        public string Cursor { get; set; }

        /// <summary>One or more canonical <see cref="PaymosConstants.WithdrawalStatus"/> values.</summary>
        public IReadOnlyList<string> Status { get; set; }

        /// <summary>Filter by external order identifier.</summary>
        public string ExternalOrderId { get; set; }

        /// <summary>Filter created at or after this Unix timestamp (seconds).</summary>
        public long? CreatedFrom { get; set; }

        /// <summary>Filter created at or before this Unix timestamp (seconds).</summary>
        public long? CreatedTo { get; set; }

        internal string ToQueryString()
        {
            return PaymosSigner.BuildQuery(new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["limit"] = Limit,
                ["cursor"] = Cursor,
                ["status"] = Status,
                ["external_order_id"] = ExternalOrderId,
                ["created_from"] = CreatedFrom,
                ["created_to"] = CreatedTo
            });
        }
    }

    /// <summary>
    /// Withdrawal resource returned by <c>/v1/withdrawals</c> endpoints.
    /// </summary>
    public sealed class PaymosWithdrawal
    {
        /// <summary>Unique withdrawal identifier.</summary>
        public string WithdrawalId { get; set; }

        /// <summary>Merchant external payout identifier.</summary>
        public string ExternalOrderId { get; set; }

        /// <summary>Canonical <see cref="PaymosConstants.WithdrawalStatus"/> string.</summary>
        public string Status { get; set; }

        /// <summary>True when terminal.</summary>
        public bool IsFinal { get; set; }

        /// <summary>True for sandbox withdrawals.</summary>
        public bool IsTest { get; set; }

        /// <summary>Withdrawal amount as a decimal string.</summary>
        public string Amount { get; set; }

        /// <summary>Optional disclosed network fee as a decimal string.</summary>
        public string Fee { get; set; }

        /// <summary>Settlement asset symbol.</summary>
        public string Currency { get; set; }

        /// <summary>Withdrawal network code.</summary>
        public string Network { get; set; }

        /// <summary>Destination blockchain address.</summary>
        public string DestinationAddress { get; set; }

        /// <summary>Optional broadcast transaction hash.</summary>
        public string TxHash { get; set; }

        /// <summary>Optional block explorer URL.</summary>
        public string ExplorerUrl { get; set; }

        /// <summary>Creation Unix timestamp (seconds).</summary>
        public long CreatedAt { get; set; }

        /// <summary>Optional completion Unix timestamp (seconds).</summary>
        public long? CompletedAt { get; set; }

        /// <summary>Optional failure Unix timestamp (seconds).</summary>
        public long? FailedAt { get; set; }

        /// <summary>Optional cancellation Unix timestamp (seconds).</summary>
        public long? CancelledAt { get; set; }

        internal static PaymosWithdrawal FromJson(PaymosJsonObject obj)
        {
            return new PaymosWithdrawal
            {
                WithdrawalId = PaymosServerTime.RequireString(obj, "withdrawal_id"),
                ExternalOrderId = PaymosServerTime.RequireString(obj, "external_order_id"),
                Status = PaymosServerTime.RequireString(obj, "status"),
                IsFinal = PaymosServerTime.RequireBoolean(obj, "is_final"),
                IsTest = PaymosServerTime.RequireBoolean(obj, "is_test"),
                Amount = PaymosServerTime.RequireString(obj, "amount"),
                Fee = obj.GetOptionalString("fee"),
                Currency = PaymosServerTime.RequireString(obj, "currency"),
                Network = PaymosServerTime.RequireString(obj, "network"),
                DestinationAddress = PaymosServerTime.RequireString(obj, "destination_address"),
                TxHash = obj.GetOptionalString("tx_hash"),
                ExplorerUrl = obj.GetOptionalString("explorer_url"),
                CreatedAt = PaymosServerTime.RequireInt64(obj, "created_at"),
                CompletedAt = obj.GetOptionalInt64("completed_at"),
                FailedAt = obj.GetOptionalInt64("failed_at"),
                CancelledAt = obj.GetOptionalInt64("cancelled_at")
            };
        }
    }

    /// <summary>
    /// Request payload for <c>POST /v1/refunds</c>.
    /// Refund amount and destination (<c>first_sender</c>) are strictly server-calculated.
    /// </summary>
    public sealed class PaymosCreateRefundRequest
    {
        /// <summary>Settled invoice identifier to refund.</summary>
        public string InvoiceId { get; set; }

        /// <summary>Refund mode: <see cref="PaymosConstants.RefundMode.Full"/> or <see cref="PaymosConstants.RefundMode.Overpayment"/>.</summary>
        public string Mode { get; set; }

        /// <summary>Idempotent external refund identifier.</summary>
        public string ExternalOrderId { get; set; }

        /// <summary>Creates a refund request.</summary>
        public PaymosCreateRefundRequest(string invoiceId, string mode, string externalOrderId)
        {
            InvoiceId = invoiceId;
            Mode = mode;
            ExternalOrderId = externalOrderId;
        }

        internal PaymosJsonObject ToJsonObject()
        {
            if (string.IsNullOrWhiteSpace(InvoiceId))
                throw new ArgumentException("InvoiceId must not be empty.", nameof(InvoiceId));
            if (!PaymosConstants.RefundMode.IsValid(Mode))
                throw new ArgumentException("Mode must be 'full' or 'overpayment'.", nameof(Mode));
            if (string.IsNullOrWhiteSpace(ExternalOrderId))
                throw new ArgumentException("ExternalOrderId must not be empty.", nameof(ExternalOrderId));

            var obj = new PaymosJsonObject();
            obj.Set("invoice_id", PaymosJsonValue.FromString(InvoiceId));
            obj.Set("mode", PaymosJsonValue.FromString(Mode));
            obj.Set("external_order_id", PaymosJsonValue.FromString(ExternalOrderId));
            return obj;
        }
    }

    /// <summary>
    /// Filter and pagination options for <c>GET /v1/refunds</c>.
    /// <c>CreatedFrom</c> and <c>CreatedTo</c> use RFC 3339 timestamps with timezone.
    /// </summary>
    public sealed class PaymosRefundListOptions
    {
        /// <summary>Maximum items per page.</summary>
        public int? Limit { get; set; }

        /// <summary>Opaque pagination cursor.</summary>
        public string Cursor { get; set; }

        /// <summary>Filter by invoice identifier.</summary>
        public string InvoiceId { get; set; }

        /// <summary>One or more canonical <see cref="PaymosConstants.WithdrawalStatus"/> values.</summary>
        public IReadOnlyList<string> Status { get; set; }

        /// <summary>RFC 3339 start timestamp (e.g. <c>2026-01-01T00:00:00Z</c>).</summary>
        public string CreatedFrom { get; set; }

        /// <summary>RFC 3339 end timestamp.</summary>
        public string CreatedTo { get; set; }

        internal string ToQueryString()
        {
            return PaymosSigner.BuildQuery(new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["limit"] = Limit,
                ["cursor"] = Cursor,
                ["invoice_id"] = InvoiceId,
                ["status"] = Status,
                ["created_from"] = CreatedFrom,
                ["created_to"] = CreatedTo
            });
        }
    }

    /// <summary>
    /// Refund resource returned by <c>/v1/refunds</c> endpoints.
    /// </summary>
    public sealed class PaymosRefund
    {
        /// <summary>Resource type (<c>refund</c>).</summary>
        public string Type { get; set; }

        /// <summary>Project identifier.</summary>
        public string ProjectId { get; set; }

        /// <summary>Refund payout identifier (<c>withdrawal_id</c>).</summary>
        public string WithdrawalId { get; set; }

        /// <summary>Original invoice identifier.</summary>
        public string InvoiceId { get; set; }

        /// <summary>Refund mode (<c>full</c> or <c>overpayment</c>).</summary>
        public string Mode { get; set; }

        /// <summary>Merchant external refund identifier.</summary>
        public string ExternalOrderId { get; set; }

        /// <summary>Canonical <see cref="PaymosConstants.WithdrawalStatus"/> string.</summary>
        public string Status { get; set; }

        /// <summary>True when terminal.</summary>
        public bool IsFinal { get; set; }

        /// <summary>True for sandbox refunds.</summary>
        public bool IsTest { get; set; }

        /// <summary>Server-calculated refund amount as a decimal string.</summary>
        public string Amount { get; set; }

        /// <summary>Optional fee string.</summary>
        public string Fee { get; set; }

        /// <summary>Settlement asset symbol.</summary>
        public string Currency { get; set; }

        /// <summary>Network code.</summary>
        public string Network { get; set; }

        /// <summary>Destination blockchain address.</summary>
        public string DestinationAddress { get; set; }

        /// <summary>Original sender address resolved by Paymos.</summary>
        public string FirstSender { get; set; }

        /// <summary>Optional transaction hash.</summary>
        public string TxHash { get; set; }

        /// <summary>Optional block explorer URL.</summary>
        public string ExplorerUrl { get; set; }

        /// <summary>Creation Unix timestamp (seconds).</summary>
        public long CreatedAt { get; set; }

        /// <summary>Optional completion Unix timestamp (seconds).</summary>
        public long? CompletedAt { get; set; }

        /// <summary>Optional failure Unix timestamp (seconds).</summary>
        public long? FailedAt { get; set; }

        /// <summary>Optional cancellation Unix timestamp (seconds).</summary>
        public long? CancelledAt { get; set; }

        internal static PaymosRefund FromJson(PaymosJsonObject obj)
        {
            return new PaymosRefund
            {
                Type = obj.GetOptionalString("type"),
                ProjectId = obj.GetOptionalString("project_id"),
                WithdrawalId = PaymosServerTime.RequireString(obj, "withdrawal_id"),
                InvoiceId = PaymosServerTime.RequireString(obj, "invoice_id"),
                Mode = PaymosServerTime.RequireString(obj, "mode"),
                ExternalOrderId = obj.GetOptionalString("external_order_id"),
                Status = PaymosServerTime.RequireString(obj, "status"),
                IsFinal = obj.TryGetBoolean("is_final", out var isFinal) && isFinal,
                IsTest = obj.TryGetBoolean("is_test", out var isTest) && isTest,
                Amount = PaymosServerTime.RequireString(obj, "amount"),
                Fee = obj.GetOptionalString("fee"),
                Currency = PaymosServerTime.RequireString(obj, "currency"),
                Network = PaymosServerTime.RequireString(obj, "network"),
                DestinationAddress = obj.GetOptionalString("destination_address"),
                FirstSender = PaymosServerTime.RequireString(obj, "first_sender"),
                TxHash = obj.GetOptionalString("tx_hash"),
                ExplorerUrl = obj.GetOptionalString("explorer_url"),
                CreatedAt = PaymosServerTime.RequireInt64(obj, "created_at"),
                CompletedAt = obj.GetOptionalInt64("completed_at"),
                FailedAt = obj.GetOptionalInt64("failed_at"),
                CancelledAt = obj.GetOptionalInt64("cancelled_at")
            };
        }
    }

    /// <summary>
    /// Request payload for <c>POST /v1/payment-channels</c>.
    /// </summary>
    public sealed class PaymosCreatePaymentChannelRequest
    {
        /// <summary>Paymos project identifier.</summary>
        public string ProjectId { get; set; }

        /// <summary>Merchant customer or account external identifier.</summary>
        public string ExternalId { get; set; }

        /// <summary>Creates a payment channel request.</summary>
        public PaymosCreatePaymentChannelRequest(string projectId, string externalId)
        {
            ProjectId = projectId;
            ExternalId = externalId;
        }

        internal PaymosJsonObject ToJsonObject()
        {
            if (string.IsNullOrWhiteSpace(ProjectId))
                throw new ArgumentException("ProjectId must not be empty.", nameof(ProjectId));
            if (string.IsNullOrWhiteSpace(ExternalId))
                throw new ArgumentException("ExternalId must not be empty.", nameof(ExternalId));

            var obj = new PaymosJsonObject();
            obj.Set("project_id", PaymosJsonValue.FromString(ProjectId));
            obj.Set("external_id", PaymosJsonValue.FromString(ExternalId));
            return obj;
        }
    }

    /// <summary>
    /// Filter and pagination options for <c>GET /v1/payment-channels</c>.
    /// </summary>
    public sealed class PaymosPaymentChannelListOptions
    {
        /// <summary>Maximum items per page.</summary>
        public int? Limit { get; set; }

        /// <summary>Opaque pagination cursor.</summary>
        public string Cursor { get; set; }

        /// <summary>Status filters (e.g. <c>active</c>, <c>blocked</c>).</summary>
        public IReadOnlyList<string> Status { get; set; }

        /// <summary>Filter by merchant external identifier.</summary>
        public string ExternalId { get; set; }

        /// <summary>Filter by project identifier.</summary>
        public string ProjectId { get; set; }

        internal string ToQueryString()
        {
            return PaymosSigner.BuildQuery(new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["limit"] = Limit,
                ["cursor"] = Cursor,
                ["status"] = Status,
                ["external_id"] = ExternalId,
                ["project_id"] = ProjectId
            });
        }
    }

    /// <summary>
    /// Token configuration inside a provisioned <see cref="PaymosPaymentChannelNetwork"/>.
    /// </summary>
    public sealed class PaymosPaymentChannelToken
    {
        /// <summary>Asset symbol (e.g. <c>USDT</c>).</summary>
        public string Symbol { get; set; }

        /// <summary>Minimum deposit decimal string, or <c>null</c> if currently unquoted.</summary>
        public string MinimumDeposit { get; set; }

        internal static PaymosPaymentChannelToken FromJson(PaymosJsonObject obj)
        {
            return new PaymosPaymentChannelToken
            {
                Symbol = PaymosServerTime.RequireString(obj, "symbol"),
                MinimumDeposit = obj.GetOptionalString("minimum_deposit")
            };
        }
    }

    /// <summary>
    /// Per-network deposit rail status inside a <see cref="PaymosPaymentChannel"/>.
    /// </summary>
    public sealed class PaymosPaymentChannelNetwork
    {
        /// <summary>Canonical network code (e.g. <c>TRC20</c>).</summary>
        public string Network { get; set; }

        /// <summary>Provisioning status (<c>active</c>, <c>provisioning</c>, etc.).</summary>
        public string Status { get; set; }

        /// <summary>Reusable deposit address once provisioned, or <c>null</c> while provisioning.</summary>
        public string Address { get; set; }

        /// <summary>Accepted tokens on this network.</summary>
        public IReadOnlyList<PaymosPaymentChannelToken> Tokens { get; set; }

        internal static PaymosPaymentChannelNetwork FromJson(PaymosJsonObject obj)
        {
            var tokensArr = PaymosServerTime.RequireArray(obj, "tokens");
            var tokens = new List<PaymosPaymentChannelToken>(tokensArr.Count);
            for (var i = 0; i < tokensArr.Count; i++)
            {
                var tObj = tokensArr[i].AsObject();
                if (tObj != null)
                {
                    tokens.Add(PaymosPaymentChannelToken.FromJson(tObj));
                }
            }

            return new PaymosPaymentChannelNetwork
            {
                Network = PaymosServerTime.RequireString(obj, "network"),
                Status = PaymosServerTime.RequireString(obj, "status"),
                Address = obj.GetOptionalString("address"),
                Tokens = Array.AsReadOnly(tokens.ToArray())
            };
        }
    }

    /// <summary>
    /// Reusable customer deposit channel returned by <c>/v1/payment-channels</c>.
    /// </summary>
    public sealed class PaymosPaymentChannel
    {
        /// <summary>Payment channel identifier.</summary>
        public string Id { get; set; }

        /// <summary>Project identifier.</summary>
        public string ProjectId { get; set; }

        /// <summary>Merchant customer external identifier.</summary>
        public string ExternalId { get; set; }

        /// <summary>Channel status (<c>active</c>, <c>blocked</c>).</summary>
        public string Status { get; set; }

        /// <summary>True if the channel currently accepts deposits.</summary>
        public bool IsAcceptingPayments { get; set; }

        /// <summary>True if all enabled deposit rails are provisioned.</summary>
        public bool IsFullyProvisioned { get; set; }

        /// <summary>True for sandbox channels.</summary>
        public bool IsTest { get; set; }

        /// <summary>Applied processing fee percentage.</summary>
        public decimal AppliedFeePercent { get; set; }

        /// <summary>Customer fee pass-through percentage.</summary>
        public int CustomerFeePercent { get; set; }

        /// <summary>Deposit rails associated with this channel.</summary>
        public IReadOnlyList<PaymosPaymentChannelNetwork> Networks { get; set; }

        /// <summary>Creation Unix timestamp (seconds).</summary>
        public long CreatedAt { get; set; }

        /// <summary>Last update Unix timestamp (seconds).</summary>
        public long UpdatedAt { get; set; }

        internal static PaymosPaymentChannel FromJson(PaymosJsonObject obj)
        {
            var netsArr = PaymosServerTime.RequireArray(obj, "networks");
            var nets = new List<PaymosPaymentChannelNetwork>(netsArr.Count);
            for (var i = 0; i < netsArr.Count; i++)
            {
                var nObj = netsArr[i].AsObject();
                if (nObj != null)
                {
                    nets.Add(PaymosPaymentChannelNetwork.FromJson(nObj));
                }
            }

            return new PaymosPaymentChannel
            {
                Id = PaymosServerTime.RequireString(obj, "id"),
                ProjectId = PaymosServerTime.RequireString(obj, "project_id"),
                ExternalId = PaymosServerTime.RequireString(obj, "external_id"),
                Status = PaymosServerTime.RequireString(obj, "status"),
                IsAcceptingPayments = PaymosServerTime.RequireBoolean(obj, "is_accepting_payments"),
                IsFullyProvisioned = PaymosServerTime.RequireBoolean(obj, "is_fully_provisioned"),
                IsTest = PaymosServerTime.RequireBoolean(obj, "is_test"),
                AppliedFeePercent = PaymosServerTime.RequireDecimal(obj, "applied_fee_percent"),
                CustomerFeePercent = PaymosServerTime.RequireInt32(obj, "customer_fee_percent"),
                Networks = Array.AsReadOnly(nets.ToArray()),
                CreatedAt = PaymosServerTime.RequireInt64(obj, "created_at"),
                UpdatedAt = PaymosServerTime.RequireInt64(obj, "updated_at")
            };
        }
    }

    /// <summary>
    /// Request payload for <c>POST /v1/sandbox/payment-channels/{id}/simulate-deposit</c>.
    /// </summary>
    public sealed class PaymosSimulateDepositRequest
    {
        /// <summary>Simulated deposit amount as a decimal string.</summary>
        public string Amount { get; set; }

        /// <summary>Asset symbol (e.g. <c>USDT</c>).</summary>
        public string Currency { get; set; }

        /// <summary>Deposit network code (required, e.g. <c>TRC20</c>).</summary>
        public string Network { get; set; }

        /// <summary>Optional lifecycle stage (<c>confirming</c>, <c>reorged</c>, <c>confirmed</c>); omitted when null.</summary>
        public string Stage { get; set; }

        /// <summary>Creates a sandbox deposit simulation request.</summary>
        public PaymosSimulateDepositRequest(string amount, string currency, string network, string stage = null)
        {
            Amount = amount;
            Currency = currency;
            Network = network;
            Stage = stage;
        }

        internal PaymosJsonObject ToJsonObject()
        {
            if (string.IsNullOrWhiteSpace(Amount))
                throw new ArgumentException("Amount must not be empty.", nameof(Amount));
            if (string.IsNullOrWhiteSpace(Currency))
                throw new ArgumentException("Currency must not be empty.", nameof(Currency));
            if (string.IsNullOrWhiteSpace(Network))
                throw new ArgumentException("Network must not be empty.", nameof(Network));
            if (Stage != null &&
                !string.Equals(Stage, "confirming", StringComparison.Ordinal) &&
                !string.Equals(Stage, "reorged", StringComparison.Ordinal) &&
                !string.Equals(Stage, "confirmed", StringComparison.Ordinal))
            {
                throw new ArgumentException("Stage must be 'confirming', 'reorged', or 'confirmed'.", nameof(Stage));
            }

            var obj = new PaymosJsonObject();
            obj.Set("amount", PaymosJsonValue.FromString(Amount));
            obj.Set("currency", PaymosJsonValue.FromString(Currency));
            obj.Set("network", PaymosJsonValue.FromString(Network));
            if (Stage != null)
            {
                obj.Set("stage", PaymosJsonValue.FromString(Stage));
            }
            return obj;
        }
    }

    /// <summary>
    /// Query options for polling <c>GET /v1/payment-channel-deposits</c>.
    /// </summary>
    public sealed class PaymosPaymentChannelDepositFeedOptions
    {
        /// <summary>Maximum items per poll.</summary>
        public int? Limit { get; set; }

        /// <summary>Stored feed cursor to resume from.</summary>
        public string Cursor { get; set; }

        /// <summary>Filter by project identifier.</summary>
        public string ProjectId { get; set; }

        /// <summary>Filter by payment channel identifier.</summary>
        public string PaymentChannelId { get; set; }

        /// <summary>Initial sync lower bound (Unix seconds).</summary>
        public long? ConfirmedFrom { get; set; }

        internal string ToQueryString()
        {
            return PaymosSigner.BuildQuery(new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["limit"] = Limit,
                ["cursor"] = Cursor,
                ["project_id"] = ProjectId,
                ["payment_channel_id"] = PaymentChannelId,
                ["confirmed_from"] = ConfirmedFrom
            });
        }
    }

    /// <summary>
    /// Payment channel deposit resource returned by <c>/v1/payment-channel-deposits</c>.
    /// </summary>
    public sealed class PaymosPaymentChannelDeposit
    {
        /// <summary>Deposit identifier.</summary>
        public string Id { get; set; }

        /// <summary>Parent payment channel identifier.</summary>
        public string PaymentChannelId { get; set; }

        /// <summary>Project identifier.</summary>
        public string ProjectId { get; set; }

        /// <summary>Merchant customer external identifier.</summary>
        public string PaymentChannelExternalId { get; set; }

        /// <summary>Deposit status (<c>confirming</c>, <c>reorged</c>, <c>confirmed</c>).</summary>
        public string Status { get; set; }

        /// <summary>True only once confirmed and final (only credit when <c>Status == "confirmed"</c> and <c>IsFinal</c> is true).</summary>
        public bool IsFinal { get; set; }

        /// <summary>True for sandbox deposits.</summary>
        public bool IsTest { get; set; }

        /// <summary>Asset symbol.</summary>
        public string Currency { get; set; }

        /// <summary>Network code.</summary>
        public string Network { get; set; }

        /// <summary>Numeric chain identifier.</summary>
        public long ChainId { get; set; }

        /// <summary>Optional token contract address.</summary>
        public string ContractAddress { get; set; }

        /// <summary>Gross incoming amount as a decimal string.</summary>
        public string Gross { get; set; }

        /// <summary>Processing fee as a decimal string.</summary>
        public string Fee { get; set; }

        /// <summary>Net credited amount as a decimal string.</summary>
        public string Net { get; set; }

        /// <summary>Applied processing fee percentage.</summary>
        public decimal AppliedFeePercent { get; set; }

        /// <summary>Customer fee pass-through percentage.</summary>
        public int CustomerFeePercent { get; set; }

        /// <summary>Transaction hash.</summary>
        public string TxHash { get; set; }

        /// <summary>Internal transfer identifier.</summary>
        public string TransferId { get; set; }

        /// <summary>Optional sender address.</summary>
        public string SourceAddress { get; set; }

        /// <summary>Destination channel deposit address.</summary>
        public string DestinationAddress { get; set; }

        /// <summary>Block height.</summary>
        public long BlockHeight { get; set; }

        /// <summary>Optional first included block Unix timestamp.</summary>
        public long? FirstIncludedBlockTimestamp { get; set; }

        /// <summary>Optional block explorer URL.</summary>
        public string ExplorerUrl { get; set; }

        /// <summary>Creation Unix timestamp (seconds).</summary>
        public long CreatedAt { get; set; }

        /// <summary>Last update Unix timestamp (seconds).</summary>
        public long UpdatedAt { get; set; }

        /// <summary>Optional confirmation Unix timestamp (seconds).</summary>
        public long? ConfirmedAt { get; set; }

        internal static PaymosPaymentChannelDeposit FromJson(PaymosJsonObject obj)
        {
            return new PaymosPaymentChannelDeposit
            {
                Id = PaymosServerTime.RequireString(obj, "id"),
                PaymentChannelId = PaymosServerTime.RequireString(obj, "payment_channel_id"),
                ProjectId = PaymosServerTime.RequireString(obj, "project_id"),
                PaymentChannelExternalId = PaymosServerTime.RequireString(obj, "payment_channel_external_id"),
                Status = PaymosServerTime.RequireString(obj, "status"),
                IsFinal = PaymosServerTime.RequireBoolean(obj, "is_final"),
                IsTest = PaymosServerTime.RequireBoolean(obj, "is_test"),
                Currency = PaymosServerTime.RequireString(obj, "currency"),
                Network = PaymosServerTime.RequireString(obj, "network"),
                ChainId = PaymosServerTime.RequireInt64(obj, "chain_id"),
                ContractAddress = obj.GetOptionalString("contract_address"),
                Gross = PaymosServerTime.RequireString(obj, "gross"),
                Fee = PaymosServerTime.RequireString(obj, "fee"),
                Net = PaymosServerTime.RequireString(obj, "net"),
                AppliedFeePercent = PaymosServerTime.RequireDecimal(obj, "applied_fee_percent"),
                CustomerFeePercent = PaymosServerTime.RequireInt32(obj, "customer_fee_percent"),
                TxHash = PaymosServerTime.RequireString(obj, "tx_hash"),
                TransferId = PaymosServerTime.RequireString(obj, "transfer_id"),
                SourceAddress = obj.GetOptionalString("source_address"),
                DestinationAddress = PaymosServerTime.RequireString(obj, "destination_address"),
                BlockHeight = PaymosServerTime.RequireInt64(obj, "block_height"),
                FirstIncludedBlockTimestamp = obj.GetOptionalInt64("first_included_block_timestamp"),
                ExplorerUrl = obj.GetOptionalString("explorer_url"),
                CreatedAt = PaymosServerTime.RequireInt64(obj, "created_at"),
                UpdatedAt = PaymosServerTime.RequireInt64(obj, "updated_at"),
                ConfirmedAt = obj.GetOptionalInt64("confirmed_at")
            };
        }
    }

    /// <summary>
    /// Diagnostic metadata when a payment-channel deposit feed page is blocked at a specific deposit.
    /// </summary>
    public sealed class PaymosPaymentChannelDepositFeedBlockage
    {
        /// <summary>Deposit identifier blocking feed progression.</summary>
        public string DepositId { get; set; }

        /// <summary>Blockage reason code.</summary>
        public string Reason { get; set; }

        internal static PaymosPaymentChannelDepositFeedBlockage FromJson(PaymosJsonObject obj)
        {
            return new PaymosPaymentChannelDepositFeedBlockage
            {
                DepositId = PaymosServerTime.RequireString(obj, "deposit_id"),
                Reason = PaymosServerTime.RequireString(obj, "reason")
            };
        }
    }

    /// <summary>
    /// One poll page from the continuous confirmed-deposit feed (<c>GET /v1/payment-channel-deposits</c>).
    /// <see cref="NextCursor"/> is always non-null and must be stored after every poll.
    /// </summary>
    public sealed class PaymosPaymentChannelDepositFeedPage
    {
        /// <summary>Confirmed deposits in this feed page.</summary>
        public IReadOnlyList<PaymosPaymentChannelDeposit> Items { get; set; }

        /// <summary>Required cursor for resuming the next poll.</summary>
        public string NextCursor { get; set; }

        /// <summary>Optional blockage details if the feed is stalled on an unrendered deposit.</summary>
        public PaymosPaymentChannelDepositFeedBlockage Blocked { get; set; }

        internal static PaymosPaymentChannelDepositFeedPage FromJson(PaymosJsonObject obj)
        {
            var itemsArr = PaymosServerTime.RequireArray(obj, "items");
            var items = new List<PaymosPaymentChannelDeposit>(itemsArr.Count);
            for (var i = 0; i < itemsArr.Count; i++)
            {
                var itemObj = itemsArr[i].AsObject();
                if (itemObj == null)
                {
                    throw new PaymosException("Deposit feed item must be a JSON object.", "invalid_response");
                }
                items.Add(PaymosPaymentChannelDeposit.FromJson(itemObj));
            }

            PaymosPaymentChannelDepositFeedBlockage blocked = null;
            if (obj.TryGetObject("blocked", out var blockedObj))
            {
                blocked = PaymosPaymentChannelDepositFeedBlockage.FromJson(blockedObj);
            }

            return new PaymosPaymentChannelDepositFeedPage
            {
                Items = Array.AsReadOnly(items.ToArray()),
                NextCursor = PaymosServerTime.RequireString(obj, "next_cursor"),
                Blocked = blocked
            };
        }
    }

    /// <summary>
    /// Keyset-paginated list response (<c>items</c> + nullable <c>next_cursor</c>).
    /// </summary>
    public sealed class PaymosPage<T>
    {
        /// <summary>Items returned in this page.</summary>
        public IReadOnlyList<T> Items { get; }

        /// <summary>Opaque cursor for the next page, or <c>null</c> on the final page.</summary>
        public string NextCursor { get; }

        /// <summary>Creates a page container.</summary>
        public PaymosPage(IReadOnlyList<T> items, string nextCursor)
        {
            Items = items ?? Array.AsReadOnly(new T[0]);
            NextCursor = nextCursor;
        }

        internal static PaymosPage<T> FromJson(PaymosJsonObject obj, Func<PaymosJsonObject, T> itemMapper)
        {
            var arr = PaymosServerTime.RequireArray(obj, "items");
            var list = new List<T>(arr.Count);
            for (var i = 0; i < arr.Count; i++)
            {
                var itemObj = arr[i].AsObject();
                if (itemObj == null)
                {
                    throw new PaymosException("Page item must be a JSON object.", "invalid_response");
                }
                list.Add(itemMapper(itemObj));
            }

            return new PaymosPage<T>(
                Array.AsReadOnly(list.ToArray()),
                obj.GetOptionalString("next_cursor"));
        }
    }
}
