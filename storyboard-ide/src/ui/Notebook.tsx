import { useLayout } from "./Layout"
import { msg } from "../i18n"
import { useState } from "react"
import { ArrowUp, Bookmark, NotebookPen, Play, Repeat, Trash2, Pencil } from "lucide-react"
import { timeLabel } from "./preview"
import type { Song } from "../contract"
import type { Note } from "./Timeline"
import type { Author } from "./useAuthor"
import type { Span } from "./ranges"

type Props = {
  stageLabel: string
  author: Author
  song: Song
  active: string
  time: number
  notes: Note[]
  span: Span | null
  end: number
  restore: (span: Span, play: boolean) => void
  save: (notes: Note[]) => boolean
  seek: (time: number) => void
  storageKey: string
  store: (slot: string, value: string) => void
}

export function Notebook({
  stageLabel,
  author,
  song,
  active,
  time,
  notes,
  save: saveNotes,
  seek,
  storageKey,
  store,
  span,
  end,
  restore,
}: Props) {
  const { prefs, change } = useLayout()
  const mode = prefs.notebook ?? "notes"
  const setMode = (notebook: "notes" | "info") => change({ notebook })
  const [message, write] = useState(() => localStorage.getItem(storageKey + ":text") || "")
  const [attach, setAttach] = useState(false)
  const { editing, revise, signature, setSignature, changed, conflict } = author.notebook
  function add() {
    if (author.saving || !message.trim()) return
    const entry = {
      author: signature.trim(),
      updatedAt: Date.now(),
      id: crypto.randomUUID(),
      ...(attach && span
        ? { time: span.from.time, text: message.trim(), span }
        : { time, text: message.trim() }),
    }
    if (!saveNotes([...notes, entry])) return
    setAttach(false)
    write("")
    store(":text", "")
  }
  return (
    <aside>
      <div className="sideTabs">
        <button className={mode === "notes" ? "chosen" : ""} onClick={() => setMode("notes")}>
          <NotebookPen />
          {msg("notes")}
        </button>
        <button className={mode === "info" ? "chosen" : ""} onClick={() => setMode("info")}>
          {msg("info")}
        </button>
      </div>
      {mode === "info" ? (
        <div className="details">
          <h2>{song.title}</h2>
          <p>{song.artist}</p>
          <label>{msg("pack")}</label>
          {song.id}
          <label>{msg("targetChart")}</label>
          {song.chartId}
          <label>{msg("recording")}</label>
          {song.audioName}
          <label>{msg("script")}</label>
          {song.file || msg("noBinding")}
          <label>{msg("duration")}</label>
          {timeLabel(song.duration)}
          <label>{msg("preflight")}</label>
          {song.diagnostics.join(" · ") || active}
          <label>{msg("stage")}</label>
          {stageLabel}
        </div>
      ) : (
        <>
          <div className="authorIdentity">
            <label htmlFor="noteAuthor">{msg("authorName")}</label>
            <input
              id="noteAuthor"
              value={signature}
              placeholder={msg("anonymous")}
              maxLength={80}
              onChange={(e) => setSignature(e.target.value)}
            />
            <button
              id="saveNotebook"
              onClick={() => author.manage(conflict ? "create" : "save", true)}
              title={msg(conflict ? "fromSource" : "saveSource")}
              disabled={author.saving || author.building || !!editing}
            >
              {author.saving
                ? msg("saving")
                : conflict
                  ? msg("saveCopy")
                  : author.file && !changed && !author.dirty
                    ? msg("saved")
                    : msg("save") + (changed ? " •" : "")}
            </button>
          </div>
          <small className="noteScope" title={author.file?.root}>
            {conflict ? msg("conflictingDraft") : (author.file?.name ?? msg("savedLocally"))}
          </small>
          <div className="messages">
            {!notes.length && (
              <div className="empty">
                <Bookmark />
                <strong>{msg("notesTitle")}</strong>
                <p>
                  {msg("notesLead")}
                  <br />
                  {msg("notesBody")}
                </p>
              </div>
            )}
            {notes.map((n) => (
              <div className="note" key={n.id}>
                <div className="noteActions">
                  <button
                    disabled={(n.span?.until.time ?? n.time) > end}
                    title={
                      (n.span?.until.time ?? n.time) > end
                        ? msg("outOfRange")
                        : n.span
                          ? msg("restoreRange")
                          : msg("jumpMarker")
                    }
                    onClick={() => (n.span ? restore(n.span, false) : seek(n.time))}
                  >
                    <Play />
                    {timeLabel(n.time)}
                    {n.span && " – " + timeLabel(n.span.until.time)}
                  </button>
                  <button
                    title={msg("editNote")}
                    className="rename"
                    disabled={!!editing || author.saving}
                    onClick={() => revise({ id: n.id, text: n.text })}
                  >
                    <Pencil />
                  </button>
                  <button
                    title={msg("deleteNote")}
                    disabled={!!editing || author.saving}
                    onClick={() => {
                      saveNotes(notes.filter((v) => v.id !== n.id))
                    }}
                  >
                    <Trash2 />
                  </button>
                </div>
                {editing?.id === n.id ? (
                  <div className="editNote">
                    <textarea
                      maxLength={12000}
                      autoFocus
                      value={editing.text}
                      onChange={(e) => revise({ id: n.id, text: e.target.value })}
                    />
                    <button
                      disabled={author.saving || !editing.text.trim()}
                      onClick={() => {
                        if (
                          saveNotes(
                            notes.map((v) =>
                              v.id === n.id
                                ? {
                                    ...v,
                                    text: editing.text.trim(),
                                    updatedAt: Date.now(),
                                    editedBy: signature.trim(),
                                  }
                                : v,
                            ),
                          )
                        )
                          revise(undefined)
                      }}
                    >
                      {msg("applyNote")}
                    </button>
                    <button onClick={() => revise(undefined)}>{msg("cancel")}</button>
                  </div>
                ) : (
                  <>
                    <p>{n.text}</p>
                    {n.span && (
                      <button
                        className="loopNote"
                        disabled={n.span.until.time > end}
                        onClick={() => restore(n.span!, true)}
                        title={n.span.until.time > end ? msg("outOfRange") : msg("loopRange")}
                      >
                        <Repeat />
                        {msg("audition")}
                      </button>
                    )}
                    <small className="noteAuthor">
                      {n.author || msg("anonymous")}
                      {n.editedBy !== undefined && n.editedBy !== n.author
                        ? " · " + msg("editedBy", { name: n.editedBy || msg("anonymous") })
                        : ""}{" "}
                      {n.updatedAt > 0 && (
                        <time>
                          {new Date(n.updatedAt).toLocaleString(document.documentElement.lang, {
                            dateStyle: "short",
                            timeStyle: "short",
                          })}
                        </time>
                      )}
                    </small>
                  </>
                )}
              </div>
            ))}
          </div>
          <div className="compose">
            {span && (
              <button className="attach" aria-pressed={attach} onClick={() => setAttach(!attach)}>
                {msg("attach")} {timeLabel(span.from.time)} – {timeLabel(span.until.time)}
              </button>
            )}
            <textarea
              maxLength={12000}
              placeholder={msg("notePlaceholder")}
              value={message}
              onChange={(e) => {
                write(e.target.value)
                store(":text", e.target.value)
              }}
              onKeyDown={(e) => {
                if (!e.nativeEvent.isComposing && e.key === "Enter" && !e.shiftKey) {
                  e.preventDefault()
                  add()
                }
              }}
            />
            <div>
              <Bookmark />
              {attach && span ? msg("rangeNote") : timeLabel(time)}
              <button
                title={msg("addNote")}
                id="add"
                disabled={author.saving || !message.trim()}
                onClick={add}
              >
                <ArrowUp />
              </button>
            </div>
          </div>
        </>
      )}
    </aside>
  )
}
