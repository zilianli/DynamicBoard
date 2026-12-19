import React, { useEffect, useMemo, useState } from "react";
import { bindValue, trigger, useValue } from "cs2/api";
import {
  appearanceJson$, Appearance,
  activeMode$,
  allowAnarchy$,
  availableBgsJson$,
  availableFontsJson$, fontLabel,
  availablePresetsJson$,
  dbActions,
  isToolActive$,
  placementMount$,
  placementSize$,
  previewElevation$,
  PresetSummaryDto,
  SelectedSignDto,
  TransitRowDto,
  selectedSignJson$,
  snapRoadEdge$,
  statusHint$,
} from "bindings";
import styles from "./DynamicBoardPanel.module.scss";
import {AppearancePicker, defaults} from "./AppearancePicker";
import {DockPreview, Themes, isPortraitQueue} from "./DockPreview";
import {BoardModules} from "./BoardModules";
import {Palette} from "./Palette";

const BG_COLOR_PRESETS = [
  "#0F131A",
  "#181C24",
  "#1E293B",
  "#1D4ED8",
  "#14532D",
  "#7C2D12",
  "#F4F5F7",
  "#E2E8F0",
];

const TEXT_COLOR_PRESETS = [
  "#F8FAFC",
  "#CBD5E1",
  "#FBBF24",
  "#38BDF8",
  "#4ADE80",
  "#F87171",
  "#111827",
  "#334155",
];

const TRANSPORT_LABELS = ["公交", "电车", "火车", "地铁"];
const PATTERN_LABELS = ["无底纹", "金属拉丝", "微网格", "极简斜纹", "电子点阵"];
const LAYOUT_LABELS = ["经典列表", "双色顶栏", "极简卡片", "起终点＋途经站", "动态队列"];
const NOTICE_PRESETS: { label: string; text: string }[] = [
  { label: "隐藏公告条", text: "" },
  { label: "排队候车提醒", text: "请依次排队候车 · 注意站台安全" },
  { label: "黄线安全 (EN)", text: "Please stand behind the yellow line" },
  { label: "换乘通道指引", text: "换乘通道直行 · 请照看好随身物品" },
];
const SUBTITLE_PRESETS = ["", "1号站台", "2号站台", "往市区方向", "换乘大厅"];

function routeKey(row: TransitRowDto): string {
  return `${row.routeIndex}_${row.routeVersion}`;
}

interface RouteOrderState {
  entityIndex: number;
  keys: string[];
}

interface EditingRouteState {
  entityIndex: number;
  key: string;
}

const EMPTY_ROUTE_ORDER: RouteOrderState = { entityIndex: -1, keys: [] };

function collectUniqueRouteKeys(rows: TransitRowDto[] | undefined): string[] {
  const keys: string[] = [];
  if (!rows) return keys;
  const seen = new Set<string>();
  for (let i = 0; i < rows.length; i++) {
    const key = routeKey(rows[i]);
    if (!seen.has(key)) {
      seen.add(key);
      keys.push(key);
    }
  }
  return keys;
}

function reconcileRouteKeys(anchoredKeys: string[], liveKeys: string[]): string[] {
  const liveSet = new Set(liveKeys);
  const next: string[] = [];
  const seen = new Set<string>();
  for (let i = 0; i < anchoredKeys.length; i++) {
    const key = anchoredKeys[i];
    if (liveSet.has(key) && !seen.has(key)) {
      seen.add(key);
      next.push(key);
    }
  }
  for (let i = 0; i < liveKeys.length; i++) {
    const key = liveKeys[i];
    if (!seen.has(key)) {
      seen.add(key);
      next.push(key);
    }
  }
  return next;
}

function sameRouteOrder(state: RouteOrderState, entityIndex: number, keys: string[]): boolean {
  if (state.entityIndex !== entityIndex || state.keys.length !== keys.length) {
    return false;
  }
  for (let i = 0; i < keys.length; i++) {
    if (state.keys[i] !== keys[i]) return false;
  }
  return true;
}

function formatElevationMeters(val: number): string {
  if (!Number.isFinite(val) || Math.abs(val) < 0.005) {
    return "0.00 m";
  }
  return `${val > 0 ? "+" : ""}${val.toFixed(2)} m`;
}

const MAX_FIXED64_BYTES = 61;
const MAX_FIXED128_BYTES = 125;

function utf8Bytes(text: string): number {
  return Array.from(text.trim()).reduce((n, ch) => {
    const cp = ch.codePointAt(0)!;
    return n + (cp < 128 ? 1 : cp < 2048 ? 2 : cp < 65536 ? 3 : 4);
  }, 0);
}

interface ByteDraftState {
  saved: string;
  trimmed: string;
  bytes: number;
  maxBytes: number;
  overLimit: boolean;
  changed: boolean;
  canApply: boolean;
}

function evaluateByteDraft(draft: string, savedRaw: string | undefined, maxBytes: number): ByteDraftState {
  const saved = (savedRaw || "").trim();
  const trimmed = draft.trim();
  const bytes = utf8Bytes(trimmed);
  const overLimit = bytes > maxBytes;
  const changed = trimmed !== saved;
  return {
    saved,
    trimmed,
    bytes,
    maxBytes,
    overLimit,
    changed,
    canApply: changed && !overLimit,
  };
}

function applyPresetDraft(
  presetRaw: string,
  savedRaw: string | undefined,
  maxBytes: number,
  setDraft: (val: string) => void,
  commit: (val: string) => void
): void {
  const next = presetRaw.trim();
  if (utf8Bytes(next) > maxBytes) return;
  const saved = (savedRaw || "").trim();
  setDraft(next);
  if (next !== saved) {
    commit(next);
  }
}

const previewImages$ = bindValue<string>("dynamicBoard", "previewImages", "[]");

type InspectorTab = "resources" | "playback" | "routes" | "display" | "content" | "style" | "presets" | "position";

function safeParseJson<T>(raw: string, fallback: T): T {
  try {
    return JSON.parse(raw) as T;
  } catch {
    return fallback;
  }
}

