using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore;

namespace CyrillicPlus
{
    [BepInPlugin(ModInfo.ID, ModInfo.Name, ModInfo.Version)]
    internal sealed class CyrillicPlusBasePlugin : BaseUnityPlugin
    {
        public static CyrillicPlusBasePlugin Instance;
        public static ManualLogSource Log { get; private set; }
        public static Dictionary<string, TMP_FontAsset> originalFonts;
        public static Dictionary<string, TMP_FontAsset> cookedFonts;
        public static FontTweakFile fontTweakFile;
        public static bool DebugMode { get; private set; }
        internal static readonly Dictionary<string, Dictionary<uint, GlyphMetrics>> bakedMetrics = new Dictionary<string, Dictionary<uint, GlyphMetrics>>();
        internal static readonly Dictionary<string, Dictionary<uint, GlyphMetrics>> defaultMetrics = new Dictionary<string, Dictionary<uint, GlyphMetrics>>();
        private static readonly Dictionary<string, Dictionary<uint, Dictionary<long, Color>>> _originalPixels = new Dictionary<string, Dictionary<uint, Dictionary<long, Color>>>();
        private static readonly Dictionary<int, TMP_FontAsset> _fontInstanceCache = new Dictionary<int, TMP_FontAsset>();
        private static int _lastCookedFontsCount = -1;
        internal static readonly HashSet<string> standaloneFonts = new HashSet<string>();
        internal static readonly Dictionary<string, string> fontAliases = new Dictionary<string, string>();

        private static readonly Dictionary<string, bool> initializationData = new Dictionary<string, bool>
        {
            ["Logo"] = false,
            ["ClassicLauncher"] = false,
            ["Warnings"] = false,
            ["MainMenu"] = false,
        };

        private static readonly Dictionary<string, int> ogGlyphTweakingOffsets = new Dictionary<string, int>
        {
            [$"{ModInfo.Namespace}.Embeds.Font.ComicSans"] = -1,
            [$"{ModInfo.Namespace}.Embeds.Font.ComicSansBold"] = -1,
            [$"{ModInfo.Namespace}.Embeds.Font.LiberationSans"] = 0,
            [$"{ModInfo.Namespace}.Embeds.Font.SansSerif"] = 0,
        };

