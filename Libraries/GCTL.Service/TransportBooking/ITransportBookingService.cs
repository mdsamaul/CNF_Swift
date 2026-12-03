using GCTL.Core.ViewModels.TransportBooking;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace GCTL.Service.TransportBooking
{
    public interface ITransportBookingService
    {
        Task<TransportBookingDashboardDto> GetDashboardStatsAsync();

        Task<PagedResult<TransportBookingJobListDto>> GetJobsPagedAsync(
            int page,
            int pageSize,
            string? customerId,
            string? serviceTypeId,
            DateTime? dateFrom,
            DateTime? dateTo,
            string? search,
            string? sortColumn,
            string? sortDir);

        Task<TransportBookingJobDetailDto?> GetJobDetailsAsync(string jobNo);

        Task<string> GetNextBookingNoAsync();

        Task<List<TransportBookingDetailItemDto>> GetTempDetailsAsync(string employeeId, bool isEdit);

        Task<(bool Success, string Message, TransportBookingDetailItemDto? Item)> AddTempDetailAsync(
            TransportBookingDetailItemDto dto,
            string userId,
            string companyCode,
            string employeeId,
            string ip,
            string mac,
            bool isEdit);

        Task<(bool Success, string Message)> UpdateTempDetailAsync(
            decimal tc,
            TransportBookingDetailItemDto dto,
            string userId,
            bool isEdit);

        Task<(bool Success, string Message)> DeleteTempDetailAsync(decimal tc, bool isEdit);

        Task ClearTempDetailsAsync(string employeeId, bool isEdit);

        Task<(bool Success, string Message, string? BookingId)> SaveBookingAsync(
            TransportBookingSaveRequest req,
            string userId,
            string companyCode,
            string employeeId,
            string ip,
            string mac);

        Task<TransportBookingMasterDto?> GetBookingByIdAsync(string bookingId, string employeeId);

        Task<(bool Success, string Message)> DeleteBookingsAsync(List<string> bookingIds);

        Task<PagedResult<TransportBookingListDto>> GetBookingsPagedAsync(
            int page,
            int pageSize,
            string? search,
            string? sortColumn,
            string? sortDir);

        Task<List<object>> GetVehiclesAsync(string? vehicleTypeId, string? vendorId, string? ownHire);

        Task<List<object>> GetVendorBranchesAsync(string? vendorId);
    }
}
