#!/usr/bin/env python3
"""Plannr's project plan: the Gantt chart and the plan page, drawn from one table.

From the repository root:

    python docs/plan/gantt.py            # writes gantt.svg and plan.html
    python docs/plan/gantt.py --export   # also gantt.png and gantt.pdf, rendered by Edge or Chrome

To move something, edit ROWS and run it again. Every week is a column, from
the start of Term 1 to the week the final reports are due.
"""
from __future__ import annotations

import argparse
import datetime as dt
import html
import math
import pathlib
import shutil
import string
import subprocess
import tempfile
import time
from dataclasses import dataclass

HERE = pathlib.Path(__file__).resolve().parent
ARCHITECTURE_PAGE = "https://claude.ai/artifact/94VSncj7zC1UytqNKx6xV7"

# ------------------------------------------------------------------ calendar

START = dt.date(2026, 10, 5)  # Monday of Term 1 week 1; every column is one week from here
# (name, short name, first column, number of weeks, holiday?)
PERIODS = [
    ("Term 1", "T1", 0, 10, False),      # 5 Oct to 12 Dec 2026
    ("Christmas", "Xmas", 10, 4, True),  # 14 Dec 2026 to 10 Jan 2027
    ("Term 2", "T2", 14, 10, False),     # 11 Jan to 20 Mar 2027
    ("Easter", "Easter", 24, 3, True),   # 22 Mar to 11 Apr 2027 (reports due Thu 8 Apr)
]
COLUMNS = 27

PROGRESS_REPORT = dt.datetime(2026, 12, 10, 12)
MVP = dt.datetime(2026, 12, 11, 12)
FINAL_REPORT_PLAN = dt.datetime(2027, 2, 26, 12)
REPORTS_DUE = dt.datetime(2027, 4, 8, 12)

DEADLINES = [  # (when, what, submission or own target, shows a time)
    (PROGRESS_REPORT, "Progress report", "Submission", True),
    (MVP, "MVP", "Your own target", False),
    (FINAL_REPORT_PLAN, "Final report plan", "Submission", True),
    (REPORTS_DUE, "Final report, project management report and both AI declarations", "Submission", True),
]


def col(when: dt.date | dt.datetime) -> float:
    """Where a moment falls on the chart, in weeks from its left edge."""
    if not isinstance(when, dt.datetime):
        when = dt.datetime.combine(when, dt.time())
    return (when - dt.datetime.combine(START, dt.time())).total_seconds() / 86400 / 7


def week(period: str, n: int) -> int:
    """The column of week n of a period ("T1", "Xmas", "T2" or "Easter")."""
    for _, short, first, length, _ in PERIODS:
        if short == period:
            assert 1 <= n <= length, f"{period} has no week {n}"
            return first + n - 1
    raise ValueError(period)


def weeks(period: str, first: int, last: int) -> tuple[float, float]:
    """From the start of week `first` to the end of week `last`."""
    return week(period, first), week(period, last) + 1


def period_of(c: int) -> tuple[str, str, int]:
    """(name, short name, week number) of a column."""
    for name, short, first, length, _ in PERIODS:
        if first <= c < first + length:
            return name, short, c - first + 1
    raise ValueError(c)


def span_name(start: float, end: float) -> str:
    """'T1 wk6–7', 'Xmas wk1–4' or 'T2 wk6 – Easter wk3'."""
    first = int(start)
    last = max(first, math.ceil(end) - 1)
    _, a, wa = period_of(first)
    _, b, wb = period_of(last)
    if first == last:
        return f"{a} wk{wa}"
    if a == b:
        return f"{a} wk{wa}–{wb}"
    return f"{a} wk{wa} – {b} wk{wb}"


def term_week_words(when: dt.datetime) -> str:
    name, _, n = period_of(int(col(when)))
    return f"{name}{'' if name.startswith('Term') else ' vacation'}, week {n}"


def day(when: dt.date | dt.datetime) -> str:
    return f"{when:%a} {when.day} {when:%b}"


# ---------------------------------------------------------------------- rows


@dataclass
class Row:
    kind: str                 # phase, stage, task, course or deadline
    label: str
    start: float = 0.0
    end: float = 0.0
    key: str = ""
    map: str = ""             # parts (2a), steps (②) and sections (§4) of the architecture map
    done: str = ""            # stages: what is true once the stage is finished
    checkpoint: bool = True   # stages: draw the "done by" diamond at the end
    top: bool = False         # a task that sits directly in its phase, not in a stage


def phase(label: str, span: tuple[float, float]) -> Row:
    return Row("phase", label, *span)


def stage(key: str, label: str, map: str = "", done: str = "", checkpoint: bool = True) -> Row:
    return Row("stage", label, key=key, map=map, done=done, checkpoint=checkpoint)


