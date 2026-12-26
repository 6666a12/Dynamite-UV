import { contextBridge, ipcRenderer } from "electron"
import type { Studio, StageStatus } from "./contract"

const studio: Studio = {
  capture: (session, frame) => ipcRenderer.invoke("capture", session, frame),
  stage: (session, frame) => ipcRenderer.send("stage", session, frame),
  onStage: (listener) => {
    const callback = (_: Electron.IpcRendererEvent, session: string, status: StageStatus) =>
      listener(session, status)
    ipcRenderer.on("stageStatus", callback)
    return () => {
      ipcRenderer.removeListener("stageStatus", callback)
    }
  },
  setLocale: (value) => ipcRenderer.send("locale", value),
  language: (query) => ipcRenderer.invoke("language", query),
  project: (action, source, notes) => ipcRenderer.invoke("project", action, source, notes),
  generate: (source) => ipcRenderer.invoke("generate", source),
  stopGeneration: () => ipcRenderer.invoke("stopGeneration"),
  useGenerated: (id) => ipcRenderer.invoke("useGenerated", id),
  choose: (demo) => ipcRenderer.invoke("choose", demo),
  prepare: (id) => ipcRenderer.invoke("prepare", id),
  commit: () => ipcRenderer.invoke("commit"),
  cancel: () => ipcRenderer.invoke("cancel"),
  frame: (time, compare = false) => ipcRenderer.invoke("frame", time, compare),
  pin: (compare) => ipcRenderer.invoke("pin", compare),
  compile: async (source) => {
    const reply = await ipcRenderer.invoke("compile", source)
    if (reply.error) throw Error(reply.error)
    return reply.view
  },
}
contextBridge.exposeInMainWorld("studio", studio)
