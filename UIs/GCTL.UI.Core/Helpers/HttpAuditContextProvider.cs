using GCTL.Core.Data;
using Microsoft.AspNetCore.Http;
using System;
using System.Security.Claims;

namespace GCTL.UI.Core.Helpers;

public class HttpAuditContextProvider : IAuditContextProvider
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public HttpAuditContextProvider(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public AuditContext GetCurrentAuditContext()
    {
        var context = _httpContextAccessor.HttpContext;
        if (context == null)
        {
            return new AuditContext
            {
                Ip = NetworkHelper.GetLocalIP(),
                Mac = NetworkHelper.GetLocalMac(),
                Date = DateTime.Now
            };
        }

        var ip = NetworkHelper.GetClientIP(context);
        var mac = NetworkHelper.GetClientMac(context, ip);
        var user = context.User?.Identity?.Name ?? string.Empty;
        var companyCode = context.User?.FindFirst("CompanyCode")?.Value ?? string.Empty;
        var employeeId = context.User?.FindFirst("EmployeeId")?.Value ?? string.Empty;

        return new AuditContext
        {
            User = user,
            Ip = ip,
            Mac = mac,
            CompanyCode = companyCode,
            EmployeeId = employeeId,
            Date = DateTime.Now
        };
    }
}

