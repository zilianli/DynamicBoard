using Colossal.Serialization.Entities;
using Unity.Collections;
using Unity.Entities;

namespace DynamicBoard.Components
{
    public struct InfoBoardBinding : IComponentData, IQueryTypeParameter, ISerializable
    {
        private const int kCurrentVersion = 1;

        public Entity StationEntity;
        public byte DisplayAllStops;
        public float SearchRadius;
        public SupportedTransportMask TransportMask;
        public FixedString64Bytes CustomStationName;

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            writer.Write(kCurrentVersion);
            writer.Write(StationEntity);
            writer.Write(DisplayAllStops);
            writer.Write(SearchRadius);
            writer.Write((byte)TransportMask);
            writer.Write(CustomStationName.ToString());
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out int version);
            if (version >= 1)
            {
                reader.Read(out StationEntity);
                reader.Read(out DisplayAllStops);
                reader.Read(out SearchRadius);
                reader.Read(out byte mask);
                TransportMask = (SupportedTransportMask)mask;
                reader.Read(out string customName);
                CustomStationName = new FixedString64Bytes(customName ?? string.Empty);

                DisplayAllStops = Core.SignLogicHelpers.ClampByte(DisplayAllStops, 1);
                SearchRadius = Core.SignLogicHelpers.FiniteOr(SearchRadius, 120f);
                TransportMask &= SupportedTransportMask.All;
            }
        }

        public static InfoBoardBinding CreateDefault()
        {
            return new InfoBoardBinding
            {
                StationEntity = Entity.Null,
                DisplayAllStops = 0, // Default: manual station/stop selection (ideal for complex transfer hubs)
                SearchRadius = 120f,
                TransportMask = SupportedTransportMask.All,
                CustomStationName = default
            };
        }
    }

    [InternalBufferCapacity(8)]
    public struct InfoBoardStopFilter : IBufferElementData, ISerializable
    {
        private const int kCurrentVersion = 1;

        public Entity StopEntity;

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            writer.Write(kCurrentVersion);
            writer.Write(StopEntity);
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out int version);
            if (version >= 1)
            {
                reader.Read(out StopEntity);
            }
        }
    }

    [InternalBufferCapacity(8)]
    public struct InfoBoardRouteOverride : IBufferElementData, ISerializable
    {
        private const int kCurrentVersion = 1;

        public Entity RouteEntity;
        public FixedString64Bytes CustomOriginDestination;

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            writer.Write(kCurrentVersion);
            writer.Write(RouteEntity);
            writer.Write(CustomOriginDestination.ToString());
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out int version);
            if (version >= 1)
            {
                reader.Read(out RouteEntity);
                reader.Read(out string text);
                CustomOriginDestination = new FixedString64Bytes(text ?? string.Empty);
            }
        }
    }
}
