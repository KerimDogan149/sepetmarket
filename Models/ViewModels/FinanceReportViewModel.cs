using SepetMarket.Models.Enums;

namespace SepetMarket.Models.ViewModels;

public class FinanceReportViewModel
{
    public string Period { get; set; } = "month";
    public string PeriodLabel { get; set; } = "Bu Ay";
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }

    // Ana Finansal KPI'lar
    public decimal TotalSubTotal { get; set; }
    public decimal TotalDiscounts { get; set; }
    public decimal TotalRevenue { get; set; }
    public decimal TotalTaxAmount { get; set; }
    public decimal TotalCostOfGoodsSold { get; set; }
    public decimal GrossProfit { get; set; }
    public decimal GrossMarginPercent { get; set; }

    public decimal TotalExpenses { get; set; }
    public int ExpenseCount { get; set; }

    public decimal NetProfit { get; set; }
    public decimal NetMarginPercent { get; set; }

    // Satış & İade Metrikleri
    public int ActiveSalesCount { get; set; }
    public decimal AverageBasketAmount { get; set; }
    public int CancelledSalesCount { get; set; }
    public decimal CancelledSalesAmount { get; set; }
    public decimal ReturnRatePercent { get; set; }

    // Ödeme Kanalları Kırılımı
    public decimal CashTotal { get; set; }
    public decimal CardTotal { get; set; }
    public decimal MealCardTotal { get; set; }
    public decimal CreditAccountTotal { get; set; }
    public decimal SplitTotal { get; set; }

    // Detay Listeleri
    public List<TaxBreakdownItem> TaxBreakdowns { get; set; } = new();
    public List<DailyFinancePoint> DailyTrend { get; set; } = new();
    public List<ProductPerformanceItem> TopSellingProducts { get; set; } = new();
    public List<ProductReturnItem> MostReturnedProducts { get; set; } = new();
    public List<CategoryPerformanceItem> CategoryPerformances { get; set; } = new();
    public List<ExpenseBreakdownItem> ExpenseBreakdowns { get; set; } = new();
    public List<CashierPerformanceItem> CashierPerformances { get; set; } = new();
}

public class TaxBreakdownItem
{
    public int TaxRate { get; set; }
    public decimal NetBaseAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal GrossAmount { get; set; }
}

public class DailyFinancePoint
{
    public string Label { get; set; } = string.Empty;
    public decimal Revenue { get; set; }
    public decimal Expenses { get; set; }
    public decimal NetProfit { get; set; }
}

public class ProductPerformanceItem
{
    public int ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string Barcode { get; set; } = string.Empty;
    public string Unit { get; set; } = "Adet";
    public decimal TotalQuantity { get; set; }
    public decimal TotalRevenue { get; set; }
    public decimal TotalProfit { get; set; }
    public int ReceiptCount { get; set; }
    public bool IsMisc { get; set; }
}

public class ProductReturnItem
{
    public int ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string Barcode { get; set; } = string.Empty;
    public string Unit { get; set; } = "Adet";
    public decimal ReturnedQuantity { get; set; }
    public decimal ReturnedAmount { get; set; }
    public int CancelledReceiptCount { get; set; }
    public bool IsMisc { get; set; }
}

public class CategoryPerformanceItem
{
    public string CategoryName { get; set; } = string.Empty;
    public decimal TotalQuantity { get; set; }
    public decimal TotalRevenue { get; set; }
    public decimal TotalProfit { get; set; }
    public decimal SharePercent { get; set; }
}

public class ExpenseBreakdownItem
{
    public ExpenseCategory Category { get; set; }
    public string CategoryName { get; set; } = string.Empty;
    public int Count { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal SharePercent { get; set; }
}

public class CashierPerformanceItem
{
    public string CashierName { get; set; } = string.Empty;
    public int SalesCount { get; set; }
    public decimal TotalRevenue { get; set; }
    public int CancelledCount { get; set; }
}
