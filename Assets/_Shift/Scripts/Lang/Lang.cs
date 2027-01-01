using System;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;

namespace Baniantree
{
    /// <summary>
    /// Language choice. Resources/lang/&lt;code&gt;.json holds {"English": "translated"}. Game code keeps writing English:
    /// <see cref="LangText"/> labels translate what they draw, other text (3D labels) goes through <see cref="T"/>.
    /// First run follows the device language and the pick is remembered; on the web ?lang=xx wins and is remembered.
    /// Arabic, Hindi and Tamil are not offered: Unity's UI text can't join or reorder their letters.
    /// </summary>
    public static class Lang
    {
        public static readonly (string code, string name)[] All =
        {
            ("en", "English"), ("zh", "中文"), ("ja", "日本語"), ("es", "Español"), ("fr", "Français"), ("de", "Deutsch"),
            ("pt", "Português"), ("ru", "Русский"), ("id", "Bahasa Indonesia"), ("ko", "한국어"),
        };

        const string Key = "bt.lang";
        static string code;
        static LangDict dict;
        static readonly Dictionary<string, Font> fonts = new();

        /// <summary>The language changed: redraw anything that isn't a LangText.</summary>
        public static event Action Changed;

        public static string Code { get { Load(); return code; } }
        public static string Name { get { Load(); return Array.Find(All, l => l.code == code).name; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() { code = null; dict = null; fonts.Clear(); Changed = null; }

        static bool Has(string c) => c != null && Array.Exists(All, l => l.code == c);

        static void Load()
        {
            if (code != null) return;
            code = First();
            Open();
        }

        static string First()
        {
            var url = Application.absoluteURL;
            if (!string.IsNullOrEmpty(url))
            {
                var m = Regex.Match(url, @"[?&]lang=([A-Za-z]{2})");
                if (m.Success && Has(m.Groups[1].Value.ToLowerInvariant()))
                {
                    var q = m.Groups[1].Value.ToLowerInvariant();
                    PlayerPrefs.SetString(Key, q); PlayerPrefs.Save();
                    return q;
                }
            }
            var saved = PlayerPrefs.GetString(Key, "");
            return Has(saved) ? saved : Device();
        }

        static string Device() => Application.systemLanguage switch
        {
            SystemLanguage.Chinese or SystemLanguage.ChineseSimplified or SystemLanguage.ChineseTraditional => "zh",
            SystemLanguage.Japanese => "ja", SystemLanguage.Spanish => "es", SystemLanguage.French => "fr",
            SystemLanguage.German => "de", SystemLanguage.Portuguese => "pt", SystemLanguage.Russian => "ru",
            SystemLanguage.Indonesian => "id", SystemLanguage.Korean => "ko", _ => "en",
        };

        static void Open()
        {
            var a = code == "en" ? null : Resources.Load<TextAsset>("lang/" + code);
            dict = a != null ? new LangDict(a.text) : null;
        }

        public static void Set(string c, bool remember = true)
        {
            Load();
            if (!Has(c)) return;
            if (remember) { PlayerPrefs.SetString(Key, c); PlayerPrefs.Save(); }
            if (c == code) return;
            code = c;
            Open();
            LangText.RefreshAll();
            Changed?.Invoke();
        }

        /// <summary>The text in the current language, or the text itself when it isn't in the dictionary.</summary>
        public static string T(string s)
        {
            Load();
            return dict == null || string.IsNullOrEmpty(s) ? s : dict.Get(s);
        }

        /// <summary>The bundled font for a language's script (Noto subset, OFL), or null when the game's own font has its letters.</summary>
        public static Font FontFor(string c)
        {
            var file = c switch { "zh" => "NotoSansSC", "ja" => "NotoSansJP", "ko" => "NotoSansKR", _ => null };
            if (file == null) return null;
            if (!fonts.TryGetValue(c, out var f) || f == null) fonts[c] = f = Resources.Load<Font>("lang/fonts/" + file);
            return f;
        }

        public static Font CurrentFont => FontFor(Code);
    }

    /// <summary>A UI Text that draws its English text in the chosen language. <c>text</c> still reads back the English.
    /// A translation that is wider or taller than its box is drawn smaller so it stays inside.</summary>
    [AddComponentMenu("")]
    public class LangText : Text
    {
        static readonly HashSet<LangText> live = new();
        static readonly UIVertex[] quad = new UIVertex[4];

        /// <summary>Fixed language for this label (a language's own name in the picker): the text is not translated.</summary>
        public string Fixed { get => fixedCode; set { fixedCode = value; shownIn = null; } }
        string fixedCode;

        /// <summary>The label shows the chosen language's own name.</summary>
        public const string OwnName = "own";

        /// <summary>Widest a translation may be drawn, for boxes that reach under their neighbours. 0: the box.</summary>
        public float Room;

        string source = "";
        Font own;

        public override string text
        {
            get => source;
            set
            {
                value ??= "";
                bool same = value == source;
                source = value;
                if (same && shownIn == Lang.Code) return;
                Show();
            }
        }

        string shownIn;

        void Show()
        {
            shownIn = Lang.Code;
            var f = Lang.FontFor(Fixed == null || Fixed == OwnName ? shownIn : Fixed);
            if (font != null && font != f && !IsLangFont(font)) own = font;
            if (f == null) f = own;
            if (f != null && f != font) font = f;
            base.text = Shown;
        }

        static bool IsLangFont(Font f) => f == Lang.FontFor("zh") || f == Lang.FontFor("ja") || f == Lang.FontFor("ko");

        string Shown => Fixed == OwnName ? Lang.Name : Fixed != null ? source : Lang.T(source);

        protected override void OnEnable()
        {
            live.Add(this);
            if (source.Length == 0 && !string.IsNullOrEmpty(base.text)) source = base.text;
            Show();
            base.OnEnable();
        }

        protected override void OnDisable() { live.Remove(this); base.OnDisable(); }

        public static void RefreshAll()
        {
            foreach (var t in new List<LangText>(live)) if (t != null) { t.Show(); t.SetAllDirty(); }
        }

        int FitSize(string s, TextGenerationSettings g)
        {
            int size = g.fontSize;
            if (s == source || g.resizeTextForBestFit) return size;
            var box = rectTransform.rect.size;
            if (Room > 0f) box.x = Mathf.Min(box.x, Room);
            var gen = cachedTextGeneratorForLayout;
            float ppu = pixelsPerUnit;
            if (horizontalOverflow == HorizontalWrapMode.Overflow)
            {
                var free = GetGenerationSettings(Vector2.zero);
                float w = gen.GetPreferredWidth(s, free) / ppu, room = Mathf.Max(box.x, gen.GetPreferredWidth(source, free) / ppu);
                return w > room && room > 1f ? Mathf.Max(size / 2, Mathf.FloorToInt(size * room / w)) : size;
            }
            // Wrapping: shrink until the longest word fits the width and the lines fit the height.
            var wrap = GetGenerationSettings(new Vector2(box.x, 0f));
            float high = Mathf.Max(box.y, gen.GetPreferredHeight(source, wrap) / ppu);
            if (box.x < 1f || high < 1f) return size;
            var one = GetGenerationSettings(Vector2.zero);
            string longest = "";
            foreach (var word in Regex.Replace(s, "<[^<>]*>", "").Split(' ', '\n'))
                if (word.Length > longest.Length) longest = word;
            bool spaced = Lang.CurrentFont == null || Lang.Code == "ko";
            for (int n = size; n > size / 2; n--)
            {
                wrap.fontSize = one.fontSize = n;
                if ((!spaced || gen.GetPreferredWidth(longest, one) / ppu <= box.x) && gen.GetPreferredHeight(s, wrap) / ppu <= high + 1f) return n;
            }
            return Mathf.Max(1, size / 2);
        }

        // Text.OnPopulateMesh with the translated text and the fitted size.
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            if (font == null) return;
            m_DisableFontTextureRebuiltCallback = true;
            var s = Shown;
            var g = GetGenerationSettings(rectTransform.rect.size);
            g.fontSize = FitSize(s, g);
            cachedTextGenerator.PopulateWithErrors(s, g, gameObject);
            var verts = cachedTextGenerator.verts;
            float unit = 1f / pixelsPerUnit;
            vh.Clear();
            if (verts.Count > 0)
            {
                var off = new Vector2(verts[0].position.x, verts[0].position.y) * unit;
                off = PixelAdjustPoint(off) - off;
                for (int i = 0; i < verts.Count; i++)
                {
                    int k = i & 3;
                    quad[k] = verts[i];
                    quad[k].position *= unit;
                    quad[k].position += (Vector3)off;
                    if (k == 3) vh.AddUIVertexQuad(quad);
                }
            }
            m_DisableFontTextureRebuiltCallback = false;
        }
    }