def task(key: str, label: str, span: tuple[float, float], map: str = "", top: bool = False) -> Row:
    return Row("task", label, span[0], span[1], key=key, map=map, top=top)


def course(label: str, span: tuple[float, float]) -> Row:
    return Row("course", label, span[0], span[1], top=True)


def deadline(label: str, at: float, top: bool = False) -> Row:
    return Row("deadline", label, at, at, top=top)


ROWS = [
    phase("Coursework", (week("T1", 2), week("T2", 2) + 1)),
    deadline("CS310 Project Specification", week("T1", 2) + 1, top=True),
    deadline("CS357 Essay Plan", week("T1", 6) + 1, top=True),
    deadline("CS325 Practical Assignment", week("T1", 8) + 1, top=True),
    deadline("IB349 group work", week("T1", 10) + 1, top=True),
    course("IB349 individual work and CS357 Essay", weeks("T2", 1, 2)),

    phase("Waterfall (MVP)", (week("T1", 2), week("T1", 10) + 1)),
    stage("rd", "Research and design", "§1–§7",
          "The literature review and requirements are written, ethics is approved, and the system is designed."),
    task("lit", "Literature review", weeks("T1", 2, 4)),
    task("eth", "Ethics and requirements", weeks("T1", 3, 5)),
    task("des", "System design and architecture", weeks("T1", 5, 6), "§2–§7"),

    stage("m1", "M1 Proof of Concept: Card creation", "§3 ⑦–⑩",
          "A shared web link or a screenshot turns into a card's details, shown through the testing tool."),
    task("fetch", "Download pages safely, using a browser if needed", weeks("T1", 3, 3), "4c · 5a"),
    task("extract", "Read the event details, with Groq's AI filling gaps", weeks("T1", 3, 3), "4b 4d · 5b"),
    task("tidy", "Check and tidy the fields, flag anything uncertain", weeks("T1", 3, 3), "4b"),
    task("tool", "Testing tool (link in, card out) and test pages", weeks("T1", 3, 3), "§11"),

    stage("ci", "Continuous integration", "§10",
          "Every push to GitHub is built and tested automatically."),
    task("unit", "Automatic build and unit tests on every push", weeks("T1", 3, 3)),
    task("browser", "Automatic tests in a real browser on every push", weeks("T1", 3, 3)),

    stage("m2", "M2 Data pool", "§11",
          "100 links are saved with their correct details written down, 20 are checked by a second person, "
          "and the first accuracy figure is measured on the 30 development links."),
    task("snap", "Add saving page copies to the testing tool", weeks("T1", 6, 6)),
    task("collect", "Collect 100 links and save a copy of each", weeks("T1", 6, 6), "5a"),
    task("label", "Write down the correct details for all 100 links", weeks("T1", 6, 7)),
    task("second", "A second person independently checks 20 of the links", weeks("T1", 7, 7)),
    task("score", "Add accuracy scoring to the testing tool", weeks("T1", 7, 7)),
    task("first", "First accuracy check on the 30 development links", weeks("T1", 7, 7)),

    stage("m3", "M3 Server and database", "§3 ⑮ ⑯ · §12",
          "The server keeps cards in MySQL, and you can sign up, log in and fetch your cards through it."),
    task("db", "MySQL database with the captures and cards tables", weeks("T1", 6, 6), "3a 3b"),
    task("accounts", "User accounts: sign-up, login and access tokens", weeks("T1", 6, 7), "2f 3c"),
    task("cards", "Card endpoints: list, view, edit and delete", weeks("T1", 7, 7), "2b"),
    task("openapi", "API description for the phone app", weeks("T1", 7, 7)),

    stage("m4", "M4 Capture loop", "§3 ②–⑭ · §4",
          "A web link sent to the server is saved, picked up by the worker, turned into a card and "
          "announced back to the app."),
    task("hand", "Server–worker hand-offs", weeks("T1", 6, 8), "2c 2d 4a"),
    task("accept", "Endpoint that accepts shared links", weeks("T1", 8, 8), "2a"),
    task("claim", "Claiming jobs from the database", weeks("T1", 8, 8), "3a"),
    task("live", "Live card-ready updates to the app", weeks("T1", 8, 8), "2e"),
    task("limits", "Limit and cache page downloads for each website", weeks("T1", 8, 8), "4c"),

    stage("m5", "M5 Phone app", "§8 · §12",
          "Plannr is installed on your Android phone: you can log in, see your wishlist and share a link into it."),
    task("devbuild", "Development build on your phone", weeks("T1", 7, 7), "§8"),
    task("login", "Login screen and API client", weeks("T1", 7, 7), "1d"),
    task("wishlist", "Wishlist and card screens", weeks("T1", 7, 8), "1b"),
    task("share", "Receiving links from the share sheet", weeks("T1", 8, 8), "1a"),

    stage("m6", "M6 TikTok and screenshots", "§3 ⑦–⑩",
          "TikTok links and screenshots shared from the phone become cards."),
    task("oembed", "TikTok captions through oEmbed", weeks("T1", 8, 8), "4c"),
    task("location", "TikTok location tag from the page", weeks("T1", 9, 9), "4c"),
    task("shots", "Screenshots shared from the app", weeks("T1", 9, 9), "1a 4d"),

    stage("m7", "M7 Group planning", "§13",
          "A group can be invited, sent a plan, answer yes or no and confirm a date, with notifications."),
    task("groups", "Groups and invite links", weeks("T1", 8, 8), "1e 2g 3d"),
    task("plans", "Sending a card to a group as a plan", weeks("T1", 8, 9), "1e 2g"),
    task("responses", "Yes/no responses and confirming a date", weeks("T1", 9, 9), "2g 3d"),
    task("push", "Push notifications", weeks("T1", 9, 9), "2e 5c 1c"),

    stage("pr", "Progress report", "",
          "The progress report is submitted by noon on Thu 10 Dec, with M2's accuracy figure in it.",
          checkpoint=False),
    task("write", "Progress report write-up", (week("T1", 8), col(PROGRESS_REPORT))),
    deadline("Progress report due (10 Dec)", col(PROGRESS_REPORT)),

    stage("m8", "M8 Testing", "§10 §11",
          "Every Must passes its tests and accuracy is measured on the 70 held-out links: the MVP.",
          checkpoint=False),
    task("test", "Test pass against every Must", weeks("T1", 10, 10)),
    task("heldout", "Accuracy check on the 70 held-out links", weeks("T1", 10, 10), "§11"),
    deadline("MVP (11 Dec)", col(MVP)),

    task("buffer", "Buffer", weeks("Xmas", 1, 4), top=True),

    phase("Agile sprints", (week("T2", 1), week("T2", 6) + 1)),
    stage("sf", "Should features", "",
          "The Should features are built and tested."),
    task("bio", "Link-in-bio and YouTube links", weeks("T2", 1, 2), "4c"),
    task("dates", "Date ranges and automatic date choice", weeks("T2", 1, 2)),
    task("reminders", "Reminders and calendar export", weeks("T2", 2, 3)),
    task("search", "Search", weeks("T2", 3, 3)),

    stage("cd", "Continuous deployment", "§9 §10",
          "Changes reach main only through checked pull requests, and Plannr deploys itself to AWS, "
          "ready for the trial."),
    task("protect", "Branch protection on main", weeks("T2", 2, 2), "§9"),
    task("aws", "Automatic deployment to AWS", weeks("T2", 3, 3), "§10"),

    stage("trial", "Trial and evaluation", "",
          "At least 7 people have used Plannr, and G1–G4 are analysed."),
    task("users", "User trial with at least 7 people", weeks("T2", 4, 5)),
    task("analysis", "Analysis of G1–G4", weeks("T2", 6, 6)),

    stage("final", "Final write-up", "",
          "The final report, the project management report and both AI declarations are submitted "
          "by noon on Thu 8 Apr.", checkpoint=False),
    deadline("Final report plan due (26 Feb)", col(FINAL_REPORT_PLAN)),
    deadline("Evaluation Day", week("T2", 7) + 1),
    task("report", "Final report", (week("T2", 6), col(REPORTS_DUE))),
    task("pm", "Project management report", (week("T2", 7), col(REPORTS_DUE))),
    deadline("Reports due (8 Apr)", col(REPORTS_DUE)),
]

