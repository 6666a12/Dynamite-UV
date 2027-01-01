extends Node
## Test-only autoload; emits native viewport events, observes live formal nodes/pixels.
## Never loads/substitutes a page, sets a product field, invokes a product callback, or captures the desktop.
var out:=OS.get_environment('DU_QA_OUT')
var suite:=OS.get_environment('DU_QA_SUITE')
var failed:=false
var trail:Array=[]
var t:=0.
var mark_at:=Vector2(-400,-400)
var pressed:=false
var pointer:Control
var formal_covers:=0
var last_cover:=false
func _ready():
 process_mode=Node.PROCESS_MODE_ALWAYS
 var real:=OS.get_user_data_dir().simplify_path().replace('\\','/').to_lower();var want:=OS.get_environment('DU_QA_EXPECT_USER').simplify_path().replace('\\','/').to_lower()
 if real!=want or not real.contains('/.tmp/production-migration-qa/runs/') or DirAccess.dir_exists_absolute('res://testdata'):
  print('MIGRATION QA FAIL: unsafe user/project root; actual=',real,' expected=',want);get_tree().quit(12);return
 var layer:=CanvasLayer.new();layer.layer=95;add_child(layer);pointer=Control.new();pointer.mouse_filter=Control.MOUSE_FILTER_IGNORE;pointer.size=Vector2(1920,1080);layer.add_child(pointer);pointer.draw.connect(_pointer_ink)
 call_deferred('run_tour')
func _pointer_ink():
 pointer.draw_arc(mark_at,12.,0.,TAU,36,Color(1,1,1,.85),1.7,true);if pressed:pointer.draw_circle(mark_at,8.,Color(1,1,1,.30))
func _process(d):
 t+=d;if pointer!=null:pointer.queue_redraw()
 var nav=get_node_or_null('/root/TransitionDirector')
 if nav!=null and nav.get_child_count()>0:
  var layer=nav.get_child(0);if layer.get_child_count()>0:
   var shield=layer.get_child(0);var covered:bool=shield is CanvasItem and shield.visible
   if covered and not last_cover:formal_covers+=1
   last_cover=covered
func wait_s(s:float):await get_tree().create_timer(s,true,false,false).timeout
func scene(id:String)->bool:return get_tree().current_scene!=null and get_tree().current_scene.scene_file_path=='res://scenes/'+id+'.tscn'
func require(what:bool,why:String)->bool:
 if failed:return false
 trail.append({'check':why,'pass':what,'time':t});print('CHECK ',why,': ',what)
 if not what:
  failed=true;report(false);push_error('MIGRATION QA FAIL: '+why);get_tree().quit(2)
 return what
func report(ok):
 var f:=FileAccess.open(out+'/result.json',FileAccess.WRITE);if f!=null:f.store_string(JSON.stringify({'suite':suite,'pass':ok,'route':str(get_tree().current_scene.scene_file_path if get_tree().current_scene!=null else ''),'formalCoverEntries':formal_covers,'evidence':trail},'  '));f.close()
func shot(id:String):
 if DisplayServer.get_name()=='headless':return
 await RenderingServer.frame_post_draw
 var im:=get_viewport().get_texture().get_image();if not require(im!=null and not im.is_empty(),'viewport '+id):return
 im.save_png(out+'/frames/'+id+'.png');trail.append({'frame':id,'time':t})
func active_page(id:String):
 for i in 600:
  if scene(id) and not get_tree().paused and not last_cover:break
  await get_tree().process_frame
 await wait_s(1.30 if id=='main' else .82);return require(scene(id) and not last_cover and not get_tree().paused,'arrived and input unlocked: '+id)
func touch_at(index:int,p:Vector2,down:bool,cancelled:=false):
 var event:=InputEventScreenTouch.new()
 event.index=index
 event.position=p
 event.pressed=down
 event.canceled=cancelled
 get_viewport().push_input(event,true)
 mark_at=p
 pressed=down

func click(p:Vector2):
 touch_at(2,p,true)
 await wait_s(.07)
 touch_at(2,p,false)
 await wait_s(.13)

func key(code:int,ctrl:=false,unicode:=0):
 for down in [true,false]:
  var e:=InputEventKey.new()
  e.device=0
  e.pressed=down
  e.keycode=code
  e.physical_keycode=code
  e.ctrl_pressed=ctrl
  e.unicode=unicode if down else 0
  get_viewport().push_input(e,true)

func enter(edit:LineEdit,value:String):
 await click(edit.get_global_rect().get_center())
 if not require(edit.has_focus() and edit.is_editing(),'native touch opened text input'):return
 key(KEY_A,true)
 key(KEY_BACKSPACE)
 await get_tree().process_frame
 for ch in value:
  key(ch.to_upper().unicode_at(0),false,ch.unicode_at(0))
  await get_tree().process_frame
 require(edit.text==value,'field received fixture text')

