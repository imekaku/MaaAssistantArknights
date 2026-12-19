use anyhow::{Context, Result};
use image::{DynamicImage, ImageBuffer, Rgba};
use std::process::Command;
use tracing::{debug, info, warn};

use crate::device::{Device, DeviceInfo};

/// 控制器 - 管理模拟器连接和操作
pub struct Controller {
    device: Option<Device>,
    connected: bool,
}

impl Controller {
    /// 创建新的控制器实例
    pub fn new() -> Self {
        Self {
            device: None,
            connected: false,
        }
    }

    /// 连接模拟器
    ///
    /// # Arguments
    /// * `adb_path` - ADB 可执行文件路径
    /// * `address` - 设备地址 (如 "emulator-5554" 或 "127.0.0.1:5555")
    pub async fn connect(&mut self, adb_path: &str, address: &str) -> Result<()> {
        debug!("正在连接 ADB: {} {}", adb_path, address);

        // 首先尝试连接 (adb connect)
        if address.contains(':') {
            let output = Command::new(adb_path)
                .args(["connect", address])
                .output()
                .context("执行 adb connect 失败")?;

            let stdout = String::from_utf8_lossy(&output.stdout);
            debug!("adb connect 输出: {}", stdout);

            if !output.status.success() && !stdout.contains("connected") && !stdout.contains("already") {
                anyhow::bail!("ADB connect 失败: {}", stdout);
            }
        }

        // 创建设备实例
        let device = Device::new(adb_path.to_string(), address.to_string());

        // 测试连接是否有效
        device.test_connection().await?;

        self.device = Some(device);
        self.connected = true;

        info!("成功连接到设备: {}", address);
        Ok(())
    }

    /// 断开连接
    pub async fn disconnect(&mut self) -> Result<()> {
        if let Some(device) = &self.device {
            device.disconnect().await?;
        }
        self.connected = false;
        self.device = None;
        Ok(())
    }

    /// 检查是否已连接
    pub fn is_connected(&self) -> bool {
        self.connected && self.device.is_some()
    }

    /// 获取设备信息
    pub async fn get_device_info(&self) -> Result<DeviceInfo> {
        let device = self.device.as_ref()
            .ok_or_else(|| anyhow::anyhow!("未连接到设备"))?;

        device.get_info().await
    }

    /// 截图并返回图像
    pub async fn screenshot(&self) -> Result<DynamicImage> {
        let device = self.device.as_ref()
            .ok_or_else(|| anyhow::anyhow!("未连接到设备"))?;

        info!("正在执行截图...");
        let raw_data = device.screenshot().await?;

        // 解析截图数据
        let image = self.parse_screenshot(&raw_data)?;

        Ok(image)
    }

    /// 解析截图原始数据
    fn parse_screenshot(&self, data: &[u8]) -> Result<DynamicImage> {
        // 尝试使用 image crate 直接解析
        match image::load_from_memory(data) {
            Ok(img) => {
                debug!("成功解析截图: {}x{}", img.width(), img.height());
                return Ok(img);
            }
            Err(e) => {
                warn!("直接解析截图失败: {}，尝试其他格式...", e);
            }
        }

        // 如果是原始 RGBA 数据，手动解析
        // Android screencap -p 输出的是 PNG 格式
        // Android screencap 输出的是原始数据，需要解析头部

        if data.len() < 12 {
            anyhow::bail!("截图数据太短");
        }

        // 检查是否是 PNG (adb shell screencap -p)
        if data.starts_with(b"\x89PNG") {
            debug!("检测到 PNG 格式截图");
            let img = image::load_from_memory_with_format(data, image::ImageFormat::Png)
                .context("解析 PNG 截图失败")?;
            return Ok(img);
        }

        // 尝试解析原始格式 (adb shell screencap)
        // 格式: 12 字节头部 (width:4, height:4, format:4) + 像素数据
        self.parse_raw_screenshot(data)
    }

