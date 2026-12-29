#!/usr/bin/env python3
"""Safe wrapper around the official Unity CLI + com.unity.pipeline for one explicit project.

This script always targets one Unity project path, verifies the instance actually belongs to
that project (and is not in Safe Mode / blocked by a modal dialog), never accepts terms or
dialogs, never edits global MCP client configuration, and only closes an Editor whose PID
matches the caller's expectation.

Exit codes:
  0   success
  2   bad arguments / refused unsafe operation (e.g. PID mismatch)
  3   no Pipeline Editor instance for the project
  4   Editor/Pipeline not ready yet (starting, importing, load pending)
  5   blocked: Safe Mode, modal dialog, or blocked by Editor state
  6   the Pipeline command ran and failed
  14  timeout
"""

from __future__ import annotations

import argparse
import json
import os
import errno
import shutil
import stat
import subprocess
import sys
import tempfile
import threading
import time
from pathlib import Path

EXIT_OK = 0
EXIT_USAGE = 2
EXIT_NO_INSTANCE = 3
EXIT_NOT_READY = 4
EXIT_BLOCKED = 5
EXIT_COMMAND_FAILED = 6
EXIT_TIMEOUT = 14

PNG_MAGIC = b"\x89PNG\r\n\x1a\n"


class CapturePublishError(Exception):
    def __init__(self, message, code=EXIT_USAGE):
        super().__init__(message)
        self.code = code


def eprint(*args):
    print(*args, file=sys.stderr)


def find_unity_cli(explicit=None):
    candidates = [
        explicit,
        os.environ.get("UNITY_CLI"),
        shutil.which("unity"),
        str(Path.home() / ".unity" / "bin" / "unity"),
    ]
    for cand in candidates:
        if cand and Path(cand).exists():
            return str(Path(cand).expanduser())
    eprint("没有找到 Unity CLI；请安装 Unity CLI 或设置 UNITY_CLI（或使用 --unity）。")
    sys.exit(EXIT_USAGE)


def resolve_project(arg):
    if not arg:
        eprint("必须显式提供 --project-path <Unity 项目目录> 或设置 UNITY_PROJECT_PATH。")
        sys.exit(EXIT_USAGE)
    p = Path(arg).expanduser().resolve()
    if not (p / "Assets").is_dir() or not (p / "ProjectSettings").is_dir():
        eprint(f"不是 Unity 项目目录（缺少 Assets/ 或 ProjectSettings/）：{p}")
        sys.exit(EXIT_USAGE)
    return p


def run_capture(cmd, timeout=30, text_input=None):
    try:
        cp = subprocess.run(cmd, capture_output=True, text=True, timeout=timeout, input=text_input)
        return cp.returncode, cp.stdout, cp.stderr
    except subprocess.TimeoutExpired:
        return EXIT_TIMEOUT, "", f"命令超时（{timeout}s）：{' '.join(cmd[:5])} ..."


def parse_json(text):
    try:
        return json.loads(text)
    except Exception:
        return None


def pipeline_editors(unity, project):
    rc, out, err = run_capture([unity, "pipeline", "editors", "--format", "json"], timeout=20)
    data = parse_json(out)
    if data is None:
        return rc, None, (err or out).strip()
    items = (data.get("data") or {}).get("instances") or []
    match = []
    for item in items:
        raw = item.get("projectPath") or ""
        try:
            same = Path(raw).resolve() == project
        except Exception:
            same = False
        if same:
            match.append(item)
    return rc, match, (err or "").strip()


