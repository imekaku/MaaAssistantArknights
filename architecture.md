# MAA (MaaAssistantArknights) 架构图

## 1. 整体架构

```mermaid
flowchart TB
    subgraph UserLayer["用户层"]
        WPF["WPF GUI (C#)"]
        CLI["CLI / API"]
    end

    subgraph CoreLayer["核心层 (MaaCore - C++)"]
        Assistant["Assistant<br/>主控制器/任务调度"]

        subgraph Controller["Controller 设备控制"]
            Adb["AdbController<br/>ADB连接"]
            Win32["Win32Controller<br/>Windows窗口"]
            PlayTools["PlayToolsController<br/>macOS"]
            Minitouch["MinitouchController<br/>触控优化"]
        end

        subgraph TaskSystem["Task 任务系统"]
            InterfaceTask["InterfaceTask<br/>高阶任务接口"]
            ProcessTask["ProcessTask<br/>流程任务"]

            subgraph Interface["Interface 具体任务"]
                Copilot["CopilotTask<br/>自动战斗"]
                Fight["FightTask<br/>刷图"]
                Roguelike["RoguelikeTask<br/>肉鸽"]
                Infrast["InfrastTask<br/>基建"]
            end

            subgraph Battle["战斗相关"]
                BattleHelper["BattleHelper<br/>战斗辅助基类"]
                BattleProcess["BattleProcessTask<br/>战斗流程"]
                BattleFormation["BattleFormationTask<br/>编队"]
            end
        end

        subgraph Vision["Vision 图像识别"]
            Matcher["Matcher<br/>模板匹配"]
            OCRer["OCRer<br/>文字识别"]
            BattlefieldMatcher["BattlefieldMatcher<br/>战场分析"]
            BestMatcher["BestMatcher<br/>最佳匹配"]
        end

        subgraph Config["Config 配置"]
            TaskData["TaskData<br/>任务配置"]
            BattleData["BattleDataConfig<br/>战斗数据"]
            AvatarCache["AvatarCacheManager<br/>头像缓存"]
        end
    end

    subgraph DeviceLayer["设备层"]
        Emulator["安卓模拟器"]
        Win32Window["Windows窗口"]
        MacDevice["macOS设备"]
    end

    subgraph ResourceLayer["资源层"]
        TasksJson["tasks.json<br/>任务流水线"]
        Templates["Templates<br/>图像模板"]
        BattleDataJson["battle_data.json<br/>干员/关卡数据"]
        OCRModels["PaddleOCR<br/>OCR模型"]
    end

    WPF --> Assistant
    CLI --> Assistant

    Assistant --> Controller
    Assistant --> TaskSystem

    Controller --> Emulator
    Controller --> Win32Window
    Controller --> MacDevice

    InterfaceTask --> Interface
    Interface --> BattleHelper
    BattleProcess --> BattleHelper

    BattleHelper --> Vision
    BattleHelper --> Config

    Vision --> ResourceLayer
    Config --> ResourceLayer

    Adb --> Minitouch
```

## 2. 核心模块详解

### 2.1 Controller 架构

```mermaid
flowchart LR
    subgraph ControllerModule["Controller 模块"]
        ControllerAPI["ControllerAPI<br/>抽象接口"]

        subgraph Controllers["具体控制器"]
            AdbCtrl["AdbController"]
            Win32Ctrl["Win32Controller"]
            PlayToolsCtrl["PlayToolsController"]
            MinitouchCtrl["MinitouchController"]
            MaaFwCtrl["MaaFwAdbController"]
        end

        subgraph PlatformIO["PlatformIO 平台抽象"]
            NativeIO["NativeIO<br/>(Win32/Posix)"]
            AdbLiteIO["AdbLiteIO<br/>(TCP长连接)"]
        end
    end

    subgraph Operations["支持的操作"]
        Screencap["screencap()<br/>截图"]
        Click["click()<br/>点击"]
        Swipe["swipe()<br/>滑动"]
        InputText["input_text()<br/>输入文字"]
    end

    ControllerAPI --> Controllers
    Controllers --> PlatformIO
    ControllerAPI --> Operations
```

### 2.2 任务系统架构

