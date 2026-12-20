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
    private readonly EmulatorConnection _connection = new();
    private CancellationTokenSource? _detecting;
    private CancellationTokenSource? _run;
    private bool _offerLaunch;
    private bool _closing;
    private Settings Current => (Settings)DataContext;

    public MainWindow()
    {
        InitializeComponent();
        if (Settings.BundledDirectory != null)
        {
            CoreFolder.Visibility = Visibility.Collapsed;
        }

        Client.ItemsSource = Settings.Clients;
        Touch.ItemsSource = Settings.TouchModes;
        Preset.ItemsSource = new[] { "General", "BlueStacks", "MuMuEmulator12", "LDPlayer", "Androws", "AVD", "Nox", "XYAZ", "WSA", "Compatible", "SecondResolution", "MuMuArm", "ModAVD", "ARPS" };
        QueueList.ItemsSource = _rows;
        DataContext = Settings.Load();
        Loaded += async (_, _) =>
        {
            Preview();
            StageInput.Focus();
            if (Current.AutoDetect)
            {
                await DetectAsync();
            }
        };
    }

    private async void Detect(object sender, RoutedEventArgs e)
    {
        if (_detecting != null)
        {
            _detecting.Cancel();
            return;
        }

        await DetectAsync(refresh: true);
    }

    private void ResetDetection()
    {
        _offerLaunch = false;
        DetectButton.Content = "检测连接";
        TargetPicker.Visibility = Visibility.Collapsed;
        TargetPicker.ItemsSource = null;
    }

    private async void ChangeDetection(object sender, RoutedEventArgs e)
    {
        ResetDetection();
        if (Current.AutoDetect && (sender == AutoDetect || Current.AutoStartLdPlayer))
        {
            await DetectAsync();
        }
        else
        {
            Status.Text = Current.AutoDetect ? "已关闭雷电自动启动。" : "将使用手动连接设置。";
        }
    }

    private async void SelectTarget(object sender, RoutedEventArgs e)
    {
        if (TargetPicker.SelectedItem is Emulator selected)
        {
            await DetectAsync(selected);
        }
    }

    private async Task<bool> DetectAsync(Emulator? target = null, bool refresh = false)
    {
        if (_detecting != null || _run != null)
        {
            return false;
        }

        using var detection = _detecting = new CancellationTokenSource();
        var token = detection.Token;
        var settings = Current with { };
        var launchRequested = (settings.AutoDetect && settings.AutoStartLdPlayer) || (refresh && _offerLaunch) || target?.Launch == true;
        ResetDetection();
        DetectButton.Content = "取消连接";
        Options.IsEnabled = RunButton.IsEnabled = false;
        Status.Text = "正在检测模拟器…";
        try
        {
            if (target == null)
            {
                var choices = await Task.Run(() => _connection.FindAsync(settings, token), token);
                token.ThrowIfCancellationRequested();
                if (choices.Count == 0)
                {
                    Status.Text = "未检测到模拟器。启动后点击 ｢检测连接｣，或手动配置 ADB。";
                    return false;
                }

                target = Emulator.Select(choices, settings, refresh);
                if (target == null)
                {
                    TargetPicker.ItemsSource = choices;
                    TargetPicker.Visibility = Visibility.Visible;
                    Status.Text = "请在上方选择要连接的模拟器实例。";
                    return false;
                }
            }

            if (target.Launch && !launchRequested)
            {
                _offerLaunch = true;
                Status.Text = "已找到雷电模拟器，点击 ｢启动雷电｣ 即可启动并连接。";
                return false;
            }

            Status.Text = target.Launch ? $"正在启动 {target.Name}，等待 ADB 就绪…" : $"正在连接 {target.Name} · {target.Address}…";
            var connected = await Task.Run(() => _connection.ConnectAsync(target, token), token);
            token.ThrowIfCancellationRequested();
            DataContext = Current with { AdbPath = connected.AdbPath, Address = connected.Address, Preset = connected.Preset };
            Status.Text = $"已连接 {connected.Name} · {connected.Address}，请在游戏中打开目标地图。";
            // 刚启动的模拟器尚未进入地图，等用户确认画面后再开始。
            return !target.Launch;
        }
        catch (OperationCanceledException)
        {
            Status.Text = "已取消连接。";
        }
        catch (Exception ex)
        {
            Status.Text = ex.Message;
        }
        finally
        {
            _detecting = null;
            Options.IsEnabled = true;
            DetectButton.Content = _offerLaunch ? "启动雷电" : "检测连接";
            RunButton.IsEnabled = _rows.Any(row => Settings.IsStage(row.Stage));
            if (_closing)
            {
                Close();
            }
        }

        return false;
    }

    private void SelectMaa(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "选择包含 MaaCore.dll 和 resource 的目录" };
        if (dialog.ShowDialog(this) == true)
        {
            ResetDetection();
            var selected = Current with { MaaDir = dialog.FolderName };
            DataContext = selected.ImportProfile() ?? selected;
        }
    }

    private void SelectAdb(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "选择模拟器使用的 ADB", Filter = "ADB 应用程序|*.exe" };
        if (dialog.ShowDialog(this) == true)
        {
            ResetDetection();
            DataContext = Current with { AdbPath = dialog.FileName, AutoDetect = false };
            Status.Text = "将使用手动连接设置。";
        }
    }

    private void Import(object sender, RoutedEventArgs e)
    {
        var source = Current;
        if (Settings.BundledDirectory != null)
        {
            var dialog = new OpenFolderDialog { Title = "选择要读取连接档案的 MAA 目录" };
            if (dialog.ShowDialog(this) != true)
            {
                return;
            }

            source = source with { MaaDir = dialog.FolderName };
        }

        if (source.ImportProfile() is { } settings)
        {
            ResetDetection();
            DataContext = settings;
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
        foreach (var stage in Settings.ParseStages(StageInput.Text))
        {
            var index = _rows.Count;
            var status = Settings.IsStage(stage)
                ? new Update(index, "等待中", StageState.Waiting)
                : new Update(index, "关卡编号格式不正确", StageState.Failed);
            _rows.Add(new Row(index + 1, stage, status));
        }

        Placeholder.Visibility = Empty.Visibility = _rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ClearButton.IsEnabled = StageInput.Text.Length > 0;
        RunButton.IsEnabled = _detecting == null && _rows.Any(row => row.Status.State == StageState.Waiting);
        CountLabel.Text = $"共 {_rows.Count} 项";
        if (_detecting == null && TargetPicker.Visibility != Visibility.Visible)
        {
            Status.Text = RunButton.IsEnabled ? "准备就绪" : "请输入有效的关卡编号。";
        }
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

        if (TargetPicker.IsVisible)
        {
            Status.Text = "请先选择模拟器实例，确认游戏画面后再开始作战。";
            return;
        }

        if (Current.AutoDetect && !await DetectAsync())
        {
            return;
        }

        Settings settings;
        try
        {
            Preview();
            if (!RunButton.IsEnabled)
            {
                return;
            }

            settings = Current.Validate();
            Current.Save();
        }
        catch (Exception ex)
        {
            Status.Text = ex.Message;
            return;
        }

        using var run = _run = new CancellationTokenSource();
        Options.IsExpanded = false;
        TargetPicker.Visibility = Visibility.Collapsed;
        DetectButton.IsEnabled = Options.IsEnabled = StageInput.IsEnabled = ClearButton.IsEnabled = false;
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
            DetectButton.IsEnabled = RunButton.IsEnabled = Options.IsEnabled = StageInput.IsEnabled = ClearButton.IsEnabled = true;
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
        if (_detecting != null)
        {
            e.Cancel = _closing = true;
            _detecting.Cancel();
            return;
        }

        if (_run != null)
        {
            e.Cancel = _closing = true;
            Stop();
            return;
        }

        try
        {
            Current.Save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, ex.Message, "保存助手设置失败");
        }
    }

    private sealed record Row(int Number, string Stage, Update Status);
}
