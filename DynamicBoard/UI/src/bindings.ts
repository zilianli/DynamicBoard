import { bindValue, trigger } from "cs2/api";
import dictionaries from "lang";

const GROUP = "dynamicBoard";
export const uiLanguage$ = bindValue<number>(GROUP,"uiLanguage",1);
export const signLighting$ = bindValue<number>(GROUP,"signLighting",0);
export const uiLanguageSetting$ = bindValue<number>(GROUP,"uiLanguageSetting",0);
// Numbers are shared with C#: 0 follows the game, 1..12 index this list.
export const LANGUAGE_NAMES = ["","简体中文","繁體中文","English","Deutsch","Français","Italiano","Español","Português","日本語","한국어","Polski","Русский"];
let language = 1;
export const setLanguage = (v:number) => { language = v>=1 && v<=12 ? v : 1; };
export const tr = (zh:string,en:string) => language===1 ? zh : language===3 ? en : dictionaries[language]?.[en] || en;
/** tr() for text with values: both templates use {0}, {1}, ... placeholders. */
export const trf = (zh:string,en:string,...args:(string|number)[]) =>
  tr(zh,en).replace(/\{(\d+)\}/g,(m,i)=>args[i]===undefined ? m : String(args[i]));

// Chinese values that arrive from the game. They stay the comparison keys.
export const labels:Record<string,string> = {
  "极简暗黑":"Minimal dark","瑞士白牌":"Swiss white","轨交蓝白":"Metro blue","城际绿白":"Intercity green",
  "琥珀点阵":"Amber LED","搪瓷米白":"Ivory enamel","国铁":"China","德国":"Germany","法国":"France","意大利":"Italy",
  "站台":"Platform","门厅":"Hall","自动":"Auto","站台小牌":"Platform","门厅大牌":"Hall",
  "正在上下客":"Boarding","即将进站":"Arriving","运行中":"En route","已出站":"Departed","暂无班次":"No service",
  "上下客":"Boarding","将进站":"Arriving","无班次":"None",
  "公交":"Bus","电车":"Tram","有轨电车":"Tram","火车":"Train","地铁":"Metro","站点":"Station",
  "铁路换乘":"Rail interchange","综合换乘":"Interchange",
  "拓扑":"Route","四向":"4-way","前向":"Forward","后向":"Back","左转":"Left turn","右转":"Right turn",
  "请选择车站或站台":"Choose a stop or station","本站暂无停靠线路":"No lines serve this stop",
  "附近无匹配站点，请检查交通类型":"No matching stops nearby. Check transit types.",
  "已选站点无匹配站台，请检查交通类型":"No matching platform. Check transit types."
};
/** Translates a known game value, or each part of a " · " list. Unknown text is returned unchanged. */
export const dataLabel = (v:string) => language===1 ? v :
  v.split(" · ").map(k=>labels[k] ? tr(k,labels[k]) : k).join(" · ");
export const presetLabel = (p:PresetSummaryDto) => language===1 || !p.isBuiltIn ? p.name :
  dataLabel(p.name.split(/\s*·\s*/).join(" · "));
export const statusLabel = (v:string) => dataLabel(v);

const windowsFontLabels: Record<string, string> = {
  "msyh.ttc": "微软雅黑", "Deng.ttf": "等线", "simhei.ttf": "黑体",
  "simsun.ttc": "宋体", "simkai.ttf": "楷体", "simfang.ttf": "仿宋",
  "segoeui.ttf": "Segoe UI", "arial.ttf": "Arial", "georgia.ttf": "Georgia",
  "consola.ttf": "Consolas", "times.ttf": "Times New Roman",
};

export function fontLabel(value: string): string {
  if (!value || value === "Default") return tr("默认字体","Default");
  if (language>2 && value.startsWith("win:")) return ({ "msyh.ttc":"Microsoft YaHei", "Deng.ttf":"DengXian", "simhei.ttf":"SimHei", "simsun.ttc":"SimSun", "simkai.ttf":"KaiTi", "simfang.ttf":"FangSong" } as Record<string,string>)[value.slice(4)] || windowsFontLabels[value.slice(4)] || value.slice(4);
  return value.startsWith("win:") ? windowsFontLabels[value.slice(4)] || value.slice(4) : value;
}

