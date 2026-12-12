using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Lotfi.TestProject.Conformance
{
    /// <summary>
    /// A small JSON reader for the golden files (Unity's JsonUtility cannot read <c>null</c> in number arrays or
    /// dictionaries). Objects become <see cref="Dictionary{TKey,TValue}"/>, arrays <see cref="List{T}"/>, numbers
    /// <see cref="double"/> (parsed with the invariant culture), and <c>null</c> stays <c>null</c>.
    /// </summary>
    public static class Json
    {
        /// <summary>Parses a complete JSON document.</summary>
        /// <param name="text">The text.</param>
        /// <returns>The value.</returns>
        /// <exception cref="FormatException">The text is not valid JSON.</exception>
        public static object Parse(string text)
        {
            var reader = new Reader(text ?? throw new ArgumentNullException(nameof(text)));
            var value = reader.ReadValue(0);
            reader.SkipWhitespace();
            if (!reader.AtEnd)
            {
                throw reader.Error("unexpected text after the value");
            }

            return value;
        }

        private sealed class Reader
        {
            // The golden files nest four levels deep; the limit keeps a malformed file from recursing far.
            private const int MaxDepth = 32;

            private readonly string _text;
            private int _position;

            public Reader(string text) => _text = text;

            public bool AtEnd => _position >= _text.Length;

            public FormatException Error(string problem) =>
                new FormatException(string.Format(CultureInfo.InvariantCulture, "Invalid JSON at character {0}: {1}.", _position, problem));

            public void SkipWhitespace()
            {
                while (!AtEnd && (_text[_position] == ' ' || _text[_position] == '\t' || _text[_position] == '\n' || _text[_position] == '\r'))
                {
                    _position++;
                }
            }

            public object ReadValue(int depth)
            {
                if (depth > MaxDepth)
                {
                    throw Error("nested too deeply");
                }

                SkipWhitespace();
                if (AtEnd)
                {
                    throw Error("unexpected end");
                }

                switch (_text[_position])
                {
                    case '{':
                        return ReadObject(depth);
                    case '[':
                        return ReadArray(depth);
                    case '"':
                        return ReadString();
                    case 't':
                        Expect("true");
                        return true;
                    case 'f':
                        Expect("false");
                        return false;
                    case 'n':
                        Expect("null");
                        return null;
                    default:
                        return ReadNumber();
                }
            }

            private Dictionary<string, object> ReadObject(int depth)
            {
                var result = new Dictionary<string, object>(StringComparer.Ordinal);
                _position++;
                SkipWhitespace();
                if (Peek('}'))
                {
                    _position++;
                    return result;
                }

                while (true)
                {
                    SkipWhitespace();
                    if (!Peek('"'))
                    {
                        throw Error("expected a property name");
                    }

                    var name = ReadString();
                    SkipWhitespace();
                    Consume(':');
                    result[name] = ReadValue(depth + 1);
                    SkipWhitespace();
                    if (Peek(','))
                    {
                        _position++;
                        continue;
                    }

                    Consume('}');
                    return result;
                }
            }

            private List<object> ReadArray(int depth)
            {
                var result = new List<object>();
                _position++;
                SkipWhitespace();
                if (Peek(']'))
                {
                    _position++;
                    return result;
                }

                while (true)
                {
                    result.Add(ReadValue(depth + 1));
                    SkipWhitespace();
                    if (Peek(','))
                    {
                        _position++;
                        continue;
                    }

                    Consume(']');
                    return result;
                }
            }

            private string ReadString()
            {
                Consume('"');
                var text = new StringBuilder();
                while (true)
                {
                    if (AtEnd)
                    {
                        throw Error("unterminated string");
                    }

                    var c = _text[_position++];
                    if (c == '"')
                    {
                        return text.ToString();
                    }

                    if (c != '\\')
                    {
                        text.Append(c);
                        continue;
                    }

                    if (AtEnd)
                    {
                        throw Error("unterminated escape");
                    }

                    var escape = _text[_position++];
                    switch (escape)
                    {
                        case '"':
                        case '\\':
                        case '/':
                            text.Append(escape);
                            break;
                        case 'b':
                            text.Append('\b');
                            break;
                        case 'f':
                            text.Append('\f');
                            break;
                        case 'n':
                            text.Append('\n');
                            break;
                        case 'r':
                            text.Append('\r');
                            break;
                        case 't':
                            text.Append('\t');
                            break;
                        case 'u':
                            if (_position + 4 > _text.Length)
                            {
                                throw Error("short \\u escape");
                            }

                            text.Append((char)int.Parse(_text.Substring(_position, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                            _position += 4;
                            break;
                        default:
                            throw Error("unknown escape");
                    }
                }
            }

            private double ReadNumber()
            {
                var start = _position;
                while (!AtEnd && "+-0123456789.eE".IndexOf(_text[_position]) >= 0)
                {
                    _position++;
                }

                if (start == _position)
                {
                    throw Error("expected a value");
                }

                return double.Parse(_text.Substring(start, _position - start), NumberStyles.Float, CultureInfo.InvariantCulture);
            }

            private void Expect(string word)
            {
                if (string.CompareOrdinal(_text, _position, word, 0, word.Length) != 0)
                {
                    throw Error("expected " + word);
                }

                _position += word.Length;
            }

            private bool Peek(char c) => !AtEnd && _text[_position] == c;

            private void Consume(char c)
            {
                if (!Peek(c))
                {
                    throw Error("expected '" + c + "'");
                }

                _position++;
            }
        }
    }
}