# Arrows: (from, to). Each means "to" needs "from" first.
LINKS = [
    ("db", "claim"),
    ("m4", "shots"),
    ("m5", "shots"),
    ("m6", "test"),
    ("m7", "test"),
    ("test", "bio"),
    ("aws", "users"),
    ("users", "analysis"),
]

CHANGES = [
    "Every week is shown, including the four weeks of Christmas and the three weeks of Easter before the "
    "reports are due.",
    "The progress report moves from the end of Term 1 week 6 to noon on Thu 10 Dec (week 10), and the "
    "write-up moves with it, to weeks 8–10.",
    "New deadlines: the final report plan (Fri 26 Feb, Term 2 week 7) and Reports due on Thu 8 Apr, which "
    "covers the final report, the project management report and both AI declarations.",
    "Card creation, built in Term 1 week 3, is shown as M1 Proof of Concept, with the testing tool. "
    "Continuous integration was set up the same week; continuous deployment follows in Term 2, weeks 2–3, "
    "before the trial.",
    "The data pool moves to weeks 6–7. It was planned for weeks 3–5.",
    "The rest of the MVP work is split into stages M2–M8, each with its build steps, the parts of the "
    "architecture map they build, and a diamond for when the stage should be done.",
    "Unchanged: the other modules' deadlines, the Christmas buffer and Evaluation Day (end of Term 2 week 7).",
]


