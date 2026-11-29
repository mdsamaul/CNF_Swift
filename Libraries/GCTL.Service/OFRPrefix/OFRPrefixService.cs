using GCTL.Core.Data;
using GCTL.Core.ViewModels.Common;
using GCTL.Core.ViewModels.DeleteHistories;
using GCTL.Core.ViewModels.OFRPrefix;
using GCTL.Data.Models;
using GCTL.Service.Common;
using GCTL.Service.DeleteHistories;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GCTL.Service.OFRPrefix
{
    public class OFRPrefixService : AppService<SalesDefOfrprefix>, IOFRPrefixService
    {
        #region Service & Repository
        private readonly IRepository<SalesDefOfrprefix> ofrPrefixRepository;
        private readonly IRepository<CoreAccessCode> accessCodeRepository;
        private readonly ICommonService commonService;
        private readonly IDeleteHistoryService deleteHistoryService;

        string strMaxNO = string.Empty;
        private const string TableName = "Sales_Def_OFRPrefix";
        private const string ColumnName = "PrifixId";

        public OFRPrefixService(
            IRepository<SalesDefOfrprefix> ofrPrefixRepository,
            IRepository<CoreAccessCode> accessCodeRepository,
            ICommonService commonService,
            IDeleteHistoryService deleteHistoryService
        ) : base(ofrPrefixRepository)
        {
            this.ofrPrefixRepository = ofrPrefixRepository;
            this.accessCodeRepository = accessCodeRepository;
            this.commonService = commonService;
            this.deleteHistoryService = deleteHistoryService;
        }

        #endregion

        #region GetAllAsync

        public async Task<List<OFRPrefixSetupViewModel>> GetAllAsync()
        {
            var entity = await ofrPrefixRepository.GetAllAsync();
            return entity.Select(entityVM => new OFRPrefixSetupViewModel
            {
                Tc = entityVM.Tc,
                PrifixId = entityVM.PrifixId,
                PrifixName = entityVM.PrifixName,
                ShortName = entityVM.ShortName,
                Ldate = entityVM.Ldate,
                ModifyDate = entityVM.ModifyDate,
                Luser = entityVM.Luser,
                Lip = entityVM.Lip,
                Lmac = entityVM.Lmac,
            }).ToList();
        }

        #endregion

        #region GetByIdAsync

        public async Task<OFRPrefixSetupViewModel> GetByIdAsync(string code)
        {
            var entity = await ofrPrefixRepository.All().FirstOrDefaultAsync(x => x.PrifixId == code);

            if (entity == null)
                return null;

            return new OFRPrefixSetupViewModel
            {
                Tc = entity.Tc,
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

        public async Task<bool> SaveAsync(OFRPrefixSetupViewModel entityVM)
        {
            try
            {
                commonService.FindMaxNo(ref strMaxNO, ColumnName, TableName, 4);
                await ofrPrefixRepository.BeginTransactionAsync();

                var entity = new SalesDefOfrprefix
                {
                    PrifixId = strMaxNO,
                    PrifixName = entityVM.PrifixName,
                    ShortName = entityVM.ShortName ?? string.Empty,
                    Luser = entityVM.Luser,
                    Lip = entityVM.Lip,
                    Lmac = entityVM.Lmac ?? string.Empty,
                    Ldate = DateTime.Now
                };

                await ofrPrefixRepository.AddAsync(entity);
                await ofrPrefixRepository.CommitTransactionAsync();

                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error saving OFRPrefix: {ex.Message}");
                await ofrPrefixRepository.RollbackTransactionAsync();
                return false;
            }
        }

        #endregion

        #region UpdateAsync

        public async Task<bool> UpdateAsync(OFRPrefixSetupViewModel entityVM)
        {
            await ofrPrefixRepository.BeginTransactionAsync();
            try
            {
                var entity = await ofrPrefixRepository.All().FirstOrDefaultAsync(x => x.PrifixId == entityVM.PrifixId);
                if (entity == null)
                {
                    await ofrPrefixRepository.RollbackTransactionAsync();
                    return false;
                }

                entity.PrifixName = entityVM.PrifixName ?? entity.PrifixName;
                entity.ShortName = entityVM.ShortName ?? entity.ShortName;
                entity.Luser = entityVM.Luser;
                entity.Lip = entityVM.Lip;
                entity.Lmac = entityVM.Lmac;
                entity.ModifyDate = DateTime.Now;

                await ofrPrefixRepository.UpdateAsync(entity);
                await ofrPrefixRepository.CommitTransactionAsync();
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error occurred : {ex.Message}");
                await ofrPrefixRepository.RollbackTransactionAsync();
                return false;
            }
        }

        #endregion

        #region SelectionAsync
        public async Task<IEnumerable<CommonSelectModel>> SelectionOFRPrefixAsync()
        {
            var data = await ofrPrefixRepository.All()
                .Select(x => new CommonSelectModel
                {
                    Code = x.PrifixId,
                    Name = x.PrifixName,
                }).ToListAsync();
            return data;
        }

        #endregion

        #region DeleteTab

        public async Task<(bool succses, string messege)> DeleteTab(List<string> ids, DeleteHistoryViewModel model)
        {
            if (!ids.Any())
                return (false, "No Data found to delete");

            var dependencyCheck = await deleteHistoryService.CheckDependenciesAsync(
                ofrPrefixRepository.GetTableName(),
                ColumnName,
                ids.Cast<string>().ToList()
            );

            if (!dependencyCheck.CanDelete)
                return (false, dependencyCheck.Message);

            await ofrPrefixRepository.BeginTransactionAsync();

            try
            {
                var entity = await ofrPrefixRepository.All().Where(x => ids.Contains(x.PrifixId)).ToListAsync();

                ofrPrefixRepository.Delete(entity);
                model.tableName = TableName;
                await deleteHistoryService.LogDeletedRecordsAsync(
                    entity, model
                );

                await ofrPrefixRepository.CommitTransactionAsync();
                return (true, "Delete Successfully");
            }
            catch (Exception ex)
            {
                await ofrPrefixRepository.RollbackTransactionAsync();
                Console.WriteLine(ex.ToString());
                return (false, "Delete Failed");
            }
        }

        #endregion

        #region Duplicate Check 
        public async Task<bool> IsExistByCodeAsync(string code)
        {
            return await ofrPrefixRepository.All().AnyAsync(x => x.PrifixId == code);
        }

        public async Task<bool> IsExistAsync(string name)
        {
            return await ofrPrefixRepository.All().AnyAsync(x => x.PrifixName == name);
        }

        public async Task<bool> IsExistAsync(string name, string typeCode)
        {
            return await ofrPrefixRepository.All().AnyAsync(x => x.PrifixName == name && x.PrifixId != typeCode);
        }

        #endregion

        #region Permission all type
        public async Task<bool> PagePermissionAsync(string accessCode)
        {
            return await accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && (x.Title == "OFR Prefix" || x.Title == "Vendor Prefix") && x.TitleCheck);
        }

        public async Task<bool> SavePermissionAsync(string accessCode)
        {
            return await accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && (x.Title == "OFR Prefix" || x.Title == "Vendor Prefix") && x.CheckAdd);
        }

        public async Task<bool> UpdatePermissionAsync(string accessCode)
        {
            return await accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && (x.Title == "OFR Prefix" || x.Title == "Vendor Prefix") && x.CheckEdit);
        }

        public async Task<bool> DeletePermissionAsync(string accessCode)
        {
            return await accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && (x.Title == "OFR Prefix" || x.Title == "Vendor Prefix") && x.CheckDelete);
        }
        #endregion
    }
}
