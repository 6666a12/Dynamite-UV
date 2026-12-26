import { Chunk } from "@codemirror/merge"
import { Text } from "@codemirror/state"
import type { SceneNode } from "../contract"
import { byName } from "./treeOrder"

export function instances(nodes: SceneNode[], lines: Record<number, number> | undefined) {
  const index = new Map<number, number[]>()
  if (!lines) return index
  nodes.forEach((node, i) => {
    const row = lines[node.line]
    if (!row) return
    if (!index.has(row)) index.set(row, [])
    index.get(row)!.push(i)
  })
  for (const group of index.values()) group.sort((a, b) => byName(nodes[a].id, nodes[b].id))
  return index
}
export function changes(base: string, draft: string) {
  if (base === draft) return []
  // A final separator keeps an appended or removed last line separate from its unchanged neighbour.
  const text = (s: string) => Text.of([...s.split(/\r\n?|\n/), ""])
  const a = text(base),
    b = text(draft)
  return Chunk.build(a, b, { scanLimit: 1000, timeout: 60 }).map((c) => {
    const line = (offset: number) => b.lineAt(Math.min(b.length - 1, offset)).number
    const first = line(c.fromB)
    return {
      first,
      last: line(Math.max(c.fromB, c.toB - 1)),
      old: a.sliceString(c.fromA, Math.min(c.toA, a.length)).replace(/\n$/, ""),
      next: b.sliceString(c.fromB, Math.min(c.toB, b.length)).replace(/\n$/, ""),
      kind:
        !draft || c.fromB === c.toB
          ? ("diffRemoved" as const)
          : !base || c.fromA === c.toA
            ? ("diffAdded" as const)
            : ("diffModified" as const),
      precise: c.precise,
    }
  })
}
export type Changes = ReturnType<typeof changes>
