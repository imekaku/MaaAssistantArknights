// <copyright file="Program.cs" company="MaaAssistantArknights">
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

using System.Windows;

namespace AutoDeploy;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args is [Worker.Argument])
        {
            return Worker.MainAsync().GetAwaiter().GetResult();
        }

        using var mutex = new Mutex(true, @"Local\MAA-AutoDeploy-Window", out var first);
        if (!first)
        {
            MessageBox.Show("代理指挥助手已经打开。", "代理指挥助手");
            return 0;
        }

        return new Application().Run(new MainWindow());
    }
}