export const isToolActive$ = bindValue<boolean>(GROUP, "isToolActive", false);
export const activeMode$ = bindValue<number>(GROUP, "activeMode", 0);
export const statusHint$ = bindValue<string>(GROUP, "statusHint", "");
export const draftValues$ = bindValue<string>(GROUP, "draftValues", "[]");
export const placementSize$ = bindValue<number>(GROUP, "placementSize", 1);
export const placementMount$ = bindValue<number>(GROUP, "placementMount", 1);
export const snapRoadEdge$ = bindValue<boolean>(GROUP, "snapRoadEdge", true);
export const allowAnarchy$ = bindValue<boolean>(GROUP, "allowAnarchy", false);
export const underground$ = bindValue<boolean>(GROUP, "underground", false);
export const previewElevation$ = bindValue<number>(GROUP, "previewElevation", 0);
export const availableFontsJson$ = bindValue<string>(GROUP, "availableFontsJson", "[\"Default\"]");
export const availableBgsJson$ = bindValue<string>(GROUP, "availableBgsJson", "[\"\"]");
export const availablePresetsJson$ = bindValue<string>(GROUP, "availablePresetsJson", "[]");
export const selectedSignJson$ = bindValue<string>(GROUP, "selectedSignJson", "null");

export interface PresetSummaryDto {
  name: string;
  isBuiltIn: boolean;
  category?: string;
  bg: string;
  header: string;
  text: string;
}

export interface StreetTargetDto {
  armKey: string;
  tier: number;
  dirLabel: string;
  name: string;
  customLabel: string;
  distance: string;
  straightDistance: string;
  isRoadDistance: boolean;
  isOutOfRange: boolean;
  useCustom: boolean;
  bgColor: string;
  textColor: string;
  distanceColor: string;
  pattern: number;
}

export interface TransitRowDto {
  routeIndex: number;
  routeVersion: number;
  hasCustomOverride: boolean;
  line: string;
  color: string;
  dest: string;
  passed?: string;
  upcoming?: string;
  portraitDest?: string;
  portraitNext?: string;
  portraitStatus?: string;
  portraitWait?: string;
  status: string;
}

export interface TransitTargetDto {
  entityIndex: number;
  entityVersion: number;
  name: string;
  kind: string;
  dist: string;
  routes: number;
  isBound?: boolean;
  noMatchingPlatform?: boolean;
}

export interface InfoBoardDto {
  hasBoundStop: boolean;
  emptyPrompt?: string;
  isAutoMode: boolean;
  stationName: string;
  customStationName: string;
  transportMask: number;
  stopCount: number;
  candidateSnapshotVersion: number;
  boundTargets: TransitTargetDto[];
  nearbyCandidates: TransitTargetDto[];
  rows: TransitRowDto[];
}

export interface Appearance {
  streetShape: number;
  panelShape: number;
  showFrame: boolean;
  standStyle: number;
}

export const appearanceJson$ = bindValue<string>(GROUP, "appearanceJson", "{}");

export interface SelectedSignDto extends Appearance {
  entityIndex: number;
  mode: number;
  size: number;
  mount: number;
  elevationOffset: number;
  supportExtension: number;
  font: string;
  textScale: number;
  textAlign: number;
  textFlags: number; // bit 0 bold, bit 1 italic
  boardLanguage?: number; // 0 follows the game, 1..12
  clockOptions?: number;
  clockColor?: string;
  alternateRows?: boolean;
  oddRowColor?: string;
  evenRowColor?: string;
  bgMode: number;
  pngFitMode: number;
  bgPng: string;
  overlayAlpha: number;
  bgColor: string;
  primaryColor: string;
  secondaryColor: string;
  frameColor: string;
  frameFinish: number; // 0 = Matte, 1 = Glossy
  pattern: number; // 0..4
  scrollPattern: number; // 0..4
  streetLayout: number;
  overflowMode: number;
  playbackMode: number;
  pageSpeed: number;
  poster1: string;
  poster2: string;
  poster3: string;
  panelLayout?: string;
  autoSingle?: boolean;
  stationProfile?: string;
  ads?: string[];
  layoutPreset: number; // 0..4, 5..8 national designs
  headerBgColor: string;
  headerTextColor: string;
  accentColor: string;
  scrollBgColor: string;
  scrollTextColor: string;
  fixedRowCount: number;
  effectiveFixedRows: number;
  linePages: number;
  previewSlots: number;
  lightBackground: boolean;
  maxFixedRows: number;
  enableScrollZone: boolean;
  headerSubtitle: string;
  scrollNotice: string;
  emissive: number;
  targets: StreetTargetDto[];
  infoBoard: InfoBoardDto | null;
}

