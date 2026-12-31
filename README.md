# Dynamic Boards · 造标牌

<img src="DynamicBoard/Properties/Thumbnail.jpg" align="right" width="194" alt="A puzzled mouse at a Dynamic Boards signpost" />

**为《都市：天际线 II》制作指路街牌和实时交通信息牌，无需 Write Everywhere（WE）。** 在路口指向医院和车站，在站台突出下一班车，或在大厅同时显示公交、有轨电车、地铁和火车。

Build wayfinding signs and live transit displays in Cities: Skylines II. **No Write Everywhere dependency.** Choose a platform display for the next departure or a hall layout for several routes.

[订阅 · Paradox Mods](https://mods.paradoxplaza.com/mods/172836/Windows)　[下载 · Windows 1.2.0](https://github.com/zilianli/DynamicBoard/releases/download/v1.2.0/DynamicBoard-1.2.0.zip)　[模板示例 · Templates](Docs/Templates-v1/Examples)　[English guide](#english)　[反馈 · Issues](https://github.com/zilianli/DynamicBoard/issues)

<br clear="right" />

## 1.2.0 更新

- 新版编辑器按选类型、放位置、样式排版、细节位置引导操作。按 **Alt + Shift + B** 开关工具，点 **?** 查看说明。
- 可导出信息牌设计、手写 JSON 或导入别人分享的模板。导入页将导出、目录操作和文件列表分组，刷新、应用和导入靠右对齐。
- 贴墙单面横牌可按比例缩放，宽度 **0.30–50.00 米**。中文名称改为「造标牌」，原订阅和本地数据目录继续使用。

![国铁、德国、法国和意大利的站台与门厅预设](DynamicBoard/Properties/presets-zh.png)

## 中文使用指南

**安装**　订阅后在当前播放集启用并重启。手动安装时，把 Windows 发布包解压到 `%USERPROFILE%\AppData\LocalLow\Colossal Order\Cities Skylines II\Mods\DynamicBoard`。DLL 和 `images` 文件夹应当同级。两种安装方式选一种，备份要放在游戏数据目录之外。

1. **选类型**　进入城市，点路牌图标或按 **Alt + Shift + B**。选择「街牌」「信息牌」或「编辑」。编辑已有标牌时，点击蓝色标记或牌面。
2. **放位置**　左键在地图放下标牌。街牌可点选 1 公里内的建筑和车站，最多 6 个目的地。信息牌可在地图点选站点，在「站点与线路」核对绑定和方向。大城市建议手动选站。
3. **样式排版**　在「预设」挑选样式。站台版突出下一班车，门厅版展示多条线路，自动版按站点适配。点击左侧预览中的内容可以直编。动态队列会优先显示即将进站和正在上下客的车辆。可在「排版」「轮播」「样式」「字体与图片」中继续调整。
4. **细节位置**　点「调位置」，拖动三轴箭头或旋转弧，再点「完成标牌」。右键按提示退一步，撤销恢复到进入当前步骤时的状态。最后保存城市。

### 分享信息牌模板

在第 3 步选择 **预设 → JSON → 导出当前牌面**。点「打开目录」，修改导出的文件，或放入 [示例](Docs/Templates-v1/Examples)。使用 UTF-8 编码，单个文件不超过 64 KiB。刷新后点文件旁的「导入」，会在「我的模板」新增一份。**点「应用」才会更换当前牌面**，保留站点、尺寸、安装类别和位置。同名模板自动加后缀。

[模板制作指南](Docs/Templates-v1/README.md) · [字段规范](Docs/Templates-v1/board.schema.json) · [下载示例和规范](https://github.com/zilianli/DynamicBoard/releases/download/v1.2.0/DynamicBoards-Templates-1.2.0.zip)

![JSON 导入，导出与应用的操作位置](DynamicBoard/Properties/templates-zh.png)

### 调整贴墙宽度

选择贴墙单面横牌和标准尺寸，再点「缩放」。输入宽度精确到厘米，或用加减键每次调整 0.10 米。回车或勾号确认，Esc 或叉号取消。高度按比例变化。重新选择标准尺寸或切换到立式、吊装、竖版会清除自定义宽度。缩放时沿用原档位的贴图分辨率，大幅放大后近看可能变软。宽度随标牌存档，独立于 JSON 模板。

## English

**Install one copy.** Subscribe to [Paradox Mods 172836](https://mods.paradoxplaza.com/mods/172836/Windows), enable it in your active playset and restart. For manual installation, extract the Windows release ZIP into `%USERPROFILE%\AppData\LocalLow\Colossal Order\Cities Skylines II\Mods\DynamicBoard`. Keep the DLLs and the `images` folder together. Store backups outside the game data directory.

1. Press **Alt + Shift + B** in a city or click the signpost icon. Select Street, Board or Edit. For an existing sign, click its blue marker or face. The **?** button opens the guide.
2. Left-click to place a sign. Pick up to six buildings or stations within 1 km for a street sign. For a transit board, click stops on the map and check directions under **Stops & lines**. Manual selection is recommended for large cities.
3. Choose a preset under **Style**. Platform layouts focus on the next departure, hall layouts list routes, and Auto adapts to the station. The live queue prioritizes approaching and boarding vehicles. Click the preview to edit content. Use Layout, Playback, Style and Fonts & images for further changes.
4. Select **Adjust position**, drag the axes or rotation arc and choose **Finish sign**. Right-click to step back as indicated. Undo restores the state at the start of the current step. Save your city.

**New in 1.2.0**　Select **Wall** on a single-sided landscape board. Choose a standard size, then **Scale**. Enter a width from 0.30 to 50.00 m or adjust by 0.10 m with the step buttons. Height follows the aspect ratio. Choose a standard size or a different mount to reset. Large increases can soften the texture. Custom width is stored with the sign.

![Wall display width control](DynamicBoard/Properties/wall-en.png)

**Share a design**　Choose **Presets → JSON → Export current design**. Open the folder and edit the JSON, or copy in an [example](Docs/Templates-v1/Examples). Use UTF-8 and keep each file within 64 KiB. Refresh the list and choose Import to add a copy to My templates. Choose Apply to change the design while keeping the station bindings, size and position. Duplicate names get a suffix. See the [schema](Docs/Templates-v1/board.schema.json) for valid fields.

![Editing six street sign destinations](DynamicBoard/Properties/street-en.png)

## 牌面与存档 · Displays and saves

前四张图为新版编辑器与示例数据。下图对比国铁、德国、法国和意大利的门厅与站台版式。

The editor images above use sample data. Below are hall and platform layouts in Chinese, German, French and Italian styles.

![Regional hall and platform layouts](DynamicBoard/Properties/styles-1.1.jpg)

**先备份存档。** 新版存档请勿在禁用模组或回退旧版后覆盖保存。图片、字体和本地模板需另外复制 `ModsData/DynamicBoard`。JSON 只记录资源文件名。

**Back up your city first.** Avoid overwriting a save with an older version or with this mod disabled. Copy `ModsData/DynamicBoard` separately for local presets, PNGs and fonts. JSON references assets by filename.

## Build

Install the Cities: Skylines II modding toolchain, .NET Framework 4.8 developer pack and Node.js 18 or later. UI checks use the game's fonts and Chromium (Chrome, Edge or PANEL_BROWSER). This PowerShell build targets a separate staging directory.

```powershell
Set-Location DynamicBoard/UI
npm ci
npm test
npm run build
node tests/suite.cjs runtime
npm run layout
Set-Location ../..
dotnet run --project DynamicBoard.Tests -c Release
$stage = Join-Path $PWD 'artifacts/stage'
dotnet build DynamicBoard/DynamicBoard.csproj -c Release "-p:DeployDir=$stage" "-p:CustomDeployDir=$stage" -p:PublicRelease=true
./Docs/Package-Release.ps1 -Stage $stage
```