func named(id:String):return get_tree().current_scene.find_child(id,true,false)
func visible_id(id:String)->bool:
 var n=named(id);return n is CanvasItem and n.is_visible_in_tree()
func click_id(id:String)->bool:
 var n=named(id);if not require(n is Control and n.is_visible_in_tree(),'visible control '+id):return false
 await click(n.get_global_rect().get_center());return true
func wait_release(id:String)->bool:
 for i in 350:
  if named(id)!=null and (visible_id(id) or visible_id('StoreExpanded')):return true
  await get_tree().process_frame
 return require(false,'real release identity absent: '+id)
func edits()->Array:
 var a:Array=[];for c in get_tree().current_scene.find_children('*','LineEdit',true,false):
  if c.is_visible_in_tree():a.append(c)
 a.sort_custom(func(l,r):return l.global_position.y<r.global_position.y);return a

func play_menu():
 await click(Vector2(364,668))
 await wait_s(.60)

func library_page()->bool:
 await play_menu()
 await click(Vector2(314,389))
 if not await active_page('song_select'):return false
 return require(named('Search') is LineEdit and named('TrackPreview') is AudioStreamPlayer,'library controls ready')

func playing()->bool:
 var audio:=named('TrackPreview') as AudioStreamPlayer
 return audio!=null and audio.playing and not audio.stream_paused

func wait_preview()->bool:
 for i in 180:
  if playing():return true
  await get_tree().process_frame
 return require(false,'preview did not start')

func settings_page()->bool:
 await click(Vector2(262,835))
 return await active_page('settings')

func home():
 await shot('01-home')
 touch_at(2,Vector2(364,668),true)
 touch_at(2,Vector2(364,668),false,true)
 await wait_s(.77)
 if not await settings_page():return
 await click(Vector2(83,62))
 if not await active_page('main'):return
 await play_menu()
 await shot('02-modes')
 for locked in [Vector2(257,679),Vector2(1522,681)]:
  await click(locked)
  if not require(scene('main') and not last_cover,'locked mode remains on main'):return
 await click(Vector2(942,534))
 await wait_s(.7)
 if not await library_page():return
 if not await wait_preview():return
 await click(Vector2(93,57))
 if not await active_page('main'):return
 await click(Vector2(1524,376))
 if not await active_page('online'):return
 require(picker_edit()!=null,'store requests a server before login')

func palette():
 if not await settings_page():return
 await click(Vector2(196,474))
 await wait_s(.38)
 await click(Vector2(1505,962))
 if not await active_page('note_colors'):return
 if not require(formal_covers>=2,'formal page transitions'):return
 await shot('01-palette')
 await click(Vector2(1290,763))
 var field:=named('Entry0') as LineEdit
 if not require(field!=null and field.is_visible_in_tree(),'HEX field visible'):return
 await enter(field,'FF5500')
 if failed:return
 await click(Vector2(1174,679))
 if not require(not visible_id('Entry0'),'valid hex closes entry'):return
 await shot('02-edited')
 await click(Vector2(1628,991))
 await wait_s(.28)
 var saved=JSON.parse_string(FileAccess.get_file_as_string('user://settings.json'))
 if not require(saved is Dictionary and saved.notePalettes[saved.activeNotePalette].colors[0]=='FF5500','saved color is the accepted value'):return
 await click(Vector2(96,65))
 await active_page('settings')

func library():
 if not await library_page():return
 if not await wait_preview():return
 await shot('01-library')
 await click(Vector2(279,664))
 if not require(not playing(),'preview pauses on touch'):return
 await click(Vector2(279,664))
 if not await wait_preview():return
 await enter(named('Search'),'Signal Room')
 if failed:return
 await wait_s(.6)
 await shot('02-filtered')
 await click(Vector2(74,419))
 await wait_s(.42)
 await click(Vector2(578,793))
 if not await active_page('settings'):return
 await click(Vector2(88,55))
 if not await active_page('song_select'):return
 if not require(named('Search').text=='Signal Room','query restored after settings'):return
 await click(Vector2(71,410))
 await wait_s(.5)
 if not await wait_preview():return
 await start_track('Signal Room')

func start_track(title:String):
 await click(Vector2(1650,973))
 if not await active_page('gameplay'):return
 var label:=named('SongTitle') as Label
 require(label!=null and label.text==title,'gameplay received selected song '+title)

func write_fixture_wav(path:String,bytes:PackedByteArray)->bool:
 var f:=FileAccess.open(path,FileAccess.WRITE)
 if f==null:return false
 f.store_buffer(bytes);f.close()
 return FileAccess.get_file_as_bytes(path)==bytes