def status_once(unity, project, verify_editor_list=True):
    """Return (exit_code, payload_dict_or_none, message)."""
    if verify_editor_list:
        rc, match, err = pipeline_editors(unity, project)
        if rc == EXIT_TIMEOUT:
            return EXIT_TIMEOUT, None, err
        if match is not None:
            if len(match) == 0:
                return EXIT_NO_INSTANCE, None, "Unity CLI 没有找到该项目的 Editor（未打开或 CLI 无法枚举）。"
            if len(match) > 1:
                return EXIT_BLOCKED, None, "该项目存在多个 Editor 实例，拒绝猜测目标。"
            ed = match[0]
            if ed.get("safeMode"):
                return EXIT_BLOCKED, {"editors": ed}, "Editor 处于 Safe Mode（打开时有编译错误），Pipeline 服务器不会响应；先修复编译错误或人工处理 Safe Mode。"
            if not ed.get("hasPipelinePackage"):
                return EXIT_NOT_READY, {"editors": ed}, "Editor 已打开该项目但 Pipeline 包尚未加载（等待导入，或切到 Editor 窗口完成刷新）。"
            server = ed.get("pipelineServer") or {}
            if not server.get("isReachable"):
                return EXIT_NOT_READY, {"editors": ed}, "Editor 的 Pipeline 服务器还不可达（可能仍在启动/导入/域重载）。"

    rc, out, err = run_capture([unity, "status", "--project-path", str(project), "--format", "json"], timeout=20)
    data = parse_json(out)
    if data is None:
        if rc == EXIT_TIMEOUT:
            return EXIT_TIMEOUT, None, err or "unity status 超时"
        return EXIT_COMMAND_FAILED, None, (err or out).strip()
    errors = data.get("errors") or []
    codes = [e.get("code") for e in errors if isinstance(e, dict)]
    payload = data.get("data") or {}
    instances = payload.get("instances") or payload.get("items") or []
    matching = []
    for item in instances:
        raw = item.get("projectPath") or item.get("project") or ""
        try:
            same = Path(raw).resolve() == project
        except Exception:
            same = False
        if same:
            matching.append(item)
    if not matching:
        if "STATUS_PIPELINE_LOAD_PENDING" in codes:
            return EXIT_NOT_READY, {"errors": errors}, "Pipeline 包尚未加载；等待导入完成或让 Editor 获得一次刷新。"
        if "STATUS_NO_INSTANCES" in codes or data.get("success"):
            return EXIT_NO_INSTANCE, {"errors": errors}, "没有该项目的 Pipeline Editor 实例。"
        msg = "; ".join(str(e.get("message", e)) for e in errors) if errors else (err or out).strip()
        return EXIT_COMMAND_FAILED, {"errors": errors}, msg
    if len(matching) > 1:
        return EXIT_BLOCKED, {"instances": matching}, "该项目存在多个 Pipeline 实例，拒绝猜测目标。"
    inst = matching[0]
    state = inst.get("state")
    blocked = inst.get("blockedBy")
    dialogs = inst.get("dialogs") or []
    if blocked or dialogs:
        detail = blocked or {"dialogs": dialogs}
        return EXIT_BLOCKED, {"instance": inst, "blockedBy": blocked, "dialogs": dialogs}, f"Editor 被对话框或状态阻塞：{json.dumps(detail, ensure_ascii=False)[:400]}；不要自动接受条款或点击未知对话框。"
    if state != "ready":
        return EXIT_NOT_READY, {"instance": inst}, f"Editor 状态为 {state!r}，尚未 ready。"
    return EXIT_OK, {"instance": inst}, ""


def cmd_status(unity, project, timeout=60.0):
    deadline = time.monotonic() + timeout
    last = None
    while True:
        rc, payload, msg = status_once(unity, project)
        last = (rc, payload, msg)
        if rc == EXIT_OK or rc in (EXIT_NO_INSTANCE, EXIT_BLOCKED) or time.monotonic() >= deadline:
            break
        if rc in (EXIT_TIMEOUT, EXIT_COMMAND_FAILED, EXIT_NOT_READY):
            time.sleep(0.5)
            continue
        break
    rc, payload, msg = last
    if rc == EXIT_OK:
        print(json.dumps({"ok": True, "projectPath": str(project), "instance": payload["instance"]}, ensure_ascii=False, indent=2))
    else:
        eprint(f"status 失败（exit {rc}）：{msg}")
        if payload:
            eprint(json.dumps(payload, ensure_ascii=False)[:1000])
    return rc


