#include <storyboard/storyboard.hpp>
#include <storyboard/text.hpp>

// The host launches this worker with the author project's directory as its cwd.
// Override these string literals at compile time to choose another handoff location.
#ifndef STORYBOARD_TEXT_EXAMPLE_DIRECTORY
#define STORYBOARD_TEXT_EXAMPLE_DIRECTORY "generated"
#endif
#ifndef STORYBOARD_TEXT_EXAMPLE_MANIFEST
#define STORYBOARD_TEXT_EXAMPLE_MANIFEST "layers.tsv"
#endif

int main() {
    using namespace storyboard;
    return run([](context& ctx, scene& sb) {
        const auto plan = text::load_plan(STORYBOARD_TEXT_EXAMPLE_DIRECTORY, STORYBOARD_TEXT_EXAMPLE_MANIFEST);
        int start_ms = 0;
        for (const auto& line : plan.lines()) {
            const auto end_ms = start_ms + 2000;
            if (!line.layers.empty()) {
                // Each line retains its baked alignment relative to the same stage anchor.
                // The result exposes the group and separate sprite builders for independent layers.
                text::place_line(ctx, sb.media(), plan, line.id, "text-example:" + line.id,
                    {960, 540}, media_ms{start_ms}, media_ms{end_ms});
            }
            start_ms = end_ms;
        }
    });
}
