using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SepetMarket.Data;
using SepetMarket.Models.Entities;
using SepetMarket.Services;

var builder = WebApplication.CreateBuilder(args);

// 0. Multi-Tenant (Çoklu Mağaza) Servisleri & Otomatik Abonelik Süresi Kontrolü
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ITenantService, TenantService>();
builder.Services.AddScoped<IAdminAuditService, AdminAuditService>();
builder.Services.AddHostedService<SubscriptionExpiryService>();

// 1. Veritabanı Bağlantısı (EF Core & MySQL / MariaDB - Pomelo)
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' bulunamadı.");

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseMySql(connectionString, ServerVersion.AutoDetect(connectionString)));

// 2. ASP.NET Core Identity Yapılandırması (AppUser & IdentityRole)
builder.Services.AddIdentity<AppUser, IdentityRole>(options =>
{
    options.Password.RequireDigit = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireUppercase = false;
    options.Password.RequireNonAlphanumeric = false;
    options.Password.RequiredLength = 6;
    options.User.RequireUniqueEmail = true;
})
.AddEntityFrameworkStores<AppDbContext>()
.AddClaimsPrincipalFactory<AppUserClaimsPrincipalFactory>()
.AddDefaultTokenProviders();

// 3. Identity Cookie Ayarları
builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.LogoutPath = "/Account/Logout";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.ExpireTimeSpan = TimeSpan.FromHours(12);
    options.SlidingExpiration = true;
});

builder.Services.AddControllersWithViews(options =>
{
    // Ondalık sayıların nokta/virgül ayrımında binlik basamak olarak algılanmasını önleyen binder (Form Verileri İçin)
    options.ModelBinderProviders.Insert(0, new DecimalModelBinderProvider());
})
.AddJsonOptions(options =>
{
    // JSON API isteklerinde [FromBody] gelen tutarlarda . ve , ayrımını sorunsuz işleyen converter (Parçalı Ödeme ve POS İçin)
    options.JsonSerializerOptions.Converters.Add(new FlexibleDecimalJsonConverter());
    options.JsonSerializerOptions.Converters.Add(new FlexibleNullableDecimalJsonConverter());
});

var app = builder.Build();

// 4. Başlangıçta Veritabanı Migration ve Seed Data (SuperAdmin/CompanyAdmin/Cashier Rolleri & Örnek Ürünler)
await using (var scope = app.Services.CreateAsyncScope())
{
    var services = scope.ServiceProvider;
    await DbSeeder.SeedAsync(services);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<TenantSessionMiddleware>();

app.MapControllerRoute(
    name: "areas",
    pattern: "{area:exists}/{controller=Dashboard}/{action=Index}/{id?}");

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

await app.RunAsync();
