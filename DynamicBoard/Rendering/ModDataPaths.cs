using System;
using System.Collections.Generic;
using System.IO;
using Colossal.PSI.Environment;

namespace DynamicBoard.Rendering
{
    public static class ModDataPaths
    {
        public static string RootDir => Path.Combine(EnvPath.kUserDataPath, "ModsData", "DynamicBoard");
        public static string FontsDir => Path.Combine(RootDir, "Fonts");
        public static string BackgroundsDir => Path.Combine(RootDir, "Backgrounds");
        public static string PresetsDir => Path.Combine(RootDir, "Presets");

        public static void EnsureDirectoriesExist()
        {
            try
            {
                Directory.CreateDirectory(FontsDir);
                Directory.CreateDirectory(BackgroundsDir);
                Directory.CreateDirectory(PresetsDir);

                string readmePath = Path.Combine(RootDir, "README.txt");
                if (!File.Exists(readmePath))
                {
                    File.WriteAllText(readmePath,
                        "DynamicBoard Custom Assets Folder\r\n" +
                        "=================================\r\n" +
                        "1. Fonts/: Place custom .ttf, .otf, or .ttc font files here.\r\n" +
                        "2. Backgrounds/: Place custom .png background images here for street signs or info boards.\r\n" +
                        "3. Presets/: Saved DynamicBoard style & layout presets (.preset).\r\n");
                }
            }
            catch (Exception ex)
            {
                Mod.log.Warn($"Failed to initialize DynamicBoard ModsData directories: {ex.Message}");
            }
        }

        public static List<string> ListCustomFonts()
        {
            var result = new List<string>();
            if (!Directory.Exists(FontsDir))
                return result;

            foreach (string file in Directory.GetFiles(FontsDir))
            {
                string ext = Path.GetExtension(file).ToLowerInvariant();
                if (ext == ".ttf" || ext == ".otf" || ext == ".ttc")
                    result.Add(Path.GetFileName(file));
            }
            result.Sort(StringComparer.OrdinalIgnoreCase);
            return result;
        }

        public static List<string> ListCustomBackgrounds()
        {
            var result = new List<string>();
            if (!Directory.Exists(BackgroundsDir))
                return result;

            foreach (string file in Directory.GetFiles(BackgroundsDir, "*.png"))
                result.Add(Path.GetFileName(file));
            result.Sort(StringComparer.OrdinalIgnoreCase);
            return result;
        }
    }
}
