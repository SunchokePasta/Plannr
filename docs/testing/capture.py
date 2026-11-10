#!/usr/bin/env python3
"""Screenshots for card-creation-testing.md, taken with Edge (or Chrome) in headless mode.

From the repository root:

    python docs/testing/capture.py

Writes images/pages/<name>.png for each test page in
backend/tests/Plannr.Tests/Fixtures/Pages (the JavaScript-only page with
JavaScript off, as Plannr's quick download sees it), and images/flyer.png
from flyer.html.
"""
from __future__ import annotations

import pathlib
import shutil
import subprocess
import sys
import tempfile
import time

HERE = pathlib.Path(__file__).resolve().parent
ROOT = HERE.parents[1]
PAGES = ROOT / "backend" / "tests" / "Plannr.Tests" / "Fixtures" / "Pages"


def find_browser() -> str:
    candidates = [
        r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
        r"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
        r"C:\Program Files\Google\Chrome\Application\chrome.exe",
    ]
    for candidate in candidates:
        if pathlib.Path(candidate).exists():
            return candidate
    for name in ("msedge", "google-chrome", "chromium", "chrome"):
        if shutil.which(name):
            return shutil.which(name)
    sys.exit("This needs Microsoft Edge or Google Chrome.")


def wait_for(path: pathlib.Path, seconds: float = 90) -> None:
    """Edge's launcher can exit before the browser it starts has written its file."""
    deadline, last = time.monotonic() + seconds, -1
    while time.monotonic() < deadline:
        size = path.stat().st_size if path.exists() else -1
        if size > 0 and size == last:
            return
        last = size
        time.sleep(0.5)
    sys.exit(f"The browser didn't write {path.name}.")


def shoot(browser: str, page: pathlib.Path, out: pathlib.Path, size: tuple[int, int], javascript: bool = True) -> None:
    out.parent.mkdir(parents=True, exist_ok=True)
    out.unlink(missing_ok=True)
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as tmp:
        if not javascript:
            # Edge's own "scripts off" switch breaks its screenshots, so block scripts in a copy of the page instead.
            copy = pathlib.Path(tmp, page.name)
            block = "<meta http-equiv=\"Content-Security-Policy\" content=\"script-src 'none'\">"
            copy.write_text(block + page.read_text(encoding="utf-8"), encoding="utf-8")
            page = copy
        args = [browser, "--headless=new", "--disable-gpu", "--no-first-run", "--no-default-browser-check",
                "--hide-scrollbars", f"--user-data-dir={pathlib.Path(tmp, 'profile')}",
                f"--window-size={size[0]},{size[1]}", f"--screenshot={out}"]
        subprocess.run(args + [page.as_uri()], check=True, timeout=120, capture_output=True)
        wait_for(out)
    print("wrote", out.relative_to(ROOT))


def main() -> None:
    browser = find_browser()
    for page in sorted(PAGES.glob("*.html")):
        # The JavaScript-only page's script is deliberately missing, so it looks empty either way;
        # without JavaScript it at least shows its "enable JavaScript" message.
        shoot(browser, page, HERE / "images" / "pages" / f"{page.stem}.png", (1000, 340),
              javascript=page.stem != "javascript-shell")
    shoot(browser, HERE / "flyer.html", HERE / "images" / "flyer.png", (800, 1100))


if __name__ == "__main__":
    main()
