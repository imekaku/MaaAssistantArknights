// <copyright file="Checks.cs" company="MaaAssistantArknights">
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

using System.Text.Json.Nodes;
using AutoDeploy;

static void Check(bool result, string what)
{
    if (!result)
    {
        throw new InvalidOperationException(what);
    }
}

var settings = new Settings { Stages = "ＯＦ－１，of–2; OF-1\n LS-4、PR-A-1" };
var stages = Settings.ParseStages(settings.Stages);
Check(stages.SequenceEqual(["OF-1", "OF-2", "OF-1", "LS-4", "PR-A-1"]), "ordered stages");
Check(stages.All(Settings.IsStage), "stage format");
Check(!new[] { "OF-1@StartButton1", "OF-1-HARD", "OF--1", "StageBegin", "" }.Any(Settings.IsStage), "invalid stages");

var temp = Directory.CreateTempSubdirectory();
try
{
    var saved = Path.Combine(temp.FullName, "settings.json");
    Check(Settings.Load(temp.FullName, saved) == new Settings(), "first run with no installation");
    File.WriteAllText(Path.Combine(temp.CreateSubdirectory("resource").FullName, "config.json"), "{}");
    File.WriteAllText(Path.Combine(temp.FullName, "MaaCore.dll"), "");
    var portable = Settings.Load(temp.FullName, saved);
    Check(portable.MaaDir == temp.FullName && !File.Exists(saved), "portable startup without MAA profile");
    Check(portable.AutoDetect && portable.AutoStartLdPlayer, "automatic connection on first launch");
    File.WriteAllText(saved, """{"Address":"127.0.0.1:5555","AdbPath":"adb.exe"}""");
    Check(!Settings.Load(temp.FullName, saved).AutoDetect, "preserve a previous manual connection");

    var file = Path.Combine(temp.CreateSubdirectory("config").FullName, "gui.new.json");
    const string Profile = """
        {"Current":"测试","Configurations":{"测试":{"Gui":{
          "ConnectSettings":{"AdbPath":"adb.exe","Address":"127.0.0.1:16384","TouchMode":"MaaTouch","Config":"MuMuEmulator12","KillAdbOnExit":true},
          "RuntimeSettings":{"ClientType":"JP"}
        }}}}
        """;
    File.WriteAllText(file, Profile);
    var imported = (settings with { MaaDir = temp.FullName }).ImportProfile();
    Check(imported is { Client: "YoStarJP", Address: "127.0.0.1:16384", Touch: "maatouch", Preset: "MuMuEmulator12" }, "import profile");
    Check(imported?.Stages == settings.Stages && File.ReadAllText(file) == Profile, "read-only profile");
    Check(imported is { AutoDetect: false, AutoStartLdPlayer: false }, "keep explicit profile address");
    File.WriteAllText(file, """
        {"Current":"ld","Configurations":{"ld":{"Gui":{
          "ConnectSettings":{"AdbPath":"adb.exe","Config":"LDPlayer","AutoDetect":true,"Address":"emulator-5556"},
          "StartUpSettings":{"StartEmulator":true}
        }}}}
        """);
    Check(portable.ImportProfile() is { AutoDetect: true, AutoStartLdPlayer: true }, "import MAA connection options");
    File.WriteAllText(file, Profile);
    File.Move(file, file + ".bak");
    File.WriteAllText(file, "{");
    Check(imported!.ImportProfile() == imported, "fall back to the backup when MAA is writing");
    File.WriteAllText(saved, """{"Address":null}""");
    Check(Settings.Load(temp.FullName, saved).Client == "YoStarJP", "recover from invalid settings");
    File.WriteAllText(saved, System.Text.Json.JsonSerializer.Serialize(imported));
    Check(Settings.Load(temp.FullName, saved) == imported, "preserve saved queue and connection");
    File.WriteAllText(Path.Combine(temp.FullName, "adb.exe"), "");
    Check(imported.Validate().AdbPath == Path.Combine(temp.FullName, "adb.exe"), "resolve relative ADB path against MAA");
    Check((portable with { Address = " 127.0.0.1：5555 " }).Validate().Address == "127.0.0.1:5555", "normalize address");

    var adb = Path.Combine(temp.FullName, "adb.exe");
    var extracted = temp.CreateSubdirectory("单文件缓存");
    Check(Settings.FindBundledDirectory(extracted.FullName) == null, "unbundled development build");
    var bundled = extracted.CreateSubdirectory("MaaRuntime");
    File.WriteAllText(Path.Combine(bundled.FullName, "MaaCore.dll"), "");
    File.WriteAllText(Path.Combine(bundled.CreateSubdirectory("resource").FullName, "config.json"), "{}");
    var runtime = Settings.FindBundledDirectory(extracted.FullName);
    Check(runtime == bundled.FullName, "locate bundled runtime");
    foreach (var oldFolder in new[] { "", Path.Combine(temp.FullName, "deleted"), temp.FullName })
    {
        var old = new Settings { MaaDir = oldFolder, Address = "emulator-5554", AdbPath = adb };
        Check(old.Validate(runtime).MaaDir == runtime && old.MaaDir == oldFolder, "prefer embedded runtime without changing user profile");
    }

    var battleSettings = imported.Validate(runtime);
    Check(battleSettings.AdbPath == adb && battleSettings.MaaDir == runtime, "resolve profile-relative ADB before switching to bundled runtime");
    Check(battleSettings.Validate(runtime) == battleSettings, "worker validates the same runtime and ADB");

    var ld = EmulatorDiscovery.Identify(Path.Combine(temp.FullName, "dnplayer.exe"))!;
    Check(ld == new Emulator("LDPlayer", adb, ""), "find LDPlayer's bundled ADB");
    Check(EmulatorDiscovery.Identify(Path.Combine(temp.FullName, "other.exe")) == null, "skip unrelated processes");
    Check(EmulatorDiscovery.Identify(Path.Combine(temp.FullName, "MuMuPlayer.exe"))?.Preset == "MuMuEmulator12", "recognize MuMu");
    var sdk = temp.CreateSubdirectory("sdk");
    var qemu = Path.Combine(sdk.FullName, "emulator", "qemu", "windows-x86_64", "qemu-system-x86_64.exe");
    File.WriteAllText(Path.Combine(sdk.CreateSubdirectory("platform-tools").FullName, "adb.exe"), "");
    Check(EmulatorDiscovery.Identify(qemu, () => "-ports 20000,20001") == null, "exclude unrelated QEMU");
    File.WriteAllText(Path.Combine(temp.FullName, "mas-avd.json"), "{}");
    Check(EmulatorDiscovery.Identify(qemu, () => "\"-ports\" \"20040,20041\"")?.Address == "127.0.0.1:20041", "ModAVD instance port");
    var mumu = temp.CreateSubdirectory("shell");
    File.WriteAllText(Path.Combine(mumu.FullName, "adb.exe"), "");
    var state = temp.CreateSubdirectory(Path.Combine("vms", "vm2.madoa", "misc"));
    File.WriteAllText(Path.Combine(state.FullName, "state.json"), """{"AdbHost":"127.0.0.1","AdbPort":34567}""");
    var arm = EmulatorDiscovery.Identify(Path.Combine(mumu.FullName, "nemux-shell-winui.exe"), () => "\"--VmIndex 2\"");
    Check(arm is { Preset: "MuMuArm", Address: "127.0.0.1:34567" }, "MuMu ARM running instance");

    const string Devices = "List of devices attached\r\nemulator-5554\tdevice\r\n127.0.0.1:5555\tdevice\r\n" +
        "emulator-5556\toffline\r\nemulator-5558\tunauthorized\r\n1234567890ABCDEF\tdevice\r\n127.0.0.1:16384\tdevice\r\n";
    Check(EmulatorConnection.Addresses("LDPlayer", Devices, [5555, 5561]).SequenceEqual(["emulator-5554", "127.0.0.1:5561"]),
        "deduplicate LDPlayer aliases and exclude unrelated, offline and unauthorized devices");
    Check(EmulatorConnection.Addresses("MuMuEmulator12", Devices, [5555, 16416]).SequenceEqual(["127.0.0.1:16384", "127.0.0.1:16416"]),
        "MuMu online and listening instances");

    var console = Path.Combine(temp.FullName, "ldconsole.exe");
    File.WriteAllText(console, "");
    const string Stopped = "0,雷电,0,0,0,-1,-1\r\n1,副号,0,0,0,-1,-1\r\n";
    var list = "invalid\r\n0,雷电,320,321,1,6700,894\r\n1,副号,0,0,0,6710,895\r\n2,未打开,0,0,0,-1,-1\r\n";
    var commands = new List<string>();
    var connection = new EmulatorConnection((fileName, command, token) =>
    {
        Check(fileName == (command == "list2" ? console : adb), "use the selected player's executables");
        commands.Add(command);
        return Task.FromResult(command switch
        {
            "list2" => list,
            "devices" => Devices,
            "-s 127.0.0.1:5557 get-state" => "device\r\n",
            "-s 127.0.0.1:5557 shell getprop sys.boot_completed" => "1\r\n",
            _ => "",
        });
    }, start =>
    {
        Check(start.FileName == console && start.WorkingDirectory == temp.FullName && !start.UseShellExecute, "LDPlayer launcher");
        commands.Add(start.Arguments);
    });
    var previous = portable with { Preset = "LDPlayer", Address = "127.0.0.1:5557" };
    var choices = await connection.ResolveAsync([ld], [5559], portable, default);
    Check(choices.Count == 2 && choices.All(item => !item.Launch), "list2 active instances override unrelated ADB ports");
    Check(Emulator.Select([choices[0]], portable, false) == choices[0], "auto-connect single instance");
    Check(Emulator.Select(choices, portable, false) == null, "require choice with multiple instances");
    Check(Emulator.Select(choices, previous, false) == choices[1], "remember LDPlayer instance by alias");
    Check(Emulator.Select([choices[0]], previous, false) == null, "never switch a saved account silently");
    Check(Emulator.Select(choices, previous, true) == null, "allow explicit reselection");
    var connected = await connection.ConnectAsync(choices[1], default);
    Check(connected.Address == previous.Address && commands.SequenceEqual(
        ["list2", "-s emulator-5556 get-state", "connect 127.0.0.1:5557", "-s 127.0.0.1:5557 get-state"]), "same-instance TCP fallback");

    commands.Clear();
    list = Stopped;
    choices = await connection.ResolveAsync([ld with { Launch = true }], [5555], previous, default);
    var target = Emulator.Select(choices, previous, false);
    Check(choices.Count == 2 && target is { Launch: true, Address: "emulator-5556" }, "find stopped LDPlayer by saved index");
    Check(commands.SequenceEqual(["list2"]), "discovery never launches an emulator");
    var started = await connection.ConnectAsync(target!, default);
    Check(started == connected && commands[1] == "launch --index 1" && commands[^1].EndsWith("getprop sys.boot_completed"), "start and await Android");
    commands.Clear();
    try
    {
        await connection.ConnectAsync(target!, new CancellationToken(true));
        throw new Exception("Cancelled launch was accepted");
    }
    catch (OperationCanceledException)
    {
        Check(commands.Count == 0, "cancellation before launching");
    }

    list = "";
    choices = await connection.ResolveAsync([ld], [], portable, default);
    Check(choices is [{ Address: "emulator-5554", Launch: false }], "fallback to ADB when list2 is unavailable");
}
finally
{
    temp.Delete(true);
}

