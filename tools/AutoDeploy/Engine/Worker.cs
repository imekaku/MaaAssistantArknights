// <copyright file="Worker.cs" company="MaaAssistantArknights">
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

using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;

namespace AutoDeploy;

internal static class Worker
{
    public const string Argument = "--auto-deploy-worker";
    private const string Prefix = "AutoDeploy:";

    // 同一 EXE 的子进程负责加载原生依赖。空闲时不占用官方 DLL，也可直接更换安装目录或客户端。
    public static async Task RunAsync(Settings settings, Action<Update> report, CancellationToken token)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!, Argument)
        {
            UseShellExecute = false,
            WorkingDirectory = settings.MaaDir,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = Encoding.UTF8,
        };
        using var process = Process.Start(start) ?? throw new InvalidOperationException("无法启动作战进程。");
        // 正常停止先让内核清理连接。若 ADB 调用卡住，只结束助手自己的工作进程。
        using var grace = new CancellationTokenSource();
        using var registration = token.Register(() =>
        {
            grace.CancelAfter(TimeSpan.FromSeconds(15));
            process.StandardInput.BaseStream.Close();
        });
        try
        {
            await process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(settings));
            string? error = null;
            while (await process.StandardError.ReadLineAsync().WaitAsync(grace.Token) is { } line)
            {
                if (!line.StartsWith(Prefix, StringComparison.Ordinal))
                {
                    continue;
                }

                var update = JsonSerializer.Deserialize<Update>(line[Prefix.Length..])!;
                if (update.Index < 0 && update.State == StageState.Failed)
                {
                    error = update.Text;
                }

                report(update);
            }

            await process.WaitForExitAsync(grace.Token);
            token.ThrowIfCancellationRequested();
            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException(error ?? $"作战进程异常退出 ({process.ExitCode})，请检查 MAA 版本和独立日志。");
            }
        }
        catch (IOException) when (token.IsCancellationRequested)
        {
            throw new OperationCanceledException(token);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.StandardInput.BaseStream.Close();
                if (grace.IsCancellationRequested)
                {
                    process.Kill();
                }
            }
        }
    }

    public static async Task<int> MainAsync()
    {
        using var input = new StreamReader(Console.OpenStandardInput(), Encoding.UTF8);
        using var output = new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(false)) { AutoFlush = true };
        using var stop = new CancellationTokenSource();
        void Report(Update item) => output.WriteLine(Prefix + JsonSerializer.Serialize(item));
        try
        {
            var settings = JsonSerializer.Deserialize<Settings>(input.ReadLine()!)!.Validate();
            // 父窗口停止、关闭或意外退出都会关闭管道。
            _ = Task.Run(() =>
            {
                input.ReadLine();
                stop.Cancel();
            });
            await new BattleQueue(Report).RunAsync(settings, stop.Token);
            return 0;
        }
        catch (OperationCanceledException)
        {
            return 2;
        }
        catch (Exception e)
        {
            var error = e switch
            {
                BadImageFormatException => "无法加载 MaaCore，请检查助手版本是否适合当前 Windows 架构。",
                DllNotFoundException or EntryPointNotFoundException => "无法加载 MaaCore，请检查同架构的 Microsoft Visual C++ 运行库是否已安装。",
                _ => e.Message,
            };
            Report(new(-1, error, StageState.Failed));
            return 1;
        }
    }
}