        private void Awake()
        {
            Harmony harmony = new Harmony(ModInfo.ID);
            harmony.PatchAll();
            Instance = this;

            Log = new ManualLogSource(" " + ModInfo.Name);  // It works so weird
            BepInEx.Logging.Logger.Sources.Add(Log);

            EmbedManager.LoadCategoryUnderType<byte[]>("Font");
            EmbedManager.LoadCategoryUnderType<string>("String");

            LoadFontsFromEmbeds();

            Traverse.Create(TMP_Settings.instance).Field("m_warningsDisabled").SetValue(true);
            fontTweakFile = CyrillicAPI.ParseTweakFile(EmbedManager.Get<string>("FontTweakFile")) ?? new FontTweakFile();

            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "--tbbcyrp-debug") != -1)
            {
                Log.LogMessage("Debug mode on! Press F8 to open a glyph editor!");
                DebugMode = true;
                base.gameObject.AddComponent<GlyphTweakEditor>();
            }
            initializationData["ClassicLauncher"] = true;
            SceneManager.sceneLoaded += TryPartialInitialization;
        }

        private void Start()
        {
            Initialize();
            UpdateAllTextComponents();
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= TryPartialInitialization;
            CyrillicAPI.ReleaseTempFontStreams();
        }

        private static void LoadFontsFromEmbeds()
        {
            string[] fontKeys = { "ComicSans", "ComicSansBold", "LiberationSans", "SansSerif" };

            Dictionary<string, byte[]> bytesByName = new Dictionary<string, byte[]>(fontKeys.Length);
            for (int i = 0; i < fontKeys.Length; i++)
            {
                byte[] fontBytes = EmbedManager.Get<byte[]>(fontKeys[i]);
                if (fontBytes == null)
                {
                    continue;
                }
                bytesByName[$"{ModInfo.Namespace}.Embeds.Font.{fontKeys[i]}"] = fontBytes;
            }

            CyrillicAPI.BatchCreateFontFromBytes(bytesByName);
        }

        private void TryPartialInitialization(Scene scene, LoadSceneMode loadSceneMode)
        {
            if (initializationData.ContainsKey(scene.name))
            {
                if (!initializationData[scene.name])
                {
                    Initialize();
                    UpdateAllTextComponents();
                    initializationData[scene.name] = true;

                    if (initializationData.Values.All((initialized) =>
                    {
                        return initialized;
                    }))
                    {
                        CyrillicAPI.ReleaseTempFontStreams();
                    }
                }
            }
        }

        internal static bool FontNameSupportsGlyphTweaking(string fontName)
        {
            if (string.IsNullOrEmpty(fontName))
            {
                return false;
            }
            return !fontName.Contains("SDF") || standaloneFonts.Contains(fontName);
        }

        public static void UpdateAllTextComponents()
        {
            TMP_Text[] texts = Resources.FindObjectsOfTypeAll<TMP_Text>();
            for (int i = 0; i < texts.Length; i++)
            {
                ProccessComponent(texts[i]);
            }
        }

        internal static void RefreshTextsOfFont(TMP_FontAsset font)
        {
            if (font == null)
            {
                return;
            }
            TMP_Text[] texts = Resources.FindObjectsOfTypeAll<TMP_Text>();
            for (int i = 0; i < texts.Length; i++)
            {
                TMP_Text text = texts[i];
                if (text != null && text.isActiveAndEnabled && text.font == font)
                {
                    text.ForceMeshUpdate();
                }
            }
        }

        internal static void RefreshAllCookedTexts()
        {
            if (cookedFonts == null)
            {
                return;
            }

            HashSet<TMP_FontAsset> set = new HashSet<TMP_FontAsset>(cookedFonts.Values);
            TMP_Text[] texts = Resources.FindObjectsOfTypeAll<TMP_Text>();
            for (int i = 0; i < texts.Length; i++)
            {
                TMP_Text text = texts[i];
                if (text == null || text.font == null || !set.Contains(text.font))
                {
                    continue;
                }

                Texture2D atlas = CyrillicAPI.GetAtlasFirstPage(text.font);
                if (atlas != null && text.fontSharedMaterial != null && text.fontSharedMaterial.HasProperty(ShaderUtilities.ID_MainTex))
                {
                    text.fontSharedMaterial.SetTexture(ShaderUtilities.ID_MainTex, atlas);
                }

                if (text.isActiveAndEnabled)
                {
                    text.ForceMeshUpdate(true, true);
                }
                else
                {
                    text.SetAllDirty();
                }
            }
        }
        private static void FixBoldVariants(Dictionary<string, TMP_FontAsset> fonts)
        {
            if (fonts == null)
            {
                return;
            }

            Dictionary<string, TMP_FontAsset> byName = new Dictionary<string, TMP_FontAsset>(System.StringComparer.OrdinalIgnoreCase);

            foreach (KeyValuePair<string, TMP_FontAsset> kvp in fonts)
            {
                if (kvp.Value != null)
                {
                    byName[kvp.Key] = kvp.Value;
                }
            }

            foreach (KeyValuePair<string, TMP_FontAsset> kvp in fonts)
            {
                if (kvp.Value == null)
                {
                    continue;
                }

                string boldName = kvp.Key;

                if (!boldName.Contains("_Bold"))
                {
                    continue;
                }

                string regularName = Regex.Replace(boldName, "_Bold", "", RegexOptions.IgnoreCase);

                if (byName.TryGetValue(regularName, out TMP_FontAsset regular) && regular != null)
                {
                    regular.fontWeightTable[7].regularTypeface = kvp.Value;
                }
            }
        }

        private static void MatchAllGlyphs()
        {
            if (cookedFonts == null || originalFonts == null)
            {
                return;
            }

            List<KeyValuePair<string, TMP_FontAsset>> snapshot = cookedFonts.ToList();
            for (int i = 0; i < snapshot.Count; i++)
            {
                string key = snapshot[i].Key;
                TMP_FontAsset cookedFont = snapshot[i].Value;

                if (standaloneFonts.Contains(key))
                {
                    continue;
                }

                if (originalFonts.TryGetValue(key, out TMP_FontAsset originalFont))
                {
                    MatchGlyphsForFont(key, cookedFont, originalFont);
                }
            }
        }

        private static Dictionary<uint, GlyphMetrics> SnapshotMetrics(TMP_FontAsset font)
        {
            Dictionary<uint, GlyphMetrics> snapshot = new Dictionary<uint, GlyphMetrics>();
            if (font == null || font.characterTable == null)
            {
                return snapshot;
            }

            for (int i = 0; i < font.characterTable.Count; i++)
            {
                TMP_Character character = font.characterTable[i];
                if (character != null && character.glyph != null && !snapshot.ContainsKey(character.unicode))
                {
                    snapshot.Add(character.unicode, character.glyph.metrics);
                }
            }
            return snapshot;
        }

        internal static void MatchGlyphsForFont
        (
            string ogName,
            TMP_FontAsset cookedFont,
            TMP_FontAsset originalFont,
            FontTweakFile overrideFontTweakFile = null
        )
        {
            if (!FontNameSupportsGlyphTweaking(ogName))
            {
                return;
            }
            if (cookedFont == null)
            {
                return;
            }

            FontTweakFile ftf = overrideFontTweakFile ?? fontTweakFile;
            FontTweakOptions fontTweak = ftf != null ? ftf.FindFont(ogName) : null;

            if (!bakedMetrics.TryGetValue(ogName, out Dictionary<uint, GlyphMetrics> baked))
            {
                baked = SnapshotMetrics(cookedFont);
                bakedMetrics[ogName] = baked;
            }

            Dictionary<uint, GlyphMetrics> ogByUnicode = new Dictionary<uint, GlyphMetrics>();
            if (originalFont != null && originalFont.characterTable != null)
            {
                for (int i = 0; i < originalFont.characterTable.Count; i++)
                {
                    TMP_Character c = originalFont.characterTable[i];
                    if (c != null && c.glyph != null && !ogByUnicode.ContainsKey(c.unicode))
                    {
                        ogByUnicode.Add(c.unicode, c.glyph.metrics);
                    }
                }
            }

            Dictionary<uint, NewGlyphData> tweaks = new Dictionary<uint, NewGlyphData>();
            if (fontTweak != null && fontTweak.glyphsToTweak != null)
            {
                for (int i = 0; i < fontTweak.glyphsToTweak.Count; i++)
                {
                    NewGlyphData data = fontTweak.glyphsToTweak[i];
                    if (data != null && data.glyph != null && data.TryGetUnicode(out uint unicode))
                    {
                        tweaks[unicode] = data;
                    }
                }
            }

            Dictionary<uint, GlyphMetrics> defaults = new Dictionary<uint, GlyphMetrics>();
            bool atlasDirty = false;

            for (int i = 0; i < cookedFont.characterTable.Count; i++)
            {
                TMP_Character character = cookedFont.characterTable[i];
                if (character == null || character.glyph == null)
                {
                    continue;
                }

                Glyph glyph = character.glyph;

                GlyphMetrics metrics;
                if (!baked.TryGetValue(character.unicode, out metrics))
                {
                    metrics = glyph.metrics;
                }

                if (ogByUnicode.TryGetValue(character.unicode, out GlyphMetrics found))
                {
                    metrics = found;
                }

                defaults[character.unicode] = metrics;

                if (tweaks.TryGetValue(character.unicode, out NewGlyphData tweakData))
                {
                    metrics = tweakData.glyph.metrics;

                    if (tweakData.additionalSolidPixels != null && tweakData.additionalSolidPixels.Length > 0)
                    {
                        if (ApplyPixelMods
                        (
                            ogName,
                            cookedFont,
                            character.unicode,
                            glyph,
                            tweakData.additionalSolidPixels
                        ))
                        {
                            atlasDirty = true;
                        }
                    }
                    else
                    {
                        if (RevertPixelMods(ogName, cookedFont, character.unicode))
                        {
                            atlasDirty = true;
                        }
                    }
                }
                else
                {
                    if (RevertPixelMods(ogName, cookedFont, character.unicode))
                    {
                        atlasDirty = true;
                    }
                }

                glyph.metrics = metrics;
            }

            if (atlasDirty)
            {
                if (cookedFont.atlasTextures != null)
                {
                    for (int i = 0; i < cookedFont.atlasTextures.Length; i++)
                    {
                        Texture2D page = cookedFont.atlasTextures[i];
                        if (page != null && page.isReadable)
                        {
                            page.Apply(false, false);
                        }
                    }
                }
                if (cookedFont.atlasTexture != null && cookedFont.atlasTexture.isReadable)
                {
                    cookedFont.atlasTexture.Apply(false, false);
                }
            }

            if (originalFont != null)
            {
                cookedFont.faceInfo = originalFont.faceInfo;
            }
            defaultMetrics[ogName] = defaults;
        }

        private static bool ApplyPixelMods
        (
            string fontName,
            TMP_FontAsset font,
            uint unicode,
            Glyph glyph,
            byte[] mods
        )
        {
            if (mods == null || mods.Length < 3 || font == null || glyph == null)
            {
                return false;
            }

            Texture2D tex = CyrillicAPI.GetTargetAtlas(font, glyph);
            if (tex == null)
            {
                return false;
            }

            int targetIndex = 0;
            if (font.atlasTextures != null && font.atlasTextures.Length > 0)
            {
                targetIndex = (glyph.atlasIndex >= 0 && glyph.atlasIndex < font.atlasTextures.Length) ? glyph.atlasIndex : 0;
            }

            if (!tex.isReadable)
            {
                Texture2D readable = MakeReadableTextureCopy(tex, tex.filterMode);
                if (readable == null || !readable.isReadable)
                {
                    return false;
                }

                readable.hideFlags = HideFlags.DontSave | HideFlags.DontUnloadUnusedAsset;

                if (font.atlasTextures != null && font.atlasTextures.Length > 0)
                {
                    Texture2D[] pages = (Texture2D[])font.atlasTextures.Clone();
                    pages[targetIndex] = readable;
                    CyrillicAPI.SetAtlasPages(font, pages);
                }
                else
                {
                    CyrillicAPI.SetAtlasPages(font, new[] { readable });
                }

                if (font.material != null && font.material.HasProperty(ShaderUtilities.ID_MainTex))
                {
                    Texture mainTex = font.material.GetTexture(ShaderUtilities.ID_MainTex);
                    if (mainTex == tex || mainTex == null || targetIndex == 0)
                    {
                        font.material.SetTexture(ShaderUtilities.ID_MainTex, readable);
                    }
                }

                tex = readable;
            }

            if (!_originalPixels.TryGetValue(fontName, out Dictionary<uint, Dictionary<long, Color>> fontBackup))
            {
                fontBackup = new Dictionary<uint, Dictionary<long, Color>>();
                _originalPixels[fontName] = fontBackup;
            }

            if (!fontBackup.TryGetValue(unicode, out Dictionary<long, Color> backups))
            {
                backups = new Dictionary<long, Color>();
                fontBackup[unicode] = backups;
            }

            GlyphRect gr = glyph.glyphRect;
            bool dirty = false;

            HashSet<long> wantedKeys = new HashSet<long>();
            for (int i = 0; i < mods.Length - 2; i += 3)
            {
                if (mods[i] < gr.width && mods[i + 1] < gr.height)
                {
                    wantedKeys.Add(((long)(gr.x + mods[i]) << 32) | (uint)(gr.y + mods[i + 1]));
                }
            }

            List<long> staleKeys = null;
            foreach (KeyValuePair<long, Color> backup in backups)
            {
                if (!wantedKeys.Contains(backup.Key))
                {
                    if (staleKeys == null)
                    {
                        staleKeys = new List<long>();
                    }
                    staleKeys.Add(backup.Key);
                }
            }

            if (staleKeys != null)
            {
                for (int i = 0; i < staleKeys.Count; i++)
                {
                    int staleX = (int)(staleKeys[i] >> 32);
                    int staleY = (int)(staleKeys[i] & 0xFFFFFFFF);
                    tex.SetPixel(staleX, staleY, backups[staleKeys[i]]);
                    backups.Remove(staleKeys[i]);
                }
                dirty = true;
            }

            for (int i = 0; i < mods.Length - 2; i += 3)
            {
                int x = mods[i];
                int y = mods[i + 1];
                byte mode = mods[i + 2];

                if (x >= gr.width || y >= gr.height)
                {
                    continue;
                }

                int texX = gr.x + x;
                int texY = gr.y + y;

                long key = ((long)texX << 32) | (uint)texY;

                if (!backups.ContainsKey(key))
                {
                    backups[key] = tex.GetPixel(texX, texY);
                }

                tex.SetPixel(texX, texY, mode == 1 ? Color.white : Color.clear);
                dirty = true;
            }

            if (dirty)
            {
                tex.Apply(false, false);

                if (font.material != null && font.material.HasProperty(ShaderUtilities.ID_MainTex))
                {
                    if (targetIndex == 0 || font.material.GetTexture(ShaderUtilities.ID_MainTex) == null)
                    {
                        font.material.SetTexture(ShaderUtilities.ID_MainTex, tex);
                    }
                }
            }

            return dirty;
        }

        private static bool RevertPixelMods(string fontName, TMP_FontAsset font, uint unicode)
        {
            if (!_originalPixels.TryGetValue(fontName, out Dictionary<uint, Dictionary<long, Color>> fontBackup))
            {
                return false;
            }
            if (!fontBackup.TryGetValue(unicode, out Dictionary<long, Color> backups) || backups.Count == 0)
            {
                return false;
            }

            Texture2D tex = font != null ? CyrillicAPI.GetAtlasFirstPage(font) : null;
            if (font != null && font.characterTable != null)
            {
                for (int i = 0; i < font.characterTable.Count; i++)
                {
                    TMP_Character ch = font.characterTable[i];
                    if (ch != null && ch.unicode == unicode && ch.glyph != null)
                    {
                        tex = CyrillicAPI.GetTargetAtlas(font, ch.glyph);
                        break;
                    }
                }
            }

            if (tex == null || !tex.isReadable)
            {
                return false;
            }

            foreach (KeyValuePair<long, Color> kvp in backups)
            {
                int texX = (int)(kvp.Key >> 32);
                int texY = (int)(kvp.Key & 0xFFFFFFFF);
                tex.SetPixel(texX, texY, kvp.Value);
            }

            tex.Apply(false, false);
            backups.Clear();
            return true;
        }

        internal static bool TryGetDefaultMetrics(string fontName, uint unicode, out GlyphMetrics metrics)
        {
            metrics = default;
            if (string.IsNullOrEmpty(fontName))
            {
                return false;
            }
            if (fontAliases.TryGetValue(fontName, out string aliasTarget))
            {
                fontName = aliasTarget;
            }

            Dictionary<uint, GlyphMetrics> dict;
            GlyphMetrics found;

            if (defaultMetrics.TryGetValue(fontName, out dict) && dict.TryGetValue(unicode, out found))
            {
                metrics = found;
                return true;
            }
            if (bakedMetrics.TryGetValue(fontName, out dict) && dict.TryGetValue(unicode, out found))
            {
                metrics = found;
                return true;
            }
            if (originalFonts != null && originalFonts.TryGetValue(fontName, out TMP_FontAsset original) && original != null && original.characterTable != null)
            {
                for (int i = 0; i < original.characterTable.Count; i++)
                {
                    TMP_Character c = original.characterTable[i];
                    if (c != null && c.unicode == unicode && c.glyph != null)
                    {
                        metrics = c.glyph.metrics;
                        return true;
                    }
                }
            }
            return false;
        }

        internal static bool ApplyTweakFileToFont(string fontName, FontTweakFile file)
        {
            if (cookedFonts == null || string.IsNullOrEmpty(fontName))
            {
                return false;
            }
            if (fontAliases.TryGetValue(fontName, out string aliasTarget))
            {
                fontName = aliasTarget;
            }
            if (!FontNameSupportsGlyphTweaking(fontName))
            {
                return false;
            }
            if (!cookedFonts.TryGetValue(fontName, out TMP_FontAsset cooked) || cooked == null)
            {
                return false;
            }

            TMP_FontAsset original = null;
            if (!standaloneFonts.Contains(fontName))
            {
                if (originalFonts == null || !originalFonts.TryGetValue(fontName, out original) || original == null)
                {
                    return false;
                }
            }

            MatchGlyphsForFont(fontName, cooked, original, file ?? new FontTweakFile());
            return true;
        }

        internal static int ApplyTweakFileToAllFonts(FontTweakFile file)
        {
            if (cookedFonts == null)
            {
                return 0;
            }

            int count = 0;
            List<KeyValuePair<string, TMP_FontAsset>> snapshot = cookedFonts.ToList();
            for (int i = 0; i < snapshot.Count; i++)
            {
                if (fontAliases.ContainsKey(snapshot[i].Key))
                {
                    continue;
                }
                if (ApplyTweakFileToFont(snapshot[i].Key, file))
                {
                    count++;
                }
            }
            return count;
        }

        internal static bool MetricsEqual(GlyphMetrics a, GlyphMetrics b)
        {
            return Mathf.Abs(a.width - b.width) < 0.0001f
                && Mathf.Abs(a.height - b.height) < 0.0001f
                && Mathf.Abs(a.horizontalBearingX - b.horizontalBearingX) < 0.0001f
                && Mathf.Abs(a.horizontalBearingY - b.horizontalBearingY) < 0.0001f
                && Mathf.Abs(a.horizontalAdvance - b.horizontalAdvance) < 0.0001f;
        }

        public static void Initialize()
        {
            if (originalFonts == null)
            {
                originalFonts = new Dictionary<string, TMP_FontAsset>();
            }
            if (cookedFonts == null)
            {
                cookedFonts = new Dictionary<string, TMP_FontAsset>();
            }

            TMP_FontAsset[] ogFonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>().Where
            (
                (x) =>
                {
                    return !x.name.Contains("_$cyrp") && !x.name.Contains("_$cyrpTEMP");
                }
            ).ToArray();

            List<TMP_FontAsset> pending = new List<TMP_FontAsset>();
            for (int i = 0; i < ogFonts.Length; i++)
            {
                if (originalFonts.ContainsKey(ogFonts[i].name))
                {
                    continue;
                }
                originalFonts.Add(ogFonts[i].name, ogFonts[i]);
                pending.Add(ogFonts[i]);
            }

            if (pending.Count > 0)
            {
                CyrillicAPI.BatchGenerate
                (
                    pending,
                    fontTweakFile,
                    (fonts) =>
                    {
                        FixBoldVariants(cookedFonts);
                    },
                    (original) =>
                    {
                        return GetEmbedFontOfPlusFont(original.name);
                    }
                );
            }
            else
            {
                FixBoldVariants(cookedFonts);
            }
            MatchAllGlyphs();
        }

        internal static Texture2D MakeReadableTextureCopy(Texture2D source, FilterMode filterMode)
        {
            if (source == null)
            {
                return null;
            }

            if (source.isReadable)
            {
                source.filterMode = filterMode;
                return source;
            }

            RenderTexture rt = RenderTexture.GetTemporary(
                source.width,
                source.height,
                0,
                RenderTextureFormat.ARGB32,
                RenderTextureReadWrite.Linear);
            RenderTexture previous = RenderTexture.active;

            try
            {
                Graphics.Blit(source, rt);
                RenderTexture.active = rt;

                Texture2D readable = new Texture2D
                (
                    source.width,
                    source.height,
                    TextureFormat.RGBA32,
                    false,
                    true
                )
                {
                    name = source.name + "_Readable",
                    filterMode = filterMode,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.DontSave | HideFlags.DontUnloadUnusedAsset
                };
                readable.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
                readable.Apply(false, false);
                return readable;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        internal static TMP_FontAsset BakeCyrillicFont(TMP_FontAsset from, Font overrideFont = null)
        {
            Font font = overrideFont ?? GetEmbedFontOfPlusFont(from.name);
            if (font == null)
            {
                return null;
            }

            _originalPixels.Remove(from.name);

            TMP_FontAsset result = UnityEngine.Object.Instantiate(from);
            result.name = $"{from.name}{CyrillicAPI.FontSuffix}";
            result.atlasPopulationMode = AtlasPopulationMode.Dynamic;
            result.hideFlags = HideFlags.DontSave | HideFlags.DontUnloadUnusedAsset;
            try
            {
                result.isMultiAtlasTexturesEnabled = true;
            }
            catch
            {
            }

            string characters = Constants.AllComicSansSymbols;
            HashSet<char> seen = new HashSet<char>();
            StringBuilder newCharsBuilder = new StringBuilder();
            foreach (char c in characters)
            {
                if (!from.HasCharacter(c) && seen.Add(c))
                {
                    newCharsBuilder.Append(c);
                }
            }

            string remaining = newCharsBuilder.ToString();
            List<TMP_FontAsset> temps = new List<TMP_FontAsset>();
            int safety = 0;
            while (!string.IsNullOrEmpty(remaining) && safety++ < 16)
            {
                TMP_FontAsset temp = TMP_FontAsset.CreateFontAsset
                (
                    font,
                    from.faceInfo.pointSize,
                    from.atlasPadding,
                    FixedGlyphRenderMode(from.atlasRenderMode),
                    from.atlasWidth,
                    from.atlasHeight,
                    AtlasPopulationMode.Dynamic,
                    false
                );
                if (temp == null)
                {
                    break;
                }
                temp.name = $"{from.name}_$cyrpTEMP{temps.Count}";

                string missing = "";
                try
                {
                    temp.TryAddCharacters(remaining, out missing, false);
                }
                catch (Exception e)
                {
                    Log.LogWarning($"Failed to bake Cyrillic batch for {from.name}: {e}");
                    DestroyTempFont(temp);
                    break;
                }

                if (temp.characterTable.Count == 0)
                {
                    DestroyTempFont(temp);
                    break;
                }

                if (temp.atlasTexture != null)
                {
                    temp.atlasTexture.Apply(false, false);
                }

                MatchGlyphsForFont(from.name, temp, from);
                bakedMetrics.Remove(from.name);

                temps.Add(temp);
                remaining = missing;
            }

            if (!string.IsNullOrEmpty(remaining) && DebugMode)
            {
                Log.LogWarning($"{from.name}: {remaining.Length} characters were skipped");
            }

            try
            {
                FilterMode filter = from.atlasTexture != null ? from.atlasTexture.filterMode : FilterMode.Bilinear;
                Texture2D oldFirstAtlas = from.atlasTexture;

                List<Texture2D> pages = new List<Texture2D>();
                Texture2D[] basePages = result.atlasTextures ?? new Texture2D[0];
                for (int i = 0; i < basePages.Length; i++)
                {
                    Texture2D page = MakeReadableTextureCopy(basePages[i], filter);
                    if (page != null)
                    {
                        page.hideFlags = HideFlags.DontSave | HideFlags.DontUnloadUnusedAsset;
                        pages.Add(page);
                    }
                }

                uint nextIndex = 0;
                for (int i = 0; i < result.glyphTable.Count; i++)
                {
                    Glyph g = result.glyphTable[i];
                    if (g != null && g.index >= nextIndex)
                    {
                        nextIndex = g.index + 1;
                    }
                }

                HashSet<uint> added = new HashSet<uint>();
                for (int t = 0; t < temps.Count; t++)
                {
                    TMP_FontAsset temp = temps[t];
                    Texture2D[] tempPages = temp.atlasTextures ?? new Texture2D[0];
                    int atlasOffset = pages.Count;

                    for (int i = 0; i < tempPages.Length; i++)
                    {
                        Texture2D readablePage = MakeReadableTextureCopy(tempPages[i], filter);
                        if (readablePage == null)
                        {
                            continue;
                        }
                        readablePage.hideFlags = HideFlags.DontSave | HideFlags.DontUnloadUnusedAsset;
                        pages.Add(readablePage);
                    }

                    for (int i = 0; i < temp.characterTable.Count; i++)
                    {
                        TMP_Character ch = temp.characterTable[i];
                        if (ch == null || ch.glyph == null || !added.Add(ch.unicode))
                        {
                            continue;
                        }

                        Glyph g = ch.glyph;
                        Glyph newGlyph = new Glyph
                        (
                            nextIndex++,
                            g.metrics,
                            g.glyphRect,
                            g.scale,
                            g.atlasIndex + atlasOffset
                        );
                        result.glyphTable.Add(newGlyph);
                        result.characterTable.Add(new TMP_Character(ch.unicode, newGlyph));
                    }
                }

                CyrillicAPI.SetAtlasPages(result, pages.ToArray());

                if (result.material != null && result.material.HasProperty(ShaderUtilities.ID_MainTex) && pages.Count > 0)
                {
                    Texture mainTex = result.material.GetTexture(ShaderUtilities.ID_MainTex);
                    if (mainTex == oldFirstAtlas || mainTex == null)
                    {
                        result.material.SetTexture(ShaderUtilities.ID_MainTex, pages[0]);
                    }
                }

                MethodInfo init = typeof(TMP_FontAsset).GetMethod("InitializeDictionaryLookupTables", BindingFlags.Instance | BindingFlags.NonPublic);
                if (init != null)
                {
                    init.Invoke(result, new object[] { });
                }
                else
                {
                    result.ReadFontAssetDefinition();
                }
            }
            catch (Exception e)
            {
                Log.LogWarning($"Failed to merge Cyrillic into {from.name}: {e}");
            }

            for (int i = 0; i < temps.Count; i++)
            {
                DestroyTempFont(temps[i]);
            }

            MatchGlyphsForFont(from.name, result, from);
            result.atlasPopulationMode = AtlasPopulationMode.Static;

            UpdateAllTextComponents();
            InvalidateFontCache();
            return result;
        }

        private static void DestroyTempFont(TMP_FontAsset temp)
        {
            if (temp == null)
            {
                return;
            }

            if (temp.material != null)
            {
                DestroyImmediate(temp.material);
            }
            DestroyImmediate(temp);
        }
        private static UnityEngine.TextCore.LowLevel.GlyphRenderMode FixedGlyphRenderMode(UnityEngine.TextCore.LowLevel.GlyphRenderMode of)
        {
            int num = (int)of;
            if (num == 32810)
            {
                return UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA;
            }
            return of;
        }

        public static void InvalidateFontCache()
        {
            _fontInstanceCache.Clear();
            _lastCookedFontsCount = -1;
        }

        public static void ProccessComponent(TMP_Text text)
        {
            try
            {
                if (text == null || cookedFonts == null || cookedFonts.Count == 0)
                {
                    return;
                }

                if (_lastCookedFontsCount != cookedFonts.Count)
                {
                    _fontInstanceCache.Clear();
                    _lastCookedFontsCount = cookedFonts.Count;
                }

                TMP_FontAsset currentFont = text.font;
                if (currentFont == null)
                {
                    return;
                }

                int instanceId = currentFont.GetInstanceID();

                if (!_fontInstanceCache.TryGetValue(instanceId, out TMP_FontAsset tmpFont))
                {
                    string fontName = currentFont.name;
                    if (fontName.EndsWith(CyrillicAPI.FontSuffix, StringComparison.Ordinal))
                    {
                        fontName = fontName.Substring(0, fontName.Length - CyrillicAPI.FontSuffix.Length);
                    }
                    cookedFonts.TryGetValue(fontName, out tmpFont);
                    _fontInstanceCache[instanceId] = tmpFont;
                }

                if (tmpFont != null && currentFont != tmpFont)
                {
                    text.font = tmpFont;
                }
            }
            catch
            {
            }
        }

        internal static TMP_FontAsset BakeBasicFont
        (
            string fontKey,
            Font sourceFont,
            int pointSize,
            int atlasWidth,
            int atlasHeight,
            int atlasPadding,
            UnityEngine.TextCore.LowLevel.GlyphRenderMode renderMode,
            string characters,
            FontTweakFile tweakFile,
            FaceInfo? faceInfoOverride,
            FilterMode atlasFilterMode,
            bool lockAtlasAsStatic,
            TMP_FontAsset fontToReplace = null
        )
        {
            if (string.IsNullOrEmpty(fontKey) || sourceFont == null)
            {
                return null;
            }

            TMP_FontAsset result = TMP_FontAsset.CreateFontAsset
            (
                sourceFont,
                pointSize,
                atlasPadding,
                FixedGlyphRenderMode(renderMode),
                atlasWidth,
                atlasHeight,
                AtlasPopulationMode.Dynamic,
                true
            );

            if (result == null)
            {
                return null;
            }

            result.name = fontKey + CyrillicAPI.FontSuffix;
            standaloneFonts.Add(fontKey);
            _originalPixels.Remove(fontKey);

            if (result.atlasTexture != null)
            {
                result.atlasTexture.filterMode = atlasFilterMode;
            }

            if (faceInfoOverride.HasValue)
            {
                result.faceInfo = faceInfoOverride.Value;
            }

            if (!string.IsNullOrEmpty(characters))
            {
                result.TryAddCharacters(characters);
            }

            if (result.atlasTexture != null)
            {
                result.atlasTexture.Apply(false, false);
            }

            if (result.atlasTextures != null && result.atlasTextures.Length > 0)
            {
                Texture2D[] pages = (Texture2D[])result.atlasTextures.Clone();
                for (int i = 0; i < pages.Length; i++)
                {
                    Texture2D readable = MakeReadableTextureCopy(pages[i], atlasFilterMode);
                    if (readable != null)
                    {
                        readable.hideFlags = HideFlags.DontSave | HideFlags.DontUnloadUnusedAsset;
                        pages[i] = readable;
                    }
                }
                CyrillicAPI.SetAtlasPages(result, pages);
                if (result.material != null && result.material.HasProperty(ShaderUtilities.ID_MainTex) && pages[0] != null)
                {
                    result.material.SetTexture(ShaderUtilities.ID_MainTex, pages[0]);
                }
            }

            try
            {
                result.GetType().GetMethod("InitializeDictionaryLookupTables", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(result, new object[] { });
            }
            catch
            {
            }

            Dictionary<uint, GlyphMetrics> baked = SnapshotMetrics(result);
            bakedMetrics[fontKey] = baked;
            defaultMetrics[fontKey] = new Dictionary<uint, GlyphMetrics>(baked);

            FontTweakOptions fontTweak = tweakFile != null ? tweakFile.FindFont(fontKey) : null;
            if (fontTweak != null && fontTweak.glyphsToTweak != null && result.characterTable != null)
            {
                Dictionary<uint, NewGlyphData> tweaksByUnicode = new Dictionary<uint, NewGlyphData>();
                for (int i = 0; i < fontTweak.glyphsToTweak.Count; i++)
                {
                    NewGlyphData data = fontTweak.glyphsToTweak[i];
                    if (data != null && data.glyph != null && data.TryGetUnicode(out uint unicode))
                    {
                        tweaksByUnicode[unicode] = data;
                    }
                }

                bool atlasDirty = false;
                for (int i = 0; i < result.characterTable.Count; i++)
                {
                    TMP_Character character = result.characterTable[i];
                    if (character == null || character.glyph == null)
                    {
                        continue;
                    }

                    if (tweaksByUnicode.TryGetValue(character.unicode, out NewGlyphData tweakData))
                    {
                        character.glyph.metrics = tweakData.glyph.metrics;
                        defaultMetrics[fontKey][character.unicode] = tweakData.glyph.metrics;

                        if (tweakData.additionalSolidPixels != null && tweakData.additionalSolidPixels.Length > 0)
                        {
                            if (ApplyPixelMods
                            (
                                fontKey,
                                result,
                                character.unicode,
                                character.glyph,
                                tweakData.additionalSolidPixels
                            ))
                            {
                                atlasDirty = true;
                            }
                        }
                    }
                }

                if (atlasDirty)
                {
                    if (result.atlasTextures != null)
                    {
                        for (int i = 0; i < result.atlasTextures.Length; i++)
                        {
                            Texture2D page = result.atlasTextures[i];
                            if (page != null && page.isReadable)
                            {
                                page.Apply(false, false);
                            }
                        }
                    }
                    if (result.atlasTexture != null && result.atlasTexture.isReadable)
                    {
                        result.atlasTexture.Apply(false, false);
                    }
                }
            }

            if (lockAtlasAsStatic)
            {
                result.atlasPopulationMode = AtlasPopulationMode.Static;
            }

            if (fontToReplace != null && !string.IsNullOrEmpty(fontToReplace.name))
            {
                if (cookedFonts == null)
                {
                    cookedFonts = new Dictionary<string, TMP_FontAsset>();
                }
                cookedFonts[fontToReplace.name] = result;
                if (fontToReplace.name != fontKey)
                {
                    standaloneFonts.Add(fontToReplace.name);
                    fontAliases[fontToReplace.name] = fontKey;
                }

                if (originalFonts != null && !originalFonts.ContainsKey(fontToReplace.name))
                {
                    originalFonts[fontToReplace.name] = fontToReplace;
                }
            }
            if (result != null)
            {
                InvalidateFontCache();
                UpdateAllTextComponents();
            }
            return result;
        }
        private static Font GetEmbedFontOfPlusFont(string name)
        {
            string key = null;

            if (name.Contains("LiberationSans"))
            {
                key = $"{ModInfo.Namespace}.Embeds.Font.LiberationSans";
            }
            else if (name.Contains("COMIC_"))
            {
                if (name.Contains("_Bold"))
                {
                    key = $"{ModInfo.Namespace}.Embeds.Font.ComicSansBold";
                }
                else
                {
                    key = $"{ModInfo.Namespace}.Embeds.Font.ComicSans";
                }
            }
            else if (name.Contains("SANS_SERIF_"))
            {
                key = $"{ModInfo.Namespace}.Embeds.Font.SansSerif";
            }

            return CyrillicAPI.GetFont(key);
        }
    }
}