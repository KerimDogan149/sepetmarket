using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SepetMarket.Data;
using SepetMarket.Models.Entities;
using SepetMarket.Models.Enums;
using SepetMarket.Models.ViewModels;

namespace SepetMarket.Controllers;

[Authorize]
public class PosController : Controller
{
    private readonly AppDbContext _context;

    public PosController(AppDbContext context)
    {
        _context = context;
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var products = await _context.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .OrderBy(p => p.Name)
            .ToListAsync();

        var categories = await _context.Categories
            .AsNoTracking()
            .Where(c => c.IsActive)
            .OrderBy(c => c.Name)
            .ToListAsync();

        var customers = await _context.Customers
            .AsNoTracking()
            .Where(c => c.IsActive)
            .OrderBy(c => c.FullName)
            .ToListAsync();

        var recentSales = await _context.Sales
            .AsNoTracking()
            .Include(s => s.SaleItems)
            .Include(s => s.AppUser)
            .Include(s => s.Customer)
            .OrderByDescending(s => s.SaleDate)
            .Take(15)
            .ToListAsync();

        var vm = new PosIndexViewModel
        {
            Products = products,
            Categories = categories,
            Customers = customers,
            RecentSales = recentSales,
            CashierName = User.Identity?.Name ?? "Kasiyer #1"
        };

        return View(vm);
    }

    /// <summary>
    /// Barkod Okuyucu, Terazi Barkodu (27/28 EAN-13) veya Ürün Adı ile Anlık Sorgulama ve Fiyat Gör [F11]
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> LookupProduct(string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return Json(new { success = false, message = "Lütfen barkod veya ürün adı giriniz." });
        }

        query = query.Trim();

        // 1. Terazi / Tartılı Ürün Barkodu Kontrolü (Örn: 270000100750X -> 27 + 5 hane Ürün ID/Kodu + 5 hane Gramaj + 1 Check)
        if (query.Length == 13 && (query.StartsWith("27") || query.StartsWith("28")) && query.All(char.IsDigit))
        {
            var prodCodePart = query.Substring(2, 5);
            var weightGramsPart = query.Substring(7, 5);

            if (int.TryParse(prodCodePart, out int parsedId) && int.TryParse(weightGramsPart, out int grams) && grams > 0)
            {
                var scaleProduct = await _context.Products
                    .AsNoTracking()
                    .Include(p => p.Category)
                    .FirstOrDefaultAsync(p => p.Id == parsedId || p.Barcode.StartsWith(query.Substring(0, 7)));

                if (scaleProduct != null)
                {
                    decimal weightKg = Math.Round(grams / 1000m, 3);
                    decimal calculatedPrice = Math.Round(scaleProduct.SalePrice * weightKg, 2);

                    return Json(new
                    {
                        success = true,
                        exactMatch = true,
                        isScaleBarcode = true,
                        weightKg = weightKg,
                        calculatedUnitPrice = calculatedPrice,
                        product = MapProductDto(scaleProduct)
                    });
                }
            }
        }

        // 2. Tam Barkod Eşleşmesi
        var exactProduct = await _context.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .FirstOrDefaultAsync(p => p.Barcode == query);

        if (exactProduct != null)
        {
            return Json(new
            {
                success = true,
                exactMatch = true,
                isScaleBarcode = false,
                product = MapProductDto(exactProduct)
            });
        }

        // 3. İsim veya Barkod İçinde Arama
        var matches = await _context.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .Where(p => p.Name.Contains(query) || p.Barcode.Contains(query))
            .OrderByDescending(p => p.IsActive)
            .ThenBy(p => p.Name)
            .Take(20)
            .ToListAsync();

        if (matches.Count == 1)
        {
            return Json(new
            {
                success = true,
                exactMatch = true,
                isScaleBarcode = false,
                product = MapProductDto(matches[0])
            });
        }

        if (matches.Count > 1)
        {
            return Json(new
            {
                success = true,
                exactMatch = false,
                products = matches.Select(MapProductDto).ToList()
            });
        }

