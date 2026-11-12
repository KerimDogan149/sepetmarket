using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SepetMarket.Models.Entities;
using SepetMarket.Models.Enums;

namespace SepetMarket.Data;

public static class DbSeeder
{
    public const string RoleAdmin = "Admin";
    public const string RoleCashier = "Cashier";

    public static async Task SeedAsync(IServiceProvider serviceProvider)
    {
        using var scope = serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();

        // Veritabanı yoksa oluştur ve bekleyen Migration'ları uygula
        await context.Database.MigrateAsync();

        // 1. Rolleri Oluştur (Admin ve Cashier)
        string[] roles = [RoleAdmin, RoleCashier];
        foreach (var role in roles)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new IdentityRole(role));
            }
        }

        // 2. Varsayılan Admin Kullanıcısını Oluştur
        var adminEmail = "admin@sepetmarket.com";
        var adminUser = await userManager.FindByEmailAsync(adminEmail);
        if (adminUser == null)
        {
            adminUser = new AppUser
            {
                UserName = adminEmail,
                Email = adminEmail,
                FullName = "Mağaza Yöneticisi (Admin)",
                EmailConfirmed = true,
                StoreId = 1,
                IsActive = true
            };

            var result = await userManager.CreateAsync(adminUser, "Admin123!");
            if (result.Succeeded)
            {
                await userManager.AddToRoleAsync(adminUser, RoleAdmin);
            }
        }

        // 3. Varsayılan Kasiyer Kullanıcısını Oluştur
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
                StoreId = 1,
                IsActive = true
            };

            var result = await userManager.CreateAsync(cashierUser, "Kasiyer123!");
            if (result.Succeeded)
            {
                await userManager.AddToRoleAsync(cashierUser, RoleCashier);
            }
        }

        // 4. Örnek Kategoriler ve Ürünler (Eğer tablo boşsa)
        if (!await context.Categories.AnyAsync())
        {
            var catSut = new Category { Name = "Süt & Kahvaltılık", Description = "Süt, peynir, yumurta, tereyağı ürünleri" };
            var catGida = new Category { Name = "Temel Gıda", Description = "Bakliyat, makarna, sıvı yağ, un, şeker" };
            var catIcecek = new Category { Name = "İçecekler", Description = "Su, maden suyu, gazlı içecekler, çay, kahve" };
            var catAtistirmalik = new Category { Name = "Atıştırmalık", Description = "Bisküvi, çikolata, cips, kuruyemiş" };
            var catTemizlik = new Category { Name = "Temizlik & Hijyen", Description = "Deterjan, kağıt ürünleri, kişisel bakım" };

            context.Categories.AddRange(catSut, catGida, catIcecek, catAtistirmalik, catTemizlik);
            await context.SaveChangesAsync();

            var sampleProducts = new List<Product>
            {
                new()
                {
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
                    Barcode = "8690001000035",
                    Name = "Gezen Tavuk Yumurtası 15'li (L Boy)",
                    CategoryId = catSut.Id,
                    PurchasePrice = 62.00m,
                    SalePrice = 85.00m,
                    TaxRate = 1,
                    StockQuantity = 4, // Kritik stok örneği
                    CriticalStockLevel = 10,
                    Unit = "Paket"
                },
                new()
                {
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
                    Barcode = "8690005000019",
                    Name = "Kağıt Havlu 12'li Rulo",
                    CategoryId = catTemizlik.Id,
                    PurchasePrice = 105.00m,
                    SalePrice = 145.00m,
                    TaxRate = 20,
                    StockQuantity = 3, // Kritik stok örneği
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