    /// <summary>Finds a text in the dictionary: whole, then patterns with values ("{0} coins"), then the pieces between
    /// line breaks, rich text tags, dots and numbers.</summary>
    sealed class LangDict
    {
        sealed class Pattern { public int Letters; public string Word, From, To; public string[] Lits; public bool[] AfterLetter; public Regex Re; }

        static readonly Regex Split = new(@"\n|<[^<>]+>|\s+[·•|]\s+|^\s*[·•|]\s+|\s+[·•|]\s*$");
        static readonly Regex Number = new(@"\s*[/:]\s+|\s+/\s*|\d[\d.,:%×x/]*");
        static readonly Regex Hole = new(@"\{(\d+)\}");
        static readonly Regex Latin = new("[A-Za-z]{2}");
        static readonly Regex Edges = new(@"^([^A-Za-z{]*)(.*?)([^A-Za-z)}]*)$", RegexOptions.Singleline);
        static readonly Regex Plural = new("^(s|es|ies|y)?$");
        static readonly string log = Environment.GetEnvironmentVariable("LANG_MISS"); // tests: file that collects texts with no translation

        readonly Dictionary<string, string> words = new(), upper = new(), cache = new();
        readonly List<Pattern> patterns = new();

        public LangDict(string json)
        {
            foreach (var (k, v) in Parse(json))
            {
                words[k] = v;
                upper.TryAdd(k.ToUpperInvariant(), v);
                if (k.IndexOf('{') < 0) continue;
                var p = new Pattern { From = k, To = v, Lits = Regex.Split(k, @"\{\d+\}"), Word = "" };
                foreach (var l in p.Lits)
                {
                    foreach (var ch in l) if (char.IsLetter(ch)) p.Letters++;
                    if (l.Trim().Length > p.Word.Length) p.Word = l.Trim();
                }
                if (p.Letters >= 2) patterns.Add(p);
            }
            patterns.Sort((a, b) => b.Letters != a.Letters ? b.Letters - a.Letters : string.CompareOrdinal(a.From, b.From));
        }