        return Json(new
        {
            success = false,
            message = $"'{query}' barkoduna veya adına sahip ürün bulunamadı!"
        });
    }

    /// <summary>
    /// Satışı Tamamla [F1] / Paket Servis [F4]
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CompleteSale([FromBody] PosCheckoutRequest request)
    {
        if (request == null || request.Items == null || !request.Items.Any())
        {
            return Json(new { success = false, message = "Sepet boş! Satış yapmak için önce ürün ekleyiniz." });
        }

        using var transaction = await _context.Database.BeginTransactionAsync();
        try
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var cashierName = User.Identity?.Name ?? "Kasiyer #1";

            // Benzersiz Fiş Numarası Üret
            var now = DateTime.Now;
            var todayCount = await _context.Sales.CountAsync(s => s.SaleDate >= DateTime.Today) + 1;
            var receiptNo = $"FIS-{now:yyMMdd}-{todayCount:D4}-{ Random.Shared.Next(10, 99)}";

            decimal subTotal = 0m;
            var saleItems = new List<SaleItem>();
            var stockMovements = new List<StockMovement>();
            var autoPassivatedNames = new List<string>();
            var updatedStocks = new List<object>();

            // Muhtelif (Barkodsuz) Ürünler İçin Sistem Kaydı Hazırla (Gerekirse)
            Product? miscSystemProduct = null;
            if (request.Items.Any(i => i.IsMisc || i.ProductId <= 0))
            {
                miscSystemProduct = await _context.Products
                    .FirstOrDefaultAsync(p => p.Barcode == "9999999999999");

                if (miscSystemProduct == null)
                {
                    var defaultCat = await _context.Categories.FirstOrDefaultAsync();
                    if (defaultCat == null)
                    {
                        defaultCat = new Category { Name = "Genel / Muhtelif", Description = "Muhtelif satış reyonu", IsActive = true };
                        _context.Categories.Add(defaultCat);
                        await _context.SaveChangesAsync();
                    }

                    miscSystemProduct = new Product
                    {
                        Barcode = "9999999999999",
                        Name = "Muhtelif Ürün (Barkodsuz Satış)",
                        CategoryId = defaultCat.Id,
                        PurchasePrice = 0m,
                        SalePrice = 1m,
                        TaxRate = 20,
                        StockQuantity = 999999,
                        CriticalStockLevel = 1,
                        Unit = "Adet",
                        IsActive = false // Ürün listesinde normal stokları kirletmesin
                    };
                    _context.Products.Add(miscSystemProduct);
                    await _context.SaveChangesAsync();
                }
            }

            foreach (var itemDto in request.Items)
            {
                if (itemDto.Quantity <= 0)
                {
                    return Json(new { success = false, message = $"'{itemDto.ProductName}' için miktar en az 1 olmalıdır." });
                }

                if (itemDto.IsMisc || itemDto.ProductId <= 0)
                {
                    var unitPrice = Math.Round(itemDto.UnitPrice, 2);
                    if (unitPrice <= 0)
                    {
                        return Json(new { success = false, message = "Muhtelif ürün fiyatı 0'dan büyük olmalıdır." });
                    }

                    var lineTotal = Math.Round(unitPrice * itemDto.Quantity, 2);
                    subTotal += lineTotal;

                    saleItems.Add(new SaleItem
                    {
                        ProductId = miscSystemProduct!.Id,
                        Barcode = string.IsNullOrWhiteSpace(itemDto.Barcode) ? "MUHTELIF" : itemDto.Barcode,
                        ProductName = string.IsNullOrWhiteSpace(itemDto.ProductName) ? "Muhtelif Ürün" : itemDto.ProductName.Trim(),
                        Quantity = itemDto.Quantity,
                        UnitCost = Math.Round(unitPrice * 0.80m, 2),
                        UnitPrice = unitPrice,
                        TaxRate = itemDto.TaxRate > 0 ? itemDto.TaxRate : 20,
                        LineTotal = lineTotal
                    });
                }
                else
                {
                    var product = await _context.Products.FirstOrDefaultAsync(p => p.Id == itemDto.ProductId);
                    if (product == null)
                    {
                        return Json(new { success = false, message = $"'{itemDto.ProductName}' veri tabanında bulunamadı!" });
                    }

                    if (!product.IsActive || product.StockQuantity <= 0)
                    {
                        return Json(new { success = false, message = $"'{product.Name}' ürününün stoğu tükenmiş (0) veya satışa kapalıdır!" });
                    }

                    if (product.StockQuantity < itemDto.Quantity)
                    {
                        return Json(new
                        {
                            success = false,
                            message = $"'{product.Name}' için yeterli stok yok! Mevcut Stok: {product.StockQuantity} {product.Unit}, İstenen: {itemDto.Quantity} {product.Unit}."
                        });
                    }

                    var prevStock = product.StockQuantity;
                    product.StockQuantity -= itemDto.Quantity;
                    product.UpdatedAt = now;

                    // Kural: Stok 0'a düşerse ürünü otomatik pasife al
                    if (product.StockQuantity <= 0)
                    {
                        product.StockQuantity = 0;
                        product.IsActive = false;
                        autoPassivatedNames.Add(product.Name);
                    }

                    // Eğer terazi/tartım ile özel hesaplanmış birim fiyat geldiyse onu kullan, yoksa ürün satış fiyatını kullan
                    decimal effectiveUnitPrice = itemDto.UnitPrice > 0 ? Math.Round(itemDto.UnitPrice, 2) : product.SalePrice;
                    decimal effectiveUnitCost = itemDto.WeightKg.HasValue && itemDto.WeightKg.Value > 0
                        ? Math.Round(product.PurchasePrice * itemDto.WeightKg.Value, 2)
                        : product.PurchasePrice;

                    decimal lineTotal = Math.Round(effectiveUnitPrice * itemDto.Quantity, 2);
                    subTotal += lineTotal;

                    string snapshotName = itemDto.WeightKg.HasValue && itemDto.WeightKg.Value > 0
                        ? $"{product.Name} ({itemDto.WeightKg.Value:N3} Kg)"
                        : product.Name;

                    saleItems.Add(new SaleItem
                    {
                        ProductId = product.Id,
                        Barcode = product.Barcode,
                        ProductName = snapshotName,
                        Quantity = itemDto.Quantity,
                        UnitCost = effectiveUnitCost,
                        UnitPrice = effectiveUnitPrice,
                        TaxRate = product.TaxRate,
                        LineTotal = lineTotal
                    });

                    stockMovements.Add(new StockMovement
                    {
                        ProductId = product.Id,
                        MovementType = StockMovementType.Sale,
                        Quantity = itemDto.Quantity,
                        PreviousStock = prevStock,
                        NewStock = product.StockQuantity,
                        UnitCost = product.PurchasePrice,
                        Note = request.IsDelivery
                            ? $"POS Paket Servis Satışı ({receiptNo})"
                            : $"POS Kasa Satışı ({receiptNo})",
                        AppUserId = userId,
                        CreatedAt = now
                    });

                    updatedStocks.Add(new
                    {
                        productId = product.Id,
                        newStock = product.StockQuantity,
                        isActive = product.IsActive
                    });
                }
            }

            decimal discount = Math.Max(0m, Math.Round(request.DiscountAmount, 2));
            if (discount > subTotal)
            {
                discount = subTotal;
            }

            decimal totalAmount = Math.Round(subTotal - discount, 2);

            decimal cashPaid = 0m;
            decimal cardPaid = 0m;
            Customer? creditCustomer = null;
            decimal previousDebt = 0m;

            switch (request.PaymentMethod)
            {
                case PaymentMethod.Cash:
                    cashPaid = totalAmount;
                    cardPaid = 0m;
                    break;
                case PaymentMethod.CreditCard:
                case PaymentMethod.MealCard:
                    cashPaid = 0m;
                    cardPaid = totalAmount;
                    break;
                case PaymentMethod.CreditAccount:
                    cashPaid = 0m;
                    cardPaid = 0m;
                    break;
                case PaymentMethod.Split:
                    if (request.SplitPayments != null && request.SplitPayments.Any())
                    {
                        // Parçalı ödeme tutarlarını temizle, negatifleri engelle ve 2 basamağa yuvarla
                        foreach (var p in request.SplitPayments)
                        {
                            p.Amount = Math.Round(Math.Abs(p.Amount), 2);
                        }

                        cashPaid = request.SplitPayments
                            .Where(p => p.Type.Equals("cash", StringComparison.OrdinalIgnoreCase))
                            .Sum(p => p.Amount);

                        cardPaid = request.SplitPayments
                            .Where(p => !p.Type.Equals("cash", StringComparison.OrdinalIgnoreCase) && !p.Type.Equals("credit", StringComparison.OrdinalIgnoreCase))
                            .Sum(p => p.Amount);

                        var splitCredit = request.SplitPayments
                            .Where(p => p.Type.Equals("credit", StringComparison.OrdinalIgnoreCase))
                            .Sum(p => p.Amount);

                        if (splitCredit > 0)
                        {
                            if (!request.CustomerId.HasValue || request.CustomerId.Value <= 0)
                            {
                                return Json(new { success = false, message = "Parçalı ödemede Cari / Veresiye kısmı için lütfen bir müşteri seçiniz!" });
                            }

                            var splitCust = await _context.Customers.FirstOrDefaultAsync(c => c.Id == request.CustomerId.Value && c.IsActive);
                            if (splitCust == null)
                            {
                                return Json(new { success = false, message = "Seçilen cari müşteri bulunamadı veya pasif durumda!" });
                            }

                            creditCustomer = splitCust;
                            previousDebt = splitCust.CurrentDebt;
                            splitCust.CurrentDebt += splitCredit;
                            splitCust.UpdatedAt = now;
                        }

                        if (cashPaid + cardPaid + splitCredit < totalAmount)
                        {
                            cardPaid = Math.Max(0m, totalAmount - cashPaid - splitCredit);
                        }
                    }
                    else
                    {
                        cashPaid = Math.Round(request.CashPaid, 2);
                        cardPaid = Math.Round(request.CardPaid, 2);
                        if (cashPaid + cardPaid < totalAmount)
                        {
                            cardPaid = Math.Max(0m, totalAmount - cashPaid);
                        }
                    }
                    break;
                default:
                    cashPaid = totalAmount;
                    break;
            }

            decimal customerCashGiven = request.CashPaid > totalAmount ? Math.Round(request.CashPaid, 2) : cashPaid;
            decimal changeAmount = request.PaymentMethod == PaymentMethod.Cash && customerCashGiven > totalAmount
                ? Math.Round(customerCashGiven - totalAmount, 2)
                : 0m;

            // Cari / Veresiye Satış Kontrolü ve Borç Bakiyesi Güncelleme
            if (request.PaymentMethod == PaymentMethod.CreditAccount)
            {
                if (!request.CustomerId.HasValue || request.CustomerId.Value <= 0)
                {
                    return Json(new { success = false, message = "Cari (Veresiye) satış için lütfen bir müşteri / cari hesap seçiniz!" });
                }

                creditCustomer = await _context.Customers.FirstOrDefaultAsync(c => c.Id == request.CustomerId.Value && c.IsActive);
                if (creditCustomer == null)
                {
                    return Json(new { success = false, message = "Seçilen cari müşteri bulunamadı veya pasif durumda!" });
                }

                previousDebt = creditCustomer.CurrentDebt;
                if (creditCustomer.CreditLimit > 0 && (creditCustomer.CurrentDebt + totalAmount) > creditCustomer.CreditLimit)
                {
                    return Json(new
                    {
                        success = false,
                        message = $"'{creditCustomer.FullName}' adlı müşterinin veresiye limiti ({creditCustomer.CreditLimit:N2} ₺) aşılıyor! Mevcut Borç: {creditCustomer.CurrentDebt:N2} ₺, Bu Fiş: {totalAmount:N2} ₺."
                    });
                }

                creditCustomer.CurrentDebt += totalAmount;
                creditCustomer.UpdatedAt = now;
            }

            string? splitDetailsJson = null;
            if (request.SplitPayments != null && request.SplitPayments.Any())
            {
                splitDetailsJson = JsonSerializer.Serialize(request.SplitPayments);
            }

            var sale = new Sale
            {
                ReceiptNo = receiptNo,
                SaleDate = now,
                SubTotal = subTotal,
                DiscountAmount = discount,
                TotalAmount = totalAmount,
                CashPaid = cashPaid,
                CardPaid = cardPaid,
                PaymentMethod = request.PaymentMethod,
                CustomerId = creditCustomer?.Id,
                SplitDetails = splitDetailsJson,
                SaleNote = request.SaleNote,
                IsCancelled = false,
                AppUserId = userId,
                CreatedAt = now,
                SaleItems = saleItems
            };

            _context.Sales.Add(sale);
            if (stockMovements.Any())
            {
                _context.StockMovements.AddRange(stockMovements);
            }

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            return Json(new
            {
                success = true,
                message = creditCustomer != null
                    ? $"Veresiye satış '{creditCustomer.FullName}' hesabına işlendi ({receiptNo})."
                    : $"Satış başarıyla tamamlandı ({receiptNo}).",
                autoPassivatedProducts = autoPassivatedNames,
                updatedStocks = updatedStocks,
                updatedCustomer = creditCustomer != null ? new
                {
                    id = creditCustomer.Id,
                    fullName = creditCustomer.FullName,
                    phone = creditCustomer.Phone,
                    address = creditCustomer.Address,
                    currentDebt = creditCustomer.CurrentDebt,
                    totalPaid = creditCustomer.TotalPaid,
                    creditLimit = creditCustomer.CreditLimit,
                    note = creditCustomer.Note
                } : null,
                receipt = new
                {
                    saleId = sale.Id,
                    receiptNo = sale.ReceiptNo,
                    saleDate = sale.SaleDate.ToString("dd.MM.yyyy HH:mm:ss"),
                    cashier = cashierName,
                    paymentMethod = (int)sale.PaymentMethod,
                    paymentMethodName = GetPaymentMethodDisplayName(sale.PaymentMethod),
                    subTotal = sale.SubTotal,
                    discountAmount = sale.DiscountAmount,
                    totalAmount = sale.TotalAmount,
                    cashPaid = sale.CashPaid,
                    cardPaid = sale.CardPaid,
                    customerCashGiven = customerCashGiven,
                    changeAmount = changeAmount,
                    isDelivery = request.IsDelivery,
                    customerName = creditCustomer != null ? creditCustomer.FullName : request.CustomerName,
                    customerPhone = creditCustomer != null ? creditCustomer.Phone : request.CustomerPhone,
                    deliveryAddress = request.DeliveryAddress,
                    saleNote = request.SaleNote,
                    splitDetails = request.SplitPayments,
                    isCreditSale = creditCustomer != null,
                    creditPreviousDebt = previousDebt,
                    creditNewDebt = creditCustomer?.CurrentDebt ?? 0m,
                    items = sale.SaleItems.Select(si => new
                    {
                        barcode = si.Barcode,
                        productName = si.ProductName,
                        quantity = si.Quantity,
                        unitPrice = si.UnitPrice,
                        taxRate = si.TaxRate,
                        lineTotal = si.LineTotal
                    }).ToList()
                }
            });
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();
            return Json(new { success = false, message = "Satış kaydedilirken bir hata oluştu: " + ex.Message });
        }
    }

    /// <summary>
    /// Fiş Yazdır [F2] veya İade [F5] İçin Fiş Detayı Getir
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetReceipt(int? id, string? receiptNo)
    {
        IQueryable<Sale> query = _context.Sales
            .AsNoTracking()
            .Include(s => s.SaleItems)
            .Include(s => s.AppUser)
            .Include(s => s.Customer);

        Sale? sale = null;

        if (id.HasValue && id.Value > 0)
        {
            sale = await query.FirstOrDefaultAsync(s => s.Id == id.Value);
        }
        else if (!string.IsNullOrWhiteSpace(receiptNo))
        {
            var cleanNo = receiptNo.Trim();
            sale = await query.FirstOrDefaultAsync(s => s.ReceiptNo == cleanNo || s.ReceiptNo.Contains(cleanNo));
        }
        else
        {
            sale = await query.OrderByDescending(s => s.SaleDate).FirstOrDefaultAsync();
        }

        if (sale == null)
        {
            return Json(new { success = false, message = "Belirtilen satış fişi bulunamadı." });
        }

        return Json(new
        {
            success = true,
            receipt = new
            {
                saleId = sale.Id,
                receiptNo = sale.ReceiptNo,
                saleDate = sale.SaleDate.ToString("dd.MM.yyyy HH:mm:ss"),
                cashier = sale.AppUser?.FullName ?? sale.AppUser?.UserName ?? "Kasiyer #1",
                paymentMethod = (int)sale.PaymentMethod,
                paymentMethodName = GetPaymentMethodDisplayName(sale.PaymentMethod),
                subTotal = sale.SubTotal,
                discountAmount = sale.DiscountAmount,
                totalAmount = sale.TotalAmount,
                cashPaid = sale.CashPaid,
                cardPaid = sale.CardPaid,
                customerCashGiven = sale.CashPaid,
                changeAmount = 0m,
                isCreditSale = sale.Customer != null,
                customerName = sale.Customer?.FullName,
                customerPhone = sale.Customer?.Phone,
                creditNewDebt = sale.Customer?.CurrentDebt ?? 0m,
                isCancelled = sale.IsCancelled,
                cancelledAt = sale.CancelledAt?.ToString("dd.MM.yyyy HH:mm"),
                cancelReason = sale.CancelReason,
                splitDetails = !string.IsNullOrWhiteSpace(sale.SplitDetails)
                    ? JsonSerializer.Deserialize<List<PosSplitPaymentItemDto>>(sale.SplitDetails)
                    : null,
                items = sale.SaleItems.Select(si => new
                {
                    productId = si.ProductId,
                    barcode = si.Barcode,
                    productName = si.ProductName,
                    quantity = si.Quantity,
                    unitPrice = si.UnitPrice,
                    taxRate = si.TaxRate,
                    lineTotal = si.LineTotal
                }).ToList()
            }
        });
    }

    /// <summary>
    /// Fiş İptal / İade İşlemi [F5] - Stokları Geri Yükler
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RefundReceipt([FromBody] PosRefundRequest request)
    {
        if (request == null || (!request.SaleId.HasValue && string.IsNullOrWhiteSpace(request.ReceiptNo)))
        {
            return Json(new { success = false, message = "Lütfen iade edilecek fiş numarasını seçiniz veya giriniz." });
        }

        using var transaction = await _context.Database.BeginTransactionAsync();
        try
        {
            Sale? sale = null;
            if (request.SaleId.HasValue && request.SaleId.Value > 0)
            {
                sale = await _context.Sales
                    .Include(s => s.SaleItems)
                    .FirstOrDefaultAsync(s => s.Id == request.SaleId.Value);
            }
            else if (!string.IsNullOrWhiteSpace(request.ReceiptNo))
            {
                var cleanNo = request.ReceiptNo.Trim();
                sale = await _context.Sales
                    .Include(s => s.SaleItems)
                    .FirstOrDefaultAsync(s => s.ReceiptNo == cleanNo);
            }

            if (sale == null)
            {
                return Json(new { success = false, message = "İade edilmek istenen satış fişi bulunamadı!" });
            }

            if (sale.IsCancelled)
            {
                return Json(new { success = false, message = $"'{sale.ReceiptNo}' numaralı fiş zaten daha önce iade/iptal edilmiş!" });
            }

            var now = DateTime.Now;
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var reason = string.IsNullOrWhiteSpace(request.Reason) ? "POS Kasa Müşteri İadesi" : request.Reason.Trim();

            sale.IsCancelled = true;
            sale.CancelledAt = now;
            sale.CancelReason = reason;
            sale.UpdatedAt = now;

            // Eğer Cari (Veresiye) satışı iade ediliyorsa müşterinin borç bakiyesinden düş
            Customer? refundedCustomer = null;
            if (sale.PaymentMethod == PaymentMethod.CreditAccount && sale.CustomerId.HasValue)
            {
                refundedCustomer = await _context.Customers.FirstOrDefaultAsync(c => c.Id == sale.CustomerId.Value);
                if (refundedCustomer != null)
                {
                    refundedCustomer.CurrentDebt = Math.Max(0m, refundedCustomer.CurrentDebt - sale.TotalAmount);
                    refundedCustomer.UpdatedAt = now;
                }
            }
            else if (sale.PaymentMethod == PaymentMethod.Split && sale.CustomerId.HasValue)
            {
                decimal splitCredit = 0m;
                if (!string.IsNullOrWhiteSpace(sale.SplitDetails))
                {
                    try
                    {
                        var splits = JsonSerializer.Deserialize<List<PosSplitPaymentItemDto>>(sale.SplitDetails);
                        splitCredit = splits?.Where(s => s.Type.Equals("credit", StringComparison.OrdinalIgnoreCase)).Sum(s => s.Amount) ?? 0m;
                    }
                    catch { }
                }

                if (splitCredit > 0)
                {
                    refundedCustomer = await _context.Customers.FirstOrDefaultAsync(c => c.Id == sale.CustomerId.Value);
                    if (refundedCustomer != null)
                    {
                        refundedCustomer.CurrentDebt = Math.Max(0m, refundedCustomer.CurrentDebt - splitCredit);
                        refundedCustomer.UpdatedAt = now;
                    }
                }
            }

            var updatedStocks = new List<object>();

            foreach (var item in sale.SaleItems)
            {
                var product = await _context.Products.FirstOrDefaultAsync(p => p.Id == item.ProductId);
                if (product != null && product.Barcode != "9999999999999")
                {
                    var prevStock = product.StockQuantity;
                    product.StockQuantity += item.Quantity;
                    product.UpdatedAt = now;

                    // Eğer ürün 0 stok yüzünden pasife düşmüşse, iade ile stoğu arttığı için tekrar aktif et
                    if (!product.IsActive && product.StockQuantity > 0)
                    {
                        product.IsActive = true;
                    }

                    _context.StockMovements.Add(new StockMovement
                    {
                        ProductId = product.Id,
                        MovementType = StockMovementType.Return,
                        Quantity = item.Quantity,
                        PreviousStock = prevStock,
                        NewStock = product.StockQuantity,
                        UnitCost = item.UnitCost,
                        Note = $"POS Fiş İadesi ({sale.ReceiptNo}) - {reason}",
                        AppUserId = userId,
                        CreatedAt = now
                    });

                    updatedStocks.Add(new
                    {
                        productId = product.Id,
                        newStock = product.StockQuantity,
                        isActive = product.IsActive
                    });
                }
            }

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            return Json(new
            {
                success = true,
                message = refundedCustomer != null
                    ? $"'{sale.ReceiptNo}' numaralı veresiye fiş ({sale.TotalAmount:N2} ₺) iade alındı, stoklar ve '{refundedCustomer.FullName}' cari bakiyesi güncellendi."
                    : $"'{sale.ReceiptNo}' numaralı fiş ({sale.TotalAmount:N2} ₺) başarıyla iade alındı ve ürün stokları geri yüklendi.",
                receiptNo = sale.ReceiptNo,
                saleId = sale.Id,
                updatedStocks = updatedStocks,
                updatedCustomer = refundedCustomer != null ? new
                {
                    id = refundedCustomer.Id,
                    fullName = refundedCustomer.FullName,
                    phone = refundedCustomer.Phone,
                    address = refundedCustomer.Address,
                    currentDebt = refundedCustomer.CurrentDebt,
                    totalPaid = refundedCustomer.TotalPaid,
                    creditLimit = refundedCustomer.CreditLimit,
                    note = refundedCustomer.Note
                } : null
            });
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();
            return Json(new { success = false, message = "İade işlemi sırasında hata oluştu: " + ex.Message });
        }
    }

    /// <summary>
    /// POS Ekranından Hızlı Yeni Cari Müşteri Oluşturma
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateCustomerQuick([FromBody] PosCreateCustomerRequest request)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.FullName))
        {
            return Json(new { success = false, message = "Lütfen müşteri / cari adı soyadı giriniz." });
        }

        var cleanName = request.FullName.Trim();
        var customer = new Customer
        {
            FullName = cleanName,
            Phone = request.Phone?.Trim(),
            Address = request.Address?.Trim(),
            CreditLimit = request.CreditLimit >= 0 ? Math.Round(request.CreditLimit, 2) : 5000m,
            CurrentDebt = 0m,
            TotalPaid = 0m,
            Note = request.Note?.Trim(),
            IsActive = true,
            CreatedAt = DateTime.Now
        };

        _context.Customers.Add(customer);
        await _context.SaveChangesAsync();

        return Json(new
        {
            success = true,
            message = $"'{customer.FullName}' cari hesabı oluşturuldu.",
            customer = new
            {
                id = customer.Id,
                fullName = customer.FullName,
                phone = customer.Phone ?? "",
                address = customer.Address ?? "",
                currentDebt = customer.CurrentDebt,
                totalPaid = customer.TotalPaid,
                creditLimit = customer.CreditLimit,
                note = customer.Note ?? ""
            }
        });
    }

    /// <summary>
    /// POS Ekranından Cari Müşteri Borç Tahsilatı (Ödeme Alma)
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CollectCustomerDebt([FromBody] PosCustomerDebtPaymentRequest request)
    {
        if (request == null || request.CustomerId <= 0 || request.Amount <= 0)
        {
            return Json(new { success = false, message = "Lütfen geçerli bir tahsilat tutarı giriniz." });
        }

        var customer = await _context.Customers.FirstOrDefaultAsync(c => c.Id == request.CustomerId && c.IsActive);
        if (customer == null)
        {
            return Json(new { success = false, message = "Cari müşteri bulunamadı!" });
        }

        if (customer.CurrentDebt <= 0)
        {
            return Json(new { success = false, message = $"'{customer.FullName}' adlı müşterinin mevcut borcu bulunmamaktadır." });
        }

        var payAmount = Math.Min(customer.CurrentDebt, Math.Round(request.Amount, 2));
        customer.CurrentDebt -= payAmount;
        customer.TotalPaid += payAmount;
        customer.UpdatedAt = DateTime.Now;

        await _context.SaveChangesAsync();

        return Json(new
        {
            success = true,
            message = $"'{customer.FullName}' hesabından {payAmount:N2} ₺ tahsilat alındı. Kalan Borç: {customer.CurrentDebt:N2} ₺",
            customer = new
            {
                id = customer.Id,
                fullName = customer.FullName,
                phone = customer.Phone ?? "",
                address = customer.Address ?? "",
                currentDebt = customer.CurrentDebt,
                totalPaid = customer.TotalPaid,
                creditLimit = customer.CreditLimit,
                note = customer.Note ?? ""
            }
        });
    }

    /// <summary>
    /// Kasa Hızlı Satış Butonlarının sıralı ID listesini kaydeder
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveQuickSaleProducts([FromBody] List<int> productIds)
    {
        productIds ??= new List<int>();

        var allProducts = await _context.Products.ToListAsync();

        // Önce tüm ürünlerin IsQuickSale ve QuickSaleOrder değerlerini sıfırla
        foreach (var p in allProducts)
        {
            p.IsQuickSale = false;
            p.QuickSaleOrder = 0;
        }

        // Gönderilen ID listesine göre sırayla ata
        for (int i = 0; i < productIds.Count; i++)
        {
            var p = allProducts.FirstOrDefault(x => x.Id == productIds[i]);
            if (p != null)
            {
                p.IsQuickSale = true;
                p.QuickSaleOrder = i;
            }
        }

        await _context.SaveChangesAsync();

        var updatedQuickProducts = allProducts
            .Where(p => p.IsQuickSale && p.IsActive && p.StockQuantity > 0)
            .OrderBy(p => p.QuickSaleOrder)
            .Select(p => new
            {
                id = p.Id,
                name = p.Name,
                barcode = p.Barcode,
                salePrice = p.SalePrice,
                stockQuantity = p.StockQuantity,
                quickSaleOrder = p.QuickSaleOrder
            })
            .ToList();

        return Json(new { success = true, products = updatedQuickProducts });
    }

    private static string GetPaymentMethodDisplayName(PaymentMethod method) => method switch
    {
        PaymentMethod.Cash => "Nakit",
        PaymentMethod.CreditCard => "Kredi Kartı",
        PaymentMethod.Split => "Parçalı (Nakit + Kart)",
        PaymentMethod.MealCard => "Yemek Kartı",
        PaymentMethod.CreditAccount => "Cari / Açık Hesap",
        _ => "Nakit"
    };

    private static object MapProductDto(Product p) => new
    {
        id = p.Id,
        barcode = p.Barcode,
        name = p.Name,
        categoryId = p.CategoryId,
        categoryName = p.Category?.Name ?? "Genel",
        salePrice = p.SalePrice,
        purchasePrice = p.PurchasePrice,
        taxRate = p.TaxRate,
        stockQuantity = p.StockQuantity,
        criticalStockLevel = p.CriticalStockLevel,
        unit = p.Unit,
        isActive = p.IsActive,
        isQuickSale = p.IsQuickSale,
        quickSaleOrder = p.QuickSaleOrder
    };
}

