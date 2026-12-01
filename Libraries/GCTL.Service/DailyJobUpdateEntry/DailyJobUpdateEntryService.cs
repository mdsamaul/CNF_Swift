using GCTL.Core.Data;
using GCTL.Core.Helpers;
using GCTL.Core.ViewModels;
using GCTL.Core.ViewModels.DailyJobUpdateEntry;
using GCTL.Core.ViewModels.Update;
using GCTL.Data.Models;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Text;

namespace GCTL.Service.DailyJobUpdateEntry
{
    public class DailyJobUpdateEntryService : IDailyJobUpdateEntryService
    {
        private readonly IGenericRepository<GCTL.Data.Models.SepDocumentation> _sepDocumentionRepository;
        private readonly IGenericRepository<GCTL.Data.Models.CfDailyJobUpdateEntry> _jobUpdateRepository;
        private readonly IGenericRepository<GCTL.Data.Models.CfDefExpenseType> _shipmentModeRepository;
        private readonly IGenericRepository<GCTL.Data.Models.SalesCustomer> _customerRepository;
        private readonly IGenericRepository<GCTL.Data.Models.SalesDefShipmentStatusInfo> _shipmentStatusInfoRepository;
        private readonly IGenericRepository<GCTL.Data.Models.SalesDeliveryLocation>? _deliveryLocationRepository;

        public DailyJobUpdateEntryService(
            IGenericRepository<GCTL.Data.Models.SepDocumentation> sepDocumentionRepository,
            IGenericRepository<GCTL.Data.Models.CfDefExpenseType> shipmentModeRepository,
            IGenericRepository<GCTL.Data.Models.SalesCustomer> customerRepository,
            IGenericRepository<GCTL.Data.Models.CfDailyJobUpdateEntry> jobUpdateRepository,
            IGenericRepository<GCTL.Data.Models.SalesDefShipmentStatusInfo> shipmentStatusInfoRepository,
            IGenericRepository<GCTL.Data.Models.SalesDeliveryLocation>? deliveryLocationRepository = null)
        {
            _sepDocumentionRepository = sepDocumentionRepository;
            _shipmentModeRepository = shipmentModeRepository;
            _customerRepository = customerRepository;
            _jobUpdateRepository = jobUpdateRepository;
            _shipmentStatusInfoRepository = shipmentStatusInfoRepository;
            _deliveryLocationRepository = deliveryLocationRepository;
        }

        private async Task<string> ResolveDeliveryAddressAsync(string? deliveryCode, string? customerId)
        {
            if (string.IsNullOrWhiteSpace(deliveryCode)) return "";
            var code = deliveryCode.Trim();
            if (_deliveryLocationRepository == null) return code;

            var loc = await _deliveryLocationRepository.All().AsNoTracking()
                .Where(x => x.DeliveryLocationCode == code || x.DeliveryCode == code)
                .Select(x => new { x.CustomerId, x.LocationAddress })
                .ToListAsync();

            var match = loc.FirstOrDefault(x => !string.IsNullOrWhiteSpace(customerId) && string.Equals(x.CustomerId?.Trim(), customerId.Trim(), StringComparison.OrdinalIgnoreCase))
                ?? loc.FirstOrDefault();

            return !string.IsNullOrWhiteSpace(match?.LocationAddress) ? match.LocationAddress.Trim() : code;
        }