def cmd_editors(unity, project):
    rc, out, err = run_capture([unity, "pipeline", "editors", "--format", "json"], timeout=20)
    if rc != 0:
        eprint((err or out).strip())
        return rc
    data = parse_json(out) or {}
    items = (data.get("data") or {}).get("instances") or []
    print(json.dumps({"ok": True, "instances": items, "matchesProject": str(project)}, ensure_ascii=False, indent=2))
    return 0


def cmd_command(unity, project, args):
    # Pass through extra arguments to `unity command` with the mandatory target flags.
    rc, out, err = run_capture([unity, "command", "--project-path", str(project), "--json"] + list(args), timeout=120)
    if out:
        sys.stdout.write(out)
        if not out.endswith("\n"):
            sys.stdout.write("\n")
    if err:
        sys.stderr.write(err)
        if not err.endswith("\n"):
            sys.stderr.write("\n")
    return rc


def editor_status(unity, project):
    rc, out, err = run_capture([unity, "command", "--project-path", str(project), "--json", "editor.status"], timeout=30)
    data = parse_json(out)
    if data is None:
        return rc or EXIT_COMMAND_FAILED, None, (err or out).strip()
    return 0, data, (err or "").strip()


def cmd_play_start(unity, project, timeout=30.0):
    rc, payload, msg = status_once(unity, project)
    if rc != 0:
        eprint(f"无法进入 Play（exit {rc}）：{msg}")
        return rc
    rc, out, err = run_capture([unity, "command", "--project-path", str(project), "--json", "editor.playmode.start"], timeout=45)
    if rc != 0:
        eprint((err or out).strip())
        return rc
    deadline = time.monotonic() + timeout
    last = None
    while time.monotonic() < deadline:
        erc, st, emsg = editor_status(unity, project)
        last = st or emsg
        if erc == 0 and isinstance(st, dict):
            if st.get("playMode") == "playing":
                print(json.dumps({"ok": True, "projectPath": str(project), "editorStatus": st}, ensure_ascii=False, indent=2))
                return 0
            if st.get("status") == "blocked_by_dialog":
                eprint(f"进入 Play 后被阻塞：{json.dumps(st.get('dialog') or st.get('dialogs') or st, ensure_ascii=False)[:500]}")
                return EXIT_BLOCKED
        time.sleep(0.25)
    eprint(f"等待 Play 超时（{timeout}s）；最后状态：{last}")
    return EXIT_TIMEOUT


def cmd_play_stop(unity, project, timeout=30.0):
    erc, st, emsg = editor_status(unity, project)
    if erc == 0 and isinstance(st, dict) and st.get("playMode") == "stopped":
        print(json.dumps({"ok": True, "projectPath": str(project), "playMode": "stopped", "alreadyStopped": True}, ensure_ascii=False, indent=2))
        return 0
    rc, out, err = run_capture([unity, "command", "--project-path", str(project), "--json", "editor.playmode.stop"], timeout=45)
    if rc != 0:
        eprint((err or out).strip())
        return rc
    deadline = time.monotonic() + timeout
    last = None
    while time.monotonic() < deadline:
        erc, st, emsg = editor_status(unity, project)
        last = st or emsg
        if erc == 0 and isinstance(st, dict) and st.get("playMode") == "stopped":
            print(json.dumps({"ok": True, "projectPath": str(project), "editorStatus": st}, ensure_ascii=False, indent=2))
            return 0
        time.sleep(0.25)
    eprint(f"等待退出 Play 超时（{timeout}s）；最后状态：{last}")
    return EXIT_TIMEOUT


def cmd_eval(unity, project, code, file, timeout):
    if (code is None) == (file is None):
        eprint("eval 需要且只能提供 --code 或 --file 之一。")
        return EXIT_USAGE
    args = [unity, "command", "--project-path", str(project), "--json", "script", "eval"]
    if code is not None:
        args += ["--code", code]
    else:
        p = Path(file).expanduser()
        if not p.is_absolute():
            p = (project / p).resolve()
        if not p.exists():
            eprint(f"eval 文件不存在：{p}")
            return EXIT_USAGE
        args += ["--file", str(p)]
    args += ["--timeout", str(int(timeout))]
    rc, out, err = run_capture(args, timeout=max(10, int(timeout) + 15))
    if out:
        sys.stdout.write(out)
        if not out.endswith("\n"):
            sys.stdout.write("\n")
    if err:
        sys.stderr.write(err)
        if not err.endswith("\n"):
            sys.stderr.write("\n")
    return rc


