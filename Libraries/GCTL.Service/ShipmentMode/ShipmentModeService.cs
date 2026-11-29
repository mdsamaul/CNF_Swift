using GCTL.Core.Data;
using GCTL.Core.DataTables;
using GCTL.Core.ViewModels;
using GCTL.Core.ViewModels.DeleteHistories;
using GCTL.Data.Models;
using GCTL.Service.DeleteHistories;
using GCTL.Service.Pagination;
using Microsoft.EntityFrameworkCore;

namespace GCTL.Service.ShipmentMode
{
    public class ShipmentModeService : AppService<CfDefExpenseType>, IShipmentMode
    {
        private readonly IRepository<CfDefExpenseType> _repository;
        private readonly IRepository<TransportModeType> tMTrepository;
        private readonly IDeleteHistoryService _deleteHistoryService;
        private readonly IRepository<CoreAccessCode> _accessCodeRepository;

        private const string TableName = "CF_Def_ExpenseType";
        private const string ColumnName = "ExpenseTypeID";

        public ShipmentModeService(
            IRepository<CfDefExpenseType> genericRepository,
            IRepository<TransportModeType> tMTrepository,
            IDeleteHistoryService deleteHistoryService,
            IRepository<CoreAccessCode> accessCodeRepository) : base(genericRepository)
        {
            _repository = genericRepository;
            this.tMTrepository = tMTrepository;
            _deleteHistoryService = deleteHistoryService;
            _accessCodeRepository = accessCodeRepository;
        }
        #region DeleteTab
        public async Task<(bool succses, string messege)> DeleteTab(List<string> ids, DeleteHistoryViewModel model)
        {
            if (ids == null || !ids.Any())
                return (false, "No Data found to delete");

            var intIds = ids.Select(s => int.TryParse(s, out int n) ? n : 0).Where(n => n > 0).ToList();

            var entities = await _repository.All()
                .Where(x => ids.Contains(x.ExpenseTypeId) || intIds.Contains(x.Tc))
                .ToListAsync();

            if (!entities.Any())
                return (false, "No Data found to delete");

            var expenseTypeCodes = entities
                .Select(x => x.ExpenseTypeId)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct()
                .ToList();

            var dependencyCheck = await _deleteHistoryService.CheckDependenciesAsync(
                _repository.GetTableName(),
                ColumnName,
                expenseTypeCodes
            );

            if (!dependencyCheck.CanDelete)
                return (false, dependencyCheck.Message);

            await _repository.BeginTransactionAsync();

            try
            {
                _repository.Delete(entities);
                model.tableName = TableName;

                await _deleteHistoryService.LogDeletedRecordsAsync(
                    entities, model
                );

                await _repository.CommitTransactionAsync();
                return (true, "Delete Successfully");
            }
            catch (Exception ex)
            {
                await _repository.RollbackTransactionAsync();
                Console.WriteLine(ex.ToString());
                return (false, "Delete Failed");
            }
        }
        #endregion

        public async Task<bool> BulkDeleteAsync(List<int> ids)
        {
            await _repository.BeginTransactionAsync();

            try
            {
                var entity = await _repository.All().Where(c => ids.Contains(c.Tc)).ToListAsync();

                if (entity == null || !entity.Any())
                {
                    await _repository.RollbackTransactionAsync();
                    return false;
                }

                await _repository.DeleteRangeAsync(entity);

                await _repository.CommitTransactionAsync();

                return true;
            }
            catch (Exception ex)
            {
                await _repository.RollbackTransactionAsync();
                Console.WriteLine($"Bulk delete error: {ex}");
                return (false);
            }
        }

