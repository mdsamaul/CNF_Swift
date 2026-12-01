using GCTL.Core.Data;
using GCTL.Core.ViewModels.CfDefShedYard;
using GCTL.Core.ViewModels.Common;
using GCTL.Core.ViewModels.DeleteHistories;
using GCTL.Data.Models;
using GCTL.Service.Common;
using GCTL.Service.DeleteHistories;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace GCTL.Service.CfDefShedYard
{
    public class CfDefShedYardService : AppService<GCTL.Data.Models.CfDefShedYard>, ICfDefShedYardService
    {
        #region Service & Repository
        private readonly IRepository<GCTL.Data.Models.CfDefShedYard> _shedYardRepository;
        private readonly IRepository<CoreAccessCode> _accessCodeRepository;
        private readonly ICommonService _commonService;
        private readonly IDeleteHistoryService _deleteHistoryService;

        private const string TableName = "CF_Def_ShedYard";
        private const string ColumnName = "ShedYardID";

        public CfDefShedYardService(
            IRepository<GCTL.Data.Models.CfDefShedYard> shedYardRepository,
            IRepository<CoreAccessCode> accessCodeRepository,
            ICommonService commonService,
            IDeleteHistoryService deleteHistoryService)
            : base(shedYardRepository)
        {
            _shedYardRepository = shedYardRepository;
            _accessCodeRepository = accessCodeRepository;
            _commonService = commonService;
            _deleteHistoryService = deleteHistoryService;
        }
        #endregion

        #region GetAllAsync
        public async Task<List<CfDefShedYardSetupViewModel>> GetAllAsync()
        {
            var entities = await _shedYardRepository.GetAllAsync();
            return entities.Select(e => new CfDefShedYardSetupViewModel
            {
                AutoId = e.AutoId,
                Id = e.AutoId,
                ShedYardId = e.ShedYardId,
                ShedYardName = e.ShedYardName,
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
        public async Task<CfDefShedYardSetupViewModel?> GetByIdAsync(string code)
        {
            if (string.IsNullOrWhiteSpace(code)) return null;

            var entity = await _shedYardRepository.All().FirstOrDefaultAsync(x =>
                x.ShedYardId == code || (x.ShedYardId != null && x.ShedYardId.Trim() == code.Trim()));

            if (entity == null) return null;

            return new CfDefShedYardSetupViewModel
            {
                AutoId = entity.AutoId,
                Id = entity.AutoId,
                ShedYardId = entity.ShedYardId,
                ShedYardName = entity.ShedYardName,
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
        public async Task<bool> SaveAsync(CfDefShedYardSetupViewModel entityVM)
        {
            try
            {
                string strMaxNo = string.Empty;
                _commonService.FindMaxNo(ref strMaxNo, ColumnName, TableName, 4);
                await _shedYardRepository.BeginTransactionAsync();

                var entity = new GCTL.Data.Models.CfDefShedYard
                {
                    ShedYardId = strMaxNo,
                    ShedYardName = entityVM.ShedYardName?.Trim() ?? string.Empty,
                    ShortName = entityVM.ShortName?.Trim() ?? string.Empty,
                    Luser = entityVM.Luser ?? string.Empty,
                    Lip = entityVM.Lip ?? string.Empty,
                    Lmac = entityVM.Lmac ?? string.Empty,
                    Ldate = DateTime.Now
                };

                await _shedYardRepository.AddAsync(entity);
                await _shedYardRepository.CommitTransactionAsync();
                entityVM.ShedYardId = strMaxNo;
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error saving CfDefShedYard: {ex.Message}");
                await _shedYardRepository.RollbackTransactionAsync();
                return false;
            }
        }
        #endregion

        #region UpdateAsync
        public async Task<bool> UpdateAsync(CfDefShedYardSetupViewModel entityVM)
        {
            await _shedYardRepository.BeginTransactionAsync();
            try
            {
                var entity = await _shedYardRepository.All().FirstOrDefaultAsync(x =>
                    x.ShedYardId == entityVM.ShedYardId ||
                    (x.ShedYardId != null && x.ShedYardId.Trim() == (entityVM.ShedYardId != null ? entityVM.ShedYardId.Trim() : "")));

                if (entity == null)
                {
                    await _shedYardRepository.RollbackTransactionAsync();
                    return false;
                }

                entity.ShedYardName = entityVM.ShedYardName?.Trim() ?? entity.ShedYardName;
                entity.ShortName = entityVM.ShortName?.Trim() ?? string.Empty;
                entity.Luser = entityVM.Luser ?? entity.Luser;
                entity.Lip = entityVM.Lip ?? entity.Lip;
                entity.Lmac = entityVM.Lmac ?? entity.Lmac;
                entity.ModifyDate = DateTime.Now;

                await _shedYardRepository.UpdateAsync(entity);
                await _shedYardRepository.CommitTransactionAsync();
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error updating CfDefShedYard: {ex.Message}");
                await _shedYardRepository.RollbackTransactionAsync();
                return false;
            }
        }
        #endregion

        #region SelectionShedYardAsync
        public async Task<IEnumerable<CommonSelectModel>> SelectionShedYardAsync()
        {
            var entities = await _shedYardRepository.GetAllAsync();
            return entities.Select(e => new CommonSelectModel
            {
                Code = e.ShedYardId,
                Name = e.ShedYardName
            }).OrderBy(x => x.Name);
        }
        #endregion

        #region DeleteTab
        public async Task<(bool succses, string messege)> DeleteTab(List<string> ids, DeleteHistoryViewModel model)
        {
            if (ids == null || !ids.Any())
                return (false, "No Data found to delete");

            var dependencyCheck = await _deleteHistoryService.CheckDependenciesAsync(
                _shedYardRepository.GetTableName(),
                ColumnName,
                ids
            );

            if (!dependencyCheck.CanDelete)
                return (false, dependencyCheck.Message);

            await _shedYardRepository.BeginTransactionAsync();
            try
            {
                var entities = await _shedYardRepository.All().Where(x => ids.Contains(x.ShedYardId)).ToListAsync();
                _shedYardRepository.Delete(entities);

                model.tableName = TableName;
                await _deleteHistoryService.LogDeletedRecordsAsync(entities, model);

                await _shedYardRepository.CommitTransactionAsync();
                return (true, "Deleted Successfully");
            }
            catch (Exception ex)
            {
                await _shedYardRepository.RollbackTransactionAsync();
                Console.WriteLine(ex.ToString());
                return (false, "Delete Failed");
            }
        }
        #endregion

        #region Duplicate Check
        public async Task<bool> IsExistByCodeAsync(string code)
        {
            return await _shedYardRepository.All().AnyAsync(x => x.ShedYardId == code);
        }

        public async Task<bool> IsExistAsync(string name)
        {
            var normalized = (name ?? string.Empty).Trim().ToLower();
            return await _shedYardRepository.All().AnyAsync(x => x.ShedYardName != null && x.ShedYardName.Trim().ToLower() == normalized);
        }

        public async Task<bool> IsExistAsync(string name, string code)
        {
            var normalized = (name ?? string.Empty).Trim().ToLower();
            return await _shedYardRepository.All().AnyAsync(x => x.ShedYardName != null && x.ShedYardName.Trim().ToLower() == normalized && x.ShedYardId != code);
        }
        #endregion

        #region Permissions
        public async Task<bool> PagePermissionAsync(string accessCode)
        {
            if (string.IsNullOrWhiteSpace(accessCode)) return true;
            return await _accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && (x.Title == "Shed/Yard" || x.Title == "Shed Yard" || x.Title == "CfDefShedYard") && x.TitleCheck)
                || !await _accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && (x.Title == "Shed/Yard" || x.Title == "Shed Yard" || x.Title == "CfDefShedYard"));
        }

        public async Task<bool> SavePermissionAsync(string accessCode)
        {
            if (string.IsNullOrWhiteSpace(accessCode)) return true;
            return await _accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && (x.Title == "Shed/Yard" || x.Title == "Shed Yard" || x.Title == "CfDefShedYard") && x.CheckAdd)
                || !await _accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && (x.Title == "Shed/Yard" || x.Title == "Shed Yard" || x.Title == "CfDefShedYard"));
        }

        public async Task<bool> UpdatePermissionAsync(string accessCode)
        {
            if (string.IsNullOrWhiteSpace(accessCode)) return true;
            return await _accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && (x.Title == "Shed/Yard" || x.Title == "Shed Yard" || x.Title == "CfDefShedYard") && x.CheckEdit)
                || !await _accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && (x.Title == "Shed/Yard" || x.Title == "Shed Yard" || x.Title == "CfDefShedYard"));
        }

        public async Task<bool> DeletePermissionAsync(string accessCode)
        {
            if (string.IsNullOrWhiteSpace(accessCode)) return true;
            return await _accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && (x.Title == "Shed/Yard" || x.Title == "Shed Yard" || x.Title == "CfDefShedYard") && x.CheckDelete)
                || !await _accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && (x.Title == "Shed/Yard" || x.Title == "Shed Yard" || x.Title == "CfDefShedYard"));
        }
        #endregion
    }
}