def layout() -> list[tuple[Row, bool]]:
    """Each row with whether it sits inside a stage; also works out each stage's span."""
    placed: list[tuple[Row, bool]] = []
    current: Row | None = None
    for row in ROWS:
        if row.kind in ("phase", "stage"):
            current = row if row.kind == "stage" else None
            placed.append((row, False))
            continue
        if row.top:
            current = None
        inside = current is not None
        if inside:
            if current.end == 0.0:
                current.start, current.end = row.start, row.end
            current.start = min(current.start, row.start)
            current.end = max(current.end, row.end)
        placed.append((row, inside))
    return placed


# ------------------------------------------------------------------- drawing

PAD, LABEL_W, MAP_W, CW, RH = 16, 360, 120, 40, 20
H1, H2, H3 = 22, 19, 17                 # header rows: periods, week numbers, week starts
TOP = PAD
X0 = PAD + LABEL_W + MAP_W              # left edge of the chart
Y0 = TOP + H1 + H2 + H3                 # top of the first row
WIDTH = X0 + COLUMNS * CW + PAD
LABEL_CHAR_PX = 6.3                     # rough width of one character of a 13px label

STYLE = """<style>
.gantt .bg{fill:var(--g-bg,#fff)}
.gantt .txt{fill:var(--g-text,#1c1d25);font-family:var(--g-font,Cambria,"Times New Roman",serif);font-size:13px;dominant-baseline:central}
.gantt .phase{font-weight:700;font-size:14px}
.gantt .stage{font-weight:700}
.gantt .dl{font-style:italic}
.gantt .map{font-size:11.5px;fill:var(--g-muted,#575a6e)}
.gantt .head{font-size:13.5px}
.gantt .num{font-size:12px}
.gantt .date{font-size:9.5px;fill:var(--g-muted,#575a6e)}
.gantt .maphead{font-size:10.5px;font-weight:700;letter-spacing:.08em;fill:var(--g-muted,#575a6e)}
.gantt .legend{font-size:12px;dominant-baseline:central}
.gantt .note{font-size:11px;fill:var(--g-muted,#575a6e)}
.gantt .grid{stroke:var(--g-grid,#a6a8b8);stroke-width:.7;stroke-dasharray:1 2.6}
.gantt .edge{stroke:var(--g-frame,#30313c);stroke-width:.8}
.gantt .frame{fill:none;stroke:var(--g-frame,#30313c);stroke-width:1}
.gantt .rule{stroke:var(--g-frame,#30313c);stroke-width:.6}
.gantt .vac{fill:var(--g-vac,rgba(40,42,80,.07))}
.gantt .band{fill:var(--g-band,#eef0fa)}
.gantt .phasebar{fill:#c06a2b}
.gantt .stagebar{fill:var(--g-stage,#403e8c)}
.gantt .stagetick{stroke:var(--g-stage,#403e8c);stroke-width:1.6}
.gantt .checkpoint{fill:var(--g-bg,#fff);stroke:var(--g-stage,#403e8c);stroke-width:1.6}
.gantt .taskbar{fill:#8d8bd6;stroke:var(--g-barline,#2a2a35);stroke-width:.8}
.gantt .coursebar{fill:#9d9ea8;stroke:var(--g-barline,#2a2a35);stroke-width:.8}
.gantt .deadline{fill:#c1272d;stroke:#6e1015;stroke-width:.8}
.gantt .link{fill:none;stroke:var(--g-line,#2a2a35);stroke-width:.9}
.gantt .arrowhead{fill:var(--g-line,#2a2a35)}
</style>"""


def x(c: float) -> float:
    return X0 + c * CW


def f(v: float) -> str:
    return f"{v:.1f}".rstrip("0").rstrip(".")


def text(px: float, py: float, s: str, cls: str, anchor: str = "start") -> str:
    a = "" if anchor == "start" else f' text-anchor="{anchor}"'
    return f'<text class="{cls}" x="{f(px)}" y="{f(py)}"{a}>{html.escape(s)}</text>'


def rect(px: float, py: float, w: float, h: float, cls: str, rx: float = 0) -> str:
    r = f' rx="{f(rx)}"' if rx else ""
    return f'<rect class="{cls}" x="{f(px)}" y="{f(py)}" width="{f(w)}" height="{f(h)}"{r}/>'


def line(x1: float, y1: float, x2: float, y2: float, cls: str) -> str:
    return f'<line class="{cls}" x1="{f(x1)}" y1="{f(y1)}" x2="{f(x2)}" y2="{f(y2)}"/>'