        public async Task<bool> DeleteAsync(int id)
        {
            await _repository.BeginTransactionAsync();

            try
            {
                var entity = await _repository.All().FirstOrDefaultAsync(x => x.Tc == id);

                if (entity == null)
                {
                    await _repository.RollbackTransactionAsync();
                    return false;
                }

                await _repository.DeleteAsync(entity.ExpenseTypeId);

                await _repository.CommitTransactionAsync();

                return true;
            }
            catch (Exception ex)
            {
                await _repository.RollbackTransactionAsync();
                Console.WriteLine($"Bulk delete error: {ex}");
                return (false);
            }
        }

        public async Task<ShipmentModeVM> GetByIdAsync(int id)
        {
            var data = await _repository.All().Where(pt => pt.Tc == id)
                        .Select(pt => new ShipmentModeVM
                        {
                            TC = pt.Tc,
                            ExpenseTypeID = pt.ExpenseTypeId,
                            ExpenseType = pt.ExpenseType ?? "",
                            ShortName = pt.ShortName ?? "",
                            transportModeTypeId = pt.TransportModeTypeId ?? "",
                            Luser = pt.Luser,
                            Lip = pt.Lip,
                            Lmac = pt.Lmac ?? "",
                            Ldate = pt.Ldate,
                            ModifyDate = pt.ModifyDate,
                            ExpenseLedgerCodeNo = pt.ExpenseLedgerCodeNo,
                            RevenueLedgerCodeNo = pt.RevenueLedgerCodeNo,
                            AdvanceLedgerCode = pt.AdvanceLedgerCode
                        }).FirstOrDefaultAsync();
            return data;
        }

        public async Task<string> GetLastUnitAsync()
        {

            var last = await _repository.All()
                        .OrderByDescending(c => c.ExpenseTypeId)
                        .FirstOrDefaultAsync();

            return last?.ExpenseTypeId;
        }

        public async Task<PaginationResponse<ShipmentModeVM>> GetPaginatedAsync(PaginationRequest request)
        {
            var query = from exp in _repository.All().AsNoTracking()
                        join tmt in tMTrepository.All().AsNoTracking()
                            on exp.TransportModeTypeId equals tmt.TransportModeId into tmtGroup
                        from tmt in tmtGroup.DefaultIfEmpty()
                        select new ShipmentModeVM
                        {
                            TC = exp.Tc,
                            ExpenseTypeID = exp.ExpenseTypeId,
                            ExpenseType = exp.ExpenseType ?? "",
                            ShortName = exp.ShortName ?? "",
                            transportModeTypeId = exp.TransportModeTypeId ?? "",
                            transportModeType = tmt != null ? tmt.TransportMode : "",
                            Ldate = exp.Ldate,
                            ModifyDate = exp.ModifyDate
                        };

            if (request.PageSize == -1)
            {
                request.PageSize = await query.CountAsync();
                request.PageNumber = 1;
            }

            if (string.IsNullOrEmpty(request.SortColumn) || request.SortColumn.Equals("default", StringComparison.OrdinalIgnoreCase))
            {
                query = query.OrderByDescending(x => x.ExpenseTypeID);
                request.SortColumn = "";
            }

            return await PaginationService<ShipmentModeVM>.GetPaginatedData(query, request);
        }

        public async Task<bool> IsDuplicateAsync(ShipmentModeVM model)
        {
            if (model == null)
                throw new ArgumentNullException(nameof(model));

            var expenseType = (model.ExpenseType ?? "").Trim().ToLower();
            var transportModeTypeId = (model.transportModeTypeId ?? "").Trim();
            int editTc = model.TC ?? 0;

            // Compare directly in the DB with trimming and case-insensitivity
            return await _repository.All()
                .AnyAsync(pm =>
                    (pm.ExpenseType ?? "").Trim().ToLower() == expenseType
                    && (pm.TransportModeTypeId ?? "").Trim() == transportModeTypeId
                    && pm.Tc != editTc
                );
        }

        public async Task<bool> IsExistAsync(int id)
        {
            return await _repository.All().AnyAsync(x => x.Tc == id);
        }

