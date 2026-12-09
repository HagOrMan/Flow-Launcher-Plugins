# SSH, keys & file transfer

Git Bash's `ssh` (`/usr/bin/ssh`) and Windows OpenSSH (`C:\Windows\System32\OpenSSH`) are
separate programs with separate agents. Keys in `~/.ssh` work for both, but a key added
to one agent isn't in the other.

scp reference: https://www.hypexr.org/linux_scp_help.php

## Keys

- `ssh-keygen -t ed25519 -C "you@example.com"` — New key pair (modern default) in ~/.ssh/id_ed25519.
- `ssh-keygen -t ed25519 -f ~/.ssh/id_ed25519_work -C "work"` — New key with its own file name.
- `ssh-keygen -t rsa -b 4096 -C "you@example.com"` — RSA key, for old servers that don't accept ed25519.
- `cat ~/.ssh/id_ed25519.pub > /dev/clipboard` — Copy the public key to paste into GitHub/a server.
- `ssh-keygen -lf ~/.ssh/id_ed25519.pub` — Fingerprint of a key.
- `ssh-keygen -p -f ~/.ssh/id_ed25519` — Change or add a key's passphrase.
- `ssh-keygen -R hostname` — Remove a host from known_hosts (after "REMOTE HOST IDENTIFICATION HAS CHANGED").
- `ssh-copy-id user@host` — Install your public key on a server (Git Bash has it; Windows OpenSSH doesn't).
- `chmod 600 ~/.ssh/id_ed25519` — Fix "permissions are too open" on Linux/WSL copies of a key.

## Agent

- `eval "$(ssh-agent -s)"` — Start an agent for this Git Bash session.
- `ssh-add ~/.ssh/id_ed25519` — Add a key (asks for the passphrase once).
- `ssh-add -l` — Keys loaded in the agent.
- `ssh-add -D` — Remove all keys from the agent.
- `ssh -A user@host` — Forward your agent (use your local keys for git on the server).
- [PowerShell] `Get-Service ssh-agent | Set-Service -StartupType Automatic; Start-Service ssh-agent` — Windows OpenSSH agent as a service (admin PowerShell); then `ssh-add` from PowerShell.

## Connecting & config

- `ssh user@host` — Connect.
- `ssh -p 2222 -i ~/.ssh/id_ed25519_work user@host` — Custom port and key.
- `ssh -v user@host` — Verbose: shows which keys are tried and why auth fails.
- `ssh myserver` — Connect using a Host alias from ~/.ssh/config (`Host myserver` / `HostName` / `User` / `IdentityFile` / `Port` lines).
- `ssh -T git@github-work` — Test a GitHub alias (`Host github-work` / `HostName github.com` / `IdentityFile ~/.ssh/id_ed25519_work`); clone with `git@github-work:org/repo.git`.
- `ssh -J bastion user@internal` — Jump through a bastion host.
- `ssh user@host 'df -h'` — Run one command remotely.

## Port forwarding

- `ssh -L 8888:localhost:8888 user@host` — Local forward: open localhost:8888 here to reach port 8888 on the server (remote Jupyter).
- `ssh -L 5433:db.internal:5432 user@bastion` — Reach a private database through a bastion on local port 5433.
- `ssh -R 9000:localhost:3000 user@host` — Remote forward: the server's port 9000 reaches your local port 3000.
- `ssh -N -f -L 8888:localhost:8888 user@host` — Forward only (no shell), in the background.
- `ssh -D 1080 user@host` — SOCKS proxy through the server.

## scp & rsync

- `scp file.txt user@host:~/dir/` — Copy a file to a server.
- `scp user@host:~/dir/file.txt .` — Copy a file from a server.
- `scp -r folder user@host:~/` — Copy a folder recursively.
- `scp -P 2222 file.txt user@host:~/` — Custom port (capital P for scp).
- `rsync -avz --progress folder/ user@host:~/folder/` — Sync a folder (only changed files). Not bundled with Git Bash; use WSL or a Linux box.
- `rsync -avz --delete --exclude node_modules src/ user@host:~/app/` — Mirror, deleting extras on the destination.
- `rsync -avzn src/ user@host:~/app/` — Dry run.
- `sftp user@host` — Interactive transfer (`put`, `get`, `ls`, `lcd`).
