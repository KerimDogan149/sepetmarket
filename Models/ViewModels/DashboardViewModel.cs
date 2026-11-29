using SepetMarket.Models.Entities;

namespace SepetMarket.Models.ViewModels;

public class DashboardViewModel
{
    public string UserDisplayName { get; set; } = string.Empty;

    // Bugünkü Satış & Kârlılık
    public int TodaySalesCount { get; set; }
    public int TodayCancelledCount { get; set; }
    public decimal TodayRevenue { get; set; }
    public decimal YesterdayRevenue { get; set; }
    public decimal? RevenueChangePercent { get; set; }
    public decimal TodayAverageBasket { get; set; }
    public decimal TodayGrossProfit { get; set; }
    public decimal TodayExpenses { get; set; }

    // Ödeme Dağılımı (Bugün)
    public decimal TodayCashTotal { get; set; }
    public decimal TodayCardTotal { get; set; }
    public decimal TodayMealCardTotal { get; set; }
    public decimal TodayCreditAccountTotal { get; set; }
    public decimal TodaySplitTotal { get; set; }

    // Ürün, Stok & Cari
    public int TotalActiveProducts { get; set; }
    public int WeighableProductsCount { get; set; }
    public int CriticalStockCount { get; set; }
    public decimal TotalCreditReceivable { get; set; }
    public int DebtorCustomerCount { get; set; }

    // Grafikler & Listeler
    public List<DashboardTrendPoint> Last7DaysTrend { get; set; } = new();
    public List<DashboardTopProductItem> TodayTopProducts { get; set; } = new();
    public List<Product> CriticalStockProducts { get; set; } = new();
    public List<Sale> RecentSales { get; set; } = new();
}

public class DashboardTrendPoint
{
    public string Label { get; set; } = string.Empty;
    public decimal Revenue { get; set; }
    public int SalesCount { get; set; }
}

public class DashboardTopProductItem
{
    public int ProductId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Unit { get; set; } = "Adet";
    public decimal Quantity { get; set; }
    public decimal Revenue { get; set; }
    public bool IsMisc { get; set; }
}
