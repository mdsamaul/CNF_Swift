using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace GCTL.Data.Repositories;

/// <summary>
/// Central registry of known alternate foreign key column names across loosely-coupled tables.
/// Allows database-first models to have alternate column aliases without requiring entity attributes.
/// </summary>
public static class ReferenceColumnRegistry
{
    private static readonly ConcurrentDictionary<string, List<string>> _registry =
        new(StringComparer.OrdinalIgnoreCase);

    static ReferenceColumnRegistry()
    {
        // Common defaults across the application
        //Register("SalesDefBankBranchInfo", "BankBranchId", "BankBranchName", "Branch");
        //Register("Core_SalesDefBankBranchInfo", "BankBranchId", "BankBranchName", "Branch");

        //Register("SalesDefBankInfo", "BankId", "BankName", "Bank");
        //Register("Core_SalesDefBankInfo", "BankId", "BankName", "Bank");

        Register("BloodGroup", "BloodGroupId", "BloodGroup");
        Register("Core_BloodGroup", "BloodGroupId", "BloodGroup");

        Register("Religion", "ReligionId", "Religion");
        Register("Core_Religion", "ReligionId", "Religion");
    }

    public static void Register(string tableName, params string[] alternateColumns)
    {
        if (string.IsNullOrWhiteSpace(tableName) || alternateColumns == null || alternateColumns.Length == 0)
            return;

        _registry.AddOrUpdate(
            tableName,
            _ => new List<string>(alternateColumns),
            (_, existing) =>
            {
                var merged = new HashSet<string>(existing, StringComparer.OrdinalIgnoreCase);
                foreach (var col in alternateColumns) merged.Add(col);
                return new List<string>(merged);
            });
    }

    public static List<string> GetAlternateColumns(string tableName)
    {
        if (string.IsNullOrWhiteSpace(tableName))
            return new List<string>();

        return _registry.TryGetValue(tableName, out var list)
            ? new List<string>(list)
            : new List<string>();
    }
}

