using System;
using System.Collections.Generic;
using DynamicBoard.Components;
using DynamicBoard.Core;
using UnityEngine;

namespace DynamicBoard.Rendering
{
    public sealed class RawMeshData
    {
        public readonly List<Vector3> Vertices = new List<Vector3>();
        public readonly List<Vector3> Normals = new List<Vector3>();
        public readonly List<Vector2> UVs = new List<Vector2>();
        public readonly List<int> Triangles = new List<int>();
    }

    // Split supports are only needed for adjusted signs. One set per mesh style,
    // regardless of the number of signs or the continuous drag distance.
    internal sealed class AdjustableStand
    {
        public readonly Mesh Body;
        public readonly Mesh Posts;
        public readonly Mesh Foot;
        public readonly float PostTop;
        public readonly float PostHeight;

        public AdjustableStand(Mesh body, Mesh posts, Mesh foot)
        {
            Body = body;
            Posts = posts;
            Foot = foot;
            PostTop = posts.bounds.max.y;
            PostHeight = posts.bounds.size.y;
        }

        public void Dispose()
        {
            if (Body != null) UnityEngine.Object.Destroy(Body);
            if (Posts != null) UnityEngine.Object.Destroy(Posts);
            if (Foot != null) UnityEngine.Object.Destroy(Foot);
        }
    }

    public sealed class BoardMeshSet
    {
        internal AdjustableStand Adjustable;
        public Mesh FrameMesh;
        public Mesh HousingOnlyMesh;
        public Mesh ScreenMesh;
        public Vector3 BoundsCenter;
        public Vector3 BoundsSize;

        public void Dispose()
        {
            Adjustable?.Dispose();
            if (FrameMesh != null) UnityEngine.Object.Destroy(FrameMesh);
            if (HousingOnlyMesh != null) UnityEngine.Object.Destroy(HousingOnlyMesh);
            if (ScreenMesh != null) UnityEngine.Object.Destroy(ScreenMesh);
        }
    }

    public sealed class SuspendedHardwareMeshSet
    {
        public Mesh UnitRodMesh;
        public Mesh FlangeMesh;

        public void Dispose()
        {
            if (UnitRodMesh != null) UnityEngine.Object.Destroy(UnitRodMesh);
            if (FlangeMesh != null) UnityEngine.Object.Destroy(FlangeMesh);
        }
    }

    public struct SuspendedCeilingLayout
    {
        public bool IsSloped;
        public float MinimumExtension;
        public float CeilingToCenter;
        public float SlopeX;
        public float SlopeZ;
        public float TopOfBoxY;
        public float RodOffsetX;
        public float RodZ;
        public float RodThickness;
        public float LeftRodHeight;
        public float RightRodHeight;
        public Vector3 LocalCeilingNormal;
        public Vector3 LeftFlangeTopCenter;
        public Vector3 RightFlangeTopCenter;
        public Quaternion FlangeRotation;
        public Matrix4x4 LeftRodLocalMatrix;
        public Matrix4x4 RightRodLocalMatrix;
        public Matrix4x4 LeftFlangeLocalMatrix;
        public Matrix4x4 RightFlangeLocalMatrix;
    }

    public sealed class FingerpostMeshSet
    {
        internal AdjustableStand Adjustable;
        public Mesh PoleMesh;
        public Mesh ArmFrameMesh;
        public Mesh ArmFaceRightTipMesh; // +X face: tip (+Z) is on viewer's RIGHT
        public Mesh ArmFaceLeftTipMesh;  // -X face: tip (+Z) is on viewer's LEFT

        public void Dispose()
        {
            Adjustable?.Dispose();
            if (PoleMesh != null) UnityEngine.Object.Destroy(PoleMesh);
            if (ArmFrameMesh != null) UnityEngine.Object.Destroy(ArmFrameMesh);
            if (ArmFaceRightTipMesh != null) UnityEngine.Object.Destroy(ArmFaceRightTipMesh);
            if (ArmFaceLeftTipMesh != null) UnityEngine.Object.Destroy(ArmFaceLeftTipMesh);
        }
    }

    /// <summary>
    /// Procedurally generates real 3D International Minimalist geometry with exact contours, thickness,
    /// outward-facing normals, and non-mirrored front/back planar UVs for:
    /// - Street Fingerposts: 0=Straight, 1=ArrowTip, 2=RoundedTip
    /// - WallMounted / Suspended InfoBoards: 0=Rectangle, 1=RoundedRectangle x ShowFrame (framed/frameless)
    /// - Freestanding / Totem InfoBoards: 0=Lightbox, 1=UltraSlim
    /// </summary>
    public static class MinimalistMeshBuilder
    {
        // DB-17: 6th arm (tier=5) center Y = 3.36 - 5*0.23 = 2.21m; bottom with collar = 2.21 - 0.098 = 2.112m >= 2.0m clearance!
        public const float PoleHeight = 3.60f;
        public const float PoleRadius = 0.045f;
        public const float TopArmY = 3.36f;
        public const float ArmTierSpacing = 0.23f;

        public const float ArmZStart = 0.042f;
        public const float ArmRectLength = 0.80f;
        public const float ArmTipLength = 0.12f;
        public const float ArmHeight = 0.18f;
        public const float ArmThickness = 0.032f;

        public const float SuspendedCeilingNormalYThreshold = -0.35f;
        private const float SuspendedRodHeight = 0.90f;
        private const float SuspendedRodOffsetFactor = 0.34f;
        private const float SuspendedFlangeWidth = 0.11f;
        private const float SuspendedFlangeHeight = 0.025f;
        private const float SuspendedMinHousingClearance = 0.05f;
        private const float SuspendedMinRodLength = 0.08f;

        public static float MinSupportExtension(SignMode mode, BoardSize size, MountType mount,
            bool showFrame, Quaternion rotation, Vector3 surfaceNormal)
        {
            // The sixth sign arm must still have at least two metres of clearance.
            if (mode == SignMode.StreetFingerpost) return -.10f;
            if (size == BoardSize.Totem || mount == MountType.WallMounted) return 0f;
            if (mount == MountType.Freestanding) return -SignLogicHelpers.BoardScale(size);
            if (mount != MountType.Suspended) return 0f;
            bool sloped = TryComputeSuspendedLocalSlope(rotation, surfaceNormal, out var localN, out float sx, out float sz);
            return ComputeSuspendedDimensions(size, showFrame, sloped, localN, sx, sz).MinimumExtension;
        }

        private static float GetNonStandingBezel(BoardSize size, bool showFrame)
        {
            if (!showFrame) return 0f;
            return size == BoardSize.Large ? 0.055f : 0.040f;
        }

        private static float GetNonStandingDepth(BoardSize size, bool isSuspended, bool showFrame)
        {
            if (showFrame)
                return size == BoardSize.Large ? 0.095f : 0.072f;
            return isSuspended ? 0.030f : 0.022f;
        }

        private static float GetNonStandingScreenClearance(bool showFrame)
        {
            return showFrame ? 0.010f : 0.005f;
        }

        private static float GetSuspendedRodThickness(bool showFrame)
        {
            return showFrame ? 0.032f : 0.020f;
        }

        /// <summary>
        /// QA91: Vertical distance from a suspended InfoBoard's transform origin (screen center) to the
        /// top surface of its ceiling-mount rod flanges, shared directly with mesh construction.
        /// </summary>
        public static float GetSuspendedCeilingOffset(BoardSize size, bool showFrame)
        {
            BoardSize basis = SignLogicHelpers.BoardLayoutSize(size);
            Vector2 dims = GetBoardDimensions(basis);
            float bezel = GetNonStandingBezel(basis, showFrame);
            return (dims.y * 0.5f + bezel + SuspendedRodHeight + SuspendedFlangeHeight * 0.5f)
                * SignLogicHelpers.BoardScale(size);
        }

