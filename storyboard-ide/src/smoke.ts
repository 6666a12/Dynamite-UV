import { dialog, type BrowserWindow } from "electron"
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs"
import { join } from "node:path"
import { setTimeout as delay } from "node:timers/promises"

export async function smoke(win: BrowserWindow) {
  const js = (s: string) =>
    win.webContents.executeJavaScript(s, true).catch((error) => {
      console.error("Smoke check failed", s)
      throw error
    })
  async function until(expr: string) {
    for (let n = 0; n < 120; n++) {
      if (await js(expr)) return
      await delay(100)
    }
    await capture("failure")
    throw Error(expr + " failed: " + (await js("document.body.innerText.slice(-700)")))
  }
  async function capture(name: string) {
    await js("new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(()=>resolve(true))))")
    await delay(300)
    const img = await win.webContents.capturePage()
    writeFileSync(join(__dirname, name + ".png"), img.toPNG())
  }
  const click = (id: string) => js("document.querySelector('" + id + "').click()")
  await until("document.body.innerText.includes('120.00 BPM')")
  await capture("normal")
  const mouse = async (type: "mouseDown" | "mouseMove" | "mouseUp", ratio: number) => {
    const { x, y } = await js("document.querySelector('.rail').getBoundingClientRect().toJSON()")
    const width = await js("document.querySelector('.rail').clientWidth")
    win.webContents.sendInputEvent({
      type,
      x: Math.round(x + ratio * width),
      y: Math.round(y + 12),
      button: "left",
      clickCount: 1,
      modifiers: type === "mouseUp" ? [] : ["leftbuttondown"],
    })
    await delay(80)
  }
  await mouse("mouseDown", 0.125)
  await mouse("mouseMove", 0.25)
  await mouse("mouseUp", 0.25)
  await until("document.querySelector('.copyRange')?.title.includes('from=\"2\" until=\"4\"')")
  await click(".attach")
  await js("document.querySelector('.compose textarea').focus()")
  await win.webContents.insertText("复查亮度")
  await click("#add")
  await click("#clearRange")
  await click(".note button")
  await until("document.querySelector('.copyRange')?.title.includes('from=\"2\" until=\"4\"')")
  await click(".rename")
  await until("!!document.querySelector('.editNote textarea')")
  await win.webContents.insertText("再看")
  await click(".editNote button")
  await until("document.querySelector('.note').innerText.includes('再看')")
  await click(".note button[title=删除笔记]")
  await click("#listen")
  await until("parseFloat(document.querySelector('.ruler input').value)>4.02")
  await click("#pro")
  await until("document.querySelector('#listen').getAttribute('aria-pressed')==='true'")
  await click("#listen")
  await click("#pin")
  await until("!!document.querySelector('#showA')")
  await click("#showA")
  await until("document.querySelector('.state').innerText.includes('A ·')")
  await capture("comparison")
  await click("#showB")
  await until("document.querySelector('.state').innerText.includes('B ·')")
  await click("#pin")
  await until("!document.querySelector('#showA')")
  await click("#clearRange")
  await mouse("mouseDown", 0.125)
  await mouse("mouseMove", 0.141)
  await js("window.dispatchEvent(new Event('blur'))")
  await mouse("mouseUp", 0.141)
  await until("document.querySelector('.copyRange')?.title.includes('until=\"2+1/4\"')")
  await click("#listen")
  const playTime = "parseFloat(document.querySelector('.ruler input').value)"
  await until(playTime + ">4.24")
  await until(playTime + "<4.18")
  await click("#listen")
  await click("#clearRange")
  await click(".controls button:first-child")
  await until("parseFloat(document.querySelector('.ruler input').value)===0")
  await click("#normal")
  await click("#play")
  await until("parseFloat(document.querySelector('.ruler input').value)>.2")
  await click("#pro")
  await click("#play")
  await until("document.querySelector('main.pro .cm-content')?.innerText.includes('storyboard 0')")
  await capture("pro")
  await click("#edit")
  await click("#compile")
  await until("document.querySelector('.state').innerText.includes('草稿预览')")
  const pixels = "document.querySelector('#stage').getContext('2d').getImageData(960,225,1,1).data[2]"
  await until(pixels + ">175")
  await js("document.querySelector('.cm-content').focus()")
  await win.webContents.insertText("broken ")
  await until("document.querySelector('.warning')?.innerText.includes('源码已修改')")
  await click("#compile")
  await until("document.querySelector('.problems').innerText.includes('UVSB')")
  await until("document.querySelector('.warning').innerText.includes('生成失败')")
  await click("#previewDiff")
  await until("document.querySelector('.difference .after')?.innerText.includes('broken')")
  await click("#tab-chart")
  await until("!document.querySelector('.difference')")
  await click(".jump")
  await until(
    "document.activeElement.classList.contains('cm-content') && document.activeElement.innerText.includes('broken')",
  )
  const shortcut = (keyCode: string) =>
    win.webContents.sendInputEvent({ type: "keyDown", keyCode, modifiers: ["control"] })
  shortcut("Z")
  await until("!document.querySelector('.cm-content').innerText.includes('broken')")
  shortcut("Y")
  await until("document.querySelector('.cm-content').innerText.includes('broken')")
  shortcut("F")
  await until("!!document.querySelector('.cm-search')")
  win.webContents.sendInputEvent({ type: "keyDown", keyCode: "Escape" })
  await until("!document.querySelector('.cm-search')")
  await until(pixels + ">175")
  await click("#normal")
  await js("document.querySelector('#noteAuthor').focus()")
  await win.webContents.insertText("Alice")
  await js("document.querySelector('textarea').focus()")
  await win.webContents.insertText("此处保留星轨")
  await click("#add")
  await until("document.querySelector('.note')?.innerText.includes('保留星轨')")
  await click("#pro")
  await until("document.querySelector('.cm-content').innerText.includes('broken')")
  win.setSize(1050, 700)
  await until("innerWidth<1100 && " + pixels + ">175")
  await delay(600)
  await capture("narrow")
  await click("#normal")
  await click("#chart")
  await until("document.querySelectorAll('.choice').length===2")
  await click(".choice:last-child")
  await until("document.querySelector('.state').innerText.includes('尚未绑定')")
  await until("!document.querySelector('.note') && !document.querySelector('.warning')")
  await click("#chart")
  await until("document.querySelectorAll('.choice').length===2")
  await click(".choice")
  await until("document.querySelector('.note')?.innerText.includes('保留星轨')")
  await until("document.querySelector('.state').innerText.includes('谱包演出')")
  await click("#pro")
  await until("document.querySelector('.cm-content').innerText.includes('broken')")
  await until("document.querySelector('.warning').innerText.includes('源码已修改')")
  win.setSize(1480, 930)
  await click("#tab-cs")
  await until("!!document.querySelector('#generate')")
  await click("#pin")
  await until("!!document.querySelector('#showA')")
  await click("#generate")
  await until("!!document.querySelector('#stop')")
  await click("#stop")
  await until("document.querySelector('.problems').innerText.includes('已取消')")
  await until(
    "!document.querySelector('#tab-output') && document.querySelector('.state').innerText.includes('谱包演出')",
  )
  await click("#generate")
  await until("document.querySelector('.state').innerText.includes('C# 生成')")
  await until("document.querySelector('.problems').innerText.includes('64 pulses')")
  await click("#tab-output")
  await until("document.querySelector('.editor:not([hidden]) .cm-content').innerText.includes('pulse-0')")
  await click("#tab-cs")
  const editor = "document.querySelector('[data-language=cs] .cm-content')"
  async function point(x: number, y: number, expected: string, commit = true) {
    await until("!!document.querySelector('#pickLayer.armed')")
    await delay(140)
    const rect = await js("document.querySelector('#stage').getBoundingClientRect().toJSON()")
    const at = {
      x: Math.round(rect.x + (x / 1920) * rect.width),
      y: Math.round(rect.y + (y / 1080) * rect.height),
    }
    win.webContents.sendInputEvent({ type: "mouseMove", ...at })
    await until("document.querySelector('.pickTag')?.innerText.includes('" + expected + " ·')")
    if (commit) {
      for (const type of ["mouseDown", "mouseUp"] as const)
        win.webContents.sendInputEvent({ type, ...at, button: "left", clickCount: 1 })
      await until("document.querySelector('.inspectTools strong')?.textContent==='" + expected + "'")
    }
  }
  async function language(value: string) {
    await js(
      "(()=>{const s=document.querySelector('#language');s.value='" +
        value +
        "';s.dispatchEvent(new Event('change',{bubbles:true}))})()",
    )
    await until(
      "document.documentElement.lang==='" +
        value +
        "' && localStorage.getItem('studio:locale')==='" +
        value +
        "'",
    )
  }
  await click("#pick")
  await point(960, 360, "pulse-0")
  await until("document.querySelector('.commands').innerText.includes('18:1')")
  await until("document.querySelectorAll('.nodeRow').length===64")
  const sorted = `Array.from(document.querySelectorAll("[data-node]"),el=>el.dataset.node).every((name,i)=>name==="pulse-"+i)`
  await until(sorted)
  await click("#hideNode")
  await until("document.querySelector('.readouts').innerText.includes('当前帧未绘制')")
  await click("#hideNode")
  await click(".treeTabs button:nth-child(3)")
  await until("document.querySelector('.symbol small')?.textContent==='64'")
  await until(sorted)
  await language("en")
  await until(
    "document.querySelector('#generate').innerText.includes('Run') && document.querySelector('.readouts').innerText.includes('Opacity')",
  )
  await until("document.querySelector('.inspectTools strong').textContent==='pulse-0'")
  await until(
    "document.querySelector('.state').textContent.includes('C# build') && document.querySelector('.problems').textContent.includes('Generated.uvsb')",
  )
  await capture("inspector")
  await click(".instanceLens")
  await until("document.querySelector('.instances .reviewHead')?.innerText.includes('64/64')")
  await js("document.querySelector('.instances input').focus()")
  await win.webContents.insertText("pulse-10")
  await until(
    "document.querySelectorAll('.instance').length===1 && !!document.querySelector('[data-instance=pulse-10]')",
  )
  await click(".revealInstance")
  await until(playTime + "===5 && document.querySelector('.inspectTools strong')?.textContent==='pulse-10'")
  await capture("instances")
  await click(".controls button:first-child")
  await language("zh-CN")
  await click("#showA")
  await until("!document.querySelector('.instances,.instanceLens')")
  await click(".treeTabs button:nth-child(2)")
  await until("document.querySelectorAll('.nodeRow').length===3")
  await click("#pick")
  await point(180, 930, "landscape")
  await until("document.querySelector('#goUV').disabled")
  await click("#showB")
  await until("document.querySelectorAll('.nodeRow').length===64")
  await click("[data-node=pulse-63]")
  await click("#locateTime")
  await until("Number(document.querySelector('.ruler input').value)===31.5")
  await click(".controls button:first-child")
  await click("#pin")
  await until("!document.querySelector('#showA')")
  await click("#tab-cs")
  await js(editor + ".focus()")
  shortcut("Home")
  await win.webContents.insertText("broken ")
  await until("!!document.querySelector('[data-language=cs] .cm-lintRange-error')")
  await until("document.querySelector('#goCS')?.disabled")
  await click(".treeTabs button:first-child")
  await click("#problems")
  await until("document.querySelector('.problems').innerText.includes('CS')")
  await capture("author")
  await until(
    "!document.querySelector('.instanceLens') && document.querySelector('.changeMarker')?.offsetHeight>0",
  )
  await click(".changeMarker")
  await until("document.querySelector('.difference .after')?.innerText.includes('broken')")
  await capture("changes")
  await click("#tab-chart")
  await click(".jump")
  await until("document.activeElement===" + editor)
  shortcut("Z")
  await until("!document.querySelector('[data-language=cs] .cm-lintRange-error')")
  await click("#tab-uvsb")
  await until("document.querySelector('.cm-content').innerText.includes('broken')")
  shortcut("P")
  await until("!!document.querySelector('.palette input')")
  await win.webContents.insertText("Generator")
  win.webContents.sendInputEvent({ type: "keyDown", keyCode: "Enter" })
  await until("!!document.querySelector('#generate')")
  const keyPress = (keyCode: string) => win.webContents.sendInputEvent({ type: "keyDown", keyCode })
  await js(editor + ".focus()")
  shortcut("G")
  await until("!!document.querySelector('.cm-goto-line input')")
  await win.webContents.insertText("15:30")
  await js("document.querySelector('.cm-goto-line form').requestSubmit()")
  await until("document.querySelector('.commands').innerText.includes('15:30')")
  keyPress("F12")
  await until("document.querySelector('.commands').innerText.includes('8:13')")
  win.webContents.sendInputEvent({ type: "keyDown", keyCode: "F12", modifiers: ["shift"] })
  await until("document.querySelectorAll('.reference').length===2")
  await click(".reference")
  await until("document.querySelector('.commands').innerText.includes('15:28')")
  shortcut("G")
  await until("!!document.querySelector('.cm-goto-line input')")
  await win.webContents.insertText("15:34")
  await js("document.querySelector('.cm-goto-line form').requestSubmit()")
  await until("document.querySelector('.commands').innerText.includes('15:34')")
  shortcut("Space")
  await until("document.querySelector('.cm-tooltip-autocomplete')?.innerText.includes('BeatGrid')")
  await until(`['.cm-completionLabel','.cm-completionDetail'].every(selector=>{
    const a=getComputedStyle(document.querySelector('[data-language=cs] .cm-scroller'))
    const b=getComputedStyle(document.querySelector(selector))
    return ['fontFamily','fontSize','fontStyle','lineHeight'].every(k=>a[k]===b[k])
  })`)
  keyPress("Escape")
  async function indent(line: number, spaces: number) {
    shortcut("G")
    await until("!!document.querySelector('.cm-goto-line input')")
    await win.webContents.insertText(line + ":999")
    await js("document.querySelector('.cm-goto-line form').requestSubmit()")
    await until("document.activeElement===" + editor)
    keyPress("Enter")
    await until(
      "document.querySelector('.commands').innerText.includes('" + (line + 1) + ":" + (spaces + 1) + "')",
    )
    shortcut("Z")
    await until("!document.querySelector('#tab-cs').textContent.includes('•')")
  }
  await indent(8, 8)
  await indent(16, 12)
  await indent(20, 16)
  await indent(23, 12)
  keyPress("F8")
  await until("document.activeElement===document.querySelector('.cm-content')")
  // Substitute only the native pickers. Exercise IPC, the real project store and the renderer.
  const prefix = join(__dirname, "test-project-")
  const folder = mkdtempSync(prefix)
  const project = join(folder, "orbit.storyboard")
  const save = dialog.showSaveDialog,
    open = dialog.showOpenDialog
  try {
    dialog.showSaveDialog = async () => ({ filePath: project, canceled: false })
    dialog.showOpenDialog = async () => ({ filePaths: [join(project, "project.json")], canceled: false })
    await click("#tab-cs")
    shortcut("S")
    await until("document.querySelector('.fileState')?.innerText.includes('已保存')")
    const diskNotes = () => JSON.parse(readFileSync(join(project, "notes.json"), "utf8")).notes
    if (diskNotes()[0]?.author !== "Alice") throw Error("Expected signed note")
    await click("#normal")
    await js("document.querySelector('#noteAuthor').select()")
    await win.webContents.insertText("Bob")
    await mouse("mouseDown", 0.125)
    await mouse("mouseMove", 0.25)
    await mouse("mouseUp", 0.25)
    await click(".attach")
    await js("document.querySelector('.compose textarea').focus()")
    await win.webContents.insertText("第二小节的光带可以再暗一点。")
    await click("#add")
    await until("document.querySelector('#saveNotebook').innerText.includes('•')")
    await click("#saveNotebook")
    await until("document.querySelector('#saveNotebook').innerText.includes('已保存')")
    if (diskNotes()[1]?.author !== "Bob" || diskNotes()[1]?.span?.until.bar !== "4")
      throw Error("Missing range note")
    await click("#clearRange")
    await click("#pro")
    await js(editor + ".focus()")
    await win.webContents.insertText("/*保存验证*/")
    await until("document.querySelector('.fileState').innerText.includes('未保存')")
    shortcut("S")
    await until("document.querySelector('.fileState').innerText.includes('已保存')")
    const source = join(project, "src/Generator.cs")
    if (!readFileSync(source, "utf8").includes("保存验证")) throw Error("Generator.cs was not saved")
    writeFileSync(source, "// 磁盘版本\n" + readFileSync(source, "utf8"))
    await click(".fileTools button:nth-of-type(2)")
    await until(editor + ".innerText.includes('磁盘版本')")
    await click("#normal")
    await until(
      "Array.from(document.querySelectorAll('.noteAuthor'),el=>el.textContent.split(' ')[0]).join(',')==='Alice,Bob'",
    )
    await click(".loopNote")
    await until(
      playTime + ">4.05 && document.querySelector('#listen')?.getAttribute('aria-pressed')==='true'",
    )
    await click("#listen")
    await until("document.querySelector('.attach').offsetWidth>120")
    await capture("handoff")
    win.setSize(1040, 680)
    await until(
      "innerWidth<1060 && document.querySelector('.attach').scrollWidth<=document.querySelector('.attach').clientWidth",
    )
    await capture("handoff-small")
    win.setSize(1480, 930)
    // Another editor changed the very note Bob is revising. Reopening must not allow a stale overwrite.
    await click(".rename")
    await until("!!document.querySelector('.editNote textarea')")
    await win.webContents.insertText("本地想法")
    await click(".editNote button")
    await until("document.querySelector('.noteAuthor')?.innerText.includes('Bob')")
    const path = join(project, "notes.json")
    const remote = JSON.parse(readFileSync(path, "utf8"))
    remote.notes[0].text = "另一位作者"
    writeFileSync(path, JSON.stringify(remote))
    await click("#saveNotebook")
    await until("document.querySelector('.overlay')?.innerText.includes('同一条笔记')")
    await click(".overlay .close")
    await js("window.confirm=()=>true;true")
    await click("#pro")
    await click(".fileTools button:nth-of-type(2)")
    await until("document.querySelector('#saveNotebook').textContent.includes('另存工程')")
    await click("#normal")
    const copy = join(folder, "recovery.storyboard")
    dialog.showSaveDialog = async () => ({ filePath: copy, canceled: false })
    await click("#saveNotebook")
    await until("document.querySelector('.noteScope')?.textContent==='recovery.storyboard'")
    const recovered = JSON.parse(readFileSync(join(copy, "notes.json"), "utf8")).notes[0]
    if (
      recovered.author !== "Alice" ||
      recovered.editedBy !== "Bob" ||
      !recovered.text.includes("本地想法") ||
      diskNotes()[0].text !== "另一位作者"
    )
      throw Error("Conflict recovery lost authorship or replaced remote edits")
    await click("#clearRange")
    await click(".controls button:first-child")
    await click("#pro")
    await until("document.querySelector('.state').innerText.includes('本机草稿')")
    await click("#palette")
    await until("!!document.querySelector('.palette input')")
    await win.webContents.insertText("返回谱包")
    keyPress("Enter")
    await until("document.querySelector('.state').innerText.includes('谱包演出')")
    await click("#tab-uvsb")
    await until("document.querySelector('.cm-content').innerText.includes('broken')")
  } finally {
    dialog.showSaveDialog = save
    dialog.showOpenDialog = open
    if (folder.startsWith(prefix)) rmSync(folder, { recursive: true, force: true })
  }
  // Overlapping objects. The front group rotates its local clipping rectangle.
  await js("document.querySelector('.cm-content').focus()")
  shortcut("A")
  await until("!window.getSelection().isCollapsed")
  await win.webContents.insertText(`storyboard 0
shape "base" order=-1 kind="rect" width=1920 height=1080 clock="media-ms" {
 active from=0 until=10000
 base "position.x" 960
 base "position.y" 540
}
group "mask" clock="media-ms" {
 base "position.x" 960
 base "position.y" 540
 base "rotation" 90
 clip-rect x=0 y=-200 width=200 height=400
 shape "disc" kind="ellipse" width=400 height=400 { active from=0 until=10000 }
}`)
  await click("#compile")
  await until("document.querySelector('.state').innerText.includes('草稿预览')")
  await click("#pick")
  await point(960, 490, "base", false)
  await point(1120, 700, "base", false)
  await point(960, 600, "disc")
  await until("document.querySelector('.commands').textContent.includes('12:2')")
  await capture("picked")
  await click("#soloNode")
  await click("#pick")
  await point(960, 600, "disc", false)
  keyPress("Escape")
  await until(
    "!document.querySelector('#pickLayer.armed') && document.querySelector('.inspectTools strong').innerText==='disc'",
  )
  await click("#pick")
  await js("window.dispatchEvent(new Event('blur'))")
  await until("!document.querySelector('#pickLayer.armed')")
  await click("#soloNode")
  await click("#normal")
  await language("en")
  await until(
    "document.querySelector('.note').textContent.includes('保留星轨') && document.querySelector('.sideTabs').textContent.includes('Creative notes')",
  )
  await click("#pro")
  await until(
    "document.querySelector('.inspectTools strong').innerText==='disc' && document.querySelector('.cm-content').innerText.includes('mask')",
  )
  await language("zh-CN")
  await language("en")
  await win.loadFile(join(__dirname, "index.html"))
  await until(
    "document.querySelector('#language')?.value==='en' && document.querySelector('.note')?.innerText.includes('保留星轨')",
  )
  await click("#pro")
  await until("document.querySelector('.cm-content').innerText.includes('mask')")
  await language("zh-CN")
  const pane = (name: string) => "document.querySelector('[data-pane=" + name + "]')"
  const size = (name: string) => "Number(" + pane(name) + ".getAttribute('aria-valuenow'))"
  async function resizePane(
    name: string,
    delta: number,
    finish: "commit" | "cancel" | "blur" | "lost" = "commit",
  ) {
    const { x, y, width, height } = await js(pane(name) + ".getBoundingClientRect().toJSON()")
    const vertical = height > width
    const at = { x: Math.floor(x + width / 2), y: Math.floor(y + height / 2) }
    const to = { x: at.x + (vertical ? delta : 0), y: at.y + (vertical ? 0 : delta) }
    const before = await js(size(name))
    await js(pane(name) + ".addEventListener('pointerdown',e=>window.testPointer=e.pointerId,{once:true})")
    win.webContents.sendInputEvent({
      type: "mouseDown",
      ...at,
      button: "left",
      clickCount: 1,
      modifiers: ["leftbuttondown"],
    })
    await delay(60)
    win.webContents.sendInputEvent({
      type: "mouseMove",
      ...to,
      button: "left",
      modifiers: ["leftbuttondown"],
    })
    await until(size(name) + "!==" + before)
    const next = await js(size(name))
    if (finish === "cancel") keyPress("Escape")
    if (finish === "blur") await js("window.dispatchEvent(new Event('blur'))")
    if (finish === "lost") await js(pane(name) + ".releasePointerCapture(window.testPointer)")
    await delay(80)
    if (finish !== "commit")
      win.webContents.sendInputEvent({ type: "mouseMove", ...at, modifiers: ["leftbuttondown"] })
    win.webContents.sendInputEvent({ type: "mouseUp", ...to, button: "left", clickCount: 1 })
    await delay(80)
    await until(size(name) + "===" + (finish === "cancel" ? before : next))
    return next
  }
  await resizePane("files", 50, "cancel")
  const fileWidth = await resizePane("files", 36, "blur")
  await resizePane("properties", -28, "lost")
  await resizePane("editor", -60)
  await resizePane("problems", -24)
  const timelineHeight = await resizePane("timeline", -46)
  await click(".asideToggle")
  await resizePane("notes", 42)
  await click(".sideTabs button:last-child")
  await click("#normal")
  await until(size("timeline") + "!==" + timelineHeight)
  await click("#pro")
  await until(size("timeline") + "===" + timelineHeight)
  win.setSize(1040, 680)
  await until(
    "innerWidth<1060 && document.querySelector('.viewer').offsetWidth>=306 && document.querySelector('.code').offsetWidth>=324",
  )
  await capture("split")
  win.setSize(1480, 930)
  await until(size("files") + "===" + fileWidth)
  await click("#focus")
  await until("!document.querySelector('[data-pane=editor]')")
  await click("#focus")
  await until(size("files") + "===" + fileWidth)
  await click("#tab-cs")
  shortcut("W")
  await until("!document.querySelector('#tab-cs')")
  await click(".closeTab")
  await click(".closeTab")
  await until("document.querySelector('.emptyEditor')?.innerText.includes('Ctrl+N')")
  await js(`(async()=>{
    const c=document.createElement("canvas")
    c.width=c.height=10
    c.getContext('2d').fillStyle="#258bd0"
    c.getContext('2d').fillRect(0,0,10,10)
    const dt=new DataTransfer()
    dt.items.add(new File([await new Promise(r=>c.toBlob(r))],"sky.png",{type:"image/png"}))
    const input=document.querySelector('.emptyEditor input')
    input.files=dt.files
    input.dispatchEvent(new Event("change",{bubbles:true}))
  })()`)
  await until("!!document.querySelector('#clearBackground')")
  await capture("empty")
  await click("#newFile")
  await until("!!document.querySelector('dialog[open] input')")
  await win.webContents.insertText("intro")
  keyPress("Enter")
  const activeDoc = "document.querySelector('.editor:not([hidden]) .cm-content')"
  await until(
    "document.activeElement===" +
      activeDoc +
      " && document.querySelector('.chosen.fileTab').innerText.includes('intro.uvsb')",
  )
  shortcut("A")
  await until("!window.getSelection().isCollapsed")
  await win.webContents.insertText(
    'storyboard 0\nshape "intro2" kind="rect" width=40 height=40 clock="media-ms" { active from=0 until=10000 }',
  )
  keyPress("F5")
  await until("document.querySelector('.state').innerText.includes('intro.uvsb')")
  await click(".closeTab")
  await click("[data-node=intro2]")
  await click("#goUV")
  await until(
    activeDoc +
      ".innerText.includes('intro2') && document.querySelector('.commands').innerText.includes('2:1')",
  )
  shortcut("N")
  await until("!!document.querySelector('dialog[open] input')")
  await win.webContents.insertText("INTRO.uvsb")
  await until("document.querySelector('dialog button[type=submit]').disabled")
  keyPress("Escape")
  await until("!document.querySelector('dialog')")
  await click(".closeTab")
  await win.loadFile(join(__dirname, "index.html"))
  await until(
    "!!document.querySelector('main.pro #clearBackground') && !!document.querySelector('aside .details')",
  )
  await until(size("files") + "===" + fileWidth + " && " + size("timeline") + "===" + timelineHeight)
  await click("#clearBackground")
  await until("!localStorage.getItem('studio:editorBackground')")
  shortcut("P")
  await until("!!document.querySelector('.palette input')")
  await win.webContents.insertText("intro")
  keyPress("Enter")
  await until(activeDoc + ".innerText.includes('intro2')")
  await js(pane("editor") + ".focus()")
  keyPress("Home")
  await until(size("editor") + "===324")
  await js(pane("editor") + ".dispatchEvent(new MouseEvent('dblclick',{bubbles:true}))")
  await until(size("editor") + ">324")
  await click("#resetLayout")
  await until(
    "!document.querySelector('[data-pane=notes]') && !document.querySelector('.inspector') && " +
      size("files") +
      "!==" +
      fileWidth,
  )
  await click('.files button[title="intro.uvsb"]')
  await until(
    activeDoc +
      ".innerText.includes('intro2') && document.querySelector('.cm-content').innerText.includes('mask')",
  )
  shortcut("N")
  await until("!!document.querySelector('dialog[open] input')")
  await win.webContents.insertText("alternate")
  await click("dialog button[type=submit]")
  await until(
    "document.activeElement===" + activeDoc + " && " + activeDoc + ".innerText.includes('backdrop')",
  )
  await win.webContents.insertText("broken ")
  await until("document.querySelector('.jump')?.innerText.includes('alternate.uvsb')")
  await js(
    "document.querySelector('.fileTab.chosen').dispatchEvent(new MouseEvent('auxclick',{button:1,bubbles:true}))",
  )
  await until(activeDoc + ".innerText.includes('intro2') && !document.querySelector('.jump')")
  await click('.files button[title="alternate.uvsb"]')
  await until("document.querySelector('.jump')?.innerText.includes('alternate.uvsb')")
  await click(".jump")
  await until("document.activeElement===" + activeDoc + " && " + activeDoc + ".innerText.includes('broken')")
  await win.loadFile(join(__dirname, "index.html"))
  await until(
    "document.querySelectorAll('.fileTab').length===2 && " + activeDoc + ".innerText.includes('broken')",
  )
  // Only stub the native confirmation dialog for these temporary scripts.
  await js("window.confirm=()=>false;true")
  await click("#discardScript")
  await until(activeDoc + ".innerText.includes('broken')")
  await js("window.confirm=()=>true;true")
  await click("#discardScript")
  await until(activeDoc + ".innerText.includes('intro2') && document.querySelectorAll('.fileTab').length===1")
  await click("#compile")
  await until("document.querySelector('.state').innerText.includes('intro.uvsb')")
  await click("#discardScript")
  await until(
    "!!document.querySelector('.emptyEditor') && document.querySelector('.state').innerText.includes('谱包演出')",
  )
  await win.loadFile(join(__dirname, "index.html"))
  await until(
    "!!document.querySelector('.emptyEditor') && !document.querySelector('.files button[title$=\".uvsb\"]')",
  )
  await click("#newFile")
  await until("!!document.querySelector('dialog[open] input')")
  await win.webContents.insertText("effects")
  keyPress("Enter")
  await until("document.activeElement===" + activeDoc)
  await mouse("mouseDown", 0.125)
  await mouse("mouseMove", 0.25)
  await mouse("mouseUp", 0.25)
  await click("#effects")
  await until("!!document.querySelector('.gallery[open]')")
  keyPress("Escape")
  await until("!document.querySelector('.gallery') && document.activeElement===" + activeDoc)
  await click("#effects")
  await until("!!document.querySelector('.gallery[open]')")
  await click("[data-effect=effectFade]")
  await until("document.querySelector('.effectDetails pre')?.innerText.includes('from=\"2\" until=\"4\"')")
  await capture("gallery")
  await click("#insertEffect")
  await until("window.getSelection().toString()==='fade-1'")
  keyPress("Tab")
  await until("window.getSelection().toString()==='1'")
  shortcut("Z")
  await until("!" + activeDoc + ".innerText.includes('fade-1')")
  shortcut("Y")
  await until(activeDoc + ".innerText.includes('fade-1')")
  keyPress("F5")
  await until("document.querySelector('.state').innerText.includes('effects.uvsb')")
  async function suggest(source: string, expected: string) {
    await js(activeDoc + ".focus()")
    shortcut("A")
    await until("!window.getSelection().isCollapsed")
    await win.webContents.insertText("storyboard 0\n" + source)
    shortcut("Space")
    await until(
      "document.querySelector('.cm-tooltip-autocomplete')?.innerText.includes(" +
        JSON.stringify(expected) +
        ")",
    )
    await delay(120)
  }
  await until("document.querySelector('#previewDiff')?.disabled && !document.querySelector('.changeMarker')")
  await click("#pin")
  await until("!!document.querySelector('#showA')")
  await js(activeDoc + ".focus()")
  shortcut("Home")
  await win.webContents.insertText("// compare\n")
  await until("document.querySelector('.changeMarker')?.classList.contains('diffAdded')")
  keyPress("F5")
  await until("document.querySelector('#previewDiff')?.disabled && !document.querySelector('.changeMarker')")
  await click("#showA")
  await until("!!document.querySelector('.changeMarker')")
  await click("#previewDiff")
  await until(
    "document.querySelector('.difference')?.innerText.includes('// compare') && document.querySelector('.difference').innerText.includes('A ·')",
  )
  await click("#showB")
  await until("!document.querySelector('.difference,.changeMarker')")
  await click("#pin")
  await until("!document.querySelector('#showA')")
  await suggest('asset "logo" file=', "lake.png")
  keyPress("Escape")
  await suggest('sprite "light" {\n    track "opa', "不透明度")
  await capture("completion")
  keyPress("Enter")
  await until(activeDoc + ".innerText.includes('track \"opacity\"')")
  await suggest('asset "sky" file="sky.png"\nsprite "light" asset=', "sky")
  keyPress("Enter")
  await until(activeDoc + ".innerText.includes('asset=\"sky\"')")
  await suggest('key at=0 value=1 ease="sine-o', "sine-out")
  keyPress("Escape")
  console.log("STUDIO SMOKE PASS")
}
