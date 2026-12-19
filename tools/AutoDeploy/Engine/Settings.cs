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
    public static readonly string[] Clients = ["Official", "Bilibili", "YoStarEN", "YoStarJP", "YoStarKR", "txwy"];
    public static readonly string[] TouchModes = ["adb", "minitouch", "maatouch", "MaaFwAdb"];
    private static readonly string SettingsFile = Path.Combine(DataDir, "settings.json");

    public string MaaDir { get; init; } = "";
    public string AdbPath { get; init; } = "";
    public string Address { get; init; } = "";
    public string Client { get; init; } = "Official";
    public string Preset { get; init; } = "General";
    public string Touch { get; init; } = "adb";
    public bool AdbLite { get; init; }
    public string Stages { get; init; } = "";

    public static bool IsInstallation(string dir) => !string.IsNullOrWhiteSpace(dir)
        && File.Exists(Path.Combine(dir, "MaaCore.dll")) && Directory.Exists(Path.Combine(dir, "resource"));

    public static Settings Load()
    {
        Settings? saved = null;
        try
        {
            saved = JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsFile));
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            // 第一次运行或配置损坏时从相邻的 MAA 恢复。
        }

        var folder = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
        var local = new[] { folder, Path.GetDirectoryName(folder) ?? "" }.FirstOrDefault(IsInstallation);
        if (saved != null && (local == null || string.Equals(local, saved.MaaDir, StringComparison.OrdinalIgnoreCase)))
        {
            return saved;
        }

        var settings = (saved ?? new Settings()) with { MaaDir = local ?? "" };
        return settings.ImportProfile() ?? settings;
    }

    public Settings? ImportProfile()
    {
        if (string.IsNullOrWhiteSpace(MaaDir))
        {
            return null;
        }

        foreach (var name in new[] { "gui.new.json", "gui.new.json.bak" })
        {
            try
            {
                using var stream = File.Open(Path.Combine(MaaDir, "config", name), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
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
                return this with
                {
                    Client = client,
                    Touch = touch,
                    Preset = connection["Config"]?.ToString() ?? "General",
                    Address = connection["Address"]?.ToString() ?? "",
                    AdbPath = connection["AdbPath"]?.ToString() ?? "",
                    AdbLite = connection["EnableAdbLite"]?.GetValue<bool>() ?? false,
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

    public Settings Validate()
    {
        if (!IsInstallation(MaaDir))
        {
            throw new InvalidOperationException("请选择含 MaaCore.dll 和 resource 的 MAA 目录。");
        }

        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(MaaDir));
        var adb = Path.GetFullPath(AdbPath.Trim('"'), root);
        if (!File.Exists(adb) || !adb.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
            !Path.GetFileName(adb).Contains("adb", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("请选择模拟器使用的 adb.exe。");
        }

        if (!Regex.IsMatch(Address, @"\A[a-zA-Z0-9][a-zA-Z0-9_.:-]*\z"))
        {
            throw new InvalidOperationException("请填写模拟器的 ADB 地址，例如 127.0.0.1:16384。");
        }

        if (!Clients.Contains(Client) || !TouchModes.Contains(Touch) || !Regex.IsMatch(Preset, @"\A[A-Za-z0-9]+\z") || Preset == "PC")
        {
            throw new InvalidOperationException("请检查客户端、模拟器连接配置和触控方式。仅支持 ADB 模拟器连接。");
        }

        return this with { MaaDir = root, AdbPath = adb };
    }

    public string[] ParseStages() => Regex.Split(
        Regex.Replace(Stages.Normalize(NormalizationForm.FormKC).ToUpperInvariant(), @"[\u2010-\u2014\u2212]", "-"),
        @"[\s,;、]+").Where(s => s.Length > 0).ToArray();

    public static bool IsStage(string stage) => Regex.IsMatch(stage, @"\A[A-Z0-9]+(?:-[A-Z0-9]+)*-[A-Z]*[0-9]+\z");
}
