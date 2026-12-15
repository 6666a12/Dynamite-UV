#include <storyboard/storyboard.hpp>
#include <fstream>
#include <limits>
#include <stdexcept>

namespace {
// range_reference_t can be a prvalue with no const-lvalue conversion.
template<class T> struct moving_proxy {
    T value;
    operator T() && { return std::move(value); }
};

// Check both limits before the sticky-error author callback. Also runnable without a host.
void grid_budgets() {
    using namespace storyboard;
    auto rejects = [](const auto& indices, std::string_view expected) {
        try { detail::check_grid_indices(512 * 512, indices); }
        catch (const author_error& e) { if (std::string_view(e.what()).find(expected) != std::string_view::npos) return; throw; }
        throw std::runtime_error("Grid budget did not reject invalid selection.");
    };
    std::vector<int> indices(262144, 0);
    std::iota(indices.begin(), indices.begin() + 250000, 0);
    detail::check_grid_indices(512 * 512, indices); // Exactly both limits, including repeated cells.
    indices.back() = 250000;
    rejects(indices, "250000 distinct cells");
    indices.assign(262145, 0);
    rejects(indices, "262144 frame entries");
}
} // namespace

// Positive exact-value checks plus negative author calls caught by user code.
int main(int argc, char** argv) {
    using namespace storyboard;
    const bool standalone = argc == 2 && std::string_view(argv[1]) == "--grid-budgets";
    std::string mode;
    if (!standalone) { std::ifstream file("fault.txt"); std::getline(file, mode); }
    if (standalone || mode == "exact") {
        try { grid_budgets(); }
        catch (const std::exception& e) { std::cerr << e.what() << '\n'; return 1; }
        if (standalone) return 0;
    }
    return run([&](context& ctx, scene& sb) {
        if (mode == "exact") {
            if (bar_time{0, 1, 9007199254740991LL} + bar_duration{9007199254740990LL, 9007199254740991LL} != bar_time{1})
                throw std::runtime_error("Large-denominator exact carry failed.");
            if (!(bar_time{0, 1234567890123LL, 9007199254740990LL} > bar_time{0, 1234567890123LL, 9007199254740991LL}))
                throw std::runtime_error("Wide exact comparison failed.");
            if (bar_time{100000, 19, 21} + bar_duration{8, 21} != bar_time{100001, 2, 7})
                throw std::runtime_error("Exact mixed fraction reduction failed.");
        } else if (mode == "large") {
            std::string formula = "t";
            for (int i = 0; i < 900; ++i) formula += "\xe3\x80\x80"; // U+3000 is valid formula whitespace.
            auto padded = ease::custom(formula);
            sb.media().group("large").track(props::position_x, [&](auto& track) {
                for (int i = 0; i < 12'010; ++i)
                    if (i < 1600) track.key(media_ms{i}, 0, padded);
                    else track.key(media_ms{i}, 0);
            });
        } else if (mode == "escaped-ease" || mode == "escaped-ease-over") {
            // The same exact 1024-unit quoted token as the managed SerializationBudgets test.
            const auto easing = ease::custom("t" + std::string(510, '\t') + (mode == "escaped-ease" ? " " : "  "));
            sb.media().group("escaped").move_x(media_ms{0}, media_ms{100}, 0, 1, easing);
        } else if (mode == "unused-region-trim" || mode == "unused-region-format" || mode == "unused-region-tag") {
            // Unused crops never reach the source checker; their author-side IDs still have to be valid.
            auto image = ctx.assets().register_image("test", "ice.png");
            auto id = mode == "unused-region-trim" ? "crop\xc2\xa0" :
                      mode == "unused-region-format" ? "x\xe2\x80\x8b" "y" : "x\xf3\xa0\x80\x81" "y";
            (void)sb.region(id, image, 0, 0, 1, 1);
        } else if (mode == "nonfinite") {
            try { sb.media().rect("bad", 64, 32).position(std::numeric_limits<double>::infinity(), 10); }
            catch (const std::exception&) {} // may not publish a partially built object
        } else if (mode == "caught-callback") {
            try {
                sb.media().clip("bad", media_ms{0}, ms_duration{100}, [](auto& body) {
                    body.rect("partial", 64, 32);
                    throw std::runtime_error("intentional callback exception");
                });
            } catch (const std::exception&) {} // still fatal for the build
        } else if (mode == "caught-instances") {
            auto world = sb.media().rect("world", 400, 300).active(media_ms{}, media_ms{1000}).scene3d();
            world.camera("lens").position(0, 0, 5);
            world.define_mesh("tri").vertex(0,0,0,0,0,0,0,1).vertex(1,0,0,1,0,0,0,1)
                .vertex(0,1,0,0,1,0,0,1).triangle(0,1,2);
            try {
                world.instances("copy", "tri", 3, [](int i, auto& item) {
                    if (i == 1) throw std::runtime_error("second instance failed");
                    item.position(i + 1, 0, 0);
                });
            } catch (const std::runtime_error&) {}
        } else if (mode == "duplicate-anchor" || mode == "anchor-budget" || mode == "anchor-end") {
            auto media = sb.media();
            auto flash = media.fragment("flash", ms_duration{20}, [](auto& body) {
                body.rect("dot", 2, 2).active(media_ms{}, media_ms{20});
            });
            try {
                if (mode == "duplicate-anchor") {
                    auto choices = std::views::iota(0, 2) | std::views::transform([&](int i) {
                        return moving_proxy<anchored_placement<media_ms>>{{{"one", media_ms{20 * i}}, flash}};
                    });
                    media.place_anchors("flash", choices);
                } else if (mode == "anchor-budget") {
                    auto many = std::views::iota(0) | std::views::transform([](int i) {
                        if (i > 4096) throw std::runtime_error("Advanced past anchor 4097.");
                        return moving_proxy<placement_anchor<media_ms>>{{std::to_string(i), media_ms{20 * i}}};
                    });
                    media.place_anchors("flash", flash, many);
                } else {
                    media.place_anchors("flash", flash, {{"late", media_ms{86'399'990}}});
                }
            } catch (const author_error&) {} // Caught API errors may not publish a partial build.
        } else if (mode == "grid-index" || mode == "grid-bounds" || mode == "grid-duration") {
            auto image = ctx.assets().register_image("grid", "ice.png");
            constexpr auto loop = sequence_playback::loop;
            try {
                if (mode == "grid-index")
                    (void)sb.grid_sequence("sheet", image, {0, 0, 1, 1, 1, 1}, {0, 1}, sequence_ms{1, 3}, loop);
                else if (mode == "grid-bounds")
                    (void)sb.grid_sequence("sheet", image, {0, 0, 1, 1, 1, std::numeric_limits<int>::max(),
                        0, std::numeric_limits<int>::max()}, {0}, sequence_ms{1, 3}, loop);
                else
                    (void)sb.grid_sequence("sheet", image, {0, 0, 1, 1, 1, 1}, {0, 0, 0}, sequence_ms{86400001, 3}, loop);
            } catch (const author_error&) {}
        } else {
            throw std::runtime_error("Unexpected test case.");
        }
    });
}