        public async Task<bool> SaveAsync(ShipmentModeVM model)
        {
            try
            {
                var expenseTypeId = model.ExpenseTypeID;
                if (string.IsNullOrWhiteSpace(expenseTypeId))
                {
                    var lastId = await GetLastUnitAsync();
                    if (!string.IsNullOrEmpty(lastId) && int.TryParse(lastId, out int lastNumericId))
                    {
                        expenseTypeId = (lastNumericId + 1).ToString("D4");
                    }
                    else
                    {
                        expenseTypeId = "0001";
                    }
                }

                var entity = new CfDefExpenseType
                {
                    ExpenseTypeId = expenseTypeId,
                    ExpenseType = model.ExpenseType,
                    ShortName = model.ShortName ?? "",
                    Luser = model.Luser ?? "",
                    Ldate = DateTime.Now,
                    Lip = model.Lip ?? "",
                    Lmac = model.Lmac ?? "",
                    ExpenseLedgerCodeNo = model.ExpenseLedgerCodeNo ?? "",
                    RevenueLedgerCodeNo = model.RevenueLedgerCodeNo ?? "",
                    AdvanceLedgerCode = model.AdvanceLedgerCode ?? "",
                    TransportModeTypeId = model.transportModeTypeId ?? ""
                };

                await _repository.AddAsync(entity);
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Save failed: {ex.Message}");
                return false;
            }
        }

        public async Task<bool> UpdateAsync(ShipmentModeVM model)
        {
            await _repository.BeginTransactionAsync();
            try
            {
                var entity = await _repository.All().FirstOrDefaultAsync(x => x.Tc == model.TC);
                if (entity == null && !string.IsNullOrWhiteSpace(model.ExpenseTypeID))
                {
                    entity = await _repository.All().FirstOrDefaultAsync(x => x.ExpenseTypeId == model.ExpenseTypeID);
                }
                if (entity == null)
                {
                    entity = await _repository.GetByIdAsync(model.ExpenseTypeID);
                }
                if (entity == null)
                {
                    await _repository.RollbackTransactionAsync();
                    return false;
                }

                if (!string.IsNullOrWhiteSpace(model.ExpenseTypeID))
                {
                    entity.ExpenseTypeId = model.ExpenseTypeID;
                }
                entity.ExpenseType = model.ExpenseType;
                entity.ShortName = model.ShortName ?? "";
                entity.TransportModeTypeId = model.transportModeTypeId ?? "";
                entity.Luser = model.Luser ?? "";
                entity.Lip = model.Lip ?? "";
                entity.Lmac = model.Lmac ?? "";
                entity.ModifyDate = DateTime.Now;

                await _repository.UpdateAsync(entity);
                await _repository.CommitTransactionAsync();
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.ToString());
                await _repository.RollbackTransactionAsync();
                return false;
            }
        }

        public async Task<List<ShipmentModeVM>> GetAllAsync()
        {
            var entity = await _repository.All().ToListAsync();

            var result = entity.Select(model => new ShipmentModeVM
            {
                ExpenseTypeID = model.ExpenseTypeId,
                ExpenseType = model.ExpenseType,
                ShortName = model.ShortName,
            }).ToList();

            return result;
        }

