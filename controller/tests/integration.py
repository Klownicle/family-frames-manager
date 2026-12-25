"""Isolated controller authorization/persistence tests; no real Immich or frame access."""
import argparse
import concurrent.futures
import hashlib
import http.server
import io
import json
import os
from pathlib import Path
import secrets
import socket
import sys
import subprocess
import tempfile
import time
import threading
import urllib.error
import urllib.request
import zipfile

ROOT = Path(__file__).resolve().parents[2]
ALBUM1 = "00000000-0000-0000-0000-000000000101"
ALBUM2 = "00000000-0000-0000-0000-000000000102"
ALBUM3 = "00000000-0000-0000-0000-000000000103"
PHOTO1 = "00000000-0000-0000-0000-000000000201"
PHOTO2 = "00000000-0000-0000-0000-000000000202"
VIDEO = "00000000-0000-0000-0000-000000000299"
DEFAULT_SOURCE = "00000000-0000-0000-0000-000000000001"


def free_port():
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        return sock.getsockname()[1]


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--dotnet", required=True)
    args = parser.parse_args()
    dll = ROOT / "controller/bin/Debug/net10.0/FamilyFrames.dll"
    assert dll.is_file(), "Build the controller first."
    dll_sha256 = hashlib.sha256(dll.read_bytes()).hexdigest()
    script_sha256 = hashlib.sha256(Path(__file__).read_bytes()).hexdigest()
    parent = ROOT / "local/controller-tests"
    parent.mkdir(parents=True, exist_ok=True)
    work = Path(tempfile.mkdtemp(prefix="integration-", dir=parent))
    token = secrets.token_hex(32)
    edge = secrets.token_hex(32)
    base = "http://127.0.0.1:" + str(free_port())
    env = os.environ.copy()
    env.update({"ASPNETCORE_URLS": base, "ASPNETCORE_ENVIRONMENT": "Development", "Frame__Mode": "Fixtures", "Frame__AdminToken": token, "Frame__DataDirectory": str(work / "data"), "Frame__DeviceProxyHeaderName": "x-frame-client", "Frame__DeviceProxyHeaderValue": edge, "DOTNET_CLI_TELEMETRY_OPTOUT": "1", "DOTNET_CLI_HOME": str(ROOT / "local/dotnet-home")})
    env["Logging__LogLevel__FamilyFrames.FaceFocusService"] = "Debug"
    process = None
    logfile = (work / "server.log").open("ab")
    checks = []
    calls = []
    audit = []
    upstream = None
    source_secrets = []

    def request(method, path, data=None, bearer=None, edge_value=edge, expected=200, raw=False):
        if path.startswith("/api/frame/photos/") and "?" not in path:
            manifest = request("GET", "/api/frame/manifest", bearer=bearer, edge_value=edge_value)
            # Use the URL issued by the manifest for assigned photos. For access-denial
            # cases, carry the current collection while deliberately requesting another ID.
            path = next((p["imageUrl"] for p in manifest["photos"] if p["id"] == path.rsplit("/", 1)[1]), path + "?collectionId=" + manifest["collectionId"])
        headers = {}
        if bearer is not None:
            headers["Authorization"] = "Bearer " + bearer
        if edge_value is not None:
            headers["x-frame-client"] = edge_value
        if data is not None and not isinstance(data, bytes):
            data = json.dumps(data).encode()
            headers["Content-Type"] = "application/json"
        req = urllib.request.Request(base + path, data=data, headers=headers, method=method)
        try:
            with urllib.request.urlopen(req, timeout=15) as response:
                status, body, response_headers = response.status, response.read(), response.headers
        except urllib.error.HTTPError as error:
            status, body, response_headers = error.code, error.read(), error.headers
        if status not in (expected if isinstance(expected, tuple) else (expected,)):
            try:
                reason = json.loads(body).get("error", "No controller error category")
            except (ValueError, AttributeError):
                reason = "Non-JSON controller error"
            assert token not in str(reason) and not any(secret in str(reason) for secret in source_secrets)
            raise AssertionError(f"Unexpected HTTP status for {method} {path.split('?')[0]}: {status} (expected {expected}); controller: {str(reason)[:300]}")
        assert token.encode() not in body or path == "/api/admin/frames", "Admin credential leaked"
        assert not any(secret.encode() in body for secret in source_secrets), "Source credential leaked"
        if raw:
            return body, response_headers
        return json.loads(body) if body else None

    def wait_focus(bearer, left):
        # Optional enrichment has a 15-second upstream deadline per queued item.
        # Allow bounded warm-up; never equate the first manifest with a warm cache.
        deadline = time.monotonic() + 30
        while time.monotonic() < deadline:
            manifest = request("GET", "/api/frame/manifest", bearer=bearer)
            photo = next(p for p in manifest["photos"] if p["id"] == PHOTO1)
            if photo.get("focusRegion") is not None:
                assert photo["focusRegion"]["left"] == left
                assert set(photo["focusRegion"]) == {"left", "top", "right", "bottom", "imageAspectRatio"}
                return manifest, photo
            time.sleep(0.05)
        raise AssertionError("Anonymous focus did not become available; revision present=" + str(bool(photo.get("mediaRevision"))) + "; synthetic face calls=" + str(sum("/api/faces?" in path for _, path in calls)))

    def start():
        nonlocal process
        process = subprocess.Popen([args.dotnet, str(dll)], cwd=ROOT / "controller", env=env, stdout=logfile, stderr=logfile, creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
        deadline = time.monotonic() + 60
        while time.monotonic() < deadline:
            if process.poll() is not None:
                raise AssertionError("Controller exited during startup; see private server.log.")
            try:
                request("GET", "/healthz")
                return
            except urllib.error.URLError as error:
                if isinstance(error.reason, PermissionError):
                    raise AssertionError("Local socket access is denied by the execution environment; run this test with network permission.") from None
                last_error = str(error.reason)
                time.sleep(0.1)
        raise AssertionError("Controller startup timed out: " + last_error)

    def stop():
        nonlocal process
        if process is not None and process.poll() is None:
            process.terminate()
            try:
                process.wait(timeout=10)
            except subprocess.TimeoutExpired:
                process.kill()
                process.wait(timeout=5)
        process = None

    try:
        start()
        request("GET", "/api/admin/frames", expected=401)
        request("GET", "/api/frame/manifest", expected=401)
        request("GET", "/api/frame/manifest", bearer=token, edge_value=None, expected=403)
        request("GET", "/api/frame/manifest", bearer=token, edge_value="wrong", expected=403)
        request("GET", "/api/frame/manifest", bearer=token, expected=401)
        assert request("GET", "/api/admin/health", bearer=token)["mode"] == "fixtures"
        mom = request("POST", "/api/admin/frames", {"name": "Mom"}, token, expected=201)
        dad = request("POST", "/api/admin/frames", {"name": "Dad"}, token, expected=201)
        mid, did = mom["frame"]["id"], dad["frame"]["id"]
        mt, dt = mom["token"], dad["token"]
        shared=request("GET","/api/frame/settings",bearer=mt)
        request("POST","/api/frame/settings",{"changes":{"brightness":0},"expected":{"brightness":75}},token,expected=401)
        request("POST","/api/frame/settings",{"changes":{"brightness":0},"expected":{"brightness":75}},mt,edge_value=None,expected=403)
        zero=request("POST","/api/frame/settings",{"changes":{"brightness":0},"expected":{"brightness":75}},mt)
        assert zero["settings"]["brightness"]==0 and zero["accepted"]==["brightness"]
        assert request("GET","/api/admin/frames/"+mid,bearer=token)["settings"]["brightness"]==0
        assert request("GET","/api/frame/settings",bearer=dt)["settings"]["brightness"]==75
        again=request("POST","/api/frame/settings",{"changes":{"brightness":0},"expected":{"brightness":75}},mt)
        assert again["configVersion"]==zero["configVersion"]
        request("PATCH","/api/admin/frames/"+mid,{"settings":{"brightness":60}},token)
        conflicted=request("POST","/api/frame/settings",{"changes":{"brightness":10,"volume":20},"expected":{"brightness":0,"volume":30}},mt)
        assert conflicted["settings"]["brightness"]==60 and conflicted["settings"]["volume"]==20 and conflicted["conflicted"]==["brightness"]
        request("POST","/api/frame/settings",{"changes":{"allowUnattendedRemote":True},"expected":{"allowUnattendedRemote":False}},mt,expected=400)
        request("POST","/api/frame/settings",{"changes":{"brightness":101},"expected":{"brightness":60}},mt,expected=400)
        request("POST","/api/frame/settings",{"changes":{"brightness":75,"volume":30},"expected":{"brightness":60,"volume":20}},mt)
        checks.append("shared settings sync brightness zero back to management, isolate devices, require device/header auth, preserve newer per-field server edits, retry idempotently, and reject invalid or device-only fields")
        assert request("GET", "/api/frame/settings", bearer=mt)["settings"]["sleepWakeMinutes"] == 1
        request("PATCH", "/api/admin/frames/"+mid, {"settings": {"sleepWakeMinutes": 2}}, token)
        wake_duration = request("POST", "/api/frame/settings", {"changes": {"sleepWakeMinutes": 5}, "expected": {"sleepWakeMinutes": 2}}, mt)
        assert wake_duration["accepted"] == ["sleepWakeMinutes"] and wake_duration["settings"]["sleepWakeMinutes"] == 5
        assert request("GET", "/api/admin/frames/"+mid, bearer=token)["settings"]["sleepWakeMinutes"] == 5
        assert request("GET", "/api/frame/settings", bearer=dt)["settings"]["sleepWakeMinutes"] == 1
        request("PATCH", "/api/admin/frames/"+mid, {"settings": {"sleepWakeMinutes": 3}}, token, expected=400)
        request("POST", "/api/frame/settings", {"changes": {"sleepWakeMinutes": 1}, "expected": {"sleepWakeMinutes": 5}}, mt)
        checks.append("touch-wake duration defaults to one minute, synchronizes typed admin/device edits, isolates frames and rejects unsupported dropdown values")
        display_defaults = request("GET", "/api/frame/settings", bearer=mt)["settings"]
        assert display_defaults["simulatedDimmingEnabled"] is False and display_defaults["photoAlignment"] == "bottom"
        display_patch = {"simulatedDimmingEnabled": True, "simulatedDimmingHours": 2, "dimmingReturnEnabled": False, "dimmingReturnMinutes": 60, "photoAlignment": "top"}
        request("PATCH", "/api/admin/frames/"+mid, {"settings": display_patch}, token)
        assert all(request("GET", "/api/frame/settings", bearer=mt)["settings"][key] == value for key,value in display_patch.items())
        request("PATCH", "/api/admin/frames/"+mid, {"settings": {"simulatedDimmingHours": 7}}, token, expected=400)
        reset_display = {key: display_defaults[key] for key in display_patch}
        result = request("POST", "/api/frame/settings", {"changes": reset_display, "expected": display_patch}, mt)
        assert set(result["accepted"]) == set(display_patch) and result["settings"]["brightness"] == display_defaults["brightness"]
        report = {"phase": "dimming", "percent": 50, "brightness": 35, "status": "Simulation 50% complete"}
        request("POST", "/api/frame/heartbeat", {"dimming": report}, mt, expected=204)
        assert request("GET", "/api/admin/frames/"+mid, bearer=token)["heartbeat"]["dimming"] == report
        request("POST", "/api/frame/heartbeat", {"dimming": dict(report,percent=101)}, mt, expected=400)
        assert request("GET", "/api/frame/settings", bearer=dt)["settings"]["simulatedDimmingEnabled"] is False
        checks.append("dimming and alignment defaults/settings sync without changing normal brightness, report bounded progress, isolate devices and reject invalid durations/status")
        overrides = {DEFAULT_SOURCE: {"alignment": "top", "fit": "contain"}}
        changed_overrides = request("POST", "/api/frame/settings", {"changes": {"libraryOverrides": {DEFAULT_SOURCE: dict(overrides[DEFAULT_SOURCE], order="chronological")}}, "expected": {"libraryOverrides": {}}}, mt)
        assert changed_overrides["accepted"] == ["libraryOverrides"]
        assert request("GET", "/api/admin/frames/"+mid, bearer=token)["settings"]["libraryOverrides"] == overrides
        assert request("GET", "/api/frame/settings", bearer=dt)["settings"]["libraryOverrides"] == {}
        request("PATCH", "/api/admin/frames/"+mid, {"settings": {"libraryOverrides": {DEFAULT_SOURCE: {"fit": "stretch"}}}}, token, expected=400)
        request("POST", "/api/frame/settings", {"changes": {"libraryOverrides": {}}, "expected": {"libraryOverrides": {DEFAULT_SOURCE: dict(overrides[DEFAULT_SOURCE], order="chronological")}}}, mt)
        checks.append("presentation overrides discard legacy order fields, synchronize legacy expected values, preserve main settings, isolate frames and reject unsupported fit")
        request("GET","/api/frame/weather",bearer=token,expected=401)
        request("GET","/api/frame/weather",bearer=mt,edge_value=None,expected=403)
        assert request("GET","/api/frame/weather",bearer=mt)["enabled"] is False
        clock=request("POST","/api/frame/settings",{"changes":{"showClock":True,"clockFormat":"time-24","clockTextSize":34},"expected":{"showClock":False,"clockFormat":"full-12","clockTextSize":26}},mt)
        assert clock["settings"]["showClock"] is True and clock["settings"]["clockTextSize"]==34
        assert request("GET","/api/frame/settings",bearer=dt)["settings"]["showClock"] is False
        request("POST","/api/frame/settings",{"changes":{"weatherLatitude":91},"expected":{"weatherLatitude":0}},mt,expected=400)
        request("POST","/api/frame/settings",{"changes":{"showClock":False,"clockFormat":"full-12","clockTextSize":26},"expected":{"showClock":True,"clockFormat":"time-24","clockTextSize":34}},mt)
        checks.append("weather/clock endpoints preserve device authentication and isolation, validate geographic bounds, save boolean settings and avoid upstream requests when disabled")
        assert mom["frame"]["settings"]["fit"] == "cover"
        assert dad["frame"]["settings"]["fit"] == "cover"
        assert mom["frame"]["settings"]["cacheBudgetBytes"] == 512 * 1024**2
        for value in [64 * 1024**2 - 1, 16 * 1024**3 + 1, -1, 1.5, None]:
            request("PATCH", "/api/admin/frames/" + mid, {"settings": {"cacheBudgetBytes": value}}, token, expected=400)
        for value in [64 * 1024**2, 16 * 1024**3]:
            assert request("PATCH", "/api/admin/frames/" + mid, {"settings": {"cacheBudgetBytes": value}}, token)["settings"]["cacheBudgetBytes"] == value
        request("PATCH", "/api/admin/frames/" + mid, {"settings": {"fit": "contain"}}, token)
        preserved_fit = request("PATCH", "/api/admin/frames/" + mid, {"settings": {"brightness": 70}}, token)
        assert preserved_fit["settings"]["fit"] == "contain"
        assert "tokenHash" not in json.dumps(mom)
        request("GET", "/api/admin/frames", bearer=mt, expected=401)
        request("GET", "/api/frame/manifest?token=" + mt, expected=401)
        checks.append("admin/device separation; no query-token authentication; missing/wrong proxy header denied")

        request("PATCH", "/api/admin/frames/" + mid, {"albumIds": [ALBUM1]}, token)
        request("PATCH", "/api/admin/frames/" + did, {"photoIds": [PHOTO2]}, token)
        for property, value, message in [
            ("albumIds", [ALBUM1] * 201, "Select at most 200 whole albums per frame; this request contains 201."),
            ("photoIds", [PHOTO1] * 1001, "Select at most 1000 direct photo choices per frame; this request contains 1001."),
            ("albumIds", None, "albumIds must be an array of identifiers."),
            ("photoIds", {}, "photoIds must be an array of identifiers."),
        ]:
            failure = request("PATCH", "/api/admin/frames/" + mid, {property: value}, token, expected=400)
            assert failure["error"] == message
            unchanged = request("GET", "/api/admin/frames/" + mid, bearer=token)
            assert unchanged["albumIds"] == [ALBUM1] and unchanged["photoIds"] == []
        assert [p["id"] for p in request("GET", "/api/frame/manifest", bearer=mt)["photos"]] == [PHOTO1]
        assert [p["id"] for p in request("GET", "/api/frame/manifest", bearer=dt)["photos"]] == [PHOTO2]
        data, headers = request("GET", "/api/frame/photos/" + PHOTO1, bearer=mt, raw=True)
        assert data[:8] == b"\x89PNG\r\n\x1a\n" and headers["Content-Type"] == "image/png"
        assert headers["Cache-Control"] == "no-store"
        request("GET", "/api/frame/photos/" + PHOTO2, bearer=mt, expected=404)
        request("GET", "/api/frame/photos/" + PHOTO1, bearer=dt, expected=404)
        request("GET", "/api/admin/library/photos/" + VIDEO + "/thumbnail", bearer=token, expected=404)
        request("PATCH", "/api/admin/frames/" + mid, {"photoIds": [VIDEO]}, token, expected=400)
        request("PATCH", "/api/admin/frames/" + mid, {"photoIds": [1]}, token, expected=400)
        request("PATCH", "/api/admin/frames/" + mid, {"settings": {"brightness": 101}}, token, expected=400)
        request("PATCH", "/api/admin/frames/" + mid, {"settings": {"timezone": "not/a/zone"}}, token, expected=400)
        request("PATCH", "/api/admin/frames/" + mid, {"settings": {"intervalSeconds": 5, "sleepStart": "00:00", "sleepEnd": "00:00"}}, token)
        checks.append("independent album/photo assignments; cross-frame media denied; raster PNG; video and invalid settings rejected")
        online = request("GET", "/api/frame/manifest?protocol=3", bearer=mt)
        assert online["protocolVersion"] == 3 and online["playback"]["total"] == 1
        cursor = {"collectionId": online["collectionId"], "scope": online["playback"]["scope"], "seed": "a" * 32}
        selection = request("POST", "/api/frame/playback", cursor, mt)
        assert selection["photo"]["id"] == PHOTO1
        request("GET", selection["photo"]["imageUrl"], bearer=mt, raw=True)
        request("GET", selection["photo"]["imageUrl"], bearer=dt, expected=409)
        request("POST", "/api/frame/playback", cursor, token, expected=401)
        request("POST", "/api/frame/playback", cursor, mt, edge_value=None, expected=403)
        request("POST", "/api/frame/playback", dict(cursor, scope="stale"), mt, expected=409)
        request("GET", selection["photo"]["imageUrl"].replace(PHOTO1, PHOTO2), bearer=mt, expected=404)
        exhausted = request("POST", "/api/frame/playback", dict(cursor, after=PHOTO1), mt)
        assert exhausted["exhausted"] is True and exhausted["photo"] is None
        retained = request("GET", "/api/frame/manifest?protocol=3&online=" + PHOTO1, bearer=mt)
        assert retained["playback"]["checkedIds"] == [PHOTO1] and retained["playback"]["retained"][0]["id"] == PHOTO1
        checks.append("online playback requires device and edge credentials, validates collection/scope, authorizes only assigned media and supports bounded retained-file revalidation")
        secondary = request("GET", "/api/frame/manifest?protocol=3&secondary="+PHOTO1+","+PHOTO2, bearer=mt)["playback"]
        assert secondary["secondaryCheckedIds"] == [PHOTO1, PHOTO2] and [p["id"] for p in secondary["secondaryRetained"]] == [PHOTO1]
        request("GET", "/api/frame/manifest?protocol=3&secondary="+",".join([PHOTO1]*49), bearer=mt, expected=400)
        checks.append("secondary revalidation checks bounded48-ID batches and returns metadata only for currently assigned photos")

        fixture_manifest, fixture_photo = wait_focus(mt, 0.25)
        assert len(fixture_photo["mediaRevision"]) == 64 and "&mediaRevision=" in fixture_photo["imageUrl"]
        request("GET", fixture_photo["imageUrl"].replace(fixture_photo["mediaRevision"], "a" * 64), bearer=mt, expected=409)
        request("GET", "/api/frame/photos/" + PHOTO1 + "?collectionId=" + fixture_manifest["collectionId"], bearer=mt, raw=True)
        checks.append("anonymous optional focus enriches asynchronously; revision-bound media rejects stale versions while legacy clients retain photo access")

        watch = request("POST", "/api/admin/frames", {"name": "Static photo fixture"}, token, expected=201)
        wid, wt = watch["frame"]["id"], watch["token"]
        path = "/api/admin/frames/" + wid
        choice = watch["frame"]["sourceId"] + "~" + ALBUM1
        request("PATCH", path, {"settings": {"latestAlbum": DEFAULT_SOURCE+"~"+ALBUM3}}, token, expected=400)
        request("PATCH", path, {"settings": {"latestAlbum": ALBUM2+"~"+ALBUM1}}, token, expected=400)
        request("GET", path+"/latest-album?choice="+choice, bearer=wt, expected=401)
        assert request("GET", path+"/latest-album?choice="+choice, bearer=token)["scope"] == "album"
        request("PATCH", path, {"settings": {"latestAlbum":choice},"expectedLatestAccess":"selected"}, token, expected=409)
        grant=request("PATCH", path, {"settings":{"order":"latest","latestAlbum":choice},"expectedLatestAccess":"album"}, token)
        assert grant["latestAccess"]=="album" and not grant["albumIds"] and not grant["photoIds"]
        def static_view():
            return request("GET","/api/frame/manifest?protocol=3",bearer=wt)
        assert request("GET","/api/frame/manifest?protocol=2",bearer=wt)["photos"] == []
        single=static_view()
        assert [p["id"] for p in single["photos"]]==[PHOTO1] and single["playback"]["latestId"]==PHOTO1
        old_url=single["photos"][0]["imageUrl"]
        request("GET",old_url,bearer=wt,raw=True)
        request("POST","/api/frame/playback-order",{"order":"shuffle"},wt)
        assert static_view()["photos"]==[]
        request("GET",old_url,bearer=wt,expected=404)
        request("POST","/api/frame/playback-order",{"order":"latest"},wt)
        assert static_view()["playback"]["latestId"]==PHOTO1
        request("PATCH",path,{"settings":{"latestAlbum":""}},token)
        assert static_view()["playback"]["total"]==0
        checks.append("Admin-only static grant for an unassigned album expires outside Latest Only and never edits regular assignments")
        request("PATCH", path, {"albumIds": [ALBUM1], "settings": {"latestAlbum": choice, "maxCachePhotos": 1}}, token)
        request("POST", "/api/frame/settings", {"changes": {"latestAlbum": ""}, "expected": {"latestAlbum": choice}}, wt, expected=400)
        request("POST", "/api/frame/playback-order", {"order": "latest"}, wt)
        def latest_manifest():
            return request("GET", "/api/frame/manifest?protocol=3", bearer=wt)
        frozen = latest_manifest()
        winner = frozen["playback"]["latestId"]
        assert winner and frozen["playback"]["total"] == 1 and frozen["photos"][0]["id"] == winner
        assert frozen["settings"]["latestAlbum"] == choice == frozen["playback"]["latestAlbum"]
        assert latest_manifest()["playback"]["latestId"] == winner
        request("GET", frozen["photos"][0]["imageUrl"], bearer=wt, raw=True)
        request("PATCH", path, {"albumIds": [], "photoIds": [PHOTO2]}, token)
        assert latest_manifest()["playback"]["total"] == 0
        request("PATCH", path, {"settings": {"latestAlbum": ""}}, token)
        assert latest_manifest()["playback"]["latestId"] == PHOTO2
        request("DELETE", path, bearer=token, expected=204)
        checks.append("Latest Only pins one photo, rejects unknown albums and device picker edits, waits on revocation and supports assigned-only playback")
        hidden_frame = request("POST", "/api/admin/frames", {"name": "Hidden-photo fixture"}, token, expected=201)
        hid, ht = hidden_frame["frame"]["id"], hidden_frame["token"]
        request("PATCH", "/api/admin/frames/" + hid, {"photoIds": [PHOTO1, PHOTO2], "settings": {"maxCachePhotos": 1}}, token)
        full = request("GET", "/api/frame/manifest?protocol=3", bearer=ht)
        assert len(full["photos"]) == 1 and full["playback"]["total"] == 2
        deck = {"collectionId": full["collectionId"], "scope": full["playback"]["scope"], "seed": "b" * 32}
        played = []
        for _ in range(2):
            page = request("POST", "/api/frame/playback", deck, ht)
            played.append(page["photo"]["id"])
            request("GET", page["photo"]["imageUrl"], bearer=ht, raw=True)
            deck["after"] = page["photo"]["id"]
        assert set(played) == {PHOTO1, PHOTO2}
        assert request("POST", "/api/frame/playback", deck, ht)["exhausted"] is True
        checks.append("full online deck and authenticated media include both assigned photos although offline cache target is one, without repeats")
        request("POST", "/api/frame/playback-order", {"order": "today"}, ht)
        daily = request("GET", "/api/frame/manifest?protocol=3", bearer=ht)
        assert daily["settings"]["order"] == "today" and daily["playback"]["dateKey"]
        assert daily["photos"][0]["id"] == full["photos"][0]["id"], "Today must preserve the existing offline sample"
        assert daily["playback"]["total"] == 0, "Historical fixture photos are not today's captures"
        daily_cursor = {"collectionId": daily["collectionId"], "scope": daily["playback"]["scope"], "seed": "c" * 32}
        empty_day = request("POST", "/api/frame/playback", daily_cursor, ht)
        assert empty_day["exhausted"] is True and empty_day["photo"] is None
        request("POST", "/api/frame/playback", deck, ht, expected=409)
        request("GET", page["photo"]["imageUrl"], bearer=ht, expected=409)
        request("POST", "/api/frame/playback-order", {"order": "shuffle"}, ht)
        checks.append("Today settings/date persist, preserve the offline sample, wait on empty days and reject stale online scope media/cursors")
        hm = request("GET", "/api/frame/manifest", bearer=ht)
        hc, first_photo = hm["collectionId"], hm["photos"][0]
        first_id = first_photo["id"]
        second_id = PHOTO2 if first_id == PHOTO1 else PHOTO1
        assert hm["hiddenState"] == {"version": 0, "entries": []}
        request("POST", "/api/frame/hidden", {"collectionId": hc, "photoId": first_id}, ht, expected=400)
        request("POST", "/api/frame/hidden", {"collectionId": hc, "photoId": VIDEO, "hidden": True}, ht, expected=404)
        request("POST", "/api/frame/hidden", {"collectionId": DEFAULT_SOURCE, "photoId": first_id, "hidden": True}, ht, expected=409)
        desired_hide = {"collectionId": hc, "photoId": first_id, "hidden": True}
        ack = request("POST", "/api/frame/hidden", desired_hide, ht)
        assert ack == {"collectionId": hc, "hiddenVersion": 1, "photoId": first_id, "hidden": True}
        assert request("POST", "/api/frame/hidden", desired_hide, ht) == ack
        hm = request("GET", "/api/frame/manifest", bearer=ht)
        assert [p["id"] for p in hm["photos"]] == [second_id], "Hidden photos must not consume the candidate cap"
        assert hm["hiddenState"] == {"version": 1, "entries": [{"id": first_id, "available": True}]}
        request("GET", first_photo["imageUrl"], bearer=ht, expected=404)
        request("GET", "/api/frame/photos/" + first_id, bearer=dt if first_id == PHOTO2 else mt, raw=True)
        page = request("GET", "/api/frame/hidden?collectionId=" + hc, bearer=ht)
        item = page["items"][0]
        assert page["total"] == 1 and item["available"] and item["id"] == first_id
        assert request("GET", item["previewUrl"], bearer=ht, raw=True)[0][:8] == b"\x89PNG\r\n\x1a\n"
        request("GET", item["previewUrl"], bearer=dt if first_id == PHOTO2 else mt, expected=404)
        request("GET", item["previewUrl"].replace(item["mediaRevision"], "a" * 64), bearer=ht, expected=409)
        request("GET", item["previewUrl"].replace(hc, DEFAULT_SOURCE), bearer=ht, expected=409)
        request("GET", "/api/frame/hidden?collectionId=" + hc, bearer=token, expected=401)
        request("GET", "/api/frame/hidden?collectionId=" + hc + "&limit=13", bearer=ht, expected=400)
        request("GET", "/api/frame/hidden?collectionId=" + hc + "&offset=-1", bearer=ht, expected=400)
        second_hide = {"collectionId": hc, "photoId": second_id, "hidden": True}
        with concurrent.futures.ThreadPoolExecutor(max_workers=2) as pool:
            acknowledgements = list(pool.map(lambda _: request("POST", "/api/frame/hidden", second_hide, ht), range(2)))
        assert all(a["hiddenVersion"] == 2 for a in acknowledgements), "Concurrent identical desired states must change version once"
        ordered = request("GET", "/api/frame/hidden?collectionId=" + hc, bearer=ht)
        assert [item["id"] for item in ordered["items"]] == [second_id, first_id]
        page = request("GET", "/api/frame/hidden?collectionId=" + hc + "&offset=1&limit=1", bearer=ht)
        assert page["items"][0]["id"] == first_id
        stop(); start()
        assert request("GET", "/api/frame/manifest", bearer=ht)["hiddenState"]["version"] == 2
        request("PATCH", "/api/admin/frames/" + hid, {"photoIds": [first_id]}, token)
        unavailable = request("GET", "/api/frame/hidden?collectionId=" + hc, bearer=ht)
        assert unavailable["hiddenVersion"] == 2 and unavailable["items"][0] == {"id": second_id, "available": False}
        request("GET", ordered["items"][0]["previewUrl"], bearer=ht, expected=404)
        assert request("POST", "/api/frame/hidden", second_hide, ht)["hiddenVersion"] == 2, "Existing hide retry may ack after unassignment"
        request("POST", "/api/frame/hidden", {**second_hide, "hidden": False}, ht)
        request("POST", "/api/frame/hidden", second_hide, ht, expected=404)
        unhide = request("POST", "/api/frame/hidden", {**desired_hide, "hidden": False}, ht)
        assert unhide["hiddenVersion"] == 4 and request("POST", "/api/frame/hidden", {**desired_hide, "hidden": False}, ht) == unhide
        assert request("GET", "/api/frame/manifest", bearer=ht)["photos"][0]["id"] == first_id
        unchanged_assignments = request("GET", "/api/admin/frames/" + hid, bearer=token)
        assert unchanged_assignments["photoIds"] == [first_id] and not any(k.startswith("hidden") for k in unchanged_assignments)
        request("POST", "/api/frame/hidden", desired_hide, ht)
        next_token = request("POST", "/api/admin/frames/" + hid + "/rotate-token", bearer=token)["token"]
        request("GET", "/api/frame/hidden?collectionId=" + hc, bearer=ht, expected=401)
        assert request("GET", "/api/frame/hidden?collectionId=" + hc, bearer=next_token)["total"] == 1, "Token rotation preserves preference but revokes old credential"
        request("DELETE", "/api/admin/frames/" + hid, bearer=token, expected=204)
        checks.append("per-frame hidden preferences filter before candidate cap; idempotent/concurrent desired states persist, gallery pagination and outside-cap previews stay authorized, unavailable metadata is redacted, unhide works after revocation, other frames/assignments remain unchanged")

        request("POST", "/api/frame/heartbeat", {"uptimeSeconds": 120, "appVersion": "test", "versionCode": 1, "cachedPhotos": 1, "freeBytes": 5000000, "isSleeping": False}, mt, expected=204)
        assert request("GET", "/api/admin/frames/" + mid, bearer=token)["online"] is True
        assert request("GET", "/api/admin/frames/" + did, bearer=token)["online"] is False
        assert request("GET", "/api/admin/frames/" + mid, bearer=token)["heartbeat"]["storageTotalBytes"] is None
        storage = {"storageTotalBytes": 10 * 1024**3, "storageAvailableBytes": 2 * 1024**3, "photoBytes": 512 * 1024**2, "photoStagingBytes": 3 * 1024**2, "cacheBudgetBytes": 1024**3, "cacheState": "budget-limited"}
        request("POST", "/api/frame/heartbeat", storage, mt, expected=204)
        recorded = request("GET", "/api/admin/frames/" + mid, bearer=token)["heartbeat"]
        assert all(recorded[key] == value for key, value in storage.items())
        for invalid in [{"photoBytes": -1}, {"cacheState": "unexpected"}, {"storageAvailableBytes": 20 * 1024**3}, {"photoStagingBytes": 8 * 1024**3}]:
            request("POST", "/api/frame/heartbeat", {**storage, **invalid}, mt, expected=400)
        assert request("GET", "/api/admin/frames/" + mid, bearer=token)["heartbeat"]["cacheState"] == "budget-limited"
        checks.append("per-frame byte budget defaults/range and optional coherent storage telemetry; older heartbeat stays compatible and invalid reports cannot replace last valid sample")
        secondary_report={**storage,"secondaryCacheBytes":1024**3,"secondaryCachePhotos":12000,"secondaryCacheAvailableBytes":1024**3,"secondaryCacheState":"full"}
        request("POST", "/api/frame/heartbeat", secondary_report, mt, expected=204)
        reported=request("GET", "/api/admin/frames/"+mid,bearer=token)["heartbeat"]
        assert all(reported[key]==value for key,value in secondary_report.items())
        for invalid in [{"secondaryCacheBytes":9*1024**3},{"secondaryCachePhotos":-1},{"secondaryCacheState":"wrong"}]:
            request("POST", "/api/frame/heartbeat", {**secondary_report,**invalid}, mt, expected=400)
        checks.append("secondary storage bytes/count/full status round-trip independently of primary count and reject inconsistent totals")

        request("PATCH", "/api/admin/frames/" + mid, {"albumIds": []}, token)
        request("GET", "/api/frame/photos/" + PHOTO1, bearer=mt, expected=404)
        assert request("GET", "/api/frame/manifest", bearer=mt)["photos"] == []
        request("PATCH", "/api/admin/frames/" + mid, {"photoIds": [PHOTO1]}, token)
        rotated = request("POST", "/api/admin/frames/" + mid + "/rotate-token", bearer=token)["token"]
        request("GET", "/api/frame/manifest", bearer=mt, expected=401)
        mt = rotated
        stop()
        start()
        assert request("GET", "/api/frame/manifest", bearer=mt)["photos"][0]["id"] == PHOTO1
        assert request("GET", "/api/frame/manifest", bearer=mt)["settings"]["fit"] == "contain"
        assert request("GET", "/api/frame/manifest", bearer=mt)["settings"]["cacheBudgetBytes"] == 16 * 1024**3
        state = (work / "data/state.json").read_text()
        assert all(secret not in state for secret in [token, edge, mt, dt])
        checks.append("heartbeats isolated; assignment removal immediate; token rotation immediate; durable state stores hashes only")

        code = request("POST", "/api/admin/frames/" + mid + "/enrollment", bearer=token)["code"]
        request("POST", "/api/enroll", {"code": code}, edge_value=None, expected=403)
        enrollment = request("POST", "/api/enroll", {"code": code})
        assert enrollment["frameId"] == mid
        request("POST", "/api/enroll", {"code": code}, expected=401)
        request("GET", "/api/frame/manifest", bearer=mt, expected=401)
        mt = enrollment["deviceToken"]
        request("GET", "/api/frame/manifest", bearer=mt)
        code = request("POST", "/api/admin/frames/" + did + "/enrollment", bearer=token)["code"]
        # Concurrent consumption: exactly one may succeed.
        def redeem():
            try:
                return request("POST", "/api/enroll", {"code": code})
            except AssertionError as e:
                assert ": 401 " in str(e), "Unexpected concurrent enrollment response"
                return None
        with concurrent.futures.ThreadPoolExecutor(max_workers=2) as pool:
            results = list(pool.map(lambda _: redeem(), range(2)))
        successes = [r for r in results if r is not None]
        assert len(successes) == 1
        dt = successes[0]["deviceToken"]
        checks.append("one-use enrollment rotates credentials atomically, including concurrent redemption")

        request("POST", "/api/admin/releases?versionCode=2&versionName=test", b"not an apk", token, expected=400)
        apk = io.BytesIO()
        with zipfile.ZipFile(apk, "w") as archive:
            archive.writestr("AndroidManifest.xml", b"synthetic structure test only")
            archive.writestr("classes.dex", b"synthetic structure test only")
        release = request("POST", "/api/admin/releases?versionCode=2&versionName=test", apk.getvalue(), token, expected=201)
        rid = release["id"]
        assert release["sha256"] == hashlib.sha256(apk.getvalue()).hexdigest()
        download = "/api/admin/releases/" + rid + "/download"
        request("GET", download, expected=401)
        request("GET", download, bearer=mt, expected=401)
        request("GET", download + "?token=" + token, expected=401)
        request("GET", "/api/admin/releases/not-a-guid/download", bearer=token, expected=400)
        request("GET", "/api/admin/releases/00000000-0000-0000-0000-000000000000/download", bearer=token, expected=404)
        downloaded, download_headers = request("GET", download, bearer=token, raw=True)
        assert downloaded == apk.getvalue()
        assert download_headers["Content-Type"] == "application/vnd.android.package-archive"
        assert "attachment" in download_headers["Content-Disposition"] and "Family-Frame-build-2.apk" in download_headers["Content-Disposition"]
        assert download_headers["Cache-Control"] == "no-store"
        assert int(download_headers["Content-Length"]) == release["sizeBytes"]
        assert hashlib.sha256(downloaded).hexdigest() == release["sha256"]
        checks.append("administrator-only APK download preserves exact release bytes/hash/size, attachment filename and no-store; device/query credentials rejected")
        assignment = "/api/admin/frames/" + mid
        trial = {"releaseId": rid, "allowUnapproved": True}
        trial_url = "/api/frame/releases/" + rid + "/apk"
        request("PATCH", assignment, trial, expected=401)
        request("PATCH", assignment, trial, mt, expected=401)
        request("PATCH", assignment, {"allowUnapproved": True}, token, expected=400)
        request("PATCH", assignment, {"releaseId": None, "allowUnapproved": True}, token, expected=400)
        request("PATCH", assignment, {"releaseId": rid}, token, expected=409)
        assert request("GET", "/api/frame/update", bearer=mt)["update"] is None
        pinned = request("PATCH", assignment, trial, token)
        assert pinned["updatePinned"] and pinned["testReleaseId"] == rid
        assert request("GET", "/api/frame/manifest", bearer=mt)["update"]["id"] == rid
        assert request("GET", "/api/frame/update", bearer=mt)["update"]["downloadUrl"] == trial_url
        assert request("GET", trial_url, bearer=mt, raw=True)[0] == apk.getvalue()
        assert request("GET", "/api/frame/update", bearer=dt)["update"] is None
        request("GET", trial_url, bearer=dt, expected=404)
        assert not next(r for r in request("GET", "/api/admin/releases", bearer=token) if r["id"] == rid)["approved"]
        unpinned = request("PATCH", assignment, {"releaseId": None}, token)
        assert not unpinned["updatePinned"] and unpinned.get("testReleaseId") is None
        request("GET", trial_url, bearer=mt, expected=404)
        assert request("GET", "/api/frame/update", bearer=mt)["update"] is None
        checks.append("only an explicit administrator test pin offers an unapproved APK, scoped to one frame until unassigned")
        request("PATCH", assignment, trial, token)
        request("POST", "/api/admin/releases/" + rid + "/approve", {}, bearer=mt, expected=401)
        assert request("POST", "/api/admin/releases/" + rid + "/approve", {}, token)["approved"]
        assert request("GET", "/api/frame/manifest", bearer=mt)["update"]["id"] == rid
        payload, _ = request("GET", "/api/frame/releases/" + rid + "/apk", bearer=mt, raw=True)
        assert payload == apk.getvalue()
        assert request("GET", "/api/frame/update", bearer=dt)["update"]["id"] == rid
        request("PATCH", "/api/admin/frames/" + mid, {"releaseId": None}, token)
        assert request("GET", "/api/frame/update", bearer=mt)["update"]["id"] == rid
        source = request("GET", "/api/admin/release-source", bearer=token)
        assert not source["settings"]["enabled"]
        request("PUT", "/api/admin/release-source", {"enabled":True,"repository":"https://evil.test/repo","checkIntervalMinutes":60}, token, expected=400)
        request("GET", "/api/admin/release-source", bearer=mt, expected=401)
        checks.append("normal followers only receive the latest approved APK, explicit pin and return-to-follow work; source settings require admin and reject arbitrary URLs")

        # Rate limit after all successful enrollment checks.
        limited = False
        for _ in range(14):
            try:
                request("POST", "/api/enroll", {"code": "AAAAAAAAAAAA"}, expected=401)
            except AssertionError as e:
                assert ": 429 " in str(e)
                limited = True
                break
        assert limited
        request("DELETE", "/api/admin/frames/" + did, bearer=token, expected=204)
        request("GET", "/api/frame/manifest", bearer=dt, expected=401)
        checks.append("enrollment rate limiting and frame deletion revoke access")

        # Simulate a real single-account v1 database, then verify automatic migration.
        missing_fit = request("POST", "/api/admin/frames", {"name": "Legacy missing fit"}, token, expected=201)["frame"]["id"]
        stop()
        state_path = work / "data/state.json"
        old_state = json.loads(state_path.read_text())
        old_state["schemaVersion"] = 1
        old_state.pop("sources")
        for frame in old_state["frames"]:
            frame.pop("sourceId")
            if frame["id"] == missing_fit:
                frame["settings"].pop("fit")
                frame["settings"].pop("cacheBudgetBytes")
                frame["albumAssignedAt"] = None
                frame.pop("photoAssignedAt", None)
        state_path.write_text(json.dumps(old_state))
        start()
        source_list = request("GET", "/api/admin/sources", bearer=token)
        assert source_list == [{"id": DEFAULT_SOURCE, "name": "Your Immich library", "isDefault": True, "configured": True}]
        assert request("GET", "/api/admin/frames/" + mid, bearer=token)["sourceId"] == DEFAULT_SOURCE
        assert request("GET", "/api/admin/frames/" + mid, bearer=token)["settings"]["fit"] == "contain"
        assert request("GET", "/api/admin/frames/" + missing_fit, bearer=token)["settings"]["fit"] == "cover"
        assert request("GET", "/api/admin/frames/" + missing_fit, bearer=token)["settings"]["cacheBudgetBytes"] == 512 * 1024**2
        request("DELETE", "/api/admin/frames/" + missing_fit, bearer=token, expected=204)
        checks.append("new frames and legacy missing fit default to Fill; explicit Fit survives unrelated patches, restart and migration")
        first_collection = request("GET", "/api/frame/manifest", bearer=mt)["collectionId"]
        assert json.loads(state_path.read_text())["schemaVersion"] == 4
        if os.name != "nt":
            assert state_path.stat().st_mode & 0o777 == 0o600
        stop()
        start()
        assert request("GET", "/api/frame/manifest", bearer=mt)["collectionId"] == first_collection
        request("DELETE", "/api/admin/sources/" + DEFAULT_SOURCE, bearer=token, expected=409)
        request("PATCH", "/api/admin/sources/" + DEFAULT_SOURCE, {"apiKey": "too-short"}, token, expected=400)
        checks.append("v1 state migrates to default source/schema2 without losing assignments; collection ID stable across restart; default source protected")

        # Real adapter exercised against an isolated mock of current Immich v3.3 APIs.
        stop()
        api_key, source_header = secrets.token_hex(32), secrets.token_hex(32)
        other_key, rotated_key, invalid_key = secrets.token_hex(32), secrets.token_hex(32), secrets.token_hex(32)
        source_secrets.extend([api_key, other_key, rotated_key, invalid_key, source_header])
        accounts = {api_key: "default", other_key: "other", rotated_key: "rotated"}
        many_albums = ["00000000-0000-0000-0000-" + str(1000 + i).zfill(12) for i in range(201)]
        calls = []
        behavior = {"redirect": False, "missing": False, "invalidPage": False}
        preview_entered, preview_release = threading.Event(), threading.Event()
        hidden = "00000000-0000-0000-0000-000000000203"
        trashed = "00000000-0000-0000-0000-000000000204"
        explicit_old, new_scan, recent_capture, scan_tie, legacy_date = [
            "00000000-0000-0000-0000-000000000" + str(i) for i in range(301, 306)]
        dated_assets = {
            explicit_old: {"fileCreatedAt": "1950-01-01T12:00:00Z", "createdAt": "2020-01-01T12:00:00Z"},
            new_scan: {"fileCreatedAt": "1940-01-01T12:00:00Z", "createdAt": "2026-12-05T12:00:00Z"},
            recent_capture: {"fileCreatedAt": "2026-11-01T12:00:00Z", "createdAt": "2026-11-01T12:00:00Z"},
            scan_tie: {"fileCreatedAt": "1990-01-01T12:00:00Z", "createdAt": "2026-12-05T12:00:00Z"},
            legacy_date: {"fileCreatedAt": "2026-09-01T12:00:00Z"},
        }
        def asset(asset_id, **extra):
            return {"id": asset_id, "type": "IMAGE", "fileCreatedAt": "2026-01-01T12:00:00Z", "fileModifiedAt": "2026-01-01T12:00:00Z", "updatedAt": "2026-01-02T12:00:00Z", "checksum": "AAAAAAAAAAAAAAAAAAAAAAAAAAA=", "thumbhash": "fixture-hash", "width": 640, "height": 400, "isEdited": False, **dated_assets.get(asset_id, {}), **extra}
        class MockImmich(http.server.BaseHTTPRequestHandler):
            # Match Immich's persistent HTTP/1.1 responses. The old default 1.0
            # fixture repeatedly closed sockets; concurrent enrichment exposed
            # intermittent Windows WSAECONNABORTED (10053) reads even on passing runs.
            protocol_version = "HTTP/1.1"
            def log_message(self, *_):
                pass
            def send(self, status, value=None, content_type="application/json"):
                if self.path.startswith("/api/"):
                    fields = ("id", "checksum", "updatedAt", "fileModifiedAt", "thumbhash", "width", "height", "isEdited")
                    audit.append({"at": time.monotonic(), "account": getattr(self, "account", None), "path": self.path, "status": status,
                                  "behavior": dict(behavior), "asset": {k: value.get(k) for k in fields} if isinstance(value, dict) else None,
                                  "faceCount": len(value) if isinstance(value, list) else None})
                body = json.dumps(value).encode() if content_type == "application/json" else value
                self.send_response(status)
                self.send_header("Content-Type", content_type)
                self.send_header("Content-Length", str(len(body)))
                self.end_headers()
                self.wfile.write(body)
            def credentials(self):
                self.account = accounts.get(self.headers.get("x-api-key"))
                if self.account is None:
                    self.send(401, {"error": "Invalid key"})
                    return False
                assert self.headers.get("x-test-proxy") == source_header
                assert self.headers.get("Authorization") is None
                assert self.headers.get("x-frame-client") is None
                calls.append((self.command, self.path))
                return True
            def do_GET(self):
                if not self.credentials():
                    return
                if self.path == "/api/albums":
                    self.send(200, [{"id": ALBUM1, "albumName": self.account + " album", "assetCount": 5}] + ([{"id": ALBUM2, "albumName": "Invalid page test", "assetCount": 1}, {"id": ALBUM3, "albumName": "Freshness test", "assetCount": 5}] + [{"id": album, "albumName": "Selection boundary", "assetCount": 0} for album in many_albums] if self.account == "default" else []))
                elif self.path.startswith("/api/albums?assetId="):
                    self.send(200, [{"id": ALBUM1, "albumName": "Christmas - 2024"}])
                elif self.path.startswith("/api/albums/"):
                    # Current API intentionally has no assets property.
                    self.send(403 if self.account != "default" and self.path.endswith(ALBUM2) else 200, {"id": self.path.rsplit("/", 1)[1], "albumName": self.account + " album", "assetCount": 5})
                elif self.path.startswith("/api/faces?id="):
                    x = {"default": 64, "other": 384, "rotated": 192}[self.account]
                    self.send(200, [{"id": "PRIVATE FACE ID", "person": {"id": "PRIVATE PERSON ID", "name": "PRIVATE PERSON NAME"}, "imageWidth": 640, "imageHeight": 400, "boundingBoxX1": x, "boundingBoxY1": 40, "boundingBoxX2": x + 64, "boundingBoxY2": 160}])
                elif "/thumbnail?size=preview" in self.path:
                    if behavior.get("blockPreviewAccount") == self.account:
                        preview_entered.set()
                        assert preview_release.wait(10), "Concurrent rotation test timed out"
                    if behavior["redirect"]:
                        self.send_response(302)
                        self.send_header("Location", "/credential-sink")
                        self.send_header("Content-Length", "0")
                        self.end_headers()
                    else:
                        self.send(200, data if self.account == "default" else data + self.account.encode(), "image/png")
                elif self.path.startswith("/api/assets/"):
                    self.send(404 if behavior["missing"] or (self.account != "default" and self.path.endswith(PHOTO2)) else 200, asset(self.path.rsplit("/", 1)[1], exifInfo={"description": self.account}))
                else:
                    self.send(500, {"error": "Unexpected endpoint"})
            def do_POST(self):
                if not self.credentials():
                    return
                assert self.path == "/api/search/metadata", "Adapter attempted a modifying POST"
                # HttpClient.JsonContent may use HTTP/1.1 chunked framing.
                if self.headers.get("Transfer-Encoding", "").lower() == "chunked":
                    chunks = bytearray()
                    while True:
                        size = int(self.rfile.readline().split(b";", 1)[0].strip(), 16)
                        assert len(chunks) + size < 65536
                        if size == 0:
                            while self.rfile.readline().strip():
                                pass
                            break
                        chunks.extend(self.rfile.read(size))
                        assert self.rfile.read(2) == b"\r\n"
                    payload = json.loads(chunks)
                else:
                    payload = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
                if "filter" in payload:
                    assert payload["filter"]["type"] == {"eq": "IMAGE"}
                    assert payload["filter"]["or"] == [{"originalPath": {"startsWith": "/data/library/"}}, {"originalPath": {"startsWith": "/data/upload/"}}]
                    assert payload["filter"]["visibility"] == {"notIn": ["hidden", "locked"]}
                    assert "albumIds" not in payload and "withDeleted" not in payload
                    self.send(200, {"assets": {"items": [asset(PHOTO1, originalPath="/data/library/synthetic-user/photo.jpg")], "nextCursor": None}})
                    return
                assert payload["albumIds"] in [[ALBUM1], [ALBUM2], [ALBUM3]]
                assert payload["type"] == "IMAGE" and payload["withDeleted"] is False
                assert payload["isOffline"] is False
                if self.account != "default":
                    assert payload["albumIds"] == [ALBUM1]
                    self.send(200, {"assets": {"items": [asset(PHOTO1, exifInfo={"description": self.account})], "nextPage": None}})
                elif payload["albumIds"] == [ALBUM2]:
                    self.send(200, {"assets": {"items": [], "nextPage": "1"}})
                elif payload["albumIds"] == [ALBUM3]:
                    # Deliberately unsorted, with a duplicate also shared individually.
                    self.send(200, {"assets": {"items": [asset(i) for i in [recent_capture, scan_tie, explicit_old, legacy_date, new_scan, explicit_old]], "nextPage": None}})
                elif payload["page"] == 1:
                    self.send(200, {"assets": {"items": [asset(PHOTO1), asset(VIDEO, type="VIDEO"), asset(hidden, visibility="hidden"), asset(trashed, isTrashed=True)], "nextPage": "2"}})
                elif payload["page"] == 2:
                    self.send(200, {"assets": {"items": [asset(PHOTO2)], "nextPage": None}})
                else:
                    raise AssertionError("Unexpected pagination")
        class MockServer(http.server.ThreadingHTTPServer):
            def handle_error(self, request, client_address):
                # The client deliberately cancels pooled upstream requests in these tests.
                if not isinstance(sys.exc_info()[1], (ConnectionResetError, BrokenPipeError)):
                    super().handle_error(request, client_address)

        upstream = MockServer(("127.0.0.1", 0), MockImmich)
        threading.Thread(target=upstream.serve_forever, daemon=True).start()
        env.update({"Frame__Mode": "Immich", "Frame__ImmichUrl": "http://127.0.0.1:" + str(upstream.server_port), "Frame__ImmichApiKey": api_key, "Frame__AllowImmichHttp": "true", "Frame__ImmichHeaders__x-test-proxy": source_header})
        start()
        assert request("GET", "/api/admin/health", bearer=token)["immichReachable"] is True
        mock_photos = request("GET", "/api/admin/library/photos?albumId=" + ALBUM1, bearer=token)
        assert [p["id"] for p in mock_photos] == [PHOTO1, PHOTO2]
        assert sum(method == "POST" for method, _ in calls) == 2
        request("GET", "/api/admin/library/photos?albumId=" + ALBUM2, bearer=token, expected=502)
        request("PATCH", "/api/admin/frames/" + mid, {"photoIds": [], "albumIds": [ALBUM1]}, token)
        request("GET", "/api/frame/photos/" + PHOTO1, bearer=mt, raw=True)
        behavior["redirect"] = True
        request("GET", "/api/frame/photos/" + PHOTO1, bearer=mt, expected=502)
        assert not any(path == "/credential-sink" for _, path in calls)
        behavior["redirect"] = False
        behavior["missing"] = True
        request("GET", "/api/frame/photos/" + PHOTO1, bearer=mt, expected=404)
        checks.append("Immich v3.3 album details without assets; scoped read-only paginated search; video/hidden/trash filtering; malformed pagination fails closed")
        checks.append("upstream credentials isolated from device tokens; redirects never followed; source photo revocation checked before media")
        behavior["missing"] = False

        large = request("POST", "/api/admin/frames", {"name": "Album limit fixture"}, token, expected=201)
        large_id = large["frame"]["id"]
        # Distinct IDs isolate this test from the intentional revocation above:
        # PHOTO1 is correctly negative-cached for25 seconds after its404.
        large_direct = ["00000000-0000-0000-0000-000000000401", "00000000-0000-0000-0000-000000000402"]
        request("PATCH", "/api/admin/frames/" + large_id, {"photoIds": large_direct}, token)
        for size in (58, 200):
            before = len(calls)
            saved = request("PATCH", "/api/admin/frames/" + large_id, {"albumIds": many_albums[:size]}, token)
            assert saved["albumIds"] == many_albums[:size] and saved["photoIds"] == large_direct
            assert calls[before:] == [("GET", "/api/albums")], "Saving albums validates the source list once without crawling each album"
            assert saved["settings"]["maxCachePhotos"] == 500
        failure = request("PATCH", "/api/admin/frames/" + large_id, {"albumIds": many_albums}, token, expected=400)
        assert failure["error"] == "Select at most 200 whole albums per frame; this request contains 201."
        stop(); start()
        persisted = request("GET", "/api/admin/frames/" + large_id, bearer=token)
        assert persisted["albumIds"] == many_albums[:200] and persisted["photoIds"] == large_direct
        request("DELETE", "/api/admin/frames/" + large_id, bearer=token, expected=204)
        checks.append("58 and 200 whole-album assignments save intact with two direct photos; 201 rejects precisely without mutation; settings/count cap preserved, one upstream list validation and restart persistence")

        freshness = request("POST", "/api/admin/frames", {"name": "Bounded freshness test"}, token, expected=201)
        fresh_id, fresh_token = freshness["frame"]["id"], freshness["token"]
        request("PATCH", "/api/admin/frames/" + fresh_id, {"albumIds": [ALBUM3], "photoIds": [explicit_old], "settings": {"maxCachePhotos": 2, "order": "chronological"}}, token)
        fresh_manifest = request("GET", "/api/frame/manifest", bearer=fresh_token)
        selected_ids = lambda manifest: [p["id"] for p in manifest["photos"]]
        selected = selected_ids(fresh_manifest)
        assert len(selected) == len(set(selected)) == 2
        assert fresh_manifest["settings"]["order"] == "chronological"
        assert [p["cachePriority"] for p in fresh_manifest["photos"]] == [0,1]
        assert selected_ids(request("GET", "/api/frame/manifest", bearer=fresh_token)) == selected
        omitted = next(i for i in [explicit_old,new_scan,scan_tie,recent_capture,legacy_date] if i not in selected)
        request("GET", "/api/frame/photos/" + omitted, bearer=fresh_token, expected=404)
        state_frame = lambda: next(f for f in json.loads(state_path.read_text())["frames"] if f["id"] == fresh_id)
        seed = state_frame()["cacheSelectionSeed"]
        request("POST", "/api/frame/playback-order", {"order":"on-this-day"}, token, expected=401)
        request("POST", "/api/frame/playback-order", {"order":"invalid"}, fresh_token, expected=400)
        assert request("POST", "/api/frame/playback-order", {"order":"on-this-day"}, fresh_token) == {"order":"on-this-day"}
        assert request("GET", "/api/admin/frames/"+fresh_id, bearer=token)["settings"]["order"] == "on-this-day"
        assert state_frame()["cacheSelectionSeed"] == seed
        request("POST", "/api/frame/playback-order", {"order":"shuffle"}, fresh_token)
        request("POST", "/api/frame/timezone", {"timezone":"America/Chicago"}, token, expected=401)
        request("POST", "/api/frame/timezone", {"timezone":"not-a-zone"}, fresh_token, expected=400)
        assert request("POST", "/api/frame/timezone", {"timezone":"America/Chicago"}, fresh_token) == {"timezone":"America/Chicago"}
        assert request("GET", "/api/admin/frames/"+fresh_id, bearer=token)["settings"]["timezone"] == "America/Chicago"
        assert state_frame()["cacheSelectionSeed"] == seed
        request("PATCH", "/api/admin/frames/" + fresh_id, {"settings":{"brightness":55}}, token)
        assert state_frame()["cacheSelectionSeed"] == seed
        assert selected_ids(request("GET", "/api/frame/manifest", bearer=fresh_token)) == selected
        request("PATCH", "/api/admin/frames/" + fresh_id, {"settings":{"maxCachePhotos":1}}, token)
        assert selected_ids(request("GET", "/api/frame/manifest", bearer=fresh_token)) == selected[:1]
        changed = request("PATCH", "/api/admin/frames/" + fresh_id, {"photoIds":[explicit_old,recent_capture],"settings":{"maxCachePhotos":5}}, token)
        assert "cacheSelectionSeed" not in changed
        assert state_frame()["cacheSelectionSeed"] != seed
        new_seed = state_frame()["cacheSelectionSeed"]
        all_ids = selected_ids(request("GET", "/api/frame/manifest", bearer=fresh_token))
        assert set(all_ids) == {explicit_old,new_scan,scan_tie,recent_capture,legacy_date}
        replace = {"collectionId":fresh_manifest["collectionId"], "photoId":all_ids[0]}
        request("POST", "/api/frame/cache/replace", replace, token, expected=401)
        request("POST", "/api/frame/cache/replace", {**replace,"collectionId":DEFAULT_SOURCE}, fresh_token, expected=409)
        assert request("POST", "/api/frame/cache/replace", replace, fresh_token) == {"removed":True}
        assert request("POST", "/api/frame/cache/replace", replace, fresh_token) == {"removed":True}
        assert state_frame()["cacheSelectionSeed"] == new_seed
        assert len(state_frame()["cacheSkippedPhotos"]) == 1
        assert "cacheSkippedPhotos" not in request("GET", "/api/admin/frames/"+fresh_id, bearer=token)
        assert selected_ids(request("GET", "/api/frame/manifest", bearer=fresh_token)) == all_ids[1:]
        request("GET", "/api/frame/photos/"+all_ids[0], bearer=fresh_token, expected=404)
        assert not state_frame().get("hiddenPhotos"), "Cache removal must not hide an Immich image"
        request("PATCH", "/api/admin/frames/" + fresh_id, {"photoIds":[recent_capture,explicit_old]}, token)
        assert state_frame()["cacheSelectionSeed"] == new_seed
        stop()
        start()
        assert state_frame()["cacheSelectionSeed"] == new_seed
        assert selected_ids(request("GET", "/api/frame/manifest", bearer=fresh_token)) == all_ids[1:]
        request("PATCH", "/api/admin/frames/" + fresh_id, {"albumIds":[],"photoIds":[]}, token)
        assert state_frame()["cacheSelectionSeed"] != new_seed
        assert state_frame()["cacheSkippedPhotos"] == []
        assert selected_ids(request("GET", "/api/frame/manifest", bearer=fresh_token)) == []
        request("GET", "/api/frame/photos/" + explicit_old, bearer=fresh_token, expected=404)
        request("DELETE", "/api/admin/frames/" + fresh_id, bearer=token, expected=204)
        checks.append("random unique capped sample stable across polls, settings, reorder and restart; assignment changes rotate private seed; outside-cap media and revoked selections denied")

        # The same upstream IDs deliberately resolve to different content/access for
        # different accounts: accidental shared caches would fail these assertions.
        request("GET", "/api/admin/sources", bearer=mt, expected=401)
        request("POST", "/api/admin/sources", {"name": "Invalid", "apiKey": invalid_key}, token, expected=502)
        assert len(request("GET", "/api/admin/sources", bearer=token)) == 1
        other = request("POST", "/api/admin/sources", {"name": "Other library", "apiKey": other_key}, token, expected=201)
        sid = other["id"]
        assert set(other) == {"id", "name", "isDefault", "configured"} and other["configured"]
        separate = request("POST", "/api/admin/frames", {"name": "Separate account", "sourceId": sid}, token, expected=201)
        fid, ft = separate["frame"]["id"], separate["token"]
        request("PATCH", "/api/admin/frames/" + fid, {"albumIds": [ALBUM2]}, token, expected=400)
        request("PATCH", "/api/admin/frames/" + fid, {"photoIds": [PHOTO2]}, token, expected=400)
        request("PATCH", "/api/admin/frames/" + fid, {"albumIds": [ALBUM1]}, token)
        default_manifest = request("GET", "/api/frame/manifest", bearer=mt)
        other_manifest = request("GET", "/api/frame/manifest", bearer=ft)
        assert len(default_manifest["photos"]) == 2 and len(other_manifest["photos"]) == 1
        assert other_manifest["photos"][0]["albumName"] == "other album"
        assert other_manifest["photos"][0]["description"] == "other"
        assert other_manifest["collectionId"] != default_manifest["collectionId"]
        _, default_photo = wait_focus(mt, 0.1)
        _, other_photo = wait_focus(ft, 0.6)
        assert default_photo["mediaRevision"] == other_photo["mediaRevision"], "Mock revisions deliberately collide across accounts"
        assert "PRIVATE" not in json.dumps([default_photo, other_photo])
        assert request("GET", "/api/frame/photos/" + PHOTO1, bearer=mt, raw=True)[0] == data
        assert request("GET", "/api/frame/photos/" + PHOTO1, bearer=ft, raw=True)[0] == data + b"other"
        request("GET", "/api/frame/photos/" + PHOTO2, bearer=ft, expected=404)
        assert request("GET", "/api/admin/library/photos?albumId=" + ALBUM1 + "&sourceId=" + sid, bearer=token)[0]["description"] == "other"
        assert request("GET", "/api/admin/library/photos/" + PHOTO1 + "/thumbnail?sourceId=" + sid, bearer=token, raw=True)[0] == data + b"other"
        request("DELETE", "/api/admin/sources/" + sid, bearer=token, expected=409)
        checks.append("two credential-scoped accounts with identical upstream IDs keep metadata/media/access caches isolated; invalid keys never persisted; API outputs redact keys")

        managed = request("GET", "/api/admin/library/managed?sourceId="+DEFAULT_SOURCE,bearer=token)
        assert len(managed)==1 and managed[0]["albumName"]=="Camera uploads"
        camera = request("POST", "/api/admin/frames", {"name": "Static camera filter"}, token, expected=201)
        camera_path = "/api/admin/frames/" + camera["frame"]["id"]
        cam_token = camera["token"]
        def camera_view():
            return request("GET", "/api/frame/manifest?protocol=3", bearer=cam_token)
        camera_choice = DEFAULT_SOURCE + "~managed-uploads"
        request("PATCH",camera_path,{"settings":{"order":"latest","latestAlbum":camera_choice},"photoIds":[PHOTO2]},token)
        camera_only=camera_view()
        assert camera_only["playback"]["latestId"]==PHOTO1 and {p["id"] for p in camera_only["photos"]}=={PHOTO1,PHOTO2}
        camera_url=camera_only["photos"][0]["imageUrl"]
        request("GET",camera_url,bearer=cam_token,raw=True)
        request("PATCH",camera_path,{"settings":{"latestAlbum":""}},token)
        assert camera_view()["playback"]["latestId"]==PHOTO2
        request("GET",camera_url,bearer=cam_token,expected=404)
        partial_choice=DEFAULT_SOURCE+"~"+ALBUM1
        assert request("GET",camera_path+"/latest-album?choice="+partial_choice,bearer=token)["scope"]=="selected"
        request("PATCH",camera_path,{"settings":{"latestAlbum":partial_choice}},token)
        assert camera_view()["playback"]["latestId"]==PHOTO2
        request("GET",camera_url,bearer=cam_token,expected=404)
        request("PATCH",camera_path,{"albumIds":[ALBUM1],"photoIds":[],"settings":{"latestAlbum":partial_choice}},token)
        request("PATCH",camera_path,{"albumIds":[],"photoIds":[PHOTO2]},token)
        assert camera_view()["playback"]["latestId"]==PHOTO2
        request("PATCH",camera_path,{"photoIds":[]},token)
        assert camera_view()["playback"]["total"]==0
        request("PATCH",camera_path,{"settings":{"latestAlbum":partial_choice}},token)
        only=camera_view()
        assert len(only["photos"])==1 and only["playback"]["total"]==1
        member=only["photos"][0]
        other_id=PHOTO1 if member["id"]==PHOTO2 else PHOTO2
        request("GET",member["imageUrl"].replace(member["id"],other_id),bearer=cam_token,expected=404)
        checks.append("Unassigned Camera Uploads overrides only static mode and a partially selected real album stays limited")
        request("PATCH", camera_path, {"settings":{"order":"latest","latestAlbum":camera_choice},"photoIds":[PHOTO1]}, token)
        assert camera_view()["playback"]["latestId"] == PHOTO1
        request("PATCH", camera_path, {"photoIds":[PHOTO2]}, token)
        assert camera_view()["playback"]["total"] == 0
        other = {"sourceId":sid, "albumIds":[ALBUM1], "photoIds":[]}
        partial = {"sourceId":DEFAULT_SOURCE, "albumIds":[], "photoIds":[PHOTO2]}
        request("PUT", camera_path+"/libraries", [partial, other], token)
        assert camera_view()["playback"]["total"] == 0  # PHOTO1 shared only on other source
        request("PUT", camera_path+"/libraries", [{**partial,"albumIds":[ALBUM1]}, other], token)
        # Removing the last direct selection cannot broaden the previous restricted grant.
        assert camera_view()["playback"]["total"]==0
        # An explicit admin pick has priority over incidental album overlap.
        assert request("GET",camera_path+"/latest-album?choice="+camera_choice,bearer=token)["scope"]=="album"
        request("PATCH",camera_path,{"settings":{"latestAlbum":camera_choice}},token)
        request("PUT",camera_path+"/libraries",[partial,other],token)
        result = camera_view()
        assert result["photos"][0]["id"] == result["playback"]["latestId"]
        assert result["photos"][0]["sourceId"] == DEFAULT_SOURCE and result["photos"][0]["albumName"] == "Camera uploads"
        request("GET", result["photos"][0]["imageUrl"], bearer=cam_token, raw=True)
        request("PATCH",camera_path,{"settings":{"order":"shuffle"}},token)
        assert result["playback"]["latestId"] not in {p["id"] for p in camera_view()["photos"]}
        request("GET",result["photos"][0]["imageUrl"],bearer=cam_token,expected=404)
        request("PATCH",camera_path,{"settings":{"order":"latest"}},token)
        request("POST","/api/frame/libraries",{"sourceId":DEFAULT_SOURCE,"enabled":False},cam_token)
        assert camera_view()["playback"]["total"] == 0
        request("POST","/api/frame/libraries",{"sourceId":DEFAULT_SOURCE,"enabled":True},cam_token)
        request("PUT", camera_path+"/libraries", [{**partial,"managedUploads":True}, other], token)
        assert camera_view()["playback"]["total"] == 1
        request("PATCH",camera_path,{"settings":{"latestAlbum":""}},token)
        assert camera_view()["playback"]["total"] == 1
        request("DELETE",camera_path,bearer=token,expected=204)
        checks.append("Camera Uploads respects partial selection, deliberate re-selection, disabled sources, mode changes and scoped IDs")
        combined = request("POST", "/api/admin/frames", {"name": "Combined libraries"}, token, expected=201)
        cid, ctok = combined["frame"]["id"], combined["token"]
        choices = [{"sourceId": DEFAULT_SOURCE, "albumIds": [ALBUM1], "photoIds": [], "managedUploads": False},
                   {"sourceId": sid, "albumIds": [ALBUM1], "photoIds": [], "managedUploads": False}]
        request("PUT", f"/api/admin/frames/{cid}/libraries", choices, mt, expected=401)
        request("PUT", f"/api/admin/frames/{cid}/libraries", choices, token)
        mix = request("GET", "/api/frame/manifest?protocol=2", bearer=ctok)
        assert mix["protocolVersion"] == 2 and len(mix["photos"]) == 3
        assert len({p["id"] for p in mix["photos"]}) == 3 and {p["sourceId"] for p in mix["photos"]} == {DEFAULT_SOURCE, sid}
        for photo in mix["photos"]:
            assert request("GET", photo["imageUrl"], bearer=ctok, raw=True)[0] == (data if photo["sourceId"] == DEFAULT_SOURCE else data + b"other")
        scoped_overrides={DEFAULT_SOURCE:{"alignment":"top","fit":"contain"},sid:{"alignment":"default","fit":"default"}}
        request("PATCH", f"/api/admin/frames/{cid}", {"settings":{"libraryOverrides":scoped_overrides}}, token)
        scoped_manifest=request("GET", "/api/frame/manifest?protocol=3", bearer=ctok)
        assert "libraries" not in scoped_manifest["playback"], "Playback has one global order, without per-library cursor lanes"
        request("PATCH", f"/api/admin/frames/{cid}", {"settings":{"order":"today"}}, token)
        override_today=request("GET", "/api/frame/manifest?protocol=3", bearer=ctok)
        assert override_today["playback"]["total"] == 0, "Presentation overrides cannot bypass the main Today restriction"
        assert {p["id"] for p in override_today["photos"]} == {p["id"] for p in mix["photos"]}, "Overrides do not resample the primary cache"
        request("PATCH", f"/api/admin/frames/{cid}", {"settings":{"order":"shuffle"}}, token)
        scoped_cursor={"collectionId":scoped_manifest["collectionId"],"scope":scoped_manifest["playback"]["scope"],"seed":"c"*32,"sourceId":sid}
        assert request("POST", "/api/frame/playback", scoped_cursor, ctok)["photo"]["sourceId"] == sid
        request("POST", "/api/frame/playback", dict(scoped_cursor,sourceId="00000000-0000-0000-0000-000000000099"), ctok, expected=400)
        request("PUT", f"/api/admin/frames/{cid}/libraries", choices, token)
        assert request("GET", "/api/admin/frames/"+cid,bearer=token)["settings"]["libraryOverrides"] == scoped_overrides
        request("PATCH", f"/api/admin/frames/{cid}", {"settings":{"libraryOverrides":{}}}, token)
        checks.append("mixed-source playback uses global Photo Order, validates optional source scope and preserves presentation overrides")
        atomic = request("POST", "/api/admin/frames", {"name":"Atomic library settings"}, token, expected=201)
        aid, atok = atomic["frame"]["id"], atomic["token"]
        before_atomic = request("GET", "/api/admin/frames/"+aid, bearer=token)
        atomic_version = request("GET", "/api/frame/manifest?protocol=3", bearer=atok)["configVersion"]
        invalid_atomic = {"libraries":choices,"libraryOverrides":{DEFAULT_SOURCE:{"alignment":"unsupported"}}}
        request("PUT", f"/api/admin/frames/{aid}/libraries", invalid_atomic, token, expected=400)
        unchanged_atomic = request("GET", "/api/admin/frames/"+aid, bearer=token)
        assert unchanged_atomic["libraries"] == before_atomic["libraries"] and unchanged_atomic["settings"] == before_atomic["settings"]
        assert request("GET", "/api/frame/manifest?protocol=3", bearer=atok)["configVersion"] == atomic_version
        atomic_saved = request("PUT", f"/api/admin/frames/{aid}/libraries", {"libraries":choices,"libraryOverrides":scoped_overrides}, token)
        assert atomic_saved["libraries"] == choices and atomic_saved["settings"]["libraryOverrides"] == scoped_overrides
        assert request("GET", "/api/frame/manifest?protocol=3", bearer=atok)["configVersion"] == atomic_version+1
        request("PUT", f"/api/admin/frames/{aid}/libraries", {"libraries":choices,"libraryOverrides":{"00000000-0000-0000-0000-000000000099":{}}}, token, expected=400)
        request("PUT", f"/api/admin/frames/{aid}/libraries", {"libraries":[],"libraryOverrides":{}}, token, expected=400)
        assert request("GET", "/api/admin/frames/"+aid, bearer=token)["settings"]["libraryOverrides"] == scoped_overrides
        checks.append("one atomic library save applies attachments and overrides together; invalid settings or foreign sources leave both unchanged; legacy array saves remain compatible")
        all_cached = request("GET", "/api/frame/manifest?protocol=3", bearer=atok)
        all_cached_ids = {p["id"] for p in all_cached["photos"]}
        request("PATCH", f"/api/admin/frames/{aid}", {"settings":{"order":"today","libraryOverrides":{},"alternateLibraries":"daily"}}, token)
        request("POST", "/api/frame/libraries", {"sourceId":sid,"enabled":False}, atok)
        retained_offline = request("GET", "/api/frame/manifest?protocol=3&secondary="+",".join(sorted(all_cached_ids)), bearer=atok)["playback"]
        assert {p["id"] for p in retained_offline["secondaryRetained"]} == all_cached_ids, "Inactive/date-filtered sources lost still-assigned secondary metadata"
        assert {p["sourceId"] for p in retained_offline["secondaryRetained"]} == {DEFAULT_SOURCE,sid}
        disabled_photo = next(p for p in all_cached["photos"] if p["sourceId"]==sid)
        request("GET", disabled_photo["imageUrl"], bearer=atok, expected=404)
        assert all("takenAt" in p and "albumName" in p and "imageUrl" not in p for p in retained_offline["secondaryRetained"])
        narrowed = [dict(choice, albumIds=[] if choice["sourceId"]==sid else choice["albumIds"]) for choice in choices]
        request("PUT", f"/api/admin/frames/{aid}/libraries", {"libraries":narrowed,"libraryOverrides":{}}, token)
        revoked_offline = request("GET", "/api/frame/manifest?protocol=3&secondary="+",".join(sorted(all_cached_ids)), bearer=atok)["playback"]
        assert all(p["sourceId"]==DEFAULT_SOURCE for p in revoked_offline["secondaryRetained"]) and len(revoked_offline["secondaryRetained"])==2
        checks.append("secondary offline metadata retains assigned inactive/date-filtered libraries, includes source/caption/capture date, and removes unshared photos without changing online eligibility")
        # This fixture owns an attachment to sid, even after its albums are unshared.
        # Release it before later source-deletion checks exercise the last real fixture.
        request("DELETE", f"/api/admin/frames/{aid}", bearer=token, expected=204)
        request("GET", f"/api/admin/frames/{aid}", bearer=token, expected=404)

        request("POST", "/api/frame/libraries", {"sourceId": DEFAULT_SOURCE, "enabled": False}, ft, expected=404)
        request("POST", "/api/frame/libraries", {"sourceId": sid, "enabled": False}, ctok)
        paused_mix = request("GET", "/api/frame/manifest?protocol=2", bearer=ctok)
        assert paused_mix["collectionId"] == mix["collectionId"] and len(paused_mix["photos"]) == 2
        assert all(p["sourceId"] == DEFAULT_SOURCE for p in paused_mix["photos"])
        request("POST", "/api/frame/libraries", {"sourceId": DEFAULT_SOURCE, "enabled": False}, ctok, expected=409)
        assert request("GET", "/api/frame/manifest?protocol=2", bearer=ctok)["photos"] == paused_mix["photos"]
        request("POST", "/api/frame/libraries", {"sourceId": sid, "enabled": True}, ctok)
        mix = request("GET", "/api/frame/manifest?protocol=2", bearer=ctok)
        assert len(mix["photos"]) == 3
        # Calendar rotation narrows online eligibility, never the stable offline sample.
        before_rotation_ids = {p["id"] for p in mix["photos"]}
        assert mix["settings"]["alternateLibraries"] == "off"
        request("PATCH", f"/api/admin/frames/{cid}", {"settings": {"alternateLibraries": "hourly"}}, token, expected=400)
        old_scope = request("GET", "/api/frame/manifest?protocol=3", bearer=ctok)["playback"]["scope"]
        for rotation_mode in ["daily", "weekly", "monthly"]:
            request("PATCH", f"/api/admin/frames/{cid}", {"settings": {"alternateLibraries": rotation_mode}}, token)
            rotated = request("GET", "/api/frame/manifest?protocol=3", bearer=ctok)
            active_source = rotated["rotation"]["activeSourceId"]
            assert active_source in {DEFAULT_SOURCE, sid} and rotated["rotation"]["nextChangeAt"]
            assert all(library["participates"] for library in rotated["libraries"])
            assert {p["id"] for p in rotated["photos"]} == before_rotation_ids
            assert rotated["collectionId"] == mix["collectionId"]
            assert rotated["playback"]["total"] == sum(p["sourceId"] == active_source for p in mix["photos"])
            rotation_cursor = {"collectionId": rotated["collectionId"], "scope": rotated["playback"]["scope"], "seed": "d"*32}
            selected = request("POST", "/api/frame/playback", rotation_cursor, ctok)
            assert selected["photo"]["sourceId"] == active_source
            request("POST", "/api/frame/playback", dict(rotation_cursor, scope=old_scope), ctok, expected=409)
            assert request("GET", f"/api/admin/frames/{cid}", bearer=token)["rotation"]["activeSourceId"] == active_source
        updated_rotation = request("POST", "/api/frame/settings", {"changes": {"alternateLibraries": "off"}, "expected": {"alternateLibraries": "monthly"}}, ctok)
        assert updated_rotation["accepted"] == ["alternateLibraries"] and updated_rotation["settings"]["alternateLibraries"] == "off"
        assert request("GET", "/api/frame/manifest?protocol=3", bearer=ctok)["playback"]["total"] == 3
        checks.append("calendar library rotation persists through admin/device settings, isolates online source and cursors, reports active library and retains the unchanged offline sample")
        inventory = {"collectionId": mix["collectionId"], "photoIds": [p["id"] for p in mix["photos"]]}
        device = {"manufacturer": "Test", "model": "Synthetic frame", "androidVersion": "8.1", "firmware": "Fixture", "architecture": "armeabi-v7a", "apiLevel": 27, "screenWidth": 1280, "screenHeight": 800, "densityDpi": 160, "memoryTotalBytes": 1024**3}
        request("POST", "/api/frame/heartbeat", {"cachedPhotos": 3, "inventory": inventory, "device": device}, ctok, expected=204)
        reported = request("GET", f"/api/admin/frames/{cid}/cache", bearer=token)
        assert reported["total"] == 3 and all(p["available"] for p in reported["items"])
        assert request("GET", f"/api/admin/frames/{cid}", bearer=token)["heartbeat"]["device"]["model"] == "Synthetic frame"
        request("GET", f"/api/admin/frames/{cid}/cache", bearer=ctok, expected=401)
        cached_photo = mix["photos"][0]
        assert request("GET", f"/api/admin/frames/{cid}/cache/{cached_photo['id']}/preview", bearer=token, raw=True)[0] == (data if cached_photo["sourceId"] == DEFAULT_SOURCE else data + b"other")
        request("POST", f"/api/admin/frames/{cid}/cache/replace", {"collectionId": mix["collectionId"], "photoId": cached_photo["id"]}, token)
        after_remove = request("GET", "/api/frame/manifest?protocol=2", bearer=ctok)
        assert len(after_remove["photos"]) == 2 and cached_photo["id"] not in {p["id"] for p in after_remove["photos"]}
        request("POST", "/api/frame/heartbeat", {"inventory": {"collectionId": mix["collectionId"], "photoIds": [p["id"] for p in after_remove["photos"]]}}, ctok, expected=204)
        assert request("GET", f"/api/admin/frames/{cid}/cache", bearer=token)["total"] == 2
        request("PATCH", f"/api/admin/frames/{cid}", {"allowUnattendedRemote": True}, token, expected=400)
        session = request("POST", f"/api/admin/frames/{cid}/remote", bearer=token)
        rsid = session["sessionId"]
        request("POST", f"/api/admin/frames/{cid}/remote/action", {"sessionId": rsid, "kind": "capture"}, token, expected=409)
        assert request("GET", "/api/frame/remote", bearer=ctok)["session"]["status"] == "awaiting-approval"
        request("POST", "/api/frame/remote/decision", {"sessionId": rsid, "approved": True}, ft, expected=404)
        request("POST", "/api/frame/remote/decision", {"sessionId": rsid, "approved": True}, ctok, expected=204)
        request("POST", f"/api/admin/frames/{cid}/remote/action", {"sessionId": rsid, "kind": "capture"}, token)
        command = request("GET", "/api/frame/remote", bearer=ctok)["session"]["command"]
        request("POST", f"/api/frame/remote/screen?sessionId={rsid}&commandId={command['id']}", data, ctok, expected=204)
        screen = request("GET", f"/api/admin/frames/{cid}/remote", bearer=token)["session"]
        assert request("GET", f"/api/admin/frames/{cid}/remote/image?sessionId={rsid}&screenshotId={screen['screenshotId']}", bearer=token, raw=True)[0] == data
        request("POST", f"/api/admin/frames/{cid}/remote/action", {"sessionId": rsid, "kind": "tap", "screenshotId": screen["screenshotId"], "x": .5, "y": .5}, token)
        tap = request("GET", "/api/frame/remote", bearer=ctok)["session"]["command"]
        request("POST", "/api/frame/remote/ack", {"sessionId": rsid, "commandId": tap["id"], "success": True}, ctok, expected=204)
        request("DELETE", f"/api/admin/frames/{cid}/remote?sessionId={rsid}", bearer=token, expected=204)
        assert request("GET", "/api/frame/remote", bearer=ctok)["session"] is None
        request("DELETE", f"/api/admin/frames/{cid}", bearer=token, expected=204)
        checks.append("multi-library frames isolate colliding IDs and media credentials, preserve scope across device toggles, report hardware/cache inventory, queue replacements, and require device-approved bounded remote capture/tap sessions")

        request("PATCH", "/api/admin/sources/" + sid, {"apiKey": invalid_key}, token, expected=502)
        assert request("GET", "/api/frame/manifest", bearer=ft)["collectionId"] == other_manifest["collectionId"]
        # Keep an old-credential media request in flight during replacement. Its lease
        # must survive safely but its response must fail closed after config changes.
        behavior["blockPreviewAccount"] = "other"
        with concurrent.futures.ThreadPoolExecutor(max_workers=1) as pool:
            pending = pool.submit(request, "GET", other_manifest["photos"][0]["imageUrl"], bearer=ft, expected=409)
            try:
                assert preview_entered.wait(5), "Media request did not reach the mock"
                hidden_before_rotation = request("POST", "/api/frame/hidden", {"collectionId": other_manifest["collectionId"], "photoId": PHOTO1, "hidden": True}, ft)
                request("PATCH", "/api/admin/sources/" + sid, {"apiKey": rotated_key}, token)
            finally:
                preview_release.set()
            pending.result(timeout=10)
        behavior.pop("blockPreviewAccount")
        rotated_manifest = request("GET", "/api/frame/manifest", bearer=ft)
        assert rotated_manifest["collectionId"] != other_manifest["collectionId"]
        assert rotated_manifest["hiddenState"]["entries"] == [] and rotated_manifest["hiddenState"]["version"] > hidden_before_rotation["hiddenVersion"]
        request("GET", other_manifest["photos"][0]["imageUrl"], bearer=ft, expected=409)
        request("GET", "/api/frame/photos/" + PHOTO1 + "?collectionId=", bearer=ft, expected=409)
        assert rotated_manifest["photos"][0]["description"] == "rotated"
        wait_focus(ft, 0.3)
        assert request("GET", "/api/frame/photos/" + PHOTO1, bearer=ft, raw=True)[0] == data + b"rotated"
        assert request("GET", "/api/frame/manifest", bearer=mt)["collectionId"] == default_manifest["collectionId"]
        stop()
        start()
        assert request("GET", "/api/frame/manifest", bearer=ft)["collectionId"] == rotated_manifest["collectionId"]
        assert request("GET", "/api/frame/photos/" + PHOTO1, bearer=ft, raw=True)[0] == data + b"rotated"
        private_state = json.loads(state_path.read_text())
        assert next(s for s in private_state["sources"] if s["id"] == sid)["apiKey"] == rotated_key
        assert api_key not in state_path.read_text() and other_key not in state_path.read_text()
        checks.append("source credential replacement validates first, rejects in-flight old-source media, retires only its own caches, changes opaque collection ID, and survives restart privately")

        changed = request("PATCH", "/api/admin/frames/" + mid, {"sourceId": sid}, token)
        assert changed["albumIds"] == [] and changed["photoIds"] == []
        cleared = next(f for f in json.loads(state_path.read_text())["frames"] if f["id"] == mid)
        assert cleared["albumAssignedAt"] == {} and cleared["photoAssignedAt"] == {}
        assert request("GET", "/api/frame/manifest", bearer=mt)["photos"] == []
        request("PATCH", "/api/admin/frames/" + mid, {"sourceId": DEFAULT_SOURCE, "photoIds": [PHOTO2]}, token)
        request("PATCH", "/api/admin/frames/" + mid, {"sourceId": sid, "photoIds": [PHOTO2]}, token, expected=400)
        unchanged = request("GET", "/api/admin/frames/" + mid, bearer=token)
        assert unchanged["sourceId"] == DEFAULT_SOURCE and unchanged["photoIds"] == [PHOTO2]
        request("PATCH", "/api/admin/frames/" + mid, {"sourceId": sid, "photoIds": [PHOTO1]}, token)
        request("PATCH", "/api/admin/frames/" + mid, {"sourceId": DEFAULT_SOURCE}, token)
        request("DELETE", "/api/admin/frames/" + fid, bearer=token, expected=204)
        request("DELETE", "/api/admin/sources/" + sid, bearer=token, expected=204)
        request("GET", "/api/admin/library/albums?sourceId=" + sid, bearer=token, expected=404)
        assert sid not in state_path.read_text() and rotated_key not in state_path.read_text()
        checks.append("frame source switch clears old selections atomically; supplied selections validate against new source; in-use/default sources cannot be deleted")

        collection_before = request("GET", "/api/frame/manifest", bearer=mt)["collectionId"]
        stop()
        env["Frame__ImmichApiKey"] = rotated_key
        start()
        assert request("GET", "/api/frame/manifest", bearer=mt)["collectionId"] != collection_before
        assert all(secret not in (work / "server.log").read_text(errors="replace") for secret in source_secrets)
        checks.append("default environment key rotation invalidates collection across restart; logs contain no source/proxy secrets")

        default_scope=request("GET", "/api/frame/manifest", bearer=mt)["collectionId"]
        request("PATCH", "/api/admin/sources/"+DEFAULT_SOURCE,{"apiKey":invalid_key},token,expected=502)
        assert request("GET", "/api/frame/manifest", bearer=mt)["collectionId"]==default_scope
        replacement_source=request("PATCH", "/api/admin/sources/"+DEFAULT_SOURCE,{"apiKey":api_key},token)
        assert "apiKey" not in replacement_source and api_key not in json.dumps(replacement_source)
        replaced_scope=request("GET", "/api/frame/manifest", bearer=mt)["collectionId"]
        assert replaced_scope!=default_scope
        stop();env["Frame__ImmichApiKey"]=invalid_key;start()
        assert request("GET", "/api/frame/manifest", bearer=mt)["collectionId"]==replaced_scope
        assert request("GET", "/api/admin/health", bearer=token)["immichReachable"] is True
        assert next(s for s in json.loads(state_path.read_text())["sources"] if s["id"]==DEFAULT_SOURCE)["apiKey"]==api_key
        checks.append("default library API-key replacement validates before commit, preserves the prior key on failure, redacts outputs, rotates scope, and survives restart/environment bootstrap changes")

        # Administrator replacement is deliberately last: every earlier group
        # retains its independent bootstrap-login setup and device credentials.
        replacement, contender_a, contender_b = [secrets.token_hex(32) for _ in range(3)]
        source_secrets.extend([token, replacement, contender_a, contender_b])
        before_admin_change = request("GET", "/api/admin/frames", bearer=token)
        sources_before_admin_change = request("GET", "/api/admin/sources", bearer=token)
        request("POST", "/api/admin/access-key", {"currentToken": token, "newToken": replacement}, mt, expected=401)
        request("POST", "/api/admin/access-key?token=" + token, {"currentToken": token, "newToken": replacement}, expected=401)
        request("POST", "/api/admin/access-key", {"currentToken": replacement, "newToken": contender_a}, token, expected=403)
        request("POST", "/api/admin/access-key", {"currentToken": token, "newToken": token}, token, expected=400)
        request("POST", "/api/admin/access-key", {"currentToken": token, "newToken": "too short"}, token, expected=400)
        request("POST", "/api/admin/access-key", {"currentToken": token, "newToken": replacement, "unexpected": True}, token, expected=400)
        response_bytes, response_headers = request("POST", "/api/admin/access-key", {"currentToken": token, "newToken": replacement}, token, raw=True)
        assert json.loads(response_bytes) == {"changed": True, "generation": 1}
        assert response_headers["Cache-Control"] == "no-store"
        request("GET", "/api/admin/frames", bearer=token, expected=401)
        assert request("GET", "/api/admin/frames", bearer=replacement) == before_admin_change
        assert request("GET", "/api/admin/sources", bearer=replacement) == sources_before_admin_change
        request("GET", "/api/frame/manifest", bearer=mt)
        request("GET", "/api/frame/manifest", bearer=mt, edge_value=None, expected=403)
        stored = state_path.read_text()
        assert token not in stored and replacement not in stored
        assert json.loads(stored)["administrator"]["tokenHash"] == hashlib.sha256(replacement.encode()).hexdigest()
        stop(); start()
        request("GET", "/api/admin/frames", bearer=token, expected=401)
        request("GET", "/api/admin/frames", bearer=replacement)
        with concurrent.futures.ThreadPoolExecutor(max_workers=2) as pool:
            outcomes = list(pool.map(lambda candidate: request("POST", "/api/admin/access-key", {"currentToken": replacement, "newToken": candidate}, replacement, expected=(200, 401, 409)), [contender_a, contender_b]))
        assert sum(reply.get("changed") is True for reply in outcomes) == 1
        winner = contender_a if outcomes[0].get("changed") else contender_b
        loser = contender_b if winner == contender_a else contender_a
        request("GET", "/api/admin/frames", bearer=replacement, expected=401)
        request("GET", "/api/admin/frames", bearer=loser, expected=401)
        assert request("GET", "/api/admin/frames", bearer=winner) == before_admin_change
        stop(); env["Frame__AdminToken"] = ""; start()
        request("GET", "/api/admin/frames", bearer=token, expected=401)
        assert request("GET", "/api/admin/frames", bearer=winner) == before_admin_change
        assert json.loads(state_path.read_text())["administrator"]["generation"] == 2
        assert all(secret not in (work / "server.log").read_text(errors="replace") for secret in source_secrets)
        checks.append("administrator replacement requires bearer plus current-key reentry; hash-only override persists without bootstrap fallback, exact no-secret/no-store response, races commit once, device/source/header state unchanged")
        assert hashlib.sha256(dll.read_bytes()).hexdigest() == dll_sha256, "Controller binary changed during integration; rerun against a frozen build"
        assert hashlib.sha256(Path(__file__).read_bytes()).hexdigest() == script_sha256, "Integration script changed during execution"
        receipt = {"passed": True, "checks": checks, "workDirectory": str(work), "controllerDllSha256": dll_sha256, "testScriptSha256": script_sha256}
        (work / "receipt.json").write_text(json.dumps(receipt, indent=2))
        print(json.dumps(receipt, indent=2))
    finally:
        (work / "synthetic-upstream-audit.json").write_text(json.dumps(audit, indent=2))
        stop()
        if upstream is not None:
            upstream.shutdown()
            upstream.server_close()
        logfile.close()


if __name__ == "__main__":
    main()