        /// <summary>
        /// QA99: Slope-aware vertical distance from a horizontal suspended InfoBoard's transform origin
        /// to the hit point on a flat or sloped ceiling plane.
        /// </summary>
        public static float GetSuspendedCeilingOffset(
            BoardSize size,
            bool showFrame,
            Quaternion boardRotation,
            Vector3 worldSurfaceNormal)
        {
            return ComputeSuspendedCeilingLayout(size, showFrame, boardRotation, worldSurfaceNormal).CeilingToCenter;
        }

        /// <summary>
        /// QA102: Fast local-slope check for suspended ceilings. Exits immediately without Sqrt or
        /// Quaternion.Inverse for legacy horizontal normals, 3.2m fallbacks, and flat ceilings.
        /// </summary>
        internal static bool TryComputeSuspendedLocalSlope(
            Quaternion boardRotation,
            Vector3 worldSurfaceNormal,
            out Vector3 localNormal,
            out float slopeX,
            out float slopeZ)
        {
            localNormal = Vector3.down;
            slopeX = 0f;
            slopeZ = 0f;

            if (worldSurfaceNormal.y >= 0f)
                return false;

            float nSq = worldSurfaceNormal.sqrMagnitude;
            if (nSq <= 1e-6f)
                return false;

            float horizSq = worldSurfaceNormal.x * worldSurfaceNormal.x + worldSurfaceNormal.z * worldSurfaceNormal.z;
            if (horizSq <= 1e-8f * worldSurfaceNormal.y * worldSurfaceNormal.y &&
                (boardRotation.x * boardRotation.x + boardRotation.z * boardRotation.z) <= 1e-10f)
            {
                return false;
            }

            Vector3 wn = worldSurfaceNormal / Mathf.Sqrt(nSq);
            if (wn.y >= SuspendedCeilingNormalYThreshold)
                return false;

            float qSq = boardRotation.x * boardRotation.x + boardRotation.y * boardRotation.y +
                        boardRotation.z * boardRotation.z + boardRotation.w * boardRotation.w;
            Quaternion invRot = qSq > 1e-6f ? Quaternion.Inverse(boardRotation) : Quaternion.identity;
            Vector3 candidate = (invRot * wn).normalized;
            if (candidate.y >= SuspendedCeilingNormalYThreshold)
                return false;

            float candSx = -candidate.x / candidate.y;
            float candSz = -candidate.z / candidate.y;
            if (Mathf.Abs(candSx) <= 1e-4f && Mathf.Abs(candSz) <= 1e-4f)
                return false;

            localNormal = candidate;
            slopeX = candSx;
            slopeZ = candSz;
            return true;
        }

        /// <summary>
        /// QA99: Computes exact horizontal-board suspension rod lengths, flange transforms, and safe
        /// ceiling offset from a world-space ceiling normal (downward y &lt; -0.35). Legacy horizontal
        /// SurfaceNormal values or 3.2m ground fallbacks cleanly resolve to the flat equal-rod layout.
        /// </summary>
        public static SuspendedCeilingLayout ComputeSuspendedCeilingLayout(
            BoardSize size,
            bool showFrame,
            Quaternion boardRotation,
            Vector3 worldSurfaceNormal,
            float extension = 0f)
        {
            bool isSloped = TryComputeSuspendedLocalSlope(
                boardRotation, worldSurfaceNormal, out Vector3 localN, out float sx, out float sz);
            return BuildSuspendedCeilingLayout(size, showFrame, isSloped, localN, sx, sz, extension);
        }

        internal static SuspendedCeilingLayout ComputeSuspendedCeilingLayoutFromLocalSlope(
            BoardSize size,
            bool showFrame,
            Vector3 localNormal,
            float slopeX,
            float slopeZ)
        {
            return BuildSuspendedCeilingLayout(size, showFrame, isSloped: true, localNormal, slopeX, slopeZ);
        }

        private static SuspendedCeilingLayout BuildSuspendedCeilingLayout(
            BoardSize size,
            bool showFrame,
            bool isSloped,
            Vector3 localN,
            float sx,
            float sz,
            float extension = 0f)
        {
            var layout = ComputeSuspendedDimensions(size, showFrame, isSloped, localN, sx, sz, extension);
            Quaternion flangeRot = isSloped ? Quaternion.FromToRotation(Vector3.up, -localN) : Quaternion.identity;
            Vector3 flangeScale = Vector3.one * SignLogicHelpers.BoardScale(size);
            layout.FlangeRotation = flangeRot;
            layout.LeftRodLocalMatrix = Matrix4x4.TRS(
                new Vector3(-layout.RodOffsetX, layout.TopOfBoxY, layout.RodZ), Quaternion.identity,
                new Vector3(layout.RodThickness, layout.LeftRodHeight, layout.RodThickness));
            layout.RightRodLocalMatrix = Matrix4x4.TRS(
                new Vector3(layout.RodOffsetX, layout.TopOfBoxY, layout.RodZ), Quaternion.identity,
                new Vector3(layout.RodThickness, layout.RightRodHeight, layout.RodThickness));
            layout.LeftFlangeLocalMatrix = Matrix4x4.TRS(layout.LeftFlangeTopCenter, flangeRot, flangeScale);
            layout.RightFlangeLocalMatrix = Matrix4x4.TRS(layout.RightFlangeTopCenter, flangeRot, flangeScale);
            return layout;
        }

        // Contact geometry in local space, independent of Unity's native matrix functions.
        internal static SuspendedCeilingLayout ComputeSuspendedDimensions(
            BoardSize size, bool showFrame, bool isSloped, Vector3 localN, float sx, float sz,
            float extension = 0f)
        {
            float scale = SignLogicHelpers.BoardScale(size);
            size = SignLogicHelpers.BoardLayoutSize(size);
            Vector2 dims = GetBoardDimensions(size);
            float halfW = dims.x * 0.5f;
            float halfH = dims.y * 0.5f;
            float bezel = GetNonStandingBezel(size, showFrame);
            float depth = GetNonStandingDepth(size, isSuspended: true, showFrame);
            float screenClearance = GetNonStandingScreenClearance(showFrame);
            float topOfBox = halfH + bezel;
            float outerHalfW = halfW + bezel;
            float rodOffsetX = dims.x * SuspendedRodOffsetFactor;
            float rodZ = depth * 0.5f;
            float rodThickness = GetSuspendedRodThickness(showFrame);

            float cFlat = topOfBox + SuspendedRodHeight + SuspendedFlangeHeight * 0.5f;
            float absSx = Mathf.Abs(sx);
            float absSz = Mathf.Abs(sz);
            float rodTopInset = Mathf.Max(SuspendedFlangeHeight * 0.5f, rodThickness * 0.5f * (absSx + absSz));

            float minZTerm = Mathf.Min(sz * (-screenClearance), sz * (depth + screenClearance));
            float cHousing = topOfBox + SuspendedMinHousingClearance + absSx * outerHalfW - minZTerm;
            float cRod = topOfBox + SuspendedMinRodLength + rodTopInset + absSx * rodOffsetX - sz * rodZ;
            float minimum = Mathf.Max(cHousing, cRod);
            float ceilingToCenter = Mathf.Max(cFlat, minimum);
            float minimumExtension = (minimum - ceilingToCenter) * scale;
            // Extension is in world metres, independent of XL/XXL model scale.
            ceilingToCenter += Mathf.Clamp(extension, minimumExtension, 50f) / scale;

            float yCeilLeft = ceilingToCenter + sx * (-rodOffsetX) + sz * rodZ;
            float yCeilRight = ceilingToCenter + sx * (+rodOffsetX) + sz * rodZ;
            float leftRodHeight = Mathf.Max(SuspendedMinRodLength, (yCeilLeft - rodTopInset) - topOfBox);
            float rightRodHeight = Mathf.Max(SuspendedMinRodLength, (yCeilRight - rodTopInset) - topOfBox);

            // Slope angles do not change with scale. Transform positions and lengths only.
            ceilingToCenter *= scale;
            topOfBox *= scale;
            rodOffsetX *= scale;
            rodZ *= scale;
            rodThickness *= scale;
            leftRodHeight *= scale;
            rightRodHeight *= scale;
            yCeilLeft *= scale;
            yCeilRight *= scale;
            Vector3 leftFlangeTop = new Vector3(-rodOffsetX, yCeilLeft, rodZ);
            Vector3 rightFlangeTop = new Vector3(+rodOffsetX, yCeilRight, rodZ);

            return new SuspendedCeilingLayout
            {
                IsSloped = isSloped,
                MinimumExtension = minimumExtension,
                CeilingToCenter = ceilingToCenter,
                SlopeX = sx,
                SlopeZ = sz,
                TopOfBoxY = topOfBox,
                RodOffsetX = rodOffsetX,
                RodZ = rodZ,
                RodThickness = rodThickness,
                LeftRodHeight = leftRodHeight,
                RightRodHeight = rightRodHeight,
                LocalCeilingNormal = localN,
                LeftFlangeTopCenter = leftFlangeTop,
                RightFlangeTopCenter = rightFlangeTop
            };
        }