def diamond(cx: float, cy: float, hw: float, hh: float, cls: str) -> str:
    pts = f"{f(cx - hw)},{f(cy)} {f(cx)},{f(cy - hh)} {f(cx + hw)},{f(cy)} {f(cx)},{f(cy + hh)}"
    return f'<polygon class="{cls}" points="{pts}"/>'


def mark(row: Row, cy: float, out: list[str]) -> None:
    """The bar, bracket or diamond for one row."""
    xs, xe = x(row.start), x(row.end)
    if row.kind == "phase":
        out.append(rect(xs, cy - 3, xe - xs, 6, "phasebar", 3))
    elif row.kind == "stage":
        out.append(rect(xs, cy - 2, xe - xs, 4, "stagebar"))
        out.append(line(xs, cy - 5, xs, cy + 5, "stagetick"))
        if row.checkpoint:
            out.append(diamond(xe, cy, 7, 6, "checkpoint"))
        else:
            out.append(line(xe, cy - 5, xe, cy + 5, "stagetick"))
    elif row.kind in ("task", "course"):
        cls = "taskbar" if row.kind == "task" else "coursebar"
        out.append(rect(xs + 0.5, cy - 6.5, xe - xs - 1, 13, cls))
    elif row.kind == "deadline":
        out.append(diamond(xs, cy, 14, 5.5, "deadline"))


def draw() -> tuple[str, int, int]:
    rows = layout()
    for row, inside in rows:
        indent = {"phase": 0, "stage": 10}.get(row.kind, 24 if inside else 10)
        if indent + len(row.label) * LABEL_CHAR_PX > LABEL_W - 8:
            print(f"warning: label may run into the map column: {row.label!r}")
    bottom = Y0 + len(rows) * RH
    legend_y = bottom + 26
    height = legend_y + 24 + PAD
    o: list[str] = []
    add = o.append

    def cy(i: int) -> float:
        return Y0 + i * RH + RH / 2

    add(f'<svg xmlns="http://www.w3.org/2000/svg" class="gantt" viewBox="0 0 {WIDTH} {height}" '
        f'width="{WIDTH}" height="{height}" role="img" aria-labelledby="gantt-title">')
    add('<title id="gantt-title">Plannr project Gantt chart</title>')
    add(STYLE)
    add('<defs><marker id="gantt-arrow" viewBox="0 0 8 8" refX="7.6" refY="4" markerWidth="6.5" '
        'markerHeight="6.5" orient="auto"><path class="arrowhead" d="M0,0 L8,4 L0,8 z"/></marker></defs>')
    add(rect(0, 0, WIDTH, height, "bg"))

    # Shading: stage rows, then the holidays over them.
    for i, (row, _) in enumerate(rows):
        if row.kind == "stage":
            add(rect(PAD, Y0 + i * RH, x(COLUMNS) - PAD, RH, "band"))
    for _, _, first, length, holiday in PERIODS:
        if holiday:
            add(rect(x(first), TOP + H1, length * CW, bottom - TOP - H1, "vac"))

    # Grid.
    for c in range(1, COLUMNS):
        add(line(x(c), Y0, x(c), bottom, "grid"))
    for i in range(1, len(rows)):
        add(line(x(0), Y0 + i * RH, x(COLUMNS), Y0 + i * RH, "grid"))
    for i, (row, _) in enumerate(rows):
        if row.kind == "phase" and i:
            add(line(PAD, Y0 + i * RH, x(COLUMNS), Y0 + i * RH, "rule"))

    # Header: periods, week numbers, the Monday each week starts.
    add(rect(x(0), TOP, COLUMNS * CW, bottom - TOP, "frame"))
    for yy in (TOP + H1, TOP + H1 + H2, Y0):
        add(line(x(0), yy, x(COLUMNS), yy, "edge"))
    for name, _, first, length, _ in PERIODS:
        if first:
            add(line(x(first), TOP, x(first), Y0, "edge"))
        add(text(x(first + length / 2), TOP + H1 / 2, name, "txt head", "middle"))
    for c in range(COLUMNS):
        if c:
            add(line(x(c), TOP + H1, x(c), Y0, "edge"))
        add(text(x(c) + CW / 2, TOP + H1 + H2 / 2, str(period_of(c)[2]), "txt num", "middle"))
        monday = START + dt.timedelta(weeks=c)
        add(text(x(c) + CW / 2, TOP + H1 + H2 + H3 / 2, f"{monday.day} {monday:%b}", "txt date", "middle"))
    add(text(PAD + LABEL_W + 2, TOP + H1 + H2 + H3 / 2, "MAP", "txt maphead"))

    # Labels and map references.
    for i, (row, inside) in enumerate(rows):
        indent = {"phase": 0, "stage": 10}.get(row.kind, 24 if inside else 10)
        cls = {"phase": "txt phase", "stage": "txt stage", "deadline": "txt dl"}.get(row.kind, "txt")
        add(text(PAD + indent, cy(i), row.label, cls))
        if row.map:
            add(text(PAD + LABEL_W + 2, cy(i), row.map, "txt map"))

    # Dependency arrows, under the bars so they pass behind them.
    index = {row.key: i for i, (row, _) in enumerate(rows) if row.key}
    for a, b in LINKS:
        src, dst = rows[index[a]][0], rows[index[b]][0]
        x1 = x(src.end) + (7 if src.kind == "stage" and src.checkpoint else 0)
        y1, y2, x2 = cy(index[a]), cy(index[b]), x(dst.start)
        ymid = y2 - RH / 2
        add(f'<path class="link" marker-end="url(#gantt-arrow)" d="M{f(x1)},{f(y1)} H{f(x1 + 6)} '
            f'V{f(ymid)} H{f(x2 - 7)} V{f(y2)} H{f(x2 - 1)}"/>')

    for i, (row, _) in enumerate(rows):
        mark(row, cy(i), o)

    # Legend.
    lx, ly = PAD, legend_y
    items = [
        ("phase", "Phase"), ("stage", "Stage, done by its diamond"), ("task", "Task"),
        ("course", "Another module"), ("deadline", "Deadline"), ("link", "Needs the one before"),
    ]
    for kind, label in items:
        if kind == "phase":
            add(rect(lx, ly - 3, 30, 6, "phasebar", 3))
        elif kind == "stage":
            add(rect(lx, ly - 2, 24, 4, "stagebar"))
            add(line(lx, ly - 5, lx, ly + 5, "stagetick"))
            add(diamond(lx + 24, ly, 7, 6, "checkpoint"))
        elif kind in ("task", "course"):
            add(rect(lx, ly - 6.5, 30, 13, "taskbar" if kind == "task" else "coursebar"))
        elif kind == "deadline":
            add(diamond(lx + 15, ly, 14, 5.5, "deadline"))
        elif kind == "link":
            add(f'<path class="link" marker-end="url(#gantt-arrow)" d="M{f(lx)},{f(ly)} H{f(lx + 29)}"/>')
        add(text(lx + 40, ly, label, "txt legend"))
        lx += 40 + len(label) * 6.1 + 26
    add(text(PAD, legend_y + 22,
             "Map: the parts (2a, 4c …), steps (② …) and sections (§4 …) of the architecture map. "
             "Shaded weeks are the Christmas and Easter holidays.", "txt note"))
    add("</svg>")
    return "\n".join(o), WIDTH, height


