using GCTL.Core.Data;
using GCTL.Core.DataTables;
using GCTL.Core.ViewModels.ExtraJobMiscellaneous;
using GCTL.Data.Models;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Sep_Documentation = GCTL.Data.Models.SepDocumentation;

namespace GCTL.Service.ExtraJobMiscellaneous
{
    public class ExtraJobMiscellaneousService : IExtraJobMiscellaneousService
    {
        private readonly IRepository<CfExtraJobMiscellaneou> _ejmRepo;
        private readonly IRepository<Sep_Documentation> _docRepo;
        private readonly IRepository<SalesCustomer> _customerRepo;
        private readonly IRepository<CfDefExpenseType> _expenseTypeRepo;
        private readonly IRepository<RmgProdDefUnitType> _unitRepo;
        private readonly IRepository<CoreUserInfo> _userInfoRepo;

        public ExtraJobMiscellaneousService(
            IRepository<CfExtraJobMiscellaneou> ejmRepo,
            IRepository<Sep_Documentation> docRepo,
            IRepository<SalesCustomer> customerRepo,
            IRepository<CfDefExpenseType> expenseTypeRepo,
            IRepository<RmgProdDefUnitType> unitRepo,
            IRepository<CoreUserInfo> userInfoRepo)
        {
            _ejmRepo = ejmRepo;
            _docRepo = docRepo;
            _customerRepo = customerRepo;
            _expenseTypeRepo = expenseTypeRepo;
            _unitRepo = unitRepo;
            _userInfoRepo = userInfoRepo;
        }

        public async Task<string> GetNextEjmidAsync()
        {
            var existingIds = await _ejmRepo.All()
                .AsNoTracking()
                .Select(x => x.Ejmid)
                .ToListAsync();

            long maxId = 0;
            foreach (var id in existingIds)
            {
                if (long.TryParse(id, out var parsed) && parsed > maxId)
                {
                    maxId = parsed;
                }
            }

            return (maxId + 1).ToString("D8");
        }

        public async Task<PaginationResponse<ExtraJobMiscellaneousJobItemVM>> GetJobListAsync(
            PaginationRequest request,
            string customerId = "",
            string expenseTypeId = "")
        {
            var query = from doc in _docRepo.All().AsNoTracking()
                        join cust in _customerRepo.All().AsNoTracking()
                            on doc.CustomerId equals cust.CustomerId into custJoin
                        from cust in custJoin.DefaultIfEmpty()
                        join exp in _expenseTypeRepo.All().AsNoTracking()
                            on doc.ExpenseTypeId equals exp.ExpenseTypeId into expJoin
                        from exp in expJoin.DefaultIfEmpty()
                        join u1 in _unitRepo.All().AsNoTracking()
                            on doc.Unit1 equals u1.UnitTypId into u1Join
                        from u1 in u1Join.DefaultIfEmpty()
                        join u2 in _unitRepo.All().AsNoTracking()
                            on doc.Unit2 equals u2.UnitTypId into u2Join
                        from u2 in u2Join.DefaultIfEmpty()
                        where (string.IsNullOrEmpty(customerId) || doc.CustomerId == customerId)
                           && (string.IsNullOrEmpty(expenseTypeId) || doc.ExpenseTypeId == expenseTypeId)
                        select new
                        {
                            doc.JobNo,
                            doc.Tc,
                            CustomerName = cust != null ? cust.CustomerName : string.Empty,
                            ExpenseType = exp != null ? exp.ExpenseType : string.Empty,
                            doc.Quntity1,
                            Unit1Short = u1 != null ? u1.ShortName : string.Empty,
                            doc.Quntity2,
                            Unit2Short = u2 != null ? u2.ShortName : string.Empty
                        };

            var totalCount = await query.CountAsync();

            if (!string.IsNullOrWhiteSpace(request.SearchTerm))
            {
                var term = request.SearchTerm.Trim().ToLower();
                query = query.Where(x =>
                    (x.JobNo != null && x.JobNo.ToLower().Contains(term)) ||
                    (x.CustomerName != null && x.CustomerName.ToLower().Contains(term)) ||
                    (x.ExpenseType != null && x.ExpenseType.ToLower().Contains(term)));
            }

            var filteredCount = await query.CountAsync();

            var isDesc = string.Equals(request.SortOrder, "desc", StringComparison.OrdinalIgnoreCase);
            query = (request.SortColumn ?? string.Empty).ToLowerInvariant() switch
            {
                "jobno" => isDesc ? query.OrderByDescending(x => x.JobNo) : query.OrderBy(x => x.JobNo),
                "customername" => isDesc ? query.OrderByDescending(x => x.CustomerName) : query.OrderBy(x => x.CustomerName),
                "expensetype" => isDesc ? query.OrderByDescending(x => x.ExpenseType) : query.OrderBy(x => x.ExpenseType),
                _ => query.OrderByDescending(x => x.Tc)
            };

            var pageNumber = request.PageNumber < 1 ? 1 : request.PageNumber;
            var pageSize = request.PageSize < 1 ? 10 : request.PageSize;

            var rows = await query
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            var data = rows.Select(x => new ExtraJobMiscellaneousJobItemVM
            {
                JobNo = x.JobNo ?? string.Empty,
                CustomerName = x.CustomerName,
                ExpenseType = x.ExpenseType,
                Quantity = x.Quntity1.HasValue ? $"{x.Quntity1.Value:0.##} {x.Unit1Short}".Trim() : string.Empty,
                Weight = x.Quntity2.HasValue ? $"{x.Quntity2.Value:0.##} {x.Unit2Short}".Trim() : string.Empty
            }).ToList();

            return new PaginationResponse<ExtraJobMiscellaneousJobItemVM>
            {
                Data = data,
                TotalCount = totalCount,
                FilteredCount = filteredCount
            };
        }

