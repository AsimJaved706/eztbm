using System.Collections.Generic;

namespace EZTBM.Copilot.AiService.Data
{

/// <summary>
/// One page of rows plus the total row count across all pages (not just this page), so a client
/// can render a real numbered pager ("Page 2 of 14, showing 101-200 of 1,342") instead of a bare
/// Prev/Next with no sense of scale.
/// </summary>
public class PagedResult<T>
{
    public IReadOnlyList<T> Rows { get; }
    public int TotalCount { get; }
    public int Page { get; }
    public int PageSize { get; }

    public PagedResult(IReadOnlyList<T> Rows, int TotalCount, int Page, int PageSize)
    {
        this.Rows = Rows;
        this.TotalCount = TotalCount;
        this.Page = Page;
        this.PageSize = PageSize;
    }
}
}
