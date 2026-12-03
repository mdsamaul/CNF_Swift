using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using GCTL.Core.Data;
using GCTL.Core.DataTables;
using GCTL.Core.ViewModels.DeleteHistories;
using GCTL.Core.ViewModels.DeliveryPlanInfo;
using GCTL.Data.Models;
using GCTL.Service.DeleteHistories;
using GCTL.Service.Pagination;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SepDocumentationModel = GCTL.Data.Models.SepDocumentation;

namespace GCTL.Service.DeliveryPlanInfo
{
    public class DeliveryPlanInfoService : AppService<CfDeliveryPlan>, IDeliveryPlanInfoService
    {
        private readonly IRepository<CfDeliveryPlan> _planRepo;
        private readonly IRepository<SepDocumentationModel> _docRepo;
        private readonly IRepository<SalesCustomer> _customerRepo;
        private readonly IRepository<CfDefExpenseType> _shipmentModeRepo;
        private readonly IRepository<CfOperationalFundRequisitionEntry> _ofrRepo;
        private readonly IDeleteHistoryService _deleteHistoryService;

        private static readonly string[] DateFormats =
        {
            "dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd", "d-M-yyyy", "dd-MM-yyyy"
        };

        private static readonly string[] DateTimeFormats =
        {
            "dd/MM/yyyy hh:mm:ss tt",
            "dd/MM/yyyy hh.mm.ss tt",
            "dd/MM/yyyy HH:mm:ss",
            "dd/MM/yyyy hh:mm tt",
            "dd/MM/yyyy HH:mm",
            "dd-MM-yyyy hh:mm:ss tt",
            "dd-MM-yyyy HH:mm:ss",
            "dd-MM-yyyy HH:mm",
            "yyyy-MM-dd HH:mm:ss",
            "yyyy-MM-dd HH:mm",
            "yyyy-MM-ddTHH:mm:ss",
            "yyyy-MM-ddTHH:mm",
            "dd/MM/yyyy"
        };

        public DeliveryPlanInfoService(
            IRepository<CfDeliveryPlan> planRepo,
            IRepository<SepDocumentationModel> docRepo,
            IRepository<SalesCustomer> customerRepo,
            IRepository<CfDefExpenseType> shipmentModeRepo,
            IRepository<CfOperationalFundRequisitionEntry> ofrRepo,
            IDeleteHistoryService deleteHistoryService) : base(planRepo)
        {
            _planRepo = planRepo;
            _docRepo = docRepo;
            _customerRepo = customerRepo;
            _shipmentModeRepo = shipmentModeRepo;
            _ofrRepo = ofrRepo;
            _deleteHistoryService = deleteHistoryService;
        }

