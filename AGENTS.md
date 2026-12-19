# MAA 开发约定

- [贡献指南](docs/zh-cn/develop/development.md)：PR 目标为 `dev-v2`。`pr-checker.yml` 逐条检查提交前缀（如 `fix:`、`docs:`）并拒绝 merge commit。不要加 `Co-Authored-By`，日常改动不写 CHANGELOG。
- 提交前在根目录跑 `prek run --files <改动文件...>`（或 `pre-commit run --files ...`）。Markdown 用 markdownlint-cli2，不用 Prettier 或按 120 列重排。
- Windows 正式版和 Nightly 独立打包。改完整包或发布流程须同步 `.github/workflows/ci.yml` 和 `release-nightly-ota.yml`。

## 构建与验证

- 先 `git submodule update --init src/MaaUtils`（Windows 另加 `3rdparty/EmulatorExtras`），再 `python3 tools/maadeps-download.py`。脚本依赖 MaaUtils，默认检测本机；显式参数如 `arm64-osx`、`x64-windows`。
- `src/maa-cli`、`src/MaaMacGui`、`test` 是独立子模块。`test/` 是 MaaTestSet；手动工作流 `unit-tests.yml` 引用的 `unit_test/` 在本分支不存在。
- 桌面预设共用 `build/`。Linux/macOS 用 CMake ≥ 3.31（预设格式 v10）和 Ninja；Windows 用 CMake ≥ 4.2 和 VS 2026，`windows-x64-clang` 仅供 clangd。
- 本地用 Debug。例：`cmake --preset linux-x64` → `cmake --build --preset linux-x64-Debug --target MaaCore`。其他平台见 `cmake --list-presets=all`。MaaCore 用 `GLOB_RECURSE` 收集源文件，增删后重跑配置。
- macOS arm64 冒烟测试：`cmake --preset smoke-test` → `cmake --build --preset smoke-test` → `cmake --install build --config Debug`。改资源后重跑安装，测试读取 `install/resource/`。
- 单服跑 `./install/smoke_test YoStarJP`，五服跑 `sh tools/SmokeTesting/run_tests.sh`（日志在 `install/debug/`）。只验证资源加载和实例创建，不连接模拟器。外服参数和 `TaskData::syntax_check` 仅在 Debug 生效。
- Windows 用 `build/bin/Debug/MaaCore.dll` 离线验证截图：`python tools/maa_core_eval.py --mode report --tasks BattleStageName 1.png`，外服加 `--global YoStarJP` 等。

## MaaCore 与任务资源

- C API：`include/AsstCaller.h` → `src/MaaCore/AsstCaller.cpp`。新增对外任务在 `Assistant.cpp` 的 `Assistant::append_task` 注册，按 `TaskType` 分派到 `Task/Interface/` 下的 `set_params`。
- 流程跳转用[任务协议](docs/zh-cn/protocol/task-schema.md)的 `next`，不要手工串联 `ProcessTask`。`#self` 指当前任务，`A#next` 展开 A 的后继，`A#back` 得到 A。白名单外的自定义字段 `xxx` 须配 `xxx_Doc`。
- `AsstLoadResource` 接收 `resource/` 的**父目录**。例如从仓库根目录加载日服，先传 `.`，再传 `resource/global/YoStarJP`。WPF 还会在基础资源和外服资源后分别加载缓存，见 `AsstProxy.LoadResource()`。
- `TaskData::load` 递归合并 `resource/tasks/**/*.json`，同一层跨文件重名会失败。外服同名任务按字段覆盖；显式写 `baseTask` 会替换原定义，可用 `"baseTask": "#none"` 避免继承旧字段。
- 干员名、关卡名、数字的 OCR 纠错数据在 `resource/tasks/hotfix/ocr_replace.json`，`sync-resource.yml` 自动更新版本。改 `battle_data.json`、`item_index.json` 等生成逻辑看 `tools/ResourceUpdater/main.cpp`。
- 增删或替换 OCR `inference.onnx` 后，按 `tools/OcrNcnnConverter/convert_ocr_ncnn.py` 指定的 pnnx 版本运行该脚本并提交 `resource_android/`；加 `--check` 可免安装 pnnx 校验。

## C++（MaaCore）

- 格式化单文件用 `python3 tools/ClangFormatter/clang-formatter.py --input=<文件>`，clang-format 版本跟随钩子。五位以上整数写作 `65'535`。
- 用 UTF-8 `std::string`，不用 `u8""`。路径用 `asst::utils::path()` 或 `"xxx"_p`，仅在 Win32 边界转 `to_osstring`。
- `Utils/Logger.hpp` 用英文流式日志，如 `LogWarn << __FUNCTION__ << "msg" << var`。避免匿名命名空间影响日志定位。任务和配置错误记日志并返回失败值，避免抛异常。
- `meojson` 简单结构用 `MEO_JSONIZATION`；手写时在 `check_json` 做类型、范围和枚举校验，别靠 `from_json` 返回 false 报错。枚举名与下划线形式的 JSON 值不匹配时特化 `json::_reflection::enum_name_storage`。

## C# / WPF（MaaWpfGui）

