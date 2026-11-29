using GCTL.Core.ViewModels.Common;
using GCTL.Core.ViewModels.UserLogs;
using GCTL.Service.UserLogs;
using GCTL.UI.Core.ViewModels.UserLog;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace GCTL.UI.Core.Controllers
{
    [Authorize]
    public class UserLogController : BaseController
    {
        private readonly IUserLogPageService service;

        public UserLogController(IUserLogPageService service)
        {
            this.service = service;
        }

        public async Task<IActionResult> Index()
        {
            var users = await service.GetUserDropdown();
            ViewBag.Users = new SelectList(users, "Code", "Name");

            var model = new UserLogPageVM
            {
                PageUrl = Url.Action(nameof(Index)),
                Breadcrumb = "User Logs",
                PageTitle = "User Logs"
            };

            return View(model);
        }

        [HttpGet]
        [HttpPost]
        public async Task<IActionResult> GetPaginatedData([FromQuery] List<string>? employeeIds = null)
        {
            try
            {
                var isPost = HttpMethods.IsPost(Request.Method);
                var draw = isPost ? Request.Form["draw"].FirstOrDefault() : Request.Query["draw"].FirstOrDefault();
                var start = isPost ? Request.Form["start"].FirstOrDefault() : Request.Query["start"].FirstOrDefault();
                var length = isPost ? Request.Form["length"].FirstOrDefault() : Request.Query["length"].FirstOrDefault();
                var searchValue = isPost ? Request.Form["search[value]"].FirstOrDefault() : Request.Query["search[value]"].FirstOrDefault();
                var sortColumnIndex = isPost ? Request.Form["order[0][column]"].FirstOrDefault() : Request.Query["order[0][column]"].FirstOrDefault();
                var sortColumn = isPost ? Request.Form[$"columns[{sortColumnIndex}][data]"].FirstOrDefault() : Request.Query[$"columns[{sortColumnIndex}][data]"].FirstOrDefault();
                var sortDirection = isPost ? Request.Form["order[0][dir]"].FirstOrDefault() : Request.Query["order[0][dir]"].FirstOrDefault();

                var selectedEmployees = new List<string>();
                if (employeeIds != null && employeeIds.Any())
                {
                    selectedEmployees.AddRange(employeeIds);
                }

                if (isPost && Request.HasFormContentType)
                {
                    var formEmployees = Request.Form["employeeIds[]"].ToList();
                    if (!formEmployees.Any())
                    {
                        formEmployees = Request.Form["employeeIds[0]"].ToList();
                    }
                    if (formEmployees.Any())
                    {
                        selectedEmployees.AddRange(formEmployees);
                    }
                }
                else
                {
                    var queryEmployees = Request.Query["employeeIds[]"].ToList();
                    if (!queryEmployees.Any())
                    {
                        queryEmployees = Request.Query["employeeIds[0]"].ToList();
                    }
                    if (queryEmployees.Any())
                    {
                        selectedEmployees.AddRange(queryEmployees);
                    }
                }

                selectedEmployees = selectedEmployees.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToList();

                var pageSize = string.IsNullOrEmpty(length) ? 10 : Convert.ToInt32(length);
                var page = string.IsNullOrEmpty(start) ? 1 : (Convert.ToInt32(start) / pageSize) + 1;

                var result = await service.GetPaginatedDataAsync(
                    searchValue ?? string.Empty,
                    page,
                    pageSize,
                    sortColumn ?? string.Empty,
                    sortDirection ?? string.Empty,
                    selectedEmployees);

                return Ok(new
                {
                    draw = draw,
                    recordsTotal = result.TotalRecords,
                    recordsFiltered = result.FilterRecords,
                    data = result.Data
                });
            }
            catch (Exception ex)
            {
                return Json(new { error = ex.Message });
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetUserPaged(string search = "", int page = 1)
        {
            var (data, hasMore) = await service.GetUserDropdown(search, page);
            return Json(new { data, hasMore });
        }

        [HttpPost("UserLog/PagesUsers")]
        public async Task<IActionResult> GetUsersPagedAsync([FromBody] PagedClassVM req)
        {
            var data = await service.GetUsersAsync(req ?? new PagedClassVM());
            return Json(new { isSuccess = true, data = data });
        }
    }
}

