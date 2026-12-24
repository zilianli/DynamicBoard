using Colossal.Serialization.Entities;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace DynamicBoard.Components
{
    public enum ArmDirectionMode : byte
    {
        AutoRoadParallel = 0,   // Default: road-network topology shortest-path direction
        AutoRoadOrthogonal = 1, // 4-way road-aligned grid (0°, ±90°, 180°)
        RoadForward = 2,        // Fixed 0° along road
        RoadBackward = 3,       // Fixed 180° along road
        TurnLeft = 4,           // Fixed -90° perpendicular left
        TurnRight = 5           // Fixed +90° perpendicular right
    }

    [InternalBufferCapacity(6)]
    public struct StreetSignTarget : IBufferElementData, ISerializable
    {
        public const int kMaxTargets = 6;
        public const float kMaxDistanceMeters = 1000f;

        private const int kCurrentVersion = 3;

        public Entity TargetEntity;
        public byte TierIndex;
        public ArmDirectionMode DirectionMode;
        public FixedString64Bytes CustomLabel;

        // v3: per-destination style customization (background color, text color, distance color, pattern)
        public byte UseCustomStyle;
        public Color32 ArmBgColor;
        public Color32 ArmTextColor;
        public Color32 ArmDistanceColor;
        public BackgroundPattern ArmPattern;

        // Runtime-computed values
        public float CachedDistanceMeters;
        public float CachedWorldYawRadians;
        public byte IsValid;

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            writer.Write(kCurrentVersion);
            writer.Write(TargetEntity);
            writer.Write(TierIndex);
            writer.Write(CustomLabel.ToString());
            writer.Write((byte)DirectionMode);

            // v3
            writer.Write(UseCustomStyle);
            writer.Write(ArmBgColor);
            writer.Write(ArmTextColor);
            writer.Write(ArmDistanceColor);
            writer.Write((byte)ArmPattern);
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out int version);
            if (version >= 1)
            {
                reader.Read(out TargetEntity);
                reader.Read(out TierIndex);
                reader.Read(out string customLabel);
                CustomLabel = new FixedString64Bytes(customLabel ?? string.Empty);

                if (version >= 2)
                {
                    reader.Read(out byte dirMode);
                    DirectionMode = (ArmDirectionMode)dirMode;
                }
                else
                {
                    DirectionMode = ArmDirectionMode.AutoRoadParallel;
                }

                if (version >= 3)
                {
                    reader.Read(out UseCustomStyle);
                    reader.Read(out ArmBgColor);
                    reader.Read(out ArmTextColor);
                    reader.Read(out ArmDistanceColor);
                    reader.Read(out byte pat);
                    ArmPattern = (BackgroundPattern)pat;
                }
                else
                {
                    UseCustomStyle = 0;
                    ArmBgColor = new Color32(24, 28, 36, 255);
                    ArmTextColor = new Color32(248, 250, 252, 255);
                    ArmDistanceColor = new Color32(148, 163, 184, 255);
                    ArmPattern = BackgroundPattern.None;
                }

                if (DirectionMode > ArmDirectionMode.TurnRight) DirectionMode = ArmDirectionMode.AutoRoadParallel;
                UseCustomStyle = Core.SignLogicHelpers.ClampByte(UseCustomStyle, 1);
                ArmPattern = (BackgroundPattern)Core.SignLogicHelpers.ClampByte((int)ArmPattern, (int)BackgroundPattern.DotMatrix);

                CachedDistanceMeters = 0f;
                CachedWorldYawRadians = 0f;
                IsValid = 0;
            }
        }
    }
}
