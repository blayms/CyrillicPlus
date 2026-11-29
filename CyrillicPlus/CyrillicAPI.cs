using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore;

namespace CyrillicPlus
{
    /// <summary>
    /// A class specifically exposed for (at least guaranteeing) a support for cyrillic in non-game fonts
    /// </summary>
    public static class CyrillicAPI
    {
        private static readonly Dictionary<string, FileStream> _activeFontStreams = new Dictionary<string, FileStream>();
        private static readonly Dictionary<string, Font> _loadedFonts = new Dictionary<string, Font>();

        public const string FontSuffix = "_$cyrp";

        /// <summary>
        /// Registers an already existing <see cref="Font"/> instance into the API under the specified name
        /// </summary>
        public static Font RegisterFont(string fontName, Font existingFont)
        {
            if (existingFont == null)
            {
                return null;
            }

            if (!string.IsNullOrEmpty(fontName))
            {
                existingFont.name = fontName;
                _loadedFonts[fontName] = existingFont;
            }

            return existingFont;
        }

        /// <summary>
        /// Batch version of <see cref="RegisterFont"/>: registers many existing <see cref="Font"/>s at once.
        /// Key = font name (same as <see cref="RegisterFont"/>). The callback receives the successfully registered fonts
        /// </summary>
        public static Dictionary<string, Font> BatchRegisterFont(IDictionary<string, Font> existingFontsByName, Action<Dictionary<string, Font>> onLoaded = null)
        {
            return RunBatch(existingFontsByName, RegisterFont, onLoaded);
        }

        /// <summary>
        /// Creates a <see cref="Font"/> instance from an existing file path on disk and optionally caches it under <paramref name="fontName"/>
        /// </summary>
        public static Font CreateFontFromPath(string fontName, string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                return null;
            }

            if (!string.IsNullOrEmpty(fontName) && _loadedFonts.TryGetValue(fontName, out Font cachedFont) && cachedFont != null)
            {
                return cachedFont;
            }

            Font font = new Font(filePath);
            if (!string.IsNullOrEmpty(fontName))
            {
                font.name = fontName;
                _loadedFonts[fontName] = font;
            }

            return font;
        }

        /// <summary>
        /// Creates a <see cref="Font"/> instance from raw font bytes
        /// </summary>
        public static Font CreateFontFromBytes(string fontName, byte[] fontBytes)
        {
            if (fontBytes == null || fontBytes.Length == 0)
            {
                return null;
            }

            if (!string.IsNullOrEmpty(fontName) && _loadedFonts.TryGetValue(fontName, out Font cachedFont) && cachedFont != null)
            {
                return cachedFont;
            }

            string tempFilePath = Path.Combine(Path.GetTempPath(), $"cp_{Guid.NewGuid():N}.ttf");
            FileStream stream = new FileStream
            (
                tempFilePath,
                FileMode.Create,
                FileAccess.ReadWrite,
                FileShare.Read,
                4096,
                FileOptions.DeleteOnClose
            );

            stream.Write(fontBytes, 0, fontBytes.Length);
            stream.Flush();

            string streamKey = !string.IsNullOrEmpty(fontName) ? fontName : tempFilePath;
            _activeFontStreams[streamKey] = stream;

            Font font = new Font(tempFilePath);
            if (!string.IsNullOrEmpty(fontName))
            {
                font.name = fontName;
                _loadedFonts[fontName] = font;
            }

            return font;
        }

        /// <summary>
        /// Gets loaded or registered <see cref="Font"/> by its name
        /// </summary>
        public static Font GetFont(string fontName)
        {
            if (!string.IsNullOrEmpty(fontName) && _loadedFonts.TryGetValue(fontName, out Font font))
            {
                return font;
            }
            return null;
        }

        /// <summary>
        /// Closes the temporary stream associated with a specific font name, removing its temporary file immediately
        /// </summary>
        public static void ReleaseFontStream(string fontName)
        {
            if (!string.IsNullOrEmpty(fontName) && _activeFontStreams.TryGetValue(fontName, out FileStream stream))
            {
                try
                {
                    stream?.Dispose();
                }
                catch
                {
                }
                _activeFontStreams.Remove(fontName);
            }
        }

        /// <summary>
        /// Closes all active temporary font streams, immediately removing the temporary files
        /// </summary>
        public static void ReleaseTempFontStreams()
        {
            foreach (FileStream stream in _activeFontStreams.Values)
            {
                try
                {
                    stream?.Dispose();
                }
                catch
                {
                }
            }
            _activeFontStreams.Clear();
        }

        /// <summary>
        /// Tries to generate a cyrillic font from the original version of it<para><b>Please, ONLY use this function once when, let's say, initializing your plugin. Functions that generate fonts are quite expensive and it flushes cache!</b></para>
        /// <para>The generated font is registered under <c>originalFont.name</c>, so it can later be tweaked with
        /// a font tweak file</para>
        /// <para>If <paramref name="fontTweakFile"/> is not null, its entries for this font are also merged into the global tweak file</para>
        /// </summary>
        /// <returns><b>True</b> - added at least one cyrillic glyph<para><b>False</b> - no cyrillic characters added; <b>originalFont</b> is missing it's <b>sourceFontFile</b>; no cyrillic characters found in the source font</para></returns>
        public static bool Generate(in TMP_FontAsset originalFont, Font replacementFont, FontTweakFile fontTweakFile, out TMP_FontAsset cyrillicVersion)
        {
            return GenerateCore
            (
                originalFont,
                replacementFont,
                fontTweakFile,
                out cyrillicVersion
            );
        }

