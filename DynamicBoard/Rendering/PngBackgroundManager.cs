using System;
using System.Collections.Generic;
using System.IO;
using DynamicBoard.Core;
using UnityEngine;

namespace DynamicBoard.Rendering
{
    public sealed class CachedPngImage
    {
        public string FileName;
        public int Width;
        public int Height;
        public Color32[] Pixels; // Unity bottom-up order from Texture2D.GetPixels32
    }

    /// <summary>
    /// Loads and caches user PNG background images from ModsData/DynamicBoard/Backgrounds/.
    /// </summary>
    public sealed class PngBackgroundManager
    {
        private readonly Dictionary<string, CachedPngImage> m_Cache = new Dictionary<string, CachedPngImage>(StringComparer.OrdinalIgnoreCase);
        private List<string> m_AvailableBackgrounds = new List<string>();

        public IReadOnlyList<string> AvailableBackgrounds => m_AvailableBackgrounds;

        public void Initialize()
        {
            ModDataPaths.EnsureDirectoriesExist();
            RefreshBackgroundList();
        }

        public void RefreshBackgroundList()
        {
            m_AvailableBackgrounds.Clear();
            m_AvailableBackgrounds.Add(string.Empty); // None / Solid Color
            foreach (string fileName in ModDataPaths.ListCustomBackgrounds())
            {
                m_AvailableBackgrounds.Add(fileName);
            }
        }

        public void ClearCache()
        {
            m_Cache.Clear();
            RefreshBackgroundList();
        }

        public CachedPngImage GetOrLoad(string fileName)
        {
            // Empty or unsafe (path traversal, rooted, UNC) names never reach the disk.
            if (SignLogicHelpers.SafeBackgroundName(fileName).Length == 0)
                return null;

            if (m_Cache.TryGetValue(fileName, out CachedPngImage cached))
                return cached;

            // Missing and undecodable slots are retried on explicit asset refresh.
            return m_Cache[fileName] = LoadFromDisk(fileName);
        }

        // Keep Unity native texture calls out of the cache-hit path and the offline test host.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private CachedPngImage LoadFromDisk(string fileName)
        {
            string fullPath = Path.Combine(ModDataPaths.BackgroundsDir, fileName);
            if (!File.Exists(fullPath))
                return null;

            try
            {
                byte[] bytes = File.ReadAllBytes(fullPath);
                var tempTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                try
                {
                    if (!ImageConversion.LoadImage(tempTex, bytes, false))
                        return null;

                    int width = tempTex.width, height = tempTex.height;
                    var pixels = SignLogicHelpers.DownscaleBackground(tempTex.GetPixels32(), ref width, ref height);
                    return new CachedPngImage
                    {
                        FileName = fileName,
                        Width = width,
                        Height = height,
                        Pixels = pixels
                    };
                }
                finally
                {
                    UnityEngine.Object.Destroy(tempTex);
                }
            }
            catch (Exception ex)
            {
                Mod.log.Warn($"Failed to load PNG background '{fileName}': {ex.Message}");
                return null;
            }
        }
    }
}
