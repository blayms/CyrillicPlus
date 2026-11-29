/* 
 * WARNING:
 * CLAUDE DID 100% OF GLYPHTWEAKEDITOR.CS
 * I HAD AN EDITOR FOR GLYPHS ON MY PC
 * I FORGOT TO BRING IT BACK TO MY NEW LAPTOP, SINCE I'M A
 * UNIVERSITY STUDENT NOW! THAT'S WHY I THOUGHT OF A BETTER
 * IDEA FOR THE GLYPH EDITOR, BUT I DON'T HAVE THAT MUCH TIME
 * TO SPEND ON SUCH A THING
 * 
 * IT IS NOT A PART OF THE ACTUAL MOD, MADE FOR DEV/MAINTAINING PURPOSES ONLY
 * THE API WAS WRITTEN BY ME, THE AI JUST DID MINOR TWEAK TO THE PROJECT SPECIFICALLY
 * FOR THE GLYPH EDITOR TO FUNCTION THE WAY IT DOES IT
 * 
 *                                                                 - BLAYMS, TBB
 */

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore;

namespace CyrillicPlus
{
    internal sealed class GlyphTweakEditor : MonoBehaviour
    {
        private enum MetricField { Width, Height, BearingX, BearingY, Advance }

        /// <summary>
        /// A glyph "baked" from the TMP atlas (Alpha8/R8, often SDF) into a plain white RGBA texture with alpha coverage,
        /// because IMGUI can't draw such atlases directly.
        /// </summary>
        private sealed class GlyphBitmap
        {
            public Texture2D tex;
            public int pad;     // extra atlas pixels around the glyph (SDF only)
            public int rectW;   // glyphRect width
            public int rectH;   // glyphRect height
        }

        private struct UndoState
        {
            public string font;
            public uint unicode;
            public GlyphMetrics metrics;
            public byte[] additionalSolidPixels;
        }

        private struct SampleTagState
        {
            public Color color;
            public float? alpha;
            public float sizeScale;
            public float voffset;
            public float cspace;
            public float? mspace;
            public bool italic;
            public bool noParse;
        }

        // ── Theme (blue accent) ───────────────────────────────────────────
        private static readonly Color Accent = new Color(0.45f, 0.70f, 1.00f, 1f);
        private static readonly Color AccentSoft = new Color(0.62f, 0.80f, 1.00f, 1f);
        private static readonly Color GoodColor = new Color(0.55f, 1.00f, 0.65f, 1f);
        private static readonly Color BadColor = new Color(1.00f, 0.55f, 0.55f, 1f);
        private static readonly Color PanelBg = new Color(0.10f, 0.11f, 0.14f, 1f);
        private static readonly Color WindowBg = new Color(0.15f, 0.16f, 0.20f, 1f);
        private static readonly Color SelectionBlue = new Color(0.25f, 0.50f, 0.95f, 0.65f);

        private static readonly Color ColBaseline = new Color(0.40f, 0.85f, 1.00f, 1f);
        private static readonly Color ColOrigin = new Color(0.62f, 0.55f, 1.00f, 1f);
        private static readonly Color ColBearingY = new Color(0.55f, 1.00f, 0.55f, 1f);
        private static readonly Color ColAdvance = new Color(1.00f, 0.55f, 0.60f, 1f);
        private static readonly Color ColBox = new Color(0.30f, 1.00f, 0.45f, 1f);
        private static readonly Color ColDefault = new Color(1f, 1f, 1f, 1f);

        private static readonly Vector2 MinWindowSize = new Vector2(720f, 540f);
        private const float GripSize = 18f;

        // ── State ─────────────────────────────────────────────────────────
        private bool _isOpen;
        private Rect _windowRect = new Rect(40, 40, 960, 800);
        private float _uiScale = 1f;

        private int _resizeCorner = -1; // 0 = top-left, 1 = top-right, 2 = bottom-left, 3 = bottom-right
        private Vector2 _resizeStartMouse;
        private Rect _resizeStartRect;

        private Vector2 _fontScroll;
        private Vector2 _paletteScroll;
        private Vector2 _rightScroll;

        private string _selectedFontName = "";
        private string _fontSearchFilter = "";
        private string _charInput = "А";
        private List<uint> _fontCodes = new List<uint>();
        private int _allCharsPage;

        private TMP_Character _currentChar;
        private GlyphMetrics _currentMetrics;
        private GlyphMetrics _defaultMetrics;
        private bool _hasDefault;

        private GlyphMetrics? _clipboardMetrics;
        private int _clipboardFontSize;

        private string _widthStr = "0";
        private string _heightStr = "0";
        private string _bearingXStr = "0";
        private string _bearingYStr = "0";
        private string _advanceStr = "0";

        private Vector2 _sampleInputScroll;
        private float _sampleInputContentH;
        private Vector2 _samplePreviewScroll;
        private float _samplePreviewH = SamplePreviewMinH;
        private const float SamplePreviewMinH = 120f;
        private const float SamplePreviewMaxH = 360f;
        private const float SamplePreviewPad = 6f;

        private int _selectedAlphabetTab;
        private readonly string[] _alphabetTabNames = { "Russian", "Ukr / By / Kaz", "South / Old Slav", "Armenian", "Other", "Tweaked", "Whole Font" };
        private static readonly List<uint> _russianCodes = CodesFromString(Constants.RussianABC);
        private static readonly List<uint> _ukrByKazCodes = CodesFromString(Constants.UkrainianABC, Constants.BelarusianABC, Constants.KazakhABC);
        private static readonly List<uint> _southOldSlavCodes = CodesFromString(Constants.SouthSlavicABC, Constants.OldSlavicABC);
        private static readonly List<uint> _armenianCodes = CodesFromString(Constants.ArmenianABC);
        private static readonly List<uint> _otherCodes = CodesFromString(Constants.OtherABC, Constants.MiscSymbols);

        private string _statusMessage = "Ready. Press F8 to toggle editor.";
        private Color _statusColor = Color.white;
        private FontTweakFile _workingFile;
        private bool _fileDirty;
        private bool _autoSync = true;
        private string _lastSavedPath = "";
        private bool _saveSessionOnly;
        private readonly HashSet<string> _sessionEdited = new HashSet<string>();

        private bool _isFileDialogOpen;
        private bool _isSaveMode;
        private bool _mergeOnLoad;
        private Rect _fileDialogRect = new Rect(200, 120, 620, 520);
        private string _currentBrowserDir;
        private string _targetFileName = "FontTweakFile.json";
        private Vector2 _browserScroll;

        private CursorLockMode _prevLockMode;
        private bool _prevCursorVisible;

        // ── Undo / redo ───────────────────────────────────────────────────
        private readonly List<UndoState> _undo = new List<UndoState>();
        private readonly List<UndoState> _redo = new List<UndoState>();
        private string _lastUndoKey;
        private float _lastUndoTime;

        // ── Confirmations ─────────────────────────────────────────────────
        private string _confirmId;
        private float _confirmTime;

        // ── Preview settings ──────────────────────────────────────────────
        private float _previewZoom = 2.0f;
        private float _sampleZoom = 1.0f;
        private bool _showBaseline = true;
        private bool _showBearings = true;
        private bool _showAdvance = true;
        private bool _showMetricBox = true;
        private bool _showDefaultGhost = true;
        private string _sampleText = "Привет, мир!\n<color=#72b4ff>Abc</color> 123";

        // ── Draw Mode State ───────────────────────────────────────────────
        private bool _isDrawMode;
        private bool _showPixelGrid;
        private bool _pixelAtlasDirty;
        private TMP_FontAsset _pixelDirtyFont;

        // ── Deferred work ─────────────────────────────────────────────────
        private readonly Queue<Action> _deferred = new Queue<Action>();
        private bool _clearFocus;
        private bool _needsRefresh;
        private TMP_FontAsset _refreshFont;

        // ── Rendering helpers ─────────────────────────────────────────────
        private readonly Dictionary<string, GlyphBitmap> _bitmapCache = new Dictionary<string, GlyphBitmap>();
        private readonly Dictionary<int, Texture2D> _readableCopies = new Dictionary<int, Texture2D>();
        private readonly Dictionary<int, Texture2D> _writableAtlases = new Dictionary<int, Texture2D>();
        private GUISkin _skin;
        private GUIStyle _windowStyle;
        private Texture2D _windowBgTex;
        private GUIStyle _legendStyle;
        private readonly List<KeyValuePair<string, Font>> _guiFonts = new List<KeyValuePair<string, Font>>();
        private int _guiFontIndex;

        // ── Lifecycle ─────────────────────────────────────────────────────
        private void Start()
        {
            EnsureWorkingFile();
            _currentBrowserDir = BepInEx.Paths.PluginPath;
            SetStatus("Config loaded at startup: " + _workingFile.CountGlyphs() + " glyph tweak(s). Press F8 to toggle editor.", Color.white);
        }

        private void OnDestroy()
        {
            ClearBitmapCache();
            ClearReadableCopies();
            ClearWritableAtlases();
            if (_windowBgTex != null)
            {
                Destroy(_windowBgTex);
                _windowBgTex = null;
            }
            if (_skin != null)
            {
                Destroy(_skin);
                _skin = null;
            }
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F8))
            {
                ToggleEditor(!_isOpen);
            }

            int pending = _deferred.Count;
            for (int i = 0; i < pending; i++)
            {
                try
                {
                    _deferred.Dequeue()();
                }
                catch (Exception ex)
                {
                    CyrillicPlusBasePlugin.Log.LogError(ex);
                }
            }

            if (_pixelAtlasDirty)
            {
                FlushPendingPixelApply();
            }