        private static bool GenerateCore
        (
            TMP_FontAsset originalFont,
            Font sourceFont,
            FontTweakFile fontTweakFile,
            out TMP_FontAsset cyrillicVersion
        )
        {
            if (originalFont == null || sourceFont == null)
            {
                cyrillicVersion = null;
                return false;
            }

            cyrillicVersion = CyrillicPlusBasePlugin.BakeCyrillicFont(originalFont, sourceFont);
            if (cyrillicVersion == null)
            {
                return false;
            }

            CyrillicPlusBasePlugin.MatchGlyphsForFont
            (
                originalFont.name,
                cyrillicVersion,
                originalFont,
                fontTweakFile
            );

            if (CyrillicPlusBasePlugin.originalFonts == null)
            {
                CyrillicPlusBasePlugin.originalFonts = new Dictionary<string, TMP_FontAsset>();
            }
            if (CyrillicPlusBasePlugin.cookedFonts == null)
            {
                CyrillicPlusBasePlugin.cookedFonts = new Dictionary<string, TMP_FontAsset>();
            }

            CyrillicPlusBasePlugin.originalFonts[originalFont.name] = originalFont;
            CyrillicPlusBasePlugin.cookedFonts[originalFont.name] = cyrillicVersion;

            if (fontTweakFile != null)
            {
                if (CyrillicPlusBasePlugin.fontTweakFile == null)
                {
                    CyrillicPlusBasePlugin.fontTweakFile = new FontTweakFile();
                }
                CyrillicPlusBasePlugin.fontTweakFile.Merge(fontTweakFile, originalFont.name);
            }

            FireFontLoaded(originalFont.name, originalFont, cyrillicVersion);

            return true;
        }

        /// <summary>
        /// Names of all fonts that currently have a cyrillic version
        /// </summary>
        public static string[] GetGeneratedFontNames()
        {
            if (CyrillicPlusBasePlugin.cookedFonts == null)
            {
                return new string[0];
            }
            return CyrillicPlusBasePlugin.cookedFonts.Keys.ToArray();
        }

        /// <summary>
        /// Gets the cyrillic version of a font by the name of its <b>ORIGINAL</b> font
        /// </summary>
        public static bool TryGetCyrillicFont(string originalFontName, out TMP_FontAsset cyrillicVersion)
        {
            cyrillicVersion = null;
            if (CyrillicPlusBasePlugin.cookedFonts == null || string.IsNullOrEmpty(originalFontName))
            {
                return false;
            }
            return CyrillicPlusBasePlugin.cookedFonts.TryGetValue(originalFontName, out cyrillicVersion) && cyrillicVersion != null;
        }

        /// <summary>
        /// Creates many <see cref="Font"/>s from raw bytes. Key = font name (same as <see cref="CreateFontFromBytes"/>, so <see cref="GetFont"/> finds them)
        /// </summary>
        public static Dictionary<string, Font> BatchCreateFontFromBytes(IDictionary<string, byte[]> fontBytesByName, Action<Dictionary<string, Font>> onLoaded = null)
        {
            return RunBatch<byte[], Font>(fontBytesByName, CreateFontFromBytes, onLoaded);
        }

        /// <summary>
        /// Creates many <see cref="Font"/>s from files on disk. Key = font name, value = file path
        /// </summary>
        public static Dictionary<string, Font> BatchCreateFontFromPath(IDictionary<string, string> filePathsByName, Action<Dictionary<string, Font>> onLoaded = null)
        {
            return RunBatch<string, Font>(filePathsByName, CreateFontFromPath, onLoaded);
        }

        /// <summary>
        /// Creates many <see cref="Font"/>s from resources embedded in <paramref name="assembly"/>. Key = font name, value = full resource name
        /// </summary>
        public static Dictionary<string, Font> BatchCreateFontFromResources
        (
            Assembly assembly,
            IDictionary<string, string> resourceNamesByName,
            Action<Dictionary<string, Font>> onLoaded = null
        )
        {
            if (assembly == null)
            {
                CyrillicPlusBasePlugin.Log.LogError("BatchCreateFontFromResources needs an assembly");
                return RunBatch<string, Font>(null, null, onLoaded);
            }
            return RunBatch<string, Font>
            (
                resourceNamesByName,
                (name, resource) =>
                {
                    return CreateFontFromBytes(name, ReadResource(assembly, resource));
                },
                onLoaded
            );
        }

        /// <summary>
        /// Generates the cyrillic version of many TMP fonts (see <see cref="Generate"/>).
        /// <para><paramref name="sourceResolver"/> chooses which raw font each cyrillic font is baked from (default: the original's
        /// own <see cref="TMP_FontAsset.sourceFontFile"/>). Return null to skip a font. Use this to replace your embedded fonts</para>
        /// </summary>
        public static Dictionary<string, TMP_FontAsset> BatchGenerate
        (
            IEnumerable<TMP_FontAsset> originalFonts,
            FontTweakFile fontTweakFile = null,
            Action<Dictionary<string, TMP_FontAsset>> onGenerated = null,
            Func<TMP_FontAsset, Font> sourceResolver = null
        )
        {
            Dictionary<string, TMP_FontAsset> keyed = new Dictionary<string, TMP_FontAsset>();
            if (originalFonts != null)
            {
                foreach (TMP_FontAsset f in originalFonts)
                {
                    if (f == null || string.IsNullOrEmpty(f.name))
                    {
                        continue;
                    }
                    if (!keyed.ContainsKey(f.name))
                    {
                        keyed[f.name] = f;
                    }
                }
            }

            return RunBatch
            (
                keyed,
                (name, original) =>
                {
                    Font source = sourceResolver != null ? sourceResolver(original) : original.sourceFontFile;
                    TMP_FontAsset cyrillic;
                    return GenerateCore
                    (
                        original,
                        source,
                        fontTweakFile,
                        out cyrillic
                    ) ? cyrillic : null;
                },
                onGenerated
            );
        }

        private static Dictionary<string, TResult> RunBatch<TSource, TResult>
        (
            IDictionary<string, TSource> sources,
            Func<string, TSource, TResult> create,
            Action<Dictionary<string, TResult>> onDone
        ) where TResult : class
        {
            Dictionary<string, TResult> result = new Dictionary<string, TResult>();

            if (sources != null)
            {
                foreach (KeyValuePair<string, TSource> kvp in sources)
                {
                    TResult created = null;
                    try
                    {
                        created = create(kvp.Key, kvp.Value);
                    }
                    catch (Exception ex)
                    {
                        CyrillicPlusBasePlugin.Log.LogError(ex);
                    }

                    if (created == null)
                    {
                        CyrillicPlusBasePlugin.Log.LogWarning($"Could not load '" + kvp.Key + "'");
                    }
                    else
                    {
                        result[kvp.Key] = created;
                    }
                }
            }

            if (onDone != null)
            {
                try
                {
                    onDone(result);
                }
                catch (Exception ex)
                {
                    CyrillicPlusBasePlugin.Log.LogError(ex);
                }
            }
            return result;
        }

