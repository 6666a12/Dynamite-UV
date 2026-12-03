#pragma once
#include <charconv>
#include <cmath>
#include <compare>
#include <cstdint>
#include <initializer_list>
#include <numeric>
#include <stdexcept>
#include <string>
#include <string_view>
#include <utility>

namespace storyboard {
class author_error : public std::runtime_error { using std::runtime_error::runtime_error; };
namespace detail {
inline constexpr int max_media = 86'400'000, max_bar = 1'000'000;
inline constexpr std::int64_t max_exact = 9'007'199'254'740'991LL;
inline constexpr unsigned max_depth = 16;
inline thread_local std::string* current_error = nullptr;
inline void remember(std::string_view message) {
    if (current_error && current_error->empty())
        current_error->assign(message.empty() ? "C++ storyboard authoring failed." : message.substr(0, 4096));
}
[[noreturn]] inline void reject(std::string_view message) {
    remember(message);
    throw author_error(std::string(message));
}
inline int checked_ms(std::int64_t v) {
    if (v < 0 || v > max_media) reject("Milliseconds must be in [0, 86400000].");
    return static_cast<int>(v);
}
template<class T> inline std::string decimal(T v) {
    char buffer[32];
    auto [end, ec] = std::to_chars(buffer, buffer + sizeof buffer, v);
    if (ec != std::errc{}) reject("Could not format an integer.");
    return {buffer, end};
}
template<class T> inline T read_integer(std::string_view field) {
    if (field.empty()) reject("Empty numeric field in host reply.");
    T value{};
    auto [end, ec] = std::from_chars(field.data(), field.data() + field.size(), value);
    if (ec != std::errc{} || end != field.data() + field.size()) reject("Invalid integer in host reply.");
    return value;
}
inline double read_number(std::string_view field) {
    if (field.empty()) reject("Empty numeric field in host reply.");
    double value{};
    auto [end, ec] = std::from_chars(field.data(), field.data() + field.size(), value, std::chars_format::general);
    if (ec != std::errc{} || end != field.data() + field.size() || !std::isfinite(value)) reject("Invalid host number.");
    return value;
}
inline std::string number(double v) {
    if (!std::isfinite(v)) reject("A storyboard number must be finite.");
    if (v == 0) return "0";
    // Fixed notation: the UVSB subset has no exponents.
    char buffer[384];
    auto [end, ec] = std::to_chars(buffer, buffer + sizeof buffer, v, std::chars_format::fixed);
    if (ec != std::errc{}) reject("Could not format a storyboard number.");
    return {buffer, end};
}
// Two unsigned limbs suffice for products of two 53-bit values.
struct wide { std::uint64_t high, low; auto operator<=>(const wide&) const = default; };
inline wide product(std::uint64_t a, std::uint64_t b) noexcept {
    constexpr std::uint64_t mask = 0xffffffff;
    auto lo = (a & mask) * (b & mask);
    auto mid = (a >> 32) * (b & mask) + (lo >> 32);
    auto cross = (a & mask) * (b >> 32) + (mid & mask);
    return {(a >> 32) * (b >> 32) + (mid >> 32) + (cross >> 32), (cross << 32) | (lo & mask)};
}
inline wide add(wide a, wide b) {
    auto low = a.low + b.low;
    return {a.high + b.high + (low < a.low), low};
}
inline wide subtract(wide a, wide b) { return {a.high - b.high - (a.low < b.low), a.low - b.low}; }
inline std::pair<wide, std::uint64_t> divide(wide value, std::uint64_t divisor) {
    wide q{};
    std::uint64_t r = 0;
    auto visit = [&](std::uint64_t limb, std::uint64_t& result) {
        for (int bit = 63; bit >= 0; --bit) {
            r = (r << 1) | ((limb >> bit) & 1);
            if (r >= divisor) { r -= divisor; result |= std::uint64_t{1} << bit; }
        }
    };
    visit(value.high, q.high); visit(value.low, q.low);
    return {q, r};
}
}
class ms_duration {
    int v_{};
public:
    ms_duration() = default;
    explicit ms_duration(std::int64_t value) : v_(detail::checked_ms(value)) {}
    int value() const noexcept { return v_; }
    auto operator<=>(const ms_duration&) const = default;
};
class media_ms {
    int v_{};
public:
    media_ms() = default;
    explicit media_ms(std::int64_t value) : v_(detail::checked_ms(value)) {}
    int value() const noexcept { return v_; }
    auto operator<=>(const media_ms&) const = default;
};
inline media_ms operator+(media_ms t, ms_duration d) { return media_ms{t.value() + d.value()}; }
class bar_time {
    std::int64_t b_{}, n_{}, d_{1};
public:
    bar_time() = default;
    explicit bar_time(std::int64_t bar, std::int64_t numerator = 0, std::int64_t denominator = 1) {
        if (bar < 0 || bar > detail::max_exact || denominator <= 0 || numerator < 0 || numerator >= denominator)
            detail::reject("Invalid nonnegative bar position or proper fraction.");
        auto g = std::gcd(numerator, denominator);
        if (denominator / g > detail::max_exact) detail::reject("Reduced bar denominator exceeds the v2 range.");
        b_ = bar; n_ = numerator / g; d_ = denominator / g;
    }
    std::int64_t bar() const noexcept { return b_; }
    std::int64_t numerator() const noexcept { return n_; }
    std::int64_t denominator() const noexcept { return d_; }
    std::string to_string() const {
        auto s = detail::decimal(b_);
        if (n_) s += '+' + detail::decimal(n_) + '/' + detail::decimal(d_);
        return s;
    }
    bool operator==(const bar_time&) const = default;
    std::strong_ordering operator<=>(const bar_time& rhs) const noexcept {
        if (b_ != rhs.b_) return b_ <=> rhs.b_;
        return detail::product(n_, rhs.d_) <=> detail::product(rhs.n_, d_);
    }
};
class bar_duration {
    bar_time v_;
public:
    bar_duration() = default;
    explicit bar_duration(std::int64_t n, std::int64_t d = 1) {
        if (n < 0 || d <= 0) detail::reject("Invalid nonnegative bar duration.");
        v_ = bar_time{n / d, n % d, d};
    }
    std::int64_t whole_bars() const noexcept { return v_.bar(); }
    std::int64_t numerator() const noexcept { return v_.numerator(); }
    std::int64_t denominator() const noexcept { return v_.denominator(); }
    std::string to_string() const { return v_.to_string(); }
    auto operator<=>(const bar_duration&) const = default;
};
inline bar_time operator+(bar_time at, bar_duration duration) {
    using namespace detail;
    auto whole = at.bar() + duration.whole_bars();
    const auto g = std::gcd(at.denominator(), duration.denominator());
    auto d = product(at.denominator(), duration.denominator() / g);
    auto n = add(product(at.numerator(), duration.denominator() / g),
                 product(duration.numerator(), at.denominator() / g));
    if (n >= d) { ++whole; n = subtract(n, d); }
    if (n == wide{}) return bar_time{whole};
    // With reduced operands, only a divisor of the common gcd can cancel.
    auto cancel = std::gcd(divide(n, g).second, static_cast<std::uint64_t>(g));
    auto reduced = divide(d, cancel).first;
    if (reduced.high || reduced.low > static_cast<std::uint64_t>(max_exact))
        reject("Sum has a reduced bar denominator outside the v2 range.");
    return bar_time{whole, static_cast<std::int64_t>(divide(n, cancel).first.low), static_cast<std::int64_t>(reduced.low)};
}
struct point2 { double x, y; };
struct rgb { std::uint8_t r, g, b; bool operator==(const rgb&) const = default; };
struct rgba { std::uint8_t r, g, b, a; };
enum class blend_mode { normal, add };
enum class sampling_mode { linear, nearest };
enum class rounding { floor, ceiling, nearest_even };
}

