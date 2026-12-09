# Git

## Setup & identity

- `git config --global user.name "Your Name"` — Set the name your commits show up as.
- `git config --global user.email "you@example.com"` — Set the email your commits show up as (must match GitHub to link commits).
- `git config --global --list --show-origin` — Show every config value and which file it comes from.
- `git config --global init.defaultBranch main` — Make new repos start on `main`.
- `git config --global pull.rebase true` — Make plain `git pull` rebase instead of creating merge commits.
- `git config --global core.autocrlf true` — Windows: check out CRLF, commit LF (use `input` if you only want LF everywhere).
- `git config --global gpg.format ssh` — Sign commits with an SSH key instead of GPG.
- `git config --global user.signingkey ~/.ssh/id_ed25519_signing.pub` — Pick the SSH key used for signing.
- `git config --global commit.gpgsign true` — Sign every commit by default.
- `git log --show-signature -1` — Check that the last commit is signed.

## Status & staging

- `git status` — See what is staged, unstaged and untracked.
- `git status -s` — Short status (`M` modified, `A` added, `??` untracked).
- `git add .` — Stage everything in the current directory.
- `git add -p` — Stage hunk by hunk (y/n/s to split/e to edit).
- `git restore file.py` — Discard unstaged changes to a file.
- `git restore --staged file.py` — Unstage a file, keeping the changes.
- `git rm --cached file` — Stop tracking a file but keep it on disk (then add it to .gitignore).
- `git clean -nd` — Dry run: list untracked files/dirs that `git clean -fd` would delete.
- `git clean -fd` — Delete untracked files and directories.
- `git diff` — Unstaged changes.
- `git diff --staged` — Staged changes (what will be committed).
- `git diff main...HEAD` — Changes on this branch since it forked from main.
- `git diff --stat main` — Files changed vs main with line counts.

## Committing

- `git commit -m "message"` — Commit staged changes.
- `git commit --amend --no-edit` — Add staged changes to the last commit, keeping its message.
- `git commit --amend -m "new message"` — Reword the last commit (only if not pushed yet).
- `git commit --fixup <sha>` — Make a commit that `rebase -i --autosquash` folds into <sha>.
- `git commit --allow-empty -m "trigger CI"` — Empty commit, e.g. to re-run CI.

## Branching

- `git branch` — List local branches; `*` is the current one.
- `git branch -a` — List local and remote-tracking branches.
- `git branch -r` — List remote branches (if deleted ones show up, run `git fetch --prune`).
- `git branch -vv` — Branches with their upstream and ahead/behind counts.
- `git switch main` — Switch to an existing branch (same as `git checkout main`).
- `git switch -c feature` — Create and switch to a new branch (same as `git checkout -b feature`).
- `git checkout -b stable_diffusion` — Create a new branch and switch to it.
- `git checkout -t origin/stable_diffusion` — Create a local branch tracking an existing remote branch, so plain `git push`/`git pull` work.
- `git branch -m old new` — Rename a branch (`git branch -m new` renames the current one).
- `git branch -d useImage` — Delete a local branch (refuses if not merged).
- `git branch -D useImage` — Force-delete a local branch.
- `git push origin --delete useImage` — Delete a branch on the remote named origin.
- `git branch --merged main` — Branches already merged into main (safe to delete).

## Remotes & syncing

- `git remote -v` — List remotes and their URLs.
- `git remote add origin <url>` — Add a remote (usually named origin or source).
- `git remote set-url origin git@github.com:user/repo.git` — Change a remote's URL (e.g. HTTPS to SSH).
- `git fetch origin` — Download new commits/branches from origin without touching your files.
- `git fetch --prune` — Fetch and drop remote-tracking branches deleted on the remote.
- `git pull origin stable_diffusion` — Fetch and merge that remote branch into the current one.
- `git push origin stable_diffusion` — Push the branch to origin.
- `git push -u origin branch_name` — Push a local-only branch and set up tracking (afterwards plain `git push` works).
- `git push --force-with-lease` — Force-push after a rebase, but refuse if someone else pushed in the meantime.

## Merging & rebasing

- `git merge feature` — Merge feature into the current branch (switch to the target branch first).
- `git merge origin/useImage` — Merge a remote branch (fetch first).
- `git merge --abort` — Give up on a conflicted merge.
- `git merge --squash feature` — Stage all of feature's changes as one uncommitted change.
- `git pull --rebase origin main` — Replay your branch's commits on top of the latest origin/main.
- `git rebase main` — Replay the current branch on top of main.
- `git rebase --continue` — Continue after fixing conflicts and `git add`-ing them.
- `git rebase --abort` — Cancel the rebase and go back to where you started.
- `git checkout --theirs file` — During a conflict take their side of a file (in a rebase "theirs" is YOUR branch).
- `git checkout --ours file` — During a conflict take our side (in a rebase "ours" is the branch you rebase onto).
- `git diff --name-only --diff-filter=U` — List files that still have conflicts.

## Interactive rebase

- `git rebase -i HEAD~5` — Edit the last 5 commits: pick, reword (r), edit (e), squash (s), fixup (f), drop (d), reorder lines.
- `git rebase -i --autosquash main` — Interactive rebase that auto-places `fixup!` commits.
- `git rebase -i --root` — Interactive rebase including the very first commit.
- `GIT_SEQUENCE_EDITOR=: git rebase -i --autosquash main` — Apply fixup commits without opening the editor.

