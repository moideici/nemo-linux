#!/usr/bin/env python3
"""Run Nemo Linux's offline verification suite and emit an AI-readable JSON report."""

from __future__ import annotations

import argparse
import json
import os
import platform
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET
from datetime import datetime, timezone
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
DOTNET = os.environ.get("NEMO_DOTNET", "dotnet")


def command(args: list[str], cwd: Path = ROOT, env: dict[str, str] | None = None) -> tuple[int, str]:
    process_env = os.environ.copy()
    process_env.update({"DOTNET_CLI_TELEMETRY_OPTOUT": "1", "DOTNET_NOLOGO": "1"})
    if env:
        process_env.update(env)
    try:
        completed = subprocess.run(args, cwd=cwd, env=process_env, text=True, stdout=subprocess.PIPE,
                                   stderr=subprocess.STDOUT, check=False)
        return completed.returncode, completed.stdout
    except OSError as exc:
        return 127, f"Unable to start command: {exc}"


def trx_counts(path: Path) -> dict[str, int] | None:
    if not path.exists():
        return None
    try:
        root = ET.parse(path).getroot()
        counters = root.find(".//{*}Counters")
        if counters is None:
            return None
        return {key: int(counters.get(key, "0")) for key in ("total", "executed", "passed", "failed", "error", "timeout", "aborted", "inconclusive", "notExecuted", "disconnected", "warning", "completed", "inProgress", "pending")}
    except (ET.ParseError, OSError, ValueError):
        return None


def run_step(name: str, args: list[str], trx: Path | None = None) -> dict[str, object]:
    code, output = command(args)
    counts = trx_counts(trx) if trx is not None else None
    if trx is not None and code == 0 and (counts is None or counts["total"] < 1 or counts["failed"] > 0):
        code = 1
        output += "\nThe test command exited successfully but produced no valid passing TRX test summary."
    result: dict[str, object] = {
        "name": name,
        "status": "passed" if code == 0 else "failed",
        "exit_code": code,
        "command": args,
        "output_tail": output.splitlines()[-30:],
    }
    if trx is not None:
        result["tests"] = counts
    return result


def skipped(name: str, reason: str) -> dict[str, object]:
    return {"name": name, "status": "skipped", "reason": reason}


def git_value(*args: str) -> str | None:
    code, output = command(["git", *args])
    return output.strip() if code == 0 else None


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--report", type=Path, default=Path("nemo-linux-test-report.json"),
                        help="JSON report destination (default: ./nemo-linux-test-report.json)")
    parser.add_argument("--publish-output", type=Path,
                        help="Keep the self-contained Linux x64 publish in this directory instead of temporary storage")
    options = parser.parse_args()

    if not sys.platform.startswith("linux"):
        print("This verifier must run on Linux.", file=sys.stderr)
        return 2

    steps: list[dict[str, object]] = []
    with tempfile.TemporaryDirectory(prefix="nemo-linux-tests-") as temp_name:
        temp = Path(temp_name)
        steps.append(run_step("release_build", [DOTNET, "build", "src/NemoLinux/NemoLinux.csproj", "-c", "Release"]))

        core_results = temp / "core-results"
        core_results.mkdir()
        core_trx = core_results / "core.trx"
        steps.append(run_step("portable_core_tests", [DOTNET, "test", "tests/NemoPc.Tests/NemoPc.Tests.csproj", "-c", "Release",
                                                        "--settings", "tests/linux.runsettings", "--results-directory", str(core_results),
                                                        "--logger", f"trx;LogFileName={core_trx.name}"], core_trx))

        linux_results = temp / "linux-results"
        linux_results.mkdir()
        linux_trx = linux_results / "linux.trx"
        steps.append(run_step("linux_integration_tests", [DOTNET, "test", "tests/NemoLinux.Tests/NemoLinux.Tests.csproj", "-c", "Release",
                                                           "--results-directory", str(linux_results),
                                                           "--logger", f"trx;LogFileName={linux_trx.name}"], linux_trx))

        publish_dir = options.publish_output.expanduser().resolve() if options.publish_output else temp / "publish"
        if options.publish_output:
            publish_dir.mkdir(parents=True, exist_ok=True)
        publish_args = [DOTNET, "publish", "src/NemoLinux/NemoLinux.csproj", "-c", "Release", "-r", "linux-x64",
                        "--self-contained", "true", "-p:PublishSingleFile=true", "-o", str(publish_dir)]
        publish = run_step("self_contained_linux_x64_publish", publish_args)
        steps.append(publish)
        if publish["status"] == "passed":
            steps.append(run_step("current_user_install_uninstall_smoke", ["bash", "scripts/smoke-install-linux.sh", str(publish_dir)]))
            steps.append(run_step("script_update_and_rollback_smoke", ["bash", "scripts/smoke-update-linux.sh", str(publish_dir)]))
        else:
            steps.append(skipped("current_user_install_uninstall_smoke", "self-contained publish failed"))
            steps.append(skipped("script_update_and_rollback_smoke", "self-contained publish failed"))

    failed = [step["name"] for step in steps if step["status"] == "failed"]
    report = {
        "schema": "nemo-linux-test-report/v1",
        "generated_at_utc": datetime.now(timezone.utc).isoformat(),
        "overall": "passed" if not failed else "failed",
        "repository": {"commit": git_value("rev-parse", "--short", "HEAD"), "branch": git_value("branch", "--show-current")},
        "platform": {"system": platform.system(), "release": platform.release(), "machine": platform.machine(), "python": platform.python_version()},
        "scope": "Offline build/tests/install smoke only; no Nemo, ÉcoleDirecte or AI-provider account is accessed.",
        "failed_steps": failed,
        "steps": steps,
    }
    report_path = options.report.expanduser().resolve()
    report_path.parent.mkdir(parents=True, exist_ok=True)
    report_path.write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(report, ensure_ascii=False, indent=2))
    return 0 if not failed else 1


if __name__ == "__main__":
    raise SystemExit(main())
