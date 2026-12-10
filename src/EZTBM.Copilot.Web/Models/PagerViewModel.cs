using Microsoft.AspNetCore.Routing;

namespace EZTBM.Copilot.Web.Models
{

/// <summary>Input to Views/Shared/_Pager.cshtml -- shared numbered-pager partial for the Log and
/// API Log pages. RouteValues should carry every filter the page applies (requestId,
/// conversationId, fromDate, toDate) EXCEPT "page", which the partial fills in itself per link.</summary>
public class PagerViewModel
{
    public int Page { get; set; }
    public int PageSize { get; set; }
    public int TotalCount { get; set; }
    public string Controller { get; set; }
    public string Action { get; set; }
    public RouteValueDictionary RouteValues { get; set; } = new RouteValueDictionary();
}
}
