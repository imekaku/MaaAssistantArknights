// <copyright file="BattleQueue.cs" company="MaaAssistantArknights">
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
using System.Text.Json.Nodes;

namespace AutoDeploy;

public enum StageState
{
    Waiting,
    Running,
    Success,
    Failed,
    Stopped,
}

internal sealed record Update(int Index, string Text, StageState State = StageState.Running);

internal sealed class BattleQueue(Action<Update> report)
{
    internal const string Prepare = """{"stage":"","times":1,"series":1,"medicine":0,"stone":0,"medicine_expire_days":0}""";
    internal const string Battle = """{"task_names":["ADOffline","ADRecheck"]}""";

    internal static JsonObject ReadPipeline()
    {
        using var source = typeof(BattleQueue).Assembly.GetManifestResourceStream("AutoDeploy.Pipeline.json")!;
        return JsonNode.Parse(source)!.AsObject();
    }

    internal static void SetStage(JsonObject pipeline, string stage)
    {
        foreach (var key in new[] { "ADClick", "ADVerified", "ADResult" })
        {
            pipeline[key]!["text"] = new JsonArray(stage);
        }
    }

    public async Task RunAsync(Settings settings, CancellationToken token)
    {
        report(new(-1, "正在加载 MAA 资源…"));
        using var core = new MaaCore(settings, Settings.DataDir);
        report(new(-1, $"正在连接 {settings.Address}…"));
        await core.ConnectAsync(settings, token);
        var pipeline = ReadPipeline();
        var overlay = Directory.CreateTempSubdirectory("MAA-AutoDeploy-");
        try
        {
            var tasks = overlay.CreateSubdirectory(Path.Combine("resource", "tasks"));
            var stages = Settings.ParseStages(settings.Stages);
            string? loaded = null;
            for (var index = 0; index < stages.Length; index++)
            {
                token.ThrowIfCancellationRequested();
                var stage = stages[index];
                if (!Settings.IsStage(stage))
                {
                    report(new(index, "关卡编号格式不正确", StageState.Failed));
                    continue;
                }

                var attempt = new Attempt(stage, text => report(new(index, text)));
                try
                {
                    report(new(index, "在当前地图查找"));
                    SetStage(pipeline, stage);
                    LoadPipeline();
                    var prepared = await core.RunAsync("Fight", Prepare, attempt.OnEvent, token);
                    if (!prepared || !attempt.Ready)
                    {
                        report(new(index, attempt.PreparationError, StageState.Failed));
                        continue;
                    }

                    // 官方插件可能把未识别的倍率视为 1。按 FightSeries-Icon 的 rectMove 独立核验一次。
                    pipeline["ADOne"]!["roi"] = new JsonArray(attempt.IconX + 20, attempt.IconY - 10, 32, 32);
                    LoadPipeline();
                    await core.RunAsync("Custom", Battle, attempt.OnEvent, token);
                    report(new(index, attempt.Result, attempt.Success ? StageState.Success : StageState.Failed));
                }
                catch (OperationCanceledException)
                {
                    report(new(index, "已停止", StageState.Stopped));
                    throw;
                }
                catch (Exception e)
                {
                    report(new(index, e.Message, StageState.Failed));
                    throw;
                }
            }

            void LoadPipeline()
            {
                token.ThrowIfCancellationRequested();
                var json = pipeline.ToJsonString();
                if (loaded == json)
                {
                    return;
                }

                File.WriteAllText(Path.Combine(tasks.FullName, "AutoDeploy.json"), json);
                MaaCore.LoadResources(overlay.FullName);
                loaded = json;
            }
        }
        finally
        {
            overlay.Delete(true);
        }
    }

    internal sealed class Attempt(string stage, Action<string> progress)
    {
        private readonly HashSet<string> _seen = [];
        private bool _single;
        private bool _verified;
        private bool _matched;
        public int IconX { get; private set; }
        public int IconY { get; private set; }

        public bool Ready => _verified && _single && _seen.Contains("ADEnabled") &&
            IconX is > 0 and <= 1228 && IconY is >= 10 and <= 698;

        public string PreparationError => !_verified
            ? _seen.Contains("ADClick") ? "点击后未能核对关卡编号" : "当前地图未找到关卡"
            : !_seen.Contains("ADEnabled") ? "未解锁代理或无法启用" : "无法确认单次代理倍率或理智";

        private bool Failed => _seen.Contains("ADFailed") || _seen.Contains("ADAbandon");
        public bool Success => !Failed && _seen.Contains("ADConfirm") && _matched &&
            (_seen.Contains("ADThreeStars") || _seen.Contains("ADAdverse"));

        public string Result => Success ? "三星完成" : Failed ? "作战失败" :
            !_seen.Contains("ADReady") ? "关卡或代理状态已变化" :
            !_seen.Contains("ADOne") ? "未能确认 1 倍代理" :
            !_seen.Contains("ADConfirm") ? "未能进入战斗" :
            !_matched ? "未能核对结算关卡" : "未确认三星通关";

        public void OnEvent(string task, JsonNode? details)
        {
            _seen.Add(task);
            switch (task)
            {
                case "ADOffline" or "ADLost":
                    throw new InvalidOperationException("游戏连接中断，队列已停止。");
                case "ADMedicine" or "ADStone" or "ADNoStone":
                    throw new InvalidOperationException("理智不足，队列已停止。");
                case "ADTimeout":
                    throw new InvalidOperationException("等待战斗结束超时，已停止队列以免误操作。");
                case "ADVerified":
                    _verified = details?["text"]?.ToString() == stage;
                    progress("检查代理指挥");
                    break;
                case "FightTimes":
                    _single = (int?)details?["series"] == 1 && (int?)details?["sanity_cost"] >= 0;
                    break;
                case "ADSeriesIcon" when (details?["rect"] is JsonArray { Count: 4 } rect):
                    IconX = (int)rect[0]!;
                    IconY = (int)rect[1]!;
                    break;
                case "ADStart":
                    progress("准备出发");
                    break;
                case "ADConfirm":
                    progress("代理作战中");
                    break;
                case "ADEnd":
                    progress("核对结算");
                    break;
                case "ADResult":
                    _matched = details?["text"]?.ToString() == stage;
                    break;
            }
        }
    }
}
