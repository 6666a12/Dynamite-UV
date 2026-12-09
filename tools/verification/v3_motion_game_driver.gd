extends SceneTree
## Test-only touch injection into the actual v3 Polarity Lab gameplay scene.
## Use the fixed 120 Hz clock and a clean Standard-mode user profile.

var clock: Node
var action := 0
const TIMES := [13.025, 13.05, 14.425, 14.45]

func _initialize() -> void:
	if DisplayServer.get_name() != "headless" or OS.get_environment("DUV_VERIFY_MODE") != "v3":
		printerr("V3 input probe requires --headless and DUV_VERIFY_MODE=v3")
		quit(2)
		return
	node_added.connect(_track)
	process_frame.connect(_verify_frame)
	call_deferred("_load_game")

func _load_game() -> void:
	if change_scene_to_file("res://scenes/gameplay.tscn") != OK:
		quit(2)

func _track(node: Node) -> void:
	if node.has_method("GetSongTime"):
		clock = node

func _verify_frame() -> void:
	if not is_instance_valid(clock) or action >= TIMES.size():
		return
	var now := float(clock.call("GetSongTime"))
	if now < TIMES[action] - 1e-12:
		return
	var event := InputEventScreenTouch.new()
	event.index = 17
	# Right reverse Tap: late but within Perfect. Moving center Tap: x=1.413
	# is outside its final expanded left edge (1.425), but inside the early
	# sine-shifted edge (~1.4005) at 14.425, before the rendered frame advances.
	event.position = Vector2(1736, 920.0 - 115.0 * 2.7) if action < 2 else Vector2(280.0 + 273.2 * 1.413, 901)
	event.pressed = action % 2 == 0
	root.push_input(event, true)
	print("V3_MOTION_TOUCH action=", action, " time=", now)
	action += 1
