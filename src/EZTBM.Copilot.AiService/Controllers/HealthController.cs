using System;
using Microsoft.AspNetCore.Mvc;

namespace EZTBM.Copilot.AiService.Controllers
{
    [Route("health")]
    public class HealthController : Controller
    {
        [HttpGet]
        public IActionResult Get()
        {
            return Ok(new { status = "healthy", timeUtc = DateTime.UtcNow });
        }
    }
}