            if (_needsRefresh)
            {
                _needsRefresh = false;
                CyrillicPlusBasePlugin.RefreshTextsOfFont(_refreshFont);
            }
        }

        private void LateUpdate()
        {
            if (_isOpen)
            {
                if (Cursor.lockState != CursorLockMode.None)
                {
                    Cursor.lockState = CursorLockMode.None;
                }
                if (!Cursor.visible)
                {
                    Cursor.visible = true;
                }
            }
        }

        private void ToggleEditor(bool state)
        {
            _isOpen = state;
            if (_isOpen)
            {
                _prevLockMode = Cursor.lockState;
                _prevCursorVisible = Cursor.visible;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;

                EnsureWorkingFile();
                ClearBitmapCache();
                if (!string.IsNullOrEmpty(_selectedFontName))
                {
                    RebuildFontCodes();
                    SelectCharacter();
                }

                if (string.IsNullOrEmpty(_selectedFontName) && CyrillicPlusBasePlugin.cookedFonts != null && CyrillicPlusBasePlugin.cookedFonts.Count > 0)
                {
                    string firstFont = CyrillicPlusBasePlugin.cookedFonts.Keys.FirstOrDefault(k => IsEditableFontKey(k))
                                       ?? CyrillicPlusBasePlugin.cookedFonts.Keys.First();
                    SelectFont(firstFont);
                }
            }
            else
            {
                FlushPendingPixelApply();
                _isFileDialogOpen = false;
                _resizeCorner = -1;
                Cursor.lockState = _prevLockMode;
                Cursor.visible = _prevCursorVisible;
            }
        }

        private void Defer(Action action)
        {
            _deferred.Enqueue(action);
        }

        private void EnsureWorkingFile()
        {
            if (_workingFile == null)
            {
                _workingFile = CyrillicPlusBasePlugin.fontTweakFile ?? new FontTweakFile();
            }
            if (_workingFile.options == null)
            {
                _workingFile.options = new List<FontTweakOptions>();
            }

            CyrillicPlusBasePlugin.fontTweakFile = _workingFile;
        }

        private void ApplyTweakAndRefresh(string fontName, TMP_FontAsset targetFont, bool clearReadable = false)
        {
            CyrillicPlusBasePlugin.ApplyTweakFileToFont(fontName, _workingFile);
            CyrillicPlusBasePlugin.InvalidateFontCache();
            if (clearReadable)
            {
                ClearReadableCopies();
            }
            ClearBitmapCache();
            if (targetFont != null)
            {
                CyrillicPlusBasePlugin.RefreshTextsOfFont(targetFont);
            }
        }

        // ── Skin / styles / GUI font ──────────────────────────────────────
        private void EnsureStyles()
        {
            if (_skin == null)
            {
                _skin = Instantiate(GUI.skin);
                _skin.hideFlags = HideFlags.HideAndDontSave;

                _skin.settings.selectionColor = SelectionBlue;
                _skin.settings.cursorColor = Color.white;
                _skin.settings.cursorFlashSpeed = 1.5f;
                _skin.settings.doubleClickSelectsWord = true;

                _skin.label.richText = true;
                _skin.button.richText = true;
                _skin.toggle.richText = true;

                BuildGuiFontOptions();
                ApplyGuiFont();

                _windowStyle = null;
                _legendStyle = null;
            }

            if (_windowStyle == null)
            {
                if (_windowBgTex == null)
                {
                    _windowBgTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                    _windowBgTex.SetPixel(0, 0, WindowBg);
                    _windowBgTex.Apply();
                    _windowBgTex.hideFlags = HideFlags.HideAndDontSave;
                }

                _windowStyle = new GUIStyle(_skin.window);
                _windowStyle.normal.background = _windowBgTex;
                _windowStyle.onNormal.background = _windowBgTex;
                _windowStyle.normal.textColor = Color.white;
                _windowStyle.onNormal.textColor = Color.white;
            }

            if (_legendStyle == null)
            {
                _legendStyle = new GUIStyle(_skin.label);
                _legendStyle.fontSize = 11;
                _legendStyle.padding = new RectOffset(0, 0, 0, 0);
                _legendStyle.margin = new RectOffset(0, 0, 0, 0);
                _legendStyle.alignment = TextAnchor.MiddleLeft;
                _legendStyle.wordWrap = false;
                _legendStyle.clipping = TextClipping.Overflow;
                _legendStyle.normal.textColor = new Color(0.88f, 0.90f, 0.95f, 1f);
            }
        }

        private void BuildGuiFontOptions()
        {
            _guiFonts.Clear();

            try
            {
                string[] installed = Font.GetOSInstalledFontNames();
                string[] wanted =
                {
                    "Segoe UI", "Segoe UI Historic", "Segoe UI Symbol", "Arial Unicode MS", "Noto Sans",
                    "DejaVu Sans", "Liberation Sans", "Helvetica Neue", "Arial", "Tahoma"
                };

                List<string> picked = new List<string>();
                for (int i = 0; i < wanted.Length; i++)
                {
                    for (int j = 0; j < installed.Length; j++)
                    {
                        if (string.Equals(installed[j], wanted[i], StringComparison.OrdinalIgnoreCase))
                        {
                            picked.Add(installed[j]);
                            break;
                        }
                    }
                }

                if (picked.Count > 0)
                {
                    Font os = Font.CreateDynamicFontFromOSFont(picked.ToArray(), 14);
                    if (os != null)
                    {
                        _guiFonts.Add(new KeyValuePair<string, Font>("System", os));
                    }
                }
            }
            catch (Exception ex)
            {
                CyrillicPlusBasePlugin.Log.LogError("Could not create a system GUI font: " + ex.Message);
            }

            AddEmbeddedGuiFont("LiberationSans");
            AddEmbeddedGuiFont("SansSerif");
            AddEmbeddedGuiFont("ComicSans");

            _guiFonts.Add(new KeyValuePair<string, Font>("Unity default", null));
            _guiFontIndex = 0;
        }

        private void AddEmbeddedGuiFont(string key)
        {
            Font font = CyrillicAPI.GetFont(ModInfo.Namespace + ".Embeds.Font." + key);
            if (font != null)
            {
                _guiFonts.Add(new KeyValuePair<string, Font>(key, font));
            }
        }

        private void ApplyGuiFont()
        {
            if (_skin == null || _guiFonts.Count == 0)
            {
                return;
            }
            _guiFontIndex = Mathf.Clamp(_guiFontIndex, 0, _guiFonts.Count - 1);
            _skin.font = _guiFonts[_guiFontIndex].Value;
        }

        // ── OnGUI ─────────────────────────────────────────────────────────
        private void OnGUI()
        {
            if (!_isOpen)
            {
                return;
            }

            EnsureStyles();

            GUISkin prevSkin = GUI.skin;
            Matrix4x4 prevMatrix = GUI.matrix;
            GUI.skin = _skin;

            _uiScale = Mathf.Max(1f, Screen.height / 1000f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(_uiScale, _uiScale, 1f));

            float viewW = Screen.width / _uiScale;
            float viewH = Screen.height / _uiScale;

            if (_clearFocus && Event.current.type == EventType.Layout)
            {
                _clearFocus = false;
                GUI.FocusControl(null);
            }

            ClampWindowToView(viewW, viewH);
            HandleWindowResize(viewW, viewH);

            string title = "CyrillicPlus - Glyph Tweak Editor [F8]" + (_fileDirty ? "   * unsaved changes" : "");
            _windowRect = GUI.Window(849201, _windowRect, DrawMainWindow, title, _windowStyle);
            DrawResizeGrips();

            if (_isFileDialogOpen)
            {
                _fileDialogRect.x = Mathf.Clamp(_fileDialogRect.x, 0f, Mathf.Max(0f, viewW - _fileDialogRect.width));
                _fileDialogRect.y = Mathf.Clamp(_fileDialogRect.y, 0f, Mathf.Max(0f, viewH - 60f));
                GUI.BringWindowToFront(849202);
                _fileDialogRect = GUI.Window(849202, _fileDialogRect, DrawFileBrowserWindow,
                    _isSaveMode ? "Save JSON File" : "Load JSON File", _windowStyle);
            }

            GUI.matrix = prevMatrix;
            GUI.skin = prevSkin;
        }

        private void ClampWindowToView(float viewW, float viewH)
        {
            _windowRect.width = Mathf.Clamp(_windowRect.width, Mathf.Min(MinWindowSize.x, viewW), viewW);
            _windowRect.height = Mathf.Clamp(_windowRect.height, Mathf.Min(MinWindowSize.y, viewH), viewH);
            _windowRect.x = Mathf.Clamp(_windowRect.x, -_windowRect.width + 120f, viewW - 120f);
            _windowRect.y = Mathf.Clamp(_windowRect.y, 0f, Mathf.Max(0f, viewH - 30f));
        }

        // ── Corner resizing ───────────────────────────────────────────────
        private static Rect GetGripRect(int corner, Rect w)
        {
            bool left = (corner & 1) == 0;
            bool top = corner < 2;
            float x = left ? w.xMin : w.xMax - GripSize;
            float y = top ? w.yMin : w.yMax - GripSize;
            return new Rect(x, y, GripSize, GripSize);
        }

        private void HandleWindowResize(float viewW, float viewH)
        {
            Event e = Event.current;
            if (e == null)
            {
                return;
            }

            if (_resizeCorner < 0)
            {
                if (e.type == EventType.MouseDown && e.button == 0)
                {
                    for (int i = 0; i < 4; i++)
                    {
                        if (GetGripRect(i, _windowRect).Contains(e.mousePosition))
                        {
                            _resizeCorner = i;
                            _resizeStartMouse = e.mousePosition;
                            _resizeStartRect = _windowRect;
                            GUIUtility.hotControl = 0;
                            e.Use();
                            break;
                        }
                    }
                }
                return;
            }

            if (e.type == EventType.MouseDrag)
            {
                Vector2 d = e.mousePosition - _resizeStartMouse;
                Rect s = _resizeStartRect;
                Rect r = s;
                bool left = (_resizeCorner & 1) == 0;
                bool top = _resizeCorner < 2;

                if (left)
                {
                    float maxX = Mathf.Max(0f, s.xMax - MinWindowSize.x);
                    r.x = Mathf.Clamp(s.x + d.x, 0f, maxX);
                    r.width = s.xMax - r.x;
                }
                else
                {
                    r.width = Mathf.Clamp(s.width + d.x, MinWindowSize.x, Mathf.Max(MinWindowSize.x, viewW - s.x));
                }

                if (top)
                {
                    float maxY = Mathf.Max(0f, s.yMax - MinWindowSize.y);
                    r.y = Mathf.Clamp(s.y + d.y, 0f, maxY);
                    r.height = s.yMax - r.y;
                }
                else
                {
                    r.height = Mathf.Clamp(s.height + d.y, MinWindowSize.y, Mathf.Max(MinWindowSize.y, viewH - s.y));
                }

                _windowRect = r;
                e.Use();
            }
            else if (e.type == EventType.MouseUp)
            {
                _resizeCorner = -1;
                e.Use();
            }
        }

        private void DrawResizeGrips()
        {
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            Color old = GUI.color;
            for (int i = 0; i < 4; i++)
            {
                Rect g = GetGripRect(i, _windowRect);
                bool hot = _resizeCorner == i || g.Contains(Event.current.mousePosition);
                GUI.color = hot ? Accent : new Color(Accent.r, Accent.g, Accent.b, 0.55f);

                bool left = (i & 1) == 0;
                bool top = i < 2;
                const float L = 14f;
                const float T = 3f;
                float hx = left ? g.xMin + 2f : g.xMax - 2f - L;
                float hy = top ? g.yMin + 2f : g.yMax - 2f - T;
                float vx = left ? g.xMin + 2f : g.xMax - 2f - T;
                float vy = top ? g.yMin + 2f : g.yMax - 2f - L;
                GUI.DrawTexture(new Rect(hx, hy, L, T), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(vx, vy, T, L), Texture2D.whiteTexture);
            }
            GUI.color = old;
        }

        // ── Main window ───────────────────────────────────────────────────
        private void DrawMainWindow(int windowID)
        {
            float leftW = Mathf.Clamp(_windowRect.width * 0.32f, 250f, 420f);

            GUILayout.BeginVertical();

            DrawTopToolbar();

            GUILayout.Space(4);

            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(true));
            DrawLeftColumn(leftW);
            GUILayout.Space(6);
            DrawRightColumn();
            GUILayout.EndHorizontal();

            GUILayout.Space(4);

            GUI.color = _statusColor;
            GUILayout.Label(_statusMessage);
            GUI.color = Color.white;

            GUILayout.EndVertical();

            GUI.DragWindow(new Rect(GripSize, 0, 10000, 22));
        }

        private void DrawTopToolbar()
        {
            GUILayout.BeginHorizontal(GUI.skin.box);

            GUI.color = GoodColor;
            if (GUILayout.Button("Save", GUILayout.Height(26), GUILayout.Width(70)))
            {
                FlushPendingPixelApply();
                if (string.IsNullOrEmpty(_lastSavedPath))
                {
                    OpenFileBrowser(true);
                }
                else
                {
                    SaveToPath(_lastSavedPath);
                }
            }
            if (GUILayout.Button("Save As...", GUILayout.Height(26), GUILayout.Width(90)))
            {
                FlushPendingPixelApply();
                OpenFileBrowser(true);
            }

            GUI.color = Accent;
            if (GUILayout.Button("Load JSON...", GUILayout.Height(26), GUILayout.Width(100)))
            {
                OpenFileBrowser(false);
            }

            GUI.color = Color.white;
            if (GUILayout.Button("Apply to All Texts", GUILayout.Height(26), GUILayout.Width(130)))
            {
                FlushPendingPixelApply();
                CyrillicPlusBasePlugin.UpdateAllTextComponents();
                CyrillicPlusBasePlugin.RefreshAllCookedTexts();
                SetStatus("All TMP_Text components updated.", Accent);
            }

            GUILayout.FlexibleSpace();

            string fontLabel = _guiFonts.Count > 0 ? _guiFonts[_guiFontIndex].Key : "n/a";
            if (GUILayout.Button("GUI font: " + fontLabel, GUILayout.Height(26), GUILayout.Width(170)))
            {
                if (_guiFonts.Count > 0)
                {
                    _guiFontIndex = (_guiFontIndex + 1) % _guiFonts.Count;
                    ApplyGuiFont();
                    SetStatus("GUI font: " + _guiFonts[_guiFontIndex].Key, Accent);
                }
            }

            GUILayout.EndHorizontal();
        }

        // ── Left column: fonts + palette ──────────────────────────────────
        private void DrawLeftColumn(float leftW)
        {
            GUILayout.BeginVertical(GUI.skin.box, GUILayout.Width(leftW), GUILayout.ExpandHeight(true));

            GUILayout.Label("<b>Fonts:</b>");
            GUILayout.BeginHorizontal();
            GUILayout.Label("Search:", GUILayout.Width(56));
            _fontSearchFilter = GUILayout.TextField(_fontSearchFilter ?? "");
            if (GUILayout.Button("X", GUILayout.Width(24)))
            {
                _fontSearchFilter = "";
            }
            GUILayout.EndHorizontal();

            _fontScroll = GUILayout.BeginScrollView(_fontScroll, GUILayout.Height(Mathf.Clamp(_windowRect.height * 0.22f, 100f, 260f)));
            if (CyrillicPlusBasePlugin.cookedFonts != null)
            {
                foreach (string fontKey in CyrillicPlusBasePlugin.cookedFonts.Keys)
                {
                    if (!IsEditableFontKey(fontKey))
                    {
                        continue;
                    }
                    if (!string.IsNullOrEmpty(_fontSearchFilter) &&
                        fontKey.IndexOf(_fontSearchFilter, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        continue;
                    }

                    int tweakedCount = GetTweakedCountForFont(fontKey);
                    string label = tweakedCount > 0 ? fontKey + " [" + tweakedCount + "]" : fontKey;

                    if (fontKey == _selectedFontName)
                    {
                        GUI.color = GoodColor;
                    }
                    else if (tweakedCount > 0)
                    {
                        GUI.color = Accent;
                    }
                    else
                    {
                        GUI.color = Color.white;
                    }

                    if (GUILayout.Button(label))
                    {
                        string chosen = fontKey;
                        Defer(() =>
                        {
                            FlushPendingPixelApply();
                            SelectFont(chosen);
                        });
                    }
                }
                GUI.color = Color.white;
            }
            GUILayout.EndScrollView();

            GUILayout.Space(6);
            GUILayout.Label("<b>Character Palette:</b>");
            int tab = GUILayout.SelectionGrid(_selectedAlphabetTab, _alphabetTabNames, 3);
            if (tab != _selectedAlphabetTab)
            {
                int chosenTab = tab;
                Defer(() =>
                {
                    _selectedAlphabetTab = chosenTab;
                    _paletteScroll = Vector2.zero;
                });
            }

            int cols = Mathf.Max(3, (int)((leftW - 44f) / 36f));
            int pageSize = cols * 12;

            if (_selectedAlphabetTab == 6)
            {
                int pages = Mathf.Max(1, (_fontCodes.Count + pageSize - 1) / pageSize);
                int page = Mathf.Clamp(_allCharsPage, 0, pages - 1);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("<", GUILayout.Width(30)))
                {
                    int p = Mathf.Max(0, page - 1);
                    Defer(() =>
                    {
                        _allCharsPage = p;
                        _paletteScroll = Vector2.zero;
                    });
                }
                GUILayout.Label("Page " + (page + 1) + " / " + pages + "  (" + _fontCodes.Count + " chars)");
                if (GUILayout.Button(">", GUILayout.Width(30)))
                {
                    int p = Mathf.Min(pages - 1, page + 1);
                    Defer(() =>
                    {
                        _allCharsPage = p;
                        _paletteScroll = Vector2.zero;
                    });
                }
                GUILayout.EndHorizontal();
            }

            _paletteScroll = GUILayout.BeginScrollView(_paletteScroll, GUILayout.ExpandHeight(true));
            DrawCharacterPalette(cols, pageSize);
            GUILayout.EndScrollView();

            GUILayout.EndVertical();
        }

        private void DrawCharacterPalette(int cols, int pageSize)
        {
            TMP_FontAsset font = GetSelectedFont();
            FontTweakOptions fontOpt = _workingFile != null ? _workingFile.FindFont(_selectedFontName) : null;

            List<uint> codes;
            int start = 0;
            int count;

            switch (_selectedAlphabetTab)
            {
                case 0:
                    codes = _russianCodes;
                    break;
                case 1:
                    codes = _ukrByKazCodes;
                    break;
                case 2:
                    codes = _southOldSlavCodes;
                    break;
                case 3:
                    codes = _armenianCodes;
                    break;
                case 4:
                    codes = _otherCodes;
                    break;
                case 5:
                    codes = new List<uint>();
                    if (fontOpt != null && fontOpt.glyphsToTweak != null)
                    {
                        for (int i = 0; i < fontOpt.glyphsToTweak.Count; i++)
                        {
                            uint u;
                            if (fontOpt.glyphsToTweak[i] != null && fontOpt.glyphsToTweak[i].TryGetUnicode(out u))
                            {
                                codes.Add(u);
                            }
                        }
                        codes.Sort();
                    }
                    break;
                default:
                    codes = _fontCodes;
                    int pages = Mathf.Max(1, (codes.Count + pageSize - 1) / pageSize);
                    start = Mathf.Clamp(_allCharsPage, 0, pages - 1) * pageSize;
                    break;
            }
            count = _selectedAlphabetTab == 6 ? pageSize : codes.Count;

            if (codes.Count == 0)
            {
                GUILayout.Label(_selectedAlphabetTab == 5 ? "No edited glyphs in this font yet." : "Nothing to show.");
                return;
            }

            HashSet<uint> tweaked = new HashSet<uint>();
            if (fontOpt != null && fontOpt.glyphsToTweak != null)
            {
                for (int i = 0; i < fontOpt.glyphsToTweak.Count; i++)
                {
                    uint u;
                    if (fontOpt.glyphsToTweak[i] != null && fontOpt.glyphsToTweak[i].TryGetUnicode(out u))
                    {
                        tweaked.Add(u);
                    }
                }
            }

            uint selected = GetSelectedCode();
            int end = Math.Min(codes.Count, start + count);

            for (int i = start; i < end; i += cols)
            {
                GUILayout.BeginHorizontal();
                for (int c = 0; c < cols && i + c < end; c++)
                {
                    uint code = codes[i + c];
                    TMP_Character ch = font != null ? FindCharacter(font, code) : null;
                    bool hasGlyph = ch != null && ch.glyph != null;

                    if (code == selected)
                    {
                        GUI.color = GoodColor;
                    }
                    else if (tweaked.Contains(code))
                    {
                        GUI.color = Accent;
                    }
                    else if (!hasGlyph)
                    {
                        GUI.color = new Color(0.55f, 0.55f, 0.6f);
                    }
                    else
                    {
                        GUI.color = Color.white;
                    }

                    string label = hasGlyph ? "" : CodeToString(code);
                    bool clicked = GUILayout.Button(label, GUILayout.Width(32), GUILayout.Height(30));

                    if (hasGlyph && Event.current.type == EventType.Repaint)
                    {
                        DrawGlyphThumb(GUILayoutUtility.GetLastRect(), font, ch);
                    }

                    if (clicked)
                    {
                        uint chosen = code;
                        Defer(() =>
                        {
                            FlushPendingPixelApply();
                            _charInput = CodeToString(chosen);
                            SelectCharacter();
                        });
                    }
                }
                GUI.color = Color.white;
                GUILayout.EndHorizontal();
            }
        }

        private static List<uint> CodesFromString(params string[] strings)
        {
            List<uint> list = new List<uint>();
            HashSet<uint> seen = new HashSet<uint>();
            if (strings == null)
            {
                return list;
            }

            for (int sIdx = 0; sIdx < strings.Length; sIdx++)
            {
                string s = strings[sIdx];
                if (string.IsNullOrEmpty(s))
                {
                    continue;
                }

                for (int i = 0; i < s.Length; i++)
                {
                    char c = s[i];
                    if (char.IsWhiteSpace(c) || char.IsControl(c))
                    {
                        continue;
                    }
                    uint u = c;
                    if (seen.Add(u))
                    {
                        list.Add(u);
                    }
                }
            }
            return list;
        }

        // ── Right column: preview + metrics + actions ─────────────────────
        private void DrawRightColumn()
        {
            GUILayout.BeginVertical(GUI.skin.box, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));

            _rightScroll = GUILayout.BeginScrollView(_rightScroll, false, false,
                GUIStyle.none, GUI.skin.verticalScrollbar, GUIStyle.none, GUILayout.ExpandHeight(true));

            GUILayout.Label("<b>Selected Font:</b> " + _selectedFontName);

            GUILayout.BeginHorizontal();
            GUILayout.Label("Char:", GUILayout.Width(40));
            if (GUILayout.Button("<", GUILayout.Width(26)))
            {
                Defer(() =>
                {
                    FlushPendingPixelApply();
                    StepCharacter(-1);
                });
            }

            string shown = _charInput ?? "";
            string edited = GUILayout.TextField(shown, 2, GUILayout.Width(44));
            if (edited != shown && edited.Length > 0)
            {
                _charInput = PickTypedChar(shown, edited);
                Defer(() =>
                {
                    FlushPendingPixelApply();
                    SelectCharacter();
                });
            }

            if (GUILayout.Button(">", GUILayout.Width(26)))
            {
                Defer(() =>
                {
                    FlushPendingPixelApply();
                    StepCharacter(1);
                });
            }

            if (_currentChar != null)
            {
                GUILayout.Label("U+" + _currentChar.unicode.ToString("X4") + " (" + _currentChar.unicode + ")   Glyph ID: <b>" + _currentChar.glyphIndex + "</b>");
            }
            else
            {
                GUILayout.Label("");
            }

            GUILayout.FlexibleSpace();
            GUI.color = Accent;
            GUILayout.Label(IsCurrentGlyphTweaked() ? "[edited]" : "", GUILayout.Width(70));
            GUI.color = Color.white;
            GUILayout.EndHorizontal();

            GUILayout.Space(4);

            // Glyph preview
            float previewH = Mathf.Clamp(_windowRect.height * 0.30f, 170f, 520f);
            Rect previewRect = GUILayoutUtility.GetRect(0, previewH, GUILayout.ExpandWidth(true));
            DrawGlyphPreview(previewRect);
            DrawPreviewToggles();

            // Sample text preview (multiline + TMP tags, fixed zoom controls)
            GUILayout.Space(2);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Sample:", GUILayout.Width(56));

            const float sampleBoxH = 68f;
            const float scrollbarW = 18f;
            Rect outerRect = GUILayoutUtility.GetRect(140f, sampleBoxH, GUILayout.ExpandWidth(true));

            if (Event.current.type == EventType.Layout && _skin != null)
            {
                GUIStyle areaStyle = _skin.textArea;
                float innerW = Mathf.Max(40f, outerRect.width - scrollbarW - 4f);
                float calcH = areaStyle.CalcHeight(new GUIContent(_sampleText ?? ""), innerW);
                _sampleInputContentH = Mathf.Max(sampleBoxH - 4f, calcH + 10f);
            }

            bool needScroll = _sampleInputContentH > sampleBoxH;
            float viewW = outerRect.width - (needScroll ? scrollbarW : 0f);
            float contentW = Mathf.Max(20f, viewW - 2f);
            float contentH = Mathf.Max(sampleBoxH, _sampleInputContentH);

            _sampleInputScroll = GUI.BeginScrollView(
                outerRect,
                _sampleInputScroll,
                new Rect(0f, 0f, contentW, contentH),
                false,
                needScroll);

            _sampleText = GUI.TextArea(
                new Rect(0f, 0f, contentW, contentH),
                _sampleText ?? "");

            GUI.EndScrollView();

            GUILayout.Space(6);
            GUILayout.BeginVertical(GUILayout.Width(152));
            GUILayout.BeginHorizontal();
            GUILayout.Label("Zoom", GUILayout.Width(36));
            GUILayout.Label(_sampleZoom.ToString("F1", CultureInfo.InvariantCulture) + "x", GUILayout.Width(36));
            GUILayout.EndHorizontal();
            _sampleZoom = GUILayout.HorizontalSlider(_sampleZoom, 0.5f, 4f, GUILayout.Width(148));
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();

            GUILayout.Space(2);
            Rect sampleRect = GUILayoutUtility.GetRect(0, _samplePreviewH, GUILayout.ExpandWidth(true));
            DrawSampleTextPreview(sampleRect);

            // Metric controls
            if (HasGlyph)
            {
                GUILayout.Space(4);
                if (_hasDefault)
                {
                    GUI.color = AccentSoft;
                    GUILayout.Label("<b>Default:</b> W:" + Fmt(_defaultMetrics.width) +
                                    "  H:" + Fmt(_defaultMetrics.height) +
                                    "  BX:" + Fmt(_defaultMetrics.horizontalBearingX) +
                                    "  BY:" + Fmt(_defaultMetrics.horizontalBearingY) +
                                    "  Adv:" + Fmt(_defaultMetrics.horizontalAdvance));
                    GUI.color = Color.white;
                }

                GUILayout.Space(2);
                DrawMetricRow("Width", MetricField.Width, ref _widthStr);
                DrawMetricRow("Height", MetricField.Height, ref _heightStr);
                DrawMetricRow("Bearing X", MetricField.BearingX, ref _bearingXStr);
                DrawMetricRow("Bearing Y", MetricField.BearingY, ref _bearingYStr);
                DrawMetricRow("Advance", MetricField.Advance, ref _advanceStr);

                GUILayout.Space(6);

                // Draw Mode Controls
                GUILayout.BeginHorizontal();
                bool nextDrawMode = GUILayout.Toggle(_isDrawMode, "Draw Mode (LMB: Draw / RMB: Erase / Ctrl: Restore)", GUILayout.Width(350));
                if (nextDrawMode != _isDrawMode)
                {
                    _isDrawMode = nextDrawMode;
                    if (_isDrawMode && HasGlyph)
                    {
                        EnsureAtlasWritableForCurrentGlyph();
                    }
                }
                _showPixelGrid = GUILayout.Toggle(_showPixelGrid, "Show Pixel Grid", GUILayout.Width(120));
                if (GUILayout.Button("Clear Pixels", GUILayout.Width(90)))
                {
                    ClearCurrentPixels();
                }
                GUILayout.EndHorizontal();

                GUILayout.Space(6);

                // Row 1: clipboard + history
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Copy", GUILayout.Height(26)))
                {
                    _clipboardMetrics = _currentMetrics;
                    _clipboardFontSize = ExtractFontSize(_selectedFontName);
                    SetStatus("Copied metrics of '" + _charInput + "' (size " + _clipboardFontSize + ").", Accent);
                }

                GUI.enabled = _clipboardMetrics.HasValue;
                if (GUILayout.Button("Paste 1:1", GUILayout.Height(26)))
                {
                    CommitMetrics(_clipboardMetrics.Value, true, "paste-1to1");
                    SetStatus("Metrics pasted 1:1.", GoodColor);
                }
                if (GUILayout.Button("Paste Scaled", GUILayout.Height(26)))
                {
                    int targetSize = ExtractFontSize(_selectedFontName);
                    float ratio = _clipboardFontSize > 0 ? (float)targetSize / _clipboardFontSize : 1f;
                    GlyphMetrics m = _clipboardMetrics.Value;
                    CommitMetrics(new GlyphMetrics(
                        (float)Math.Round(m.width * ratio, 2),
                        (float)Math.Round(m.height * ratio, 2),
                        (float)Math.Round(m.horizontalBearingX * ratio, 2),
                        (float)Math.Round(m.horizontalBearingY * ratio, 2),
                        (float)Math.Round(m.horizontalAdvance * ratio, 2)), true, "paste-scaled");
                    SetStatus("Pasted with scale x" + ratio.ToString("F2", CultureInfo.InvariantCulture) + ".", GoodColor);
                }
                GUI.enabled = true;

                GUI.enabled = _undo.Count > 0;
                if (GUILayout.Button("Undo (" + _undo.Count + ")", GUILayout.Height(26)))
                {
                    Defer(() =>
                    {
                        FlushPendingPixelApply();
                        StepHistory(_undo, _redo, "Undo");
                    });
                }
                GUI.enabled = _redo.Count > 0;
                if (GUILayout.Button("Redo (" + _redo.Count + ")", GUILayout.Height(26)))
                {
                    Defer(() =>
                    {
                        FlushPendingPixelApply();
                        StepHistory(_redo, _undo, "Redo");
                    });
                }
                GUI.enabled = true;
                GUILayout.EndHorizontal();

                // Row 2: reset / save
                GUILayout.BeginHorizontal();
                GUI.color = BadColor;
                if (GUILayout.Button("Reset Glyph", GUILayout.Height(28)))
                {
                    ResetCurrentGlyph();
                }
                GUI.color = GoodColor;
                if (GUILayout.Button("Save Glyph to Config", GUILayout.Height(28)))
                {
                    FlushPendingPixelApply();
                    if (SaveCurrentToConfig())
                    {
                        SetStatus("Saved '" + _charInput + "' to the config of " + _selectedFontName + ".", GoodColor);
                    }
                    else
                    {
                        SetStatus("'" + _charInput + "' equals its default metrics - the config only stores edited glyphs.", Accent);
                    }
                }
                GUI.color = Color.white;
                GUILayout.EndHorizontal();

                // Row 3: whole-font actions
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Reapply Config to Font", GUILayout.Height(24)))
                {
                    Defer(() =>
                    {
                        FlushPendingPixelApply();
                        ReapplyConfigToFont();
                    });
                }

                bool resetPending = _confirmId == "resetFont" && Time.unscaledTime - _confirmTime < 3f;
                GUI.color = resetPending ? BadColor : Color.white;
                if (GUILayout.Button(resetPending ? "Click again to RESET WHOLE FONT" : "Reset Whole Font", GUILayout.Height(24)))
                {
                    if (resetPending)
                    {
                        _confirmId = null;
                        Defer(() =>
                        {
                            FlushPendingPixelApply();
                            ResetWholeFont();
                        });
                    }
                    else
                    {
                        _confirmId = "resetFont";
                        _confirmTime = Time.unscaledTime;
                        SetStatus("Click again within 3 seconds: every edit of " + _selectedFontName + " will be discarded.", BadColor);
                    }
                }
                GUI.color = Color.white;
                _autoSync = GUILayout.Toggle(_autoSync, "Auto-save edits to config", GUILayout.Width(190));
                GUILayout.EndHorizontal();

                // Row 4: config housekeeping
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Prune config (drop entries equal to defaults)", GUILayout.Height(24)))
                {
                    Defer(() =>
                    {
                        FlushPendingPixelApply();
                        PruneConfig();
                    });
                }
                GUILayout.Label("Config: " + _workingFile.CountGlyphs() + " glyph(s), " + _sessionEdited.Count + " edited this session",
                    GUILayout.ExpandWidth(false));
                GUILayout.EndHorizontal();
            }
            else if (!string.IsNullOrEmpty(_selectedFontName))
            {
                GUILayout.Space(10);
                GUILayout.Label("<color=#7fb2ff>Character not found in the selected font's character table.</color>");
            }

            GUILayout.EndScrollView();
            GUILayout.EndVertical();
        }

        private bool HasGlyph
        {
            get { return _currentChar != null && _currentChar.glyph != null; }
        }

        // ── Preview: single glyph with guides ────────────────────────────
        private void DrawGlyphPreview(Rect area)
        {
            GUI.color = PanelBg;
            GUI.DrawTexture(area, Texture2D.whiteTexture);
            GUI.color = Color.white;

            if (!HasGlyph)
            {
                GUI.Label(new Rect(area.x + 8, area.y + 8, area.width - 16, 22), "<color=#7fb2ff>No glyph selected.</color>");
                return;
            }

            TMP_FontAsset font = GetSelectedFont();
            if (font == null)
            {
                GUI.Label(new Rect(area.x + 8, area.y + 8, area.width - 16, 22), "Font not available.");
                return;
            }

            Glyph glyph = _currentChar.glyph;
            GlyphMetrics m = _currentMetrics;
            float zoom = _previewZoom;

            GUI.BeginGroup(area);
            try
            {
                float w = area.width;
                float h = area.height;

                float originX = w * 0.28f;
                float baselineY = h * 0.68f;

                if (_showBaseline)
                {
                    GUI.color = WithAlpha(ColBaseline, 0.8f);
                    GUI.DrawTexture(new Rect(0, baselineY, w, 1f), Texture2D.whiteTexture);
                }

                if (_showBearings)
                {
                    GUI.color = WithAlpha(ColOrigin, 0.8f);
                    GUI.DrawTexture(new Rect(originX, 0, 1f, h), Texture2D.whiteTexture);

                    float byY = baselineY - m.horizontalBearingY * zoom;
                    GUI.color = WithAlpha(ColBearingY, 0.8f);
                    GUI.DrawTexture(new Rect(0, byY, w, 1f), Texture2D.whiteTexture);
                }

                if (_showAdvance)
                {
                    float advX = originX + m.horizontalAdvance * zoom;
                    GUI.color = WithAlpha(ColAdvance, 0.8f);
                    GUI.DrawTexture(new Rect(advX, 0, 1f, h), Texture2D.whiteTexture);
                }

                GlyphBitmap bmp = GetGlyphBitmap(font, glyph);
                if (bmp != null)
                {
                    GUI.color = Color.white;
                    DrawGlyphBitmap(bmp, m, originX, baselineY, zoom);
                }

                if (_showMetricBox)
                {
                    float bx = originX + m.horizontalBearingX * zoom;
                    float by = baselineY - m.horizontalBearingY * zoom;
                    GUI.color = WithAlpha(ColBox, 0.95f);
                    DrawRectOutline(new Rect(bx, by, m.width * zoom, m.height * zoom), 1f);
                }

                if (_showDefaultGhost && _hasDefault)
                {
                    float bx = originX + _defaultMetrics.horizontalBearingX * zoom;
                    float by = baselineY - _defaultMetrics.horizontalBearingY * zoom;
                    GUI.color = WithAlpha(ColDefault, 0.5f);
                    DrawRectOutline(new Rect(bx, by, _defaultMetrics.width * zoom, _defaultMetrics.height * zoom), 1f);
                }

                GUI.color = Color.white;

                if (_isDrawMode && Event.current != null)
                {
                    Vector2 mousePos = Event.current.mousePosition;
                    GlyphRect gr = glyph.glyphRect;

                    float boxX = originX + m.horizontalBearingX * zoom;
                    float boxY = baselineY - m.horizontalBearingY * zoom;
                    float bw = Mathf.Max(1f, Math.Abs(m.width) * zoom);
                    float bh = Mathf.Max(1f, Math.Abs(m.height) * zoom);

                    int rectW = Mathf.Max(1, gr.width);
                    int rectH = Mathf.Max(1, gr.height);
                    float cellW = bw / rectW;
                    float cellH = bh / rectH;

                    if (_showPixelGrid)
                    {
                        GUI.color = new Color(1, 1, 1, 0.15f);
                        for (int gx = 0; gx <= rectW; gx++)
                        {
                            float lineX = boxX + gx * cellW;
                            GUI.DrawTexture(new Rect(lineX, boxY, 1, bh), Texture2D.whiteTexture);
                        }
                        for (int gy = 0; gy <= rectH; gy++)
                        {
                            float lineY = boxY + bh - gy * cellH;
                            GUI.DrawTexture(new Rect(boxX, lineY, bw, 1), Texture2D.whiteTexture);
                        }
                        GUI.color = Color.white;
                    }

                    if (Event.current.type == EventType.MouseDown || Event.current.type == EventType.MouseDrag)
                    {
                        if (Event.current.button == 0 || Event.current.button == 1)
                        {
                            if (mousePos.x >= boxX && mousePos.x < boxX + bw && mousePos.y >= boxY && mousePos.y < boxY + bh)
                            {
                                int localX = Mathf.FloorToInt((mousePos.x - boxX) / cellW);
                                int localY = Mathf.FloorToInt((boxY + bh - mousePos.y) / cellH);

                                localX = Mathf.Clamp(localX, 0, Math.Min(rectW - 1, 254));
                                localY = Mathf.Clamp(localY, 0, Math.Min(rectH - 1, 254));

                                byte mode = (Event.current.button == 0) ? (byte)1 : (byte)0;
                                CommitPixelChange(localX, localY, mode);
                                Event.current.Use();
                            }
                        }
                    }
                }

                if (w > 380f)
                {
                    const float rowH = 18f;
                    int rows = (_showDefaultGhost && _hasDefault) ? 6 : 5;
                    float lx = w - 160f;
                    float ly = 6f;

                    GUI.color = new Color(0f, 0f, 0f, 0.35f);
                    GUI.DrawTexture(new Rect(lx - 6f, ly - 3f, 156f, rows * rowH + 6f), Texture2D.whiteTexture);
                    GUI.color = Color.white;

                    DrawLegendItem(lx, ly + rowH * 0, rowH, ColBaseline, "Baseline");
                    DrawLegendItem(lx, ly + rowH * 1, rowH, ColOrigin, "Origin (X = 0)");
                    DrawLegendItem(lx, ly + rowH * 2, rowH, ColBearingY, "Bearing Y");
                    DrawLegendItem(lx, ly + rowH * 3, rowH, ColAdvance, "Advance");
                    DrawLegendItem(lx, ly + rowH * 4, rowH, ColBox, "Metric box");
                    if (_showDefaultGhost && _hasDefault)
                    {
                        DrawLegendItem(lx, ly + rowH * 5, rowH, ColDefault, "Default box");
                    }
                }

                GUI.color = Color.white;
                GUI.Label(new Rect(6, h - 24, 46, 20), "Zoom", _legendStyle);
                _previewZoom = GUI.HorizontalSlider(new Rect(54, h - 19, 120, 14), _previewZoom, 0.5f, 12f);
                GUI.Label(new Rect(180, h - 24, 50, 20), _previewZoom.ToString("F1", CultureInfo.InvariantCulture) + "x", _legendStyle);
            }
            finally
            {
                GUI.EndGroup();
            }
        }

        private Texture2D EnsureAtlasWritable(TMP_FontAsset font, Glyph glyph)
        {
            Texture2D atlas = GetGlyphAtlas(font, glyph) ?? font.atlasTexture;
            if (atlas == null)
            {
                SetStatus("No atlas texture found for '" + _selectedFontName + "'.", BadColor);
                return null;
            }

            if (atlas.isReadable && IsWritableFormat(atlas.format))
            {
                return atlas;
            }

            int id = atlas.GetInstanceID();
            if (_writableAtlases.TryGetValue(id, out Texture2D existing) && existing != null)
            {
                AssignWritableAtlasToFont(font, glyph, atlas, existing);
                return existing;
            }

            RenderTexture rt = RenderTexture.GetTemporary(
                atlas.width,
                atlas.height,
                0,
                RenderTextureFormat.ARGB32,
                RenderTextureReadWrite.Linear);
            RenderTexture previous = RenderTexture.active;

            try
            {
                Graphics.Blit(atlas, rt);
                RenderTexture.active = rt;

                Texture2D copy = new Texture2D(atlas.width, atlas.height, TextureFormat.RGBA32, false, true);
                copy.name = atlas.name + "_Editable";
                copy.filterMode = atlas.filterMode;
                copy.wrapMode = atlas.wrapMode;
                copy.hideFlags = HideFlags.HideAndDontSave;
                copy.ReadPixels(new Rect(0, 0, atlas.width, atlas.height), 0, 0);
                copy.Apply(false, false);

                TextureFormat srcFmt = atlas.format;
                if (srcFmt == TextureFormat.R8 || srcFmt == TextureFormat.R16 || srcFmt == TextureFormat.RHalf)
                {
                    Color32[] px = copy.GetPixels32();
                    for (int i = 0; i < px.Length; i++)
                    {
                        px[i].a = px[i].r;
                    }
                    copy.SetPixels32(px);
                    copy.Apply(false, false);
                }

                _writableAtlases[id] = copy;
                AssignWritableAtlasToFont(font, glyph, atlas, copy);
                return copy;
            }
            catch (Exception ex)
            {
                SetStatus("Could not make atlas '" + atlas.name + "' writable: " + ex.Message, BadColor);
                return null;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        private static void AssignWritableAtlasToFont(TMP_FontAsset font, Glyph glyph, Texture2D oldAtlas, Texture2D writableAtlas)
        {
            if (font == null || writableAtlas == null)
            {
                return;
            }

            try
            {
                font.isMultiAtlasTexturesEnabled = true;
            }
            catch
            {
            }

            Texture2D[] pages = font.atlasTextures != null ? (Texture2D[])font.atlasTextures.Clone() : new Texture2D[0];
            bool changed = false;
            for (int i = 0; i < pages.Length; i++)
            {
                if (pages[i] == oldAtlas)
                {
                    pages[i] = writableAtlas;
                    changed = true;
                }
            }

            if (!changed && glyph != null && glyph.atlasIndex >= 0 && glyph.atlasIndex < pages.Length)
            {
                pages[glyph.atlasIndex] = writableAtlas;
                changed = true;
            }

            if (pages.Length == 0)
            {
                pages = new[] { writableAtlas };
                changed = true;
            }

            if (changed)
            {
                CyrillicAPI.SetAtlasPages(font, pages);
            }

            if (font.material != null && font.material.HasProperty(ShaderUtilities.ID_MainTex))
            {
                Texture mainTex = font.material.GetTexture(ShaderUtilities.ID_MainTex);
                if (mainTex == oldAtlas || mainTex == null)
                {
                    font.material.SetTexture(ShaderUtilities.ID_MainTex, writableAtlas);
                }
            }
        }

        private static bool IsWritableFormat(TextureFormat format)
        {
            switch (format)
            {
                case TextureFormat.Alpha8:
                case TextureFormat.ARGB4444:
                case TextureFormat.RGB24:
                case TextureFormat.RGBA32:
                case TextureFormat.ARGB32:
                case TextureFormat.RGB565:
                case TextureFormat.R16:
                case TextureFormat.RGBA4444:
                case TextureFormat.BGRA32:
                case TextureFormat.RHalf:
                case TextureFormat.RGHalf:
                case TextureFormat.RGBAHalf:
                case TextureFormat.RFloat:
                case TextureFormat.RGFloat:
                case TextureFormat.RGBAFloat:
                case TextureFormat.YUY2:
                case TextureFormat.RGB9e5Float:
                case TextureFormat.RG16:
                case TextureFormat.R8:
                    return true;
                default:
                    return false;
            }
        }

        private void EnsureAtlasWritableForCurrentGlyph()
        {
            TMP_FontAsset font = GetSelectedFont();
            if (font != null && HasGlyph)
            {
                EnsureAtlasWritable(font, _currentChar.glyph);
            }
        }

        private void FlushPendingPixelApply()
        {
            if (!_pixelAtlasDirty)
            {
                return;
            }
            _pixelAtlasDirty = false;
            TMP_FontAsset targetFont = _pixelDirtyFont ?? GetSelectedFont();
            _pixelDirtyFont = null;

            if (targetFont != null && !string.IsNullOrEmpty(_selectedFontName))
            {
                if (HasGlyph)
                {
                    EnsureAtlasWritable(targetFont, _currentChar.glyph);
                }
                ApplyTweakAndRefresh(_selectedFontName, targetFont);
            }
        }

        private void CommitPixelChange(int x, int y, byte mode)
        {
            if (!HasGlyph)
            {
                return;
            }

            bool isRestore = Event.current != null && Event.current.control;
            int key = y * 10000 + x;

            FontTweakOptions opt = _workingFile?.FindFont(_selectedFontName);
            if (opt != null)
            {
                NewGlyphData data = opt.FindGlyph(_currentChar.unicode);
                if (data != null && data.additionalSolidPixels != null)
                {
                    for (int i = 0; i < data.additionalSolidPixels.Length - 2; i += 3)
                    {
                        if (data.additionalSolidPixels[i] == x && data.additionalSolidPixels[i + 1] == y)
                        {
                            byte existingMode = data.additionalSolidPixels[i + 2];
                            if (!isRestore && existingMode == mode)
                            {
                                return;
                            }
                            break;
                        }
                    }
                }
            }

            PushUndo("pixel");

            EnsureWorkingFile();
            FontTweakOptions activeOpt = _workingFile.GetOrAddFont(_selectedFontName);
            NewGlyphData activeData = activeOpt.SetGlyph(_currentChar.unicode, _currentChar.glyphIndex, _currentMetrics);

            Dictionary<int, byte> mods = new Dictionary<int, byte>();
            if (activeData.additionalSolidPixels != null)
            {
                for (int i = 0; i < activeData.additionalSolidPixels.Length - 2; i += 3)
                {
                    int px = activeData.additionalSolidPixels[i];
                    int py = activeData.additionalSolidPixels[i + 1];
                    byte pmode = activeData.additionalSolidPixels[i + 2];
                    mods[py * 10000 + px] = pmode;
                }
            }

            if (isRestore)
            {
                mods.Remove(key);
            }
            else
            {
                mods[key] = mode;
            }

            List<byte> newPixels = new List<byte>();
            foreach (KeyValuePair<int, byte> kvp in mods)
            {
                int px = kvp.Key % 10000;
                int py = kvp.Key / 10000;
                newPixels.Add((byte)px);
                newPixels.Add((byte)py);
                newPixels.Add(kvp.Value);
            }

            activeData.additionalSolidPixels = newPixels.ToArray();
            _fileDirty = true;
            _sessionEdited.Add(_selectedFontName + ":" + _currentChar.unicode);

            ApplyTweakAndRefresh(_selectedFontName, GetSelectedFont(), true);
        }

        private void ClearCurrentPixels()
        {
            if (!HasGlyph)
            {
                return;
            }
            PushUndo("clear-pixels");
            EnsureWorkingFile();
            FontTweakOptions opt = _workingFile.FindFont(_selectedFontName);
            if (opt != null)
            {
                NewGlyphData data = opt.FindGlyph(_currentChar.unicode);
                if (data != null && data.additionalSolidPixels != null)
                {
                    data.additionalSolidPixels = null;
                    _fileDirty = true;
                    ApplyTweakAndRefresh(_selectedFontName, null, true);
                    _needsRefresh = true;
                    _refreshFont = GetSelectedFont();
                    SetStatus("Cleared custom pixels for '" + _charInput + "'.", Accent);
                }
            }
        }

        private void DrawPreviewToggles()
        {
            GUILayout.BeginHorizontal();
            _showBaseline = GUILayout.Toggle(_showBaseline, "Baseline", GUILayout.Width(80));
            _showBearings = GUILayout.Toggle(_showBearings, "Bearings", GUILayout.Width(80));
            _showAdvance = GUILayout.Toggle(_showAdvance, "Advance", GUILayout.Width(80));
            _showMetricBox = GUILayout.Toggle(_showMetricBox, "MetricBox", GUILayout.Width(90));
            _showDefaultGhost = GUILayout.Toggle(_showDefaultGhost, "Default box", GUILayout.Width(100));
            GUILayout.EndHorizontal();
        }

        private void DrawLegendItem(float x, float y, float rowH, Color c, string text)
        {
            Color old = GUI.color;
            GUI.color = new Color(c.r, c.g, c.b, 1f);
            GUI.DrawTexture(new Rect(x, y + (rowH - 10f) * 0.5f, 10f, 10f), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(x + 16f, y, 130f, rowH), text, _legendStyle);
            GUI.color = old;
        }

        // ── Preview: sample text (multiline + TMP tags) ────────────────────
        private void DrawSampleTextPreview(Rect area)
        {
            GUI.color = PanelBg;
            GUI.DrawTexture(area, Texture2D.whiteTexture);
            GUI.color = Color.white;

            TMP_FontAsset font = GetSelectedFont();
            if (font == null || GetFirstAtlas(font) == null || string.IsNullOrEmpty(_sampleText))
            {
                _samplePreviewH = SamplePreviewMinH;
                return;
            }

            float scrollbarW = GUI.skin.verticalScrollbar.fixedWidth > 0f ? GUI.skin.verticalScrollbar.fixedWidth : 16f;
            float minTop;
            float maxBottom;
            float contentH = LayoutSampleText(font, area.width, _sampleZoom, false, 0f, 0f, 0f, out minTop, out maxBottom);
            float yOffset = Mathf.Max(0f, SamplePreviewPad - minTop);
            bool needScroll = contentH + yOffset > SamplePreviewMaxH;
            float viewW = area.width - (needScroll ? scrollbarW : 0f);
            if (needScroll)
            {
                contentH = LayoutSampleText(font, viewW, _sampleZoom, false, 0f, 0f, 0f, out minTop, out maxBottom);
                yOffset = Mathf.Max(0f, SamplePreviewPad - minTop);
            }
            contentH += yOffset;

            if (Event.current.type == EventType.Repaint)
            {
                _samplePreviewH = Mathf.Clamp(contentH, SamplePreviewMinH, SamplePreviewMaxH);
            }

            _samplePreviewScroll = GUI.BeginScrollView
            (
                area,
                _samplePreviewScroll,
                new Rect(0f, 0f, viewW, Mathf.Max(contentH, area.height)),
                false,
                needScroll,
                GUIStyle.none,
                GUI.skin.verticalScrollbar
            );
            try
            {
                LayoutSampleText
                (
                    font,
                    viewW,
                    _sampleZoom,
                    true,
                    _samplePreviewScroll.y,
                    _samplePreviewScroll.y + area.height,
                    yOffset,
                    out minTop,
                    out maxBottom
                );
            }
            finally
            {
                GUI.EndScrollView();
                GUI.color = Color.white;
            }
        }

        private float LayoutSampleText
        (
            TMP_FontAsset font,
            float areaWidth,
            float zoom,
            bool draw,
            float visibleTop,
            float visibleBottom,
            float yOffset,
            out float minTop,
            out float maxBottom
        )
        {
            float lineHeight = GetSampleLineHeight(font);
            float lineAdvance = lineHeight * zoom;
            float startX = SamplePreviewPad;
            float wrapX = Mathf.Max(startX + 10f, areaWidth - startX);
            float baselineY = startX + Mathf.Max(lineHeight * 0.72f * zoom, 18f * zoom) + yOffset;
            float penX = startX;
            bool atWordStart = true;

            minTop = float.MaxValue;
            maxBottom = 0f;

            SampleTagState state = new SampleTagState
            {
                color = Color.white,
                alpha = null,
                sizeScale = 1f,
                voffset = 0f,
                cspace = 0f,
                mspace = null,
                italic = false,
                noParse = false
            };
            Stack<SampleTagState> tagStack = new Stack<SampleTagState>();

            for (int i = 0; i < _sampleText.Length; i++)
            {
                char c = _sampleText[i];

                if (!state.noParse && c == '<')
                {
                    int closeIdx = _sampleText.IndexOf('>', i + 1);
                    if (closeIdx > i + 1)
                    {
                        string rawTag = _sampleText.Substring(i + 1, closeIdx - i - 1).Trim();
                        if (string.Equals(rawTag, "br", StringComparison.OrdinalIgnoreCase))
                        {
                            penX = startX;
                            baselineY += lineAdvance;
                            atWordStart = true;
                            i = closeIdx;
                            continue;
                        }

                        if (TryApplyTmpTag
                        (
                            rawTag,
                            ref state,
                            tagStack,
                            ref penX,
                            startX,
                            lineHeight,
                            zoom
                        ))
                        {
                            i = closeIdx;
                            continue;
                        }
                    }
                }
                else if (state.noParse && c == '<')
                {
                    int closeIdx = _sampleText.IndexOf('>', i + 1);
                    if (closeIdx > i + 1)
                    {
                        string rawTag = _sampleText.Substring(i + 1, closeIdx - i - 1).Trim();
                        if (string.Equals(rawTag, "/noparse", StringComparison.OrdinalIgnoreCase))
                        {
                            state.noParse = false;
                            i = closeIdx;
                            continue;
                        }
                    }
                }

                if (c == '\r')
                {
                    continue;
                }

                if (c == '\n')
                {
                    penX = startX;
                    baselineY += lineAdvance;
                    atWordStart = true;
                    continue;
                }

                float charZoom = zoom * state.sizeScale;
                TMP_Character ch = FindCharacter(font, c);
                bool hasGlyph = ch != null && ch.glyph != null;

                float advance;
                if (state.mspace.HasValue)
                {
                    advance = state.mspace.Value;
                }
                else if (hasGlyph)
                {
                    advance = ch.glyph.metrics.horizontalAdvance;
                }
                else
                {
                    advance = 10f;
                }
                float step = (advance + state.cspace) * charZoom;

                if (c == ' ')
                {
                    atWordStart = true;
                    if (penX + step > wrapX && penX > startX)
                    {
                        penX = startX;
                        baselineY += lineAdvance;
                        continue;
                    }
                }
                else
                {
                    float needed = step;
                    if (atWordStart)
                    {
                        needed = MeasureSampleWord(font, i, state, zoom);
                    }
                    if (penX + needed > wrapX && penX > startX)
                    {
                        penX = startX;
                        baselineY += lineAdvance;
                    }
                    atWordStart = false;
                }

                if (!hasGlyph)
                {
                    penX += step;
                    continue;
                }

                GlyphMetrics glyphMetrics = ch.glyph.metrics;
                if (glyphMetrics.height > 0f)
                {
                    float glyphTop = baselineY - glyphMetrics.horizontalBearingY * charZoom - state.voffset * zoom;
                    float glyphBottom = glyphTop + glyphMetrics.height * charZoom;
                    minTop = Mathf.Min(minTop, glyphTop);
                    maxBottom = Mathf.Max(maxBottom, glyphBottom);
                }

                if (draw && baselineY + lineAdvance >= visibleTop && baselineY - lineAdvance <= visibleBottom)
                {
                    GlyphBitmap bmp = GetGlyphBitmap(font, ch.glyph);
                    if (bmp != null)
                    {
                        Color drawColor = state.color;
                        if (state.alpha.HasValue)
                        {
                            drawColor.a = state.alpha.Value;
                        }
                        GUI.color = drawColor;
                        DrawGlyphBitmap
                        (
                            bmp,
                            glyphMetrics,
                            penX,
                            baselineY - state.voffset * zoom,
                            charZoom,
                            state.italic
                        );
                    }
                }

                penX += step;
            }

            if (minTop == float.MaxValue)
            {
                minTop = startX;
            }

            float lastLineBottom = baselineY + Mathf.Max(lineAdvance * 0.4f, 6f);
            return Mathf.Max(lastLineBottom, maxBottom) + startX;
        }

        private float MeasureSampleWord(TMP_FontAsset font, int start, SampleTagState state, float zoom)
        {
            float width = 0f;
            float charZoom = zoom * state.sizeScale;

            for (int i = start; i < _sampleText.Length; i++)
            {
                char c = _sampleText[i];
                if (c == ' ' || c == '\n' || c == '\r' || c == '\t')
                {
                    break;
                }

                if (!state.noParse && c == '<')
                {
                    int closeIdx = _sampleText.IndexOf('>', i + 1);
                    if (closeIdx > i + 1)
                    {
                        i = closeIdx;
                        continue;
                    }
                }

                TMP_Character ch = FindCharacter(font, c);
                float advance;
                if (state.mspace.HasValue)
                {
                    advance = state.mspace.Value;
                }
                else if (ch != null && ch.glyph != null)
                {
                    advance = ch.glyph.metrics.horizontalAdvance;
                }
                else
                {
                    advance = 10f;
                }
                width += (advance + state.cspace) * charZoom;
            }

            return width;
        }

        private static float GetSampleLineHeight(TMP_FontAsset font)
        {
            if (font == null)
            {
                return 28f;
            }
            try
            {
                if (font.faceInfo.lineHeight > 0.1f)
                {
                    return font.faceInfo.lineHeight;
                }

                float span = Mathf.Abs(font.faceInfo.ascentLine) + Mathf.Abs(font.faceInfo.descentLine);
                if (span > 0.1f)
                {
                    return span;
                }
            }
            catch
            {
            }
            return 28f;
        }

        private static bool TryApplyTmpTag(
            string rawTag,
            ref SampleTagState state,
            Stack<SampleTagState> stack,
            ref float penX,
            float startX,
            float lineHeight,
            float zoom)
        {
            if (string.IsNullOrEmpty(rawTag))
            {
                return false;
            }

            if (rawTag.StartsWith("/", StringComparison.Ordinal))
            {
                string closeName = rawTag.Substring(1).Trim().ToLowerInvariant();
                if (closeName == "color" || closeName == "alpha" || closeName == "size" ||
                    closeName == "voffset" || closeName == "cspace" || closeName == "mspace" ||
                    closeName == "i" || closeName == "b")
                {
                    if (stack.Count > 0)
                    {
                        SampleTagState popped = stack.Pop();
                        if (closeName == "color")
                        {
                            state.color = popped.color;
                        }
                        else if (closeName == "alpha")
                        {
                            state.alpha = popped.alpha;
                        }
                        else if (closeName == "size")
                        {
                            state.sizeScale = popped.sizeScale;
                        }
                        else if (closeName == "voffset")
                        {
                            state.voffset = popped.voffset;
                        }
                        else if (closeName == "cspace")
                        {
                            state.cspace = popped.cspace;
                        }
                        else if (closeName == "mspace")
                        {
                            state.mspace = popped.mspace;
                        }
                        else if (closeName == "i")
                        {
                            state.italic = popped.italic;
                        }
                    }
                    else
                    {
                        if (closeName == "color")
                        {
                            state.color = Color.white;
                        }
                        else if (closeName == "alpha")
                        {
                            state.alpha = null;
                        }
                        else if (closeName == "size")
                        {
                            state.sizeScale = 1f;
                        }
                        else if (closeName == "voffset")
                        {
                            state.voffset = 0f;
                        }
                        else if (closeName == "cspace")
                        {
                            state.cspace = 0f;
                        }
                        else if (closeName == "mspace")
                        {
                            state.mspace = null;
                        }
                        else if (closeName == "i")
                        {
                            state.italic = false;
                        }
                    }
                    return true;
                }
                return false;
            }

            int eq = rawTag.IndexOf('=');
            string tagName = (eq >= 0 ? rawTag.Substring(0, eq) : rawTag).Trim().ToLowerInvariant();
            string tagVal = eq >= 0 ? rawTag.Substring(eq + 1).Trim().Trim('"', '\'') : "";

            if (tagName == "noparse")
            {
                state.noParse = true;
                return true;
            }

            if (tagName == "i")
            {
                stack.Push(state);
                state.italic = true;
                return true;
            }

            if (tagName == "b")
            {
                stack.Push(state);
                return true;
            }

            if (tagName == "color")
            {
                Color parsed;
                if (TryParseTmpColor(tagVal, out parsed))
                {
                    stack.Push(state);
                    state.color = parsed;
                    return true;
                }
                return false;
            }

            if (tagName == "alpha")
            {
                float a;
                if (TryParseHexAlpha(tagVal, out a))
                {
                    stack.Push(state);
                    state.alpha = a;
                    return true;
                }
                return false;
            }

            if (tagName == "size")
            {
                float scale;
                if (TryParseTmpSize(tagVal, lineHeight * state.sizeScale, out scale))
                {
                    stack.Push(state);
                    state.sizeScale = scale;
                    return true;
                }
                return false;
            }

            if (tagName == "voffset")
            {
                float offset;
                if (TryParseSignedFloat(tagVal, out offset))
                {
                    stack.Push(state);
                    state.voffset = offset;
                    return true;
                }
                return false;
            }

            if (tagName == "cspace")
            {
                float spacing;
                if (TryParseSignedFloat(tagVal, out spacing))
                {
                    stack.Push(state);
                    state.cspace = spacing;
                    return true;
                }
                return false;
            }

            if (tagName == "mspace")
            {
                if (string.IsNullOrEmpty(tagVal))
                {
                    stack.Push(state);
                    state.mspace = null;
                    return true;
                }
                float mono;
                if (float.TryParse(tagVal, NumberStyles.Float, CultureInfo.InvariantCulture, out mono))
                {
                    stack.Push(state);
                    state.mspace = Mathf.Max(0f, mono);
                    return true;
                }
                return false;
            }

            if (tagName == "pos")
            {
                if (tagVal.EndsWith("%", StringComparison.Ordinal))
                {
                    float pct;
                    if (float.TryParse(tagVal.TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out pct))
                    {
                        penX = startX + (pct / 100f) * 100f * zoom;
                        return true;
                    }
                }
                else
                {
                    float pos;
                    if (float.TryParse(tagVal, NumberStyles.Float, CultureInfo.InvariantCulture, out pos))
                    {
                        penX = startX + pos * zoom;
                        return true;
                    }
                }
                return false;
            }

            return false;
        }

        private static bool TryParseSignedFloat(string s, out float value)
        {
            value = 0f;
            if (string.IsNullOrEmpty(s))
            {
                return false;
            }
            s = s.Replace("px", "").Trim();
            return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        private static bool TryParseTmpSize(string s, float baseLineHeight, out float scale)
        {
            scale = 1f;
            if (string.IsNullOrEmpty(s))
            {
                return false;
            }
            s = s.Trim();

            if (s.EndsWith("%", StringComparison.Ordinal))
            {
                float pct;
                if (float.TryParse(s.TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out pct))
                {
                    scale = Mathf.Clamp(pct / 100f, 0.1f, 8f);
                    return true;
                }
                return false;
            }

            bool relative = s.StartsWith("+", StringComparison.Ordinal) || s.StartsWith("-", StringComparison.Ordinal);
            s = s.Replace("px", "").Trim();
            float num;
            if (!float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out num))
            {
                return false;
            }

            float denom = Mathf.Max(8f, baseLineHeight);
            if (relative)
            {
                scale = Mathf.Clamp((denom + num) / denom, 0.1f, 8f);
            }
            else
            {
                scale = Mathf.Clamp(num / denom, 0.1f, 8f);
            }

            return true;
        }

        private static bool TryParseHexAlpha(string s, out float alpha)
        {
            alpha = 1f;
            if (string.IsNullOrEmpty(s))
            {
                return false;
            }
            s = s.Trim().TrimStart('#');
            if (s.Length == 1)
            {
                s = s + s;
            }
            if (s.Length < 2)
            {
                return false;
            }
            byte b;
            if (!byte.TryParse(s.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b))
            {
                return false;
            }
            alpha = b / 255f;
            return true;
        }

        private static bool TryParseTmpColor(string s, out Color color)
        {
            color = Color.white;
            if (string.IsNullOrEmpty(s))
            {
                return false;
            }
            s = s.Trim();

            if (s.StartsWith("#", StringComparison.Ordinal))
            {
                return ColorUtility.TryParseHtmlString(s, out color);
            }

            switch (s.ToLowerInvariant())
            {
                case "white": color = Color.white; return true;
                case "black": color = Color.black; return true;
                case "red": color = Color.red; return true;
                case "green": color = Color.green; return true;
                case "blue": color = Color.blue; return true;
                case "yellow": color = Color.yellow; return true;
                case "cyan": color = Color.cyan; return true;
                case "magenta": color = Color.magenta; return true;
                case "gray":
                case "grey": color = Color.gray; return true;
                case "orange": color = new Color(1f, 0.55f, 0f, 1f); return true;
                case "purple": color = new Color(0.65f, 0.3f, 0.95f, 1f); return true;
                default:
                    return ColorUtility.TryParseHtmlString("#" + s, out color);
            }
        }

        // ── Glyph bitmap baking / drawing ────────────────────────────────
        private void DrawGlyphBitmap(GlyphBitmap bmp, GlyphMetrics m, float originX, float baselineY, float zoom, bool italic = false)
        {
            if (bmp == null || bmp.tex == null || bmp.rectW <= 0 || bmp.rectH <= 0)
            {
                return;
            }

            float sx = m.width / bmp.rectW;
            float sy = m.height / bmp.rectH;

            float boxX = originX + m.horizontalBearingX * zoom;
            float boxY = baselineY - m.horizontalBearingY * zoom;

            float x = boxX - bmp.pad * sx * zoom;
            float y = boxY - bmp.pad * sy * zoom;
            float w = bmp.tex.width * sx * zoom;
            float h = bmp.tex.height * sy * zoom;

            if (!italic)
            {
                GUI.DrawTexture(new Rect(x, y, w, h), bmp.tex, ScaleMode.StretchToFill, true);
                return;
            }

            Matrix4x4 prev = GUI.matrix;
            Matrix4x4 shear = Matrix4x4.identity;
            shear.m01 = -0.22f;
            float pivotY = baselineY;
            GUI.matrix = prev * Matrix4x4.Translate(new Vector3(0f, pivotY, 0f)) * shear * Matrix4x4.Translate(new Vector3(0f, -pivotY, 0f));
            GUI.DrawTexture(new Rect(x, y, w, h), bmp.tex, ScaleMode.StretchToFill, true);
            GUI.matrix = prev;
        }

        private void DrawGlyphThumb(Rect cell, TMP_FontAsset font, TMP_Character ch)
        {
            if (font == null || ch == null || ch.glyph == null)
            {
                return;
            }

            GlyphBitmap bmp = GetGlyphBitmap(font, ch.glyph);
            if (bmp == null)
            {
                return;
            }

            GlyphMetrics m = ch.glyph.metrics;
            float bw = Mathf.Max(m.width, 1f);
            float bh = Mathf.Max(m.height, 1f);
            float s = Mathf.Min((cell.width - 8f) / bw, (cell.height - 8f) / bh);
            s = Mathf.Clamp(s, 0.1f, 2f);

            float boxX = cell.x + (cell.width - bw * s) * 0.5f;
            float boxY = cell.y + (cell.height - bh * s) * 0.5f;
            float originX = boxX - m.horizontalBearingX * s;
            float baselineY = boxY + m.horizontalBearingY * s;

            Color old = GUI.color;
            GUI.color = Color.white;
            DrawGlyphBitmap(bmp, m, originX, baselineY, s);
            GUI.color = old;
        }

        private static bool IsSdfAtlas(TMP_FontAsset font)
        {
            try
            {
                object mode = font.atlasRenderMode;
                if (mode.ToString().IndexOf("SDF", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
                if (Enum.IsDefined(mode.GetType(), mode))
                {
                    return false;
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

        private GlyphBitmap GetGlyphBitmap(TMP_FontAsset font, Glyph glyph)
        {
            if (font == null || glyph == null)
            {
                return null;
            }

            GlyphRect gr = glyph.glyphRect;
            if (gr.width <= 0 || gr.height <= 0)
            {
                return null;
            }

            Texture2D atlas = GetGlyphAtlas(font, glyph);
            if (atlas == null)
            {
                return null;
            }

            string key = font.GetInstanceID() + ":" + atlas.GetInstanceID() + ":" + glyph.atlasIndex + ":" + glyph.index + ":" + gr.x + "," + gr.y + "," + gr.width + "," + gr.height;
            GlyphBitmap cached;
            if (_bitmapCache.TryGetValue(key, out cached) && cached != null && cached.tex != null)
            {
                return cached;
            }

            bool sdf = IsSdfAtlas(font);
            int pad = Mathf.Max(0, font.atlasPadding);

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
            if (!TryReadAtlasRegion(atlas, cx0, cy0, cx1 - cx0, cy1 - cy0, out src))
            {
                return null;
            }

            bool useRed = atlas.format == TextureFormat.R8 || atlas.format == TextureFormat.R16 || atlas.format == TextureFormat.RHalf;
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

            GlyphBitmap result = new GlyphBitmap { tex = tex, pad = pad, rectW = gr.width, rectH = gr.height };
            _bitmapCache[key] = result;
            return result;
        }

        private static Texture2D GetFirstAtlas(TMP_FontAsset font)
        {
            if (font.atlasTextures != null)
            {
                for (int i = 0; i < font.atlasTextures.Length; i++)
                {
                    if (font.atlasTextures[i] != null)
                    {
                        return font.atlasTextures[i];
                    }
                }
            }
            return font.atlasTexture;
        }

        private static Texture2D GetGlyphAtlas(TMP_FontAsset font, Glyph glyph)
        {
            Texture2D[] pages = font.atlasTextures;
            if (pages != null && glyph.atlasIndex >= 0 && glyph.atlasIndex < pages.Length && pages[glyph.atlasIndex] != null)
            {
                return pages[glyph.atlasIndex];
            }
            if (glyph.atlasIndex == 0)
            {
                return font.atlasTexture;
            }
            return font.atlasTexture;
        }

        private bool TryReadAtlasRegion(Texture2D atlas, int x, int y, int w, int h, out Color[] pixels)
        {
            pixels = null;
            if (atlas.isReadable && IsWritableFormat(atlas.format))
            {
                try
                {
                    pixels = atlas.GetPixels(x, y, w, h);
                    return true;
                }
                catch (Exception)
                {
                }
            }

            Texture2D copy;
            int id = atlas.GetInstanceID();
            if (!_readableCopies.TryGetValue(id, out copy) || copy == null)
            {
                RenderTexture rt = RenderTexture.GetTemporary(atlas.width, atlas.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
                RenderTexture previous = RenderTexture.active;
                try
                {
                    Graphics.Blit(atlas, rt);
                    RenderTexture.active = rt;
                    copy = new Texture2D(atlas.width, atlas.height, TextureFormat.RGBA32, false, true);
                    copy.hideFlags = HideFlags.HideAndDontSave;
                    copy.ReadPixels(new Rect(0, 0, atlas.width, atlas.height), 0, 0);
                    copy.Apply(false, false);
                }
                catch (Exception ex)
                {
                    CyrillicPlusBasePlugin.Log.LogWarning("Could not read atlas '" + atlas.name + "': " + ex.Message);
                    return false;
                }
                finally
                {
                    RenderTexture.active = previous;
                    RenderTexture.ReleaseTemporary(rt);
                }
                _readableCopies[id] = copy;
            }

            pixels = copy.GetPixels(x, y, w, h);
            return true;
        }

        private void ClearReadableCopies()
        {
            foreach (KeyValuePair<int, Texture2D> kvp in _readableCopies)
            {
                if (kvp.Value != null)
                {
                    Destroy(kvp.Value);
                }
            }
            _readableCopies.Clear();
        }

        private void ClearWritableAtlases()
        {
            // Do NOT Destroy(): these textures remain referenced by TMP_FontAsset.atlasTextures.
            _writableAtlases.Clear();
        }

        private void ClearBitmapCache()
        {
            foreach (KeyValuePair<string, GlyphBitmap> kvp in _bitmapCache)
            {
                if (kvp.Value != null && kvp.Value.tex != null)
                {
                    Destroy(kvp.Value.tex);
                }
            }
            _bitmapCache.Clear();
        }

        // ── Metric rows ──────────────────────────────────────────────────
        private static float GetField(GlyphMetrics m, MetricField f)
        {
            switch (f)
            {
                case MetricField.Width: return m.width;
                case MetricField.Height: return m.height;
                case MetricField.BearingX: return m.horizontalBearingX;
                case MetricField.BearingY: return m.horizontalBearingY;
                default: return m.horizontalAdvance;
            }
        }

        private static GlyphMetrics SetField(GlyphMetrics m, MetricField f, float v)
        {
            switch (f)
            {
                case MetricField.Width: m.width = v; break;
                case MetricField.Height: m.height = v; break;
                case MetricField.BearingX: m.horizontalBearingX = v; break;
                case MetricField.BearingY: m.horizontalBearingY = v; break;
                default: m.horizontalAdvance = v; break;
            }
            return m;
        }

        private void DrawMetricRow(string label, MetricField field, ref string strVal)
        {
            float currentVal = GetField(_currentMetrics, field);

            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(72));
            if (GUILayout.Button("-1", GUILayout.Width(30)))
            {
                StepField(field, -1f, ref strVal);
            }
            if (GUILayout.Button("-.25", GUILayout.Width(40)))
            {
                StepField(field, -0.25f, ref strVal);
            }

            string edited = GUILayout.TextField(strVal ?? "", GUILayout.Width(60));
            if (edited != strVal)
            {
                strVal = edited;
                float parsed;
                if (float.TryParse(strVal, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
                {
                    CommitMetrics(SetField(_currentMetrics, field, parsed), false, "metric-text");
                }
            }

            if (GUILayout.Button("+.25", GUILayout.Width(40)))
            {
                StepField(field, 0.25f, ref strVal);
            }
            if (GUILayout.Button("+1", GUILayout.Width(30)))
            {
                StepField(field, 1f, ref strVal);
            }

            string deltaText = "";
            Color deltaColor = Color.white;
            if (_hasDefault)
            {
                float delta = currentVal - GetField(_defaultMetrics, field);
                if (Math.Abs(delta) > 0.001f)
                {
                    deltaText = (delta > 0 ? "+" : "") + delta.ToString("0.##", CultureInfo.InvariantCulture);
                    deltaColor = delta > 0 ? GoodColor : BadColor;
                }
            }
            GUI.color = deltaColor;
            GUILayout.Label(deltaText, GUILayout.Width(56));
            GUI.color = Color.white;

            bool prevChanged = GUI.changed;
            GUI.changed = false;
            float sliderVal = GUILayout.HorizontalSlider(currentVal, -50f, 200f, GUILayout.MinWidth(60));
            if (GUI.changed)
            {
                float rounded = (float)Math.Round(sliderVal, 1);
                strVal = rounded.ToString("0.##", CultureInfo.InvariantCulture);
                CommitMetrics(SetField(_currentMetrics, field, rounded), false, "metric-slider");
            }
            GUI.changed = prevChanged || GUI.changed;

            GUILayout.EndHorizontal();
        }

        private void StepField(MetricField field, float delta, ref string strVal)
        {
            GUI.FocusControl(null);

            float current;
            if (!float.TryParse(strVal, NumberStyles.Float, CultureInfo.InvariantCulture, out current))
            {
                current = GetField(_currentMetrics, field);
            }

            float next = (float)Math.Round(current + delta, 2);
            strVal = next.ToString("0.##", CultureInfo.InvariantCulture);
            CommitMetrics(SetField(_currentMetrics, field, next), false, "metric-step");
        }

        // ── Font / character selection ───────────────────────────────────
        private TMP_FontAsset GetSelectedFont()
        {
            TMP_FontAsset font;
            if (CyrillicPlusBasePlugin.cookedFonts != null && !string.IsNullOrEmpty(_selectedFontName) &&
                CyrillicPlusBasePlugin.cookedFonts.TryGetValue(_selectedFontName, out font))
            {
                return font;
            }
            return null;
        }

        private void SelectFont(string fontName)
        {
            _selectedFontName = fontName;
            _allCharsPage = 0;
            RebuildFontCodes();
            SelectCharacter();
            EnsureValidCharacter();
            AutoSetZoomForCurrentGlyph();
        }

        private static bool IsEditableFontKey(string fontKey)
        {
            if (!CyrillicPlusBasePlugin.FontNameSupportsGlyphTweaking(fontKey))
            {
                return false;
            }
            return !CyrillicPlusBasePlugin.fontAliases.ContainsKey(fontKey);
        }

        private void EnsureValidCharacter()
        {
            if (HasGlyph)
            {
                return;
            }

            TMP_FontAsset font = GetSelectedFont();
            if (font == null)
            {
                return;
            }

            uint pick = 0;
            bool found = false;
            for (int i = 0; i < _russianCodes.Count && !found; i++)
            {
                TMP_Character candidate = FindCharacter(font, _russianCodes[i]);
                if (candidate != null && candidate.glyph != null)
                {
                    pick = _russianCodes[i];
                    found = true;
                }
            }

            for (int i = 0; i < _fontCodes.Count && !found; i++)
            {
                if (_fontCodes[i] <= 32)
                {
                    continue;
                }
                TMP_Character candidate = FindCharacter(font, _fontCodes[i]);
                if (candidate != null && candidate.glyph != null)
                {
                    pick = _fontCodes[i];
                    found = true;
                }
            }

            if (found)
            {
                _charInput = CodeToString(pick);
                SelectCharacter();
            }
        }

        private void RebuildFontCodes()
        {
            _fontCodes = new List<uint>();
            TMP_FontAsset font = GetSelectedFont();
            if (font == null || font.characterTable == null)
            {
                return;
            }

            _fontCodes = font.characterTable
                .Where(c => c != null)
                .Select(c => c.unicode)
                .Distinct()
                .OrderBy(u => u)
                .ToList();
        }

        private void SelectCharacter()
        {
            _clearFocus = true;

            _currentChar = null;
            _hasDefault = false;

            TMP_FontAsset fontAsset = GetSelectedFont();
            if (fontAsset == null || string.IsNullOrEmpty(_charInput))
            {
                return;
            }

            uint code = GetSelectedCode();
            _currentChar = FindCharacter(fontAsset, code);

            if (_currentChar != null && _currentChar.glyph != null)
            {
                _currentMetrics = _currentChar.glyph.metrics;
                SyncStringsFromMetrics();
                _hasDefault = CyrillicPlusBasePlugin.TryGetDefaultMetrics(_selectedFontName, code, out _defaultMetrics);
                if (_isDrawMode)
                {
                    EnsureAtlasWritable(fontAsset, _currentChar.glyph);
                }
            }
        }

        private void StepCharacter(int dir)
        {
            if (_fontCodes.Count == 0)
            {
                return;
            }

            int idx = _fontCodes.BinarySearch(GetSelectedCode());
            if (idx >= 0)
            {
                idx += dir;
            }
            else
            {
                idx = ~idx;
                if (dir < 0)
                {
                    idx -= 1;
                }
            }

            int n = _fontCodes.Count;
            idx = ((idx % n) + n) % n;

            _charInput = CodeToString(_fontCodes[idx]);
            SelectCharacter();
        }

        private void AutoSetZoomForCurrentGlyph()
        {
            if (!HasGlyph)
            {
                return;
            }
            GlyphMetrics m = _currentChar.glyph.metrics;
            float gh = Mathf.Max(m.height, m.horizontalBearingY);
            gh = Mathf.Max(gh, _currentChar.glyph.glyphRect.height);
            if (gh > 0.1f && gh < 2000f)
            {
                _previewZoom = Mathf.Clamp(150f / gh, 0.5f, 12f);
            }
        }

        private uint GetSelectedCode()
        {
            if (string.IsNullOrEmpty(_charInput))
            {
                return 0;
            }
            if (_charInput.Length >= 2 && char.IsHighSurrogate(_charInput[0]) && char.IsLowSurrogate(_charInput[1]))
            {
                return (uint)char.ConvertToUtf32(_charInput[0], _charInput[1]);
            }
            return _charInput[0];
        }

        private static string CodeToString(uint code)
        {
            try
            {
                if (code <= 0xFFFF)
                {
                    return ((char)code).ToString();
                }
                return char.ConvertFromUtf32((int)code);
            }
            catch
            {
                return "?";
            }
        }

        private static string PickTypedChar(string old, string typed)
        {
            if (string.IsNullOrEmpty(typed))
            {
                return old;
            }
            if (typed.Length == 1)
            {
                return typed;
            }
            if (typed.Length >= 2 && char.IsHighSurrogate(typed[0]) && char.IsLowSurrogate(typed[1]))
            {
                return typed;
            }

            if (!string.IsNullOrEmpty(old) && typed.Length >= 2 && typed[1] == old[0])
            {
                return typed[0].ToString();
            }
            return typed[0].ToString();
        }

        private static TMP_Character FindCharacter(TMP_FontAsset font, uint unicode)
        {
            if (font == null)
            {
                return null;
            }

            TMP_Character result;
            if (font.characterLookupTable != null && font.characterLookupTable.TryGetValue(unicode, out result))
            {
                return result;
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

        private void SyncStringsFromMetrics()
        {
            _widthStr = Fmt(_currentMetrics.width);
            _heightStr = Fmt(_currentMetrics.height);
            _bearingXStr = Fmt(_currentMetrics.horizontalBearingX);
            _bearingYStr = Fmt(_currentMetrics.horizontalBearingY);
            _advanceStr = Fmt(_currentMetrics.horizontalAdvance);
        }

        // ── Editing core ─────────────────────────────────────────────────
        private void CommitMetrics(GlyphMetrics metrics, bool refreshStrings, string editKind = "metric")
        {
            if (!HasGlyph)
            {
                return;
            }
            if (CyrillicPlusBasePlugin.MetricsEqual(metrics, _currentMetrics))
            {
                return;
            }

            PushUndo(editKind);
            _currentMetrics = metrics;
            ApplyCurrentMetricsToFont();

            if (_autoSync)
            {
                SyncGlyphToConfig();
            }
            if (refreshStrings)
            {
                SyncStringsFromMetrics();
            }
        }

        private void ApplyCurrentMetricsToFont()
        {
            TMP_FontAsset font = GetSelectedFont();
            if (font == null || !HasGlyph)
            {
                return;
            }

            _currentChar.glyph.metrics = _currentMetrics;

            Glyph lookupGlyph;
            if (font.glyphLookupTable != null &&
                font.glyphLookupTable.TryGetValue(_currentChar.glyphIndex, out lookupGlyph) &&
                lookupGlyph != null && !ReferenceEquals(lookupGlyph, _currentChar.glyph))
            {
                lookupGlyph.metrics = _currentMetrics;
            }

            _refreshFont = font;
            _needsRefresh = true;
        }

        private void PushUndo(string editKind = "default")
        {
            if (!HasGlyph)
            {
                return;
            }

            string key = _selectedFontName + ":" + _currentChar.unicode + ":" + editKind;
            float now = Time.unscaledTime;

            if (key == _lastUndoKey && now - _lastUndoTime < 0.6f)
            {
                _lastUndoTime = now;
                return;
            }

            _lastUndoKey = key;
            _lastUndoTime = now;

            byte[] pixelsCopy = null;
            FontTweakOptions opt = _workingFile?.FindFont(_selectedFontName);
            if (opt != null)
            {
                NewGlyphData data = opt.FindGlyph(_currentChar.unicode);
                if (data != null && data.additionalSolidPixels != null)
                {
                    pixelsCopy = (byte[])data.additionalSolidPixels.Clone();
                }
            }

            _undo.Add(new UndoState { font = _selectedFontName, unicode = _currentChar.unicode, metrics = _currentMetrics, additionalSolidPixels = pixelsCopy });
            if (_undo.Count > 300)
            {
                _undo.RemoveAt(0);
            }
            _redo.Clear();
        }

        private void StepHistory(List<UndoState> from, List<UndoState> to, string name)
        {
            if (from.Count == 0 || CyrillicPlusBasePlugin.cookedFonts == null)
            {
                return;
            }

            UndoState s = from[from.Count - 1];
            from.RemoveAt(from.Count - 1);

            TMP_FontAsset font;
            if (!CyrillicPlusBasePlugin.cookedFonts.TryGetValue(s.font, out font))
            {
                return;
            }
            TMP_Character ch = FindCharacter(font, s.unicode);
            if (ch == null || ch.glyph == null)
            {
                return;
            }

            byte[] currentPixels = null;
            FontTweakOptions opt = _workingFile?.FindFont(s.font);
            if (opt != null)
            {
                NewGlyphData data = opt.FindGlyph(s.unicode);
                if (data != null && data.additionalSolidPixels != null)
                {
                    currentPixels = (byte[])data.additionalSolidPixels.Clone();
                }
            }

            to.Add(new UndoState { font = s.font, unicode = s.unicode, metrics = ch.glyph.metrics, additionalSolidPixels = currentPixels });

            if (_selectedFontName != s.font)
            {
                _selectedFontName = s.font;
                RebuildFontCodes();
            }
            _charInput = CodeToString(s.unicode);
            SelectCharacter();
            _lastUndoKey = null;

            _currentMetrics = s.metrics;
            ApplyCurrentMetricsToFont();

            EnsureWorkingFile();
            FontTweakOptions activeOpt = _workingFile.GetOrAddFont(s.font);
            NewGlyphData activeData = activeOpt.SetGlyph(s.unicode, ch.glyphIndex, s.metrics);
            activeData.additionalSolidPixels = s.additionalSolidPixels != null ? (byte[])s.additionalSolidPixels.Clone() : null;
            _fileDirty = true;

            if (activeData.additionalSolidPixels != null && activeData.additionalSolidPixels.Length > 0)
            {
                EnsureAtlasWritable(font, ch.glyph);
            }

            ApplyTweakAndRefresh(s.font, null, true);

            if (_autoSync)
            {
                SyncGlyphToConfig();
            }
            SyncStringsFromMetrics();

            SetStatus(name + ": '" + _charInput + "' in " + _selectedFontName + ".", Accent);
        }

        private void ResetCurrentGlyph()
        {
            if (!HasGlyph)
            {
                return;
            }

            if (!_hasDefault)
            {
                SetStatus("No default metrics are known for this glyph.", BadColor);
                return;
            }

            PushUndo("reset");
            CommitMetrics(_defaultMetrics, true, "reset");
            RemoveCurrentFromConfig();
            ApplyTweakAndRefresh(_selectedFontName, null, true);
            _needsRefresh = true;
            _refreshFont = GetSelectedFont();
            SyncStringsFromMetrics();
            SetStatus("'" + _charInput + "' reset to its default metrics.", Accent);
        }

        private void ReapplyConfigToFont()
        {
            if (string.IsNullOrEmpty(_selectedFontName))
            {
                return;
            }

            EnsureWorkingFile();
            if (CyrillicPlusBasePlugin.ApplyTweakFileToFont(_selectedFontName, _workingFile))
            {
                CyrillicPlusBasePlugin.InvalidateFontCache();
                _undo.Clear();
                _redo.Clear();
                CyrillicPlusBasePlugin.RefreshTextsOfFont(GetSelectedFont());
                SelectCharacter();
                ClearBitmapCache();
                SetStatus("Config re-applied to " + _selectedFontName + ".", GoodColor);
            }
            else
            {
                SetStatus("Could not re-apply the config to this font.", BadColor);
            }
        }

        private void ResetWholeFont()
        {
            if (string.IsNullOrEmpty(_selectedFontName))
            {
                return;
            }

            EnsureWorkingFile();
            if (CyrillicPlusBasePlugin.ApplyTweakFileToFont(_selectedFontName, new FontTweakFile()))
            {
                CyrillicPlusBasePlugin.InvalidateFontCache();
                _workingFile.RemoveFont(_selectedFontName);
                _sessionEdited.RemoveWhere(k => k.StartsWith(_selectedFontName + ":", StringComparison.Ordinal));
                _fileDirty = true;
                _undo.Clear();
                _redo.Clear();
                ClearReadableCopies();
                CyrillicPlusBasePlugin.RefreshTextsOfFont(GetSelectedFont());
                SelectCharacter();
                ClearBitmapCache();
                SetStatus("Every glyph of " + _selectedFontName + " is back to its defaults.", Accent);
            }
            else
            {
                SetStatus("Could not reset this font.", BadColor);
            }
        }

        // ── Config (working file) operations ─────────────────────────────
        private bool IsCurrentGlyphTweaked()
        {
            if (_currentChar == null || _workingFile == null)
            {
                return false;
            }
            FontTweakOptions opt = _workingFile.FindFont(_selectedFontName);
            return opt != null && opt.FindGlyph(_currentChar.unicode) != null;
        }

        private void SyncGlyphToConfig()
        {
            SaveCurrentToConfig();
        }

        private bool SaveCurrentToConfig()
        {
            if (!HasGlyph)
            {
                return false;
            }

            bool hasPixels = false;
            FontTweakOptions opt = _workingFile?.FindFont(_selectedFontName);
            if (opt != null)
            {
                NewGlyphData data = opt.FindGlyph(_currentChar.unicode);
                if (data != null && data.additionalSolidPixels != null && data.additionalSolidPixels.Length > 0)
                {
                    hasPixels = true;
                }
            }

            if (_hasDefault && CyrillicPlusBasePlugin.MetricsEqual(_currentMetrics, _defaultMetrics) && !hasPixels)
            {
                RemoveCurrentFromConfig();
                return false;
            }

            EnsureWorkingFile();
            FontTweakOptions activeOpt = _workingFile.GetOrAddFont(_selectedFontName);
            activeOpt.SetGlyph(_currentChar.unicode, _currentChar.glyphIndex, _currentMetrics);
            _sessionEdited.Add(_selectedFontName + ":" + _currentChar.unicode);
            _fileDirty = true;
            return true;
        }

        private void RemoveCurrentFromConfig()
        {
            if (_currentChar == null || _workingFile == null)
            {
                return;
            }

            FontTweakOptions opt = _workingFile.FindFont(_selectedFontName);
            if (opt == null)
            {
                return;
            }

            if (opt.RemoveGlyph(_currentChar.unicode))
            {
                _sessionEdited.Remove(_selectedFontName + ":" + _currentChar.unicode);
                _fileDirty = true;
                if (opt.glyphsToTweak == null || opt.glyphsToTweak.Count == 0)
                {
                    _workingFile.options.Remove(opt);
                }
            }
        }

        private void PruneConfig()
        {
            EnsureWorkingFile();

            int removed = 0;
            for (int i = 0; i < _workingFile.options.Count; i++)
            {
                FontTweakOptions opt = _workingFile.options[i];
                if (opt == null || opt.glyphsToTweak == null)
                {
                    continue;
                }

                string fontName = opt.fontName;
                removed += opt.glyphsToTweak.RemoveAll(g =>
                {
                    if (g == null)
                    {
                        return true;
                    }

                    uint u;
                    GlyphMetrics def;
                    bool hasPixels = g.additionalSolidPixels != null && g.additionalSolidPixels.Length > 0;
                    return g.glyph != null && g.TryGetUnicode(out u)
                        && !hasPixels
                        && CyrillicPlusBasePlugin.TryGetDefaultMetrics(fontName, u, out def)
                        && CyrillicPlusBasePlugin.MetricsEqual(def, g.glyph.metrics);
                });
            }
            _workingFile.RemoveEmptyEntries();

            if (removed > 0)
            {
                _fileDirty = true;
            }
            SetStatus("Pruned " + removed + " redundant entr" + (removed == 1 ? "y" : "ies") + "; " + _workingFile.CountGlyphs() + " remain.", Accent);
        }

        private FontTweakFile BuildSessionSubset()
        {
            FontTweakFile subset = new FontTweakFile();
            if (_workingFile == null || _workingFile.options == null)
            {
                return subset;
            }

            for (int i = 0; i < _workingFile.options.Count; i++)
            {
                FontTweakOptions opt = _workingFile.options[i];
                if (opt == null || opt.glyphsToTweak == null)
                {
                    continue;
                }

                for (int j = 0; j < opt.glyphsToTweak.Count; j++)
                {
                    NewGlyphData g = opt.glyphsToTweak[j];
                    uint unicode;
                    if (g == null || g.glyph == null || !g.TryGetUnicode(out unicode))
                    {
                        continue;
                    }
                    if (!_sessionEdited.Contains(opt.fontName + ":" + unicode))
                    {
                        continue;
                    }

                    uint glyphIndex;
                    uint.TryParse(g.glyphIndex, NumberStyles.Integer, CultureInfo.InvariantCulture, out glyphIndex);

                    NewGlyphData subsetData = subset.GetOrAddFont(opt.fontName).SetGlyph(unicode, glyphIndex, g.glyph.metrics);
                    if (g.additionalSolidPixels != null)
                    {
                        subsetData.additionalSolidPixels = (byte[])g.additionalSolidPixels.Clone();
                    }
                }
            }
            return subset;
        }

        private int GetTweakedCountForFont(string fontName)
        {
            FontTweakOptions opt = _workingFile != null ? _workingFile.FindFont(fontName) : null;
            return opt != null && opt.glyphsToTweak != null ? opt.glyphsToTweak.Count : 0;
        }

        private int ExtractFontSize(string fontName)
        {
            if (string.IsNullOrEmpty(fontName))
            {
                return 24;
            }
            string digits = new string(fontName.Where(char.IsDigit).ToArray());
            int size;
            return int.TryParse(digits, out size) ? size : 24;
        }

        private static string Fmt(float v)
        {
            return v.ToString("0.##", CultureInfo.InvariantCulture);
        }

        private static Color WithAlpha(Color c, float a)
        {
            return new Color(c.r, c.g, c.b, a);
        }

        private void SetStatus(string msg, Color color)
        {
            _statusMessage = msg;
            _statusColor = color;
        }

        // ── File browser ─────────────────────────────────────────────────
        private void OpenFileBrowser(bool saveMode)
        {
            _isSaveMode = saveMode;
            _isFileDialogOpen = true;
            if (string.IsNullOrEmpty(_currentBrowserDir) || !Directory.Exists(_currentBrowserDir))
            {
                _currentBrowserDir = BepInEx.Paths.PluginPath;
            }
        }

        private void DrawFileBrowserWindow(int id)
        {
            GUILayout.BeginVertical();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Plugins Folder"))
            {
                _currentBrowserDir = BepInEx.Paths.PluginPath;
            }
            if (GUILayout.Button("Desktop"))
            {
                _currentBrowserDir = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            }
            if (GUILayout.Button("Documents"))
            {
                _currentBrowserDir = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            }
            if (GUILayout.Button("Drives"))
            {
                _currentBrowserDir = "";
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("Path:", GUILayout.Width(40));
            _currentBrowserDir = GUILayout.TextField(_currentBrowserDir ?? "");
            GUILayout.EndHorizontal();

            _browserScroll = GUILayout.BeginScrollView(_browserScroll, GUI.skin.box, GUILayout.Height(300));

            string navigateTo = null;
            try
            {
                if (string.IsNullOrEmpty(_currentBrowserDir))
                {
                    DriveInfo[] drives = DriveInfo.GetDrives();
                    for (int i = 0; i < drives.Length; i++)
                    {
                        if (drives[i].IsReady && GUILayout.Button("[Drive] " + drives[i].Name))
                        {
                            navigateTo = drives[i].RootDirectory.FullName;
                        }
                    }
                }
                else if (Directory.Exists(_currentBrowserDir))
                {
                    DirectoryInfo parent = Directory.GetParent(_currentBrowserDir);
                    if (parent != null)
                    {
                        if (GUILayout.Button(".. (Parent Directory)"))
                        {
                            navigateTo = parent.FullName;
                        }
                    }
                    else
                    {
                        if (GUILayout.Button(".. (Drive List)"))
                        {
                            navigateTo = "";
                        }
                    }

                    string[] dirs = Directory.GetDirectories(_currentBrowserDir);
                    GUI.color = AccentSoft;
                    for (int i = 0; i < dirs.Length; i++)
                    {
                        if (GUILayout.Button("[Folder] " + Path.GetFileName(dirs[i])))
                        {
                            navigateTo = dirs[i];
                        }
                    }
                    GUI.color = Color.white;

                    string[] files = Directory.GetFiles(_currentBrowserDir, "*.json");
                    for (int i = 0; i < files.Length; i++)
                    {
                        if (GUILayout.Button(Path.GetFileName(files[i])))
                        {
                            _targetFileName = Path.GetFileName(files[i]);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                GUILayout.Label("Access error: " + ex.Message);
            }
            GUI.color = Color.white;
            GUILayout.EndScrollView();

            if (navigateTo != null)
            {
                _currentBrowserDir = navigateTo;
                _browserScroll = Vector2.zero;
                GUI.FocusControl(null);
            }

            GUILayout.BeginHorizontal();
            GUILayout.Label("File Name:", GUILayout.Width(75));
            _targetFileName = GUILayout.TextField(_targetFileName ?? "");
            GUILayout.EndHorizontal();

            if (!_isSaveMode)
            {
                _mergeOnLoad = GUILayout.Toggle(_mergeOnLoad, "Merge into the current config instead of replacing it");
            }
            else
            {
                _saveSessionOnly = GUILayout.Toggle(_saveSessionOnly,
                    "Save only glyphs edited in this session (" + _sessionEdited.Count + ") instead of the whole config (" + _workingFile.CountGlyphs() + ")");
            }

            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            GUI.color = GoodColor;
            if (GUILayout.Button(_isSaveMode ? "Save File" : "Load File", GUILayout.Height(28)))
            {
                ExecuteFileAction();
            }
            GUI.color = Color.white;
            if (GUILayout.Button("Cancel", GUILayout.Height(28), GUILayout.Width(100)))
            {
                _isFileDialogOpen = false;
            }
            GUILayout.EndHorizontal();

            GUILayout.EndVertical();
            GUI.DragWindow(new Rect(0, 0, 10000, 22));
        }

        private void ExecuteFileAction()
        {
            if (string.IsNullOrEmpty(_currentBrowserDir) || string.IsNullOrEmpty(_targetFileName))
            {
                SetStatus("Please specify a valid folder and file name.", BadColor);
                return;
            }

            if (!_targetFileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                _targetFileName += ".json";
            }

            string fullPath = Path.Combine(_currentBrowserDir, _targetFileName);

            if (_isSaveMode)
            {
                if (SaveToPath(fullPath))
                {
                    _isFileDialogOpen = false;
                }
            }
            else
            {
                if (LoadFromPath(fullPath, _mergeOnLoad))
                {
                    _isFileDialogOpen = false;
                }
            }
        }

        private bool SaveToPath(string fullPath)
        {
            try
            {
                EnsureWorkingFile();

                FontTweakFile source = _saveSessionOnly ? BuildSessionSubset() : _workingFile;
                FontTweakFile minimal = CyrillicAPI.ToMinimalTweakFile(source);
                string json = CyrillicAPI.SerializeTweakFile(minimal);
                File.WriteAllText(fullPath, json, new UTF8Encoding(false));

                _lastSavedPath = fullPath;
                _fileDirty = false;

                int written = minimal.CountGlyphs();
                int skipped = source.CountGlyphs() - written;
                SetStatus("Wrote " + written + " glyph(s) to " + fullPath
                    + (skipped > 0 ? " (" + skipped + " entries equal to defaults were skipped)" : "")
                    + (_saveSessionOnly ? " [session edits only]" : " [whole config]"), GoodColor);
                return true;
            }
            catch (Exception ex)
            {
                SetStatus("File error: " + ex.Message, BadColor);
                return false;
            }
        }

        private bool LoadFromPath(string fullPath, bool merge)
        {
            try
            {
                if (!File.Exists(fullPath))
                {
                    SetStatus("File not found!", BadColor);
                    return false;
                }

                FontTweakFile loaded = CyrillicAPI.ParseTweakFile(File.ReadAllText(fullPath, Encoding.UTF8));
                if (loaded == null)
                {
                    SetStatus("The file is empty or is not a valid font tweak json.", BadColor);
                    return false;
                }

                EnsureWorkingFile();
                if (merge)
                {
                    _workingFile.Merge(loaded);
                }
                else
                {
                    _workingFile = loaded;
                    CyrillicPlusBasePlugin.fontTweakFile = _workingFile;
                    _sessionEdited.Clear();
                }

                int fonts = CyrillicPlusBasePlugin.ApplyTweakFileToAllFonts(_workingFile);
                CyrillicPlusBasePlugin.InvalidateFontCache();

                ClearBitmapCache();
                _undo.Clear();
                _redo.Clear();
                _fileDirty = merge;
                if (!merge)
                {
                    _lastSavedPath = fullPath;
                }

                CyrillicPlusBasePlugin.UpdateAllTextComponents();
                CyrillicPlusBasePlugin.RefreshAllCookedTexts();
                RebuildFontCodes();
                SelectCharacter();

                SetStatus((merge ? "Merged " : "Loaded ") + fullPath + " (" + fonts + " fonts updated).", Accent);
                return true;
            }
            catch (Exception ex)
            {
                SetStatus("File error: " + ex.Message, BadColor);
                return false;
            }
        }

        // ── Small GUI helpers ────────────────────────────────────────────
        private static void DrawRectOutline(Rect r, float thickness)
        {
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, thickness), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x, r.y + r.height - thickness, r.width, thickness), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x, r.y, thickness, r.height), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x + r.width - thickness, r.y, thickness, r.height), Texture2D.whiteTexture);
        }
    }
}