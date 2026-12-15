#include <storyboard/storyboard.hpp>

#include <stdexcept>
#include <string>

namespace {
using namespace storyboard;

template<class Scope> concept can_emit = requires(Scope& scope) { scope.emitter("root-only"); };
template<class Scope> concept can_define_template = requires(Scope& scope) { scope.particle_template("template"); };
template<class Builder> concept has_active = requires(Builder& body) { body.active(media_ms{}, media_ms{1}); };
template<class Builder> concept has_rate = requires(Builder& body) { body.rate(1); };
template<class Builder> concept has_burst = requires(Builder& body) { body.burst(media_ms{}, 1); };
static_assert(can_emit<root_scope<media_ms, ms_duration>> && can_emit<root_scope<bar_time, bar_duration>>);
static_assert(!can_emit<group_builder<media_ms, ms_duration>> && !can_emit<body_scope<bar_time, bar_duration>>);
static_assert(can_define_template<scene> && !can_define_template<root_scope<media_ms, ms_duration>>);
static_assert(!has_active<particle_template_builder> && !has_rate<particle_template_builder> && !has_burst<particle_template_builder>);

template<class Scope> concept takes_bar_anchors = requires(Scope& scope, const std::vector<anchored_placement<bar_time>>& batch) {
    scope.place_anchors("check", batch);
};
static_assert(takes_bar_anchors<root_scope<bar_time, bar_duration>> && takes_bar_anchors<group_builder<bar_time, bar_duration>>);
static_assert(!takes_bar_anchors<root_scope<media_ms, ms_duration>> && !takes_bar_anchors<body_scope<bar_time, bar_duration>>);

void check(bool condition, const char* subject) {
    if (!condition) throw std::runtime_error(std::string{"Parity fixture: unexpected "} + subject + ".");
}
} // namespace