def validate_capture_target(out_path, overwrite=False):
    """Refuse symlinks, directories and (unless overwrite) any existing target before touching disk."""
    out_path = Path(out_path)
    if out_path.is_symlink():
        raise CapturePublishError(f"拒绝写入符号链接路径：{out_path}")
    if os.path.lexists(out_path):
        if out_path.is_dir():
            raise CapturePublishError(f"拒绝覆盖目录：{out_path}")
        if not out_path.is_file():
            raise CapturePublishError(f"目标不是普通文件：{out_path}")
        if not overwrite:
            raise CapturePublishError(f"目标已存在，默认不覆盖也不删除：{out_path}（确需替换普通文件请显式 --overwrite）")
    parent = out_path.parent
    if os.path.lexists(parent) and not parent.is_dir():
        raise CapturePublishError(f"输出父路径不是目录：{parent}")


def _copy_exclusive(src, dst):
    flags = os.O_WRONLY | os.O_CREAT | os.O_EXCL | getattr(os, "O_NOFOLLOW", 0)
    try:
        fd = os.open(str(dst), flags, 0o644)
    except FileExistsError:
        raise CapturePublishError(f"目标已存在，拒绝覆盖：{dst}")
    try:
        with open(src, "rb") as inp, os.fdopen(fd, "wb") as out:
            shutil.copyfileobj(inp, out)
            out.flush()
            os.fsync(out.fileno())
    except Exception:
        # Only remove the file this process exclusively created; never touch a pre-existing target.
        try:
            os.unlink(str(dst))
        except OSError:
            pass
        raise


def publish_capture(src, dst, overwrite=False):
    """Atomically publish a verified temp capture to dst without clobbering by default.

    - existing dst file/symlink/dir is refused unless overwrite=True AND dst is a regular non-symlink file;
    - no-overwrite publishes via hard link (atomic EEXIST protection) or O_EXCL fallback;
    - overwrite=True copies to a sibling temp file and uses os.replace only after all checks pass;
    - on any error dst/original file is left untouched.
    """
    src = Path(src)
    dst = Path(dst)
    if src.is_symlink():
        raise CapturePublishError(f"临时输出是符号链接，拒绝发布：{src}", EXIT_COMMAND_FAILED)
    try:
        st = os.lstat(str(src))
    except FileNotFoundError:
        raise CapturePublishError(f"临时输出不存在：{src}", EXIT_COMMAND_FAILED)
    if not stat.S_ISREG(st.st_mode) or st.st_size <= 0:
        raise CapturePublishError(f"临时输出不是非空普通文件：{src}", EXIT_COMMAND_FAILED)
    validate_capture_target(dst, overwrite=overwrite)
    existed = os.path.lexists(dst)
    if not existed:
        try:
            os.link(str(src), str(dst))
        except FileExistsError:
            raise CapturePublishError(f"目标已存在，拒绝覆盖：{dst}")
        except OSError as exc:
            if exc.errno not in (errno.EPERM, errno.EACCES, errno.EXDEV, getattr(errno, "ENOTSUP", errno.EPERM), getattr(errno, "EOPNOTSUPP", errno.EPERM)):
                raise
            _copy_exclusive(src, dst)
        return os.stat(str(dst)).st_size
    # overwrite=True and dst is an existing regular non-symlink file: replace atomically only after success.
    fd, tmp_name = tempfile.mkstemp(prefix=f".{dst.name}.publish-", dir=str(dst.parent))
    try:
        with open(src, "rb") as inp, os.fdopen(fd, "wb") as out:
            shutil.copyfileobj(inp, out)
            out.flush()
            os.fsync(out.fileno())
        os.chmod(tmp_name, 0o644)
        if dst.is_symlink():
            raise CapturePublishError(f"发布前目标变为符号链接，拒绝覆盖：{dst}")
        if os.path.lexists(dst) and not dst.is_file():
            raise CapturePublishError(f"发布前目标不再是普通文件，拒绝覆盖：{dst}")
        os.replace(tmp_name, str(dst))
        tmp_name = None
    finally:
        if tmp_name:
            try:
                os.unlink(tmp_name)
            except OSError:
                pass
    return os.stat(str(dst)).st_size


