using GCTL.Core.Data;
using GCTL.Core.ViewModels.Common;
using GCTL.Core.ViewModels.UserLogs;
using GCTL.Data.Models;
using GCTL.Service.Common;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace GCTL.Service.UserLogs
{
    public class UserLogPageService : AppService<CoreUserLog>, IUserLogPageService
    {
        private readonly IRepository<CoreUserLog> repo;
        private readonly IRepository<CoreAccessCode> accessCodeRepo;
        private readonly IRepository<CoreUserInfo> userInfo;

        public UserLogPageService(
            IRepository<CoreUserLog> repo,
            IRepository<CoreAccessCode> accessCodeRepo,
            IRepository<CoreUserInfo> userInfo) : base(repo)
        {
            this.repo = repo;
            this.accessCodeRepo = accessCodeRepo;
            this.userInfo = userInfo;
        }

        public async Task<(List<UserLogVM> Data, int TotalRecords, int FilterRecords)> GetPaginatedDataAsync(
            string searchValue, int page, int pageSize, string sortColumn, string sortDirection, List<string>? employeeIds = null)
        {
            try
            {
                var query = from u in repo.All().AsNoTracking()
                            select new UserLogVM
                            {
                                UserLogId = u.UlogId,
                                UserName = u.Username,
                                LoginTime = u.LoginDate,
                                LogoutTime = u.LogoutDate,
                                Ip = u.Lip,
                                Mac = u.Lmac ?? u.Lmip,
                                WorkStation = u.WorkStation
                            };

                var totalRecords = await query.CountAsync();

                if (employeeIds != null && employeeIds.Any(x => !string.IsNullOrWhiteSpace(x)))
                {
                    query = query.Where(x => employeeIds.Contains(x.UserName));
                }

                if (!string.IsNullOrWhiteSpace(searchValue))
                {
                    query = query.Where(d =>
                        (d.UserName != null && d.UserName.Contains(searchValue)) ||
                        (d.Ip != null && d.Ip.Contains(searchValue)) ||
                        (d.Mac != null && d.Mac.Contains(searchValue)) ||
                        (d.WorkStation != null && d.WorkStation.Contains(searchValue)));
                }

                if (!string.IsNullOrWhiteSpace(sortColumn) && !string.IsNullOrWhiteSpace(sortDirection))
                {
                    query = sortColumn.ToLower() switch
                    {
                        "userlogid" => sortDirection.ToLower() == "asc" ? query.OrderBy(a => a.UserLogId) : query.OrderByDescending(a => a.UserLogId),
                        "username" => sortDirection.ToLower() == "asc" ? query.OrderBy(a => a.UserName) : query.OrderByDescending(a => a.UserName),
                        "logintime" => sortDirection.ToLower() == "asc" ? query.OrderBy(a => a.LoginTime) : query.OrderByDescending(a => a.LoginTime),
                        "logouttime" => sortDirection.ToLower() == "asc" ? query.OrderBy(a => a.LogoutTime) : query.OrderByDescending(a => a.LogoutTime),
                        "ip" => sortDirection.ToLower() == "asc" ? query.OrderBy(a => a.Ip) : query.OrderByDescending(a => a.Ip),
                        "mac" => sortDirection.ToLower() == "asc" ? query.OrderBy(a => a.Mac) : query.OrderByDescending(a => a.Mac),
                        "workstation" => sortDirection.ToLower() == "asc" ? query.OrderBy(a => a.WorkStation) : query.OrderByDescending(a => a.WorkStation),
                        _ => query.OrderByDescending(a => a.UserLogId)
                    };
                }
                else
                {
                    query = query.OrderByDescending(a => a.UserLogId);
                }

                var filterRecords = await query.CountAsync();

                var data = pageSize < 0
                    ? await query.ToListAsync()
                    : await query.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();

                return (data, totalRecords, filterRecords);
            }
            catch (Exception)
            {
                throw;
            }
        }

        public async Task<List<CommonSelectModel>> GetUserDropdown()
        {
            return await userInfo.All().AsNoTracking()
                .Where(u => !string.IsNullOrEmpty(u.Username))
                .Select(u => new CommonSelectModel
                {
                    Code = u.Username,
                    Name = u.Username
                })
                .Distinct()
                .ToListAsync();
        }

        public async Task<(List<CommonSelectModel> Data, bool HasMore)> GetUserDropdown(string search, int page, int pageSize = 20)
        {
            var query = userInfo.All().AsNoTracking()
                .Where(u => !string.IsNullOrEmpty(u.Username) && (string.IsNullOrEmpty(search) || u.Username.Contains(search)))
                .Select(u => new CommonSelectModel { Code = u.Username, Name = u.Username })
                .Distinct();

            var data = await query
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            var totalCount = await query.CountAsync();
            bool hasMore = page * pageSize < totalCount;

            return (data, hasMore);
        }

        public async Task<bool> PagePermissionAsync(string accessCode)
        {
            if (string.IsNullOrEmpty(accessCode)) return true;
            return await accessCodeRepo.All().AnyAsync(x => x.AccessCodeId == accessCode && x.Title == "User Logs" && x.TitleCheck);
        }

        public async Task<UsersResultDto<CommonSelectModel>> GetUsersAsync(PagedClassVM req)
        {
            var page = req.Page > 0 ? req.Page : 1;
            var pageSize = req.PageSize > 0 ? req.PageSize : 100;

            var query = userInfo.All().AsNoTracking()
                .Where(x => !string.IsNullOrEmpty(x.Username) &&
                            (string.IsNullOrEmpty(req.Search) || x.Username.Contains(req.Search)))
                .Select(x => new CommonSelectModel
                {
                    Code = x.Username,
                    Name = x.Username
                })
                .Distinct()
                .OrderBy(x => x.Name);

            var totalCount = await query.CountAsync();

            var items = await query
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return new UsersResultDto<CommonSelectModel>
            {
                Items = items,
                More = totalCount > page * pageSize
            };
        }
    }
}

