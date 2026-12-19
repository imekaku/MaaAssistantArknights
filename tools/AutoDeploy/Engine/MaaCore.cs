// <copyright file="MaaCore.cs" company="MaaAssistantArknights">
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
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Threading.Channels;

namespace AutoDeploy;

// MaaCore 的资源和用户目录是进程全局的。每次队列由单独的工作进程持有一个实例。
internal sealed class MaaCore : IDisposable
{
    private readonly Channel<(Message Type, string Json)> _events = Channel.CreateUnbounded<(Message, string)>();
    private readonly Callback _callback;
    private readonly nint _handle;

    public MaaCore(Settings settings, string dataDir)
    {
        var assembly = typeof(MaaCore).Assembly;
        var filename = OperatingSystem.IsWindows() ? "MaaCore.dll" : OperatingSystem.IsMacOS() ? "libMaaCore.dylib" : "libMaaCore.so";
        var library = NativeLibrary.Load(Path.Combine(settings.MaaDir, filename), assembly,
            DllImportSearchPath.UseDllDirectoryForDependencies | DllImportSearchPath.System32);
        NativeLibrary.SetDllImportResolver(assembly, (name, _, _) => name == "MaaCore" ? library : 0);

        Directory.CreateDirectory(dataDir);
        if (AsstSetUserDir(dataDir) == 0)
        {
            throw new InvalidOperationException("无法初始化独立数据目录。");
        }

        LoadResources(settings.MaaDir);
        var cache = Path.Combine(settings.MaaDir, "cache");
        if (Directory.Exists(Path.Combine(cache, "resource")))
        {
            LoadResources(cache);
        }

        if (settings.Client is not ("Official" or "Bilibili"))
        {
            var global = Path.Combine("resource", "global", settings.Client);
            LoadResources(Path.Combine(settings.MaaDir, global));
            if (Directory.Exists(Path.Combine(cache, global, "resource")))
            {
                LoadResources(Path.Combine(cache, global));
            }
        }

        _callback = (type, data, _) => _events.Writer.TryWrite((type, Marshal.PtrToStringUTF8(data) ?? "{}"));
        _handle = AsstCreateEx(_callback, 0);
        if (_handle == 0)
        {
            throw new InvalidOperationException("无法创建 MaaCore 实例。");
        }
    }

    public static void LoadResources(string directory)
    {
        if (AsstLoadResource(directory) == 0)
        {
            throw new InvalidOperationException($"加载资源失败，请检查 MAA 版本和资源是否完整：{directory}");
        }
    }

    public async Task ConnectAsync(Settings settings, CancellationToken token)
    {
        // 不结束共享的 ADB 服务，即使原配置开启了退出时关闭 ADB。
        if (AsstSetInstanceOption(_handle, 2, settings.Touch) == 0 ||
            AsstSetInstanceOption(_handle, 4, settings.AdbLite ? "1" : "0") == 0 ||
            AsstSetInstanceOption(_handle, 5, "0") == 0 ||
            (settings.Preset is "Androws" or "WSA" && AsstSetInstanceOption(_handle, 6, settings.Client) == 0))
        {
            throw new InvalidOperationException("当前内核不支持所选连接设置。");
        }

        token.ThrowIfCancellationRequested();
        var call = AsstAsyncConnect(_handle, settings.AdbPath, settings.Address, settings.Preset, 0);
        if (call == 0)
        {
            throw new InvalidOperationException("无法发起连接。");
        }

        while (true)
        {
            var (type, data) = await ReadAsync(token);
            if (type == Message.AsyncCallInfo && (int?)data["async_call_id"] == call)
            {
                if ((bool?)data["details"]?["ret"] != true)
                {
                    throw new InvalidOperationException($"连接 {settings.Address} 失败，请检查 ADB 路径、地址和模拟器。");
                }

                return;
            }
        }
    }

