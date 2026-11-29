using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace GCTL.UI.Core.Controllers;

public class HomeController : BaseController
{
    public IActionResult Index()
    {
        return RedirectToAction("Index", "Dashboard");
    }

    [AllowAnonymous]
    [HttpGet]
    [Route("Home/NotFoundPage")]
    [Route("NotFound")]
    [Route("404")]
    public IActionResult NotFoundPage(int? statusCode = 404)
    {
        var code = statusCode ?? 404;
        Response.StatusCode = code;

        // Retrieve original path
        var feature = HttpContext.Features.Get<IStatusCodeReExecuteFeature>();
        var originalPath = feature != null
            ? $"{feature.OriginalPathBase}{feature.OriginalPath}{feature.OriginalQueryString}"
            : (HttpContext.Request.Path.Value != "/Home/NotFoundPage" ? HttpContext.Request.Path.Value ?? "" : "");

        // If the requested path is a missing static file/asset (css, js, images, fonts), return simple 404 without rendering full page
        var checkPath = feature?.OriginalPath ?? HttpContext.Request.Path.Value ?? "";
        var ext = System.IO.Path.GetExtension(checkPath);
        if (!string.IsNullOrEmpty(ext))
        {
            var staticExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                ".css", ".js", ".map", ".png", ".jpg", ".jpeg", ".gif", ".svg", ".ico", ".woff", ".woff2", ".ttf", ".eot"
            };
            if (staticExtensions.Contains(ext))
            {
                return NotFound();
            }
        }

        // If it's an AJAX / API request, return JSON so client scripts don't fail
        var isAjax = string.Equals(Request.Headers["X-Requested-With"], "XMLHttpRequest", StringComparison.OrdinalIgnoreCase)
                     || (Request.Headers["Accept"].ToString().Contains("application/json") && !Request.Headers["Accept"].ToString().Contains("text/html"));

        if (isAjax)
        {
            return Json(new
            {
                success = false,
                statusCode = code,
                message = "The requested URL or endpoint was not found.",
                path = originalPath
            });
        }

        ViewData["Title"] = "404 - URL Not Found";
        ViewData["HideBreadcrumb"] = true;
        ViewBag.StatusCode = code;
        ViewBag.OriginalPath = originalPath;
        ViewBag.ReferrerUrl = Request.Headers["Referer"].ToString();

        return View("NotFound");
    }

    [AllowAnonymous]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View();
    }
}