int main() {
    using namespace storyboard;
    return storyboard::run([](context& ctx, scene& sb) {
        const auto b = [](int bar, int numerator = 0, int denominator = 1) {
            return bar_time{bar, numerator, denominator};
        };
        const auto m = [](int milliseconds) { return media_ms{milliseconds}; };

        const auto* chart = ctx.chart();
        check(chart && chart->id() == "pulse", "chart ID");
        check(ctx.seed() == 0x123456789abcdef0ULL, "handshake seed");
        const auto notes = chart->notes_in(b(0, 1, 4), b(1, 1, 4));
        check(notes.size() == 4 && notes[0].id == "a-line" && notes[1].id == "b-hold" &&
              notes[2].id == "z-mine" && notes[3].id == "m-tap" &&
              notes[1].type == note_type::hold && notes[1].track == chart_track::left &&
              notes[1].time == b(0, 1, 4) && notes[1].end_time == b(0, 7, 8) &&
              notes[3].type == note_type::tap && notes[3].track == chart_track::center &&
              notes[3].time == b(1) && notes[3].end_time == b(1),
              "half-open note window, tie ordering and hold tail");
        const auto grid = chart->beat_grid(b(4, 1, 10), b(4, 1, 2), 2);
        check(grid.size() == 3 && grid[0] == b(4, 1, 8) && grid[1] == b(4, 1, 4) && grid[2] == b(4, 3, 8),
              "exact beat grid");
        const auto bpm_before = chart->bpm_at(grid[0]);
        const auto bpm_after = chart->bpm_at(grid[1]);
        check(bpm_before == 120 && bpm_after == 160, "BPM change boundary");
        const auto floor = chart->to_media_ms(b(0), rounding::floor);
        const auto ceiling = chart->to_media_ms(b(0), rounding::ceiling);
        const auto tie_down = chart->to_media_ms(b(0), rounding::nearest_even);
        const auto tie_up = chart->to_media_ms(b(0, 1, 2000), rounding::nearest_even);
        check(floor == m(62) && ceiling == m(63) && tie_down == m(62) && tie_up == m(64) &&
              chart->to_media_ms(b(4, 1, 2), rounding::floor) == m(8937),
              "media rounding and late chart offset");

        constexpr double unit = 1.0 / (1ULL << 53);
        constexpr auto key = "lane:\xCE\xB1"; // Greek alpha, encoded in UTF-8 regardless of the compiler locale.
        auto stream = ctx.random().for_key(key);
        const auto first = stream.next_unit();
        (void)ctx.random().for_key("unrelated").next_unit();
        const auto second = stream.next_unit();
        check(first == 8398930210502858.0 * unit && second == 3649522271145114.0 * unit &&
              ctx.random().for_key(key).next_unit() == first &&
              ctx.random().for_key("Lane:\xCE\xB1").next_unit() != first,
              "independent, case-sensitive UTF-8 RNG streams");

        auto image = ctx.assets().register_image("atlas", "art/atlas.PNG");
        const auto alias = ctx.assets().register_image("atlas-alias", "art/atlas.PNG");
        const auto unused = ctx.assets().register_image("unused", "art/unused.png");
        const auto info = ctx.assets().info(image);
        check(info.width == 8 && info.height == 4 && ctx.assets().image("atlas").id() == image.id(),
              "registered PNG lookup and dimensions");
        const auto left = sb.region("left-frame", image, 0, 0, 4, 4);
        const auto right = sb.region("right-frame", alias, 4, 0, 4, 4);
        (void)sb.region("unused-crop", unused, 0, 0, 1, 1);

        const auto video = ctx.assets().register_video("signal", "art/signal.mp4");
        const auto video_info = ctx.assets().info(video);
        check(video_info.codec == video_codec::h264 && video_info.width == 16 && video_info.height == 16 &&
              video_info.frame_rate_numerator == 4 && video_info.frame_rate_denominator == 1 && video_info.frame_count == 4,
              "video metadata");
        sb.backdrop(backdrop::replace({16, 19, 26}));
        sb.video("signal-cue", video, m(250), m(750), m(250));

        sb.media().rect("panel", 320, 180).active(m(0), m(1000)).material("art/panel.GDSHADER")
            .texture("tile", "art/atlas.PNG").uniform("amount", .75);
        auto world = sb.media().rect("world", 400, 300).active(m(0), m(1000)).scene3d();
        world.camera("lens").position(0, 0, 5);
        world.model("moving", "art/move.GLB", "Move")
            .progress([&](auto& t) { t.key(m(0), 0).key(m(500), 1).key(m(1000), 0); });

        auto window = sb.media().group("window", 1);
        window.active(m(200), m(900)).position(500, 320).rotation(10);
        world.node("rig").rotation(0, 12, 0);
        world.surface("glaze").pbr(.2, .4, .6, .1, .5);
        world.define_model("actor", "art/move.GLB");
        std::string prefix = "copy", use = "actor", animation = "Move";
        world.instances(prefix, use, 2, [&](int i, auto& item) {
            prefix[0] = use[0] = animation[0] = 'X';
            item.parent("rig").set("progress", i).slot(0, "glaze");
        }, animation);
        world.image_plane("icon", "art/atlas.PNG", 2).billboard();
        world.define_mesh("tri").vertex(0,0,0,0,0,0,0,1).vertex(1,0,0,1,0,0,0,1).vertex(0,1,0,0,1,0,0,1).triangle(0,1,2);
        world.instance("flag", "tri").paint("glaze").set("blue", 1);
        window.filter("first", "art/panel.GDSHADER").uniform("amount", .25);
        window.filter("last", "art/panel.GDSHADER").uniform("amount", .5);
        window.clip_rect(-60, -35, 120, 70).track(clip_props::width, [&](auto& t) {
            t.key(m(200), 0, ease::quad_out).key(m(800), 120);
        });
        window.sprite("static-sprite", left).active(m(200), m(900)).position(15, -5).scale(16, 16)
            .pivot(.5, .5).sampling(sampling_mode::nearest)
            .fade(m(200), m(500), .25, 1, ease::sine_out).fade(m(500), m(800), .4, .7)
            .track(props::position_x, [&](auto& t) {
                t.segment(m(200), m(500), 5, 30, ease::quad_in, .25, .75)
                 .segment(m(500), m(900), 15, -5, ease::quad_out);
            })
            .track(props::blend, [&](auto& t) { t.key(m(350), blend_mode::add).key(m(600), blend_mode::normal); });
        sb.media().ellipse("seed-point", 12, 12).active(m(0), m(900)).position(first * 600, second * 400);

        const auto fade = ease::custom("t*t");
        sb.bars().rect("gradient-path", bpm_after / 2, bpm_before / 3, 2).active(grid[0], b(4, 1, 2))
            .fill(gradient::linear({0, 0}, {1, 1},
                {{0, {15, 20, 35, 255}}, {.5, {88, 137, 196, 192}}, {1, {240, 200, 90, 128}}}))
            .path([&](auto& p) {
                p.start(grid[0], {410, 440}).line_to(grid[1], {480, 420})
                    .cubic_to(grid[2], {610, 440}, {510, 400}, {550, 480}, fade);
            }).fade(grid[0], grid[2], .25, 1, fade);

        const auto quarter = bar_duration{1, 4};
        const auto frames = sb.bars().fragment("pulse-frames", quarter, [&](auto& body) {
            const auto animation = sequence::loop({frame::of(left, sequence_ms{250, 6}), frame::of(right, ms_duration{125})},
                sequence_ms{250, 3});
            body.animated_sprite("loop-sprite", animation).active(b(0, 1, 32), b(0, 1, 4))
                .position(770, 400).scale(8, 8).sampling(sampling_mode::nearest);
        });
        sb.bars().place("pulse-repeat", frames, b(2)).repeat(3, quarter);

        const auto note_mark = sb.bars().fragment("note-mark", bar_duration{1, 16}, [&](auto& body) {
            body.rect("note-light", 11, 11).active(b(0), b(0, 1, 16));
        });
        const auto offbeat = sb.bars().fragment("offbeat-mark", bar_duration{1, 16}, [&](auto& body) {
            body.ellipse("beat-light", 10, 10).active(b(0), b(0, 1, 16));
        });
        using bar_anchor = placement_anchor<bar_time>;
        // Deliberately traverse both ranges in reverse compared with the managed author.
        sb.bars().place_anchors("note-anchor", notes | std::views::reverse |
            std::views::filter([](const auto& n) { return n.type != note_type::mine; }) |
            std::views::transform([&](const auto& n) {
                return anchored_placement<bar_time>{bar_anchor::note(n), note_mark, n.id == "a-line" ? 8 : -8};
            }));
        sb.bars().place_anchors("beat-anchor", grid | std::views::reverse | std::views::transform([&](auto t) {
            return anchored_placement<bar_time>{bar_anchor::beat(t), chart->bpm_at(t) == 120 ? note_mark : offbeat};
        }));
        const auto tick = sb.media().fragment("media-tick", ms_duration{50}, [&](auto& body) {
            body.rect("tick-light", 7, 7).active(m(0), m(50));
        });
        sb.media().group("tick-group").place_anchors("typed", tick, {{"exact", m(2900)}}, 7);

        const auto sheet = sb.grid_sequence("sheet", image, {1, 0, 1, 1, 3, 2, 1, 1}, {4, 0, 4},
            sequence_ms{1000, 3}, sequence_playback::once_hold, sequence_ms{250, 3});
        sb.media().animated_sprite("sheet-sequence", sheet, 3).active(m(3000), m(4500));
        sb.bars().rect(notes[1].id, 10, 20).active(notes[1].time, notes[1].end_time);
        sb.bars().ellipse(notes[3].id, 18, 18).active(notes[3].time, notes[3].time + bar_duration{1, 8});

        sb.hud(hud_target::judgment_stats, floor, m(250)).opacity(.75).tint({200, 225, 255})
            .track_opacity([&](auto& t) { t.key(ceiling, .25, fade).key(m(250), 1); });
        sb.hud(hud_target::difficulty_label, tie_down, m(200)).track_tint([&](auto& t) {
            t.key(tie_up, rgb{80, 100, 160}, ease::linear).key(m(200), rgb{180, 200, 240});
        });
        sb.hud(hud_target::bleed_health, grid[0], grid[2]).tint({250, 150, 88});

        const auto particle = ctx.assets().register_image("particle", "art/particle.png");
        const auto particle_crop = sb.region("particle-crop", particle, 2, 0, 4, 4);
        sb.media().emitter("atlas-sparks", particle_crop, {.order = 3, .seed = 2147483647, .blend = blend_mode::add})
            .active(m(1000), m(1400)).origin(960, 540).area_rect(80, 20).velocity(-90, 15, 120, 220)
            .lifetime(400, 800).size(8, 16).physics(0, 200, 0, 0, .5)
            .life(0, 1, {255, 255, 255}, 1).life(1, .5, {255, 136, 51}, 0)
            .rate(20).burst(m(1000), 4).burst(m(1200), 3);
        sb.bars().emitter("bar-dots", {.seed = 0}).active(grid[0], grid[2]).origin(480, 420).area_circle(25)
            .lifetime(500, 500).size(8, 8).burst(grid[1], 3);

        sb.bars().emitter("branch-spark", {.order = 4, .seed = 73, .look = particle_look::spark})
            .active(b(1), b(1, 1, 8)).origin(600, 540).velocity(0, 0, 40, 40)
            .lifetime(250, 250).size(12, 12).spin(15, 15, 90, 90).stretch(.01, 3).glow(4, .75, rgb{0, 255, 0})
            .field("cross-wind", 600, 540, "40 + 0*x", "sin(age)*40", 256, {}, 2100, 2260)
            .field("lift", 600, 540, "0", "-60 - .05*vy", {}, .5)
            .on_death("branch-ring", 2).on_death("atlas-sparks", 1, 125, .5)
            .burst(b(1), 1);
        sb.particle_template("branch-ring", {.seed = 9, .blend = blend_mode::add, .look = particle_look::ring})
            .lifetime(250, 250).size(6, 6).glow(2, .5).field("drift", 600, 540, "10", "0").on_death("branch-shard", 1);
        sb.particle_template("branch-shard", {.look = particle_look::shard}).lifetime(125, 125).size(4, 4).spin(-15, -15, -90, -90);
        const auto branch_crop = sb.region("branch-crop", particle, 0, 0, 2, 2);
        sb.particle_template("atlas-sparks", branch_crop).origin(8, 0).lifetime(250, 250).size(6, 6)
            .glow(2, .5, rgb{255, 0, 0});
        const auto template_image = ctx.assets().register_image("template-only", "art/template-only.png");
        const auto template_crop = sb.region("template-only-crop", template_image, 4, 0, 2, 2);
        sb.particle_template("unused-template", template_crop).lifetime(250, 250).size(6, 6);
    });
}
