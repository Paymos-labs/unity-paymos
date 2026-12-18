using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Paymos.Unity
{
    /// <summary>
    /// JSON value kind per RFC 8259.
    /// </summary>
    public enum PaymosJsonKind
    {
        /// <summary>JSON <c>null</c>.</summary>
        Null = 0,

        /// <summary>JSON <c>true</c> or <c>false</c>.</summary>
        Boolean = 1,

        /// <summary>JSON number (raw decimal text preserved).</summary>
        Number = 2,

        /// <summary>JSON string.</summary>
        String = 3,

        /// <summary>JSON array.</summary>
        Array = 4,

        /// <summary>JSON object.</summary>
        Object = 5
    }

    /// <summary>
    /// Zero-dependency RFC 8259 JSON value node compatible with Unity 2021.3+ (.NET Standard 2.1).
    /// </summary>
    public sealed class PaymosJsonValue
    {
        /// <summary>Shared singleton JSON <c>null</c> value.</summary>
        public static readonly PaymosJsonValue Null = new PaymosJsonValue(PaymosJsonKind.Null, null);

        /// <summary>Shared singleton JSON <c>true</c> value.</summary>
        public static readonly PaymosJsonValue True = new PaymosJsonValue(PaymosJsonKind.Boolean, true);

        /// <summary>Shared singleton JSON <c>false</c> value.</summary>
        public static readonly PaymosJsonValue False = new PaymosJsonValue(PaymosJsonKind.Boolean, false);

        private readonly object _raw;

        /// <summary>Kind of this JSON node.</summary>
        public PaymosJsonKind Kind { get; }

        private PaymosJsonValue(PaymosJsonKind kind, object raw)
        {
            Kind = kind;
            _raw = raw;
        }

        /// <summary>Creates a JSON boolean node.</summary>
        public static PaymosJsonValue FromBoolean(bool value) => value ? True : False;

        /// <summary>Creates a JSON string node (or <see cref="Null"/> if <paramref name="value"/> is null).</summary>
        public static PaymosJsonValue FromString(string value)
        {
            return value == null ? Null : new PaymosJsonValue(PaymosJsonKind.String, value);
        }

        /// <summary>Creates a JSON integer number node.</summary>
        public static PaymosJsonValue FromInt64(long value)
        {
            return new PaymosJsonValue(PaymosJsonKind.Number, value.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>Creates a JSON decimal number node.</summary>
        public static PaymosJsonValue FromDecimal(decimal value)
        {
            return new PaymosJsonValue(PaymosJsonKind.Number, value.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>Creates a JSON number node from validated raw RFC 8259 numeric text.</summary>
        internal static PaymosJsonValue FromRawNumber(string rawNumber)
        {
            return new PaymosJsonValue(PaymosJsonKind.Number, rawNumber);
        }

        /// <summary>Creates a JSON array node.</summary>
        public static PaymosJsonValue FromArray(PaymosJsonArray array)
        {
            return array == null ? Null : new PaymosJsonValue(PaymosJsonKind.Array, array);
        }

        /// <summary>Creates a JSON object node.</summary>
        public static PaymosJsonValue FromObject(PaymosJsonObject obj)
        {
            return obj == null ? Null : new PaymosJsonValue(PaymosJsonKind.Object, obj);
        }

        /// <summary>Returns the underlying string or <c>null</c> if not a JSON string.</summary>
        public string AsString() => Kind == PaymosJsonKind.String ? (string)_raw : null;

        /// <summary>Returns the raw RFC 8259 numeric text if this is a JSON number, otherwise <c>null</c>.</summary>
        public string AsRawNumber() => Kind == PaymosJsonKind.Number ? (string)_raw : null;

        /// <summary>Returns the underlying <see cref="PaymosJsonObject"/> or <c>null</c>.</summary>
        public PaymosJsonObject AsObject() => Kind == PaymosJsonKind.Object ? (PaymosJsonObject)_raw : null;

        /// <summary>Returns the underlying <see cref="PaymosJsonArray"/> or <c>null</c>.</summary>
        public PaymosJsonArray AsArray() => Kind == PaymosJsonKind.Array ? (PaymosJsonArray)_raw : null;

        /// <summary>Tries to read a JSON boolean value.</summary>
        public bool TryGetBoolean(out bool value)
        {
            if (Kind == PaymosJsonKind.Boolean)
            {
                value = (bool)_raw;
                return true;
            }
            value = false;
            return false;
        }

        /// <summary>Tries to read an exact 32-bit signed JSON integer (rejects fractions/exponents/overflow).</summary>
        public bool TryGetInt32(out int value)
        {
            if (Kind == PaymosJsonKind.Number &&
                int.TryParse((string)_raw, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value))
            {
                return true;
            }
            value = 0;
            return false;
        }

        /// <summary>Tries to read an exact 64-bit signed JSON integer (rejects fractions/exponents/overflow).</summary>
        public bool TryGetInt64(out long value)
        {
            if (Kind == PaymosJsonKind.Number &&
                long.TryParse((string)_raw, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value))
            {
                return true;
            }
            value = 0;
            return false;
        }

        /// <summary>Tries to read a JSON decimal number.</summary>
        public bool TryGetDecimal(out decimal value)
        {
            if (Kind == PaymosJsonKind.Number &&
                decimal.TryParse(
                    (string)_raw,
                    NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent,
                    CultureInfo.InvariantCulture,
                    out value))
            {
                return true;
            }
            value = 0m;
            return false;
        }

        /// <summary>Tries to read a JSON double-precision floating-point number.</summary>
        public bool TryGetDouble(out double value)
        {
            if (Kind == PaymosJsonKind.Number &&
                double.TryParse(
                    (string)_raw,
                    NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent,
                    CultureInfo.InvariantCulture,
                    out value))
            {
                return true;
            }
            value = 0d;
            return false;
        }

        /// <summary>Serializes this JSON node to compact RFC 8259 JSON text.</summary>
        public string ToJson()
        {
            var sb = new StringBuilder(64);
            PaymosJson.WriteValue(sb, this);
            return sb.ToString();
        }
    }

    /// <summary>
    /// Ordered JSON array container.
    /// </summary>
    public sealed class PaymosJsonArray
    {
        private readonly List<PaymosJsonValue> _items = new List<PaymosJsonValue>();

        /// <summary>Number of elements in the array.</summary>
        public int Count => _items.Count;

        /// <summary>Gets the element at <paramref name="index"/>.</summary>
        public PaymosJsonValue this[int index] => _items[index];

        /// <summary>Read-only view of all elements.</summary>
        public IReadOnlyList<PaymosJsonValue> Items => _items;

        /// <summary>Appends a JSON value to the array.</summary>
        public void Add(PaymosJsonValue value)
        {
            _items.Add(value ?? PaymosJsonValue.Null);
        }

        /// <summary>Serializes this array to compact RFC 8259 JSON text.</summary>
        public string ToJson() => PaymosJsonValue.FromArray(this).ToJson();
    }

    /// <summary>
    /// Insertion-ordered JSON object container with typed lookup helpers.
    /// </summary>
    public sealed class PaymosJsonObject
    {
        private readonly List<KeyValuePair<string, PaymosJsonValue>> _ordered =
            new List<KeyValuePair<string, PaymosJsonValue>>();

        private readonly Dictionary<string, int> _index = new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>Number of properties in the object.</summary>
        public int Count => _ordered.Count;

        /// <summary>Insertion-ordered properties.</summary>
        public IReadOnlyList<KeyValuePair<string, PaymosJsonValue>> Properties => _ordered;

        /// <summary>Sets or replaces a property value.</summary>
        public void Set(string key, PaymosJsonValue value)
        {
            if (key == null) throw new ArgumentNullException(nameof(key));
            var safeValue = value ?? PaymosJsonValue.Null;
            if (_index.TryGetValue(key, out var idx))
            {
                _ordered[idx] = new KeyValuePair<string, PaymosJsonValue>(key, safeValue);
            }
            else
            {
                _index[key] = _ordered.Count;
                _ordered.Add(new KeyValuePair<string, PaymosJsonValue>(key, safeValue));
            }
        }

        /// <summary>Sets a string property if non-null.</summary>
        public void SetIfNotNull(string key, string value)
        {
            if (value != null) Set(key, PaymosJsonValue.FromString(value));
        }

        /// <summary>Sets an integer property if it has a value.</summary>
        public void SetIfNotNull(string key, long? value)
        {
            if (value.HasValue) Set(key, PaymosJsonValue.FromInt64(value.Value));
        }

        /// <summary>Returns <c>true</c> if the property exists.</summary>
        public bool ContainsKey(string key) => key != null && _index.ContainsKey(key);

        /// <summary>Tries to get the raw <see cref="PaymosJsonValue"/> for <paramref name="key"/>.</summary>
        public bool TryGetValue(string key, out PaymosJsonValue value)
        {
            if (key != null && _index.TryGetValue(key, out var idx))
            {
                value = _ordered[idx].Value;
                return true;
            }
            value = null;
            return false;
        }

        /// <summary>Tries to read a non-null string property.</summary>
        public bool TryGetString(string key, out string value)
        {
            if (TryGetValue(key, out var node) && node.Kind == PaymosJsonKind.String)
            {
                value = node.AsString();
                return true;
            }
            value = null;
            return false;
        }

        /// <summary>Gets an optional string property (returns <c>null</c> when absent or JSON null).</summary>
        public string GetOptionalString(string key)
        {
            return TryGetString(key, out var value) ? value : null;
        }

        /// <summary>Tries to read an exact 32-bit signed integer property.</summary>
        public bool TryGetInt32(string key, out int value)
        {
            if (TryGetValue(key, out var node) && node.TryGetInt32(out value))
            {
                return true;
            }
            value = 0;
            return false;
        }

        /// <summary>Gets an optional 32-bit signed integer property.</summary>
        public int? GetOptionalInt32(string key)
        {
            return TryGetInt32(key, out var value) ? (int?)value : null;
        }

        /// <summary>Tries to read an exact 64-bit signed integer property.</summary>
        public bool TryGetInt64(string key, out long value)
        {
            if (TryGetValue(key, out var node) && node.TryGetInt64(out value))
            {
                return true;
            }
            value = 0;
            return false;
        }

        /// <summary>Gets an optional 64-bit signed integer property.</summary>
        public long? GetOptionalInt64(string key)
        {
            return TryGetInt64(key, out var value) ? (long?)value : null;
        }

        /// <summary>Tries to read a decimal property.</summary>
        public bool TryGetDecimal(string key, out decimal value)
        {
            if (TryGetValue(key, out var node) && node.TryGetDecimal(out value))
            {
                return true;
            }
            value = 0m;
            return false;
        }

        /// <summary>Tries to read a boolean property.</summary>
        public bool TryGetBoolean(string key, out bool value)
        {
            if (TryGetValue(key, out var node) && node.TryGetBoolean(out value))
            {
                return true;
            }
            value = false;
            return false;
        }

        /// <summary>Tries to read a nested JSON object property.</summary>
        public bool TryGetObject(string key, out PaymosJsonObject value)
        {
            if (TryGetValue(key, out var node) && node.Kind == PaymosJsonKind.Object)
            {
                value = node.AsObject();
                return true;
            }
            value = null;
            return false;
        }

        /// <summary>Tries to read a nested JSON array property.</summary>
        public bool TryGetArray(string key, out PaymosJsonArray value)
        {
            if (TryGetValue(key, out var node) && node.Kind == PaymosJsonKind.Array)
            {
                value = node.AsArray();
                return true;
            }
            value = null;
            return false;
        }

        /// <summary>
        /// Navigates a nested object property path and returns the leaf <see cref="PaymosJsonValue"/>,
        /// or <c>null</c> if any segment is missing.
        /// </summary>
        public PaymosJsonValue GetByPath(params string[] path)
        {
            if (path == null || path.Length == 0)
            {
                return null;
            }

            PaymosJsonObject current = this;
            for (var i = 0; i < path.Length; i++)
            {
                if (!current.TryGetValue(path[i], out var next))
                {
                    return null;
                }
                if (i == path.Length - 1)
                {
                    return next;
                }
                current = next.AsObject();
                if (current == null)
                {
                    return null;
                }
            }
            return null;
        }

        /// <summary>Serializes this object to compact RFC 8259 JSON text.</summary>
        public string ToJson() => PaymosJsonValue.FromObject(this).ToJson();
    }

    /// <summary>
    /// Zero-dependency RFC 8259 JSON parser and serializer.
    /// </summary>
    public static class PaymosJson
    {
        /// <summary>Maximum allowed nesting depth to guard against stack-exhaustion payloads.</summary>
        public const int MaxDepth = 64;

        /// <summary>Parses a complete RFC 8259 JSON document.</summary>
        public static PaymosJsonValue Parse(string json)
        {
            if (json == null)
            {
                throw new FormatException("JSON input must not be null.");
            }

            var parser = new Parser(json);
            var value = parser.ParseRoot();
            return value;
        }

        /// <summary>Parses a JSON object root, throwing <see cref="FormatException"/> if the root is not an object.</summary>
        public static PaymosJsonObject ParseObject(string json)
        {
            var value = Parse(json);
            if (value.Kind != PaymosJsonKind.Object)
            {
                throw new FormatException("Expected a JSON object root.");
            }
            return value.AsObject();
        }

        /// <summary>Parses a JSON array root, throwing <see cref="FormatException"/> if the root is not an array.</summary>
        public static PaymosJsonArray ParseArray(string json)
        {
            var value = Parse(json);
            if (value.Kind != PaymosJsonKind.Array)
            {
                throw new FormatException("Expected a JSON array root.");
            }
            return value.AsArray();
        }

        /// <summary>Serializes a <see cref="PaymosJsonValue"/> to compact RFC 8259 JSON.</summary>
        public static string Serialize(PaymosJsonValue value)
        {
            var sb = new StringBuilder(64);
            WriteValue(sb, value ?? PaymosJsonValue.Null);
            return sb.ToString();
        }

        /// <summary>Serializes a <see cref="PaymosJsonObject"/> to compact RFC 8259 JSON.</summary>
        public static string Serialize(PaymosJsonObject obj)
        {
            return obj == null ? "null" : obj.ToJson();
        }

        internal static void WriteValue(StringBuilder sb, PaymosJsonValue value, int depth = 0)
        {
            if (depth > MaxDepth)
            {
                throw new FormatException("JSON nesting depth exceeds maximum allowed limit.");
            }

            if (value == null || value.Kind == PaymosJsonKind.Null)
            {
                sb.Append("null");
                return;
            }

            switch (value.Kind)
            {
                case PaymosJsonKind.Boolean:
                    value.TryGetBoolean(out var b);
                    sb.Append(b ? "true" : "false");
                    break;
                case PaymosJsonKind.Number:
                    sb.Append(value.AsRawNumber());
                    break;
                case PaymosJsonKind.String:
                    WriteEscapedString(sb, value.AsString());
                    break;
                case PaymosJsonKind.Array:
                    var arr = value.AsArray();
                    sb.Append('[');
                    for (var i = 0; i < arr.Count; i++)
                    {
                        if (i > 0) sb.Append(',');
                        WriteValue(sb, arr[i], depth + 1);
                    }
                    sb.Append(']');
                    break;
                case PaymosJsonKind.Object:
                    var obj = value.AsObject();
                    sb.Append('{');
                    var props = obj.Properties;
                    for (var i = 0; i < props.Count; i++)
                    {
                        if (i > 0) sb.Append(',');
                        WriteEscapedString(sb, props[i].Key);
                        sb.Append(':');
                        WriteValue(sb, props[i].Value, depth + 1);
                    }
                    sb.Append('}');
                    break;
                default:
                    throw new FormatException("Unsupported JSON value kind.");
            }
        }

        internal static void WriteEscapedString(StringBuilder sb, string value)
        {
            sb.Append('"');
            for (var i = 0; i < value.Length; i++)
            {
                var ch = value[i];
                switch (ch)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (ch < 0x20)
                        {
                            sb.Append("\\u");
                            sb.Append(((int)ch).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            sb.Append(ch);
                        }
                        break;
                }
            }
            sb.Append('"');
        }

        private struct Parser
        {
            private readonly string _src;
            private int _pos;

            public Parser(string src)
            {
                _src = src;
                _pos = 0;
            }

            public PaymosJsonValue ParseRoot()
            {
                SkipWhitespace();
                var value = ParseValue(0);
                SkipWhitespace();
                if (_pos != _src.Length)
                {
                    throw new FormatException("Unexpected trailing characters in JSON document.");
                }
                return value;
            }

            private PaymosJsonValue ParseValue(int depth)
            {
                if (depth > MaxDepth)
                {
                    throw new FormatException("JSON nesting depth exceeds maximum allowed limit.");
                }

                SkipWhitespace();
                if (_pos >= _src.Length)
                {
                    throw new FormatException("Unexpected end of JSON input.");
                }

                var ch = _src[_pos];
                switch (ch)
                {
                    case '{': return ParseObject(depth + 1);
                    case '[': return ParseArray(depth + 1);
                    case '"': return PaymosJsonValue.FromString(ParseString());
                    case 't': return ParseLiteral("true", PaymosJsonValue.True);
                    case 'f': return ParseLiteral("false", PaymosJsonValue.False);
                    case 'n': return ParseLiteral("null", PaymosJsonValue.Null);
                    default:
                        if (ch == '-' || (ch >= '0' && ch <= '9'))
                        {
                            return ParseNumber();
                        }
                        throw new FormatException("Unexpected token in JSON input.");
                }
            }

            private PaymosJsonValue ParseObject(int depth)
            {
                _pos++; // '{'
                var obj = new PaymosJsonObject();
                SkipWhitespace();
                if (_pos < _src.Length && _src[_pos] == '}')
                {
                    _pos++;
                    return PaymosJsonValue.FromObject(obj);
                }

                while (true)
                {
                    SkipWhitespace();
                    if (_pos >= _src.Length || _src[_pos] != '"')
                    {
                        throw new FormatException("Expected string property name in JSON object.");
                    }

                    var key = ParseString();
                    SkipWhitespace();
                    if (_pos >= _src.Length || _src[_pos] != ':')
                    {
                        throw new FormatException("Expected ':' after JSON property name.");
                    }
                    _pos++;

                    var val = ParseValue(depth);
                    obj.Set(key, val);

                    SkipWhitespace();
                    if (_pos >= _src.Length)
                    {
                        throw new FormatException("Unterminated JSON object.");
                    }

                    if (_src[_pos] == '}')
                    {
                        _pos++;
                        return PaymosJsonValue.FromObject(obj);
                    }
                    if (_src[_pos] != ',')
                    {
                        throw new FormatException("Expected ',' or '}' in JSON object.");
                    }
                    _pos++;
                }
            }

            private PaymosJsonValue ParseArray(int depth)
            {
                _pos++; // '['
                var arr = new PaymosJsonArray();
                SkipWhitespace();
                if (_pos < _src.Length && _src[_pos] == ']')
                {
                    _pos++;
                    return PaymosJsonValue.FromArray(arr);
                }

                while (true)
                {
                    var val = ParseValue(depth);
                    arr.Add(val);

                    SkipWhitespace();
                    if (_pos >= _src.Length)
                    {
                        throw new FormatException("Unterminated JSON array.");
                    }

                    if (_src[_pos] == ']')
                    {
                        _pos++;
                        return PaymosJsonValue.FromArray(arr);
                    }
                    if (_src[_pos] != ',')
                    {
                        throw new FormatException("Expected ',' or ']' in JSON array.");
                    }
                    _pos++;
                }
            }

            private string ParseString()
            {
                _pos++; // opening '"'
                var sb = new StringBuilder();
                while (_pos < _src.Length)
                {
                    var ch = _src[_pos++];
                    if (ch == '"')
                    {
                        return sb.ToString();
                    }
                    if (ch < 0x20)
                    {
                        throw new FormatException("Unescaped control character in JSON string.");
                    }
                    if (ch != '\\')
                    {
                        sb.Append(ch);
                        continue;
                    }

                    if (_pos >= _src.Length)
                    {
                        throw new FormatException("Unterminated escape sequence in JSON string.");
                    }

                    var esc = _src[_pos++];
                    switch (esc)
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
                            var codeUnit = ParseHex4();
                            sb.Append((char)codeUnit);
                            break;
                        default:
                            throw new FormatException("Invalid escape character in JSON string.");
                    }
                }

                throw new FormatException("Unterminated JSON string.");
            }

            private int ParseHex4()
            {
                if (_pos + 4 > _src.Length)
                {
                    throw new FormatException("Incomplete unicode escape in JSON string.");
                }
                var val = 0;
                for (var i = 0; i < 4; i++)
                {
                    var ch = _src[_pos++];
                    int nibble;
                    if (ch >= '0' && ch <= '9') nibble = ch - '0';
                    else if (ch >= 'a' && ch <= 'f') nibble = ch - 'a' + 10;
                    else if (ch >= 'A' && ch <= 'F') nibble = ch - 'A' + 10;
                    else throw new FormatException("Invalid hex digit in unicode escape.");
                    val = (val << 4) | nibble;
                }
                return val;
            }

            private PaymosJsonValue ParseNumber()
            {
                var start = _pos;
                if (_src[_pos] == '-')
                {
                    _pos++;
                }
                if (_pos >= _src.Length)
                {
                    throw new FormatException("Invalid JSON number.");
                }

                if (_src[_pos] == '0')
                {
                    _pos++;
                    if (_pos < _src.Length && _src[_pos] >= '0' && _src[_pos] <= '9')
                    {
                        throw new FormatException("Leading zeros are not permitted in JSON numbers.");
                    }
                }
                else if (_src[_pos] >= '1' && _src[_pos] <= '9')
                {
                    while (_pos < _src.Length && _src[_pos] >= '0' && _src[_pos] <= '9')
                    {
                        _pos++;
                    }
                }
                else
                {
                    throw new FormatException("Invalid JSON number.");
                }

                if (_pos < _src.Length && _src[_pos] == '.')
                {
                    _pos++;
                    if (_pos >= _src.Length || _src[_pos] < '0' || _src[_pos] > '9')
                    {
                        throw new FormatException("Invalid fraction in JSON number.");
                    }
                    while (_pos < _src.Length && _src[_pos] >= '0' && _src[_pos] <= '9')
                    {
                        _pos++;
                    }
                }

                if (_pos < _src.Length && (_src[_pos] == 'e' || _src[_pos] == 'E'))
                {
                    _pos++;
                    if (_pos < _src.Length && (_src[_pos] == '+' || _src[_pos] == '-'))
                    {
                        _pos++;
                    }
                    if (_pos >= _src.Length || _src[_pos] < '0' || _src[_pos] > '9')
                    {
                        throw new FormatException("Invalid exponent in JSON number.");
                    }
                    while (_pos < _src.Length && _src[_pos] >= '0' && _src[_pos] <= '9')
                    {
                        _pos++;
                    }
                }

                return PaymosJsonValue.FromRawNumber(_src.Substring(start, _pos - start));
            }

            private PaymosJsonValue ParseLiteral(string literal, PaymosJsonValue value)
            {
                if (_pos + literal.Length > _src.Length ||
                    string.CompareOrdinal(_src, _pos, literal, 0, literal.Length) != 0)
                {
                    throw new FormatException("Invalid JSON literal.");
                }
                _pos += literal.Length;
                return value;
            }

            private void SkipWhitespace()
            {
                while (_pos < _src.Length)
                {
                    var ch = _src[_pos];
                    if (ch == ' ' || ch == '\t' || ch == '\r' || ch == '\n')
                    {
                        _pos++;
                    }
                    else
                    {
                        break;
                    }
                }
            }
        }
    }
}
