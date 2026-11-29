using GCTL.Core.Data;
using GCTL.Core.ViewModels.Common;
using GCTL.Core.ViewModels.DeleteHistories;
using GCTL.Core.ViewModels.TransportServiceLedgerSetup;
using GCTL.Data.Models;
using GCTL.Service.Common;
using GCTL.Service.DeleteHistories;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GCTL.Service.TransportServiceLedgerSetup
{
    public class TransportServiceLedgerSetupService : AppService<CfTransportServiceLedgerSetup>, ITransportServiceLedgerSetupService
    {
        #region Service & Repository
        private readonly IRepository<CfTransportServiceLedgerSetup> tslsRepository;
        private readonly IRepository<CfDefExpenseType> expenseTypeRepository;
        private readonly IRepository<CoreAccessCode> accessCodeRepository;
        private readonly ICommonService commonService;
        private readonly IDeleteHistoryService deleteHistoryService;

        string strMaxNO = string.Empty;
        private const string TableName = "CF_TransportServiceLedgerSetup";
        private const string ColumnName = "TSLSID";

        public TransportServiceLedgerSetupService(
            IRepository<CfTransportServiceLedgerSetup> tslsRepository,
            IRepository<CfDefExpenseType> expenseTypeRepository,
            IRepository<CoreAccessCode> accessCodeRepository,
            ICommonService commonService,
            IDeleteHistoryService deleteHistoryService
        ) : base(tslsRepository)
        {
            this.tslsRepository = tslsRepository;
            this.expenseTypeRepository = expenseTypeRepository;
            this.accessCodeRepository = accessCodeRepository;
            this.commonService = commonService;
            this.deleteHistoryService = deleteHistoryService;
        }

        #endregion

        #region GetAllAsync

        public async Task<List<TransportServiceLedgerSetupViewModel>> GetAllAsync()
        {
            var expenseTypes = await expenseTypeRepository.All().AsNoTracking().ToListAsync();
            var dict = expenseTypes.ToDictionary(x => x.ExpenseTypeId, x => x.ExpenseType);

            var list = await tslsRepository.All().AsNoTracking().OrderByDescending(x => x.AutoId).ToListAsync();

            return list.Select(x => new TransportServiceLedgerSetupViewModel
            {
                AutoId = x.AutoId,
                Tslsid = x.Tslsid,
                ExpenseTypeIdCnf = x.ExpenseTypeIdCnf,
                ServiceTypeCnfName = (!string.IsNullOrEmpty(x.ExpenseTypeIdCnf) && dict.ContainsKey(x.ExpenseTypeIdCnf)) ? dict[x.ExpenseTypeIdCnf] : x.ExpenseTypeIdCnf,
                ExpenseTypeIdTransport = x.ExpenseTypeIdTransport,
                ServiceTypeTransportName = (!string.IsNullOrEmpty(x.ExpenseTypeIdTransport) && dict.ContainsKey(x.ExpenseTypeIdTransport)) ? dict[x.ExpenseTypeIdTransport] : x.ExpenseTypeIdTransport,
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

        public async Task<TransportServiceLedgerSetupViewModel> GetByIdAsync(string id)
        {
            var entity = await tslsRepository.All().FirstOrDefaultAsync(x => x.Tslsid == id);

            if (entity == null)
                return null;

            return new TransportServiceLedgerSetupViewModel
            {
                AutoId = entity.AutoId,
                Tslsid = entity.Tslsid,
                ExpenseTypeIdCnf = entity.ExpenseTypeIdCnf,
                ExpenseTypeIdTransport = entity.ExpenseTypeIdTransport,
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

        #region SaveAsync

        public async Task<bool> SaveAsync(TransportServiceLedgerSetupViewModel entityVM)
        {
            try
            {
                commonService.FindMaxNo(ref strMaxNO, ColumnName, TableName, 4);
                await tslsRepository.BeginTransactionAsync();

                var entity = new CfTransportServiceLedgerSetup
                {
                    Tslsid = strMaxNO,
                    ExpenseTypeIdCnf = entityVM.ExpenseTypeIdCnf,
                    ExpenseTypeIdTransport = entityVM.ExpenseTypeIdTransport,
                    Luser = entityVM.Luser,
                    Lip = entityVM.Lip,
                    Lmac = entityVM.Lmac ?? string.Empty,
                    Ldate = DateTime.Now,
                    CompanyCode = entityVM.CompanyCode ?? "001",
                    EmployeeId = entityVM.EmployeeId ?? "Admin"
                };

                await tslsRepository.AddAsync(entity);
                await tslsRepository.CommitTransactionAsync();

                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error saving TransportServiceLedgerSetup: {ex.Message}");
                await tslsRepository.RollbackTransactionAsync();
                return false;
            }
        }

        #endregion

        #region UpdateAsync

        public async Task<bool> UpdateAsync(TransportServiceLedgerSetupViewModel entityVM)
        {
            await tslsRepository.BeginTransactionAsync();
            try
            {
                var entity = await tslsRepository.All().FirstOrDefaultAsync(x => x.Tslsid == entityVM.Tslsid);
                if (entity == null)
                {
                    await tslsRepository.RollbackTransactionAsync();
                    return false;
                }

                entity.ExpenseTypeIdCnf = entityVM.ExpenseTypeIdCnf ?? entity.ExpenseTypeIdCnf;
                entity.ExpenseTypeIdTransport = entityVM.ExpenseTypeIdTransport ?? entity.ExpenseTypeIdTransport;
                entity.Luser = entityVM.Luser;
                entity.Lip = entityVM.Lip;
                entity.Lmac = entityVM.Lmac;
                entity.ModifyDate = DateTime.Now;

                await tslsRepository.UpdateAsync(entity);
                await tslsRepository.CommitTransactionAsync();
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error occurred : {ex.Message}");
                await tslsRepository.RollbackTransactionAsync();
                return false;
            }
        }

        #endregion

        #region Selection Dropdown
        public async Task<IEnumerable<CommonSelectModel>> SelectServiceTypesAsync()
        {
            var data = await expenseTypeRepository.All().AsNoTracking()
                .Where(x => !string.IsNullOrEmpty(x.ExpenseTypeId))
                .OrderBy(x => x.ExpenseType)
                .Select(x => new CommonSelectModel
                {
                    Code = x.ExpenseTypeId,
                    Name = x.ExpenseType
                }).ToListAsync();
            return data;
        }

        #endregion

        #region DeleteTab

        public async Task<(bool succses, string messege)> DeleteTab(List<string> ids, DeleteHistoryViewModel model)
        {
            if (!ids.Any())
                return (false, "No Data found to delete");

            await tslsRepository.BeginTransactionAsync();

            try
            {
                var entity = await tslsRepository.All().Where(x => ids.Contains(x.Tslsid)).ToListAsync();

                tslsRepository.Delete(entity);
                model.tableName = TableName;
                await deleteHistoryService.LogDeletedRecordsAsync(
                    entity, model
                );

                await tslsRepository.CommitTransactionAsync();
                return (true, "Delete Successfully");
            }
            catch (Exception ex)
            {
                await tslsRepository.RollbackTransactionAsync();
                Console.WriteLine(ex.ToString());
                return (false, "Delete Failed");
            }
        }

        #endregion

        #region Duplicate Check 
        public async Task<bool> IsExistAsync(string cnfId, string transportId, string currentTslsid)
        {
            if (string.IsNullOrEmpty(currentTslsid))
            {
                return await tslsRepository.All().AnyAsync(x => x.ExpenseTypeIdCnf == cnfId && x.ExpenseTypeIdTransport == transportId);
            }
            else
            {
                return await tslsRepository.All().AnyAsync(x => x.ExpenseTypeIdCnf == cnfId && x.ExpenseTypeIdTransport == transportId && x.Tslsid != currentTslsid);
            }
        }

        #endregion

        #region Permission
        public async Task<bool> PagePermissionAsync(string accessCode)
        {
            return await accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && (x.Title == "Transport Service Ledger Setup" || x.Title == "Shipment Mode Ledger Setup" || x.Title == "Vendor Prefix") && x.TitleCheck);
        }

        public async Task<bool> SavePermissionAsync(string accessCode)
        {
            return await accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && (x.Title == "Transport Service Ledger Setup" || x.Title == "Shipment Mode Ledger Setup" || x.Title == "Vendor Prefix") && x.CheckAdd);
        }

        public async Task<bool> UpdatePermissionAsync(string accessCode)
        {
            return await accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && (x.Title == "Transport Service Ledger Setup" || x.Title == "Shipment Mode Ledger Setup" || x.Title == "Vendor Prefix") && x.CheckEdit);
        }

        public async Task<bool> DeletePermissionAsync(string accessCode)
        {
            return await accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && (x.Title == "Transport Service Ledger Setup" || x.Title == "Shipment Mode Ledger Setup" || x.Title == "Vendor Prefix") && x.CheckDelete);
        }
        #endregion
    }
}
