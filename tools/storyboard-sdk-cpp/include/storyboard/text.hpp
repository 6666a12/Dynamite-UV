#pragma once

#include "scene.hpp"
#include "detail/text_sha256.hpp"
#include <array>
#include <filesystem>
#include <fstream>
#include <limits>
#include <tuple>

namespace storyboard::text {
// A v1 plan contains prepared sprite geometry, not fonts, text, or timing.
enum class layer_scope { back, span, front };

struct baked_layer {
    layer_scope scope;
    std::string span_id, layer_id, file;
    point2 offset; // Logical top-left offset from the baked alignment anchor / baseline.
    int pixel_width, pixel_height, scale;
    std::size_t record;
};

struct baked_line {
    std::string id;
    double advance;
    std::vector<baked_layer> layers; // Explicit back-to-front draw order.
};

class baked_plan {
    std::string directory_, manifest_;
    std::vector<baked_line> lines_;
    baked_plan() = default;
    friend baked_plan load_plan(std::string_view, std::string_view);
public:
    const std::string& generated_directory() const noexcept { return directory_; }
    const std::string& manifest_path() const noexcept { return manifest_; }
    const std::vector<baked_line>& lines() const noexcept { return lines_; }
};

namespace impl {
inline constexpr std::size_t max_record_bytes = 512, max_manifest_bytes = 2 * 1024 * 1024;
inline constexpr std::size_t max_lines = 1024, max_layers = 4096, max_images = 1024;
inline constexpr int max_pixel_edge = 4096;
inline constexpr std::string_view scope_names[] = {"back", "span", "front"};

[[noreturn]] inline void fail(std::string_view path, std::size_t record, std::string_view reason) {
    std::string message = "Text plan '" + std::string(path) + "'";
    if (record != 0) message += ':' + detail::decimal(record);
    detail::reject(message + ": " + std::string(reason));
}

inline bool stable_id(std::string_view token) {
    return !token.empty() && token.size() <= 64 && std::ranges::all_of(token, [](char ch) {
        return (ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9') || ch == '_' || ch == '-';
    });
}

inline bool png_leaf(std::string_view token) {
    return token.size() == 68 && token.ends_with(".png") && std::ranges::all_of(token.substr(0, 64), [](char ch) {
        return detail::hex_digits.find(ch) != std::string_view::npos;
    });
}

inline bool device_name(std::string_view part) {
    part = part.substr(0, part.find('.'));
    while (part.ends_with(' ')) part.remove_suffix(1);
    std::string upper(part);
    for (auto& ch : upper) if (ch >= 'a' && ch <= 'z') ch = static_cast<char>(ch - 'a' + 'A');
    if (upper == "CON" || upper == "PRN" || upper == "AUX" || upper == "NUL" ||
        upper == "CONIN$" || upper == "CONOUT$") return true;
    if (!upper.starts_with("COM") && !upper.starts_with("LPT")) return false;
    auto digit = std::string_view(upper).substr(3);
    return (digit.size() == 1 && digit.front() >= '0' && digit.front() <= '9') ||
        digit == "\xc2\xb9" || digit == "\xc2\xb2" || digit == "\xc2\xb3";
}

// Forward-slash project paths; use UTF-8 for the native filesystem path on Windows too.
inline std::size_t path_length(std::string_view value, std::string_view kind, bool leaf_only) {
    const auto invalid = [&] { detail::reject(std::string(kind) + " must be a portable project-relative path."); };
    if (value.size() > 4096) invalid();
    std::size_t length = 0;
    for (;;) {
        const auto slash = value.find('/');
        const auto part = value.substr(0, slash);
        if (part.empty() || part == "." || part == ".." || part.front() == ' ' || part.back() == ' ' ||
            part.back() == '.' || part.find_first_of("\\:<>\"|?*") != part.npos || device_name(part)) invalid();
        std::size_t units = 0;
        if (!detail::scan_utf8(part, [&](std::uint32_t cp, auto) {
            units += cp > 0xffff ? 2 : 1;
            if (detail::forbidden_name_scalar(cp)) invalid();
        }) || units > 255) invalid();
        length += units;
        if (slash == value.npos) return length;
        if (leaf_only) invalid();
        ++length;
        value.remove_prefix(slash + 1);
    }
}

inline std::string join(std::string_view directory, std::string_view leaf) {
    if (directory.empty()) return std::string(leaf);
    return std::string(directory) + '/' + std::string(leaf);
}

inline std::filesystem::path regular_manifest(std::string_view relative) {
    std::filesystem::path result;
    for (auto remaining = relative;;) {
        const auto slash = remaining.find('/');
        auto part = remaining.substr(0, slash);
        result /= std::filesystem::path(std::u8string(part.begin(), part.end()));
        std::error_code error;
        const auto status = std::filesystem::symlink_status(result, error);
        const auto last = slash == remaining.npos;
        if (error || (last ? !std::filesystem::is_regular_file(status) : !std::filesystem::is_directory(status)))
            fail(relative, 0, "expected a regular manifest file in the generated directory (no symbolic links).");
        if (last) return result;
        remaining.remove_prefix(slash + 1);
    }
}

class reader {
    std::istream& input_;
    std::string_view path_;
    std::size_t record_ = 0, bytes_ = 0;
public:
    reader(std::istream& input, std::string_view path) : input_(input), path_(path) {}
    std::size_t record() const noexcept { return record_; }
    [[noreturn]] void error(std::string_view reason) const { fail(path_, record_, reason); }

    bool next(std::string& row) {
        row.clear();
        ++record_;
        for (char ch; input_.get(ch);) {
            if (++bytes_ > max_manifest_bytes) error("exceeds the 2 MiB manifest limit.");
            if (ch == '\n') {
                if (row.ends_with('\r')) row.pop_back();
                for (unsigned char byte : row) {
                    if (byte != '\t' && (byte < 0x20 || byte > 0x7e))
                        error("expected ASCII TSV fields (UTF-8 without a BOM).");
                }
                return true;
            }
            // The optional CR does not consume the record's data-byte budget.
            if (row.size() > max_record_bytes || (row.size() == max_record_bytes && ch != '\r'))
                error("record exceeds 512 bytes.");
            row += ch;
        }
        if (input_.bad() || !input_.eof()) error("could not read the manifest.");
        if (!row.empty()) error("record must end with LF or CRLF.");
        return false;
    }

    template<class T> T number(std::string_view token, T low, T high, std::string_view field) const {
        if (token.empty()) error(std::string(field) + " is empty.");
        T value{};
        const auto [end, ec] = std::from_chars(token.data(), token.data() + token.size(), value);
        if (ec != std::errc{} || end != token.data() + token.size() || !std::isfinite(value) || value < low || value > high)
            error(std::string(field) + " must be a finite number in [" + detail::decimal(static_cast<int>(low)) + ", " +
                detail::decimal(static_cast<int>(high)) + "].");
        return value;
    }
};

using layer_key = std::tuple<layer_scope, std::string, std::string>;
inline auto fields(std::string_view row, const reader& input) {
    std::array<std::string_view, 10> tokens;
    std::size_t n = 0;
    for (;;) {
        if (n == tokens.size()) input.error("record has more than 10 tab-separated fields.");
        auto tab = row.find('\t');
        tokens[n++] = row.substr(0, tab);
        if (tab == row.npos) return std::pair{tokens, n};
        row.remove_prefix(tab + 1);
    }
}

inline std::string object_id(std::string_view group_id, const baked_layer& layer) {
    std::string result = std::string(group_id) + ':' + std::string(scope_names[static_cast<int>(layer.scope)]) + ':' +
        layer.span_id + ':' + layer.layer_id;
    std::size_t units = 0;
    detail::scan_utf8(result, [&](std::uint32_t cp, auto) { units += cp > 0xffff ? 2 : 1; });
    if (units <= 128) return result; // SDK limit is in UTF-16 units, not UTF-8 bytes.
    // Stable across builds, platforms and edits to adjacent layers; not a security hash.
    std::uint64_t hash = 14695981039346656037ull;
    for (unsigned char ch : result) hash = (hash ^ ch) * 1099511628211ull;
    result = "text-layer:";
    for (int shift = 60; shift >= 0; shift -= 4) result += detail::hex_digits[(hash >> shift) & 15u];
    return result;
}
} // namespace impl

// Resolve generated_directory below the author worker's project cwd; pass "" for the project root.
// The named manifest and all referenced PNGs are sibling files. This SDK runs trusted workers, not a sandbox.
inline baked_plan load_plan(std::string_view generated_directory, std::string_view manifest_leaf = "layers.tsv") {
    const auto directory_length = generated_directory.empty() ? 0 :
        impl::path_length(generated_directory, "Text generated directory", false) + 1;
    const auto leaf_length = impl::path_length(manifest_leaf, "Text manifest filename", true);
    if (directory_length + 68 + 7 + 2 > 1024 || directory_length + leaf_length > 1024)
        detail::reject("Text generated path exceeds the UVSB export path or manifest path length limit.");
    baked_plan result;
    result.directory_ = generated_directory;
    result.manifest_ = impl::join(generated_directory, manifest_leaf);
    std::ifstream file(impl::regular_manifest(result.manifest_), std::ios::binary);
    if (!file) impl::fail(result.manifest_, 0, "could not open the manifest.");
    impl::reader input(file, result.manifest_);
    std::string row;
    if (!input.next(row) || row != "uv-text\t1") input.error("expected the header 'uv-text<TAB>1'.");

    std::set<std::string> line_ids;
    std::set<impl::layer_key> layer_ids;
    std::map<std::string, image_info, std::less<>> images;
    std::size_t layers = 0;
    bool inside_line = false;
    layer_scope previous_scope = layer_scope::back;
    while (input.next(row)) {
        const auto [fields, count] = impl::fields(row, input);
        if (fields[0] == "line") {
            if (inside_line) input.error("missing 'end' before the next line.");
            if (count != 3) input.error("'line' needs 3 tab-separated fields.");
            if (!impl::stable_id(fields[1])) input.error("line ID must match [a-zA-Z0-9_-]{1,64}.");
            if (result.lines_.size() == impl::max_lines) input.error("exceeds the 1024-line limit.");
            if (!line_ids.emplace(fields[1]).second) input.error("duplicate line ID '" + std::string(fields[1]) + "'.");
            result.lines_.push_back({std::string(fields[1]), input.number(fields[2], 0.0, detail::measure, "advance"), {}});
            inside_line = true;
            previous_scope = layer_scope::back;
            layer_ids.clear();
        } else if (fields[0] == "end") {
            if (count != 1 || !inside_line) input.error("'end' must close an open line and have no fields.");
            inside_line = false;
        } else if (fields[0] == "layer") {
            if (!inside_line) input.error("'layer' must follow a 'line' record.");
            if (count != 10) input.error("'layer' needs 10 tab-separated fields.");
            if (++layers > impl::max_layers) input.error("exceeds the 4096-layer limit.");
            auto scope = fields[1] == "back" ? layer_scope::back : fields[1] == "span" ? layer_scope::span : layer_scope::front;
            if (fields[1] != impl::scope_names[static_cast<int>(scope)]) input.error("scope must be back, span or front.");
            if (scope < previous_scope) input.error("layers must be ordered back, span, front within a line.");
            previous_scope = scope;
            if (!fields[2].empty() && (scope != layer_scope::span || !impl::stable_id(fields[2])))
                input.error("span ID must be empty for back/front, or empty or [a-zA-Z0-9_-]{1,64} for span.");
            if (!impl::stable_id(fields[3])) input.error("layer ID must match [a-zA-Z0-9_-]{1,64}.");
            if (!layer_ids.emplace(scope, fields[2], fields[3]).second)
                input.error("duplicate scope/span/layer key in line '" + result.lines_.back().id + "'.");
            if (!impl::png_leaf(fields[4])) input.error("file must be a lowercase 64-hex name followed by '.png'.");
            auto x = input.number(fields[5], -detail::measure, detail::measure, "x offset");
            auto y = input.number(fields[6], -detail::measure, detail::measure, "y offset");
            auto width = input.number(fields[7], 1, impl::max_pixel_edge, "pixel width");
            auto height = input.number(fields[8], 1, impl::max_pixel_edge, "pixel height");
            if (fields[9] != "1" && fields[9] != "2") input.error("scale must be 1 or 2.");
            auto [seen, inserted] = images.try_emplace(std::string(fields[4]), image_info{width, height});
            if (!inserted && seen->second != image_info{width, height}) input.error("one PNG has conflicting dimensions in the plan.");
            if (images.size() > impl::max_images) input.error("exceeds the 1024-unique-PNG limit.");
            result.lines_.back().layers.push_back({scope, std::string(fields[2]), std::string(fields[3]), std::string(fields[4]),
                {x, y}, width, height, fields[9] == "1" ? 1 : 2, input.record()});
        } else input.error("expected 'line', 'layer', or 'end'.");
    }
    if (inside_line) input.error("missing 'end' for line '" + result.lines_.back().id + "'.");
    return result;
}

// These handles, like the regular SDK builders, may only be used during the authoring callback.
// Position, pivot, scale and active are already set on each sprite. Tracks and other properties remain available.
template<class T> struct placed_layer {
    layer_scope scope;
    std::string span_id, layer_id, object_id;
    sprite_builder<T> sprite;
};

template<class T, class D, bool AllowClips> struct placed_line {
    group_builder<T, D, AllowClips> group;
    // Independent authored layers only; reserved '__' composites still draw but expose no handle.
    std::vector<placed_layer<T>> layers;
};

// anchor.x is the baked alignment origin and anchor.y the baseline. Child positions use logical
// offsets verbatim; only the bitmap scale is inverted. The group order is relative to its siblings;
// children get strictly increasing orders in manifest order, independent of their IDs.
// PNG IDs hash the exact UTF-8 project-relative path, including directory and leaf.
// Reusing bytes in a different bake directory therefore doesn't alias a different path.
template<class T, class D, bool AllowClips>
placed_line<T, D, AllowClips> place_line(context& ctx, child_scope<T, D, AllowClips> target, const baked_plan& plan,
                                        std::string_view line_id, std::string_view object_id,
                                        point2 anchor, T from, T until, int order = 0) {
    if (!impl::stable_id(line_id)) detail::reject("Text placement line ID must match [a-zA-Z0-9_-]{1,64}.");
    auto line = std::ranges::find(plan.lines(), line_id, &baked_line::id);
    if (line == plan.lines().end()) impl::fail(plan.manifest_path(), 0, "unknown line ID '" + std::string(line_id) + "'.");
    detail::check_id(object_id);
    detail::range(anchor.x, -detail::measure, detail::measure, "Text anchor X");
    detail::range(anchor.y, -detail::measure, detail::measure, "Text baseline Y");
    if (from >= until) detail::reject("Text placement needs an active interval with from < until.");
    (void)detail::time_text(until);
    static_assert(impl::max_layers <= std::numeric_limits<int>::max());

    std::set<std::string> used_ids{std::string(object_id)};
    std::vector<std::string> sprite_ids;
    sprite_ids.reserve(line->layers.size());
    for (const auto& layer : line->layers) {
        auto id = impl::object_id(object_id, layer);
        if (!used_ids.insert(id).second) impl::fail(plan.manifest_path(), layer.record, "generated text object ID collision.");
        sprite_ids.push_back(std::move(id));
    }

    std::map<std::string_view, asset_ref, std::less<>> assets;
    for (const auto& layer : line->layers) {
        if (assets.contains(layer.file)) continue;
        const auto path = impl::join(plan.generated_directory(), layer.file);
        auto asset = ctx.assets().register_image("text-png:" + impl::path_sha256(path), path);
        auto declared = image_info{layer.pixel_width, layer.pixel_height};
        const auto actual = ctx.assets().info(asset);
        if (actual != declared) impl::fail(plan.manifest_path(), layer.record, "PNG '" + layer.file + "' dimensions " +
            detail::decimal(actual.width) + 'x' + detail::decimal(actual.height) + " do not match the plan's " +
            detail::decimal(declared.width) + 'x' + detail::decimal(declared.height) + '.');
        assets.emplace(layer.file, std::move(asset));
    }

    auto group = target.group(object_id, order);
    group.active(from, until).position(anchor.x, anchor.y);
    placed_line<T, D, AllowClips> result{group, {}};
    result.layers.reserve(line->layers.size());
    for (std::size_t i = 0; i < line->layers.size(); ++i) {
        const auto& layer = line->layers[i];
        auto sprite = group.sprite(sprite_ids[i], assets.at(layer.file), static_cast<int>(i));
        const auto inverse = 1.0 / layer.scale;
        sprite.active(from, until).position(layer.offset.x, layer.offset.y).pivot(0, 0).scale(inverse, inverse);
        if (!layer.layer_id.starts_with("__"))
            result.layers.push_back({layer.scope, layer.span_id, layer.layer_id, std::move(sprite_ids[i]), sprite});
    }
    return result;
}
} // namespace storyboard::text
