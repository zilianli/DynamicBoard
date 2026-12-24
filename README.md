# Dynamic Boards · 动态标牌

<img align="right" src="DynamicBoard/Properties/Thumbnail.png" width="220" alt="A little mouse follows a sign pointing to Dynamic Boards" />

**无需 Write Everywhere（WE）。** 为《都市：天际线 II》添加指路街牌和实时交通信息牌。给地铁入口挂一块大字站牌，或在换乘大厅同时显示公交、电车、地铁和火车的运行状态。

**No Write Everywhere (WE) required.** Add street signs and live passenger information to Cities: Skylines II. Point visitors toward a landmark, put the next stop above a platform or show buses, trams, trains and metro services on one concourse board.

**Windows x64 · 1.1.0 · Tested on 1.7.0f1**

[Paradox Mods 订阅 / Subscribe](https://mods.paradoxplaza.com/mods/172836/Windows) · [手动安装 / Download ZIP](https://github.com/zilianli/DynamicBoard/releases/download/v1.1.0/DynamicBoard-1.1.0.zip) · [English guide](#english) · [反馈 / Issues](https://github.com/zilianli/DynamicBoard/issues)

<br clear="right" />

## 1.1 新版车站资讯牌 · New station displays

![国铁、德国、法国、意大利四套牌面的门厅与站台版式 · Hall and platform layouts](DynamicBoard/Properties/styles-1.1.jpg)

牌面示例由模组的绘制代码用示例数据生成。Faces rendered by the mod with sample data.

**1.1 新增**

- 全新车站资讯牌：国铁、德国、法国、意大利四套设计，各有门厅、站台和自动版式（见第一张图）。在「模板」中选用，原有标牌保持原样。
- 界面和牌面支持 12 种语言，每块牌可单独选择语言。
- 字号更大更易读。线路图本站到下一站为实线，其余虚线，并显示始发站。
- 放置后直接出现三轴箭头和旋转弧线，近距离和水平视角都清晰；放置时不再有建筑高亮干扰。
- 渲染距离随标牌尺寸调整，XL / XXL 远处也能看到。面板可开关标牌投影。
- 用到新模板的存档不要用旧版模组打开后再保存。

**New in 1.1**

- New station displays in Chinese, German, French and Italian styles, each with Hall, Platform and Auto layouts (first image). Pick them from the presets; existing signs keep their look.
- Editor and sign faces in 12 languages, selectable per sign.
- Larger type. The route strip is solid from this stop to the next, dashed elsewhere, and shows the origin.
- Axis arrows and a rotation arc appear right after placing and stay clear up close and at eye level. Building highlights no longer get in the way.
- Visible range scales with sign size. Sign shadows can be switched on or off in the panel.
- Do not re-save a city that uses the new presets with an older mod version.

## 中文使用指南

**订阅安装**　在 Paradox Mods 搜索 `172836` 或 `Dynamic Boards`，将「动态标牌」添加到当前播放集。已手动安装的玩家请先退出游戏，把本地版移出 Mods 目录，避免重复加载。订阅后跳过下方手动安装步骤。

**手动安装**　退出游戏，备份常用存档。将安装包中的六个文件解压到下面的目录，确保打开目录就能看到 `DynamicBoard.dll`。更新时先把旧版移到 Mods 外。

```text
%USERPROFILE%\AppData\LocalLow\Colossal Order\Cities Skylines II\Mods\DynamicBoard
```

**第一次使用**

1. 在当前播放集启用模组，重启游戏并进入城市。点击 DB。如果安装了 Mod Button Manager，先展开九宫格。左侧面板的语言菜单可选 12 种语言，默认跟随游戏。
2. 做指路牌时，选「街牌」，选好指路臂外形后左键放置。点击「添加目的地」，在 1 公里内点选建筑，右键结束。每块街牌最多可指向 6 个目的地。
3. 做车站牌时，选「信息牌」，先选竖版、贴墙、立式或吊装。横牌可选 S 至 XXL，XL 宽 10 米，XXL 宽 25 米。放好后打开「站点 → 手动选择 → 地图点选车站 / 站台」，选择站点后右键结束。也可以选「附近自动」。
4. 修改已有标牌时，选「编辑」，点击蓝色标记或牌面。用「移动」重新吸附，用「微调」拖动三轴箭头和旋转环，确认后点「固定」。

**调整信息牌**

- 在「站点」筛选交通方式，在「线路」查看线路和方向。动态队列优先显示停靠和即将进站的车辆。窄竖牌右侧显示候车人数，缺少数据时显示横线。
- 打开「排版 → 车站时钟」。自动模式在窄顶栏显示时分，空间充足时加上游戏年月。可改字号、对齐或自由定位。时钟与城市时间同步。车辆到站情况用运行状态表示。
- 打开「样式 → 配色 → 框架」选色或输入六位色值。边框与支架共用颜色，编辑高亮期间可在中间预览查看。贴墙和吊装可切换有无边框。多行牌可启用交替行色，分别设置奇数行和偶数行。
- 在「自定义资源」打开目录，把 PNG 放进 Backgrounds，字体放进 Fonts，再刷新资源。广告在「排版」中选择位置和图片，文字海报在「轮播」中设置。换电脑时需一并复制自定义资源。
- 顶栏「应用修改」确认当前标牌的修改。「撤销」恢复至选中时或上次应用时。「保存模板」可将样式用于其他标牌。保存城市才能保留标牌。

## English

**Subscribe.** Find `172836` or `Dynamic Boards` in Paradox Mods and add it to your active playset. If you installed a local copy, close the game and move that copy outside Mods before enabling the subscription. Skip manual installation if you subscribe.

**Manual installation.** Close the game and back up your save. Extract the six release files into the folder above, with `DynamicBoard.dll` directly inside it. Keep only one installed copy. The internal folder name remains **DynamicBoard** for compatibility.

**Getting started**

1. Enable the mod in your active playset, restart the game and open a city. Click DB. If you use Mod Button Manager, expand its grid first. The language menu on the left offers 12 languages and follows the game by default.
2. Choose Street, pick an arm shape and click to place it. Select Add targets and click up to six buildings within 1 km. Right-click to finish.
3. Choose Board and pick Tall, Wall, Stand or Hang. Landscape boards offer S through XXL. XL is 10 m wide and XXL is 25 m wide. After placement, open Stops → Manual → Pick stations or stops. Select the stops and right-click to finish, or choose Nearby for automatic binding.
4. To change an existing sign, choose Edit and click a blue marker or the sign itself. Use Move to snap to a new surface, then Adjust to drag the axes or rotation handle. Click Lock to finish.

**Customizing a board**

- Filter transport types under Stops. Check routes and directions under Lines. The live queue gives priority to boarding and approaching vehicles. Tall queues show the waiting passenger count when available.
- Open Layout → Station clock. Auto shows game time on narrow headers and adds the year and month when space allows. Use Custom to reposition it. The clock follows city time. Vehicle rows show service status.
- Select Style → Colors → Frame and choose a swatch or enter a six-digit hex color. Check the preview while the sign is highlighted. The frame and supports share a color. Wall and hanging boards can be borderless. Choose Alternate to set separate odd and even row colors.
- Open Assets, put PNGs in Backgrounds and fonts in Fonts, then refresh. Choose ad slots under Layout and text posters under Pages. Copy custom files separately when moving a save to another computer.
- Apply sets an undo point for the selected sign. Undo returns to the last Apply or to the state when you selected it. Save preset reuses the style on other signs. Save your city to keep the signs.

## 游戏实拍 · In-game screenshots

界面支持 12 种语言，示例中的站名和线路来自中文存档。The editor language can be changed independently. Station and line names come from the city.

### 绑定站点与加载资源 · Stops and local assets

![站点绑定与交通方式](DynamicBoard/Properties/station.png)
![Custom images and fonts](DynamicBoard/Properties/resources.png)

### 排版与车站时钟 · Layout and station clock

![排版和时钟设置](DynamicBoard/Properties/layout.png)
![Station clock and text settings in English](DynamicBoard/Properties/clock-en.png)

### 边框预览与交替行色 · Frame preview and alternating rows

![灯箱边框色与线路交替底色](DynamicBoard/Properties/palette.png)
![Frame palette and board preview in English](DynamicBoard/Properties/frame-en.png)

## 使用提示 · Notes

**车站资讯牌**　「模板」中有国铁、德国、法国、意大利四套设计，各有门厅、站台和自动三种版式。门厅列出多条线路，站台突出下一班、前后站和换乘线路，自动按绑定的站点选择。牌面只使用游戏内可用的信息：线路、方向、前后站、运行状态、候车人数和城市时间。候车人数从 10 人起按 5 人、从 100 人起按 10 人取整。原有标牌保持原样，换用模板后才会改变。用到新模板的存档不要用旧版模组打开后再保存。

**Station displays.** Presets include Chinese, German, French and Italian designs, each with Hall, Platform and Auto layouts. Hall lists several services. Platform highlights the next service, neighbouring stops and transfers. Auto picks one from the bound stops. Faces only show what the game knows: line, direction, neighbouring stops, vehicle state, passengers waiting and city time. Waiting counts are rounded to 5 from 10 passengers and to 10 from 100. Existing signs keep their look until you apply a preset. Do not re-save a city that uses these designs with an older mod version.

**牌面语言**　每块标牌可单独选择文字语言，也可跟随游戏。支持简体中文、繁体中文、英、德、法、意、西、葡、日、韩、波兰和俄语。站名、线路名和自己输入的文字不翻译。

**Board language.** Each sign can use its own language or follow the game: Simplified and Traditional Chinese, English, German, French, Italian, Spanish, Portuguese, Japanese, Korean, Polish and Russian. Stop names, line names and your own text are not translated.

**显示距离 · Visible range**　两项距离设置以 M 为基准，其他尺寸按倍率变化。下表为默认设置（模型 240 米，内容 150 米）。Both distance settings refer to size M. Defaults:

| | S | M | L | 竖牌 Tall | XL | XXL |
| --- | --- | --- | --- | --- | --- | --- |
| 文字 Content (m) | 120 | 150 | 195 | 180 | 405 | 795 |
| 模型 Model (m) | 240 | 240 | 300 | 288 | 720 | 1440 |

**超大信息牌（1.0.2）**　放置或编辑时可选 XL（10 × 5 米）和 XXL（25 × 12.5 米）。尺寸按显示区计算，外框另计。两档均按 L 等比放大，支持贴墙、立式和吊装，沿用 L 的六行上限与 1024 × 512 贴图。

**Extra-large boards (1.0.2)**　Choose XL (10 × 5 m) or XXL (25 × 12.5 m) when placing or editing a board. Dimensions exclude the frame. Both sizes scale the entire L model for wall, freestanding and suspended mounts, retaining the six-row limit and 1024 × 512 texture.

**1.0.2**　放置或移动时打开「地下视图」，选择「贴墙」，点击「归零」后指向地下墙面。偏移相对吸附面计算，范围为 −50 至 +25 米。用 ±5 米快速定位，用 Page Up / Page Down 微调 20 厘米，按住 Shift 微调 5 厘米。若设施没有可选表面，可关闭地下视图，从地面向下调整。

**1.0.2**　When placing or moving a wall sign, enable underground view (地下视图), reset the offset (归零) and point at the wall. Height is relative to the snapped surface, from −50 to +25 metres. Use the 5 m buttons for large changes and Page Up / Page Down for 20 cm steps. Hold Shift for 5 cm steps. Where no underground surface is selectable, switch back to surface view and lower the sign manually.

繁忙站点建议选多行牌，或按交通方式筛选。到站频繁时，其他方向可能延后显示。设置中的 150 米或 200 米是 M 尺寸的牌面内容距离，超过后只保留牌体和底色。大字号会按可用空间缩放。

Use multiple rows or filter services at busy stops. Frequent arrivals can delay other directions. Beyond the content distance (150 or 200 metres for size M), only the model and base colours remain until the model limit. Large text fits within its assigned area.

## 存档与卸载 · Saves and removal

**存档**　标牌保存在城市存档内，请先备份。按游戏 1.7.0f1 的读档机制，移除模组后游戏会跳过无法识别的标牌数据，城市仍可载入；但在没有模组的状态下保存，标牌会永久丢失。使用过 1.0.2 时钟、交替行色、支架加长或 XL / XXL 尺寸的存档，不要用旧版模组打开后再保存，旧版读不了新数据。PNG、字体和模板放在 ModsData/DynamicBoard，不在存档里。

**Saves.** Signs are stored inside the city save, so back it up first. According to the game's 1.7.0f1 loader, removing the mod skips the unknown sign data and the city still loads, but saving without the mod permanently drops the signs. Do not open and re-save with an older mod version any save that uses the 1.0.2 clock, alternating row colours, support extension or XL / XXL sizes, because older versions cannot read the new data. PNGs, fonts and presets live in ModsData/DynamicBoard and are not in the save.

**性能**　「附近自动」会反复扫描站点，大城市建议手动选择站点；必要时调低显示距离。

**Performance.** Nearby auto binding scans stops repeatedly. In big cities prefer manual stop selection, and lower the render or content distance if needed.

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