        public static void BuildSuspendedHardwareGeometryData(out RawMeshData unitRodData, out RawMeshData flangeData)
        {
            unitRodData = new RawMeshData();
            AddBox(unitRodData, new Vector3(0f, 0.5f, 0f), Vector3.one);

            flangeData = new RawMeshData();
            AddBox(flangeData,
                new Vector3(0f, -SuspendedFlangeHeight * 0.5f, 0f),
                new Vector3(SuspendedFlangeWidth, SuspendedFlangeHeight, SuspendedFlangeWidth));
        }

        public static SuspendedHardwareMeshSet CreateSuspendedHardwareMeshes()
        {
            BuildSuspendedHardwareGeometryData(out RawMeshData unitRodData, out RawMeshData flangeData);
            return new SuspendedHardwareMeshSet
            {
                UnitRodMesh = BuildMesh("DynamicBoard_SuspendedUnitRod", unitRodData),
                FlangeMesh = BuildMesh("DynamicBoard_SuspendedFlange", flangeData)
            };
        }

        public static float GetArmY(int tierIndex)
        {
            return TopArmY - tierIndex * ArmTierSpacing;
        }

        // Scale X/Y only. The back plate stays at the same depth relative to the wall.
        public static Vector3 FaceScale(BoardSize size, int widthCm)
        {
            if (widthCm == 0 || size == BoardSize.Totem) return Vector3.one;
            float factor = widthCm / (100f * GetBoardDimensions(size).x);
            return new Vector3(factor, factor, 1f);
        }

        public static Vector2 GetBoardDimensions(BoardSize size)
        {
            switch (SignLogicHelpers.BoardLayoutSize(size))
            {
                case BoardSize.Small:  return new Vector2(1.20f, 0.70f);
                case BoardSize.Medium: return new Vector2(2.00f, 1.12f);
                case BoardSize.Large:  return new Vector2(SignLogicHelpers.LargeBoardWidth, 1.80f) * SignLogicHelpers.BoardScale(size);
                case BoardSize.Totem:  return new Vector2(0.92f, 2.00f);
                default:               return new Vector2(2.00f, 1.12f);
            }
        }

        public static float GetRoundedCornerRadius(BoardSize size)
        {
            Vector2 dims = GetBoardDimensions(SignLogicHelpers.BoardLayoutSize(size));
            return Mathf.Clamp(Mathf.Min(dims.x, dims.y) * 0.14f, 0.07f, 0.18f) * SignLogicHelpers.BoardScale(size);
        }

        public static FingerpostMeshSet CreateFingerpostMeshes(StreetArmShape shape = StreetArmShape.ArrowTip)
        {
            StreetArmShape norm = SignLogicHelpers.NormalizeStreetArmShape((int)shape);
            BuildFingerpostGeometryData(norm, out RawMeshData pole, out RawMeshData armFrame, out RawMeshData faceRight, out RawMeshData faceLeft);
            return new FingerpostMeshSet
            {
                PoleMesh = BuildMesh($"DynamicBoard_Pole_{norm}", pole),
                ArmFrameMesh = BuildMesh($"DynamicBoard_ArmFrame_{norm}", armFrame),
                ArmFaceRightTipMesh = BuildMesh($"DynamicBoard_ArmFaceRightTip_{norm}", faceRight),
                ArmFaceLeftTipMesh = BuildMesh($"DynamicBoard_ArmFaceLeftTip_{norm}", faceLeft)
            };
        }

        public static BoardMeshSet CreateInfoBoardMeshes(
            BoardSize size,
            MountType mount,
            PanelShape panelShape = PanelShape.Rectangle,
            bool showFrame = true,
            StandStyle standStyle = StandStyle.Lightbox)
        {
            SignLogicHelpers.BoardMeshKey key = SignLogicHelpers.CreateBoardMeshKey(size, mount, panelShape, showFrame, standStyle);
            BuildInfoBoardGeometryData(key, includeSuspendedHardware: true, out RawMeshData frameData, out RawMeshData screenData, out Vector3 boundsCenter, out Vector3 boundsSize);

            Mesh housingOnlyMesh = null;
            string tag = $"{key.Size}_{key.Mount}_{key.PanelShape}_{(key.ShowFrame ? "Framed" : "Frameless")}_{key.StandStyle}";
            if (key.Mount == MountType.Suspended && key.Size != BoardSize.Totem)
            {
                BuildInfoBoardGeometryData(key, includeSuspendedHardware: false, out RawMeshData housingData, out _, out _, out _);
                housingOnlyMesh = BuildMesh($"DynamicBoard_Housing_{tag}", housingData);
            }

            return new BoardMeshSet
            {
                FrameMesh = BuildMesh($"DynamicBoard_Frame_{tag}", frameData),
                HousingOnlyMesh = housingOnlyMesh,
                ScreenMesh = BuildMesh($"DynamicBoard_Screen_{tag}", screenData),
                BoundsCenter = boundsCenter,
                BoundsSize = boundsSize
            };
        }

        internal static AdjustableStand CreateAdjustablePole()
        {
            var body = new RawMeshData();
            var posts = new RawMeshData();
            var foot = new RawMeshData();
            BuildPoleParts(body, posts, foot);
            return new AdjustableStand(BuildMesh("DynamicBoard_PoleCap", body), BuildMesh("DynamicBoard_Shaft", posts),
                BuildMesh("DynamicBoard_PoleFoot", foot));
        }

        private static void BuildPoleParts(RawMeshData cap, RawMeshData posts, RawMeshData foot)
        {
            AddCylinder(foot, 0f, 0.12f, PoleRadius * 1.65f, 16);
            AddCylinder(posts, 0.12f, PoleHeight - 0.03f, PoleRadius, 16);
            AddCylinder(cap, PoleHeight - 0.03f, PoleHeight, PoleRadius * 1.15f, 16);
        }

        internal static AdjustableStand CreateAdjustableStand(BoardSize size, StandStyle style)
        {
            var key = SignLogicHelpers.CreateBoardMeshKey(size, MountType.Freestanding, PanelShape.Rectangle, true, style);
            var posts = new RawMeshData();
            var foot = new RawMeshData();
            BuildInfoBoardGeometryData(key, false, out var body, out _, out _, out _, posts, foot);
            // The lightbox totem has one solid plinth and no separate foot.
            return new AdjustableStand(BuildMesh("DynamicBoard_StandBody", body), BuildMesh("DynamicBoard_Posts", posts),
                foot.Vertices.Count > 0 ? BuildMesh("DynamicBoard_Foot", foot) : null);
        }