        public async Task<PaginationResponse<DeliveryPlanJobItemVM>> GetPendingJobsAsync(
            PaginationRequest request,
            string customerId = "",
            string shipmentModeId = "",
            string? dateFrom = null,
            string? dateTo = null,
            string branch = "",
            string port = "",
            string jobStatus = "")
        {
            var query = (from d in _docRepo.All().AsNoTracking()
                         where !_planRepo.All().Any(p => p.JobNo == d.JobNo)

                         join c in _customerRepo.All().AsNoTracking()
                             on d.CustomerId equals c.CustomerId into cc
                         from c in cc.DefaultIfEmpty()

                         join e in _shipmentModeRepo.All().AsNoTracking()
                             on d.ExpenseTypeId equals e.ExpenseTypeId into ee
                         from e in ee.DefaultIfEmpty()

                         select new DeliveryPlanJobItemVM
                         {
                             Tc = d.Tc,
                             JobNo = d.JobNo,
                             ConsoleNo = d.ConsoleNo ?? "",
                             JobDate = d.Date,
                             DocReceivedDate = d.DocReceivedDate,
                             CustomerID = d.CustomerId ?? "",
                             Customer = c != null ? (c.CustomerName ?? "") : "",
                             CustomerAddress = c != null ? (c.CustomerAddress ?? "") : "",
                             Invoice = d.InvoiceNo ?? "",
                             Beno = d.Beno ?? "",
                             ShipmentModeID = e != null ? (e.ExpenseTypeId ?? "") : "",
                             ShipmentMode = e != null ? (e.ExpenseType ?? "") : "",
                             BranchID = d.BranchCode ?? d.CompanyCode ?? "",
                             PortID = d.PortNameId ?? "",
                             JobStatus = d.ShipmentStatus ?? ""
                         }).AsNoTracking();

            if (!string.IsNullOrWhiteSpace(customerId))
            {
                var ids = customerId.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (ids.Length == 1) query = query.Where(x => x.CustomerID == ids[0]);
                else if (ids.Length > 1) query = query.Where(x => ids.Contains(x.CustomerID));
            }

            if (!string.IsNullOrWhiteSpace(shipmentModeId))
            {
                var ids = shipmentModeId.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (ids.Length == 1) query = query.Where(x => x.ShipmentModeID == ids[0]);
                else if (ids.Length > 1) query = query.Where(x => ids.Contains(x.ShipmentModeID));
            }

            if (!string.IsNullOrWhiteSpace(branch))
            {
                var ids = branch.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (ids.Length == 1) query = query.Where(x => x.BranchID == ids[0]);
                else if (ids.Length > 1) query = query.Where(x => ids.Contains(x.BranchID));
            }

            if (!string.IsNullOrWhiteSpace(port))
            {
                var ids = port.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (ids.Length == 1) query = query.Where(x => x.PortID == ids[0]);
                else if (ids.Length > 1) query = query.Where(x => ids.Contains(x.PortID));
            }

            if (!string.IsNullOrWhiteSpace(jobStatus))
            {
                var statuses = jobStatus.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (statuses.Length == 1) query = query.Where(x => x.JobStatus == statuses[0]);
                else if (statuses.Length > 1) query = query.Where(x => statuses.Contains(x.JobStatus));
            }

            if (!string.IsNullOrWhiteSpace(dateFrom) &&
                DateTime.TryParseExact(dateFrom.Trim(), DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var fDate))
            {
                query = query.Where(x => x.JobDate >= fDate);
            }

            if (!string.IsNullOrWhiteSpace(dateTo) &&
                DateTime.TryParseExact(dateTo.Trim(), DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var tDate))
            {
                var tDateEnd = tDate.Date.AddDays(1);
                query = query.Where(x => x.JobDate < tDateEnd);
            }

            if (string.IsNullOrWhiteSpace(request.SortColumn))
                request.SortColumn = nameof(DeliveryPlanJobItemVM.Tc);
            if (string.IsNullOrWhiteSpace(request.SortOrder))
                request.SortOrder = "desc";

            var result = await PaginationService<DeliveryPlanJobItemVM>.GetPaginatedData(query, request);
            if (result.Data != null)
            {
                foreach (var item in result.Data)
                {
                    item.ConsoleNo = CleanNullText(item.ConsoleNo);
                    item.Invoice = CleanNullText(item.Invoice);
                    item.Beno = CleanNullText(item.Beno);
                    item.CustomerAddress = CleanNullText(item.CustomerAddress);
                }
            }
            return result;
        }

        private static string CleanNullText(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            var t = value.Trim();
            if (t.Equals("NULL", StringComparison.OrdinalIgnoreCase) ||
                t.Equals("NILL", StringComparison.OrdinalIgnoreCase) ||
                t.Equals("NIL", StringComparison.OrdinalIgnoreCase))
            {
                return string.Empty;
            }
            return t;
        }

