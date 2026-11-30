// Tiny independent process for adversarial transport tests, not an SDK author example.
#include <chrono>
#include <fstream>
#include <iostream>
#include <iterator>
#include <string>
#include <string_view>
#include <thread>

static std::string hex(std::string_view text) {
    const std::string_view d = "0123456789abcdef";
    std::string out;
    for (unsigned char ch : text) { out += d[ch >> 4]; out += d[ch & 15]; }
    return out;
}

static void send(const std::string& line) { std::cout << line << '\n' << std::flush; }
static std::string read() { std::string line; std::getline(std::cin, line); return line; }
static void scene(std::string_view source) {
    send("scene");
    const auto cr = source.find('\r');
    if (cr != std::string_view::npos && cr + 1 < source.size()) {
        send("chunk " + hex(source.substr(0, cr + 1)));
        source.remove_prefix(cr + 1); // cut a CRLF between frames; do not normalize source bytes
    }
    send("chunk " + hex(source)); send("end"); read();
}

static bool image(std::string_view id, std::string_view path) {
    send("image " + hex(id) + " " + hex(path));
    return read() == "ok 31 31"; // width=1, height=1; v3 must not add a path to the response.
}

static bool video(std::string_view id, std::string_view path) {
    send("video " + hex(id) + " " + hex(path));
    return read() == "ok 3136 3136 68323634 34 31 34"; // 16x16 h264, 4/1 fps, four frames.
}

int main() {
    std::string mode;
    { std::ifstream config("fault.txt"); std::getline(config, mode); }
    if (mode == "no-handshake") { send("debug text on stdout"); return 0; }
    if (mode == "wrong-version") { send("hello 32"); return 0; }
    if (mode == "truncated") { std::cout << "hello 33" << std::flush; return 0; }
    if (mode == "huge") { std::cout << std::string(4 * 1024 * 1024 + 512, 'x') << std::flush; return 0; }
    send("hello 33"); read();
    if (mode == "missing-done") return 0;
    if (mode == "stall" || mode == "cancel") {
        send("scene"); send("chunk " + hex("storyboard 0\n"));
        if (mode == "cancel") { std::ofstream ready("worker.ready"); ready << "ready\n"; }
        std::this_thread::sleep_for(std::chrono::seconds(30));
        return 0;
    }
    if (mode == "wrong-utf8") { send("scene"); send("chunk ff"); return 0; }
    if (mode == "huge-chunk") { send("scene"); send("chunk " + std::string(2 * (64 * 1024 + 1), 'a')); return 0; }
    if (mode == "empty-chunk") { send("scene"); send("chunk -"); return 0; }
    if (mode == "query-during-scene") { send("scene"); send("bpm 30"); return 0; }
    if (mode == "missing-end") { send("scene"); send("chunk " + hex("storyboard 0\n")); return 0; }
    if (mode == "fail-during-scene") { send("scene"); send("fail " + hex("partial transfer failure")); return 0; }
    if (mode == "unknown") { send("bogus"); read(); return 0; }
    if (mode == "author-error") { send("fail " + hex("test exception")); return 3; }
    if (mode == "unbound-query") { send("bpm 30"); read(); return 0; }
    if (mode == "unsafe-asset") { send("image " + hex("a") + " " + hex("../bad.png")); read(); return 0; }
    if (mode == "no-scene") { send("done"); return 0; }
    if (mode == "unfinished-geometry") {
        scene("storyboard 0\nshape \"bad\" kind=\"rect\" width=-2 height=1 clock=\"media-ms\"\n");
    } else if (mode == "unknown-hud") {
        scene("storyboard 0\nhud \"no-such-target\" clock=\"media-ms\"\n");
    } else if (mode == "declared-asset") {
        if (!image("another", "ice.png")) return 9;
        scene("storyboard 0\nasset \"ice\" file=\"assets/ice.png\"\n");
    } else if (mode == "mismatched-asset") {
        if (!image("ice", "ice.png") || !image("another", "frost.png")) return 9;
        scene("storyboard 0\nasset \"ice\" file=\"assets/frost.png\"\n");
    } else if (mode == "declared-video") {
        if (!video("another", "signal.mp4")) return 9;
        scene("storyboard 0\nvideo-asset \"signal\" file=\"assets/signal.mp4\"\n");
    } else if (mode == "mismatched-video") {
        if (!video("signal", "signal.mp4") || !video("another", "spare.mp4")) return 9;
        scene("storyboard 0\nvideo-asset \"signal\" file=\"assets/spare.mp4\"\n");
    } else if (mode == "crop-bounds") {
        if (!image("ice", "ice.png")) return 9;
        scene("storyboard 0\nasset \"ice\" file=\"assets/ice.png\"\n"
              "region \"oversized\" asset=\"ice\" x=0 y=0 width=2 height=1\n");
    } else if (mode == "video-bounds") {
        if (!video("signal", "signal.mp4")) return 9;
        scene("storyboard 0\nvideo-asset \"signal\" file=\"assets/signal.mp4\"\n"
              "video \"overrun\" use=\"signal\" at=0 until=1000 source-in=1\n");
    } else if (mode == "valid") {
        if (!image("ice", "ice.png") || !image("unused", "frost.png") || !video("signal", "signal.mp4")) return 9;
        std::ifstream file("authored.uvsb", std::ios::binary);
        const std::string source{std::istreambuf_iterator<char>(file), std::istreambuf_iterator<char>()};
        if (source.empty()) return 9;
        scene(source);
    } else {
        scene("storyboard 0\n");
    }
    if (mode == "duplicate-scene") send("scene");
    send("done"); read();
    if (mode == "trailing") send("done");
    return mode == "crash-after-done" ? 7 : 0;
}
