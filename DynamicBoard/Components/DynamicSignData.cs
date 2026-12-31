using Colossal.Serialization.Entities;
using Unity.Entities;
using Unity.Mathematics;

namespace DynamicBoard.Components
{
    public struct DynamicSignData : IComponentData, IQueryTypeParameter, ISerializable
    {
        private const int kRoadAnchorVersion = 2;
        private const int kSupportVersion = 3;
        private const int kWidthVersion = 4;

        public SignMode Mode;
        public BoardSize Size;
        public MountType Mount;

        public float NormalOffset;
        public float ElevationOffset;
        public float ManualYaw;

        public float3 SurfaceNormal;
        public Entity AttachedBuilding;

        // v2: road edge anchor for road-topology wayfinding direction
        public Entity RoadEdge;
        public float RoadCurvePosition;

        // v3: signed change in support length in metres, independent of the board's elevation.
        public float SupportExtension;

        // Nominal face width, not a new mesh/texture size. Zero follows the stock size.
        public int WallWidthCm;
        public const int MinWallWidth = 30, MaxWallWidth = 5000;
        public static bool CanScale(SignMode mode, BoardSize size, MountType mount) =>
            mode == SignMode.TransitInfoBoard && mount == MountType.WallMounted &&
            size != BoardSize.Totem && size <= BoardSize.XXL;
        public static int ValidWidth(SignMode mode, BoardSize size, MountType mount, int cm) =>
            CanScale(mode, size, mount) && cm >= MinWallWidth && cm <= MaxWallWidth ? cm : 0;
        public int EffectiveWidth => ValidWidth(Mode, Size, Mount, WallWidthCm);

        public uint ContentRevision;

        public static float ClampSupportExtension(float meters) =>
            math.isfinite(meters) ? math.clamp(meters, -8f, 50f) : 0f;

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            // Keep the exact v2 payload for signs that still have their original support.
            float extension = ClampSupportExtension(SupportExtension);
            int width = EffectiveWidth;
            writer.Write(width != 0 ? kWidthVersion : extension == 0f ? kRoadAnchorVersion : kSupportVersion);
            writer.Write((byte)Mode);
            writer.Write((byte)Size);
            writer.Write((byte)Mount);
            writer.Write(NormalOffset);
            writer.Write(ElevationOffset);
            writer.Write(ManualYaw);
            writer.Write(SurfaceNormal);
            writer.Write(AttachedBuilding);
            writer.Write(RoadEdge);
            writer.Write(RoadCurvePosition);
            if (extension != 0f || width != 0) writer.Write(extension);
            if (width != 0) writer.Write(width);
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out int version);
            SupportExtension = 0f;
            WallWidthCm = 0;
            if (version >= 1)
            {
                reader.Read(out byte mode);
                reader.Read(out byte size);
                reader.Read(out byte mount);
                Mode = (SignMode)mode;
                Size = (BoardSize)size;
                Mount = (MountType)mount;

                reader.Read(out NormalOffset);
                reader.Read(out ElevationOffset);
                reader.Read(out ManualYaw);
                reader.Read(out SurfaceNormal);
                reader.Read(out AttachedBuilding);

                if (version >= kRoadAnchorVersion)
                {
                    reader.Read(out RoadEdge);
                    reader.Read(out RoadCurvePosition);
                }
                else
                {
                    RoadEdge = Entity.Null;
                    RoadCurvePosition = 0.5f;
                }

                if (version >= kSupportVersion)
                {
                    reader.Read(out float extension);
                    SupportExtension = ClampSupportExtension(extension);
                }

                if (version >= kWidthVersion)
                {
                    reader.Read(out int cm);
                    WallWidthCm = ValidWidth(Mode, Size, Mount, cm);
                }

                // Out-of-range values from damaged saves; valid values are unchanged.
                if (Mode > SignMode.TransitInfoBoard) Mode = SignMode.TransitInfoBoard;
                if (Size > BoardSize.XXL) Size = BoardSize.Medium;
                if (Mount > MountType.Suspended) Mount = MountType.Freestanding;
                NormalOffset = Core.SignLogicHelpers.FiniteOr(NormalOffset, 0f);
                ElevationOffset = Core.SignLogicHelpers.FiniteOr(ElevationOffset, 0f);
                ManualYaw = Core.SignLogicHelpers.FiniteOr(ManualYaw, 0f);
                if (!math.all(math.isfinite(SurfaceNormal))) SurfaceNormal = new float3(0f, 0f, 1f);
                RoadCurvePosition = math.saturate(Core.SignLogicHelpers.FiniteOr(RoadCurvePosition, 0.5f));

                if (Mode == SignMode.TransitInfoBoard && Size == BoardSize.Totem)
                {
                    Mount = MountType.Freestanding;
                }

                ContentRevision = 1;
            }
        }

        public static DynamicSignData CreateStreetDefault()
        {
            return new DynamicSignData
            {
                Mode = SignMode.StreetFingerpost,
                Size = BoardSize.Medium,
                Mount = MountType.RoadEdge,
                NormalOffset = 0f,
                ElevationOffset = 0f,
                ManualYaw = 0f,
                SurfaceNormal = new float3(0f, 0f, 1f),
                AttachedBuilding = Entity.Null,
                RoadEdge = Entity.Null,
                RoadCurvePosition = 0.5f,
                ContentRevision = 1
            };
        }

        public static DynamicSignData CreateInfoBoardDefault(BoardSize size = BoardSize.Medium, MountType mount = MountType.WallMounted)
        {
            return new DynamicSignData
            {
                Mode = SignMode.TransitInfoBoard,
                Size = size,
                Mount = mount,
                NormalOffset = mount == MountType.WallMounted ? 0.03f : 0f,
                ElevationOffset = 0f,
                ManualYaw = 0f,
                SurfaceNormal = new float3(0f, 0f, 1f),
                AttachedBuilding = Entity.Null,
                RoadEdge = Entity.Null,
                RoadCurvePosition = 0.5f,
                ContentRevision = 1
            };
        }
    }

    /// <summary>
    /// Marks a sign for texture re-baking when within render distance.
    /// </summary>
    public struct SignDirtyTag : IComponentData
    {
    }

    /// <summary>
    /// DB-04: Decoupled logic refresh tag consumed immediately by StreetSignLogicSystem / TransitInfoLogicSystem
    /// so out-of-range signs never recompute every frame waiting for a render bake.
    /// </summary>
    public struct SignLogicDirtyTag : IComponentData
    {
    }
}
