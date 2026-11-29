using GCTL.Core.Data;
using GCTL.Core.ViewModels.Common;
using GCTL.Core.ViewModels.CustomerPrefix;
using GCTL.Core.ViewModels.DeleteHistories;
using GCTL.Data.Models;
using GCTL.Service.Common;
using GCTL.Service.DeleteHistories;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GCTL.Service.CustomerPrefix
{
    public class CustomerPrefixService : AppService<CfDefCustomerPrefix>, ICustomerPrefixService
    {
        #region Service & Repository
        private readonly IRepository<CfDefCustomerPrefix> customerPrefixRepository;
        private readonly IRepository<CoreAccessCode> accessCodeRepository;
        private readonly ICommonService commonService;
        private readonly IDeleteHistoryService deleteHistoryService;

        string strMaxNO = string.Empty;
        private const string TableName = "CF_Def_CustomerPrefix";
        private const string ColumnName = "CustomerPrifixId";

        public CustomerPrefixService(
            IRepository<CfDefCustomerPrefix> customerPrefixRepository,
            IRepository<CoreAccessCode> accessCodeRepository,
            ICommonService commonService,
            IDeleteHistoryService deleteHistoryService
        ) : base(customerPrefixRepository)
        {
            this.customerPrefixRepository = customerPrefixRepository;
            this.accessCodeRepository = accessCodeRepository;
            this.commonService = commonService;
            this.deleteHistoryService = deleteHistoryService;
        }

        #endregion

        #region GetAllAsync

        public async Task<List<CustomerPrefixSetupViewModel>> GetAllAsync()
        {
            var entity = await customerPrefixRepository.GetAllAsync();
            return entity.Select(entityVM => new CustomerPrefixSetupViewModel
            {
                Tc = entityVM.Tc,
                CustomerPrifixId = entityVM.CustomerPrifixId,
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

        public async Task<CustomerPrefixSetupViewModel> GetByIdAsync(string code)
        {
            var entity = await customerPrefixRepository.All().FirstOrDefaultAsync(x => x.CustomerPrifixId == code);

            if (entity == null)
                return null;

            return new CustomerPrefixSetupViewModel
            {
                Tc = entity.Tc,
                CustomerPrifixId = entity.CustomerPrifixId,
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

        public async Task<bool> SaveAsync(CustomerPrefixSetupViewModel entityVM)
        {
            try
            {
                commonService.FindMaxNo(ref strMaxNO, ColumnName, TableName, 4);
                await customerPrefixRepository.BeginTransactionAsync();

                var entity = new CfDefCustomerPrefix
                {
                    CustomerPrifixId = strMaxNO,
                    PrifixName = entityVM.PrifixName,
                    ShortName = entityVM.ShortName ?? string.Empty,
                    Luser = entityVM.Luser,
                    Lip = entityVM.Lip,
                    Lmac = entityVM.Lmac ?? string.Empty,
                    Ldate = DateTime.Now
                };

                await customerPrefixRepository.AddAsync(entity);
                await customerPrefixRepository.CommitTransactionAsync();

                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error saving CustomerPrefix: {ex.Message}");
                await customerPrefixRepository.RollbackTransactionAsync();
                return false;
            }
        }

        #endregion

        #region UpdateAsync

        public async Task<bool> UpdateAsync(CustomerPrefixSetupViewModel entityVM)
        {
            await customerPrefixRepository.BeginTransactionAsync();
            try
            {
                var entity = await customerPrefixRepository.All().FirstOrDefaultAsync(x => x.CustomerPrifixId == entityVM.CustomerPrifixId);
                if (entity == null)
                {
                    await customerPrefixRepository.RollbackTransactionAsync();
                    return false;
                }

                entity.PrifixName = entityVM.PrifixName ?? entity.PrifixName;
                entity.ShortName = entityVM.ShortName ?? entity.ShortName;
                entity.Luser = entityVM.Luser;
                entity.Lip = entityVM.Lip;
                entity.Lmac = entityVM.Lmac;
                entity.ModifyDate = DateTime.Now;

                await customerPrefixRepository.UpdateAsync(entity);
                await customerPrefixRepository.CommitTransactionAsync();
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error occurred : {ex.Message}");
                await customerPrefixRepository.RollbackTransactionAsync();
                return false;
            }
        }

        #endregion

        #region SelectionAsync
        public async Task<IEnumerable<CommonSelectModel>> SelectionCustomerPrefixAsync()
        {
            var data = await customerPrefixRepository.All()
                .Select(x => new CommonSelectModel
                {
                    Code = x.CustomerPrifixId,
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
                customerPrefixRepository.GetTableName(),
                ColumnName,
                ids.Cast<string>().ToList()
            );

            if (!dependencyCheck.CanDelete)
                return (false, dependencyCheck.Message);

            await customerPrefixRepository.BeginTransactionAsync();

            try
            {
                var entity = await customerPrefixRepository.All().Where(x => ids.Contains(x.CustomerPrifixId)).ToListAsync();

                customerPrefixRepository.Delete(entity);
                model.tableName = TableName;
                await deleteHistoryService.LogDeletedRecordsAsync(
                    entity, model
                );

                await customerPrefixRepository.CommitTransactionAsync();
                return (true, "Delete Successfully");
            }
            catch (Exception ex)
            {
                await customerPrefixRepository.RollbackTransactionAsync();
                Console.WriteLine(ex.ToString());
                return (false, "Delete Failed");
            }
        }

        #endregion

        #region Duplicate Check 
        public async Task<bool> IsExistByCodeAsync(string code)
        {
            return await customerPrefixRepository.All().AnyAsync(x => x.CustomerPrifixId == code);
        }

        public async Task<bool> IsExistAsync(string name)
        {
            return await customerPrefixRepository.All().AnyAsync(x => x.PrifixName == name);
        }

        public async Task<bool> IsExistAsync(string name, string typeCode)
        {
            return await customerPrefixRepository.All().AnyAsync(x => x.PrifixName == name && x.CustomerPrifixId != typeCode);
        }

        #endregion

        #region Permission all type
        public async Task<bool> PagePermissionAsync(string accessCode)
        {
            return await accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && (x.Title == "Customer Prefix" || x.Title == "Vendor Prefix") && x.TitleCheck);
        }

        public async Task<bool> SavePermissionAsync(string accessCode)
        {
            return await accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && (x.Title == "Customer Prefix" || x.Title == "Vendor Prefix") && x.CheckAdd);
        }

        public async Task<bool> UpdatePermissionAsync(string accessCode)
        {
            return await accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && (x.Title == "Customer Prefix" || x.Title == "Vendor Prefix") && x.CheckEdit);
        }

        public async Task<bool> DeletePermissionAsync(string accessCode)
        {
            return await accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && (x.Title == "Customer Prefix" || x.Title == "Vendor Prefix") && x.CheckDelete);
        }
        #endregion
    }
}
