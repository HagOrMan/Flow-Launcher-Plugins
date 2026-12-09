# Python, venv & conda

Windows venvs put their scripts in `Scripts/`, not `bin/`. In mintty (the standalone Git
Bash window) the Python REPL needs `winpty python`; Git Bash inside Windows Terminal
doesn't.

## venv

- `python -m venv .venv` — Make a venv in `./.venv` (use `path/name` to put it elsewhere).
- `py -3.12 -m venv .venv` — Make a venv with a specific installed Python version (Windows `py` launcher).
- `source .venv/Scripts/activate` — Activate a venv in Git Bash.
- [CMD] `.venv\Scripts\activate.bat` — Activate a venv in Command Prompt.
- [PowerShell] `.venv\Scripts\Activate.ps1` — Activate in PowerShell (if blocked: `Set-ExecutionPolicy -Scope CurrentUser RemoteSigned`).
- [Linux] `source .venv/bin/activate` — Activate on Linux/macOS (and WSL).
- `deactivate` — Leave the active venv (any shell).
- `which python` — Check which interpreter is active (`where python` in CMD).
- `python -c "import sys; print(sys.prefix)"` — Path of the active environment.

## pip

- `pip install -r requirements.txt` — Install from a requirements file.
- `pip install -e .` — Editable install of the project in the current folder (code changes apply without reinstalling).
- `pip install -e ".[dev]"` — Editable install with the `dev` extras (quote it in Git Bash/zsh).
- `pip install --upgrade package` — Upgrade a package (`-U` for short).
- `python -m pip install --upgrade pip` — Upgrade pip itself (on Windows pip can't replace its own exe otherwise).
- `pip install -t ./lib package` — Install into a folder instead of site-packages (vendoring).
- `pip install "package==1.2.*"` — Pin a version range.
- `pip uninstall -y package` — Uninstall without prompting.
- `pip freeze > requirements.txt` — Exact versions of everything installed.
- `pip list --format=freeze > requirements.txt` — Same idea; avoids `@ file://` lines that conda-installed packages produce with `pip freeze`.
- `pip list --not-required --format=freeze > requirements.txt` — Only top-level packages (not dependencies of others).
- `pip list --outdated` — Packages with newer versions.
- `pip show package` — Version, location and dependencies of a package.
- `pip cache purge` — Clear pip's download cache.
- `pip download package -d wheels/` — Download wheels for offline install.

## conda (Miniconda)

- `conda init bash` — One-time: make `conda activate` work in Git Bash (edits ~/.bash_profile; restart the shell).
- `eval "$(conda shell.bash hook)"` — Enable `conda activate` in the current Git Bash session only (if conda is on PATH; otherwise use `~/miniconda3/Scripts/conda.exe`).
- [PowerShell] `conda init powershell` — One-time setup for PowerShell (needs `RemoteSigned` execution policy for the profile script).
- [CMD] `conda init cmd.exe` — One-time setup for Command Prompt (adds an AutoRun registry hook).
- `conda create -n myenv python=3.11` — New env with a Python version.
- `conda create --name myenv` — New empty env (no Python until you install one).
- `conda activate myenv` — Activate an env.
- `conda deactivate` — Leave it.
- `conda env list` — List envs (`*` marks the active one).
- `conda env remove --name myenv` — Delete an env.
- `conda install -c conda-forge package` — Install from conda-forge.
- `conda env export --from-history > environment.yml` — Export only what you explicitly installed (portable across OSes).
- `conda env export > environment.yml` — Export everything, exact builds (same OS only).
- `conda env create -f environment.yml` — Create an env from a file.
- `conda env update -f environment.yml --prune` — Sync an existing env to the file.
- `conda list` — Packages in the active env.
- `conda clean --all` — Remove caches and unused packages (frees GBs).
- `conda config --set auto_activate_base false` — Stop `base` activating in every new shell.
- `conda run -n myenv python script.py` — Run something in an env without activating it.

## Jupyter

- `conda install ipykernel` — Needed in an env before it can be a notebook kernel.
- `python -m ipykernel install --user --name newenv --display-name "Python (newenv)"` — Register the active env as a Jupyter kernel.
- `jupyter kernelspec list` — Installed kernels.
- `jupyter kernelspec uninstall newenv` — Remove a kernel.
- `jupyter nbconvert --to pdf notebook.ipynb` — Notebook to PDF via LaTeX (see the `nbpdf` alias for your template).
- `jupyter nbconvert --to html notebook.ipynb` — Notebook to HTML (no LaTeX needed).
- `jupyter nbconvert --clear-output --inplace notebook.ipynb` — Strip outputs before committing.

## Handy modules

- `python -m http.server 8000` — Serve the current folder at http://localhost:8000.
- `python -m http.server 8000 --bind 127.0.0.1 --directory dist` — Serve another folder, local machine only.
- `python -m json.tool data.json` — Pretty-print a JSON file.
- `cat data.json | python -m json.tool --sort-keys` — Pretty-print JSON from a pipe with sorted keys.
- `python -m pdb script.py` — Run under the debugger (`n` next, `s` step, `c` continue, `p x` print).
- `python -X importtime -c "import pandas"` — See which imports are slow.
- `python -m cProfile -s cumtime script.py` — Profile a script.
- `python -m timeit "sum(range(1000))"` — Time a snippet.
- `python -m zipfile -e archive.zip out/` — Unzip without unzip installed.
