# Cheat sheet format

Every `*.md` file here except this one is a topic; the file name is the category
(`cheat docker prune` searches only `docker.md`; `python-conda.md` answers to
`python`, `conda` and `python-conda`). Edits show up on the next keystroke in Flow.

One command per bullet, on one line:

```markdown
## Section heading

- `command --flags` — What it does and any caveat.
- [PowerShell] `Get-Clipboard` — Tagged because it only works in PowerShell.
- [CMD] `mklink /J link target` — Tagged because it only works in cmd.exe.
```

- **Untagged = Git Bash** (inside Windows Terminal): POSIX paths, MSYS2 behaviour.
- Tags: `[PowerShell]` (shown as `[PS]`), `[CMD]`, `[Linux]` (a remote Linux box,
  e.g. over SSH), `[JS]` (browser DevTools console).
- The separator after the command can be `—`, `-`, `--` or `:`.
- A command that itself contains a backtick goes in a double-backtick span:
  ``` `` echo `date` `` ```.
- `##`/`###` headings are searchable. Anything that isn't a bullet starting with a
  code span (paragraphs, links, fenced code blocks) is ignored, so notes are fine.
- Multi-line scripts don't fit; write them as a one-liner with `;` or `&&`.

Aliases and functions from `~/bash_helpers/*.bashrc` and `~/.bashrc` are read
directly from those files; don't copy them here. `cheat alias` lists them.