        /// <summary>
        /// Pure CPU geometry builder for all 3 street fingerpost shapes (testable outside Unity graphics runtime).
        /// </summary>
        public static void BuildFingerpostGeometryData(
            StreetArmShape shape,
            out RawMeshData poleData,
            out RawMeshData armFrameData,
            out RawMeshData faceRightTipData,
            out RawMeshData faceLeftTipData)
        {
            StreetArmShape norm = SignLogicHelpers.NormalizeStreetArmShape((int)shape);

            poleData = new RawMeshData();
            BuildPoleParts(poleData, poleData, poleData);

            armFrameData = new RawMeshData();
            float halfH = ArmHeight * 0.5f;
            float halfT = ArmThickness * 0.5f;

            // Pole mounting collar
            AddCylinder(armFrameData, -halfH - 0.008f, halfH + 0.008f, PoleRadius + 0.012f, 14);

            // Extruded 3D arm frame following exact 2D profile (straight / arrow-tip / rounded-tip)
            List<Vector2> framePoly = BuildArmProfilePolygon(norm, isFaceInset: false, out _, out _);
            AddExtrudedArmPolygon(armFrameData, framePoly, -halfT, +halfT);

            // Inset face polygons (+X right-tip, -X left-tip) sitting 8mm proud of frame for zero Z-fighting
            List<Vector2> facePoly = BuildArmProfilePolygon(norm, isFaceInset: true, out float zFaceMin, out float zFaceMax);
            float faceHalfH = halfH - 0.008f;
            float xOff = halfT + 0.008f;

            faceRightTipData = new RawMeshData();
            AddArmFacePolygon(faceRightTipData, facePoly, +xOff, facePlusX: true, zFaceMin, zFaceMax, faceHalfH);

            faceLeftTipData = new RawMeshData();
            AddArmFacePolygon(faceLeftTipData, facePoly, -xOff, facePlusX: false, zFaceMin, zFaceMax, faceHalfH);
        }

        /// <summary>
        /// Pure CPU geometry builder for all InfoBoard variants (Wall/Suspended Rectangle & RoundedRectangle x Framed/Frameless;
        /// Freestanding & Totem Lightbox & UltraSlim). Testable directly outside Unity graphics runtime.
        /// </summary>
        public static void BuildInfoBoardGeometryData(
            SignLogicHelpers.BoardMeshKey key,
            out RawMeshData frameData,
            out RawMeshData screenData,
            out Vector3 boundsCenter,
            out Vector3 boundsSize)
        {
            BuildInfoBoardGeometryData(key, includeSuspendedHardware: true, out frameData, out screenData, out boundsCenter, out boundsSize);
        }

