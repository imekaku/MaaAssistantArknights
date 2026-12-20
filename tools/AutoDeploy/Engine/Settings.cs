// <copyright file="Settings.cs" company="MaaAssistantArknights">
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

using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace AutoDeploy;

internal sealed record Settings
{
    public static readonly string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MAA-AutoDeploy");
    public static readonly Dictionary<string, string> Clients = new()
    {
        ["Official"] = "官服",
        ["Bilibili"] = "B 服",
        ["YoStarEN"] = "美服",
        ["YoStarJP"] = "日服",
        ["YoStarKR"] = "韩服",
        ["txwy"] = "繁中服",
    };
    public static readonly string[] TouchModes = ["adb", "minitouch", "maatouch", "MaaFwAdb"];
    private static readonly string SettingsFile = Path.Combine(DataDir, "settings.json");

    public string MaaDir { get; set; } = "";
    public string AdbPath { get; set; } = "adb.exe";
    public string Address { get; set; } = "";
    public string Client { get; set; } = "Official";
    public string Preset { get; set; } = "General";
    public string Touch { get; set; } = "adb";
    public bool AdbLite { get; set; }
    public bool AutoDetect { get; set; } = true;
    public bool AutoStartLdPlayer { get; set; } = true;
    public string Stages { get; set; } = "";

    // 单文件宿主将程序及其内容解压至 BaseDirectory。原 EXE 旁的 MAA 仍可提供连接档案。
    internal static string? BundledDirectory { get; } = FindBundledDirectory(AppContext.BaseDirectory);

    internal static string? FindBundledDirectory(string baseDirectory)
    {
        var path = Path.Combine(baseDirectory, "MaaRuntime");
        return Directory.Exists(path) ? path : null;
    }

    private static bool IsInstallation(string dir) => !string.IsNullOrWhiteSpace(dir)
        && File.Exists(Path.Combine(dir, "MaaCore.dll")) && File.Exists(Path.Combine(dir, "resource", "config.json"));

    public static Settings Load() => Load(Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory, SettingsFile);

    internal static Settings Load(string directory, string settingsFile)
    {
        Settings saved;
        try
        {
            var options = new JsonSerializerOptions { RespectNullableAnnotations = true };
            using var file = JsonDocument.Parse(File.ReadAllText(settingsFile));
            saved = file.Deserialize<Settings>(options) ?? new();
            // 旧版已经填好的连接按手动配置处理，避免改变作战目标。
            if (!string.IsNullOrWhiteSpace(saved.Address) && !file.RootElement.TryGetProperty(nameof(AutoDetect), out _))
            {
                saved.AutoDetect = false;
            }
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            // 第一次运行或配置损坏时从相邻的 MAA 恢复。
            saved = new();
        }

        var folder = Path.TrimEndingDirectorySeparator(directory);
        var local = new[] { folder, Path.GetDirectoryName(folder) ?? "" }.FirstOrDefault(IsInstallation);
        if (local == null || string.Equals(local, saved.MaaDir, StringComparison.OrdinalIgnoreCase))
        {
            return saved;
        }

        var settings = saved with { MaaDir = local };
        return settings.ImportProfile() ?? settings;
    }

    public Settings? ImportProfile()
    {
        var rootDir = MaaDir.Trim().Trim('"');
        if (rootDir.Length == 0)
        {
            return null;
        }

        foreach (var name in new[] { "gui.new.json", "gui.new.json.bak" })
        {
            try
            {
                using var stream = File.Open(Path.Combine(rootDir, "config", name), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var root = JsonNode.Parse(stream);
                var profile = root?["Current"]?.GetValue<string>();
                var gui = profile == null ? null : root?["Configurations"]?[profile]?["Gui"];
                if (gui?["ConnectSettings"] is not JsonObject connection)
                {
                    continue;
                }

                var client = gui["RuntimeSettings"]?["ClientType"]?.ToString() switch
                {
                    "Bilibili" or "1" => "Bilibili",
                    "EN" or "YoStarEN" or "2" => "YoStarEN",
                    "JP" or "YoStarJP" or "3" => "YoStarJP",
                    "KR" or "YoStarKR" or "4" => "YoStarKR",
                    "Txwy" or "txwy" or "5" => "txwy",
                    _ => "Official",
                };
                var touch = connection["TouchMode"]?.ToString() switch
                {
                    "MiniTouch" or "0" => "minitouch",
                    "MaaTouch" or "1" => "maatouch",
                    "MaaFwAdb" or "3" => "MaaFwAdb",
                    _ => "adb",
                };
                var address = connection["Address"]?.ToString() ?? "";
                var preset = connection["Config"]?.ToString() ?? "General";
                return this with
                {
                    Client = client,
                    Touch = touch,
                    Preset = preset,
                    Address = address,
                    AdbPath = connection["AdbPath"]?.ToString() ?? "",
                    AdbLite = connection["EnableAdbLite"]?.GetValue<bool>() ?? false,
                    AutoDetect = connection["AutoDetect"]?.GetValue<bool>() ?? string.IsNullOrWhiteSpace(address),
                    AutoStartLdPlayer = preset == "LDPlayer" && gui["StartUpSettings"]?["StartEmulator"]?.GetValue<bool>() == true,
                };
            }
            catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                // 官方 MAA 可能正在保存，继续尝试只读的备份。
            }
        }

        return null;
    }