        // The files are flat {"string": "string"} objects.
        static IEnumerable<(string, string)> Parse(string s)
        {
            int i = 0; string key = null; var b = new StringBuilder();
            while (i < s.Length)
            {
                if (s[i++] != '"') continue;
                b.Clear();
                while (i < s.Length && s[i] != '"')
                {
                    char c = s[i++];
                    if (c == '\\')
                    {
                        c = s[i++];
                        if (c == 'u') { c = (char)Convert.ToInt32(s.Substring(i, 4), 16); i += 4; }
                        else c = c switch { 'n' => '\n', 't' => '\t', 'r' => '\r', _ => c };
                    }
                    b.Append(c);
                }
                i++;
                if (key == null) key = b.ToString(); else { yield return (key, b.ToString()); key = null; }
            }
        }

        public string Get(string s)
        {
            if (cache.TryGetValue(s, out var r)) return r;
            r = s.Length < 2500 && Latin.IsMatch(s) ? Whole(s) : s;
            if (r == null)
            {
                r = s;
                if (!string.IsNullOrEmpty(log)) System.IO.File.AppendAllText(log, s.Replace("\n", "\\n") + "\n");
            }
            if (cache.Count > 4000) cache.Clear();
            return cache[s] = r;
        }

        string Whole(string s)
        {
            var w = Exact(s);
            if (w != null) return w;
            var b = new StringBuilder(); int at = 0; bool any = false;
            foreach (Match m in Split.Matches(s))
            {
                any |= Piece(s.Substring(at, m.Index - at), b);
                b.Append(m.Value); at = m.Index + m.Length;
            }
            any |= Piece(s.Substring(at), b);
            return any ? b.ToString() : null;
        }

