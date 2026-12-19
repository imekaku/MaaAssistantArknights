//! 图像识别模块
//!
//! 提供 UI 元素检测和 OCR 文字识别功能

use anyhow::Result;
use image::{DynamicImage, GenericImageView};
use serde::{Deserialize, Serialize};
use std::collections::HashMap;
use tracing::{debug, info};

/// 识别的 UI 元素类型
#[derive(Debug, Clone, Serialize, Deserialize, PartialEq, Eq)]
#[serde(rename_all = "lowercase")]
pub enum UiElementType {
    /// 按钮
    Button,
    /// 文本区域
    Text,
    /// 图标
    Icon,
    /// 输入框
    Input,
    /// 未知类型
    Unknown,
}

/// 识别的 UI 元素
#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct UiElement {
    /// 元素类型
    pub element_type: UiElementType,
    /// 元素位置 (x, y, width, height)
    pub bounds: [u32; 4],
    /// 识别到的文字内容 (如果有)
    pub text: Option<String>,
    /// 元素中心点
    pub center: [u32; 2],
    /// 置信度 (0-1)
    pub confidence: f32,
    /// 元素属性
    pub properties: HashMap<String, serde_json::Value>,
}

/// 截图识别结果
#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct RecognitionResult {
    /// 操作是否成功
    pub success: bool,
    /// 操作消息
    pub message: String,
    /// 截图时间戳
    pub timestamp: String,
    /// 图像元数据
    pub metadata: ImageMetadata,
    /// 识别的 UI 元素列表
    pub elements: Vec<UiElement>,
    /// 文字识别结果统计
    pub text_stats: TextStats,
}

/// 图像元数据
#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct ImageMetadata {
    pub width: u32,
    pub height: u32,
    pub color_format: String,
}

/// 文字识别统计
#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct TextStats {
    pub total_text_elements: usize,
    pub total_button_elements: usize,
    pub total_icon_elements: usize,
    pub all_text_content: String,
}

impl RecognitionResult {
    /// 创建新的识别结果
    pub fn new(width: u32, height: u32) -> Self {
        Self {
            success: true,
            message: "识别成功".to_string(),
            timestamp: chrono::Local::now().to_rfc3339(),
            metadata: ImageMetadata {
                width,
                height,
                color_format: "Rgba8".to_string(),
            },
            elements: Vec::new(),
            text_stats: TextStats {
                total_text_elements: 0,
                total_button_elements: 0,
                total_icon_elements: 0,
                all_text_content: String::new(),
            },
        }
    }

    /// 添加元素
    pub fn add_element(&mut self, element: UiElement) {
        match element.element_type {
            UiElementType::Text => self.text_stats.total_text_elements += 1,
            UiElementType::Button => self.text_stats.total_button_elements += 1,
            UiElementType::Icon => self.text_stats.total_icon_elements += 1,
            _ => {}
        }
        if let Some(ref text) = element.text {
            if !self.text_stats.all_text_content.is_empty() {
                self.text_stats.all_text_content.push_str(" | ");
            }
            self.text_stats.all_text_content.push_str(text);
        }
        self.elements.push(element);
    }

    /// 转换为 JSON 字符串
    pub fn to_json(&self) -> anyhow::Result<String> {
        Ok(serde_json::to_string_pretty(self)?)
    }

    /// 创建错误结果
    pub fn error(message: impl Into<String>) -> Self {
        Self {
            success: false,
            message: message.into(),
            timestamp: chrono::Local::now().to_rfc3339(),
            metadata: ImageMetadata {
                width: 0,
                height: 0,
                color_format: "unknown".to_string(),
            },
            elements: Vec::new(),
            text_stats: TextStats {
                total_text_elements: 0,
                total_button_elements: 0,
                total_icon_elements: 0,
                all_text_content: String::new(),
            },
        }
    }
}

/// 图像识别器
pub struct ImageRecognizer;

impl ImageRecognizer {
    /// 创建新的识别器
    pub fn new() -> Self {
        Self
    }

