// <copyright file="MainWindow.xaml.cs" company="MaaAssistantArknights">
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

using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace AutoDeploy;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<Row> _rows = [];
    private CancellationTokenSource? _run;
    private bool _closing;

    public MainWindow()
    {
        InitializeComponent();
        Client.ItemsSource = new[] { "官服", "B 服", "美服", "日服", "韩服", "繁中服" };
        Touch.ItemsSource = Settings.TouchModes;
        Preset.ItemsSource = new[] { "General", "BlueStacks", "MuMuEmulator12", "LDPlayer", "Androws", "AVD", "Nox", "XYAZ", "WSA", "Compatible", "SecondResolution", "MuMuArm", "ModAVD", "ARPS" };
        QueueList.ItemsSource = _rows;
        var settings = Settings.Load();
        ApplySettings(settings);
        StageInput.Text = settings.Stages;
        Preview();
        Options.IsExpanded = !Settings.IsInstallation(settings.MaaDir) || string.IsNullOrEmpty(settings.Address) || string.IsNullOrEmpty(settings.AdbPath);
        if (Options.IsExpanded)
        {
            Status.Text = "请选择 MAA 目录并检查连接设置。";
        }

        Loaded += (_, _) => StageInput.Focus();
    }

    private void ApplySettings(Settings settings)
    {
        MaaPath.Text = settings.MaaDir;
        AdbPath.Text = settings.AdbPath;
        Client.SelectedIndex = Math.Max(0, Array.IndexOf(Settings.Clients, settings.Client));
        Address.Text = settings.Address;
        Preset.Text = settings.Preset;
        Touch.SelectedIndex = Math.Max(0, Array.IndexOf(Settings.TouchModes, settings.Touch));
        AdbLite.IsChecked = settings.AdbLite;
    }

    private Settings ReadSettings() => new()
    {
        MaaDir = MaaPath.Text.Trim().Trim('"'),
        AdbPath = AdbPath.Text.Trim(),
        Address = Address.Text.Trim().Replace('：', ':'),
        Preset = Preset.Text.Trim(),
        Client = Settings.Clients[Client.SelectedIndex],
        Touch = Settings.TouchModes[Touch.SelectedIndex],
        AdbLite = AdbLite.IsChecked == true,
        Stages = StageInput.Text,
    };

    private void ConnectionChanged(object sender, RoutedEventArgs e)
    {
        if (Address != null)
        {
            ConnectionLabel.Text = $"{Client.SelectedItem}   ·   {(string.IsNullOrWhiteSpace(Address.Text) ? "未设置地址" : Address.Text)}";
        }
    }

    private void SelectMaa(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "选择官方 MAA 目录" };
        if (dialog.ShowDialog(this) == true)
        {
            MaaPath.Text = dialog.FolderName;
            Import(sender, e);
        }
    }

    private void SelectAdb(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "选择模拟器使用的 ADB", Filter = "ADB 应用程序|*.exe" };
        if (dialog.ShowDialog(this) == true)
        {
            AdbPath.Text = dialog.FileName;
        }
    }

    private void Import(object sender, RoutedEventArgs e)
    {
        if (ReadSettings().ImportProfile() is { } settings)
        {
            ApplySettings(settings);
            Status.Text = "已读取 MAA 当前档案的连接设置。";
        }
        else
        {
            Status.Text = "未读到 MAA 配置，请手动填写连接设置。";
        }
    }

    private void InputChanged(object sender, RoutedEventArgs e)
    {
        if (IsLoaded)
        {
            Preview();
        }
    }

    private void Preview()
    {
        _rows.Clear();
        foreach (var stage in ReadSettings().ParseStages())
        {
            var index = _rows.Count;
            var status = Settings.IsStage(stage)
                ? new Update(index, "等待中", StageState.Waiting)
                : new Update(index, "关卡编号格式不正确", StageState.Failed);
            _rows.Add(new Row(index + 1, stage, status));
        }

        Placeholder.Visibility = Empty.Visibility = _rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ClearButton.IsEnabled = StageInput.Text.Length > 0;
        RunButton.IsEnabled = _rows.Any(row => row.Status.State == StageState.Waiting);
        CountLabel.Text = $"共 {_rows.Count} 项";
        Status.Text = RunButton.IsEnabled ? "准备就绪" : "请输入有效的关卡编号。";
    }

    private void ClearInput(object sender, RoutedEventArgs e)
    {
        StageInput.Clear();
        StageInput.Focus();
    }

    private void Report(Update item)
    {
        if (item.Index < 0)
        {
            Status.Text = item.Text;
            return;
        }

        var row = _rows[item.Index] with { Status = item };
        _rows[item.Index] = row;
        QueueList.ScrollIntoView(row);
        CountLabel.Text = $"{row.Number} / {_rows.Count}";
        Status.Text = $"{row.Stage} · {item.Text}";
    }

    private async void RunOrStop(object sender, RoutedEventArgs e)
    {
        if (_run != null)
        {
            Stop();
            return;
        }

        Settings settings;
        try
        {
            Preview();
            settings = ReadSettings().Validate();
            settings.Save();
        }
        catch (Exception ex)
        {
            Options.IsExpanded = true;
            Status.Text = ex.Message;
            return;
        }

        using var run = _run = new CancellationTokenSource();
        Options.IsExpanded = false;
        Options.IsEnabled = StageInput.IsEnabled = ClearButton.IsEnabled = false;
        RunButton.Content = "停止作战";
        try
        {
            await Worker.RunAsync(settings, Report, run.Token);
            var succeeded = _rows.Count(row => row.Status.State == StageState.Success);
            Status.Text = $"作战结束，三星完成 {succeeded} 项，失败 {_rows.Count - succeeded} 项。";
        }
        catch (OperationCanceledException)
        {
            Status.Text = "已停止队列。";
        }
        catch (Exception ex)
        {
            Status.Text = ex.Message;
        }
        finally
        {
            for (var i = 0; i < _rows.Count; i++)
            {
                var row = _rows[i];
                if (row.Status.State is StageState.Waiting or StageState.Running)
                {
                    _rows[i] = row with { Status = new Update(i, row.Status.State == StageState.Waiting ? "已跳过" : "已停止", StageState.Stopped) };
                }
            }

            _run = null;
            RunButton.Content = "开始作战";
            RunButton.IsEnabled = Options.IsEnabled = StageInput.IsEnabled = ClearButton.IsEnabled = true;
            if (_closing)
            {
                Close();
            }
        }
    }

    private void Stop()
    {
        RunButton.IsEnabled = false;
        Status.Text = "正在停止…";
        _run?.Cancel();
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_run != null)
        {
            e.Cancel = _closing = true;
            Stop();
            return;
        }

        try
        {
            ReadSettings().Save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, ex.Message, "保存助手设置失败");
        }
    }

    private sealed record Row(int Number, string Stage, Update Status);
}
