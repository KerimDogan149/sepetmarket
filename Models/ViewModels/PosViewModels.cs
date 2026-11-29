using System.Text.Json.Serialization;
using SepetMarket.Data;
using SepetMarket.Models.Entities;
using SepetMarket.Models.Enums;

namespace SepetMarket.Models.ViewModels;

public class PosIndexViewModel
{
    public List<Product> Products { get; set; } = new();
    public List<Category> Categories { get; set; } = new();
    public List<Customer> Customers { get; set; } = new();
    public List<Sale> RecentSales { get; set; } = new();
    public string CashierName { get; set; } = string.Empty;
}

public class PosCheckoutRequest
{
    public List<PosBasketItemDto> Items { get; set; } = new();

    [JsonConverter(typeof(FlexibleDecimalJsonConverter))]
    public decimal DiscountAmount { get; set; }

    public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.Cash;

    [JsonConverter(typeof(FlexibleDecimalJsonConverter))]
    public decimal CashPaid { get; set; }

    [JsonConverter(typeof(FlexibleDecimalJsonConverter))]
    public decimal CardPaid { get; set; }

    public int? CustomerId { get; set; }
    public bool IsDelivery { get; set; }
    public string? CustomerName { get; set; }
    public string? CustomerPhone { get; set; }
    public string? DeliveryAddress { get; set; }
    public string? SaleNote { get; set; }
    public List<PosSplitPaymentItemDto>? SplitPayments { get; set; }
}

public class PosSplitPaymentItemDto
{
    public string Type { get; set; } = "card"; // "card", "cash", "meal", "credit"
    public string Title { get; set; } = "Kredi Kartı";

    [JsonConverter(typeof(FlexibleDecimalJsonConverter))]
    public decimal Amount { get; set; }

    public string? Note { get; set; }
    public string? ApprovalCode { get; set; }
}

public class PosCreateCustomerRequest
{
    public string FullName { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string? Address { get; set; }

    [JsonConverter(typeof(FlexibleDecimalJsonConverter))]
    public decimal CreditLimit { get; set; } = 5000m;

    public string? Note { get; set; }
}

public class PosCustomerDebtPaymentRequest
{
    public int CustomerId { get; set; }

    [JsonConverter(typeof(FlexibleDecimalJsonConverter))]
    public decimal Amount { get; set; }

    public string? Note { get; set; }
}

public class PosBasketItemDto
{
    public int ProductId { get; set; }
    public string Barcode { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    [JsonConverter(typeof(FlexibleDecimalJsonConverter))]
    public decimal Quantity { get; set; } = 1m;

    [JsonConverter(typeof(FlexibleDecimalJsonConverter))]
    public decimal UnitPrice { get; set; }

    public int TaxRate { get; set; } = 20;
    public bool IsMisc { get; set; }

    [JsonConverter(typeof(FlexibleNullableDecimalJsonConverter))]
    public decimal? WeightKg { get; set; }
}

public class PosRefundRequest
{
    public int? SaleId { get; set; }
    public string? ReceiptNo { get; set; }
    public string? Reason { get; set; }
    public string? RefundDetails { get; set; }
}

public class PosDiscountValidationRequest
{
    public List<PosBasketItemDto> Items { get; set; } = new();

    [JsonConverter(typeof(FlexibleNullableDecimalJsonConverter))]
    public decimal? DiscountAmount { get; set; }

    [JsonConverter(typeof(FlexibleNullableDecimalJsonConverter))]
    public decimal? DiscountPercent { get; set; }
}


