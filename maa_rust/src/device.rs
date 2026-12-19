use anyhow::{Context, Result};
use std::process::Command;
use tracing::{debug, info, warn};

/// 设备信息
#[derive(Debug, Clone)]
pub struct DeviceInfo {
    pub width: u32,
    pub height: u32,
    pub android_version: String,
    pub model: String,
    pub serial: String,
}

/// 设备连接管理
pub struct Device {
    adb_path: String,
    address: String,
}

impl Device {
    /// 创建设备实例
    pub fn new(adb_path: String, address: String) -> Self {
        Self { adb_path, address }
    }

    /// 测试连接是否有效
    pub async fn test_connection(&self) -> Result<()> {
        debug!("测试设备连接: {}", self.address);

        let output = Command::new(&self.adb_path)
            .args(["-s", &self.address, "shell", "echo", "ping"])
            .output()
            .context("执行 ADB 测试命令失败")?;

        if !output.status.success() {
            let stderr = String::from_utf8_lossy(&output.stderr);
            anyhow::bail!("ADB 测试失败: {}", stderr);
        }

        let stdout = String::from_utf8_lossy(&output.stdout);
        if !stdout.trim().contains("ping") {
            anyhow::bail!("ADB 测试返回异常: {}", stdout);
        }

        debug!("设备连接测试通过");
        Ok(())
    }

    /// 获取设备信息
    pub async fn get_info(&self) -> Result<DeviceInfo> {
        // 获取屏幕分辨率
        let size_output = Command::new(&self.adb_path)
            .args(["-s", &self.address, "shell", "wm", "size"])
            .output()
            .context("获取屏幕分辨率失败")?;

        let size_str = String::from_utf8_lossy(&size_output.stdout);
        let (width, height) = parse_size(&size_str)
            .unwrap_or((1920, 1080));

        // 获取 Android 版本
        let version_output = Command::new(&self.adb_path)
            .args(["-s", &self.address, "shell", "getprop", "ro.build.version.release"])
            .output()
            .context("获取 Android 版本失败")?;

        let android_version = String::from_utf8_lossy(&version_output.stdout)
            .trim()
            .to_string();

        // 获取设备型号
        let model_output = Command::new(&self.adb_path)
            .args(["-s", &self.address, "shell", "getprop", "ro.product.model"])
            .output()
            .context("获取设备型号失败")?;

        let model = String::from_utf8_lossy(&model_output.stdout)
            .trim()
            .to_string();

        Ok(DeviceInfo {
            width,
            height,
            android_version,
            model,
            serial: self.address.clone(),
        })
    }

    /// 截图
    pub async fn screenshot(&self) -> Result<Vec<u8>> {
        debug!("执行截图命令...");

        // 首先尝试 PNG 格式 (推荐)
        let output = Command::new(&self.adb_path)
            .args(["-s", &self.address, "exec-out", "screencap", "-p"])
            .output()
            .context("执行截图命令失败")?;

        if output.status.success() && !output.stdout.is_empty() {
            debug!("PNG 截图成功，数据大小: {} bytes", output.stdout.len());
            return Ok(output.stdout);
        }

        // 如果 PNG 失败，尝试原始格式
        warn!("PNG 截图失败，尝试原始格式...");
        let output = Command::new(&self.adb_path)
            .args(["-s", &self.address, "exec-out", "screencap"])
            .output()
            .context("执行原始格式截图失败")?;

        if !output.status.success() {
            let stderr = String::from_utf8_lossy(&output.stderr);
            anyhow::bail!("截图命令失败: {}", stderr);
        }

        if output.stdout.is_empty() {
            anyhow::bail!("截图数据为空");
        }

        debug!("原始格式截图成功，数据大小: {} bytes", output.stdout.len());
        Ok(output.stdout)
    }

    /// 断开连接
    pub async fn disconnect(&self) -> Result<()> {
        info!("断开设备连接: {}", self.address);

        // 如果是 TCP 连接，执行 disconnect
        if self.address.contains(':') {
            let _ = Command::new(&self.adb_path)
                .args(["disconnect", &self.address])
                .output();
        }

        Ok(())
    }

    /// 点击屏幕
    pub async fn click(&self, x: i32, y: i32) -> Result<()> {
        debug!("点击屏幕: ({}, {})", x, y);

        let output = Command::new(&self.adb_path)
            .args(["-s", &self.address, "shell", "input", "tap", &x.to_string(), &y.to_string()])
            .output()
            .context("执行点击命令失败")?;

        if !output.status.success() {
            let stderr = String::from_utf8_lossy(&output.stderr);
            anyhow::bail!("点击失败: {}", stderr);
        }

        Ok(())
    }

    /// 按下按键
    pub async fn press_key(&self, keycode: i32) -> Result<()> {
        debug!("按下按键: {}", keycode);

        let output = Command::new(&self.adb_path)
            .args(["-s", &self.address, "shell", "input", "keyevent", &keycode.to_string()])
            .output()
            .context("执行按键命令失败")?;

        if !output.status.success() {
            let stderr = String::from_utf8_lossy(&output.stderr);
            anyhow::bail!("按键失败: {}", stderr);
        }

        Ok(())
    }

    /// 滑动屏幕
    pub async fn swipe(&self, x1: i32, y1: i32, x2: i32, y2: i32, duration_ms: i32) -> Result<()> {
        debug!("滑动屏幕: ({}, {}) -> ({}, {}), 持续时间: {}ms", x1, y1, x2, y2, duration_ms);

        let output = Command::new(&self.adb_path)
            .args([
                "-s", &self.address, "shell", "input", "swipe",
                &x1.to_string(), &y1.to_string(),
                &x2.to_string(), &y2.to_string(),
                &duration_ms.to_string()
            ])
            .output()
            .context("执行滑动命令失败")?;

        if !output.status.success() {
            let stderr = String::from_utf8_lossy(&output.stderr);
            anyhow::bail!("滑动失败: {}", stderr);
        }

        Ok(())
    }
}

/// 解析屏幕分辨率字符串
/// 格式: "Physical size: 1920x1080" 或 "Override size: 1920x1080"
fn parse_size(s: &str) -> Option<(u32, u32)> {
    for line in s.lines() {
        if let Some(pos) = line.find('x') {
            let before = &line[..pos];
            let after = &line[pos + 1..];

            // 提取数字
            let width: u32 = before.rsplit(|c: char| !c.is_ascii_digit())
                .next()?
                .parse()
                .ok()?;

            let height: u32 = after.chars()
                .take_while(|c| c.is_ascii_digit())
                .collect::<String>()
                .parse()
                .ok()?;

            return Some((width, height));
        }
    }
    None
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn test_parse_size() {
        assert_eq!(parse_size("Physical size: 1920x1080"), Some((1920, 1080)));
        assert_eq!(parse_size("Override size: 2560x1440"), Some((2560, 1440)));
        assert_eq!(parse_size("1080x1920"), Some((1080, 1920)));
        assert_eq!(parse_size("invalid"), None);
    }
}
