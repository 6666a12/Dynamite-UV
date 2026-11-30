#include <storyboard/storyboard.hpp>
#include <fstream>
#include <limits>
#include <stdexcept>

// Positive exact-value checks plus negative author calls caught by user code.
int main() {
    using namespace storyboard;
    return run([](context&, scene& sb) {
        std::string mode;
        { std::ifstream file("fault.txt"); std::getline(file, mode); }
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
        } else {
            throw std::runtime_error("Unexpected test case.");
        }
    });
}