var tasks = BattleQueue.ReadPipeline();
BattleQueue.SetStage(tasks, "OF-10");
BattleQueue.SetStage(tasks, "OF-1");
foreach (var name in new[] { "ADClick", "ADVerified", "ADResult" })
{
    Check(tasks[name]!["text"]![0]!.ToString() == "OF-1" && tasks[name]!["fullMatch"]!.GetValue<bool>(), $"exact stage for {name}");
}

foreach (var (name, definition) in tasks)
{
    foreach (var field in new[] { "next", "onErrorNext", "exceededNext", "sub" })
    {
        foreach (var next in definition![field]?.AsArray() ?? [])
        {
            var target = next!.ToString();
            Check(target == "#self" || tasks.ContainsKey(target), $"{name} leaves the private pipeline via {target}");
        }
    }
}

Check(tasks["LastOrCurBattleBegin"]!["baseTask"]!.ToString() == "#none", "disable last stage");
Check(tasks["ADPrepareStartButton1"]!["action"]!.ToString() == "DoNothing", "no click from Fight");
Check(tasks["ADOne"]!["fullMatch"]!.GetValue<bool>() && tasks["ADOne"]!["text"]![0]!.ToString() == "1", "require one run");
Check(tasks["ADConfirm"]!["maxTimes"]!.GetValue<int>() == 1, "no repeat");

