using GCTL.Core.Data;
using GCTL.Core.ViewModels.Common;
using GCTL.Core.ViewModels.CustomerHandlingCharge;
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

namespace GCTL.Service.CustomerHandlingCharge
{
    public class CustomerHandlingChargeService : AppService<CustomerHandilingCharge>, ICustomerHandlingChargeService
    {
        #region Service & Repository
        private readonly IRepository<CustomerHandilingCharge> chcRepository;
        private readonly IRepository<CoreAccessCode> accessCodeRepository;
        private readonly ICommonService commonService;
        private readonly IDeleteHistoryService deleteHistoryService;

        string strMaxNO = string.Empty;
        private const string TableName = "CustomerHandilingCharge";
        private const string ColumnName = "CHCID";

        public CustomerHandlingChargeService(
            IRepository<CustomerHandilingCharge> chcRepository,
            IRepository<CoreAccessCode> accessCodeRepository,
            ICommonService commonService,
            IDeleteHistoryService deleteHistoryService
        ) : base(chcRepository)
        {
            this.chcRepository = chcRepository;
            this.accessCodeRepository = accessCodeRepository;
            this.commonService = commonService;
            this.deleteHistoryService = deleteHistoryService;
        }

        #endregion

        #region GetAllAsync

        public async Task<List<CustomerHandlingChargeViewModel>> GetAllAsync()
        {
            var list = await chcRepository.All().AsNoTracking().ToListAsync();

            return list.OrderByDescending(x => int.TryParse(x.SerialNo, out var s) ? s : 0)
                .Select(x => new CustomerHandlingChargeViewModel
                {
                    Tc = x.Tc,
                    Chcid = x.Chcid,
                    Chchead = x.Chchead,
                    ChcheadDescription = x.ChcheadDescription,
                    ShortName = x.ShortName,
                    SerialNo = x.SerialNo,
                    IsReceiptable = (x.IsReceiptable == "Y" || x.IsReceiptable == "True" || x.IsReceiptable == "1") ? "Y" : "N",
                    IsReceiptableExpense = (x.IsReceiptable == "Y" || x.IsReceiptable == "True" || x.IsReceiptable == "1"),
                    IsActive = true,
                    ExpenseTypeId = x.ExpenseTypeId,
                    Ldate = x.Ldate,
                    ModifyDate = x.ModifyDate,
                    Luser = x.Luser,
                    Lip = x.Lip,
                    Lmac = x.Lmac,
                    CompanyCode = x.CompanyCode,
                    EmployeeId = x.EmployeeId
                }).ToList();
        }

        #endregion

        #region GetByIdAsync

        public async Task<CustomerHandlingChargeViewModel> GetByIdAsync(string id)
        {
            var entity = await chcRepository.All().FirstOrDefaultAsync(x => x.Chcid == id);

            if (entity == null)
                return null;

            return new CustomerHandlingChargeViewModel
            {
                Tc = entity.Tc,
                Chcid = entity.Chcid,
                Chchead = entity.Chchead,
                ChcheadDescription = entity.ChcheadDescription,
                ShortName = entity.ShortName,
                SerialNo = entity.SerialNo,
                IsReceiptable = entity.IsReceiptable,
                IsReceiptableExpense = (entity.IsReceiptable == "Y" || entity.IsReceiptable == "True" || entity.IsReceiptable == "1"),
                IsActive = true,
                ExpenseTypeId = entity.ExpenseTypeId,
                Ldate = entity.Ldate,
                ModifyDate = entity.ModifyDate,
                Luser = entity.Luser,
                Lip = entity.Lip,
                Lmac = entity.Lmac,
                CompanyCode = entity.CompanyCode,
                EmployeeId = entity.EmployeeId
            };
        }

        #endregion

        #region GetNextSerialNoAsync

        public async Task<int> GetNextSerialNoAsync()
        {
            var serials = await chcRepository.All().AsNoTracking()
                .Select(x => x.SerialNo)
                .ToListAsync();

            var max = serials
                .Select(s => int.TryParse(s, out var n) ? n : 0)
                .DefaultIfEmpty(0)
                .Max();

            return max + 1;
        }

        #endregion

        #region SaveAsync

