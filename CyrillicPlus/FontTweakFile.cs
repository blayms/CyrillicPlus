using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine.TextCore;

namespace CyrillicPlus
{
    [Serializable]
    public sealed class FontTweakFile
    {
        public List<FontTweakOptions> options = new List<FontTweakOptions>();

        /// <summary>Finds the tweak block of a font, or null</summary>
        public FontTweakOptions FindFont(string fontName)
        {
            if (options == null || fontName == null)
            {
                return null;
            }
            for (int i = 0; i < options.Count; i++)
            {
                if (options[i] != null && options[i].fontName == fontName)
                {
                    return options[i];
                }
            }
            return null;
        }

        /// <summary>Finds the tweak block of a font, creating it when missing</summary>
        public FontTweakOptions GetOrAddFont(string fontName)
        {
            if (options == null)
            {
                options = new List<FontTweakOptions>();
            }
            FontTweakOptions found = FindFont(fontName);
            if (found != null)
            {
                if (found.glyphsToTweak == null)
                {
                    found.glyphsToTweak = new List<NewGlyphData>();
                }
                return found;
            }
            found = new FontTweakOptions
            {
                fontName = fontName,
                glyphsToTweak = new List<NewGlyphData>()
            };
            options.Add(found);
            return found;
        }

        public bool RemoveFont(string fontName)
        {
            if (options == null)
            {
                return false;
            }
            return options.RemoveAll((o) =>
            {
                return o == null || o.fontName == fontName;
            }) > 0;
        }

        public int CountGlyphs()
        {
            int total = 0;
            if (options == null)
            {
                return 0;
            }
            for (int i = 0; i < options.Count; i++)
            {
                if (options[i] != null && options[i].glyphsToTweak != null)
                {
                    total += options[i].glyphsToTweak.Count;
                }
            }
            return total;
        }

        /// <summary>
        /// Deletes broken entries (null blocks, entries without metrics or with an invalid unicode)
        /// </summary>
        public void RemoveBrokenEntries()
        {
            if (options == null)
            {
                options = new List<FontTweakOptions>();
                return;
            }

            options.RemoveAll((o) =>
            {
                return o == null || string.IsNullOrEmpty(o.fontName);
            });
            for (int i = 0; i < options.Count; i++)
            {
                if (options[i].glyphsToTweak == null)
                {
                    options[i].glyphsToTweak = new List<NewGlyphData>();
                    continue;
                }
                options[i].glyphsToTweak.RemoveAll((g) =>
                {
                    uint u;
                    return g == null || g.glyph == null || !g.TryGetUnicode(out u);
                });
            }
        }

        /// <summary>Removes font blocks that have no glyphs left</summary>
        public void RemoveEmptyEntries()
        {
            if (options == null)
            {
                return;
            }
            options.RemoveAll((o) =>
            {
                return o == null || o.glyphsToTweak == null || o.glyphsToTweak.Count == 0;
            });
        }

        /// <summary>
        /// Copies glyph entries of <paramref name="other"/> into this file. Existing entries (same font + unicode) are overwritten.
        /// When <paramref name="onlyFontName"/> is set, only that font is merged
        /// </summary>
        public void Merge(FontTweakFile other, string onlyFontName = null)
        {
            if (other == null || other.options == null)
            {
                return;
            }
            if (options == null)
            {
                options = new List<FontTweakOptions>();
            }

            for (int i = 0; i < other.options.Count; i++)
            {
                FontTweakOptions src = other.options[i];
                if (src == null || src.glyphsToTweak == null || string.IsNullOrEmpty(src.fontName))
                {
                    continue;
                }
                if (onlyFontName != null && src.fontName != onlyFontName)
                {
                    continue;
                }

                FontTweakOptions dst = GetOrAddFont(src.fontName);
                for (int j = 0; j < src.glyphsToTweak.Count; j++)
                {
                    NewGlyphData g = src.glyphsToTweak[j];
                    uint unicode;
                    if (g == null || g.glyph == null || !g.TryGetUnicode(out unicode))
                    {
                        continue;
                    }

                    uint glyphIndex;
                    if (!uint.TryParse
                    (
                        g.glyphIndex,
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out glyphIndex
                    ))
                    {
                        glyphIndex = 0;
                    }

                    NewGlyphData dstData = dst.SetGlyph(unicode, glyphIndex, g.glyph.metrics);

                    if (g.additionalSolidPixels != null && g.additionalSolidPixels.Length > 0)
                    {
                        dstData.additionalSolidPixels = (byte[])g.additionalSolidPixels.Clone();
                    }
                    else
                    {
                        dstData.additionalSolidPixels = null;
                    }
                }
            }
        }
    }

    [Serializable]
    public sealed class NewGlyphData
    {
        public Glyph glyph;
        public string unicode;
        public string glyphIndex;
        public byte[] additionalSolidPixels; // Hardcodded to fix "ё" char

        public bool TryGetUnicode(out uint value)
        {
            return uint.TryParse
            (
                unicode,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out value
            );
        }
    }

    [Serializable]
    public sealed class FontTweakOptions
    {
        public string fontName;
        public List<NewGlyphData> glyphsToTweak = new List<NewGlyphData>();

        public NewGlyphData FindGlyph(uint unicode)
        {
            if (glyphsToTweak == null)
            {
                return null;
            }
            for (int i = 0; i < glyphsToTweak.Count; i++)
            {
                uint u;
                if (glyphsToTweak[i] != null && glyphsToTweak[i].TryGetUnicode(out u) && u == unicode)
                {
                    return glyphsToTweak[i];
                }
            }
            return null;
        }

        public NewGlyphData SetGlyph(uint unicode, uint glyphIndex, GlyphMetrics metrics)
        {
            if (glyphsToTweak == null)
            {
                glyphsToTweak = new List<NewGlyphData>();
            }
            NewGlyphData data = FindGlyph(unicode);
            if (data == null)
            {
                data = new NewGlyphData
                {
                    unicode = unicode.ToString(CultureInfo.InvariantCulture)
                };
                glyphsToTweak.Add(data);
            }
            data.glyphIndex = glyphIndex.ToString(CultureInfo.InvariantCulture);
            if (data.glyph == null)
            {
                data.glyph = new Glyph();
            }
            data.glyph.metrics = metrics;
            return data;
        }

        public bool RemoveGlyph(uint unicode)
        {
            if (glyphsToTweak == null)
            {
                return false;
            }
            return glyphsToTweak.RemoveAll((g) =>
            {
                uint u;
                return g != null && g.TryGetUnicode(out u) && u == unicode;
            }) > 0;
        }
    }
}