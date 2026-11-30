using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SepetMarket.Constants;
using SepetMarket.Models.Entities;
using SepetMarket.Models.Enums;

namespace SepetMarket.Data;

public static class DbSeeder
{
    public static async Task SeedAsync(IServiceProvider serviceProvider)
    {
        await using var scope = serviceProvider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();

        // Veritabanı yoksa oluştur ve bekleyen Migration'ları uygula
        await context.Database.MigrateAsync();

        // 1. Varsayılan Merkez Mağazayı (Company Id = 1) Garantile
        var defaultCompany = await context.Companies.OrderBy(c => c.Id).FirstOrDefaultAsync();
        if (defaultCompany == null)
        {
            defaultCompany = new Company
            {
                Name = "Merkez Mağaza",
                Code = "MERKEZ-01",
                Phone = "0212 000 00 00",
                Address = "Merkez Şube",
                ReceiptFooter = "Bizi tercih ettiğiniz için teşekkür ederiz.",
                IsActive = true,
                CreatedAt = DateTime.Now
            };
            context.Companies.Add(defaultCompany);
            await context.SaveChangesAsync();
        }

        // 2. Rolleri Oluştur (SystemOwner, SuperAdmin, CompanyAdmin, Cashier)
        string[] roles = [AppRoles.SystemOwner, AppRoles.SuperAdmin, AppRoles.CompanyAdmin, AppRoles.Cashier];
        foreach (var role in roles)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new IdentityRole(role));
            }
        }

        // Eski "Admin" rolündeki kullanıcıları otomatik olarak "CompanyAdmin" rolüne taşı
        const string legacyAdminRole = "Admin";
        if (await roleManager.RoleExistsAsync(legacyAdminRole))
        {
            var legacyAdmins = await userManager.GetUsersInRoleAsync(legacyAdminRole);
            foreach (var legacyUser in legacyAdmins)
            {
                if (!await userManager.IsInRoleAsync(legacyUser, AppRoles.CompanyAdmin))
                {
                    await userManager.AddToRoleAsync(legacyUser, AppRoles.CompanyAdmin);
                }
                await userManager.RemoveFromRoleAsync(legacyUser, legacyAdminRole);
            }

            var oldRoleEntity = await roleManager.FindByNameAsync(legacyAdminRole);
            if (oldRoleEntity != null)
            {
                await roleManager.DeleteAsync(oldRoleEntity);
            }
        }

        // 3. Sistem Kurucusu (SystemOwner) Kullanıcısını Oluştur
        var ownerEmail = "owner@sepetmarket.com";
        var ownerUser = await userManager.FindByEmailAsync(ownerEmail);
        if (ownerUser == null)
        {
            ownerUser = new AppUser
            {
                UserName = ownerEmail,
                Email = ownerEmail,
                FullName = "Sistem Kurucusu (SystemOwner)",
                EmailConfirmed = true,
                CompanyId = null,
                IsActive = true
            };

            var result = await userManager.CreateAsync(ownerUser, "Owner123!");
            if (result.Succeeded)
            {
                await userManager.AddToRoleAsync(ownerUser, AppRoles.SystemOwner);
            }
        }
        else if (!await userManager.IsInRoleAsync(ownerUser, AppRoles.SystemOwner))
        {
            await userManager.AddToRoleAsync(ownerUser, AppRoles.SystemOwner);
        }

        // 3b. Platform Yöneticisi / Ortak (SuperAdmin) Kullanıcısını Oluştur
        var superAdminEmail = "superadmin@sepetmarket.com";
        var superAdminUser = await userManager.FindByEmailAsync(superAdminEmail);
        if (superAdminUser == null)
        {
            superAdminUser = new AppUser
            {
                UserName = superAdminEmail,
                Email = superAdminEmail,
                FullName = "SuperAdmin",
                EmailConfirmed = true,
                CompanyId = null,
                IsActive = true
            };

            var result = await userManager.CreateAsync(superAdminUser, "SuperAdmin123!");
            if (result.Succeeded)
            {
                await userManager.AddToRoleAsync(superAdminUser, AppRoles.SuperAdmin);
            }
        }
        else if (!await userManager.IsInRoleAsync(superAdminUser, AppRoles.SuperAdmin))
        {
            await userManager.AddToRoleAsync(superAdminUser, AppRoles.SuperAdmin);
        }

        // 4. Varsayılan Mağaza Yöneticisi (CompanyAdmin) Kullanıcısını Oluştur
        var adminEmail = "admin@sepetmarket.com";
        var adminUser = await userManager.FindByEmailAsync(adminEmail);
        if (adminUser == null)
        {
            adminUser = new AppUser
            {
                UserName = adminEmail,
                Email = adminEmail,
                FullName = "Mağaza Yöneticisi (CompanyAdmin)",
                EmailConfirmed = true,
                CompanyId = defaultCompany.Id,
                IsActive = true
            };

            var result = await userManager.CreateAsync(adminUser, "Admin123!");
            if (result.Succeeded)
            {
                await userManager.AddToRoleAsync(adminUser, AppRoles.CompanyAdmin);
            }
        }
        else
        {
            if (adminUser.CompanyId == null)
            {
                adminUser.CompanyId = defaultCompany.Id;
                await userManager.UpdateAsync(adminUser);
            }
            if (!await userManager.IsInRoleAsync(adminUser, AppRoles.CompanyAdmin))
            {
                await userManager.AddToRoleAsync(adminUser, AppRoles.CompanyAdmin);
            }
        }

        // 5. Varsayılan Kasiyer Kullanıcısını Oluştur
        var cashierEmail = "kasiyer@sepetmarket.com";
        var cashierUser = await userManager.FindByEmailAsync(cashierEmail);
        if (cashierUser == null)
        {
            cashierUser = new AppUser
            {
                UserName = cashierEmail,
                Email = cashierEmail,
                FullName = "Kasa Görevlisi (Kasiyer)",
                EmailConfirmed = true,
                CompanyId = defaultCompany.Id,
                IsActive = true
            };

            var result = await userManager.CreateAsync(cashierUser, "Kasiyer123!");
            if (result.Succeeded)
            {
                await userManager.AddToRoleAsync(cashierUser, AppRoles.Cashier);
            }
        }
        else if (cashierUser.CompanyId == null)
        {
            cashierUser.CompanyId = defaultCompany.Id;
            await userManager.UpdateAsync(cashierUser);
        }

        // 6. Örnek Kategoriler ve Ürünler (Eğer tablo boşsa)
        if (!await context.Categories.IgnoreQueryFilters().AnyAsync())
        {
            var cid = defaultCompany.Id;

            var catSut = new Category { CompanyId = cid, Name = "Süt & Kahvaltılık", Description = "Süt, peynir, yumurta, tereyağı ürünleri" };
            var catGida = new Category { CompanyId = cid, Name = "Temel Gıda", Description = "Bakliyat, makarna, sıvı yağ, un, şeker" };
            var catIcecek = new Category { CompanyId = cid, Name = "İçecekler", Description = "Su, maden suyu, gazlı içecekler, çay, kahve" };
            var catAtistirmalik = new Category { CompanyId = cid, Name = "Atıştırmalık", Description = "Bisküvi, çikolata, cips, kuruyemiş" };
            var catTemizlik = new Category { CompanyId = cid, Name = "Temizlik & Hijyen", Description = "Deterjan, kağıt ürünleri, kişisel bakım" };

            context.Categories.AddRange(catSut, catGida, catIcecek, catAtistirmalik, catTemizlik);
            await context.SaveChangesAsync();

            var sampleProducts = new List<Product>
            {
                new()
                {
                    CompanyId = cid,
                    Barcode = "8690001000011",
                    Name = "Tam Yağlı Süt 1 Lt",
                    CategoryId = catSut.Id,
                    PurchasePrice = 24.50m,
                    SalePrice = 32.00m,
                    TaxRate = 1,
                    StockQuantity = 60,
                    CriticalStockLevel = 15,
                    Unit = "Adet"
                },
                new()
                {
                    CompanyId = cid,
                    Barcode = "8690001000028",
                    Name = "Tam Yağlı Beyaz Peynir 500 gr",
                    CategoryId = catSut.Id,
                    PurchasePrice = 95.00m,
                    SalePrice = 129.00m,
                    TaxRate = 1,
                    StockQuantity = 25,
                    CriticalStockLevel = 8,
                    Unit = "Adet"
                },
                new()
                {
                    CompanyId = cid,
                    Barcode = "8690001000035",
                    Name = "Gezen Tavuk Yumurtası 15'li (L Boy)",
                    CategoryId = catSut.Id,
                    PurchasePrice = 62.00m,
                    SalePrice = 85.00m,
                    TaxRate = 1,
                    StockQuantity = 4,
                    CriticalStockLevel = 10,
                    Unit = "Paket"
                },
                new()
                {
                    CompanyId = cid,
                    Barcode = "8690002000018",
                    Name = "Burgulu Makarna 500 gr",
                    CategoryId = catGida.Id,
                    PurchasePrice = 14.00m,
                    SalePrice = 21.50m,
                    TaxRate = 1,
                    StockQuantity = 100,
                    CriticalStockLevel = 20,
                    Unit = "Paket"
                },
                new()
                {
                    CompanyId = cid,
                    Barcode = "8690002000025",
                    Name = "Ayçiçek Yağı 2 Lt",
                    CategoryId = catGida.Id,
                    PurchasePrice = 115.00m,
                    SalePrice = 149.90m,
                    TaxRate = 1,
                    StockQuantity = 30,
                    CriticalStockLevel = 10,
                    Unit = "Adet"
                },
                new()
                {
                    CompanyId = cid,
                    Barcode = "8690003000015",
                    Name = "Doğal Kaynak Suyu 0.5 Lt",
                    CategoryId = catIcecek.Id,
                    PurchasePrice = 3.25m,
                    SalePrice = 7.50m,
                    TaxRate = 1,
                    StockQuantity = 240,
                    CriticalStockLevel = 48,
                    Unit = "Adet"
                },
                new()
                {
                    CompanyId = cid,
                    Barcode = "8690003000022",
                    Name = "Sade Maden Suyu 6'lı Paket",
                    CategoryId = catIcecek.Id,
                    PurchasePrice = 28.00m,
                    SalePrice = 42.00m,
                    TaxRate = 1,
                    StockQuantity = 45,
                    CriticalStockLevel = 12,
                    Unit = "Paket"
                },
                new()
                {
                    CompanyId = cid,
                    Barcode = "8690004000012",
                    Name = "Sütlü Kare Çikolata 60 gr",
                    CategoryId = catAtistirmalik.Id,
                    PurchasePrice = 19.00m,
                    SalePrice = 29.00m,
                    TaxRate = 1,
                    StockQuantity = 80,
                    CriticalStockLevel = 15,
                    Unit = "Adet"
                },
                new()
                {
                    CompanyId = cid,
                    Barcode = "8690005000019",
                    Name = "Kağıt Havlu 12'li Rulo",
                    CategoryId = catTemizlik.Id,
                    PurchasePrice = 105.00m,
                    SalePrice = 145.00m,
                    TaxRate = 20,
                    StockQuantity = 3,
                    CriticalStockLevel = 6,
                    Unit = "Paket"
                }
            };

            context.Products.AddRange(sampleProducts);
            await context.SaveChangesAsync();

            // Açılış stok hareketlerini kaydet
            foreach (var prod in sampleProducts)
            {
                context.StockMovements.Add(new StockMovement
                {
                    CompanyId = cid,
                    ProductId = prod.Id,
                    MovementType = StockMovementType.Purchase,
                    Quantity = prod.StockQuantity,
                    PreviousStock = 0,
                    NewStock = prod.StockQuantity,
                    UnitCost = prod.PurchasePrice,
                    Note = "İlk kurulum açılış stoğu",
                    AppUserId = adminUser.Id
                });
            }

            await context.SaveChangesAsync();
        }
    }
}