# ---------------------------------------------------------------------- page

PAGE = string.Template("""<title>Plannr Project Plan</title>
<meta name="claude:viewport-fit-sides" content="cover">
<link rel="preconnect" href="https://fonts.googleapis.com">
<link rel="preconnect" href="https://fonts.gstatic.com" crossorigin>
<link rel="stylesheet" href="https://fonts.googleapis.com/css2?family=Inter:wght@400;500;600&family=Source+Serif+4:opsz,wght@8..60,400;8..60,600;8..60,700&display=swap">
<style>
/* Layout: a reading column for the words; the chart and the stage table run full width, each in its own scroller. */
:root {
  --bg: #f4f5f9; --surface: #ffffff; --ink: #1b1c24; --muted: #5a5d70; --rule: #d8dae5;
  --accent: #403e8c; --deadline: #b3242b; --band: #eef0fa;
  --serif: "Source Serif 4", Cambria, "Times New Roman", serif;
  --sans: Inter, "Segoe UI", system-ui, sans-serif;
  --g-bg: var(--surface); --g-text: var(--ink); --g-muted: var(--muted); --g-grid: #a6a8b8;
  --g-frame: #30313c; --g-band: var(--band); --g-vac: rgba(40, 42, 80, .07); --g-stage: var(--accent);
  --g-line: #2a2a35; --g-barline: #2a2a35; --g-font: var(--serif);
}
@media (prefers-color-scheme: dark) {
  :root:not([data-theme="light"]) {
    --bg: #111219; --surface: #1a1c26; --ink: #e6e7ef; --muted: #a3a6ba; --rule: #2d3042;
    --accent: #a3a1f2; --deadline: #f0767c; --band: #242742;
    --g-grid: #4d5066; --g-frame: #8c8fa6; --g-vac: rgba(255, 255, 255, .05); --g-line: #c9cbe0;
    --g-barline: #0c0d12; color-scheme: dark;
  }
}
:root[data-theme="dark"] {
  --bg: #111219; --surface: #1a1c26; --ink: #e6e7ef; --muted: #a3a6ba; --rule: #2d3042;
  --accent: #a3a1f2; --deadline: #f0767c; --band: #242742;
  --g-grid: #4d5066; --g-frame: #8c8fa6; --g-vac: rgba(255, 255, 255, .05); --g-line: #c9cbe0;
  --g-barline: #0c0d12; color-scheme: dark;
}
body { background: var(--bg); color: var(--ink); font: 15px/1.6 var(--sans); }
.page {
  max-width: 1640px; margin: 0 auto; display: grid; gap: 44px;
  padding-block: 40px 64px;
  padding-left: max(16px, env(safe-area-inset-left, 0px));
  padding-right: max(16px, env(safe-area-inset-right, 0px));
}
.page > * { min-width: 0; }
.prose { max-width: 68ch; }
h1, h2 { font-family: var(--serif); font-weight: 650; line-height: 1.15; text-wrap: balance; margin: 0; }
h1 { font-size: clamp(2rem, 4.5vw, 2.8rem); }
h2 { font-size: 1.45rem; margin-bottom: 14px; }
p { margin: 0; }
.eyebrow { font-size: .74rem; font-weight: 600; letter-spacing: .12em; text-transform: uppercase; color: var(--muted); margin-bottom: 10px; }
.lede { color: var(--muted); margin-top: 12px; }
a { color: var(--accent); text-underline-offset: 2px; }
a:focus-visible { outline: 2px solid var(--accent); outline-offset: 2px; border-radius: 2px; }
.dates { display: grid; grid-template-columns: repeat(auto-fit, minmax(220px, 1fr)); gap: 12px; }
.date { background: var(--surface); border: 1px solid var(--rule); border-radius: 6px; padding: 14px 16px; display: grid; gap: 4px; align-content: start; min-width: 0; }
.date .when { font-family: var(--serif); font-size: 1.3rem; font-weight: 600; display: flex; align-items: center; gap: 10px; }
.date .when::before { content: ""; width: 9px; height: 9px; flex: none; background: var(--deadline); transform: rotate(45deg); }
.date.own .when::before { background: transparent; box-shadow: inset 0 0 0 2px var(--deadline); }
.date .what { font-weight: 500; }
.date .meta { color: var(--muted); font-size: .84rem; font-variant-numeric: tabular-nums; }
.scroller { background: var(--surface); border: 1px solid var(--rule); border-radius: 6px; overflow-x: auto; }
.scroller svg { display: block; width: 100%; min-width: 1200px; height: auto; }
.note { color: var(--muted); font-size: .86rem; margin-top: 10px; }
.intro { margin-bottom: 16px; }
table { border-collapse: collapse; width: 100%; min-width: 900px; font-size: .9rem; }
th, td { text-align: left; vertical-align: top; padding: 11px 16px; border-bottom: 1px solid var(--rule); }
th { font-size: .7rem; font-weight: 600; letter-spacing: .09em; text-transform: uppercase; color: var(--muted); }
tbody tr:last-child td { border-bottom: 0; }
td.stage { font-family: var(--serif); font-size: 1rem; font-weight: 600; }
td.wk { white-space: nowrap; font-variant-numeric: tabular-nums; }
td.map, .code { color: var(--accent); white-space: nowrap; }
.code { font-size: .82em; margin-left: .4em; }
ul { margin: 0; padding-left: 1.15em; }
li + li { margin-top: 4px; }
.changes li + li { margin-top: 8px; }
</style>

<main class="page">
  <header class="prose">
    <p class="eyebrow">CS310 · Plannr</p>
    <h1>Project plan</h1>
    <p class="lede">The Gantt chart for the real deadlines and term dates, with every week shown. The MVP
    work is split into stages, each with its build steps, the parts of the
    <a href="$architecture" target="_blank" rel="noopener">architecture map</a> they build, and a
    diamond for when the stage should be done.</p>
  </header>

  <section aria-labelledby="dates-h">
    <h2 id="dates-h">Deadlines</h2>
    <div class="dates">
$dates
    </div>
  </section>

  <section aria-labelledby="chart-h">
    <h2 id="chart-h">Gantt chart</h2>
    <div class="scroller">
$chart
    </div>
    <p class="note">On a narrow screen, scroll the chart sideways. The PNG and PDF versions are in
    the repository, in <code>docs/plan/</code>.</p>
  </section>

  <section aria-labelledby="stages-h">
    <h2 id="stages-h">What each stage delivers</h2>
    <p class="prose intro">"Done when" is what should be true at the stage's diamond on the chart.
    The map column names the parts (2a), steps (②) and sections (§4) of the
    <a href="$architecture" target="_blank" rel="noopener">architecture map</a> each stage builds.</p>
    <div class="scroller">
      <table>
        <thead><tr><th>Stage</th><th>Weeks</th><th>Map</th><th>Sub-tasks</th><th>Done when</th></tr></thead>
        <tbody>
$stages
        </tbody>
      </table>
    </div>
  </section>

  <section class="prose" aria-labelledby="changes-h">
    <h2 id="changes-h">Changes from the original chart</h2>
    <ul class="changes">
$changes
    </ul>
  </section>
</main>
""")