        public async Task<List<ShipmentModeVM>> GetAllExpenseTypesAsync()
        {
            var data = await _repository.All()
                .AsNoTracking()
                .OrderBy(x => x.ExpenseTypeId)
                .ToListAsync();

            return data.Select(x => new ShipmentModeVM
            {
                ExpenseTypeID = (x.ExpenseTypeId ?? "").Trim(),
                ExpenseType = (x.ExpenseType ?? "").Trim(),
                ShortName = (x.ShortName ?? "").Trim(),
                transportModeTypeId = (x.TransportModeTypeId ?? "").Trim()
            }).ToList();
        }
        public async Task<List<ShipmentModeVM>> GetShipmentModeDetailsAsync(string transportModeTypeId)
        {
            var data = await _repository.All()
                .Where(pt => pt.TransportModeTypeId == transportModeTypeId)
                .Select(pt => new ShipmentModeVM
                {
                    TC = pt.Tc,
                    ExpenseTypeID = pt.ExpenseTypeId,
                    ExpenseType = pt.ExpenseType ?? "",
                    transportModeType = tMTrepository.All()
                        .Where(t => t.TransportModeId == pt.TransportModeTypeId)
                        .Select(t => t.TransportMode)
                        .FirstOrDefault(),
                    transportModeTypeId = pt.TransportModeTypeId ?? "",
                    ShortName = pt.ShortName ?? "",
                    Ldate = pt.Ldate,
                    ModifyDate = pt.ModifyDate
                })
                .ToListAsync();

            return data;
        }

        #region Permission all type
        public async Task<bool> PagePermissionAsync(string accessCode)
        {
            if (string.IsNullOrWhiteSpace(accessCode)) return false;
            var code = accessCode.Trim();
            return await _accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == code && (x.Title == "Shipment Mode" || x.ControllerName == "ShipmentMode") && x.TitleCheck);
        }

        public async Task<bool> SavePermissionAsync(string accessCode)
        {
            if (string.IsNullOrWhiteSpace(accessCode)) return false;
            var code = accessCode.Trim();
            var tabPermission = await _accessCodeRepository.All()
                .FirstOrDefaultAsync(x => x.AccessCodeId == code && (x.MenuId == "109" || (x.ParentId == "010" && x.Title == "Shipment Mode")));
            if (tabPermission != null)
            {
                return tabPermission.CheckAdd;
            }
            return await _accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == code && (x.Title == "Shipment Mode" || x.ControllerName == "ShipmentMode") && x.CheckAdd);
        }

        public async Task<bool> UpdatePermissionAsync(string accessCode)
        {
            if (string.IsNullOrWhiteSpace(accessCode)) return false;
            var code = accessCode.Trim();
            var tabPermission = await _accessCodeRepository.All()
                .FirstOrDefaultAsync(x => x.AccessCodeId == code && (x.MenuId == "109" || (x.ParentId == "010" && x.Title == "Shipment Mode")));
            if (tabPermission != null)
            {
                return tabPermission.CheckEdit;
            }
            return await _accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == code && (x.Title == "Shipment Mode" || x.ControllerName == "ShipmentMode") && x.CheckEdit);
        }

        public async Task<bool> DeletePermissionAsync(string accessCode)
        {
            if (string.IsNullOrWhiteSpace(accessCode)) return false;
            var code = accessCode.Trim();
            var tabPermission = await _accessCodeRepository.All()
                .FirstOrDefaultAsync(x => x.AccessCodeId == code && (x.MenuId == "109" || (x.ParentId == "010" && x.Title == "Shipment Mode")));
            if (tabPermission != null)
            {
                return tabPermission.CheckDelete;
            }
            return await _accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == code && (x.Title == "Shipment Mode" || x.ControllerName == "ShipmentMode") && x.CheckDelete);
        }

        public async Task<List<string>> GetPermittedTabsAsync(string accessCode)
        {
            if (string.IsNullOrWhiteSpace(accessCode)) return new List<string> { "Shipment Mode", "Shipment Status" };
            var code = accessCode.Trim();
            var tabs = await _accessCodeRepository.All()
                .Where(x => x.AccessCodeId == code && x.ParentId == "010" && x.TitleCheck)
                .Select(x => x.Title)
                .ToListAsync();

            if (!tabs.Any())
            {
                var hasAnyTabRecords = await _accessCodeRepository.All()
                    .AnyAsync(x => x.AccessCodeId == code && x.ParentId == "010");
                if (!hasAnyTabRecords)
                {
                    tabs = new List<string> { "Shipment Mode", "Shipment Status" };
                }
            }
            return tabs;
        }
        #endregion
    }
}