func song_load():
 if not await library_page():return
 if not await wait_preview():return
 var player:=named('TrackPreview') as AudioStreamPlayer
 var path:='user://charts/migration-5/audio.wav'
 var original:=FileAccess.get_file_as_bytes(path)
 if not require(original.size()>4096 and original.slice(0,4).get_string_from_ascii()=='RIFF','isolated WAV fixture'):return
 var replaced:=original.duplicate()
 for i in range(44,4096):replaced[i]=0
 var replacement:=AudioStreamWAV.load_from_buffer(replaced)
 var first:=player.stream as AudioStreamWAV
 if not require(first!=null and replacement!=null and first.data!=replacement.data,'distinct PCM fixtures'):return
 if not require(write_fixture_wav(path,replaced) and player.stream==first,'replacement preserves current preview'):return
 # A new difficulty must load the current media, even with the same path and byte count.
 await click(Vector2(556,782))
 for i in 180:
  if playing() and player.stream!=first:break
  await get_tree().process_frame
 var refreshed:=player.stream as AudioStreamWAV
 if not require(refreshed!=null and refreshed.data==replacement.data,'new choice auditions replacement'):return
 if not require(write_fixture_wav(path,original),'change disk again before START'):return
 await start_track('Arc Current')
 if failed:return
 var matched:=false
 for music in get_tree().current_scene.find_children('*','AudioStreamPlayer',true,false):
  if music.bus=='Music' and music.stream is AudioStreamWAV:
   matched=matched or (music.stream as AudioStreamWAV).data==replacement.data
 require(matched,'START uses the prepared PCM snapshot')

func picker_edit()->LineEdit:
 for e in edits():
  if e.placeholder_text.begins_with('https'):return e
 return null
func discover_confirm():
 var address:=picker_edit();if not require(address!=null,'real server identity picker'):return
 await enter(address,OS.get_environment('DU_QA_URL'));await click(Vector2(680,550))
 var confirm:Button=null
 for i in 240:
  for b in get_tree().current_scene.find_children('*','Button',true,false):
   if b.is_visible_in_tree() and not b.disabled and b.text.contains('确认此服务器身份'):confirm=b
  if confirm!=null:break
  await get_tree().process_frame
 if not require(confirm!=null,'descriptor discovered; explicit identity confirmation enabled'):return
 await click(confirm.get_global_rect().get_center());await wait_s(.25)
func sign_in():
 var es:=edits();if not require(es.size()==2 and es[1].secret,'confirmed identity before account credentials'):return
 await enter(es[0],OS.get_environment('DU_QA_USER'));await enter(es[1],OS.get_environment('DU_QA_PASS'));await click(Vector2(1330,772))
func store():
 await play_menu()
 await click(Vector2(1523,381))
 if not await active_page('online'):return
 if not require(picker_edit()!=null,'fresh store intent opens picker automatically'):return
 get_tree().current_scene.propagate_notification(NOTIFICATION_WM_GO_BACK_REQUEST)
 await wait_s(.3);if not require(scene('online') and picker_edit()==null,'system back dismisses server picker and cancels pending store'):return
 # Affirm cancellation by signing in on that same page: a valid response must NOT take us to store.
 await shot('00-account-pass');if not await click_id('OnlineSwitchServer'):return
 await discover_confirm();if failed:return
 await sign_in();if failed:return
 var signout:Button=null
 for i in 300:
  if not scene('online'):break
  for b in get_tree().current_scene.find_children('*','Button',true,false):
   if b.text=='退出登录' and b.is_visible_in_tree() and not b.disabled:signout=b
  if signout!=null:break
  await get_tree().process_frame
 await wait_s(.55);if not require(scene('online') and signout!=null,'cancelled store intent does not redirect even after real successful login'):return
 await click(signout.get_global_rect().get_center());await wait_s(.4);key(KEY_ESCAPE);if not await active_page('main'):return
 await click(Vector2(1523,381))
 if not await active_page('online'):return
 if picker_edit()!=null:
  await discover_confirm();if failed:return
 await sign_in();if failed:return
 if not await active_page('store'):return
 var row:='StoreRelease_134ecc9a759a4df4b1c560af3bbba800';if not await wait_release(row):return
 var original_row:=named(row) as Control
 if not require(original_row!=null,'real release row exists before folding'):return
 if not visible_id('StoreExpanded'):
  if not await click_id(row):return
 await wait_s(.45)
 if not require(visible_id('StoreExpanded') and is_instance_valid(original_row) and named(row)==original_row,'opening details preserves the existing release row'):return
 if not await click_id('StoreFold'):return
 for i in 180:
  if not visible_id('StoreExpanded') and visible_id(row):break
  await get_tree().process_frame
 if not require(not visible_id('StoreExpanded') and visible_id(row) and is_instance_valid(original_row) and named(row)==original_row,'folding details reveals the same release row'):return
 if not await click_id(row):return
 await wait_s(.45)
 if not require(visible_id('StoreExpanded') and is_instance_valid(original_row) and named(row)==original_row,'the same release row still opens details after folding'):return
 await shot('01-loopback-release');if not await click_id('StoreFilterInstalled'):return
 await wait_s(.3);if not require(visible_id('StoreEmpty') and visible_id('StoreShowAll') and not visible_id('StoreExpanded') and not visible_id('StorePrimary') and not visible_id(row),'empty installed: no stale release or CTA'):return
 await shot('02-empty-installed');if not await click_id('StoreShowAll'):return
 if not await wait_release(row):return
 await wait_s(.45);await shot('03-restored-catalog');if not require(not visible_id('StoreEmpty') and not visible_id('StoreShowAll'),'all restores real release'):return
 if not require(visible_id('StorePrimary') and not named('StorePrimary').disabled,'restored selection offers its real download'):return
 await click_id('StorePrimary');var installed:=false
 for j in 450:
  if named('StorePrimary').text=='前往本地选曲':installed=true;break
  await get_tree().process_frame
 if not require(installed,'archive downloaded, verified and published to app-owned installer'):return
 await shot('04-downloaded');await click_id('StorePrimary');if not await active_page('song_select'):return
 if not await wait_preview():return
 await shot('05-installed-in-library')
 await start_track('Synthetic Pulse')