def page(svg: str) -> str:
    e = html.escape
    rows = layout()

    dates = []
    for when, what, kind, timed in DEADLINES:
        own = " own" if kind != "Submission" else ""
        clock = ", 12 noon" if timed else ""
        dates.append(
            f'      <div class="date{own}"><span class="when">{e(day(when))}</span>'
            f'<span class="what">{e(what)}</span>'
            f'<span class="meta">{e(kind)} · {e(term_week_words(when))}{clock}</span></div>')

    groups: list[tuple[Row, list[Row]]] = []
    current: list[Row] | None = None
    for row, inside in rows:
        if row.kind == "stage":
            current = []
            groups.append((row, current))
        elif inside and current is not None:
            current.append(row)
    stages = []
    for row, items in groups:
        subs = "".join(
            f"<li>{e(item.label)}" + (f'<span class="code">{e(item.map)}</span>' if item.map else "") + "</li>"
            for item in items)
        stages.append(
            f'          <tr><td class="stage">{e(row.label)}</td><td class="wk">{e(span_name(row.start, row.end))}</td>'
            f'<td class="map">{e(row.map) or "—"}</td><td><ul>{subs}</ul></td><td>{e(row.done)}</td></tr>')

    return PAGE.substitute(
        architecture=ARCHITECTURE_PAGE,
        dates="\n".join(dates),
        chart=svg,
        stages="\n".join(stages),
        changes="\n".join(f"      <li>{e(c)}</li>" for c in CHANGES),
    )