        public static void BuildInfoBoardGeometryData(
            SignLogicHelpers.BoardMeshKey key,
            bool includeSuspendedHardware,
            out RawMeshData frameData,
            out RawMeshData screenData,
            out Vector3 boundsCenter,
            out Vector3 boundsSize,
            RawMeshData separatePosts = null,
            RawMeshData separateFoot = null)
        {
            frameData = new RawMeshData();
            screenData = new RawMeshData();

            // Build the exact L mesh first, including its stand, bezel and mounting hardware.
            float scale = SignLogicHelpers.BoardScale(key.Size);
            if (scale != 1f)
                key = new SignLogicHelpers.BoardMeshKey(SignLogicHelpers.BoardLayoutSize(key.Size),
                    key.Mount, key.PanelShape, key.ShowFrame, key.StandStyle);
            Vector2 dims = GetBoardDimensions(key.Size);
            float w = dims.x;
            float h = dims.y;
            float halfW = w * 0.5f;
            float halfH = h * 0.5f;

            bool isSuspended = key.Mount == MountType.Suspended && key.Size != BoardSize.Totem;
            bool isWall = key.Mount == MountType.WallMounted && key.Size != BoardSize.Totem;
            bool isStanding = !isSuspended && !isWall;
            bool isDoubleSided = !isWall; // All signs are double-sided except WallMounted!

            float centerY = isStanding
                ? (key.Size == BoardSize.Totem ? (halfH + 0.14f) : (halfH + 1.25f))
                : 0f;

            float bezel;
            float depth;
            float screenClearance;
            float screenCornerRadius = 0f;
            float frameCornerRadius = 0f;

            if (isStanding)
            {
                bool ultraSlim = key.StandStyle == StandStyle.UltraSlim;
                if (key.Size == BoardSize.Totem)
                {
                    bezel = ultraSlim ? 0.018f : 0.055f;
                    depth = ultraSlim ? 0.042f : 0.220f;
                }
                else
                {
                    bezel = ultraSlim ? 0.018f : (key.Size == BoardSize.Large ? 0.070f : 0.055f);
                    depth = ultraSlim ? 0.034f : (key.Size == BoardSize.Large ? 0.200f : 0.160f);
                }
                screenClearance = ultraSlim ? 0.006f : 0.010f;
            }
            else
            {
                bool rounded = key.PanelShape == PanelShape.RoundedRectangle;
                screenCornerRadius = rounded ? GetRoundedCornerRadius(key.Size) : 0f;

                bezel = GetNonStandingBezel(key.Size, key.ShowFrame);
                depth = GetNonStandingDepth(key.Size, isSuspended, key.ShowFrame);
                screenClearance = GetNonStandingScreenClearance(key.ShowFrame);
                if (key.ShowFrame)
                {
                    frameCornerRadius = rounded ? (screenCornerRadius + bezel) : 0f;
                }
                else
                {
                    // Frameless: zero protruding bezel; thin flush backing plate matches exact screen contour so zero rectangular corners peek out
                    frameCornerRadius = screenCornerRadius;
                }
            }

            // 1. Main housing / slim frameless backing body (back sits at z=0, front at z=depth)
            if (!isStanding && key.PanelShape == PanelShape.RoundedRectangle)
            {
                // Inset frameless backing by 1mm radially so screen edge is clean with zero frame sliver
                float radialAdjust = key.ShowFrame ? bezel : -0.001f;
                float bodyHalfW = halfW + radialAdjust;
                float bodyHalfH = halfH + radialAdjust;
                float bodyRadius = Mathf.Clamp(frameCornerRadius + (key.ShowFrame ? 0f : -0.001f), 0.01f, Mathf.Min(bodyHalfW, bodyHalfH) - 0.005f);
                List<Vector2> outerPoly = BuildRoundedRectPolygonXY(0f, centerY, bodyHalfW, bodyHalfH, bodyRadius, cornerSegments: 8);
                AddExtrudedBoardPolygon(frameData, outerPoly, 0f, depth);
            }
            else
            {
                float radialAdjust = (!isStanding && !key.ShowFrame) ? -0.001f : bezel;
                AddBox(frameData,
                    new Vector3(0f, centerY, depth * 0.5f),
                    new Vector3(w + radialAdjust * 2f, h + radialAdjust * 2f, depth));
            }

            // 2. Mount-specific hardware (suspension rods vs Lightbox/UltraSlim stand supports)
            if (isSuspended)
            {
                if (includeSuspendedHardware)
                {
                    float rodOffsetX = w * SuspendedRodOffsetFactor;
                    float rodHeight = SuspendedRodHeight;
                    float topOfBox = centerY + halfH + bezel;
                    float rodThickness = GetSuspendedRodThickness(key.ShowFrame);

                    AddBox(frameData,
                        new Vector3(-rodOffsetX, topOfBox + rodHeight * 0.5f, depth * 0.5f),
                        new Vector3(rodThickness, rodHeight, rodThickness));
                    AddBox(frameData,
                        new Vector3(+rodOffsetX, topOfBox + rodHeight * 0.5f, depth * 0.5f),
                        new Vector3(rodThickness, rodHeight, rodThickness));
                    AddBox(frameData,
                        new Vector3(-rodOffsetX, topOfBox + rodHeight, depth * 0.5f),
                        new Vector3(SuspendedFlangeWidth, SuspendedFlangeHeight, SuspendedFlangeWidth));
                    AddBox(frameData,
                        new Vector3(+rodOffsetX, topOfBox + rodHeight, depth * 0.5f),
                        new Vector3(SuspendedFlangeWidth, SuspendedFlangeHeight, SuspendedFlangeWidth));
                }
            }
            else if (isStanding)
            {
                var posts = separatePosts ?? frameData;
                var foot = separateFoot ?? frameData;
                bool ultraSlim = key.StandStyle == StandStyle.UltraSlim;
                if (key.Size == BoardSize.Totem)
                {
                    if (ultraSlim)
                    {
                        // Sleek recessed dual risers + razor-thin architectural steel footplate
                        float footH = 0.035f;
                        float riserH = Mathf.Max(0.05f, (centerY - halfH - bezel) - footH);
                        AddBox(foot,
                            new Vector3(0f, footH * 0.5f, depth * 0.5f),
                            new Vector3(w * 0.86f, footH, 0.22f));
                        float riserX = w * 0.30f;
                        AddCylinderAt(posts, -riserX, depth * 0.5f, footH, footH + riserH, 0.020f, 12);
                        AddCylinderAt(posts, +riserX, depth * 0.5f, footH, footH + riserH, 0.020f, 12);
                    }
                    else
                    {
                        // Substantial Lightbox monolithic plinth + top crown cap
                        AddBox(posts,
                            new Vector3(0f, 0.08f, depth * 0.5f),
                            new Vector3(w + bezel * 2.8f, 0.16f, depth + 0.14f));
                        AddBox(frameData,
                            new Vector3(0f, centerY + halfH + bezel + 0.02f, depth * 0.5f),
                            new Vector3(w + bezel * 2.2f, 0.04f, depth + 0.02f));
                    }
                }
                else
                {
                    float postOffsetX = w * 0.38f;
                    float postTopY = centerY - halfH - bezel + 0.01f;
                    if (ultraSlim)
                    {
                        // Ultra-slim cylindrical tubular legs + minimalist circular foot discs
                        float legR = 0.022f;
                        AddCylinderAt(posts, -postOffsetX, depth * 0.5f, 0.02f, postTopY, legR, 12);
                        AddCylinderAt(posts, +postOffsetX, depth * 0.5f, 0.02f, postTopY, legR, 12);
                        AddCylinderAt(foot, -postOffsetX, depth * 0.5f, 0f, 0.02f, 0.068f, 14);
                        AddCylinderAt(foot, +postOffsetX, depth * 0.5f, 0f, 0.02f, 0.068f, 14);
                    }
                    else
                    {
                        // Heavy architectural Lightbox twin structural columns + weighted plinth
                        float colW = key.Size == BoardSize.Large ? 0.11f : 0.085f;
                        float colD = Mathf.Min(depth * 0.72f, 0.13f);
                        AddBox(posts,
                            new Vector3(-postOffsetX, postTopY * 0.5f, depth * 0.5f),
                            new Vector3(colW, postTopY, colD));
                        AddBox(posts,
                            new Vector3(+postOffsetX, postTopY * 0.5f, depth * 0.5f),
                            new Vector3(colW, postTopY, colD));
                        AddBox(foot,
                            new Vector3(0f, 0.03f, depth * 0.5f),
                            new Vector3(w * 0.94f, 0.06f, Mathf.Max(0.34f, depth + 0.14f)));
                    }
                }
            }

            // 3. Screen mesh(es) matching exact rectangle or rounded-rectangle contour (zero rectangular corner bleed!)
            float frontZ = depth + screenClearance;
            float backZ = -screenClearance;

            if (!isStanding && key.PanelShape == PanelShape.RoundedRectangle)
            {
                List<Vector2> screenPoly = BuildRoundedRectPolygonXY(0f, centerY, halfW, halfH, screenCornerRadius, cornerSegments: 8);
                AddBoardFacePolygon(screenData, screenPoly, frontZ, frontPlusZ: true, centerY, w, h);
                if (isDoubleSided)
                {
                    AddBoardFacePolygon(screenData, screenPoly, backZ, frontPlusZ: false, centerY, w, h);
                }
            }
            else
            {
                AddQuad(screenData,
                    bl: new Vector3(+halfW, centerY - halfH, frontZ),
                    tl: new Vector3(+halfW, centerY + halfH, frontZ),
                    tr: new Vector3(-halfW, centerY + halfH, frontZ),
                    br: new Vector3(-halfW, centerY - halfH, frontZ),
                    normal: Vector3.forward);

                if (isDoubleSided)
                {
                    AddQuad(screenData,
                        bl: new Vector3(-halfW, centerY - halfH, backZ),
                        tl: new Vector3(-halfW, centerY + halfH, backZ),
                        tr: new Vector3(+halfW, centerY + halfH, backZ),
                        br: new Vector3(+halfW, centerY - halfH, backZ),
                        normal: Vector3.back);
                }
            }

            float totalH = isStanding ? (centerY + halfH + bezel + 0.04f) : (h + bezel * 2f);
            float boundsCenterY = isStanding ? totalH * 0.5f : 0f;
            boundsCenter = new Vector3(0f, boundsCenterY, depth * 0.5f);
            boundsSize = new Vector3(w + bezel * 2f, totalH, depth + 0.14f);
            if (scale != 1f)
            {
                for (int i = 0; i < frameData.Vertices.Count; i++) frameData.Vertices[i] *= scale;
                for (int i = 0; i < screenData.Vertices.Count; i++) screenData.Vertices[i] *= scale;
                if (separatePosts != null)
                    for (int i = 0; i < separatePosts.Vertices.Count; i++) separatePosts.Vertices[i] *= scale;
                if (separateFoot != null)
                    for (int i = 0; i < separateFoot.Vertices.Count; i++) separateFoot.Vertices[i] *= scale;
                boundsCenter *= scale;
                boundsSize *= scale;
            }
        }

        /// <summary>
        /// Builds a convex 2D fingerpost arm contour in (z, y) ordered CLOCKWISE (viewed from +X: z right, y up).
        /// </summary>
        private static List<Vector2> BuildArmProfilePolygon(
            StreetArmShape shape,
            bool isFaceInset,
            out float zMin,
            out float zMax)
        {
            const float inset = 0.008f;
            float halfH = ArmHeight * 0.5f - (isFaceInset ? inset : 0f);
            zMin = isFaceInset ? (ArmZStart + 0.025f) : ArmZStart;

            var poly = new List<Vector2>(20);

            switch (shape)
            {
                case StreetArmShape.Straight:
                {
                    zMax = ArmZStart + ArmRectLength + 0.06f - (isFaceInset ? inset : 0f);
                    poly.Add(new Vector2(zMin, -halfH));
                    poly.Add(new Vector2(zMin, +halfH));
                    poly.Add(new Vector2(zMax, +halfH));
                    poly.Add(new Vector2(zMax, -halfH));
                    break;
                }

                case StreetArmShape.RoundedTip:
                {
                    float arcCenterZ = ArmZStart + ArmRectLength;
                    float radius = halfH; // Concentric arc for frame (0.090) and face (0.082)
                    zMax = arcCenterZ + radius;

                    poly.Add(new Vector2(zMin, -halfH));
                    poly.Add(new Vector2(zMin, +halfH));

                    const int arcSegments = 12;
                    for (int i = 0; i <= arcSegments; i++)
                    {
                        // Sweep clockwise from +90 deg (top) to -90 deg (bottom)
                        float angle = Mathf.PI * 0.5f - (i / (float)arcSegments) * Mathf.PI;
                        float pz = arcCenterZ + Mathf.Cos(angle) * radius;
                        float py = Mathf.Sin(angle) * radius;
                        poly.Add(new Vector2(pz, py));
                    }
                    break;
                }

                case StreetArmShape.ArrowTip:
                default:
                {
                    float shoulderZ = ArmZStart + ArmRectLength - (isFaceInset ? 0.004f : 0f);
                    zMax = ArmZStart + ArmRectLength + ArmTipLength - (isFaceInset ? 0.014f : 0f);
                    poly.Add(new Vector2(zMin, -halfH));
                    poly.Add(new Vector2(zMin, +halfH));
                    poly.Add(new Vector2(shoulderZ, +halfH));
                    poly.Add(new Vector2(zMax, 0f));
                    poly.Add(new Vector2(shoulderZ, -halfH));
                    break;
                }
            }

            return poly;
        }

