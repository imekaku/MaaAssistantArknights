//! 截图模块
//!
//! 提供截图相关的辅助函数和类型

use anyhow::Result;
use base64::{engine::general_purpose::STANDARD as BASE64, Engine};
use image::DynamicImage;
use serde::{Deserialize, Serialize};
use std::path::Path;
use tracing::info;

/// 保存截图到文件
pub fn save_screenshot(image: &DynamicImage, path: &Path) -> Result<()> {
    image.save(path)?;
    info!("截图已保存到: {}", path.display());
    Ok(())
}

/// 截图信息
#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct ScreenshotInfo {
    pub width: u32,
    pub height: u32,
    pub format: ScreenshotFormat,
    pub data_size: usize,
}

/// 截图格式
#[derive(Debug, Clone, Copy, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "lowercase")]
pub enum ScreenshotFormat {
    Png,
    RawRgba,
    Unknown,
}

impl ScreenshotInfo {
    /// 从图像创建截图信息
    pub fn from_image(image: &DynamicImage, data_size: usize) -> Self {
        Self {
            width: image.width(),
            height: image.height(),
            format: ScreenshotFormat::Png,
            data_size,
        }
    }

    /// 获取宽高比
    pub fn aspect_ratio(&self) -> f32 {
        if self.height == 0 {
            return 0.0;
        }
        self.width as f32 / self.height as f32
    }
}

/// 截图 JSON 输出结构
#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct ScreenshotJson {
    /// 操作是否成功
    pub success: bool,
    /// 操作消息
    pub message: String,
    /// 截图时间戳 (ISO 8601 格式)
    pub timestamp: String,
    /// 截图元数据
    pub metadata: ScreenshotMetadata,
    /// Base64 编码的图像数据 (PNG 格式)
    pub image_base64: Option<String>,
    /// 保存的文件路径
    pub saved_path: Option<String>,
}

/// 截图元数据
#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct ScreenshotMetadata {
    /// 图像宽度
    pub width: u32,
    /// 图像高度
    pub height: u32,
    /// 颜色格式
    pub color_format: String,
    /// 文件大小 (字节)
    pub file_size_bytes: usize,
    /// 像素总数
    pub total_pixels: u64,
    /// 宽高比
    pub aspect_ratio: String,
}

impl ScreenshotJson {
    /// 从图像创建 JSON 输出
    pub fn from_image(
        image: &DynamicImage,
        image_data: Option<Vec<u8>>,
        saved_path: Option<String>,
    ) -> anyhow::Result<Self> {
        let width = image.width();
        let height = image.height();
        let total_pixels = (width as u64) * (height as u64);
        let aspect_ratio = format!("{:.2}", width as f32 / height as f32);

        let image_base64 = image_data.map(|data| BASE64.encode(&data));
        let file_size_bytes = image_base64.as_ref().map(|b64| b64.len() / 4 * 3).unwrap_or(0);

        Ok(Self {
            success: true,
            message: "截图成功".to_string(),
            timestamp: chrono::Local::now().to_rfc3339(),
            metadata: ScreenshotMetadata {
                width,
                height,
                color_format: format!("{:?}", image.color()),
                file_size_bytes,
                total_pixels,
                aspect_ratio,
            },
            image_base64,
            saved_path,
        })
    }

    /// 创建错误响应
    pub fn error(message: impl Into<String>) -> Self {
        Self {
            success: false,
            message: message.into(),
            timestamp: chrono::Local::now().to_rfc3339(),
            metadata: ScreenshotMetadata {
                width: 0,
                height: 0,
                color_format: "unknown".to_string(),
                file_size_bytes: 0,
                total_pixels: 0,
                aspect_ratio: "0.00".to_string(),
            },
            image_base64: None,
            saved_path: None,
        }
    }

    /// 转换为 JSON 字符串
    pub fn to_json(&self) -> anyhow::Result<String> {
        Ok(serde_json::to_string_pretty(self)?)
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn test_screenshot_info() {
        let info = ScreenshotInfo {
            width: 1920,
            height: 1080,
            format: ScreenshotFormat::Png,
            data_size: 1000,
        };

        assert_eq!(info.aspect_ratio(), 1920.0 / 1080.0);
    }
}
