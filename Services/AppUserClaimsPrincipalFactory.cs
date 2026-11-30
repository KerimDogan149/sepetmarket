using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SepetMarket.Constants;
using SepetMarket.Data;
using SepetMarket.Models.Entities;

namespace SepetMarket.Services;

/// <summary>
/// Kullanıcı oturum açtığında ASP.NET Core Identity Cookie içine CompanyId, CompanyName ve FullName claim'lerini ekler.
/// </summary>
public class AppUserClaimsPrincipalFactory : UserClaimsPrincipalFactory<AppUser, IdentityRole>
{
    private readonly AppDbContext _context;

    public AppUserClaimsPrincipalFactory(
        UserManager<AppUser> userManager,
        RoleManager<IdentityRole> roleManager,
        IOptions<IdentityOptions> optionsAccessor,
        AppDbContext context)
        : base(userManager, roleManager, optionsAccessor)
    {
        _context = context;
    }

    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(AppUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);

        if (!string.IsNullOrWhiteSpace(user.FullName))
        {
            identity.AddClaim(new Claim(TenantClaimTypes.FullName, user.FullName));
        }

        if (user.CompanyId.HasValue && user.CompanyId.Value > 0)
        {
            identity.AddClaim(new Claim(TenantClaimTypes.CompanyId, user.CompanyId.Value.ToString()));

            var company = await _context.Companies
                .AsNoTracking()
                .Where(c => c.Id == user.CompanyId.Value)
                .Select(c => new { c.Name, c.Code })
                .FirstOrDefaultAsync();

            if (company != null)
            {
                identity.AddClaim(new Claim(TenantClaimTypes.CompanyName, company.Name));
                identity.AddClaim(new Claim(TenantClaimTypes.CompanyCode, company.Code));
            }
        }

        return identity;
    }
}