# -------------------------------------------------------------------- export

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
        found = shutil.which(name)
        if found:
            return found
    raise SystemExit("--export needs Microsoft Edge or Google Chrome.")


def wait_for(path: pathlib.Path, seconds: float = 90) -> None:
    """Edge's launcher can exit before the browser it starts has written its file."""
    deadline_at, last = time.monotonic() + seconds, -1
    while time.monotonic() < deadline_at:
        size = path.stat().st_size if path.exists() else -1
        if size > 0 and size == last:
            return
        last = size
        time.sleep(0.5)
    raise SystemExit(f"The browser didn't write {path.name}.")


def export(svg: str, width: int, height: int) -> None:
    """PNG (twice the size, for sharpness) and a one-page PDF the size of the chart."""
    browser = find_browser()
    png, pdf = HERE / "gantt.png", HERE / "gantt.pdf"
    skipped = []
    for old in (png, pdf):
        try:
            old.unlink(missing_ok=True)
        except PermissionError:
            skipped.append(old)
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as tmp:
        wrapper = pathlib.Path(tmp, "chart.html")
        wrapper.write_text(
            "<!doctype html><meta charset='utf-8'><style>"
            f"@page{{size:{width}px {height}px;margin:0}}"
            "html,body{margin:0;-webkit-print-color-adjust:exact;print-color-adjust:exact}"
            "svg{display:block}</style>" + svg,
            encoding="utf-8")
        common = [browser, "--headless=new", "--disable-gpu", "--no-first-run",
                  "--no-default-browser-check", "--hide-scrollbars",
                  f"--user-data-dir={pathlib.Path(tmp, 'profile')}"]
        if png not in skipped:
            subprocess.run(common + [f"--window-size={width},{height}", "--force-device-scale-factor=2",
                                     f"--screenshot={png}", wrapper.as_uri()],
                           check=True, timeout=120, capture_output=True)
            wait_for(png)
        if pdf not in skipped:
            subprocess.run(common + ["--no-pdf-header-footer", f"--print-to-pdf={pdf}", wrapper.as_uri()],
                           check=True, timeout=120, capture_output=True)
            wait_for(pdf)
    if skipped:
        names = " and ".join(p.name for p in skipped)
        raise SystemExit(f"Not updated: {names} is open in another program. Close it and run this again.")


def main() -> None:
    parser = argparse.ArgumentParser(description="Draw Plannr's Gantt chart and plan page.")
    parser.add_argument("--export", action="store_true",
                        help="also write gantt.png and gantt.pdf (needs Edge or Chrome)")
    args = parser.parse_args()

    svg, width, height = draw()
    (HERE / "gantt.svg").write_text(svg + "\n", encoding="utf-8", newline="\n")
    (HERE / "plan.html").write_text(page(svg), encoding="utf-8", newline="\n")
    written = ["gantt.svg", "plan.html"]
    if args.export:
        export(svg, width, height)
        written += ["gantt.png", "gantt.pdf"]
    print(f"Wrote {', '.join(written)} in {HERE} ({width}x{height}).")


if __name__ == "__main__":
    main()