## Stash

- `git stash` — Shelve tracked changes and clean the working tree.
- `git stash -u` — Also stash untracked files.
- `git stash push -m "wip login" path/file` — Stash only some paths, with a name.
- `git stash list` — List stashes.
- `git stash show -p stash@{1}` — Show a stash's diff.
- `git stash pop` — Re-apply the latest stash and drop it.
- `git stash apply stash@{1}` — Re-apply a stash but keep it in the list.
- `git stash drop stash@{1}` — Delete one stash.
- `git stash branch new-branch` — Create a branch from the stash's base and apply it there (fixes stash conflicts).

## Cherry-pick

- `git cherry-pick <sha>` — Copy one commit onto the current branch.
- `git cherry-pick A^..B` — Copy the range A..B, A included.
- `git cherry-pick --no-commit <sha>` — Apply the changes but leave them staged, uncommitted.
- `git cherry-pick -x <sha>` — Add "(cherry picked from commit ...)" to the message.
- `git cherry-pick --continue` — Continue after resolving conflicts (`--abort` to cancel).

## Undo & reset

- `git reset --soft HEAD~1` — Undo the last commit, keep its changes staged.
- `git reset HEAD~1` — Undo the last commit, keep its changes unstaged.
- `git reset --hard HEAD~1` — Undo the last commit and DELETE its changes.
- `git reset --hard origin/main` — Make the branch exactly match origin/main (discards local commits and changes).
- `git revert <sha>` — Make a new commit that undoes <sha> (safe for pushed history).
- `git revert -m 1 <merge-sha>` — Revert a merge commit, keeping parent 1 (the branch merged into).
- `git restore --source=<sha> file` — Bring a file back to how it was at <sha>.
- `git checkout <sha> -- file` — Same as above, older syntax.

## Reflog (recover anything)

- `git reflog` — Every position HEAD has been at; find a "lost" commit after a bad reset/rebase.
- `git reset --hard HEAD@{2}` — Jump back to an entry from the reflog.
- `git branch rescue <sha>` — Put a branch on a commit found in the reflog.
- `git reflog show feature` — Reflog of one branch.
- `git fsck --lost-found` — Find dangling commits (e.g. a dropped stash) not in the reflog.

## Bisect

- `git bisect start` — Begin a binary search for the commit that broke something.
- `git bisect bad` — Mark the current commit as broken.
- `git bisect good <sha>` — Mark a known-good commit.
- `git bisect run npm test` — Let a command decide good (exit 0) / bad (non-zero) automatically.
- `git bisect skip` — Skip a commit that can't be tested.
- `git bisect reset` — Finish and return to where you started.

## Worktrees

- `git worktree add ../repo-feature -b feature` — Check out a new branch in a separate folder (work on two branches at once).
- `git worktree add ../repo-hotfix main` — Check out an existing branch in another folder.
- `git worktree list` — List worktrees.
- `git worktree remove ../repo-feature` — Remove a worktree (`--force` if it has changes).
- `git worktree prune` — Forget worktrees whose folders were deleted by hand.

## Inspecting history

- `git log --oneline --graph --all --decorate` — Compact graph of every branch.
- `git log -p file` — History of one file with diffs.
- `git log --follow -- file` — History of a file across renames.
- `git log -S "functionName"` — Commits that added or removed that string ("pickaxe").
- `git log --author="Kyle" --since="2 weeks ago"` — Filter by author and date.
- `git log main..feature` — Commits on feature that aren't on main.
- `git show <sha>` — One commit's message and diff.
- `git show <sha>:path/file` — A file's contents at a commit.
- `git blame -L 10,30 file` — Who last changed lines 10-30.
- `git shortlog -sn` — Commit counts per author.
- `git diff-tree --no-commit-id -r --name-only <sha>` — Files changed in a commit.

## Remote troubleshooting

- `ssh -T git@github.com` — Test SSH auth to GitHub ("Hi <user>!" means it works).
- `GIT_SSH_COMMAND="ssh -v" git fetch` — Verbose SSH output for a failing fetch/push.
- `GIT_TRACE=1 GIT_CURL_VERBOSE=1 git fetch` — Debug HTTPS remotes.
- `git remote show origin` — Remote branches, tracking setup, and what push/pull do.
- `git branch --set-upstream-to=origin/main` — Fix "no tracking information" on the current branch.
- `git config --global credential.helper manager` — Use Git Credential Manager for HTTPS tokens.
- `git pull --allow-unrelated-histories origin main` — Merge a remote whose history doesn't share a root (e.g. GitHub-created README).
- `git ls-remote origin` — List remote refs without fetching (checks access and URL).

## GitHub CLI (gh)

- `gh auth status` — Which account gh is logged in as.
- `gh repo clone user/repo` — Clone by name.
- `gh repo view --web` — Open the current repo on GitHub.
- `gh pr create --fill` — Open a PR using the commit messages for title/body.
- `gh pr list` — Open PRs in this repo.
- `gh pr checkout 123` — Check out PR #123 locally.
- `gh pr status` — PRs involving you, and checks on the current branch's PR.
- `gh run list` — Recent GitHub Actions runs.
- `gh run watch` — Follow a running workflow in the terminal.
- `gh browse path/to/file.ts:42` — Open a file at a line on GitHub.