        private static byte[] ReadResource(Assembly assembly, string resourceName)
        {
            using (Stream stream = assembly.GetManifestResourceStream(resourceName))
            {
                if (stream == null)
                {
                    return null;
                }
                using (MemoryStream memory = new MemoryStream())
                {
                    stream.CopyTo(memory);
                    return memory.ToArray();
                }
            }
        }

        /// <summary>
        /// Fired once for every cyrillic font, right after it was created and its glyph metrics were matched:
        /// <c>(originalFontName, originalFont, cyrillicVersion)</c>
        /// <para>Fonts that were created before you subscribed are not replayed: use <see cref="GetGeneratedFontNames"/> and
        /// <see cref="TryGetCyrillicFont"/> for those</para>
        /// </summary>
        public static event Action<string, TMP_FontAsset, TMP_FontAsset> FontLoaded;

        internal static void FireFontLoaded(string originalName, TMP_FontAsset original, TMP_FontAsset cyrillic)
        {
            Action<string, TMP_FontAsset, TMP_FontAsset> handler = FontLoaded;
            if (handler == null)
            {
                return;
            }

            foreach (Delegate d in handler.GetInvocationList())
            {
                try
                {
                    ((Action<string, TMP_FontAsset, TMP_FontAsset>)d)(originalName, original, cyrillic);
                }
                catch (Exception ex)
                {
                    CyrillicPlusBasePlugin.Log.LogError(ex);
                }
            }
        }

        public static FontTweakFile ParseTweakFile(string json)
        {
            if (string.IsNullOrEmpty(json))
            {
                return null;
            }

            json = json.TrimStart('\uFEFF').Trim();
            if (json.Length == 0)
            {
                return null;
            }

            try
            {
                FontTweakFile file = MiniJson.Deserialize<FontTweakFile>(json);
                if (file != null)
                {
                    file.RemoveBrokenEntries();
                }
                return file;
            }
            catch (Exception ex)
            {
                CyrillicPlusBasePlugin.Log.LogError($"Failed to parse a font tweak file: {ex.Message}");
                return null;
            }
        }

        private static byte[] ConvertPixelArray(object raw)
        {
            List<object> list = raw as List<object>;
            if (list != null)
            {
                byte[] result = new byte[list.Count];
                for (int i = 0; i < list.Count; i++)
                {
                    double d = 0;
                    if (list[i] is double)
                    {
                        d = (double)list[i];
                    }
                    else if (list[i] is string)
                    {
                        double.TryParse
                        (
                            (string)list[i],
                            NumberStyles.Float,
                            CultureInfo.InvariantCulture,
                            out d
                        );
                    }
                    result[i] = (byte)Math.Max(0, Math.Min(255, (int)d));
                }
                return result;
            }

            string base64 = raw as string;
            if (!string.IsNullOrEmpty(base64))
            {
                try
                {
                    return Convert.FromBase64String(base64);
                }
                catch
                {
                }
            }
            return null;
        }

        private static class MiniJson
        {
            private const BindingFlags MemberFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

            public static object Parse(string s)
            {
                if (string.IsNullOrEmpty(s))
                {
                    return null;
                }
                int i = 0;
                return ParseValue(s, ref i);
            }

            public static T Deserialize<T>(string s) where T : class
            {
                object parsed = Parse(s);
                return ConvertTo(parsed, typeof(T)) as T;
            }

            public static string Serialize(object obj)
            {
                StringBuilder sb = new StringBuilder();
                WriteValue(sb, obj, new HashSet<object>(ReferenceEqualityComparer.Instance));
                return sb.ToString();
            }

            private static void SkipWhitespace(string s, ref int i)
            {
                while (i < s.Length && char.IsWhiteSpace(s[i]))
                {
                    i++;
                }
            }

            private static object ParseValue(string s, ref int i)
            {
                SkipWhitespace(s, ref i);
                if (i >= s.Length)
                {
                    return null;
                }

                char c = s[i];
                if (c == '{')
                {
                    return ParseObject(s, ref i);
                }
                if (c == '[')
                {
                    return ParseArray(s, ref i);
                }
                if (c == '"')
                {
                    return ParseString(s, ref i);
                }
                if (c == '-' || char.IsDigit(c))
                {
                    return ParseNumber(s, ref i);
                }
                if (MatchesLiteral(s, i, "true"))
                {
                    i += 4;
                    return true;
                }
                if (MatchesLiteral(s, i, "false"))
                {
                    i += 5;
                    return false;
                }
                if (MatchesLiteral(s, i, "null"))
                {
                    i += 4;
                    return null;
                }

                int start = i;
                while (i < s.Length && ",}] \t\r\n".IndexOf(s[i]) < 0)
                {
                    i++;
                }
                return i > start ? s.Substring(start, i - start) : null;
            }

            private static Dictionary<string, object> ParseObject(string s, ref int i)
            {
                Dictionary<string, object> dict = new Dictionary<string, object>(StringComparer.Ordinal);
                i++;
                SkipWhitespace(s, ref i);
                if (i < s.Length && s[i] == '}')
                {
                    i++;
                    return dict;
                }

                while (i < s.Length)
                {
                    SkipWhitespace(s, ref i);
                    if (i >= s.Length || s[i] != '"')
                    {
                        break;
                    }
                    string key = ParseString(s, ref i);
                    SkipWhitespace(s, ref i);
                    if (i < s.Length && s[i] == ':')
                    {
                        i++;
                    }
                    object val = ParseValue(s, ref i);
                    dict[key] = val;
                    SkipWhitespace(s, ref i);
                    if (i < s.Length && s[i] == ',')
                    {
                        i++;
                        continue;
                    }
                    if (i < s.Length && s[i] == '}')
                    {
                        i++;
                    }
                    break;
                }
                return dict;
            }