    public void Save()
    {
        Directory.CreateDirectory(DataDir);
        File.WriteAllText(SettingsFile + ".tmp", JsonSerializer.Serialize(this));
        File.Move(SettingsFile + ".tmp", SettingsFile, true);
    }

    public string? ResolveAdb()
    {
        var path = AdbPath.Trim().Trim('"');
        if (path.Length == 0)
        {
            return null;
        }

        var directory = MaaDir.Trim().Trim('"');
        if (!Path.IsPathFullyQualified(path) && directory.Length == 0)
        {
            return null;
        }

        var adb = Path.IsPathFullyQualified(path) ? path : Path.GetFullPath(path, Path.GetFullPath(directory));
        return File.Exists(adb) && adb.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            && Path.GetFileName(adb).Contains("adb", StringComparison.OrdinalIgnoreCase) ? adb : null;
    }

    public Settings Validate() => Validate(BundledDirectory);

    internal Settings Validate(string? bundledDirectory)
    {
        // 只给本次作战进程传入解压路径，不将版本相关的缓存目录写入用户档案。
        var directory = bundledDirectory ?? MaaDir.Trim().Trim('"');
        if (!IsInstallation(directory))
        {
            if (bundledDirectory != null)
            {
                throw new InvalidOperationException("内置 MaaCore 文件缺失，请关闭并重新启动助手以恢复文件。");
            }

            throw new InvalidOperationException("请在 ｢连接设置｣ 中选择含 MaaCore.dll 和 resource 的目录。");
        }

        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        var adb = ResolveAdb();
        if (adb == null)
        {
            throw new InvalidOperationException("请在 ｢连接设置｣ 中选择模拟器的 adb.exe。");
        }

        var address = Address.Trim().Replace('：', ':');
        if (!Regex.IsMatch(address, @"\A[a-zA-Z0-9][a-zA-Z0-9_.:-]*\z") &&
            !(address.StartsWith('[') && System.Net.IPEndPoint.TryParse(address, out var endpoint) &&
              endpoint.Port > 0 && address == endpoint.ToString()))
        {
            throw new InvalidOperationException("请在 ｢连接设置｣ 中填写 ADB 地址，例如 127.0.0.1:16384。");
        }

        var preset = Preset.Trim();
        if (!Clients.ContainsKey(Client) || !TouchModes.Contains(Touch) || !Regex.IsMatch(preset, @"\A[A-Za-z0-9]+\z") || preset == "PC")
        {
            throw new InvalidOperationException("请检查客户端、模拟器连接配置和触控方式。仅支持 ADB 模拟器连接。");
        }

        return this with { MaaDir = root, AdbPath = adb, Address = address, Preset = preset };
    }

    public static string[] ParseStages(string input) => Regex.Split(
        Regex.Replace(input.Normalize(NormalizationForm.FormKC).ToUpperInvariant(), @"[\u2010-\u2014\u2212]", "-"),
        @"[\s,;、]+").Where(s => s.Length > 0).ToArray();

    public static bool IsStage(string stage) => Regex.IsMatch(stage, @"\A[A-Z0-9]+(?:-[A-Z0-9]+)*-[A-Z]*[0-9]+\z");
}