func calibration():
 if not await settings_page():return
 await click(Vector2(1463,585))
 if not await active_page('calibration'):return
 await click(Vector2(169,593))
 await click(Vector2(169,593))
 var settings=JSON.parse_string(FileAccess.get_file_as_string('user://settings.json'))
 if not require(settings is Dictionary and settings.calibrationTargetSamples==8,'reduced target persisted'):return
 await shot('01-ready')
 await click(Vector2(1580,917))
 await wait_s(.5)
 await click(Vector2(930,829))
 await shot('02-sampling')
 await click(Vector2(1580,917))
 await click(Vector2(86,60))
 if not await active_page('settings'):return
 var after=JSON.parse_string(FileAccess.get_file_as_string('user://settings.json'))
 require(settings.timingOffsetMs==after.timingOffsetMs,'restart and back do not apply unaccepted samples')

func settings_rail():
 if not await settings_page():return
 await click(Vector2(123,711))
 await wait_s(.5)
 await shot('01-theme-section')
 await click(Vector2(1465,335))
 await wait_s(.7)
 await shot('02-theme-picker')
 await click(Vector2(1379,615))
 await wait_s(.7)
 await click(Vector2(1671,937))
 await wait_s(.5)
 var cfg=JSON.parse_string(FileAccess.get_file_as_string('user://menu.json'))
 if not require(cfg is Dictionary and cfg.Theme=='dawn','theme applied to current menu'):return
 await click(Vector2(93,55))
 if await active_page('main'):await shot('03-home')

func song_layout():
 if not await library_page():return
 if not await wait_preview():return
 var search:=named('Search') as LineEdit
 var fixed:=search.get_global_rect()
 await shot('01-closed')
 await click(Vector2(71,410))
 await wait_s(.5)
 await shot('02-open')
 if not require(search.get_global_rect()==fixed and search.visible,'settings drawer leaves search stable'):return
 # The lower part of HARD is covered by the drawer, below the Settings button.
 await click(Vector2(556,860))
 await wait_s(.45)
 if not require(scene('song_select') and is_instance_valid(search) and search.get_global_rect()==fixed,'drawer blocks underlying difficulty taps'):return
 key(KEY_ESCAPE)
 await wait_s(.5)
 if not require(scene('song_select') and playing(),'closing drawer retains preview'):return
 await shot('03-closed')
 await start_track('Arc Current')
 if failed:return
 var label:=named('DifficultyLabel') as Label
 require(label!=null and label.text.to_upper().contains('NORMAL'),'covered tap leaves the active difficulty unchanged')

func run_tour():
 if not await active_page('main'):return
 match suite:
  'home':await home()
  'palette':await palette()
  'library':await library()
  'song-load':await song_load()
  'song-layout':await song_layout()
  'store':await store()
  'calibration':await calibration()
  'settings-rail':await settings_rail()
  _:require(false,'unknown suite');return
 if failed:return
 report(true);print('MIGRATION QA PASS '+suite);await wait_s(.28)
 get_tree().root.close_requested.emit()
 await wait_s(3.0)
 require(false, "client ignored the close request")