    /// 滑动屏幕
    ///
    /// # Arguments
    /// * `x1` - 起始点 X 坐标
    /// * `y1` - 起始点 Y 坐标
    /// * `x2` - 终点 X 坐标
    /// * `y2` - 终点 Y 坐标
    /// * `duration_ms` - 滑动持续时间（毫秒）
    pub async fn swipe(&self, x1: i32, y1: i32, x2: i32, y2: i32, duration_ms: i32) -> Result<()> {
        let device = self.device.as_ref()
            .ok_or_else(|| anyhow::anyhow!("未连接到设备"))?;

        device.swipe(x1, y1, x2, y2, duration_ms).await
    }

    /// 从右向左滑动（常用于翻页）
    ///
    /// # Arguments
    /// * `screen_width` - 屏幕宽度
    /// * `screen_height` - 屏幕高度
    /// * `duration_ms` - 滑动持续时间（毫秒）
    pub async fn swipe_right_to_left(&self, screen_width: u32, screen_height: u32, duration_ms: i32) -> Result<()> {
        // 从屏幕右侧中间滑动到左侧中间
        let start_x = (screen_width as f32 * 0.8) as i32;
        let end_x = (screen_width as f32 * 0.2) as i32;
        let y = (screen_height as f32 * 0.5) as i32;

        info!("执行从右向左滑动: ({}, {}) -> ({}, {})", start_x, y, end_x, y);
        self.swipe(start_x, y, end_x, y, duration_ms).await
    }

    /// 从左向右滑动
    pub async fn swipe_left_to_right(&self, screen_width: u32, screen_height: u32, duration_ms: i32) -> Result<()> {
        let start_x = (screen_width as f32 * 0.2) as i32;
        let end_x = (screen_width as f32 * 0.8) as i32;
        let y = (screen_height as f32 * 0.5) as i32;

        info!("执行从左向右滑动: ({}, {}) -> ({}, {})", start_x, y, end_x, y);
        self.swipe(start_x, y, end_x, y, duration_ms).await
    }

    /// 从上向下滑动
    pub async fn swipe_top_to_bottom(&self, screen_width: u32, screen_height: u32, duration_ms: i32) -> Result<()> {
        let x = (screen_width as f32 * 0.5) as i32;
        let start_y = (screen_height as f32 * 0.3) as i32;
        let end_y = (screen_height as f32 * 0.7) as i32;

        info!("执行从上向下滑动: ({}, {}) -> ({}, {})", x, start_y, x, end_y);
        self.swipe(x, start_y, x, end_y, duration_ms).await
    }

    /// 从下向上滑动
    pub async fn swipe_bottom_to_top(&self, screen_width: u32, screen_height: u32, duration_ms: i32) -> Result<()> {
        let x = (screen_width as f32 * 0.5) as i32;
        let start_y = (screen_height as f32 * 0.7) as i32;
        let end_y = (screen_height as f32 * 0.3) as i32;

        info!("执行从下向上滑动: ({}, {}) -> ({}, {})", x, start_y, x, end_y);
        self.swipe(x, start_y, x, end_y, duration_ms).await
    }

    /// 点击屏幕
    pub async fn click(&self, x: i32, y: i32) -> Result<()> {
        let device = self.device.as_ref()
            .ok_or_else(|| anyhow::anyhow!("未连接到设备"))?;

        device.click(x, y).await
    }

    /// 长按屏幕
    pub async fn long_press(&self, x: i32, y: i32, duration_ms: i32) -> Result<()> {
        let device = self.device.as_ref()
            .ok_or_else(|| anyhow::anyhow!("未连接到设备"))?;

        info!("执行长按: ({}, {}), 持续时间: {}ms", x, y, duration_ms);
        device.swipe(x, y, x, y, duration_ms).await
    }

    /// 按返回键
    pub async fn press_back(&self) -> Result<()> {
        let device = self.device.as_ref()
            .ok_or_else(|| anyhow::anyhow!("未连接到设备"))?;

        info!("执行返回键");
        device.press_key(4).await  // KEYCODE_BACK = 4
    }