        public async Task<PaginationResponse<ExtraJobMiscellaneousListItemVM>> GetSavedListAsync(
            PaginationRequest request,
            string? employeeId)
        {
            var isRestrictedUser = false;
            if (!string.IsNullOrWhiteSpace(employeeId))
            {
                var userType = await _userInfoRepo.All()
                    .AsNoTracking()
                    .Where(u => u.EmployeeId == employeeId)
                    .Select(u => u.Type)
                    .FirstOrDefaultAsync();

                isRestrictedUser = string.Equals(userType?.Trim(), "User", StringComparison.OrdinalIgnoreCase);
            }

            var query = from ejm in _ejmRepo.All().AsNoTracking()
                        join doc in _docRepo.All().AsNoTracking()
                            on ejm.JobNo equals doc.JobNo into docJoin
                        from doc in docJoin.DefaultIfEmpty()
                        join cust in _customerRepo.All().AsNoTracking()
                            on doc.CustomerId equals cust.CustomerId into custJoin
                        from cust in custJoin.DefaultIfEmpty()
                        join exp in _expenseTypeRepo.All().AsNoTracking()
                            on doc.ExpenseTypeId equals exp.ExpenseTypeId into expJoin
                        from exp in expJoin.DefaultIfEmpty()
                        where !isRestrictedUser || ejm.EmployeeId == employeeId
                        select new
                        {
                            ejm.Tc,
                            ejm.Ejmid,
                            ejm.Ejmdate,
                            ejm.Epzname,
                            ejm.JobNo,
                            ejm.EpzcustomHandaling,
                            ejm.LoadingUnloadingBill,
                            CustomerName = cust != null ? cust.CustomerName : string.Empty,
                            ExpenseType = exp != null ? exp.ExpenseType : string.Empty
                        };

            var totalCount = await query.CountAsync();

            if (!string.IsNullOrWhiteSpace(request.SearchTerm))
            {
                var term = request.SearchTerm.Trim().ToLower();
                query = query.Where(x =>
                    (x.Ejmid != null && x.Ejmid.ToLower().Contains(term)) ||
                    (x.JobNo != null && x.JobNo.ToLower().Contains(term)) ||
                    (x.Epzname != null && x.Epzname.ToLower().Contains(term)) ||
                    (x.CustomerName != null && x.CustomerName.ToLower().Contains(term)) ||
                    (x.ExpenseType != null && x.ExpenseType.ToLower().Contains(term)));
            }

            var filteredCount = await query.CountAsync();

            var isDesc = string.Equals(request.SortOrder, "desc", StringComparison.OrdinalIgnoreCase);
            query = (request.SortColumn ?? string.Empty).ToLowerInvariant() switch
            {
                "ejmid" => isDesc ? query.OrderByDescending(x => x.Ejmid) : query.OrderBy(x => x.Ejmid),
                "ejmdate" => isDesc ? query.OrderByDescending(x => x.Ejmdate) : query.OrderBy(x => x.Ejmdate),
                "epzname" => isDesc ? query.OrderByDescending(x => x.Epzname) : query.OrderBy(x => x.Epzname),
                "jobno" => isDesc ? query.OrderByDescending(x => x.JobNo) : query.OrderBy(x => x.JobNo),
                "epzcustomhandaling" => isDesc ? query.OrderByDescending(x => x.EpzcustomHandaling) : query.OrderBy(x => x.EpzcustomHandaling),
                "customername" => isDesc ? query.OrderByDescending(x => x.CustomerName) : query.OrderBy(x => x.CustomerName),
                "expensetype" => isDesc ? query.OrderByDescending(x => x.ExpenseType) : query.OrderBy(x => x.ExpenseType),
                _ => query.OrderByDescending(x => x.Tc)
            };

            var pageNumber = request.PageNumber < 1 ? 1 : request.PageNumber;
            var pageSize = request.PageSize < 1 ? 10 : request.PageSize;

            var rows = await query
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            var data = rows.Select(x => new ExtraJobMiscellaneousListItemVM
            {
                Tc = x.Tc,
                Ejmid = x.Ejmid,
                Ejmdate = x.Ejmdate,
                EjmdateDisplay = x.Ejmdate?.ToString("dd/MM/yyyy"),
                Epzname = x.Epzname,
                JobNo = x.JobNo,
                EpzcustomHandaling = x.EpzcustomHandaling,
                LoadingUnloadingBill = x.LoadingUnloadingBill,
                CustomerName = x.CustomerName,
                ExpenseType = x.ExpenseType
            }).ToList();

            return new PaginationResponse<ExtraJobMiscellaneousListItemVM>
            {
                Data = data,
                TotalCount = totalCount,
                FilteredCount = filteredCount
            };
        }

