import { msg } from "../i18n"
import { useEffect, useRef, useState } from "react"

export type Command = { name: string; shortcut?: string; run: () => void }
export function Palette({ commands, close, mode }: { commands: Command[]; close: () => void; mode: string }) {
  const [query, search] = useState("")
  const [index, choose] = useState(0)
  const list = commands.filter((c) =>
    (c.name + " " + (c.shortcut ?? "")).toLowerCase().includes(query.trim().toLowerCase()),
  )
  const active = Math.min(index, list.length - 1)
  const menu = useRef<HTMLDivElement>(null)
  useEffect(() => {
    menu.current?.querySelector(".current")?.scrollIntoView({ block: "nearest" })
  }, [active, query])
  function invoke(c: Command) {
    close()
    c.run()
  }
  return (
    <div
      className="paletteBackdrop"
      onPointerDown={(e) => {
        if (e.target === e.currentTarget) close()
      }}
    >
      <div className="palette" ref={menu} role="dialog" aria-label={mode}>
        <input
          autoFocus
          aria-label={mode}
          placeholder={mode}
          value={query}
          onChange={(e) => {
            search(e.target.value)
            choose(0)
          }}
          onKeyDown={(e) => {
            e.stopPropagation()
            if (e.nativeEvent.isComposing) return
            if (e.key === "Escape") close()
            if (!list.length) return
            if (e.key === "Enter" && !e.repeat) invoke(list[active])
            if (e.key === "ArrowDown" || e.key === "ArrowUp") {
              e.preventDefault()
              choose((active + (e.key === "ArrowDown" ? 1 : -1) + list.length) % list.length)
            }
          }}
        />
        <div>
          {list.length ? (
            list.map((cmd, i) => (
              <button
                key={cmd.name + i}
                className={active === i ? "current" : ""}
                onClick={() => invoke(cmd)}
              >
                <span>{cmd.name}</span>
                <kbd>{cmd.shortcut}</kbd>
              </button>
            ))
          ) : (
            <p>{msg("emptyPalette")}</p>
          )}
        </div>
      </div>
    </div>
  )
}
