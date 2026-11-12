using Microsoft.EntityFrameworkCore;

namespace SepetMarket.Models.ViewModels;

public interface IPagedResult
{
    int PageNumber { get; }
    int PageSize { get; }
    int TotalCount { get; }
    int TotalPages { get; }
    bool HasPreviousPage { get; }
    bool HasNextPage { get; }
    int FirstItemIndex { get; }
    int LastItemIndex { get; }
}

public class PagedResult<T> : IPagedResult
{
    public List<T> Items { get; set; } = new();
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = 10;
    public int TotalCount { get; set; }

    public int TotalPages => TotalCount == 0 ? 1 : (int)Math.Ceiling(TotalCount / (double)PageSize);
    public bool HasPreviousPage => PageNumber > 1;
    public bool HasNextPage => PageNumber < TotalPages;
    public int FirstItemIndex => TotalCount == 0 ? 0 : ((PageNumber - 1) * PageSize) + 1;
    public int LastItemIndex => Math.Min(PageNumber * PageSize, TotalCount);

    /// <summary>
    /// Veritabanı sorgusunu (IQueryable) SQL seviyesinde OFFSET/FETCH (Skip/Take) ile sayfalar.
    /// Belleğe tüm tabloyu çekmez, sadece ilgili sayfadaki (varsayılan 10) kaydı çeker.
    /// </summary>
    public static async Task<PagedResult<T>> CreateAsync(IQueryable<T> source, int pageNumber = 1, int pageSize = 10)
    {
        if (pageSize < 1) pageSize = 10;
        if (pageNumber < 1) pageNumber = 1;

        var totalCount = await source.CountAsync();
        var totalPages = totalCount == 0 ? 1 : (int)Math.Ceiling(totalCount / (double)pageSize);

        if (pageNumber > totalPages)
        {
            pageNumber = totalPages;
        }

        var items = await source
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return new PagedResult<T>
        {
            Items = items,
            PageNumber = pageNumber,
            PageSize = pageSize,
            TotalCount = totalCount
        };
    }
}

