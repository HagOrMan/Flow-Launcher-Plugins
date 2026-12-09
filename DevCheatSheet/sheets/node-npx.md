# Node, npm, npx & pnpm

## npx

- `npx create-next-app@latest my-app` — Run a package's CLI once without installing it globally.
- `npx -p typescript tsc --init` — Run a binary from a package whose name differs from the binary.
- `npx --yes cowsay hi` — Skip the "Need to install" prompt.
- `npx tsc --noEmit` — Type-check a TypeScript project without writing files.
- `npx kill-port 3000` — Free a port held by a stuck dev server.
- `npx serve dist` — Static file server for a build folder.
- `npx npm-check-updates` — Show dependencies with newer versions (`-u` writes them to package.json).

## ESLint

- `npx eslint file_path.tsx --fix` — Fix a file's lint/style problems when Prettier alone doesn't (see the `fixeslint` helper for VS Code relative paths).
- `npx eslint . --fix` — Fix the whole project.
- `npx eslint . --cache` — Lint only files changed since the last run (`.eslintcache`).
- `npx eslint --print-config src/index.ts` — The final config ESLint uses for a file (debug rule conflicts).
- `npx eslint --debug src/index.ts` — Show which config files and plugins load.
- `npx eslint --inspect-config` — Open the flat-config inspector in the browser (ESLint 9).
- `npx eslint . --max-warnings 0` — Fail on any warning (what CI usually does).
- `npx eslint --rule "no-console: off" src/` — Override one rule from the command line.

## Prettier

- `npx prettier --write .` — Format everything.
- `npx prettier --check .` — Report unformatted files without changing them (CI).
- `npx prettier --write "src/**/*.{ts,tsx}"` — Format matching files (quote the glob).
- `npx prettier --find-config-path src/index.ts` — Which Prettier config applies to a file.
- `npx eslint-config-prettier src/index.ts` — List ESLint rules that conflict with Prettier.

## npm

- `npm install` — Install from package.json (`npm ci` for a clean, lockfile-exact install).
- `npm install -D package` — Add a dev dependency.
- `npm uninstall package` — Remove a dependency.
- `npm run` — List the project's scripts.
- `npm run dev -- --port 4000` — Pass extra arguments to a script after `--`.
- `npm outdated` — Dependencies with newer versions.
- `npm ls package` — Why a package is installed (dependency tree).
- `npm view package versions` — All published versions of a package.
- `npm view package` — Package metadata: latest version, deps, repo.
- `npm explain package` — Which dependency pulled a package in.
- `npm audit` — Known vulnerabilities.
- `npm audit fix` — Apply non-breaking fixes (`--force` allows breaking upgrades).
- `npm cache clean --force` — Clear npm's cache (corrupted install errors).
- `rm -rf node_modules package-lock.json && npm install` — Nuclear reinstall.
- `npm ls -g --depth=0` — Globally installed packages.
- `npm config get prefix` — Where global packages go.

## pnpm

- `pnpm install` — Install from the lockfile.
- `pnpm add package` — Add a dependency (`-D` for dev).
- `pnpm remove package` — Remove a dependency.
- `pnpm dev` — Run a script (`pnpm run dev`; `run` is optional).
- `pnpm dlx create-next-app@latest` — pnpm's `npx`.
- `pnpm up --latest` — Upgrade dependencies to latest, past semver ranges (`-i` to pick interactively).
- `pnpm why package` — Why a package is installed.
- `pnpm install --frozen-lockfile` — Fail if the lockfile is out of date (CI).
- `pnpm store prune` — Remove unreferenced packages from the global store.
- `pnpm --filter web dev` — Run a script in one workspace package of a monorepo.

## Node version (fnm)

- `fnm list` — Installed Node versions.
- `fnm install --lts` — Install the latest LTS.
- `fnm use 20` — Switch versions for this shell (auto-switches on cd if the folder has `.nvmrc`/`.node-version`).
- `fnm default 20` — Set the default version.
- `node -v > .nvmrc` — Pin the project to the current Node version.
- `corepack enable` — Make the `packageManager` field in package.json pick the pnpm/yarn version.

## Next.js, Vercel & Supabase

- `rm -rf .next && pnpm dev` — Clear the Next.js build cache when the dev server acts stale.
- `pnpm next build` — Production build locally (catches type and prerender errors before Vercel does).
- `vercel link` — Connect the folder to a Vercel project.
- `vercel env pull .env.local` — Download the project's environment variables.
- `vercel logs <deployment-url>` — Runtime logs for a deployment.
- `vercel --prod` — Deploy the current folder to production.
- `npx supabase login` — Authenticate the Supabase CLI.
- `npx supabase link --project-ref <ref>` — Connect the folder to a Supabase project.
- `npx supabase migration new add_table` — New timestamped SQL migration in supabase/migrations.
- `npx supabase db push` — Apply pending migrations to the linked project.
- `npx supabase db diff -f change_name` — Generate a migration from schema changes.
- `npx supabase gen types typescript --linked > types/supabase.ts` — Regenerate TypeScript types from the schema.

## Browser DevTools

- [JS] `setTimeout(function(){debugger;}, 5000)` — Freeze the page after 5 s: paste in the console, then open the hover menu/tooltip you want to inspect.
- [JS] `copy(JSON.stringify(obj, null, 2))` — Copy a value from the console to the clipboard.
- [JS] `$0` — The element selected in the Elements panel.
- [JS] `document.designMode = "on"` — Make the whole page editable (mock up copy changes).
- [JS] `monitorEvents(window, "resize")` — Log every event of a type.