```mermaid
flowchart TB
    subgraph TaskHierarchy["任务继承层次"]
        AbstractTask["AbstractTask<br/>抽象任务基类"]
        InterfaceTask["InterfaceTask<br/>接口任务基类"]
        ProcessTask["ProcessTask<br/>流程任务"]

        subgraph ConcreteTasks["具体任务实现"]
            CopilotTask["CopilotTask<br/>抄作业"]
            FightTask["FightTask<br/>刷图"]
            RoguelikeTask["RoguelikeTask<br/>集成战略"]
            InfrastTask["InfrastTask<br/>基建"]
        end

        subgraph BattleTasks["战斗相关任务"]
            BattleHelper["BattleHelper<br/>战斗辅助（Mixin）"]
            BattleProcessTask["BattleProcessTask<br/>战斗流程"]
            BattleFormationTask["BattleFormationTask<br/>编队"]
        end
    end

    AbstractTask --> InterfaceTask
    AbstractTask --> ProcessTask
    InterfaceTask --> ConcreteTasks

    BattleHelper -.-> BattleProcessTask
    BattleHelper -.-> BattleFormationTask

    ConcreteTasks --> BattleTasks
```

### 2.3 Vision 图像识别系统

```mermaid
flowchart LR
    subgraph VisionSystem["Vision 图像识别系统"]
        VisionHelper["VisionHelper<br/>识别基类"]

        subgraph Analyzers["分析器"]
            Matcher["Matcher<br/>单模板匹配"]
            MultiMatcher["MultiMatcher<br/>多模板匹配"]
            BestMatcher["BestMatcher<br/>最佳模板匹配"]
            OCRer["OCRer<br/>文字识别"]
            RegionOCRer["RegionOCRer<br/>区域OCR"]
        end

        subgraph BattleVision["战斗视觉"]
            BattlefieldMatcher["BattlefieldMatcher<br/>战场分析"]
            BattlefieldClassifier["BattlefieldClassifier<br/>战场分类"]
            OperNameAnalyzer["OperNameAnalyzer<br/>干员名字识别"]
        end
    end

    subgraph RecognitionTargets["识别目标"]
        Avatar["干员头像"]
        SkillReady["技能就绪状态"]
        Kills["杀敌数"]
        Cost["费用"]
        RoleIcon["职业图标"]
    end

    VisionHelper --> Analyzers
    VisionHelper --> BattleVision
    BattleVision --> RecognitionTargets
```

### 2.4 战斗操作流程

```mermaid
sequenceDiagram
    participant User as 用户/JSON配置
    participant Copilot as CopilotTask
    participant BattleProcess as BattleProcessTask
    participant BattleHelper as BattleHelper
    participant Controller as Controller
    participant Vision as Vision模块
    participant Device as 模拟器/设备

    User->>Copilot: 启动抄作业任务
    Copilot->>BattleProcess: 执行战斗流程
    BattleProcess->>BattleHelper: calc_tiles_info(关卡名)
    BattleHelper->>BattleHelper: 计算地图坐标映射

    BattleProcess->>BattleHelper: update_deployment(init=true)
    BattleHelper->>Controller: get_image() 截图
    Controller->>Device: screencap
    Device-->>Controller: 图像数据
    Controller-->>BattleHelper: cv::Mat
    BattleHelper->>Vision: BattlefieldMatcher 分析
    Vision->>Vision: 识别部署区干员头像/职业/状态
    Vision-->>BattleHelper: vector&lt;DeploymentOper&gt;

    loop 每个战斗动作
        BattleProcess->>BattleProcess: wait_condition(等待条件)
        BattleProcess->>BattleHelper: update_deployment() 更新状态

        alt 部署干员
            BattleProcess->>BattleHelper: deploy_oper(名字, 位置, 方向)
            BattleHelper->>BattleHelper: get_oper_rect_on_deployment() 获取缓存坐标
            BattleHelper->>Controller: swipe(起点, 终点) 拖动
            Controller->>Device: 执行滑动
        else 使用技能
            BattleHelper->>Controller: click(干员位置)
            BattleHelper->>Vision: is_skill_ready() 检查技能
            BattleHelper->>Controller: click(技能按钮)
        else 撤退
            BattleHelper->>Controller: click(干员位置)
            BattleHelper->>Controller: click(撤退按钮)
        end
    end
```

### 2.5 干员识别流程