        public async Task<DeliveryPlanJobHeaderVM?> GetJobHeaderAsync(string jobNo)
        {
            if (string.IsNullOrWhiteSpace(jobNo)) return null;
            var trimmedJobNo = jobNo.Trim();

            var doc = await (from d in _docRepo.All().AsNoTracking()
                             where d.JobNo == trimmedJobNo
                             join c in _customerRepo.All().AsNoTracking()
                                 on d.CustomerId equals c.CustomerId into cc
                             from c in cc.DefaultIfEmpty()
                             join e in _shipmentModeRepo.All().AsNoTracking()
                                 on d.ExpenseTypeId equals e.ExpenseTypeId into ee
                             from e in ee.DefaultIfEmpty()
                             select new
                             {
                                 d.JobNo,
                                 d.ConsoleNo,
                                 ShipmentMode = e != null ? (e.ExpenseType ?? "") : "",
                                 CustomerName = c != null ? (c.CustomerName ?? "") : "",
                                 CustomerAddress = c != null ? (c.CustomerAddress ?? (d.CustomerAddress ?? "")) : (d.CustomerAddress ?? ""),
                                 d.Lcvalue,
                                 d.InvoiceNo,
                                 d.MaterialDescription,
                                 d.Quntity1,
                                 d.Quntity2,
                                 d.Eta,
                                 d.Ata,
                                 d.Etb,
                                 d.Atb,
                                 d.UnStuffingLocationDate,
                                 d.DateOfClearence,
                                 d.Remarks
                             }).FirstOrDefaultAsync();

            if (doc == null) return null;

            var ofrNo = await _ofrRepo.All().AsNoTracking()
                .Where(o => o.JobNo == trimmedJobNo)
                .OrderByDescending(o => o.Tc)
                .Select(o => o.Ofrno)
                .FirstOrDefaultAsync();

            static string FmtDate(DateTime? dt) => dt.HasValue ? dt.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : string.Empty;
            static string FmtNum(decimal? val) => val.HasValue ? val.Value.ToString("0.##", CultureInfo.InvariantCulture) : string.Empty;

            return new DeliveryPlanJobHeaderVM
            {
                JobNo = doc.JobNo ?? string.Empty,
                ConsoleNo = CleanNullText(doc.ConsoleNo),
                ShipmentMode = CleanNullText(doc.ShipmentMode),
                CustomerName = CleanNullText(doc.CustomerName),
                CustomerAddress = CleanNullText(doc.CustomerAddress),
                LcValue = doc.Lcvalue.HasValue ? doc.Lcvalue.Value.ToString("N2", CultureInfo.InvariantCulture) : string.Empty,
                InvoiceNo = CleanNullText(doc.InvoiceNo),
                MaterialDescription = CleanNullText(doc.MaterialDescription),
                Qty = FmtNum(doc.Quntity1),
                Weight = FmtNum(doc.Quntity2),
                EtaDate = FmtDate(doc.Eta),
                AtaDate = FmtDate(doc.Ata),
                EtbDate = FmtDate(doc.Etb),
                AtbDate = FmtDate(doc.Atb),
                UnStuffingDate = FmtDate(doc.UnStuffingLocationDate),
                DateOfClearance = FmtDate(doc.DateOfClearence),
                JobRemarks = CleanNullText(doc.Remarks),
                OfrNo = ofrNo ?? string.Empty
            };
        }

        public async Task<string> GenerateNextDeliveryPlanIdAsync()
        {
            var existingIds = await _planRepo.All().AsNoTracking()
                .Select(p => p.DeliveryPlanId)
                .ToListAsync();

            int maxNum = 0;
            foreach (var id in existingIds)
            {
                if (!string.IsNullOrWhiteSpace(id) && int.TryParse(id.Trim(), out int num) && num > maxNum)
                {
                    maxNum = num;
                }
            }

            return (maxNum + 1).ToString("D4", CultureInfo.InvariantCulture);
        }

        private async Task<string> GenerateConsoleNumberAsync(DateTime deliveryDate)
        {
            var prefix = deliveryDate.ToString("ddMMyy", CultureInfo.InvariantCulture) + "_";
            var existing = await _planRepo.All().AsNoTracking()
                .Where(p => p.ConsoleNumber != null && p.ConsoleNumber.StartsWith(prefix))
                .Select(p => p.ConsoleNumber)
                .ToListAsync();

            int maxSeq = 0;
            foreach (var cn in existing)
            {
                if (cn != null && cn.Length > prefix.Length &&
                    int.TryParse(cn.Substring(prefix.Length), out int seq) && seq > maxSeq)
                {
                    maxSeq = seq;
                }
            }

            return $"{prefix}{(maxSeq + 1):D4}";
        }

