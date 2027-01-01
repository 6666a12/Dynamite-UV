extends SceneTree

# Run from an empty project so source-tree shaders cannot mask missing PCK resources.
func _initialize():
    var args = OS.get_cmdline_user_args()
    if args.size() < 1 or args.size() > 2 or not ProjectSettings.load_resource_pack(args[0]):
        push_error("Cannot mount exported stage PCK")
        quit(1)
        return
    var required = {
        "res://shaders/note_material.gdshader": "Shader",
        "res://shaders/bleed_hud.gdshader": "Shader",
        "res://shaders/note_surface.gdshader": "Shader",
        "res://assets/fonts/SpaceGrotesk-Regular.woff2": "Font",
        "res://assets/fonts/SpaceGrotesk-Bold.woff2": "Font",
        "res://assets/fonts/SourceHanSansCN-VF.woff2": "Font",
        "res://assets/fonts/UiRegular.tres": "Font",
    }
    var failed = false
    if args.size() == 2:
        required["res://assets/fonts/Orbitron.woff2"] = "Font"
        required["res://assets/ui/cover-sample.png"] = "Texture2D"
        for shader in ["chassis", "core_filter", "straight", "frost"]:
            required["res://shaders/ui/%s.gdshader" % shader] = "Shader"
        for theme in ["glacier", "celadon", "dawn", "vesper"]:
            for suffix in ["rail.png", "seed.png", "glyph.webp", "home-fallback.webp", "lock-fallback.webp", "mode-fallback.webp"]:
                required["res://assets/ui/core/%s-%s" % [theme, suffix]] = "Texture2D"
            if FileAccess.get_file_as_bytes("res://assets/ui/core/%s.meshgz" % theme).size() < 1024:
                push_error("Missing menu mesh " + theme)
                failed = true
        for data in ["themes.json", "optics.glslinc"]:
            if FileAccess.get_file_as_string("res://assets/ui/core/" + data).is_empty():
                push_error("Missing menu resource " + data)
                failed = true
        var descriptor = "res://" + args[1]
        var list = FileAccess.get_file_as_string("res://.godot/extension_list.cfg").strip_edges().split("\n")
        if list != PackedStringArray([descriptor]) or not FileAccess.file_exists(descriptor):
            push_error("Missing or unexpected capture extension list or descriptor")
            failed = true
        elif DirAccess.dir_exists_absolute("res://testdata") or ResourceLoader.exists("res://assets/models/detonation-orrery-mk2.glb"):
            push_error("Developer-only material is present in the capture export")
            failed = true
        else:
            print("PACK_CAPTURE_EXTENSION PASS ", descriptor)
    for path in required:
        if not ResourceLoader.exists(path, required[path]):
            push_error("Missing exported resource: " + path)
            failed = true
            continue
        var resource = ResourceLoader.load(path, required[path])
        if resource == null:
            push_error("Cannot load exported resource: " + path)
            failed = true
        elif resource is Shader:
            var material = ShaderMaterial.new()
            material.shader = resource
            # The core downsampler only reads built-in canvas inputs.
            var builtin_filter = path == "res://shaders/ui/core_filter.gdshader"
            if resource.code.is_empty() or (not builtin_filter and resource.get_shader_uniform_list().is_empty()):
                push_error("Invalid exported shader: " + path)
                failed = true
            else:
                print("PACK_RESOURCE PASS ", path)
        elif path.ends_with("/UiRegular.tres") and (not resource.has_char(0x8C31) or not resource.has_char(0x42)):
            push_error("Exported composite font is missing Han or Latin glyphs: " + path)
            failed = true
        else:
            print("PACK_RESOURCE PASS ", path)
    if not failed:
        print("EDITOR_PACK_RESOURCES PASS")
    quit(1 if failed else 0)
