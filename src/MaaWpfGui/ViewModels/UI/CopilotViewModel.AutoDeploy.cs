// <copyright file="CopilotViewModel.AutoDeploy.cs" company="MaaAssistantArknights">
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

#nullable enable
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using MaaWpfGui.Constants;
using MaaWpfGui.Constants.Enums;
using MaaWpfGui.Helper;
using MaaWpfGui.Main;
using MaaWpfGui.Models;
using MaaWpfGui.Models.AsstTasks;
using MaaWpfGui.States;
using MaaWpfGui.Utilities;
using MaaWpfGui.ViewModels.Items;
using Stylet;
using StageStatus = MaaWpfGui.ViewModels.Items.AutoDeployItemViewModel.StageStatus;

namespace MaaWpfGui.ViewModels.UI;

public partial class CopilotViewModel
{
    private readonly ObservableCollection<LogItemViewModel> _autoDeployLogs = [];
    private readonly Dictionary<int, AutoDeployItemViewModel> _autoDeployTasks = [];

    [PropertyDependsOn(nameof(CopilotTabIndex))]
    public bool IsAutoDeploy => CopilotTabIndex == 4;

    public string AutoDeployStages
    {
        get => field;
        set {
            if (_runningState.GetIdle() && SetAndNotify(ref field, value))
            {
                AutoDeployItems = ParseAutoDeployStages(value);
            }
        }
    } = string.Empty;

    public AutoDeployItemViewModel[] AutoDeployItems { get => field; private set => SetAndNotify(ref field, value); } = [];

    [GeneratedRegex(@"[\s,，;；、]+")]
    private static partial Regex StageSeparatorRegex();

    [GeneratedRegex(@"[\u2010-\u2014\u2212]")]
    private static partial Regex StageDashRegex();

    // 只读取当前地图上显示的编号，不解析切换难度的后缀。
    [GeneratedRegex(@"^[A-Z0-9]+(?:-[A-Z0-9]+)*-[A-Z]*[0-9]+$")]
    private static partial Regex AutoDeployStageRegex();

    private static AutoDeployItemViewModel[] ParseAutoDeployStages(string input) =>
        StageSeparatorRegex().Split(StageDashRegex().Replace(input.Normalize(NormalizationForm.FormKC).ToUpperInvariant(), "-"))
            .Where(stage => stage.Length > 0)
            .Select((stage, index) => new AutoDeployItemViewModel(index + 1, stage))
            .ToArray();

    private bool PrepareAutoDeploy()
    {
        _autoDeployLogs.Clear();
        AutoDeployItems = ParseAutoDeployStages(AutoDeployStages);
        foreach (var item in AutoDeployItems)
        {
            if (!AutoDeployStageRegex().IsMatch(item.Stage))
            {
                item.Status = StageStatus.Unsupported;
                LogAutoDeployItem(item);
            }
        }

        if (AutoDeployItems.Any(item => item.Status == StageStatus.Waiting))
        {
            return true;
        }

        AddLog(LocalizationHelper.GetString("Copilot.AutoDeploy.Input"), UiLogColor.Warning);
        return false;
    }

    private bool StartAutoDeploy()
    {
        // 一次启动整个队列，按 Core 任务 ID 区分同一关卡的多次输入。
        foreach (var item in AutoDeployItems.Where(item => item.Status == StageStatus.Waiting))
        {
            var task = new AsstFightTask {
                Stage = item.Stage,
                StrictAutoDeploy = true,
                CurrentMapOnly = true,
                MaxTimes = 1,
                Series = 1,
                ServerType = Instances.SettingsViewModel.ServerType,
                ClientType = SettingsViewModel.GameSettings.ClientType,
            };
            var result = Instances.AsstProxy.AsstAppendTaskWithEncoding(AsstProxy.TaskType.Copilot, task);
            if (result.IsSuccess)
            {
                _autoDeployTasks.Add(result.TaskId, item);
            }
            else
            {
                item.Status = StageStatus.AppendFailed;
                LogAutoDeployItem(item);
            }
        }

        return _autoDeployTasks.Count > 0 && Instances.AsstProxy.AsstStart();
    }

    private void OnAutoDeployStatusChanged(int taskId, TaskItemStatus status)
    {
        if (!_autoDeployTasks.TryGetValue(taskId, out var item))
        {
            return;
        }

        if (status == TaskItemStatus.InProgress)
        {
            item.Status = StageStatus.Navigating;
            LogAutoDeployItem(item);
        }
        else if (status is TaskItemStatus.Completed or TaskItemStatus.Error)
        {
            _autoDeployTasks.Remove(taskId);
            item.Finish();
            LogAutoDeployItem(item);
        }
    }

    private void OnAutoDeploySubTask(AsstMsg type, AsstSubTaskMsg? msg)
    {
        if (msg is not { TaskChain: "Fight" } || !_autoDeployTasks.TryGetValue(msg.TaskId, out var item))
        {
            return;
        }

        if (type == AsstMsg.SubTaskExtraInfo && msg.What == "AutoDeployResult")
        {
            item.RecordResult((string?)msg.Details?["stage"]?["stageCode"], (int?)msg.Details?["stars"]);
            return;
        }

        if (type != AsstMsg.SubTaskStart || msg.SubTask != "ProcessTask")
        {
            return;
        }

        switch ((string?)msg.Details?["task"])
        {
            case "AutoDeployBegin":
                item.Status = StageStatus.Checking;
                break;
            case "StartButton2":
                item.Status = StageStatus.Fighting;
                LogAutoDeployItem(item);
                break;
            case "AbandonAction":
            case "FightMissionFailed":
            case "FightMissionFailedAndStop":
                item.Status = StageStatus.BattleFailed;
                break;
            case "UseMedicine":
            case "UseStone":
            case "NoStone":
                item.Status = StageStatus.NoSanity;
                if (!_runningState.GetStopping())
                {
                    _ = Stop();
                }

                break;
            case "OfflineConfirm":
            case "OfflineConfirmAfterBattle":
                // AsstProxy 已统一发起停止。
                item.Status = StageStatus.Disconnected;
                break;
        }
    }

    private void OnAutoDeployRunStateChanged(object? sender, RunningState.RunningStateChangedEventArgs e)
    {
        if (e.OldState.Owner != RunOwner.Copilot || !e.NewState.Idle)
        {
            return;
        }

        Execute.OnUIThread(() => {
            if (!IsAutoDeploy)
            {
                return;
            }

            foreach (var item in AutoDeployItems)
            {
                if (item.Status == StageStatus.Waiting)
                {
                    item.Status = StageStatus.Skipped;
                }
                else if (item.Status is StageStatus.Navigating or StageStatus.Checking or StageStatus.Fighting)
                {
                    item.Status = Instances.AsstProxy.Connected ? StageStatus.Stopped : StageStatus.Disconnected;
                }
            }

            foreach (var item in _autoDeployTasks.Values.Where(item => item.Status != StageStatus.Skipped))
            {
                LogAutoDeployItem(item);
            }

            _autoDeployTasks.Clear();
        });
    }

    private void LogAutoDeployItem(AutoDeployItemViewModel item) =>
        AddLog($"#{item.Number}  {item.Stage} · {item.StatusText}", item.Color);

    internal (string Message, bool HasErrors) GetAutoDeploySummary()
    {
        var completed = AutoDeployItems.Count(item => item.Status == StageStatus.Success);
        return (LocalizationHelper.GetStringFormat("Copilot.AutoDeploy.Summary", completed, AutoDeployItems.Length), completed != AutoDeployItems.Length);
    }
}