- 单独构建 GUI（.NET 10）：`dotnet build src/MaaWpfGui/MaaWpfGui.csproj -c Debug -r win-x64`。勿用不带 `-r` 的 `-o` 覆盖自包含目录。此命令不构建 MaaCore；输出的 `resource/` 链接到源码目录。
- 纯 UI 验证用 `build\bin\Debug\MAA.exe --skip-core-init`，此模式禁用任务。遇 MSB3026/MSB3021 先检查该构建目录下的 MAA 进程。
- 新 `.cs` 按 `stylecop.json` 加版权头，`file=` 与文件名一致。警告按错误处理；XML 文档可省，写了须补齐参数、返回值和有效 `cref`。
- `App.xaml` 启动 Stylet。服务在 `Main/Bootstrapper.cs` 的 `ConfigureIoC` 注册，经 `Instances` 访问。GUI 调内核从 `Main/AsstProxy.cs` 追到 `Services/MaaService.cs` 的原生声明。
- `Views` 与 `ViewModels` 命名空间镜像，`XxxView` 配 `XxxViewModel`，`XxxUserControl` 配 `XxxUserControlModel`。交互用 `{s:Action 方法名}`，切回 UI 用 `Execute.OnUIThread*`。
- Fody 按 `PropertyChanged.FilterType` 织入通知。`MaaWpfGui.Configuration` 配置类用自动属性，普通 VM 用 `SetAndNotify`。
- 派生属性标 `[PropertyDependsOn(nameof(X))]` 并在构造函数调 `PropertyDependsOnUtility.InitializePropertyDependencies(this)`。
- `ConfigFactory` 负责迁移和防抖保存（全局界面设置 `Root.Gui`，当前档案 `CurrentConfig`）。持久化强类型对象，新增任务在 `BaseTask` 注册 `[JsonDerivedType]`。
- GUI 经 `SettingsViewModel.XxxSettings.X` 读设置；仅 TaskQueue 任务对象为切换任务直读 `CurrentConfig`。
- 英文结构化日志用 Serilog `Log.ForContext<T>()`；界面日志另走 `Instances.TaskQueueViewModel.AddLog` 或 `Instances.CopilotViewModel.AddLog`。

## XAML 与本地化

- XAML 用 `xstyler -f <文件>`，不传 `-c`。文本用 `controls:TextBlock`，需继承宿主样式的模板内用原生控件。滚动用 `hc:ScrollViewer` 并设 `IsInertiaEnabled="True"`。
- `Popup` 保持 `StaysOpen="True"`，点外部关闭交给 `PopupDismissController`。共用浮层以容器为锚点，`repeatClickTarget` 指向当前触发元素。
- `c:Binding` 引用枚举须显式指定 `Source`。`Setter.Value` 内单路径表达式不会自动转换类型，条件显隐用 `DataTrigger` 或显式 `Converter`，避免静默失效。
- 设置页新增区块复用 Expander + Border + UserControl 既有结构（样板见 `SettingsView.xaml`），否则破坏搜索过滤与折叠持久化。
- 本地化和主题 Brush 用 `DynamicResource`。固定下拉项用 `LocalizedObservableList<T>`，勿直接改 `Items`。外服未适配项加 `Common.NotAdapted` 后缀；语言或后缀显示条件变化时调 `RefreshLocalization()`。
- `Res/Localizations/*.xaml` 五语言 key 必须一致。沿用同界面的 `Domain[.Topic].Name` 前缀，提示加 `.Tip`，内联用 `{key=Xxx}`。长提示按句换行并标 `xml:space="preserve"`。
- 改 key 后跑 `python3 tools/SortLocalizationKeys.py`（只检查加 `--check`）及 `python3 tools/CheckLocalizationReferences.py`。
- `Error.Congratulations` 和 `Error.Solution.MoveMaaExeOutOfFolder` 同步到 `src/MaaAppHostStub/MaaAppHostStub.cpp`，跑 `python3 tools/CheckStubLocalization.py`。

## 文档维护

- 在 `docs/` 下用 `CI=true pnpm install --frozen-lockfile` 非交互安装，日常用 `pnpm dev` 预览。Node 和 pnpm 版本见 `docs/package.json` 的 `devEngines`。
- 以简中为准，同步 `zh-cn`、`zh-tw`、`en-us`、`ja-jp`、`ko-kr` 对应段落；原本缺段的语言保持现状并说明。新增页面五语言同名，frontmatter 带 `icon` 和 `order`，站内用相对链接。
- UI 以 WPF 为准，明日方舟 PC 端不进文档。未有官方译名时沿用各语言 UI，仍缺则用中文名加括号说明。
- 界面、注释和文档用半角 ｢｣，保留游戏字符串和专名原文。中日文遇文字或相邻引语时外侧留一格，遇标点或 Markdown 边界不留；英韩文不额外加空格。
- [VuePress 容器](docs/zh-cn/develop/documentation-guidelines.md) 写 `::: tip`，起止行、正文和 `::: field` 元数据行尾留两空格，空行前可省。列表结尾与闭合行之间留空行，闭合与开启同缩进。字段描述内需换行时单独一行写 `<br>`，上一行不加尾空格。
