# External test driver: use the real gameplay scene, its entry animation and root framebuffer.
extends SceneTree

func _initialize() -> void:
    capture.call_deferred()

func capture() -> void:
    var profile := OS.get_environment("DU_DIM_PROFILE").replace("\\", "/").to_lower() + "/"
    if not OS.get_user_data_dir().replace("\\", "/").to_lower().begins_with(profile):
        push_error("Refusing gameplay outside isolated user profile")
        quit(1)
        return
    if change_scene_to_file("res://scenes/gameplay.tscn") != OK:
        quit(1)
        return
    await scene_changed
    for i in 10:
        await process_frame
    if not current_scene.has_node("StageVisuals/SharedCommunityStage/StoryboardLayer") or not current_scene.has_method("ApplyGameplayEntryPresentation"):
        push_error("Expected the loaded Storyboard and gameplay entry callback")
        quit(1)
        return
    for pose in ["entry", "settled"]:
        current_scene.call("ApplyGameplayEntryPresentation", 0.2 if pose == "entry" else 1.0)
        await RenderingServer.frame_post_draw
        var pixels := root.get_texture().get_image()
        if pixels == null or pixels.is_empty() or pixels.save_png(OS.get_environment("DU_DIM_OUTPUT").path_join(pose + ".png")) != OK:
            push_error("Could not save root framebuffer")
            quit(1)
            return
    print("DIM_PIXELS_CAPTURED")
    quit()
