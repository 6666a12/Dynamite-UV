#pragma once

#include "values.hpp"
#include <algorithm>
#include <atomic>
#include <iostream>
#include <iterator>
#include <map>
#include <memory>
#include <optional>
#include <vector>

namespace storyboard {
class context;
class scene;
namespace detail {
class worker;
class rpc {
    static constexpr std::size_t max_payload = 4 * 1024 * 1024;
    static constexpr std::size_t max_request_line = 4 * 1024 * 1024 + 128;
    static constexpr std::size_t max_scene_chunk = 64 * 1024;
    static constexpr std::size_t max_reply_line = 2 * max_payload + 64;
    static constexpr unsigned max_requests = 250'000;
    std::istream& in_;
    std::ostream& out_;
    unsigned count_{};

    static unsigned digit(char c) {
        auto at = hex_digits.find(c);
        if (at == hex_digits.npos) reject("Invalid hex encoding from storyboard host.");
        return static_cast<unsigned>(at);
    }
    static std::string decode(std::string_view field, std::size_t& remaining) {
        if (remaining == 0) reject("Storyboard host reply exceeds its decoded budget.");
        --remaining; // Charge the delimiter just as the host does, even for an empty field.
        if (field == "-") return {};
        if (field.empty() || field.size() % 2 || field.size() / 2 > remaining)
            reject("Malformed or oversized storyboard host response field.");
        std::string decoded(field.size() / 2, '\0');
        remaining -= decoded.size();
        for (std::size_t i = 0; i < decoded.size(); ++i)
            decoded[i] = static_cast<char>((digit(field[2 * i]) << 4) | digit(field[2 * i + 1]));
        if (!valid_utf8(decoded)) reject("Storyboard host response is not UTF-8.");
        return decoded;
    }
    void send(std::string_view op, std::initializer_list<std::string_view> args, bool flush = true) {
        std::size_t size = op.size();
        for (auto field : args) {
            if (size > max_request_line - 2 || field.size() > (max_request_line - size - 1) / 2)
                reject("Storyboard request exceeds the wire limit.");
            if (!valid_utf8(field)) reject("Storyboard request fields must be UTF-8.");
            size += field.empty() ? 2 : 1 + 2 * field.size();
        }
        std::string request;
        request.reserve(size + 1);
        request += op;
        for (auto field : args) {
            request += ' ';
            if (field.empty()) request += '-';
            else for (unsigned char c : field) { request += hex_digits[c >> 4]; request += hex_digits[c & 15]; }
        }
        request += '\n';
        out_.write(request.data(), static_cast<std::streamsize>(request.size()));
        if (flush) out_.flush();
        if (!out_) reject("Could not write a storyboard request.");
    }
    void count_request(std::string_view op) {
        // Leave one slot for a terminal fail if the author exhausts the request budget.
        if (count_ >= max_requests - 1 && op != "done") reject("Storyboard request count exceeded.");
        if (count_ >= max_requests) reject("Storyboard request count exceeded.");
        ++count_;
    }
    std::vector<std::string> receive(std::string_view op, std::optional<std::size_t> expected) {
        std::string line;
        // Bound allocation before reaching a delimiter, including with a malformed host reply.
        auto* buf = in_.rdbuf();
        for (;;) {
            auto ch = buf->sbumpc();
            if (ch == std::char_traits<char>::eof()) reject("Storyboard host disconnected before replying.");
            if (ch == '\n') break;
            if (line.size() >= max_reply_line) reject("Storyboard host reply exceeds the wire limit.");
            line += static_cast<char>(ch);
        }
        if (!line.empty() && line.back() == '\r') line.pop_back();
        std::string_view rest = line;
        auto space = rest.find(' ');
        auto status = rest.substr(0, space);
        if (status != "ok" && status != "err") reject("Malformed storyboard host reply status.");
        std::vector<std::string> fields;
        std::size_t remaining = max_payload;
        while (space != rest.npos) {
            rest.remove_prefix(space + 1);
            space = rest.find(' ');
            auto max_fields = status == "err" ? 1 : expected.value_or(max_payload / 2);
            if (fields.size() >= max_fields) reject("Unexpected field count in storyboard host reply.");
            fields.push_back(decode(rest.substr(0, space), remaining));
        }
        if (status == "err") {
            if (fields.size() != 1) reject("Malformed storyboard host error.");
            reject("Storyboard host rejected " + std::string(op) + ": " + fields.front().substr(0, 2048));
        }
        if (expected && fields.size() != *expected) reject("Unexpected field count in storyboard host reply.");
        return fields;
    }
public:
    rpc(std::istream& in, std::ostream& out) : in_(in), out_(out) {}
    std::vector<std::string> call(std::string_view op, std::initializer_list<std::string_view> args = {},
                                  std::optional<std::size_t> expected = {}) {
        count_request(op);
        send(op, args);
        return receive(op, expected);
    }
    void submit_scene(std::string_view source) {
        count_request("scene");
        send("scene", {}, false);
        while (!source.empty()) {
            auto size = std::min(source.size(), max_scene_chunk);
            // Back up to a scalar boundary: each bounded frame is independently strict UTF-8.
            if (size < source.size())
                while (size > 0 && (static_cast<unsigned char>(source[size]) & 0xc0) == 0x80) --size;
            if (size == 0) reject("Storyboard scene must be UTF-8.");
            send("chunk", {source.substr(0, size)}, false);
            source.remove_prefix(size);
        }
        send("end", {});
        receive("scene", 0);
    }
    void fail(std::string_view message) noexcept {
        try {
            message = message.substr(0, 4096);
            if (!valid_utf8(message)) message = "C++ authoring failed (diagnostic was not valid UTF-8).";
            if (count_ < max_requests && out_) send("fail", {message});
        } catch (...) { /* The host rejects EOF/failed exit even if it was already disconnected. */ }
    }
};

struct source_asset {
    std::string author_path;
    bool used{};
};
using source_assets = std::map<std::string, source_asset, std::less<>>;
struct source_region {
    std::string image_id, declaration;
    bool used{};
};

// A copied builder or media handle may survive the callback, but not keep a live session.
struct session {
    rpc& wire;
    std::string error;
    mutable std::atomic_bool foreign_use{};
    std::size_t random_streams{}, random_key_bytes{};
    source_assets images, videos;
    std::map<std::string, source_region, std::less<>> regions;
    explicit session(rpc& wire) : wire(wire) {}
    void use_image(const std::string& id) {
        if (auto region = regions.find(id); region != regions.end()) {
            region->second.used = true;
            images.at(region->second.image_id).used = true;
        } else images.at(id).used = true;
    }
    void check() const {
        constexpr auto wrong_thread = "A storyboard handle may only be used within its own synchronous build thread.";
        if (current_error != &error) {
            foreign_use.store(true, std::memory_order_relaxed);
            reject(wrong_thread);
        }
        if (foreign_use.load(std::memory_order_relaxed)) reject(wrong_thread);
        if (!error.empty()) reject(error);
    }
};
inline std::shared_ptr<session> require(const std::weak_ptr<session>& owner) {
    auto current = owner.lock();
    if (!current) reject("Expired storyboard authoring handle.");
    current->check();
    return current;
}
inline void same_owner(const std::weak_ptr<session>& owner, const std::shared_ptr<session>& expected) {
    if (owner.lock() != expected) reject("A storyboard handle belongs to a different build.");
}
inline bool forbidden_name_scalar(std::uint32_t cp) noexcept {
    // Unicode Cc, Cf, Zl and Zp; the shared decoder applies these categories to scalars.
    return cp <= 31 || (cp >= 127 && cp <= 159) || cp == 0xad || (cp >= 0x600 && cp <= 0x605) ||
        cp == 0x61c || cp == 0x6dd || cp == 0x70f || cp == 0x890 || cp == 0x891 || cp == 0x8e2 ||
        cp == 0x180e || (cp >= 0x200b && cp <= 0x200f) || (cp >= 0x2028 && cp <= 0x202e) ||
        (cp >= 0x2060 && cp <= 0x2064) || (cp >= 0x2066 && cp <= 0x206f) || cp == 0xfeff ||
        (cp >= 0xfff9 && cp <= 0xfffb) || cp == 0x110bd || cp == 0x110cd ||
        (cp >= 0x13430 && cp <= 0x1343f) || (cp >= 0x1bca0 && cp <= 0x1bca3) ||
        (cp >= 0x1d173 && cp <= 0x1d17a) || cp == 0xe0001 || (cp >= 0xe0020 && cp <= 0xe007f);
}
inline void check_id(std::string_view id) {
    if (id.empty() || id.size() > 512) reject("Storyboard ID must be nonempty and at most 128 UTF-16 code units.");
    // Match shared UVSB ID checks even for unused crops (which are not emitted).
    // Length counts UTF-16 units; forbidden Cc, Cf, Zl and Zp are Unicode scalars.
    const auto outer_space = [](std::uint32_t c) {
        return c == ' ' || c == 0xa0 || c == 0x1680 || (c >= 0x2000 && c <= 0x200a) ||
               c == 0x202f || c == 0x205f || c == 0x3000;
    };
    std::size_t length = 0;
    std::uint32_t first = 0, last = 0;
    bool ok = scan_utf8(id, [&](std::uint32_t cp, std::string_view) {
        if (!length) first = cp;
        last = cp;
        length += cp > 0xffff ? 2 : 1;
        if (forbidden_name_scalar(cp))
            reject("Storyboard ID contains a control, formatting or separator character.");
    });
    if (!ok || length > 128 || outer_space(first) || outer_space(last))
        reject("Storyboard ID must be valid UTF-8, with no surrounding whitespace, and at most 128 UTF-16 code units.");
}
} // namespace detail

struct image_info { int width, height; bool operator==(const image_info&) const = default; };
enum class video_codec { h264, h265, av1 };
struct video_info {
    int width, height;
    video_codec codec;
    int frame_rate_numerator, frame_rate_denominator, frame_count;
    double frames_per_second() const { return static_cast<double>(frame_rate_numerator) / frame_rate_denominator; }
    double duration_seconds() const { return static_cast<double>(frame_count) * frame_rate_denominator / frame_rate_numerator; }
};

class image_ref {
    std::weak_ptr<detail::session> owner_;
    std::string id_;
    image_info info_;
    image_ref(const std::shared_ptr<detail::session>& owner, std::string_view id, image_info info)
        : owner_(owner), id_(id), info_(info) {}
    friend class asset_ref;
    friend class region_ref;
    friend class asset_registry;
    friend class scene;
    template<class, class> friend class root_scope;
    template<class, class, bool> friend class child_scope;
public:
    const std::string& id() const noexcept { return id_; }
};
class asset_ref : public image_ref {
    using image_ref::image_ref;
    friend class asset_registry;
};
class region_ref : public image_ref {
    using image_ref::image_ref;
    friend class scene;
};
class video_ref {
    std::weak_ptr<detail::session> owner_;
    std::string id_;
    video_info info_;
    video_ref(const std::shared_ptr<detail::session>& owner, std::string_view id, video_info info)
        : owner_(owner), id_(id), info_(info) {}
    friend class asset_registry;
    friend class scene;
public:
    const std::string& id() const noexcept { return id_; }
};

class asset_registry {
    std::weak_ptr<detail::session> owner_;
    std::map<std::string, asset_ref, std::less<>> images_;
    explicit asset_registry(const std::shared_ptr<detail::session>& owner) : owner_(owner) {}
    friend class context;
public:
    asset_registry(const asset_registry&) = delete;
    asset_registry& operator=(const asset_registry&) = delete;
    asset_ref register_image(std::string_view id, std::string_view path) {
        auto owner = detail::require(owner_);
        detail::check_id(id);
        if (owner->regions.contains(id)) detail::reject("Image ID is already assigned to a region.");
        auto f = owner->wire.call("image", {id, path}, 2);
        image_info info{detail::read_integer<int>(f[0]), detail::read_integer<int>(f[1])};
        if (info.width <= 0 || info.height <= 0) detail::reject("Malformed image dimensions from host.");
        owner->images.try_emplace(std::string(id), detail::source_asset{std::string(path)});
        return images_.try_emplace(std::string(id), asset_ref{owner, id, info}).first->second;
    }
    asset_ref image(std::string_view id) const {
        detail::require(owner_);
        auto i = images_.find(id);
        if (i == images_.end()) detail::reject("Image ID has not been registered in this build.");
        return i->second;
    }
    std::string register_stage_file(std::string_view path) {
        return detail::require(owner_)->wire.call("stagefile", {path}, 1).at(0);
    }
    video_ref register_video(std::string_view id, std::string_view path) {
        auto owner = detail::require(owner_);
        detail::check_id(id);
        auto f = owner->wire.call("video", {id, path}, 6);
        auto codec = video_codec::h264;
        if (f[2] == "h265") codec = video_codec::h265;
        else if (f[2] == "av1") codec = video_codec::av1;
        else if (f[2] != "h264") detail::reject("Unknown video codec from host.");
        video_info info{detail::read_integer<int>(f[0]), detail::read_integer<int>(f[1]), codec,
                        detail::read_integer<int>(f[3]), detail::read_integer<int>(f[4]), detail::read_integer<int>(f[5])};
        if (info.width <= 0 || info.height <= 0 || info.frame_rate_numerator <= 0 || info.frame_rate_denominator <= 0 || info.frame_count <= 0)
            detail::reject("Invalid video metadata from host.");
        owner->videos.try_emplace(std::string(id), detail::source_asset{std::string(path)});
        return video_ref{owner, id, info};
    }
    image_info info(const asset_ref& image) const {
        detail::same_owner(image.owner_, detail::require(owner_));
        return image.info_;
    }
    video_info info(const video_ref& video) const {
        detail::same_owner(video.owner_, detail::require(owner_));
        return video.info_;
    }
};

enum class note_type { tap, drag, ex_tap, hold, mixer, mine, bar_line };
enum class chart_track { left, center, right };
struct planned_note { std::string id; note_type type; chart_track track; bar_time time, end_time; };

class chart_view {
    std::weak_ptr<detail::session> owner_;
    std::string id_;
    chart_view(const std::shared_ptr<detail::session>& owner, std::string id) : owner_(owner), id_(std::move(id)) {}
    friend class context;
public:
    const std::string& id() const noexcept { return id_; }
    double bpm_at(bar_time at) const {
        return detail::read_number(detail::require(owner_)->wire.call("bpm", {at.to_string()}, 1)[0]);
    }
    media_ms to_media_ms(bar_time at, rounding mode) const {
        const char* text;
        switch (mode) {
        case rounding::floor: text = "floor"; break;
        case rounding::ceiling: text = "ceiling"; break;
        case rounding::nearest_even: text = "nearest-even"; break;
        default: detail::reject("Unknown media rounding mode.");
        }
        return media_ms{detail::read_integer<int>(detail::require(owner_)->wire.call("media", {at.to_string(), text}, 1)[0])};
    }
    std::vector<bar_time> beat_grid(bar_time from, bar_time until, int subdivisions = 1) const {
        if (from > until || subdivisions < 1) detail::reject("Invalid beat grid range or subdivisions.");
        auto fields = detail::require(owner_)->wire.call("beats", {from.to_string(), until.to_string(), detail::decimal(subdivisions)});
        constexpr std::size_t max_beat_grid_points = 12'000;
        if (fields.size() > max_beat_grid_points) detail::reject("Beat grid exceeds the point budget.");
        std::vector<bar_time> result;
        result.reserve(fields.size());
        for (auto& f : fields) result.push_back(detail::read_bar(f));
        return result;
    }
    std::vector<planned_note> notes_in(bar_time from, bar_time until) const {
        if (from > until) detail::reject("Invalid notes query range.");
        auto f = detail::require(owner_)->wire.call("notes", {from.to_string(), until.to_string()});
        if (f.size() % 5) detail::reject("Malformed planned notes reply.");
        constexpr std::string_view kinds[] = {"Tap", "Drag", "ExTap", "Hold", "Mixer", "Mine", "BarLine"};
        constexpr std::string_view tracks[] = {"Left", "Center", "Right"};
        auto index = [](std::string_view field, const auto& names) {
            for (unsigned i = 0; i < std::size(names); ++i) if (field == names[i]) return i;
            detail::reject("Unknown planned note type or track from host.");
        };
        std::vector<planned_note> result;
        result.reserve(f.size() / 5);
        for (std::size_t i = 0; i < f.size(); i += 5)
            result.push_back({std::move(f[i]), static_cast<note_type>(index(f[i + 1], kinds)),
                static_cast<chart_track>(index(f[i + 2], tracks)), detail::read_bar(f[i + 3]), detail::read_bar(f[i + 4])});
        return result;
    }
};

class random_stream {
    std::weak_ptr<detail::session> owner_;
    std::uint64_t handle_;
    random_stream(const std::shared_ptr<detail::session>& owner, std::uint64_t handle) : owner_(owner), handle_(handle) {}
    friend class build_random;
public:
    double next_unit() const {
        auto r = detail::read_number(detail::require(owner_)->wire.call("next", {detail::decimal(handle_)}, 1)[0]);
        if (r < 0 || r >= 1) detail::reject("Host random sample is outside [0, 1).");
        return r;
    }
};
class build_random {
    std::weak_ptr<detail::session> owner_;
    explicit build_random(const std::shared_ptr<detail::session>& owner) : owner_(owner) {}
    friend class context;
public:
    random_stream for_key(std::string_view key) const {
        auto owner = detail::require(owner_);
        if (key.empty()) detail::reject("Random stream key cannot be empty.");
        if (owner->random_streams >= 32'768 || key.size() > 8192 || key.size() > 4 * 1024 * 1024 - owner->random_key_bytes)
            detail::reject("Storyboard random stream budget exceeded.");
        auto handle = detail::read_integer<std::uint64_t>(owner->wire.call("rng", {key}, 1)[0]);
        ++owner->random_streams;
        owner->random_key_bytes += key.size();
        return random_stream{owner, handle};
    }
};
class context {
    asset_registry assets_;
    std::optional<chart_view> chart_;
    build_random random_;
    std::uint64_t seed_;
    context(const std::shared_ptr<detail::session>& owner, std::string chart, std::uint64_t seed)
        : assets_(owner), random_(owner), seed_(seed) {
        if (!chart.empty()) chart_ = chart_view{owner, std::move(chart)};
    }
    friend class detail::worker;
public:
    asset_registry& assets() noexcept { return assets_; }
    const chart_view* chart() const noexcept { return chart_ ? &*chart_ : nullptr; }
    const build_random& random() const noexcept { return random_; }
    std::uint64_t seed() const noexcept { return seed_; }
};
} // namespace storyboard
