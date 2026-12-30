#pragma once
// Pure helpers for the NowPlaying pipe protocol.
// Kept free of Windows/foobar2000 SDK headers so they can be
// unit-tested with any C++ compiler.
#include <cstddef>
#include <string>

namespace foo_nowplayingv2
{
	// Escapes a UTF-8 string for use inside a JSON string literal.
	// Control characters below 0x20 become \u00XX; " and \ use the
	// standard \" and \\ escapes. All other bytes pass through.
	inline std::string json_escape(const std::string& in)
	{
		static const char hex[] = "0123456789abcdef";
		std::string out;
		out.reserve(in.size());
		for (std::size_t i = 0; i < in.size(); ++i)
		{
			unsigned char c = static_cast<unsigned char>(in[i]);
			if (c == '"')
			{
				out += "\\\"";
			}
			else if (c == '\\')
			{
				out += "\\\\";
			}
			else if (c < 0x20)
			{
				out += "\\u00";
				out += hex[c >> 4];
				out += hex[c & 0x0F];
			}
			else
			{
				out += static_cast<char>(c);
			}
		}
		return out;
	}

	// Standard base64 encoding (RFC 4648, with padding, no line breaks).
	inline std::string base64_encode(const char* data, std::size_t size)
	{
		static const char table[] = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
		std::string out;
		out.reserve(((size + 2) / 3) * 4);
		std::size_t i = 0;
		for (; i + 3 <= size; i += 3)
		{
			unsigned long v = (static_cast<unsigned long>(static_cast<unsigned char>(data[i])) << 16)
				| (static_cast<unsigned long>(static_cast<unsigned char>(data[i + 1])) << 8)
				| static_cast<unsigned long>(static_cast<unsigned char>(data[i + 2]));
			out += table[(v >> 18) & 0x3F];
			out += table[(v >> 12) & 0x3F];
			out += table[(v >> 6) & 0x3F];
			out += table[v & 0x3F];
		}
		std::size_t remaining = size - i;
		if (remaining == 1)
		{
			unsigned long v = static_cast<unsigned long>(static_cast<unsigned char>(data[i])) << 16;
			out += table[(v >> 18) & 0x3F];
			out += table[(v >> 12) & 0x3F];
			out += "==";
		}
		else if (remaining == 2)
		{
			unsigned long v = (static_cast<unsigned long>(static_cast<unsigned char>(data[i])) << 16)
				| (static_cast<unsigned long>(static_cast<unsigned char>(data[i + 1])) << 8);
			out += table[(v >> 18) & 0x3F];
			out += table[(v >> 12) & 0x3F];
			out += table[(v >> 6) & 0x3F];
			out += "=";
		}
		return out;
	}
}