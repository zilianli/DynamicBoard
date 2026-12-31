using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using DynamicBoard.Components;
using DynamicBoard.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DynamicBoard.Rendering
{
    // The external file is data, never a serialized game object. Only the style
    // fields below can reach the existing local .preset writer.
    internal static class BoardTemplate
    {
        public const int MaxBytes = 64 * 1024;
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
        private static readonly string[] Colors = {
            "BackgroundColor","PrimaryTextColor","SecondaryTextColor","FrameColor","HeaderBgColor",
            "HeaderTextColor","AccentColor","ScrollBgColor","ScrollTextColor","ClockColor","OddRowColor","EvenRowColor"
        };
        private static readonly string[] Flags = { "AlternateRows","EnableScrollZone","ShowFrame" };
        private static readonly string[] Numbers = { "BackgroundOverlayAlpha","EmissiveIntensity" };
        private static readonly string[] Integers = {
            "LayoutPreset","TextScale","TextAlign","TextFlags","ClockOptions","BackgroundMode","PngFitMode",
            "FrameFinish","Pattern","ScrollPattern","FixedRowCount","OverflowMode","PlaybackMode","PageSpeed",
            "PanelShape","StandStyle"
        };
        private static readonly string[] Strings = {
            "FontName","PanelLayout","HeaderSubtitle","ScrollNoticeText","Poster1","Poster2","Poster3",
            "BackgroundPngName","Ad1","Ad2","Ad3"
        };

        private static FormatException Invalid(string field) => new FormatException(field);
        private static bool GoodName(string name) =>
            !string.IsNullOrWhiteSpace(name) && name.Length <= 64 && name.Trim() == name &&
            !name.Any(char.IsControl) && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
            name.IndexOfAny(".<>:\"/\\|?*".ToCharArray()) < 0 &&
            !Regex.IsMatch(name, @"^(?:CON|PRN|AUX|NUL|COM[0-9¹²³]|LPT[0-9¹²³])$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);

        private static JObject Fields(SignStyleData sign)
        {
            var result = new JObject();
            foreach (var line in SignPresetManager.SerializeStyle(sign).Split(new[]{'\n','\r'}, StringSplitOptions.RemoveEmptyEntries))
            {
                int sep = line.IndexOf('=');
                if (sep < 1) throw Invalid("style");
                string key = line.Substring(0,sep), text = line.Substring(sep+1);
                if (Flags.Contains(key)) result[key] = text == "1";
                else if (Numbers.Contains(key)) result[key] = decimal.Parse(text, Invariant);
                else if (Integers.Contains(key)) result[key] = int.Parse(text, Invariant);
                else if (Strings.Contains(key) || Colors.Contains(key)) result[key] = text;
            }
            if (result["ClockOptions"] == null) result["ClockOptions"] = 0;
            if (result["AlternateRows"] == null) result["AlternateRows"] = false;
            return result;
        }

        internal static string Encode(string name, SignStyleData sign)
        {
            if (!GoodName(name)) throw Invalid("name");
            var root = new JObject { ["schemaVersion"]=1, ["name"]=name, ["style"]=Fields(sign) };
            return root.ToString(Formatting.Indented);
        }

        private static string FieldValue(string key, JToken value)
        {
            if (Flags.Contains(key) && value.Type == JTokenType.Boolean) return (bool)value ? "1" : "0";
            if (Integers.Contains(key) && value.Type == JTokenType.Integer &&
                int.TryParse(value.ToString(), NumberStyles.None, Invariant, out int number))
                return number.ToString(Invariant);
            if (Numbers.Contains(key) && (value.Type == JTokenType.Float || value.Type == JTokenType.Integer))
            {
                decimal f = (decimal)value;
                if (f >= 0 && f <= (key=="EmissiveIntensity" ? 1m : .9m) && f == Math.Round(f,2))
                    return f.ToString("0.00",Invariant);
            }
            if (value.Type != JTokenType.String) throw Invalid(key);
            string text = (string)value;
            if (Colors.Contains(key) && Regex.IsMatch(text, @"\A#[0-9A-Fa-f]{6}\z")) return text.ToUpperInvariant();
            if (!Strings.Contains(key) || text.Any(char.IsControl) || text.Trim()!=text || Utf8.GetByteCount(text)>125)
                throw Invalid(key);
            if (text.Length == 0) return text;
            if (key=="FontName" && SignLogicHelpers.SafeFontName(text)!=text ||
                key=="PanelLayout" && SignLogicHelpers.SafePanelLayout(text)!=text ||
                (key=="BackgroundPngName" || key.StartsWith("Ad",StringComparison.Ordinal)) && SignLogicHelpers.SafeAd(text)!=text ||
                key.StartsWith("Poster",StringComparison.Ordinal) && SignLogicHelpers.NormalizePoster(text)!=text ||
                key=="HeaderSubtitle" && Utf8.GetByteCount(text)>61) throw Invalid(key);
            return text;
        }

        internal static SignStyleData Decode(string json, out string name)
        {
            if (string.IsNullOrWhiteSpace(json) || Utf8.GetByteCount(json)>MaxBytes) throw Invalid("64 KiB");
            JObject root;
            using (var reader = new JsonTextReader(new StringReader(json)) {
                DateParseHandling=DateParseHandling.None, FloatParseHandling=FloatParseHandling.Decimal, MaxDepth=4 })
            {
                root = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error });
                if (reader.Read()) throw Invalid("JSON");
            }
            if (root["schemaVersion"]?.Type!=JTokenType.Integer || root["schemaVersion"].ToString()!="1")
                throw Invalid("schemaVersion");
            if (root["name"]?.Type!=JTokenType.String || !GoodName((string)root["name"])) throw Invalid("name");
            name=(string)root["name"];
            if (root.Count!=3 || !(root["style"] is JObject fields) || !fields.HasValues) throw Invalid("style");

            // Start with the current defaults, not legacy .preset migration defaults.
            var expected = Fields(SignStyleData.CreateInfoBoardMinimalistDefault());
            foreach (var field in fields.Properties())
            {
                FieldValue(field.Name,field.Value);
                expected[field.Name]=field.Value;
            }
            var lines = new StringBuilder();
            foreach (var item in expected.Properties())
                lines.Append(item.Name).Append('=').AppendLine(FieldValue(item.Name,item.Value));
            var sign = SignPresetManager.DeserializeStyle(lines.ToString());
            // Reject rather than silently normalise invalid enum values, flags or byte limits.
            var actual=Fields(sign);
            foreach (var item in fields.Properties())
                if (actual[item.Name]==null || FieldValue(item.Name,item.Value)!=FieldValue(item.Name,actual[item.Name]))
                    throw Invalid(item.Name);
            if (sign.PlaybackMode==2 && sign.Poster1.Length+sign.Poster2.Length+sign.Poster3.Length==0)
                throw Invalid("Poster1");
            if ((int)sign.BackgroundMode==1 && sign.BackgroundPngName.Length==0) throw Invalid("BackgroundPngName");
            return sign;
        }

        public static string Folder(SignPresetManager manager) => Path.Combine(manager.EffectivePresetsDir,"Import");

        public static string[] List(SignPresetManager manager)
        {
            var dir=Directory.CreateDirectory(Folder(manager));
            return dir.EnumerateFiles("*.json", SearchOption.TopDirectoryOnly)
                .Where(f=>(f.Attributes & FileAttributes.ReparsePoint)==0 && f.Extension.Equals(".json",StringComparison.OrdinalIgnoreCase))
                .Select(f=>f.Name).OrderBy(n=>n,StringComparer.OrdinalIgnoreCase).ToArray();
        }

        public static string Import(SignPresetManager manager,string file)
        {
            if (string.IsNullOrEmpty(file) || !List(manager).Contains(file)) throw Invalid("file");
            string path=Path.Combine(Folder(manager),file);
            string json;
            using (var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
            {
                if (stream.Length>MaxBytes) throw Invalid("64 KiB");
                using (var reader=new StreamReader(stream,Utf8,false))
                    json=reader.ReadToEnd().TrimStart('\uFEFF');
            }
            var style=Decode(json,out string name);
            if (!manager.SavePreset(name,style,out string saved,out string error))
                throw new IOException(error);
            return saved;
        }

        public static string Export(SignPresetManager manager, SignStyleData style)
        {
            var name="Board_"+DateTime.Now.ToString("yyyyMMdd_HHmmss_fff",Invariant);
            var json=Encode(name,style);
            Decode(json,out _);
            Directory.CreateDirectory(Folder(manager));
            using (var output=new FileStream(Path.Combine(Folder(manager),name+".json"),FileMode.CreateNew,FileAccess.Write))
            using (var writer=new StreamWriter(output,Utf8)) writer.Write(json);
            return name+".json";
        }
    }
}
