// <copyright file="EmulatorDiscovery.cs" company="MaaAssistantArknights">
// Part of the MaaWpfGui project, maintained by the MaaAssistantArknights team (Maa Team)
// Copyright (C) 2021-2026 MaaAssistantArknights Contributors
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU Affero General Public License v3.0 only as published by
// the Free Software Foundation, either version 3 of the License, or
// any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY
// </copyright>

using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace AutoDeploy;

internal static class EmulatorDiscovery
{
    // 沿用 MAA WinAdapter 的进程名和相对路径。仅查询已识别的模拟器。
    private static readonly string[] MuMuPaths =
        ["../../../nx_main/adb.exe", "../vmonitor/bin/adb_server.exe", "../../MuMu/emulator/nemu/vmonitor/bin/adb_server.exe", "adb.exe"];
    private static readonly Dictionary<string, (string Preset, string[] Paths)> Players = new(StringComparer.OrdinalIgnoreCase)
    {
        ["dnplayer"] = ("LDPlayer", ["adb.exe"]),
        ["LDPlayer"] = ("LDPlayer", ["adb.exe"]),
        ["HD-Player"] = ("BlueStacks", ["HD-Adb.exe", "Engine/ProgramFiles/HD-Adb.exe"]),
        ["Nox"] = ("Nox", ["nox_adb.exe", "adb.exe"]),
        ["MEmu"] = ("XYAZ", ["adb.exe"]),
        ["MuMuPlayer"] = ("MuMuEmulator12", MuMuPaths),
        ["MuMuNxDevice"] = ("MuMuEmulator12", MuMuPaths),
        ["nemux-shell-winui"] = ("MuMuArm", ["adb.exe"]),
        ["qemu-system-x86_64"] = ("ModAVD", ["../../../platform-tools/adb.exe"]),
        ["qemu-system-x86_64-headless"] = ("ModAVD", ["../../../platform-tools/adb.exe"]),
    };

    public static HashSet<Emulator> Find(Settings settings, HashSet<int> listeners)
    {
        var players = new HashSet<Emulator>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    if (Players.ContainsKey(process.ProcessName) && process.MainModule?.FileName is string exe &&
                        Identify(exe, () => CommandLine(process.Id)) is { } player)
                    {
                        players.Add(player);
                    }
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException
                    or IOException or UnauthorizedAccessException or JsonException or ManagementException or System.Runtime.InteropServices.COMException)
                {
                    // 进程已退出、实例尚未就绪或权限不足，继续检测其他实例。
                }
            }
        }

        if (players.Count == 0 && listeners.Contains(5555) &&
            RegistryValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Tencent\Androws", "InstallPath") is string dir &&
            RegistryValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Tencent\Androws\Androws", "Version") is string version)
        {
            var adb = Path.Combine(dir, "Application", version, "adb.exe");
            if (Path.IsPathFullyQualified(adb) && File.Exists(adb))
            {
                players.Add(new("Androws", adb, "127.0.0.1:5555"));
            }
        }

        if (players.Count > 0)
        {
            return players;
        }

        foreach (var key in new[] { @"leidian\ldplayer14", @"leidian\ldplayer9", @"mrfz\mrfz" })
        {
            if (RegistryValue(@"HKEY_CURRENT_USER\Software\" + key, "InstallDir") is string path &&
                Path.IsPathFullyQualified(path) && File.Exists(Path.Combine(path, "dnplayer.exe")) &&
                Identify(Path.Combine(path, "dnplayer.exe")) is { } ld &&
                !players.Any(p => p.AdbPath.Equals(ld.AdbPath, StringComparison.OrdinalIgnoreCase)))
            {
                players.Add(ld with { Launch = true });
            }
        }

        if (settings.Preset is not ("MuMuArm" or "ModAVD") && settings.ResolveAdb() is string saved &&
            !players.Any(p => p.AdbPath.Equals(saved, StringComparison.OrdinalIgnoreCase)))
        {
            players.Add(new(settings.Preset, saved, "", settings.Preset == "LDPlayer"));
        }

        return players;
    }

    internal static Emulator? Identify(string executable, Func<string>? commandLine = null)
    {
        if (!Players.TryGetValue(Path.GetFileNameWithoutExtension(executable), out var info))
        {
            return null;
        }

        var directory = Path.GetDirectoryName(executable)!;
        var adb = info.Paths.Select(path => Path.GetFullPath(path, directory)).FirstOrDefault(File.Exists);
        if (adb == null)
        {
            return null;
        }

        // 这两种模拟器的端口由运行中的实例决定，不能从共享 ADB 服务里猜测。
        if (info.Preset == "ModAVD")
        {
            if (!File.Exists(Path.GetFullPath("../../../../mas-avd.json", directory)))
            {
                return null;
            }

            var match = Regex.Match(commandLine?.Invoke() ?? "", @"(?:^|[\s""])-ports""?\s+""?[0-9]+,([0-9]+)(?=$|[\s""])");
            return ushort.TryParse(match.Groups[1].Value, out var port) && port > 0
                ? new(info.Preset, adb, $"127.0.0.1:{port}") : null;
        }

        if (info.Preset == "MuMuArm")
        {
            var match = Regex.Match(commandLine?.Invoke() ?? "", @"(?:^|[\s""])--VmIndex\s+([0-9]+)(?=$|[\s""])");
            if (!int.TryParse(match.Groups[1].Value, out var index))
            {
                return null;
            }

            var path = Path.GetFullPath($"../vms/vm{index}.madoa/misc/state.json", directory);
            using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var state = JsonDocument.Parse(stream);
            var root = state.RootElement;
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("AdbHost", out var host)
                && host.ValueKind == JsonValueKind.String && IPAddress.TryParse(host.GetString(), out var ip)
                && !ip.Equals(IPAddress.Any) && !ip.Equals(IPAddress.IPv6Any) && root.TryGetProperty("AdbPort", out var number)
                && number.ValueKind == JsonValueKind.Number && number.TryGetUInt16(out var port) && port > 0)
            {
                return new(info.Preset, adb, new IPEndPoint(ip, port).ToString());
            }

            return null;
        }

        return new(info.Preset, adb, "");
    }

    private static string CommandLine(int pid)
    {
        if (OperatingSystem.IsWindows())
        {
            using var query = new ManagementObjectSearcher($"SELECT CommandLine FROM Win32_Process WHERE ProcessId = {pid}");
            using var results = query.Get();
            foreach (ManagementObject item in results)
            {
                using (item)
                {
                    return item["CommandLine"] as string ?? "";
                }
            }
        }

        return "";
    }

    private static string? RegistryValue(string key, string name)
    {
        try
        {
            return OperatingSystem.IsWindows() ? Registry.GetValue(key, name, null) as string : null;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            return null;
        }
    }

    public static int[] BlueStacksPorts()
    {
        try
        {
            if (RegistryValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\BlueStacks_nxt", "UserDefinedDir") is string dir)
            {
                var config = File.ReadAllText(Path.Combine(dir, "bluestacks.conf"));
                return Regex.Matches(config, @"(?m)^bst\.instance\.[^.]+\.status\.adb_port=""([0-9]{1,5})""")
                    .Select(match => int.Parse(match.Groups[1].Value)).Where(port => port is > 0 and <= 65_535).ToArray();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 读不到 Hyper-V 配置时仍可尝试默认端口。
        }

        return [];
    }
}
