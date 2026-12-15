#pragma once

#include "context.hpp"
#include <algorithm>
#include <deque>
#include <functional>
#include <type_traits>
#include <variant>

namespace storyboard {
class ease {
    std::string_view name_;
    std::string formula_;
    explicit ease(std::string_view name) : name_(name) {}
public:
    static const ease step, linear, sine_in, sine_out, sine_in_out, quad_in, quad_out, quad_in_out,
        cubic_in, cubic_out, cubic_in_out, quart_in, quart_out, quart_in_out, quint_in, quint_out, quint_in_out,
        expo_in, expo_out, expo_in_out, circ_in, circ_out, circ_in_out, back_in, back_out, back_in_out,
        elastic_in, elastic_out, elastic_in_out, bounce_in, bounce_out, bounce_in_out;
    static ease custom(std::string_view expression) {
        if (expression.empty()) detail::reject("Custom easing requires an expression.");
        auto result = ease{"custom"};
        result.formula_ = detail::quoted(expression);
        return result;
    }
    std::string_view name() const noexcept { return name_; }
    std::string_view quoted_formula() const noexcept { return formula_; }
};
inline const ease ease::step{"step"}, ease::linear{"linear"},
    ease::sine_in{"sine-in"}, ease::sine_out{"sine-out"}, ease::sine_in_out{"sine-in-out"},
    ease::quad_in{"quad-in"}, ease::quad_out{"quad-out"}, ease::quad_in_out{"quad-in-out"},
    ease::cubic_in{"cubic-in"}, ease::cubic_out{"cubic-out"}, ease::cubic_in_out{"cubic-in-out"},
    ease::quart_in{"quart-in"}, ease::quart_out{"quart-out"}, ease::quart_in_out{"quart-in-out"},
    ease::quint_in{"quint-in"}, ease::quint_out{"quint-out"}, ease::quint_in_out{"quint-in-out"},
    ease::expo_in{"expo-in"}, ease::expo_out{"expo-out"}, ease::expo_in_out{"expo-in-out"},
    ease::circ_in{"circ-in"}, ease::circ_out{"circ-out"}, ease::circ_in_out{"circ-in-out"},
    ease::back_in{"back-in"}, ease::back_out{"back-out"}, ease::back_in_out{"back-in-out"},
    ease::elastic_in{"elastic-in"}, ease::elastic_out{"elastic-out"}, ease::elastic_in_out{"elastic-in-out"},
    ease::bounce_in{"bounce-in"}, ease::bounce_out{"bounce-out"}, ease::bounce_in_out{"bounce-in-out"};

namespace detail {
inline constexpr double measure = 1'000'000;
struct property_spec { std::string_view name; double min = -measure, max = measure; };
inline std::string interpolate(const std::optional<ease>& e) {
    if (!e) return {};
    auto text = " ease=" + quoted(e->name());
    if (!e->quoted_formula().empty()) text += " custom-expr=" + std::string(e->quoted_formula());
    return text;
}
inline std::string value_text(property_spec p, double v) { range(v, p.min, p.max, p.name); return number(v); }
inline std::string value_text(property_spec, bool v) { return v ? "#true" : "#false"; }
inline std::string value_text(property_spec, rgb v) { return color(v); }
inline std::string value_text(property_spec, blend_mode v) {
    switch (v) {
        case blend_mode::normal: return "\"normal\"";
        case blend_mode::add: return "\"add\"";
    }
    reject("Unknown blend mode.");
}
inline std::string progress_text(double from, double until) {
    range(from, 0, 1, "Segment progress from");
    range(until, 0, 1, "Segment progress until");
    if (from >= until) reject("Track segment requires progress_from < progress_until.");
    return (from == 0 ? std::string{} : " progress-from=" + number(from)) +
           (until == 1 ? std::string{} : " progress-until=" + number(until));
}
template<class V> inline void track_ease(const std::optional<ease>& e) {
    if constexpr (std::is_same_v<V, bool> || std::is_same_v<V, blend_mode>)
        if (e && e->name() != "step") reject("Discrete tracks accept only step easing.");
}
inline std::string coordinates(point2 p, std::string_view x, std::string_view y) {
    range(p.x, -measure, measure, x); range(p.y, -measure, measure, y);
    return ' ' + std::string(x) + '=' + number(p.x) + ' ' + std::string(y) + '=' + number(p.y);
}

template<class F, class B> void invoke_body(F&& callback, B& builder) {
    static_assert(std::is_void_v<std::invoke_result_t<F, B&>>, "Storyboard callbacks are synchronous and must return void.");
    try { std::invoke(std::forward<F>(callback), builder); }
    catch (const std::exception& e) { remember(e.what()); throw; }
    catch (...) { remember("C++ storyboard callback threw an unknown exception."); throw; }
}

using timestamp = std::variant<media_ms, bar_time>;
inline std::string format_time(timestamp at) { return std::visit([](auto t) { return time_text(t); }, at); }
struct interval {
    timestamp from, until;
    std::string first, last, easing;
};
struct command {
    std::string text;
    unsigned depth;
    bool block;
    std::vector<std::size_t> children;
    std::vector<interval> intervals;
};
// In-memory scene tree serialized as UVSB; only the host publishes files.
class commands {
    std::weak_ptr<session> owner_;
    std::deque<command> list_;
    std::vector<std::size_t> roots_;
    static void emit_assets(std::string& out, std::string_view node, const source_assets& assets) {
        for (const auto& [id, source] : assets)
            if (source.used) {
                out += node;
                out += ' ' + quoted(id) + " file=" + quoted("assets/" + source.author_path) + '\n';
            }
    }
    void emit(std::string& out, std::size_t index) {
        auto& n = list_[index];
        auto line = [&](unsigned depth, std::string_view text) {
            out.append(4 * depth, ' ');
            out += text;
            out += '\n';
        };
        if (n.block || !n.children.empty() || !n.intervals.empty()) {
            if (n.depth + 1 >= max_depth) reject("Storyboard source nesting limit exceeded.");
            line(n.depth, n.text + " {");
            if (!n.intervals.empty()) {
                auto& pieces = n.intervals;
                std::sort(pieces.begin(), pieces.end(), [](const auto& a, const auto& b) { return a.from < b.from; });
                const interval* previous = nullptr;
                for (const auto& piece : pieces) {
                    if (previous && piece.from < previous->until) reject("Storyboard animation intervals overlap.");
                    line(n.depth + 1, "segment from=" + format_time(piece.from) + " until=" + format_time(piece.until) +
                         " start-value=" + piece.first + " end-value=" + piece.last + piece.easing);
                    previous = &piece;
                }
            }
            for (auto child : n.children) emit(out, child);
            line(n.depth, "}");
        } else line(n.depth, n.text);
    }
public:
    explicit commands(const std::shared_ptr<session>& owner) : owner_(owner) {}
    static constexpr std::size_t top = static_cast<std::size_t>(-1);
    std::shared_ptr<session> owner() const { return require(owner_); }
    std::size_t add(std::size_t parent, std::string text, bool block = false) {
        owner();
        unsigned depth = parent == top ? 0 : list_[parent].depth + 1;
        if (depth >= max_depth || (block && depth + 1 >= max_depth)) reject("Storyboard source nesting limit exceeded.");
        auto i = list_.size();
        list_.push_back({std::move(text), depth, block, {}, {}});
        (parent == top ? roots_ : list_[parent].children).push_back(i);
        return i;
    }
    void append(std::size_t i, std::string tail) {
        owner();
        list_[i].text += tail;
    }
    void add_interval(std::size_t track, interval piece) {
        owner();
        list_[track].intervals.push_back(std::move(piece));
    }
    auto& at(std::size_t i) { owner(); return list_[i]; }
    std::string finish() {
        auto current = owner();
        std::string out = "storyboard 0\n";
        emit_assets(out, "asset", current->images);
        emit_assets(out, "video-asset", current->videos);
        for (const auto& [id, region] : current->regions)
            if (region.used) out += region.declaration + '\n';
        for (auto root : roots_) emit(out, root);
        return out;
    }
};
class handle {
    std::weak_ptr<commands> tree_;
protected:
    explicit handle(const std::shared_ptr<commands>& tree) : tree_(tree) {}
    std::shared_ptr<commands> tree() const {
        auto document = tree_.lock();
        if (!document) reject("Expired storyboard scene builder.");
        document->owner();
        return document;
    }
};
inline void unique(commands& tree, std::size_t at, std::string_view prefix) {
    for (auto child : tree.at(at).children) {
        auto& text = tree.at(child).text;
        if (text.starts_with(prefix) && (text.size() == prefix.size() || text[prefix.size()] == ' '))
            reject("Storyboard command already set: " + std::string(prefix));
    }
}
inline std::string active_text(auto from, auto until) {
    if (from >= until) reject("Active requires from < until.");
    return "active from=" + time_text(from) + " until=" + time_text(until);
}
} // namespace detail

template<class V, bool GroupAllowed> class property {
    detail::property_spec spec_;
    constexpr explicit property(detail::property_spec spec) : spec_(spec) {}
    friend struct props;
public:
    constexpr detail::property_spec spec() const noexcept { return spec_; }
};
struct props {
    static constexpr property<double, true> position_x{{"position.x"}}, position_y{{"position.y"}},
        scale_x{{"scale.x", 0}}, scale_y{{"scale.y", 0}}, rotation{{"rotation", -360'000, 360'000}};
    static constexpr property<double, false> opacity{{"opacity", 0, 1}};
    static constexpr property<bool, true> visible{{"visible"}};
    static constexpr property<bool, false> flip_x{{"flip-x"}}, flip_y{{"flip-y"}};
    static constexpr property<rgb, false> tint{{"tint"}};
    static constexpr property<blend_mode, false> blend{{"blend"}};
};
class clip_property {
    detail::property_spec spec_;
    constexpr explicit clip_property(detail::property_spec spec) : spec_(spec) {}
    friend struct clip_props;
public:
    constexpr detail::property_spec spec() const noexcept { return spec_; }
};
struct clip_props {
    static constexpr clip_property x{{"x"}}, y{{"y"}}, width{{"width", 0}}, height{{"height", 0}};
};

template<class T, class V> class track_builder : private detail::handle {
    std::size_t node_;
    detail::property_spec spec_;
    std::optional<T> previous_;
    bool outgoing_{}, segments_{};
    track_builder(const std::shared_ptr<detail::commands>& tree, std::size_t node, detail::property_spec spec)
        : detail::handle(tree), node_(node), spec_(spec) {}
    template<class, class, bool> friend class object_builder;
    template<class> friend class clip_rect_builder;
    template<class> friend class stage_part_builder;
    template<class> friend class hud_builder;
    template<class F> static void write(const std::shared_ptr<detail::commands>& t, std::size_t parent,
                                        detail::property_spec spec, F&& callback) {
        auto header = "track " + detail::quoted(spec.name);
        detail::unique(*t, parent, header);
        track_builder b{t, t->add(parent, std::move(header), true), spec};
        detail::invoke_body(std::forward<F>(callback), b);
        if (!b.previous_ || b.outgoing_) detail::reject("Track requires a key or segment; a final key cannot have outgoing easing.");
    }
public:
    track_builder(const track_builder&) = delete;
    track_builder& operator=(const track_builder&) = delete;
    template<class U> requires (std::is_same_v<V, bool> && !std::is_same_v<std::remove_cvref_t<U>, bool>)
    track_builder& key(T, U&&, std::optional<ease> = {}) = delete;
    track_builder& key(T at, V value, std::optional<ease> outgoing = {}) {
        if (segments_) detail::reject("Track cannot mix keys and segments.");
        if (previous_ && at <= *previous_) detail::reject("Track keys must be strictly increasing.");
        detail::track_ease<V>(outgoing);
        tree()->add(node_, "key at=" + detail::time_text(at) + " value=" + detail::value_text(spec_, value) + detail::interpolate(outgoing));
        previous_ = at;
        outgoing_ = outgoing.has_value();
        return *this;
    }
    template<class A, class B> requires (std::is_same_v<V, bool> &&
        (!std::is_same_v<std::remove_cvref_t<A>, bool> || !std::is_same_v<std::remove_cvref_t<B>, bool>))
    track_builder& segment(T, T, A&&, B&&, std::optional<ease> = {}, double = 0, double = 1) = delete;
    track_builder& segment(T from, T until, V first, V last, std::optional<ease> easing = {},
                           double progress_from = 0, double progress_until = 1) {
        if (previous_ && !segments_) detail::reject("Track cannot mix keys and segments.");
        if (from >= until) detail::reject("Track segment requires from < until.");
        if (previous_ && from < *previous_) detail::reject("Track segments overlap or are out of order.");
        detail::track_ease<V>(easing);
        tree()->add(node_, "segment from=" + detail::time_text(from) + " until=" + detail::time_text(until) +
                    " start-value=" + detail::value_text(spec_, first) + " end-value=" + detail::value_text(spec_, last) +
                    detail::progress_text(progress_from, progress_until) + detail::interpolate(easing));
        previous_ = until;
        segments_ = true;
        return *this;
    }
};

template<class T> class path_builder : private detail::handle {
    std::size_t node_, last_{};
    std::optional<T> previous_;
    path_builder(const std::shared_ptr<detail::commands>& tree, std::size_t node) : detail::handle(tree), node_(node) {}
    template<class, class, bool> friend class object_builder;
    path_builder& add(T at, point2 to, std::string outgoing) {
        if (!previous_ || at <= *previous_) detail::reject("Path must start once and advance in strictly increasing time.");
        auto t = tree();
        t->append(last_, std::move(outgoing));
        last_ = t->add(node_, "key at=" + detail::time_text(at) + detail::coordinates(to, "x", "y"));
        previous_ = at;
        return *this;
    }
public:
    path_builder(const path_builder&) = delete;
    path_builder& operator=(const path_builder&) = delete;
    path_builder& start(T at, point2 p) {
        if (previous_) detail::reject("Path already has its start.");
        last_ = tree()->add(node_, "key at=" + detail::time_text(at) + detail::coordinates(p, "x", "y"));
        previous_ = at;
        return *this;
    }
    path_builder& line_to(T at, point2 to, std::optional<ease> easing = {}) {
        return add(at, to, detail::interpolate(easing));
    }
    path_builder& cubic_to(T at, point2 to, point2 c1, point2 c2, std::optional<ease> easing = {}) {
        return add(at, to, detail::coordinates(c1, "c1-x", "c1-y") + detail::coordinates(c2, "c2-x", "c2-y") + detail::interpolate(easing));
    }
};
} // namespace storyboard