        public async Task<PaginationResponse<DeliveryPlanGridItemVM>> GetDeliveryPlansAsync(PaginationRequest request)
        {
            var query = from p in _planRepo.All().AsNoTracking()
                        join d in _docRepo.All().AsNoTracking()
                            on p.JobNo equals d.JobNo into dd
                        from d in dd.DefaultIfEmpty()
                        select new DeliveryPlanGridItemVM
                        {
                            Tc = p.Tc,
                            DeliveryPlanId = p.DeliveryPlanId ?? "",
                            JobNo = p.JobNo ?? "",
                            ConsoleNumber = !string.IsNullOrEmpty(p.ConsoleNumber)
                                ? p.ConsoleNumber
                                : (d != null ? (d.ConsoleNo ?? "") : ""),
                            DeliveryDateTime = p.DeliveryDateTime,
                            Remarks = p.Remarks ?? ""
                        };

            if (string.IsNullOrWhiteSpace(request.SortColumn))
                request.SortColumn = nameof(DeliveryPlanGridItemVM.Tc);
            if (string.IsNullOrWhiteSpace(request.SortOrder))
                request.SortOrder = "desc";

            var result = await PaginationService<DeliveryPlanGridItemVM>.GetPaginatedData(query, request);
            if (result.Data != null)
            {
                foreach (var item in result.Data)
                {
                    item.ConsoleNumber = CleanNullText(item.ConsoleNumber);
                    item.DeliveryDateTimeText = item.DeliveryDateTime.HasValue
                        ? item.DeliveryDateTime.Value.ToString("dd/MM/yyyy hh:mm:ss tt", CultureInfo.InvariantCulture)
                        : string.Empty;
                }
            }

            return result;
        }

        public async Task<DeliveryPlanSetupVM?> GetByDeliveryPlanIdAsync(string deliveryPlanId)
        {
            if (string.IsNullOrWhiteSpace(deliveryPlanId)) return null;
            var id = deliveryPlanId.Trim();

            var entity = await _planRepo.All().AsNoTracking()
                .FirstOrDefaultAsync(p => p.DeliveryPlanId == id);
            if (entity == null) return null;

            var header = await GetJobHeaderAsync(entity.JobNo);

            return new DeliveryPlanSetupVM
            {
                Tc = entity.Tc,
                DeliveryPlanId = entity.DeliveryPlanId ?? string.Empty,
                JobNo = entity.JobNo ?? string.Empty,
                JobNos = string.IsNullOrWhiteSpace(entity.JobNo) ? new List<string>() : new List<string> { entity.JobNo },
                ConsoleNumber = entity.ConsoleNumber ?? string.Empty,
                DeliveryDateTime = entity.DeliveryDateTime.HasValue
                    ? entity.DeliveryDateTime.Value.ToString("dd/MM/yyyy hh:mm:ss tt", CultureInfo.InvariantCulture)
                    : string.Empty,
                Remarks = entity.Remarks ?? string.Empty,
                CreationDateText = entity.Ldate.HasValue
                    ? entity.Ldate.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
                    : string.Empty,
                LastUpdateDateText = entity.ModifyDate.HasValue
                    ? entity.ModifyDate.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
                    : string.Empty,
                JobHeader = header
            };
        }

