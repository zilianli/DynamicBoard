using System;

namespace DynamicBoard.Components
{
    public enum SignMode : byte
    {
        StreetFingerpost = 0,
        TransitInfoBoard = 1
    }

    public enum BoardSize : byte
    {
        Small = 0,   // 1.2m x 0.7m
        Medium = 1,  // 2.0m x 1.12m
        Large = 2,   // 3.6m x 1.8m
        Totem = 3,   // 0.92m x 2.0m (keep the saved ID)
        XL = 4,      // 10m x 5m
        XXL = 5      // 25m x 12.5m
    }

    public enum MountType : byte
    {
        RoadEdge = 0,
        WallMounted = 1,
        Freestanding = 2,
        Suspended = 3
    }

    public enum BackgroundMode : byte
    {
        SolidColor = 0,
        PngImage = 1
    }

    public enum PngFitMode : byte
    {
        Cover = 0,
        Stretch = 1,
        Contain = 2
    }

    public enum FrameFinish : byte
    {
        Matte = 0,   // 磨砂哑光
        Glossy = 1   // 反光金属/烤漆
    }

    public enum BackgroundPattern : byte
    {
        None = 0,           // 纯色无底纹
        BrushedMetal = 1,   // 金属拉丝
        FineGrid = 2,       // 微网格
        DiagonalStripe = 3, // 极简斜纹
        DotMatrix = 4       // 电子点阵
    }

    public enum InfoBoardLayoutPreset : byte
    {
        ClassicList = 0,    // 经典列表站牌
        SplitHeader = 1,    // 双色顶栏站牌（参考现实轨交站牌）
        MinimalCard = 2,    // 极简卡片分块
        RouteStrip = 3,
        DynamicQueue = 4,
        // National passenger-information layouts. Hall and platform faces follow PanelLayout.
        // Older versions show these IDs as a plain list, so the save layout is unchanged.
        PidsChina = 5,
        PidsGermany = 6,
        PidsFrance = 7,
        PidsItaly = 8
    }

    public enum StreetArmShape : byte
    {
        Straight = 0,       // 直板
        ArrowTip = 1,       // 箭头尖端
        RoundedTip = 2      // 圆头指路臂
    }

    public enum PanelShape : byte
    {
        Rectangle = 0,        // 矩形（贴墙 / 吊装）
        RoundedRectangle = 1  // 圆角矩形（贴墙 / 吊装）
    }

    public enum StandStyle : byte
    {
        Lightbox = 0,       // 灯箱（立式 / Totem）
        UltraSlim = 1       // 极简超薄（立式 / Totem）
    }

    public enum TransitVehicleStatus : byte
    {
        NoService = 0,
        EnRoute = 1,
        Arriving = 2,
        Boarding = 3,
        Departed = 4
    }

    [Flags]
    public enum SupportedTransportMask : byte
    {
        None = 0,
        Bus = 1 << 0,
        Tram = 1 << 1,
        Train = 1 << 2,
        Subway = 1 << 3,
        All = Bus | Tram | Train | Subway
    }
}
