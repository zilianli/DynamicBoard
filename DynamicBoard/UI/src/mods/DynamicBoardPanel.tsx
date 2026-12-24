import {tr,trf,uiLanguage$,uiLanguageSetting$,signLighting$,LANGUAGE_NAMES,setLanguage,presetLabel,statusLabel,dataLabel} from "bindings";
import React, { useEffect, useMemo, useState } from "react";
import { bindValue, trigger, useValue } from "cs2/api";
import {
  appearanceJson$, Appearance,
  activeMode$,
  allowAnarchy$,
  underground$,
  availableBgsJson$,
  availableFontsJson$, fontLabel,
  availablePresetsJson$,
  dbActions,
  draftValues$,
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
import {AppearancePicker, defaults, SignTitle, signKind} from "./AppearancePicker";
import {DockPreview, Themes, isPortraitQueue, isNational} from "./DockPreview";
import {BoardModules,boardDraft,LayoutDraft} from "./BoardModules";
import {Palette} from "./Palette";

const draftAxes = () => [
  ["X", "#ff887f"], [tr("Y 高度","Y height"), "#60e69e"], ["Z", "#66baff"], [tr("水平旋转","Yaw"), "#d5abff"]
];

function DraftField({axis, value, step}:{axis:number; value:number; step:number}) {
  const [text, setText] = useState<string | null>(null);
  const [label, color] = draftAxes()[axis];
  const initial = React.useRef(value);
  const preview = (next:string) => {
    setText(next);
    const raw = next.trim().replace(",",".");
    const parsed = /^[+-]?(?:\d+\.?\d*|\.\d+)$/.test(raw) ? Number(raw) : NaN;
    dbActions.setDraftValue(axis, Number.isFinite(parsed)
      ? Math.max(-360000,Math.min(360000,parsed)) : initial.current);
  };
  const nudge = (amount:number) => dbActions.setDraftValue(axis,amount,true);
  return <div className={styles.draftField}>
    <span style={{color}}>{label}</span>
    <button aria-label={label+" "+tr("减少","Decrease")} onClick={()=>nudge(-step)}>−</button>
    <input aria-label={label} value={text ?? value.toFixed(2)} placeholder={value.toFixed(2)}
      onChange={e=>preview(e.target.value)}
      onFocus={()=>{
        // Gameface does not reliably select the existing number on focus.
        initial.current=value;
        setText("");
        dbActions.setTextInputFocused(true);
      }}
      onKeyDown={e=>{
        e.stopPropagation();
        const cancel=e.key==="Escape" || e.keyCode===27;
        if(cancel || e.key==="Enter" || e.keyCode===13){
          if(cancel) dbActions.setDraftValue(axis,initial.current);
          e.currentTarget.blur();
        }
      }}
      onBlur={()=>{
        dbActions.setTextInputFocused(false);
        setText(null);
      }}/>
    <button aria-label={label+" "+tr("增加","Increase")} onClick={()=>nudge(step)}>+</button>
    <span className={styles.note}>{axis===3?"°":"m"}</span>
  </div>;
}

function PositionFields(){
  const raw = useValue(draftValues$);
  const [step,setStep]=useState(.1);
  const [degrees,setDegrees]=useState(5);
  const values:number[] = useMemo(()=>JSON.parse(raw || "[]"),[raw]);
  if(values.length!==7) return null;
  return <div className={styles.draftEditor}>
    <div className={styles.draftRow}>
      {draftAxes().map(([key],i)=><DraftField key={key} axis={i} step={i===3?degrees:step} value={values[i]}/>)}
    </div>
    <div className={styles.draftRow}>
      <div className={styles.segment}>
        <span className={styles.note}>{tr("移动步长","Move step")}</span>
        {[.01,.1,1].map(v=><button key={v} aria-pressed={step===v} onClick={()=>setStep(v)}>{v+" m"}</button>)}
      </div>
      <div className={styles.segment}>
        <span className={styles.note}>{tr("旋转步长","Turn step")}</span>
        {[1,5,15].map(v=><button key={v} aria-pressed={degrees===v} onClick={()=>setDegrees(v)}>{v+"°"}</button>)}
      </div>
      {!!values[6] && <div role="checkbox" tabIndex={0} aria-checked={!!values[5]} className={styles.supportCheck}
        onClick={dbActions.toggleSupport} onKeyDown={e=>{
          if(e.key===" "||e.key==="Enter"){e.preventDefault();e.stopPropagation();dbActions.toggleSupport();}
        }}>
        <span>{values[5]?"✓":""}</span>{tr("支架随动伸缩","Extend supports")+formatElevationMeters(values[4])}
      </div>}
    </div>
  </div>;
}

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
  const language=useValue(uiLanguage$);
  setLanguage(language);
  const languageSetting=useValue(uiLanguageSetting$);
  const [languageOpen,setLanguageOpen]=useState(false);
  const signLighting=useValue(signLighting$);
  const isActive = useValue(isToolActive$);
  useEffect(()=>setLanguageOpen(false),[isActive]);
  const activeMode = useValue(activeMode$);
  const statusHint = useValue(statusHint$);
  const placementSize = useValue(placementSize$);
  const placementMount = useValue(placementMount$);
  const snapRoadEdge = useValue(snapRoadEdge$);
  const allowAnarchy = useValue(allowAnarchy$);
  const underground = useValue(underground$);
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
  const [localLayout,changeLayout]=useState<LayoutDraft|null>(null);
  const [naming,setNaming]=useState(false);
  const layout=boardDraft(isActive && current?.mode===1 ? current : null,localLayout,changeLayout);
  useEffect(()=>changeLayout(null),[layout.key]);
  useEffect(()=>setNaming(false),[current?.entityIndex,isActive,picking]);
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
  const kind = signKind(street, mount);
  const group=street?"":category;
  const visiblePresets = availablePresets.filter(p => (!street || !p.category) && (!group || p.category===group)
    && presetLabel(p).toLowerCase().includes(query.trim().toLowerCase()));
  const show = (tab: InspectorTab) => {
    setActiveTab(tab);
    setExpanded(true);
    setConfirmDelete(false);
  };
const TRANSPORT_LABELS = [tr("公交","Bus"), tr("电车","Tram"), tr("火车","Train"), tr("地铁","Metro")];
const PATTERN_LABELS = [tr("无底纹","None"), tr("金属拉丝","Brushed"), tr("微网格","Grid"), tr("极简斜纹","Diagonal"), tr("电子点阵","Dots")];
const LAYOUT_LABELS = [tr("经典列表","Classic"), tr("双色顶栏","Split"), tr("极简卡片","Cards"), tr("起终点＋途经站","Stop list"), tr("动态队列","Live queue")];
const NOTICE_PRESETS: { label: string; text: string }[] = [
  { label: tr("隐藏公告条","Hide notice"), text: "" },
  { label: tr("排队候车提醒","Queue"), text: tr("请依次排队候车 · 注意站台安全","Please queue and stay clear of the platform edge") },
  { label: tr("黄线安全 (EN)","Yellow line"), text: "Please stand behind the yellow line" },
  { label: tr("换乘通道指引","Transfer"), text: tr("换乘通道直行 · 请照看好随身物品","Follow signs for transfers. Keep your belongings with you.") },
];
const SUBTITLE_PRESETS = ["", tr("1号站台","Platform 1"), tr("2号站台","Platform 2"), tr("往市区方向","Downtown"), tr("换乘大厅","Concourse")];

  const tabs: [InspectorTab,string][] = street ? [["content",tr("目的地","Targets")]] :
    [["content",tr("站点","Stops")],["routes",tr("线路","Lines")],["display",tr("排版","Layout")],["playback",tr("轮播","Pages")]];
  tabs.push(["style",tr("样式","Style")],["position",tr("位置","Position")],["presets",tr("预设","Presets")],["resources",tr("自定义资源","Assets")]);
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
        {trf("{0}/{1} 字节","{0}/{1} bytes",state.bytes,state.maxBytes)}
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
        <div className={styles.note}>{trf("已超出 {0} 字节上限，请精简后再{1}","Limit exceeded: {0} bytes max. Shorten before {1}",opts.state.maxBytes,opts.applyLabel)}</div>
      )}
    </>
  );
  const title = current ? tr("标牌操作","Sign tools") : tr("操作提示","Controls");
  const hint = statusHint.startsWith("街牌已放置") ? tr("街牌已放置，点击添加目的地","Sign placed. Add a destination.") :
    statusHint ? statusHint :
    (current ? tr("撤销可恢复至上次应用","Undo returns to the last Apply") : tr("点击蓝色标记或标牌进行编辑","Click a blue marker or sign to edit."));
  const buttons = (labels:string[], value:number, change:(v:number)=>void, start=0, lockMount=false) =>
    <div className={styles.segment}>{labels.map((label,i)=>
      <button key={label} aria-pressed={value===i+start}
        disabled={lockMount && i!==1}
        onClick={()=>change(i+start)}>{label}</button>)}</div>;
  const sizeIds = [0,1,2,4,5];
  const setSize=current ? dbActions.setSelectedBoardSize : dbActions.setPlacementSize;
  const setMount=current ? dbActions.setSelectedMount : dbActions.setPlacementMount;
  const dimensions = !street && <div className={styles.dimensions}>
    <div className={styles.dimGroup}>
      <span>{tr("类别","Type")}</span>
      {buttons([tr("竖版","Tall"),tr("贴墙","Wall"),tr("立式","Stand"),tr("吊装","Hang")],
        size===3 ? 0 : mount,i=>i===0 ? setSize(3) : setMount(i))}
    </div>
    {size!==3 && <div className={styles.dimGroup}>
      <span>{tr("尺寸","Size")}</span>
      {buttons(["S","M","L","XL","XXL"],sizeIds.indexOf(size),i=>setSize(sizeIds[i]))}
    </div>}
  </div>;
  const shape = <AppearancePicker kind={kind} appearance={current || appearance}/>;
  const armLayout = street && current && buttons([tr("单行","One row"),tr("双行分隔","Split"),tr("仅地名","Name only")],current.streetLayout || 0,dbActions.setStreetLayout);
  const canAddTarget = street && current && current.targets.length < 6;
  const assets = <div className={styles.assetRow}>
    <button onClick={dbActions.refreshAssets}>{tr("刷新资源","Refresh")}</button>
    <button onClick={dbActions.openAssetsFolder}>{tr("资源目录","Open folder")}</button>
  </div>;
  const customFonts = availableFonts.filter(f=>f && f!=="Default" && !f.startsWith("win:"));
  const fontChoices = (items:string[]) => <div className={styles.btnGroup}>
    {items.map(font=><button key={font} className={((current?.font||"Default")===font ? styles.chipBtn+" "+styles.chipBtnActive : styles.chipBtn)}
      onClick={()=>dbActions.setFont(font)}>{fontLabel(font)}</button>)}
  </div>;
  const scale=current?.textScale || 100, align=current?.textAlign || 0, flags=current?.textFlags || 0;
  function clockSettings(sign:SelectedSignDto) {
    const raw=sign.clockOptions || 0;
    const mode=raw&7, size=raw ? (raw>>3)&63 : 32, align=raw ? (raw>>9)&3 : 2;
    const x=raw ? (raw>>11)&127 : 100, y=(raw>>18)&127;
    const set=(m=mode,s=size,a=align,h=x,v=y)=>dbActions.setClock(m ? m|(s<<3)|(a<<9)|(h<<11)|(v<<18) : 0);
    const step=(value:number,min:number,max:number,delta:number,change:(n:number)=>void)=>
      <div className={styles.segment}>
        <button disabled={value<=min} onClick={()=>change(Math.max(min,value-delta))}>−</button>
        <span>{value}{max===100?"%":""}</span>
        <button disabled={value>=max} onClick={()=>change(Math.min(max,value+delta))}>+</button>
      </div>;
    return <div className={styles.typography}>
      <div className={styles.sectionTitle}>{tr("车站时钟 · 游戏时间","Station clock · Game time")}</div>
      {buttons([tr("关闭","Off"),tr("自动","Auto"),tr("时间","Time"),tr("年月","Date"),tr("时间和年月","Both")],mode,m=>set(m))}
      {!!mode && <>
        <div className={styles.row}><span>{tr("字号","Size")}</span>{step(size,12,60,2,n=>set(mode,n))}
          {buttons([tr("居左","Left"),tr("居中","Center"),tr("居右","Right")],align,a=>set(mode,size,a))}</div>
        <div className={styles.row}><span>{tr("位置","Position")}</span>
          {buttons([tr("顶栏右侧","Header"),tr("自由定位","Custom")],y?1:0,v=>set(mode,size,align,x,v?1:0))}</div>
        {!!y && <div className={styles.row}>X {step(x,0,100,5,n=>set(mode,size,align,n))}
          Y {step(y-1,0,100,5,n=>set(mode,size,align,x,n+1))}</div>}
        <div className={styles.note}>{tr("在「样式 → 配色」修改时钟颜色。","Change the clock color in Style → Colors.")}</div>
      </>}
    </div>;
  }
  const boardLanguage = current && <>
    <div className={styles.sectionTitle}>{tr("牌面文字语言","Board text language")}</div>
    <div className={styles.btnGroup}>
      {LANGUAGE_NAMES.map((name,i)=><button key={i} aria-pressed={(current.boardLanguage||0)===i}
        className={(current.boardLanguage||0)===i ? styles.chipBtn+" "+styles.chipBtnActive : styles.chipBtn}
        onClick={()=>dbActions.setBoardLanguage(i)}>{i ? name : tr("跟随游戏","Follow game")}</button>)}
    </div>
  </>;
  const nationalDesigns = current?.mode===1 && <>
    <div className={styles.sectionTitle}>{tr("国家显示设计","National display design")}</div>
    <div className={styles.btnGroup}>
      {[tr("中国","China"),tr("德国","Germany"),tr("法国","France"),tr("意大利","Italy")].map((name,i)=>
        <button key={i} aria-pressed={current.layoutPreset===i+5}
          className={current.layoutPreset===i+5 ? styles.chipBtn+" "+styles.chipBtnActive : styles.chipBtn}
          onClick={()=>dbActions.setLayoutPreset(i+5)}>{name}</button>)}
    </div>
    {isNational(current.layoutPreset) && <div className={styles.note}>{tr("门厅显示线路表，站台显示当前班次和后续线路。候车人数满 10 人后按档显示。","Halls show a departures table, platforms show the current service and what follows. Waiting counts of 10 or more are rounded.")}</div>}
  </>;
  const typography = current && <div className={styles.typography}>
    <div className={styles.sectionTitle}>{tr("字体排版","Typography")}</div>
    <div className={styles.row}>
      <span>{tr("字号 ·","Size ·")+scale+"%"}</span>
      <div className={styles.segment}>
        <button disabled={scale<=70} onClick={()=>dbActions.setTypography(Math.max(70,scale-5),align,flags)}>{tr("减小","Smaller")}</button>
        <button onClick={()=>dbActions.setTypography(100,align,flags)}>100%</button>
        <button disabled={scale>=150} onClick={()=>dbActions.setTypography(Math.min(150,scale+5),align,flags)}>{tr("放大","Larger")}</button>
      </div>
    </div>
    <div className={styles.row}><span>{tr("对齐","Align")}</span>
      {buttons([tr("自动","Auto"),tr("居左","Left"),tr("居中","Center"),tr("居右","Right")],align,v=>dbActions.setTypography(scale,v,flags))}
    </div>
    <div className={styles.row}><span>{tr("字形","Style")}</span>
      <div className={styles.segment}>
        {[tr("粗体","Bold"),tr("斜体","Italic")].map((label,i)=><button key={label} aria-pressed={!!(flags & (1<<i))}
          onClick={()=>dbActions.setTypography(scale,align,flags^(1<<i))}>{label}</button>)}
        <button onClick={()=>dbActions.setTypography(100,0,0)}>{tr("恢复默认","Defaults")}</button>
      </div>
    </div>
    <div className={styles.sectionTitle}>{tr("本机字体 ·","Local fonts ·")+fontLabel(current.font)}</div>
    {fontChoices(availableFonts.filter(f=>f==="Default" || f.startsWith("win:")))}
    {customFonts.length>0 && fontChoices(customFonts)}
    {boardLanguage}
  </div>;
  const filter = <>
    {!street && <div className={styles.categoryPicker}>
      {buttons([tr("全部","All"),tr("自动","Auto"),tr("站台","Stop"),tr("门厅","Hall")],["","A","P","H"].indexOf(group),i=>{setCategory(["","A","P","H"][i]);setQuery("");})}
      {group && <div className={styles.note}>{group==="A"?tr("按线路类型和牌面尺寸自动排版","Layout follows board size and service type"):group==="P"?tr("单班大字 · 方向与状态","One service with direction and status"):tr("多行队列 · 公告与可选广告","Multiple lines, notices and optional ads")}</div>}
    </div>}
    <input className={styles.search} placeholder={tr("搜索预设","Find presets")} aria-label={tr("搜索预设","Find presets")}
    value={query} {...inputFocusProps} onChange={e=>{setQuery(e.target.value);setPendingPreset(null);}}/></>;
  const gallery = <>
    {filter}
    {visiblePresets.length ? <Themes items={visiblePresets}/> : <div className={styles.note}>{tr("没有匹配的预设","No matches")}</div>}
  </>;
  const posterPreview = activeTab==="playback" && current?.playbackMode ? posters[posterPage] : current?.playbackMode===2 && activeTab!=="routes" && activeTab!=="content" ? (current.poster1 || current.poster2 || current.poster3) : "";
  const screen = !street && !(activeTab==="playback" && posterPreview) ? images[0] : "";
  const savedPosters = [current?.poster1 || "",current?.poster2 || "",current?.poster3 || ""];
  const posterDirty = posters.some((text,i)=>text.trim()!==savedPosters[i]);
  const bytes = posters.map(utf8Bytes);
  const fields:[ByteDraftState,(value:string)=>void][]=[];
  if (current?.mode===1) {
    fields.push([evaluateByteDraft(stationNameDraft,current.infoBoard?.customStationName,61),dbActions.setStationName],
      [evaluateByteDraft(subtitleDraft,current.headerSubtitle,61),dbActions.setHeaderSubtitle],
      [evaluateByteDraft(noticeDraft,current.scrollNotice,125),dbActions.setScrollNoticeText]);
    const route=editingRoute && routes.get(editingRoute.key);
    if (route) fields.push([evaluateByteDraft(routeOverrideDraft,route.hasCustomOverride?route.dest:"",61),
      value=>dbActions.setRouteOverride(route.routeIndex,route.routeVersion,value)]);
  } else if (current) {
    const arm=current.targets.find(t=>t.armKey===expandedArmKey);
    if (arm) fields.push([evaluateByteDraft(armLabelDraft,arm.customLabel,61),value=>dbActions.setTargetLabel(arm.armKey,value)]);
  }
  const invalid=!layout.ok || fields.some(([f])=>f.overLimit) || (!street && bytes.some(n=>n>61));
  function applyChanges() {
    if (!current || invalid) return;
    layout.apply();
    if (!street && posterDirty) dbActions.setPosters(posters[0],posters[1],posters[2]);
    for (const [field,save] of fields) if (field.canApply) save(field.trimmed);
    dbActions.finishChanges(current.entityIndex,false);
    setEditingRoute(null);
  }
  function undoChanges() {
    if (!current) return;
    changeLayout(null);
    setStationNameDraft(current.infoBoard?.customStationName || "");
    setSubtitleDraft(current.headerSubtitle || "");
    setNoticeDraft(current.scrollNotice || "");
    setPosters(savedPosters);
    setExpandedArmKey("");
    setEditingRoute(null);
    setNaming(false);
    dbActions.finishChanges(current.entityIndex,true);
  }
  return <div className={styles.dock}>
    {languageOpen && <div className={styles.languageMenu} role="group" aria-label={tr("面板语言","Panel language")}>
      {LANGUAGE_NAMES.map((name,i)=><button key={i} aria-pressed={languageSetting===i}
        onClick={()=>{dbActions.setUiLanguage(i);setLanguageOpen(false);}}>{i ? name : tr("自动（游戏）","Auto (game)")}</button>)}
    </div>}
    <div className={styles.wing}>
      <div className={styles.brand}><span>{tr("动态标牌","Dynamic Boards")}</span><button className={styles.language}
        title={tr("开启或关闭标牌投影，全部标牌生效","Sign shadows on or off. Applies to all signs")}
        aria-pressed={signLighting!==1} onClick={()=>dbActions.setSignLighting(signLighting===1 ? 0 : 1)}>{signLighting===1 ? tr("投影关","Shadows off") : tr("投影开","Shadows on")}</button><button className={styles.language} aria-haspopup="true" aria-expanded={languageOpen}
        title={tr("面板语言","Panel language")} onClick={()=>setLanguageOpen(!languageOpen)}>{LANGUAGE_NAMES[language] || LANGUAGE_NAMES[1]}</button></div>
      <div className={styles.modes}>
        {[tr("街牌","Street"),tr("信息牌","Board"),tr("编辑","Edit")].map((label,i)=>
          <button key={label} aria-pressed={i===2 ? !isPlacing : activeMode===i+1}
            onClick={()=>dbActions.setMode(i===2 ? 0 : i+1)}>{label}</button>)}
      </div>
      {isPlacing || activeMode===5 ? <div className={styles.segment}>
        <button aria-pressed={snapRoadEdge} onClick={()=>dbActions.setSnapRoadEdge(!snapRoadEdge)}>{tr("智能吸附","Snap")}</button>
        <button aria-pressed={allowAnarchy} onClick={()=>dbActions.setAllowAnarchy(!allowAnarchy)}>{tr("室内穿透","Pass through")}</button>
      </div> : <div className={styles.hint}>{activeMode===6 ? hint : picking ? tr("可连续点选多个目标","Pick several targets in sequence.") : current ? hint : tr("放大地图可分辨相邻标牌","Zoom in to separate signs.")}</div>}
    </div>

    <div className={styles.center}>
      <div className={language>2 ? styles.head+" "+styles.englishHead : styles.head}>
        {canEdit && <SignTitle kind={kind}/>}
        {current && !picking ? tabs.map(([tab,label])=>
          <button key={tab} className={styles.tab} aria-pressed={open && activeTab===tab}
            onClick={()=>show(tab)}>{label}</button>) : isPlacing ?
          (street ? <span className={styles.descriptor}>{tr("外形与预设","Shape & presets")}</span> : dimensions) :
          <div className={styles.heading}>{activeMode===6 ? tr("微调","Adjust") : activeMode===5 ? tr("移动 · 左键吸附","Move · Click to snap") : picking ? tr("地图点选","Pick on map") : tr("选择标牌","Select sign")}</div>}
        {activeMode===6 && <span className={styles.note}>{tr("相对吸附点　·　输入实时预览","Offsets from snap point · Live preview")}</span>}
        <div className={styles.headSpace}/>
        {current && !picking && <div className={styles.globalActions}>
          <button className={styles.commit} disabled={invalid} onClick={applyChanges}
            title={tr("应用本牌修改，设为新撤销起点","Apply changes and set a new undo point")}>{tr("应用修改","Apply")}</button>
          <button className={styles.tab} onClick={undoChanges}
            title={tr("恢复至选中时或上次应用时","Restore this sign to selection or last Apply")}>{tr("撤销","Undo")}</button>
          <button className={styles.tab} aria-pressed={naming} onClick={()=>setNaming(!naming)}>{tr("保存模板","Save preset")}</button>
        </div>}
        {(isPlacing || activeMode===5) && <div className={styles.segment+" "+styles.elevation}>
          <button onClick={()=>dbActions.adjustPreviewElevation(-5)}>−5 m</button>
          <span className={styles.elevBadge}>{formatElevationMeters(previewElevation)}</span>
          <button onClick={()=>dbActions.adjustPreviewElevation(5)}>+5 m</button>
          <button onClick={()=>dbActions.adjustPreviewElevation(-previewElevation)}>{tr("归零","Reset")}</button>
        </div>}
        <button className={styles.tab} aria-pressed={underground}
          onClick={()=>dbActions.setUnderground(!underground)}>{tr("地下视图","Underground")}</button>
        {canEdit && !picking && <button className={styles.fold} aria-expanded={open}
          onClick={()=>{setExpanded(!open);setConfirmDelete(false);}}>
          {open ? tr("收起  ▼","Hide ▼") : tr("展开  ▲","More ▲")}
        </button>}
      </div>
      {current && !picking && naming && <div className={styles.saveBar}>
        <span>{tr("保存本牌样式 · 留空自动编号","Save this style · Leave blank to auto-name")}</span>
        <input className={styles.textInput} {...inputFocusProps} value={presetNameDraft}
          onChange={e=>setPresetNameDraft(e.target.value)} placeholder={tr("模板名称","Preset name")}/>
        <button className={styles.commit} disabled={invalid} onClick={()=>{
          applyChanges();
          dbActions.saveStylePreset(presetNameDraft.trim());
          setPresetNameDraft(""); setNaming(false);
        }}>{tr("应用并保存","Apply and save")}</button>
        <button className={styles.tab} onClick={()=>setNaming(false)}>{tr("取消","Cancel")}</button>
      </div>}
      {!open ? <div className={styles.quick}>
        {activeMode===6 ? <PositionFields/> : picking ? <div className={styles.note}>{hint}</div> : !canEdit ?
          <div className={styles.note}>{tr("蓝色表示可选标牌，橙色表示悬停或选中。","Blue markers are selectable. Orange marks the current sign.")}</div> :
          <>
            <div className={styles.quickShapes}>{shape}</div>
            <div className={styles.quickStyles}>
              {current ? <div className={styles.summary}>
                <div className={styles.summaryLine}>
                  {street ? <div className={styles.clip}>{trf("已添加 {0} / 6 个目的地","{0} / 6 destinations",current.targets.length)}</div> :
                    (current.infoBoard?.hasBoundStop || current.infoBoard?.customStationName || routes.size>0) &&
                    <div className={styles.clip}>{current.infoBoard?.customStationName || current.infoBoard?.stationName}</div>}
                  {!street && <div className={styles.note}>{routes.size
                    ? trf("{0} 个站台 · {1} 条线路","{0} stops · {1} lines",current.infoBoard?.stopCount || 0,routes.size)
                    : current.infoBoard?.emptyPrompt ? dataLabel(current.infoBoard.emptyPrompt) : (current.infoBoard?.hasBoundStop ? tr("暂无匹配线路","No matching services") : tr("请选择车站或站台","Choose a stop or station"))}</div>}
                  <button className={styles.link} onClick={canAddTarget ? dbActions.startPickBuilding : ()=>show("content")}>
                    {street ? (canAddTarget ? tr("添加目的地","Add targets") : tr("管理目的地","Targets")) : tr("管理站点","Stops")}
                  </button>
                </div>
                {street ? armLayout : dimensions}
              </div> : (
                <Themes items={availablePresets.filter(p=>street ? !p.category : p.category==="A").slice(0,4)}/>
              )}
            </div>
          </>}
      </div> : <div className={styles.workspace}>
        {current && activeTab!=="presets" && <div className={styles.library}>
          <div className={styles.sectionTitle}>{tr("预设 · 含外形","Presets & shapes")}</div>
          {gallery}
        </div>}
        <div className={styles.canvas} key={activeTab+":"+current?.entityIndex}>
          {current ? <>
            {layout.dirty && <div className={styles.note}>{tr("分区草稿 · 在顶栏应用","Layout draft · Apply in the toolbar")}</div>}
            <div className={styles.sectionTitle}>{street ? tr("内容预览 · 点击目的地定制","Preview · Pick a destination") : activeTab==="display" ? tr("分区预览","Layout preview") : screen ? tr("牌面预览","Board preview") : posterPreview ? tr("海报预览","Poster preview") : trf("内容预览 · 最多 {0} 行","Preview · up to {0} rows",current.previewSlots ?? 4)}</div>
            {!street && (activeTab==="display" || (current.panelLayout && !posterPreview) || screen) ?
              <BoardModules key={[current.entityIndex,current.panelLayout,current.ads?.join("|"),activeTab].join(":")}
                sign={current} layout={layout} image={screen} edit={activeTab==="display"} files={availableBgs} onRoute={editRoute}/> :
            <DockPreview sign={current} images={images} poster={posterPreview} onArm={i=>{
              const arm=current.targets[i];
              if (!arm) return;
              setExpandedArmKey(arm.armKey);
              setArmLabelDraft(arm.customLabel || "");
              show("content");
            }} onRoute={editRoute}/>}
            {activeTab==="display" && !street && current.playbackMode===2 && <div className={styles.note}>{tr("当前仅播海报。切至「轮播 → 线路」后显示分区。","Showing posters only. Choose Lines under Pages to see panels.")}</div>}
            {dimensions}
            {!street && (size===4 || size===5) && <div className={styles.note}>{size===4 ? "XL · 10 × 5 m" : "XXL · 25 × 12.5 m"}</div>}
            {street && <>
              <div className={styles.sectionTitle}>{tr("街牌排版","Street layout")}</div>
              {armLayout}
            </>}
            {shape}
          </> : <>
            <div className={styles.sectionTitle}>{tr("选择预设后可另调外形","Change the shape after choosing a preset.")}</div>
            {gallery}
          </>}
        </div>
        <div className={styles.body} key={activeTab+":"+page+":"+current?.entityIndex}>
          {isPlacing && <>
            {shape}
            <div className={styles.sectionTitle}>{tr("放置微调","Placement")}</div>
            <div className={styles.note}>{kind==="wall" ? tr("相对吸附面 −50 至 +25 m，贴墙时高度归零可对准指针。","−50 to +25 m from surface. Reset wall height to align with the pointer.") : tr("相对吸附面 −50 至 +25 m","−50 to +25 m from surface")}</div>
            <div className={styles.row}><span>{tr("高度 · PgUp / PgDn","Height · PgUp / PgDn")}</span>
              <div className={styles.btnGroup}>
                <button className={styles.miniBtn} onClick={()=>dbActions.adjustPreviewElevation(-.2)}>−20 cm</button>
                <button className={styles.miniBtn} onClick={()=>dbActions.adjustPreviewElevation(.2)}>+20 cm</button>
              </div>
            </div>
            <div className={styles.row}><span>{tr("旋转","Turn")}</span>
              <div className={styles.btnGroup}>
                <button className={styles.miniBtn} onClick={()=>dbActions.adjustPreviewYaw(-15)}>−15°</button>
                <button className={styles.miniBtn} onClick={()=>dbActions.adjustPreviewYaw(15)}>+15°</button>
              </div>
            </div>
            {kind==="wall" && <div className={styles.row}><span>{tr("前后","Depth")}</span>
              <div className={styles.btnGroup}>
                <button className={styles.miniBtn} onClick={()=>dbActions.adjustPreviewNormal(-.05)}>{tr("贴近","Closer")}</button>
                <button className={styles.miniBtn} onClick={()=>dbActions.adjustPreviewNormal(.05)}>{tr("外移","Out")}</button>
              </div>
            </div>}
            <button className={styles.miniBtn} onClick={dbActions.resetPreviewOffsets}>{tr("重置微调","Reset position")}</button>
            {!street && <div className={styles.note}>{size===3 ? tr("竖版仅支持立式","Tall boards require a stand.") : size===4 ? "XL · 10 × 5 m" : size===5 ? "XXL · 25 × 12.5 m" : tr("贴墙为单面，立式和吊装为双面","Wall boards are single-sided. Stands and hanging signs have two faces.")}</div>}
          </>}
        {!isPlacing && selected && activeTab === "content" && (
          <>
            {selected.mode === 0 ? (
              <div className={styles.section}>
                <div className={styles.sectionTitle}>{trf("目的地 ({0} / 6)","Targets ({0} / 6)",selected.targets.length)}</div>
                {canAddTarget && <div className={styles.primaryBtn} onClick={dbActions.startPickBuilding}>
                  {tr("+ 在地图上添加目的地（1 km 内）","+ Pick destination within 1 km")}</div>}
                {selected.targets.length === 0 ? (
                  <div className={styles.mutedText}>{tr("尚未添加目标建筑，点击上方按钮在地图点选建筑","Use the button above to choose a building.")}</div>
                ) : (
                  selected.targets.map((t, idx) => {
                    const distSummary = t.isOutOfRange
                      ? trf("超距 · 直线 {0}","Too far · direct {0}",t.straightDistance || t.distance)
                      : (t.isRoadDistance
                        ? trf("沿路 {0} · 直线 {1}","Road {0} · Direct {1}",t.distance,t.straightDistance || t.distance)
                        : trf("直线 {0}","Direct {0}",t.distance));
                    const isExpanded = expandedArmKey === t.armKey;
                    const armState = isExpanded
                      ? evaluateByteDraft(armLabelDraft, t.customLabel, MAX_FIXED64_BYTES)
                      : evaluateByteDraft("", t.customLabel, MAX_FIXED64_BYTES);
                    const armPlaceholder = !armState.saved && t.name
                      ? trf("留空跟随建筑原名：{0}","Default: {0}",t.name)
                      : tr("留空则使用建筑原名","Leave blank for the building name.");
                    return (
                    <div key={t.armKey} className={styles.targetCard}>
                      <div className={styles.targetRow}>
                        <div className={styles.miniBtn} onClick={() => dbActions.cycleTargetDirection(t.armKey)}>
                          {t.dirLabel ? dataLabel(t.dirLabel) : tr("拓扑","Route")}
                        </div>
                        {t.isOutOfRange && <div className={styles.warnBadge}>{tr("超距","Too far")}</div>}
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
                          {tr("定制","Edit")}</div>
                        <div className={styles.miniBtn} onClick={() => dbActions.moveTarget(t.armKey, -1)}>↑</div>
                        <div className={styles.miniBtn} onClick={() => dbActions.moveTarget(t.armKey, 1)}>↓</div>
                        <div className={styles.miniBtn} onClick={() => dbActions.removeTarget(t.armKey)}>×</div>
                      </div>
                      <div className={styles.targetMetaRow}>
                        <div className={styles.targetDist}>{distSummary}</div>
                      </div>

                      {isExpanded && (
                        <div className={styles.armStyleBox}>
                          {renderByteHeader(armState, tr("自定义目的地名称","Destination name"), tr("留空跟随建筑","Use building name"))}
                          {renderByteInputRow({
                            draft: armLabelDraft,
                            state: armState,
                            placeholder: armPlaceholder,
                            applyLabel: tr("应用","Apply"),
                            resetLabel: tr("默认","Default"),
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
                            <span>{tr("该目的地独立配色","Individual colors")}</span>
                            <div
                              className={t.useCustom ? `${styles.chipBtn} ${styles.chipBtnActive}` : styles.chipBtn}
                              onClick={() => dbActions.setArmUseCustom(t.armKey, !t.useCustom)}
                            >
                              {t.useCustom ? tr("已开启独立","Custom") : tr("跟随全局","Shared")}
                            </div>
                          </div>
                          <div className={styles.sectionTitle}>{tr("本臂背景色","Arm background")}</div>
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
                          <div className={styles.sectionTitle}>{tr("本臂文字色","Arm text")}</div>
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
                          <div className={styles.sectionTitle}>{tr("本臂距离色","Distance text")}</div>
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
                          <div className={styles.sectionTitle}>{tr("本臂底纹","Arm texture")}</div>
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
                  <div className={styles.sectionTitle}>{tr("交通类型过滤","Transport types")}</div>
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
                    ? trf("站名与绑定（{0} 个站台）","Station & stops ({0} stops)",selected.infoBoard.stopCount)
                    : tr("站名与绑定","Station and stops");
                  return (
                <div className={styles.section}>
                  {renderByteHeader(stationState, stationTitle)}
                  {!selected.infoBoard?.hasBoundStop && selected.infoBoard?.emptyPrompt &&
                    <div className={styles.note}>{dataLabel(selected.infoBoard.emptyPrompt)}</div>}
                  {renderByteInputRow({
                    draft: stationNameDraft,
                    state: stationState,
                    placeholder: selected.infoBoard?.stationName || tr("自定义站名（留空用默认）","Station name override"),
                    applyLabel: tr("改名","Rename"),
                    resetLabel: tr("默认","Default"),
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
                    <span>{tr("绑定模式","Binding")}</span>
                    <div className={styles.btnGroup}>
                      <div
                        className={!selected.infoBoard?.isAutoMode ? `${styles.chipBtn} ${styles.chipBtnActive}` : styles.chipBtn}
                        onClick={() => dbActions.setTransitAutoMode(false)}
                      >
                        {tr("手动选择","Manual")}</div>
                      <div
                        className={selected.infoBoard?.isAutoMode ? `${styles.chipBtn} ${styles.chipBtnActive}` : styles.chipBtn}
                        onClick={() => dbActions.setTransitAutoMode(true)}
                      >
                        {tr("附近自动","Nearby")}</div>
                    </div>
                  </div>

                  {!selected.infoBoard?.isAutoMode && (
                    <>
                      <div className={styles.primaryBtn} onClick={() => dbActions.startPickTransitTarget()}>
                        {activeMode === 4 ? tr("正在点选车站/站台… (右键完成)","Pick stops · Right-click to finish") : tr("+ 地图点选车站 / 站台","+ Pick stations or stops")}
                      </div>
                      {selected.infoBoard && selected.infoBoard.boundTargets.length > 0 && (
                        <>
                          <div className={styles.row}>
                            <span className={styles.sectionTitle}>{tr("已绑定目标","Bound stops")}</span>
                            <div className={styles.miniBtn} onClick={() => dbActions.clearTransitTargets()}>{tr("清空","Clear")}</div>
                          </div>
                          {selected.infoBoard.boundTargets.map((bt) => (
                            <div key={`${bt.entityIndex}_${bt.entityVersion}`} className={styles.targetCard}>
                              <div className={styles.targetRow}>
                                <div className={styles.miniBtn}>{dataLabel(bt.kind)}</div>
                                <div className={styles.targetName}>{bt.name}</div>
                                <div className={styles.targetDist}>{bt.noMatchingPlatform ? tr("未匹配","No match") : trf("{0}线","{0} lines",bt.routes)}</div>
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
                          <div className={styles.sectionTitle}>{tr("附近可选站点 (一键绑定)","Nearby stops")}</div>
                          {selected.infoBoard.nearbyCandidates
                            .filter((c) => !c.isBound)
                            .slice(0, 5)
                            .map((c) => (
                              <div key={`${c.entityIndex}_${c.entityVersion}`} className={styles.targetCard}>
                                <div className={styles.targetRow}>
                                  <div className={styles.miniBtn}>{dataLabel(c.kind)}</div>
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
                                    {tr("+ 绑定","+ Link")}</div>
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
          {!current.infoBoard?.rows.length && <button className={styles.link} onClick={()=>show("content")}>{current.infoBoard?.emptyPrompt ? dataLabel(current.infoBoard.emptyPrompt) : tr("暂无线路，检查站点和交通类型","Check stops and transport filters.")}</button>}
                {selected?.infoBoard && orderedRoutes.length > 0 && (
                  <div className={styles.section}>
                    <div className={styles.sectionTitle}>{trf("线路与方向 ({0} 条)","Lines & directions ({0})",orderedRoutes.length)}</div>
                    {orderedRoutes.map(([rKey,r]) => {
                      const isEditing = editingRoute !== null && editingRoute.entityIndex === selected.entityIndex && editingRoute.key === rKey;
                      return (
                        <div key={rKey} className={styles.targetCard}>
                          <div className={styles.targetRow}>
                            <div className={styles.lineBadge} style={{ borderLeftColor: r.color }}>{r.line}</div>
                            <div className={styles.targetName}>{r.dest}</div>
                            <div className={styles.targetDist}>{statusLabel(r.status)}</div>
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
                              {tr("改向","Edit")}</div>
                          </div>
                          {isEditing && (() => {
                            const routeState = evaluateByteDraft(
                              routeOverrideDraft,
                              r.hasCustomOverride ? r.dest : "",
                              MAX_FIXED64_BYTES
                            );
                            return (
                            <div className={styles.armStyleBox}>
                              {renderByteHeader(routeState, undefined, tr("留空自动 · 覆盖作用于本牌该线路双向","Leave blank for automatic. Applies to both directions here."))}
                              {renderByteInputRow({
                                draft: routeOverrideDraft,
                                state: routeState,
                                placeholder: tr("输入自定义起终点或方向","Destination or direction"),
                                applyLabel: tr("保存","Save"),
                                resetLabel: tr("重置","Reset"),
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
          <div className={styles.sectionTitle}>{tr("播放内容","Show")}</div>
          {current.panelLayout && <div className={styles.note}>{tr("PNG 广告在「排版」中设置，随线路页独立播放。下方海报为全屏文字页。","Configure PNG ads in Layout. Posters below use the full screen.")}</div>}
          {buttons([tr("线路","Lines"),tr("线路 + 海报","Lines + posters"),tr("仅海报","Posters")],current.playbackMode || 0,dbActions.setPlaybackMode)}
          {current.playbackMode!==2 && <>
            <div className={styles.sectionTitle}>{tr("线路排版","Line layout")}</div>
            {current.panelLayout ? <div className={styles.note}>{current.panelLayout.startsWith("A")?tr("自动 ·","Auto ·")+(current.stationProfile||tr("等待线路","Waiting for lines"))+" · "+(current.autoSingle?tr("单班大字","Single service"):tr("多行队列","Multi-line")):current.panelLayout.startsWith("P")?tr("站台按优先级显示单班，可在排版页开启逐班翻页。","One service at a time. Enable paging in Layout to cycle."):tr("门厅按可用空间显示，多行支持简洁或动态站序。","Concourse boards fit multiple rows in the available space.")}</div> :
            buttons(LAYOUT_LABELS,current.layoutPreset,dbActions.setLayoutPreset)}
            {nationalDesigns}
            {(current.panelLayout?.startsWith("H") || (current.panelLayout?.startsWith("A") && !current.autoSingle)) && buttons([tr("简洁","Simple"),tr("动态站序","Live stops")],isNational(current.layoutPreset)?-1:current.layoutPreset===4?1:0,i=>dbActions.setLayoutPreset(i?4:0))}
            {current.layoutPreset===3 && <div className={styles.note}>{tr("红色已过，绿色待达。无匹配车辆时按本站划分。","Red marks past stops, green marks upcoming stops.")}</div>}
            {current.layoutPreset===4 && <div className={styles.note}>{tr("停靠车辆标绿并置顶，即将进站的车辆标为琥珀色，紧随其后。","Boarding services appear first in green, then arrivals in amber.")}{isPortraitQueue(current) ? tr("立牌固定双行显示方向和下一站，线路文字不滚动。右侧为等候人数，缺少数据时显示 —。","Tall queues use two static lines. A dash means the waiting count is unavailable.") :
                tr("进站和停靠时展开上站、下站，离站后收起。","Nearby stops expand on arrival and collapse on departure.")}</div>}
          </>}
          <div className={styles.sectionTitle}>{tr("文字超宽时","Long text")}</div>
          {buttons([tr("原版","Default"),tr("循环滚动","Loop"),tr("省略号","Ellipsis")],current.overflowMode || 0,dbActions.setOverflowMode)}
          <div className={styles.note}>{current.overflowMode===1 ? tr("近景向左循环滚动长文字，短文字保持静止。","Long text scrolls left at close range.") :
            current.overflowMode===2 ? tr("所有超宽文字都用省略号。","Trim long text with an ellipsis.") : tr("长公告和双行线路循环滚动，其余截断。","Only long notices and two-line routes scroll.")}</div>
          <div className={styles.sectionTitle}>{tr("每页停留","Page duration")}</div>
          {buttons([!current.playbackMode && !current.overflowMode ? tr("默认 3.5 秒","Default 3.5 s") : tr("标准 8 秒","Normal 8 s"),tr("快 5 秒","Fast 5 s"),tr("慢 12 秒","Slow 12 s")],current.pageSpeed || 0,dbActions.setPageSpeed)}
          {!!current.playbackMode && <>
            <div className={styles.note}>{current.playbackMode===1 ? tr("先播线路，再依次播放海报。无线路时只播海报。","Show lines first, then posters. Without lines, only posters appear.") : tr("按顺序播放非空海报。长文字会延长停留。","Empty posters are skipped. Long text stays longer.")}</div>
            {posters.map((text,i)=><div key={i} className={styles.inputRow}>
              <button className={posterPage===i ? styles.miniBtnActive+" "+styles.miniBtn : styles.miniBtn}
                onClick={()=>setPosterPage(i)}>{trf("海报 {0}","Poster {0}",i+1)}</button>
              <input className={styles.textInput} placeholder={tr("主标题 | 副标题","Title / subtitle")} value={text}
                onFocus={()=>{setPosterPage(i);inputFocusProps.onFocus();}} onBlur={inputFocusProps.onBlur}
                onChange={e=>{const value=e.target.value;setPosters(old=>old.map((v,j)=>j===i ? value : v));}}/>
              <span className={bytes[i]>61 ? styles.warnBadge : styles.targetDist}>{`${bytes[i]}/61`}</span>
            </div>)}
            <div className={styles.note}>{tr("每页限 61 字节，用 | 分行。清空即可移除。","61 bytes per page. Separate lines with a vertical bar. Clear to remove.")}</div>
            <button className={styles.commit} disabled={!posterDirty || bytes.some(n=>n>61)}
              onClick={()=>dbActions.setPosters(posters[0],posters[1],posters[2])}>
              {posterDirty ? tr("应用海报","Apply posters") : tr("海报已同步","Up to date")}
            </button>
          </>}
        </div>}
        {selected?.mode===1 && activeTab==="display" && (
                <div className={styles.section}>
                  {clockSettings(selected)}
                  {typography}
                  <div className={styles.sectionTitle}>
                    {trf("线路显示 · 置顶 {0} 行 · 共 {1} 页","Pinned: {0} · Pages: {1}",selected.effectiveFixedRows,selected.linePages)}
                  </div>
                  <div className={styles.row}>
                    <span>{selected.layoutPreset===4 && selected.enableScrollZone ? tr("至少置顶","Min. pinned") : tr("固定行数","Pinned rows")}</span>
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
                            {cnt === 0 ? (selected.layoutPreset===4 && selected.enableScrollZone ? tr("自动","Auto") : tr("不固定","None")) : trf("{0}行","{0}",cnt)}
                          </div>
                        );
                      })}
                    </div>
                  </div>
                  <div className={styles.row}>
                    <span>{selected.panelLayout?tr("线路分页","Paging"):tr("线路分页与公告","Paging and notices")}</span>
                    <div
                      className={selected.enableScrollZone ? `${styles.chipBtn} ${styles.chipBtnActive}` : styles.chipBtn}
                      onClick={() => dbActions.setEnableScrollZone(!selected.enableScrollZone)}
                    >
                      {selected.enableScrollZone ? tr("已开启","On") : tr("关闭","Off")}
                    </div>
                  </div>

                  {(() => {
                    const subtitleState = evaluateByteDraft(subtitleDraft, selected.headerSubtitle, MAX_FIXED64_BYTES);
                    return (
                      <>
                        {renderByteHeader(subtitleState, tr("顶栏副标题","Subtitle"))}
                        {renderByteInputRow({
                          draft: subtitleDraft,
                          state: subtitleState,
                          placeholder: tr("如：1号站台 · 往市区方向","Platform 1 · Downtown"),
                          applyLabel: tr("应用","Apply"),
                          resetLabel: tr("清空","Clear"),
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
                                {sub || (selected.panelLayout?.startsWith("A") ? tr("自动识别","Auto") : tr("无副标题","No subtitle"))}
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
                        {renderByteHeader(noticeState, tr("滚动公告","Ticker"))}
                        {renderByteInputRow({
                          draft: noticeDraft,
                          state: noticeState,
                          placeholder: tr("输入底部滚动公告文案","Enter a scrolling notice"),
                          applyLabel: tr("应用","Apply"),
                          resetLabel: tr("清空","Clear"),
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
            <div className={styles.sectionTitle}>{tr("自定义资源","Assets")}</div>
            <div className={styles.note}>{tr("打开资源目录，将文件放入对应文件夹后刷新。","Open the folder, add files and refresh.")}</div>
            {assets}
            <div className={styles.sectionTitle}>{tr("字体 · Fonts","Fonts")}</div>
            <div className={styles.note}>{tr("可导入 TTF、OTF、TTC。Windows 字体可直接在「样式」中选择。","Import TTF, OTF or TTC files, or pick a Windows font under Style.")}</div>
            {fontChoices(customFonts)}
          </div>
          <div className={styles.section}>
            <div className={styles.sectionTitle}>{tr("PNG 图片 · Backgrounds","PNG images")}</div>
            {!street && <div className={styles.note}>{tr("背景与广告共用图片。广告轮播在「排版」中设置。","Backgrounds and ads share files. Set up ads in Layout.")}</div>}
              <div className={styles.sectionTitle}>{tr("背景模式","Background")}</div>
              <div className={styles.btnGroup}>
                <div
                  className={selected.bgMode === 0 ? `${styles.chipBtn} ${styles.chipBtnActive}` : styles.chipBtn}
                  onClick={() => dbActions.setBackgroundMode(0)}
                >
                  {tr("纯色+底纹","Solid")}</div>
                <div
                  className={selected.bgMode === 1 ? `${styles.chipBtn} ${styles.chipBtnActive}` : styles.chipBtn}
                  onClick={() => dbActions.setBackgroundMode(1)}
                >
                  {tr("PNG 图片背景","PNG")}</div>
              </div>

              {selected.bgMode === 1 && (
                <>
                  <div className={styles.btnGroup}>
                    {availableBgs.filter((b) => b.length > 0).length === 0 ? (
                      <div className={styles.mutedText}>{tr("将 .png 放入 ModsData/DynamicBoard/Backgrounds/ 后点刷新","Add files to ModsData/DynamicBoard/Backgrounds and refresh.")}</div>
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
                    <span>{tr("PNG 适配方式","PNG scaling")}</span>
                    <div className={styles.btnGroup}>
                      <div
                        className={selected.pngFitMode === 0 ? `${styles.chipBtn} ${styles.chipBtnActive}` : styles.chipBtn}
                        onClick={() => dbActions.setPngFitMode(0)}
                      >
                        {tr("裁切铺满","Cover")}</div>
                      <div
                        className={selected.pngFitMode === 1 ? `${styles.chipBtn} ${styles.chipBtnActive}` : styles.chipBtn}
                        onClick={() => dbActions.setPngFitMode(1)}
                      >
                        {tr("拉伸填充","Stretch")}</div>
                      <div
                        className={selected.pngFitMode === 2 ? `${styles.chipBtn} ${styles.chipBtnActive}` : styles.chipBtn}
                        onClick={() => dbActions.setPngFitMode(2)}
                      >
                        {tr("完整显示","Fit")}</div>
                    </div>
                  </div>
                  <div className={styles.row}>
                    <span className={styles.rowLabel}>{trf("暗化蒙层 ({0}%)","Overlay ({0}%)",Math.round(selected.overlayAlpha * 100))}</span>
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
              {[tr("配色","Colors"), street ? tr("背景与底纹","Background") : tr("版式与底纹","Patterns"), tr("材质与字体","Finish & font")].map((label, i) =>
                <button key={label} className={page === i ? styles.chosen : styles.option}
                  onClick={()=>setPage(i)}>{label}</button>)}
            </div>
            {page === 0 && <Palette key={selected.entityIndex} sign={selected} />}
            {page === 2 && <>
            <div className={styles.section}>
              <div className={styles.sectionTitle}>{tr("框架与支撑件","Frame and supports")}</div>
              <div className={styles.row}>
                <span>{tr("表面处理","Finish")}</span>
                <div className={styles.btnGroup}>
                  <div
                    className={selected.frameFinish === 0 ? `${styles.chipBtn} ${styles.chipBtnActive}` : styles.chipBtn}
                    onClick={() => dbActions.setFrameFinish(0)}
                  >
                    {tr("磨砂 (哑光)","Matte")}</div>
                  <div
                    className={selected.frameFinish === 1 ? `${styles.chipBtn} ${styles.chipBtnActive}` : styles.chipBtn}
                    onClick={() => dbActions.setFrameFinish(1)}
                  >
                    {tr("金属高光","Metal")}</div>
                </div>
              </div>
            </div>

            <div className={styles.section}>
              {typography}
              {/* DB-15: Honest calibrated screen brightness */}
              <div className={styles.row}>
                <span className={styles.rowLabel}>{trf("屏幕亮度 ({0}%)","Brightness ({0}%)",Math.round(selected.emissive * 100))}</span>
                <div className={styles.btnGroup}>
                  <div className={styles.miniBtn} onClick={() => dbActions.setEmissiveIntensity(0)}>{tr("暗","Dim")}</div>
                  <div className={styles.miniBtn} onClick={() => dbActions.setEmissiveIntensity(0.45)}>{tr("标准","Normal")}</div>
                  <div className={styles.miniBtn} onClick={() => dbActions.setEmissiveIntensity(0.85)}>{tr("亮","Bright")}</div>
                  <div className={styles.miniBtn} onClick={() => dbActions.setEmissiveIntensity(1.0)}>{tr("高亮","Max")}</div>
                </div>
              </div>
            </div>
            </>}
            {page === 1 && (
            <div className={styles.section}>
              <div className={styles.sectionTitle}>{tr("牌面设计","Board design")}</div>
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
              {nationalDesigns}

              <div className={styles.row}><span>{tr("背景 ·","Background ·")+(selected.bgMode===1 ? selected.bgPng || tr("未选择图片","No image") : tr("纯色与底纹","Solid and pattern"))}</span>
                <button className={styles.link} onClick={()=>show("resources")}>{tr("更换背景","Change")}</button>
              </div>
              <div className={styles.sectionTitle}>{tr("主区域底纹纹理","Main texture")}</div>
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
                  <div className={styles.sectionTitle}>{tr("滚动区域独立底纹","Ticker texture")}</div>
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
            {filter}
            {visiblePresets.map((p) => (
              <div key={p.name} className={styles.presetCard}>
                <div className={styles.targetRow} style={{ flex: 1 }}>
                  <div className={styles.presetPreviewDot} style={{ backgroundColor: p.bg, borderColor: p.text }} />
                  <div className={styles.targetName}>
                    {p.isBuiltIn ? `${presetLabel(p)} (${tr("内置","Built-in")})` : p.name}
                  </div>
                </div>
                <div className={styles.btnGroup}>
                  <div className={styles.miniBtn} onClick={() => dbActions.applyStylePreset(p.name)}>
                    {tr("应用","Apply")}</div>
                  {!p.isBuiltIn && (pendingPreset?.name === p.name ? <>
                    <button className={styles.miniBtn} onClick={()=>setPendingPreset(null)}>{tr("取消","Cancel")}</button>
                    <button className={styles.miniBtn} onClick={()=>{
                      if (pendingPreset.remove) dbActions.deleteStylePreset(p.name);
                      else dbActions.overwriteStylePreset(p.name);
                      setPendingPreset(null);
                    }}>{pendingPreset.remove ? tr("确认删除","Delete now") : tr("确认覆盖","Replace now")}</button>
                  </> : <>
                    <button className={styles.miniBtn} onClick={()=>setPendingPreset({name:p.name,remove:false})}>{tr("覆盖","Replace")}</button>
                    <button className={styles.miniBtn} onClick={()=>setPendingPreset({name:p.name,remove:true})}>{tr("删除","Delete")}</button>
                  </>)}
                </div>
              </div>
            ))}
          </div>
        )}

        {!isPlacing && selected && activeTab === "position" && (
          <div className={styles.section}>
            <div className={styles.sectionTitle}>{tr("精确定位","Precision")}</div>
            {kind!=="wall" && <div className={styles.note}>{(kind==="hanging" ? tr("吊杆伸缩","Hangers") : tr("立柱伸缩","Posts"))+formatElevationMeters(selected.supportExtension)}</div>}
            <div className={styles.row}>
              <span className={styles.rowLabel}>{tr("高度偏移","Height offset")}</span>
              <div className={styles.segment+" "+styles.elevation}>
                <button onClick={()=>dbActions.nudgeElevation(-5)}>−5 m</button>
                <div className={styles.elevBadge}>{formatElevationMeters(selected.elevationOffset)}</div>
                <button onClick={()=>dbActions.nudgeElevation(5)}>+5 m</button>
              </div>
            </div>
            <div className={styles.row}>
              <span className={styles.rowLabel}>{tr("升降","Height")}</span>
              <div className={styles.btnGroup}>
                <div className={styles.miniBtn} onClick={() => dbActions.nudgeElevation(-0.2)}>-20cm</div>
                <div className={styles.miniBtn} onClick={() => dbActions.nudgeElevation(-0.05)}>-5cm</div>
                <div className={styles.miniBtn} onClick={() => dbActions.nudgeElevation(0.05)}>+5cm</div>
                <div className={styles.miniBtn} onClick={() => dbActions.nudgeElevation(0.2)}>+20cm</div>
              </div>
            </div>
            <div className={styles.row}>
              <span>{tr("前后","Depth")}</span>
              <div className={styles.btnGroup}>
                <div className={styles.miniBtn} onClick={() => dbActions.nudgeNormal(-0.2)}>-20cm</div>
                <div className={styles.miniBtn} onClick={() => dbActions.nudgeNormal(-0.05)}>-5cm</div>
                <div className={styles.miniBtn} onClick={() => dbActions.nudgeNormal(0.05)}>+5cm</div>
                <div className={styles.miniBtn} onClick={() => dbActions.nudgeNormal(0.2)}>+20cm</div>
              </div>
            </div>
            <div className={styles.row}>
              <span>{tr("左右","Side")}</span>
              <div className={styles.btnGroup}>
                <div className={styles.miniBtn} onClick={() => dbActions.nudgeRight(-0.2)}>-20cm</div>
                <div className={styles.miniBtn} onClick={() => dbActions.nudgeRight(-0.05)}>-5cm</div>
                <div className={styles.miniBtn} onClick={() => dbActions.nudgeRight(0.05)}>+5cm</div>
                <div className={styles.miniBtn} onClick={() => dbActions.nudgeRight(0.2)}>+20cm</div>
              </div>
            </div>
            <div className={styles.row}>
              <span>{tr("旋转","Turn")}</span>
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
        <div className={styles.clip}>{activeMode===6 || activeMode===5 ? tr("右键返回","Right-click to return") : picking ? tr("操作","Controls") : isPlacing ? tr("左键放置","Click to place") : title}</div>
        <button className={styles.close} aria-label={tr("关闭动态标牌","Close Dynamic Boards")} onClick={dbActions.toggleTool}>×</button>
      </div>
      {activeMode===6 ? <>
        <div className={styles.segment}>
          <button onClick={()=>dbActions.finishPosition(false)}>{tr("取消","Cancel")}</button>
          <button onClick={dbActions.startMoveSelected}>{tr("重新吸附","Snap again")}</button>
        </div>
        <button className={styles.commit} onClick={()=>dbActions.finishPosition(true)}>{tr("固定","Lock")}</button>
      </> : picking ? <button className={styles.commit} onClick={()=>dbActions.setMode(0)}>
        {activeMode===5 ? tr("取消移动","Cancel move") : tr("结束点选","Done")}
      </button> : current ? <>
        {confirmDelete ? <div className={styles.segment}>
          <button onClick={()=>setConfirmDelete(false)}>{tr("取消","Cancel")}</button>
          <button className={styles.danger} onClick={()=>{setConfirmDelete(false);dbActions.deleteSelected();}}>{tr("确认删除","Delete now")}</button>
        </div> : <div className={styles.segment}>
          <button onClick={dbActions.startMoveSelected}>{tr("移动","Move")}</button>
          <button onClick={dbActions.startFinePosition}>{tr("微调","Adjust")}</button>
          <button onClick={()=>setConfirmDelete(true)}>{tr("删除","Delete")}</button>
        </div>}
        <button className={styles.commit} disabled={invalid} onClick={()=>{applyChanges();dbActions.finishEditAndContinue();}}>{tr("完成并继续放置","Done and place next")}</button>
      </> : <>
        <div className={styles.hint}>{hint}</div>
        {isPlacing && <div className={styles.note}>{tr("Shift + 滚轮旋转 · Alt + 滚轮调高","Shift + wheel to turn · Alt + wheel for height")}</div>}
      </>}
    </div>
  </div>;
};