        public async Task<ExtraJobMiscellaneousDetailVM?> GetByEjmidAsync(string ejmid)
        {
            if (string.IsNullOrWhiteSpace(ejmid))
                return null;

            var row = await (from ejm in _ejmRepo.All().AsNoTracking()
                             join doc in _docRepo.All().AsNoTracking()
                                 on ejm.JobNo equals doc.JobNo into docJoin
                             from doc in docJoin.DefaultIfEmpty()
                             join cust in _customerRepo.All().AsNoTracking()
                                 on doc.CustomerId equals cust.CustomerId into custJoin
                             from cust in custJoin.DefaultIfEmpty()
                             join exp in _expenseTypeRepo.All().AsNoTracking()
                                 on doc.ExpenseTypeId equals exp.ExpenseTypeId into expJoin
                             from exp in expJoin.DefaultIfEmpty()
                             join u1 in _unitRepo.All().AsNoTracking()
                                 on doc.Unit1 equals u1.UnitTypId into u1Join
                             from u1 in u1Join.DefaultIfEmpty()
                             join u2 in _unitRepo.All().AsNoTracking()
                                 on doc.Unit2 equals u2.UnitTypId into u2Join
                             from u2 in u2Join.DefaultIfEmpty()
                             where ejm.Ejmid == ejmid
                             select new
                             {
                                 ejm.Tc,
                                 ejm.Ejmid,
                                 ejm.Ejmdate,
                                 ejm.JobNo,
                                 CustomerName = cust != null ? cust.CustomerName : string.Empty,
                                 ExpenseType = exp != null ? exp.ExpenseType : string.Empty,
                                 Quntity1 = doc != null ? doc.Quntity1 : null,
                                 Unit1Short = u1 != null ? u1.ShortName : string.Empty,
                                 Quntity2 = doc != null ? doc.Quntity2 : null,
                                 Unit2Short = u2 != null ? u2.ShortName : string.Empty,
                                 ejm.Epzname,
                                 ejm.EpzcustomHandaling,
                                 ejm.LoadingUnloadingBill,
                                 ejm.Ldate,
                                 ejm.ModifyDate
                             }).FirstOrDefaultAsync();

            if (row == null)
                return null;

            return new ExtraJobMiscellaneousDetailVM
            {
                Tc = row.Tc,
                Ejmid = row.Ejmid,
                Ejmdate = row.Ejmdate.HasValue ? row.Ejmdate.Value.ToString("dd/MM/yyyy") : string.Empty,
                JobNo = row.JobNo,
                CustomerName = row.CustomerName,
                ExpenseType = row.ExpenseType,
                Quantity = row.Quntity1.HasValue ? $"{row.Quntity1.Value:0.##} {row.Unit1Short}".Trim() : string.Empty,
                Weight = row.Quntity2.HasValue ? $"{row.Quntity2.Value:0.##} {row.Unit2Short}".Trim() : string.Empty,
                Epzname = row.Epzname,
                EpzcustomHandaling = row.EpzcustomHandaling,
                LoadingUnloadingBill = row.LoadingUnloadingBill,
                LdateDisplay = row.Ldate.HasValue ? row.Ldate.Value.ToString("dd/MM/yyyy") : string.Empty,
                ModifyDateDisplay = row.ModifyDate.HasValue ? row.ModifyDate.Value.ToString("dd/MM/yyyy") : string.Empty
            };
        }