var attempt = new BattleQueue.Attempt("OF-1", _ => { });
var code = JsonNode.Parse("""{"text":"OF-1"}""");
attempt.OnEvent("ADVerified", code);
attempt.OnEvent("ADEnabled", null);
attempt.OnEvent("FightTimes", JsonNode.Parse("""{"series":1,"sanity_cost":18}"""));
Check(!attempt.Ready, "missing multiplier");
attempt.OnEvent("ADSeriesIcon", JsonNode.Parse("""{"rect":[950,580,21,19]}"""));
Check(attempt.Ready, "single run");
attempt.OnEvent("FightTimes", JsonNode.Parse("""{"series":10,"sanity_cost":180}"""));
Check(!attempt.Ready, "reject multiple runs");
attempt.OnEvent("FightTimes", JsonNode.Parse("""{"series":1,"sanity_cost":18}"""));
attempt.OnEvent("ADConfirm", null);
attempt.OnEvent("ADResult", JsonNode.Parse("""{"text":"OF-10"}"""));
attempt.OnEvent("ADThreeStars", null);
Check(!attempt.Success, "wrong stage");
attempt.OnEvent("ADResult", code);
Check(attempt.Success, "three stars");
attempt.OnEvent("ADFailed", null);
Check(!attempt.Success, "failure overrides stars");
foreach (var node in new[] { "ADOffline", "ADLost", "ADMedicine", "ADStone", "ADNoStone", "ADTimeout" })
{
    try
    {
        attempt.OnEvent(node, null);
        throw new Exception($"Did not stop on {node}");
    }
    catch (InvalidOperationException)
    {
    }
}