    /// 识别图像中的 UI 元素
    pub fn recognize(&self, image: &DynamicImage) -> Result<RecognitionResult> {
        let width = image.width();
        let height = image.height();
        info!("开始识别图像: {}x{}", width, height);

        let mut result = RecognitionResult::new(width, height);

        // 1. 检测按钮区域
        let buttons = self.detect_buttons(image)?;
        for button in buttons {
            result.add_element(button);
        }

        // 2. 检测文本区域
        let text_regions = self.detect_text_regions(image)?;
        for region in text_regions {
            result.add_element(region);
        }

        // 3. 检测图标
        let icons = self.detect_icons(image)?;
        for icon in icons {
            result.add_element(icon);
        }

        info!(
            "识别完成: {} 个按钮, {} 个文本区域, {} 个图标",
            result.text_stats.total_button_elements,
            result.text_stats.total_text_elements,
            result.text_stats.total_icon_elements
        );

        Ok(result)
    }

    /// 检测按钮区域
    /// 基于启发式规则：按钮通常是圆角矩形，有较高的颜色对比度
    fn detect_buttons(&self, image: &DynamicImage) -> Result<Vec<UiElement>> {
        let mut buttons = Vec::new();
        let width = image.width();
        let height = image.height();

        // 转换为灰度图进行边缘检测
        let _gray = image.to_luma8();

        // 使用简单的滑动窗口检测矩形区域
        let min_button_size = (width.min(height) as f32 * 0.05) as u32;
        let max_button_size = (width.min(height) as f32 * 0.3) as u32;

        // 检测常见的按钮颜色特征
        // 按钮通常是纯色块，有明确的边界
        for y in (0..height).step_by(20) {
            for x in (0..width).step_by(20) {
                if let Some(region) = self.analyze_region(image, x, y, min_button_size, max_button_size) {
                    if self.is_likely_button(image, &region) {
                        let element = UiElement {
                            element_type: UiElementType::Button,
                            bounds: region,
                            text: self.extract_text_from_region(image, &region),
                            center: [region[0] + region[2] / 2, region[1] + region[3] / 2],
                            confidence: 0.75,
                            properties: {
                                let mut props = HashMap::new();
                                props.insert("area".to_string(), serde_json::json!(region[2] * region[3]));
                                props
                            },
                        };
                        buttons.push(element);
                    }
                }
            }
        }

        // 去重：合并重叠的按钮
        buttons = self.merge_overlapping_elements(buttons, 0.5);

        debug!("检测到 {} 个按钮", buttons.len());
        Ok(buttons)
    }

    /// 检测文本区域
    fn detect_text_regions(&self, image: &DynamicImage) -> Result<Vec<UiElement>> {
        let mut regions = Vec::new();
        let height = image.height();

        // 基于文字区域通常具有高对比度的特点
        // 使用简单的连通区域分析

        // 转换为灰度图
        let gray = image.to_luma8();

        // 扫描水平线，检测可能的文本行
        let mut text_lines = Vec::new();
        let mut in_text = false;
        let mut text_start = 0u32;

        for y in (0..height).step_by(2) {
            let row_variance = self.calculate_row_variance(&gray, y);

            if row_variance > 30.0 && !in_text {
                // 可能是文本行开始
                in_text = true;
                text_start = y;
            } else if row_variance < 15.0 && in_text {
                // 文本行结束
                in_text = false;
                let text_height = y - text_start;
                if text_height >= 10 && text_height <= 100 {
                    // 分析这一行的水平范围
                    if let Some((x_start, x_end)) = self.find_text_horizontal_range(&gray, text_start, y) {
                        let text_width = x_end - x_start;
                        if text_width >= 20 {
                            text_lines.push([x_start, text_start, text_width, text_height]);
                        }
                    }
                }
            }
        }

        // 合并相邻的文本行形成文本块
        let text_blocks = self.merge_text_lines(text_lines);

        for block in text_blocks {
            let element = UiElement {
                element_type: UiElementType::Text,
                bounds: block,
                text: self.extract_text_from_region(image, &block),
                center: [block[0] + block[2] / 2, block[1] + block[3] / 2],
                confidence: 0.65,
                properties: HashMap::new(),
            };
            regions.push(element);
        }

        debug!("检测到 {} 个文本区域", regions.len());
        Ok(regions)
    }

