using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SepetMarket.Constants;
using SepetMarket.Data;
using SepetMarket.Models.Entities;

namespace SepetMarket.Services;

public class AdminAuditService : IAdminAuditService
{
    private const string GenesisHash = "GENESIS";
    private static readonly SemaphoreSlim ChainLock = new(1, 1);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = false
    };

    private readonly AppDbContext _context;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public AdminAuditService(
        AppDbContext context,
        IHttpContextAccessor httpContextAccessor)
    {
        _context = context;
        _httpContextAccessor = httpContextAccessor;
    }

    public async Task LogAsync(AdminAuditEntry entry)
    {
        var httpContext = _httpContextAccessor.HttpContext;
        var principal = httpContext?.User;

        var actorUserId = entry.ActorUserId ?? principal?.FindFirstValue(ClaimTypes.NameIdentifier) ?? "system";
        var actorEmail = entry.ActorEmail ?? principal?.FindFirstValue(ClaimTypes.Email) ?? principal?.Identity?.Name ?? "-";
        var actorName = entry.ActorName ?? principal?.FindFirstValue(TenantClaimTypes.FullName) ?? actorEmail;

        var actorRole = entry.ActorRole;
        if (string.IsNullOrWhiteSpace(actorRole))
        {
            if (principal?.IsInRole(AppRoles.SystemOwner) == true)
                actorRole = AppRoles.SystemOwner;
            else if (principal?.IsInRole(AppRoles.SuperAdmin) == true)
                actorRole = AppRoles.SuperAdmin;
            else
                actorRole = "Unknown";
        }

        // Eğer kullanıcı adı hâlâ e-posta veya boşsa DB'den güncel adını çek
        if ((string.IsNullOrWhiteSpace(actorName) || actorName == actorEmail)
            && !string.IsNullOrWhiteSpace(actorUserId)
            && actorUserId != "system")
        {
            var dbActor = await _context.Users
                .AsNoTracking()
                .Where(u => u.Id == actorUserId)
                .Select(u => new { u.FullName, u.Email })
                .FirstOrDefaultAsync();

            if (dbActor != null)
            {
                if (!string.IsNullOrWhiteSpace(dbActor.FullName))
                    actorName = dbActor.FullName;
                if (!string.IsNullOrWhiteSpace(dbActor.Email) && actorEmail == "-")
                    actorEmail = dbActor.Email;
            }
        }

        var ipAddress = ResolveClientIp(httpContext);
        var userAgent = Truncate(httpContext?.Request.Headers.UserAgent.ToString(), 256);

        var oldJson = entry.OldValues != null ? JsonSerializer.Serialize(entry.OldValues, JsonOptions) : null;
        var newJson = entry.NewValues != null ? JsonSerializer.Serialize(entry.NewValues, JsonOptions) : null;

        // Saniye hassasiyetine sabitlenmiş zaman damgası (MySQL roundtrip sonrası SHA-256 deterministik doğrulaması için)
        var now = DateTime.Now;
        var createdAt = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, now.Second, DateTimeKind.Unspecified);

        await ChainLock.WaitAsync();
        try
        {
            var previousHash = await _context.AdminAuditLogs
                .AsNoTracking()
                .OrderByDescending(a => a.Id)
                .Select(a => a.RowHash)
                .FirstOrDefaultAsync() ?? GenesisHash;

            var log = new AdminAuditLog
            {
                CreatedAt = createdAt,
                ActorUserId = Truncate(actorUserId, 64) ?? "system",
                ActorName = Truncate(actorName, 150) ?? "-",
                ActorEmail = Truncate(actorEmail, 150) ?? "-",
                ActorRole = Truncate(actorRole, 40) ?? "Unknown",
                Category = Truncate(entry.Category, 40) ?? AuditCategories.Company,
                Action = Truncate(entry.Action, 60) ?? "Unknown",
                Severity = Truncate(entry.Severity, 20) ?? AuditSeverities.Info,
                TargetCompanyId = entry.TargetCompanyId,
                TargetCompanyName = Truncate(entry.TargetCompanyName, 150),
                TargetEntityId = Truncate(entry.TargetEntityId, 64),
                Summary = Truncate(entry.Summary, 400) ?? "-",
                OldValuesJson = oldJson,
                NewValuesJson = newJson,
                IpAddress = Truncate(ipAddress, 64),
                UserAgent = userAgent,
                PreviousHash = previousHash
            };

            log.RowHash = ComputeRowHash(log);

            _context.AdminAuditLogs.Add(log);
            await _context.SaveChangesAsync();
        }
        finally
        {
            ChainLock.Release();
        }
    }

    public async Task<AuditChainVerificationResult> VerifyChainIntegrityAsync()
    {
        var logs = await _context.AdminAuditLogs
            .AsNoTracking()
            .OrderBy(a => a.Id)
            .ToListAsync();

        var expectedPrevious = GenesisHash;
        foreach (var log in logs)
        {
            if (!string.Equals(log.PreviousHash, expectedPrevious, StringComparison.Ordinal))
            {
                return new AuditChainVerificationResult
                {
                    IsValid = false,
                    CheckedCount = logs.Count,
                    FirstBrokenLogId = log.Id,
                    FailureReason = $"Kayıt #{log.Id} önceki zincir imzasıyla eşleşmiyor (aradan kayıt silinmiş olabilir)."
                };
            }

            var computed = ComputeRowHash(log);
            if (!string.Equals(log.RowHash, computed, StringComparison.Ordinal))
            {
                return new AuditChainVerificationResult
                {
                    IsValid = false,
                    CheckedCount = logs.Count,
                    FirstBrokenLogId = log.Id,
                    FailureReason = $"Kayıt #{log.Id} içeriği sonradan değiştirilmiş (SHA-256 uyuşmazlığı)."
                };
            }

            expectedPrevious = log.RowHash;
        }

        return new AuditChainVerificationResult
        {
            IsValid = true,
            CheckedCount = logs.Count
        };
    }

    private static string ComputeRowHash(AdminAuditLog log)
    {
        var payload = string.Join('|',
            log.PreviousHash,
            log.CreatedAt.ToString("yyyy-MM-dd HH:mm:ss"),
            log.ActorUserId,
            log.ActorEmail,
            log.ActorRole,
            log.Category,
            log.Action,
            log.Severity,
            log.TargetCompanyId?.ToString() ?? string.Empty,
            log.TargetCompanyName ?? string.Empty,
            log.TargetEntityId ?? string.Empty,
            log.Summary,
            log.OldValuesJson ?? string.Empty,
            log.NewValuesJson ?? string.Empty,
            log.IpAddress ?? string.Empty);

        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(payload));
        return Convert.ToHexString(bytes);
    }

    private static string? ResolveClientIp(HttpContext? context)
    {
        if (context == null) return null;

        var forwarded = context.Request.Headers["X-Forwarded-For"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(forwarded))
        {
            var first = forwarded.Split(',', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();
            if (!string.IsNullOrWhiteSpace(first))
                return first;
        }

        var remoteIp = context.Connection.RemoteIpAddress;
        if (remoteIp == null) return null;
        if (remoteIp.IsIPv4MappedToIPv6) return remoteIp.MapToIPv4().ToString();
        return remoteIp.ToString();
    }

    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value)) return value;
        return value.Length <= maxLength ? value : value[..maxLength];
    }
}