Console.WriteLine("Settings, emulator detection, connection, stage input and result checks passed.");

// 在 Windows 发布目录验证真实内核。只入队，不连接模拟器或开始作战。
if (args is [var directory])
{
    var overlay = Directory.CreateTempSubdirectory();
    try
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        var adbFile = Path.Combine(overlay.FullName, "adb.exe");
        File.WriteAllText(adbFile, "");
        var config = new Settings { Address = "emulator-5554", AdbPath = adbFile };
        var runtime = Settings.FindBundledDirectory(Path.GetDirectoryName(root)!);
        var validated = config.Validate(runtime);
        Check(validated.MaaDir == root, "use the extracted runtime without any configured MAA directory");
        using var core = new MaaCore(validated, AppContext.BaseDirectory);
        var path = overlay.CreateSubdirectory(Path.Combine("resource", "tasks"));
        tasks["ADOne"]!["roi"] = new JsonArray(970, 570, 32, 32);
        File.WriteAllText(Path.Combine(path.FullName, "AutoDeploy.json"), tasks.ToJsonString());
        MaaCore.LoadResources(overlay.FullName);
        Check(core.Append("Fight", BattleQueue.Prepare) > 0, "prepare task");
        Check(core.Append("Custom", BattleQueue.Battle) > 0, "battle task");
        Console.WriteLine("MaaCore and Auto Deploy pipeline loaded.");
    }
    finally
    {
        overlay.Delete(true);
    }
}
