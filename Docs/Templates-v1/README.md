# 造标牌 · 自制信息牌模板

适用于 Dynamic Boards 1.2.0。信息牌模板只保存牌面设计和显示规则。应用模板会替换选中信息牌的设计，保留站点、线路绑定、安装类别、尺寸、位置和方向。到站、候车人数和站序仍由存档中的交通数据提供。

## 第一次使用

1. 放置或选中一块信息牌，在第 3 步打开 **预设 → JSON → 打开目录**。也可点 **导出当前牌面** 生成一个可编辑的起点。导出只写新文件。
2. 从 [Examples](Examples) 选择示例，直接把一个或多个 `.json` 文件放进刚打开的目录。只读取该层文件。使用 UTF-8 文本编辑器修改 `name` 和 `style`，保存后点 **刷新**。
3. 点文件旁的 **导入**。成功后会在 **我的模板** 生成新预设，同名自动追加后缀。点 **应用** 才会更改当前信息牌。修改 JSON 后重新导入会保留上一份预设。
4. 如果显示“请检查”，根据字段名或 JSON 行号修正文件再刷新。无效文件不会写入模板库。导入后可以移去源 JSON，原有的本地预设保存在上级目录。

Windows 默认目录为 `%USERPROFILE%\AppData\LocalLow\Colossal Order\Cities Skylines II\ModsData\DynamicBoard\Presets\Import`。若游戏数据目录已迁移，以游戏中的“打开目录”为准。字体和 PNG 只记录文件名，分享时请将有分发权限的资源分别放入 `DynamicBoard\Fonts` 和 `DynamicBoard\Backgrounds`，再刷新资源。

## 从最小模板开始

```json
{
  "schemaVersion": 1,
  "name": "中央站蓝牌",
  "style": {
    "LayoutPreset": 4,
    "HeaderSubtitle": "换乘大厅",
    "HeaderBgColor": "#104777",
    "AlternateRows": true,
    "OddRowColor": "#12253B",
    "EvenRowColor": "#213E5A"
  }
}
```

文件上限 64 KiB，根对象只允许上述三个键。模板名 1 至 64 个字符，沿用 Windows 文件名限制，不能含点、路径或首尾空白。字段名区分大小写。至少写一个牌面字段，省略的字段取新版信息牌默认值。数字、布尔值直接写，颜色统一用带井号的六位 RGB 字符串。勿重复键、写入换行控制符或让文字带首尾空格。

[board.schema.json](board.schema.json) 用于编辑器提示。可在 VS Code 的 JSON Schemas 设置中按文件路径关联，单独存放这份规范。导入器会复核 UTF-8 字节数、分区重叠、资源名称和时钟组合。

## 常用字段

| 字段 | 含义和可选值 |
| --- | --- |
| LayoutPreset | 0 经典列表，1 双色顶栏，2 极简卡片，3 站序，4 动态队列，5 国铁，6 德国，7 法国，8 意大利 |
| PanelLayout | 分区字符串，留空使用布局默认值。下节有格式和例子 |
| HeaderSubtitle / ScrollNoticeText | 顶栏副标题最多 61 个 UTF-8 字节，公告最多 125 字节。常用汉字每字 3 字节 |
| EnableScrollZone / FixedRowCount | 开关分页和公告，固定行数 0 到 4。开启动态置顶时建议用 0 |
| OverflowMode | 0 省略，1 循环滚动，2 静态显示 |
| PlaybackMode / PageSpeed | 模式 0 线路，1 线路与海报，2 仅海报。速度 0 标准，1 快，2 慢 |
| Poster1 / Poster2 / Poster3 | 每张文字海报最多 61 字节，用竖线分隔标题和副文。仅海报模式至少填一张 |
| Ad1 / Ad2 / Ad3 | 广告区的本地 PNG 文件名，每个最多 125 字节 |
| FontName / TextScale | 空字符串使用默认字体。可用本地 ttf、otf、ttc 文件名或从游戏导出的 Windows 字体标识，最长 61 字节。字号 70 到 150，0 沿用默认 |
| TextAlign / TextFlags | 对齐 0 自动，1 左，2 中，3 右。字体 0 常规，1 粗体，2 斜体，3 粗斜体。指定语言时加上语言编号的 4 倍，建议沿用导出值 |
| AlternateRows / OddRowColor / EvenRowColor | 开关交替行色，分别设置奇数行和偶数行底色 |
| BackgroundColor / PrimaryTextColor / SecondaryTextColor | 主背景与主次文字颜色 |
| HeaderBgColor / HeaderTextColor / AccentColor | 顶栏底色、标题文字、强调色 |
| ScrollBgColor / ScrollTextColor | 公告背景色、文字颜色 |
| ClockOptions / ClockColor | 时钟 0 关闭，258 为字号 32 的时间，260 为同字号日期和时间。自由位置请在游戏中调整后导出 |
| BackgroundMode / BackgroundPngName / PngFitMode | 背景 0 纯色或底纹，1 需要本地 PNG 文件名。适配 0 裁切，1 拉伸，2 完整显示 |
| BackgroundOverlayAlpha / EmissiveIntensity | 蒙层 0 到 0.90，自发光 0 到 1，最多两位小数 |
| Pattern / ScrollPattern | 主区与公告底纹，0 无，1 拉丝，2 网格，3 斜纹，4 点阵 |
| ShowFrame / FrameColor / FrameFinish | 边框开关、颜色以及材质。0 哑光，1 高光 |
| PanelShape / StandStyle | 贴墙和吊装 0 矩形，1 圆角。立式 0 灯箱，1 超薄 |

## 分区网格

以左上角为原点，整块面板划分为 20 × 20 格。每格占相应方向的 5%。首字母 H 表示门厅，P 表示站台，A 表示自动适配。冒号后依次填写站名、线路、公告、广告四个矩形，用分号分开。每个矩形按左边距、上边距、宽、高写四个非负整数。隐藏区填 `-`。线路区必填，最小 11 × 10，其他已启用区域最小 4 × 2。矩形不能重叠或越界。

- `H:0,0,20,4;0,4,20,14;0,18,20,2;-` 将顶部 20% 留给站名，中间 70% 给线路，底部 10% 给公告。
- `A:0,0,20,3;0,3,15,15;0,18,20,2;15,3,5,15` 在中段右侧留出 25% 宽度的广告位。再设置 `Ad1` 等文件名即可。

## 贴墙单面牌的尺寸

先选 S、M、L、XL 或 XXL 确定排版和长宽比，再点 **缩放**，输入 0.30 至 50.00 米的宽度。可用加减键每次调整 0.10 米，直接输入精确到 0.01 米。回车或勾号确认，Esc 或叉号取消。再次点标准档位会清除自定义宽度。切为立式、吊装或竖版也会清除。街牌没有该选项。

高度按原比例自动计算，贴墙厚度保持原值。大幅放大时纹理分辨率沿用原档位，近看可能变软。自定义尺寸随标牌写入存档，独立于 JSON 模板。旧版本未验证读取带自定义尺寸的存档，实测请另存副本。
