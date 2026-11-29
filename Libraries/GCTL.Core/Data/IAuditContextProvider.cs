using System;

namespace GCTL.Core.Data;

public class AuditContext
{
    public string User { get; set; } = string.Empty;
    public string Ip { get; set; } = string.Empty;
    public string Mac { get; set; } = string.Empty;
    public string CompanyCode { get; set; } = string.Empty;
    public string EmployeeId { get; set; } = string.Empty;
    public DateTime Date { get; set; } = DateTime.Now;
}

public interface IAuditContextProvider
{
    AuditContext GetCurrentAuditContext();
}

