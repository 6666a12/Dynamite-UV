#pragma once

#include "animation.hpp"

namespace storyboard {
// Built-in appearances for particles without an image asset.
enum class particle_look { soft_dot, dot, spark, ring, shard };

struct emitter_options {
    int order{};
    std::optional<int> seed{};
    std::optional<blend_mode> blend{};
    std::optional<particle_look> look{};
};

struct particle_template_options {
    std::optional<int> seed{};
    std::optional<blend_mode> blend{};
    std::optional<particle_look> look{};
};

namespace detail {
inline std::string particle_tail(const image_ref* image, std::optional<int> seed, std::optional<blend_mode> blend,
                                 std::optional<particle_look> look) {
    if (image && look) reject("A particle cannot specify both an image asset and a built-in look.");
    std::string tail;
    if (seed) {
        if (*seed < 0) reject("Particle seed must be nonnegative.");
        tail += " seed=" + decimal(*seed);
    }
    if (blend) {
        switch (*blend) {
            case blend_mode::normal: tail += " blend=\"normal\""; break;
            case blend_mode::add: tail += " blend=\"add\""; break;
            default: reject("Unknown particle blend mode.");
        }
    }
    if (image) tail += " asset=" + quoted(image->id());
    if (look) {
        switch (*look) {
            case particle_look::soft_dot: tail += " look=\"soft-dot\""; break;
            case particle_look::dot: tail += " look=\"dot\""; break;
            case particle_look::spark: tail += " look=\"spark\""; break;
            case particle_look::ring: tail += " look=\"ring\""; break;
            case particle_look::shard: tail += " look=\"shard\""; break;
            default: reject("Unknown particle look.");
        }
    }
    return tail;
}
} // namespace detail

// Properties shared by root emitters and particle templates.
template<class Self> class particle_body_builder : private detail::handle {
    std::size_t node_;
    static std::string numeric(std::string_view name, double value) {
        return ' ' + std::string(name) + '=' + detail::number(value);
    }
    static std::string integer(std::string_view name, int value) {
        return ' ' + std::string(name) + '=' + detail::decimal(value);
    }
protected:
    particle_body_builder(const std::shared_ptr<detail::commands>& t, std::size_t n) : detail::handle(t), node_(n) {}
    Self& write(std::string text) {
        // Shared UVSB preflight checks required and unique clauses, numeric ranges, formulas,
        // the full template reference graph, and the candidate budget in the managed host.
        tree()->add(node_, std::move(text));
        return static_cast<Self&>(*this);
    }
public:
    Self& origin(double x, double y) { return write("origin" + numeric("x", x) + numeric("y", y)); }
    Self& area_point() { return write("area shape=\"point\""); }
    Self& area_rect(double width, double height) {
        return write("area shape=\"rect\"" + numeric("width", width) + numeric("height", height));
    }
    Self& area_circle(double radius) { return write("area shape=\"circle\"" + numeric("radius", radius)); }
    Self& velocity(double angle, double spread, double speed_min, double speed_max) {
        return write("velocity" + numeric("angle", angle) + numeric("spread", spread) +
                     numeric("speed-min", speed_min) + numeric("speed-max", speed_max));
    }
    Self& lifetime(int min_ms, int max_ms) {
        return write("lifetime" + integer("min-ms", min_ms) + integer("max-ms", max_ms));
    }
    Self& size(double min, double max) { return write("size" + numeric("min", min) + numeric("max", max)); }
    Self& physics(double gravity_x, double gravity_y, double wind_x, double wind_y, double drag) {
        return write("physics" + numeric("gravity-x", gravity_x) + numeric("gravity-y", gravity_y) +
                     numeric("wind-x", wind_x) + numeric("wind-y", wind_y) + numeric("drag", drag));
    }
    Self& life(double at, double size, rgb color, double opacity) {
        return write("life" + numeric("at", at) + numeric("size", size) + " color=" + detail::color(color) + numeric("opacity", opacity));
    }
    // Initial angle in degrees and spin speed in degrees per second.
    Self& spin(double angle_min, double angle_max, double speed_min, double speed_max) {
        return write("spin" + numeric("angle-min", angle_min) + numeric("angle-max", angle_max) +
                     numeric("speed-min", speed_min) + numeric("speed-max", speed_max));
    }
    // Velocity stretch factor in seconds per pixel and maximum aspect ratio.
    Self& stretch(double factor, double max) { return write("stretch" + numeric("factor", factor) + numeric("max", max)); }
    Self& glow(double width, double strength, std::optional<rgb> color = {}) {
        auto text = "glow" + numeric("width", width) + numeric("strength", strength);
        if (color) text += " color=" + detail::color(*color);
        return write(std::move(text));
    }
    // Optional bounds are absolute media milliseconds, even for a bar-clock emitter.
    Self& field(std::string_view id, double x, double y, std::string_view ax, std::string_view ay,
                std::optional<double> radius = {}, std::optional<double> strength = {},
                std::optional<int> from_ms = {}, std::optional<int> until_ms = {}) {
        detail::check_id(id);
        auto text = "field " + detail::quoted(id) + numeric("x", x) + numeric("y", y);
        if (radius) text += numeric("radius", *radius);
        if (strength) text += numeric("strength", *strength);
        if (from_ms) text += integer("from-ms", *from_ms);
        if (until_ms) text += integer("until-ms", *until_ms);
        return write(text + " ax=" + detail::quoted(ax) + " ay=" + detail::quoted(ay));
    }
    // The referenced template may be defined later in the scene.
    Self& on_death(std::string_view template_id, int count, std::optional<int> delay_ms = {},
                   std::optional<double> inherit_velocity = {}) {
        detail::check_id(template_id);
        auto text = "on-death use=" + detail::quoted(template_id) + integer("count", count);
        if (delay_ms) text += integer("delay-ms", *delay_ms);
        if (inherit_velocity) text += numeric("inherit-velocity", *inherit_velocity);
        return write(std::move(text));
    }
};

// Only a root scope can create this builder. Active and burst use that scope's
// clock; lifetime is always in media milliseconds.
template<class T> class emitter_builder final : public particle_body_builder<emitter_builder<T>> {
    using base = particle_body_builder<emitter_builder<T>>;
    emitter_builder(const std::shared_ptr<detail::commands>& t, std::size_t n) : base(t, n) {}
    template<class, class> friend class root_scope;
public:
    emitter_builder& active(T from, T until) { return this->write(detail::active_text(from, until)); }
    emitter_builder& rate(double per_second) { return this->write("rate per-second=" + detail::number(per_second)); }
    emitter_builder& burst(T at, int count) {
        return this->write("burst at=" + detail::time_text(at) + " count=" + detail::decimal(count));
    }
};

class particle_template_builder final : public particle_body_builder<particle_template_builder> {
    particle_template_builder(const std::shared_ptr<detail::commands>& t, std::size_t n) : particle_body_builder(t, n) {}
    friend class scene;
};
} // namespace storyboard
