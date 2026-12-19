# 代理指挥助手

Windows 独立窗口。只需复制 `AutoDeploy.exe`，程序使用本机同架构的官方 MAA 内核、通用识别资源和模拟器 ADB。无需安装 .NET、修改 MAA 文件或导入作业。

## 使用

1. 将 `AutoDeploy.exe` 放在 `MAA.exe` 旁边或其下一级目录。也可以放在其他位置，在 ｢连接设置｣ 选择可信的官方 MAA 目录。
2. 首次运行会读取 `config/gui.new.json` 当前档案的连接地址、ADB 路径、连接配置、触控方式、ADB Lite 和客户端。确认窗口右上角的目标地址。没有档案时可直接填写。
3. 在游戏中手动进入活动地图，选择难度。输入 `OF-1, OF-2, OF-1` 这样的编号列表，点击 ｢开始作战｣。支持换行、空格、逗号、分号和重复编号。
4. 助手在当前地图左右滑动搜索，核对详情编号，开启游戏内已有的代理指挥并检查 1 倍。每项只出战一次，结算编号及三星都匹配才标为成功。不会导航到其他地图或切换难度。

找不到、不能代理或单关失败会继续下一项。理智不足或掉线时停止整队，不使用理智药或源石。点击 ｢停止作战｣ 只停止助手操作，已开始的游戏内代理仍会继续。

## 与官方 MAA 共用

- 两个程序可以同时打开。同时执行任务须使用不同模拟器实例和地址，避免双方抢操作。助手退出时不会关闭共享 ADB 服务。
- 助手只读取官方设置。自己的连接设置和上次输入保存在 `%LOCALAPPDATA%\MAA-AutoDeploy\settings.json`，内核日志在同目录的 `debug` 下。可用 ｢读取 MAA 当前档案｣ 再次同步连接设置。
- 仅支持模拟器 ADB 连接。依赖模拟器增强组件的触控模式导入时改用普通 ADB，不启动模拟器或游戏。
- 更新官方 MAA 前请先停止助手队列。更新到新目录时复制 EXE 或重选目录。内核接口、任务名和游戏布局变化可能需要适配。

## 构建

在仓库根目录使用 .NET 10 SDK 执行：

```shell
dotnet run --project tools/AutoDeploy/Tests/Checks.csproj
dotnet publish tools/AutoDeploy/AutoDeploy.csproj -c Release -r win-x64 -o build/AutoDeploy/win-x64
```

输出为 `build/AutoDeploy/win-x64/AutoDeploy.exe`。`auto-fight` 分支上的工具改动推送后也会触发独立的 `AutoDeploy for Windows` 工作流。

程序将 `Engine/Pipeline.json` 嵌入 EXE。每次运行队列时，在独立子进程中读取官方资源并加载临时任务。`Fight` 负责地图搜索和调节倍率，开始按钮只识别；收到倍率和图标回调后，才提交 `Custom` 复核并出战。`Fight` 和 `Custom` 均使用公开 C API，不依赖定制内核参数。
