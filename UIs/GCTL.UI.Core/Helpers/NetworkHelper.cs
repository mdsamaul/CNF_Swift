using System;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;

namespace GCTL.UI.Core.Helpers
{
    public static class NetworkHelper
    {
        public static string GetLocalIP()
        {
            try
            {
                var networkInterfaces = NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                                n.NetworkInterfaceType != NetworkInterfaceType.Loopback);

                foreach (var networkInterface in networkInterfaces)
                {
                    var properties = networkInterface.GetIPProperties();
                    var ipv4Address = properties.UnicastAddresses
                        .FirstOrDefault(ip => ip.Address.AddressFamily == AddressFamily.InterNetwork &&
                                              !IPAddress.IsLoopback(ip.Address));

                    if (ipv4Address != null)
                    {
                        return ipv4Address.Address.ToString();
                    }
                }
            }
            catch
            {
            }

            return "127.0.0.1";
        }

        public static string GetLocalMac()
        {
            try
            {
                var networkInterfaces = NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                                n.NetworkInterfaceType != NetworkInterfaceType.Loopback);

                foreach (var networkInterface in networkInterfaces)
                {
                    var mac = networkInterface.GetPhysicalAddress()?.ToString();
                    if (!string.IsNullOrEmpty(mac))
                    {
                        return mac.Replace("-", "").Replace(":", "").ToUpperInvariant();
                    }
                }
            }
            catch
            {
            }

            return string.Empty;
        }

        public static string GetClientIP(HttpContext? context)
        {
            if (context == null) return GetLocalIP();

            try
            {
                // 1. Check forwarded headers (reverse proxy / load balancer / IIS)
                var forwardedHeader = context.Request.Headers["X-Forwarded-For"].FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(forwardedHeader))
                {
                    var firstIp = forwardedHeader.Split(',')[0].Trim();
                    if (!string.IsNullOrWhiteSpace(firstIp) && !IsLoopback(firstIp))
                    {
                        return firstIp;
                    }
                }

                var realIpHeader = context.Request.Headers["X-Real-IP"].FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(realIpHeader) && !IsLoopback(realIpHeader))
                {
                    return realIpHeader.Trim();
                }

                // 2. Direct remote IP
                var remoteIp = context.Connection.RemoteIpAddress;
                if (remoteIp != null)
                {
                    if (remoteIp.IsIPv4MappedToIPv6)
                    {
                        remoteIp = remoteIp.MapToIPv4();
                    }

                    if (!IPAddress.IsLoopback(remoteIp) && remoteIp.ToString() != "::1")
                    {
                        return remoteIp.ToString();
                    }
                }
            }
            catch
            {
            }

            // Fallback for local dev/loopback to active machine IP
            return GetLocalIP();
        }

        public static string GetClientMac(HttpContext? context, string? ip = null)
        {
            if (string.IsNullOrWhiteSpace(ip) && context != null)
            {
                ip = GetClientIP(context);
            }

            // If localhost, loopback, or matches local machine IP, return local network adapter MAC without delimiters
            if (string.IsNullOrWhiteSpace(ip) || IsLoopback(ip) || ip == GetLocalIP())
            {
                return GetLocalMac();
            }

            // For remote LAN client, attempt ARP resolution
            try
            {
                using (var ping = new Ping())
                {
                    ping.Send(ip, 500);
                }

                var process = new Process();
                process.StartInfo.FileName = "arp";
                process.StartInfo.Arguments = "-a";
                process.StartInfo.RedirectStandardOutput = true;
                process.StartInfo.UseShellExecute = false;
                process.StartInfo.CreateNoWindow = true;

                process.Start();
                string output = process.StandardOutput.ReadToEnd();
                process.WaitForExit(1000);

                var match = Regex.Match(output, $"({Regex.Escape(ip)})\\s+([0-9a-fA-F-]{{17}})");
                if (match.Success)
                {
                    return match.Groups[2].Value.Replace("-", "").Replace(":", "").ToUpperInvariant();
                }
            }
            catch
            {
            }

            return GetLocalMac();
        }

        // Backward compatibility for existing calls
        public static string GetMacAddress(string ip) => GetClientMac(null, ip);

        private static bool IsLoopback(string ip)
        {
            if (ip == "::1" || ip == "127.0.0.1" || ip == "localhost") return true;
            if (IPAddress.TryParse(ip, out var parsed))
            {
                return IPAddress.IsLoopback(parsed);
            }
            return false;
        }
    }
}
