using Microsoft.Extensions.Configuration;
using Microsoft.Data.SqlClient;
using Dapper;
using GCTL.Core.Data;
using GCTL.Core.DataTables;
using GCTL.Core.ViewModels;
using GCTL.Core.ViewModels.Common;
using GCTL.Core.ViewModels.DeleteHistories;
using GCTL.Core.ViewModels.SupplierInformation;
using GCTL.Data.Models;
using GCTL.Service.Common;
using GCTL.Service.DeleteHistories;
using GCTL.Service.Pagination;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GCTL.Service.SupplierInformation
{
    public class SupplierInformationService : AppService<RmgDefSupplier>, ISupplierInformationService
    {
        #region Service & repository  
        private readonly IRepository<RmgDefSupplier> supplierInformationRepository;
        private readonly IRepository<CoreAccessCode> accessCodeRepository;
        private readonly ICommonService commonService;
        private readonly IRepository<InvDefSupplierOrigin> supplierInformationOriginRepository;
        private readonly IRepository<InvDefSupplierType> supplierInformationTypeRepository;
        private readonly IRepository<InvDefSupplierCategory> supplierInformationCategoryRepository;
        private readonly IRepository<InvDefCompanyInfo> supplierInformationCoreCompanyRepository;
        private readonly IRepository<CaDefCountry> caDefCountryRepository;
        private readonly IRepository<SalesContactPerson> salesContactPersonRepository;
        private readonly IRepository<SalesDefBankInfo> salesDefBankInfoRepository;
        private readonly IRepository<SalesDefBankBranchInfo> salesDefBankBranchInfoRepository;
        private readonly IRepository<CoreBankAccountInformation> salesDefBankAccountInformationRepository;
        private readonly IRepository<InvDefSalesPerson> invDefSalesPersonRepository;
        private readonly IRepository<SalesSupplierBankAccountTemp> salesSupplierBankAccountTempRepo;
        private readonly IRepository<SalesSupplierBankAccount> salesSupplierBankAccountRepo;
        private readonly IRepository<HrmDefDesignation> desiRepo;
        private readonly IDeleteHistoryService _deleteHistoryService;
        private readonly IConfiguration? _configuration;
        string strMaxNO = string.Empty;

        private const string TableName = "RMG_Def_Supplier";
        private const string ColumnName = "SupplierId";

      

        public SupplierInformationService(
            IRepository<RmgDefSupplier> supplierInformationRepository,
            IRepository<CoreAccessCode> accessCodeRepository,
            ICommonService commonService,
            IRepository<InvDefSupplierOrigin> supplierInformationOriginRepository, 
            IRepository<InvDefSupplierType> supplierInformationTypeRepository,
            IRepository<InvDefSupplierCategory> supplierInformationCategoryRepository,
            IRepository<InvDefCompanyInfo> supplierInformationCoreCompanyRepository,
            IRepository<CaDefCountry> caDefCountryRepository,
            IRepository<SalesContactPerson> salesContactPersonRepository,
            IRepository<SalesDefBankInfo> salesDefBankInfoRepository,
            IRepository<SalesDefBankBranchInfo> salesDefBankBranchInfoRepository,
            IRepository<CoreBankAccountInformation> salesDefBankAccountInformationRepository,
            IRepository<InvDefSalesPerson> invDefSalesPersonRepository,
            IRepository<SalesSupplierBankAccountTemp> salesSupplierBankAccountTempRepo,
            IRepository<SalesSupplierBankAccount> salesSupplierBankAccountRepo,
            IRepository<HrmDefDesignation> desiRepo,
            IDeleteHistoryService deleteHistoryService,
            IConfiguration? configuration = null
            ) 
            
    : base(supplierInformationRepository)
        {
            this.supplierInformationRepository = supplierInformationRepository;
            this.accessCodeRepository = accessCodeRepository;
            this.commonService = commonService;
            this.supplierInformationOriginRepository = supplierInformationOriginRepository;
            this.supplierInformationTypeRepository = supplierInformationTypeRepository;
            this.supplierInformationCategoryRepository = supplierInformationCategoryRepository;
            this.supplierInformationCoreCompanyRepository = supplierInformationCoreCompanyRepository;
            this.caDefCountryRepository = caDefCountryRepository;
            this.salesContactPersonRepository = salesContactPersonRepository;
            this.salesDefBankInfoRepository = salesDefBankInfoRepository;
            this.salesDefBankBranchInfoRepository = salesDefBankBranchInfoRepository;
            this.salesDefBankAccountInformationRepository = salesDefBankAccountInformationRepository;
            this.invDefSalesPersonRepository = invDefSalesPersonRepository;
            this.salesSupplierBankAccountTempRepo = salesSupplierBankAccountTempRepo;
            this.salesSupplierBankAccountRepo = salesSupplierBankAccountRepo;
            this.desiRepo = desiRepo;
            this._deleteHistoryService = deleteHistoryService;
            this._configuration = configuration;
        }

        #endregion

        #region GetAllAsync

        public async Task<List<SupplierInformationSetupViewModel>> GetAllAsync()
        {
            var data = await (
                from sup in supplierInformationRepository.All().AsNoTracking()

                join cat in supplierInformationCategoryRepository.All().AsNoTracking()
                on sup.SupplierCategoryId equals cat.SupplierCategoryId into catJoin
                from cat in catJoin.DefaultIfEmpty()

                join typ in caDefCountryRepository.All().AsNoTracking()
                on sup.CountryId equals typ.CountryId into typJoin
                from typ in typJoin.DefaultIfEmpty()

                join org in supplierInformationOriginRepository.All().AsNoTracking()
                on sup.SupplierOriginId equals org.SupplierOriginId into orgJoin
                from org in orgJoin.DefaultIfEmpty()

                join sal in invDefSalesPersonRepository.All().AsNoTracking()
                on sup.SalesPersonId equals sal.SalesPersonId into supJoin
                from sal in supJoin.DefaultIfEmpty()

                select new SupplierInformationSetupViewModel
                {
                    Tc = sup.Tc,
                    SupplierId = sup.SupplierId,
                    SupplierName = sup.SupplierName,
                    SupplierCategory = cat.SupplierCategory,
                    SupplierOrigin = org.SupplierOrigin,
                    CountryName = typ.CountryName,
                    SalesPersonName = sal.SalesPerson,
                    Luser = sup.Luser,
                    Ldate = sup.Ldate
                }
            ).ToListAsync();

            return data;
        }

        public async Task<PaginationResponse<SupplierInformationSetupViewModel>> GetTableDataAsync(PaginationRequest request)
        {
            var query = from sup in supplierInformationRepository.All().AsNoTracking()

                        join cat in supplierInformationCategoryRepository.All().AsNoTracking()
                        on sup.SupplierCategoryId equals cat.SupplierCategoryId into catJoin
                        from cat in catJoin.DefaultIfEmpty()

                        join typ in caDefCountryRepository.All().AsNoTracking()
                        on sup.CountryId equals typ.CountryId into typJoin
                        from typ in typJoin.DefaultIfEmpty()

                        join org in supplierInformationOriginRepository.All().AsNoTracking()
                        on sup.SupplierOriginId equals org.SupplierOriginId into orgJoin
                        from org in orgJoin.DefaultIfEmpty()

                        join sal in invDefSalesPersonRepository.All().AsNoTracking()
                        on sup.SalesPersonId equals sal.SalesPersonId into supJoin
                        from sal in supJoin.DefaultIfEmpty()

                        select new SupplierInformationSetupViewModel
                        {
                            Tc = sup.Tc,
                            SupplierId = sup.SupplierId ?? string.Empty,
                            SupplierName = sup.SupplierName ?? string.Empty,
                            SupplierCategory = cat.SupplierCategory ?? string.Empty,
                            SupplierOrigin = org.SupplierOrigin ?? string.Empty,
                            CountryName = typ.CountryName ?? string.Empty,
                            SalesPersonName = sal.SalesPerson ?? string.Empty,
                            Luser = sup.Luser,
                            Ldate = sup.Ldate
                        };

            if (request.PageSize == -1)
            {
                request.PageSize = await query.CountAsync();
                request.PageNumber = 1;
            }

            if (string.IsNullOrEmpty(request.SortColumn) || request.SortColumn.Equals("default", StringComparison.OrdinalIgnoreCase))
            {
                query = query.OrderByDescending(x => x.Tc);
                request.SortColumn = "";
            }

            return await PaginationService<SupplierInformationSetupViewModel>.GetPaginatedData(query, request);
        }

        #endregion

        #region GetAllAsync BankInfo

        public async Task<List<SalesSupplierBankAccountTempDto>> GetTableBankAccountInfoDataAsync()
        {
            try
            {
                var entities = await salesSupplierBankAccountTempRepo.All()
                    .Select(bankAccount => new SalesSupplierBankAccountTempDto
                    {
                        AutoId = bankAccount.AutoId,
                        Sbaid = bankAccount.Sbaid,
                        SupplierId = bankAccount.SupplierId,
                        BankId = bankAccount.BankId,
                        BankBranchId = bankAccount.BankBranchId,
                        AccountName = bankAccount.AccountName,
                        Luser = bankAccount.Luser,
                        BankName = salesDefBankInfoRepository.All().Where(x=> x.BankId== bankAccount.BankId).Select(s=> s.BankName).FirstOrDefault(),
                        BankBranchName = salesDefBankBranchInfoRepository.All().Where(x => x.BankBranchId == bankAccount.BankBranchId).Select(s => s.BankBranchName).FirstOrDefault()
                    }).OrderBy(x=>x.Sbaid).ToListAsync();

                return entities;
            }
            catch (Exception)
            {
                // Optionally log the exception
                return new List<SalesSupplierBankAccountTempDto>();
            }
        }

        #endregion

        #region GetByIdAsync

        public async Task<SupplierInformationSetupViewModel?> GetByIdAsync(string code)
        {
            var data = await (
                from sup in supplierInformationRepository.All().AsNoTracking()

                    // Filter by Supplier Code
                where sup.SupplierId == code

                // Join with Supplier Category
                join cat in supplierInformationCategoryRepository.All().AsNoTracking()
                on sup.SupplierCategoryId equals cat.SupplierCategoryId into catJoin
                from cat in catJoin.DefaultIfEmpty()

                    // Join with Supplier Type
                join typ in supplierInformationTypeRepository.All().AsNoTracking()
                on sup.SupplierTypeId equals typ.SupplierTypeId into typJoin
                from typ in typJoin.DefaultIfEmpty()

                    // Join with Supplier Origin
                join org in supplierInformationOriginRepository.All().AsNoTracking()
                on sup.SupplierOriginId equals org.SupplierOriginId into orgJoin
                from org in orgJoin.DefaultIfEmpty()

                    // Join with Company
                join com in supplierInformationCoreCompanyRepository.All().AsNoTracking()
                on sup.CompanyId equals com.CompanyCode into comJoin
                from com in comJoin.DefaultIfEmpty()

                    // Join with Country
                join ctry in caDefCountryRepository.All().AsNoTracking()
                on sup.CountryId equals ctry.CountryId into countryJoin
                from ctry in countryJoin.DefaultIfEmpty()

                    // Join with Sales Contact Person
                join sp in salesContactPersonRepository.All().AsNoTracking()
                on sup.ContatPerson1 equals sp.Cpid into spJoin
                from sp in spJoin.DefaultIfEmpty()

                    // Join with Bank Info
                join bank in salesDefBankInfoRepository.All().AsNoTracking()
                on sup.SupplierBankId equals bank.BankId into bankJoin
                from bank in bankJoin.DefaultIfEmpty()

                    // Join with Bank Branch
                join branch in salesDefBankBranchInfoRepository.All().AsNoTracking()
                on sup.SupplierBankBranchId equals branch.BankBranchId into branchJoin
                from branch in branchJoin.DefaultIfEmpty()

                    // Join with Bank Account Information
                join acc in salesDefBankAccountInformationRepository.All().AsNoTracking()
                on sup.AccountNo equals acc.AccountNo into accJoin
                from acc in accJoin.DefaultIfEmpty()

                select new SupplierInformationSetupViewModel
                {
                    // Supplier main info
                    Tc = sup.Tc,
                    SupplierId = sup.SupplierId,
                    SupplierTitle = sup.SupplierTitle,
                    SupplierPrefixId = sup.SupplierTitle,
                    SupplierCode = sup.SupplierCode,
                    SupplierName = sup.SupplierName,
                    Address = sup.Address,
                    LocalOfficeAddress = sup.LocalOfficeAddress,
                    City = sup.City,
                    State = sup.State,
                    Phone = sup.Phone,
                    Fax = sup.Fax,
                    Email = sup.Email,
                    Url = sup.Url,
                    Bin = sup.Bin,
                    VatregNo = sup.VatregNo,
                    SupplierTin = sup.SupplierTin,
                    OpeningBalance = sup.OpeningBalance,
                    Optype = sup.Optype,
                    Remarks = sup.Remarks,
                    Active = sup.Active,
                    ZipCode = sup.ZipCode,
                    ExportLicenceNo = sup.ExportLicenceNo,
                    ContatPerson1 = sup.ContatPerson1,
                    DesignationId = sup.DesignationId,

                    // Category, Type, Origin
                    SupplierCategoryId = sup.SupplierCategoryId,
                    SupplierCategory = cat.SupplierCategory,
                    SupplierTypeId = sup.SupplierTypeId,
                    SupplierTypeName = typ.SupplierTypeName,
                    SupplierOriginId = sup.SupplierOriginId,
                    SupplierOrigin = org.SupplierOrigin,

                    // Company and Country
                    CompanyId = sup.CompanyId,
                    CompanyName = com.CompanyName,
                    CountryId = ctry.CountryId,
                    CountryName = ctry.CountryName,

                    // Bank Information
                    SupplierBankId = sup.SupplierBankId,
                    SupplierBankName = bank.BankName,
                    SupplierBankBranchId = sup.SupplierBankBranchId,
                    SupplierBankBranchName = branch.BankBranchName,
                    AccountNo = sup.AccountNo,                   

                    // Sales Contact Person
                    SalesPersonId = sup.SalesPersonId,
                    ContatPersonName = sp.ContactPersonName,
                    SalesPersonName = sup.SalesPersonId,

                    // Audit Information
                    Luser = sup.Luser,
                    Ldate = sup.Ldate,
                    ModifyDate = sup.ModifyDate
                }
            ).FirstOrDefaultAsync();
                      
            // Clear any lingering temp bank accounts
            var tempBankAccounts = await salesSupplierBankAccountTempRepo.All().ToListAsync();
            if (tempBankAccounts.Any())
            {
                await salesSupplierBankAccountTempRepo.DeleteRangeAsync(tempBankAccounts);
            }

            // Move this supplier's main bank accounts to temp for editing
            var mainBankAccounts = await salesSupplierBankAccountRepo.All().Where(x => x.SupplierId == code).ToListAsync();
            if (mainBankAccounts.Any())
            {
                var tempAccounts = mainBankAccounts.Select(bank => new SalesSupplierBankAccountTemp
                {
                    SupplierId = bank.SupplierId,
                    BankId = bank.BankId,
                    BankBranchId = bank.BankBranchId,
                    AccountName = bank.AccountName,
                    Luser = bank.Luser,
                    Sbaid = bank.Sbaid
                }).ToList();

                await salesSupplierBankAccountTempRepo.AddRangeAsync(tempAccounts);
            }
            return data;
        }

        #endregion

        #region SaveAsync

        public async Task<bool> SaveAsync(SupplierInformationSetupViewModel entityVM)
        {
            if (string.IsNullOrWhiteSpace(entityVM.SupplierId))
            {
                entityVM.SupplierId = await Autoid();
            }

            await supplierInformationRepository.BeginTransactionAsync();

            try
            {
                // Correct duplicate check: compare entityVM.Email with x.Email
                bool isExist = await supplierInformationRepository.All()
                    .AnyAsync(x => x.SupplierName == entityVM.SupplierName && x.Phone == entityVM.Phone && x.Email == entityVM.Email);

                if (isExist)
                {
                    await supplierInformationRepository.RollbackTransactionAsync();
                    return false;
                }

                // 1️⃣ Process temporary bank accounts
                var bankInfoListTemp = await salesSupplierBankAccountTempRepo.All().Where(x => x.SupplierId == entityVM.SupplierId).ToListAsync();

                var lastSbaidStr = await salesSupplierBankAccountRepo.All().OrderByDescending(x => x.Sbaid).Select(c => c.Sbaid).FirstOrDefaultAsync();

                int lastSbaid = 0;
                if (!string.IsNullOrEmpty(lastSbaidStr))
                {
                    int.TryParse(lastSbaidStr, out lastSbaid);
                }

                var newBankAccounts = new List<SalesSupplierBankAccount>();
                foreach (var bank in bankInfoListTemp)
                {
                    lastSbaid++;
                    newBankAccounts.Add(new SalesSupplierBankAccount
                    {
                        SupplierId = bank.SupplierId,
                        BankId = bank.BankId,
                        BankBranchId = bank.BankBranchId,
                        AccountName = bank.AccountName,
                        Luser = bank.Luser,
                        Sbaid = lastSbaid.ToString("D3")
                    });
                }

                if (newBankAccounts.Any())
                {
                    await salesSupplierBankAccountRepo.AddRangeAsync(newBankAccounts);
                    await salesSupplierBankAccountTempRepo.DeleteRangeAsync(bankInfoListTemp);
                }

                // 2️⃣ Add main supplier entity
                var newEntity = new RmgDefSupplier
                {
                    Tc = entityVM.Tc ?? 0,
                    SupplierId = entityVM.SupplierId,
                    SupplierTitle = entityVM.SupplierPrefixId ?? entityVM.SupplierTitle,
                    SupplierName = entityVM.SupplierName,
                    SupplierCode = entityVM.SupplierCode ?? string.Empty,
                    SupplierCategoryId = entityVM.SupplierCategoryId ?? string.Empty,
                    SupplierTypeId = entityVM.SupplierTypeId ?? string.Empty,
                    SupplierOriginId = entityVM.SupplierOriginId ?? string.Empty,
                    CompanyId = entityVM.CompanyId ?? string.Empty,
                    Address = entityVM.Address ?? string.Empty,
                    LocalOfficeAddress = entityVM.LocalOfficeAddress ?? string.Empty,
                    CountryId = entityVM.CountryId ?? string.Empty,
                    City = entityVM.City ?? string.Empty,
                    State = entityVM.State ?? string.Empty,
                    ZipCode = entityVM.ZipCode ?? string.Empty,
                    Phone = entityVM.Phone ?? string.Empty,
                    Fax = entityVM.Fax ?? string.Empty,
                    Email = entityVM.Email ?? string.Empty,
                    Url = entityVM.Url ?? string.Empty,
                    Bin = entityVM.Bin ?? string.Empty,
                    VatregNo = entityVM.VatregNo ?? string.Empty,
                    SupplierTin = entityVM.SupplierTin ?? string.Empty,
                    ExportLicenceNo = entityVM.ExportLicenceNo ?? string.Empty,
                    SupplierBankId = entityVM.SupplierBankId ?? string.Empty,
                    SupplierBankBranchId = entityVM.SupplierBankBranchId ?? string.Empty,
                    DesignationId = entityVM.DesignationId ?? string.Empty,
                    DesignationId2 = entityVM.DesignationId2 ?? string.Empty,
                    DesignationId3 = entityVM.DesignationId3 ?? string.Empty,
                    ContatPerson1 = entityVM.ContatPerson1 ?? string.Empty,
                    ContatPerson2 = entityVM.ContatPerson2 ?? string.Empty,
                    ContatPerson3 = entityVM.ContatPerson3 ?? string.Empty,
                    IalbankId = entityVM.IalbankId ?? string.Empty,
                    IalbankBranchId = entityVM.IalbankBranchId ?? string.Empty,
                    Phone1 = entityVM.Phone1 ?? string.Empty,
                    Phone2 = entityVM.Phone2 ?? string.Empty,
                    Phone3 = entityVM.Phone3 ?? string.Empty,
                    Email1 = entityVM.Email1 ?? string.Empty,
                    Email2 = entityVM.Email2 ?? string.Empty,
                    Email3 = entityVM.Email3 ?? string.Empty,
                    AccountNo = entityVM.AccountNo ?? string.Empty,
                    OpeningBalance = entityVM.OpeningBalance ?? 0,
                    Optype = entityVM.Optype ?? string.Empty,
                    SalesPersonId = entityVM.SalesPersonId ?? string.Empty,
                    Remarks = entityVM.Remarks ?? string.Empty,
                    SwiftCode = entityVM.SwiftCode ?? string.Empty,
                    BranchAddress = entityVM.BranchAddress ?? string.Empty,
                    Active = entityVM.Active ?? string.Empty,
                    Luser = entityVM.Luser ?? string.Empty,
                    Ldate = DateTime.Now,
                    Lip = entityVM.Lip ?? string.Empty,
                    Lmac = entityVM.Lmac ?? string.Empty,
                };

                await supplierInformationRepository.AddAsync(newEntity);
                await supplierInformationRepository.CommitTransactionAsync();
                await EnsureSupplierGeneralLedgerAsync(entityVM);
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error message: {ex.Message}");
                await supplierInformationRepository.RollbackTransactionAsync();
                return false;
            }
        }


        #endregion

        #region UpdateAsync

        public async Task<bool> UpdateAsync(SupplierInformationSetupViewModel entityVM)
        {
            await supplierInformationRepository.BeginTransactionAsync();

            try
            {
                if (string.IsNullOrWhiteSpace(entityVM.SupplierId))
                {
                    await supplierInformationRepository.RollbackTransactionAsync();
                    return false;
                }

                var entity = await supplierInformationRepository.All()
                    .FirstOrDefaultAsync(x => x.SupplierId == entityVM.SupplierId || (entityVM.Tc > 0 && x.Tc == entityVM.Tc));

                if (entity == null)
                {
                    await supplierInformationRepository.RollbackTransactionAsync();
                    return false;
                }

                bool isExist = supplierInformationRepository.GetAll()
                    .Any(x => x.SupplierName == entityVM.SupplierName && x.Phone == entityVM.Phone && x.Email == entityVM.Email && x.Tc != entity.Tc);
                if (isExist)
                {
                    await supplierInformationRepository.RollbackTransactionAsync();
                    return false;
                }
                
                var bankInfoListTemp = await salesSupplierBankAccountTempRepo.All()
                    .Where(x => x.SupplierId == entityVM.SupplierId)
                    .ToListAsync();

                // Delete any existing main bank accounts for this supplier before adding updated ones
                var existingMainBankAccounts = await salesSupplierBankAccountRepo.All()
                    .Where(x => x.SupplierId == entityVM.SupplierId)
                    .ToListAsync();
                if (existingMainBankAccounts.Any())
                {
                    await salesSupplierBankAccountRepo.DeleteRangeAsync(existingMainBankAccounts);
                }

                var lastSbaidStr = await salesSupplierBankAccountRepo.All()
                    .OrderByDescending(x => x.Sbaid)
                    .Select(c => c.Sbaid)
                    .FirstOrDefaultAsync();

                int lastSbaid = 0;
                if (!string.IsNullOrEmpty(lastSbaidStr))
                {
                    int.TryParse(lastSbaidStr, out lastSbaid);
                }

                var newBankAccounts = new List<SalesSupplierBankAccount>();
                foreach (var bank in bankInfoListTemp)
                {
                    lastSbaid++;
                    newBankAccounts.Add(new SalesSupplierBankAccount
                    {
                        SupplierId = bank.SupplierId,
                        BankId = bank.BankId,
                        BankBranchId = bank.BankBranchId,
                        AccountName = bank.AccountName,
                        Luser = bank.Luser,
                        Sbaid = lastSbaid.ToString("D3")
                    });
                }

                if (newBankAccounts.Any())
                {
                    await salesSupplierBankAccountRepo.AddRangeAsync(newBankAccounts);
                    await salesSupplierBankAccountTempRepo.DeleteRangeAsync(bankInfoListTemp);
                }

                entity.SupplierId = entityVM.SupplierId ?? string.Empty;
                entity.SupplierTitle = entityVM.SupplierPrefixId ?? entityVM.SupplierTitle ?? string.Empty;
                entity.SupplierName = entityVM.SupplierName ?? string.Empty;
                entity.SupplierCode = entityVM.SupplierCode ?? string.Empty;
                entity.SupplierCategoryId = entityVM.SupplierCategoryId ?? string.Empty;
                entity.SupplierTypeId = entityVM.SupplierTypeId ?? string.Empty;
                entity.SupplierOriginId = entityVM.SupplierOriginId ?? string.Empty;
                entity.CompanyId = entityVM.CompanyId ?? string.Empty;
                entity.Address = entityVM.Address ?? string.Empty;
                entity.LocalOfficeAddress = entityVM.LocalOfficeAddress ?? string.Empty;
                entity.CountryId = entityVM.CountryId ?? string.Empty;
                entity.City = entityVM.City ?? string.Empty;
                entity.State = entityVM.State ?? string.Empty;
                entity.ZipCode = entityVM.ZipCode ?? string.Empty;
                entity.Phone = entityVM.Phone ?? string.Empty;
                entity.Fax = entityVM.Fax ?? string.Empty;
                entity.Email = entityVM.Email ?? string.Empty;
                entity.Url = entityVM.Url ?? string.Empty;
                entity.Bin = entityVM.Bin ?? string.Empty;
                entity.VatregNo = entityVM.VatregNo ?? string.Empty;
                entity.SupplierTin = entityVM.SupplierTin ?? string.Empty;
                entity.ExportLicenceNo = entityVM.ExportLicenceNo ?? string.Empty;
                entity.SupplierBankId = entityVM.SupplierBankId ?? string.Empty;
                entity.DesignationId = entityVM.DesignationId ?? string.Empty;
                entity.DesignationId2 = entityVM.DesignationId2 ?? string.Empty;
                entity.DesignationId3 = entityVM.DesignationId3 ?? string.Empty;
                entity.SupplierBankBranchId = entityVM.SupplierBankBranchId ?? string.Empty;
                entity.ContatPerson1 = entityVM.ContatPerson1 ?? string.Empty;
                entity.ContatPerson2 = entityVM.ContatPerson2 ?? string.Empty;
                entity.ContatPerson3 = entityVM.ContatPerson3 ?? string.Empty;
                entity.IalbankId = entityVM.IalbankId ?? string.Empty;
                entity.IalbankBranchId = entityVM.IalbankBranchId ?? string.Empty;
                entity.Phone1 = entityVM.Phone1 ?? string.Empty;
                entity.Phone2 = entityVM.Phone2 ?? string.Empty;
                entity.Phone3 = entityVM.Phone3 ?? string.Empty;
                entity.Email1 = entityVM.Email1 ?? string.Empty;
                entity.Email2 = entityVM.Email2 ?? string.Empty;
                entity.Email3 = entityVM.Email3 ?? string.Empty;
                entity.AccountNo = entityVM.AccountNo ?? string.Empty;
                entity.OpeningBalance = entityVM.OpeningBalance ?? 0;
                entity.Optype = entityVM.Optype ?? string.Empty;
                entity.SalesPersonId = entityVM.SalesPersonId ?? string.Empty;
                entity.Remarks = entityVM.Remarks;
                entity.Active = entityVM.Active ?? string.Empty;
                entity.Luser = entityVM.Luser ?? string.Empty;
                entity.Lip = entityVM.Lip ?? string.Empty;
                entity.Lmac = entityVM.Lmac ?? string.Empty;
                entity.ModifyDate = DateTime.Now;

                await supplierInformationRepository.UpdateAsync(entity);
                await supplierInformationRepository.CommitTransactionAsync();
                await EnsureSupplierGeneralLedgerAsync(entityVM);
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error occurred: {ex.Message}");
                await supplierInformationRepository.RollbackTransactionAsync();
                return false;
            }
        }

        #endregion

        #region SelectionTypeAsync

        public IEnumerable<CommonSelectModel> SelectionSupplierInformationTypeAsync()
        {

            var data = supplierInformationRepository.All()
                       .Select(x => new CommonSelectModel
                       {
                           Code = x.SupplierId,
                           Name = x.SupplierName,
                       });
            return data;
        }

        #endregion

        #region DeleteTab
        public async Task<(bool success, string message)> DeleteTab(List<string> ids, DeleteHistoryViewModel model)
        {
            if (ids == null || !ids.Any())
            {
                return (false, "No Supplier ID provided for delete.");
            }

            var entities = await supplierInformationRepository.All()
                .Where(x => ids.Contains(x.SupplierId))
                .ToListAsync();

            if (!entities.Any())
            {
                return (false, "Supplier record not found.");
            }

            // 1. Reference Dependency Check
            var alternateColumn = new List<string> { "SupplierId", "SupplierID", "SupplierCode" };
            var ignoreTables = new List<string> { "Sales_SupplierBankAccount", "Sales_SupplierBankAccountTemp" };

            var dependencyCheck = await _deleteHistoryService.CheckDependenciesAsync(
                TableName,
                ColumnName,
                ids,
                alternateColumn,
                ignoreTables
            );

            if (!dependencyCheck.CanDelete)
            {
                return (false, dependencyCheck.Message ?? "Cannot delete supplier because it is referenced in other records.");
            }

            // 2. Fetch linked bank accounts to delete and log
            var linkedBankAccounts = await salesSupplierBankAccountRepo.All()
                .Where(x => ids.Contains(x.SupplierId))
                .ToListAsync();

            if (linkedBankAccounts.Any())
            {
                salesSupplierBankAccountRepo.Delete(linkedBankAccounts);

                if (model != null)
                {
                    var bankModel = new DeleteHistoryViewModel
                    {
                        CompanyCode = model.CompanyCode,
                        tableName = "Sales_SupplierBankAccount",
                        Luser = model.Luser,
                        Lip = model.Lip,
                        Lmac = model.Lmac,
                        Ldate = model.Ldate,
                        ModifyDate = model.ModifyDate,
                        UserInfoEmployeeId = model.UserInfoEmployeeId,
                        UserCompany = model.UserCompany
                    };
                    await _deleteHistoryService.LogDeletedRecordsAsync(linkedBankAccounts, bankModel);
                }
            }

            // 3. Delete supplier entities
            supplierInformationRepository.Delete(entities);

            if (model != null)
            {
                model.tableName = TableName;
                await _deleteHistoryService.LogDeletedRecordsAsync(entities, model);
            }

            try
            {
                var connStr = _configuration?.GetConnectionString("connection")
                    ?? _configuration?.GetConnectionString("DefaultConnection")
                    ?? "Server=192.168.0.221,1433;Database=GCTL_ERP_DB_Copy;User Id=sa;Password=GCTL#123;TrustServerCertificate=True;";
                using var connection = new SqlConnection(connStr);
                await connection.ExecuteAsync(
                    @"UPDATE Acc_GeneralLedger 
                      SET IsActive = '0', ModifyDate = GETDATE() 
                      WHERE SubsidiaryLedgerCodeNo IN ('20300100001', '10200300001') 
                        AND GeneralLedgerName IN @Ids",
                    new { Ids = ids });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error deactivating supplier ledger: {ex}");
            }

            return (true, "Deleted Successfully.");
        }

        #endregion

        #region Duplicate Check 

        public async Task<bool> IsExistByCodeAsync(string code)
        {
            return await supplierInformationRepository.All().AnyAsync(x => x.SupplierName == code);
        }

        public async Task<bool> IsExistAsync(string name)
        {
            return await supplierInformationRepository.All().AnyAsync(x => x.Phone == name);
        }

        public async Task<bool> IsExistAsync(string employeeCode, string phone, string email)
        {
            var result = supplierInformationRepository.All().FirstOrDefault(e => e.SupplierName == employeeCode);

            return await supplierInformationRepository.All().AnyAsync(x => x.SupplierName == employeeCode && x.Phone == phone && x.Email == email);
        }

        #endregion

        #region Permission all type

        public async Task<bool> PagePermissionAsync(string accessCode)
        {
            return await accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && x.Title == "Supplier Information" && x.TitleCheck);
        }

        public async Task<bool> SavePermissionAsync(string accessCode)
        {
            return await accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && x.Title == "Supplier Information" && x.CheckAdd);
        }

        public async Task<bool> UpdatePermissionAsync(string accessCode)
        {
            return await accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && x.Title == "Supplier Information" && x.CheckEdit);
        }

        public async Task<bool> DeletePermissionAsync(string accessCode)
        {
            return await accessCodeRepository.All().AnyAsync(x => x.AccessCodeId == accessCode && x.Title == "Supplier Information" && x.CheckDelete);
        }

        #endregion

        #region Next Id Substring

        public Task<string> Autoid()
        {
            var appList = supplierInformationRepository.All()
                .Where(x => x.SupplierId != null && x.SupplierId.StartsWith("SUP"))
                .OrderByDescending(x => x.SupplierId)
                .FirstOrDefault();

            int newId = 1;
            if (appList != null && !string.IsNullOrWhiteSpace(appList.SupplierId))
            {
                string lastId = appList.SupplierId.Trim();
                if (lastId.Length > 3)
                {
                    string numericPart = lastId.Substring(3);
                    if (int.TryParse(numericPart, out int parsedId))
                    {
                        newId = parsedId + 1;
                    }
                }
            }

            string formattedId = $"SUP{newId:D6}";

            return Task.FromResult(formattedId);
        }

        #endregion

        #region Bank AccountInfo SaveEditAsync

        public async Task<bool> BankAccountInfoSaveEditAsync(SalesSupplierBankAccountTempDto entityVM)
        {
            await salesSupplierBankAccountTempRepo.BeginTransactionAsync();

            try
            {
                if (entityVM.Sbaid == "0")
                {
                    bool isExist = await salesSupplierBankAccountTempRepo.All().AnyAsync(x => x.BankId == entityVM.BankId&& x.BankBranchId == entityVM.BankBranchId && x.SupplierId == entityVM.SupplierId);

                    if (!isExist)
                    {
                        var newSbaid = await salesSupplierBankAccountTempRepo.All().OrderByDescending(x => x.Sbaid).Select(c => c.Sbaid).FirstOrDefaultAsync();

                        var newEntity = new SalesSupplierBankAccountTemp
                        {
                            SupplierId = entityVM.SupplierId,
                            BankId = entityVM.BankId,
                            BankBranchId = entityVM.BankBranchId,
                            AccountName = entityVM.AccountName,
                            Sbaid = (Convert.ToInt32(newSbaid) + 1).ToString("D3"),
                            Luser = entityVM.Luser ?? string.Empty,
                        };

                        await salesSupplierBankAccountTempRepo.AddAsync(newEntity);
                        await salesSupplierBankAccountTempRepo.CommitTransactionAsync();
                        return true;
                    }
                    else
                    {
                        await salesSupplierBankAccountTempRepo.RollbackTransactionAsync();
                        return false;
                    }
                }
                else
                {
                    if (string.IsNullOrEmpty(entityVM.Sbaid))
                    {
                        await salesSupplierBankAccountTempRepo.RollbackTransactionAsync();
                        return false;
                    }

                    var exData = await salesSupplierBankAccountTempRepo.GetByIdAsync(entityVM.Sbaid);
                    if (exData == null)
                    {
                        return false;
                    }
                    exData.BankId = entityVM.BankId;
                    exData.BankBranchId = entityVM.BankBranchId;
                    exData.AccountName = entityVM.AccountName;
                    exData.Luser = entityVM.Luser;

                    await salesSupplierBankAccountTempRepo.UpdateAsync(exData);
                    await salesSupplierBankAccountTempRepo.CommitTransactionAsync();
                    return true;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error message: {ex.Message}");
                await salesSupplierBankAccountTempRepo.RollbackTransactionAsync();
                return false;
            }
        }

        #endregion

        #region Bank AccountInfo Delete

        public async Task<bool> BankAccountInfoDeleteAsync(string sbaid)
        {
            try
            {
                var entity =await salesSupplierBankAccountTempRepo.GetByIdAsync(sbaid);
                if (entity != null)
                {
                    salesSupplierBankAccountTempRepo.Delete(entity);
                    return true;
                }
                else
                {
                    return false;
                }
            }
            catch (Exception)
            {
                throw;
            }
        }

        #endregion

        #region Bank AccountInfo Clear

        public async Task<bool> BankAccountInfoClearTableTempAsync()
        {
            await salesSupplierBankAccountRepo.BeginTransactionAsync();

            try
            {
                var tempBankAccounts = await salesSupplierBankAccountTempRepo.All().ToListAsync();
                if (!tempBankAccounts.Any())
                    return false;

                var supplierIds = await supplierInformationRepository.All().Select(s => s.SupplierId).ToListAsync();

                var lastSbaidMainStr = await salesSupplierBankAccountRepo.All().OrderByDescending(x => x.Sbaid).Select(c => c.Sbaid).FirstOrDefaultAsync();

                int lastSbaMainId = 0;
                if (!string.IsNullOrEmpty(lastSbaidMainStr)) int.TryParse(lastSbaidMainStr, out lastSbaMainId);

                var mainAccounts = tempBankAccounts.Where(bank => supplierIds.Contains(bank.SupplierId))
                    .Select(bank =>
                    {
                        lastSbaMainId++;
                        return new SalesSupplierBankAccount
                        {
                            SupplierId = bank.SupplierId,
                            BankId = bank.BankId,
                            BankBranchId = bank.BankBranchId,
                            AccountName = bank.AccountName,
                            Luser = bank.Luser,
                            Sbaid = lastSbaMainId.ToString("D3")
                        };
                    }).ToList();

                if (mainAccounts.Any())
                await salesSupplierBankAccountRepo.AddRangeAsync(mainAccounts);

                await salesSupplierBankAccountTempRepo.DeleteRangeAsync(tempBankAccounts);

                await salesSupplierBankAccountRepo.CommitTransactionAsync();
                return true;
            }
            catch (Exception)
            {
                await salesSupplierBankAccountRepo.RollbackTransactionAsync();
                throw;
            }
        }

        #endregion

        #region GetContactPersonsForTable

        public async Task<CommonReturnViewModel> GetContactPersonsForTableAsync()
        {
            try
            {
            var data = await (
            from cp in salesContactPersonRepository.All()
            join d in desiRepo.All()
            on cp.DesignationCode equals d.DesignationCode into dg
            from d in dg.DefaultIfEmpty()
            select new ContactPersonTableDto
            {
                Id = cp.Cpid.ToString(),
                Name = cp.ContactPersonName ?? "",
                Designation = d != null ? d.DesignationName : "",
                Phone = cp.ContactPersonMobile ?? "",
                Email = cp.ContactPersonEmail ?? ""
            }).ToListAsync();

                return new CommonReturnViewModel
                {
                    Success = true,
                    Message = "Contact persons fetched successfully",
                    Data = data
                };
            }
            catch (Exception ex)
            {
                return new CommonReturnViewModel
                {
                    Success = false,
                    Message = "Error fetching contact persons: " + ex.Message
                };
            }
        }

        #endregion


#region Ensure Supplier General Ledger
        private async Task EnsureSupplierGeneralLedgerAsync(SupplierInformationSetupViewModel supplier)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(supplier?.SupplierId)) return;

                var connStr = _configuration?.GetConnectionString("connection")
                    ?? _configuration?.GetConnectionString("DefaultConnection")
                    ?? "Server=192.168.0.221,1433;Database=GCTL_ERP_DB_Copy;User Id=sa;Password=GCTL#123;TrustServerCertificate=True;";

                using var connection = new SqlConnection(connStr);
                await connection.OpenAsync();

                string supplierId = supplier.SupplierId.Trim();
                string shortName = supplier.SupplierCode?.Trim() ?? string.Empty;
                decimal openingBal = supplier.OpeningBalance ?? 0m;
                string opType = string.IsNullOrWhiteSpace(supplier.Optype) ? "CR" : supplier.Optype.Trim();
                string luser = string.IsNullOrWhiteSpace(supplier.Luser) ? "admin" : supplier.Luser.Trim();

                // 1. Ensure Trade Creditors / Payable (Liability) Ledger (20300100001)
                var existingCode = await connection.QueryFirstOrDefaultAsync<string>(
                    @"SELECT TOP 1 GeneralLedgerCodeNo 
                      FROM Acc_GeneralLedger 
                      WHERE SubsidiaryLedgerCodeNo = '20300100001' 
                        AND (GeneralLedgerName = @SupplierId OR GeneralLedgerName LIKE '%(' + @SupplierId + ')')",
                    new { SupplierId = supplierId });

                if (string.IsNullOrEmpty(existingCode))
                {
                    var nextSeq = await connection.ExecuteScalarAsync<int>(
                        @"SELECT ISNULL(MAX(TRY_CAST(RIGHT(GeneralLedgerCodeNo, 5) AS INT)), 0) + 1 
                          FROM Acc_GeneralLedger 
                          WHERE SubsidiaryLedgerCodeNo = '20300100001'");

                    string nextCode = $"20300100001{nextSeq:D5}";

                    await connection.ExecuteAsync(
                        @"INSERT INTO Acc_GeneralLedger (
                            GroupLedgerCodeNo,
                            ControlLedgerCodeNo,
                            SubControlLedgerCodeNo,
                            SubsidiaryLedgerCodeNo,
                            GeneralLedgerCodeNo,
                            GeneralLedgerName,
                            ShortName,
                            OpeningBalance,
                            TrType,
                            OpeningDate,
                            IsActive,
                            Luser,
                            Ldate
                        ) VALUES (
                            '2',
                            '203',
                            '203001',
                            '20300100001',
                            @GeneralLedgerCodeNo,
                            @GeneralLedgerName,
                            @ShortName,
                            @OpeningBalance,
                            @TrType,
                            GETDATE(),
                            '1',
                            @Luser,
                            GETDATE()
                        )",
                        new
                        {
                            GeneralLedgerCodeNo = nextCode,
                            GeneralLedgerName = supplierId,
                            ShortName = shortName,
                            OpeningBalance = openingBal,
                            TrType = opType,
                            Luser = luser
                        });
                }
                else
                {
                    await connection.ExecuteAsync(
                        @"UPDATE Acc_GeneralLedger 
                          SET GeneralLedgerName = @SupplierId,
                              ShortName = @ShortName,
                              OpeningBalance = @OpeningBalance,
                              TrType = @TrType,
                              IsActive = 'Y',
                              ModifyDate = GETDATE()
                          WHERE GeneralLedgerCodeNo = @Code",
                        new
                        {
                            SupplierId = supplierId,
                            ShortName = shortName,
                            OpeningBalance = openingBal,
                            TrType = opType,
                            Code = existingCode
                        });
                }

                // 2. Ensure Advance to Supplier (Asset) Ledger (10200300001)
                var existingAdvanceCode = await connection.QueryFirstOrDefaultAsync<string>(
                    @"SELECT TOP 1 GeneralLedgerCodeNo 
                      FROM Acc_GeneralLedger 
                      WHERE SubsidiaryLedgerCodeNo = '10200300001' 
                        AND (GeneralLedgerName = @SupplierId OR GeneralLedgerName LIKE '%(' + @SupplierId + ')')",
                    new { SupplierId = supplierId });

                if (string.IsNullOrEmpty(existingAdvanceCode))
                {
                    var nextAdvanceSeq = await connection.ExecuteScalarAsync<int>(
                        @"SELECT ISNULL(MAX(TRY_CAST(RIGHT(GeneralLedgerCodeNo, 5) AS INT)), 0) + 1 
                          FROM Acc_GeneralLedger 
                          WHERE SubsidiaryLedgerCodeNo = '10200300001'");

                    string nextAdvanceCode = $"10200300001{nextAdvanceSeq:D5}";

                    await connection.ExecuteAsync(
                        @"INSERT INTO Acc_GeneralLedger (
                            GroupLedgerCodeNo,
                            ControlLedgerCodeNo,
                            SubControlLedgerCodeNo,
                            SubsidiaryLedgerCodeNo,
                            GeneralLedgerCodeNo,
                            GeneralLedgerName,
                            ShortName,
                            OpeningBalance,
                            TrType,
                            OpeningDate,
                            IsActive,
                            Luser,
                            Ldate
                        ) VALUES (
                            '1',
                            '102',
                            '102003',
                            '10200300001',
                            @GeneralLedgerCodeNo,
                            @GeneralLedgerName,
                            @ShortName,
                            @OpeningBalance,
                            'DR',
                            GETDATE(),
                            '1',
                            @Luser,
                            GETDATE()
                        )",
                        new
                        {
                            GeneralLedgerCodeNo = nextAdvanceCode,
                            GeneralLedgerName = supplierId,
                            ShortName = shortName,
                            OpeningBalance = 0m,
                            Luser = luser
                        });
                }
                else
                {
                    await connection.ExecuteAsync(
                        @"UPDATE Acc_GeneralLedger 
                          SET GeneralLedgerName = @SupplierId,
                              ShortName = @ShortName,
                              IsActive = 'Y',
                              ModifyDate = GETDATE()
                          WHERE GeneralLedgerCodeNo = @Code",
                        new
                        {
                            SupplierId = supplierId,
                            ShortName = shortName,
                            Code = existingAdvanceCode
                        });
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error EnsureSupplierGeneralLedgerAsync: {ex}");
            }
        }
        #endregion
    }
}