    public async Task<bool> RunAsync(string type, string parameters, Action<string, JsonNode?> onEvent, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var id = AsstAppendTask(_handle, type, parameters);
        if (id == 0 || AsstStart(_handle) == 0)
        {
            throw new InvalidOperationException($"无法启动 {type}，请检查内核和资源版本。");
        }

        while (true)
        {
            var (message, data) = await ReadAsync(token);
            if ((int?)data["taskid"] != id)
            {
                continue;
            }

            var details = data["details"];
            switch (message)
            {
                case Message.SubTaskStart when (details?["task"] is JsonNode task):
                    onEvent(task.ToString(), details?["result"]);
                    break;
                case Message.SubTaskExtraInfo when data["what"]?.ToString() == "FightTimes":
                    onEvent("FightTimes", details);
                    break;
                case Message.SubTaskError when data["what"]?.ToString() == "UnknownTask":
                    throw new InvalidOperationException("缺少识别任务，请检查官方资源和工具版本。");
                case Message.TaskChainError when (details?["error"] != null):
                    throw new InvalidOperationException($"内核异常：{details?["error"]}");
                case Message.TaskChainCompleted:
                case Message.TaskChainError:
                    // 任务完成回调早于工作线程空闲。此时不能重载资源或提交下一项。
                    while (AsstRunning(_handle) != 0)
                    {
                        await Task.Delay(30, token);
                    }

                    return message == Message.TaskChainCompleted;
            }
        }
    }

    public void Dispose()
    {
        AsstStop(_handle);
        AsstDestroy(_handle);
        GC.KeepAlive(_callback);
    }

    private async Task<(Message, JsonNode)> ReadAsync(CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(2));
        (Message type, string json) entry;
        try
        {
            entry = await _events.Reader.ReadAsync(timeout.Token);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new TimeoutException("等待 MaaCore 响应超时。");
        }

        token.ThrowIfCancellationRequested();
        var data = JsonNode.Parse(entry.json) ?? throw new InvalidDataException("内核回调为空。");
        if (entry.type is Message.InternalError or Message.InitFailed or Message.TaskChainStopped)
        {
            throw new InvalidOperationException("内核停止了任务，请检查独立日志。");
        }

        if (entry.type == Message.ConnectionInfo && data["what"]?.ToString() is
            "Disconnect" or "Reconnecting" or "ResolutionChanged" or "ResolutionError" or "UnsupportedResolution" or "ScreencapFailed")
        {
            throw new InvalidOperationException($"模拟器连接或截图异常：{data["what"]}");
        }

        return (entry.type, data);
    }

    private enum Message
    {
        InternalError = 0,
        InitFailed = 1,
        ConnectionInfo = 2,
        AsyncCallInfo = 4,
        TaskChainError = 10000,
        TaskChainCompleted = 10002,
        TaskChainStopped = 10004,
        SubTaskError = 20000,
        SubTaskStart = 20001,
        SubTaskExtraInfo = 20003,
    }

    private delegate void Callback(Message message, nint json, nint arg);

    [DllImport("MaaCore")]
    private static extern byte AsstSetUserDir([MarshalAs(UnmanagedType.LPUTF8Str)] string directory);

    [DllImport("MaaCore")]
    private static extern byte AsstLoadResource([MarshalAs(UnmanagedType.LPUTF8Str)] string directory);

    [DllImport("MaaCore")]
    private static extern nint AsstCreateEx(Callback callback, nint arg);

    [DllImport("MaaCore")]
    private static extern byte AsstSetInstanceOption(nint handle, int key, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);

    [DllImport("MaaCore")]
    private static extern int AsstAsyncConnect(nint handle, [MarshalAs(UnmanagedType.LPUTF8Str)] string adb,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string address, [MarshalAs(UnmanagedType.LPUTF8Str)] string config, byte block);

    [DllImport("MaaCore")]
    private static extern int AsstAppendTask(nint handle, [MarshalAs(UnmanagedType.LPUTF8Str)] string type,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string parameters);

    [DllImport("MaaCore")]
    private static extern byte AsstStart(nint handle);

    [DllImport("MaaCore")]
    private static extern byte AsstRunning(nint handle);

    [DllImport("MaaCore")]
    private static extern byte AsstStop(nint handle);

    [DllImport("MaaCore")]
    private static extern void AsstDestroy(nint handle);
}
