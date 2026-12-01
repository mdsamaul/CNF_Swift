using System.Globalization;
using GCTL.Core.Data;
using GCTL.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace GCTL.Service.OFServices
{
    internal static class OFRApprovalQueryHelper
    {
        private static readonly string[] DateFormats = { "dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd", "d-M-yyyy", "dd-MM-yyyy" };

        public static string[] SplitCsv(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return Array.Empty<string>();
            return value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }

        public static (DateTime? From, DateTime? ToEnd) ParseDateRange(string? dateFrom, string? dateTo)
        {
            DateTime? from = null;
            DateTime? toEnd = null;

            if (!string.IsNullOrWhiteSpace(dateFrom) &&
                DateTime.TryParseExact(dateFrom.Trim(), DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedFrom))
            {
                from = parsedFrom.Date;
            }

            if (!string.IsNullOrWhiteSpace(dateTo) &&
                DateTime.TryParseExact(dateTo.Trim(), DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedTo))
            {
                toEnd = parsedTo.Date.AddDays(1);
            }

            return (from, toEnd);
        }

        public static string FormatYesNo(string? val)
        {
            if (string.IsNullOrWhiteSpace(val)) return "No";
            var v = val.Trim().ToUpperInvariant();
            return (v == "Y" || v == "1" || v == "YES" || v == "TRUE") ? "Yes" : "No";
        }

        public static async Task<(string? QtyUnit, string? WeightUnit)> ResolveUnitNamesAsync(
            IRepository<RmgProdDefUnitType>? unitRepo,
            string? qtyUnitId,
            string? weightUnitId)
        {
            if (unitRepo == null) return (qtyUnitId, weightUnitId);
            var ids = new[] { qtyUnitId, weightUnitId }.Where(u => !string.IsNullOrWhiteSpace(u)).Distinct().ToList();
            if (!ids.Any()) return (qtyUnitId, weightUnitId);

            var unitMap = await unitRepo.All().AsNoTracking()
                .Where(u => ids.Contains(u.UnitTypId))
                .ToDictionaryAsync(u => u.UnitTypId, u => u.ShortName ?? u.UnitTypeName ?? u.UnitTypId);

            var q = !string.IsNullOrWhiteSpace(qtyUnitId) && unitMap.TryGetValue(qtyUnitId, out var qName) ? qName : qtyUnitId;
            var w = !string.IsNullOrWhiteSpace(weightUnitId) && unitMap.TryGetValue(weightUnitId, out var wName) ? wName : weightUnitId;
            return (q, w);
        }
    }
}