        /// <summary>
        /// Builds a convex 2D rounded rectangle in (x, y) ordered COUNTER-CLOCKWISE (increasing angle).
        /// </summary>
        private static List<Vector2> BuildRoundedRectPolygonXY(
            float cx, float cy, float halfW, float halfH, float radius, int cornerSegments)
        {
            float r = Mathf.Clamp(radius, 0.005f, Mathf.Min(halfW, halfH) - 0.002f);
            float ix = halfW - r;
            float iy = halfH - r;

            var poly = new List<Vector2>((cornerSegments + 1) * 4);

            // 4 corners in CCW order: TR (0..90), TL (90..180), BL (180..270), BR (270..360)
            Vector2[] centers =
            {
                new Vector2(cx + ix, cy + iy),
                new Vector2(cx - ix, cy + iy),
                new Vector2(cx - ix, cy - iy),
                new Vector2(cx + ix, cy - iy)
            };

            for (int c = 0; c < 4; c++)
            {
                float startRad = c * (Mathf.PI * 0.5f);
                for (int s = 0; s <= cornerSegments; s++)
                {
                    float a = startRad + (s / (float)cornerSegments) * (Mathf.PI * 0.5f);
                    poly.Add(new Vector2(centers[c].x + Mathf.Cos(a) * r, centers[c].y + Mathf.Sin(a) * r));
                }
            }

            return poly;
        }

        private static void AddExtrudedArmPolygon(RawMeshData dst, List<Vector2> polyCW, float xMin, float xMax)
        {
            int n = polyCW.Count;
            if (n < 3) return;

            Vector2 centroid = Vector2.zero;
            float zMin = float.MaxValue, zMax = float.MinValue, yMin = float.MaxValue, yMax = float.MinValue;
            for (int i = 0; i < n; i++)
            {
                centroid += polyCW[i];
                if (polyCW[i].x < zMin) zMin = polyCW[i].x;
                if (polyCW[i].x > zMax) zMax = polyCW[i].x;
                if (polyCW[i].y < yMin) yMin = polyCW[i].y;
                if (polyCW[i].y > yMax) yMax = polyCW[i].y;
            }
            centroid /= n;
            float zSpan = Mathf.Max(0.001f, zMax - zMin);
            float ySpan = Mathf.Max(0.001f, yMax - yMin);

            // +X cap (CW in (z,y) -> Cross(p[i]-c, p[i+1]-c) points +X)
            int plusCenter = dst.Vertices.Count;
            dst.Vertices.Add(new Vector3(xMax, centroid.y, centroid.x));
            dst.Normals.Add(Vector3.right);
            dst.UVs.Add(new Vector2((centroid.x - zMin) / zSpan, (centroid.y - yMin) / ySpan));
            for (int i = 0; i < n; i++)
            {
                dst.Vertices.Add(new Vector3(xMax, polyCW[i].y, polyCW[i].x));
                dst.Normals.Add(Vector3.right);
                dst.UVs.Add(new Vector2((polyCW[i].x - zMin) / zSpan, (polyCW[i].y - yMin) / ySpan));
            }
            for (int i = 0; i < n; i++)
            {
                int next = (i + 1) % n;
                dst.Triangles.Add(plusCenter);
                dst.Triangles.Add(plusCenter + 1 + i);
                dst.Triangles.Add(plusCenter + 1 + next);
            }

            // -X cap (reversed winding -> points -X)
            int minusCenter = dst.Vertices.Count;
            dst.Vertices.Add(new Vector3(xMin, centroid.y, centroid.x));
            dst.Normals.Add(Vector3.left);
            dst.UVs.Add(new Vector2((zMax - centroid.x) / zSpan, (centroid.y - yMin) / ySpan));
            for (int i = 0; i < n; i++)
            {
                dst.Vertices.Add(new Vector3(xMin, polyCW[i].y, polyCW[i].x));
                dst.Normals.Add(Vector3.left);
                dst.UVs.Add(new Vector2((zMax - polyCW[i].x) / zSpan, (polyCW[i].y - yMin) / ySpan));
            }
            for (int i = 0; i < n; i++)
            {
                int next = (i + 1) % n;
                dst.Triangles.Add(minusCenter);
                dst.Triangles.Add(minusCenter + 1 + next);
                dst.Triangles.Add(minusCenter + 1 + i);
            }

            // Perimeter rim quads (outward normal in YZ plane: (0, +dz, -dy).normalized)
            // Continuous closed ping-pong U along perimeter (0 -> 1 -> 0) and V along thickness (xMin -> xMax).
            float[] perimeterU = ComputeClosedPerimeterPingPongU(polyCW);
            for (int i = 0; i < n; i++)
            {
                Vector2 p0 = polyCW[i];
                Vector2 p1 = polyCW[(i + 1) % n];
                float dz = p1.x - p0.x;
                float dy = p1.y - p0.y;
                if (dz * dz + dy * dy < 1e-8f) continue;

                float u0 = perimeterU[i];
                float u1 = perimeterU[i + 1];
                Vector3 outN = new Vector3(0f, dz, -dy).normalized;
                AddQuad(dst,
                    bl: new Vector3(xMin, p1.y, p1.x),
                    tl: new Vector3(xMax, p1.y, p1.x),
                    tr: new Vector3(xMax, p0.y, p0.x),
                    br: new Vector3(xMin, p0.y, p0.x),
                    normal: outN,
                    uvBL: new Vector2(u1, 0f),
                    uvTL: new Vector2(u1, 1f),
                    uvTR: new Vector2(u0, 1f),
                    uvBR: new Vector2(u0, 0f));
            }
        }

