import assert from "node:assert/strict"
import { writeFileSync } from "node:fs"
import { join } from "node:path"
import { type BrowserWindow } from "electron"
import { setTimeout as delay } from "node:timers/promises"
import type { NativeStage } from "./nativeStage"

// Real parent and child windows located outside the desktop. Ask Godot for attachment
// and dimensions because Chromium screenshots do not include native child windows.
export async function nativeSmoke(win: BrowserWindow, read: () => NativeStage["lastReply"]) {
  const js = (script: string) => win.webContents.executeJavaScript(script, true)
  const click = (id: string) => js("document.querySelector('" + id + "').click()")
  async function until(name: string, condition: () => unknown) {
    for (let i = 0; i < 190; i++) {
      if (await condition()) {
        console.log(name, JSON.stringify(read()))
        return
      }
      await delay(80)
    }
    throw Error(name + " " + JSON.stringify(read()) + " " + (await js("document.body.innerText.slice(-500)")))
  }
  const mode = (value: string) =>
    js(
      `(()=>{const el=document.querySelector("#previewMode");el.value="${value}";el.dispatchEvent(new Event("change",{bubbles:true}))})()`,
    )
  const ready = () => read()?.attached && read()?.visible && !read()?.parked
  if (process.argv.includes("--expect-missing-stage")) {
    const fallback = () =>
      js(
        "document.querySelector('#previewMode')?.value==='sketch' && document.querySelector('.warning')?.innerText.includes('STORYBOARD_GODOT')",
      )
    await until("missing engine", fallback)
    await mode("chart")
    await until("retry returns to sketch", fallback)
    await click("#play")
    await until("sketch playback", () => js("parseFloat(document.querySelector('.ruler input').value)>0.3"))
    console.log("STAGE FALLBACK PASS")
    return
  }
  const size = async () =>
    ready() &&
    read()?.size ===
      (await js(`(()=>{
   const r=document.querySelector("#stage").getBoundingClientRect()
   const p=x=>Math.round(x*devicePixelRatio)
   return "("+ (p(r.right)-p(r.left))+", "+(p(r.bottom)-p(r.top))+")"
  })()`))
  await until("embedded game", () => ready() && read()?.mode === "game")
  await until("physical stage size", size)
  await click("#play")
  await until("notes", () => ready() && read()!.time! > 0.55 && read()!.notes! > 0)
  await click("#play")
  await delay(180)
  const t = read()!.time!
  await mode("show")
  await until(
    "performance",
    () => ready() && read()?.mode === "show" && read()?.time === t && read()?.notes === 0,
  )
  await mode("chart")
  await until(
    "chart only",
    () => ready() && read()?.mode === "chart" && read()?.time === t && read()!.notes! > 0,
  )
  await mode("game")
  await until("game again", () => ready() && read()?.mode === "game")
  await click("#pro")
  await delay(250)
  await until("pro", size)
  async function dragPane(
    pane: string,
    distance: number,
    finish: "commit" | "escape" | "blur" | "lost" = "commit",
    live = false,
  ) {
    const selector = "[data-pane=" + pane + "]"
    const handle = "document.querySelector('" + selector + "')"
    const divider = await js(handle + ".getBoundingClientRect().toJSON()")
    const start = await js("Number(" + handle + ".getAttribute('aria-valuenow'))")
    const at = { x: Math.floor(divider.x + divider.width / 2), y: Math.floor(divider.y + divider.height / 2) }
    const target = (delta: number) =>
      divider.width < divider.height ? { ...at, x: at.x + delta } : { ...at, y: at.y + delta }
    await until("settled before " + pane, size)
    const before = read()!.size
    await js(handle + ".addEventListener('pointerdown',e=>window.testPointer=e.pointerId,{once:true})")
    win.webContents.sendInputEvent({
      type: "mouseDown",
      ...at,
      button: "left",
      clickCount: 1,
      modifiers: ["leftbuttondown"],
    })
    const move = (delta: number) =>
      win.webContents.sendInputEvent({
        type: "mouseMove",
        ...target(delta),
        button: "left",
        modifiers: ["leftbuttondown"],
      })
    move(Math.sign(distance) * 4)
    await until(
      "native frame ready " + pane,
      () => read()?.parked && js("!!document.querySelector('#stage[data-resizing]')"),
    )
    const first = read()!.time!
    const widths = new Set<number>()
    const heights = new Set<number>()
    const times = new Set<number>()
    let next = start
    for (let i = 1; i <= 16; i++) {
      move(Math.round((distance * i) / 16))
      await delay(20)
      const sample = await js(`(()=>{
        const c=document.querySelector('#stage'), r=c.getBoundingClientRect()
        const box=document.querySelector('.stage').getBoundingClientRect()
        const value=Number(${handle}.getAttribute('aria-valuenow'))
        const controls=document.querySelector('.controls').getBoundingClientRect()
        const times=document.querySelector('.times').getBoundingClientRect()
        const volume=document.querySelector('.volume').getBoundingClientRect()
        return {value,x:r.x,w:r.width,h:r.height,transport:document.querySelector('.transport').offsetHeight,
          inside: r.left>=box.left-1 && r.right<=box.right+1 && r.top>=box.top-1 && r.bottom<=box.bottom+1,
          clear:controls.left>=times.right-1 && controls.right<=volume.left+1,
          visible: getComputedStyle(c).visibility==='visible'&&!!c.dataset.resizing}
      })()`)
      assert.ok(sample.inside && sample.visible && sample.clear, JSON.stringify(sample))
      assert.ok(read()?.parked && read()?.size === before, "child must remain parked at a fixed size")
      assert.ok(Math.abs((sample.w * 9) / 16 - sample.h) < 1)
      widths.add(sample.w)
      heights.add(sample.transport)
      times.add(read()!.time!)
      next = sample.value
    }
    assert.equal(heights.size, 1)
    assert.notEqual(next, start)
    if (pane === "editor") assert.ok(widths.size >= 6, "expected continuous layout updates")
    if (live) assert.ok(times.size > 2 && read()!.time! > first, "native playback must keep advancing")
    console.log("drag samples", pane, finish, widths.size, "widths", times.size, "times")
    if (live || pane === "properties" || pane === "notes" || (pane === "editor" && distance < 0)) {
      const pixels = await js(`(()=>{
        const data=document.querySelector('#stage').getContext('2d').getImageData(0,0,1920,1080).data
        return data.some((v,i)=>i%4!==3&&v>180)
      })()`)
      assert.ok(pixels, "native preview frame must contain lit pixels")
      const img = await win.webContents.capturePage()
      const name = pane === "editor" && distance < 0 ? "code" : pane
      writeFileSync(join(__dirname, "drag-" + name + ".png"), img.toPNG())
    }
    if (finish === "escape") win.webContents.sendInputEvent({ type: "keyDown", keyCode: "Escape" })
    if (finish === "blur") await js("window.dispatchEvent(new Event('blur'))")
    if (finish === "lost") await js(handle + ".releasePointerCapture(window.testPointer)")
    win.webContents.sendInputEvent({ type: "mouseUp", ...target(distance), button: "left", clickCount: 1 })
    await until(
      "restore " + pane + " " + finish,
      async () =>
        (await size()) &&
        (await js(
          "!document.querySelector('#stage[data-resizing]') && Number(" +
            handle +
            ".getAttribute('aria-valuenow'))===" +
            (finish === "escape" ? start : next),
        )),
    )
  }
  async function quickDrag(cancel: boolean) {
    const divider = await js("document.querySelector('[data-pane=editor]').getBoundingClientRect().toJSON()")
    const current = "Number(document.querySelector('[data-pane=editor]').getAttribute('aria-valuenow'))"
    const start = await js(current)
    const at = { x: Math.round(divider.x + 4), y: Math.round(divider.y + 40) }
    const to = { ...at, x: at.x + 36 }
    win.webContents.sendInputEvent({
      type: "mouseDown",
      ...at,
      button: "left",
      clickCount: 1,
      modifiers: ["leftbuttondown"],
    })
    win.webContents.sendInputEvent({
      type: "mouseMove",
      ...to,
      button: "left",
      modifiers: ["leftbuttondown"],
    })
    if (cancel) win.webContents.sendInputEvent({ type: "keyDown", keyCode: "Escape" })
    win.webContents.sendInputEvent({ type: "mouseUp", ...to, button: "left", clickCount: 1 })
    await delay(160)
    await until(
      "quick " + (cancel ? "cancel" : "release"),
      async () =>
        (await size()) &&
        (await js(
          "!document.querySelector('[data-resizing],[data-preparing]')&&" +
            current +
            "===" +
            (start + (cancel ? 0 : 36)),
        )),
    )
  }
  const editorPane = "document.querySelector('[data-pane=editor]')"
  const editorSize = "Number(" + editorPane + ".getAttribute('aria-valuenow'))"
  const original = await js(editorSize)
  await js(editorPane + ".focus()")
  for (let n = 0; n < 3; n++) win.webContents.sendInputEvent({ type: "keyDown", keyCode: "Left" })
  await until("keyboard movement", () => read()?.parked && js(editorSize + "===" + (original - 24)))
  win.webContents.sendInputEvent({ type: "keyUp", keyCode: "Left" })
  await until("keyboard commit", size)
  await js(editorPane + ".dispatchEvent(new MouseEvent('dblclick',{bubbles:true}))")
  await until("reset divider", async () => (await size()) && (await js(editorSize + "===" + original)))
  await quickDrag(true)
  await quickDrag(false)
  await click("#play")
  await dragPane("editor", 180, "escape", true)
  await click("#play")
  await click("#tab-cs")
  await click(".treeTabs button:nth-child(3)")
  await until("code and properties", () => js("!!document.querySelector('.inspector')"))
  await dragPane("editor", -104)
  await click(".treeTabs button:first-child")
  await delay(160)
  await dragPane("files", 60, "blur")
  await dragPane("timeline", -56, "lost")
  await click(".asideToggle")
  await delay(200)
  await dragPane("notes", -230, "escape")
  await click(".asideToggle")
  await click("#stageSettings")
  await click("#stageMirror")
  await delay(350)
  await click("#stageHud")
  await click("#stageMonitor")
  await until(
    "metrics clear native stage",
    () =>
      ready() &&
      js(
        "document.querySelector('#stageMetrics')?.getBoundingClientRect().top >= document.querySelector('#stage').getBoundingClientRect().bottom-1",
      ),
  )
  await click("#stageMonitor")
  await click("#zoomIn")
  await until(
    "native zoom",
    () =>
      read()?.parked &&
      js(
        "!!document.querySelector('#stage[data-surface]') && document.querySelector('#stageFit').innerText==='125%'",
      ),
  )
  await click("#stageGuides")
  await click("#stageFit")
  await until(
    "guides keep native pixels",
    () => read()?.parked && js("!!document.querySelector('svg.stageGuides')"),
  )
  await click("#stageGuides")
  await until("back to HWND", size)
  await click("#stageCapture")
  await until("PNG saved", () =>
    js("document.querySelector('.stageSettings')?.innerText.includes('已保存 PNG')"),
  )
  await until("after native PNG", size)
  await click("#stageSettings")
  win.setSize(1050, 700)
  await delay(400)
  await until("narrow", size)
  await dragPane("editor", 180, "escape")
  win.setSize(1480, 930)
  await click("#palette")
  await until("palette hides child", () => read()?.hidden && !read()?.visible)
  await js(
    "document.querySelector('.palette input').dispatchEvent(new KeyboardEvent('keydown',{key:'Escape',bubbles:true}))",
  )
  await until("palette dismissed", size)
  await click("#pick")
  await until(
    "inspection uses native pixels",
    () =>
      read()?.parked &&
      js(
        "!!document.querySelector('#stage[data-surface]') && document.querySelector('#previewMode').value==='game'",
      ),
  )
  await js("window.dispatchEvent(new Event('blur'))")
  await until("return from inspection", size)
  await dragPane("properties", -42, "escape")
  await click("#pin")
  await until("pinned", () => js("!!document.querySelector('#showA')"))
  await click("#tab-cs")
  await click("#generate")
  await until("generated", () => ready() && read()!.sceneId! > 1)
  const b = read()!.sceneId
  for (let pass = 0; pass < 6; pass++) {
    await click("#showA")
    await until("reference", () => ready() && read()?.sceneId === 1)
    await click("#showB")
    await until("return to B", () => ready() && read()?.sceneId === b)
  }
  await click("#tab-uvsb")
  await click("#edit")
  const focusEditor = () => js("document.querySelector('.cm-content').focus()")
  const compile = () => win.webContents.sendInputEvent({ type: "keyDown", keyCode: "F5" })
  await focusEditor()
  compile()
  // Diagnostics may have prepared the draft before the C# build.
  await until("UVSB draft", () => ready() && read()!.sceneId! > 1 && read()?.sceneId !== b)
  const draft = read()!.sceneId
  await focusEditor()
  await win.webContents.insertText("broken ")
  compile()
  await until(
    "invalid edit retains draft",
    () =>
      ready() &&
      read()?.sceneId === draft &&
      js("document.querySelector('.warning')?.innerText.includes('生成失败')"),
  )
  await mode("sketch")
  await until("manual sketch", () => read()?.hidden && !read()?.visible)
  await mode("game")
  await until("restore draft", () => read()?.sceneId === draft && size())
  await click("#chart")
  await until("chooser", () => read()?.hidden)
  await click(".choice:last-child")
  await until("unbound", () => ready() && read()?.sceneId === 1 && read()?.time === 0)
  console.log("EMBEDDED STAGE PASS")
}
