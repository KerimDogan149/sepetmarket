using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SepetMarket.Areas.Admin.Models;
using SepetMarket.Constants;
using SepetMarket.Data;
using SepetMarket.Models.Entities;
using SepetMarket.Models.ViewModels;
using SepetMarket.Services;

namespace SepetMarket.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = AppRoles.PlatformAdmins)]
public class CompaniesController : Controller
{
    private readonly AppDbContext _context;
    private readonly UserManager<AppUser> _userManager;
    private readonly ITenantService _tenantService;
    private readonly IAdminAuditService _auditService;

    public CompaniesController(
        AppDbContext context,
        UserManager<AppUser> userManager,
        ITenantService tenantService,
        IAdminAuditService auditService)
    {
        _context = context;
        _userManager = userManager;
        _tenantService = tenantService;
        _auditService = auditService;
    }

    public async Task<IActionResult> Index(string? search = null, string status = "all", bool sortByExpiry = false, int page = 1, bool openCreate = false)
    {
        if (_tenantService.IsImpersonating)
        {
            _tenantService.ClearImpersonatedCompany();
        }

        // Abonelik süresi dolmuş mağazaları anlık olarak pasife çek
        await SubscriptionExpiryService.SyncExpiredCompaniesAsync(_context);

        var today = DateTime.Today;
        var tomorrow = today.AddDays(1);

        // Üst 4 KPI kartı (tüm sistemin genel özeti - hafif SQL sayımları)
        var totalCount = await _context.Companies.AsNoTracking().CountAsync();
        var activeCount = await _context.Companies.AsNoTracking().CountAsync(c => c.IsActive);
        var passiveCount = totalCount - activeCount;
        var trialCount = await _context.Companies.AsNoTracking().CountAsync(c => c.IsTrial);
        var totalUsersAcrossCompanies = await _context.Users.AsNoTracking().CountAsync(u => u.CompanyId != null);

        // Filtrelenmiş SQL sorgusu (LIMIT / OFFSET sayfalama)
        var query = _context.Companies.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim();
            query = query.Where(c =>
                c.Name.Contains(q) ||
                c.Code.Contains(q) ||
                (c.Phone != null && c.Phone.Contains(q)));
        }

        query = status switch
        {
            "active" => query.Where(c => c.IsActive),
            "passive" => query.Where(c => !c.IsActive),
            "trial" => query.Where(c => c.IsTrial),
            "expired" => query.Where(c => c.SubscriptionEndDate != null && c.SubscriptionEndDate < today),
            _ => query
        };

        if (sortByExpiry)
        {
            // Yalnızca süresi henüz dolmamış ve bitiş tarihi tanımlı mağazaları en yakından uzağa sırala
            query = query
                .Where(c => c.SubscriptionEndDate != null && c.SubscriptionEndDate >= today)
                .OrderBy(c => c.SubscriptionEndDate);
        }
        else
        {
            query = query
                .OrderByDescending(c => c.IsActive)
                .ThenByDescending(c => c.CreatedAt);
        }

        var pagedCompanies = await PagedResult<Company>.CreateAsync(query, page, pageSize: 10);
        var pageCompanyIds = pagedCompanies.Items.Select(c => c.Id).ToList();