        public async Task<(bool Success, string Message, string? DeliveryPlanId)> SaveAsync(DeliveryPlanSetupVM model)
        {
            if (model == null)
                return (false, "Invalid delivery plan data.", null);

            if (string.IsNullOrWhiteSpace(model.DeliveryDateTime))
                return (false, "Delivery Date & Time is required.", null);

            if (!TryParseDateTime(model.DeliveryDateTime, out var parsedDateTime))
                return (false, "Invalid Delivery Date & Time format. Expected dd/MM/yyyy hh:mm:ss tt.", null);

            var remarks = (model.Remarks ?? string.Empty).Trim();
            if (remarks.Length > 100)
                remarks = remarks.Substring(0, 100);

            var now = DateTime.Now;
            var companyCode = !string.IsNullOrWhiteSpace(model.UserCompany) ? model.UserCompany.Trim() : "001";
            var employeeId = !string.IsNullOrWhiteSpace(model.UserInfoEmployeeId) ? model.UserInfoEmployeeId.Trim() : string.Empty;

            // Update existing record
            if (model.Tc > 0 || (!string.IsNullOrWhiteSpace(model.DeliveryPlanId) &&
                await _planRepo.All().AnyAsync(p => p.DeliveryPlanId == model.DeliveryPlanId.Trim())))
            {
                var existing = model.Tc > 0
                    ? await _planRepo.All().FirstOrDefaultAsync(p => p.Tc == model.Tc)
                    : await _planRepo.All().FirstOrDefaultAsync(p => p.DeliveryPlanId == model.DeliveryPlanId.Trim());

                if (existing == null)
                    return (false, "Delivery Plan record not found.", null);

                existing.DeliveryDateTime = parsedDateTime;
                existing.Remarks = remarks;
                existing.ModifyDate = now;
                existing.Luser = model.Luser ?? existing.Luser;
                existing.Lip = model.Lip ?? existing.Lip;
                existing.Lmac = model.Lmac ?? existing.Lmac;

                await _planRepo.UpdateAsync(existing);
                return (true, "Delivery Plan updated successfully.", existing.DeliveryPlanId);
            }

            // Create new record(s) — supports single or multiple jobs
            var jobList = new List<string>();
            if (model.JobNos != null && model.JobNos.Count > 0)
            {
                jobList.AddRange(model.JobNos
                    .Where(j => !string.IsNullOrWhiteSpace(j))
                    .Select(j => j.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase));
            }
            if (jobList.Count == 0 && !string.IsNullOrWhiteSpace(model.JobNo))
            {
                jobList.AddRange(model.JobNo
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Distinct(StringComparer.OrdinalIgnoreCase));
            }

            if (jobList.Count == 0)
                return (false, "Please select at least one Job from the Job Entry List.", null);

            // Prevent duplicates for jobs that already have a delivery plan
            var alreadyPlanned = await _planRepo.All().AsNoTracking()
                .Where(p => jobList.Contains(p.JobNo))
                .Select(p => p.JobNo)
                .ToListAsync();

            var jobsToInsert = jobList
                .Where(j => !alreadyPlanned.Contains(j, StringComparer.OrdinalIgnoreCase))
                .ToList();

            if (jobsToInsert.Count == 0)
                return (false, "Selected Job(s) already exist in Delivery Plan.", null);

            // Resolve OFRNo and ConsoleNo from Sep_Documentation for each job
            var ofrMap = await _ofrRepo.All().AsNoTracking()
                .Where(o => jobsToInsert.Contains(o.JobNo))
                .GroupBy(o => o.JobNo)
                .Select(g => new { JobNo = g.Key, OfrNo = g.OrderByDescending(x => x.Tc).Select(x => x.Ofrno).FirstOrDefault() })
                .ToDictionaryAsync(x => x.JobNo, x => x.OfrNo ?? string.Empty, StringComparer.OrdinalIgnoreCase);

            var docConsoleMap = await _docRepo.All().AsNoTracking()
                .Where(d => jobsToInsert.Contains(d.JobNo))
                .GroupBy(d => d.JobNo)
                .Select(g => new { JobNo = g.Key, ConsoleNo = g.OrderByDescending(x => x.Tc).Select(x => x.ConsoleNo).FirstOrDefault() })
                .ToDictionaryAsync(x => x.JobNo, x => CleanNullText(x.ConsoleNo), StringComparer.OrdinalIgnoreCase);

            var nextIdStr = await GenerateNextDeliveryPlanIdAsync();
            int nextNum = int.TryParse(nextIdStr, out int n) ? n : 1;
            string fallbackConsoleNo = jobsToInsert.Count > 1
                ? await GenerateConsoleNumberAsync(parsedDateTime)
                : CleanNullText(model.ConsoleNumber);

            string? firstCreatedId = null;
            string? usedConsoleNo = null;
            foreach (var job in jobsToInsert)
            {
                var planId = nextNum.ToString("D4", CultureInfo.InvariantCulture);
                firstCreatedId ??= planId;
                nextNum++;

                ofrMap.TryGetValue(job, out var ofrNo);
                docConsoleMap.TryGetValue(job, out var docConsoleNo);
                var resolvedConsoleNo = !string.IsNullOrWhiteSpace(docConsoleNo) ? docConsoleNo : fallbackConsoleNo;
                usedConsoleNo ??= resolvedConsoleNo;

                var entity = new CfDeliveryPlan
                {
                    DeliveryPlanId = planId,
                    DeliveryDateTime = parsedDateTime,
                    Remarks = remarks,
                    JobNo = job,
                    Ofrno = ofrNo ?? string.Empty,
                    ConsoleNumber = resolvedConsoleNo,
                    CompanyCode = companyCode,
                    EmployeeId = employeeId,
                    Luser = model.Luser ?? string.Empty,
                    Ldate = now,
                    Lip = model.Lip ?? string.Empty,
                    Lmac = model.Lmac ?? string.Empty,
                    ModifyDate = null
                };

                await _planRepo.AddAsync(entity);
            }

            var msg = jobsToInsert.Count > 1
                ? $"Delivery Plan saved successfully for {jobsToInsert.Count} jobs (Console No: {usedConsoleNo})."
                : $"Delivery Plan ({firstCreatedId}) saved successfully.";

            return (true, msg, firstCreatedId);
        }

