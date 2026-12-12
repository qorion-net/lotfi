// Copyright (c) 2026 Qorion and Lotfi contributors. MIT License. https://github.com/qorion-net/lotfi
//
// json.hpp - a minimal JSON reader for the golden files (objects, arrays, strings with escapes, numbers, true, false,
// null). Numbers are parsed with the library's locale-independent parser.
#ifndef LOTFI_TESTS_JSON_HPP
#define LOTFI_TESTS_JSON_HPP

#include <cstddef>
#include <cstdint>
#include <string>
#include <string_view>
#include <vector>

#include <lotfi/core.hpp>

namespace lotfi_test
{
/// A JSON value.
struct json_value
{
    enum class kind
    {
        null,
        boolean,
        number,
        string,
        array,
        object,
    };

    kind type = kind::null;
    bool flag = false;
    double number = 0.0;
    std::string text;
    std::vector<json_value> items;
    std::vector<std::string> keys;

    /// The member called <paramref name="key"/> of an object, or null.
    [[nodiscard]] const json_value* find(std::string_view key) const
    {
        for (std::size_t i = 0; i < keys.size(); ++i)
        {
            if (keys[i] == key)
            {
                return &items[i];
            }
        }

        return nullptr;
    }

    /// The string member called <paramref name="key"/>, or an empty string.
    [[nodiscard]] std::string string_or_empty(std::string_view key) const
    {
        const json_value* member = find(key);
        return member != nullptr && member->type == kind::string ? member->text : std::string();
    }
};

/// Recursive-descent JSON parser.
class json_parser
{
public:
    explicit json_parser(std::string_view text) : text_(text)
    {
    }

    /// Parses the whole text; on failure returns false and sets <paramref name="error"/>.
    bool parse(json_value& out, std::string& error)
    {
        skip_space();
        if (!value(out, 0))
        {
            error = error_ + " at offset " + std::to_string(position_);
            return false;
        }

        skip_space();
        if (position_ != text_.size())
        {
            error = "trailing characters at offset " + std::to_string(position_);
            return false;
        }

        return true;
    }

private:
    void skip_space()
    {
        while (position_ < text_.size() && (text_[position_] == ' ' || text_[position_] == '\t' || text_[position_] == '\n' || text_[position_] == '\r'))
        {
            ++position_;
        }
    }

    bool fail(const char* message)
    {
        error_ = message;
        return false;
    }

    bool literal(std::string_view word)
    {
        if (text_.substr(position_, word.size()) != word)
        {
            return fail("invalid literal");
        }

        position_ += word.size();
        return true;
    }

    bool value(json_value& out, int depth)
    {
        if (depth > 64)
        {
            return fail("nesting too deep");
        }

        if (position_ >= text_.size())
        {
            return fail("unexpected end");
        }

        const char c = text_[position_];
        if (c == '{')
        {
            return object(out, depth);
        }

        if (c == '[')
        {
            return array(out, depth);
        }

        if (c == '"')
        {
            out.type = json_value::kind::string;
            return string(out.text);
        }

        if (c == 't')
        {
            out.type = json_value::kind::boolean;
            out.flag = true;
            return literal("true");
        }

        if (c == 'f')
        {
            out.type = json_value::kind::boolean;
            return literal("false");
        }

        if (c == 'n')
        {
            out.type = json_value::kind::null;
            return literal("null");
        }

        return number(out);
    }

    bool object(json_value& out, int depth)
    {
        out.type = json_value::kind::object;
        ++position_;
        skip_space();
        if (position_ < text_.size() && text_[position_] == '}')
        {
            ++position_;
            return true;
        }

        for (;;)
        {
            skip_space();
            std::string key;
            if (position_ >= text_.size() || text_[position_] != '"' || !string(key))
            {
                return fail("expected a key");
            }

            skip_space();
            if (position_ >= text_.size() || text_[position_] != ':')
            {
                return fail("expected ':'");
            }

            ++position_;
            skip_space();
            json_value member;
            if (!value(member, depth + 1))
            {
                return false;
            }

            out.keys.push_back(std::move(key));
            out.items.push_back(std::move(member));
            skip_space();
            if (position_ < text_.size() && text_[position_] == ',')
            {
                ++position_;
                continue;
            }

            if (position_ < text_.size() && text_[position_] == '}')
            {
                ++position_;
                return true;
            }

            return fail("expected ',' or '}'");
        }
    }

