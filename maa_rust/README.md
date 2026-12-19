# MAA Rust - 模拟器连接与截图工具

一个用 Rust 实现的 Android 模拟器连接和截图工具，支持 macOS 环境。

## 功能

- ✅ 连接 Android 模拟器（支持多种常见模拟器）
- ✅ 截图并保存为 PNG 格式
- ✅ 获取设备信息（分辨率、Android 版本等）
- ✅ 支持点击和滑动操作

## 系统要求

- macOS (支持 Intel 和 Apple Silicon)
- Rust 1.70+ (`curl --proto '=https' --tlsv1.2 -sSf https://sh.rustup.rs | sh`)
- ADB (Android Debug Bridge) 已安装并在 PATH 中

## 安装

### 1. 安装 Rust

```bash
curl --proto '=https' --tlsv1.2 -sSf https://sh.rustup.rs | sh
source ~/.cargo/env
```

### 2. 安装 ADB

```bash
# 使用 Homebrew 安装 Android Platform Tools
brew install android-platform-tools

# 验证安装
adb --version
```

### 3. 编译项目

```bash
cd maa_rust
cargo build --release
```

## 使用方法

### 运行程序

```bash
# 开发模式运行
cargo run

# 或运行编译后的二进制文件
./target/release/maa_rust
```

### 预期输出

```
2024-03-28T10:30:00.000Z INFO  maa_rust: MAA Rust - 模拟器连接与截图工具
2024-03-28T10:30:00.000Z INFO  maa_rust: =================================
2024-03-28T10:30:00.000Z INFO  maa_rust: 尝试连接模拟器: emulator-5554
2024-03-28T10:30:00.500Z INFO  maa_rust: ✅ 成功连接到模拟器: emulator-5554
2024-03-28T10:30:00.600Z INFO  maa_rust: 设备信息:
2024-03-28T10:30:00.600Z INFO  maa_rust:   - 分辨率: 1920x1080
2024-03-28T10:30:00.600Z INFO  maa_rust:   - Android 版本: 11
2024-03-28T10:30:00.600Z INFO  maa_rust:   - 设备型号: sdk_gphone_x86_64
2024-03-28T10:30:00.700Z INFO  maa_rust: 正在截图...
2024-03-28T10:30:01.200Z INFO  maa_rust: ✅ 截图成功!
2024-03-28T10:30:01.200Z INFO  maa_rust:   - 图像尺寸: 1920x1080
2024-03-28T10:30:01.300Z INFO  maa_rust:   - 已保存到: /path/to/screenshot_20240328_103000.png
2024-03-28T10:30:01.400Z INFO  maa_rust: ✅ 操作完成，已断开连接
```

## 支持的模拟器

程序会自动尝试连接以下地址：

1. `emulator-5554` - 默认 Android 模拟器
2. `127.0.0.1:5555` - 常见 ADB TCP 端口
3. `127.0.0.1:7555` - 网易 MuMu 模拟器
4. `127.0.0.1:62001` - 夜神模拟器

## 项目结构

```
maa_rust/
├── Cargo.toml          # 项目配置
├── README.md           # 本文件
└── src/
    ├── main.rs         # 程序入口
    ├── controller.rs   # 控制器（连接、截图管理）
    ├── device.rs       # 设备操作（ADB 命令封装）
    └── screenshot.rs   # 截图辅助函数
```

## 架构设计

```
┌─────────────┐     ┌─────────────┐     ┌─────────────┐
│   main.rs   │────▶│ controller  │────▶│   device    │
│  (程序入口)  │     │  (逻辑控制)  │     │ (ADB 操作)  │
└─────────────┘     └─────────────┘     └──────┬──────┘
                                                │
                                                ▼
                                         ┌─────────────┐
                                         │  Android    │
                                         │  模拟器/设备 │
                                         └─────────────┘
```

### 模块说明

- **controller.rs**: 高层控制器，管理连接生命周期，解析截图数据
- **device.rs**: 封装 ADB 命令，提供设备操作接口
- **screenshot.rs**: 截图辅助函数和类型定义

## 扩展功能

### 手动指定设备地址

修改 `main.rs` 中的 `addresses` 向量：

```rust
let addresses = vec![
    "127.0.0.1:21503",  // 添加你的模拟器地址
    // ...其他地址
];
```

### 使用库 API

```rust
use maa_rust::controller::Controller;

#[tokio::main]
async fn main() -> anyhow::Result<()> {
    let mut controller = Controller::new();
    controller.connect("adb", "emulator-5554").await?;

    // 截图
    let image = controller.screenshot().await?;
    image.save("screenshot.png")?;

    // 点击屏幕
    controller.device.as_ref().unwrap().click(500, 500).await?;

    controller.disconnect().await?;
    Ok(())
}
```

## 故障排除

### 无法连接到模拟器

1. 确保模拟器已启动
2. 检查 ADB 是否能识别设备：
   ```bash
   adb devices
   ```
3. 手动连接模拟器：
   ```bash
   adb connect 127.0.0.1:5555
   ```

### 截图失败

1. 检查设备是否已连接：
   ```bash
   adb -s <device> shell echo ping
   ```
2. 测试截图命令：
   ```bash
   adb -s <device> exec-out screencap -p > test.png
   ```

### 编译错误

确保 Rust 版本 >= 1.70：
```bash
rustc --version
```

## License

MIT License
