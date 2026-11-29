using System;
using System.Collections.Generic;

namespace GCTL.Core.ViewModels.UserLogs
{
    public class UserLogVM
    {
        public int? UserLogId { get; set; }
        public string UserName { get; set; } = string.Empty;
        public DateTime? LoginTime { get; set; }
        public DateTime? LogoutTime { get; set; }
        public string? Ip { get; set; }
        public string? Mac { get; set; }
        public string? WorkStation { get; set; }
    }

    public class PagedClassVM
    {
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 100;
        public string? Search { get; set; }
    }

    public class UsersResultDto<T>
    {
        public List<T> Items { get; set; } = new();
        public bool More { get; set; }
    }
}