export const dbActions = {
  finishChanges: (id:number,undo:boolean)=>trigger(GROUP,"finishChanges",id,undo),
  setSignLighting: (v:number)=>trigger(GROUP,"setSignLighting",v),
  setUiLanguage: (v:number)=>trigger(GROUP,"setUiLanguage",v),
  setBoardLanguage: (v:number)=>trigger(GROUP,"setBoardLanguage",v),
  setClock: (v:number)=>trigger(GROUP,"setClock",v),
  setClockColor: (v:string)=>trigger(GROUP,"setClockColor",v),
  setAppearance: (a: Appearance) =>
    trigger(GROUP, "setAppearance", a.streetShape, a.panelShape, a.showFrame, a.standStyle),
  toggleTool: () => trigger(GROUP, "toggleTool"),
  setMode: (mode: number) => trigger(GROUP, "setMode", mode),
  finishEditAndContinue: () => trigger(GROUP, "finishEditAndContinue"),
  setPlacementSize: (size: number) => trigger(GROUP, "setPlacementSize", size),
  setPlacementMount: (mount: number) => trigger(GROUP, "setPlacementMount", mount),
  setSnapRoadEdge: (val: boolean) => trigger(GROUP, "setSnapRoadEdge", val),
  setAllowAnarchy: (val: boolean) => trigger(GROUP, "setAllowAnarchy", val),
  setUnderground: (val: boolean) => trigger(GROUP, "setUnderground", val),
  setTextInputFocused: (focused: boolean) => trigger(GROUP, "setTextInputFocused", focused),
  adjustPreviewYaw: (delta: number) => trigger(GROUP, "adjustPreviewYaw", delta),
  adjustPreviewElevation: (delta: number) => trigger(GROUP, "adjustPreviewElevation", delta),
  adjustPreviewNormal: (delta: number) => trigger(GROUP, "adjustPreviewNormal", delta),
  resetPreviewOffsets: () => trigger(GROUP, "resetPreviewOffsets"),

  refreshAssets: () => trigger(GROUP, "refreshAssets"),
  openAssetsFolder: () => trigger(GROUP, "openAssetsFolder"),
  saveStylePreset: (name: string) => trigger(GROUP, "saveStylePreset", name),
  overwriteStylePreset: (name: string) => trigger(GROUP, "overwriteStylePreset", name),
  applyStylePreset: (name: string) => trigger(GROUP, "applyStylePreset", name),
  deleteStylePreset: (name: string) => trigger(GROUP, "deleteStylePreset", name),

  deleteSelected: () => trigger(GROUP, "deleteSelected"),
  startMoveSelected: () => trigger(GROUP, "startMoveSelected"),
  startFinePosition: () => trigger(GROUP, "startFinePosition"),
  setDraftValue: (axis:number, value:number, increment = false) => trigger(GROUP, "setDraftValue", axis, value, increment),
  toggleSupport: () => trigger(GROUP, "toggleSupport"),
  finishPosition: (commit: boolean) => trigger(GROUP, "finishPosition", commit),

  setFont: (font: string) => trigger(GROUP, "setFont", font),
  setTypography: (scale: number, align: number, flags: number) => trigger(GROUP, "setTypography", scale, align, flags),
  setAlternateRows: (enabled:boolean) => trigger(GROUP, "setAlternateRows", enabled),
  setRowColor: (slot:0|1, hex:string) => trigger(GROUP, "setRowColor", slot, hex),
  resetRowColors: () => trigger(GROUP, "resetRowColors"),
  setPrimaryColor: (hex: string) => trigger(GROUP, "setPrimaryColor", hex),
  setSecondaryColor: (hex: string) => trigger(GROUP, "setSecondaryColor", hex),
  setBackgroundColor: (hex: string) => trigger(GROUP, "setBackgroundColor", hex),
  setFrameColor: (hex: string) => trigger(GROUP, "setFrameColor", hex),
  setFrameFinish: (finish: number) => trigger(GROUP, "setFrameFinish", finish),
  setPattern: (pattern: number) => trigger(GROUP, "setPattern", pattern),
  setScrollPattern: (pattern: number) => trigger(GROUP, "setScrollPattern", pattern),
  setStreetLayout: (value:number) => trigger(GROUP, "setStreetLayout", value),
  setOverflowMode: (value:number) => trigger(GROUP, "setOverflowMode", value),
  setPlaybackMode: (value:number) => trigger(GROUP, "setPlaybackMode", value),
  setPageSpeed: (value:number) => trigger(GROUP, "setPageSpeed", value),
  setPanels: (layout:string) => trigger(GROUP,"setPanels",layout),
  setAds: (a:string,b:string,c:string) => trigger(GROUP,"setAds",a,b,c),
  setPosters: (first:string, second:string, third:string) => trigger(GROUP, "setPosters", first, second, third),
  setLayoutPreset: (layout: number) => trigger(GROUP, "setLayoutPreset", layout),
  setHeaderBgColor: (hex: string) => trigger(GROUP, "setHeaderBgColor", hex),
  setHeaderTextColor: (hex: string) => trigger(GROUP, "setHeaderTextColor", hex),
  setAccentColor: (hex: string) => trigger(GROUP, "setAccentColor", hex),
  setScrollBgColor: (hex: string) => trigger(GROUP, "setScrollBgColor", hex),
  setScrollTextColor: (hex: string) => trigger(GROUP, "setScrollTextColor", hex),
  setFixedRowCount: (count: number) => trigger(GROUP, "setFixedRowCount", count),
  setEnableScrollZone: (enabled: boolean) => trigger(GROUP, "setEnableScrollZone", enabled),
  setHeaderSubtitle: (sub: string) => trigger(GROUP, "setHeaderSubtitle", sub),
  setScrollNoticeText: (notice: string) => trigger(GROUP, "setScrollNoticeText", notice),
  setBackgroundMode: (mode: number) => trigger(GROUP, "setBackgroundMode", mode),
  setBackgroundPng: (png: string) => trigger(GROUP, "setBackgroundPng", png),
  setPngFitMode: (fit: number) => trigger(GROUP, "setPngFitMode", fit),
  setOverlayAlpha: (alpha: number) => trigger(GROUP, "setOverlayAlpha", alpha),
  setEmissiveIntensity: (val: number) => trigger(GROUP, "setEmissiveIntensity", val),

  setSelectedBoardSize: (size: number) => trigger(GROUP, "setSelectedBoardSize", size),
  setSelectedMount: (mount: number) => trigger(GROUP, "setSelectedMount", mount),
  nudgeElevation: (delta: number) => trigger(GROUP, "nudgeElevation", delta),
  nudgeRight: (delta: number) => trigger(GROUP, "nudgeRight", delta),
  nudgeNormal: (delta: number) => trigger(GROUP, "nudgeNormal", delta),
  nudgeYaw: (deltaDeg: number) => trigger(GROUP, "nudgeYaw", deltaDeg),

  startPickBuilding: () => trigger(GROUP, "startPickBuilding"),
  removeTarget: (armKey: string) => trigger(GROUP, "removeTarget", armKey),
  moveTarget: (armKey: string, delta: number) => trigger(GROUP, "moveTarget", armKey, delta),
  cycleTargetDirection: (armKey: string) => trigger(GROUP, "cycleTargetDirection", armKey),
  setTargetLabel: (armKey: string, label: string) => trigger(GROUP, "setTargetLabel", armKey, label),
  setArmUseCustom: (armKey: string, val: boolean) => trigger(GROUP, "setArmUseCustom", armKey, val),
  setArmBgColor: (armKey: string, hex: string) => trigger(GROUP, "setArmBgColor", armKey, hex),
  setArmTextColor: (armKey: string, hex: string) => trigger(GROUP, "setArmTextColor", armKey, hex),
  setArmDistanceColor: (armKey: string, hex: string) => trigger(GROUP, "setArmDistanceColor", armKey, hex),
  setArmPattern: (armKey: string, pat: number) => trigger(GROUP, "setArmPattern", armKey, pat),

  startPickTransitTarget: () => trigger(GROUP, "startPickTransitTarget"),
  removeTransitTarget: (entityIndex: number, entityVersion: number) =>
    trigger(GROUP, "removeTransitTarget", entityIndex, entityVersion),
  clearTransitTargets: () => trigger(GROUP, "clearTransitTargets"),
  addNearbyTransitCandidate: (entityIndex: number, entityVersion: number, snapshotVersion: number) =>
    trigger(GROUP, "addNearbyTransitCandidate", entityIndex, entityVersion, snapshotVersion),
  setTransitAutoMode: (autoMode: boolean) => trigger(GROUP, "setTransitAutoMode", autoMode),
  setStationName: (name: string) => trigger(GROUP, "setStationName", name),
  toggleTransportMaskBit: (bit: number) => trigger(GROUP, "toggleTransportMaskBit", bit),
  setRouteOverride: (routeIndex: number, routeVersion: number, customDest: string) =>
    trigger(GROUP, "setRouteOverride", routeIndex, routeVersion, customDest),
};
