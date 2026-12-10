using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

using EZTBM.Copilot.Web.Filters;
using EZTBM.Copilot.Web.Models;
using EZTBM.Copilot.Web.Services;

namespace EZTBM.Copilot.Web.Controllers
{

/// <summary>
/// Super-admin "Import Data" screen: upload an Excel file, forward it to AiService's
/// api/admin/data-import endpoint (append/update, not the destructive full-reload the
/// EZTBM.Copilot.DataImport console tool does). CIO/TBM Admin only, same gating as
/// UsersController/SettingsController.
/// </summary>
[TypeFilter(typeof(SessionAuthFilter))]
[TypeFilter(typeof(AdminAuthFilter))]
public class DataImportController : Controller
{
    private readonly AiServiceClient _ai;
    private readonly IHostingEnvironment _env;

    public DataImportController(AiServiceClient ai, IHostingEnvironment env)
    {
        _ai = ai;
        _env = env;
    }

    public IActionResult Index()
    {
        ViewBag.UserInfo = HttpContext.Session.GetUserInfo();
        return View();
    }

    /// <summary>Serves Content/Sample Import Template.xlsx -- a small, self-contained demo-company
    /// workbook covering all 8 recognized sheets, so an admin can download a "copy this format"
    /// starting point without digging through the repo. Same pattern as DocsController.Api.</summary>
    public IActionResult SampleTemplate()
    {
        var path = Path.Combine(_env.ContentRootPath, "Content", "Sample Import Template.xlsx");
        if (!System.IO.File.Exists(path)) return NotFound();
        return PhysicalFile(path, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "Sample Import Template.xlsx");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Upload(IFormFile file, CancellationToken ct)
    {
        var info = HttpContext.Session.GetUserInfo();
        ViewBag.UserInfo = info;

        if (file == null || file.Length == 0)
        {
            ModelState.AddModelError("", "Choose an .xlsx file to upload.");
            return View("Index");
        }

        using (var stream = file.OpenReadStream())
        {
            ViewBag.Result = await _ai.UploadDataImportAsync(stream, file.FileName, info.UserId, ct);
        }

        return View("Index");
    }
}
}
