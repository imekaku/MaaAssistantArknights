# 代理指挥助手 · Windows

`auto-fight` 分支只构建 ｢自动战斗 → 代理指挥｣。打开 `AutoDeploy.exe` 即可输入关卡编号，首次运行也直接显示作战队列。

**单文件版**：下载 `win-x64`（ARM 设备选 `win-arm64`）的 `AutoDeploy.exe`，放到任意目录运行。EXE 已包含 MaaCore、依赖 DLL 和 `resource`，无需另装 MAA 或选择内核目录。连接方式、关卡示例和停止条件见 [使用说明](tools/AutoDeploy/README.md)。

首次使用默认检测并连接模拟器。没有运行中的模拟器时，助手可以自动启动已安装的雷电。多开时优先使用上次连接的实例，无法确定目标时在主窗口选择。

## 构建

安装 .NET 10 SDK 后，在仓库根目录运行 `sh build.sh` 即可编译并打包。默认生成 `build/AutoDeploy/win-x64/AutoDeploy.exe`，完成后会打印 EXE 和所在目录的绝对路径。构建 Windows ARM64 版用 `sh build.sh win-arm64`。

也可以打开 `AutoDeploy.slnx`，或分别运行以下命令进行开发构建、自检和发布：

```shell
dotnet build
dotnet run --project tools/AutoDeploy/Tests/Checks.csproj
dotnet publish tools/AutoDeploy/AutoDeploy.csproj -c Release -r win-x64 -o build/AutoDeploy/win-x64
```

- 首次发布会下载 [官方 Windows 发行包](https://github.com/MaaAssistantArknights/MaaAssistantArknights/releases/tag/v6.23.5)，校验 SHA-256 后将 MaaCore、原生依赖和识别资源打入 EXE。下载缓存位于项目的 `obj/` 中。运行时由 .NET 自动解压和复用，无需联网下载内核。
- 构建 ARM64 版时把命令中的两个 `win-x64` 换成 `win-arm64`。普通 `dotnet build` 仅编译开发版本，打包请使用 `dotnet publish`。
- Windows CI 从单个 EXE 启动并检查解压结果，再用解压出的 `MaaRuntime` 目录运行 `Checks`，验证内核加载和任务入队。此检查不会连接模拟器。

## 代码入口

`tools/AutoDeploy/` 是唯一的应用项目。`MainWindow.xaml` 显示队列和可选连接设置，`Engine/EmulatorDiscovery.cs` 识别模拟器安装和进程，`Engine/EmulatorConnection.cs` 选择实例并检查 ADB。`Engine/Worker.cs` 将每次作战隔离到独立进程，`Engine/BattleQueue.cs` 和内嵌的 `Engine/Pipeline.json` 负责选关、代理检查和结算。`Engine/MaaCore.cs` 调用公开 C API。

本项目基于 [MaaAssistantArknights](https://github.com/MaaAssistantArknights/MaaAssistantArknights)，遵循 [AGPL-3.0](LICENSE)。`docs/` 和 `architecture.md` 保留完整版的参考资料，不参与助手构建。
