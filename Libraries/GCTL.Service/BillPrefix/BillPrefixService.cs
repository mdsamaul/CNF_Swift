using GCTL.Core.Data;
using GCTL.Core.ViewModels.Common;
using GCTL.Core.ViewModels.DeleteHistories;
using GCTL.Core.ViewModels.BillPrefix;
using GCTL.Data.Models;
using GCTL.Service.Common;
using GCTL.Service.DeleteHistories;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace GCTL.Service.BillPrefix
{
    public class BillPrefixService : AppService<GCTL.Data.Models.BillPrefix>, IBillPrefixService
    {
        #region Service & Repository
        private readonly IRepository<GCTL.Data.Models.BillPrefix> _billPrefixRepository;
        private readonly IRepository<CoreAccessCode> _accessCodeRepository;
        private readonly ICommonService _commonService;
        private readonly IDeleteHistoryService _deleteHistoryService;

        private const string TableName = "BillPrefix";
        private const string ColumnName = "PrifixId";

        public BillPrefixService(
            IRepository<GCTL.Data.Models.BillPrefix> billPrefixRepository,
            IRepository<CoreAccessCode> accessCodeRepository,
            ICommonService commonService,
            IDeleteHistoryService deleteHistoryService)
            : base(billPrefixRepository)
        {
            _billPrefixRepository = billPrefixRepository;
            _accessCodeRepository = accessCodeRepository;
            _commonService = commonService;
            _deleteHistoryService = deleteHistoryService;
        }
        #endregion

        #region GetAllAsync
        public async Task<List<BillPrefixSetupViewModel>> GetAllAsync()
        {
            var entities = await _billPrefixRepository.GetAllAsync();
            return entities.Select(e => new BillPrefixSetupViewModel
            {
                Tc = e.Tc,
                Id = e.Tc,
                PrifixId = e.PrifixId,
                PrifixName = e.PrifixName,
                ShortName = e.ShortName,
                Ldate = e.Ldate,
                ModifyDate = e.ModifyDate,
                Luser = e.Luser,
                Lip = e.Lip,
                Lmac = e.Lmac
            }).ToList();
        }
        #endregion

        #region GetByIdAsync
        public async Task<BillPrefixSetupViewModel?> GetByIdAsync(string code)
        {
            if (string.IsNullOrWhiteSpace(code)) return null;

            var entity = await _billPrefixRepository.All().FirstOrDefaultAsync(x =>
                x.PrifixId == code || (x.PrifixId != null && x.PrifixId.Trim() == code.Trim()));

            if (entity == null) return null;

            return new BillPrefixSetupViewModel
            {
                Tc = entity.Tc,
                Id = entity.Tc,
                PrifixId = entity.PrifixId,
                PrifixName = entity.PrifixName,
                ShortName = entity.ShortName,
                Ldate = entity.Ldate,
                ModifyDate = entity.ModifyDate,
                Luser = entity.Luser,
                Lip = entity.Lip,
                Lmac = entity.Lmac
            };
        }
        #endregion

        #region SaveAsync
        public async Task<bool> SaveAsync(BillPrefixSetupViewModel entityVM)
        {
            try
            {
                string strMaxNo = string.Empty;
                _commonService.FindMaxNo(ref strMaxNo, ColumnName, TableName, 4);
                await _billPrefixRepository.BeginTransactionAsync();

                var entity = new GCTL.Data.Models.BillPrefix
                {
                    PrifixId = strMaxNo,
                    PrifixName = entityVM.PrifixName?.Trim() ?? string.Empty,
                    ShortName = entityVM.ShortName ?? string.Empty,
                    Luser = entityVM.Luser ?? string.Empty,
                    Lip = entityVM.Lip ?? string.Empty,
                    Lmac = entityVM.Lmac ?? string.Empty,
                    Ldate = DateTime.Now
                };

                await _billPrefixRepository.AddAsync(entity);
                await _billPrefixRepository.CommitTransactionAsync();
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error saving BillPrefix: {ex.Message}");
                await _billPrefixRepository.RollbackTransactionAsync();
                return false;
            }
        }
        #endregion

        #region UpdateAsync
        public async Task<bool> UpdateAsync(BillPrefixSetupViewModel entityVM)
        {
            await _billPrefixRepository.BeginTransactionAsync();
            try
            {
                var entity = await _billPrefixRepository.All().FirstOrDefaultAsync(x =>
                    x.PrifixId == entityVM.PrifixId ||
                    (x.PrifixId != null && x.PrifixId.Trim() == (entityVM.PrifixId != null ? entityVM.PrifixId.Trim() : "")));

                if (entity == null)
                {
                    await _billPrefixRepository.RollbackTransactionAsync();
                    return false;
                }

                entity.PrifixName = entityVM.PrifixName?.Trim() ?? entity.PrifixName;
                entity.ShortName = entityVM.ShortName ?? entity.ShortName;
                entity.Luser = entityVM.Luser ?? entity.Luser;
                entity.Lip = entityVM.Lip ?? entity.Lip;
                entity.Lmac = entityVM.Lmac ?? entity.Lmac;
                entity.ModifyDate = DateTime.Now;

                await _billPrefixRepository.UpdateAsync(entity);
                await _billPrefixRepository.CommitTransactionAsync();
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error updating BillPrefix: {ex.Message}");
                await _billPrefixRepository.RollbackTransactionAsync();
                return false;
            }
        }
        #endregion

        #region SelectionBillPrefixAsync
        public async Task<IEnumerable<CommonSelectModel>> SelectionBillPrefixAsync()
        {
            var entities = await _billPrefixRepository.GetAllAsync();
            return entities.Select(e => new CommonSelectModel
            {
                Code = e.PrifixId,
                Name = e.PrifixName
            }).OrderBy(x => x.Name);
        }
        #endregion

        #region DeleteTab
        public async Task<(bool succses, string messege)> DeleteTab(List<string> ids, DeleteHistoryViewModel model)
        {
            if (ids == null || !ids.Any())
                return (false, "No Data found to delete");

            var dependencyCheck = await _deleteHistoryService.CheckDependenciesAsync(
                _billPrefixRepository.GetTableName(),
                ColumnName,
                ids
            );

            if (!dependencyCheck.CanDelete)
                return (false, dependencyCheck.Message);

            await _billPrefixRepository.BeginTransactionAsync();
            try
            {
                var entities = await _billPrefixRepository.All().Where(x => ids.Contains(x.PrifixId)).ToListAsync();
                _billPrefixRepository.Delete(entities);

                model.tableName = TableName;
                await _deleteHistoryService.LogDeletedRecordsAsync(entities, model);

                await _billPrefixRepository.CommitTransactionAsync();
                return (true, "Deleted Successfully");
            }
            catch (Exception ex)
            {
                await _billPrefixRepository.RollbackTransactionAsync();
                Console.WriteLine(ex.ToString());
                return (false, "Delete Failed");
            }
        }
        #endregion

        #region Duplicate Check
        public async Task<bool> IsExistByCodeAsync(string code)
        {
            return await _billPrefixRepository.All().AnyAsync(x => x.PrifixId == code);
        }

        public async Task<bool> IsExistAsync(string name)
        {
            return await _billPrefixRepository.All().AnyAsync(x => x.PrifixName.Trim().ToLower() == name.Trim().ToLower());
        }

        public async Task<bool> IsExistAsync(string name, string code)
        {
            return await _billPrefixRepository.All().AnyAsync(x => x.PrifixName.Trim().ToLower() == name.Trim().ToLower() && x.PrifixId != code);
        }
        #endregion

        #region Permissions
        public async Task<bool> PagePermissionAsync(string accessCode)
        {
            if (string.IsNullOrWhiteSpace(accessCode)) return true;
            return await _accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && (x.Title == "Bill Prefix" || x.Title == "Job No. Prefix") && x.TitleCheck)
                || !await _accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && x.Title == "Bill Prefix");
        }

        public async Task<bool> SavePermissionAsync(string accessCode)
        {
            if (string.IsNullOrWhiteSpace(accessCode)) return true;
            return await _accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && x.Title == "Bill Prefix" && x.CheckAdd)
                || !await _accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && x.Title == "Bill Prefix");
        }

        public async Task<bool> UpdatePermissionAsync(string accessCode)
        {
            if (string.IsNullOrWhiteSpace(accessCode)) return true;
            return await _accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && x.Title == "Bill Prefix" && x.CheckEdit)
                || !await _accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && x.Title == "Bill Prefix");
        }

        public async Task<bool> DeletePermissionAsync(string accessCode)
        {
            if (string.IsNullOrWhiteSpace(accessCode)) return true;
            return await _accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && x.Title == "Bill Prefix" && x.CheckDelete)
                || !await _accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && x.Title == "Bill Prefix");
        }
        #endregion
    }
}
