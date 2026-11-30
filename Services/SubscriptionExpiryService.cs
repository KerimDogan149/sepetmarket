using Microsoft.EntityFrameworkCore;
using SepetMarket.Data;

namespace SepetMarket.Services;

/// <summary>
/// Abonelik bitiş tarihi (SubscriptionEndDate) geçmiş mağazaları otomatik olarak pasife alan arka plan servisi.
/// Uygulama açılışında ve düzenli aralıklarla tek bir toplu SQL UPDATE çalıştırır.
/// </summary>
public class SubscriptionExpiryService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<SubscriptionExpiryService> _logger;
    private static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(30);

    public SubscriptionExpiryService(
        IServiceScopeFactory scopeFactory,
        ILogger<SubscriptionExpiryService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    /// <summary>
    /// Bitiş tarihi bugünden önce olan aktif mağazaları anında pasife çeker.
    /// </summary>
    public static async Task<int> SyncExpiredCompaniesAsync(AppDbContext context, CancellationToken cancellationToken = default)
    {
        var today = DateTime.Today;
        var now = DateTime.Now;

        return await context.Companies
            .Where(c => c.IsActive && c.SubscriptionEndDate != null && c.SubscriptionEndDate < today)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(c => c.IsActive, false)
                .SetProperty(c => c.UpdatedAt, now),
                cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = _scopeFactory.CreateAsyncScope();
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var deactivatedCount = await SyncExpiredCompaniesAsync(dbContext, stoppingToken);

                if (deactivatedCount > 0)
                {
                    _logger.LogInformation("{Count} adet abonelik süresi dolmuş mağaza otomatik olarak pasife alındı.", deactivatedCount);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Abonelik süresi otomatik kontrolü sırasında hata oluştu.");
            }

            try
            {
                await Task.Delay(CheckInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