def cmd_capture(unity, project, args):
    out_path = Path(args.output_path).expanduser()
    if not out_path.is_absolute():
        out_path = (Path.cwd() / out_path).resolve()
    # Validate BEFORE creating anything or calling capture; never unlink an existing path.
    try:
        validate_capture_target(out_path, overwrite=bool(args.overwrite))
    except CapturePublishError as exc:
        eprint(str(exc))
        return exc.code
    parent = out_path.parent
    try:
        parent.mkdir(parents=True, exist_ok=True)
    except OSError as exc:
        eprint(f"无法创建输出父目录 {parent}：{exc}")
        return EXIT_COMMAND_FAILED
    try:
        validate_capture_target(out_path, overwrite=bool(args.overwrite))
    except CapturePublishError as exc:
        eprint(str(exc))
        return exc.code
    tmp_dir = Path(tempfile.mkdtemp(prefix=".unity-capture-", dir=str(parent)))
    tmp_png = tmp_dir / "capture.png"
    try:
        cmd = [
            unity, "command", "--project-path", str(project), "--json", "capture.game_view",
            "--source", args.source,
            "--width", str(args.width),
            "--height", str(args.height),
            "--output-path", str(tmp_png),
        ]
        if args.camera:
            cmd += ["--camera", args.camera]
        if args.overlay:
            cmd += ["--overlay", args.overlay]
        rc, out, err = run_capture(cmd, timeout=60)
        if rc != 0:
            eprint((err or out).strip())
            return rc
        data = parse_json(out)
        if not isinstance(data, dict) or not data.get("savedPath"):
            eprint(f"capture 返回无法解析或没有 savedPath：{out.strip()[:500]}")
            return EXIT_COMMAND_FAILED
        saved = Path(data["savedPath"])
        if saved.is_symlink() or not saved.is_file() or saved.stat().st_size <= 0:
            eprint(f"capture 声称成功但临时输出不存在、为空或不是普通文件：{saved}")
            return EXIT_COMMAND_FAILED
        with open(saved, "rb") as fh:
            if fh.read(8) != PNG_MAGIC:
                eprint(f"capture 输出不是有效 PNG：{saved}")
                return EXIT_COMMAND_FAILED
        existed_before = os.path.lexists(out_path)
        try:
            final_bytes = publish_capture(saved, out_path, overwrite=bool(args.overwrite))
        except CapturePublishError as exc:
            eprint(str(exc))
            return exc.code
        except OSError as exc:
            eprint(f"安全发布截图失败（目标未改动）：{exc}")
            return EXIT_COMMAND_FAILED
        data["savedPath"] = str(out_path)
        data["bytes"] = final_bytes
        data["published"] = "replaced" if (existed_before and args.overwrite) else "created"
        print(json.dumps(data, ensure_ascii=False, indent=2))
        return 0
    finally:
        # Only ever remove our own unique temp directory; never the target or its original file.
        shutil.rmtree(tmp_dir, ignore_errors=True)