    /// 检测图标
    fn detect_icons(&self, image: &DynamicImage) -> Result<Vec<UiElement>> {
        let mut icons = Vec::new();
        let width = image.width();
        let height = image.height();

        // 图标通常是小的正方形或圆形区域
        let min_icon_size = 24u32;
        let max_icon_size = 128u32;

        // 使用简单的形状检测
        for y in (0..height - max_icon_size).step_by(40) {
            for x in (0..width - max_icon_size).step_by(40) {
                // 检查不同大小的区域
                for size in [32, 48, 64, 96] {
                    if size < min_icon_size || size > max_icon_size {
                        continue;
                    }
                    if x + size as u32 > width || y + size as u32 > height {
                        continue;
                    }

                    let region = [x, y, size as u32, size as u32];
                    if self.is_likely_icon(image, &region) {
                        let element = UiElement {
                            element_type: UiElementType::Icon,
                            bounds: region,
                            text: None,
                            center: [x + size as u32 / 2, y + size as u32 / 2],
                            confidence: 0.6,
                            properties: {
                                let mut props = HashMap::new();
                                props.insert("size".to_string(), serde_json::json!(size));
                                props
                            },
                        };
                        icons.push(element);
                        break; // 找到一个合适的尺寸就停止
                    }
                }
            }
        }

        // 去重
        icons = self.merge_overlapping_elements(icons, 0.3);

        debug!("检测到 {} 个图标", icons.len());
        Ok(icons)
    }

    /// 分析区域特征
    fn analyze_region(&self, image: &DynamicImage, x: u32, y: u32, min_size: u32, max_size: u32) -> Option<[u32; 4]> {
        let width = image.width();
        let height = image.height();

        // 寻找区域的边界
        let start_color = image.get_pixel(x, y);

        // 向右扩展
        let mut right = x;
        for i in x..(x + max_size).min(width) {
            let pixel = image.get_pixel(i, y);
            if self.color_distance(&start_color.0, &pixel.0) < 30.0 {
                right = i;
            } else {
                break;
            }
        }

        // 向下扩展
        let mut bottom = y;
        for j in y..(y + max_size).min(height) {
            let pixel = image.get_pixel(x, j);
            if self.color_distance(&start_color.0, &pixel.0) < 30.0 {
                bottom = j;
            } else {
                break;
            }
        }

        let region_width = right.saturating_sub(x);
        let region_height = bottom.saturating_sub(y);

        if region_width >= min_size && region_height >= min_size {
            Some([x, y, region_width, region_height])
        } else {
            None
        }
    }

    /// 判断是否为按钮
    fn is_likely_button(&self, image: &DynamicImage, region: &[u32; 4]) -> bool {
        let aspect_ratio = region[2] as f32 / region[3] as f32;

        // 按钮通常是横向矩形，宽高比在 2:1 到 8:1 之间
        if aspect_ratio < 1.5 || aspect_ratio > 10.0 {
            return false;
        }

        // 检查区域内部颜色一致性
        let color_consistency = self.check_color_consistency(image, region);

        // 检查边缘对比度
        let edge_contrast = self.check_edge_contrast(image, region);

        color_consistency > 0.7 && edge_contrast > 0.5
    }

    /// 判断是否为图标
    fn is_likely_icon(&self, image: &DynamicImage, region: &[u32; 4]) -> bool {
        let aspect_ratio = region[2] as f32 / region[3] as f32;

        // 图标接近正方形
        if aspect_ratio < 0.7 || aspect_ratio > 1.3 {
            return false;
        }

        // 检查区域内是否有明显的图案（非纯色）
        let variance = self.calculate_region_variance(image, region);

        // 图标通常有一定复杂度但不是完全随机
        variance > 100.0 && variance < 5000.0
    }

