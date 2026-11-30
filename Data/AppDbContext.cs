using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SepetMarket.Models.Entities;
using SepetMarket.Services;

namespace SepetMarket.Data;

public class AppDbContext : IdentityDbContext<AppUser>
{
    private readonly ITenantService? _tenantService;

    /// <summary>
    /// EF Core Global Query Filter tarafından her sorgu çalıştırıldığında dinamik okunan aktif CompanyId.
    /// OR içermeyen saf (CompanyId = @p0) SQL üreterek B-Tree Index Seek performansını garanti eder.
    /// </summary>
    public int CurrentCompanyId => _tenantService?.RequiredCompanyId ?? 0;

    public AppDbContext(
        DbContextOptions<AppDbContext> options,
        ITenantService? tenantService = null) : base(options)
    {
        _tenantService = tenantService;
    }

    public DbSet<Company> Companies => Set<Company>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<Sale> Sales => Set<Sale>();
    public DbSet<SaleItem> SaleItems => Set<SaleItem>();
    public DbSet<Expense> Expenses => Set<Expense>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<SupportTicket> SupportTickets => Set<SupportTicket>();
    public DbSet<SupportTicketMessage> SupportTicketMessages => Set<SupportTicketMessage>();
    public DbSet<AdminAuditLog> AdminAuditLogs => Set<AdminAuditLog>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ApplyAuditLogImmutabilityGuard();
        ApplyTenantGuard();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ApplyAuditLogImmutabilityGuard();
        ApplyTenantGuard();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>
    /// Denetim kayıtlarının uygulama seviyesinde asla güncellenememesini ve silinememesini garanti eder (append-only).
    /// </summary>
    private void ApplyAuditLogImmutabilityGuard()
    {
        foreach (var entry in ChangeTracker.Entries<AdminAuditLog>())
        {
            if (entry.State == EntityState.Modified || entry.State == EntityState.Deleted)
            {
                throw new InvalidOperationException("Denetim kayıtları (AdminAuditLog) değiştirilemez veya silinemez.");
            }
        }
    }

