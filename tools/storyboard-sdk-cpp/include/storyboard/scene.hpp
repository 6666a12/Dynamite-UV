#pragma once

#include "emitter.hpp"
#include <concepts>
#include <ranges>
#include <set>
#include <unordered_set>
#include <utility>

namespace storyboard {
class backdrop {
    std::optional<rgb> color_;
    explicit backdrop(std::optional<rgb> color) : color_(color) {}
    friend class scene;
public:
    static backdrop keep() { return backdrop{{}}; }
    static backdrop replace(rgb color) { return backdrop{color}; }
};

// Exact milliseconds used only by image sequences, not by integer media-clock positions.
class sequence_ms {
    std::int64_t n_{}, d_{1};
public:
    sequence_ms() = default;
    explicit sequence_ms(std::int64_t n, std::int64_t d = 1) {
        if (n < 0 || n > detail::max_exact || d < 1 || d > detail::max_exact ||
            n / d > detail::max_media || (n / d == detail::max_media && n % d != 0))
            detail::reject("Sequence milliseconds or fraction components are out of range.");
        auto g = std::gcd(n, d);
        n_ = n / g; d_ = d / g;
    }
    std::int64_t numerator() const noexcept { return n_; }
    std::int64_t denominator() const noexcept { return d_; }
    std::string to_kdl() const {
        return d_ == 1 ? detail::decimal(n_) : detail::quoted(detail::decimal(n_) + '/' + detail::decimal(d_));
    }
};

class frame {
    image_ref image_;
    sequence_ms duration_;
    frame(const image_ref& image, sequence_ms duration) : image_(image), duration_(duration) {}
    friend class sequence;
    template<class, class, bool> friend class child_scope;
public:
    static frame of(const image_ref& image, ms_duration duration) { return of(image, sequence_ms{duration.value()}); }
    static frame of(const image_ref& image, sequence_ms duration) {
        if (duration.numerator() == 0) detail::reject("Frame duration must be positive.");
        return frame(image, duration);
    }
};
class sequence {
    bool loop_;
    sequence_ms phase_;
    std::vector<frame> frames_;
    sequence(bool loop, sequence_ms phase, const std::vector<frame>& frames) : loop_(loop), phase_(phase) {
        if (frames.empty()) detail::reject("Sequence must contain at least one frame.");
        // Preserve the immediate integer range check. A lower bound also rejects definite excess
        // for fractional sequences; the managed host validates the exact sum before publication.
        constexpr auto scale = std::uint64_t{1} << 32;
        constexpr auto limit = detail::max_media * scale;
        std::uint64_t total = 0;
        bool truncated = false;
        for (const auto& f : frames) {
            const auto n = static_cast<std::uint64_t>(f.duration_.numerator());
            const auto d = static_cast<std::uint64_t>(f.duration_.denominator());
            std::uint64_t scaled;
            if (d == 1) scaled = n * scale;
            else {
                auto [q, r] = detail::divide(detail::product(n, scale), d);
                scaled = q.low;
                truncated |= r != 0;
            }
            if (scaled > limit - total || (scaled == limit - total && truncated))
                detail::reject("Sequence duration exceeds the media timeline.");
            total += scaled;
        }
        frames_ = frames;
    }
    // grid_sequence already validated the exact uniform duration and owns this frame table.
    sequence(bool loop, sequence_ms phase, std::vector<frame>&& validated_grid)
        : loop_(loop), phase_(phase), frames_(std::move(validated_grid)) {}
    friend class scene;
    template<class, class, bool> friend class child_scope;
public:
    static sequence loop(const std::vector<frame>& frames, sequence_ms phase = {}) { return sequence(true, phase, frames); }
    static sequence once_hold(const std::vector<frame>& frames, sequence_ms phase = {}) { return sequence(false, phase, frames); }
};

// Explicit row-major grid within the source PNG, with no trailing gap.
struct grid_sheet { int x, y, cell_width, cell_height, columns, rows, gap_x{}, gap_y{}; };
enum class sequence_playback { loop, once_hold };

namespace detail {
inline constexpr std::size_t max_clip_plays = 4096; // Shared decoder's total repeat count.
inline constexpr std::size_t max_grid_frames = 262144; // SDK construction budget, not a UVSB restriction.
inline constexpr std::size_t max_compiled_texture_uses = 250000; // Shared compiler counts distinct crops per sequence.

inline void check_grid_indices(std::int64_t cell_count, const std::vector<int>& indices) {
    if (indices.empty()) reject("Grid sequence needs at least one cell index.");
    if (indices.size() > max_grid_frames) reject("A grid sequence may contain at most 262144 frame entries.");
    const bool check_distinct = indices.size() > max_compiled_texture_uses &&
        cell_count > static_cast<std::int64_t>(max_compiled_texture_uses);
    std::unordered_set<int> distinct;
    for (auto index : indices) {
        if (index < 0 || index >= cell_count) reject("Grid cell index " + decimal(index) + " is out of range.");
        if (check_distinct && distinct.insert(index).second && distinct.size() > max_compiled_texture_uses)
            reject("A grid sequence may use at most 250000 distinct cells.");
    }
}
} // namespace detail

struct gradient_stop { double at; rgba color; };
class gradient {
    point2 from_, to_;
    std::vector<gradient_stop> stops_;
    gradient(point2 from, point2 to, const std::vector<gradient_stop>& stops) : from_(from), to_(to) {
        for (auto v : {from.x, from.y, to.x, to.y}) detail::range(v, 0, 1, "Gradient endpoint");
        auto dx = to.x - from.x, dy = to.y - from.y;
        auto rounded_dx = static_cast<float>(to.x) - static_cast<float>(from.x);
        auto rounded_dy = static_cast<float>(to.y) - static_cast<float>(from.y);
        if (dx * dx + dy * dy < 1e-12 || rounded_dx * rounded_dx + rounded_dy * rounded_dy < 1e-12f)
            detail::reject("Gradient endpoints are too close.");
        if (stops.size() < 2 || stops.size() > 512 || stops.front().at != 0 || stops.back().at != 1)
            detail::reject("Gradient needs 2 to 512 stops and endpoints at 0 and 1.");
        double previous = -1;
        for (const auto& stop : stops) {
            detail::range(stop.at, 0, 1, "Gradient stop");
            auto rounded_distance = static_cast<double>(static_cast<float>(stop.at)) - static_cast<float>(previous);
            if ((stop.at - previous) * 511 < 1 || rounded_distance * 511 < 1)
                detail::reject("Gradient stops must be increasing and at least 1/511 apart.");
            previous = stop.at;
        }
        stops_ = stops;
    }
    template<class> friend class shape_builder;
public:
    static gradient linear(point2 from, point2 to, const std::vector<gradient_stop>& stops) { return gradient(from, to, stops); }
};

namespace detail {
template<class T> constexpr std::string_view clock_field() {
    if constexpr (std::is_same_v<T, media_ms>) return " clock=\"media-ms\"";
    else return " clock=\"bar\"";
}
template<class T> inline std::string object_tail(std::size_t parent, int order) {
    std::string tail;
    if (parent == commands::top) tail += clock_field<T>();
    if (order != 0) tail += " order=" + decimal(order);
    return tail;
}
inline std::string order_field(int order) { return order != 0 ? " order=" + decimal(order) : ""; }
inline void base(commands& tree, std::size_t parent, std::string_view name, std::string value) {
    auto prefix = "base " + quoted(name);
    unique(tree, parent, prefix);
    tree.add(parent, prefix + ' ' + value);
}
inline std::string stage_file(commands& tree, std::string_view path) {
    return quoted(tree.owner()->wire.call("stagefile", {path}, 1).at(0));
}
} // namespace detail

template<class T> class stage_part_builder : private detail::handle {
    std::size_t node_;
    stage_part_builder(const std::shared_ptr<detail::commands>& t, std::size_t node) : detail::handle(t), node_(node) {}
    template<class, class, bool> friend class object_builder;
    template<class> friend class world_builder;
    static detail::property_spec spec(std::string_view name) {
        return name == "progress" ? detail::property_spec{name, 0, 1} : detail::property_spec{name};
    }
public:
    stage_part_builder& set(std::string_view name, double value) {
        detail::base(*tree(), node_, name, detail::value_text(spec(name), value));
        return *this;
    }
    stage_part_builder& parent(std::string_view id) {
        tree()->add(node_, "parent " + detail::quoted(id)); return *this;
    }
    stage_part_builder& paint(std::string_view id) {
        tree()->add(node_, "paint " + detail::quoted(id)); return *this;
    }
    stage_part_builder& slot(int index, std::string_view surface) {
        tree()->add(node_, "slot " + detail::decimal(index) + " " + detail::quoted(surface)); return *this;
    }
    stage_part_builder& billboard() { tree()->add(node_, "billboard"); return *this; }
    stage_part_builder& albedo(std::string_view path, std::optional<double> width = {}) {
        auto t = tree();
        t->add(node_, "albedo " + detail::stage_file(*t, path) + (width ? " width=" + detail::number(*width) : ""));
        return *this;
    }
    stage_part_builder& pbr(double r, double g, double b, double metallic = 0, double roughness = 1) {
        return set("red", r).set("green", g).set("blue", b).set("metallic", metallic).set("roughness", roughness);
    }
    stage_part_builder& position(double x, double y, double z) { return set("x", x).set("y", y).set("z", z); }
    stage_part_builder& rotation(double x, double y, double z) { return set("rx", x).set("ry", y).set("rz", z); }
    stage_part_builder& scale(double x, double y, double z) { return set("sx", x).set("sy", y).set("sz", z); }
    stage_part_builder& uniform(std::string_view name, double value) { return set("u." + std::string(name), value); }
    stage_part_builder& texture(std::string_view name, std::string_view path) {
        auto t = tree();
        auto prefix = "texture " + detail::quoted(name);
        detail::unique(*t, node_, prefix);
        t->add(node_, prefix + " file=" + detail::stage_file(*t, path));
        return *this;
    }
    stage_part_builder& vertex(double x, double y, double z, double u, double v, double nx, double ny, double nz) {
        std::string line = "vertex";
        for (double n : {x,y,z,u,v,nx,ny,nz}) line += " " + detail::number(n);
        tree()->add(node_, std::move(line));
        return *this;
    }
    stage_part_builder& triangle(int a, int b, int c) {
        tree()->add(node_, "triangle " + detail::decimal(a) + " " + detail::decimal(b) + " " + detail::decimal(c));
        return *this;
    }
    template<class F> stage_part_builder& track(std::string_view name, F&& callback) {
        track_builder<T, double>::write(tree(), node_, spec(name), std::forward<F>(callback));
        return *this;
    }
    template<class F> stage_part_builder& progress(F&& callback) { return track("progress", std::forward<F>(callback)); }
};

template<class T> class world_builder : private detail::handle {
    std::size_t node_;
    world_builder(const std::shared_ptr<detail::commands>& t, std::size_t node) : detail::handle(t), node_(node) {}
    template<class> friend class shape_builder;
    using part = stage_part_builder<T>;
    part add(std::string kind, std::string_view id, std::string_view shader = {}, std::string_view file = {},
             std::string_view animation = {}) {
        auto t = tree();
        detail::check_id(id);
        auto header = kind + " " + detail::quoted(id);
        if (!shader.empty()) header += " shader=" + detail::stage_file(*t, shader);
        if (kind == "instance") header += " use=" + detail::quoted(file);
        if (kind == "model" || kind == "model-def") header += " file=" + detail::stage_file(*t, file);
        if (!animation.empty()) header += " animation=" + detail::quoted(animation);
        return {t, t->add(node_, std::move(header), true)};
    }
public:
    part node(std::string_view id) { return add("node", id); }
    part surface(std::string_view id, std::string_view shader = {}) { return add("surface", id, shader); }
    part define_mesh(std::string_view id) { return add("mesh-def", id); }
    void define_model(std::string_view id, std::string_view file) { add("model-def", id, {}, file); }
    part instance(std::string_view id, std::string_view use, std::string_view animation = {}, std::string_view shader = {}) {
        return add("instance", id, shader, use, animation);
    }
    template<class F> void instances(std::string_view prefix, std::string_view use, int count, F&& configure,
                                     std::string_view animation = {}, std::string_view shader = {}) {
        if (count < 0) detail::reject("Negative instance count.");
        // The callback may mutate the strings backing its caller's views.
        const std::string base(prefix), prototype(use), clip(animation), material(shader);
        for (int i = 0; i < count; ++i) {
            auto item = instance(base + detail::decimal(i), prototype, clip, material);
            detail::invoke_body([&](part& p) -> decltype(auto) { return std::invoke(configure, i, p); }, item);
        }
    }
    part image_plane(std::string_view id, std::string_view path, double width) {
        auto item = plane(id);
        item.albedo(path, width);
        return item;
    }
    part camera(std::string_view id) { return add("camera", id); }
    part sun(std::string_view id) { return add("sun", id); }
    part point(std::string_view id) { return add("point", id); }
    part spot(std::string_view id) { return add("spot", id); }
    part box(std::string_view id, std::string_view shader = {}) { return add("box", id, shader); }
    part plane(std::string_view id, std::string_view shader = {}) { return add("plane", id, shader); }
    part mesh(std::string_view id, std::string_view shader = {}) { return add("mesh", id, shader); }
    part model(std::string_view id, std::string_view file, std::string_view animation = {}, std::string_view shader = {}) {
        return add("model", id, shader, file, animation);
    }
};

template<class T, class Self, bool Group> class object_builder : private detail::handle {
    Self& self() noexcept { return static_cast<Self&>(*this); }
    void base_value(detail::property_spec spec, auto value) {
        detail::base(*tree(), node_, spec.name, detail::value_text(spec, value));
    }
    void interval(detail::property_spec spec, T from, T until, auto initial, auto final, std::optional<ease> easing) {
        if (from >= until) detail::reject("Animation interval requires from < until.");
        (void)detail::time_text(until);
        auto t = tree();
        if (spec.name == "position.x" || spec.name == "position.y") detail::unique(*t, node_, "path");
        auto name = "track " + detail::quoted(spec.name);
        auto index = detail::commands::top;
        for (auto child : t->at(node_).children) {
            if (t->at(child).text == name) {
                if (t->at(child).intervals.empty()) detail::reject("Interval helper conflicts with an explicit track.");
                index = child;
                break;
            }
        }
        if (index == detail::commands::top) index = t->add(node_, std::move(name), true);
        t->add_interval(index, {from, until, detail::value_text(spec, initial), detail::value_text(spec, final), detail::interpolate(easing)});
    }
protected:
    std::size_t node_;
    using detail::handle::tree;
    object_builder(const std::shared_ptr<detail::commands>& t, std::size_t node) : detail::handle(t), node_(node) {}
public:
    Self& active(T from, T until) {
        auto t = tree(); detail::unique(*t, node_, "active"); t->add(node_, detail::active_text(from, until)); return self();
    }
    Self& position(double x, double y) { base_value(props::position_x.spec(), x); base_value(props::position_y.spec(), y); return self(); }
    Self& scale(double x, double y) { base_value(props::scale_x.spec(), x); base_value(props::scale_y.spec(), y); return self(); }
    Self& rotation(double v) { base_value(props::rotation.spec(), v); return self(); }
    Self& visible(bool v) { base_value(props::visible.spec(), v); return self(); }
    Self& opacity(double v) requires (!Group) { base_value(props::opacity.spec(), v); return self(); }
    Self& tint(rgb v) requires (!Group) { base_value(props::tint.spec(), v); return self(); }
    Self& flip_x(bool v) requires (!Group) { base_value(props::flip_x.spec(), v); return self(); }
    Self& flip_y(bool v) requires (!Group) { base_value(props::flip_y.spec(), v); return self(); }
    stage_part_builder<T> filter(std::string_view id, std::string_view shader) requires (Group) {
        auto t = tree();
        detail::check_id(id);
        return {t, t->add(node_, "filter " + detail::quoted(id) + " shader=" + detail::stage_file(*t, shader), true)};
    }
    stage_part_builder<T> material(std::string_view shader) requires (!Group) {
        auto t = tree();
        detail::unique(*t, node_, "scene3d");
        detail::unique(*t, node_, "material");
        return {t, t->add(node_, "material \"surface\" shader=" + detail::stage_file(*t, shader), true)};
    }
    Self& pivot(double u, double v) requires (!Group) {
        detail::range(u, 0, 1, "Pivot U"); detail::range(v, 0, 1, "Pivot V");
        detail::base(*tree(), node_, "pivot", detail::point({u, v}));
        return self();
    }
    Self& blend(blend_mode mode) requires (!Group) {
        if (mode != blend_mode::normal && mode != blend_mode::add) detail::reject("Unknown blend mode.");
        detail::base(*tree(), node_, "blend", mode == blend_mode::normal ? "\"normal\"" : "\"add\""); return self();
    }
    template<class V, bool GroupAllowed, class F> requires (!Group || GroupAllowed)
    Self& track(property<V, GroupAllowed> prop, F&& callback) {
        auto t = tree();
        auto spec = prop.spec();
        if (spec.name == "position.x" || spec.name == "position.y") detail::unique(*t, node_, "path");
        track_builder<T, V>::write(t, node_, spec, std::forward<F>(callback));
        return self();
    }
    template<class F> Self& path(F&& callback) {
        auto t = tree();
        detail::unique(*t, node_, "path");
        detail::unique(*t, node_, "track \"position.x\"");
        detail::unique(*t, node_, "track \"position.y\"");
        path_builder<T> b{t, t->add(node_, "path", true)};
        detail::invoke_body(std::forward<F>(callback), b);
        if (!b.previous_) detail::reject("Path requires a start key.");
        return self();
    }
    Self& move(T start, T end, point2 from, point2 to, std::optional<ease> e = {}) {
        move_x(start, end, from.x, to.x, e); return move_y(start, end, from.y, to.y, e);
    }
    Self& move_x(T start, T end, double from, double to, std::optional<ease> e = {}) {
        interval(props::position_x.spec(), start, end, from, to, e); return self();
    }
    Self& move_y(T start, T end, double from, double to, std::optional<ease> e = {}) {
        interval(props::position_y.spec(), start, end, from, to, e); return self();
    }
    Self& scale_to(T start, T end, double from, double to, std::optional<ease> e = {}) {
        scale_x_to(start, end, from, to, e); return scale_y_to(start, end, from, to, e);
    }
    Self& scale_x_to(T start, T end, double from, double to, std::optional<ease> e = {}) {
        interval(props::scale_x.spec(), start, end, from, to, e); return self();
    }
    Self& scale_y_to(T start, T end, double from, double to, std::optional<ease> e = {}) {
        interval(props::scale_y.spec(), start, end, from, to, e); return self();
    }
    Self& rotate(T start, T end, double from, double to, std::optional<ease> e = {}) {
        interval(props::rotation.spec(), start, end, from, to, e); return self();
    }
    Self& fade(T start, T end, double from, double to, std::optional<ease> e = {}) requires (!Group) {
        interval(props::opacity.spec(), start, end, from, to, e); return self();
    }
    Self& tint_to(T start, T end, rgb from, rgb to, std::optional<ease> e = {}) requires (!Group) {
        interval(props::tint.spec(), start, end, from, to, e); return self();
    }
};

template<class T> class sprite_builder : public object_builder<T, sprite_builder<T>, false> {
    using base = object_builder<T, sprite_builder<T>, false>;
    using base::base;
    template<class, class, bool> friend class child_scope;
public:
    sprite_builder& sampling(sampling_mode mode) {
        if (mode != sampling_mode::linear && mode != sampling_mode::nearest) detail::reject("Unknown sampling mode.");
        detail::base(*this->tree(), this->node_, "sampling", mode == sampling_mode::linear ? "\"linear\"" : "\"nearest\"");
        return *this;
    }
};
template<class T> class shape_builder : public object_builder<T, shape_builder<T>, false> {
    using base = object_builder<T, shape_builder<T>, false>;
    using base::base;
    template<class, class, bool> friend class child_scope;
public:
    world_builder<T> scene3d() {
        auto t = this->tree();
        detail::unique(*t, this->node_, "scene3d");
        detail::unique(*t, this->node_, "material");
        return {t, t->add(this->node_, "scene3d", true)};
    }
    shape_builder& fill(const gradient& value) {
        auto t = this->tree();
        detail::unique(*t, this->node_, "linear-gradient");
        auto n = t->add(this->node_, "linear-gradient" + detail::coordinates(value.from_, "from-x", "from-y") +
                       detail::coordinates(value.to_, "to-x", "to-y"), true);
        for (auto& stop : value.stops_)
            t->add(n, "stop at=" + detail::number(stop.at) + " color=" + detail::color(stop.color));
        return *this;
    }
};

template<class T> class clip_rect_builder : private detail::handle {
    std::size_t node_;
    clip_rect_builder(const std::shared_ptr<detail::commands>& t, std::size_t n) : detail::handle(t), node_(n) {}
    template<class, class, bool> friend class group_builder;
public:
    template<class F> clip_rect_builder& track(clip_property property, F&& body) {
        track_builder<T, double>::write(tree(), node_, property.spec(), std::forward<F>(body)); return *this;
    }
};

template<class T> using duration_for = std::conditional_t<std::is_same_v<T, media_ms>, ms_duration, bar_duration>;
template<class T> class fragment_ref {
    std::weak_ptr<detail::session> owner_;
    std::string id_;
    duration_for<T> duration_;
    fragment_ref(const std::shared_ptr<detail::session>& owner, std::string_view id, duration_for<T> duration)
        : owner_(owner), id_(id), duration_(duration) {}
    template<class, class> friend class root_scope;
    template<class, class, bool> friend class child_scope;
public:
    const std::string& id() const noexcept { return id_; }
};
template<class T> struct placement_anchor {
    std::string key;
    T time;

    static placement_anchor beat(bar_time at) requires std::is_same_v<T, bar_time> { return {at.to_string(), at}; }
    static placement_anchor note(const planned_note& note) requires std::is_same_v<T, bar_time> { return {note.id, note.time}; }
};

template<class T> struct anchored_placement {
    placement_anchor<T> anchor;
    fragment_ref<T> fragment;
    int order{};
};

template<class D> class placement_builder : private detail::handle {
    std::size_t node_;
    D duration_;
    placement_builder(const std::shared_ptr<detail::commands>& t, std::size_t n, D duration)
        : detail::handle(t), node_(n), duration_(duration) {}
    template<class, class, bool> friend class child_scope;
public:
    placement_builder& repeat(int count, D period) {
        if (count < 1 || count > 4096 || period < duration_) detail::reject("Repeat needs 1..4096 plays with a period at least the duration.");
        auto t = tree();
        detail::unique(*t, node_, "repeat");
        t->add(node_, "repeat count=" + detail::decimal(count) + " period=" + detail::time_text(period));
        return *this;
    }
};

template<class T, class D, bool AllowClips = true> class group_builder;
template<class T, class D, bool AllowClips> class child_scope : private detail::handle {
    std::size_t parent_;
    std::size_t add(std::string_view type, std::string_view id, std::string args, int order, bool block = false) {
        detail::check_id(id);
        return tree()->add(parent_, std::string(type) + ' ' + detail::quoted(id) + args + detail::object_tail<T>(parent_, order), block);
    }
    template<class R, class F> void place_anchor_batch(std::string_view id_prefix, R& items, F project) {
        (void)tree();
        if (id_prefix.empty()) detail::reject("PlaceAnchors requires a nonempty ID prefix.");
        const std::string prefix{id_prefix}; // A lazy range may mutate the author's original string.
        std::set<std::string> keys;
        detail::invoke_body([&](auto& source) {
            for (auto&& item : source) {
                if (keys.size() == detail::max_clip_plays)
                    detail::reject("Total clip repetition limit exceeded: one batch allows at most 4096 placements.");
                const auto choice = project(std::forward<decltype(item)>(item));
                if (choice.anchor.key.empty()) detail::reject("A placement anchor needs a nonempty key.");
                if (!keys.insert(choice.anchor.key).second)
                    detail::reject("Duplicate placement anchor key: " + choice.anchor.key);
                place(prefix + ':' + choice.anchor.key, choice.fragment, choice.anchor.time, choice.order);
            }
        }, items);
    }
    shape_builder<T> shape(std::string_view id, std::string_view kind, double width, double height, int order) {
        detail::range(width, 0, detail::measure, "Shape width"); detail::range(height, 0, detail::measure, "Shape height");
        if (static_cast<float>(width) <= 0 || static_cast<float>(height) <= 0) detail::reject("Shape size must be positive.");
        return {tree(), add("shape", id, " kind=" + detail::quoted(kind) + " width=" + detail::number(width) + " height=" + detail::number(height), order, true)};
    }
protected:
    child_scope(const std::shared_ptr<detail::commands>& t, std::size_t parent) : detail::handle(t), parent_(parent) {}
    using detail::handle::tree;
public:
    sprite_builder<T> sprite(std::string_view id, const image_ref& image, int order = 0) {
        auto t = tree();
        auto owner = t->owner();
        detail::same_owner(image.owner_, owner);
        owner->use_image(image.id());
        return {t, add("sprite", id, " asset=" + detail::quoted(image.id()), order, true)};
    }
    sprite_builder<T> animated_sprite(std::string_view id, const sequence& animation, int order = 0) {
        auto t = tree();
        auto owner = t->owner();
        if (animation.frames_.empty()) detail::reject("Animated sprite requires a nonempty sequence.");
        const auto expected = animation.frames_.front().image_.info_;
        for (const auto& f : animation.frames_) {
            detail::same_owner(f.image_.owner_, owner);
            if (f.image_.info_ != expected) detail::reject("All sequence frame sizes must match after cropping.");
        }
        auto n = add("sprite", id, "", order, true);
        std::string declaration = animation.loop_ ? "sequence mode=\"loop\"" : "sequence mode=\"once-hold\"";
        if (animation.phase_.numerator() != 0) declaration += " phase-ms=" + animation.phase_.to_kdl();
        auto frames = t->add(n, std::move(declaration), true);
        for (const auto& f : animation.frames_) {
            owner->use_image(f.image_.id());
            t->add(frames, "frame " + detail::quoted(f.image_.id()) + " duration-ms=" + f.duration_.to_kdl());
        }
        return {t, n};
    }
    shape_builder<T> rect(std::string_view id, double width, double height, int order = 0) {
        return shape(id, "rect", width, height, order);
    }
    shape_builder<T> ellipse(std::string_view id, double width, double height, int order = 0) {
        return shape(id, "ellipse", width, height, order);
    }
    group_builder<T, D, AllowClips> group(std::string_view id, int order = 0) {
        return {tree(), add("group", id, "", order)};
    }
    template<class F> placement_builder<D> clip(std::string_view id, T at, D duration, F&& body, int order = 0) requires (AllowClips) {
        if (duration == D{}) detail::reject("Inline clip requires a positive duration.");
        auto t = tree();
        auto n = add("clip", id, " at=" + detail::time_text(at) + " duration=" + detail::time_text(duration), order, true);
        child_scope<T, D, false> scope{t, n};
        detail::invoke_body(std::forward<F>(body), scope);
        return {t, n, duration};
    }
    placement_builder<D> place(std::string_view id, const fragment_ref<T>& fragment, T at, int order = 0) requires (AllowClips) {
        auto t = tree();
        detail::same_owner(fragment.owner_, t->owner());
        detail::check_id(id);
        auto n = t->add(parent_, "clip " + detail::quoted(id) + " use=" + detail::quoted(fragment.id()) +
                         " at=" + detail::time_text(at) + detail::order_field(order));
        return {t, n, fragment.duration_};
    }
    template<std::ranges::input_range R = std::initializer_list<anchored_placement<T>>>
    void place_anchors(std::string_view id_prefix, R&& placements)
        requires (AllowClips && std::convertible_to<std::ranges::range_reference_t<R>, anchored_placement<T>>) {
        place_anchor_batch(id_prefix, placements, [](const anchored_placement<T>& item) { return item; });
    }
    template<std::ranges::input_range R = std::initializer_list<placement_anchor<T>>>
    void place_anchors(std::string_view id_prefix, fragment_ref<T> fragment, R&& anchors, int order = 0)
        requires (AllowClips && std::convertible_to<std::ranges::range_reference_t<R>, placement_anchor<T>>) {
        place_anchor_batch(id_prefix, anchors, [&](const placement_anchor<T>& anchor) {
            return anchored_placement<T>{anchor, fragment, order};
        });
    }
    template<class, class, bool> friend class child_scope;
    template<class, class> friend class root_scope;
};
template<class T, class D> using body_scope = child_scope<T, D, false>;

template<class T, class D, bool AllowClips> class group_builder final : public child_scope<T, D, AllowClips>,
    public object_builder<T, group_builder<T, D, AllowClips>, true> {
    using object = object_builder<T, group_builder<T, D, AllowClips>, true>;
    group_builder(const std::shared_ptr<detail::commands>& t, std::size_t n)
        : child_scope<T, D, AllowClips>(t, n), object(t, n) {}
    template<class, class, bool> friend class child_scope;
public:
    clip_rect_builder<T> clip_rect(double x, double y, double width, double height) {
        detail::range(width, 0, detail::measure, "Clip width"); detail::range(height, 0, detail::measure, "Clip height");
        auto t = object::tree();
        detail::unique(*t, object::node_, "clip-rect");
        auto n = t->add(object::node_, "clip-rect" + detail::coordinates({x, y}, "x", "y") +
                       " width=" + detail::number(width) + " height=" + detail::number(height));
        return {t, n};
    }
};

template<class T, class D> class root_scope final : public child_scope<T, D, true> {
    using base = child_scope<T, D, true>;
    explicit root_scope(const std::shared_ptr<detail::commands>& t) : base(t, detail::commands::top) {}
    friend class scene;

    emitter_builder<T> make_emitter(std::string_view id, const image_ref* image, emitter_options options) {
        auto t = this->tree();
        detail::check_id(id);
        auto header = "emitter " + detail::quoted(id) + detail::object_tail<T>(detail::commands::top, options.order) +
            detail::particle_tail(image, options.seed, options.blend, options.look);
        if (image) {
            auto owner = t->owner();
            detail::same_owner(image->owner_, owner);
            owner->use_image(image->id());
        }
        return {t, t->add(detail::commands::top, std::move(header), true)};
    }
public:
    emitter_builder<T> emitter(std::string_view id, emitter_options options = {}) {
        return make_emitter(id, nullptr, options);
    }
    emitter_builder<T> emitter(std::string_view id, const image_ref& image, emitter_options options = {}) {
        return make_emitter(id, &image, options);
    }

    template<class F> fragment_ref<T> fragment(std::string_view id, D duration, F&& body) {
        detail::check_id(id);
        if (duration == D{}) detail::reject("Fragment requires a positive duration.");
        auto t = this->tree();
        std::string name{id}; // The callback may mutate the caller's original string.
        auto n = t->add(detail::commands::top, "fragment " + detail::quoted(name) +
                        std::string(detail::clock_field<T>()) + " duration=" + detail::time_text(duration), true);
        body_scope<T, D> scope{t, n};
        detail::invoke_body(std::forward<F>(body), scope);
        if (t->at(n).children.empty()) detail::reject("Fragment body must not be empty.");
        return {t->owner(), name, duration};
    }
};

enum class hud_target { judgment_stats, bleed_health, judgment_line_left, judgment_line_center, judgment_line_right, difficulty_label };

template<class T> class hud_builder : private detail::handle {
    std::size_t node_;
    hud_builder(const std::shared_ptr<detail::commands>& t, std::size_t n) : detail::handle(t), node_(n) {}
    friend class scene;
public:
    hud_builder& opacity(double value) {
        auto p = props::opacity.spec(); detail::base(*tree(), node_, p.name, detail::value_text(p, value)); return *this;
    }
    hud_builder& tint(rgb color) { detail::base(*tree(), node_, "tint", detail::color(color)); return *this; }
    template<class F> hud_builder& track_opacity(F&& body) {
        track_builder<T, double>::write(tree(), node_, props::opacity.spec(), std::forward<F>(body)); return *this;
    }
    template<class F> hud_builder& track_tint(F&& body) {
        track_builder<T, rgb>::write(tree(), node_, props::tint.spec(), std::forward<F>(body)); return *this;
    }
};

class scene {
    std::shared_ptr<detail::commands> tree_;
    bool backdrop_set_{};
    explicit scene(const std::shared_ptr<detail::session>& owner) : tree_(std::make_shared<detail::commands>(owner)) {}
    friend class detail::worker;

