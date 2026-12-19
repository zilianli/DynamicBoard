# Dynamic Boards · 动态标牌

<img align="right" src="DynamicBoard/Properties/Thumbnail.png" width="220" alt="A little mouse follows a sign pointing to Dynamic Boards" />

为《都市：天际线 II》添加指路街牌和实时交通信息牌。给地铁入口挂一块大字站牌，或在换乘大厅同时显示公交、电车、地铁和火车的运行状态。

Add street signs and live passenger information to Cities: Skylines II. Point visitors toward a landmark, put the next stop above a platform or show buses, trams, trains and metro services on one concourse board.

**Windows x64 · 1.0.1 · Tested on 1.7.0f1**  
[Paradox Mods 订阅 / Subscribe](https://mods.paradoxplaza.com/mods/172836/Windows) · [手动安装 / Download ZIP](https://github.com/zilianli/DynamicBoard/releases/download/v1.0.1/DynamicBoard-1.0.1.zip) · [English guide](#english) · [反馈 / Issues](https://github.com/zilianli/DynamicBoard/issues)

<br clear="right" />

## 中文使用指南

**订阅安装**　在 Paradox Mods 搜索 `172836` 或 `Dynamic Boards`，将「动态标牌」添加到当前播放集。已手动安装的玩家请先退出游戏，把本地版移出 Mods 目录，避免重复加载。订阅后跳过下方手动安装步骤。

**手动安装**　退出游戏，备份常用存档。将安装包中的六个文件解压到下面的目录，确保打开目录就能看到 `DynamicBoard.dll`。更新时先把旧版移到 Mods 外。

```text
%USERPROFILE%\AppData\LocalLow\Colossal Order\Cities Skylines II\Mods\DynamicBoard
```

1. **放置**　进入城市，点左上角 **DB** 或按 **Alt+Shift+B**。选「街牌」或「信息牌」，选择外形后在地图上放置。
2. **绑定**　点「编辑」，点击蓝色标记选牌，橙色表示悬停或选中。街牌最多添加六个目的地。信息牌可在「站点」自动搜索附近车站，也可以手动绑定站台，按交通方式筛选。
3. **排版**　站台用单班大字，门厅用多行队列。中、大横牌的线路区足够宽时显示起点、终点和下一站。窄立牌选动态队列可查看候车人数，缺少数据时显示横线。即将进站和正在上下客的车辆优先显示。
4. **预览**　直接选择本机字体，调整字号、对齐、粗体和斜体。中间画布显示已应用的牌面快照。拖动分区后点「应用分区」，海报和未应用的分区草稿使用示意预览。
5. **自定义资源**　点「资源目录」，将 PNG 放进 `Backgrounds`，TTF、OTF 或 TTC 放进 `Fonts`，再点「刷新资源」。广告可在「排版」中设置最多三张图片。跨电脑读档时请另行复制自定义资源。

## English

**Subscribe.** Find `172836` or `Dynamic Boards` in Paradox Mods and add it to your active playset. If you installed a local copy, close the game and move that copy outside Mods before enabling the subscription. Skip manual installation if you subscribe.

**Manual installation.** Close the game and back up your save. Extract the six release files into the folder above, with `DynamicBoard.dll` directly inside it. Keep only one installed copy. The internal folder name remains **DynamicBoard** for compatibility.

1. **Place a sign.** Open **DB** or press **Alt+Shift+B**. Choose 街牌 for directions or 信息牌 for a transit display. Choose a shape and click on the map.
2. **Connect it.** In 编辑 (Edit), click a blue marker. Orange marks the hovered or selected sign. Add up to six destinations to a street sign. For transit boards, open 站点 (Stops) and choose automatic detection or select platforms manually.
3. **Choose a layout.** Use 站台 for a single large service or 门厅 for multiple rows. On wide boards the next stop follows the platform direction. The upright dynamic queue shows waiting passengers when available. Approaching and boarding vehicles take priority.
4. **Adjust the text.** Open 排版 (Layout) to set a Windows font, scale, alignment, bold and italic. The preview is a snapshot. Drag panels and click 应用分区 to apply. Draft panels and poster text use a simplified preview.
5. **Add images.** In 自定义资源 (Custom resources), click 资源目录. Put PNGs in `Backgrounds` and TTF, OTF or TTC files in `Fonts`. Click 刷新资源 to refresh. The advertising panel cycles through up to three images. Copy custom files separately when moving a save.

## 游戏实拍 · In-game screenshots

### 站点绑定与交通筛选 · Station and transport filters

![Binding the elevated station to a board with an Italian-style header](DynamicBoard/Properties/station.png)

### 分区和字体 · Layout and typography

![A platform board highlights an approaching metro in amber](DynamicBoard/Properties/layout.png)

### 国铁风格配色 · Colour controls

![Colour settings for a platform board](DynamicBoard/Properties/palette.png)

### 自定义资源 · Local images and fonts

![Local asset folders and preview](DynamicBoard/Properties/resources.png)

## 使用提示 · Notes

繁忙站点建议选多行牌，或按交通方式筛选。到站频繁时，其他方向可能延后显示。设置中的 150 米或 200 米控制牌面内容距离，超过后只保留牌体和底色。大字号会按可用空间缩放。

Use multiple rows or filter services at busy stops. Frequent arrivals can delay other directions. Beyond the selected 150 or 200 metre content distance, only the model and base colours remain until the model limit. Large text fits within its assigned area.

## Build

Install the Cities: Skylines II modding toolchain, .NET Framework 4.8 developer pack and Node.js 18 or later. Run these commands from the repository root in PowerShell. The build uses a separate staging folder.

```powershell
Set-Location DynamicBoard/UI
npm ci
npm test
npm run build
Set-Location ../..
dotnet run --project DynamicBoard.Tests -c Release
$stage = Join-Path $PWD 'artifacts/stage'
dotnet build DynamicBoard/DynamicBoard.csproj -c Release "-p:DeployDir=$stage" "-p:CustomDeployDir=$stage" -p:PublicRelease=true
```
