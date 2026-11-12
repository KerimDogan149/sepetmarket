using SepetMarket.Models.Entities;

namespace SepetMarket.Models.ViewModels;

public class DashboardViewModel
{
    public int TodaySalesCount { get; set; }
    public decimal TodayRevenue { get; set; }
    public decimal TodayCashTotal { get; set; }
    public decimal TodayCardTotal { get; set; }

    public int TotalActiveProducts { get; set; }
    public int CriticalStockCount { get; set; }

    public List<Product> CriticalStockProducts { get; set; } = new();
    public List<Sale> RecentSales { get; set; } = new();
}

