using GCTL.Core.Data;
using GCTL.Core.ViewModels.Common;
using GCTL.Core.ViewModels.DeleteHistories;
using GCTL.Core.ViewModels.ShipmentModel;
using GCTL.Data.Models;
using GCTL.Service.Common;
using GCTL.Service.DeleteHistories;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace GCTL.Service.ShipmentModel
{
    public class ShipmentModelService : AppService<CfShipmentModel>, IShipmentModelService
    {
        #region Service & Repository
        private readonly IRepository<CfShipmentModel> _repository;
        private readonly IRepository<CoreAccessCode> _accessCodeRepository;
        private readonly ICommonService _commonService;
        private readonly IDeleteHistoryService _deleteHistoryService;

        private const string TableName = "CF_ShipmentModel";
        private const string ColumnName = "ShipmentModelId";

        public ShipmentModelService(
            IRepository<CfShipmentModel> repository,
            IRepository<CoreAccessCode> accessCodeRepository,
            ICommonService commonService,
            IDeleteHistoryService deleteHistoryService)
            : base(repository)
        {
            _repository = repository;
            _accessCodeRepository = accessCodeRepository;
            _commonService = commonService;
            _deleteHistoryService = deleteHistoryService;
        }
        #endregion

        #region GetAllAsync
        public async Task<List<ShipmentModelSetupViewModel>> GetAllAsync()
        {
            var entities = await _repository.GetAllAsync();
            return entities.Select(e => new ShipmentModelSetupViewModel
            {
                AutoId = e.AutoId,
                ShipmentModelId = e.ShipmentModelId,
                ShipmentModelName = e.ShipmentModelName,
                CompanyCode = e.CompanyCode,
                EmployeeId = e.EmployeeId,
                Ldate = e.Ldate,
                Luser = e.Luser,
                Lip = e.Lip,
                Lmac = e.Lmac
            }).ToList();
        }
        #endregion

        #region GetByIdAsync
        public async Task<ShipmentModelSetupViewModel?> GetByIdAsync(string code)
        {
            if (string.IsNullOrWhiteSpace(code)) return null;

            var entity = await _repository.All().FirstOrDefaultAsync(x =>
                x.ShipmentModelId == code || (x.ShipmentModelId != null && x.ShipmentModelId.Trim() == code.Trim()));

            if (entity == null) return null;

            return new ShipmentModelSetupViewModel
            {
                AutoId = entity.AutoId,
                Id = entity.AutoId,
                ShipmentModelId = entity.ShipmentModelId,
                ShipmentModelName = entity.ShipmentModelName,
                CompanyCode = entity.CompanyCode,
                EmployeeId = entity.EmployeeId,
                Ldate = entity.Ldate,
                ModifyDate = entity.ModifyDate,
                Luser = entity.Luser,
                Lip = entity.Lip,
                Lmac = entity.Lmac
            };
        }
        #endregion

        #region SaveAsync
        public async Task<bool> SaveAsync(ShipmentModelSetupViewModel entityVM)
        {
            try
            {
                string strMaxNo = string.Empty;
                _commonService.FindMaxNo(ref strMaxNo, ColumnName, TableName, 3);
                await _repository.BeginTransactionAsync();

                var entity = new CfShipmentModel
                {
                    ShipmentModelId = strMaxNo,
                    ShipmentModelName = entityVM.ShipmentModelName?.Trim() ?? string.Empty,
                    CompanyCode = entityVM.CompanyCode ?? entityVM.UserCompany ?? "001",
                    EmployeeId = entityVM.EmployeeId ?? entityVM.UserInfoEmployeeId ?? string.Empty,
                    Luser = entityVM.Luser ?? string.Empty,
                    Lip = entityVM.Lip ?? string.Empty,
                    Lmac = entityVM.Lmac ?? string.Empty,
                    Ldate = DateTime.Now
                };

                await _repository.AddAsync(entity);
                await _repository.CommitTransactionAsync();
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error saving ShipmentModel: {ex.Message}");
                await _repository.RollbackTransactionAsync();
                return false;
            }
        }
        #endregion

        #region UpdateAsync
        public async Task<bool> UpdateAsync(ShipmentModelSetupViewModel entityVM)
        {
            await _repository.BeginTransactionAsync();
            try
            {
                var entity = await _repository.All().FirstOrDefaultAsync(x =>
                    x.ShipmentModelId == entityVM.ShipmentModelId ||
                    (x.ShipmentModelId != null && x.ShipmentModelId.Trim() == (entityVM.ShipmentModelId != null ? entityVM.ShipmentModelId.Trim() : "")));

                if (entity == null)
                {
                    await _repository.RollbackTransactionAsync();
                    return false;
                }

                entity.ShipmentModelName = entityVM.ShipmentModelName?.Trim() ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(entityVM.CompanyCode)) entity.CompanyCode = entityVM.CompanyCode;
                entity.Luser = entityVM.Luser ?? entity.Luser;
                entity.Lip = entityVM.Lip ?? entity.Lip;
                entity.Lmac = entityVM.Lmac ?? entity.Lmac;
                entity.ModifyDate = DateTime.Now;

                await _repository.UpdateAsync(entity);
                await _repository.CommitTransactionAsync();
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error updating ShipmentModel: {ex.Message}");
                await _repository.RollbackTransactionAsync();
                return false;
            }
        }
        #endregion

        #region SelectionShipmentModelAsync
        public async Task<IEnumerable<CommonSelectModel>> SelectionShipmentModelAsync()
        {
            var entities = await _repository.GetAllAsync();
            return entities.Select(e => new CommonSelectModel
            {
                Code = e.ShipmentModelId,
                Name = e.ShipmentModelName
            }).OrderBy(x => x.Name);
        }
        #endregion

        #region DeleteTab
        public async Task<(bool succses, string messege)> DeleteTab(List<string> ids, DeleteHistoryViewModel model)
        {
            if (ids == null || !ids.Any())
                return (false, "No Data found to delete");

            var dependencyCheck = await _deleteHistoryService.CheckDependenciesAsync(
                _repository.GetTableName(),
                ColumnName,
                ids
            );

            if (!dependencyCheck.CanDelete)
                return (false, dependencyCheck.Message);

            await _repository.BeginTransactionAsync();
            try
            {
                var entities = await _repository.All().Where(x => ids.Contains(x.ShipmentModelId)).ToListAsync();
                _repository.Delete(entities);

                model.tableName = TableName;
                await _deleteHistoryService.LogDeletedRecordsAsync(entities, model);

                await _repository.CommitTransactionAsync();
                return (true, "Deleted Successfully");
            }
            catch (Exception ex)
            {
                await _repository.RollbackTransactionAsync();
                Console.WriteLine(ex.ToString());
                return (false, "Delete Failed");
            }
        }
        #endregion

        #region Duplicate Check
        public async Task<bool> IsExistByCodeAsync(string code)
        {
            return await _repository.All().AnyAsync(x => x.ShipmentModelId == code);
        }

        public async Task<bool> IsExistAsync(string name)
        {
            return await _repository.All().AnyAsync(x => x.ShipmentModelName.Trim().ToLower() == name.Trim().ToLower());
        }

        public async Task<bool> IsExistAsync(string name, string code)
        {
            return await _repository.All().AnyAsync(x => x.ShipmentModelName.Trim().ToLower() == name.Trim().ToLower() && x.ShipmentModelId != code);
        }
        #endregion

        #region Permissions
        public async Task<bool> PagePermissionAsync(string accessCode)
        {
            if (string.IsNullOrWhiteSpace(accessCode)) return true;
            return await _accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && (x.Title == "Shipment Model" || x.Title == "Port Type") && x.TitleCheck)
                || !await _accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && x.Title == "Shipment Model");
        }

        public async Task<bool> SavePermissionAsync(string accessCode)
        {
            if (string.IsNullOrWhiteSpace(accessCode)) return true;
            return await _accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && x.Title == "Shipment Model" && x.CheckAdd)
                || !await _accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && x.Title == "Shipment Model");
        }

        public async Task<bool> UpdatePermissionAsync(string accessCode)
        {
            if (string.IsNullOrWhiteSpace(accessCode)) return true;
            return await _accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && x.Title == "Shipment Model" && x.CheckEdit)
                || !await _accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && x.Title == "Shipment Model");
        }

        public async Task<bool> DeletePermissionAsync(string accessCode)
        {
            if (string.IsNullOrWhiteSpace(accessCode)) return true;
            return await _accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && x.Title == "Shipment Model" && x.CheckDelete)
                || !await _accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && x.Title == "Shipment Model");
        }
        #endregion
    }
}