        // Sadece mevcut sayfadaki (en fazla 10) mağazanın kapasite ve aktivite metriklerini çek
        var userCounts = pageCompanyIds.Count == 0
            ? new Dictionary<int, int>()
            : await _context.Users
                .AsNoTracking()
                .Where(u => u.CompanyId != null && pageCompanyIds.Contains(u.CompanyId.Value))
                .GroupBy(u => u.CompanyId!.Value)
                .Select(g => new { CompanyId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.CompanyId, x => x.Count);

        var productCounts = pageCompanyIds.Count == 0
            ? new Dictionary<int, int>()
            : await _context.Products
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(p => pageCompanyIds.Contains(p.CompanyId))
                .GroupBy(p => p.CompanyId)
                .Select(g => new { CompanyId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.CompanyId, x => x.Count);

        var activityStats = pageCompanyIds.Count == 0
            ? new Dictionary<int, (int TransactionCount, int TodayTransactionCount, DateTime? LastActivityAt)>()
            : (await _context.Sales
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(s => pageCompanyIds.Contains(s.CompanyId))
                .GroupBy(s => s.CompanyId)
                .Select(g => new
                {
                    CompanyId = g.Key,
                    TransactionCount = g.Count(),
                    TodayTransactionCount = g.Count(s => s.SaleDate >= today && s.SaleDate < tomorrow),
                    LastActivityAt = (DateTime?)g.Max(s => s.SaleDate)
                })
                .ToListAsync())
                .ToDictionary(x => x.CompanyId, x => (x.TransactionCount, x.TodayTransactionCount, x.LastActivityAt));

        var pageItems = pagedCompanies.Items.Select(c =>
        {
            userCounts.TryGetValue(c.Id, out var uCount);
            productCounts.TryGetValue(c.Id, out var pCount);
            activityStats.TryGetValue(c.Id, out var aStat);

            return new AdminCompanySummaryItem
            {
                Id = c.Id,
                Name = c.Name,
                Code = c.Code,
                Phone = c.Phone,
                City = c.City,
                District = c.District,
                IsActive = c.IsActive,
                CreatedAt = c.CreatedAt,
                SubscriptionStartDate = c.SubscriptionStartDate,
                SubscriptionEndDate = c.SubscriptionEndDate,
                IsTrial = c.IsTrial,
                UserCount = uCount,
                ProductCount = pCount,
                TransactionCount = aStat.TransactionCount,
                TodayTransactionCount = aStat.TodayTransactionCount,
                LastActivityAt = aStat.LastActivityAt
            };
        }).ToList();

        ViewBag.OpenCreateModal = openCreate;
        ViewBag.RawCompanies = pagedCompanies.Items.ToDictionary(c => c.Id);

        var vm = new AdminCompaniesIndexViewModel
        {
            Search = search,
            StatusFilter = status,
            SortByExpiry = sortByExpiry,
            TotalCount = totalCount,
            ActiveCount = activeCount,
            PassiveCount = passiveCount,
            TrialCount = trialCount,
            TotalUsersAcrossCompanies = totalUsersAcrossCompanies,
            PagedCompanies = new PagedResult<AdminCompanySummaryItem>
            {
                Items = pageItems,
                PageNumber = pagedCompanies.PageNumber,
                PageSize = pagedCompanies.PageSize,
                TotalCount = pagedCompanies.TotalCount
            }
        };

        return View(vm);
    }

    public async Task<IActionResult> Details(int id)
    {
        await SubscriptionExpiryService.SyncExpiredCompaniesAsync(_context);

        var company = await _context.Companies
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id);

        if (company == null)
        {
            TempData["Error"] = "Mağaza bulunamadı.";
            return RedirectToAction(nameof(Index));
        }

        var today = DateTime.Today;
        var tomorrow = today.AddDays(1);
        var sevenDaysAgo = today.AddDays(-7);

        var categoryCount = await _context.Categories.IgnoreQueryFilters().AsNoTracking().CountAsync(c => c.CompanyId == id);
        var productCount = await _context.Products.IgnoreQueryFilters().AsNoTracking().CountAsync(p => p.CompanyId == id);
        var activeProductCount = await _context.Products.IgnoreQueryFilters().AsNoTracking()
            .CountAsync(p => p.CompanyId == id && p.IsActive);

        var activitySummary = await _context.Sales
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(s => s.CompanyId == id)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Count = g.Count(),
                TodayCount = g.Count(s => s.SaleDate >= today && s.SaleDate < tomorrow),
                Last7Count = g.Count(s => s.SaleDate >= sevenDaysAgo && s.SaleDate < tomorrow),
                LastActivityAt = (DateTime?)g.Max(s => s.SaleDate)
            })
            .FirstOrDefaultAsync();

        var users = await _context.Users
            .AsNoTracking()
            .Where(u => u.CompanyId == id)
            .OrderByDescending(u => u.IsActive)
            .ThenBy(u => u.FullName)
            .ToListAsync();

        var userIds = users.Select(u => u.Id).ToList();
        var userRoles = await (
            from ur in _context.UserRoles.AsNoTracking()
            join r in _context.Roles.AsNoTracking() on ur.RoleId equals r.Id
            where userIds.Contains(ur.UserId)
            select new { ur.UserId, RoleName = r.Name ?? "" }
        ).ToListAsync();
        var roleLookup = userRoles.GroupBy(x => x.UserId).ToDictionary(g => g.Key, g => g.First().RoleName);

        var vm = new AdminCompanyDetailsViewModel
        {
            Id = company.Id,
            Name = company.Name,
            Code = company.Code,
            Phone = company.Phone,
            City = company.City,
            District = company.District,
            Address = company.Address,
            TaxNumber = company.TaxNumber,
            TaxOffice = company.TaxOffice,
            ReceiptHeader = company.ReceiptHeader,
            ReceiptFooter = company.ReceiptFooter,
            ReceiptSubFooter = company.ReceiptSubFooter,
            SubscriptionStartDate = company.SubscriptionStartDate,
            SubscriptionEndDate = company.SubscriptionEndDate,
            IsTrial = company.IsTrial,
            IsActive = company.IsActive,
            CreatedAt = company.CreatedAt,
            CategoryCount = categoryCount,
            ProductCount = productCount,
            ActiveProductCount = activeProductCount,
            TransactionCount = activitySummary?.Count ?? 0,
            TodayTransactionCount = activitySummary?.TodayCount ?? 0,
            Last7DaysTransactionCount = activitySummary?.Last7Count ?? 0,
            LastActivityAt = activitySummary?.LastActivityAt,
            Users = users.Select(u => new AdminGlobalUserItem
            {
                Id = u.Id,
                FullName = u.FullName,
                Email = u.Email ?? string.Empty,
                PhoneNumber = u.PhoneNumber,
                CompanyId = u.CompanyId,
                CompanyName = company.Name,
                Role = roleLookup.TryGetValue(u.Id, out var r) ? r : AppRoles.Cashier,
                IsActive = u.IsActive,
                CreatedAt = u.CreatedAt
            }).OrderByDescending(u => u.Role == AppRoles.CompanyAdmin).ThenBy(u => u.FullName).ToList()
        };

        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CreateCompanyViewModel model)
    {
        if (!ModelState.IsValid)
        {
            var firstError = ModelState.Values.SelectMany(v => v.Errors).FirstOrDefault()?.ErrorMessage
                ?? "Lütfen tüm zorunlu alanları doğru doldurunuz.";
            TempData["Error"] = firstError;
            return RedirectToAction(nameof(Index));
        }

        // Mağaza telefonu doğrulama ve standart formatlama
        if (!TryFormatTrPhone(model.Phone, out var formattedStorePhone))
        {
            TempData["Error"] = "Mağaza telefon numarası 0 ile başlayan 11 rakamdan oluşmalıdır (Örn: 0212 555 00 00).";
            return RedirectToAction(nameof(Index));
        }

        // Yönetici telefonu doğrulama ve standart formatlama
        if (!TryFormatTrPhone(model.AdminPhone, out var formattedAdminPhone))
        {
            TempData["Error"] = "Yönetici telefon numarası 0 ile başlayan 11 rakamdan oluşmalıdır (Örn: 0532 123 45 67).";
            return RedirectToAction(nameof(Index));
        }

        // Abonelik tarih aralığı doğrulaması (Zorunlu)
        if (!model.SubscriptionStartDate.HasValue || !model.SubscriptionEndDate.HasValue)
        {
            TempData["Error"] = "Abonelik başlangıç ve bitiş tarihleri zorunludur.";
            return RedirectToAction(nameof(Index));
        }

        if (model.SubscriptionEndDate.Value.Date < model.SubscriptionStartDate.Value.Date)
        {
            TempData["Error"] = "Abonelik bitiş tarihi, başlangıç tarihinden önce olamaz.";
            return RedirectToAction(nameof(Index));
        }

        // İl, İlçe ve Açık Adres doğrulaması
        if (string.IsNullOrWhiteSpace(model.City) || string.IsNullOrWhiteSpace(model.District) || string.IsNullOrWhiteSpace(model.Address))
        {
            TempData["Error"] = "İl, ilçe ve açık adres bilgilerinin tamamı zorunludur.";
            return RedirectToAction(nameof(Index));
        }

        // Benzersiz Mağaza Kodunu otomatik üret
        var code = await GenerateUniqueCompanyCodeAsync(model.Name);

        var adminEmail = model.AdminEmail.Trim();
        if (await _userManager.FindByEmailAsync(adminEmail) != null || await _userManager.FindByNameAsync(adminEmail) != null)
        {
            TempData["Error"] = $"'{adminEmail}' e-posta adresi sistemde zaten kayıtlı.";
            return RedirectToAction(nameof(Index));
        }

        // Mağaza + İlk CompanyAdmin hesabını atomik transaction içinde oluştur
        await using var transaction = await _context.Database.BeginTransactionAsync();
        try
        {
            var company = new Company
            {
                Name = model.Name.Trim(),
                Code = code,
                Phone = formattedStorePhone,
                City = string.IsNullOrWhiteSpace(model.City) ? null : model.City.Trim(),
                District = string.IsNullOrWhiteSpace(model.District) ? null : model.District.Trim(),
                Address = string.IsNullOrWhiteSpace(model.Address) ? null : model.Address.Trim(),
                TaxNumber = string.IsNullOrWhiteSpace(model.TaxNumber) ? null : model.TaxNumber.Trim(),
                TaxOffice = string.IsNullOrWhiteSpace(model.TaxOffice) ? null : model.TaxOffice.Trim(),
                ReceiptHeader = string.IsNullOrWhiteSpace(model.ReceiptHeader) ? model.Name.Trim() : model.ReceiptHeader.Trim(),
                ReceiptFooter = string.IsNullOrWhiteSpace(model.ReceiptFooter)
                    ? "Bizi tercih ettiğiniz için teşekkür ederiz."
                    : model.ReceiptFooter.Trim(),
                ReceiptSubFooter = string.IsNullOrWhiteSpace(model.ReceiptSubFooter)
                    ? "MALİ DEĞERİ YOKTUR - BİLGİ FİŞİDİR"
                    : model.ReceiptSubFooter.Trim(),
                SubscriptionStartDate = model.SubscriptionStartDate ?? (model.SubscriptionEndDate.HasValue ? DateTime.Today : null),
                SubscriptionEndDate = model.SubscriptionEndDate,
                IsTrial = model.IsTrial,
                IsActive = !model.SubscriptionEndDate.HasValue || model.SubscriptionEndDate.Value.Date >= DateTime.Today,
                CreatedAt = DateTime.Now
            };

            _context.Companies.Add(company);
            await _context.SaveChangesAsync();

            var adminUser = new AppUser
            {
                FullName = model.AdminFullName.Trim(),
                UserName = adminEmail,
                Email = adminEmail,
                PhoneNumber = formattedAdminPhone,
                EmailConfirmed = true,
                CompanyId = company.Id,
                IsActive = true,
                CreatedAt = DateTime.Now
            };

            var createResult = await _userManager.CreateAsync(adminUser, model.AdminPassword);
            if (!createResult.Succeeded)
            {
                await transaction.RollbackAsync();
                TempData["Error"] = "Yönetici hesabı oluşturulamadı: " + string.Join(" ", createResult.Errors.Select(e => e.Description));
                return RedirectToAction(nameof(Index));
            }

            await _userManager.AddToRoleAsync(adminUser, AppRoles.CompanyAdmin);

            await transaction.CommitAsync();

            var editionLabel = company.IsTrial ? "Deneme Sürümü" : "Abonelik";
            await _auditService.LogAsync(new AdminAuditEntry
            {
                Category = AuditCategories.Company,
                Action = "CompanyCreated",
                Severity = AuditSeverities.Critical,
                TargetCompanyId = company.Id,
                TargetCompanyName = company.Name,
                TargetEntityId = company.Id.ToString(),
                Summary = $"Yeni mağaza açıldı: '{company.Name}' ({company.Code}) · {editionLabel} ({company.SubscriptionStartDate?.ToString("dd.MM.yyyy")} - {company.SubscriptionEndDate?.ToString("dd.MM.yyyy")}) · Yönetici: {adminUser.Email}",
                NewValues = new
                {
                    MagazaAdi = company.Name,
                    MagazaKodu = company.Code,
                    Telefon = company.Phone,
                    Konum = $"{company.District} / {company.City}",
                    Surum = editionLabel,
                    Baslangic = company.SubscriptionStartDate?.ToString("dd.MM.yyyy"),
                    Bitis = company.SubscriptionEndDate?.ToString("dd.MM.yyyy"),
                    Aktif = company.IsActive,
                    IlkYonetici = adminUser.Email
                }
            });

            TempData["Success"] = $"'{company.Name}' ({company.Code}) mağazası ve '{adminUser.Email}' yönetici hesabı başarıyla oluşturuldu.";
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();
            TempData["Error"] = "Mağaza oluşturulurken beklenmeyen bir hata oluştu: " + ex.Message;
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(EditCompanyViewModel model)
    {
        if (!ModelState.IsValid)
        {
            var firstError = ModelState.Values.SelectMany(v => v.Errors).FirstOrDefault()?.ErrorMessage
                ?? "Lütfen form alanlarını kontrol ediniz.";
            TempData["Error"] = firstError;
            return RedirectToAction(nameof(Index));
        }

        if (!TryFormatTrPhone(model.Phone, out var formattedStorePhone))
        {
            TempData["Error"] = "Mağaza telefon numarası 0 ile başlayan 11 rakamdan oluşmalıdır (Örn: 0212 555 00 00).";
            return RedirectToAction(nameof(Index));
        }

        if (model.SubscriptionStartDate.HasValue && model.SubscriptionEndDate.HasValue
            && model.SubscriptionEndDate.Value.Date < model.SubscriptionStartDate.Value.Date)
        {
            TempData["Error"] = "Abonelik bitiş tarihi, başlangıç tarihinden önce olamaz.";
            return RedirectToAction(nameof(Index));
        }

        var company = await _context.Companies.FirstOrDefaultAsync(c => c.Id == model.Id);
        if (company == null)
        {
            TempData["Error"] = "Mağaza bulunamadı.";
            return RedirectToAction(nameof(Index));
        }

        // Denetim için eski değerleri kaydet
        var oldSnapshot = new
        {
            MagazaAdi = company.Name,
            Telefon = company.Phone,
            Konum = $"{company.District} / {company.City}".Trim(' ', '/'),
            Adres = company.Address,
            VergiDairesi = company.TaxOffice,
            VergiNo = company.TaxNumber,
            Surum = company.IsTrial ? "Deneme Sürümü" : (company.SubscriptionEndDate.HasValue ? "Abonelik" : "Süresiz"),
            Baslangic = company.SubscriptionStartDate?.ToString("dd.MM.yyyy") ?? "-",
            Bitis = company.SubscriptionEndDate?.ToString("dd.MM.yyyy") ?? "Süresiz",
            Aktif = company.IsActive ? "Aktif" : "Pasif"
        };
        var oldStart = company.SubscriptionStartDate;
        var oldEnd = company.SubscriptionEndDate;
        var oldTrial = company.IsTrial;
        var oldActive = company.IsActive;

        // Mağaza Kodu oluşturulduktan sonra değiştirilemez (sabit)
        company.Name = model.Name.Trim();
        company.Phone = formattedStorePhone;
        company.City = string.IsNullOrWhiteSpace(model.City) ? null : model.City.Trim();
        company.District = string.IsNullOrWhiteSpace(model.District) ? null : model.District.Trim();
        company.Address = string.IsNullOrWhiteSpace(model.Address) ? null : model.Address.Trim();
        company.TaxNumber = string.IsNullOrWhiteSpace(model.TaxNumber) ? null : model.TaxNumber.Trim();
        company.TaxOffice = string.IsNullOrWhiteSpace(model.TaxOffice) ? null : model.TaxOffice.Trim();
        company.ReceiptHeader = string.IsNullOrWhiteSpace(model.ReceiptHeader) ? company.Name : model.ReceiptHeader.Trim();
        company.ReceiptFooter = string.IsNullOrWhiteSpace(model.ReceiptFooter) ? null : model.ReceiptFooter.Trim();
        company.ReceiptSubFooter = string.IsNullOrWhiteSpace(model.ReceiptSubFooter) ? null : model.ReceiptSubFooter.Trim();
        var isExpiredAfterEdit = model.SubscriptionEndDate.HasValue && model.SubscriptionEndDate.Value.Date < DateTime.Today;

        company.SubscriptionStartDate = model.SubscriptionStartDate;
        company.SubscriptionEndDate = model.SubscriptionEndDate;
        company.IsTrial = model.IsTrial;
        company.IsActive = isExpiredAfterEdit ? false : model.IsActive;
        company.UpdatedAt = DateTime.Now;

        await _context.SaveChangesAsync();

        var subscriptionChanged = oldStart != company.SubscriptionStartDate
            || oldEnd != company.SubscriptionEndDate
            || oldTrial != company.IsTrial;

        var newSnapshot = new
        {
            MagazaAdi = company.Name,
            Telefon = company.Phone,
            Konum = $"{company.District} / {company.City}".Trim(' ', '/'),
            Adres = company.Address,
            VergiDairesi = company.TaxOffice,
            VergiNo = company.TaxNumber,
            Surum = company.IsTrial ? "Deneme Sürümü" : (company.SubscriptionEndDate.HasValue ? "Abonelik" : "Süresiz"),
            Baslangic = company.SubscriptionStartDate?.ToString("dd.MM.yyyy") ?? "-",
            Bitis = company.SubscriptionEndDate?.ToString("dd.MM.yyyy") ?? "Süresiz",
            Aktif = company.IsActive ? "Aktif" : "Pasif"
        };

        var editSummary = subscriptionChanged
            ? $"'{company.Name}' abonelik/süre bilgileri değiştirildi: {oldSnapshot.Surum} (Bitiş: {oldSnapshot.Bitis}) → {newSnapshot.Surum} (Bitiş: {newSnapshot.Bitis})"
            : (oldActive != company.IsActive
                ? $"'{company.Name}' mağaza bilgileri ve durumu ({oldSnapshot.Aktif} → {newSnapshot.Aktif}) güncellendi."
                : $"'{company.Name}' mağaza bilgileri güncellendi.");

        await _auditService.LogAsync(new AdminAuditEntry
        {
            Category = subscriptionChanged ? AuditCategories.Subscription : AuditCategories.Company,
            Action = subscriptionChanged ? "SubscriptionChanged" : "CompanyUpdated",
            Severity = subscriptionChanged || oldActive != company.IsActive ? AuditSeverities.Critical : AuditSeverities.Warning,
            TargetCompanyId = company.Id,
            TargetCompanyName = company.Name,
            TargetEntityId = company.Id.ToString(),
            Summary = editSummary,
            OldValues = oldSnapshot,
            NewValues = newSnapshot
        });

        TempData["Success"] = isExpiredAfterEdit
            ? $"'{company.Name}' güncellendi. {(company.IsTrial ? "Deneme süresi" : "Abonelik bitiş tarihi")} geçmiş olduğu için mağaza otomatik pasif durumdadır."
            : $"'{company.Name}' mağaza bilgileri güncellendi.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleStatus(int id)
    {
        var company = await _context.Companies.FirstOrDefaultAsync(c => c.Id == id);
        if (company == null)
        {
            TempData["Error"] = "Mağaza bulunamadı.";
            return RedirectToAction(nameof(Index));
        }

        // Süresi dolmuş bir mağaza süre uzatılmadan tekrar aktif edilemez
        if (!company.IsActive && company.SubscriptionEndDate.HasValue && company.SubscriptionEndDate.Value.Date < DateTime.Today)
        {
            var reasonText = company.IsTrial ? "deneme süresi" : "abonelik süresi";
            TempData["Error"] = $"'{company.Name}' mağazasının {reasonText} ({company.SubscriptionEndDate.Value:dd.MM.yyyy}) bitmiştir. Tekrar aktif etmek için önce 'Düzenle' ekranından yeni abonelik süresi tanımlayınız.";
            return RedirectToAction(nameof(Index));
        }

        var prevStatus = company.IsActive;
        company.IsActive = !company.IsActive;
        company.UpdatedAt = DateTime.Now;
        await _context.SaveChangesAsync();

        await _auditService.LogAsync(new AdminAuditEntry
        {
            Category = AuditCategories.Company,
            Action = "CompanyStatusChanged",
            Severity = AuditSeverities.Critical,
            TargetCompanyId = company.Id,
            TargetCompanyName = company.Name,
            TargetEntityId = company.Id.ToString(),
            Summary = company.IsActive
                ? $"'{company.Name}' mağazası tekrar AKTİF edildi."
                : $"'{company.Name}' mağazası PASİFE alındı.",
            OldValues = new { Durum = prevStatus ? "Aktif" : "Pasif" },
            NewValues = new { Durum = company.IsActive ? "Aktif" : "Pasif" }
        });

        TempData["Success"] = company.IsActive
            ? $"'{company.Name}' mağazası tekrar aktif edildi."
            : $"'{company.Name}' mağazası pasife alındı. Bu mağazaya bağlı kullanıcıların açık oturumları kapatılacaktır.";

        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// Platform Yöneticisinin seçili mağazanın ekranlarına kendi oturumunu bozmadan giriş yapması (Destek Erişimi).
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EnterCompany(int id)
    {
        var company = await _context.Companies
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id);

        if (company == null)
        {
            TempData["Error"] = "Giriş yapılmak istenen mağaza bulunamadı.";
            return RedirectToAction(nameof(Index));
        }

        _tenantService.SetImpersonatedCompany(company.Id);

        await _auditService.LogAsync(new AdminAuditEntry
        {
            Category = AuditCategories.Impersonation,
            Action = "ImpersonationStarted",
            Severity = AuditSeverities.Warning,
            TargetCompanyId = company.Id,
            TargetCompanyName = company.Name,
            TargetEntityId = company.Id.ToString(),
            Summary = $"'{company.Name}' ({company.Code}) mağazasına destek erişimiyle giriş yapıldı."
        });

        TempData["Success"] = $"'{company.Name}' mağazası destek inceleme modunda açıldı.";
        return RedirectToAction("Dashboard", "Home", new { area = "" });
    }

    /// <summary>
    /// Mağaza inceleme modundan çıkıp Sistem Yönetimi paneline dönüş.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ExitCompany()
    {
        var exitingCompanyId = _tenantService.CompanyId;
        string? exitingCompanyName = null;
        if (exitingCompanyId.HasValue && exitingCompanyId.Value > 0)
        {
            exitingCompanyName = await _context.Companies
                .AsNoTracking()
                .Where(c => c.Id == exitingCompanyId.Value)
                .Select(c => c.Name)
                .FirstOrDefaultAsync();
        }

        _tenantService.ClearImpersonatedCompany();

        if (exitingCompanyId.HasValue && exitingCompanyId.Value > 0)
        {
            await _auditService.LogAsync(new AdminAuditEntry
            {
                Category = AuditCategories.Impersonation,
                Action = "ImpersonationEnded",
                Severity = AuditSeverities.Info,
                TargetCompanyId = exitingCompanyId.Value,
                TargetCompanyName = exitingCompanyName ?? $"Mağaza #{exitingCompanyId.Value}",
                TargetEntityId = exitingCompanyId.Value.ToString(),
                Summary = $"'{exitingCompanyName ?? $"Mağaza #{exitingCompanyId.Value}"}' mağazası destek erişiminden çıkıldı."
            });
        }

        TempData["Success"] = "Mağaza inceleme modundan çıkıldı ve Sistem Yönetimi paneline dönüldü.";
        return RedirectToAction(nameof(Index));
    }

    private static bool TryFormatTrPhone(string? input, out string formatted)
    {
        formatted = string.Empty;
        var digits = new string((input ?? string.Empty).Where(char.IsDigit).ToArray());
        if (digits.Length != 11 || !digits.StartsWith('0'))
        {
            return false;
        }

        formatted = $"{digits[..4]} {digits[4..7]} {digits[7..9]} {digits[9..11]}";
        return true;
    }

    private async Task<string> GenerateUniqueCompanyCodeAsync(string companyName)
    {
        var map = new Dictionary<char, char>
        {
            ['ç'] = 'C', ['Ç'] = 'C',
            ['ğ'] = 'G', ['Ğ'] = 'G',
            ['ı'] = 'I', ['İ'] = 'I',
            ['ö'] = 'O', ['Ö'] = 'O',
            ['ş'] = 'S', ['Ş'] = 'S',
            ['ü'] = 'U', ['Ü'] = 'U'
        };

        var sb = new System.Text.StringBuilder();
        var prevDash = false;
        foreach (var ch in companyName.Trim())
        {
            var mapped = map.TryGetValue(ch, out var repl) ? repl : char.ToUpperInvariant(ch);
            if (char.IsLetterOrDigit(mapped))
            {
                sb.Append(mapped);
                prevDash = false;
            }
            else if (!prevDash && sb.Length > 0)
            {
                sb.Append('-');
                prevDash = true;
            }
        }

        var baseCode = sb.ToString().Trim('-');
        if (string.IsNullOrWhiteSpace(baseCode))
        {
            baseCode = "MAGAZA";
        }

        if (baseCode.Length > 28)
        {
            baseCode = baseCode[..28].TrimEnd('-');
        }

        var candidate = $"{baseCode}-01";
        var counter = 2;
        while (await _context.Companies.AsNoTracking().AnyAsync(c => c.Code == candidate))
        {
            candidate = $"{baseCode}-{counter:D2}";
            counter++;
        }

        return candidate;
    }
}