        public async Task<bool> SaveAsync(CustomerHandlingChargeViewModel entityVM)
        {
            try
            {
                commonService.FindMaxNo(ref strMaxNO, ColumnName, TableName, 5);
                await chcRepository.BeginTransactionAsync();

                var entity = new CustomerHandilingCharge
                {
                    Chcid = strMaxNO,
                    Chchead = entityVM.Chchead,
                    ChcheadDescription = entityVM.ChcheadDescription ?? string.Empty,
                    ShortName = entityVM.ShortName ?? string.Empty,
                    SerialNo = entityVM.SerialNo ?? (await GetNextSerialNoAsync()).ToString(),
                    IsReceiptable = entityVM.IsReceiptableExpense ? "Y" : "N",
                    ExpenseTypeId = entityVM.ExpenseTypeId ?? string.Empty,
                    Luser = entityVM.Luser,
                    Lip = entityVM.Lip,
                    Lmac = entityVM.Lmac ?? string.Empty,
                    Ldate = DateTime.Now,
                    CompanyCode = entityVM.CompanyCode ?? "001",
                    EmployeeId = entityVM.EmployeeId ?? "Admin"
                };

                await chcRepository.AddAsync(entity);
                await chcRepository.CommitTransactionAsync();

                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error saving CustomerHandilingCharge: {ex.Message}");
                await chcRepository.RollbackTransactionAsync();
                return false;
            }
        }

        #endregion

        #region UpdateAsync

        public async Task<bool> UpdateAsync(CustomerHandlingChargeViewModel entityVM)
        {
            await chcRepository.BeginTransactionAsync();
            try
            {
                var entity = await chcRepository.All().FirstOrDefaultAsync(x => x.Chcid == entityVM.Chcid);
                if (entity == null)
                {
                    await chcRepository.RollbackTransactionAsync();
                    return false;
                }

                entity.Chchead = entityVM.Chchead ?? entity.Chchead;
                entity.ChcheadDescription = entityVM.ChcheadDescription ?? entity.ChcheadDescription;
                entity.ShortName = entityVM.ShortName ?? entity.ShortName;
                entity.SerialNo = entityVM.SerialNo ?? entity.SerialNo;
                entity.IsReceiptable = entityVM.IsReceiptableExpense ? "Y" : "N";
                entity.Luser = entityVM.Luser;
                entity.Lip = entityVM.Lip;
                entity.Lmac = entityVM.Lmac;
                entity.ModifyDate = DateTime.Now;

                await chcRepository.UpdateAsync(entity);
                await chcRepository.CommitTransactionAsync();
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error occurred : {ex.Message}");
                await chcRepository.RollbackTransactionAsync();
                return false;
            }
        }

        #endregion

        #region DeleteTab

        public async Task<(bool succses, string messege)> DeleteTab(List<string> ids, DeleteHistoryViewModel model)
        {
            if (!ids.Any())
                return (false, "No Data found to delete");

            await chcRepository.BeginTransactionAsync();

            try
            {
                var entity = await chcRepository.All().Where(x => ids.Contains(x.Chcid)).ToListAsync();

                chcRepository.Delete(entity);
                model.tableName = TableName;
                await deleteHistoryService.LogDeletedRecordsAsync(
                    entity, model
                );

                await chcRepository.CommitTransactionAsync();
                return (true, "Delete Successfully");
            }
            catch (Exception ex)
            {
                await chcRepository.RollbackTransactionAsync();
                Console.WriteLine(ex.ToString());
                return (false, "Delete Failed");
            }
        }

        #endregion

        #region Duplicate Check 
        public async Task<bool> IsExistAsync(string headName, string currentChcid)
        {
            if (string.IsNullOrEmpty(currentChcid))
            {
                return await chcRepository.All().AnyAsync(x => x.Chchead == headName);
            }
            else
            {
                return await chcRepository.All().AnyAsync(x => x.Chchead == headName && x.Chcid != currentChcid);
            }
        }

        #endregion

        #region Permission
        public async Task<bool> PagePermissionAsync(string accessCode)
        {
            return await accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && (x.Title == "Customer Handiling Charge Head" || x.Title == "Customer Handling Charge" || x.Title == "Vendor Prefix") && x.TitleCheck);
        }

        public async Task<bool> SavePermissionAsync(string accessCode)
        {
            return await accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && (x.Title == "Customer Handiling Charge Head" || x.Title == "Customer Handling Charge" || x.Title == "Vendor Prefix") && x.CheckAdd);
        }

        public async Task<bool> UpdatePermissionAsync(string accessCode)
        {
            return await accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && (x.Title == "Customer Handiling Charge Head" || x.Title == "Customer Handling Charge" || x.Title == "Vendor Prefix") && x.CheckEdit);
        }

        public async Task<bool> DeletePermissionAsync(string accessCode)
        {
            return await accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && (x.Title == "Customer Handiling Charge Head" || x.Title == "Customer Handling Charge" || x.Title == "Vendor Prefix") && x.CheckDelete);
        }
        #endregion
    }
}
