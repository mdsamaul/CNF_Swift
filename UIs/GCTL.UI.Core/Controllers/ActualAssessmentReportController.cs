using GCTL.Core.Data;
using GCTL.Core.ViewModels.AssessmentReport;
using GCTL.Data.Models;
using GCTL.Service.AssessmentReport;
using GCTL.Service.CustomerRelationshipManagement.AddSalesCustomer;
using GCTL.Service.ShipmentMode;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace GCTL.UI.Core.Controllers
{
    [Authorize]
    public class ActualAssessmentReportController : BaseController
    {
        private readonly IActualAssessmentReportService _reportService;
        private readonly IShipmentMode _shipmentMode;
        private readonly ISalesCustomerService _customerService;
        private readonly IGenericRepository<SepDocumentation> _sepDocRepo;
        private readonly IGenericRepository<SalesDefImporterInfo> _importerRepo;
        private readonly IGenericRepository<CoreImporterInformation> _coreImporterRepo;

        public ActualAssessmentReportController(
            IActualAssessmentReportService reportService,
            IShipmentMode shipmentMode,
            ISalesCustomerService customerService,
            IGenericRepository<SepDocumentation> sepDocRepo,
            IGenericRepository<SalesDefImporterInfo> importerRepo,
            IGenericRepository<CoreImporterInformation> coreImporterRepo) : base()
        {
            _reportService = reportService;
            _shipmentMode = shipmentMode;
            _customerService = customerService;
            _sepDocRepo = sepDocRepo;
            _importerRepo = importerRepo;
            _coreImporterRepo = coreImporterRepo;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            await PopulateDropdowns();
            return View();
        }

        private async Task PopulateDropdowns()
        {
            try
            {
                var shipmentModes = await _shipmentMode.GetAllExpenseTypesAsync();
                ViewBag.ShipmentModes = new SelectList(shipmentModes ?? new(), "ExpenseTypeID", "ExpenseType");

                var customers = await _customerService.SelectionCustomerAsync();
                ViewBag.Customers = new SelectList(customers ?? Enumerable.Empty<GCTL.Core.ViewModels.Common.CommonSelectModel>(), "Code", "Name");

                var importersFromCore = await _coreImporterRepo.All().AsNoTracking()
                    .Where(x => !string.IsNullOrEmpty(x.ImporterName))
                    .OrderBy(x => x.ImporterName)
                    .Select(x => new { Code = x.ImporterName, Name = x.ImporterName })
                    .ToListAsync();

                var importersFromSales = await _importerRepo.All().AsNoTracking()
                    .Where(x => !string.IsNullOrEmpty(x.Name))
                    .OrderBy(x => x.Name)
                    .Select(x => new { Code = x.Name, Name = x.Name })
                    .ToListAsync();

                var allImporters = importersFromCore
                    .Concat(importersFromSales)
                    .GroupBy(x => x.Name)
                    .Select(g => g.First())
                    .OrderBy(x => x.Name)
                    .ToList();

                ViewBag.Importers = new SelectList(allImporters, "Code", "Name");

                var jobNos = await _sepDocRepo.All().AsNoTracking()
                    .Where(x => !string.IsNullOrEmpty(x.JobNo))
                    .OrderByDescending(x => x.Tc)
                    .Select(x => x.JobNo)
                    .Distinct()
                    .Take(300)
                    .ToListAsync();
                ViewBag.JobNos = new SelectList(jobNos);
            }
            catch (Exception ex)
            {
                ViewBag.ShipmentModes = new SelectList(new List<string>());
                ViewBag.Customers = new SelectList(new List<string>());
                ViewBag.Importers = new SelectList(new List<string>());
                ViewBag.JobNos = new SelectList(new List<string>());
                Console.WriteLine($"Error loading dropdowns: {ex.Message}");
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetJobsByCustomer([FromQuery] string customerId)
        {
            try
            {
                var query = _sepDocRepo.All().AsNoTracking()
                    .Where(x => !string.IsNullOrEmpty(x.JobNo));

                if (!string.IsNullOrWhiteSpace(customerId))
                {
                    var customerIds = customerId.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    if (customerIds.Length > 0)
                    {
                        query = query.Where(x => customerIds.Contains(x.CustomerId));
                    }
                }

                var jobNos = await query
                    .OrderByDescending(x => x.Tc)
                    .Select(x => x.JobNo)
                    .Distinct()
                    .Take(300)
                    .ToListAsync();

                return Json(new { success = true, jobs = jobNos });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetGridData([FromQuery] ActualAssessmentReportFilterVM filter)
        {
            try
            {
                var result = await _reportService.GetGridDataAsync(filter);
                return Json(new { success = true, data = result });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        [HttpGet]
        public async Task<IActionResult> Preview([FromQuery] ActualAssessmentReportFilterVM filter)
        {
            try
            {
                byte[] pdfData = await _reportService.GeneratePdfReportAsync(filter);
                return File(pdfData, "application/pdf");
            }
            catch (Exception ex)
            {
                return BadRequest($"Error generating preview: {ex.Message}");
            }
        }

        [HttpGet]
        public async Task<IActionResult> Download([FromQuery] ActualAssessmentReportFilterVM filter)
        {
            try
            {
                string format = (filter.Format ?? "PDF").Trim().ToLower();

                if (format.Contains("excel") || format.Contains("xlsx"))
                {
                    byte[] excelData = await _reportService.GenerateExcelReportAsync(filter);
                    return File(excelData, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"Actual_Assessment_Report_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx");
                }
                else if (format.Contains("csv"))
                {
                    byte[] csvData = await _reportService.GenerateCsvReportAsync(filter);
                    return File(csvData, "text/csv", $"Actual_Assessment_Report_{DateTime.Now:yyyyMMdd_HHmmss}.csv");
                }
                else
                {
                    byte[] pdfData = await _reportService.GeneratePdfReportAsync(filter);
                    return File(pdfData, "application/pdf", $"Actual_Assessment_Report_{DateTime.Now:yyyyMMdd_HHmmss}.pdf");
                }
            }
            catch (Exception ex)
            {
                return BadRequest($"Error downloading file: {ex.Message}");
            }
        }
    }
}