            private static List<object> ParseArray(string s, ref int i)
            {
                List<object> list = new List<object>();
                i++;
                SkipWhitespace(s, ref i);
                if (i < s.Length && s[i] == ']')
                {
                    i++;
                    return list;
                }

                while (i < s.Length)
                {
                    list.Add(ParseValue(s, ref i));
                    SkipWhitespace(s, ref i);
                    if (i < s.Length && s[i] == ',')
                    {
                        i++;
                        continue;
                    }
                    if (i < s.Length && s[i] == ']')
                    {
                        i++;
                    }
                    break;
                }
                return list;
            }

            private static object ParseNumber(string s, ref int i)
            {
                int start = i;
                if (s[i] == '-')
                {
                    i++;
                }
                while (i < s.Length && char.IsDigit(s[i]))
                {
                    i++;
                }
                if (i < s.Length && s[i] == '.')
                {
                    i++;
                    while (i < s.Length && char.IsDigit(s[i]))
                    {
                        i++;
                    }
                }
                if (i < s.Length && (s[i] == 'e' || s[i] == 'E'))
                {
                    i++;
                    if (i < s.Length && (s[i] == '+' || s[i] == '-'))
                    {
                        i++;
                    }
                    while (i < s.Length && char.IsDigit(s[i]))
                    {
                        i++;
                    }
                }
                string token = s.Substring(start, i - start);
                double number;
                if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out number))
                {
                    return number;
                }
                return token;
            }

            private static bool MatchesLiteral(string s, int index, string literal)
            {
                if (index + literal.Length > s.Length)
                {
                    return false;
                }
                for (int k = 0; k < literal.Length; k++)
                {
                    if (s[index + k] != literal[k])
                    {
                        return false;
                    }
                }
                if (index + literal.Length < s.Length)
                {
                    char next = s[index + literal.Length];
                    if (char.IsLetterOrDigit(next) || next == '_')
                    {
                        return false;
                    }
                }
                return true;
            }

            private static string ParseString(string s, ref int i)
            {
                StringBuilder sb = new StringBuilder();
                i++;
                while (i < s.Length && s[i] != '"')
                {
                    char c = s[i++];
                    if (c == '\\' && i < s.Length)
                    {
                        char e = s[i++];
                        switch (e)
                        {
                            case '"':
                                sb.Append('"');
                                break;
                            case '\\':
                                sb.Append('\\');
                                break;
                            case '/':
                                sb.Append('/');
                                break;
                            case 'n':
                                sb.Append('\n');
                                break;
                            case 'r':
                                sb.Append('\r');
                                break;
                            case 't':
                                sb.Append('\t');
                                break;
                            case 'b':
                                sb.Append('\b');
                                break;
                            case 'f':
                                sb.Append('\f');
                                break;
                            case 'u':
                                if (i + 4 <= s.Length)
                                {
                                    int codeUnit;
                                    if (int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out codeUnit))
                                    {
                                        char ch = (char)codeUnit;
                                        if (char.IsHighSurrogate(ch) && i + 10 <= s.Length && s[i + 4] == '\\' && s[i + 5] == 'u')
                                        {
                                            int lowUnit;
                                            if (int.TryParse(s.Substring(i + 6, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out lowUnit))
                                            {
                                                char lowCh = (char)lowUnit;
                                                if (char.IsLowSurrogate(lowCh))
                                                {
                                                    sb.Append(ch);
                                                    sb.Append(lowCh);
                                                    i += 10;
                                                    break;
                                                }
                                            }
                                        }
                                        sb.Append(ch);
                                        i += 4;
                                    }
                                    else
                                    {
                                        i += 4;
                                    }
                                }
                                else
                                {
                                    i = s.Length;
                                }
                                break;
                            default:
                                sb.Append(e);
                                break;
                        }
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }
                if (i < s.Length && s[i] == '"')
                {
                    i++;
                }
                return sb.ToString();
            }

            private static object ConvertTo(object value, Type targetType)
            {
                if (value == null)
                {
                    return targetType.IsValueType && Nullable.GetUnderlyingType(targetType) == null
                        ? Activator.CreateInstance(targetType)
                        : null;
                }

                Type nonNullType = Nullable.GetUnderlyingType(targetType) ?? targetType;
                if (nonNullType.IsInstanceOfType(value))
                {
                    return value;
                }

                if (nonNullType == typeof(byte[]))
                {
                    return ConvertPixelArray(value);
                }

                if (nonNullType.IsEnum)
                {
                    if (value is string strEnum)
                    {
                        return Enum.Parse(nonNullType, strEnum, true);
                    }
                    if (value is double dEnum)
                    {
                        return Enum.ToObject(nonNullType, Convert.ToInt64(dEnum, CultureInfo.InvariantCulture));
                    }
                }

                if (nonNullType == typeof(bool))
                {
                    if (value is bool bVal)
                    {
                        return bVal;
                    }
                    if (value is string sBool)
                    {
                        bool parsedBool;
                        if (bool.TryParse(sBool, out parsedBool))
                        {
                            return parsedBool;
                        }
                    }
                    if (value is double dBool)
                    {
                        return dBool != 0;
                    }
                }

                if (nonNullType == typeof(string))
                {
                    if (value is double dStr)
                    {
                        return dStr.ToString(CultureInfo.InvariantCulture);
                    }
                    return Convert.ToString(value, CultureInfo.InvariantCulture);
                }

                if (nonNullType == typeof(byte) || nonNullType == typeof(sbyte) ||
                    nonNullType == typeof(short) || nonNullType == typeof(ushort) ||
                    nonNullType == typeof(int) || nonNullType == typeof(uint) ||
                    nonNullType == typeof(long) || nonNullType == typeof(ulong) ||
                    nonNullType == typeof(float) || nonNullType == typeof(double) ||
                    nonNullType == typeof(decimal))
                {
                    if (value is double dNum)
                    {
                        return Convert.ChangeType(dNum, nonNullType, CultureInfo.InvariantCulture);
                    }
                    if (value is string sNum)
                    {
                        double parsedNum;
                        if (double.TryParse(sNum, NumberStyles.Float, CultureInfo.InvariantCulture, out parsedNum))
                        {
                            return Convert.ChangeType(parsedNum, nonNullType, CultureInfo.InvariantCulture);
                        }
                    }
                }

                if (nonNullType.IsArray)
                {
                    List<object> srcList = value as List<object>;
                    if (srcList != null)
                    {
                        Type elemType = nonNullType.GetElementType();
                        Array arr = Array.CreateInstance(elemType, srcList.Count);
                        for (int idx = 0; idx < srcList.Count; idx++)
                        {
                            arr.SetValue(ConvertTo(srcList[idx], elemType), idx);
                        }
                        return arr;
                    }
                }

                if (nonNullType.IsGenericType && nonNullType.GetGenericTypeDefinition() == typeof(List<>))
                {
                    List<object> srcList = value as List<object>;
                    if (srcList != null)
                    {
                        Type elemType = nonNullType.GetGenericArguments()[0];
                        System.Collections.IList typedList = (System.Collections.IList)Activator.CreateInstance(nonNullType);
                        for (int idx = 0; idx < srcList.Count; idx++)
                        {
                            typedList.Add(ConvertTo(srcList[idx], elemType));
                        }
                        return typedList;
                    }
                }

                if (nonNullType.IsGenericType && nonNullType.GetGenericTypeDefinition() == typeof(Dictionary<,>))
                {
                    Dictionary<string, object> srcDict = value as Dictionary<string, object>;
                    if (srcDict != null)
                    {
                        Type[] args = nonNullType.GetGenericArguments();
                        System.Collections.IDictionary typedDict = (System.Collections.IDictionary)Activator.CreateInstance(nonNullType);
                        foreach (KeyValuePair<string, object> kvp in srcDict)
                        {
                            object k = ConvertTo(kvp.Key, args[0]);
                            object v = ConvertTo(kvp.Value, args[1]);
                            if (k != null)
                            {
                                typedDict[k] = v;
                            }
                        }
                        return typedDict;
                    }
                }

                if (value is Dictionary<string, object> objDict)
                {
                    object instance = Activator.CreateInstance(nonNullType);
                    PopulateObject(instance, objDict);
                    return instance;
                }

                return null;
            }

            private static void PopulateObject(object target, Dictionary<string, object> dict)
            {
                if (target == null || dict == null)
                {
                    return;
                }

                Type type = target.GetType();
                foreach (KeyValuePair<string, object> kvp in dict)
                {
                    FieldInfo field = type.GetField(kvp.Key, MemberFlags);
                    if (field != null && !field.IsInitOnly && !field.IsLiteral)
                    {
                        field.SetValue(target, ConvertTo(kvp.Value, field.FieldType));
                        continue;
                    }

                    PropertyInfo prop = type.GetProperty(kvp.Key, MemberFlags);
                    if (prop != null && prop.CanWrite && prop.GetIndexParameters().Length == 0)
                    {
                        prop.SetValue(target, ConvertTo(kvp.Value, prop.PropertyType), null);
                    }
                }
            }

            private static void WriteValue(StringBuilder sb, object val, HashSet<object> visited)
            {
                if (val == null)
                {
                    sb.Append("null");
                    return;
                }

                if (val is string s)
                {
                    WriteString(sb, s);
                    return;
                }

                if (val is bool b)
                {
                    sb.Append(b ? "true" : "false");
                    return;
                }

                if (val is byte || val is sbyte || val is short || val is ushort ||
                    val is int || val is uint || val is long || val is ulong)
                {
                    sb.Append(Convert.ToString(val, CultureInfo.InvariantCulture));
                    return;
                }

                if (val is float f)
                {
                    if (float.IsNaN(f) || float.IsInfinity(f))
                    {
                        sb.Append("null");
                    }
                    else
                    {
                        sb.Append(f.ToString("G9", CultureInfo.InvariantCulture));
                    }
                    return;
                }

                if (val is double d)
                {
                    if (double.IsNaN(d) || double.IsInfinity(d))
                    {
                        sb.Append("null");
                    }
                    else
                    {
                        sb.Append(d.ToString("G17", CultureInfo.InvariantCulture));
                    }
                    return;
                }

                if (val is decimal dec)
                {
                    sb.Append(dec.ToString(CultureInfo.InvariantCulture));
                    return;
                }

                if (val is Enum e)
                {
                    WriteString(sb, e.ToString());
                    return;
                }

                Type valType = val.GetType();
                bool trackReference = !valType.IsValueType;
                if (trackReference)
                {
                    if (!visited.Add(val))
                    {
                        sb.Append("null");
                        return;
                    }
                }

                try
                {
                    if (val is System.Collections.IDictionary dict)
                    {
                        sb.Append('{');
                        bool first = true;
                        foreach (System.Collections.DictionaryEntry entry in dict)
                        {
                            if (!first)
                            {
                                sb.Append(',');
                            }
                            first = false;
                            WriteString(sb, Convert.ToString(entry.Key, CultureInfo.InvariantCulture) ?? string.Empty);
                            sb.Append(':');
                            WriteValue(sb, entry.Value, visited);
                        }
                        sb.Append('}');
                        return;
                    }

                    if (val is System.Collections.IEnumerable seq)
                    {
                        sb.Append('[');
                        bool first = true;
                        foreach (object item in seq)
                        {
                            if (!first)
                            {
                                sb.Append(',');
                            }
                            first = false;
                            WriteValue(sb, item, visited);
                        }
                        sb.Append(']');
                        return;
                    }

                    sb.Append('{');
                    bool firstMember = true;
                    foreach (FieldInfo field in valType.GetFields(MemberFlags))
                    {
                        if (field.IsStatic || field.Name.EndsWith("k__BackingField", StringComparison.Ordinal))
                        {
                            continue;
                        }
                        if (!firstMember)
                        {
                            sb.Append(',');
                        }
                        firstMember = false;
                        WriteString(sb, field.Name);
                        sb.Append(':');
                        WriteValue(sb, field.GetValue(val), visited);
                    }
                    foreach (PropertyInfo prop in valType.GetProperties(MemberFlags))
                    {
                        if (!prop.CanRead || prop.GetIndexParameters().Length > 0)
                        {
                            continue;
                        }
                        MethodInfo getter = prop.GetGetMethod(true);
                        if (getter == null || getter.IsStatic)
                        {
                            continue;
                        }
                        if (!firstMember)
                        {
                            sb.Append(',');
                        }
                        firstMember = false;
                        WriteString(sb, prop.Name);
                        sb.Append(':');
                        WriteValue(sb, prop.GetValue(val, null), visited);
                    }
                    sb.Append('}');
                }
                finally
                {
                    if (trackReference)
                    {
                        visited.Remove(val);
                    }
                }
            }

            private static void WriteString(StringBuilder sb, string s)
            {
                sb.Append('"');
                for (int i = 0; i < s.Length; i++)
                {
                    char c = s[i];
                    switch (c)
                    {
                        case '"':
                            sb.Append("\\\"");
                            break;
                        case '\\':
                            sb.Append("\\\\");
                            break;
                        case '\n':
                            sb.Append("\\n");
                            break;
                        case '\r':
                            sb.Append("\\r");
                            break;
                        case '\t':
                            sb.Append("\\t");
                            break;
                        case '\b':
                            sb.Append("\\b");
                            break;
                        case '\f':
                            sb.Append("\\f");
                            break;
                        default:
                            if (c < ' ')
                            {
                                sb.Append("\\u");
                                sb.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                            }
                            else
                            {
                                sb.Append(c);
                            }
                            break;
                    }
                }
                sb.Append('"');
            }

            private sealed class ReferenceEqualityComparer : IEqualityComparer<object>
            {
                public static readonly ReferenceEqualityComparer Instance = new ReferenceEqualityComparer();

                public new bool Equals(object x, object y)
                {
                    return ReferenceEquals(x, y);
                }

                public int GetHashCode(object obj)
                {
                    return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
                }
            }
        }

        public static string SerializeTweakFile(FontTweakFile file, bool stripUnchanged = true)
        {
            return MiniJson.Serialize(ToMinimalTweakFile(file, stripUnchanged));
        }

        /// <summary>
        /// Returns a copy that only contains edited glyphs (no empty fonts; with <paramref name="stripUnchanged"/> also no entries equal to the glyph's default)
        /// </summary>
        public static FontTweakFile ToMinimalTweakFile(FontTweakFile file, bool stripUnchanged = true)
        {
            FontTweakFile result = new FontTweakFile();
            if (file == null || file.options == null)
            {
                return result;
            }

            for (int i = 0; i < file.options.Count; i++)
            {
                FontTweakOptions opt = file.options[i];
                if (opt == null || string.IsNullOrEmpty(opt.fontName) || opt.glyphsToTweak == null)
                {
                    continue;
                }

                FontTweakOptions copy = null;
                for (int j = 0; j < opt.glyphsToTweak.Count; j++)
                {
                    NewGlyphData g = opt.glyphsToTweak[j];
                    uint unicode;
                    if (g == null || g.glyph == null || !g.TryGetUnicode(out unicode))
                    {
                        continue;
                    }

                    if (stripUnchanged)
                    {
                        bool hasPixels = g.additionalSolidPixels != null && g.additionalSolidPixels.Length > 0;
                        GlyphMetrics def;
                        if (!hasPixels && CyrillicPlusBasePlugin.TryGetDefaultMetrics(opt.fontName, unicode, out def) && CyrillicPlusBasePlugin.MetricsEqual(def, g.glyph.metrics))
                        {
                            continue;
                        }
                    }

                    if (copy == null)
                    {
                        copy = new FontTweakOptions
                        {
                            fontName = opt.fontName,
                            glyphsToTweak = new List<NewGlyphData>()
                        };
                        result.options.Add(copy);
                    }
                    copy.glyphsToTweak.Add(g);
                }
            }
            return result;
        }

        /// <summary>
        /// Returns the current global tweak file as a single-line json. When <paramref name="fontName"/> is set, only that font is exported
        /// </summary>
        public static string ExportTweakFile(string fontName = null)
        {
            FontTweakFile source = CyrillicPlusBasePlugin.fontTweakFile ?? new FontTweakFile();
            if (fontName == null)
            {
                return SerializeTweakFile(source);
            }

            FontTweakFile filtered = new FontTweakFile();
            filtered.Merge(source, fontName);
            return SerializeTweakFile(filtered);
        }

        /// <summary>
        /// Merges <paramref name="file"/> into the global tweak file and applies it to every generated font
        /// (or only to <paramref name="fontName"/>, when specified). Works for ANY font that was generated through <see cref="Generate"/>
        /// </summary>
        /// <returns>The number of fonts that were updated</returns>
        public static int ApplyTweakFile(FontTweakFile file, string fontName = null)
        {
            if (file == null)
            {
                return 0;
            }

            if (CyrillicPlusBasePlugin.fontTweakFile == null)
            {
                CyrillicPlusBasePlugin.fontTweakFile = new FontTweakFile();
            }
            CyrillicPlusBasePlugin.fontTweakFile.Merge(file, fontName);

            int updated;
            if (fontName == null)
            {
                updated = CyrillicPlusBasePlugin.ApplyTweakFileToAllFonts(CyrillicPlusBasePlugin.fontTweakFile);
            }
            else
            {
                updated = CyrillicPlusBasePlugin.ApplyTweakFileToFont(fontName, CyrillicPlusBasePlugin.fontTweakFile) ? 1 : 0;
            }

            CyrillicPlusBasePlugin.InvalidateFontCache();
            CyrillicPlusBasePlugin.RefreshAllCookedTexts();
            return updated;
        }

        /// <summary>
        /// Batch version of <see cref="ApplyTweakFile"/>: key = font name, value = tweak file for that specific font.
        /// Every entry is applied (and merged into the global tweak file)
        /// </summary>
        /// <returns>The total number of fonts that were updated</returns>
        public static int BatchApplyTweakFile(IDictionary<string, FontTweakFile> tweakFileByFontName)
        {
            if (tweakFileByFontName == null)
            {
                return 0;
            }

            int updated = 0;
            foreach (KeyValuePair<string, FontTweakFile> kvp in tweakFileByFontName)
            {
                if (kvp.Value == null || string.IsNullOrEmpty(kvp.Key))
                {
                    continue;
                }

                try
                {
                    updated += ApplyTweakFile(kvp.Value, kvp.Key);
                }
                catch (Exception ex)
                {
                    CyrillicPlusBasePlugin.Log.LogError(ex);
                }
            }
            return updated;
        }

        /// <summary>
        /// Generates a cyrillic <see cref="TMP_FontAsset"/> directly from a <see cref="Font"/> instance
        /// without requiring an existing template <see cref="TMP_FontAsset"/>. <b>Please, ONLY use this function once when, let's say, initializing your plugin. Functions that generate fonts are quite expensive and it flushes cache!</b>
        /// <para>Use this method only if you want to create an actual new font, instead of "translating" an existing TMP_Font via providing it with an actual asset like *.ttf - an actual purpose of this mod/api</para>
        /// <para>You can optionally provide <paramref name="fontToReplace"/>. Cyrillic Plus will try to replace that font with your new font <b>EVERYWHERE</b></para>
        /// </summary>
        /// <param name="fontKey">The unique identifier key used to register the generated font in <c>cookedFonts</c></param>
        /// <param name="sourceFont">The source Unity <see cref="Font"/> asset used to bake the glyphs</param>
        /// <param name="cyrillicFont">When this method returns, contains the generated <see cref="TMP_FontAsset"/> if successful, or <see langword="null"/> if generation failed</param>
        /// <param name="pointSize">The sampling point size used to render glyphs into the atlas</param>
        /// <param name="atlasWidth">The width of the generated font atlas texture in pixels</param>
        /// <param name="atlasHeight">The height of the generated font atlas texture in pixels</param>
        /// <param name="atlasPadding">The padding in pixels between individual glyphs in the atlas texture</param>
        /// <param name="renderMode">The glyph rendering mode used by TextMeshPro when generating the atlas</param>
        /// <param name="customCharacters">Optional string containing additional custom characters to include in the baked font atlas</param>
        /// <param name="includeModChars">If <see langword="true"/> (or if <paramref name="customCharacters"/> is <see langword="null"/> or empty), appends the default mod character set</param>
        /// <param name="fontTweakFile">Optional <see cref="FontTweakFile"/> configuration containing adjustments, offsets, or overrides to merge and apply to this future font</param>
        /// <param name="faceInfoOverride">Optional <see cref="FaceInfo"/> structure to override the source font's default face metrics</param>
        /// <param name="atlasFilterMode">Atlas texture sampling point</param>
        /// <param name="lockAtlasAsStatic">If <see langword="true"/>, sets the generated <see cref="TMP_FontAsset"/> atlas population mode to static so no new glyphs are added dynamically at runtime</param>
        /// <param name="fontToReplace">Optional existing <see cref="TMP_FontAsset"/> that Cyrillic Plus should globally replace with this future font</param>
        public static bool GenerateFromFont
        (
            string fontKey,
            Font sourceFont,
            out TMP_FontAsset cyrillicFont,
            int pointSize = 90,
            int atlasWidth = 1024,
            int atlasHeight = 1024,
            int atlasPadding = 5,
            UnityEngine.TextCore.LowLevel.GlyphRenderMode renderMode = UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA,
            string customCharacters = null,
            bool includeModChars = true,
            FontTweakFile fontTweakFile = null,
            FaceInfo? faceInfoOverride = null,
            FilterMode atlasFilterMode = FilterMode.Point,
            bool lockAtlasAsStatic = true,
            TMP_FontAsset fontToReplace = null
        )
        {
            cyrillicFont = null;

            if (string.IsNullOrEmpty(fontKey) || sourceFont == null)
            {
                return false;
            }

            if (pointSize <= 0)
            {
                pointSize = 90;
            }
            if (atlasWidth <= 0)
            {
                atlasWidth = 1024;
            }
            if (atlasHeight <= 0)
            {
                atlasHeight = 1024;
            }
            if (atlasPadding < 0)
            {
                atlasPadding = 0;
            }

            StringBuilder charBuilder = new StringBuilder();
            if (!string.IsNullOrEmpty(customCharacters))
            {
                charBuilder.Append(customCharacters);
            }

            if (includeModChars || string.IsNullOrEmpty(customCharacters))
            {
                charBuilder.Append(Constants.AllComicSansSymbols);
            }

            string charactersToAdd = charBuilder.ToString();

            HashSet<char> seenChars = new HashSet<char>();
            StringBuilder dedupedBuilder = new StringBuilder(charactersToAdd.Length);
            foreach (char c in charactersToAdd)
            {
                if (seenChars.Add(c))
                {
                    dedupedBuilder.Append(c);
                }
            }
            charactersToAdd = dedupedBuilder.ToString();

            cyrillicFont = CyrillicPlusBasePlugin.BakeBasicFont
            (
                fontKey,
                sourceFont,
                pointSize,
                atlasWidth,
                atlasHeight,
                atlasPadding,
                renderMode,
                charactersToAdd,
                fontTweakFile,
                faceInfoOverride,
                atlasFilterMode,
                lockAtlasAsStatic,
                fontToReplace
            );

            if (cyrillicFont == null)
            {
                return false;
            }

            if (CyrillicPlusBasePlugin.cookedFonts == null)
            {
                CyrillicPlusBasePlugin.cookedFonts = new Dictionary<string, TMP_FontAsset>();
            }

            CyrillicPlusBasePlugin.cookedFonts[fontKey] = cyrillicFont;

            if (fontTweakFile != null)
            {
                if (CyrillicPlusBasePlugin.fontTweakFile == null)
                {
                    CyrillicPlusBasePlugin.fontTweakFile = new FontTweakFile();
                }
                CyrillicPlusBasePlugin.fontTweakFile.Merge(fontTweakFile, fontKey);
            }

            FireFontLoaded(fontKey, fontToReplace, cyrillicFont);
            if (fontToReplace != null)
            {
                CyrillicPlusBasePlugin.InvalidateFontCache();
            }
            return true;
        }
        public static Texture2D CreateGlyphTexture(TMP_FontAsset font, char character, bool includePadding = true, bool applySdfCoverage = true)
        {
            return CreateGlyphTexture(font, (uint)character, includePadding, applySdfCoverage);
        }

        public static Texture2D CreateGlyphTexture(TMP_FontAsset font, uint unicode, bool includePadding = true, bool applySdfCoverage = true)
        {
            if (font == null)
            {
                return null;
            }

            TMP_Character ch = FindGlyphCharacter(font, unicode);
            if (ch == null || ch.glyph == null)
            {
                return null;
            }

            Glyph glyph = ch.glyph;
            GlyphRect gr = glyph.glyphRect;
            if (gr.width <= 0 || gr.height <= 0)
            {
                return null;
            }

            Texture2D atlas = GetTargetAtlas(font, glyph);
            if (atlas == null)
            {
                return null;
            }

            int pad = includePadding ? Mathf.Max(0, font.atlasPadding) : 0;
            int x0 = gr.x - pad;
            int y0 = gr.y - pad;
            int w = gr.width + pad * 2;
            int h = gr.height + pad * 2;

            int cx0 = Mathf.Max(0, x0);
            int cy0 = Mathf.Max(0, y0);
            int cx1 = Mathf.Min(atlas.width, x0 + w);
            int cy1 = Mathf.Min(atlas.height, y0 + h);
            if (cx1 <= cx0 || cy1 <= cy0)
            {
                return null;
            }

            Color[] src;
            if (!TryReadAtlasSubRegion(atlas, cx0, cy0, cx1 - cx0, cy1 - cy0, out src))
            {
                return null;
            }

            bool sdf = applySdfCoverage && IsSdfFontAsset(font);
            bool useRed = atlas.format == TextureFormat.R8 ||
                          atlas.format == TextureFormat.R16 ||
                          atlas.format == TextureFormat.RHalf;
            bool useAlpha = atlas.format == TextureFormat.Alpha8;

            Color32[] dst = new Color32[w * h];
            int srcW = cx1 - cx0;
            float sdfK = Mathf.Max(1, pad) * 2f;

            for (int yy = cy0; yy < cy1; yy++)
            {
                for (int xx = cx0; xx < cx1; xx++)
                {
                    Color p = src[(yy - cy0) * srcW + (xx - cx0)];
                    float v = useAlpha ? p.a : (useRed ? p.r : p.a);
                    float coverage = sdf ? Mathf.Clamp01((v - 0.5f) * sdfK + 0.5f) : v;
                    byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(coverage) * 255f);
                    dst[(yy - y0) * w + (xx - x0)] = new Color32(255, 255, 255, a);
                }
            }

            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.SetPixels32(dst);
            tex.Apply(false, false);
            return tex;
        }

        public static byte[] CreateGlyphPngBytes(TMP_FontAsset font, char character, bool includePadding = true, bool applySdfCoverage = true)
        {
            return CreateGlyphPngBytes(font, (uint)character, includePadding, applySdfCoverage);
        }

        public static byte[] CreateGlyphPngBytes(TMP_FontAsset font, uint unicode, bool includePadding = true, bool applySdfCoverage = true)
        {
            Texture2D tex = CreateGlyphTexture(font, unicode, includePadding, applySdfCoverage);
            if (tex == null)
            {
                return null;
            }

            try
            {
                return ImageConversion.EncodeToPNG(tex);
            }
            finally
            {
                UnityEngine.Object.Destroy(tex);
            }
        }

        private static TMP_Character FindGlyphCharacter(TMP_FontAsset font, uint unicode)
        {
            TMP_Character found;
            if (font.characterLookupTable != null && font.characterLookupTable.TryGetValue(unicode, out found))
            {
                return found;
            }

            if (font.characterTable != null)
            {
                for (int i = 0; i < font.characterTable.Count; i++)
                {
                    if (font.characterTable[i] != null && font.characterTable[i].unicode == unicode)
                    {
                        return font.characterTable[i];
                    }
                }
            }

            return null;
        }

        internal static void SetAtlasPages(TMP_FontAsset font, Texture2D[] pages)
        {
            if (font == null || pages == null)
            {
                return;
            }

            font.atlasTextures = pages;

            Texture2D first = null;
            for (int i = 0; i < pages.Length; i++)
            {
                if (pages[i] != null)
                {
                    first = pages[i];
                    break;
                }
            }

            if (first != null)
            {
                try
                {
                    FieldInfo cached = typeof(TMP_FontAsset).GetField
                    (
                        "m_AtlasTexture",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic
                    );
                    if (cached != null)
                    {
                        cached.SetValue(font, first);
                    }
                }
                catch
                {
                }
            }
        }

        private static bool IsSdfFontAsset(TMP_FontAsset font)
        {
            try
            {
                object mode = font.atlasRenderMode;
                if (mode != null && mode.ToString().IndexOf("SDF", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }
            catch
            {
            }

            try
            {
                Material mat = font.material;
                if (mat != null && mat.shader != null &&
                    mat.shader.name.IndexOf("Distance Field", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }
            catch
            {
            }

            return false;
        }

        public static Texture2D GetTargetAtlas(TMP_FontAsset font, Glyph glyph)
        {
            if (font == null)
            {
                return null;
            }

            if (glyph != null && font.atlasTextures != null && glyph.atlasIndex >= 0 && glyph.atlasIndex < font.atlasTextures.Length)
            {
                Texture2D page = font.atlasTextures[glyph.atlasIndex];
                if (page != null)
                {
                    return page;
                }
            }

            return GetAtlasFirstPage(font);
        }

        public static Texture2D GetAtlasFirstPage(TMP_FontAsset font)
        {
            if (font == null)
            {
                return null;
            }

            Texture2D[] pages = font.atlasTextures;
            if (pages != null)
            {
                for (int i = 0; i < pages.Length; i++)
                {
                    if (pages[i] != null)
                    {
                        return pages[i];
                    }
                }
            }
            return font.atlasTexture;
        }

        private static bool TryReadAtlasSubRegion(
            Texture2D atlas,
            int x,
            int y,
            int w,
            int h,
            out Color[] pixels)
        {
            pixels = null;
            bool wasReadable = atlas.isReadable;
            Texture2D readable = CyrillicPlusBasePlugin.MakeReadableTextureCopy(atlas, atlas.filterMode);
            if (readable == null || !readable.isReadable)
            {
                return false;
            }

            try
            {
                pixels = readable.GetPixels(x, y, w, h);
                return true;
            }
            catch (Exception ex)
            {
                CyrillicPlusBasePlugin.Log.LogWarning("Could not read glyph region from atlas '" + atlas.name + "': " + ex.Message);
                return false;
            }
            finally
            {
                if (!wasReadable && !ReferenceEquals(readable, atlas))
                {
                    UnityEngine.Object.Destroy(readable);
                }
            }
        }
    }
}