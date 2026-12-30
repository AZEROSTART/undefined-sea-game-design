#!/usr/bin/env python3
"""《谜向》第六席 · 官方 Unity CLI + Pipeline 编辑器控制实测脚本（项目专用，非通用 skill 脚本）。

在独立 worktree 的 unity/SixthSeat 上：
  1. 仅启动并持有自己的 batchmode Editor（PID/项目路径双重校验，绝不接触其他实例）；
  2. 写入故意编译错误 → 记录结构化错误 / Play 被拒 → 删除并恢复编译；
  3. 用真实 Input System 输入（runtime.simulate_pointer / simulate_key）在 Play 中完成：
     选杯 cup.06 → 重开 → 点玻璃钟 5/6 → 撤销恢复 → 用 UI 按钮拼四槽组合 A → 6/6 → 连续撤销；
  4. 每步用规则快照读回（MixiangControlTools.StateJson）与 Game 视图截图交叉验证；
  5. 记录 console、可选 MCP 只读探测，退出 Play、关闭自己的 Editor 并验证清理。

产物写入 project/docs/editor-control/（screenshots/ 与 evidence/，所有本机绝对路径会脱敏为占位符）。
用途：项目验收入口；通用技能脚本见仓库 skills/unity-editor-control/scripts/unity_editor_ctl.py。
"""

from __future__ import annotations

import argparse
import json
import os
import re
import shutil
import signal
import subprocess
import sys
import tempfile
import time
from pathlib import Path

CUP_IDS = [f"cup.0{i}" for i in range(1, 7)]
COMBO_A_FIELDS = {
    2: {"Subject": 1, "Trigger": 0, "Cond1": 1, "Cond2": 0, "Action": 1},  # 任一席位/持续/该席位没有入席者/→成为宾客
    3: {"Subject": 2, "Trigger": 0, "Cond1": 0, "Cond2": 0, "Action": 2},  # 具有宾客身份且未入席的席位/持续/→入席自己
    4: {"Subject": 3, "Trigger": 0, "Cond1": 3, "Cond2": 0, "Action": 3},  # 任一杯子/持续/杯子与席位对应/→属于入席该席位的宾客
}
FIELD_ORDER = ["Subject", "Trigger", "Cond1", "Cond2", "Action"]
EXPECTED_MANIFEST_PACKAGES = {"com.unity.pipeline": "1.2.0", "com.unity.inputsystem": "6.7.0"}


class ScriptError(RuntimeError):
    pass


def discover_unity_cli(explicit=None):
    for cand in [explicit, os.environ.get("UNITY_CLI"), shutil.which("unity"), str(Path.home() / ".unity" / "bin" / "unity")]:
        if cand and Path(cand).exists():
            return str(Path(cand).expanduser())
    return None


def discover_unity_editor(cli, explicit=None):
    for cand in [explicit, os.environ.get("UNITY_EDITOR")]:
        if cand and Path(cand).exists():
            return str(Path(cand).expanduser())
    try:
        cp = subprocess.run([cli, "editors", "--format", "json"], capture_output=True, text=True, timeout=20)
        data = json.loads(cp.stdout)
        for item in (data.get("data") or {}).get("items") or []:
            if item.get("installed") and item.get("location"):
                loc = Path(item["location"])
                candidates = [loc / "Contents" / "MacOS" / "Unity", loc / "Unity.exe", loc / "Editor" / "Unity"]
                if loc.is_file():
                    candidates.insert(0, loc)
                for cand in candidates:
                    if cand.exists():
                        return str(cand)
    except Exception:
        pass
    return None


def now():
    return time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime())


PNG_MAGIC = b"\x89PNG\r\n\x1a\n"


def publish_capture_no_clobber(src, dst):
    """Atomically publish a verified capture without overwriting an existing target or symlink."""
    src = Path(src)
    dst = Path(dst)
    if dst.is_symlink() or os.path.lexists(dst):
        raise ScriptError(f"capture 目标已存在或为符号链接，拒绝覆盖：{dst.name}")
    if src.is_symlink() or not src.is_file() or src.stat().st_size <= 0:
        raise ScriptError(f"capture 临时输出不存在、为空或为符号链接：{src.name}")
    if dst.parent.is_symlink():
        raise ScriptError(f"capture 输出目录是符号链接，拒绝写入：{dst.parent.name}")
    try:
        os.link(str(src), str(dst))
    except FileExistsError:
        raise ScriptError(f"capture 目标已存在，拒绝覆盖：{dst.name}")
    except OSError:
        flags = os.O_WRONLY | os.O_CREAT | os.O_EXCL | getattr(os, "O_NOFOLLOW", 0)
        try:
            fd = os.open(str(dst), flags, 0o644)
        except FileExistsError:
            raise ScriptError(f"capture 目标已存在，拒绝覆盖：{dst.name}")
        try:
            with open(src, "rb") as inp, os.fdopen(fd, "wb") as out:
                shutil.copyfileobj(inp, out)
        except Exception:
            try:
                os.unlink(str(dst))
            except OSError:
                pass
            raise