    /// <summary>
    /// Çoklu mağaza yazma güvenliği:
    /// - Yeni eklenen her kayda oturumdaki aktif CompanyId otomatik kilitlenir (spoofing engeli).
    /// - Güncelleme/silme işlemlerinde başka mağazanın kaydına müdahale engellenir.
    /// </summary>
    private void ApplyTenantGuard()
    {
        var activeTenantId = _tenantService?.CompanyId;

        foreach (var entry in ChangeTracker.Entries<BaseEntity>())
        {
            if (entry.State == EntityState.Added)
            {
                if (activeTenantId.HasValue && activeTenantId.Value > 0)
                {
                    entry.Entity.CompanyId = activeTenantId.Value;
                }
                else if (entry.Entity.CompanyId <= 0)
                {
                    throw new InvalidOperationException("Geçerli bir mağaza (CompanyId) bilgisi olmadan kayıt eklenemez.");
                }
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Property(e => e.CompanyId).IsModified = false;
                entry.Entity.UpdatedAt = DateTime.Now;

                if (activeTenantId.HasValue && activeTenantId.Value > 0)
                {
                    var originalCompanyId = entry.OriginalValues.GetValue<int>(nameof(BaseEntity.CompanyId));
                    if (originalCompanyId != activeTenantId.Value)
                    {
                        throw new UnauthorizedAccessException("Başka bir mağazaya ait kayıt güncellenemez.");
                    }
                }
            }
            else if (entry.State == EntityState.Deleted)
            {
                if (activeTenantId.HasValue && activeTenantId.Value > 0)
                {
                    var originalCompanyId = entry.OriginalValues.GetValue<int>(nameof(BaseEntity.CompanyId));
                    if (originalCompanyId != activeTenantId.Value)
                    {
                        throw new UnauthorizedAccessException("Başka bir mağazaya ait kayıt silinemez.");
                    }
                }
            }
        }
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // 0. Multi-Tenant Global Query Filters (OR'suz saf B-Tree Index Seek uyumlu)
        // Sistem sahibi (Areas/Admin) toplu raporlarında bilinçli olarak .IgnoreQueryFilters() kullanılır.
        builder.Entity<Category>().HasQueryFilter(e => e.CompanyId == CurrentCompanyId);
        builder.Entity<Product>().HasQueryFilter(e => e.CompanyId == CurrentCompanyId);
        builder.Entity<StockMovement>().HasQueryFilter(e => e.CompanyId == CurrentCompanyId);
        builder.Entity<Sale>().HasQueryFilter(e => e.CompanyId == CurrentCompanyId);
        builder.Entity<SaleItem>().HasQueryFilter(e => e.CompanyId == CurrentCompanyId);
        builder.Entity<Expense>().HasQueryFilter(e => e.CompanyId == CurrentCompanyId);
        builder.Entity<Customer>().HasQueryFilter(e => e.CompanyId == CurrentCompanyId);
        builder.Entity<SupportTicket>().HasQueryFilter(e => e.CompanyId == CurrentCompanyId);
        builder.Entity<SupportTicketMessage>().HasQueryFilter(e => e.CompanyId == CurrentCompanyId);

        // 1. Company (Mağaza) Yapılandırması
        builder.Entity<Company>()
            .HasIndex(c => c.Code)
            .IsUnique();

        // AppUser -> Company (SuperAdmin için nullable, Restrict silme)
        builder.Entity<AppUser>()
            .HasOne(u => u.Company)
            .WithMany(c => c.Users)
            .HasForeignKey(u => u.CompanyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<AppUser>()
            .HasIndex(u => new { u.CompanyId, u.IsActive });

        // 2. Tüm BaseEntity Tablolarının Company Foreign Key İlişkileri (Multiple Cascade Path önlemek için Restrict)
        builder.Entity<Category>()
            .HasOne(e => e.Company)
            .WithMany()
            .HasForeignKey(e => e.CompanyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<Product>()
            .HasOne(e => e.Company)
            .WithMany()
            .HasForeignKey(e => e.CompanyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<StockMovement>()
            .HasOne(e => e.Company)
            .WithMany()
            .HasForeignKey(e => e.CompanyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<Sale>()
            .HasOne(e => e.Company)
            .WithMany()
            .HasForeignKey(e => e.CompanyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<SaleItem>()
            .HasOne(e => e.Company)
            .WithMany()
            .HasForeignKey(e => e.CompanyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<Expense>()
            .HasOne(e => e.Company)
            .WithMany()
            .HasForeignKey(e => e.CompanyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<Customer>()
            .HasOne(e => e.Company)
            .WithMany()
            .HasForeignKey(e => e.CompanyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<SupportTicket>()
            .HasOne(e => e.Company)
            .WithMany()
            .HasForeignKey(e => e.CompanyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<SupportTicketMessage>()
            .HasOne(e => e.Company)
            .WithMany()
            .HasForeignKey(e => e.CompanyId)
            .OnDelete(DeleteBehavior.Restrict);

        // 3. Multi-Tenant Yüksek Performanslı B-Tree Composite İndeksler (CompanyId Leading Column)
        builder.Entity<Product>()
            .HasIndex(p => new { p.CompanyId, p.Barcode })
            .IsUnique();

        builder.Entity<Product>()
            .HasIndex(p => new { p.CompanyId, p.IsActive, p.Name });

        builder.Entity<Sale>()
            .HasIndex(s => new { s.CompanyId, s.ReceiptNo })
            .IsUnique();

        builder.Entity<Sale>()
            .HasIndex(s => new { s.CompanyId, s.SaleDate });

        builder.Entity<Category>()
            .HasIndex(c => new { c.CompanyId, c.IsActive, c.Name });

        builder.Entity<StockMovement>()
            .HasIndex(sm => new { sm.CompanyId, sm.ProductId, sm.CreatedAt });

        builder.Entity<Expense>()
            .HasIndex(e => new { e.CompanyId, e.ExpenseDate });

        builder.Entity<Customer>()
            .HasIndex(c => new { c.CompanyId, c.FullName });

        builder.Entity<SaleItem>()
            .HasIndex(si => new { si.CompanyId, si.SaleId });

        builder.Entity<SaleItem>()
            .HasIndex(si => new { si.CompanyId, si.ProductId });

        // 4. Domain İlişkileri
        // Kategori silindiğinde altındaki ürünlerin yanlışlıkla silinmesini engelle (Restrict)
        builder.Entity<Product>()
            .HasOne(p => p.Category)
            .WithMany(c => c.Products)
            .HasForeignKey(p => p.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        // Ürün silindiğinde geçmiş satış kalemlerinin ve stok hareketlerinin silinmesini engelle
        builder.Entity<SaleItem>()
            .HasOne(si => si.Product)
            .WithMany(p => p.SaleItems)
            .HasForeignKey(si => si.ProductId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<StockMovement>()
            .HasOne(sm => sm.Product)
            .WithMany(p => p.StockMovements)
            .HasForeignKey(sm => sm.ProductId)
            .OnDelete(DeleteBehavior.Restrict);

        // Satış (Sale) ile Satış Kalemleri (SaleItem) ilişkisi
        builder.Entity<SaleItem>()
            .HasOne(si => si.Sale)
            .WithMany(s => s.SaleItems)
            .HasForeignKey(si => si.SaleId)
            .OnDelete(DeleteBehavior.Cascade);

        // Satış (Sale) ile Cari Müşteri (Customer) ilişkisi
        builder.Entity<Sale>()
            .HasOne(s => s.Customer)
            .WithMany(c => c.Sales)
            .HasForeignKey(s => s.CustomerId)
            .OnDelete(DeleteBehavior.SetNull);

        // 5. Kurucu Denetim Kayıtları (AdminAuditLog) İndeksleri
        builder.Entity<AdminAuditLog>()
            .HasIndex(a => a.CreatedAt);

        builder.Entity<AdminAuditLog>()
            .HasIndex(a => new { a.ActorUserId, a.CreatedAt });

        builder.Entity<AdminAuditLog>()
            .HasIndex(a => new { a.TargetCompanyId, a.CreatedAt });

        builder.Entity<AdminAuditLog>()
            .HasIndex(a => new { a.Category, a.Severity, a.CreatedAt });

        // 6. Mağaza Destek Talepleri (SupportTicket & SupportTicketMessage) İlişki ve İndeksleri
        builder.Entity<SupportTicket>()
            .HasIndex(t => new { t.CompanyId, t.TicketNo })
            .IsUnique();

        builder.Entity<SupportTicket>()
            .HasIndex(t => new { t.CompanyId, t.Status, t.LastMessageAt });

        builder.Entity<SupportTicket>()
            .HasIndex(t => new { t.Status, t.Priority, t.LastMessageAt });

        builder.Entity<SupportTicketMessage>()
            .HasOne(m => m.Ticket)
            .WithMany(t => t.Messages)
            .HasForeignKey(m => m.TicketId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Entity<SupportTicketMessage>()
            .HasIndex(m => new { m.CompanyId, m.TicketId, m.CreatedAt });
    }
}
