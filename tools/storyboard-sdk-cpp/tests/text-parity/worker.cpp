#include <storyboard/storyboard.hpp>
#include <storyboard/text.hpp>

int main() {
    using namespace storyboard;
    return run([](context& ctx, scene& sb) {
        std::string long_id;
        for (int i = 0; i < 107; ++i) long_id += "界";
        long_id += ":𠮷";
        auto verse = text::load_plan("Verse"), chorus = text::load_plan("Chorus");
        auto fragment = sb.media().fragment("caption-fragment", ms_duration{60}, [&](auto& body) {
            text::place_line(ctx, body, verse, "caption", "fragment-text", {30, 10}, media_ms{10}, media_ms{40});
        });
        sb.media().place("fragment-copy", fragment, media_ms{500});
        sb.media().clip("inline-text-clip", media_ms{600}, ms_duration{60}, [&](auto& body) {
            text::place_line(ctx, body, chorus, "caption", "inline-text", {40, 10}, media_ms{10}, media_ms{40});
        });
        auto place = [&](const auto& plan, std::string id, int i) {
            auto placed = text::place_line(ctx, sb.media(), plan, "caption", id, {20.0 + i, 40},
                media_ms{100 + i*100}, media_ms{200 + i*100});
            if (placed.layers.size() != 2) throw std::runtime_error("missing independent layer");
            placed.layers.at(1).sprite.opacity(.25);
            // A child with a wider window must still disappear at its parent's boundary.
            placed.group.rect("marker:" + std::to_string(i), 3, 4, 2).active(media_ms{0}, media_ms{1000});
        };
        place(verse, long_id, 0);
        place(chorus, "sub:title", 1);
        place(verse, "repeat:verse", 2);
    });
}
