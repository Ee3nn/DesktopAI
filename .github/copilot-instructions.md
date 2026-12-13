# DesktopAI Repository Instructions

## Git & GitHub Desktop Workflow

- **Always auto-commit local changes after completing work**: Whenever you finish making and verifying code, shader, scene, asset, or documentation changes in this project, automatically stage (`git add -A`) and commit them locally with a concise, descriptive commit message so the commit immediately appears in **GitHub Desktop**.
- **Never auto-push**: Do **not** run `git push` automatically. The user reviews committed changes in GitHub Desktop first and chooses when to push to `https://github.com/Ee3nn/DesktopAI` (`origin`). Only push if the user explicitly asks to push in that turn.
- **Git executable on Windows**: If `git` is not on the default `PATH`, invoke GitHub Desktop's bundled Git binary at `%LOCALAPPDATA%\GitHubDesktop\app-*\resources\app\git\cmd\git.exe`.
- **Keep large/generated Unity artifacts out of Git**: Never force-add ignored Unity directories (`Library/`, `Temp/`, `Logs/`, `UserSettings/`, `*.csproj`, `*.slnx`) or `*.unitypackage` installers.

## Unity Development Notes

- Check for `Temp\UnityLockfile` before running Unity CLI commands so you do not collide with an open Unity Editor instance.
- Run EditMode/PlayMode CLI tests without `-batchmode` when `XRDeviceSimulatorUI` is active in scenes.