export const DynamicBoardPanel: React.FC = () => {
  const isActive = useValue(isToolActive$);
  const activeMode = useValue(activeMode$);
  const statusHint = useValue(statusHint$);
  const placementSize = useValue(placementSize$);
  const placementMount = useValue(placementMount$);
  const snapRoadEdge = useValue(snapRoadEdge$);
  const allowAnarchy = useValue(allowAnarchy$);
  const previewElevation = useValue(previewElevation$);
  const fontsRaw = useValue(availableFontsJson$);
  const bgsRaw = useValue(availableBgsJson$);
  const presetsRaw = useValue(availablePresetsJson$);
  const selectedRaw = useValue(selectedSignJson$);

  const [activeTab, setActiveTab] = useState<InspectorTab>("content");
  const [expandedArmKey, setExpandedArmKey] = useState("");
  const [presetNameDraft, setPresetNameDraft] = useState<string>("");
  const [stationNameDraft, setStationNameDraft] = useState<string>("");
  const [subtitleDraft, setSubtitleDraft] = useState<string>("");
  const [noticeDraft, setNoticeDraft] = useState<string>("");
  const [armLabelDraft, setArmLabelDraft] = useState<string>("");
  const rawAppearance = useValue(appearanceJson$);
  const appearance = useMemo(() => safeParseJson<Appearance>(rawAppearance, defaults), [rawAppearance]);
  const [posters,setPosters] = useState(["","",""]);
  const [category,setCategory]=useState("");
  const [posterPage,setPosterPage] = useState(0);
  const [expanded,setExpanded] = useState(false);
  const [query,setQuery] = useState("");
  const [confirmDelete,setConfirmDelete] = useState(false);
  const [pendingPreset, setPendingPreset] = useState<{name:string; remove:boolean} | null>(null);
  const [page, setPage] = useState(0);
  const [editingRoute, setEditingRoute] = useState<EditingRouteState | null>(null);
  const [routeOverrideDraft, setRouteOverrideDraft] = useState<string>("");
  const [routeOrderState, setRouteOrderState] = useState<RouteOrderState>(EMPTY_ROUTE_ORDER);

  const availableFonts = useMemo(() => safeParseJson<string[]>(fontsRaw, ["Default"]), [fontsRaw]);
  const availableBgs = useMemo(() => safeParseJson<string[]>(bgsRaw, [""]), [bgsRaw]);
  const availablePresets = useMemo(() => safeParseJson<PresetSummaryDto[]>(presetsRaw, []), [presetsRaw]);
  const selected = useMemo(() => safeParseJson<SelectedSignDto | null>(selectedRaw, null), [selectedRaw]);

  useEffect(() => {
    return () => {
      dbActions.setTextInputFocused(false);
    };
  }, []);

  useEffect(() => {
    setActiveTab("content");
    setExpanded(false);
    setQuery("");
    setPresetNameDraft("");
    setConfirmDelete(false);
    setPage(0);
    setExpandedArmKey("");
    setArmLabelDraft("");
    setEditingRoute(null);
    setRouteOverrideDraft("");
    setRouteOrderState(EMPTY_ROUTE_ORDER);
    setStationNameDraft(selected?.infoBoard?.customStationName ?? "");
    setPosterPage(0);
    dbActions.setTextInputFocused(false);
  }, [selected?.entityIndex, isActive, activeMode === 1, activeMode === 2]);

  useEffect(() => {
    setConfirmDelete(false);
    setPendingPreset(null);
    dbActions.setTextInputFocused(false);
  }, [activeMode, expanded, activeTab, page, selected?.entityIndex, isActive]);

  useEffect(()=>{
    setPosters([selected?.poster1 || "",selected?.poster2 || "",selected?.poster3 || ""]);
  },[selected?.entityIndex,selected?.poster1,selected?.poster2,selected?.poster3,isActive]);
  useEffect(()=>setStationNameDraft(selected?.infoBoard?.customStationName || ""),[selected?.entityIndex,selected?.infoBoard?.customStationName,isActive]);
  useEffect(()=>setSubtitleDraft(selected?.headerSubtitle || ""),[selected?.entityIndex,selected?.headerSubtitle,isActive]);
  useEffect(()=>setNoticeDraft(selected?.scrollNotice || ""),[selected?.entityIndex,selected?.scrollNotice,isActive]);

  const isPlacing = activeMode === 1 || activeMode === 2;
  const picking = activeMode >= 3;
  const current = isPlacing ? null : selected;
  const canEdit = !!current || isPlacing;
  const open = expanded && !picking && canEdit;
  const previewRaw = useValue(previewImages$);
  const snapshots = useMemo(()=>safeParseJson<string[]>(previewRaw, []),[previewRaw]);
  const previewId = isActive && open && current ? current.entityIndex : -1;
  useEffect(()=>{
    if (previewId < 0) return;
    trigger("dynamicBoard","previewSign",previewId);
    return ()=>trigger("dynamicBoard","previewSign",-1);
  },[previewId]);
  const images = useMemo(()=>snapshots[0]===String(previewId)?snapshots.slice(1):[],[snapshots,previewId]);
  const isRoutesPanelOpen = isActive && open && activeTab === "routes" && current?.mode === 1;

  // Overrides are per route, even when several bound stops serve it.
  const routes = useMemo(() => {
    const map = new Map<string, TransitRowDto>();
    if (isActive && (!open || activeTab === "routes")) {
      current?.infoBoard?.rows.forEach((row) => {
        const key = routeKey(row);
        if (!map.has(key)) map.set(key, row);
      });
    }
    return map;
  }, [isActive, open, activeTab, current]);

  const orderedRoutes = useMemo<[string, TransitRowDto][]>(() => {
    if (!isRoutesPanelOpen || !current) return [];
    const baseKeys = routeOrderState.entityIndex === current.entityIndex ? routeOrderState.keys : [];
    const keys = reconcileRouteKeys(baseKeys, Array.from(routes.keys()));
    return keys.map((key) => [key, routes.get(key)!]);
  }, [isRoutesPanelOpen, current?.entityIndex, routeOrderState, routes]);

  useEffect(() => {
    if (!isRoutesPanelOpen || !current) {
      setRouteOrderState((prev) => (prev.entityIndex === -1 && prev.keys.length === 0 ? prev : EMPTY_ROUTE_ORDER));
      setEditingRoute((prev) => (prev === null ? prev : null));
      setRouteOverrideDraft((prev) => (prev === "" ? prev : ""));
      return;
    }

    const entityIndex = current.entityIndex;
    const liveKeys = Array.from(routes.keys());
    setRouteOrderState((prev) => {
      const baseKeys = prev.entityIndex === entityIndex ? prev.keys : [];
      const nextKeys = reconcileRouteKeys(baseKeys, liveKeys);
      return sameRouteOrder(prev, entityIndex, nextKeys)
        ? prev
        : { entityIndex, keys: nextKeys };
    });

    if (editingRoute && (editingRoute.entityIndex !== entityIndex || !routes.has(editingRoute.key))) {
      setEditingRoute(null);
      setRouteOverrideDraft("");
    }
  }, [isRoutesPanelOpen, current?.entityIndex, routes, editingRoute]);

  const inputFocusProps = {
    onFocus: () => dbActions.setTextInputFocused(true),
    onBlur: () => dbActions.setTextInputFocused(false),
  };

  if (!isActive) {
    return null;
  }

  const street = isPlacing ? activeMode === 1 : current?.mode === 0;
  const size = current?.size ?? placementSize;
  const mount = size === 3 ? 2 : current?.mount ?? placementMount;
  const group=street?"":category;
  const visiblePresets = availablePresets.filter(p => (!street || !p.category) && (!group || p.category===group)
    && p.name.toLowerCase().includes(query.trim().toLowerCase()));
  const show = (tab: InspectorTab) => {
    setActiveTab(tab);
    setExpanded(true);
    setConfirmDelete(false);
  };
  const tabs: [InspectorTab,string][] = street ? [["content","目的地"]] :
    [["content","站点"],["routes","线路"],["display","排版"],["playback","轮播"]];
  tabs.push(["style","样式"],["position","位置"],["presets","预设"],["resources","自定义资源"]);
  const editRoute = (row: TransitRowDto) => {
    if (!current) return;
    const entityIndex = current.entityIndex;
    const targetKey = routeKey(row);
    const liveKeys = collectUniqueRouteKeys(current.infoBoard?.rows);
    setRouteOrderState((prev) => {
      const baseKeys = isRoutesPanelOpen && prev.entityIndex === entityIndex ? prev.keys : [];
      const nextKeys = reconcileRouteKeys(baseKeys, liveKeys);
      if (!nextKeys.includes(targetKey)) {
        nextKeys.push(targetKey);
      }
      return sameRouteOrder(prev, entityIndex, nextKeys)
        ? prev
        : { entityIndex, keys: nextKeys };
    });
    show("routes");
    setEditingRoute({ entityIndex, key: targetKey });
    setRouteOverrideDraft(row.hasCustomOverride ? row.dest : "");
  };
  const renderByteHeader = (
    state: ByteDraftState,
    titleText?: string,
    hintText?: string
  ) => (
    <div className={styles.row} style={{ flexWrap: "nowrap" }}>
      <div style={{ display: "flex", flexDirection: "row", alignItems: "center", flexWrap: "wrap", flex: "1 1 auto", minWidth: 0, marginRight: "6rem" }}>
        {titleText && (
          <span
            className={styles.sectionTitle}
            style={{ marginTop: 0, marginBottom: 0, marginRight: hintText ? "6rem" : 0, whiteSpace: "nowrap" }}
          >
            {titleText}
          </span>
        )}
        {hintText && (
          <span className={styles.mutedText} style={{ whiteSpace: titleText ? "nowrap" : "normal" }}>
            {hintText}
          </span>
        )}
      </div>
      <span className={state.overLimit ? styles.warnBadge : styles.targetDist}>
        {`${state.bytes}/${state.maxBytes} 字节`}
      </span>
    </div>
  );
  const renderByteInputRow = (opts: {
    draft: string;
    state: ByteDraftState;
    placeholder: string;
    applyLabel: string;
    resetLabel: string;
    onChange: (value: string) => void;
    onApply: (trimmed: string) => void;
    onReset: () => void;
  }) => (
    <>
      <div className={styles.inputRow}>
        <input
          className={styles.textInput}
          {...inputFocusProps}
          value={opts.draft}
          onChange={(e) => opts.onChange(e.target.value)}
          placeholder={opts.placeholder}
        />
        <button
          type="button"
          className={opts.state.canApply ? styles.miniBtn : `${styles.miniBtn} ${styles.chipBtnDisabled}`}
          disabled={!opts.state.canApply}
          onClick={() => {
            if (!opts.state.canApply) return;
            opts.onApply(opts.state.trimmed);
          }}
        >
          {opts.applyLabel}
        </button>
        <button
          type="button"
          className={styles.miniBtn}
          onClick={opts.onReset}
        >
          {opts.resetLabel}
        </button>
      </div>
      {opts.state.overLimit && (
        <div className={styles.note}>{`已超出 ${opts.state.maxBytes} 字节上限，请精简后再${opts.applyLabel}`}</div>
      )}
    </>
  );
  const title = current ? (street ? "街牌" : "信息牌") : isPlacing ? "放置" : "选择标牌";
  const hint = statusHint.startsWith("街牌已放置") ? "街牌已放置，点击添加目的地" :
    statusHint && !statusHint.includes("顶部按钮") ? statusHint :
    (current ? "修改即时生效" : "点击蓝色标记或标牌进行编辑");
  const buttons = (labels:string[], value:number, change:(v:number)=>void, start=0, lockMount=false) =>
    <div className={styles.segment}>{labels.map((label,i)=>
      <button key={label} aria-pressed={value===i+start}
        disabled={lockMount && i!==1}
        onClick={()=>change(i+start)}>{label}</button>)}</div>;
  const dimensions = !street && <div className={styles.dimensions}>
    {buttons(["S","M","L","竖版"],size,current ? dbActions.setSelectedBoardSize : dbActions.setPlacementSize)}
    {buttons(["贴墙","立式","吊装"],mount,current ? dbActions.setSelectedMount : dbActions.setPlacementMount,1,size===3)}
  </div>;
  const shape = <AppearancePicker street={street} mount={mount} appearance={current || appearance}/>;
  const assets = <div className={styles.assetRow}>
    <button onClick={dbActions.refreshAssets}>刷新资源</button>
    <button onClick={dbActions.openAssetsFolder}>资源目录</button>
  </div>;
  const customFonts = availableFonts.filter(f=>f && f!=="Default" && !f.startsWith("win:"));
  const fontChoices = (items:string[]) => <div className={styles.btnGroup}>
    {items.map(font=><button key={font} className={((current?.font||"Default")===font ? styles.chipBtn+" "+styles.chipBtnActive : styles.chipBtn)}
      onClick={()=>dbActions.setFont(font)}>{fontLabel(font)}</button>)}
  </div>;
  const scale=current?.textScale || 100, align=current?.textAlign || 0, flags=current?.textFlags || 0;
  const typography = current && <div className={styles.typography}>
    <div className={styles.sectionTitle}>字体排版</div>
    <div className={styles.row}>
      <span>{"字号 · "+scale+"%"}</span>
      <div className={styles.segment}>
        <button disabled={scale<=70} onClick={()=>dbActions.setTypography(Math.max(70,scale-5),align,flags)}>减小</button>
        <button onClick={()=>dbActions.setTypography(100,align,flags)}>100%</button>
        <button disabled={scale>=150} onClick={()=>dbActions.setTypography(Math.min(150,scale+5),align,flags)}>放大</button>
      </div>
    </div>
    <div className={styles.row}><span>对齐</span>
      {buttons(["自动","居左","居中","居右"],align,v=>dbActions.setTypography(scale,v,flags))}
    </div>
    <div className={styles.row}><span>字形</span>
      <div className={styles.segment}>
        {["粗体","斜体"].map((label,i)=><button key={label} aria-pressed={!!(flags & (1<<i))}
          onClick={()=>dbActions.setTypography(scale,align,flags^(1<<i))}>{label}</button>)}
        <button onClick={()=>dbActions.setTypography(100,0,0)}>恢复默认</button>
      </div>
    </div>
    <div className={styles.sectionTitle}>{"本机字体 · "+fontLabel(current.font)}</div>
    {fontChoices(availableFonts.filter(f=>f==="Default" || f.startsWith("win:")))}
    {customFonts.length>0 && fontChoices(customFonts)}
  </div>;
  const filter = <>
    {!street && <div className={styles.categoryPicker}>
      {buttons(["全部","自动","站台","门厅"],["","A","P","H"].indexOf(group),i=>{setCategory(["","A","P","H"][i]);setQuery("");})}
      {group && <div className={styles.note}>{group==="A"?"按线路类型和牌面尺寸自动排版":group==="P"?"单班大字 · 方向与状态":"多行队列 · 公告与可选广告"}</div>}
    </div>}
    <input className={styles.search} placeholder="搜索预设" aria-label="搜索预设"
    value={query} {...inputFocusProps} onChange={e=>{setQuery(e.target.value);setPendingPreset(null);}}/></>;
  const gallery = <>
    {filter}
    {visiblePresets.length ? <Themes items={visiblePresets}/> : <div className={styles.note}>没有匹配的预设</div>}
  </>;
  const posterPreview = activeTab==="playback" && current?.playbackMode ? posters[posterPage] : current?.playbackMode===2 && activeTab!=="routes" && activeTab!=="content" ? (current.poster1 || current.poster2 || current.poster3) : "";
  const screen = !street && !(activeTab==="playback" && posterPreview) ? images[0] : "";
  const savedPosters = [current?.poster1 || "",current?.poster2 || "",current?.poster3 || ""];
  const posterDirty = posters.some((text,i)=>text.trim()!==savedPosters[i]);
  const bytes = posters.map(utf8Bytes);
  return <div className={styles.dock}>
    <div className={styles.wing}>
      <div className={styles.brand}><span>动态标牌</span><span className={styles.brandTag}>DYNAMIC BOARDS</span></div>
      <div className={styles.modes}>
        {["街牌","信息牌","编辑"].map((label,i)=>
          <button key={label} aria-pressed={i===2 ? !isPlacing : activeMode===i+1}
            onClick={()=>dbActions.setMode(i===2 ? 0 : i+1)}>{label}</button>)}
      </div>
      {isPlacing || activeMode===5 ? <div className={styles.segment}>
        <button aria-pressed={snapRoadEdge} onClick={()=>dbActions.setSnapRoadEdge(!snapRoadEdge)}>智能吸附</button>
        <button aria-pressed={allowAnarchy} onClick={()=>dbActions.setAllowAnarchy(!allowAnarchy)}>室内穿透</button>
      </div> : <div className={styles.hint}>{current ? hint : "点击地图上的标牌"}</div>}
    </div>

    <div className={styles.center}>
      <div className={styles.head}>
        {current && !picking ? tabs.map(([tab,label])=>
          <button key={tab} className={styles.tab} aria-pressed={open && activeTab===tab}
            onClick={()=>show(tab)}>{label}</button>) :
          <div className={styles.heading}>{picking ? "地图操作" : isPlacing ? (street ? "指路臂" : "信息牌") : "选择标牌"}</div>}
        {isPlacing && dimensions}
        <div className={styles.headSpace}/>
        {canEdit && !picking && <button className={styles.fold} aria-expanded={open}
          onClick={()=>{setExpanded(!open);setConfirmDelete(false);}}>
          {open ? "收起  ▼" : isPlacing ? "全部设置  ▲" : "展开  ▲"}
        </button>}
      </div>
      {!open ? <div className={styles.quick}>
        {picking ? <div className={styles.note}>{hint}</div> : !canEdit ?
          <div className={styles.note}>蓝色表示可选标牌，橙色表示悬停或选中。放大地图可分辨相邻标牌。</div> :
          <>
            <div className={styles.quickShapes}>{shape}</div>
            <div className={styles.quickStyles}>
              {current ? <div className={styles.summary}>
                <div className={styles.clip}>{street ? `已添加 ${current.targets.length} / 6 个目的地` :
                  current.infoBoard?.customStationName || current.infoBoard?.stationName || "待绑定站点"}</div>
                {!street && <div className={styles.note}>{routes.size
                  ? `${current.infoBoard?.stopCount || 0} 个站台 · ${routes.size} 条线路`
                  : current.infoBoard?.emptyPrompt || "暂无匹配线路"}</div>}
                <button className={styles.link} onClick={street ? dbActions.startPickBuilding : ()=>show("content")}>
                  {street ? "添加目的地" : "管理站点"}
                </button>
              </div> : (
                <Themes items={street?availablePresets.slice(0,4):availablePresets.filter(p=>p.category==="A").slice(0,4)}/>
              )}
            </div>
          </>}
      </div> : <div className={styles.workspace}>
        {current && activeTab!=="presets" && <div className={styles.library}>
          <div className={styles.sectionTitle}>预设 · 含外形</div>
          {gallery}
        </div>}
        <div className={styles.canvas} key={activeTab+":"+current?.entityIndex}>
          {current ? <>
            <div className={styles.sectionTitle}>{street ? "内容预览 · 点击指路臂定制" : activeTab==="display" ? "分区预览" : screen ? "牌面预览" : posterPreview ? "海报预览" : `内容预览 · 最多 ${current.previewSlots ?? 4} 行`}</div>
            {!street && (activeTab==="display" || (current.panelLayout && !posterPreview) || screen) ?
              <BoardModules key={[current.entityIndex,current.panelLayout,current.ads?.join("|"),activeTab].join(":")}
                sign={current} image={screen} edit={activeTab==="display"} files={availableBgs} onRoute={editRoute}/> :
            <DockPreview sign={current} images={images} poster={posterPreview} onArm={i=>{
              const arm=current.targets[i];
              if (!arm) return;
              setExpandedArmKey(arm.armKey);
              setArmLabelDraft(arm.customLabel || "");
              show("content");
            }} onRoute={editRoute}/>}
            {activeTab==="display" && !street && current.playbackMode===2 && <div className={styles.note}>当前仅播海报。切至「轮播 → 线路」后显示分区。</div>}
            {dimensions}
            {street && <>
              <div className={styles.sectionTitle}>街牌排版</div>
              {buttons(["单行","双行分隔","仅地名"],current.streetLayout || 0,dbActions.setStreetLayout)}
            </>}
            {shape}
          </> : <>
            <div className={styles.sectionTitle}>选择预设后可另调外形</div>
            {gallery}
          </>}
        </div>
        <div className={styles.body} key={activeTab+":"+page+":"+current?.entityIndex}>
          {isPlacing && <>
            {shape}
            <div className={styles.sectionTitle}>放置微调</div>
            <div className={styles.row}><span>高度</span><span>{formatElevationMeters(previewElevation)}</span>
              <button className={styles.miniBtn} onClick={()=>dbActions.adjustPreviewElevation(-.2)}>−20 cm</button>
              <button className={styles.miniBtn} onClick={()=>dbActions.adjustPreviewElevation(.2)}>+20 cm</button>
            </div>
            <div className={styles.row}><span>旋转</span>
              <div className={styles.btnGroup}>
                <button className={styles.miniBtn} onClick={()=>dbActions.adjustPreviewYaw(-15)}>−15°</button>
                <button className={styles.miniBtn} onClick={()=>dbActions.adjustPreviewYaw(15)}>+15°</button>
              </div>
            </div>
            {!street && <div className={styles.row}><span>前后</span>
              <div className={styles.btnGroup}>
                <button className={styles.miniBtn} onClick={()=>dbActions.adjustPreviewNormal(-.05)}>贴近</button>
                <button className={styles.miniBtn} onClick={()=>dbActions.adjustPreviewNormal(.05)}>外移</button>
              </div>
            </div>}
            <button className={styles.miniBtn} onClick={dbActions.resetPreviewOffsets}>重置微调</button>
            <div className={styles.note}>Shift + 滚轮旋转 · Alt + 滚轮调高</div>
            {!street && <div className={styles.note}>{size===3 ? "竖版仅支持立式" : "贴墙为单面，立式和吊装为双面"}</div>}
          </>}
        {!isPlacing && selected && activeTab === "content" && (
          <>
            {selected.mode === 0 ? (
              <div className={styles.section}>
                <div className={styles.sectionTitle}>{`目的地 (${selected.targets.length} / 6)`}</div>
                <div className={styles.primaryBtn} onClick={() => dbActions.startPickBuilding()}>
                  {activeMode === 3 ? "正在拾取建筑… (右键完成)" : "+ 在地图上添加目的地（1 km 内）"}
                </div>
                {selected.targets.length === 0 ? (
                  <div className={styles.mutedText}>尚未添加目标建筑，点击上方按钮在地图点选建筑</div>
                ) : (
                  selected.targets.map((t, idx) => {
                    const distSummary = t.isOutOfRange
                      ? `超距 · 直线 ${t.straightDistance || t.distance}`
                      : (t.isRoadDistance
                        ? `沿路 ${t.distance} · 直线 ${t.straightDistance || t.distance}`
                        : `直线 ${t.distance}`);
                    const isExpanded = expandedArmKey === t.armKey;
                    const armState = isExpanded
                      ? evaluateByteDraft(armLabelDraft, t.customLabel, MAX_FIXED64_BYTES)
                      : evaluateByteDraft("", t.customLabel, MAX_FIXED64_BYTES);
                    const armPlaceholder = !armState.saved && t.name
                      ? `留空跟随建筑原名：${t.name}`
                      : "留空则使用建筑原名";
                    return (
                    <div key={t.armKey} className={styles.targetCard}>
                      <div className={styles.targetRow}>
                        <div className={styles.miniBtn} onClick={() => dbActions.cycleTargetDirection(t.armKey)}>
                          {t.dirLabel || "拓扑"}
                        </div>
                        {t.isOutOfRange && <div className={styles.warnBadge}>超距</div>}
                        <div className={styles.targetName}>{`#${idx + 1} ${t.name}`}</div>
                        <div
                          className={isExpanded ? `${styles.miniBtn} ${styles.miniBtnActive}` : styles.miniBtn}
                          onClick={() => {
                            if (isExpanded) {
                              setExpandedArmKey("");
                            } else {
                              setExpandedArmKey(t.armKey);
                              setArmLabelDraft(t.customLabel || "");
                            }
                          }}
                        >
                          定制
                        </div>
                        <div className={styles.miniBtn} onClick={() => dbActions.moveTarget(t.armKey, -1)}>↑</div>
                        <div className={styles.miniBtn} onClick={() => dbActions.moveTarget(t.armKey, 1)}>↓</div>
                        <div className={styles.miniBtn} onClick={() => dbActions.removeTarget(t.armKey)}>×</div>
                      </div>
                      <div className={styles.targetMetaRow}>
                        <div className={styles.targetDist}>{distSummary}</div>
                      </div>

                      {isExpanded && (
                        <div className={styles.armStyleBox}>
                          {renderByteHeader(armState, "自定义目的地名称", "留空跟随建筑")}
                          {renderByteInputRow({
                            draft: armLabelDraft,
                            state: armState,
                            placeholder: armPlaceholder,
                            applyLabel: "应用",
                            resetLabel: "默认",
                            onChange: setArmLabelDraft,
                            onApply: (val) => {
                              setArmLabelDraft(val);
                              dbActions.setTargetLabel(t.armKey, val);
                            },
                            onReset: () => {
                              setArmLabelDraft("");
                              if (armState.saved !== "") {
                                dbActions.setTargetLabel(t.armKey, "");
                              }
                            },
                          })}

                          <div className={styles.row}>
                            <span>该目的地独立配色</span>
                            <div
                              className={t.useCustom ? `${styles.chipBtn} ${styles.chipBtnActive}` : styles.chipBtn}
                              onClick={() => dbActions.setArmUseCustom(t.armKey, !t.useCustom)}
                            >
                              {t.useCustom ? "已开启独立" : "跟随全局"}
                            </div>
                          </div>
                          <div className={styles.sectionTitle}>本臂背景色</div>
                          <div className={styles.swatchRow}>
                            {BG_COLOR_PRESETS.map((hex) => (
                              <div
                                key={hex}
                                className={t.useCustom && t.bgColor.toUpperCase() === hex ? `${styles.swatch} ${styles.swatchActive}` : styles.swatch}
                                style={{ backgroundColor: hex }}
                                onClick={() => dbActions.setArmBgColor(t.armKey, hex)}
                              />
                            ))}
                          </div>
                          <div className={styles.sectionTitle}>本臂文字色</div>
                          <div className={styles.swatchRow}>
                            {TEXT_COLOR_PRESETS.map((hex) => (
                              <div
                                key={hex}
                                className={t.useCustom && t.textColor.toUpperCase() === hex ? `${styles.swatch} ${styles.swatchActive}` : styles.swatch}
                                style={{ backgroundColor: hex }}
                                onClick={() => dbActions.setArmTextColor(t.armKey, hex)}
                              />
                            ))}
                          </div>
                          <div className={styles.sectionTitle}>本臂距离色</div>
                          <div className={styles.swatchRow}>
                            {TEXT_COLOR_PRESETS.map((hex) => (
                              <div
                                key={hex}
                                className={t.useCustom && (t.distanceColor || "").toUpperCase() === hex ? `${styles.swatch} ${styles.swatchActive}` : styles.swatch}
                                style={{ backgroundColor: hex }}
                                onClick={() => dbActions.setArmDistanceColor(t.armKey, hex)}
                              />
                            ))}
                          </div>
                          <div className={styles.sectionTitle}>本臂底纹</div>
                          <div className={styles.btnGroup}>
                            {PATTERN_LABELS.map((pl, pidx) => (
                              <div
                                key={pl}
                                className={t.useCustom && t.pattern === pidx ? `${styles.chipBtn} ${styles.chipBtnActive}` : styles.chipBtn}
                                onClick={() => dbActions.setArmPattern(t.armKey, pidx)}
                              >
                                {pl}
                              </div>
                            ))}
                          </div>
                        </div>
                      )}
                    </div>
                    );
                  })
                )}
              </div>
            ) : (
              <>
                  <div className={styles.sectionTitle}>交通类型过滤</div>
                  <div className={styles.btnGroup}>
                    {TRANSPORT_LABELS.map((lbl, bit) => {
                      const mask = selected.infoBoard?.transportMask ?? 15;
                      const enabled = (mask & (1 << bit)) !== 0;
                      return (
                        <div
                          key={lbl}
                          className={enabled ? `${styles.chipBtn} ${styles.chipBtnActive}` : styles.chipBtn}
                          onClick={() => dbActions.toggleTransportMaskBit(bit)}
                        >
                          {lbl}
                        </div>
                      );
                    })}
                  </div>
                {/* Custom Station Name + Station & Stop Binding */}
                {(() => {
                  const stationState = evaluateByteDraft(
                    stationNameDraft,
                    selected.infoBoard?.customStationName,
                    MAX_FIXED64_BYTES
                  );
                  const stationTitle = selected.infoBoard?.hasBoundStop
                    ? `站名与绑定（${selected.infoBoard.stopCount} 个站台）`
                    : "站名与绑定";
                  return (
                <div className={styles.section}>
                  {renderByteHeader(stationState, stationTitle)}
                  {!selected.infoBoard?.hasBoundStop && selected.infoBoard?.emptyPrompt &&
                    <div className={styles.note}>{selected.infoBoard.emptyPrompt}</div>}
                  {renderByteInputRow({
                    draft: stationNameDraft,
                    state: stationState,
                    placeholder: selected.infoBoard?.stationName || "自定义站名（留空用默认）",
                    applyLabel: "改名",
                    resetLabel: "默认",
                    onChange: setStationNameDraft,
                    onApply: (val) => {
                      setStationNameDraft(val);
                      dbActions.setStationName(val);
                    },
                    onReset: () => {
                      setStationNameDraft("");
                      if (stationState.saved !== "") {
                        dbActions.setStationName("");
                      }
                    },
                  })}

                  <div className={styles.row}>
                    <span>绑定模式</span>
                    <div className={styles.btnGroup}>
                      <div
                        className={!selected.infoBoard?.isAutoMode ? `${styles.chipBtn} ${styles.chipBtnActive}` : styles.chipBtn}
                        onClick={() => dbActions.setTransitAutoMode(false)}
                      >
                        手动选择
                      </div>
                      <div
                        className={selected.infoBoard?.isAutoMode ? `${styles.chipBtn} ${styles.chipBtnActive}` : styles.chipBtn}
                        onClick={() => dbActions.setTransitAutoMode(true)}
                      >
                        附近自动
                      </div>
                    </div>
                  </div>

                  {!selected.infoBoard?.isAutoMode && (
                    <>
                      <div className={styles.primaryBtn} onClick={() => dbActions.startPickTransitTarget()}>
                        {activeMode === 4 ? "正在点选车站/站台… (右键完成)" : "+ 地图点选车站 / 站台"}
                      </div>
                      {selected.infoBoard && selected.infoBoard.boundTargets.length > 0 && (
                        <>
                          <div className={styles.row}>
                            <span className={styles.sectionTitle}>已绑定目标</span>
                            <div className={styles.miniBtn} onClick={() => dbActions.clearTransitTargets()}>清空</div>
                          </div>
                          {selected.infoBoard.boundTargets.map((bt) => (
                            <div key={`${bt.entityIndex}_${bt.entityVersion}`} className={styles.targetCard}>
                              <div className={styles.targetRow}>
                                <div className={styles.miniBtn}>{bt.kind}</div>
                                <div className={styles.targetName}>{bt.name}</div>
                                <div className={styles.targetDist}>{bt.noMatchingPlatform ? "未匹配" : `${bt.routes}线`}</div>
                                <div
                                  className={styles.miniBtn}
                                  onClick={() => dbActions.removeTransitTarget(bt.entityIndex, bt.entityVersion)}
                                >
                                  ×
                                </div>
                              </div>
                            </div>
                          ))}
                        </>
                      )}

                      {selected.infoBoard && selected.infoBoard.nearbyCandidates.filter((c) => !c.isBound).length > 0 && (
                        <>
                          <div className={styles.sectionTitle}>附近可选站点 (一键绑定)</div>
                          {selected.infoBoard.nearbyCandidates
                            .filter((c) => !c.isBound)
                            .slice(0, 5)
                            .map((c) => (
                              <div key={`${c.entityIndex}_${c.entityVersion}`} className={styles.targetCard}>
                                <div className={styles.targetRow}>
                                  <div className={styles.miniBtn}>{c.kind}</div>
                                  <div className={styles.targetName}>{c.name}</div>
                                  <div className={styles.targetDist}>{c.dist}</div>
                                  <div
                                    className={styles.miniBtn}
                                    onClick={() =>
                                      dbActions.addNearbyTransitCandidate(
                                        c.entityIndex,
                                        c.entityVersion,
                                        selected.infoBoard?.candidateSnapshotVersion ?? 0
                                      )
                                    }
                                  >
                                    + 绑定
                                  </div>
                                </div>
                              </div>
                            ))}
                        </>
                      )}
                    </>
                  )}
                </div>
                  );
                })()}
              </>
            )}
          </>
        )}
        {current?.mode===1 && activeTab==="routes" && <>
          {!current.infoBoard?.rows.length && <button className={styles.link} onClick={()=>show("content")}>{current.infoBoard?.emptyPrompt || "暂无线路，检查站点和交通类型"}</button>}
                {selected?.infoBoard && orderedRoutes.length > 0 && (
                  <div className={styles.section}>
                    <div className={styles.sectionTitle}>{`线路与方向 (${orderedRoutes.length} 条)`}</div>
                    {orderedRoutes.map(([rKey,r]) => {
                      const isEditing = editingRoute !== null && editingRoute.entityIndex === selected.entityIndex && editingRoute.key === rKey;
                      return (
                        <div key={rKey} className={styles.targetCard}>
                          <div className={styles.targetRow}>
                            <div className={styles.lineBadge} style={{ borderLeftColor: r.color }}>{r.line}</div>
                            <div className={styles.targetName}>{r.dest}</div>
                            <div className={styles.targetDist}>{r.status}</div>
                            <div
                              className={isEditing ? `${styles.miniBtn} ${styles.miniBtnActive}` : styles.miniBtn}
                              onClick={() => {
                                if (isEditing) {
                                  setEditingRoute(null);
                                  setRouteOverrideDraft("");
                                } else {
                                  editRoute(r);
                                }
                              }}
                            >
                              改向
                            </div>
                          </div>
                          {isEditing && (() => {
                            const routeState = evaluateByteDraft(
                              routeOverrideDraft,
                              r.hasCustomOverride ? r.dest : "",
                              MAX_FIXED64_BYTES
                            );
                            return (
                            <div className={styles.armStyleBox}>
                              {renderByteHeader(routeState, undefined, "留空自动 · 覆盖作用于本牌该线路双向")}
                              {renderByteInputRow({
                                draft: routeOverrideDraft,
                                state: routeState,
                                placeholder: "输入自定义起终点或方向",
                                applyLabel: "保存",
                                resetLabel: "重置",
                                onChange: setRouteOverrideDraft,
                                onApply: (val) => {
                                  setRouteOverrideDraft(val);
                                  dbActions.setRouteOverride(r.routeIndex, r.routeVersion, val);
                                  setEditingRoute(null);
                                },
                                onReset: () => {
                                  setRouteOverrideDraft("");
                                  if (routeState.saved !== "") {
                                    dbActions.setRouteOverride(r.routeIndex, r.routeVersion, "");
                                  }
                                  setEditingRoute(null);
                                },
                              })}
                            </div>
                            );
                          })()}
                        </div>
                      );
                    })}
                  </div>
                )}
        </>}
        {current?.mode===1 && activeTab==="playback" && <div className={styles.playback}>
          <div className={styles.sectionTitle}>播放内容</div>
          {current.panelLayout && <div className={styles.note}>PNG 广告在「排版」中设置，随线路页独立播放。下方海报为全屏文字页。</div>}
          {buttons(["线路","线路 + 海报","仅海报"],current.playbackMode || 0,dbActions.setPlaybackMode)}
          {current.playbackMode!==2 && <>
            <div className={styles.sectionTitle}>线路排版</div>
            {current.panelLayout ? <div className={styles.note}>{current.panelLayout.startsWith("A")?"自动 · "+(current.stationProfile||"等待线路")+" · "+(current.autoSingle?"单班大字":"多行队列"):current.panelLayout.startsWith("P")?"站台按优先级显示单班，可在排版页开启逐班翻页。":"门厅按可用空间显示，多行支持简洁或动态站序。"}</div> :
            buttons(LAYOUT_LABELS,current.layoutPreset,dbActions.setLayoutPreset)}
            {(current.panelLayout?.startsWith("H") || (current.panelLayout?.startsWith("A") && !current.autoSingle)) && buttons(["简洁","动态站序"],current.layoutPreset===4?1:0,i=>dbActions.setLayoutPreset(i?4:0))}
            {current.layoutPreset===3 && <div className={styles.note}>红色已过，绿色待达。无匹配车辆时按本站划分。</div>}
            {current.layoutPreset===4 && <div className={styles.note}>停靠车辆标绿并置顶，即将进站的车辆标为琥珀色，紧随其后。
              {isPortraitQueue(current) ? "立牌固定双行显示方向和下一站，线路文字不滚动。右侧为等候人数，缺少数据时显示 —。" :
                "进站和停靠时展开上站、下站，离站后收起。"}</div>}
          </>}
          <div className={styles.sectionTitle}>文字超宽时</div>
          {buttons(["原版","循环滚动","省略号"],current.overflowMode || 0,dbActions.setOverflowMode)}
          <div className={styles.note}>{current.overflowMode===1 ? "近景向左循环滚动长文字，短文字保持静止。" :
            current.overflowMode===2 ? "所有超宽文字都用省略号。" : "长公告和双行线路循环滚动，其余截断。"}</div>
          <div className={styles.sectionTitle}>每页停留</div>
          {buttons([!current.playbackMode && !current.overflowMode ? "默认 3.5 秒" : "标准 8 秒","快 5 秒","慢 12 秒"],current.pageSpeed || 0,dbActions.setPageSpeed)}
          {!!current.playbackMode && <>
            <div className={styles.note}>{current.playbackMode===1 ? "先播线路，再依次播放海报。无线路时只播海报。" : "按顺序播放非空海报。长文字会延长停留。"}</div>
            {posters.map((text,i)=><div key={i} className={styles.inputRow}>
              <button className={posterPage===i ? styles.miniBtnActive+" "+styles.miniBtn : styles.miniBtn}
                onClick={()=>setPosterPage(i)}>{`海报 ${i+1}`}</button>
              <input className={styles.textInput} placeholder="主标题 | 副标题" value={text}
                onFocus={()=>{setPosterPage(i);inputFocusProps.onFocus();}} onBlur={inputFocusProps.onBlur}
                onChange={e=>{const value=e.target.value;setPosters(old=>old.map((v,j)=>j===i ? value : v));}}/>
              <span className={bytes[i]>61 ? styles.warnBadge : styles.targetDist}>{`${bytes[i]}/61`}</span>
            </div>)}
            <div className={styles.note}>每页限 61 字节，用 | 分行。清空即可移除。</div>
            <button className={styles.commit} disabled={!posterDirty || bytes.some(n=>n>61)}
              onClick={()=>dbActions.setPosters(posters[0],posters[1],posters[2])}>
              {posterDirty ? "应用海报" : "海报已同步"}
            </button>
          </>}
        </div>}
        {selected?.mode===1 && activeTab==="display" && (
                <div className={styles.section}>
                  {typography}
                  <div className={styles.sectionTitle}>
                    {`线路显示 · 置顶 ${selected.effectiveFixedRows} 行 · 共 ${selected.linePages} 页`}
                  </div>
                  <div className={styles.row}>
                    <span>{selected.layoutPreset===4 && selected.enableScrollZone ? "至少置顶" : "固定行数"}</span>
                    <div className={styles.btnGroup}>
                      {[0, 1, 2, 3, 4].map((cnt) => {
                        const disabled = cnt > selected.maxFixedRows;
                        return (
                          <div
                            key={cnt}
                            className={
                              disabled
                                ? `${styles.miniBtn} ${styles.chipBtnDisabled}`
                                : (selected.fixedRowCount === cnt ? `${styles.miniBtn} ${styles.miniBtnActive}` : styles.miniBtn)
                            }
                            onClick={() => { if (!disabled) dbActions.setFixedRowCount(cnt); }}
                          >
                            {cnt === 0 ? (selected.layoutPreset===4 && selected.enableScrollZone ? "自动" : "不固定") : `${cnt}行`}
                          </div>
                        );
                      })}
                    </div>
                  </div>
                  <div className={styles.row}>
                    <span>{selected.panelLayout?"线路分页":"线路分页与公告"}</span>
                    <div
                      className={selected.enableScrollZone ? `${styles.chipBtn} ${styles.chipBtnActive}` : styles.chipBtn}
                      onClick={() => dbActions.setEnableScrollZone(!selected.enableScrollZone)}
                    >
                      {selected.enableScrollZone ? "已开启" : "关闭"}
                    </div>
                  </div>

                  {(() => {
                    const subtitleState = evaluateByteDraft(subtitleDraft, selected.headerSubtitle, MAX_FIXED64_BYTES);
                    return (
                      <>
                        {renderByteHeader(subtitleState, "顶栏副标题")}
                        {renderByteInputRow({
                          draft: subtitleDraft,
                          state: subtitleState,
                          placeholder: "如：1号站台 · 往市区方向",
                          applyLabel: "应用",
                          resetLabel: "清空",
                          onChange: setSubtitleDraft,
                          onApply: (val) => {
                            setSubtitleDraft(val);
                            dbActions.setHeaderSubtitle(val);
                          },
                          onReset: () => {
                            setSubtitleDraft("");
                            if (subtitleState.saved !== "") {
                              dbActions.setHeaderSubtitle("");
                            }
                          },
                        })}
                        <div className={styles.btnGroup}>
                          {SUBTITLE_PRESETS.map((sub) => {
                            const subTrimmed = sub.trim();
                            const subOver = utf8Bytes(subTrimmed) > MAX_FIXED64_BYTES;
                            return (
                              <div
                                key={sub || "none"}
                                className={
                                  subOver
                                    ? `${styles.chipBtn} ${styles.chipBtnDisabled}`
                                    : (subtitleState.saved === subTrimmed ? `${styles.chipBtn} ${styles.chipBtnActive}` : styles.chipBtn)
                                }
                                onClick={() =>
                                  applyPresetDraft(
                                    sub,
                                    selected.headerSubtitle,
                                    MAX_FIXED64_BYTES,
                                    setSubtitleDraft,
                                    dbActions.setHeaderSubtitle
                                  )
                                }
                              >
                                {sub || (selected.panelLayout?.startsWith("A") ? "自动识别" : "无副标题")}
                              </div>
                            );
                          })}
                        </div>
                      </>
                    );
                  })()}

                  {(selected.panelLayout ? selected.panelLayout.split(";")[2]!=="-" : selected.enableScrollZone) && (() => {
                    const noticeState = evaluateByteDraft(noticeDraft, selected.scrollNotice, MAX_FIXED128_BYTES);
                    const renderNoticePreset = (item: { label: string; text: string }, key: number) => {
                      const textTrimmed = item.text.trim();
                      const textOver = utf8Bytes(textTrimmed) > MAX_FIXED128_BYTES;
                      return (
                        <div
                          key={key}
                          className={
                            textOver
                              ? `${styles.noticeChip} ${styles.chipBtnDisabled}`
                              : (noticeState.saved === textTrimmed ? `${styles.noticeChip} ${styles.chipBtnActive}` : styles.noticeChip)
                          }
                          onClick={() =>
                            applyPresetDraft(
                              item.text,
                              selected.scrollNotice,
                              MAX_FIXED128_BYTES,
                              setNoticeDraft,
                              dbActions.setScrollNoticeText
                            )
                          }
                        >
                          {item.label}
                        </div>
                      );
                    };
                    return (
                      <>
                        {renderByteHeader(noticeState, "滚动公告")}
                        {renderByteInputRow({
                          draft: noticeDraft,
                          state: noticeState,
                          placeholder: "输入底部滚动公告文案",
                          applyLabel: "应用",
                          resetLabel: "清空",
                          onChange: setNoticeDraft,
                          onApply: (val) => {
                            setNoticeDraft(val);
                            dbActions.setScrollNoticeText(val);
                          },
                          onReset: () => {
                            setNoticeDraft("");
                            if (noticeState.saved !== "") {
                              dbActions.setScrollNoticeText("");
                            }
                          },
                        })}
                        <div className={styles.noticeGrid}>
                          <div className={styles.noticeRow}>
                            {NOTICE_PRESETS.slice(0, 2).map((item, i) => renderNoticePreset(item, i))}
                          </div>
                          <div className={styles.noticeRow}>
                            {NOTICE_PRESETS.slice(2, 4).map((item, i) => renderNoticePreset(item, i + 2))}
                          </div>
                        </div>
                      </>
                    );
                  })()}
                </div>
        )}
        {!isPlacing && selected && activeTab==="resources" && <>
          <div className={styles.section}>
            <div className={styles.sectionTitle}>自定义资源</div>
            <div className={styles.note}>打开资源目录，将文件放入对应文件夹后刷新。</div>
            {assets}
            <div className={styles.sectionTitle}>字体 · Fonts</div>
            <div className={styles.note}>可导入 TTF、OTF、TTC。Windows 字体可直接在「样式」中选择。</div>
            {fontChoices(customFonts)}
          </div>
          <div className={styles.section}>
            <div className={styles.sectionTitle}>PNG 图片 · Backgrounds</div>
            {!street && <div className={styles.note}>背景与广告共用图片。广告轮播在「排版」中设置。</div>}
              <div className={styles.sectionTitle}>背景模式</div>
              <div className={styles.btnGroup}>
                <div
                  className={selected.bgMode === 0 ? `${styles.chipBtn} ${styles.chipBtnActive}` : styles.chipBtn}
                  onClick={() => dbActions.setBackgroundMode(0)}
                >
                  纯色+底纹
                </div>
                <div
                  className={selected.bgMode === 1 ? `${styles.chipBtn} ${styles.chipBtnActive}` : styles.chipBtn}
                  onClick={() => dbActions.setBackgroundMode(1)}
                >
                  PNG 图片背景
                </div>
              </div>

              {selected.bgMode === 1 && (
                <>
                  <div className={styles.btnGroup}>
                    {availableBgs.filter((b) => b.length > 0).length === 0 ? (
                      <div className={styles.mutedText}>将 .png 放入 ModsData/DynamicBoard/Backgrounds/ 后点刷新</div>
                    ) : (
                      availableBgs.filter((b) => b.length > 0).map((png) => (
                        <div
                          key={png}
                          className={selected.bgPng === png ? `${styles.chipBtn} ${styles.chipBtnActive}` : styles.chipBtn}
                          onClick={() => dbActions.setBackgroundPng(png)}
                        >
                          {png}
                        </div>
                      ))
                    )}
                  </div>
                  <div className={styles.row}>
                    <span>PNG 适配方式</span>
                    <div className={styles.btnGroup}>
                      <div
                        className={selected.pngFitMode === 0 ? `${styles.chipBtn} ${styles.chipBtnActive}` : styles.chipBtn}
                        onClick={() => dbActions.setPngFitMode(0)}
                      >
                        裁切铺满
                      </div>
                      <div
                        className={selected.pngFitMode === 1 ? `${styles.chipBtn} ${styles.chipBtnActive}` : styles.chipBtn}
                        onClick={() => dbActions.setPngFitMode(1)}
                      >
                        拉伸填充
                      </div>
                      <div
                        className={selected.pngFitMode === 2 ? `${styles.chipBtn} ${styles.chipBtnActive}` : styles.chipBtn}
                        onClick={() => dbActions.setPngFitMode(2)}
                      >
                        完整显示
                      </div>
                    </div>
                  </div>
                  <div className={styles.row}>
                    <span className={styles.rowLabel}>{`暗化蒙层 (${Math.round(selected.overlayAlpha * 100)}%)`}</span>
                    <div className={styles.btnGroup}>
                      <div className={styles.miniBtn} onClick={() => dbActions.setOverlayAlpha(selected.overlayAlpha - 0.1)}>-</div>
                      <div className={styles.miniBtn} onClick={() => dbActions.setOverlayAlpha(selected.overlayAlpha + 0.1)}>+</div>
                    </div>
                  </div>
                </>
              )}

          </div>
        </>}
        {!isPlacing && selected && activeTab === "style" && (
          <>
            <div className={styles.options}>
              {["配色", street ? "背景与底纹" : "版式与底纹", "材质与字体"].map((label, i) =>
                <button key={label} className={page === i ? styles.chosen : styles.option}
                  onClick={()=>setPage(i)}>{label}</button>)}
            </div>
            {page === 0 && <Palette key={selected.entityIndex} sign={selected} />}
            {page === 2 && <>
            <div className={styles.section}>
              <div className={styles.sectionTitle}>框架与支撑件</div>
              <div className={styles.row}>
                <span>表面处理</span>
                <div className={styles.btnGroup}>
                  <div
                    className={selected.frameFinish === 0 ? `${styles.chipBtn} ${styles.chipBtnActive}` : styles.chipBtn}
                    onClick={() => dbActions.setFrameFinish(0)}
                  >
                    磨砂 (哑光)
                  </div>
                  <div
                    className={selected.frameFinish === 1 ? `${styles.chipBtn} ${styles.chipBtnActive}` : styles.chipBtn}
                    onClick={() => dbActions.setFrameFinish(1)}
                  >
                    金属高光
                  </div>
                </div>
              </div>
            </div>

            <div className={styles.section}>
              {typography}
              {/* DB-15: Honest calibrated screen brightness */}
              <div className={styles.row}>
                <span className={styles.rowLabel}>{`屏幕亮度 (${Math.round(selected.emissive * 100)}%)`}</span>
                <div className={styles.btnGroup}>
                  <div className={styles.miniBtn} onClick={() => dbActions.setEmissiveIntensity(0)}>暗</div>
                  <div className={styles.miniBtn} onClick={() => dbActions.setEmissiveIntensity(0.45)}>标准</div>
                  <div className={styles.miniBtn} onClick={() => dbActions.setEmissiveIntensity(0.85)}>亮</div>
                  <div className={styles.miniBtn} onClick={() => dbActions.setEmissiveIntensity(1.0)}>高亮</div>
                </div>
              </div>
            </div>
            </>}
            {page === 1 && (
            <div className={styles.section}>
              <div className={styles.sectionTitle}>牌面设计</div>
              {selected.mode === 1 && !selected.panelLayout && (
                <div className={styles.btnGroup}>
                  {LAYOUT_LABELS.map((lbl, idx) => (
                    <div
                      key={lbl}
                      className={selected.layoutPreset === idx ? `${styles.chipBtn} ${styles.chipBtnActive}` : styles.chipBtn}
                      onClick={() => dbActions.setLayoutPreset(idx)}
                    >
                      {lbl}
                    </div>
                  ))}
                </div>
              )}

              <div className={styles.row}><span>{"背景 · "+(selected.bgMode===1 ? selected.bgPng || "未选择图片" : "纯色与底纹")}</span>
                <button className={styles.link} onClick={()=>show("resources")}>更换背景</button>
              </div>
              <div className={styles.sectionTitle}>主区域底纹纹理</div>
              <div className={styles.btnGroup}>
                {PATTERN_LABELS.map((pl, idx) => (
                  <div
                    key={pl}
                    className={selected.pattern === idx ? `${styles.chipBtn} ${styles.chipBtnActive}` : styles.chipBtn}
                    onClick={() => dbActions.setPattern(idx)}
                  >
                    {pl}
                  </div>
                ))}
              </div>

              {selected.mode === 1 && (
                <>
                  <div className={styles.sectionTitle}>滚动区域独立底纹</div>
                  <div className={styles.btnGroup}>
                    {PATTERN_LABELS.map((pl, idx) => (
                      <div
                        key={pl}
                        className={selected.scrollPattern === idx ? `${styles.chipBtn} ${styles.chipBtnActive}` : styles.chipBtn}
                        onClick={() => dbActions.setScrollPattern(idx)}
                      >
                        {pl}
                      </div>
                    ))}
                  </div>
                </>
              )}
            </div>
            )}
          </>
        )}

        {/* === INSPECTOR TAB 3: SAVED STYLE PRESETS (DB-01: Safe unique create + explicit overwrite) === */}
        {!isPlacing && selected && activeTab === "presets" && (
          <div className={styles.section}>
            <div className={styles.sectionTitle}>保存当前样式 · 重名自动编号</div>
            <div className={styles.inputRow}>
              <input
                className={styles.textInput}
                {...inputFocusProps}
                value={presetNameDraft}
                onChange={(e) => setPresetNameDraft(e.target.value)}
                placeholder="预设名称（留空自动编号）"
              />
              <div
                className={styles.miniBtn}
                onClick={() => {
                  dbActions.saveStylePreset(presetNameDraft.trim());
                  setPresetNameDraft("");
                }}
              >
                + 新建预设
              </div>
            </div>
            {filter}
            {visiblePresets.map((p) => (
              <div key={p.name} className={styles.presetCard}>
                <div className={styles.targetRow} style={{ flex: 1 }}>
                  <div className={styles.presetPreviewDot} style={{ backgroundColor: p.bg, borderColor: p.text }} />
                  <div className={styles.targetName}>
                    {p.isBuiltIn ? `${p.name} (内置)` : p.name}
                  </div>
                </div>
                <div className={styles.btnGroup}>
                  <div className={styles.miniBtn} onClick={() => dbActions.applyStylePreset(p.name)}>
                    应用
                  </div>
                  {!p.isBuiltIn && (pendingPreset?.name === p.name ? <>
                    <button className={styles.miniBtn} onClick={()=>setPendingPreset(null)}>取消</button>
                    <button className={styles.miniBtn} onClick={()=>{
                      if (pendingPreset.remove) dbActions.deleteStylePreset(p.name);
                      else dbActions.overwriteStylePreset(p.name);
                      setPendingPreset(null);
                    }}>{pendingPreset.remove ? "确认删除" : "确认覆盖"}</button>
                  </> : <>
                    <button className={styles.miniBtn} onClick={()=>setPendingPreset({name:p.name,remove:false})}>覆盖</button>
                    <button className={styles.miniBtn} onClick={()=>setPendingPreset({name:p.name,remove:true})}>删除</button>
                  </>)}
                </div>
              </div>
            ))}
          </div>
        )}

        {!isPlacing && selected && activeTab === "position" && (
          <div className={styles.section}>
            <div className={styles.sectionTitle}>精确定位</div>
            <div className={styles.row}>
              <span className={styles.rowLabel}>实时高度偏移</span>
              <div className={styles.elevBadge}>{formatElevationMeters(selected.elevationOffset)}</div>
            </div>
            <div className={styles.row}>
              <span className={styles.rowLabel}>高度</span>
              <div className={styles.btnGroup}>
                <div className={styles.miniBtn} onClick={() => dbActions.nudgeElevation(-0.2)}>-0.2m</div>
                <div className={styles.miniBtn} onClick={() => dbActions.nudgeElevation(-0.05)}>-5cm</div>
                <div className={styles.miniBtn} onClick={() => dbActions.nudgeElevation(0.05)}>+5cm</div>
                <div className={styles.miniBtn} onClick={() => dbActions.nudgeElevation(0.2)}>+0.2m</div>
              </div>
            </div>
            <div className={styles.row}>
              <span>前后</span>
              <div className={styles.btnGroup}>
                <div className={styles.miniBtn} onClick={() => dbActions.nudgeNormal(-0.2)}>-20cm</div>
                <div className={styles.miniBtn} onClick={() => dbActions.nudgeNormal(-0.05)}>-5cm</div>
                <div className={styles.miniBtn} onClick={() => dbActions.nudgeNormal(0.05)}>+5cm</div>
                <div className={styles.miniBtn} onClick={() => dbActions.nudgeNormal(0.2)}>+20cm</div>
              </div>
            </div>
            <div className={styles.row}>
              <span>左右</span>
              <div className={styles.btnGroup}>
                <div className={styles.miniBtn} onClick={() => dbActions.nudgeRight(-0.2)}>-20cm</div>
                <div className={styles.miniBtn} onClick={() => dbActions.nudgeRight(-0.05)}>-5cm</div>
                <div className={styles.miniBtn} onClick={() => dbActions.nudgeRight(0.05)}>+5cm</div>
                <div className={styles.miniBtn} onClick={() => dbActions.nudgeRight(0.2)}>+20cm</div>
              </div>
            </div>
            <div className={styles.row}>
              <span>旋转</span>
              <div className={styles.btnGroup}>
                <div className={styles.miniBtn} onClick={() => dbActions.nudgeYaw(-15)}>-15°</div>
                <div className={styles.miniBtn} onClick={() => dbActions.nudgeYaw(-5)}>-5°</div>
                <div className={styles.miniBtn} onClick={() => dbActions.nudgeYaw(5)}>+5°</div>
                <div className={styles.miniBtn} onClick={() => dbActions.nudgeYaw(15)}>+15°</div>
              </div>
            </div>
          </div>
        )}

        </div>
      </div>}
    </div>

    <div className={styles.wing}>
      <div className={styles.brand}>
        <div className={styles.clip}>{picking ? "右键返回" : isPlacing ? "左键放置" : title}</div>
        <button className={styles.close} aria-label="关闭动态标牌" onClick={dbActions.toggleTool}>×</button>
      </div>
      {picking ? <button className={styles.commit} onClick={()=>dbActions.setMode(0)}>
        {activeMode===5 ? "取消移动" : "结束点选"}
      </button> : current ? <>
        {confirmDelete ? <div className={styles.segment}>
          <button onClick={()=>setConfirmDelete(false)}>取消</button>
          <button className={styles.danger} onClick={()=>{setConfirmDelete(false);dbActions.deleteSelected();}}>确认删除</button>
        </div> : <div className={styles.segment}>
          <button onClick={dbActions.startMoveSelected}>移动</button>
          <button onClick={()=>setConfirmDelete(true)}>删除</button>
        </div>}
        <button className={styles.commit} onClick={dbActions.finishEditAndContinue}>完成并继续放置</button>
      </> : <>
        <div className={styles.hint}>{hint}</div>
        {isPlacing && <button className={styles.link} onClick={()=>show("position")}>
          {`微调高度  ${formatElevationMeters(previewElevation)}`}
        </button>}
      </>}
    </div>
  </div>;
};
