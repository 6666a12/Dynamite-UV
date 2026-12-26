import type { SceneNode } from "../contract"

export const byName = new Intl.Collator("en", { numeric: true }).compare

// Only sort indices. Frames, source links and picking all use the original node array.
export function sceneTree(nodes: SceneNode[]) {
  const children = new Map<number, number[]>()
  nodes.forEach(({ parent }, i) => {
    if (!children.has(parent)) children.set(parent, [])
    children.get(parent)!.push(i)
  })
  const rows: number[] = []
  function visit(parent: number) {
    const group = children.get(parent)
    if (!group) return
    group.sort((a, b) => nodes[a].order - nodes[b].order || byName(nodes[a].id, nodes[b].id))
    for (const i of group) {
      rows.push(i)
      visit(i)
    }
  }
  visit(-1)
  return { rows, children }
}
