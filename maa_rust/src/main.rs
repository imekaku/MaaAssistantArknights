use anyhow::Result;
use std::io::Write;
use std::path::Path;
use tokio::io::AsyncBufReadExt;

mod controller;
mod device;
mod recognition;
mod screenshot;

use controller::Controller;

#[tokio::main]
async fn main() -> Result<()> {
    // 初始化日志
    tracing_subscriber::fmt::init();

    println!("MAA Rust - 模拟器控制工具");
    println!("==========================");
    println!("命令列表:");
    println!("  1  - 截图");
    println!("  2  - 从右向左滑动");
    println!("  3  - 从左向右滑动");
    println!("  4  - 从上向下滑动");
    println!("  5  - 从下向上滑动");
    println!("  6  - 点击屏幕中心");
    println!("  7  - 长按屏幕中心");
    println!("  8  - 按返回键");
    println!("  9  - 按Home键");
    println!("  10 - 按最近任务键");
    println!("  11 - 按电源键");
    println!("  12 - 获取设备信息");
    println!("  /exit - 退出程序");
    println!("  Ctrl+C - 强制退出");
    println!();

    // 创建控制器
    let mut controller = Controller::new();

    // 尝试连接模拟器
    let adb_path = "adb";
    let addresses = vec![
        "emulator-5554",
        "127.0.0.1:5555",
        "127.0.0.1:7555",
        "127.0.0.1:62001",
    ];

    let mut connected = false;
    for address in &addresses {
        println!("正在连接模拟器: {}...", address);
        match controller.connect(adb_path, address).await {
            Ok(_) => {
                println!("成功连接到模拟器: {}", address);
                connected = true;
                break;
            }
            Err(e) => {
                println!("连接失败 {}: {}", address, e);
            }
        }
    }

    if !connected {
        anyhow::bail!("无法连接到任何模拟器，请确保：\n1. 模拟器已启动\n2. ADB 已安装且在 PATH 中\n3. 模拟器 ADB 调试已开启");
    }

    // 获取设备信息
    let (screen_width, screen_height) = match controller.get_device_info().await {
        Ok(info) => {
            println!("设备信息:");
            println!("  分辨率: {}x{}", info.width, info.height);
            println!("  Android 版本: {}", info.android_version);
            println!("  设备型号: {}", info.model);
            (info.width, info.height)
        }
        Err(e) => {
            println!("获取设备信息失败: {}", e);
            (1920, 1080)
        }
    };

    println!();

    // 交互式命令循环
    let stdin = tokio::io::stdin();
    let mut reader = tokio::io::BufReader::new(stdin);

    loop {
        print!("> ");
        std::io::stdout().flush()?;

        let mut line = String::new();
        match reader.read_line(&mut line).await {
            Ok(0) => {
                println!("\n输入结束，退出程序...");
                break;
            }
            Ok(_) => {
                let input = line.trim();

                match input {
                    "/exit" => {
                        println!("再见!");
                        break;
                    }
                    "1" => {
                        // 截图
                        if let Err(e) = take_screenshot(&controller).await {
                            println!("截图失败: {}", e);
                        }
                    }
                    "2" => {
                        // 从右向左滑动
                        println!("执行从右向左滑动...");
                        match controller.swipe_right_to_left(screen_width, screen_height, 500).await {
                            Ok(_) => println!("滑动成功"),
                            Err(e) => println!("滑动失败: {}", e),
                        }
                    }
                    "3" => {
                        // 从左向右滑动
                        println!("执行从左向右滑动...");
                        match controller.swipe_left_to_right(screen_width, screen_height, 500).await {
                            Ok(_) => println!("滑动成功"),
                            Err(e) => println!("滑动失败: {}", e),
                        }
                    }
                    "4" => {
                        // 从上向下滑动
                        println!("执行从上向下滑动...");
                        match controller.swipe_top_to_bottom(screen_width, screen_height, 500).await {
                            Ok(_) => println!("滑动成功"),
                            Err(e) => println!("滑动失败: {}", e),
                        }
                    }
                    "5" => {
                        // 从下向上滑动
                        println!("执行从下向上滑动...");
                        match controller.swipe_bottom_to_top(screen_width, screen_height, 500).await {
                            Ok(_) => println!("滑动成功"),
                            Err(e) => println!("滑动失败: {}", e),
                        }
                    }
                    "6" => {
                        // 点击屏幕中心
                        let x = (screen_width / 2) as i32;
                        let y = (screen_height / 2) as i32;
                        println!("点击屏幕中心: ({}, {})...", x, y);
                        match controller.click(x, y).await {
                            Ok(_) => println!("点击成功"),
                            Err(e) => println!("点击失败: {}", e),
                        }
                    }
                    "7" => {
                        // 长按屏幕中心
                        let x = (screen_width / 2) as i32;
                        let y = (screen_height / 2) as i32;
                        println!("长按屏幕中心: ({}, {})...", x, y);
                        match controller.long_press(x, y, 1000).await {
                            Ok(_) => println!("长按成功"),
                            Err(e) => println!("长按失败: {}", e),
                        }
                    }
                    "8" => {
                        // 按返回键
                        println!("执行返回键...");
                        match controller.press_back().await {
                            Ok(_) => println!("返回键成功"),
                            Err(e) => println!("返回键失败: {}", e),
                        }
                    }
                    "9" => {
                        // 按Home键
                        println!("执行Home键...");
                        match controller.press_home().await {
                            Ok(_) => println!("Home键成功"),
                            Err(e) => println!("Home键失败: {}", e),
                        }
                    }
                    "10" => {
                        // 按最近任务键
                        println!("执行最近任务键...");
                        match controller.press_recent().await {
                            Ok(_) => println!("最近任务键成功"),
                            Err(e) => println!("最近任务键失败: {}", e),
                        }
                    }
                    "11" => {
                        // 按电源键
                        println!("执行电源键...");
                        match controller.press_power().await {
                            Ok(_) => println!("电源键成功"),
                            Err(e) => println!("电源键失败: {}", e),
                        }
                    }
                    "12" => {
                        // 获取设备信息
                        println!("获取设备信息...");
                        match controller.get_device_info().await {
                            Ok(info) => {
                                println!("设备信息:");
                                println!("  分辨率: {}x{}", info.width, info.height);
                                println!("  Android 版本: {}", info.android_version);
                                println!("  设备型号: {}", info.model);
                            }
                            Err(e) => println!("获取设备信息失败: {}", e),
                        }
                    }
                    "" => {
                        // 空输入，继续等待
                    }
                    _ => {
                        println!("未知命令: {}", input);
                        println!("可用命令: 1-12, /exit");
                    }
                }
            }
            Err(e) => {
                println!("读取输入失败: {}", e);
                break;
            }
        }
    }

    // 关闭连接
    controller.disconnect().await?;
    println!("已断开连接");

    Ok(())
}

/// 截图并保存到pic文件夹
async fn take_screenshot(controller: &Controller) -> Result<()> {
    // 创建pic文件夹（如果不存在）
    let pic_dir = Path::new("pic");
    if !pic_dir.exists() {
        std::fs::create_dir(pic_dir)?;
    }

    // 截图
    let image = controller.screenshot().await?;

    // 保存截图到pic文件夹，文件名带时间戳
    let filename = format!("pic/screenshot_{}.png", chrono::Local::now().format("%Y%m%d_%H%M%S"));
    let path = Path::new(&filename);
    image.save(path)?;
    println!("截图已保存: {}", path.canonicalize()?.display());

    Ok(())
}
