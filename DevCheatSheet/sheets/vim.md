# Vim

`:` commands are typed in Normal mode. Git Bash ships vim; it opens for commit messages
and `rebase -i` unless `core.editor` is set.

## Survival

- `:wq` — Write and quit (`:x` writes only if changed).
- `:q!` — Quit without saving.
- [Linux] `:w !sudo tee %` — Save a file you opened without sudo.
- `:e!` — Throw away changes and reload the file.
- `u` — Undo; `Ctrl-r` redoes.
- `.` — Repeat the last change.

## Moving

- `gg` — Top of file; `G` bottom; `42G` or `:42` line 42.
- `w` — Next word start; `b` back; `e` word end.
- `0` — Line start; `^` first non-blank; `$` line end.
- `%` — Jump to the matching bracket.
- `Ctrl-d` — Half page down; `Ctrl-u` up.
- `*` — Search forward for the word under the cursor (`#` backward).
- `f,` — Jump to the next `,` on the line (`;` repeats, `,` goes back).

## Deleting & changing

- `:%d` — Delete every line (the text goes into the unnamed register, replacing what you yanked).
- `:%d_` — Delete every line into the black-hole register, so your yank/clipboard is untouched.
- `"_dd` — Delete a line without overwriting the last yank.
- `dd` — Delete (cut) the line; `3dd` three lines.
- `D` — Delete to end of line; `C` change to end of line.
- `diw` — Delete the word under the cursor; `ciw` change it.
- `ci"` — Change inside quotes (`ci(`, `ci{`, `cit` for an HTML tag).
- `dG` — Delete to end of file; `dgg` to start.
- `:g/pattern/d` — Delete every line matching pattern.
- `:v/pattern/d` — Delete every line NOT matching pattern.
- `>>` — Indent the line; `<<` unindent; `=G` re-indent to end of file.
- `J` — Join the next line onto this one.

## Search & replace

- `/text` — Search forward; `n` next, `N` previous.
- `:noh` — Clear search highlighting.
- `:%s/old/new/g` — Replace all in the file.
- `:%s/old/new/gc` — Replace all, confirming each (y/n/a/q).
- `:s/old/new/g` — Replace on the current line only.
- `:'<,'>s/old/new/g` — Replace inside the visual selection.
- `:%s/\s\+$//e` — Strip trailing whitespace.
- `:%s/\<word\>/new/g` — Replace whole word only.

## Visual & block editing

- `v` — Visual (characters); `V` lines; `Ctrl-v` block (columns).
- `Ctrl-v, select, I, type, Esc` — Insert the same text at the start of several lines.
- `Ctrl-v, select, $A, type, Esc` — Append text to the end of several lines.
- `gv` — Reselect the last visual selection.
- `y` — Yank (copy) the selection; `p` pastes after, `P` before.

## Registers & clipboard

- `"+y` — Yank to the system clipboard (`"+p` pastes from it; needs a vim built with clipboard support).
- `:reg` — Show all registers.
- `"ayy` — Yank the line into register a; `"ap` pastes it.
- `"0p` — Paste the last yank even after deleting things since.
- `qa` — Record a macro into a; `q` stops; `@a` replays; `@@` repeats; `10@a` ten times.

## Marks

- `ma` — Set mark a here; `` `a `` jumps to its exact spot, `'a` to its line.
- `''` — Jump back to where you were before the last jump.
- `Ctrl-o` — Older position in the jump list; `Ctrl-i` newer.

## Splits & buffers

- `:vsp file` — Vertical split; `:sp file` horizontal.
- `Ctrl-w w` — Cycle windows; `Ctrl-w h/j/k/l` move left/down/up/right.
- `Ctrl-w =` — Make splits equal size.
- `:ls` — List buffers; `:b 3` switch; `:bd` close the buffer.
- `:tabnew file` — New tab; `gt`/`gT` next/previous tab.
- `:e .` — File browser in the current directory.

## Settings

- `:set number` — Line numbers (`:set relativenumber` for relative).
- `:set paste` — Paste without auto-indent mangling; `:set nopaste` afterwards.
- `:set ff=unix` — Convert CRLF line endings to LF (then `:w`).
- `:syntax on` — Syntax highlighting.