    /// 按Home键
    pub async fn press_home(&self) -> Result<()> {
        let device = self.device.as_ref()
            .ok_or_else(|| anyhow::anyhow!("未连接到设备"))?;

        info!("执行Home键");
        device.press_key(3).await  // KEYCODE_HOME = 3
    }

    /// 按最近任务键
    pub async fn press_recent(&self) -> Result<()> {
        let device = self.device.as_ref()
            .ok_or_else(|| anyhow::anyhow!("未连接到设备"))?;

        info!("执行最近任务键");
        device.press_key(187).await  // KEYCODE_APP_SWITCH = 187
    }

    /// 按电源键
    pub async fn press_power(&self) -> Result<()> {
        let device = self.device.as_ref()
            .ok_or_else(|| anyhow::anyhow!("未连接到设备"))?;

        info!("执行电源键");
        device.press_key(26).await  // KEYCODE_POWER = 26
    }

    /// 解析原始截图格式
    fn parse_raw_screenshot(&self, data: &[u8]) -> Result<DynamicImage> {
        // 原始格式可能有不同的头部大小
        // 尝试 12 字节头部
        let width = u32::from_le_bytes([data[0], data[1], data[2], data[3]]) as u32;
        let height = u32::from_le_bytes([data[4], data[5], data[6], data[7]]) as u32;
        let format = u32::from_le_bytes([data[8], data[9], data[10], data[11]]) as u32;

        debug!("原始截图头部: {}x{}, format={}", width, height, format);

        // 检查尺寸是否合理
        if width == 0 || height == 0 || width > 10000 || height > 10000 {
            // 可能是 16 字节头部 (某些 Android 版本)
            let width = u32::from_le_bytes([data[0], data[1], data[2], data[3]]) as u32;
            let height = u32::from_le_bytes([data[4], data[5], data[6], data[7]]) as u32;
            let _stride = u32::from_le_bytes([data[8], data[9], data[10], data[11]]) as u32;
            let format = u32::from_le_bytes([data[12], data[13], data[14], data[15]]) as u32;

            debug!("尝试 16 字节头部: {}x{}, format={}", width, height, format);

            let pixel_offset = 16;
            let expected_size = (width * height * 4) as usize;

            if data.len() - pixel_offset >= expected_size {
                return self.create_image_from_rgba(width, height, &data[pixel_offset..pixel_offset + expected_size]);
            }
        }

        let pixel_offset = 12;
        let expected_size = (width * height * 4) as usize;

        if data.len() - pixel_offset < expected_size {
            anyhow::bail!(
                "截图数据大小不匹配: 期望 {} 字节, 实际 {} 字节",
                pixel_offset + expected_size,
                data.len()
            );
        }

        self.create_image_from_rgba(width, height, &data[pixel_offset..pixel_offset + expected_size])
    }

    /// 从 RGBA 数据创建图像
    fn create_image_from_rgba(&self, width: u32, height: u32, data: &[u8]) -> Result<DynamicImage> {
        if data.len() != (width * height * 4) as usize {
            anyhow::bail!("RGBA 数据大小不匹配");
        }

        let img = ImageBuffer::<Rgba<u8>, _>::from_raw(width, height, data.to_vec())
            .ok_or_else(|| anyhow::anyhow!("创建图像缓冲区失败"))?;

        // Android 截图是 BGRA 格式，需要转换为 RGBA
        let img: ImageBuffer<Rgba<u8>, Vec<u8>> = image::ImageBuffer::from_fn(width, height, |x, y| {
            let pixel = img.get_pixel(x, y);
            // BGRA -> RGBA
            Rgba([pixel[2], pixel[1], pixel[0], pixel[3]])
        });

        Ok(DynamicImage::ImageRgba8(img))
    }
}

impl Default for Controller {
    fn default() -> Self {
        Self::new()
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn test_controller_creation() {
        let controller = Controller::new();
        assert!(!controller.is_connected());
    }
}