def cmd_close(unity, project, pid, discard, timeout):
    rc, payload, msg = status_once(unity, project)
    if rc != 0:
        eprint(f"拒绝关闭：无法确认目标实例（exit {rc}）：{msg}")
        return rc
    inst = payload["instance"]
    actual_pid = int(inst.get("pid") or -1)
    if actual_pid != int(pid):
        eprint(f"拒绝关闭：目标项目当前实例 PID={actual_pid} 与 --pid {pid} 不一致。")
        return EXIT_USAGE
    cmd = [unity, "close", str(project), "--timeout", str(int(timeout))]
    if discard:
        cmd.append("--discard")
    cmd += ["--format", "json"]
    crc, cout, cerr = run_capture(cmd, timeout=int(timeout) + 20)
    if crc != 0:
        eprint("unity close 失败，未强制结束进程：")
        eprint((cerr or cout).strip())
        return crc
    deadline = time.monotonic() + 15
    gone = False
    while time.monotonic() < deadline:
        alive = True
        try:
            os.kill(actual_pid, 0)
        except ProcessLookupError:
            alive = False
        except PermissionError:
            alive = True
        if not alive:
            gone = True
            break
        time.sleep(0.25)
    src, spayload, smsg = status_once(unity, project)
    if not gone or src == EXIT_OK:
        eprint(f"关闭后仍检测到进程或实例（pid={actual_pid}, status_rc={src}, {smsg}）。")
        return EXIT_COMMAND_FAILED
    print(json.dumps({"ok": True, "projectPath": str(project), "closedPid": actual_pid, "discard": bool(discard), "processGone": True, "closeOutput": parse_json(cout) or cout.strip()}, ensure_ascii=False, indent=2))
    return 0


def cmd_mcp_probe(unity, project, tools_filter, call_tool, timeout):
    cmd = [unity, "mcp", "--project-path", str(project)]
    if tools_filter:
        cmd += ["--tools", tools_filter]
    try:
        proc = subprocess.Popen(cmd, stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, bufsize=1)
    except Exception as exc:
        eprint(f"无法启动 unity mcp：{exc}")
        return EXIT_COMMAND_FAILED
    lines = []
    errs = []

    def drain(stream, target):
        for line in stream:
            target.append(line.rstrip("\n"))

    threading.Thread(target=drain, args=(proc.stdout, lines), daemon=True).start()
    threading.Thread(target=drain, args=(proc.stderr, errs), daemon=True).start()

    def send(obj):
        proc.stdin.write(json.dumps(obj) + "\n")
        proc.stdin.flush()

    def wait_id(msg_id, wait_s):
        end = time.monotonic() + wait_s
        while time.monotonic() < end:
            for line in list(lines):
                try:
                    obj = json.loads(line)
                except Exception:
                    continue
                if obj.get("id") == msg_id:
                    return obj
            if proc.poll() is not None:
                return None
            time.sleep(0.1)
        return None

    result = {"ok": False}
    try:
        send({"jsonrpc": "2.0", "id": 1, "method": "initialize", "params": {"protocolVersion": "2024-11-05", "capabilities": {}, "clientInfo": {"name": "unity-editor-ctl", "version": "1.0"}}})
        init = wait_id(1, timeout)
        if not init:
            result["error"] = "MCP initialize 无响应"
        else:
            result["serverInfo"] = ((init.get("result") or {}).get("serverInfo"))
            result["protocolVersion"] = (init.get("result") or {}).get("protocolVersion")
            send({"jsonrpc": "2.0", "method": "notifications/initialized", "params": {}})
            send({"jsonrpc": "2.0", "id": 2, "method": "tools/list", "params": {}})
            listed = wait_id(2, timeout)
            tools = ((listed or {}).get("result") or {}).get("tools") or []
            result["toolCount"] = len(tools)
            result["toolNamesSample"] = [t.get("name") for t in tools[:10]]
            if call_tool:
                send({"jsonrpc": "2.0", "id": 3, "method": "tools/call", "params": {"name": call_tool, "arguments": {}}})
                called = wait_id(3, timeout)
                result["call"] = {"name": call_tool, "response": called}
            result["ok"] = bool(init)
    finally:
        try:
            proc.terminate()
            proc.wait(timeout=5)
        except Exception:
            try:
                proc.kill()
            except Exception:
                pass
    result["stderrSample"] = " | ".join(errs[:3])[:400]
    print(json.dumps(result, ensure_ascii=False))
    return 0 if result.get("ok") else EXIT_COMMAND_FAILED