        public async Task<(bool Success, string Message)> DeleteAsync(List<string> deliveryPlanIds, string? deletedBy, string? ip)
        {
            if (deliveryPlanIds == null || deliveryPlanIds.Count == 0)
                return (false, "Please select at least one Delivery Plan to delete.");

            var cleanIds = deliveryPlanIds
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var entities = await _planRepo.All()
                .Where(p => cleanIds.Contains(p.DeliveryPlanId))
                .ToListAsync();

            if (entities.Count == 0)
                return (false, "Selected Delivery Plan record(s) not found.");

            try
            {
                await _deleteHistoryService.LogDeletedRecordsAsync(entities, new DeleteHistoryViewModel
                {
                    tableName = "CF_DeliveryPlan",
                    CompanyCode = entities.FirstOrDefault()?.CompanyCode ?? "001",
                    Luser = deletedBy ?? string.Empty,
                    Lip = ip ?? string.Empty
                });
            }
            catch
            {
                // Don't block deletion if history logging fails
            }

            foreach (var entity in entities)
            {
                await _planRepo.DeleteAsync(entity);
            }

            return (true, $"{entities.Count} Delivery Plan record(s) deleted successfully.");
        }

        public async Task<List<SelectListItem>> GetCustomerDropdownAsync()
        {
            return await _customerRepo.All().AsNoTracking()
                .Where(c => !string.IsNullOrEmpty(c.CustomerId) && !string.IsNullOrEmpty(c.CustomerName))
                .OrderBy(c => c.CustomerName)
                .Select(c => new SelectListItem
                {
                    Value = c.CustomerId,
                    Text = c.CustomerName
                })
                .ToListAsync();
        }

        public async Task<List<SelectListItem>> GetShipmentModeDropdownAsync()
        {
            return await _shipmentModeRepo.All().AsNoTracking()
                .Where(e => !string.IsNullOrEmpty(e.ExpenseTypeId) && !string.IsNullOrEmpty(e.ExpenseType))
                .OrderBy(e => e.ExpenseType)
                .Select(e => new SelectListItem
                {
                    Value = e.ExpenseTypeId,
                    Text = e.ExpenseType
                })
                .ToListAsync();
        }

        private static bool TryParseDateTime(string input, out DateTime result)
        {
            var trimmed = input.Trim();
            if (DateTime.TryParseExact(trimmed, DateTimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out result))
            {
                return true;
            }
            return DateTime.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.None, out result);
        }
    }
}
