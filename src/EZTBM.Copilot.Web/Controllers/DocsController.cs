using System.IO;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using EZTBM.Copilot.Web.Filters;
using EZTBM.Copilot.Web.Services;

namespace EZTBM.Copilot.Web.Controllers
{
    /// <summary>
    /// Serves API_DOCUMENTATION.md as a real page at /Docs/Api, so the client can open a URL
    /// instead of digging through the repo for the markdown file. Any logged-in user can view it
    /// (it's documentation, not sensitive data) -- same gate as the Log page, not admin-only.
    /// </summary>
    [TypeFilter(typeof(SessionAuthFilter))]
    public class DocsController : Controller
    {
        private readonly IHostingEnvironment _env;

        public DocsController(IHostingEnvironment env)
        {
            _env = env;
        }

        public IActionResult Api()
        {
            var path = Path.Combine(_env.ContentRootPath, "Content", "API_DOCUMENTATION.md");
            var markdown = System.IO.File.Exists(path)
                ? System.IO.File.ReadAllText(path)
                : "# API Documentation\n\nDocumentation file not found on this deployment.";

            ViewBag.Html = MarkdownRenderer.ToHtml(markdown);
            ViewBag.UserInfo = HttpContext.Session.GetUserInfo();
            return View();
        }
    }
}
