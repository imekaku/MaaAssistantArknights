// <copyright file="EmulatorConnection.cs" company="MaaAssistantArknights">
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
using System.Net.NetworkInformation;
using System.Text.RegularExpressions;

namespace AutoDeploy;

internal sealed record Emulator(string Preset, string AdbPath, string Address, bool Launch = false)
{
    public string Name => Preset switch
    {
        "LDPlayer" => $"雷电 {LdIndex(Address)}",
        "MuMuEmulator12" => "MuMu",
        "Nox" => "夜神",
        "XYAZ" => "逍遥",
        "Androws" => "腾讯应用宝",
        _ => Preset,
    };

    public string Description => $"{(Launch ? "启动 " : "")}{Name} · {Address} · {AdbPath}";

    public static Emulator? Select(List<Emulator> choices, Settings settings, bool refresh)
    {
        if (refresh || string.IsNullOrWhiteSpace(settings.Address))
        {
            return choices.Count == 1 ? choices[0] : null;
        }

        // 上次选择的实例已关闭时，即使只剩一个其他实例也需要确认。
        var adb = settings.ResolveAdb();
        return choices.FirstOrDefault(item => item.Preset == settings.Preset &&
            string.Equals(item.AdbPath, adb, StringComparison.OrdinalIgnoreCase) &&
            (item.Address == settings.Address || (item.Preset == "LDPlayer" &&
                LdIndex(item.Address) is int index && LdIndex(settings.Address) == index)));
    }

    // 同一台雷电可能同时以 emulator-5554 和 127.0.0.1:5555 出现在设备列表中。
    internal static int? LdIndex(string address)
    {
        var serial = address.StartsWith("emulator-", StringComparison.Ordinal);
        if (!serial && !address.StartsWith("127.0.0.1:", StringComparison.Ordinal))
        {
            return null;
        }

        var offset = int.TryParse(address[(serial ? 9 : 10)..], out var port) ? port - (serial ? 5554 : 5555) : -1;
        return offset is >= 0 and < 2000 && offset % 2 == 0 ? offset / 2 : null;
    }
}

internal sealed class EmulatorConnection
{
    private static readonly Dictionary<string, int[]> Ports = new()
    {
        ["LDPlayer"] = [5555, 5557, 5559, 5561],
        ["BlueStacks"] = [5555, 5556, 5565, 5575, 5585, 5595, 5554],
        ["MuMuEmulator12"] = [16384, 16416, 16448, 16480, 16512, 16544, 16576],
        ["Nox"] = [62001, 59865],
        ["XYAZ"] = [21503],
        ["Androws"] = [5555],
        ["WSA"] = [58526],
    };

    internal delegate Task<string> Command(string file, string arguments, CancellationToken token);
    private readonly Command _command;
    private readonly Action<ProcessStartInfo> _launch;

    public EmulatorConnection(Command? command = null, Action<ProcessStartInfo>? launch = null)
    {
        _command = command ?? RunCommandAsync;
        _launch = launch ?? (start =>
        {
            using var launcher = Process.Start(start) ?? throw new InvalidOperationException("无法启动雷电模拟器。");
        });
    }

    private static string? LdConsole(string adb) => new[] { "ldconsole.exe", "dnconsole.exe" }
        .Select(name => Path.Combine(Path.GetDirectoryName(adb)!, name)).FirstOrDefault(File.Exists);

    public Task<List<Emulator>> FindAsync(Settings settings, CancellationToken token)
    {
        var listeners = IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Select(ep => ep.Port).ToHashSet();
        return ResolveAsync(EmulatorDiscovery.Find(settings, listeners), listeners, settings, token);
    }

    internal async Task<List<Emulator>> ResolveAsync(IEnumerable<Emulator> players, HashSet<int> listeners,
        Settings settings, CancellationToken token)
    {
        var found = new List<Emulator>();
        var launchable = new List<Emulator>();
        foreach (var player in players)
        {
            token.ThrowIfCancellationRequested();
            if (player.Address.Length > 0)
            {
                found.Add(player);
                continue;
            }

            if (player.Preset == "LDPlayer")
            {
                var console = LdConsole(player.AdbPath);
                var instances = console == null ? [] : LdInstances(player.AdbPath, await _command(console, "list2", token));
                if (instances.Any(item => !item.Launch))
                {
                    found.AddRange(instances.Where(item => !item.Launch));
                    continue;
                }

                if (player.Launch && instances.Count > 0)
                {
                    // list2 确认该安装的全部实例均已关闭，勿将其他模拟器的在线地址认作雷电。
                    launchable.AddRange(instances);
                    continue;
                }

                if (player.Launch && (console != null || File.Exists(Path.Combine(Path.GetDirectoryName(player.AdbPath)!, "dnplayer.exe"))))
                {
                    var index = Emulator.LdIndex(settings.Address) ?? 0;
                    launchable.Add(player with { Address = $"emulator-{5554 + index * 2}" });
                }
            }

            var devices = await _command(player.AdbPath, "devices", token);
            var addresses = Addresses(player.Preset, devices, listeners);
            found.AddRange(addresses.Select(address => player with { Address = address, Launch = false }));
        }

        return found.Count > 0 ? found : launchable;
    }

