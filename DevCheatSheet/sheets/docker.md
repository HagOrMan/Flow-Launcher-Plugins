# Docker

Git Bash caveat: MSYS rewrites arguments that look like POSIX paths (`/app` becomes
`C:/Program Files/Git/app`). Prefix the command with `MSYS_NO_PATHCONV=1`, or write
`//app`, whenever you pass a path inside the container.

## Containers

- `docker ps` — Running containers.
- `docker ps -a` — All containers, including stopped ones, with their IDs.
- `docker run --rm -it ubuntu bash` — Throwaway interactive container, deleted on exit.
- `docker run -d --name web -p 8080:80 nginx` — Run detached, named, host port 8080 -> container 80.
- `docker run --rm -v "$(pwd -W)":/work -w /work node:20 npm test` — Mount the current folder (`pwd -W` gives a Windows path Docker understands from Git Bash).
- `docker run --rm --env-file .env image` — Pass environment variables from a file.
- `docker start ID` — Start a stopped container.
- `docker stop ID` — Stop gracefully (SIGTERM, then SIGKILL after 10s).
- `docker restart ID` — Restart a container.
- `docker rm -f ID` — Force-remove a container (stops it first).
- `docker inspect ID` — Full JSON config/state (IPs, mounts, env).
- `docker inspect -f '{{.State.Health.Status}}' ID` — Just the health status.
- `docker stats` — Live CPU/memory per container.
- `docker cp ID:/app/log.txt ./log.txt` — Copy a file out of a container (use `MSYS_NO_PATHCONV=1` in Git Bash).

## Logs & exec

- `docker logs ID` — Logs of a container (ID from `docker ps`).
- `docker logs -f --tail 100 ID` — Follow the last 100 lines.
- `docker logs --since 10m ID` — Logs from the last 10 minutes.
- `docker exec -it ID sh` — Shell inside a running container (`bash` if the image has it). Needs no winpty in Windows Terminal.
- `MSYS_NO_PATHCONV=1 docker exec ID ls /app` — Run a command with a container path without Git Bash mangling it.
- `docker exec -it -u root ID sh` — Shell as root.
- `docker run --rm -it --entrypoint sh image` — Start an image with a shell instead of its normal entrypoint (debug a container that exits immediately).

## Images

- `docker images` — Local images.
- `docker build -t myapp:dev .` — Build the Dockerfile in the current folder.
- `docker build -t myapp:dev -f docker/Dockerfile .` — Build with a Dockerfile elsewhere.
- `docker build --no-cache -t myapp .` — Rebuild every layer.
- `docker history myapp:dev` — Layers and their sizes (find what bloats an image).
- `docker tag myapp:dev user/myapp:1.0` — Add another name/tag.
- `docker push user/myapp:1.0` — Push to a registry (after `docker login`).
- `docker pull node:20-alpine` — Download an image.
- `docker rmi IMAGE` — Remove an image.

## Multi-stage build debugging

- `docker build --target builder -t myapp:builder .` — Build only up to the stage named `builder` (`FROM ... AS builder`).
- `docker run --rm -it myapp:builder sh` — Poke around inside that intermediate stage.
- `docker build --progress=plain --no-cache .` — Show full output of every RUN step.
- `docker build --build-arg NODE_ENV=production .` — Pass an ARG.
- `docker buildx build --platform linux/amd64 -t myapp .` — Build for another architecture.

## Compose

- `docker compose up -d` — Start all services in the background.
- `docker compose up -d --build` — Rebuild images, then start.
- `docker compose down` — Stop and remove containers and the default network.
- `docker compose down -v` — Also delete named volumes (wipes databases).
- `docker compose ps` — Status of this project's services.
- `docker compose logs -f api` — Follow one service's logs.
- `docker compose exec api sh` — Shell in a running service.
- `docker compose run --rm api npm run migrate` — One-off command in a new service container.
- `docker compose restart api` — Restart one service.
- `docker compose config` — Print the merged, interpolated config (check .env substitution).
- `docker compose -f compose.yml -f compose.dev.yml up` — Combine compose files.

## Cleanup

- `docker system df` — Disk used by images, containers, volumes, build cache.
- `docker system prune` — Remove stopped containers, unused networks, dangling images, build cache.
- `docker system prune --all` — Also remove every image not used by a container (frees the most space).
- `docker system prune --all --volumes` — Everything above plus unused volumes (data loss!).
- `docker container prune` — Remove stopped containers.
- `docker image prune -a` — Remove images not used by any container.
- `docker volume ls` — List volumes.
- `docker volume prune` — Remove unused volumes.
- `docker network ls` — List networks.
- `docker network prune` — Remove unused networks.
- `docker builder prune` — Clear the build cache.
- [PowerShell] `wsl --shutdown` — Docker Desktop's WSL VM keeps disk/RAM after a prune; shut it down to release memory (restart Docker Desktop after).
