#!/usr/bin/env python3
"""LiteCap local HTTP API example (standard library only).

Prerequisites:
  * LiteCap.exe is running and the local HTTP API is enabled (default 127.0.0.1:37621).
  * The API key/port are read from %LOCALAPPDATA%\\LiteCap\\settings.json (or --settings).
  * On non-Windows or with an isolated data dir, pass --settings <path>.

The script takes a screenshot to an output directory, extracts its hidden watermark,
records a short MP4 clip, waits for it to finish, and verifies the file through the API.
"""
import argparse
import json
import os
import sys
import time
import urllib.error
import urllib.request
from pathlib import Path


def get_json(base, path, key=None, method="GET", payload=None, timeout=120):
    headers = {"Content-Type": "application/json; charset=utf-8"}
    if key:
        headers["X-API-Key"] = key
    data = None if payload is None else json.dumps(payload, ensure_ascii=False).encode("utf-8")
    req = urllib.request.Request(base + path, data=data, headers=headers, method=method)
    try:
        with urllib.request.urlopen(req, timeout=timeout) as resp:
            return json.loads(resp.read().decode("utf-8"))
    except urllib.error.HTTPError as e:
        try:
            body = json.loads(e.read().decode("utf-8"))
        except Exception:
            body = {"ok": False, "error": "http_error", "message": str(e)}
        body["_http_status"] = e.code
        return body


def main():
    default_settings = Path(os.environ.get("LOCALAPPDATA", str(Path.home() / "AppData/Local"))) / "LiteCap" / "settings.json"
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--settings", default=str(default_settings), help="path to LiteCap settings.json")
    ap.add_argument("--out", default=str(Path.cwd() / "litecap-api-example"), help="output directory")
    ap.add_argument("--region", default="rounded-demo", help="region preset id or name")
    ap.add_argument("--watermark", default="wm-hidden", help="watermark preset id/name or none")
    ap.add_argument("--duration", type=float, default=2.0, help="recording seconds (0.2-60)")
    ap.add_argument("--format", default="mp4", help="recording format")
    args = ap.parse_args()

    settings_path = Path(args.settings)
    if not settings_path.exists():
        sys.exit(f"Settings file not found: {settings_path}\nRun LiteCap.exe once, or pass --settings.")
    settings = json.loads(settings_path.read_text(encoding="utf-8"))
    base = f"http://127.0.0.1:{settings['apiPort']}"
    key = settings["apiKey"]

    health = get_json(base, "/api/v1/health")
    if not health.get("ok"):
        sys.exit(f"LiteCap API is not reachable at {base}: {health}")
    print(f"LiteCap {health.get('version')} API v{health.get('apiVersion')} — ok")

    presets_response = get_json(base, "/api/v1/presets", key)
    if not presets_response.get("ok"):
        sys.exit(f"Cannot read presets (check API key/port): {presets_response}")
    print(f"Presets: {len(presets_response['regions'])} regions, {len(presets_response['watermarks'])} watermarks")

    out = Path(args.out).expanduser().resolve()
    out.mkdir(parents=True, exist_ok=True)

    # 1) Screenshot with optional hidden watermark
    shot_path = out / "example-shot.png"
    shot = get_json(base, "/api/v1/screenshot", key, "POST", {
        "regionId": args.region,
        "watermarkId": args.watermark,
        "format": "png", "save": True, "copy": False, "outputPath": str(shot_path),
    })
    if not shot.get("ok"):
        sys.exit(f"Screenshot failed: {shot}")
    print(f"Screenshot: {shot['width']}x{shot['height']} {shot['format']} -> {shot['path']} "
          f"(hiddenEmbedded={shot['hiddenEmbedded']})")
    if shot.get("hiddenEmbedded"):
        ext = get_json(base, "/api/v1/watermark/extract", key, "POST", {"path": shot["path"]})
        print(f"Hidden watermark: found={ext.get('found')} method={ext.get('method')} payload={ext.get('payload')!r}")

    # 2) Short recording; durationSeconds lets the engine stop itself on time.
    rec_path = out / f"example-recording.{args.format}"
    start = get_json(base, "/api/v1/recording/start", key, "POST", {
        "regionId": args.region, "watermarkId": args.watermark, "format": args.format,
        "fps": 15, "crf": 24, "durationSeconds": args.duration, "outputPath": str(rec_path),
    })
    if not start.get("ok"):
        sys.exit(f"Cannot start recording (is another recording active?): {start}")
    print(f"Recording started: {start['width']}x{start['height']} @ {start['fps']} fps -> {start['path']}")
    deadline = time.time() + args.duration + 30
    status = {}
    while time.time() < deadline:
        time.sleep(0.4)
        status = get_json(base, "/api/v1/recording/status", key)
        if not status.get("recording"):
            break
        print(f"  recording... elapsed={status.get('elapsedSeconds')}s frames={status.get('frames')}")
    if status.get("recording"):
        print("Still recording, stopping explicitly...")
        stopped = get_json(base, "/api/v1/recording/stop", key, "POST", {})
        print(f"Stop result: {stopped}")
    else:
        print("Recording finished naturally.")
    if rec_path.exists():
        print(f"Recording file: {rec_path} ({rec_path.stat().st_size} bytes)")
        ext = get_json(base, "/api/v1/watermark/extract", key, "POST", {"path": str(rec_path)})
        if ext.get("found"):
            print(f"Recording hidden metadata: {ext.get('method')} -> {ext.get('payload')!r}")
    else:
        print("WARNING: recording file was not found; check the LiteCap API page / logs.")
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
