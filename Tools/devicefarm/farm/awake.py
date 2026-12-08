"""farm 긴 실행 동안 맥 잠자기 막기 (specs/093 FR-06).

macOS `caffeinate -dis -w <farm pid>`: farm 프로세스가 끝나면(정상·예외·Ctrl+C·kill) caffeinate도 스스로 끝난다 — 따로 정리할 것이 없다.
다른 OS·caffeinate 없음·실행 오류는 아무 일도 하지 않는다(경고만).
"""
import os
import shutil
import subprocess
import sys


def start(pid=None, platform=None, which=shutil.which, popen=subprocess.Popen):
    if (platform or sys.platform) != "darwin":
        return None
    exe = which("caffeinate")
    if not exe:
        return None
    try:
        return popen([exe, "-dis", "-w", str(pid or os.getpid())], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    except Exception as e:  # noqa: BLE001
        print(f"[farm] 잠자기 방지 경고: {e}", file=sys.stderr)
        return None
