import { type BrowserWindow } from "electron"
import type { NativeStage } from "./nativeStage"
import { mkdirSync, writeFileSync, readFileSync } from "node:fs"
import { join } from "node:path"
import { setTimeout as delay } from "node:timers/promises"
import assert from "node:assert/strict"

// BrowserWindow capture omits Win32 children. Request the same native frames as
// the inspection surface, then capture the complete Electron content with captions.
export async function recordDemo(win: BrowserWindow, read: () => NativeStage["lastReply"]) {
  const out = join(__dirname, "record")
  mkdirSync(out, { recursive: true })
  const wc = win.webContents
  const js = (script: string) => wc.executeJavaScript(script, true)
  const quick = process.argv.includes("--rehearse")
  const hold = (ms: number) => delay(quick ? Math.max(200, ms * 0.19) : ms)
  win.setSize(1600, 900)
  const until = async (expr: string) => {
    for (let n = 0; n < 160; n++) {
      if (await js(expr)) return
      await delay(80)
    }
    throw Error(expr + " " + JSON.stringify(read()) + " " + (await js("document.body.innerText.slice(-800)")))
  }
  await until("!!document.querySelector('#stage[data-surface]')")
  assert.equal(read()?.videoFrame, 0, read()?.videoError)
  await js(`(()=>{
    document.querySelector("main").style.height="calc(100vh - 76px)"
    const cap=document.createElement('div')
    cap.id="caption"
    cap.style.cssText="height:76px;background:#0b131c;display:flex;gap:27px;align-items:center;padding:0 43px;border-top:1px solid #265162;font:21px 'Microsoft YaHei UI';color:#eaf5ff"
    cap.innerHTML='<b style="font:600 19px Consolas;letter-spacing:1px;color:#8ddbf2"></b><span></span><small style="margin-left:auto;font:15px Consolas;letter-spacing:2px;color:#7b97aa">STORYBOARD IDE  /  TIDAL ORBIT</small>'
    document.body.append(cap)
    const ring=document.createElement('div')
    ring.id="cue"
    ring.style.cssText="position:fixed;pointer-events:none;border:2px solid #9be3fc;box-shadow:0 0 8px #50baff55;background:#77d1ff12;border-radius:5px;z-index:10000;opacity:0;transition:opacity .14s"
    document.body.append(ring)
    window.point=(x,y,w,h)=>{
      clearTimeout(window.hideCue)
      Object.assign(ring.style,{left:x-4+'px',top:y-4+'px',width:w+8+'px',height:h+8+'px',opacity:1})
      window.hideCue=setTimeout(()=>ring.style.opacity=0,620)
    }
  })()`)
  const started = performance.now()
  const now = () => Math.round(performance.now() - started)
  const entries: { file: string; t: number }[] = []
  const chapters: { ms: number; title: string }[] = []
  let running = true
  async function capture() {
    while (running) {
      const t = now()
      const image = await wc.capturePage()
      if (!image.isEmpty()) {
        const file = entries.length + ".jpg"
        writeFileSync(join(out, file), image.toJPEG(94))
        entries.push({ file, t })
      }
      await delay(Math.max(1, 40 - (now() - t)))
    }
  }
  const caption = async (num: string, content: string) => {
    chapters.push({ ms: now(), title: content })
    console.log(now(), num, content, read()?.videoFrame)
    await js(
      "document.querySelector('#caption b').textContent=" +
        JSON.stringify(num) +
        ";document.querySelector('#caption span').textContent=" +
        JSON.stringify(content),
    )
  }
  const spot = async (sel: string) => {
    const r = await js(
      `(()=>{const e=document.querySelector('${sel}'); if(!e||e.disabled)throw Error('${sel}'); const r=e.getBoundingClientRect();window.point(r.x,r.y,r.width,r.height);return r.toJSON()})()`,
    )
    await delay(quick ? 35 : 185)
    return r
  }
  const click = async (sel: string, ms = 820) => {
    await spot(sel)
    await js("document.querySelector('" + sel + "').click()")
    await hold(ms)
  }
  const mode = async (value: string) => {
    await spot("#previewMode")
    await js(
      `(()=>{const el=document.querySelector('#previewMode');el.value='${value}';el.dispatchEvent(new Event('change',{bubbles:true}))})()`,
    )
    await until("document.querySelector('.stageControls').dataset.stage==='ready'")
    await hold(1550)
  }
  const seek = async (t: number) => {
    await js(
      `(()=>{const el=document.querySelector('.ruler input');Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value').set.call(el,${t});el.dispatchEvent(new Event('input',{bubbles:true}))})()`,
    )
    await hold(750)
    for (let i = 0; i < 60 && read()?.time !== t; i++) await delay(50)
    assert.equal(read()?.time, t)
  }
  const target = async (sel: string, rx: number, ry: number) => {
    const r = await js("document.querySelector('" + sel + "').getBoundingClientRect().toJSON()")
    return { x: Math.round(r.x + rx * r.width), y: Math.round(r.y + ry * r.height) }
  }
  const motion = async (sel: string, dx: number, dy: number) => {
    const p = await target(sel, 0.5, 0.5)
    await js("window.point(" + p.x + "," + p.y + ",8,8)")
    wc.sendInputEvent({
      type: "mouseDown",
      ...p,
      button: "left",
      modifiers: ["leftbuttondown"],
      clickCount: 1,
    })
    for (let i = 1; i <= 24; i++) {
      wc.sendInputEvent({
        type: "mouseMove",
        x: p.x + Math.round((dx * i) / 24),
        y: p.y + Math.round((dy * i) / 24),
        modifiers: ["leftbuttondown"],
        button: "left",
      })
      await delay(quick ? 12 : 33)
    }
    wc.sendInputEvent({ type: "mouseUp", x: p.x + dx, y: p.y + dy, button: "left", clickCount: 1 })
    await hold(550)
  }
  await caption("01 / 07", "原生合成预览　·　极光视频、Shader 光环和 3D 晶体随谱面播放")
  const task = capture()
  try {
    await hold(1200)
    await click("#play", 4700)
    await caption("01 / 07", "保持播放位置，依次查看纯演出、纯谱面和合成画面")
    await mode("show")
    await mode("chart")
    await mode("game")
    await click("#play", 500)
    await caption("02 / 07", "在舞台设置中打开性能读数，检查帧率、处理时间、活动对象和纹理占用")
    await click("#stageSettings")
    await click("#stageMonitor", 2150)
    await until(
      "document.querySelector('#stageMetrics')?.getBoundingClientRect().top >= document.querySelector('#stage').getBoundingClientRect().bottom-1",
    )
    await until("document.querySelector('#stageMetrics')?.innerText.includes('MiB')")
    await seek(1.75)
    await caption("02 / 07", "从 1.750 秒前后跳转　·　音符按三轨合并，关键帧包含材质与 3D 轨道")
    for (const id of ["nextNote", "prevNote", "nextKey", "nextKey", "prevKey"]) {
      await click("#" + id, 920)
    }
    assert.equal(read()?.time, 2)
    await caption("03 / 07", "播放中依次关闭 HUD、判定线、音符与打击特效")
    await click("#play", 400)
    for (const id of ["stageHud", "layer-lines", "layer-notes", "layer-effects"]) await click("#" + id, 1400)
    await caption("03 / 07", "隐藏背景与视频，观察两种 Shader　·　恢复默认后继续播放")
    await click("#layer-background", 2700)
    await click("#stageReset", 1600)
    await click("#play", 400)
    await caption("04 / 07", "安全区标出 HUD、三轨判定线、画面中心与边缘留白")
    await click("#stageGuides", 1700)
    await caption("04 / 07", "放大并拖动画面检查细节，辅助线随舞台一起移动")
    for (let i = 0; i < 3; i++) await click("#zoomIn", 380)
    await motion(".stageViewport", 132, 83)
    await click("#stageFit")
    await click("#stageGuides", 450)
    await click("#stageMonitor", 400)
    await click("#stageSettings", 400)
    await caption("05 / 07", "专业区　·　调整编辑栏宽度，进入演出模式拾取对象")
    await click("#pro", 1050)
    await motion("[data-pane=editor]", -116, 0)
    await mode("show")
    await seek(1.75)
    await caption("05 / 07", "悬停检查 3D 晶体，点击后定位到 Prism 的 UVSB 源码")
    await click("#pick", 620)
    await until("!!document.querySelector('#pickLayer.armed')")
    const p = await target("#pickLayer", 0.5, 425 / 1080)
    wc.sendInputEvent({ type: "mouseMove", ...p })
    await until("document.querySelector('.pickTag')?.innerText.includes('Prism')")
    await hold(1260)
    wc.sendInputEvent({ type: "mouseDown", ...p, button: "left", clickCount: 1 })
    wc.sendInputEvent({ type: "mouseUp", ...p, button: "left", clickCount: 1 })
    await until("document.querySelector('.inspectTools strong')?.innerText==='Prism'")
    await hold(1400)
    await caption("05 / 07", "隐藏晶体检查光环，再独显晶体检查旋转与表面材质")
    await click("#hideNode", 1600)
    await click("#hideNode", 670)
    await click("#soloNode", 1000)
    await click("#play", 2600)
    await click("#play", 450)
    await click("#soloNode", 650)
    await click(".treeTabs button:first-child", 560)
    await caption("06 / 07", "回到 1.750 秒，核对倒拖后的姿态与极光视频帧")
    await seek(7.125)
    await seek(1.75)
    assert.equal(read()?.videoFrame, 42)
    await hold(1000)
    await click("#normal", 550)
    await click("#stageSettings", 480)
    await caption("06 / 07", "在放大且显示辅助线时保存原始 PNG　·　不包含编辑器标记")
    await click("#stageGuides", 450)
    await click("#zoomIn", 580)
    await click("#stageCapture", 1100)
    await until("document.querySelector('.stageSettings')?.innerText.includes('已保存 PNG')")
    const png = readFileSync(join(__dirname, "stage-export.png"))
    assert.equal(png.readUInt32BE(16), 1920)
    assert.equal(png.readUInt32BE(20), 1080)
    await caption("06 / 07", "实际导出文件　·　1920 × 1080 PNG　·　纯演出，完整画幅")
    await js(
      `(()=>{const img=new Image();img.id="export";img.style.cssText="position:fixed;inset:0;width:100%;height:calc(100vh - 76px);object-fit:contain;background:#090e15;z-index:500";img.src="data:image/png;base64,${png.toString("base64")}";document.body.append(img)})()`,
    )
    await hold(3200)
    await js("document.getElementById('export').remove()")
    await click("#stageFit", 300)
    await click("#stageGuides", 300)
    await click("#stageSettings", 300)
    await caption("07 / 07", "专注预览　·　连续播放跨过 10 秒视频片段交界")
    await click("#focus", 500)
    await seek(6)
    await click("#play", 6500)
    if (!quick) assert.ok(read()!.time! > 10 && read()!.videoFrame! >= 0)
    await click("#play", 850)
  } finally {
    running = false
    await task
    writeFileSync(
      join(out, "list.txt"),
      entries
        .map(
          ({ file, t }, i) =>
            "file '" + file + "'\nduration " + (((entries[i + 1]?.t ?? now()) - t) / 1000).toFixed(3),
        )
        .join("\n") + "\n",
    )
    writeFileSync(join(out, "chapters.json"), JSON.stringify(chapters, null, 2))
    console.log("CAPTURE", entries.length, now())
  }
}