    private static List<Emulator> LdInstances(string adb, string list)
    {
        var instances = new List<Emulator>();
        foreach (var line in list.Split('\n'))
        {
            // list2：编号、名称、窗口句柄、绑定句柄、安卓启动状态、进程 PID、虚拟机 PID。
            var fields = line.Trim().Split(',');
            if (fields.Length >= 6 && int.TryParse(fields[0], out var index) && index is >= 0 and < 1000 &&
                fields[4] is "0" or "1" && int.TryParse(fields[5], out var pid))
            {
                instances.Add(new("LDPlayer", adb, $"emulator-{5554 + index * 2}", fields[4] == "0" && pid <= 0));
            }
        }

        return instances;
    }

    internal static IEnumerable<string> Addresses(string preset, string devices, HashSet<int> listeners)
    {
        var online = Regex.Matches(devices, @"(?m)^(emulator-[0-9]{4,5}|127\.0\.0\.1:[0-9]{1,5})[ \t]+device[ \t]*\r?$")
            .Select(match => match.Groups[1].Value);
        var ports = Ports.GetValueOrDefault(preset, []);
        if (preset == "BlueStacks" && EmulatorDiscovery.BlueStacksPorts() is { Length: > 0 } custom)
        {
            ports = custom;
        }

        var defaults = ports.Where(listeners.Contains).Select(port => $"127.0.0.1:{port}");
        if (preset == "LDPlayer")
        {
            return online.Concat(defaults).Where(s => Emulator.LdIndex(s) != null).DistinctBy(Emulator.LdIndex);
        }

        return online.Where(s => ports.Length == 0 || ports.Any(port => s == $"127.0.0.1:{port}" || s == $"emulator-{port - 1}"))
            .Concat(defaults).DistinctBy(s => s.StartsWith("emulator-", StringComparison.Ordinal)
                ? $"127.0.0.1:{int.Parse(s[9..]) + 1}" : s);
    }

    public async Task<Emulator> ConnectAsync(Emulator target, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var index = target.Preset == "LDPlayer" ? Emulator.LdIndex(target.Address) : null;
        if (target.Launch && index != null)
        {
            var console = LdConsole(target.AdbPath);
            var directory = Path.GetDirectoryName(target.AdbPath)!;
            _launch(new ProcessStartInfo(console ?? Path.Combine(directory, "dnplayer.exe"),
                console == null ? $"index={index}" : $"launch --index {index}")
            {
                WorkingDirectory = directory,
                UseShellExecute = false,
                CreateNoWindow = true,
            });
        }

        string[] addresses = index == null ? [target.Address] : [$"emulator-{5554 + index * 2}", $"127.0.0.1:{5555 + index * 2}"];
        var wait = Stopwatch.StartNew();
        do
        {
            foreach (var address in addresses)
            {
                if (address.Contains(':'))
                {
                    await _command(target.AdbPath, $"connect {address}", token);
                }

                if ((await _command(target.AdbPath, $"-s {address} get-state", token)).Trim() == "device")
                {
                    if (target.Launch && (await _command(target.AdbPath, $"-s {address} shell getprop sys.boot_completed", token)).Trim() != "1")
                    {
                        break;
                    }

                    return target with { Address = address, Launch = false };
                }
            }

            if (!target.Launch && (index == null || wait.Elapsed >= TimeSpan.FromSeconds(6)))
            {
                break;
            }

            await Task.Delay(1500, token);
        }
        while (wait.Elapsed < TimeSpan.FromSeconds(90));

        throw new InvalidOperationException($"无法连接 {target.Name}，请确认模拟器已启动并开启本地 ADB 调试。");
    }

    private static async Task<string> RunCommandAsync(string file, string arguments, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        using var process = new Process
        {
            StartInfo = new(file, arguments)
            {
                WorkingDirectory = Path.GetDirectoryName(file)!,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
            },
        };
        try
        {
            process.Start();
            var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            return process.ExitCode == 0 ? await output.WaitAsync(timeout.Token) : "";
        }
        catch (OperationCanceledException)
        {
            // 仅结束本次查询，保持模拟器和共享的 ADB 服务运行。
            if (!process.HasExited)
            {
                process.Kill();
            }

            token.ThrowIfCancellationRequested();
            return "";
        }
        catch (Exception ex) when (ex is Win32Exception or IOException)
        {
            return "";
        }
    }
}