    /// 计算颜色距离
    fn color_distance(&self, a: &[u8], b: &[u8]) -> f32 {
        if a.len() < 3 || b.len() < 3 {
            return 255.0;
        }
        let dr = a[0] as f32 - b[0] as f32;
        let dg = a[1] as f32 - b[1] as f32;
        let db = a[2] as f32 - b[2] as f32;
        (dr * dr + dg * dg + db * db).sqrt()
    }

    /// 检查颜色一致性
    fn check_color_consistency(&self, image: &DynamicImage, region: &[u32; 4]) -> f32 {
        let samples = 20;
        let mut total_variance = 0.0;
        let base_color = image.get_pixel(region[0], region[1]);

        for _ in 0..samples {
            let x = region[0] + rand::random::<u32>() % region[2];
            let y = region[1] + rand::random::<u32>() % region[3];
            let pixel = image.get_pixel(x, y);
            total_variance += self.color_distance(&base_color.0, &pixel.0);
        }

        let avg_variance = total_variance / samples as f32;
        (1.0 - (avg_variance / 255.0)).max(0.0)
    }

    /// 检查边缘对比度
    fn check_edge_contrast(&self, image: &DynamicImage, region: &[u32; 4]) -> f32 {
        let center_x = region[0] + region[2] / 2;
        let center_y = region[1] + region[3] / 2;

        let inner_color = image.get_pixel(center_x, center_y);

        // 检查上边缘
        let top_edge_y = region[1].saturating_sub(5);
        let top_edge_color = image.get_pixel(center_x, top_edge_y.min(image.height() - 1));

        let contrast = self.color_distance(&inner_color.0, &top_edge_color.0);
        (contrast / 255.0).min(1.0)
    }

    /// 计算区域方差
    fn calculate_region_variance(&self, image: &DynamicImage, region: &[u32; 4]) -> f32 {
        let mut sum = 0.0;
        let mut sum_sq = 0.0;
        let samples = 50;

        for _ in 0..samples {
            let x = region[0] + rand::random::<u32>() % region[2];
            let y = region[1] + rand::random::<u32>() % region[3];
            let pixel = image.get_pixel(x, y);
            let gray = 0.299 * pixel[0] as f32 + 0.587 * pixel[1] as f32 + 0.114 * pixel[2] as f32;
            sum += gray;
            sum_sq += gray * gray;
        }

        let mean = sum / samples as f32;
        let variance = sum_sq / samples as f32 - mean * mean;
        variance.max(0.0)
    }

    /// 计算行方差
    fn calculate_row_variance(&self, gray: &image::GrayImage, y: u32) -> f32 {
        if y >= gray.height() {
            return 0.0;
        }

        let mut sum = 0.0;
        let mut sum_sq = 0.0;
        let width = gray.width();

        for x in 0..width {
            let pixel = gray.get_pixel(x, y)[0] as f32;
            sum += pixel;
            sum_sq += pixel * pixel;
        }

        let mean = sum / width as f32;
        let variance = sum_sq / width as f32 - mean * mean;
        variance.max(0.0)
    }

    /// 查找文本水平范围
    fn find_text_horizontal_range(&self, gray: &image::GrayImage, y_start: u32, y_end: u32) -> Option<(u32, u32)> {
        let width = gray.width();
        let mut x_start = width;
        let mut x_end = 0u32;

        for y in y_start..y_end.min(gray.height()) {
            for x in 0..width {
                let pixel = gray.get_pixel(x, y)[0];
                // 文本通常是深色（低亮度）在浅色背景上
                if pixel < 200 {
                    x_start = x_start.min(x);
                    x_end = x_end.max(x);
                }
            }
        }

        if x_start < x_end {
            Some((x_start, x_end))
        } else {
            None
        }
    }