    bool array(json_value& out, int depth)
    {
        out.type = json_value::kind::array;
        ++position_;
        skip_space();
        if (position_ < text_.size() && text_[position_] == ']')
        {
            ++position_;
            return true;
        }

        for (;;)
        {
            skip_space();
            json_value item;
            if (!value(item, depth + 1))
            {
                return false;
            }

            out.items.push_back(std::move(item));
            skip_space();
            if (position_ < text_.size() && text_[position_] == ',')
            {
                ++position_;
                continue;
            }

            if (position_ < text_.size() && text_[position_] == ']')
            {
                ++position_;
                return true;
            }

            return fail("expected ',' or ']'");
        }
    }

    static void append_utf8(std::string& out, std::uint32_t code)
    {
        if (code < 0x80)
        {
            out += static_cast<char>(code);
        }
        else if (code < 0x800)
        {
            out += static_cast<char>(0xC0 | (code >> 6));
            out += static_cast<char>(0x80 | (code & 0x3F));
        }
        else if (code < 0x10000)
        {
            out += static_cast<char>(0xE0 | (code >> 12));
            out += static_cast<char>(0x80 | ((code >> 6) & 0x3F));
            out += static_cast<char>(0x80 | (code & 0x3F));
        }
        else
        {
            out += static_cast<char>(0xF0 | (code >> 18));
            out += static_cast<char>(0x80 | ((code >> 12) & 0x3F));
            out += static_cast<char>(0x80 | ((code >> 6) & 0x3F));
            out += static_cast<char>(0x80 | (code & 0x3F));
        }
    }

    bool hex4(std::uint32_t& code)
    {
        if (position_ + 4 > text_.size())
        {
            return fail("truncated escape");
        }

        code = 0;
        for (int k = 0; k < 4; ++k)
        {
            const char h = text_[position_++];
            std::uint32_t digit = 0;
            if (h >= '0' && h <= '9')
            {
                digit = static_cast<std::uint32_t>(h - '0');
            }
            else if (h >= 'a' && h <= 'f')
            {
                digit = static_cast<std::uint32_t>(h - 'a' + 10);
            }
            else if (h >= 'A' && h <= 'F')
            {
                digit = static_cast<std::uint32_t>(h - 'A' + 10);
            }
            else
            {
                return fail("invalid escape");
            }

            code = (code << 4) | digit;
        }

        return true;
    }

    bool string(std::string& out)
    {
        ++position_;
        while (position_ < text_.size())
        {
            const char c = text_[position_++];
            if (c == '"')
            {
                return true;
            }

            if (c != '\\')
            {
                out += c;
                continue;
            }

            if (position_ >= text_.size())
            {
                break;
            }

            const char escape = text_[position_++];
            switch (escape)
            {
            case '"':
            case '\\':
            case '/':
                out += escape;
                break;
            case 'b':
                out += '\b';
                break;
            case 'f':
                out += '\f';
                break;
            case 'n':
                out += '\n';
                break;
            case 'r':
                out += '\r';
                break;
            case 't':
                out += '\t';
                break;
            case 'u':
            {
                std::uint32_t code = 0;
                if (!hex4(code))
                {
                    return false;
                }

                if (code >= 0xD800 && code <= 0xDBFF && text_.substr(position_, 2) == "\\u")
                {
                    position_ += 2;
                    std::uint32_t low = 0;
                    if (!hex4(low))
                    {
                        return false;
                    }

                    code = 0x10000 + ((code - 0xD800) << 10) + (low - 0xDC00);
                }

                append_utf8(out, code);
                break;
            }
            default:
                return fail("invalid escape");
            }
        }

        return fail("unterminated string");
    }

    bool number(json_value& out)
    {
        const std::size_t start = position_;
        while (position_ < text_.size())
        {
            const char c = text_[position_];
            if ((c >= '0' && c <= '9') || c == '-' || c == '+' || c == '.' || c == 'e' || c == 'E')
            {
                ++position_;
                continue;
            }

            break;
        }

        out.type = json_value::kind::number;
        if (position_ == start || !lotfi::detail::parse_double(text_.substr(start, position_ - start), out.number))
        {
            return fail("invalid number");
        }

        return true;
    }

    std::string_view text_;
    std::size_t position_ = 0;
    std::string error_;
};
} // namespace lotfi_test

#endif // LOTFI_TESTS_JSON_HPP