class Smoke:
    def __init__(self, cli, editor, project, out_dir):
        self.cli = cli
        self.editor = editor
        self.project = project.resolve()
        self.out_dir = out_dir.resolve()
        self.shots_dir = self.out_dir / "screenshots"
        self.evidence_dir = self.out_dir / "evidence"
        self.raw_dir = Path(tempfile.mkdtemp(prefix="sixthseat-editor-control-"))
        self.log_path = self.raw_dir / "editor-batch.log"
        self.proc = None
        self.pid = None
        self.checks = []
        self.failed = []
        self.screenshots = []
        self.evidence_files = []
        self.close_info = {}
        self.probe_file = self.project / "Assets" / "Editor" / "EditorControlCompileProbe.cs"
        self.cleanup_done = False
        replacements = {
            str(self.project): "<project>",
            str(self.project.parents[1]): "<repo>",
            str(self.raw_dir): "<raw>",
            str(self.raw_dir.resolve()): "<raw>",
            str(Path.home()): "~",
            Path.home().name: "<user>",
            str(Path(tempfile.gettempdir())): "<tmp>",
            str(Path(tempfile.gettempdir()).resolve()): "<tmp>",
        }
        self.replacements = sorted(replacements.items(), key=lambda kv: len(kv[0]), reverse=True)

    # ---------- sanitizing / evidence ----------
    def sanitize_text(self, text):
        s = str(text)
        for old, new in self.replacements:
            if old and old != "/":
                s = s.replace(old, new)
        return s

    def sanitize(self, obj):
        if isinstance(obj, str):
            return self.sanitize_text(obj)
        if isinstance(obj, list):
            return [self.sanitize(x) for x in obj]
        if isinstance(obj, dict):
            return {self.sanitize_text(k): self.sanitize(v) for k, v in obj.items()}
        return obj

    def save(self, name, data):
        path = self.evidence_dir / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(json.dumps(self.sanitize(data), ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        if name not in self.evidence_files:
            self.evidence_files.append(name)
        return path

    def check(self, name, cond, detail=""):
        ok = bool(cond)
        self.checks.append({"name": name, "ok": ok, "detail": self.sanitize_text(detail)})
        print(("PASS " if ok else "FAIL ") + name + ((" :: " + self.sanitize_text(detail)) if detail else ""))
        if not ok:
            self.failed.append({"name": name, "detail": self.sanitize_text(detail)})
            raise ScriptError(f"检查失败：{name} :: {detail}")
        return ok

    # ---------- process helpers ----------
    def _run(self, cmd, timeout=90, env=None):
        try:
            cp = subprocess.run(cmd, capture_output=True, text=True, timeout=timeout, env=env)
            return cp.returncode, cp.stdout, cp.stderr
        except subprocess.TimeoutExpired:
            return 14, "", f"超时 {timeout}s: {' '.join(cmd[:3])}"

    def unity_raw(self, args, timeout=90):
        return self._run([self.cli] + list(args), timeout=timeout)

    def command(self, args, timeout=90, parse=True):
        rc, out, err = self._run([self.cli, "command", "--project-path", str(self.project), "--json"] + list(args), timeout=timeout)
        data = None
        if parse and out.strip():
            try:
                data = json.loads(out)
            except Exception:
                data = None
        return rc, data, out, err

    def eval_json(self, code, timeout=60):
        rc, data, out, err = self.command(["script", "eval", "--code", code, "--timeout", str(int(timeout))], timeout=int(timeout) + 20)
        if rc != 0:
            raise ScriptError(f"script eval 失败 rc={rc}: {self.sanitize_text((err or out).strip()[:800])}")
        value = data
        if isinstance(value, str):
            try:
                value = json.loads(value)
            except Exception:
                pass
        return value

    def state(self):
        return self.eval_json("return MixiangUnity.EditorTools.MixiangControlTools.StateJson();")

    def targets(self):
        return self.eval_json("return MixiangUnity.EditorTools.MixiangControlTools.PointerTargetsJson();")

    def editor_status(self):
        rc, data, out, err = self.command(["editor.status"], timeout=30)
        return rc, data, (err or out)

    def pipeline_editors_for_project(self):
        rc, out, err = self.unity_raw(["pipeline", "editors", "--format", "json"], timeout=20)
        data = None
        try:
            data = json.loads(out)
        except Exception:
            pass
        matches = []
        if isinstance(data, dict):
            for item in (data.get("data") or {}).get("instances") or []:
                try:
                    if Path(item.get("projectPath", "")).resolve() == self.project:
                        matches.append(item)
                except Exception:
                    pass
        return rc, matches, out, err

    def wait_status_ready(self, expect_pid=None, timeout=180):
        deadline = time.monotonic() + timeout
        last = ""
        while time.monotonic() < deadline:
            if self.proc is not None and self.proc.poll() is not None:
                raise ScriptError(f"Editor 进程提前退出 rc={self.proc.returncode}；日志尾部：\n{self.log_tail()}")
            rc, match, out, err = self.pipeline_editors_for_project()
            if match:
                ed = match[0]
                if ed.get("safeMode"):
                    raise ScriptError("目标 Editor 处于 Safe Mode：" + json.dumps(self.sanitize(ed.get("safeMode")), ensure_ascii=False))
            rc2, out2, err2 = self.unity_raw(["status", "--project-path", str(self.project), "--format", "json"], timeout=15)
            last = (err2 or out2 or "").strip()[:500]
            try:
                data = json.loads(out2)
            except Exception:
                data = None
            if isinstance(data, dict):
                payload = data.get("data") or {}
                instances = payload.get("instances") or payload.get("items") or []
                matching = [i for i in instances if Path(i.get("projectPath", "")).resolve() == self.project]
                if matching:
                    inst = matching[0]
                    if inst.get("blockedBy") or inst.get("dialogs"):
                        raise ScriptError("Editor 被对话框阻塞，拒绝自动接受：" + json.dumps(self.sanitize(inst.get("blockedBy") or inst.get("dialogs")), ensure_ascii=False))
                    if inst.get("state") == "ready":
                        if expect_pid is not None and int(inst.get("pid") or -1) != int(expect_pid):
                            raise ScriptError(f"实例 PID 不匹配：期望 {expect_pid}，实际 {inst.get('pid')}")
                        return inst
                errs = data.get("errors") or []
                if any(e.get("code") == "STATUS_BLOCKED_BY_DIALOG_SOFTWARE_TERMS" for e in errs if isinstance(e, dict)):
                    raise ScriptError("Editor 被 Unity Editor Software Terms 对话框阻塞；不代为接受条款。")
            time.sleep(1.0)
        raise ScriptError(f"等待 Editor ready 超时（{timeout}s）：{last}")

    def log_tail(self, lines=60):
        try:
            text = self.log_path.read_text(errors="replace").splitlines()
            return self.sanitize_text("\n".join(text[-lines:]))
        except Exception:
            return "(无法读取日志)"

    # ---------- launch / cleanup ----------
    def launch(self):
        rc, matches, out, err = self.pipeline_editors_for_project()
        active = [m for m in matches if m.get("isRunning") and self._pid_exists(int(m.get("pid") or 0))]
        if active:
            raise ScriptError("目标项目已有 Editor 实例在运行，拒绝启动第二个或干扰它：" + json.dumps(self.sanitize([m.get("pid") for m in active])))
        lock = self.project / "Temp" / "UnityLockfile"
        if lock.exists():
            raise ScriptError("检测到 Temp/UnityLockfile 但未发现可达实例；为避免抢占锁，拒绝自动启动/删除锁文件。")
        status = self.command(["editor.status"], timeout=5, parse=False)
        if status[0] == 0:
            raise ScriptError("目标项目已有 Editor 响应 editor.status，拒绝启动第二个。")
        self.log_path.parent.mkdir(parents=True, exist_ok=True)
        launcher = subprocess.Popen(
            [self.editor, "-batchmode", "-projectPath", str(self.project), "-logFile", str(self.log_path)],
            stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, stdin=subprocess.DEVNULL,
            start_new_session=True,
        )
        self.proc = launcher
        self.pid = launcher.pid
        print(f"launched own batchmode Editor pid={self.pid} project={self.project}")
        inst = self.wait_status_ready(expect_pid=self.pid, timeout=240)
        self.check("launch.instance-pid-matches-launched", int(inst.get("pid", -1)) == self.pid, f"pid={self.pid} port={inst.get('port')} batchmode={inst.get('batchmode')}")
        self.check("launch.batchmode-target", inst.get("batchmode") is True, f"batchmode={inst.get('batchmode')}")
        self.save("01-launch.json", {
            "editorPid": self.pid,
            "instance": inst,
            "launchedAt": now(),
            "cliVersion": self.unity_raw(["--version"], timeout=10)[1].strip(),
            "unityVersion": inst.get("version"),
        })
        rc, data, out, err = self.command(["editor.set_auto_tick", "--enabled", "true"], timeout=30)
        self.check("launch.auto-tick-enabled", rc == 0 and isinstance(data, dict) and data.get("enabled") is True, str(data or err))
        rc, data, out, err = self.command(["editor.status"])
        self.check("launch.editor-ready", rc == 0 and isinstance(data, dict) and data.get("status") == "ready", str(data))
        return inst

    def cleanup(self):
        if self.cleanup_done:
            return
        self.cleanup_done = True
        info = {"editorPid": self.pid, "startedAt": now(), "steps": []}
        try:
            if self.probe_file.exists():
                self.probe_file.unlink()
                info["steps"].append("removed leftover compile probe file")
        except Exception as exc:
            info["steps"].append(f"probe cleanup error: {exc}")
        alive = self._pid_alive()
        if self.pid and alive:
            # best-effort stop play and restore auto tick, never touch a PID that is not ours
            try:
                rc, st, _ = self.editor_status()
                if rc == 0 and isinstance(st, dict) and st.get("playMode") == "playing":
                    r = self.command(["editor.playmode.stop"], timeout=30)
                    info["steps"].append(f"stop play rc={r[0]}")
                    time.sleep(0.5)
            except Exception as exc:
                info["steps"].append(f"stop play error: {exc}")
            # Keep auto-tick ON while asking our batchmode Editor to quit: an unfocused Editor with
            # auto-tick OFF can stop ticking before it handles a quit request (observed: `unity close` timeout).
            close_result = None
            try:
                rc, out, err = self.unity_raw(["status", "--project-path", str(self.project), "--format", "json"], timeout=15)
                data = json.loads(out) if out.strip() else {}
                insts = (data.get("data") or {}).get("instances") or []
                matching = [i for i in insts if Path(i.get("projectPath", "")).resolve() == self.project]
                if matching and int(matching[0].get("pid") or -1) == self.pid:
                    qrc, qdata, qout, qerr = self.command(["editor.quit", "--discard", "true"], timeout=20, parse=False)
                    info["steps"].append(f"editor.quit --discard rc={qrc}")
                    close_result = {"method": "pipeline editor.quit --discard", "exitCode": qrc, "stdout": qout.strip()[:1000], "stderr": qerr.strip()[:500]}
                    if qrc != 0:
                        crc, cout, cerr = self.unity_raw(["close", str(self.project), "--timeout", "20", "--discard", "--format", "json"], timeout=35)
                        info["steps"].append(f"fallback unity close rc={crc}")
                        close_result["fallbackClose"] = {"exitCode": crc, "stdout": cout.strip()[:1000], "stderr": cerr.strip()[:500]}
                else:
                    info["steps"].append("status pid mismatch or instance gone; skip quit command")
            except Exception as exc:
                info["steps"].append(f"quit command error: {exc}")
            deadline = time.monotonic() + 12
            while time.monotonic() < deadline and self._pid_alive():
                time.sleep(0.25)
            if self._pid_alive():
                cmdline = self._pid_cmdline()
                if str(self.project) in cmdline:
                    try:
                        os.kill(self.pid, signal.SIGTERM)
                        info["steps"].append("graceful quit did not exit; sent SIGTERM to own verified pid")
                    except Exception as exc:
                        info["steps"].append(f"SIGTERM error: {exc}")
                    time.sleep(1.0)
                else:
                    info["steps"].append("refuse to signal pid: command line does not contain our project path")
            info["closeCommand"] = close_result
        info["pidAliveAfter"] = self._pid_alive() if self.pid else False
        try:
            rc, out, err = self.unity_raw(["status", "--project-path", str(self.project), "--format", "json"], timeout=15)
            data = json.loads(out) if out.strip() else {}
            insts = (data.get("data") or {}).get("instances") or []
            info["instancesAfter"] = [i for i in insts if Path(i.get("projectPath", "")).resolve() == self.project]
        except Exception as exc:
            info["instancesAfter"] = []
            info["statusError"] = str(exc)
        info["cleanupVerified"] = (not info["pidAliveAfter"]) and len(info["instancesAfter"]) == 0
        info["finishedAt"] = now()
        self.close_info = info
        self.save("50-cleanup.json", info)
        if info["cleanupVerified"]:
            self.check("cleanup.editor-closed-and-instance-gone", True, f"pid={self.pid} alive={info['pidAliveAfter']} instances={len(info['instancesAfter'])}")
        else:
            self.check("cleanup.editor-closed-and-instance-gone", False, json.dumps(info, ensure_ascii=False)[:500])

    def _pid_exists(self, pid):
        if not pid:
            return False
        try:
            os.kill(pid, 0)
            return True
        except ProcessLookupError:
            return False
        except PermissionError:
            return True

    def _pid_alive(self):
        if not self.pid:
            return False
        if self.proc is not None and self.proc.poll() is not None:
            return False
        try:
            os.kill(self.pid, 0)
            return True
        except ProcessLookupError:
            return False
        except PermissionError:
            return True

    def _pid_cmdline(self):
        rc, out, err = self._run(["ps", "-p", str(self.pid), "-o", "command="], timeout=5)
        return out.strip()

    # ---------- steps ----------
    def record_packages(self):
        manifest = json.loads((self.project / "Packages" / "manifest.json").read_text(encoding="utf-8"))
        lock = json.loads((self.project / "Packages" / "packages-lock.json").read_text(encoding="utf-8"))
        deps = manifest.get("dependencies") or {}
        locked = lock.get("dependencies") or {}
        packages = {}
        for pkg, expected in EXPECTED_MANIFEST_PACKAGES.items():
            packages[pkg] = {
                "manifest": deps.get(pkg),
                "lockedVersion": (locked.get(pkg) or {}).get("version"),
                "lockedSource": (locked.get(pkg) or {}).get("source"),
                "depth": (locked.get(pkg) or {}).get("depth"),
            }
        ps = (self.project / "ProjectSettings" / "ProjectSettings.asset").read_text(encoding="utf-8")
        active_input = None
        for line in ps.splitlines():
            if line.strip().startswith("activeInputHandler:"):
                active_input = int(line.split(":", 1)[1].strip())
        self.save("00-packages-and-settings.json", {"packages": packages, "activeInputHandler": active_input})
        for pkg, expected in EXPECTED_MANIFEST_PACKAGES.items():
            self.check(f"packages.{pkg}.locked-at-{expected}", packages[pkg]["manifest"] == expected and packages[pkg]["lockedVersion"] == expected, str(packages[pkg]))
        self.check("settings.active-input-handler-both", active_input == 2, f"activeInputHandler={active_input}")

    def compile_error_and_recovery(self):
        rc, data, out, err = self.command(["console.status"])
        self.save("02-initial-console.json", {"exitCode": rc, "status": data})
        self.check("initial-console.no-compile-errors", isinstance(data, dict) and (data.get("groundTruth") or {}).get("compilationFailed") is False and (data.get("groundTruth") or {}).get("consoleErrors") == 0, str((data or {}).get("groundTruth")))

        self.probe_file.parent.mkdir(parents=True, exist_ok=True)
        self.probe_file.write_text(
            "namespace MixiangUnity.EditorTools\n{\n"
            "    public static class EditorControlCompileProbe\n    {\n"
            "        public static int Broken() { int x = \"oops\"; return x; }\n"
            "    }\n}\n",
            encoding="utf-8",
        )
        b_rc, b_out, b_err = self.unity_raw(["recompile", "--project-path", str(self.project), "--timeout", "90", "--format", "json"], timeout=120)
        b_json = None
        try:
            b_json = json.loads(b_out)
        except Exception:
            pass
        b_data = (b_json or {}).get("data") or {}
        errors = b_data.get("errors") or []
        error_codes = [e.get("code") for e in errors if isinstance(e, dict)]
        self.save("10-compile-error.json", {
            "exitCode": b_rc,
            "success": (b_json or {}).get("success"),
            "failed": b_data.get("failed"),
            "compilationFailed": b_data.get("compilationFailed"),
            "summary": b_data.get("summary"),
            "errors": errors,
            "stderr": b_err.strip()[:1000],
        })
        self.check("compile.error-exit-code-nonzero", b_rc == 6, f"exitCode={b_rc}")
        self.check("compile.error-is-cs0029", "CS0029" in error_codes and any(str(e.get("file", "")).endswith("EditorControlCompileProbe.cs") for e in errors if isinstance(e, dict)), f"codes={error_codes} errors={len(errors)}")

        rc, cdata, cout, cerr = self.command(["console.status"])
        gt = (cdata or {}).get("groundTruth") or {}
        self.save("11-console-compile-error.json", {"exitCode": rc, "status": cdata})
        self.check("compile-error.console-ground-truth-failed", gt.get("compilationFailed") is True and (gt.get("consoleErrors") or 0) >= 1, str(gt))

        p_rc, p_data, p_out, p_err = self.command(["editor.playmode.start"], timeout=30)
        rc_st, st, raw = self.editor_status()
        blocked_err = (p_out + "\n" + p_err).strip()
        blocked_first = blocked_err.splitlines()[0] if blocked_err else ""
        self.save("12-play-blocked-by-compile-error.json", {
            "exitCode": p_rc,
            "message": blocked_first[:400],
            "editorStatus": st,
        })
        self.check("compile-error.play-mode-start-rejected", p_rc != 0 and "compile error" in blocked_err.lower(), f"exitCode={p_rc} msg={blocked_err[:180]}")
        self.check("compile-error.editor-still-stopped", isinstance(st, dict) and st.get("playMode") == "stopped", str(st))

        self.probe_file.unlink()
        f_rc, f_out, f_err = self.unity_raw(["recompile", "--project-path", str(self.project), "--timeout", "120", "--format", "json"], timeout=150)
        f_json = None
        try:
            f_json = json.loads(f_out)
        except Exception:
            pass
        f_data = (f_json or {}).get("data") or {}
        self.save("13-compile-recovered.json", {
            "exitCode": f_rc,
            "success": (f_json or {}).get("success"),
            "status": f_data.get("status"),
            "failed": f_data.get("failed"),
            "compilationFailed": f_data.get("compilationFailed"),
            "errors": f_data.get("errors"),
            "summary": f_data.get("summary"),
            "stderr": f_err.strip()[:1000],
        })
        self.check("compile.recovery-exit-zero", f_rc == 0 and f_data.get("failed") is False and not (f_data.get("errors") or []), f"exitCode={f_rc} status={f_data.get('status')} summary={f_data.get('summary')}")
        deadline = time.monotonic() + 30
        st = None
        while time.monotonic() < deadline:
            rc_st, st, raw = self.editor_status()
            if rc_st == 0 and isinstance(st, dict) and st.get("status") == "ready":
                break
            time.sleep(0.5)
        self.check("compile.recovery-editor-ready", isinstance(st, dict) and st.get("status") == "ready", str(st))
        rc, cdata, cout, cerr = self.command(["console.status"])
        gt = (cdata or {}).get("groundTruth") or {}
        self.save("14-console-after-recovery.json", {"exitCode": rc, "status": cdata})
        self.check("compile.recovery-console-clean", gt.get("compilationFailed") is False and gt.get("consoleErrors") == 0, str(gt))
        time.sleep(0.3)

    def capture(self, filename, raw_first=False, width=1500, height=900):
        path = self.shots_dir / filename
        if path.is_symlink() or os.path.lexists(path):
            raise ScriptError(f"capture 拒绝覆盖已有文件或符号链接：{filename}")
        if raw_first:
            warm = self.raw_dir / "warmup.png"
            self.command(["capture.game_view", "--source", "screen", "--width", str(width), "--height", str(height), "--output-path", str(warm)], timeout=45, parse=False)
            time.sleep(0.15)
        # Capture into a unique temp directory outside the repo, verify, then publish without clobbering.
        tmp_dir = Path(tempfile.mkdtemp(prefix="capture-", dir=str(self.raw_dir)))
        tmp_png = tmp_dir / "capture.png"
        try:
            rc, data, out, err = self.command([
                "capture.game_view", "--source", "screen", "--width", str(width), "--height", str(height), "--output-path", str(tmp_png)
            ], timeout=45)
            if rc != 0 or not isinstance(data, dict):
                raise ScriptError(f"capture 失败 rc={rc}: {self.sanitize_text((err or out)[:500])}")
            if not tmp_png.is_file() or tmp_png.is_symlink() or tmp_png.stat().st_size <= 0:
                raise ScriptError("capture 临时输出不存在、为空或为符号链接")
            with open(tmp_png, "rb") as fh:
                if fh.read(8) != PNG_MAGIC:
                    raise ScriptError("capture 输出不是有效 PNG")
            publish_capture_no_clobber(tmp_png, path)
            final_size = path.stat().st_size
            info = {
                "file": str(path.relative_to(self.out_dir)),
                "bytes": final_size,
                "width": data.get("width"),
                "height": data.get("height"),
                "source": data.get("source"),
                "gameViewWidth": data.get("gameViewWidth"),
                "gameViewHeight": data.get("gameViewHeight"),
            }
        finally:
            shutil.rmtree(tmp_dir, ignore_errors=True)
        self.save(f"capture-{filename}.json", info)
        self.check(f"capture.{filename}.file-written", path.exists() and not path.is_symlink() and path.stat().st_size == final_size and final_size > 20000, str(info))
        self.check(f"capture.{filename}.game-view-{width}x{height}", data.get("gameViewWidth") == width and data.get("gameViewHeight") == height, f"gameView={data.get('gameViewWidth')}x{data.get('gameViewHeight')}")
        self.screenshots.append(str(path.relative_to(self.out_dir)))
        return info

    def simulate_key(self, key):
        rc, data, out, err = self.command(["runtime.simulate_key", "--key", key, "--action", "press"], timeout=30)
        if rc != 0:
            raise ScriptError(f"simulate_key {key} 失败 rc={rc}: {self.sanitize_text((err or out)[:400])}")
        return {"request": {"key": key, "action": "press"}, "response": data, "stderr": err.strip()[:300]}

    def simulate_pointer(self, x, y):
        rc, data, out, err = self.command(["runtime.simulate_pointer", "--x", str(int(round(x))), "--y", str(int(round(y))), "--action", "click"], timeout=30)
        if rc != 0:
            raise ScriptError(f"simulate_pointer ({x},{y}) 失败 rc={rc}: {self.sanitize_text((err or out)[:400])}")
        return {"request": {"x": int(round(x)), "y": int(round(y)), "action": "click"}, "response": data, "stderr": err.strip()[:300]}

    def engine_target(self, targets, engine_id):
        for item in targets.get("engineTargets") or []:
            if item.get("id") == engine_id:
                return item
        raise ScriptError(f"PointerTargets 未找到 engine target {engine_id}")

    def ui_button(self, targets, button_id):
        for item in targets.get("uiButtons") or []:
            if item.get("id") == button_id:
                return item
        raise ScriptError(f"PointerTargets 未找到 UI 按钮 {button_id}；当前={[b.get('id') for b in targets.get('uiButtons') or []]}")

    def click_ui(self, button_id):
        targets = self.targets()
        btn = self.ui_button(targets, button_id)
        x = btn["x"] + btn["width"] / 2.0
        y = btn["y"] + btn["height"] / 2.0
        return self.simulate_pointer(x, y)

    def wait_settled(self, seconds=1.6):
        time.sleep(seconds)

    def cup(self, state, cup_id):
        for c in state.get("cups") or []:
            if c.get("id") == cup_id:
                return c
        raise ScriptError(f"state 缺少 {cup_id}")

    def seat(self, state, seat_id):
        for s in state.get("seats") or []:
            if s.get("id") == seat_id:
                return s
        raise ScriptError(f"state 缺少 {seat_id}")

    # ---------- 多尺寸 UI 回归辅助 ----------
    DEBUG_TEXT_RE = re.compile(r"(snap\.\d|cup\.\d|seat\.\d|bell\.\d|guest\.\d|branch:|\bURP\b|NoRaiseRecord|EmptySeatNoLegalLeave|Fulfillment|operator\.player|\b[0-9a-f]{12}\b)")

    def check_clean_ui_text(self, tag, label, text):
        text = text or ""
        self.check(tag + label + ".no-english-debug", bool(text) and not self.DEBUG_TEXT_RE.search(text), f"text={text!r}")

    def hit_test(self, lx, ly):
        return self.eval_json(f"return MixiangUnity.EditorTools.MixiangControlTools.UiHitTestJson({float(lx):.2f}f, {float(ly):.2f}f);")

    def prepare_size(self, tag, width, height):
        scene = self.eval_json("return MixiangUnity.EditorTools.MixiangControlTools.OpenBaselineScene();")
        self.check(tag + "scene.baseline-opened", isinstance(scene, dict) and scene.get("ok") is True and scene.get("scenePath") == "Assets/Scenes/SixthSeat.unity", str(scene))
        view = self.eval_json(f"return await MixiangUnity.EditorTools.MixiangControlTools.PrepareControlViewSizeAsync({int(width)}, {int(height)});")
        self.save(f"21-prepare-game-view-{width}x{height}.json", view)
        self.check(tag + f"view.prepared-{width}x{height}", isinstance(view, dict) and view.get("ok") is True and view.get("gameViewWidth") == width and view.get("gameViewHeight") == height, str(view))

    def start_play(self, tag):
        rc, data, out, err = self.command(["editor.playmode.start"], timeout=45)
        self.check(tag + "play.start-command-ok", rc == 0, f"rc={rc} err={err[:200]}")
        deadline = time.monotonic() + 30
        st = None
        while time.monotonic() < deadline:
            rc_st, st, raw = self.editor_status()
            if rc_st == 0 and isinstance(st, dict) and st.get("playMode") == "playing":
                break
            time.sleep(0.3)
        self.check(tag + "play.editor-playing", isinstance(st, dict) and st.get("playMode") == "playing", str(st))
        rc_rt, rt, rout, rerr = self.command(["runtime.status"], timeout=30)
        self.check(tag + "play.runtime-is-playing-sixthseat", rc_rt == 0 and isinstance(rt, dict) and rt.get("IsPlaying") is True and rt.get("LoadedLevelName") == "SixthSeat", str({k: (rt or {}).get(k) for k in ["IsPlaying", "IsFocused", "RunInBackground", "LoadedLevelName", "FrameCount", "TimeScale"]}))
        self.save(f"22-play-start-{tag.rstrip('.')}.json", {"editorStatus": st, "runtimeStatus": rt})
        time.sleep(0.6)

    def stop_play(self, tag):
        rc, data, out, err = self.command(["editor.playmode.stop"], timeout=30)
        deadline = time.monotonic() + 25
        st = None
        while time.monotonic() < deadline:
            rc_st, st, raw = self.editor_status()
            if rc_st == 0 and isinstance(st, dict) and st.get("playMode") == "stopped":
                break
            time.sleep(0.3)
        self.save(f"41-play-stop-{tag.rstrip('.')}.json", {"exitCode": rc, "editorStatus": st})
        self.check(tag + "play.stop-returns-stopped", rc == 0 and isinstance(st, dict) and st.get("playMode") == "stopped", str(st))

    @staticmethod
    def rect_overlap(a, b):
        if not a or not b:
            return 0.0
        w = min(a["x"] + a["width"], b["x"] + b["width"]) - max(a["x"], b["x"])
        h = min(a["y"] + a["height"], b["y"] + b["height"]) - max(a["y"], b["y"])
        return max(0.0, w) * max(0.0, h)

    def visible_controls(self, state):
        return list(state.get("visibleUiControls") or [])

    def console_checks(self, tag, width, height, suffix=""):
        rc, cs, cout, cerr = self.command(["console.status"], timeout=30)
        rc_e, ce, cout_e, cerr_e = self.command(["console.get", "--tail", "30", "--level", "error"], timeout=30)
        rc_w, cw, cout_w, cerr_w = self.command(["console.get", "--tail", "30", "--level", "warn"], timeout=30)
        console = {
            "status": cs,
            "errors": {"counts": (ce or {}).get("counts"), "groundTruth": (ce or {}).get("groundTruth"), "entries": [{"level": e.get("level"), "message": str(e.get("message", ""))[:500]} for e in ((ce or {}).get("entries") or [])]},
            "warnings": {"counts": (cw or {}).get("counts"), "entriesCount": len((cw or {}).get("entries") or [])},
        }
        self.save(f"40-console-during-play-{width}x{height}{suffix}.json", console)
        error_entries = (ce or {}).get("entries") or []
        gt = (ce or {}).get("groundTruth") or {}
        self.check(tag + "console.no-play-errors", rc == 0 and rc_e == 0 and (cs or {}).get("counts", {}).get("error") == 0 and gt.get("consoleErrors") == 0 and len(error_entries) == 0 and gt.get("compilationFailed") is False, f"counts={(cs or {}).get('counts')} gt={gt}")

    def verify_cups_both_cameras(self, tag, width, height, shot):
        """三尺寸 × 双机位 × 六杯：真实指针点 3D 杯 → 真实指针点操作坞“注视选中”→“移开视线”。"""
        state = None
        for cam in ("Hero", "Survey"):
            click = self.click_ui(f"camera.{cam}")
            time.sleep(0.4)
            state = self.state()
            self.check(tag + f"cups.camera-{cam.lower()}-ui-button", state.get("activeCamera") == cam and state.get("uiLastAction") == f"camera:{cam}", f"active={state.get('activeCamera')} last={state.get('uiLastAction')}")
            targets = self.targets()
            self.check(tag + f"cups.{cam.lower()}.pointer-targets-size", targets.get("screenWidth") == width and targets.get("screenHeight") == height, f"targets={targets.get('screenWidth')}x{targets.get('screenHeight')}")
            for cup_id in CUP_IDS:
                target = self.engine_target(targets, cup_id)
                click_cup = self.simulate_pointer(target["x"], target["y"])
                time.sleep(0.36)
                state = self.state()
                self.check(tag + f"cups.{cam.lower()}.{cup_id}.canvas-click-select",
                           state.get("selectedId") == cup_id and state.get("uiLastAction") == f"canvas:{cup_id}" and state.get("lastPickStatus") == "pick",
                           f"click={click_cup['request']} state={{selected={state.get('selectedId')} last={state.get('uiLastAction')} pick={state.get('lastPickStatus')} target={state.get('lastPickTarget')}}}")
                focus_before = state.get("focusSubmitCount", 0)
                self.click_ui("focus")
                time.sleep(0.26)
                state = self.state()
                self.check(tag + f"cups.{cam.lower()}.{cup_id}.focus-button",
                           state.get("focusId") == cup_id and state.get("uiLastAction") == "focus" and state.get("focusSubmitCount", 0) > focus_before and state.get("completion") == 0,
                           f"focusId={state.get('focusId')} last={state.get('uiLastAction')} focusSubmit={state.get('focusSubmitCount')} completion={state.get('completion')}")
                if cam == "Hero" and cup_id == "cup.06":
                    self.capture(shot("02-focus-cup06.png"), width=width, height=height)
                clear_before = state.get("focusSubmitCount", 0)
                self.click_ui("clearFocus")
                time.sleep(0.26)
                state = self.state()
                self.check(tag + f"cups.{cam.lower()}.{cup_id}.clear-focus-button",
                           not state.get("focusId") and state.get("uiLastAction") == "clearFocus" and state.get("focusSubmitCount", 0) > clear_before and state.get("completion") == 0,
                           f"focusId={state.get('focusId')!r} last={state.get('uiLastAction')} completion={state.get('completion')}")
            self.save(f"25-cups-{cam.lower()}-{width}x{height}.json", state)
        return state

    def size_flow(self, width, height):
        tag = f"{width}x{height}."
        def shot(name):
            return name if (width, height) == (1500, 900) else f"{width}x{height}-{name}"

        self.prepare_size(tag, width, height)
        self.start_play(tag)

        # 0) 初态：默认收起两个开发面板，只有顶栏目标进度 + 操作坞 + 中文提示。
        s0 = self.state()
        self.save(f"23-state-s0-{width}x{height}.json", s0)
        self.save(f"24-targets-s0-{width}x{height}.json", self.targets())
        self.check(tag + "s0.real-engine-initial", s0.get("ok") is True and s0.get("isPlaying") is True and s0.get("snapshotId") == "snap.0000" and s0.get("round") == 0 and s0.get("completion") == 0 and s0.get("anomalyOn") is False,
                   str({k: s0.get(k) for k in ["snapshotId", "round", "completion", "resultHash"]}))
        self.check(tag + "s0.cup06-on-saucer", abs(self.cup(s0, "cup.06").get("lift", 9)) < 0.01 and all(not c.get("raised") for c in s0.get("cups") or []), f"cup06.lift={self.cup(s0, 'cup.06').get('lift')}")
        self.check(tag + "ui.default-panels-collapsed", s0.get("rulesExpanded") is False and s0.get("diagnosticsExpanded") is False and s0.get("leftPanelVisible") is False and s0.get("rightPanelVisible") is False
                   and s0["leftPanelHit"]["width"] == 0 and s0["rightPanelHit"]["width"] == 0,
                   f"rules={s0.get('rulesExpanded')} diag={s0.get('diagnosticsExpanded')} left={s0.get('leftPanelHit')} right={s0.get('rightPanelHit')}")
        expected_logical_w = width / max(0.5, height / 900.0)
        expected_logical_h = height / max(0.5, height / 900.0)
        self.check(tag + "ui.logical-metrics", abs(s0.get("logicalWidth", 0) - expected_logical_w) < 1.5 and abs(s0.get("logicalHeight", 0) - expected_logical_h) < 1.5,
                   f"logical={s0.get('logicalWidth')}x{s0.get('logicalHeight')} scale={s0.get('uiScale')} expectedW={expected_logical_w:.1f}")
        self.check(tag + "ui.top-goal-summary", s0.get("uiGoalSummary") == "目标：让六席全部举杯 · 进度 0/6", f"summary={s0.get('uiGoalSummary')!r}")
        self.check_clean_ui_text(tag, "ui.hint-s0", s0.get("uiHintText"))
        visible = self.visible_controls(s0)
        core = ["camera.Hero", "camera.Survey", "focus", "clearFocus", "undo", "restart", "toggle.rules", "toggle.diagnostics"]
        self.check(tag + "ui.collapsed-shows-core-entries", all(k in visible for k in core) and not any(k.startswith("slot") for k in visible) and not any(k.startswith("cup.") for k in visible),
                   f"visible={sorted(visible)}")
        dock = s0["dockHit"]
        self.check(tag + "ui.dock-visible-and-centered", dock["width"] > 600 and dock["height"] > 30 and dock["y"] + dock["height"] < s0["bottomBarHit"]["y"] + 0.5 and abs((dock["x"] + dock["width"] / 2.0) - expected_logical_w / 2.0) < 2.0,
                   f"dock={dock} bottom={s0['bottomBarHit']} logicalW={expected_logical_w:.1f}")
        self.capture(shot("01-s0-initial.png"), raw_first=True, width=width, height=height)

        # 0b) 透明区域不吞点击：收起时原左右面板列、舞台中央均放行；顶栏/底栏/操作坞拦截。
        hit_checks = [
            ("former-left-column", expected_logical_w * 0.08, 380.0, False),
            ("former-right-column", expected_logical_w * 0.92, 380.0, False),
            ("stage-center", expected_logical_w * 0.5, 460.0, False),
            ("under-topbar-gap", expected_logical_w * 0.5, 62.0, False),
            ("topbar", expected_logical_w * 0.5, 20.0, True),
            ("bottombar", expected_logical_w * 0.5, expected_logical_h - 12.0, True),
            ("dock-center", dock["x"] + dock["width"] / 2.0, dock["y"] + dock["height"] / 2.0, True),
        ]
        hit_results = {}
        for name, lx, ly, expected in hit_checks:
            res = self.hit_test(lx, ly)
            hit_results[name] = res
            self.check(tag + f"ui.hit-collapsed.{name}", res.get("ok") is True and res.get("overUi") is expected, f"logical=({lx:.1f},{ly:.1f}) expected={expected} got={res}")
        self.save(f"20b-hit-collapsed-{width}x{height}.json", hit_results)

        # 1) 双机位六杯：真实指针点击 3D 杯 + 真实指针点击操作坞“注视/移开视线”。
        state = self.verify_cups_both_cameras(tag, width, height, shot)

        # 2) 回主视角，真实指针点操作坞“重开”回 S0 基线。
        self.click_ui("camera.Hero")
        time.sleep(0.35)
        state = self.state()
        self.check(tag + "restart.prep-camera-hero", state.get("activeCamera") == "Hero", f"active={state.get('activeCamera')}")
        restart_before = state.get("restartCount", 0)
        self.click_ui("restart")
        time.sleep(0.35)
        state = self.state()
        self.check(tag + "restart.dock-button-s0-baseline",
                   state.get("snapshotId") == "snap.0000" and state.get("selectedId") == "" and state.get("restartCount") == restart_before + 1 and state.get("timelineCount") == 1
                   and state.get("slots")[0].get("present") is True and all(not s.get("present") for s in state.get("slots")[1:]) and state.get("uiLastAction") == "restart",
                   str({k: state.get(k) for k in ["snapshotId", "selectedId", "restartCount", "timelineCount", "uiLastAction"]}))
        self.check(tag + "restart.focus-and-selection-cleared", not state.get("focusId") and state.get("uiGoalSummary") == "目标：让六席全部举杯 · 进度 0/6", f"focus={state.get('focusId')!r} goal={state.get('uiGoalSummary')!r}")

        # 3) 主视角真实指针点玻璃钟 → 基线 5/6 悬空异常；操作坞“撤销”回 S0；操作坞“重开”恢复基线。
        targets = self.targets()
        bell_target = self.engine_target(targets, "bell.01")
        bell_click = self.simulate_pointer(bell_target["x"], bell_target["y"])
        time.sleep(0.35)
        bell_state = self.state()
        self.wait_settled(1.6)
        bell_settled = self.state()
        self.save(f"27-bell-5of6-input-{width}x{height}.json", {"engineTarget": bell_target, "click": bell_click})
        self.save(f"27-state-bell-5of6-{width}x{height}.json", bell_settled)
        self.check(tag + "bell-baseline.pointer-click-5of6",
                   bell_state.get("round") == 1 and bell_state.get("completion") == 5 and bell_state.get("uiLastAction") == "canvas:bell.01" and bell_state.get("uiRingAccepted") == 1
                   and bell_state.get("raiseEvents") == CUP_IDS[:5] and bell_state.get("raiseRecords") == 5,
                   str({k: bell_state.get(k) for k in ["snapshotId", "round", "completion", "uiLastAction", "raiseEvents", "raiseRecords"]}))
        self.check(tag + "bell-baseline.settled-animation-and-anomaly",
                   bell_settled.get("anomalyOn") is True and all(abs(self.cup(bell_settled, c)["lift"] - 0.385) < 0.02 for c in CUP_IDS[:5])
                   and 0.28 < self.cup(bell_settled, "cup.06")["lift"] < 0.40 and self.cup(bell_settled, "cup.06")["raised"] is False
                   and self.cup(bell_settled, "cup.06")["owner"] == "" and self.seat(bell_settled, "seat.06")["reason"] == "EmptySeatNoLegalLeave",
                   f"lifts={[round(self.cup(bell_settled, c)['lift'], 3) for c in CUP_IDS]} anomaly={bell_settled.get('anomalyOn')} seat06={self.seat(bell_settled, 'seat.06')}")
        self.check(tag + "ui.goal-summary-5of6", bell_settled.get("uiGoalSummary") == "目标：让六席全部举杯 · 进度 5/6", f"summary={bell_settled.get('uiGoalSummary')!r}")
        self.capture(shot("03-bell-5of6-anomaly.png"), width=width, height=height)

        undo_before = bell_settled.get("undoCount", 0)
        self.click_ui("undo")
        time.sleep(0.55)
        undo_state = self.state()
        self.save(f"28-state-undo-s0-{width}x{height}.json", undo_state)
        self.check(tag + "undo-baseline.dock-button-returns-s0",
                   undo_state.get("snapshotId") == "snap.0000" and undo_state.get("round") == 0 and undo_state.get("completion") == 0 and undo_state.get("undoCount") == undo_before + 1
                   and undo_state.get("anomalyOn") is False and abs(self.cup(undo_state, "cup.06")["lift"]) < 0.01 and all(not c.get("raised") for c in undo_state.get("cups") or []) and undo_state.get("uiLastAction") == "undo",
                   str({k: undo_state.get(k) for k in ["snapshotId", "round", "completion", "undoCount", "anomalyOn", "uiLastAction"]}))
        self.check(tag + "undo-baseline.slots-reloaded-empty-per-engine", all(not s.get("present") for s in undo_state.get("slots") or []), str([s.get("present") for s in undo_state.get("slots") or []]))
        self.check_clean_ui_text(tag, "ui.hint-after-undo", undo_state.get("uiHintText"))
        self.capture(shot("04-undo-baseline-s0.png"), width=width, height=height)

        restart_before = undo_state.get("restartCount", 0)
        self.click_ui("restart")
        time.sleep(0.4)
        ready_state = self.state()
        self.save(f"29-restart-ready-combo-{width}x{height}.json", ready_state)
        self.check(tag + "restart.baseline-restored",
                   ready_state.get("snapshotId") == "snap.0000" and ready_state.get("restartCount") == restart_before + 1 and ready_state.get("slots")[0].get("present") is True and all(not s.get("present") for s in ready_state.get("slots")[1:]),
                   str({k: ready_state.get(k) for k in ["snapshotId", "restartCount", "completion"]}))

        # 4) 展开/折叠：规则编辑面板按需展开，只拦截实际面板；收起后恢复放行。
        former_right = (expected_logical_w * 0.92, 380.0)
        former_left = (expected_logical_w * 0.08, 380.0)

        self.click_ui("toggle.rules")
        time.sleep(0.4)
        rules_open = self.state()
        self.save(f"50-rules-expanded-s0-{width}x{height}.json", rules_open)
        pr = rules_open["rightPanelHit"]
        visible = self.visible_controls(rules_open)
        slot_required = ["rules.close", "toggle.rules", "slot1.clear", "slot2.add", "slot3.add", "slot4.add"] + [f"slot1.{f}.right" for f in FIELD_ORDER]
        self.check(tag + "ui.rules-expand-shows-four-slots",
                   rules_open.get("rulesExpanded") is True and rules_open.get("diagnosticsExpanded") is False and rules_open.get("rightPanelVisible") is True and rules_open.get("leftPanelVisible") is False
                   and all(k in visible for k in slot_required) and not any(k.startswith("cup.") for k in visible),
                   f"visible={sorted(visible)}")
        self.check(tag + "ui.rules-panel-in-bounds-and-above-dock",
                   pr["width"] > 200 and pr["height"] > 150 and pr["x"] >= 0 and pr["x"] + pr["width"] <= expected_logical_w + 0.5 and pr["y"] >= 56 and pr["y"] + pr["height"] <= rules_open["bottomBarHit"]["y"] + 0.5
                   and self.rect_overlap(pr, rules_open["dockHit"]) == 0.0 and self.rect_overlap(pr, rules_open["topBarHit"]) == 0.0,
                   f"panel={pr} dock={rules_open['dockHit']} logicalW={expected_logical_w:.1f}")
        inside = self.hit_test(pr["x"] + 14.0, pr["y"] + 14.0)
        below_y = pr["y"] + pr["height"] + 18.0
        below = self.hit_test(pr["x"] + 20.0, below_y)
        self.check(tag + "ui.rules-expanded-hit-inside", inside.get("overUi") is True and inside.get("rulesExpanded") is True, str(inside))
        self.check(tag + "ui.rules-expanded-transparent-below-passes",
                   below_y < rules_open["dockHit"]["y"] and below_y > pr["y"] + pr["height"] and below.get("overUi") is False,
                   f"below=({pr['x'] + 20.0:.1f},{below_y:.1f}) result={below} panelBottom={pr['y'] + pr['height']:.1f} dockY={rules_open['dockHit']['y']}")
        self.capture(shot("04b-rules-s0-expanded.png"), width=width, height=height)

        self.click_ui("rules.close")
        time.sleep(0.35)
        rules_closed = self.state()
        visible = self.visible_controls(rules_closed)
        self.check(tag + "ui.rules-close-restores-collapsed",
                   rules_closed.get("rulesExpanded") is False and rules_closed.get("rightPanelVisible") is False and rules_closed["rightPanelHit"]["width"] == 0
                   and not any(k.startswith("slot") or k == "rules.close" for k in visible) and all(k in visible for k in core),
                   f"visible={sorted(visible)} right={rules_closed['rightPanelHit']}")
        closed_hit = self.hit_test(*former_right)
        self.check(tag + "ui.rules-closed-former-column-passes", closed_hit.get("overUi") is False, str(closed_hit))

        self.click_ui("toggle.diagnostics")
        time.sleep(0.4)
        diag_open = self.state()
        self.save(f"51-diagnostics-expanded-s0-{width}x{height}.json", diag_open)
        pl = diag_open["leftPanelHit"]
        visible = self.visible_controls(diag_open)
        diag_required = ["diagnostics.close", "toggle.diagnostics", "retain", "clearEvidence"] + CUP_IDS
        self.check(tag + "ui.diagnostics-expand-shows-chinese-tools",
                   diag_open.get("diagnosticsExpanded") is True and diag_open.get("rulesExpanded") is False and diag_open.get("leftPanelVisible") is True and diag_open.get("rightPanelVisible") is False
                   and all(k in visible for k in diag_required) and not any(k.startswith("slot") for k in visible),
                   f"visible={sorted(visible)}")
        self.check(tag + "ui.diagnostics-panel-in-bounds-and-above-dock",
                   pl["width"] > 200 and pl["height"] > 150 and pl["x"] >= 0 and pl["x"] + pl["width"] <= expected_logical_w + 0.5 and pl["y"] >= 56 and pl["y"] + pl["height"] <= diag_open["bottomBarHit"]["y"] + 0.5
                   and self.rect_overlap(pl, diag_open["dockHit"]) == 0.0 and self.rect_overlap(pl, diag_open["topBarHit"]) == 0.0,
                   f"panel={pl} dock={diag_open['dockHit']} logicalW={expected_logical_w:.1f}")
        inside = self.hit_test(pl["x"] + 14.0, pl["y"] + 14.0)
        below_y = pl["y"] + pl["height"] + 18.0
        below = self.hit_test(pl["x"] + 20.0, below_y)
        self.check(tag + "ui.diagnostics-expanded-hit-inside", inside.get("overUi") is True and inside.get("diagnosticsExpanded") is True, str(inside))
        self.check(tag + "ui.diagnostics-expanded-transparent-below-passes",
                   below_y < diag_open["dockHit"]["y"] and below_y > pl["y"] + pl["height"] and below.get("overUi") is False,
                   f"below=({pl['x'] + 20.0:.1f},{below_y:.1f}) result={below} panelBottom={pl['y'] + pl['height']:.1f} dockY={diag_open['dockHit']['y']}")
        self.check_clean_ui_text(tag, "ui.hint-diagnostics-open", diag_open.get("uiHintText"))
        self.capture(shot("04c-diagnostics-s0-expanded.png"), width=width, height=height)

        # 诊断面板里的六杯列表按钮用真实指针点击选中，再点操作坞注视/移开。
        self.click_ui("cup.02")
        time.sleep(0.28)
        list_state = self.state()
        self.check(tag + "ui.diagnostics-cup-list-button-selects",
                   list_state.get("selectedId") == "cup.02" and list_state.get("uiLastAction") == "select:cup.02" and list_state.get("diagnosticsExpanded") is True,
                   f"selected={list_state.get('selectedId')} last={list_state.get('uiLastAction')} diag={list_state.get('diagnosticsExpanded')}")
        self.click_ui("focus")
        time.sleep(0.28)
        focus_state = self.state()
        self.check(tag + "ui.dock-focus-after-list-select", focus_state.get("focusId") == "cup.02" and focus_state.get("uiLastAction") == "focus", f"focusId={focus_state.get('focusId')} last={focus_state.get('uiLastAction')}")
        self.click_ui("clearFocus")
        time.sleep(0.28)
        self.click_ui("diagnostics.close")
        time.sleep(0.35)
        diag_closed = self.state()
        visible = self.visible_controls(diag_closed)
        self.check(tag + "ui.diagnostics-close-restores-collapsed",
                   diag_closed.get("diagnosticsExpanded") is False and diag_closed.get("leftPanelVisible") is False and diag_closed["leftPanelHit"]["width"] == 0
                   and not any(k.startswith("cup.") or k in ("diagnostics.close", "retain", "clearEvidence") for k in visible) and all(k in visible for k in core),
                   f"visible={sorted(visible)} left={diag_closed['leftPanelHit']}")
        self.check(tag + "ui.diagnostics-closed-former-column-passes", self.hit_test(*former_left).get("overUi") is False, str(self.hit_test(*former_left)))

        self.click_ui("restart")
        time.sleep(0.35)
        state = self.state()
        self.check(tag + "restart.after-diagnostics-s0", state.get("snapshotId") == "snap.0000" and state.get("selectedId") == "" and not state.get("focusId") and state.get("slots")[0].get("present") is True and all(not s.get("present") for s in state.get("slots")[1:]), f"snap={state.get('snapshotId')} sel={state.get('selectedId')} focus={state.get('focusId')!r}")

        # 5) 展开规则四槽，用真实指针点击按钮拼出组合 A（槽 2/3/4 添加 + 逐字段 ◀ ▶）。
        self.click_ui("toggle.rules")
        time.sleep(0.4)
        state = self.state()
        self.check(tag + "combo-a.rules-expanded", state.get("rulesExpanded") is True and state.get("rightPanelVisible") is True, f"rules={state.get('rulesExpanded')} visible={state.get('rightPanelVisible')}")
        click_log = []
        for slot in (2, 3, 4):
            add = self.click_ui(f"slot{slot}.add")
            click_log.append({"button": f"slot{slot}.add", **add})
            time.sleep(0.24)
            state = self.state()
            self.check(tag + f"combo-a.slot{slot}-added", state["slots"][slot - 1]["present"] is True, str(state["slots"][slot - 1]))
            for field in FIELD_ORDER:
                target = COMBO_A_FIELDS[slot][field]
                guard = 0
                while state["slots"][slot - 1][field.lower()] != target and guard < 8:
                    button_id = f"slot{slot}.{field}.right"
                    click = self.click_ui(button_id)
                    click_log.append({"button": button_id, **click})
                    time.sleep(0.15)
                    state = self.state()
                    guard += 1
                self.check(tag + f"combo-a.slot{slot}.{field}-set", state["slots"][slot - 1][field.lower()] == target, f"value={state['slots'][slot-1][field.lower()]} target={target} clicks={guard}")
        self.save(f"30-combo-a-ui-clicks-{width}x{height}.json", {"clickCount": len(click_log), "clicks": click_log})
        self.save(f"31-state-combo-a-ready-{width}x{height}.json", state)
        self.check(tag + "combo-a.four-slots-valid-draft",
                   all(s.get("present") for s in state["slots"]) and state.get("draftValid") is True and state.get("draftIssueCount") == 0 and all(s.get("dirty") for s in state["slots"]),
                   f"draftValid={state.get('draftValid')} labels={[s.get('label') for s in state['slots']]}")
        self.check(tag + "combo-a.ui-field-clicks-counted", state.get("uiFieldClicks", 0) >= 19 and state.get("uiButtonClicks", 0) >= 3, f"uiButtonClicks={state.get('uiButtonClicks')} uiFieldClicks={state.get('uiFieldClicks')} last={state.get('uiLastAction')}")

        # 四槽填满后，所有 slot 控件仍应位于展开面板内且不被底部操作坞/底栏遮挡（三尺寸可达性）。
        pr = state["rightPanelHit"]
        scale = state["uiScale"]
        targets = self.targets()
        slot_buttons = [b for b in targets.get("uiButtons") or [] if b["id"].startswith("slot") or b["id"] == "rules.close"]
        inside_panel = 0
        under_dock = 0
        for b in slot_buttons:
            lx = (b["x"] + b["width"] / 2.0) / scale
            ly = state["logicalHeight"] - (b["y"] + b["height"] / 2.0) / scale
            if pr["x"] - 1 <= lx <= pr["x"] + pr["width"] + 1 and pr["y"] - 1 <= ly <= pr["y"] + pr["height"] + 1:
                inside_panel += 1
            pt = {"x": lx, "y": ly, "width": 0.0, "height": 0.0}
            if state["dockHit"]["x"] <= lx <= state["dockHit"]["x"] + state["dockHit"]["width"] and state["dockHit"]["y"] <= ly <= state["dockHit"]["y"] + state["dockHit"]["height"]:
                under_dock += 1
        self.check(tag + "combo-a.all-slot-controls-reachable-not-under-dock",
                   len(slot_buttons) >= 40 and inside_panel == len(slot_buttons) and under_dock == 0 and self.rect_overlap(pr, state["dockHit"]) == 0.0,
                   f"slotButtons={len(slot_buttons)} insidePanel={inside_panel} underDock={under_dock} panel={pr} dock={state['dockHit']}")
        self.capture(shot("05-combo-a-four-slots.png"), width=width, height=height)

        # 收起规则编辑，回到清爽画面继续敲钟。
        self.click_ui("toggle.rules")
        time.sleep(0.35)
        collapsed = self.state()
        self.check(tag + "combo-a.rules-collapsed-for-play", collapsed.get("rulesExpanded") is False and collapsed.get("rightPanelVisible") is False and collapsed["rightPanelHit"]["width"] == 0 and not any(k.startswith("slot") for k in self.visible_controls(collapsed)), f"visible={sorted(self.visible_controls(collapsed))}")

        # 6) 组合 A 首响 → 5/6；再响 → 6/6（真实指针点 3D 玻璃钟）。
        targets = self.targets()
        bell1 = self.engine_target(targets, "bell.01")
        bell_click1 = self.simulate_pointer(bell1["x"], bell1["y"])
        time.sleep(0.4)
        first = self.state()
        self.wait_settled(1.6)
        first_settled = self.state()
        self.save(f"32-combo-a-first-input-{width}x{height}.json", bell_click1)
        self.save(f"32-state-combo-a-5of6-{width}x{height}.json", first_settled)
        seat06_first = self.seat(first, "seat.06")
        self.check(tag + "combo-a.first-ring-5of6",
                   first.get("round") == 1 and first.get("completion") == 5 and first.get("parentId") == "snap.0000" and first.get("uiLastAction") == "canvas:bell.01" and first.get("uiRingAccepted") == 2
                   and first.get("raiseRecords") == 5 and len(first.get("raiseEvents") or []) == 5 and "cup.06" not in (first.get("raiseEvents") or []),
                   str({k: first.get(k) for k in ["snapshotId", "parentId", "round", "completion", "uiLastAction", "raiseEvents", "raiseRecords"]}))
        self.check(tag + "combo-a.first-ring-rule-facts",
                   "Guest" in (seat06_first.get("identities") or "").split(",") and seat06_first.get("occupant") == "seat.06" and self.cup(first, "cup.06")["owner"] == "seat.06"
                   and self.cup(first, "cup.06")["raised"] is False and self.cup(first, "cup.06")["anomaly"] is False,
                   f"seat06={seat06_first} cup06={self.cup(first, 'cup.06')}")
        self.check(tag + "combo-a.first-ring-visual-settle",
                   first_settled.get("anomalyOn") is False and all(abs(self.cup(first_settled, c)["lift"] - 0.385) < 0.02 for c in CUP_IDS[:5]) and abs(self.cup(first_settled, "cup.06")["lift"]) < 0.02,
                   f"lifts={[round(self.cup(first_settled, c)['lift'], 3) for c in CUP_IDS]} anomaly={first_settled.get('anomalyOn')}")
        self.check(tag + "ui.goal-summary-combo-5of6", first_settled.get("uiGoalSummary") == "目标：让六席全部举杯 · 进度 5/6", f"summary={first_settled.get('uiGoalSummary')!r}")
        self.capture(shot("06-combo-a-first-5of6.png"), width=width, height=height)
        first_snap = first.get("snapshotId")

        time.sleep(0.55)
        targets = self.targets()
        bell2_target = self.engine_target(targets, "bell.01")
        bell_click2 = self.simulate_pointer(bell2_target["x"], bell2_target["y"])
        time.sleep(0.4)
        second = self.state()
        self.wait_settled(1.6)
        second_settled = self.state()
        self.save(f"33-combo-a-second-input-{width}x{height}.json", bell_click2)
        self.save(f"33-state-combo-a-6of6-{width}x{height}.json", second_settled)
        seat06_second = self.seat(second, "seat.06")
        self.check(tag + "combo-a.second-ring-6of6",
                   second.get("round") == 2 and second.get("completion") == 6 and second.get("parentId") == first_snap and second.get("uiRingAccepted") == 3
                   and len(second.get("raiseEvents") or []) == 6 and "cup.06" in (second.get("raiseEvents") or []) and all(c.get("raised") for c in second.get("cups") or []),
                   str({k: second.get(k) for k in ["snapshotId", "parentId", "round", "completion", "raiseEvents", "raiseRecords"]}))
        self.check(tag + "combo-a.second-ring-seat06-fulfillment", seat06_second.get("resolved") is True and seat06_second.get("via") == "Fulfillment", str(seat06_second))
        self.check(tag + "combo-a.second-ring-settled-cup06-raised",
                   second_settled.get("anomalyOn") is False and abs(self.cup(second_settled, "cup.06")["lift"] - 0.385) < 0.02 and all(abs(self.cup(second_settled, c)["lift"] - 0.385) < 0.02 for c in CUP_IDS),
                   f"lifts={[round(self.cup(second_settled, c)['lift'], 3) for c in CUP_IDS]}")
        self.check(tag + "combo-a.result-hash-changed", second.get("resultHash") != first.get("resultHash") and len(second.get("resultHash") or "") == 64, f"first={str(first.get('resultHash'))[:12]} second={str(second.get('resultHash'))[:12]}")
        self.check(tag + "ui.goal-summary-6of6", second_settled.get("uiGoalSummary") == "目标：让六席全部举杯 · 进度 6/6", f"summary={second_settled.get('uiGoalSummary')!r}")
        self.check_clean_ui_text(tag, "ui.hint-6of6", second_settled.get("uiHintText"))
        self.capture(shot("07-combo-a-second-6of6.png"), width=width, height=height)

        # 6b) 6/6 时展开诊断面板：应显示中文席位进度与清洗后的最近动态，再收起。
        self.click_ui("toggle.diagnostics")
        time.sleep(0.4)
        diag6 = self.state()
        self.save(f"51-diagnostics-expanded-6of6-{width}x{height}.json", diag6)
        self.check(tag + "ui.diagnostics-6of6-chinese-summary",
                   diag6.get("diagnosticsExpanded") is True and diag6.get("leftPanelVisible") is True and diag6.get("uiGoalSummary") == "目标：让六席全部举杯 · 进度 6/6",
                   f"expanded={diag6.get('diagnosticsExpanded')} visible={diag6.get('leftPanelVisible')} goal={diag6.get('uiGoalSummary')!r}")
        self.check_clean_ui_text(tag, "ui.hint-6of6-diagnostics", diag6.get("uiHintText"))
        self.capture(shot("08-diagnostics-6of6.png"), width=width, height=height)
        self.click_ui("toggle.diagnostics")
        time.sleep(0.35)
        diag6_closed = self.state()
        self.check(tag + "ui.diagnostics-6of6-collapsed", diag6_closed.get("diagnosticsExpanded") is False and diag6_closed.get("leftPanelVisible") is False and diag6_closed["leftPanelHit"]["width"] == 0, f"left={diag6_closed['leftPanelHit']}")

        # 7) 快捷键撤销：Z 6/6 → 5/6（cup.06 落碟、四槽回载仍有效），再 Z → S0，Backspace 重开恢复基线。
        undo_before = diag6_closed.get("undoCount", 0)
        self.simulate_key("Z")
        time.sleep(0.65)
        undo_combo = self.state()
        self.save(f"34-state-undo-combo-a-5of6-{width}x{height}.json", undo_combo)
        self.check(tag + "undo-combo.key-z-back-to-5of6",
                   undo_combo.get("snapshotId") == first_snap and undo_combo.get("round") == 1 and undo_combo.get("completion") == 5 and undo_combo.get("undoCount") == undo_before + 1
                   and undo_combo.get("uiLastAction") == "key:undo" and self.cup(undo_combo, "cup.06")["raised"] is False and abs(self.cup(undo_combo, "cup.06")["lift"]) < 0.02 and undo_combo.get("anomalyOn") is False,
                   str({k: undo_combo.get(k) for k in ["snapshotId", "round", "completion", "undoCount", "uiLastAction"]}) + f" cup06.lift={self.cup(undo_combo, 'cup.06')['lift']}")
        self.check(tag + "undo-combo.slots-reloaded-valid", all(s.get("present") for s in undo_combo.get("slots") or []) and undo_combo.get("draftValid") is True, f"labels={[s.get('label') for s in undo_combo.get('slots') or []]}")
        self.check_clean_ui_text(tag, "ui.hint-undo-combo", undo_combo.get("uiHintText"))
        self.capture(shot("09-undo-combo-a-5of6.png"), width=width, height=height)

        self.simulate_key("Z")
        time.sleep(0.55)
        undo_s0 = self.state()
        self.save(f"35-state-undo-to-s0-{width}x{height}.json", undo_s0)
        self.check(tag + "undo-combo.second-z-back-to-s0",
                   undo_s0.get("snapshotId") == "snap.0000" and undo_s0.get("round") == 0 and undo_s0.get("completion") == 0 and undo_s0.get("undoCount") == undo_before + 2
                   and abs(self.cup(undo_s0, "cup.06")["lift"]) < 0.01 and all(not c.get("raised") for c in undo_s0.get("cups") or []),
                   str({k: undo_s0.get(k) for k in ["snapshotId", "round", "completion", "undoCount"]}))
        self.check(tag + "undo-combo.slots-reloaded-empty-at-s0", all(not s.get("present") for s in undo_s0.get("slots") or []), str([s.get("present") for s in undo_s0.get("slots") or []]))
        self.capture(shot("10-undo-to-s0.png"), width=width, height=height)

        restart_before = undo_s0.get("restartCount", 0)
        self.simulate_key("Backspace")
        time.sleep(0.45)
        final_state = self.state()
        self.save(f"36-final-restart-{width}x{height}.json", final_state)
        self.check(tag + "final.restart-baseline-s0",
                   final_state.get("snapshotId") == "snap.0000" and final_state.get("completion") == 0 and final_state.get("restartCount") == restart_before + 1 and final_state.get("uiLastAction") == "key:restart"
                   and final_state.get("slots")[0].get("present") is True and all(not s.get("present") for s in final_state.get("slots")[1:]) and final_state.get("rulesExpanded") is False and final_state.get("diagnosticsExpanded") is False,
                   str({k: final_state.get(k) for k in ["snapshotId", "completion", "restartCount", "uiLastAction"]}))

        # 8) Play 中 Console 无错误。
        self.console_checks(tag, width, height)

        # 9) 停止 Play，确认回到 stopped。
        self.stop_play(tag)

    def play_flow(self):
        for width, height in ((1500, 900), (1280, 800), (1024, 768)):
            self.size_flow(width, height)

    def mcp_probe(self):
        cmd = [self.cli, "mcp", "--project-path", str(self.project), "--tools", "editor_status"]
        proc = subprocess.Popen(cmd, stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, bufsize=1)
        lines, errs = [], []

        def drain(stream, target):
            for line in stream:
                target.append(line.rstrip("\n"))

        import threading
        threading.Thread(target=drain, args=(proc.stdout, lines), daemon=True).start()
        threading.Thread(target=drain, args=(proc.stderr, errs), daemon=True).start()

        def send(obj):
            proc.stdin.write(json.dumps(obj) + "\n")
            proc.stdin.flush()

        def wait_id(i, t=20):
            end = time.monotonic() + t
            while time.monotonic() < end:
                for line in list(lines):
                    try:
                        obj = json.loads(line)
                    except Exception:
                        continue
                    if obj.get("id") == i:
                        return obj
                if proc.poll() is not None:
                    return None
                time.sleep(0.1)
            return None

        result = {"ok": False}
        try:
            send({"jsonrpc": "2.0", "id": 1, "method": "initialize", "params": {"protocolVersion": "2024-11-05", "capabilities": {}, "clientInfo": {"name": "sixthseat-smoke", "version": "1.0"}}})
            init = wait_id(1)
            if init:
                result["serverInfo"] = (init.get("result") or {}).get("serverInfo")
                result["protocolVersion"] = (init.get("result") or {}).get("protocolVersion")
                send({"jsonrpc": "2.0", "method": "notifications/initialized", "params": {}})
                send({"jsonrpc": "2.0", "id": 2, "method": "tools/list", "params": {}})
                listed = wait_id(2)
                tools = ((listed or {}).get("result") or {}).get("tools") or []
                result["toolCount"] = len(tools)
                result["toolNames"] = [t.get("name") for t in tools]
                send({"jsonrpc": "2.0", "id": 3, "method": "tools/call", "params": {"name": "editor_status", "arguments": {}}})
                called = wait_id(3)
                text = ""
                try:
                    text = called["result"]["content"][0]["text"]
                    status = json.loads(text)
                    result["editorStatus"] = {k: status.get(k) for k in ["status", "playMode", "compiling", "autoTick", "projectPath"]}
                    result["ok"] = status.get("status") == "ready" and status.get("playMode") == "stopped"
                except Exception:
                    result["rawCall"] = called
        finally:
            try:
                proc.terminate()
                proc.wait(timeout=5)
            except Exception:
                try:
                    proc.kill()
                except Exception:
                    pass
        result["stderrSample"] = " | ".join(errs[:3])[:300]
        self.save("42-mcp-probe.json", result)
        self.check("mcp-stdio.readonly-editor-status", result.get("ok") is True and (result.get("serverInfo") or {}).get("name") == "unity-mcp" and result.get("toolCount") == 1, str(result))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    project_default = Path(__file__).resolve().parent.parent
    parser.add_argument("--project-path", default=str(project_default))
    parser.add_argument("--unity-cli", default=None)
    parser.add_argument("--unity-editor", default=None)
    parser.add_argument("--out-dir", default=str(project_default / "docs" / "editor-control"))
    args = parser.parse_args()

    project = Path(args.project_path).expanduser().resolve()
    if not (project / "Assets").is_dir() or not (project / "ProjectSettings").is_dir():
        print(f"不是 Unity 项目目录：{project}", file=sys.stderr)
        return 2
    unity_cli = discover_unity_cli(args.unity_cli)
    if not unity_cli:
        print("找不到 Unity CLI；请安装 Unity CLI 或设置 UNITY_CLI / --unity-cli。", file=sys.stderr)
        return 2
    unity_editor = discover_unity_editor(unity_cli, args.unity_editor)
    if not unity_editor:
        print("找不到 Unity Editor；请设置 UNITY_EDITOR / --unity-editor。", file=sys.stderr)
        return 2
    out_dir = Path(args.out_dir).expanduser().resolve()
    for sub in ("screenshots", "evidence"):
        target = out_dir / sub
        if target.exists():
            shutil.rmtree(target)
        target.mkdir(parents=True, exist_ok=True)

    smoke = Smoke(unity_cli, unity_editor, project, out_dir)
    exit_code = 1
    started = now()
    try:
        smoke.record_packages()
        smoke.launch()
        smoke.compile_error_and_recovery()
        smoke.play_flow()
        exit_code = 0
    except Exception as exc:
        print(f"ERROR: {smoke.sanitize_text(exc)}", file=sys.stderr)
        exit_code = 1
    finally:
        try:
            smoke.cleanup()
        except Exception as exc:
            print(f"CLEANUP ERROR: {smoke.sanitize_text(exc)}", file=sys.stderr)
            exit_code = 1
        if smoke.failed:
            exit_code = 1
        summary = {
            "ok": exit_code == 0 and not smoke.failed,
            "startedAt": started,
            "finishedAt": now(),
            "project": "<project>",
            "branch": smoke._run(["git", "-C", str(project.parents[1]), "rev-parse", "--abbrev-ref", "HEAD"], timeout=10)[1].strip(),
            "baseCommit": smoke._run(["git", "-C", str(project.parents[1]), "rev-parse", "HEAD"], timeout=10)[1].strip(),
            "checks": smoke.checks,
            "failed": smoke.failed,
            "screenshots": smoke.screenshots,
            "evidenceFiles": smoke.evidence_files,
            "cleanup": smoke.close_info,
        }
        try:
            (out_dir / "run-summary.json").write_text(json.dumps(smoke.sanitize(summary), ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        except Exception:
            pass
        print(f"SUMMARY: checks={len(smoke.checks)} failed={len(smoke.failed)} cleanup_verified={smoke.close_info.get('cleanupVerified')} exit={exit_code}")
        print(f"artifacts: {out_dir}")
    return exit_code


if __name__ == "__main__":
    sys.exit(main())
