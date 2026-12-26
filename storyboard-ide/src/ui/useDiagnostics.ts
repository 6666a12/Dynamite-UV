import { locale } from "../i18n"
import { useEffect, useMemo, useState } from "react"
import type { Analysis, Problem, Song } from "../contract"
import type { Author } from "./useAuthor"

function useAnalysis(method: "check" | "uvsb", source: string, enabled: boolean) {
  const [result, set] = useState<Analysis & { source: string }>()
  useEffect(() => {
    if (!enabled) return
    let active = true
    const timer = setTimeout(async () => {
      try {
        const reply = await window.studio.language({ method, source })
        if (active)
          set({
            source,
            ...(method === "check" ? (reply as Analysis) : { problems: reply as Problem[], outline: [] }),
          })
      } catch (error) {
        if (active)
          set({
            source,
            outline: [],
            problems: [
              {
                code: "IDE",
                file: method === "check" ? "Generator.cs" : "scene.uvsb",
                severity: "error",
                message: String(error),
                line: 0,
                column: 0,
                length: 1,
              },
            ],
          })
      }
    }, 300)
    return () => {
      active = false
      clearTimeout(timer)
    }
  }, [source, method, enabled, locale])
  return result?.source === source ? result : undefined
}
export function useDiagnostics(a: Author, song: Song, visible: boolean) {
  const cs = useAnalysis("check", a.cs, visible)
  const uv = useAnalysis("uvsb", a.source, visible)
  const list = useMemo(() => {
    const problems = [...(cs?.problems ?? []), ...(uv?.problems ?? [])]
    for (const p of a.result?.problems ?? []) {
      if (
        problems.some(
          (q) =>
            q.file === p.file &&
            q.line === p.line &&
            q.column === p.column &&
            (q.code === p.code || p.code === "UVSB"),
        )
      )
        continue
      problems.push(p)
    }
    for (const message of song.diagnostics)
      problems.push({
        code: "PACK",
        severity: song.status === "Invalid" ? "error" : "warning",
        message,
        file: song.chartId,
        line: 0,
        column: 0,
        length: 1,
      })
    return problems.sort((a, b) => (a.severity === b.severity ? 0 : a.severity === "error" ? -1 : 1))
  }, [cs, uv, a.result, song])
  const generator = useMemo(() => list.filter((p) => p.file === "Generator.cs"), [list])
  const script = useMemo(
    () =>
      list.filter((p) => p.file === "scene.uvsb" && (uv?.problems.includes(p) || a.result?.kind === "uvsb")),
    [list, uv, a.result],
  )
  return { checking: !cs || !uv, list, generator, script, outline: cs?.outline ?? [] }
}