def build_parser():
    parser = argparse.ArgumentParser(description="Safe Unity CLI + Pipeline wrapper for one explicit project path.")
    common = argparse.ArgumentParser(add_help=False)
    common.add_argument("--project-path", default=argparse.SUPPRESS, help="Unity project directory (or env UNITY_PROJECT_PATH)")
    common.add_argument("--unity", default=argparse.SUPPRESS, help="Unity CLI executable (or env UNITY_CLI)")
    parser.add_argument("--project-path", default=argparse.SUPPRESS)
    parser.add_argument("--unity", default=argparse.SUPPRESS)
    sub = parser.add_subparsers(dest="command", required=True)

    p = sub.add_parser("status", parents=[common], help="verify the single ready Editor instance for the project")
    p.add_argument("--timeout", type=float, default=30.0)
    sub.add_parser("wait-ready", parents=[common], help="poll until the project's Editor is ready").add_argument("--timeout", type=float, default=120.0)
    sub.add_parser("editors", parents=[common], help="read-only list of pipeline editors")
    p = sub.add_parser("cmd", parents=[common], help="run any Pipeline command with mandatory --project-path; e.g. cmd editor.status")
    p.add_argument("unity_args", nargs=argparse.REMAINDER)
    p = sub.add_parser("eval", parents=[common], help="run script eval")
    p.add_argument("--code")
    p.add_argument("--file")
    p.add_argument("--timeout", type=float, default=30.0)
    p = sub.add_parser("play-start", parents=[common], help="enter Play Mode and wait until playing")
    p.add_argument("--timeout", type=float, default=30.0)
    p = sub.add_parser("play-stop", parents=[common], help="stop Play Mode and wait until stopped")
    p.add_argument("--timeout", type=float, default=30.0)
    p = sub.add_parser("capture", parents=[common], help="capture Game view to a PNG and verify the file")
    p.add_argument("--output-path", required=True)
    p.add_argument("--source", choices=["screen", "camera"], default="screen")
    p.add_argument("--width", type=int, default=1500)
    p.add_argument("--height", type=int, default=900)
    p.add_argument("--camera")
    p.add_argument("--overlay", choices=["auto", "true", "false"])
    p.add_argument("--overwrite", action="store_true", help="atomically replace an existing regular file; symlinks/directories are always refused (default: refuse any existing target)")
    p = sub.add_parser("close", parents=[common], help="close the project's Editor only if its PID matches --pid")
    p.add_argument("--pid", type=int, required=True)
    p.add_argument("--discard", action="store_true", help="discard unsaved changes; only for your own disposable session")
    p.add_argument("--timeout", type=float, default=30.0)
    p = sub.add_parser("mcp-probe", parents=[common], help="read-only MCP stdio handshake (never writes client configuration)")
    p.add_argument("--tools", default="")
    p.add_argument("--call", default="editor_status")
    p.add_argument("--timeout", type=float, default=20.0)
    return parser


def main(argv=None):
    parser = build_parser()
    args = parser.parse_args(argv)
    project_arg = getattr(args, "project_path", None) or os.environ.get("UNITY_PROJECT_PATH")
    unity_arg = getattr(args, "unity", None) or os.environ.get("UNITY_CLI")
    project = resolve_project(project_arg)
    unity = find_unity_cli(unity_arg)
    if args.command in ("status", "wait-ready"):
        return cmd_status(unity, project, args.timeout)
    if args.command == "editors":
        return cmd_editors(unity, project)
    if args.command == "cmd":
        rest = list(args.unity_args)
        if rest and rest[0] == "--":
            rest = rest[1:]
        if not rest:
            eprint("cmd 需要 Pipeline 命令参数，例如：cmd editor.status")
            return EXIT_USAGE
        return cmd_command(unity, project, rest)
    if args.command == "eval":
        return cmd_eval(unity, project, args.code, args.file, args.timeout)
    if args.command == "play-start":
        return cmd_play_start(unity, project, args.timeout)
    if args.command == "play-stop":
        return cmd_play_stop(unity, project, args.timeout)
    if args.command == "capture":
        return cmd_capture(unity, project, args)
    if args.command == "close":
        return cmd_close(unity, project, args.pid, args.discard, args.timeout)
    if args.command == "mcp-probe":
        return cmd_mcp_probe(unity, project, args.tools, args.call, args.timeout)
    return EXIT_USAGE


if __name__ == "__main__":
    sys.exit(main())
