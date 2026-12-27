# PathQuartet

[Download for Windows](https://github.com/mingwei0510/pathquartet/releases/latest/download/PathQuartet-Windows.zip) · [繁體中文](README.zh-TW.md) · [Releases](https://github.com/mingwei0510/pathquartet/releases) · [MIT](LICENSE)

A build passes in `test-app`. Does it still pass in `測試專案 app`?

PathQuartet runs your Windows test command in four independent copies of the same project. The folder names have equal character counts. Each comparison changes either the alphabet or the separator.

| Working folder | What changes | Demo without quotes | Demo with quotes |
|---|---|---|---|
| `test-app` | Baseline | Pass | Pass |
| `test app` | Space | Fail | Pass |
| `測試專案-app` | Traditional Chinese | Pass | Pass |
| `測試專案 app` | Both | Fail | Pass |

## Try it in 30 seconds

1. Extract the ZIP and open **PathQuartet.exe**. The desktop app and the standalone CLI use .NET Framework 4.8 on Windows. No package manager, account or API key is needed.
2. Click **Run demo**. The command `type %CD%\sample.txt` treats the space as an argument separator. Both paths with a space fail.
3. Click **Retry with quotes**. The command becomes `type "%CD%\sample.txt"`. Check that all four pass. The demo uses a temporary text file and ignores your project fields.

![PathQuartet after quoting the path, with four passing cases](docs/demo.png)

## Test a project

Choose or drop a folder. Enter a **trusted, non-interactive** command for `cmd.exe`, such as `python -m unittest discover` or `.\build.cmd`. Use paths relative to the project. Pick **Run tests** and select a row to inspect the output.

**Copies are not a security sandbox.** The command runs four times with your Windows permissions, environment and network access. Use a disposable test target. An absolute path, a database connection or a deploy command can still change real data.

### Command line

Run from PowerShell in the extracted folder. Pass the command as a single argument. Use a local batch file for complex shell quoting.

```powershell
.\pq-run.exe --demo
.\pq-run.exe --demo-fixed
.\pq-run.exe --timeout 120 --out results.json C:\src\app "python -m unittest discover"
.\pq-run.exe --out results.html C:\src\app ".\build.cmd"
```

| Exit | Meaning |
|---|---|
| 0 | All four commands exited successfully |
| 1 | At least one failure or timeout, including the intentionally broken demo |
| 2 | Invalid arguments or a problem preparing, running, cleaning up or saving |
| 130 | Cancelled with Ctrl+C |

- `--timeout` sets the per-command limit in seconds, from 1 to 86400. The default is 60. Copying and cleanup are outside this limit. At the end of a run, PathQuartet stops remaining processes in its Windows job.
- `--temp` selects an existing scratch directory outside the project. The default is the Windows temporary directory. Choose a local drive path with letters A–Z, digits, periods, hyphens or underscores, without spaces or junctions. The desktop equivalent is **Work folder**.
- `--out` writes a new `.html` or `.json` file. Existing files are never replaced. Reports include the mode, time limit, case names, outcomes, exit codes and timings. JSON adds a machine-readable `pattern`. Project paths, commands and logs are omitted. **Check the on-screen or console output before sharing it.** Up to the last 8 KiB of each output stream is retained per case.

## Interpret the results

When both space cases fail, check argument quoting. If both Chinese cases fail, inspect encoding and filename handling. When the baseline fails, first run the same command in a clean copy with the required tools installed. Timing differences and shared caches can also affect results.

PathQuartet snapshots ordinary project files once, skipping `.git` entries. It includes untracked files, secrets in local files and dependencies. It refuses links and reparse points to avoid following them outside the tree. Allow space for the snapshot, one working copy and build output. A normal run cleans up these copies. Force-quitting or locked files can leave a `pq-<id>` folder in the work directory.

The test varies the **working directory**. Your Windows username, user profile, locale and system code page stay unchanged. Passing these four paths says nothing about long paths, other scripts, or every Unicode character.

## Build and contribute

On Windows with the .NET Framework C# compiler, run these commands from the repository root. The build requires no third-party packages.

```powershell
.\build.cmd test
.\out\pq-run.exe . ".\build.cmd"
```

The tests cover working copies, links, cancellation, timeouts, Unicode output, report privacy and desktop interactions. They use a writable local temporary folder supporting directory junctions. The second command rebuilds PathQuartet under each test path.

[Report a reproducible issue](https://github.com/mingwei0510/pathquartet/issues) with the Windows version, a minimal example and the four outcomes. Remove private paths, tokens and customer data first. For a bug fix, please include a regression test in [Tests.cs](tests/Tests.cs).
