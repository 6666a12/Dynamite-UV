# Test driver only. Freeze judgement after loading; explicitly sample the production session.
extends SceneTree

func _initialize() -> void:
    capture.call_deferred()

func fail(reason: String) -> void:
    push_error(reason)
    quit(1)

func capture() -> void:
    var dir := OS.get_environment("DU_DRAW_OUT")
    if not OS.get_user_data_dir().replace("\\", "/").to_lower().begins_with(dir.path_join("profile/").replace("\\", "/").to_lower()):
        fail("Expected a disposable user profile")
        return
    if change_scene_to_file("res://scenes/gameplay.tscn") != OK:
        fail("Cannot load gameplay")
        return
    await scene_changed
    var canvas := current_scene.find_child("StoryboardCanvas", true, false)
    var mode := OS.get_environment("DU_DRAW_CASE")
    if mode == "stock":
        var stock := current_scene.find_child("CommunityStageBackdrop", true, false) as CanvasItem
        var dim := current_scene.get_node("BackgroundDim") as ColorRect
        if canvas != null or stock == null or not stock.is_visible_in_tree() or absf(dim.color.a - 0.37) > 0.001:
            fail("Suppression must keep the stock stage and the saved Dim")
            return
        print("DRAW_CHAIN_STOCK PASS")
        quit()
        return
    if mode == "clock":
        for attempt in 240:
            await process_frame
            if FileAccess.file_exists(OS.get_environment("DUV_VERIFY_READY")):
                break
        var gate := FileAccess.open(OS.get_environment("DUV_VERIFY_START_GATE"), FileAccess.WRITE)
        gate.close()
        # Process_frame is emitted before _Process. These captures follow the real fixed
        # clock, judgement, HUD and UpdateStoryboard; the test does not inject sample time.
        for i in 2:
            await RenderingServer.frame_post_draw
            if root.get_texture().get_image().save_png(dir.path_join("clock-%d.png" % i)) != OK:
                fail("Cannot capture transport frame")
                return
            if i == 0:
                await process_frame
        current_scene.set_process(false)
        print("DRAW_CHAIN_CLOCK PASS")
        quit()
        return
    current_scene.set_process(false)
    if canvas == null:
        fail("No Storyboard attached")
        return
    if mode == "missing":
        var late := dir.path_join("pack/storyboard/late.png")
        if OS.get_environment("DUV_VERIFY_PACK").replace("\\", "/") != dir.path_join("pack").replace("\\", "/") or not FileAccess.file_exists(late):
            fail("Expected late PNG in this run's private synthetic pack")
            return
        # Preflight saw a valid PNG. Simulate its removal before the worker needs it;
        # renaming only our private file keeps the original available for inspection.
        if DirAccess.rename_absolute(late, late + ".removed") != OK:
            fail("Cannot stage the missing-late-image case")
            return
        var slot := current_scene.find_child("StoryboardLayer", true, false) as CanvasItem
        var stock := current_scene.find_child("CommunityStageBackdrop", true, false) as CanvasItem
        var line := current_scene.get_node("StageVisuals/SharedCommunityStage/CommunityStageChrome").get_child(1) as ColorRect
        for attempt in 240:
            current_scene.call("UpdateStoryboard", 0.25, 0.0)
            await RenderingServer.frame_post_draw
            if canvas.is_visible_in_tree() and line.color.a == 0:
                break
        if not canvas.is_visible_in_tree() or line.color.a != 0 or stock.is_visible_in_tree():
            fail("Expected a displayed performance and applied native HUD before the missing cut")
            return
        for attempt in 240:
            current_scene.call("UpdateStoryboard", 5.25, 0.0)
            await RenderingServer.frame_post_draw
            if not slot.is_visible_in_tree():
                break
        if slot.is_visible_in_tree() or not stock.is_visible_in_tree() or line.color.a < 0.99:
            fail("Failed PNG must restore the stock background and HUD together")
            return
        print("DRAW_CHAIN_MISSING PASS")
        quit()
        return
    for row in [["prime", 0.05], ["first", 0.25], ["paused-pressure", 0.25], ["second", 0.75], ["end", 1.25], ["back", 0.25]]:
        var clock := float(row[1])
        for attempt in 240:
            if row[0] == "paused-pressure":
                # The real pause loop does not call UpdateStoryboard again until resume.
                current_scene.call("SuspendForPause")
                current_scene.notification(Node.NOTIFICATION_OS_MEMORY_WARNING)
            else:
                current_scene.call("UpdateStoryboard", clock, 0.0)
            await RenderingServer.frame_post_draw
            if clock >= 1.25 or (canvas.is_visible_in_tree() and int(canvas.get("ActiveDrawItems")) > 0):
                break
        var pixels := root.get_texture().get_image()
        if pixels == null or pixels.save_png(dir.path_join(str(row[0]) + ".png")) != OK:
            fail("Missing real framebuffer")
            return
        if row[0] == "paused-pressure":
            current_scene.call("ResumeFromPause")
        print("DRAW_CHAIN pose=%s items=%d batches=%d visible=%s" % [row[0], canvas.get("ActiveDrawItems"), canvas.get("SpriteBatches"), canvas.is_visible_in_tree()])
    quit()