    /// 合并文本行
    fn merge_text_lines(&self, lines: Vec<[u32; 4]>) -> Vec<[u32; 4]> {
        if lines.is_empty() {
            return Vec::new();
        }

        let mut merged = Vec::new();
        let mut current = lines[0];

        for line in lines.iter().skip(1) {
            // 如果水平位置相近，合并
            let x_overlap = (current[0] as i32 - line[0] as i32).abs() < 50;
            let y_close = ((current[1] + current[3]) as i32) - (line[1] as i32) < 30;

            if x_overlap && y_close {
                // 扩展当前块
                current[2] = current[2].max(line[0] + line[2] - current[0]);
                current[3] = line[1] + line[3] - current[1];
            } else {
                merged.push(current);
                current = *line;
            }
        }
        merged.push(current);

        merged
    }

    /// 合并重叠元素
    fn merge_overlapping_elements(&self, elements: Vec<UiElement>, threshold: f32) -> Vec<UiElement> {
        let mut result = Vec::new();
        let mut used = vec![false; elements.len()];

        for i in 0..elements.len() {
            if used[i] {
                continue;
            }

            let mut merged = elements[i].clone();
            used[i] = true;

            for j in (i + 1)..elements.len() {
                if used[j] {
                    continue;
                }

                let overlap = self.calculate_overlap(&merged.bounds, &elements[j].bounds);
                if overlap > threshold {
                    // 合并两个元素
                    merged.bounds = self.merge_bounds(&merged.bounds, &elements[j].bounds);
                    merged.center = [
                        merged.bounds[0] + merged.bounds[2] / 2,
                        merged.bounds[1] + merged.bounds[3] / 2,
                    ];
                    used[j] = true;
                }
            }

            result.push(merged);
        }

        result
    }

    /// 计算两个区域的重叠比例
    fn calculate_overlap(&self, a: &[u32; 4], b: &[u32; 4]) -> f32 {
        let x1 = a[0].max(b[0]);
        let y1 = a[1].max(b[1]);
        let x2 = (a[0] + a[2]).min(b[0] + b[2]);
        let y2 = (a[1] + a[3]).min(b[1] + b[3]);

        if x1 >= x2 || y1 >= y2 {
            return 0.0;
        }

        let intersection = ((x2 - x1) * (y2 - y1)) as f32;
        let area_a = (a[2] * a[3]) as f32;
        let area_b = (b[2] * b[3]) as f32;

        intersection / area_a.min(area_b)
    }

    /// 合并两个边界框
    fn merge_bounds(&self, a: &[u32; 4], b: &[u32; 4]) -> [u32; 4] {
        let x1 = a[0].min(b[0]);
        let y1 = a[1].min(b[1]);
        let x2 = (a[0] + a[2]).max(b[0] + b[2]);
        let y2 = (a[1] + a[3]).max(b[1] + b[3]);

        [x1, y1, x2 - x1, y2 - y1]
    }

    /// 从区域提取文字（简化版，实际应该使用 OCR）
    fn extract_text_from_region(&self, _image: &DynamicImage, region: &[u32; 4]) -> Option<String> {
        // 这里是一个简化的模拟实现
        // 实际应用中应该调用 Tesseract 或其他 OCR 引擎

        // 根据区域位置和大小生成描述性文本
        let area = region[2] * region[3];

        if area > 5000 && region[2] > region[3] * 2 {
            // 可能是按钮文字
            Some(format!("按钮区域_{}x{}", region[2], region[3]))
        } else if region[3] < 100 {
            // 可能是文本行
            Some(format!("文本行_{}x{}", region[2], region[3]))
        } else {
            None
        }
    }
}

impl Default for ImageRecognizer {
    fn default() -> Self {
        Self::new()
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn test_recognition_result() {
        let mut result = RecognitionResult::new(1920, 1080);

        let element = UiElement {
            element_type: UiElementType::Button,
            bounds: [100, 200, 150, 50],
            text: Some("确认".to_string()),
            center: [175, 225],
            confidence: 0.85,
            properties: HashMap::new(),
        };

        result.add_element(element);

        assert_eq!(result.text_stats.total_button_elements, 1);
        assert!(result.to_json().is_ok());
    }
}