```mermaid
flowchart TB
    subgraph RecognitionFlow["干员识别流程"]
        Start([开始]) --> Screenshot[截图 get_image]

        Screenshot --> BattlefieldMatch["BattlefieldMatcher::deployment_analyze"]

        subgraph Extraction["特征提取"]
            FindFlags["MultiMatcher 查找标记点"]
            ExtractAvatar["裁剪头像区域 avatar"]
            AnalyzeRole["BestMatcher 识别职业 role"]
            AnalyzeCooling["颜色分析判断是否冷却 cooling"]
            AnalyzeAvailable["亮度分析判断是否可用 available"]
        end

        BattlefieldMatch --> Extraction

        Extraction --> TemplateMatch["analyze_oper_with_cache<br/>模板匹配干员名字"]

        subgraph Matching["模板匹配"]
            CheckCache["对比缓存中的已知干员"]
            CheckAll["对比所有干员头像库"]
            Unknown["未知干员?"]
        end

        TemplateMatch --> Matching

        Unknown -->|是| OCRClick["点击干员打开详情页"]
        OCRClick --> OCRRec["OperNameAnalyzer OCR识别名字"]
        OCRRec --> CacheAvatar["加入头像缓存"]

        Unknown -->|否| End([返回干员列表])
        CacheAvatar --> End
    end
```

## 3. 数据流向

```mermaid
flowchart LR
    subgraph Input["输入"]
        UserConfig["用户配置<br/>(JSON/界面)"]
        GameScreen["游戏画面<br/>(截图)"]
    end

    subgraph Processing["处理"]
        Assistant["Assistant"]
        TaskQueue["任务队列"]
        ImageRecognition["图像识别"]
    end

    subgraph Output["输出"]
        TouchEvents["触摸事件<br/>(点击/滑动)"]
        Callback["回调通知<br/>(进度/结果)"]
    end

    subgraph Storage["存储"]
        TaskJSON["resource/tasks.json"]
        AvatarCache["头像缓存"]
        BattleData["战斗数据"]
    end

    UserConfig --> Assistant
    TaskJSON --> Assistant
    Assistant --> TaskQueue
    TaskQueue --> ImageRecognition
    GameScreen --> ImageRecognition
    ImageRecognition --> Storage
    ImageRecognition --> TouchEvents
    Assistant --> Callback
```

## 4. 模块依赖关系

```mermaid
flowchart TB
    subgraph Layers["分层架构"]
        direction TB

        Layer1["Layer 1: 基础设施"]
        Layer2["Layer 2: 平台抽象"]
        Layer3["Layer 3: 核心控制"]
        Layer4["Layer 4: 业务逻辑"]
        Layer5["Layer 5: 用户接口"]

        subgraph L1[" "]
            Utils["Utils<br/>工具类"]
            Logger["Logger<br/>日志"]
            Config["Config<br/>配置管理"]
        end

        subgraph L2[" "]
            Platform["PlatformIO<br/>平台IO抽象"]
            VisionBase["VisionBase<br/>视觉基础"]
        end

        subgraph L3[" "]
            ControllerModule["Controller<br/>设备控制器"]
        end

        subgraph L4[" "]
            TaskModule["Task<br/>任务系统"]
            VisionModule["Vision<br/>图像识别"]
        end

        subgraph L5[" "]
            AssistantAPI["Assistant<br/>主API"]
            Bindings["Bindings<br/>多语言绑定"]
        end
    end

    Layer1 --> Layer2
    Layer2 --> Layer3
    Layer3 --> Layer4
    Layer4 --> Layer5

    Utils --> Platform
    Utils --> VisionBase
    Platform --> ControllerModule
    VisionBase --> VisionModule
    ControllerModule --> TaskModule
    VisionModule --> TaskModule
    TaskModule --> AssistantAPI
    AssistantAPI --> Bindings
```

## 5. 关键技术点

| 技术点 | 实现 | 说明 |
|--------|------|------|
| **图像识别** | OpenCV + 模板匹配 | 干员头像、职业图标匹配 |
| **OCR** | PaddleOCR | 干员名字、杀敌数、费用识别 |
| **截图优化** | RawByNc / Gzip / Encode | 多种截图方式自适应选择 |
| **触摸输入** | ADB / Minitouch / Maatouch | 支持多种触摸方案 |
| **坐标映射** | TilePack | 游戏格子到屏幕坐标的映射 |
| **任务流水线** | JSON配置 | tasks.json 定义任务流程 |

---

*文档生成时间: 2026-03-28*
*基于 MAA dev-v2 分支代码*
