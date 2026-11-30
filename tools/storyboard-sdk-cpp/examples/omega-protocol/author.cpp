// Local transcription of the fixed tournament reference (osu! set 2508606).
// The reference and its assets are fetched separately; no event data or art is embedded here.
#include <storyboard/storyboard.hpp>

#include <algorithm>
#include <array>
#include <charconv>
#include <cmath>
#include <cstdint>
#include <fstream>
#include <iostream>
#include <map>
#include <numbers>
#include <optional>
#include <stdexcept>
#include <string>
#include <string_view>
#include <tuple>
#include <utility>
#include <vector>

using namespace storyboard;
namespace {
using fields = std::vector<std::string>;
template<class T> struct action { int from, until, easing; T first, last; };
struct loop {
    int start, count;
    std::vector<fields> body;
};
struct declaration {
    std::string image, origin;
    double x, y;
    bool animated;
    std::vector<fields> commands;
    std::vector<loop> loops;
};

[[noreturn]] void error(std::string message) { throw std::runtime_error(std::move(message)); }
void expect(bool condition, const char* message) { if (!condition) error(message); }

template<class T> T number(std::string_view token) {
    T value{};
    auto [tail, ec] = std::from_chars(token.data(), token.data() + token.size(), value);
    if (ec != std::errc{} || tail != token.data() + token.size()) error("Invalid reference number: " + std::string(token));
    return value;
}

// The pinned file uses quoted paths but no escaped quotes, CR fields, or CSV continuations.
fields csv(std::string_view line) {
    fields out(1);
    bool quoted = false;
    for (auto c : line) {
        if (c == '"') quoted = !quoted;
        else if (c == ',' && !quoted) out.emplace_back();
        else out.back() += c;
    }
    expect(!quoted, "Unclosed quoted field in Omega ProtocoL source.");
    return out;
}

std::vector<declaration> score() {
    std::ifstream file("source.osb", std::ios::binary);
    expect(static_cast<bool>(file), "Run prepare.py first (missing source.osb).");
    std::vector<declaration> result;
    std::map<std::string, std::string, std::less<>> variables;
    std::string section;
    bool in_loop = false;
    for (std::string line; std::getline(file, line);) {
        if (line.ends_with('\r')) line.pop_back();
        if (line.starts_with("\xef\xbb\xbf")) line.erase(0, 3);
        if (line.empty() || line.starts_with("//")) continue;
        if (line.starts_with('[')) { section = line; continue; }
        if (section == "[Variables]") {
            auto equal = line.find('=');
            expect(line.starts_with('$') && equal != std::string::npos, "Malformed Omega ProtocoL variable.");
            variables.emplace(line.substr(0, equal), line.substr(equal + 1));
            continue;
        }
        expect(section == "[Events]", "Unexpected Omega ProtocoL section.");
        auto indent = line.find_first_not_of(' ');
        if (indent == std::string::npos) continue;
        expect(indent <= 2, "Unexpected nesting in Omega ProtocoL source.");
        for (auto pos = line.find('$'); pos != std::string::npos; pos = line.find('$', pos)) {
            auto end = line.find(',', pos);
            auto it = variables.find(line.substr(pos, end == std::string::npos ? end : end - pos));
            expect(it != variables.end(), "Unknown Omega ProtocoL variable.");
            auto size = it->first.size();
            line.replace(pos, size, it->second);
            pos += it->second.size();
        }
        auto f = csv(std::string_view(line).substr(indent));
        if (indent == 0) {
            bool animation = f[0] == "Animation";
            expect((f[0] == "Sprite" && f.size() == 6) || (animation && f.size() == 9 &&
                f[6] == "30" && f[7] == "30" && f[8] == "LoopForever"), "Unexpected Omega ProtocoL object.");
            expect(f[1] == "Background", "Unexpected Omega ProtocoL layer.");
            std::ranges::replace(f[3], '\\', '/');
            result.push_back({f[3], f[2], number<double>(f[4]), number<double>(f[5]), animation, {}, {}});
            in_loop = false;
        } else {
            expect(!result.empty(), "Command appears before a declaration.");
            auto& object = result.back();
            if (indent == 1 && f[0] == "L") {
                expect(f.size() == 3, "Unexpected Omega ProtocoL loop.");
                object.loops.push_back({number<int>(f[1]), number<int>(f[2]), {}});
                in_loop = true;
            } else if (indent == 2) {
                expect(in_loop, "Bad loop indentation in Omega ProtocoL source.");
                object.loops.back().body.push_back(std::move(f));
            } else {
                in_loop = false;
                object.commands.push_back(std::move(f));
            }
        }
    }
    expect(result.size() == 184 && std::ranges::count_if(result, &declaration::animated) == 31,
        "This author is for the pinned Omega ProtocoL tournament score only.");
    return result;
}

std::optional<ease> curve(int id) {
    switch (id) {
        case 0: return {};
        case 1: return ease::quad_out;
        case 2: case 3: return ease::quad_in;
        case 5: return ease::quad_in_out;
        case 7: return ease::cubic_out;
        case 22: return ease::circ_out;
        case 23: return ease::circ_in_out;
        case 29: return ease::back_in;
        case 30: return ease::back_out;
        case 31: return ease::back_in_out;
        default: error("Unmapped Omega ProtocoL easing: " + std::to_string(id));
    }
}

std::string asset_path(std::string name, int frame_index = -1) {
    // The source was authored on a case-insensitive filesystem. SVG/other formats are not used.
    if (name.starts_with("Sb/")) name[0] = 's';
    if (name == "sb/c char.png") name = "sb/c CHAR.png";
    auto dot = name.rfind('.');
    expect(dot != std::string::npos && (name.substr(dot) == ".png" || name.substr(dot) == ".jpg"), "Unexpected Omega ProtocoL raster path.");
    name.resize(dot);
    return "art/" + name + (frame_index < 0 ? "" : std::to_string(frame_index)) + ".png";
}

struct rig {
    std::array<std::vector<action<double>>, 6> numeric; // x, y, sx, sy, degrees, opacity
    std::vector<action<rgb>> tint;
    int from = 86'400'000, until = -1;
    std::array<int, 3> parameters{-1,-1,-1}; // H, V, A (persistent)
};

int end_time(const fields& f) { return number<int>(f[3].empty() ? f[2] : f[3]); }

void lower(rig& rig, const fields& f, int offset) {
    expect(f.size() >= 5, "Unexpected Omega ProtocoL command arity.");
    int a = offset + number<int>(f[2]), b = offset + end_time(f), e = number<int>(f[1]);
    expect(a >= 0 && b >= a, "Unexpected Omega ProtocoL time interval.");
    rig.from = std::min(rig.from, a); rig.until = std::max(rig.until, b);
    auto n = [&](int property, std::size_t i, std::size_t width, double factor = 1) {
        expect(f.size() == 4 + width || f.size() == 4 + 2 * width, "Unexpected Omega ProtocoL number tuple.");
        double first = number<double>(f[4 + i]);
        double last = f.size() == 4 + width ? first : number<double>(f[4 + width + i]);
        rig.numeric[static_cast<std::size_t>(property)].push_back({a, b, e, first * factor, last * factor});
    };
    const auto& op = f[0];
    if (op == "M") { n(0,0,2); n(1,1,2); }
    else if (op == "MX") n(0,0,1);
    else if (op == "MY") n(1, 0, 1);
    else if (op == "S") { n(2,0,1); n(3,0,1); }
    else if (op == "V") { n(2,0,2); n(3,1,2); }
    else if (op == "R") n(4,0,1,180 / std::numbers::pi);
    else if (op == "F") n(5,0,1);
    else if (op == "C") {
        expect(f.size() == 7 || f.size() == 10, "Unexpected Omega ProtocoL tint tuple.");
        auto color = [&](std::size_t k) {
            auto channel = [&](std::size_t i) {
                int result = number<int>(f[k + i]);
                expect(result >= 0 && result <= 255, "Tint component outside byte range.");
                return static_cast<std::uint8_t>(result);
            };
            return rgb{channel(0),channel(1),channel(2)};
        };
        auto first = color(4);
        rig.tint.push_back({a,b,e,first,f.size() == 7 ? first : color(7)});
    } else if (op == "P") {
        expect(f.size() == 5 && a == b && (f[4] == "H" || f[4] == "V" || f[4] == "A"),
            "This score only supports persistent flip/additive parameters.");
        auto i = f[4] == "H" ? 0u : f[4] == "V" ? 1u : 2u;
        expect(rig.parameters[i] < 0, "Unexpected repeated parameter.");
        rig.parameters[i] = a;
    } else error("Unexpected Omega ProtocoL operation: " + op);
}

template<class T> struct key { int at; T value; std::optional<ease> outgoing; };

template<class T> std::vector<key<T>> keys(std::vector<action<T>> actions, int until, bool hidden_last) {
    // This source never overlaps two lasting actions on the same property. A gap must hold, not interpolate.
    std::stable_sort(actions.begin(),actions.end(),[](auto& a, auto& b) { return std::tie(a.from,a.until) < std::tie(b.from,b.until); });
    std::vector<key<T>> out;
    for (const auto& a : actions) {
        if (a.from == until && hidden_last && a.from == a.until && !out.empty()) continue;
        auto insert = [&](int at, T value) {
            if (!out.empty() && out.back().at == at) {
                expect(out.back().value == value, "Unaccounted same-time value change in Omega ProtocoL.");
            } else {
                expect(out.empty() || out.back().at < at, "Overlapping Omega ProtocoL property commands.");
                out.push_back({at,value,{}});
            }
        };
        if (!out.empty() && out.back().at < a.from) out.back().outgoing = ease::step;
        insert(a.from,a.first);
        if (a.until > a.from) {
            out.back().outgoing = curve(a.easing);
            insert(a.until,a.last);
        }
    }
    if (!out.empty() && std::ranges::all_of(out,[&](const auto& k) { return k.value == out.front().value; })) out.resize(1);
    return out;
}

template<class P, class K> void emit(sprite_builder<media_ms>& sprite, P property, const std::vector<K>& typed) {
    if (typed.size() <= 1) return;
    sprite.track(property,[&](auto& track) {
        for (const auto& k : typed) track.key(media_ms{k.at},k.value,k.outgoing);
    });
}

point2 pivot(std::string_view name) {
    if (name == "Centre") return {.5,.5};
    if (name == "TopCentre") return {.5,0};
    if (name == "BottomCentre") return {.5,1};
    if (name == "CentreLeft") return {0,.5};
    if (name == "CentreRight") return {1,.5};
    error("Unexpected Omega ProtocoL origin: " + std::string(name));
}

std::string id_for(int index) { return "omega-" + std::to_string(1000 + index).substr(1); }

class cast {
    asset_registry& assets;
    std::map<std::string, image_ref, std::less<>> images;
    std::optional<sequence> skull;
public:
    explicit cast(context& ctx) : assets(ctx.assets()) {}
    image_ref image(const std::string& path) {
        if (auto it = images.find(path); it != images.end()) return it->second;
        auto result = assets.register_image("omega-image-" + std::to_string(images.size()+1),path);
        return images.emplace(path,result).first->second;
    }
    const sequence& animation(const std::string& base) {
        expect(base == "sb/anim/skull.png", "Unexpected animation family in Omega ProtocoL.");
        if (!skull) {
            std::vector<frame> frames;
            for (int i=0; i<30; ++i) frames.push_back(frame::of(image(asset_path(base,i)),ms_duration{30}));
            skull = sequence::loop(frames);
        }
        return *skull;
    }
};

void ordinary(auto& stage, cast& images, const declaration& obj, int index) {
    rig local;
    for (const auto& f : obj.commands) lower(local,f,0);
    for (const auto& l : obj.loops) {
        int duration = 0;
        for (const auto& f : l.body) {
            expect(f.size() >= 5, "Unexpected looping command.");
            duration = std::max(duration,end_time(f));
        }
        expect(index == 112 && duration == 4000 && l.count == 10, "Unexpected continuous Omega ProtocoL loop.");
        for (int i=0; i<l.count; ++i) for (const auto& f : l.body) lower(local,f,l.start + i*duration);
    }
    if (local.until < 0) {
        expect(index == 1 || index == 2 || index == 176, "Unexpected commandless declaration.");
        return;
    }
    expect(local.until > local.from, "Unexpected instantaneous-only sprite.");
    for (auto at : local.parameters) {
        if (at < 0 || at == local.from) continue;
        auto& alpha = local.numeric[5];
        expect(!alpha.empty() && alpha.front().first == 0.0 &&
            std::ranges::none_of(alpha,[&](const auto& a) { return a.from < at && (a.first != 0.0 || a.last != 0.0); }),
            "Persistent parameter must be set no later than first visibility.");
    }
    bool flip_x = local.parameters[0] >= 0, flip_y = local.parameters[1] >= 0;
    auto anchor = pivot(obj.origin);
    // osu! mirrors the anchor before applying signed scale; the SDK mirrors around the supplied source pivot.
    if (flip_x) anchor.x = 1-anchor.x;
    if (flip_y) anchor.y = 1-anchor.y;
    std::array<std::vector<key<double>>,6> motion;
    for (std::size_t i=0; i<motion.size(); ++i) motion[i] = keys(std::move(local.numeric[i]),local.until,false);
    auto colors = keys(std::move(local.tint),local.until,index == 5); // terminal tint step on already hidden sprite
    auto first = [&](std::size_t i, double default_value) { return motion[i].empty() ? default_value : motion[i].front().value; };
    auto sprite = obj.animated ? stage.animated_sprite(id_for(index),images.animation(obj.image),index)
        : stage.sprite(id_for(index),images.image(asset_path(obj.image)),index);
    sprite.active(media_ms{local.from},media_ms{local.until}).position(first(0,obj.x),first(1,obj.y))
        .pivot(anchor.x,anchor.y).scale(first(2,1),first(3,1)).rotation(first(4,0)).opacity(first(5,1));
    if (flip_x) sprite.flip_x(true);
    if (flip_y) sprite.flip_y(true);
    if (local.parameters[2] >= 0) sprite.blend(blend_mode::add);
    if (!colors.empty()) sprite.tint(colors.front().value);
    emit(sprite,props::position_x,motion[0]); emit(sprite,props::position_y,motion[1]);
    emit(sprite,props::scale_x,motion[2]); emit(sprite,props::scale_y,motion[3]);
    emit(sprite,props::rotation,motion[4]); emit(sprite,props::opacity,motion[5]); emit(sprite,props::tint,colors);
}

// Two sliding strips reset discontinuously at loop boundaries. One sprite per *visible* iteration
// preserves both interpolation and the ±jump. The second strip sits at its first value pre-loop.
void passing_strips(auto& stage, cast& images, const declaration& obj, int index) {
    expect(obj.loops.size() == 1 && obj.loops[0].body.size() == 1 && obj.commands.size() == 2, "Unexpected strip declarations.");
    rig parameters, movement;
    for (const auto& cmd : obj.commands) lower(parameters,cmd,0);
    const auto& loop = obj.loops.front();
    lower(movement,loop.body.front(),0);
    const auto& alpha = parameters.numeric[5];
    expect(alpha.size() == 2 && alpha[0].from == alpha[0].until && alpha[0].first == 1 &&
        alpha[1].from == alpha[1].until && alpha[1].first == 0 && movement.numeric[0].size() == 1,
        "Unexpected strip fade/move shape.");
    const auto& move = movement.numeric[0].front();
    int from = alpha[0].from, until = alpha[1].from;
    expect(move.easing == 0 && move.from == 0 && move.until > 0 && from <= loop.start && loop.start < until &&
        loop.start+loop.count*move.until >= until, "Unexpected strip lifetime.");
    int part = 0;
    auto make = [&](int a, int b) {
        return stage.sprite(id_for(index) + "-part" + std::to_string(++part),images.image(asset_path(obj.image)),index)
            .active(media_ms{a},media_ms{b}).position(move.first,obj.y);
    };
    if (from < loop.start) make(from,loop.start);
    for (int i=0; i<loop.count; ++i) {
        int a = loop.start + i*move.until, b = a + move.until;
        if (a >= until) break;
        auto s = make(a,b);
        s.move_x(media_ms{a},media_ms{b},move.first,move.last,curve(move.easing));
        if (until < b) s.track(props::opacity,[&](auto& opacity) { opacity.key(media_ms{until},0.0); });
    }
}
} // namespace

int main() {
    return storyboard::run([](context& ctx, scene& sb) {
        if (auto* chart = ctx.chart(); chart && chart->id() != "omega-rehearsal") error("Bind the prepared omega-rehearsal chart.");
        auto objects = score();
        // Commandless declaration #1 matches the beatmap backdrop, hiding it in osu!.
        sb.backdrop(backdrop::replace(rgb{0,0,0}));
        // osu! widescreen: 480 height, centered on (320,240). One root affine keeps source
        // positions and raster scales in source units instead of rounding each endpoint.
        auto stage = sb.media().group("omega-stage");
        stage.position(240,0).scale(2.25,2.25);
        cast images(ctx);
        for (int index=1; index<=static_cast<int>(objects.size()); ++index) {
            const auto& obj = objects[static_cast<std::size_t>(index-1)];
            try {
                if (index == 66 || index == 67) passing_strips(stage,images,obj,index);
                else ordinary(stage,images,obj,index);
            } catch (const std::exception& e) { error(id_for(index) + ": " + e.what()); }
        }
        std::cerr << "Omega ProtocoL: 181 drawable source declarations, 3 backdrop/no-op declarations omitted.\n";
    });
}
