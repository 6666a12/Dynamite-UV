import { useLayoutEffect, useRef, useState } from "react"
import { AudioLines, FileCode2, FileJson, Image as ImageIcon, Plus, X, ImageOff, Layers } from "lucide-react"
import { msg } from "../i18n"
import type { Author } from "./useAuthor"
import type { Command } from "./Palette"

export type FileEntry = Command & { id: string; dirty?: boolean }

export function FileTabs({
  a,
  files,
  create,
  visible,
}: {
  a: Author
  files: FileEntry[]
  create: () => void
  visible: boolean
}) {
  const strip = useRef<HTMLDivElement>(null)
  useLayoutEffect(() => {
    const el = strip.current!
    const reveal = () => el.querySelector(".chosen")?.scrollIntoView({ block: "nearest", inline: "nearest" })
    reveal()
    const observer = new ResizeObserver(reveal)
    observer.observe(el)
    return () => observer.disconnect()
  }, [a.selected, visible, a.docs.opened])
  return (
    <div className="tabs">
      <div
        ref={strip}
        className="tabStrip"
        onWheel={(e) => {
          if (!e.deltaX) e.currentTarget.scrollLeft += e.deltaY
        }}
      >
        {a.docs.opened.map((id) => {
          const entry = files.find((f) => f.id === id)
          if (!entry) return null
          const label = entry.name.split("/").at(-1)!
          const Icon =
            id === "chart"
              ? FileJson
              : id === "@audio"
                ? AudioLines
                : ["cs", "uvsb", "output"].includes(id) || id.startsWith("draft:")
                  ? FileCode2
                  : ImageIcon
          const close = msg("closeFile", { name: label })
          return (
            <div
              key={id}
              className={"fileTab" + (a.selected === id ? " chosen" : "")}
              onAuxClick={(e) => {
                if (e.button === 1) {
                  e.preventDefault()
                  a.docs.close(id)
                }
              }}
            >
              <button
                id={"tab-" + id}
                onClick={entry.run}
                title={entry.name}
                aria-pressed={a.selected === id}
              >
                <Icon />
                <span>{label}</span>
                {entry.dirty ? " •" : ""}
              </button>
              <button
                className="closeTab"
                aria-label={close}
                title={close + "  Ctrl+W"}
                onClick={() => a.docs.close(id)}
              >
                <X />
              </button>
            </div>
          )
        })}
      </div>
      <button id="newFile" onClick={create} title={msg("newScript") + "  Ctrl+N"}>
        <Plus />
      </button>
    </div>
  )
}

export function NewScript({ a, files, close }: { a: Author; files: FileEntry[]; close: () => void }) {
  const dialog = useRef<HTMLDialogElement>(null)
  const taken = (name: string) =>
    files.some((f) => f.name.split("/").at(-1)?.toLowerCase() === name.toLowerCase())
  const [text, set] = useState(() => {
    let n = 1
    while (taken("untitled-" + n + ".uvsb")) n++
    return "untitled-" + n
  })
  const base = text
    .trim()
    .replace(/\.uvsb$/i, "")
    .trim()
  const name = base + ".uvsb"
  const error =
    !base || /[\\/:*?"<>|]|[. ]$/.test(base) ? msg("badName") : taken(name) ? msg("takenName") : ""
  useLayoutEffect(() => {
    const d = dialog.current!
    d.showModal()
    d.querySelector("input")!.select()
    return () => d.close()
  }, [])
  return (
    <dialog
      ref={dialog}
      className="newScript"
      aria-label={msg("newScript")}
      onCancel={close}
      onKeyDown={(e) => {
        e.stopPropagation()
        if (e.nativeEvent.isComposing) return
        if (e.key === "Enter" && e.target instanceof HTMLInputElement) {
          e.preventDefault()
          e.target.form?.requestSubmit()
        }
      }}
    >
      <form
        onSubmit={(e) => {
          e.preventDefault()
          if (error) return
          a.docs.create(name)
          close()
          requestAnimationFrame(() =>
            document.querySelector<HTMLElement>(".editor:not([hidden]) .cm-content")?.focus(),
          )
        }}
      >
        <h2>{msg("newScript")}</h2>
        <label>
          <input
            aria-label={msg("scriptName")}
            value={text}
            maxLength={80}
            onChange={(e) => set(e.target.value)}
          />
          {!/\.uvsb$/i.test(text.trim()) && ".uvsb"}
        </label>
        <p aria-live="polite" className={error ? "warn" : ""}>
          {error || msg("newScriptHint")}
        </p>
        <div>
          <button type="button" onClick={close}>
            {msg("cancel")}
          </button>
          <button type="submit" disabled={!!error}>
            {msg("createScript")}
          </button>
        </div>
      </form>
    </dialog>
  )
}

const backgroundKey = "studio:editorBackground"
async function thumbnail(file: File) {
  if (file.size > 16 * 1024 * 1024 || !["image/jpeg", "image/png", "image/webp"].includes(file.type))
    throw Error()
  const bitmap = await createImageBitmap(file)
  try {
    const scale = Math.min(1, 1280 / Math.max(bitmap.width, bitmap.height))
    const canvas = document.createElement("canvas")
    canvas.width = Math.max(1, Math.round(bitmap.width * scale))
    canvas.height = Math.max(1, Math.round(bitmap.height * scale))
    canvas.getContext("2d")!.drawImage(bitmap, 0, 0, canvas.width, canvas.height)
    return canvas.toDataURL("image/webp", 0.8)
  } finally {
    bitmap.close()
  }
}

export function EmptyEditor({
  commands,
  report,
}: {
  commands: Command[]
  report: (message: string) => void
}) {
  const [background, set] = useState(() => localStorage.getItem(backgroundKey))
  const [busy, wait] = useState(false)
  const input = useRef<HTMLInputElement>(null)
  function save(data: string | null) {
    try {
      if (data) localStorage.setItem(backgroundKey, data)
      else localStorage.removeItem(backgroundKey)
      set(data)
    } catch {
      report(msg("storageFull"))
    }
  }
  return (
    <div
      className="emptyEditor"
      style={
        background
          ? { backgroundImage: 'linear-gradient(#101419a8,#101419ed), url("' + background + '")' }
          : undefined
      }
    >
      <div className="quickStart">
        <Layers />
        {commands.map((c) => (
          <button key={c.name} onClick={c.run}>
            <span>{c.name}</span>
            <kbd>{c.shortcut}</kbd>
          </button>
        ))}
        <div>
          <input
            hidden
            type="file"
            ref={input}
            accept="image/png,image/jpeg,image/webp"
            onChange={async (e) => {
              const file = e.target.files?.[0]
              if (!file) return
              e.target.value = ""
              wait(true)
              try {
                save(await thumbnail(file))
              } catch {
                report(msg("badBackground"))
              } finally {
                wait(false)
              }
            }}
          />
          <button id="chooseBackground" disabled={busy} onClick={() => input.current?.click()}>
            <ImageIcon />
            {msg(busy ? "loadingImage" : "chooseBackground")}
          </button>
          {background && (
            <button id="clearBackground" disabled={busy} onClick={() => save(null)}>
              <ImageOff />
              {msg("clearBackground")}
            </button>
          )}
        </div>
      </div>
    </div>
  )
}