        bool Piece(string s, StringBuilder b)
        {
            var core = s.Trim();
            var t = core.Length > 0 && Latin.IsMatch(core) ? Find(core, 0) : null;
            if (t == null) { b.Append(s); return false; }
            int a = s.IndexOf(core, StringComparison.Ordinal);
            b.Append(s, 0, a).Append(t).Append(s, a + core.Length, s.Length - a - core.Length);
            return true;
        }

        static bool Caps(string s) => s == s.ToUpperInvariant();

        string Exact(string s)
        {
            if (words.TryGetValue(s, out var v)) return v;
            bool caps = Caps(s);
            if (caps && upper.TryGetValue(s, out v)) return v.ToUpperInvariant();
            var m = Edges.Match(s); var mid = m.Groups[2].Value;
            // a number at the edge is left to the patterns ("Day {0}")
            if (m.Success && mid.Length > 0 && mid != s && !(m.Groups[1].Value + m.Groups[3].Value).Any(char.IsDigit))
            {
                if (words.TryGetValue(mid, out v)) return m.Groups[1].Value + v + m.Groups[3].Value;
                if (caps && upper.TryGetValue(mid, out v)) return m.Groups[1].Value + v.ToUpperInvariant() + m.Groups[3].Value;
            }
            return null;
        }

        string Find(string s, int depth)
        {
            var r = Exact(s);
            if (r != null) return r;
            bool caps = Caps(s);
            foreach (var p in patterns)
            {
                if (s.IndexOf(p.Word, caps ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) < 0) continue;
                bool raise = caps && !Caps(p.From);
                if (p.Re == null) Compile(p);
                var m = p.Re.Match(s);
                if (!m.Success || !raise && !SameCase(p, s)) continue;
                var to = raise ? p.To.ToUpperInvariant() : p.To;
                return Hole.Replace(to, h =>
                {
                    int i = int.Parse(h.Groups[1].Value);
                    if (i + 1 >= m.Groups.Count) return "";
                    var x = m.Groups[i + 1].Value;
                    if (p.AfterLetter[i] && Plural.IsMatch(x)) return "";
                    return depth < 2 && Latin.IsMatch(x) ? Find(x, depth + 1) ?? x : x;
                });
            }
            // "Level 5": every word around the numbers must be known
            var cuts = Number.Matches(s);
            if (cuts.Count == 0) return null;
            var b = new StringBuilder(); int at = 0; bool any = false;
            for (int k = 0; k <= cuts.Count; k++)
            {
                int to = k < cuts.Count ? cuts[k].Index : s.Length;
                var part = s.Substring(at, to - at);
                if (Latin.IsMatch(part))
                {
                    var core = part.Trim(); var t = Exact(core);
                    if (t == null) return null;
                    part = part.Replace(core, t); any = true;
                }
                b.Append(part);
                if (k < cuts.Count) { b.Append(cuts[k].Value); at = cuts[k].Index + cuts[k].Length; }
            }
            return any ? b.ToString() : null;
        }

        static bool SameCase(Pattern p, string s)
        {
            foreach (var l in p.Lits) if (s.IndexOf(l, StringComparison.Ordinal) < 0) return false;
            return true;
        }

        static void Compile(Pattern p)
        {
            var b = new StringBuilder("^"); p.AfterLetter = new bool[p.Lits.Length];
            for (int i = 0; i < p.Lits.Length; i++)
            {
                b.Append(Regex.Escape(p.Lits[i]));
                if (i == p.Lits.Length - 1) break;
                b.Append("(.*?)");
                p.AfterLetter[i] = p.Lits[i].Length > 0 && char.IsLetter(p.Lits[i][^1]);
            }
            p.Re = new Regex(b.Append('$').ToString(), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }
    }
}