    particle_template_builder make_particle_template(std::string_view id, const image_ref* image,
                                                      particle_template_options options) {
        auto owner = tree_->owner();
        detail::check_id(id);
        auto header = "particle-template " + detail::quoted(id) + detail::particle_tail(image, options.seed, options.blend, options.look);
        if (image) {
            detail::same_owner(image->owner_, owner);
            // The definition will validate as part of the whole script, whether or not anyone uses it.
            owner->use_image(image->id());
        }
        return {tree_, tree_->add(detail::commands::top, std::move(header), true)};
    }
public:
    scene(const scene&) = delete;
    scene& operator=(const scene&) = delete;
    root_scope<media_ms, ms_duration> media() { return root_scope<media_ms, ms_duration>{tree_}; }
    root_scope<bar_time, bar_duration> bars() { return root_scope<bar_time, bar_duration>{tree_}; }
    particle_template_builder particle_template(std::string_view id, particle_template_options options = {}) {
        return make_particle_template(id, nullptr, options);
    }
    particle_template_builder particle_template(std::string_view id, const image_ref& image, particle_template_options options = {}) {
        return make_particle_template(id, &image, options);
    }
    void backdrop(storyboard::backdrop value) {
        tree_->owner();
        if (backdrop_set_) detail::reject("Backdrop is already set.");
        backdrop_set_ = true;
        tree_->add(detail::commands::top, value.color_ ? "backdrop mode=\"replace\" color=" + detail::color(*value.color_) : "backdrop mode=\"keep\"");
    }
    region_ref region(std::string_view id, const asset_ref& image, int x, int y, int width, int height) {
        auto owner = tree_->owner();
        detail::same_owner(image.owner_, owner); detail::check_id(id);
        if (x < 0 || y < 0 || width <= 0 || height <= 0 || width > image.info_.width - x || height > image.info_.height - y)
            detail::reject("Region rectangle must be positive and fit inside its source image.");
        if (!owner->images.contains(image.id())) detail::reject("Region must crop a registered whole image.");
        if (owner->images.contains(id) || owner->regions.contains(id))
            detail::reject("Region ID is already assigned to an image or region.");
        auto declaration = "region " + detail::quoted(id) + " asset=" + detail::quoted(image.id()) +
            " x=" + detail::decimal(x) + " y=" + detail::decimal(y) + " width=" + detail::decimal(width) + " height=" + detail::decimal(height);
        owner->regions.emplace(id, detail::source_region{image.id(), std::move(declaration)});
        return region_ref{owner, id, {width, height}};
    }
    sequence grid_sequence(std::string_view id_prefix, const asset_ref& image, grid_sheet grid,
                           const std::vector<int>& indices, sequence_ms frame_duration,
                           sequence_playback playback, sequence_ms phase = {}) {
        auto owner = tree_->owner();
        if (id_prefix.empty()) detail::reject("GridSequence requires a nonempty ID prefix.");
        detail::same_owner(image.owner_, owner);
        if (grid.x < 0 || grid.y < 0 || grid.cell_width <= 0 || grid.cell_height <= 0 ||
            grid.columns <= 0 || grid.rows <= 0 || grid.gap_x < 0 || grid.gap_y < 0)
            detail::reject("Grid sheet requires nonnegative origin and gaps, and positive cell size and grid dimensions.");
        const auto stride_x = std::int64_t{grid.cell_width} + grid.gap_x;
        const auto stride_y = std::int64_t{grid.cell_height} + grid.gap_y;
        if (grid.x + (grid.columns - 1) * stride_x + grid.cell_width > image.info_.width ||
            grid.y + (grid.rows - 1) * stride_y + grid.cell_height > image.info_.height)
            detail::reject("Grid sheet does not fit inside the source image.");
        detail::check_grid_indices(std::int64_t{grid.columns} * grid.rows, indices);
        if (frame_duration.numerator() == 0) detail::reject("Frame duration must be positive.");
        if (playback != sequence_playback::loop && playback != sequence_playback::once_hold)
            detail::reject("Unknown grid sequence playback mode.");
        if (detail::product(frame_duration.numerator(), indices.size()) >
            detail::product(detail::max_media, frame_duration.denominator()))
            detail::reject("Sequence duration limit exceeded.");

        std::map<int, frame> cells;
        std::vector<frame> frames;
        frames.reserve(indices.size());
        for (auto index : indices) {
            auto it = cells.find(index);
            if (it == cells.end()) {
                auto id = std::string{id_prefix} + ':' + detail::decimal(index);
                auto x = static_cast<int>(grid.x + (index % grid.columns) * stride_x);
                auto y = static_cast<int>(grid.y + (index / grid.columns) * stride_y);
                it = cells.emplace(index, frame::of(region(id, image, x, y, grid.cell_width, grid.cell_height),
                    frame_duration)).first;
            }
            frames.push_back(it->second);
        }
        return sequence(playback == sequence_playback::loop, phase, std::move(frames));
    }
    void video(std::string_view id, const video_ref& asset, media_ms at, media_ms until, media_ms source_in = {}) {
        auto owner = tree_->owner();
        detail::same_owner(asset.owner_, owner); detail::check_id(id);
        if (at >= until) detail::reject("Video interval requires at < until.");
        owner->videos.at(asset.id()).used = true;
        auto text = "video " + detail::quoted(id) + " use=" + detail::quoted(asset.id()) +
            " at=" + detail::time_text(at) + " until=" + detail::time_text(until);
        if (source_in != media_ms{}) text += " source-in=" + detail::time_text(source_in);
        tree_->add(detail::commands::top, std::move(text));
    }
    template<class T> requires (std::is_same_v<T, media_ms> || std::is_same_v<T, bar_time>)
    hud_builder<T> hud(hud_target target, T from, T until) {
        constexpr std::string_view names[] = {"judgment-stats", "bleed-health", "judgment-line-left", "judgment-line-center", "judgment-line-right", "difficulty-label"};
        auto i = static_cast<unsigned>(target);
        if (i >= std::size(names)) detail::reject("Unknown HUD target.");
        auto n = tree_->add(detail::commands::top, "hud " + detail::quoted(names[i]) + std::string(detail::clock_field<T>()), true);
        tree_->add(n, detail::active_text(from, until));
        return {tree_, n};
    }
};
} // namespace storyboard
