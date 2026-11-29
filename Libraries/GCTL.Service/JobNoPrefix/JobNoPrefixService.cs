using GCTL.Core.Data;
using GCTL.Core.ViewModels.Common;
using GCTL.Core.ViewModels.DeleteHistories;
using GCTL.Core.ViewModels.JobNoPrefix;
using GCTL.Data.Models;
using GCTL.Service.Common;
using GCTL.Service.DeleteHistories;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GCTL.Service.JobNoPrefix
{
    public class JobNoPrefixService : AppService<SalesDefPrefix>, IJobNoPrefixService
    {
        #region Service & Repository
        private readonly IRepository<SalesDefPrefix> jobNoPrefixRepository;
        private readonly IRepository<CoreAccessCode> accessCodeRepository;
        private readonly ICommonService commonService;
        private readonly IDeleteHistoryService deleteHistoryService;

        string strMaxNO = string.Empty;
        private const string TableName = "Sales_Def_Prefix";
        private const string ColumnName = "PrifixId";

        public JobNoPrefixService(
            IRepository<SalesDefPrefix> jobNoPrefixRepository,
            IRepository<CoreAccessCode> accessCodeRepository,
            ICommonService commonService,
            IDeleteHistoryService deleteHistoryService
        ) : base(jobNoPrefixRepository)
        {
            this.jobNoPrefixRepository = jobNoPrefixRepository;
            this.accessCodeRepository = accessCodeRepository;
            this.commonService = commonService;
            this.deleteHistoryService = deleteHistoryService;
        }

        #endregion

        #region GetAllAsync

        public async Task<List<JobNoPrefixSetupViewModel>> GetAllAsync()
        {
            var entity = await jobNoPrefixRepository.GetAllAsync();
            return entity.Select(entityVM => new JobNoPrefixSetupViewModel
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

        public async Task<JobNoPrefixSetupViewModel> GetByIdAsync(string code)
        {
            var entity = await jobNoPrefixRepository.All().FirstOrDefaultAsync(x => x.PrifixId == code);

            if (entity == null)
                return null;

            return new JobNoPrefixSetupViewModel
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

        public async Task<bool> SaveAsync(JobNoPrefixSetupViewModel entityVM)
        {
            try
            {
                commonService.FindMaxNo(ref strMaxNO, ColumnName, TableName, 4);
                await jobNoPrefixRepository.BeginTransactionAsync();

                var entity = new SalesDefPrefix
                {
                    PrifixId = strMaxNO,
                    PrifixName = entityVM.PrifixName,
                    ShortName = entityVM.ShortName ?? string.Empty,
                    Luser = entityVM.Luser,
                    Lip = entityVM.Lip,
                    Lmac = entityVM.Lmac ?? string.Empty,
                    Ldate = DateTime.Now
                };

                await jobNoPrefixRepository.AddAsync(entity);
                await jobNoPrefixRepository.CommitTransactionAsync();

                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error saving JobNoPrefix: {ex.Message}");
                await jobNoPrefixRepository.RollbackTransactionAsync();
                return false;
            }
        }

        #endregion

        #region UpdateAsync

        public async Task<bool> UpdateAsync(JobNoPrefixSetupViewModel entityVM)
        {
            await jobNoPrefixRepository.BeginTransactionAsync();
            try
            {
                var entity = await jobNoPrefixRepository.All().FirstOrDefaultAsync(x => x.PrifixId == entityVM.PrifixId);
                if (entity == null)
                {
                    await jobNoPrefixRepository.RollbackTransactionAsync();
                    return false;
                }

                entity.PrifixName = entityVM.PrifixName ?? entity.PrifixName;
                entity.ShortName = entityVM.ShortName ?? entity.ShortName;
                entity.Luser = entityVM.Luser;
                entity.Lip = entityVM.Lip;
                entity.Lmac = entityVM.Lmac;
                entity.ModifyDate = DateTime.Now;

                await jobNoPrefixRepository.UpdateAsync(entity);
                await jobNoPrefixRepository.CommitTransactionAsync();
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error occurred : {ex.Message}");
                await jobNoPrefixRepository.RollbackTransactionAsync();
                return false;
            }
        }

        #endregion

        #region SelectionAsync
        public async Task<IEnumerable<CommonSelectModel>> SelectionJobNoPrefixAsync()
        {
            var data = await jobNoPrefixRepository.All()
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
                jobNoPrefixRepository.GetTableName(),
                ColumnName,
                ids.Cast<string>().ToList()
            );

            if (!dependencyCheck.CanDelete)
                return (false, dependencyCheck.Message);

            await jobNoPrefixRepository.BeginTransactionAsync();

            try
            {
                var entity = await jobNoPrefixRepository.All().Where(x => ids.Contains(x.PrifixId)).ToListAsync();

                jobNoPrefixRepository.Delete(entity);
                model.tableName = TableName;
                await deleteHistoryService.LogDeletedRecordsAsync(
                    entity, model
                );

                await jobNoPrefixRepository.CommitTransactionAsync();
                return (true, "Delete Successfully");
            }
            catch (Exception ex)
            {
                await jobNoPrefixRepository.RollbackTransactionAsync();
                Console.WriteLine(ex.ToString());
                return (false, "Delete Failed");
            }
        }

        #endregion

        #region Duplicate Check 
        public async Task<bool> IsExistByCodeAsync(string code)
        {
            return await jobNoPrefixRepository.All().AnyAsync(x => x.PrifixId == code);
        }

        public async Task<bool> IsExistAsync(string name)
        {
            return await jobNoPrefixRepository.All().AnyAsync(x => x.PrifixName == name);
        }

        public async Task<bool> IsExistAsync(string name, string typeCode)
        {
            return await jobNoPrefixRepository.All().AnyAsync(x => x.PrifixName == name && x.PrifixId != typeCode);
        }

        #endregion

        #region Permission all type
        public async Task<bool> PagePermissionAsync(string accessCode)
        {
            return await accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && (x.Title == "Job No. Prefix" || x.Title == "Job No Prefix" || x.Title == "Vendor Prefix") && x.TitleCheck);
        }

        public async Task<bool> SavePermissionAsync(string accessCode)
        {
            return await accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && (x.Title == "Job No. Prefix" || x.Title == "Job No Prefix" || x.Title == "Vendor Prefix") && x.CheckAdd);
        }

        public async Task<bool> UpdatePermissionAsync(string accessCode)
        {
            return await accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && (x.Title == "Job No. Prefix" || x.Title == "Job No Prefix" || x.Title == "Vendor Prefix") && x.CheckEdit);
        }

        public async Task<bool> DeletePermissionAsync(string accessCode)
        {
            return await accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && (x.Title == "Job No. Prefix" || x.Title == "Job No Prefix" || x.Title == "Vendor Prefix") && x.CheckDelete);
        }
        #endregion
    }
}
