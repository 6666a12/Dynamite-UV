#pragma once

#include "scene.hpp"

namespace storyboard::detail {
class worker {
    inline static std::atomic_flag started_ = ATOMIC_FLAG_INIT;
public:
    template<class F> static int run(F&& author) {
        // Do not issue another handshake or clear the outer build's error state.
        static_assert(std::is_void_v<std::invoke_result_t<F, context&, scene&>>,
                      "The storyboard worker callback must synchronously return void.");
        if (current_error) reject("A storyboard build may not start another worker run.");
        if (started_.test_and_set(std::memory_order_relaxed)) return 1;
        rpc transport{std::cin, std::cout};
        std::string first_error;
        struct error_scope {
            explicit error_scope(std::string& error) { current_error = &error; }
            ~error_scope() { current_error = nullptr; }
        } scope{first_error};
        try {
            auto f = transport.call("hello", {"3"}, 2);
            auto seed = read_integer<std::uint64_t>(f[1]);
            auto owner = std::make_shared<session>(transport);
            current_error = &owner->error;
            try {
                context ctx{owner, std::move(f[0]), seed};
                scene sb{owner};
                std::invoke(std::forward<F>(author), ctx, sb);
                owner->check();
                transport.submit_scene(sb.tree_->finish());
                transport.call("done", {}, 0);
            } catch (...) {
                current_error = &first_error;
                first_error = std::move(owner->error);
                throw;
            }
            current_error = &first_error;
            return 0;
        } catch (const std::exception& e) {
            transport.fail(first_error.empty() ? std::string_view(e.what()) : std::string_view(first_error));
        } catch (...) {
            transport.fail(first_error.empty() ? "C++ storyboard author threw an unknown exception." : std::string_view(first_error));
        }
        return 1;
    }
};
} // namespace storyboard::detail

namespace storyboard {
// Entry point for one trusted host-launched process. Reserve stdout for RPC;
// write author logs to stderr. Return this status directly from main.
//
// int main() {
//     return storyboard::run([](storyboard::context&, storyboard::scene& sb) {
//         using storyboard::media_ms;
//         sb.media().rect("panel", 320, 180).active(media_ms{0}, media_ms{900})
//             .position(960, 540).fade(media_ms{0}, media_ms{900}, 1, 0, storyboard::ease::sine_out);
//     });
// }
template<class F> int run(F&& author) {
    return detail::worker::run(std::forward<F>(author));
}
} // namespace storyboard
