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
var stages = settings.ParseStages();
Check(stages.SequenceEqual(["OF-1", "OF-2", "OF-1", "LS-4", "PR-A-1"]), "ordered stages");
Check(stages.All(Settings.IsStage), "stage format");
Check(!new[] { "OF-1@StartButton1", "OF-1-HARD", "OF--1", "StageBegin", "" }.Any(Settings.IsStage), "invalid stages");

var temp = Directory.CreateTempSubdirectory();
try
{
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
    File.Move(file, file + ".bak");
    File.WriteAllText(file, "{");
    Check(imported!.ImportProfile() == imported, "fall back to the backup when MAA is writing");
    temp.CreateSubdirectory("resource");
    File.WriteAllText(Path.Combine(temp.FullName, "MaaCore.dll"), "");
    File.WriteAllText(Path.Combine(temp.FullName, "adb.exe"), "");
    Check(imported.Validate().AdbPath == Path.Combine(temp.FullName, "adb.exe"), "resolve relative ADB path against MAA");
}
finally
{
    temp.Delete(true);
}

using var stream = typeof(BattleQueue).Assembly.GetManifestResourceStream("AutoDeploy.Pipeline.json")!;
var tasks = JsonNode.Parse(stream)!.AsObject();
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

Console.WriteLine("Settings, stage input and result checks passed.");
