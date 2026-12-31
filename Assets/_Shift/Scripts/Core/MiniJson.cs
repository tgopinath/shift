using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Shift.Core
{
    /// <summary>
    /// Small JSON reader/writer for shapes JsonUtility can't handle (Firestore's REST documents,
    /// Identity Toolkit replies). Objects become Dictionary&lt;string, object&gt;, arrays List&lt;object&gt;,
    /// numbers long or double, plus string, bool and null.
    /// </summary>
    public static class MiniJson
    {
        public static object Parse(string json)
        {
            if (json == null) return null;
            var p = new Parser(json);
            var v = p.Value();
            p.SkipWs();
            if (!p.End) throw new FormatException("Trailing characters after JSON value");
            return v;
        }

        public static bool TryParse(string json, out object value)
        {
            try { value = Parse(json); return true; }
            catch (Exception) { value = null; return false; }
        }

        public static string Serialize(object value)
        {
            var sb = new StringBuilder();
            Write(sb, value);
            return sb.ToString();
        }

        // ---------------- helpers for reading parsed trees ----------------

        public static Dictionary<string, object> Obj(object o, string key) =>
            o is Dictionary<string, object> d && d.TryGetValue(key, out var v) ? v as Dictionary<string, object> : null;

        public static string Str(object o, string key) =>
            o is Dictionary<string, object> d && d.TryGetValue(key, out var v) ? v as string : null;

        public static long Long(object o, string key, long fallback = 0)
        {
            if (!(o is Dictionary<string, object> d) || !d.TryGetValue(key, out var v)) return fallback;
            switch (v)
            {
                case long l: return l;
                case double x: return (long)x;
                case string s when long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var r): return r;
                default: return fallback;
            }
        }

        public static bool Bool(object o, string key) =>
            o is Dictionary<string, object> d && d.TryGetValue(key, out var v) && v is bool b && b;

        public static List<object> Arr(object o, string key) =>
            o is Dictionary<string, object> d && d.TryGetValue(key, out var v) ? v as List<object> : null;

        // ---------------- writer ----------------

        private static void Write(StringBuilder sb, object v)
        {
            switch (v)
            {
                case null: sb.Append("null"); return;
                case string s: Quote(sb, s); return;
                case bool b: sb.Append(b ? "true" : "false"); return;
                case int i: sb.Append(i.ToString(CultureInfo.InvariantCulture)); return;
                case long l: sb.Append(l.ToString(CultureInfo.InvariantCulture)); return;
                case byte by: sb.Append(by.ToString(CultureInfo.InvariantCulture)); return;
                case float f: sb.Append(((double)f).ToString("R", CultureInfo.InvariantCulture)); return;
                case double d: sb.Append(d.ToString("R", CultureInfo.InvariantCulture)); return;
                case IDictionary<string, object> map:
                {
                    sb.Append('{');
                    bool first = true;
                    foreach (var kv in map)
                    {
                        if (!first) sb.Append(',');
                        first = false;
                        Quote(sb, kv.Key);
                        sb.Append(':');
                        Write(sb, kv.Value);
                    }
                    sb.Append('}');
                    return;
                }
                case System.Collections.IEnumerable list:
                {
                    sb.Append('[');
                    bool first = true;
                    foreach (var x in list)
                    {
                        if (!first) sb.Append(',');
                        first = false;
                        Write(sb, x);
                    }
                    sb.Append(']');
                    return;
                }
                default: Quote(sb, v.ToString()); return;
            }
        }

        private static void Quote(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        // ---------------- parser ----------------

        private sealed class Parser
        {
            private readonly string _s;
            private int _i;
            private int _depth;

            public Parser(string s) { _s = s; }
            public bool End => _i >= _s.Length;

            public void SkipWs()
            {
                while (_i < _s.Length && char.IsWhiteSpace(_s[_i])) _i++;
            }

            public object Value()
            {
                SkipWs();
                if (End) throw new FormatException("Unexpected end of JSON");
                char c = _s[_i];
                if (c == '{') return Object();
                if (c == '[') return Array();
                if (c == '"') return String();
                if (c == 't') return Literal("true", true);
                if (c == 'f') return Literal("false", false);
                if (c == 'n') return Literal("null", null);
                return Number();
            }

            private object Literal(string word, object value)
            {
                if (string.CompareOrdinal(_s, _i, word, 0, word.Length) != 0) throw new FormatException($"Bad literal at {_i}");
                _i += word.Length;
                return value;
            }

            private Dictionary<string, object> Object()
            {
                if (++_depth > 64) throw new FormatException("JSON nested too deeply");
                var d = new Dictionary<string, object>();
                _i++; // {
                SkipWs();
                if (!End && _s[_i] == '}') { _i++; _depth--; return d; }
                while (true)
                {
                    SkipWs();
                    if (End || _s[_i] != '"') throw new FormatException($"Expected key at {_i}");
                    string key = String();
                    SkipWs();
                    if (End || _s[_i] != ':') throw new FormatException($"Expected ':' at {_i}");
                    _i++;
                    d[key] = Value();
                    SkipWs();
                    if (End) throw new FormatException("Unterminated object");
                    if (_s[_i] == ',') { _i++; continue; }
                    if (_s[_i] == '}') { _i++; break; }
                    throw new FormatException($"Expected ',' or '}}' at {_i}");
                }
                _depth--;
                return d;
            }

            private List<object> Array()
            {
                if (++_depth > 64) throw new FormatException("JSON nested too deeply");
                var list = new List<object>();
                _i++; // [
                SkipWs();
                if (!End && _s[_i] == ']') { _i++; _depth--; return list; }
                while (true)
                {
                    list.Add(Value());
                    SkipWs();
                    if (End) throw new FormatException("Unterminated array");
                    if (_s[_i] == ',') { _i++; continue; }
                    if (_s[_i] == ']') { _i++; break; }
                    throw new FormatException($"Expected ',' or ']' at {_i}");
                }
                _depth--;
                return list;
            }

            private string String()
            {
                var sb = new StringBuilder();
                _i++; // opening quote
                while (true)
                {
                    if (End) throw new FormatException("Unterminated string");
                    char c = _s[_i++];
                    if (c == '"') break;
                    if (c != '\\') { sb.Append(c); continue; }
                    if (End) throw new FormatException("Bad escape");
                    char e = _s[_i++];
                    switch (e)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (_i + 4 > _s.Length) throw new FormatException("Bad unicode escape");
                            sb.Append((char)int.Parse(_s.Substring(_i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                            _i += 4;
                            break;
                        default: throw new FormatException($"Bad escape \\{e}");
                    }
                }
                return sb.ToString();
            }

            private object Number()
            {
                int start = _i;
                if (_i < _s.Length && (_s[_i] == '-' || _s[_i] == '+')) _i++;
                bool real = false;
                while (_i < _s.Length)
                {
                    char c = _s[_i];
                    if (char.IsDigit(c)) { _i++; continue; }
                    if (c == '.' || c == 'e' || c == 'E' || c == '-' || c == '+') { real = true; _i++; continue; }
                    break;
                }
                string n = _s.Substring(start, _i - start);
                if (n.Length == 0) throw new FormatException($"Unexpected character at {start}");
                if (!real && long.TryParse(n, NumberStyles.Integer, CultureInfo.InvariantCulture, out var l)) return l;
                if (double.TryParse(n, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) return d;
                throw new FormatException($"Bad number '{n}'");
            }
        }
    }
}