        private static void AddArmFacePolygon(
            RawMeshData dst,
            List<Vector2> polyCW,
            float xPlane,
            bool facePlusX,
            float zMin,
            float zMax,
            float halfH)
        {
            int n = polyCW.Count;
            if (n < 3) return;

            Vector2 centroid = Vector2.zero;
            for (int i = 0; i < n; i++) centroid += polyCW[i];
            centroid /= n;

            float zSpan = Mathf.Max(0.001f, zMax - zMin);
            float ySpan = Mathf.Max(0.001f, halfH * 2f);
            Vector3 normal = facePlusX ? Vector3.right : Vector3.left;

            Vector2 CalcUV(Vector2 pt)
            {
                // +X face (viewer sees pole on left, tip on right): u increases with +z
                // -X face (viewer sees tip on left, pole on right): u decreases with +z -> non-mirrored!
                float u = facePlusX ? (pt.x - zMin) / zSpan : (zMax - pt.x) / zSpan;
                float v = (pt.y + halfH) / ySpan;
                return new Vector2(Mathf.Clamp01(u), Mathf.Clamp01(v));
            }

            int centerIdx = dst.Vertices.Count;
            dst.Vertices.Add(new Vector3(xPlane, centroid.y, centroid.x));
            dst.Normals.Add(normal);
            dst.UVs.Add(CalcUV(centroid));

            for (int i = 0; i < n; i++)
            {
                dst.Vertices.Add(new Vector3(xPlane, polyCW[i].y, polyCW[i].x));
                dst.Normals.Add(normal);
                dst.UVs.Add(CalcUV(polyCW[i]));
            }

            for (int i = 0; i < n; i++)
            {
                int next = (i + 1) % n;
                if (facePlusX)
                {
                    dst.Triangles.Add(centerIdx);
                    dst.Triangles.Add(centerIdx + 1 + i);
                    dst.Triangles.Add(centerIdx + 1 + next);
                }
                else
                {
                    dst.Triangles.Add(centerIdx);
                    dst.Triangles.Add(centerIdx + 1 + next);
                    dst.Triangles.Add(centerIdx + 1 + i);
                }
            }
        }

        private static void AddExtrudedBoardPolygon(RawMeshData dst, List<Vector2> polyCCW, float zBack, float zFront)
        {
            int n = polyCCW.Count;
            if (n < 3) return;

            Vector2 centroid = Vector2.zero;
            float xMin = float.MaxValue, xMax = float.MinValue, yMin = float.MaxValue, yMax = float.MinValue;
            for (int i = 0; i < n; i++)
            {
                centroid += polyCCW[i];
                if (polyCCW[i].x < xMin) xMin = polyCCW[i].x;
                if (polyCCW[i].x > xMax) xMax = polyCCW[i].x;
                if (polyCCW[i].y < yMin) yMin = polyCCW[i].y;
                if (polyCCW[i].y > yMax) yMax = polyCCW[i].y;
            }
            centroid /= n;
            float xSpan = Mathf.Max(0.001f, xMax - xMin);
            float ySpan = Mathf.Max(0.001f, yMax - yMin);

            // Front (+Z) cap: CCW in (x,y) -> Cross(p[i]-c, p[i+1]-c) points +Z
            int frontCenter = dst.Vertices.Count;
            dst.Vertices.Add(new Vector3(centroid.x, centroid.y, zFront));
            dst.Normals.Add(Vector3.forward);
            dst.UVs.Add(new Vector2((xMax - centroid.x) / xSpan, (centroid.y - yMin) / ySpan));
            for (int i = 0; i < n; i++)
            {
                dst.Vertices.Add(new Vector3(polyCCW[i].x, polyCCW[i].y, zFront));
                dst.Normals.Add(Vector3.forward);
                dst.UVs.Add(new Vector2((xMax - polyCCW[i].x) / xSpan, (polyCCW[i].y - yMin) / ySpan));
            }
            for (int i = 0; i < n; i++)
            {
                int next = (i + 1) % n;
                dst.Triangles.Add(frontCenter);
                dst.Triangles.Add(frontCenter + 1 + i);
                dst.Triangles.Add(frontCenter + 1 + next);
            }

            // Back (-Z) cap: reversed winding -> points -Z
            int backCenter = dst.Vertices.Count;
            dst.Vertices.Add(new Vector3(centroid.x, centroid.y, zBack));
            dst.Normals.Add(Vector3.back);
            dst.UVs.Add(new Vector2((centroid.x - xMin) / xSpan, (centroid.y - yMin) / ySpan));
            for (int i = 0; i < n; i++)
            {
                dst.Vertices.Add(new Vector3(polyCCW[i].x, polyCCW[i].y, zBack));
                dst.Normals.Add(Vector3.back);
                dst.UVs.Add(new Vector2((polyCCW[i].x - xMin) / xSpan, (polyCCW[i].y - yMin) / ySpan));
            }
            for (int i = 0; i < n; i++)
            {
                int next = (i + 1) % n;
                dst.Triangles.Add(backCenter);
                dst.Triangles.Add(backCenter + 1 + next);
                dst.Triangles.Add(backCenter + 1 + i);
            }

            // Side rim quads: for CCW polygon in (x,y), outward normal is (+dy, -dx, 0).normalized
            // Continuous closed ping-pong U along perimeter (0 -> 1 -> 0) and V along thickness (zBack -> zFront).
            float[] perimeterU = ComputeClosedPerimeterPingPongU(polyCCW);
            for (int i = 0; i < n; i++)
            {
                Vector2 p0 = polyCCW[i];
                Vector2 p1 = polyCCW[(i + 1) % n];
                float dx = p1.x - p0.x;
                float dy = p1.y - p0.y;
                if (dx * dx + dy * dy < 1e-8f) continue;

                float u0 = perimeterU[i];
                float u1 = perimeterU[i + 1];
                Vector3 outN = new Vector3(dy, -dx, 0f).normalized;
                AddQuad(dst,
                    bl: new Vector3(p1.x, p1.y, zBack),
                    tl: new Vector3(p1.x, p1.y, zFront),
                    tr: new Vector3(p0.x, p0.y, zFront),
                    br: new Vector3(p0.x, p0.y, zBack),
                    normal: outN,
                    uvBL: new Vector2(u1, 0f),
                    uvTL: new Vector2(u1, 1f),
                    uvTR: new Vector2(u0, 1f),
                    uvBR: new Vector2(u0, 0f));
            }
        }

        private static void AddBoardFacePolygon(
            RawMeshData dst,
            List<Vector2> polyCCW,
            float zPlane,
            bool frontPlusZ,
            float centerY,
            float width,
            float height)
        {
            int n = polyCCW.Count;
            if (n < 3) return;

            float halfW = width * 0.5f;
            float yMin = centerY - height * 0.5f;
            Vector3 normal = frontPlusZ ? Vector3.forward : Vector3.back;

            Vector2 CalcUV(Vector2 pt)
            {
                // Front (+Z): viewer looking -Z sees +X on left (u=0) and -X on right (u=1)
                // Back (-Z): viewer looking +Z sees -X on left (u=0) and +X on right (u=1) -> non-mirrored!
                float u = frontPlusZ ? (halfW - pt.x) / width : (pt.x + halfW) / width;
                float v = (pt.y - yMin) / height;
                return new Vector2(Mathf.Clamp01(u), Mathf.Clamp01(v));
            }

            Vector2 center = new Vector2(0f, centerY);
            int centerIdx = dst.Vertices.Count;
            dst.Vertices.Add(new Vector3(center.x, center.y, zPlane));
            dst.Normals.Add(normal);
            dst.UVs.Add(CalcUV(center));

            for (int i = 0; i < n; i++)
            {
                dst.Vertices.Add(new Vector3(polyCCW[i].x, polyCCW[i].y, zPlane));
                dst.Normals.Add(normal);
                dst.UVs.Add(CalcUV(polyCCW[i]));
            }

            for (int i = 0; i < n; i++)
            {
                int next = (i + 1) % n;
                if (frontPlusZ)
                {
                    dst.Triangles.Add(centerIdx);
                    dst.Triangles.Add(centerIdx + 1 + i);
                    dst.Triangles.Add(centerIdx + 1 + next);
                }
                else
                {
                    dst.Triangles.Add(centerIdx);
                    dst.Triangles.Add(centerIdx + 1 + next);
                    dst.Triangles.Add(centerIdx + 1 + i);
                }
            }
        }