        public async Task<(bool Success, string Message, string? Ejmid)> SaveOrUpdateAsync(ExtraJobMiscellaneousSaveVM model)
        {
            if (model == null)
                return (false, "Invalid request payload.", null);

            DateTime? parsedDate = null;
            if (!string.IsNullOrWhiteSpace(model.Ejmdate))
            {
                if (DateTime.TryParseExact(model.Ejmdate.Trim(), new[] { "dd/MM/yyyy", "yyyy-MM-dd", "dd-MM-yyyy" },
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
                {
                    parsedDate = dt;
                }
                else
                {
                    return (false, "Invalid Date format. Use dd/MM/yyyy.", null);
                }
            }

            var existing = !string.IsNullOrWhiteSpace(model.Ejmid)
                ? await _ejmRepo.All().FirstOrDefaultAsync(x => x.Ejmid == model.Ejmid)
                : null;

            if (existing != null)
            {
                var firstItem = model.Items?.FirstOrDefault();
                var targetJobNo = !string.IsNullOrWhiteSpace(firstItem?.JobNo)
                    ? firstItem.JobNo.Trim()
                    : (!string.IsNullOrWhiteSpace(model.JobNo)
                        ? model.JobNo.Trim()
                        : model.JobNos?.FirstOrDefault()?.Trim());

                if (string.IsNullOrWhiteSpace(targetJobNo))
                    return (false, "Please select a Job No.", existing.Ejmid);

                existing.Ejmdate = parsedDate;
                existing.JobNo = targetJobNo;
                existing.Epzname = model.Epzname?.Trim();
                existing.EpzcustomHandaling = firstItem?.EpzcustomHandaling ?? model.EpzcustomHandaling ?? 0m;
                existing.LoadingUnloadingBill = firstItem?.LoadingUnloadingBill ?? model.LoadingUnloadingBill ?? 0m;
                existing.ModifyDate = DateTime.Now;
                existing.Luser = model.Luser;
                existing.Lip = model.Lip;
                existing.Lmac = model.Lmac;

                await _ejmRepo.UpdateAsync(existing);
                return (true, "Data Updated Successfully.", existing.Ejmid);
            }

            var items = new List<ExtraJobMiscellaneousRowItemVM>();
            if (model.Items != null && model.Items.Count > 0)
            {
                items = model.Items
                    .Where(i => !string.IsNullOrWhiteSpace(i.JobNo))
                    .GroupBy(i => i.JobNo.Trim(), StringComparer.OrdinalIgnoreCase)
                    .Select(g => g.First())
                    .ToList();
            }
            else
            {
                var jobNos = (model.JobNos != null && model.JobNos.Count > 0)
                    ? model.JobNos.Where(j => !string.IsNullOrWhiteSpace(j)).Select(j => j.Trim()).Distinct().ToList()
                    : (!string.IsNullOrWhiteSpace(model.JobNo) ? new List<string> { model.JobNo.Trim() } : new List<string>());

                items = jobNos.Select(j => new ExtraJobMiscellaneousRowItemVM
                {
                    JobNo = j,
                    EpzcustomHandaling = model.EpzcustomHandaling ?? 0m,
                    LoadingUnloadingBill = model.LoadingUnloadingBill ?? 0m
                }).ToList();
            }

            if (items.Count == 0)
                return (false, "Please select at least one Job No from Job Entry Lists.", null);

            var nextIdStr = await GetNextEjmidAsync();
            long nextIdNum = long.TryParse(nextIdStr, out var n) ? n : 1;

            var now = DateTime.Now;
            var companyCode = string.IsNullOrWhiteSpace(model.CompanyCode) ? (model.UserCompany ?? "001") : model.CompanyCode;
            var employeeId = string.IsNullOrWhiteSpace(model.EmployeeId) ? (model.UserInfoEmployeeId ?? string.Empty) : model.EmployeeId;

            var newEntities = new List<CfExtraJobMiscellaneou>();
            foreach (var item in items)
            {
                newEntities.Add(new CfExtraJobMiscellaneou
                {
                    Ejmid = nextIdNum.ToString("D8"),
                    Ejmdate = parsedDate,
                    JobNo = item.JobNo.Trim(),
                    Epzname = model.Epzname?.Trim(),
                    EpzcustomHandaling = item.EpzcustomHandaling ?? 0m,
                    LoadingUnloadingBill = item.LoadingUnloadingBill ?? 0m,
                    Luser = model.Luser,
                    Ldate = now,
                    Lip = model.Lip,
                    Lmac = model.Lmac,
                    CompanyCode = companyCode,
                    EmployeeId = employeeId
                });
                nextIdNum++;
            }

            await _ejmRepo.AddRangeAsync(newEntities);
            return (true, $"{newEntities.Count} record(s) Saved Successfully.", newEntities.First().Ejmid);
        }

        public async Task<(bool Success, string Message)> DeleteBulkAsync(List<string> ejmids)
        {
            if (ejmids == null || ejmids.Count == 0)
                return (false, "No records selected for deletion.");

            var targets = await _ejmRepo.All()
                .Where(x => ejmids.Contains(x.Ejmid))
                .ToListAsync();

            if (targets.Count == 0)
                return (false, "Selected records were not found.");

            await _ejmRepo.DeleteRangeAsync(targets);
            return (true, $"{targets.Count} record(s) Deleted Successfully.");
        }

        public async Task<List<ExtraJobDropdownItemVM>> GetCustomerOptionsAsync()
        {
            return await _customerRepo.All()
                .AsNoTracking()
                .Where(c => !string.IsNullOrEmpty(c.CustomerName))
                .OrderBy(c => c.CustomerName)
                .Select(c => new ExtraJobDropdownItemVM
                {
                    Value = c.CustomerId,
                    Text = c.CustomerName
                })
                .ToListAsync();
        }

        public async Task<List<ExtraJobDropdownItemVM>> GetExpenseTypeOptionsAsync()
        {
            return await _expenseTypeRepo.All()
                .AsNoTracking()
                .Where(e => !string.IsNullOrEmpty(e.ExpenseType))
                .OrderBy(e => e.ExpenseType)
                .Select(e => new ExtraJobDropdownItemVM
                {
                    Value = e.ExpenseTypeId,
                    Text = e.ExpenseType
                })
                .ToListAsync();
        }
    }
}