        public async Task<SepPagedResult<JobDto>> GetJobsPagedAsync(
     int page,
     int pageSize,
     string? customerId,
     string? shipmentMode,
     DateTime? dateFrom,
     DateTime? dateTo,
     string? search)
        {
            try
            {
                // যেসব জব Delivered (04 / 07 / 12) হয়ে গেছে, তাদের JobNo বাদ দিন
                var completedJobNos = await _jobUpdateRepository.All().AsNoTracking()
                    .Where(e => e.UpdateStatus == "04" || e.UpdateStatus == "07" || e.UpdateStatus == "12"
                        || e.UpdateStatus == "Delivered" || e.UpdateStatus == "DELIVERY" || e.UpdateStatus == "GOODS DELIVERY")
                    .Select(e => e.JobNo)
                    .Distinct()
                    .ToListAsync();

                IQueryable<JobDto> query =
                    from d in _sepDocumentionRepository.All().AsNoTracking()
                    where !completedJobNos.Contains(d.JobNo)   // completed জব বাদ

                    join c in _customerRepository.All().AsNoTracking()
                        on d.CustomerId equals c.CustomerId into customers
                    from c in customers.DefaultIfEmpty()

                    join s in _shipmentModeRepository.All().AsNoTracking()
                        on d.ExpenseTypeId equals s.ExpenseTypeId into shipmentModes
                    from s in shipmentModes.DefaultIfEmpty()

                    select new JobDto
                    {
                        Id = (int)d.Tc,
                        JobNo = d.JobNo,
                        CustomerId = d.CustomerId,
                        CustomerName = c != null ? c.CustomerName : "",
                        ShipmentModeId = s != null ? s.ExpenseTypeId.ToString() : "",
                        ShipmentMode = s != null ? s.ExpenseType : "",
                        JobDate = d.Date,
                        DocReceivedDate = d.DocReceivedDate,
                        JobDateFormatted = d.Date.HasValue ?
                            (d.Date.Value.Day < 10 ? "0" + d.Date.Value.Day.ToString() : d.Date.Value.Day.ToString()) + "/" +
                            (d.Date.Value.Month < 10 ? "0" + d.Date.Value.Month.ToString() : d.Date.Value.Month.ToString()) + "/" +
                            d.Date.Value.Year.ToString()
                            : "",
                        DocReceivedDateFormatted = d.DocReceivedDate.HasValue ?
                            (d.DocReceivedDate.Value.Day < 10 ? "0" + d.DocReceivedDate.Value.Day.ToString() : d.DocReceivedDate.Value.Day.ToString()) + "/" +
                            (d.DocReceivedDate.Value.Month < 10 ? "0" + d.DocReceivedDate.Value.Month.ToString() : d.DocReceivedDate.Value.Month.ToString()) + "/" +
                            d.DocReceivedDate.Value.Year.ToString()
                            : "",
                        JobDateText = d.Date.HasValue ? d.Date.Value.ToString("dd/MM/yyyy") : "",
                        DocReceivedDateText = d.DocReceivedDate.HasValue ? d.DocReceivedDate.Value.ToString("dd/MM/yyyy") : ""
                    };

                var totalCount = await query.CountAsync();

                if (!string.IsNullOrWhiteSpace(customerId))
                    query = query.Where(x => x.CustomerId == customerId);

                if (!string.IsNullOrWhiteSpace(shipmentMode))
                    query = query.Where(x => x.ShipmentModeId == shipmentMode);

                if (dateFrom.HasValue)
                    query = query.Where(x => x.JobDate >= dateFrom.Value);

                if (dateTo.HasValue)
                {
                    var endDate = dateTo.Value.Date.AddDays(1);
                    query = query.Where(x => x.JobDate < endDate);
                }

                if (!string.IsNullOrWhiteSpace(search))
                {
                    search = search.Trim();
                    query = query.Where(x =>
                        x.JobNo.Contains(search) ||
                        x.CustomerId.Contains(search) ||
                        x.CustomerName.Contains(search) ||
                        x.ShipmentMode.Contains(search) ||
                        x.ShipmentModeId.Contains(search) ||
                        x.JobDateFormatted.Contains(search) ||
                        x.DocReceivedDateFormatted.Contains(search));
                }

                var filteredCount = await query.CountAsync();

                var data = await query
                    .OrderByDescending(x => x.Id)
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize)
                    .ToListAsync();

                return new SepPagedResult<JobDto>
                {
                    Data = data,
                    TotalRecords = totalCount,
                    FilteredRecords = filteredCount
                };
            }
            catch
            {
                return new SepPagedResult<JobDto>
                {
                    Data = new List<JobDto>(),
                    TotalRecords = 0,
                    FilteredRecords = 0
                };
            }
        }
        public async Task<JobDetailDto> GetJobDetailAsync(int id)
        {



            var query1 = await _sepDocumentionRepository.All().AsNoTracking()
             .Where(h => h.Tc == id)
             .Select(h => new JobDetailDto
             {
                 Id = (int)h.Tc,
                 JobNo = h.JobNo,
                 ShipmentMode = h.ExpenseTypeId,
                 ShipmentModeId = h.ExpenseTypeId,
                 IsCustomJobNo = h.IsCustomJobNo,
                 JobDate = h.Date.HasValue ? h.Date.Value.ToDateFormat() : "",
                 CustomerId = h.CustomerId,
                 CustomerName = h.CustomerId,
                 CustomerAddress = h.CustomerAddress,
                 CustomerDeliveryAddress = h.DeliveryLocationCode,
                 PortId = h.PortId,
                 DocsReceivedDate = h.DocReceivedDate.HasValue ? h.DocReceivedDate.Value.ToDateFormat() : "",
                 LcExpNo = h.ExpNo,
                 LcValue = h.Lcvalue,
                 LcDate = h.Lcdate.HasValue ? h.Lcdate.Value.ToDateFormat() : "",
                 IpEpNo = h.Ipno,
                 IpDate = h.Ipdate.HasValue ? h.Ipdate.Value.ToDateFormat() : "",
                 ImporterId = h.ImporterId,
                 InvoiceNo = h.InvoiceNo,
                 InvoiceDate = h.InvoiceDate.HasValue ? h.InvoiceDate.Value.ToDateFormat() : "",
                 BlNo = h.Beno,
                 BeNo = h.Beno,
                 BeDate = h.Bedate.HasValue ? h.Bedate.Value.ToDateFormat() : "",
                 BlDate = h.Bldate.HasValue ? h.Bldate.Value.ToDateFormat() : "",
                 ContainerNo = h.ContainerNo,
                 ContainerSize = h.ContainerSize,
                 LcaNo = h.Lcano,
                 DischargeDate = h.Dischargedate.HasValue ? h.Dischargedate.Value.ToDateFormat() : "",
                 MaterialDescription = h.MaterialDescription,
                 Quantity = h.Quntity1,
                 QuantityUnitId = h.Unit1,
                 Weight = h.Quntity2,
                 WeightUnitId = h.Unit2,
                 ForwarderId = h.NameOfFreightForwarder,
                 VesselRottNo = h.VesselRottNo,
                 Remarks = h.Remarks,
                 DocReceivedDate = h.DocReceivedDate.HasValue ? h.DocReceivedDate.Value.ToDateFormat() : "",
                 CreatedAt = h.Ldate,
                 UpdatedAt = h.ModifyDate ?? h.Ldate,
                 EtaDeliveryDate = h.Etactgport ?? h.Eta,
                 ActualDeliveryDate = h.Ata,
                 UnstuffingDate = h.UnStuffingLocationDate,
                 EtdDate = h.Etddate,
                 PlaceOfLoadingID = h.PlaceOfLoadingId,
                 ShedYardID = h.ShedYardId,
                 FreightChargeID = h.FreightCharge,
             })
             .FirstOrDefaultAsync();


            if (query1 == null)
                throw new Exception("Job not found");

            query1.CustomerDeliveryAddress = await ResolveDeliveryAddressAsync(query1.CustomerDeliveryAddress, query1.CustomerId);
            if (string.IsNullOrWhiteSpace(query1.CustomerAddress) && !string.IsNullOrWhiteSpace(query1.CustomerId))
            {
                query1.CustomerAddress = await _customerRepository.All().AsNoTracking()
                    .Where(c => c.CustomerId == query1.CustomerId)
                    .Select(c => c.CustomerAddress)
                    .FirstOrDefaultAsync() ?? "";
            }

            return query1;
        }
        public async Task<SepPagedResult<JobStatusDto>> GetJobStatusesPagedAsync(
     int page,
     int pageSize,
     string? search,
     string? customerCode,
     DateTime? fromDate,
     DateTime? toDate)
        {
            try
            {
                var query =
                    from c in _jobUpdateRepository.All().AsNoTracking()
                    join s in _sepDocumentionRepository.All().AsNoTracking()
                        on c.JobNo equals s.JobNo into sj
                    from s in sj.DefaultIfEmpty()
                    join sm in _shipmentStatusInfoRepository.All().AsNoTracking()
                        on c.UpdateStatus equals sm.ShipmentStatusId into shipmentStatuses
                    from sm in shipmentStatuses.DefaultIfEmpty()
                    select new
                    {
                        JobUpdate = c,
                        Document = s,
                        StatusInfo = sm
                    };

                var totalCount = await query.CountAsync();

                if (!string.IsNullOrWhiteSpace(customerCode))
                {
                    query = query.Where(x => x.Document.CustomerId == customerCode);
                }

                if (fromDate.HasValue)
                {
                    query = query.Where(x => x.JobUpdate.UpdateDateTime >= fromDate.Value);
                }

                if (toDate.HasValue)
                {
                    var endDate = toDate.Value.Date.AddDays(1);
                    query = query.Where(x => x.JobUpdate.UpdateDateTime < endDate);
                }

                if (!string.IsNullOrWhiteSpace(search))
                {
                    search = search.Trim().ToLower();

                    query = query.Where(x =>
                        x.JobUpdate.JobNo.ToLower().Contains(search) ||
                        x.JobUpdate.UpdateStatus.ToLower().Contains(search) ||
                        (x.JobUpdate.UpdateDateTime != null &&
                            (
                                (x.JobUpdate.UpdateDateTime.Value.Day < 10 ? "0" + x.JobUpdate.UpdateDateTime.Value.Day.ToString() : x.JobUpdate.UpdateDateTime.Value.Day.ToString()) + "/" +
                                (x.JobUpdate.UpdateDateTime.Value.Month < 10 ? "0" + x.JobUpdate.UpdateDateTime.Value.Month.ToString() : x.JobUpdate.UpdateDateTime.Value.Month.ToString()) + "/" +
                                x.JobUpdate.UpdateDateTime.Value.Year.ToString()
                            ).Contains(search)));
                }

                var filteredCount = await query.CountAsync();

                var rawData = await query
                    .OrderByDescending(x => x.JobUpdate.Tc)
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize)
                    .Select(x => new
                    {
                        x.JobUpdate.Tc,
                        x.JobUpdate.DailyJobUpdateEntryId,
                        x.JobUpdate.JobNo,
                        x.JobUpdate.UpdateStatus,
                        x.JobUpdate.UpdateDateTime,
                        StatusName = x.StatusInfo != null ? x.StatusInfo.ShipmentStatus : x.JobUpdate.UpdateStatus
                    })
                    .ToListAsync();

                var data = rawData.Select(x => new JobStatusDto
                {
                    Id = x.Tc,
                    JobUpdateCode = x.DailyJobUpdateEntryId,
                    Status = "Success",
                    JobNo = x.JobNo,
                    ShipmentStatus = MapStatusCodeToDisplayName(x.UpdateStatus, x.StatusName),
                    DateTime = x.UpdateDateTime,
                    DateTimeText = x.UpdateDateTime.HasValue ? x.UpdateDateTime.Value.ToDateTimeFormat() : ""
                }).ToList();

                return new SepPagedResult<JobStatusDto>
                {
                    Data = data,
                    TotalRecords = totalCount,
                    FilteredRecords = filteredCount
                };
            }
            catch
            {
                return new SepPagedResult<JobStatusDto>
                {
                    Data = new List<JobStatusDto>(),
                    TotalRecords = 0,
                    FilteredRecords = 0
                };
            }
        }
        public async Task<CommonReturnViewModel> UpdateJobs(ShipmentUpdateViewModel model, string? company)
        {
            await _sepDocumentionRepository.BeginTransactionAsync();

            try
            {
                var doucument = await _sepDocumentionRepository.All().FirstOrDefaultAsync(e => e.JobNo == model.JobNo);

                if (doucument == null)
                {
                    await _sepDocumentionRepository.RollbackTransactionAsync();
                    return new CommonReturnViewModel()
                    {
                        Success = false,
                        Message = "job Not found"
                    };
                }

                var statusMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    { "01", "Pending" },
                    { "02", "In Transit" },
                    { "03", "Customs Clearance" },
                    { "04", "Delivered" },
                    { "Pending", "Pending" },
                    { "In Transit", "In Transit" },
                    { "Customs Clearance", "Customs Clearance" },
                    { "Delivered", "Delivered" }
                };

                var normalizedCode = (model.ShipmentStatus ?? "").Trim();
                if (string.IsNullOrEmpty(normalizedCode))
                {
                    await _sepDocumentionRepository.RollbackTransactionAsync();
                    return new CommonReturnViewModel()
                    {
                        Success = false,
                        Message = "Shipment status is required."
                    };
                }

                string canonicalStatusName = statusMap.TryGetValue(normalizedCode, out var mappedName)
                    ? mappedName
                    : GCTL.Service.SepDocumentation.SepDocumentationService.NormalizeStatus(normalizedCode);

                // Normalize stored code for CF_DailyJobUpdateEntry (01..04)
                string storedStatusCode = canonicalStatusName switch
                {
                    "Pending" => "01",
                    "In Transit" => "02",
                    "Customs Clearance" => "03",
                    "Delivered" => "04",
                    _ => normalizedCode
                };

                if (model.ETADeliveryDate.HasValue) doucument.Eta = model.ETADeliveryDate;
                if (model.ActualDeliveryDate.HasValue) doucument.Ata = model.ActualDeliveryDate;
                if (model.UnstuffingDate.HasValue) doucument.UnStuffingLocationDate = model.UnstuffingDate;
                if (model.ETDDate.HasValue) doucument.Etddate = model.ETDDate;
                if (!string.IsNullOrWhiteSpace(model.PlaceOfLoadingID)) doucument.PlaceOfLoadingId = model.PlaceOfLoadingID;
                if (!string.IsNullOrWhiteSpace(model.ShedYardID)) doucument.ShedYardId = model.ShedYardID;
                if (!string.IsNullOrWhiteSpace(model.FreightChargeID)) doucument.FreightCharge = model.FreightChargeID;

                // Sync status back to Sep_Documentation so Documentation/Job Entry dashboard & grid stay in sync
                doucument.ShipmentStatus = canonicalStatusName;
                DateTime updateDateTime = CombineDateAndTime(model.Date, model.Time);
                if (canonicalStatusName == "Delivered" && !doucument.DateOfClearence.HasValue)
                {
                    doucument.DateOfClearence = updateDateTime.Date;
                }
                doucument.ModifyDate = DateTime.Now;
                await _sepDocumentionRepository.UpdateAsync(doucument);

                if (model.AutoId > 0)
                {
                    var prevData = await _jobUpdateRepository.All().FirstOrDefaultAsync(e => e.Tc == model.AutoId);

                    if (prevData != null)
                    {
                        prevData.UpdateStatus = storedStatusCode;
                        prevData.UpdateDateTime = updateDateTime;
                        prevData.UpdateRemarks = model.UpdateRemarks;
                        prevData.ModifyDate = DateTime.Now;
                        prevData.Lip = model.Lip;
                        prevData.Lmac = model.Lmac;
                        prevData.EmployeeId = model.Luser ?? "";
                        prevData.Luser = model.Luser;

                        await _jobUpdateRepository.UpdateAsync(prevData);
                    }
                }
                else
                {
                    var updateDoc = new CfDailyJobUpdateEntry()
                    {
                        JobNo = model.JobNo,
                        DailyJobUpdateEntryId = await GetLastJobEntryCode(),
                        UpdateStatus = storedStatusCode,
                        UpdateDateTime = updateDateTime,
                        Ldate = DateTime.Now,
                        Lip = model.Lip,
                        Lmac = model.Lmac,
                        EmployeeId = model.Luser ?? "",
                        Luser = model.Luser,
                        CompanyCode = company ?? "001",
                        UpdateRemarks = model.UpdateRemarks
                    };

                    await _jobUpdateRepository.AddAsync(updateDoc);
                }

                await _sepDocumentionRepository.CommitTransactionAsync();

                return new CommonReturnViewModel()
                {
                    Success = true,
                    Message = "Update Success",
                    Data = doucument.JobNo
                };
            }
            catch (Exception ex)
            {
                await _sepDocumentionRepository.RollbackTransactionAsync();
                return new CommonReturnViewModel()
                {
                    Success = false,
                    Message = "Something went wrong: " + ex.Message
                };
            }
        }

        // Helper method to combine Date and Time
        private DateTime CombineDateAndTime(DateTime? date, TimeOnly? time)
        {
            if (date == null)
                date = DateTime.Now.Date;

            if (time == null)
                return date.Value.Date;

            return date.Value.Date.Add(time.Value.ToTimeSpan());
        }

        private async Task<string> GetLastJobEntryCode()
        {
            var lastCode = await _jobUpdateRepository.All().AsNoTracking()
                .Select(e => new { e.Tc, e.DailyJobUpdateEntryId })
                .OrderByDescending(e => e.Tc)
                .FirstOrDefaultAsync();

            if (lastCode == null || !int.TryParse(lastCode.DailyJobUpdateEntryId, out int numericCode))
            {
                return "00000001";
            }

            numericCode++;
            return numericCode.ToString("D8");
        }

        private static string MapStatusCodeToDisplayName(string? code, string? dbStatusName)
        {
            if (string.IsNullOrWhiteSpace(code)) return "Pending";
            var s = code.Trim();
            return s switch
            {
                "01" => "Pending (Doc Received)",
                "02" => "In Transit",
                "03" => "Customs Clearance",
                "04" => "Delivered",
                "05" or "06" => "Customs Clearance",
                "07" or "12" => "Delivered",
                _ => !string.IsNullOrWhiteSpace(dbStatusName) && !dbStatusName.Equals("tryrtyrt", StringComparison.OrdinalIgnoreCase) && !dbStatusName.Equals("ghfgh", StringComparison.OrdinalIgnoreCase) && !dbStatusName.Equals("halim", StringComparison.OrdinalIgnoreCase)
                    ? dbStatusName
                    : GCTL.Service.SepDocumentation.SepDocumentationService.NormalizeStatus(s)
            };
        }

        public async Task<JobDetailDto> GetJobTopDetailsAsync(string jobNo)
        {
            var query1 = await _sepDocumentionRepository.All().AsNoTracking()
            .Where(h => h.JobNo == jobNo)
            .Select(h => new JobDetailDto
            {
                Id = (int)h.Tc,
                JobNo = h.JobNo,
                ShipmentMode = h.ExpenseTypeId,
                ShipmentModeId = h.ExpenseTypeId,
                IsCustomJobNo = h.IsCustomJobNo,
                JobDate = h.Date.HasValue ? h.Date.Value.ToDateFormat() : "",
                CustomerId = h.CustomerId,
                CustomerAddress = h.CustomerAddress,
                LcDate = h.Lcdate.HasValue ? h.Lcdate.Value.ToDateFormat() : "",
                CustomerDeliveryAddress = h.DeliveryLocationCode,
                PortId = h.PortId,
                DocsReceivedDate = h.DocReceivedDate.HasValue ? h.DocReceivedDate.Value.ToDateFormat() : "",
                LcExpNo = h.ExpNo,
                LcValue = h.Lcvalue,
                IpEpNo = h.Ipno,
                IpDate = h.Ipdate.HasValue ? h.Ipdate.Value.ToDateFormat() : "",
                ImporterId = h.ImporterId,
                InvoiceNo = h.InvoiceNo,
                InvoiceDate = h.InvoiceDate.HasValue ? h.InvoiceDate.Value.ToDateFormat() : "",
                BlNo = h.Beno,
                BeNo = h.Beno,
                BeDate = h.Bedate.HasValue ? h.Bedate.Value.ToDateFormat() : "",
                BlDate = h.Bldate.HasValue ? h.Bldate.Value.ToDateFormat() : "",
                ContainerNo = h.ContainerNo,
                ContainerSize = h.ContainerSize,
                LcaNo = h.Lcano,
                DischargeDate = h.Dischargedate.HasValue ? h.Dischargedate.Value.ToDateFormat() : "",
                MaterialDescription = h.MaterialDescription,
                Quantity = h.Quntity1,
                QuantityUnitId = h.Unit1,
                Weight = h.Quntity2,
                WeightUnitId = h.Unit2,
                ForwarderId = h.NameOfFreightForwarder,
                VesselRottNo = h.VesselRottNo,
                Remarks = h.Remarks,
                DocReceivedDate = h.DocReceivedDate.HasValue ? h.DocReceivedDate.Value.ToDateFormat() : ""
            })
            .FirstOrDefaultAsync();

            if (query1 == null)
                throw new Exception("Job not found");

            query1.CustomerDeliveryAddress = await ResolveDeliveryAddressAsync(query1.CustomerDeliveryAddress, query1.CustomerId);
            if (string.IsNullOrWhiteSpace(query1.CustomerAddress) && !string.IsNullOrWhiteSpace(query1.CustomerId))
            {
                query1.CustomerAddress = await _customerRepository.All().AsNoTracking()
                    .Where(c => c.CustomerId == query1.CustomerId)
                    .Select(c => c.CustomerAddress)
                    .FirstOrDefaultAsync() ?? "";
            }

            return query1;
        }

        public async Task<ShipmentUpdateViewModel> GetJobBottomDetailsAsync(string jobNo, decimal id)
        {
            var status = await _jobUpdateRepository.All().AsNoTracking().Where(e => e.Tc == id).FirstOrDefaultAsync();

            var doc = await _sepDocumentionRepository.All().AsNoTracking().Where(e => e.JobNo == jobNo).FirstOrDefaultAsync();
            if (doc == null) return new ShipmentUpdateViewModel();

            string statusCode = status?.UpdateStatus ?? "";
            if (!string.IsNullOrWhiteSpace(statusCode))
            {
                var norm = GCTL.Service.SepDocumentation.SepDocumentationService.NormalizeStatus(statusCode);
                statusCode = norm switch
                {
                    "Pending" => "01",
                    "In Transit" => "02",
                    "Customs Clearance" => "03",
                    "Delivered" => "04",
                    _ => statusCode
                };
            }

            return new ShipmentUpdateViewModel
            {
                JobNo = doc.JobNo,
                ETADeliveryDate = doc.Etactgport ?? doc.Eta,
                ActualDeliveryDate = doc.Ata,
                UnstuffingDate = doc.UnStuffingLocationDate,
                ETDDate = doc.Etddate,
                PlaceOfLoadingID = doc.PlaceOfLoadingId,
                ShedYardID = doc.ShedYardId,
                FreightChargeID = doc.FreightCharge,
                ShipmentStatus = statusCode,
                AutoId = status?.Tc ?? 0m,
                Ldate = status?.Ldate,
                ModifyDate = status?.ModifyDate,
                Date = status?.UpdateDateTime?.Date,
                Time = status?.UpdateDateTime.HasValue == true ? TimeOnly.FromDateTime(status.UpdateDateTime.Value) : null,
                UpdateRemarks = status?.UpdateRemarks
            };
        }


        public async Task<CommonReturnViewModel> DeleteJobs(List<decimal> ids)
        {
            await _jobUpdateRepository.BeginTransactionAsync();
            try
            {
                if (ids == null || ids.Count == 0)
                {
                    return new CommonReturnViewModel
                    {
                        Success = false,
                        Message = "No records selected for deletion"
                    };
                }

                var recordsToDelete = await _jobUpdateRepository.All()
                    .Where(e => ids.Contains(e.Tc))
                    .ToListAsync();

                if (recordsToDelete.Count == 0)
                {
                    await _jobUpdateRepository.RollbackTransactionAsync();
                    return new CommonReturnViewModel
                    {
                        Success = false,
                        Message = "No records found to delete"
                    };
                }

                // প্রতিটি Job এর জন্য শেষ status ID বের করো
                var jobGroups = recordsToDelete.GroupBy(r => r.JobNo);

                foreach (var jobGroup in jobGroups)
                {
                    var jobNo = jobGroup.Key;

                    // এই job এর সব statuses (delete এবং non-delete দুটোই)
                    var allStatusesForJob = await _jobUpdateRepository.All()
                        .Where(e => e.JobNo == jobNo)
                        .Select(e => new { e.Tc, e.UpdateStatus })
                        .ToListAsync();

                    // সর্বোচ্চ status ID বের করো
                    var maxStatusId = allStatusesForJob
                        .Where(s => int.TryParse(s.UpdateStatus, out _))
                        .Select(s => int.Parse(s.UpdateStatus))
                        .DefaultIfEmpty(0)
                        .Max();

                    // যে statuses delete করতে চাচ্ছো
                    var statusesToDelete = jobGroup
                        .Select(r => new { r.Tc, r.UpdateStatus })
                        .ToList();

                    // যে statuses delete হবে না
                    var statusesNotDeleting = allStatusesForJob
                        .Where(s => !statusesToDelete.Any(std => std.Tc == s.Tc))
                        .Select(s => new { s.Tc, s.UpdateStatus })
                        .ToList();

                    // শেষের statuses (last status থেকে শুরু করে যেগুলো consecutive)
                    var lastStatuses = new List<decimal>();
                    for (int i = maxStatusId; i >= 1; i--)
                    {
                        var statusAtLevel = allStatusesForJob
                            .FirstOrDefault(s => s.UpdateStatus == i.ToString("D2"));

                        if (statusAtLevel == null)
                            break; // gap পেলে থেমে যাও

                        lastStatuses.Add(statusAtLevel.Tc);
                    }

                    // যদি delete করতে যাওয়া records শেষের statuses না হয়, তাহলে error
                    var invalidDeletes = statusesToDelete
                        .Where(std => !lastStatuses.Contains(std.Tc))
                        .ToList();

                    if (invalidDeletes.Any())
                    {
                        await _jobUpdateRepository.RollbackTransactionAsync();
                        return new CommonReturnViewModel
                        {
                            Success = false,
                            Message = $"Job {jobNo}: You can only delete from the last status backwards. Cannot skip middle statuses."
                        };
                    }

                    // প্রথম status (01) delete হচ্ছে কিনা check করো
                    var firstStatusDelete = statusesToDelete
                        .FirstOrDefault(s => s.UpdateStatus == "01");

                    if (firstStatusDelete != null)
                    {
                        var firstStatusCount = allStatusesForJob
                            .Where(s => s.UpdateStatus == "01")
                            .Count();

                        var firstStatusDeleteCount = statusesToDelete
                            .Where(s => s.UpdateStatus == "01")
                            .Count();

                        if (firstStatusCount == firstStatusDeleteCount)
                        {
                            await _jobUpdateRepository.RollbackTransactionAsync();
                            return new CommonReturnViewModel
                            {
                                Success = false,
                                Message = $"Job {jobNo}: Cannot delete the first status '01 - Document Received'. At least one status must remain."
                            };
                        }
                    }
                }

                // সব validation pass হলে delete করো
                foreach (var record in recordsToDelete)
                {
                    await _jobUpdateRepository.DeleteAsync(record);
                }

                await _jobUpdateRepository.CommitTransactionAsync();

                return new CommonReturnViewModel
                {
                    Success = true,
                    Message = $"{recordsToDelete.Count} record(s) deleted successfully"
                };
            }
            catch (Exception ex)
            {
                await _jobUpdateRepository.RollbackTransactionAsync();
                return new CommonReturnViewModel
                {
                    Success = false,
                    Message = "Error occurred while deleting records: " + ex.Message
                };
            }
        }
        public async Task<List<TimelineStepDto>> GetJobTimelineAsync(string jobNo)
        {
            if (string.IsNullOrWhiteSpace(jobNo))
                return new List<TimelineStepDto>();

            var doc = await _sepDocumentionRepository.All().AsNoTracking()
                .FirstOrDefaultAsync(e => e.JobNo == jobNo);

            var jobUpdates = await _jobUpdateRepository.All().AsNoTracking()
                .Where(e => e.JobNo == jobNo)
                .OrderByDescending(e => e.UpdateDateTime ?? e.Ldate)
                .Select(e => new { e.UpdateStatus, e.UpdateDateTime, e.Ldate })
                .ToListAsync();

            // Map each daily update record to canonical stage (1..4)
            var stageDates = new Dictionary<int, DateTime?>();
            int maxUpdateStage = 0;

            foreach (var u in jobUpdates)
            {
                var raw = (u.UpdateStatus ?? "").Trim();
                int stage = raw switch
                {
                    "01" => 1,
                    "02" => 2,
                    "03" => 3,
                    "04" => 4,
                    "05" or "06" => 3,
                    "07" or "12" => 4,
                    _ => GCTL.Service.SepDocumentation.SepDocumentationService.NormalizeStatus(raw) switch
                    {
                        "In Transit" => 2,
                        "Customs Clearance" => 3,
                        "Delivered" => 4,
                        _ => 1
                    }
                };
                if (stage > maxUpdateStage) maxUpdateStage = stage;
                if (!stageDates.ContainsKey(stage))
                    stageDates[stage] = u.UpdateDateTime ?? u.Ldate;
            }

            // Also resolve stage from Sep_Documentation (status + milestone dates)
            int docStage = 1;
            if (doc != null)
            {
                var resolved = GCTL.Service.SepDocumentation.SepDocumentationService.ResolveJobStatus(
                    doc.ShipmentStatus,
                    doc.DateOfClearence,
                    doc.CargoHandoverDate,
                    doc.Beno,
                    doc.Dischargedate,
                    doc.Ata,
                    doc.Eta,
                    doc.Etactgport,
                    doc.Etddate);

                docStage = resolved switch
                {
                    "Delivered" => 4,
                    "Customs Clearance" => 3,
                    "In Transit" => 2,
                    _ => 1
                };
            }

            int currentStage = Math.Max(maxUpdateStage, docStage);

            DateTime? GetStageDate(int stage)
            {
                if (stageDates.TryGetValue(stage, out var dt) && dt.HasValue)
                    return dt;
                if (doc == null) return null;
                return stage switch
                {
                    1 => doc.DocReceivedDate ?? doc.Date,
                    2 => doc.Etddate ?? doc.Etactgport ?? doc.Eta,
                    3 => doc.Bedate ?? doc.Dischargedate ?? doc.Ata ?? doc.UnStuffingLocationDate,
                    4 => doc.DateOfClearence ?? doc.CargoHandoverDate,
                    _ => null
                };
            }

            var steps = new (string Id, int Stage, string Title)[]
            {
                ("01", 1, "Pending / Doc Received"),
                ("02", 2, "In Transit"),
                ("03", 3, "Customs Clearance"),
                ("04", 4, "Delivered")
            };

            var timeline = new List<TimelineStepDto>();
            foreach (var s in steps)
            {
                string state;
                if (currentStage == 4)
                    state = "completed";
                else if (s.Stage < currentStage)
                    state = "completed";
                else if (s.Stage == currentStage)
                    state = "active";
                else
                    state = "pending";

                var dt = GetStageDate(s.Stage);
                timeline.Add(new TimelineStepDto
                {
                    StepId = s.Id,
                    Title = s.Title,
                    State = state,
                    DateText = dt.HasValue ? dt.Value.ToString("dd MMM, yyyy") : null
                });
            }

            return timeline;
        }
    }
}