        private static float[] ComputeClosedPerimeterPingPongU(List<Vector2> poly)
        {
            int n = poly.Count;
            float[] cumulative = new float[n + 1];
            float total = 0f;
            for (int i = 0; i < n; i++)
            {
                Vector2 p0 = poly[i];
                Vector2 p1 = poly[(i + 1) % n];
                float dx = p1.x - p0.x;
                float dy = p1.y - p0.y;
                float lenSq = dx * dx + dy * dy;
                if (lenSq >= 1e-8f)
                    total += Mathf.Sqrt(lenSq);
                cumulative[i + 1] = total;
            }

            float[] u = new float[n + 1];
            if (total <= 1e-6f)
                return u;

            float half = total * 0.5f;
            int splitIdx = -1;
            float bestDiff = float.MaxValue;
            for (int i = 1; i < n; i++)
            {
                float s = cumulative[i];
                if (s <= 1e-6f || s >= total - 1e-6f)
                    continue;
                float diff = Mathf.Abs(s - half);
                if (diff < bestDiff)
                {
                    bestDiff = diff;
                    splitIdx = i;
                }
            }

            if (splitIdx < 0)
            {
                for (int i = 0; i <= n; i++)
                    u[i] = Mathf.Clamp01(cumulative[i] / total);
                return u;
            }

            float upSpan = cumulative[splitIdx];
            float downSpan = total - upSpan;
            for (int i = 0; i <= splitIdx; i++)
                u[i] = Mathf.Clamp01(cumulative[i] / upSpan);
            for (int i = splitIdx + 1; i <= n; i++)
                u[i] = Mathf.Clamp01((total - cumulative[i]) / downSpan);
            u[0] = 0f;
            u[splitIdx] = 1f;
            u[n] = 0f;
            return u;
        }

        private static float ComputeClosedStepPingPongU(int stepIndex, int splitIndex, int totalSteps)
        {
            if (totalSteps <= 1) return 0f;
            if (stepIndex <= 0 || stepIndex >= totalSteps) return 0f;
            if (stepIndex == splitIndex) return 1f;
            if (stepIndex < splitIndex)
                return stepIndex / (float)splitIndex;
            return (totalSteps - stepIndex) / (float)(totalSteps - splitIndex);
        }

        private static void AddQuad(
            RawMeshData dst,
            Vector3 bl, Vector3 tl, Vector3 tr, Vector3 br, Vector3 normal)
        {
            AddQuad(dst, bl, tl, tr, br, normal,
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(1f, 0f));
        }

        private static void AddQuad(
            RawMeshData dst,
            Vector3 bl, Vector3 tl, Vector3 tr, Vector3 br, Vector3 normal,
            Vector2 uvBL, Vector2 uvTL, Vector2 uvTR, Vector2 uvBR)
        {
            int idx = dst.Vertices.Count;
            dst.Vertices.Add(bl);
            dst.Vertices.Add(tl);
            dst.Vertices.Add(tr);
            dst.Vertices.Add(br);

            dst.Normals.Add(normal);
            dst.Normals.Add(normal);
            dst.Normals.Add(normal);
            dst.Normals.Add(normal);

            dst.UVs.Add(uvBL);
            dst.UVs.Add(uvTL);
            dst.UVs.Add(uvTR);
            dst.UVs.Add(uvBR);

            dst.Triangles.Add(idx + 0);
            dst.Triangles.Add(idx + 1);
            dst.Triangles.Add(idx + 2);

            dst.Triangles.Add(idx + 0);
            dst.Triangles.Add(idx + 2);
            dst.Triangles.Add(idx + 3);
        }

        private static void AddTri(
            RawMeshData dst,
            Vector3 a, Vector3 b, Vector3 c, Vector3 normal)
        {
            int idx = dst.Vertices.Count;
            dst.Vertices.Add(a);
            dst.Vertices.Add(b);
            dst.Vertices.Add(c);
            dst.Normals.Add(normal);
            dst.Normals.Add(normal);
            dst.Normals.Add(normal);
            dst.UVs.Add(new Vector2(0f, 0f));
            dst.UVs.Add(new Vector2(0f, 1f));
            dst.UVs.Add(new Vector2(1f, 0.5f));
            dst.Triangles.Add(idx + 0);
            dst.Triangles.Add(idx + 1);
            dst.Triangles.Add(idx + 2);
        }

        private static void AddBox(RawMeshData dst, Vector3 center, Vector3 size)
        {
            Vector3 h = size * 0.5f;
            Vector3 p000 = center + new Vector3(-h.x, -h.y, -h.z);
            Vector3 p001 = center + new Vector3(-h.x, -h.y, +h.z);
            Vector3 p010 = center + new Vector3(-h.x, +h.y, -h.z);
            Vector3 p011 = center + new Vector3(-h.x, +h.y, +h.z);
            Vector3 p100 = center + new Vector3(+h.x, -h.y, -h.z);
            Vector3 p101 = center + new Vector3(+h.x, -h.y, +h.z);
            Vector3 p110 = center + new Vector3(+h.x, +h.y, -h.z);
            Vector3 p111 = center + new Vector3(+h.x, +h.y, +h.z);

            AddQuad(dst, p101, p111, p011, p001, Vector3.forward);
            AddQuad(dst, p000, p010, p110, p100, Vector3.back);
            AddQuad(dst, p100, p110, p111, p101, Vector3.right);
            AddQuad(dst, p001, p011, p010, p000, Vector3.left);
            AddQuad(dst, p010, p011, p111, p110, Vector3.up);
            AddQuad(dst, p001, p000, p100, p101, Vector3.down);
        }

        private static void AddCylinder(RawMeshData dst, float yMin, float yMax, float radius, int segments)
        {
            AddCylinderAt(dst, 0f, 0f, yMin, yMax, radius, segments);
        }

        private static void AddCylinderAt(RawMeshData dst, float cx, float cz, float yMin, float yMax, float radius, int segments)
        {
            int split = Mathf.Max(1, segments / 2);
            for (int i = 0; i < segments; i++)
            {
                float a0 = (i / (float)segments) * Mathf.PI * 2f;
                float a1 = ((i + 1) / (float)segments) * Mathf.PI * 2f;

                float c0 = Mathf.Cos(a0), s0 = Mathf.Sin(a0);
                float c1 = Mathf.Cos(a1), s1 = Mathf.Sin(a1);

                Vector3 n0 = new Vector3(c0, 0f, s0);
                Vector3 n1 = new Vector3(c1, 0f, s1);
                Vector3 nMid = (n0 + n1).normalized;

                Vector3 b0 = new Vector3(cx + c0 * radius, yMin, cz + s0 * radius);
                Vector3 t0 = new Vector3(cx + c0 * radius, yMax, cz + s0 * radius);
                Vector3 t1 = new Vector3(cx + c1 * radius, yMax, cz + s1 * radius);
                Vector3 b1 = new Vector3(cx + c1 * radius, yMin, cz + s1 * radius);

                float u0 = ComputeClosedStepPingPongU(i, split, segments);
                float u1 = ComputeClosedStepPingPongU(i + 1, split, segments);

                // DB-17: Outward-facing clockwise winding in Unity left-handed coords
                // Continuous closed ping-pong U around circumference (0 -> 1 -> 0), V along height (yMin -> yMax)
                AddQuad(dst, b0, t0, t1, b1, nMid,
                    uvBL: new Vector2(u0, 0f),
                    uvTL: new Vector2(u0, 1f),
                    uvTR: new Vector2(u1, 1f),
                    uvBR: new Vector2(u1, 0f));
                AddTri(dst, new Vector3(cx, yMax, cz), t1, t0, Vector3.up);
                AddTri(dst, new Vector3(cx, yMin, cz), b0, b1, Vector3.down);
            }
        }

        private static Mesh BuildMesh(string name, RawMeshData data)
        {
            var mesh = new Mesh
            {
                name = name
            };
            mesh.SetVertices(data.Vertices);
            mesh.SetNormals(data.Normals);
            mesh.SetUVs(0, data.UVs);
            mesh.SetTriangles(data.Triangles, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }
    }
}