namespace storyboard::detail {
inline constexpr std::string_view hex_digits = "0123456789abcdef";
template<class F> inline bool scan_utf8(std::string_view text, F&& visit) {
    for (std::size_t i = 0; i < text.size();) {
        auto first = static_cast<unsigned char>(text[i]);
        std::size_t n = first < 0x80 ? 1 : first >= 0xc2 && first <= 0xdf ? 2
            : first >= 0xe0 && first <= 0xef ? 3 : first >= 0xf0 && first <= 0xf4 ? 4 : 0;
        if (!n || n > text.size() - i) return false;
        std::uint32_t cp = n == 1 ? first : first & (0x7fu >> n);
        for (std::size_t j = 1; j < n; ++j) {
            auto b = static_cast<unsigned char>(text[i + j]);
            if ((b & 0xc0) != 0x80) return false;
            cp = (cp << 6) | (b & 0x3f);
        }
        if ((n == 2 && cp < 0x80) || (n == 3 && cp < 0x800) || (n == 4 && cp < 0x10000) ||
            (cp >= 0xd800 && cp <= 0xdfff) || cp > 0x10ffff) return false;
        visit(cp, text.substr(i, n));
        i += n;
    }
    return true;
}
inline bool valid_utf8(std::string_view text) { return scan_utf8(text, [](auto, auto) {}); }
inline std::string quoted(std::string_view text) {
    if (text.size() > 4096) reject("UVSB string token is too long.");
    std::string out = "\"";
    std::size_t chars = 2;
    bool ok = scan_utf8(text, [&](std::uint32_t cp, std::string_view bytes) {
        if (cp == '"' || cp == '\\') { out += '\\'; out += static_cast<char>(cp); chars += 2; }
        else if (cp == '\b' || cp == '\f' || cp == '\n' || cp == '\r' || cp == '\t') {
            out += '\\';
            out += cp == '\b' ? 'b' : cp == '\f' ? 'f' : cp == '\n' ? 'n' : cp == '\r' ? 'r' : 't';
            chars += 2;
        } else if (cp <= 0x1f || (cp >= 0x7f && cp <= 0x9f) || cp == 0xfeff || cp == 0x2028 || cp == 0x2029 ||
                 cp == 0x200e || cp == 0x200f || (cp >= 0x202a && cp <= 0x202e) || (cp >= 0x2066 && cp <= 0x2069)) {
            char code[8];
            auto end = std::to_chars(code, code + sizeof code, cp, 16).ptr;
            out += "\\u{"; out.append(code, end); out += '}';
            chars += 4 + static_cast<std::size_t>(end - code);
        } else { out += bytes; chars += cp > 0xffff ? 2 : 1; }
    });
    if (!ok) reject("Storyboard text must be valid UTF-8.");
    if (chars > 1024) reject("UVSB string token is too long.");
    return out + '"';
}
inline std::string color(std::initializer_list<std::uint8_t> channels) {
    constexpr std::string_view digits = "0123456789ABCDEF";
    std::string result = "\"#";
    for (auto b : channels) { result += digits[b >> 4]; result += digits[b & 15]; }
    return result + '"';
}
inline std::string color(rgb v) { return color({v.r, v.g, v.b}); }
inline std::string color(rgba v) { return color({v.r, v.g, v.b, v.a}); }
inline void range(double v, double min, double max, std::string_view what) {
    if (!std::isfinite(v) || v < min || v > max) reject(std::string(what) + " is outside its finite range.");
}
inline std::string point(point2 v) { return number(v.x) + ' ' + number(v.y); }
inline std::string time_text(media_ms v) { return decimal(v.value()); }
inline std::string time_text(ms_duration v) { return decimal(v.value()); }
inline std::string time_text(bar_time v) {
    if (v > bar_time{max_bar}) reject("Time exceeds the storyboard bar limit.");
    return quoted(v.to_string());
}
inline std::string time_text(bar_duration v) {
    if (v > bar_duration{max_bar}) reject("Duration exceeds the storyboard bar limit.");
    return quoted(v.to_string());
}
inline bar_time read_bar(std::string_view field) {
    auto plus = field.find('+');
    if (plus == field.npos) return bar_time{read_integer<std::int64_t>(field)};
    auto f = field.substr(plus + 1);
    auto slash = f.find('/');
    if (slash == f.npos) reject("Invalid bar position in host reply.");
    return bar_time{read_integer<std::int64_t>(field.substr(0, plus)), read_integer<std::int64_t>(f.substr(0, slash)),
                    read_integer<std::int64_t>(f.substr(slash + 1))};
}
}
