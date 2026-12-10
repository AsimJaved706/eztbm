using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

using ClosedXML.Excel;
using EZTBM.Copilot.AiService.Access;
using EZTBM.Copilot.AiService.Data;

namespace EZTBM.Copilot.AiService.Controllers
{

/// <summary>
/// Super-admin "Import Data" upload (append/update, not the destructive full-reload the
/// EZTBM.Copilot.DataImport console tool does). CIO/TBM Admin only, deployment-wide like
/// SettingsController -- an uploaded workbook can contain rows for any company.
/// </summary>
[Route("api/admin/data-import")]
public class DataImportController : ControllerBase
{
    private const long MaxFileSizeBytes = 20 * 1024 * 1024;

    private readonly DataImportRepository _repository;
    private readonly UserScopeLoader _scopeLoader;

    public DataImportController(DataImportRepository repository, UserScopeLoader scopeLoader)
    {
        _repository = repository;
        _scopeLoader = scopeLoader;
    }

    [HttpPost]
    [RequestSizeLimit(MaxFileSizeBytes)]
    public async Task<IActionResult> Post([FromForm] int requestingUserId, [FromForm] IFormFile file, CancellationToken ct)
    {
        try
        {
            await RequireAdminAsync(requestingUserId);

            if (file == null || file.Length == 0)
                return BadRequest("No file was uploaded.");
            if (file.Length > MaxFileSizeBytes)
                return BadRequest("File is too large (20 MB limit).");
            if (!file.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
                return BadRequest("Only .xlsx files are supported.");

            using (var stream = file.OpenReadStream())
            using (var wb = new XLWorkbook(stream))
            {
                var result = await _repository.ImportAsync(wb, ct);
                return Ok(result);
            }
        }
        catch (UnauthorizedAccessException)
        {
            return StatusCode(StatusCodes.Status403Forbidden);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("not found"))
        {
            return NotFound(ex.Message);
        }
    }

    private async Task RequireAdminAsync(int requestingUserId)
    {
        var scope = await _scopeLoader.LoadAsync(requestingUserId);
        if (!scope.IsAdmin) throw new UnauthorizedAccessException();
    }
}
}
