// <copyright file="AutoDeployItemViewModel.cs" company="MaaAssistantArknights">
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
using System;
using MaaWpfGui.Constants;
using MaaWpfGui.Helper;
using MaaWpfGui.Utilities;
using Stylet;

namespace MaaWpfGui.ViewModels.Items;

public sealed class AutoDeployItemViewModel : PropertyChangedBase
{
    public enum StageStatus
    {
        Waiting,
        Navigating,
        Checking,
        Fighting,
        Success,
        Skipped,
        Stopped,
        Unsupported,
        NotFound,
        Unavailable,
        BattleFailed,
        Unconfirmed,
        NoSanity,
        Disconnected,
    }

    public AutoDeployItemViewModel(int number, string stage)
    {
        Number = number;
        Stage = stage;
        PropertyDependsOnUtility.InitializePropertyDependencies(this);
    }

    public int Number { get; }

    public string Stage { get; }

    public StageStatus Status { get => field; internal set => SetAndNotify(ref field, value); }

    [PropertyDependsOn(nameof(Status))]
    public string StatusText
    {
        get {
            var text = Status switch {
                StageStatus.Waiting => LocalizationHelper.GetString("Copilot.AutoDeploy.Waiting"),
                StageStatus.Navigating => LocalizationHelper.GetString("Copilot.AutoDeploy.Navigating"),
                StageStatus.Checking => LocalizationHelper.GetString("Copilot.AutoDeploy.Checking"),
                StageStatus.Fighting => LocalizationHelper.GetString("Copilot.AutoDeploy.Fighting"),
                StageStatus.Success => LocalizationHelper.GetString("Common.Success"),
                StageStatus.Skipped => LocalizationHelper.GetString("Common.Skipped"),
                StageStatus.Stopped => LocalizationHelper.GetString("TaskQueue.Stopped"),
                StageStatus.Unsupported => LocalizationHelper.GetString("Copilot.AutoDeploy.Unsupported"),
                StageStatus.NotFound => LocalizationHelper.GetString("Copilot.AutoDeploy.NotFound"),
                StageStatus.Unavailable => LocalizationHelper.GetString("Asst.Fight.UnableToAgent"),
                StageStatus.BattleFailed => LocalizationHelper.GetString("Copilot.AutoDeploy.BattleFailed"),
                StageStatus.Unconfirmed => LocalizationHelper.GetString("Copilot.AutoDeploy.Unconfirmed"),
                StageStatus.NoSanity => LocalizationHelper.GetString("Copilot.AutoDeploy.NoSanity"),
                StageStatus.Disconnected => LocalizationHelper.GetString("Asst.TaskQueue.GameDrop"),
                _ => throw new ArgumentOutOfRangeException(),
            };
            return IsFailure ? $"{LocalizationHelper.GetString("Common.Failed")} · {text}" : text;
        }
    }

    [PropertyDependsOn(nameof(Status))]
    public string Color => IsFailure ? UiLogColor.Error : Status switch {
        StageStatus.Success => UiLogColor.Success,
        StageStatus.Navigating or StageStatus.Checking or StageStatus.Fighting => UiLogColor.Info,
        _ => UiLogColor.Trace,
    };

    private bool IsFailure => Status is StageStatus.Unsupported or StageStatus.NotFound or StageStatus.Unavailable
        or StageStatus.BattleFailed or StageStatus.Unconfirmed or StageStatus.NoSanity or StageStatus.Disconnected;

    internal void RefreshLocalization() => NotifyOfPropertyChange(nameof(StatusText));

    internal void RecordResult(string? stageCode, int? stars)
    {
        if (Status != StageStatus.Fighting)
        {
            return;
        }

        // 难度后缀仅用于导航，结算页只显示关卡编号。
        var expected = Stage.EndsWith("-HARD", StringComparison.Ordinal) ? Stage[..^5]
            : Stage.EndsWith("-NORMAL", StringComparison.Ordinal) ? Stage[..^7] : Stage;
        Status = !string.Equals(expected, stageCode, StringComparison.OrdinalIgnoreCase) || stars is null
            ? StageStatus.Unconfirmed
            : stars == 3 ? StageStatus.Success : StageStatus.BattleFailed;
    }

    internal void Finish()
    {
        // 理智不足、未能开启代理等路径也可能正常结束任务链，只有结算回调可以判定成功。
        Status = Status switch {
            StageStatus.Navigating => StageStatus.NotFound,
            StageStatus.Checking => StageStatus.Unavailable,
            StageStatus.Fighting => StageStatus.Unconfirmed,
            _ => Status,
        };
    }
}
