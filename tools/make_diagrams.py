#!/usr/bin/env python3
"""Generate the presentation diagrams as 1920x1080 SVG files in presentation/diagrams/.

Every diagram describes the controller exactly as implemented in src/HeatController/Brain/.
The two charts (09, 10) are drawn from real bench output (docs/results/, docs/handoff/plot_data.json).
Render PNGs afterwards with headless Edge (see presentation/diagrams/README in the commit message).

Usage: python tools/make_diagrams.py
"""
import json
from pathlib import Path
from xml.sax.saxutils import escape

ROOT = Path(__file__).resolve().parent.parent
OUT = ROOT / "presentation" / "diagrams"
W, H = 1920, 1080

INK, MUTED, LINE, SOFT, BG = "#17212b", "#5b6874", "#c9d3dc", "#f2f6f8", "#ffffff"
TEAL, TEAL_SOFT = "#0b7a75", "#dcf0ee"
AMBER, AMBER_SOFT = "#b5651d", "#f7e8da"
RED, RED_SOFT = "#b3362a", "#f8e1de"
GREEN, GREEN_SOFT = "#2e7d3e", "#e2f2e5"
FONT = "Segoe UI, Helvetica Neue, Arial, sans-serif"
MONO = "Cascadia Mono, Consolas, monospace"


# ----------------------------------------------------------------------------- primitives
def svg_doc(body, title, subtitle):
    head = (f'<svg xmlns="http://www.w3.org/2000/svg" width="{W}" height="{H}" viewBox="0 0 {W} {H}" '
            f'font-family="{FONT}">'
            '<defs>'
            f'<marker id="a" markerWidth="12" markerHeight="12" refX="10" refY="6" orient="auto" markerUnits="userSpaceOnUse">'
            f'<path d="M0,0 L12,6 L0,12 z" fill="{MUTED}"/></marker>'
            f'<marker id="at" markerWidth="12" markerHeight="12" refX="10" refY="6" orient="auto" markerUnits="userSpaceOnUse">'
            f'<path d="M0,0 L12,6 L0,12 z" fill="{TEAL}"/></marker>'
            f'<marker id="ar" markerWidth="12" markerHeight="12" refX="10" refY="6" orient="auto" markerUnits="userSpaceOnUse">'
            f'<path d="M0,0 L12,6 L0,12 z" fill="{RED}"/></marker>'
            '</defs>'
            f'<rect width="{W}" height="{H}" fill="{BG}"/>'
            f'<rect x="0" y="0" width="16" height="{H}" fill="{TEAL}"/>')
    t = text(80, 92, title, 50, INK, weight=700)
    s = text(80, 140, subtitle, 26, MUTED)
    return head + t + s + body + "</svg>"


def text(x, y, s, size=24, fill=INK, weight=400, anchor="start", family=None, italic=False):
    fam = f' font-family="{family}"' if family else ""
    st = ' font-style="italic"' if italic else ""
    return (f'<text x="{x}" y="{y}" font-size="{size}" fill="{fill}" font-weight="{weight}" '
            f'text-anchor="{anchor}"{fam}{st}>{escape(s)}</text>')


def lines(x, y, rows, size=22, fill=INK, gap=1.35, anchor="start", weight=400, family=None):
    return "".join(text(x, y + i * size * gap, r, size, fill, weight, anchor, family) for i, r in enumerate(rows))


def box(x, y, w, h, fill=BG, stroke=LINE, sw=2, r=14, dash=None):
    d = f' stroke-dasharray="{dash}"' if dash else ""
    return f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="{r}" fill="{fill}" stroke="{stroke}" stroke-width="{sw}"{d}/>'


def arrow(points, color=MUTED, sw=3, dash=None, marker="a"):
    d = "M" + " L".join(f"{x},{y}" for x, y in points)
    da = f' stroke-dasharray="{dash}"' if dash else ""
    return f'<path d="{d}" fill="none" stroke="{color}" stroke-width="{sw}"{da} marker-end="url(#{marker})"/>'


def label(x, y, s, size=20, fill=MUTED, anchor="middle", bg=BG, weight=600):
    w = len(s) * size * 0.56 + 16
    bx = x - w / 2 if anchor == "middle" else (x if anchor == "start" else x - w)
    return (f'<rect x="{bx}" y="{y - size}" width="{w}" height="{size * 1.45}" rx="6" fill="{bg}"/>'
            + text(x if anchor != "start" else x + 8, y, s, size, fill, weight, anchor))


def decision(cx, cy, w, h, rows, fill=SOFT, stroke=MUTED, size=23):
    """Hexagonal decision shape centred at (cx, cy)."""
    k = h / 2
    pts = [(cx - w / 2 + k, cy - h / 2), (cx + w / 2 - k, cy - h / 2), (cx + w / 2, cy),
           (cx + w / 2 - k, cy + h / 2), (cx - w / 2 + k, cy + h / 2), (cx - w / 2, cy)]
    poly = f'<polygon points="{" ".join(f"{x},{y}" for x, y in pts)}" fill="{fill}" stroke="{stroke}" stroke-width="2"/>'
    y0 = cy - (len(rows) - 1) * size * 0.68 + size * 0.35
    return poly + lines(cx, y0, rows, size, INK, 1.36, "middle")


def card(x, y, w, h, title, sub=None, body=(), fill=BG, stroke=LINE, title_fill=INK, sw=2, tsize=30, bsize=22):
    out = box(x, y, w, h, fill, stroke, sw)
    ty = y + 46
    out += text(x + 24, ty, title, tsize, title_fill, 700)
    if sub:
        out += text(x + 24, ty + 32, sub, 19, MUTED, family=MONO)
        ty += 32
    out += lines(x + 24, ty + 40, body, bsize, INK)
    return out


def save(name, svg):
    OUT.mkdir(parents=True, exist_ok=True)
    (OUT / f"{name}.svg").write_text(svg, encoding="utf-8")
    print("wrote", name)


# ----------------------------------------------------------------------------- 01 pipeline
def d01_pipeline():
    b = ""
    w, h, gap = 330, 250, 70
    x0 = (W - (4 * w + 3 * gap)) / 2
    xs = [x0 + i * (w + gap) for i in range(4)]
    r1, r2 = 220, 560
    stages = [
        ("1 Validate", "ObservationValidator", ["Parse every cell safely", "Dead-reckon pose when", "localization drops", "Drop stale / fake detections"]),
        ("2 Track", "TrackManager · KalmanTrack", ["Kalman filter per target", "Match by position, not ID", "Vote on armor ID"]),
        ("3 Select", "TargetSelector", ["Armor priority 1 → 5", "Sticky through noise and", "1.5 s of occlusion"]),
        ("4 Aim", "AimSolver", ["Yaw + pitch at the", "filtered target", "Projectile speed 30 m/s"]),
        ("5 Drive", "DriveController", ["Close to 4 m standoff", "Turn toward target", "Collision + boundary rules"]),
        ("6 Fire", "FireController", ["One pulse only when fresh,", "accurate and aligned", "Own ammo + cooldown count"]),
        ("7 Safety gate", "SafetyGate", ["E-stop, disabled, faults,", "permissions", "Can only make it safer"]),
        ("8 Limit", "Limits", ["Acceleration ramp", "(skipped for stops)", "Clamp every limit"]),
    ]
    for i, (t, sub, body) in enumerate(stages):
        x, y = xs[i % 4], (r1 if i < 4 else r2)
        gate = i == 6
        b += card(x, y, w, h, t, sub, body, fill=TEAL_SOFT if gate else BG, stroke=TEAL if gate else LINE,
                  title_fill=TEAL if gate else INK, sw=4 if gate else 2)
    for row in (r1, r2):
        for i in range(3):
            b += arrow([(xs[i] + w + 6, row + h / 2), (xs[i + 1] - 8, row + h / 2)])
    # row 1 -> row 2
    b += arrow([(xs[3] + w / 2, r1 + h + 4), (xs[3] + w / 2, r1 + h + 40), (xs[0] + w / 2, r1 + h + 40), (xs[0] + w / 2, r2 - 8)])
    # input / output
    b += text(xs[0] + 56, r1 - 18, "observation row in  (20 per second)", 22, MUTED, 600)
    b += arrow([(xs[0] + 30, r1 - 44), (xs[0] + 30, r1 - 6)], TEAL, 3, marker="at")
    b += text(xs[3] + w, r2 + h + 44, "command row out  (exactly one per input row)", 22, MUTED, 600, "end")
    b += arrow([(xs[3] + w / 2, r2 + h + 4), (xs[3] + w / 2, r2 + h + 24)], TEAL, 3, marker="at")
    # memory band
    my = 900
    b += box(xs[0], my, 4 * w + 3 * gap, 110, SOFT, LINE, 2, dash="10 8")
    b += text(xs[0] + 30, my + 46, "Memory carried to the next frame", 26, INK, 700)
    b += text(xs[0] + 30, my + 84, "target tracks  ·  selected target  ·  shots fired and time of last shot  ·  previous drive command", 23, MUTED)
    return svg_doc(b, "How the controller works: one pass per frame",
                   "Eight stages run in order for every row; the safety gate always has the final word")


# ----------------------------------------------------------------------------- 02 kalman
def d02_kalman():
    b = ""
    # cycle on the left
    cx, cy, R = 520, 590, 250
    nodes = [("Predict", ["Move each track forward", "by velocity × time", "Uncertainty grows"], (cx, cy - R)),
             ("Match", ["Pair each detection with", "the nearest predicted track", "inside its gate"], (cx + R * 0.95, cy + R * 0.62)),
             ("Update", ["Blend prediction and", "detection by how much", "each can be trusted"], (cx - R * 0.95, cy + R * 0.62))]
    bw, bh = 380, 170
    for t, body, (x, y) in nodes:
        b += box(x - bw / 2, y - bh / 2, bw, bh, BG, TEAL, 3)
        b += text(x, y - bh / 2 + 44, t, 32, TEAL, 700, "middle")
        b += lines(x, y - bh / 2 + 84, body, 22, INK, 1.32, "middle")
    p, m, u = [n[2] for n in nodes]
    b += arrow([(p[0] + bw / 2 + 6, p[1] + 20), (m[0] - 30, m[1] - bh / 2 - 8)], TEAL, 4, marker="at")
    b += arrow([(m[0] - bw / 2 - 6, m[1] + 30), (u[0] + bw / 2 + 8, u[1] + 30)], TEAL, 4, marker="at")
    b += arrow([(u[0] + 30, u[1] - bh / 2 - 6), (p[0] - bw / 2 - 8, p[1] + 20)], TEAL, 4, marker="at")
    b += text(cx, cy + 40, "every frame", 24, MUTED, 600, "middle")
    b += text(cx, cy + 72, "(1/20 s)", 22, MUTED, 400, "middle")

    # right: schematic of noisy detections vs filtered estimate
    px, py, pw, ph = 1060, 230, 780, 470
    b += box(px, py, pw, ph, SOFT, LINE, 2)
    b += text(px + 28, py + 46, "What the filter does (schematic)", 26, INK, 700)
    # deterministic jitter pattern, purely illustrative
    jit = [0.9, -1.4, 0.3, 1.8, -0.7, -1.9, 1.1, 0.2, -1.2, 1.5, -0.4, 0.8, -1.6, 1.3, -0.2, 0.6, -1.1, 1.7, -0.9, 0.4]
    x1, y1, x2, y2 = px + 70, py + 380, px + pw - 70, py + 130
    n = len(jit)
    for i, j in enumerate(jit):
        t = i / (n - 1)
        x = x1 + (x2 - x1) * t
        y = y1 + (y2 - y1) * t
        b += f'<circle cx="{x:.1f}" cy="{y + j * 26:.1f}" r="8" fill="{AMBER}" opacity="0.85"/>'
    b += f'<line x1="{x1}" y1="{y1}" x2="{x2}" y2="{y2}" stroke="{INK}" stroke-width="3" stroke-dasharray="10 8"/>'
    sm = [0.5, -0.3, 0.1, 0.35, 0.05, -0.25, 0.15, 0.1, -0.12, 0.18, 0.0, 0.08, -0.15, 0.1, -0.02, 0.05, -0.08, 0.12, -0.06, 0.03]
    pts = " ".join(f"{x1 + (x2 - x1) * i / (n - 1):.1f},{y1 + (y2 - y1) * i / (n - 1) + s * 26:.1f}" for i, s in enumerate(sm))
    b += f'<polyline points="{pts}" fill="none" stroke="{TEAL}" stroke-width="6" stroke-linejoin="round"/>'
    ly = py + ph - 36
    b += f'<circle cx="{px + 40}" cy="{ly - 7}" r="8" fill="{AMBER}"/>' + text(px + 58, ly, "raw detections", 21, INK)
    b += f'<line x1="{px + 250}" y1="{ly - 7}" x2="{px + 300}" y2="{ly - 7}" stroke="{TEAL}" stroke-width="6"/>' + text(px + 312, ly, "filtered estimate", 21, INK)
    b += f'<line x1="{px + 520}" y1="{ly - 7}" x2="{px + 570}" y2="{ly - 7}" stroke="{INK}" stroke-width="3" stroke-dasharray="10 8"/>' + text(px + 582, ly, "true path", 21, INK)

    # measured result
    b += box(px, 740, pw, 250, TEAL_SOFT, TEAL, 3)
    b += text(px + 28, 800, "Measured with our filter settings, hard-mode noise", 24, TEAL, 700)
    b += text(px + 28, 880, "4.6× closer to the truth", 54, INK, 700)
    b += text(px + 28, 930, "average error per axis: 8.8 cm raw → 1.9 cm filtered", 25, INK)
    b += text(px + 28, 966, "It also estimates velocity and its own uncertainty, used by the fire controller.", 21, MUTED)
    return svg_doc(b, "Tracking: a Kalman filter for every target",
                   "Predict where each target should be, then correct with the new detection")


# ----------------------------------------------------------------------------- 03 association
def d03_association():
    b = ""
    # two frames side by side
    def frame(ox, title, det_ids, note):
        out = box(ox, 220, 800, 560, SOFT, LINE, 2)
        out += text(ox + 30, 268, title, 28, INK, 700)
        # predicted track positions + gates
        tracks = [(ox + 220, 480, "our track A", "armor 1"), (ox + 580, 480, "our track B", "armor 2")]
        dets = [(ox + 245, 455, det_ids[0]), (ox + 605, 460, det_ids[1])]
        for (x, y, name, armor) in tracks:
            out += f'<circle cx="{x}" cy="{y}" r="110" fill="{TEAL_SOFT}" stroke="{TEAL}" stroke-width="3" stroke-dasharray="10 8"/>'
            out += f'<circle cx="{x}" cy="{y}" r="12" fill="{TEAL}"/>'
            out += text(x, y - 124, f"{name} · {armor}", 22, TEAL, 700, "middle")
        for (x, y, tid) in dets:
            out += f'<rect x="{x - 11}" y="{y - 11}" width="22" height="22" fill="{AMBER}" transform="rotate(45 {x} {y})"/>'
            out += text(x - 20, y + 62, "detection", 20, AMBER, 700, "middle")
            out += text(x - 20, y + 88, f"track_id {tid}", 20, AMBER, 700, "middle")
        lx, ly = ox + 30, 655
        out += f'<circle cx="{lx + 10}" cy="{ly - 7}" r="10" fill="{TEAL}"/>' + text(lx + 30, ly, "predicted track position", 20, INK)
        out += f'<rect x="{lx + 290}" y="{ly - 17}" width="18" height="18" fill="{AMBER}" transform="rotate(45 {lx + 299} {ly - 8})"/>' + text(lx + 320, ly, "detection", 20, INK)
        out += f'<circle cx="{lx + 450}" cy="{ly - 7}" r="12" fill="{TEAL_SOFT}" stroke="{TEAL}" stroke-width="2" stroke-dasharray="5 4"/>' + text(lx + 472, ly, "gate", 20, INK)
        out += lines(ox + 30, 735, note, 22, INK)
        return out
    b += frame(80, "Frame 300", ("100", "101"), ["Each detection lands inside the gate", "of the track it belongs to."])
    b += frame(1040, "Frame 301: camera tracker renumbers", ("555", "556"), ["IDs changed, positions didn't: same", "tracks matched, identity kept."])
    b += arrow([(890, 500), (1030, 500)], TEAL, 5, marker="at")

    b += box(80, 820, 1760, 190, BG, LINE, 2)
    b += text(110, 870, "How a match is decided", 26, INK, 700)
    b += lines(110, 912, ["1. Predict every track to the current time.  2. Gate radius grows with target speed, time unseen and uncertainty.",
                          "3. Closest pairs are matched first.  4. A matching track_id only halves the distance score: a tie-breaker, never the rule.",
                          "Armor IDs are voted over time, so one misread plate (e.g. armor 99) can't change which target a track is."], 22, INK, 1.42)
    return svg_doc(b, "Matching detections by position, not by ID",
                   "Track IDs from the camera can change; the physical target doesn't")


# ----------------------------------------------------------------------------- 04 lifecycle
def d04_lifecycle():
    b = ""
    def state(x, y, w, h, t, body, fill, stroke, tf):
        return box(x, y, w, h, fill, stroke, 3, 40) + text(x + w / 2, y + 52, t, 32, tf, 700, "middle") + lines(x + w / 2, y + 92, body, 22, INK, 1.32, "middle")
    # start dot
    b += f'<circle cx="160" cy="440" r="22" fill="{INK}"/>' + text(160, 500, "unmatched", 22, MUTED, 600, "middle") + text(160, 528, "detection", 22, MUTED, 600, "middle")
    b += state(330, 360, 360, 170, "Tentative", ["seen once", "aim allowed, never fire"], SOFT, MUTED, INK)
    b += state(900, 360, 380, 170, "Confirmed", ["detected this frame", "can be fired at"], TEAL_SOFT, TEAL, TEAL)
    b += state(900, 720, 380, 170, "Coasting", ["not detected this frame", "follows its prediction"], AMBER_SOFT, AMBER, AMBER)
    b += state(1480, 540, 300, 170, "Deleted", ["track removed"], RED_SOFT, RED, RED)
    b += arrow([(184, 440), (322, 440)])
    b += arrow([(694, 420), (892, 420)], TEAL, 4, marker="at") + label(793, 404, "2 hits within 5 frames", 21, TEAL)
    b += arrow([(510, 356), (510, 270), (1630, 270), (1630, 532)], RED, 3, marker="ar") + label(1070, 256, "not confirmed within 5 frames", 21, RED)
    b += arrow([(1040, 534), (1040, 712)]) + label(1040, 630, "no detection", 21)
    b += arrow([(1140, 716), (1140, 538)], TEAL, 4, marker="at") + label(1140, 680, "detected again", 21, TEAL)
    b += arrow([(1284, 805), (1630, 805), (1630, 718)], RED, 3, marker="ar") + label(1460, 790, "unseen for more than 2 s", 21, RED)
    b += box(80, 920, 1760, 110, SOFT, LINE, 2)
    b += text(110, 968, "Why these numbers", 24, INK, 700)
    b += text(110, 1006, "2 hits: random fake detections never land in the same gate twice.   2 s of coasting: a 1 s occlusion keeps its track and target.", 22, INK)
    return svg_doc(b, "Track lifecycle", "How a detection becomes a target the controller is allowed to shoot at")


# ----------------------------------------------------------------------------- 05 selection
def d05_selection():
    b = ""
    cx = 620
    b += box(cx - 150, 190, 300, 66, INK, INK, 2, 33) + text(cx, 232, "each frame", 26, BG, 700, "middle")
    b += decision(cx, 345, 760, 110, ["Current target still known", "and seen within the last 1.5 s?"])
    b += decision(cx, 545, 760, 110, ["Any confirmed target", "detected this frame?"])
    b += decision(cx, 745, 760, 110, ["Any tentative target", "detected this frame?"])
    b += arrow([(cx, 258), (cx, 286)])
    b += arrow([(cx, 402), (cx, 486)]) + label(cx + 30, 452, "no", 22, MUTED, "start")
    b += arrow([(cx, 602), (cx, 686)]) + label(cx + 30, 652, "no", 22, MUTED, "start")
    b += arrow([(cx, 802), (cx, 880)]) + label(cx + 30, 848, "no", 22, MUTED, "start")
    # outcomes
    ox, ow = 1120, 720
    b += decision(ox + ow / 2, 345, ow, 110, ["Another target clearly better", "for 5 frames in a row?"])
    b += arrow([(cx + 382, 345), (ox - 6, 345)]) + label(cx + 450, 330, "yes", 22, TEAL)
    b += card(ox, 430, 340, 120, "Keep current", None, ["no flickering between targets"], TEAL_SOFT, TEAL, TEAL, 3, 26, 20)
    b += card(ox + 380, 430, 340, 120, "Switch", None, ["to the better target"], BG, LINE, INK, 2, 26, 20)
    b += arrow([(ox + 170, 401), (ox + 170, 424)]) + label(ox + 210, 420, "no", 20)
    b += arrow([(ox + 550, 401), (ox + 550, 424)]) + label(ox + 595, 420, "yes", 20, TEAL)
    b += card(ox, 600, ow, 150, "Pick the best confirmed target", None,
              ["lowest armor ID first (1 → 5); ties broken by distance,", "confidence, track age, speed and launcher reach"], BG, LINE, INK, 2, 26, 21)
    b += arrow([(cx + 382, 545), (ox - 20, 545), (ox - 20, 640), (ox - 6, 640)]) + label(cx + 450, 530, "yes", 22, TEAL)
    b += card(ox, 790, ow, 120, "Aim and drive at it, never fire", None, ["used in the first frames, before anything is confirmed"], AMBER_SOFT, AMBER, AMBER, 3, 26, 21)
    b += arrow([(cx + 382, 745), (ox - 20, 745), (ox - 20, 830), (ox - 6, 830)]) + label(cx + 450, 730, "yes", 22, TEAL)
    b += card(cx - 300, 885, 600, 120, "No target: SEARCH", None, ["hold the last aim, don't snap back to zero"], SOFT, MUTED, INK, 2, 26, 21)
    return svg_doc(b, "Target selection", "Stable choice: keep the target unless there's a clear, lasting reason to switch")


# ----------------------------------------------------------------------------- 06 fire
def d06_fire():
    b = ""
    checks = [
        ("Safe to fire?", "enabled, no e-stop, firing allowed, launcher ready, no faults, position measured"),
        ("Ammo left?", "our own count: min(reported ammo, 20 − shots we fired)"),
        ("Target fresh?", "confirmed, detected this frame, detection ≤ 100 ms old"),
        ("Reachable?", "within range and inside the launcher's yaw limits"),
        ("Accurate enough?", "predicted aim error 2σ + 0.01 ≤ 0.06 rad tolerance"),
        ("Launcher aligned?", "physically within 0.04 rad of where we're aiming"),
        ("Cooldown over?", "≥ 0.55 s since our last shot, and reported cooldown is 0"),
        ("Pacing OK?", "enough time since last shot to spread remaining ammo (skipped for excellent shots)"),
    ]
    x, w, rh, y0 = 100, 1120, 86, 182
    bus = x + w + 70
    for i, (q, detail) in enumerate(checks):
        y = y0 + i * rh
        b += box(x, y, w, rh - 18, SOFT, LINE, 2, 12)
        b += f'<circle cx="{x + 40}" cy="{y + (rh - 18) / 2}" r="20" fill="{TEAL}"/>' + text(x + 40, y + (rh - 18) / 2 + 8, str(i + 1), 22, BG, 700, "middle")
        b += text(x + 80, y + 30, q, 25, INK, 700)
        b += text(x + 80, y + 58, detail, 20, MUTED)
        if i < len(checks) - 1:
            b += arrow([(x + 40, y + rh - 18 + 2), (x + 40, y + rh - 4)], TEAL, 3, marker="at")
        b += f'<line x1="{x + w}" y1="{y + (rh - 18) / 2}" x2="{bus}" y2="{y + (rh - 18) / 2}" stroke="{RED}" stroke-width="2.5"/>'
        b += text(x + w + 12, y + (rh - 18) / 2 - 8, "no", 18, RED, 700)
    yb = y0 + len(checks) * rh
    b += f'<line x1="{bus}" y1="{y0 + 34}" x2="{bus}" y2="{yb - 50}" stroke="{RED}" stroke-width="2.5"/>'
    b += arrow([(bus, yb - 50), (bus, yb + 6)], RED, 2.5, marker="ar")
    b += box(bus - 150, yb + 10, 300, 90, RED_SOFT, RED, 2) + text(bus, yb + 50, "Don't fire", 26, RED, 700, "middle") + text(bus, yb + 82, "this frame", 20, RED, 400, "middle")
    b += arrow([(x + 40, yb - 16), (x + 40, yb + 18)], TEAL, 3, marker="at")
    b += box(x, yb + 20, 700, 90, TEAL_SOFT, TEAL, 3) + text(x + 30, yb + 60, "FIRE: one pulse (0 → 1)", 28, TEAL, 700) + text(x + 30, yb + 92, "then count the shot and start the cooldown", 20, INK)
    # side panel
    sx = 1580
    b += box(sx, 182, 280, 430, BG, LINE, 2)
    b += lines(sx + 24, 230, ["Why so strict?"], 26, INK, weight=700)
    b += lines(sx + 24, 276, ["Only 20 rounds.", "A bad shot scores 0,", "so precision beats", "volume.", "", "Ammo and cooldown", "are counted by us,", "even if the data", "never updates them."], 21, INK, 1.4)
    b += box(sx, 640, 280, 230, TEAL_SOFT, TEAL, 3)
    b += text(sx + 24, 692, "Result", 24, TEAL, 700)
    b += lines(sx + 24, 738, ["~20 shots per match", "100% good shots", "0 rule violations", "(sample: 213 shots)"], 21, INK, 1.4)
    return svg_doc(b, "When to fire: every check must pass", "One shot per pulse, only when the shot is fresh, accurate, aligned and allowed")


# ----------------------------------------------------------------------------- 07 safety
def d07_safety():
    b = ""
    cx = 560
    rows = [("Emergency stop?", "SAFE_STOP", "stop · brake · no fire · cancel fire", RED, RED_SOFT),
            ("Disabled or mode not ACTIVE?", "DISABLED", "stop · brake · no fire · cancel fire", RED, RED_SOFT),
            ("System health FAULT?", "FAULT", "stop · brake · no fire · cancel fire", RED, RED_SOFT),
            ("Movement not allowed?", "stop the drivetrain", "stop · brake · firing still possible", AMBER, AMBER_SOFT),
            ("Firing not allowed, not ready", "suppress firing", "no fire · cancel fire · may keep driving", AMBER, AMBER_SOFT)]
    y0, rh = 230, 128
    b += box(cx - 210, 168, 420, 50, INK, INK, 2, 25) + text(cx, 202, "proposed command", 24, BG, 700, "middle")
    for i, (q, outcome, detail, col, soft) in enumerate(rows):
        y = y0 + 30 + i * rh
        qrows = [q] if i != 4 else ["Firing not allowed, not", "ready or launcher fault?"]
        b += decision(cx, y + 30, 620, 84, qrows, size=23 if i != 4 else 21)
        b += arrow([(cx + 312, y + 30), (1010, y + 30)], col, 3, marker="ar" if col == RED else "a") + label(940, y + 16, "yes", 20, col)
        b += box(1020, y - 12, 760, 84, soft, col, 2, 12)
        b += text(1046, y + 22, outcome, 26, col, 700) + text(1046, y + 56, detail, 21, INK)
        if i < len(rows) - 1:
            b += arrow([(cx, y + 74), (cx, y + rh - 16)]) + label(cx + 30, y + rh - 32, "no", 20, MUTED, "start")
    yb = y0 + 30 + len(rows) * rh - 50
    b += arrow([(cx, yb - 4), (cx, yb + 30)])
    b += box(cx - 310, yb + 36, 620, 90, TEAL_SOFT, TEAL, 3)
    b += text(cx, yb + 74, "Acceleration ramp (skipped for stops)", 24, TEAL, 700, "middle")
    b += text(cx, yb + 106, "then clamp every value to its published limit", 21, INK, 400, "middle")
    b += box(1020, yb + 20, 760, 120, SOFT, LINE, 2)
    b += lines(1046, yb + 60, ["Runs last, so nothing after it can undo a stop.", "Missing safety data counts as unsafe.", "Proved by a 20,000-case randomized unit test."], 22, INK, 1.38)
    return svg_doc(b, "Safety gate: the final word", "It can only make a command safer: stop, brake, or block firing")


# ----------------------------------------------------------------------------- 08 states
def d08_states():
    b = ""
    def st(x, y, name, desc, fill, stroke, tf, w=300, h=120, df=INK):
        return box(x, y, w, h, fill, stroke, 3, 60) + text(x + w / 2, y + 52, name, 30, tf, 700, "middle") + text(x + w / 2, y + 88, desc, 20, df, 400, "middle")
    b += st(120, 420, "SEARCH", "no target", SOFT, MUTED, INK)
    b += st(620, 420, "AIM", "target visible", TEAL_SOFT, TEAL, TEAL)
    b += st(1160, 250, "FIRE", "shot this frame", TEAL, TEAL, BG, df=BG)
    b += st(1160, 600, "COOLDOWN", "waiting: cooldown/pacing", AMBER_SOFT, AMBER, AMBER, 340)
    b += st(620, 720, "TRACK", "target hidden, coasting", SOFT, MUTED, INK, 320)
    b += arrow([(424, 470), (612, 470)]) + label(518, 456, "target found", 20)
    b += arrow([(780, 418), (780, 330), (1152, 310)], TEAL, 3, marker="at") + label(960, 300, "all fire checks pass", 20, TEAL)
    b += arrow([(1310, 374), (1310, 592)]) + label(1310, 490, "next frame", 20)
    b += arrow([(1152, 650), (924, 500)]) + label(1050, 560, "waiting over", 20)
    b += arrow([(720, 544), (720, 712)]) + label(720, 625, "not detected", 20)
    b += arrow([(840, 716), (840, 548)], TEAL, 3, marker="at") + label(840, 670, "detected", 20, TEAL)
    b += arrow([(612, 790), (270, 790), (270, 548)]) + label(440, 776, "lost for 1.5 s", 20)
    b += box(120, 900, 1680, 120, RED_SOFT, RED, 2)
    b += text(150, 948, "Overrides from any state (safety gate)", 25, RED, 700)
    for k, (n, d) in enumerate([("SAFE_STOP", "emergency stop"), ("DISABLED", "system disabled or not ACTIVE"), ("FAULT", "system or launcher fault")]):
        b += text(150 + k * 560, 992, n, 23, RED, 700) + text(150 + k * 560 + len(n) * 15 + 20, 992, d, 22, INK)
    return svg_doc(b, "Controller states", "The controller_state column, written for every frame")


# ----------------------------------------------------------------------------- 09 results chart
def d09_results():
    b = ""
    groups = [("Easy", 94.22, 97.93, 97.63), ("Medium", 82.07, 96.42, 96.14), ("Hard", 77.55, 95.63, 95.30), ("All 30", 84.61, 96.66, 96.36)]
    x0, y0, cw, ch = 220, 230, 1180, 640
    vmin, vmax = 70, 100
    Y = lambda v: y0 + ch - (v - vmin) / (vmax - vmin) * ch
    for v in range(70, 101, 5):
        b += f'<line x1="{x0}" y1="{Y(v):.1f}" x2="{x0 + cw}" y2="{Y(v):.1f}" stroke="{LINE}" stroke-width="1.5"/>' + text(x0 - 16, Y(v) + 8, str(v), 22, MUTED, 400, "end")
    b += f'<line x1="{x0}" y1="{Y(97.02):.1f}" x2="{x0 + cw}" y2="{Y(97.02):.1f}" stroke="{INK}" stroke-width="2.5" stroke-dasharray="10 8"/>'
    gw = cw / len(groups)
    bw = 70
    for i, (g, s, o, h) in enumerate(groups):
        gx = x0 + i * gw + gw / 2
        for j, (v, col, op) in enumerate([(s, AMBER, 1), (o, TEAL, 1), (h, "#86bdb8", 1)]):
            bx = gx - 1.5 * bw - 10 + j * (bw + 10)
            b += f'<rect x="{bx:.1f}" y="{Y(v):.1f}" width="{bw}" height="{Y(vmin) - Y(v):.1f}" fill="{col}" opacity="{op}"/>'
            b += text(bx + bw / 2, Y(v) + 30, f"{v:.1f}", 20, INK if j == 2 else BG, 700, "middle")
        b += text(gx, y0 + ch + 40, g, 26, INK, 700, "middle")
    b += text(x0 - 90, y0 - 24, "score / 100 (axis starts at 70)", 21, MUTED)
    # legend + side
    lx = 1480
    for k, (rows, col, op) in enumerate([(["Organizers' sample controller"], AMBER, 1), (["Ours: tuning seeds 1–10"], TEAL, 1), (["Ours: holdout seeds 101–110", "(never tuned on)"], "#86bdb8", 1)]):
        y = 250 + k * 56
        b += f'<rect x="{lx}" y="{y - 20}" width="28" height="28" fill="{col}" opacity="{op}"/>'
        b += lines(lx + 42, y, rows, 21, INK, 1.2)
    b += f'<line x1="{lx}" y1="{429}" x2="{lx + 28}" y2="{429}" stroke="{INK}" stroke-width="3" stroke-dasharray="8 6"/>' + text(lx + 42, 436, "honest ceiling: 97.02", 21, INK)
    b += box(lx, 490, 380, 380, TEAL_SOFT, TEAL, 3)
    b += lines(lx + 26, 542, ["+12.0 points overall", "+18.1 on hard", "", "99.6% of the best score", "possible under our rules", "", "0 rule violations", "(sample: 15,230)"], 25, INK, 1.42)
    return svg_doc(b, "Results on the organizers' practice benchmark", "10 seeds per difficulty; holdout seeds confirm the gains aren't overfitted")


# ----------------------------------------------------------------------------- 10 aim tracking plot
def d10_aim():
    data = json.loads((ROOT / "docs/handoff/plot_data.json").read_text(encoding="utf-8"))
    b = ""
    L, R, T, B = 200, 1730, 210, 780
    t = data["t"]
    allv = data["ideal_yaw"] + data["series"]["sample"]["yaw"] + data["series"]["ours"]["yaw"]
    vmin, vmax = min(min(allv), -2.8) - 0.2, max(allv) + 0.3
    X = lambda s: L + s / 30 * (R - L)
    Y = lambda v: T + (vmax - v) / (vmax - vmin) * (B - T)
    for a, c, name in [(7, 8, "occlusion"), (11, 12, "disabled"), (15, 16, "collision warning"), (20, 20.5, "e-stop")]:
        b += f'<rect x="{X(a):.1f}" y="{T}" width="{X(c) - X(a):.1f}" height="{B - T}" fill="{SOFT}"/>' + text((X(a) + X(c)) / 2, T - 10, name, 19, MUTED, 600, "middle")
    for g in range(int(vmin), int(vmax) + 1):
        if vmin <= g <= vmax:
            b += f'<line x1="{L}" y1="{Y(g):.1f}" x2="{R}" y2="{Y(g):.1f}" stroke="{LINE}" stroke-width="1.2"/>' + text(L - 14, Y(g) + 7, str(g), 20, MUTED, 400, "end")
    if -2.8 > vmin:
        b += f'<line x1="{L}" y1="{Y(-2.8):.1f}" x2="{R}" y2="{Y(-2.8):.1f}" stroke="{MUTED}" stroke-width="2" stroke-dasharray="4 6"/>' + text(R, Y(-2.8) + 26, "launcher limit −2.8 rad", 19, MUTED, 400, "end")
    def path(vals, col, w, dash=None):
        d = ""
        for i, v in enumerate(vals):
            jump = i > 0 and abs(v - vals[i - 1]) > 3.14
            d += ("M" if i == 0 or jump else "L") + f"{X(t[i]):.1f},{Y(v):.1f}"
        da = f' stroke-dasharray="{dash}"' if dash else ""
        return f'<path d="{d}" fill="none" stroke="{col}" stroke-width="{w}" stroke-linejoin="round"{da}/>'
    b += path(data["series"]["sample"]["yaw"], AMBER, 2)
    b += path(data["series"]["ours"]["yaw"], TEAL, 4)
    b += path(data["ideal_yaw"], INK, 2, "8 6")
    b += text(55, (T + B) / 2, "launcher yaw (rad)", 21, MUTED, 400, "middle").replace("<text ", f'<text transform="rotate(-90 55 {(T + B) / 2})" ', 1)
    # selection strips
    pref = data["preferred"]
    for k, (name, key, col) in enumerate([("Sample", "sample", AMBER), ("Ours", "ours", TEAL)]):
        y = 820 + k * 48
        b += text(L - 14, y + 26, name, 21, INK, 600, "end")
        sel = data["series"][key]["selected"]
        wslot = (R - L) / len(sel) + 0.1
        for i, s in enumerate(sel):
            c = col if s == pref[i] else (LINE if s == -1 else RED)
            b += f'<rect x="{X(t[i]):.1f}" y="{y}" width="{wslot:.2f}" height="34" fill="{c}"/>'
        right = sum(1 for i, s in enumerate(sel) if s == pref[i])
        b += text(R + 10, y + 26, f"{right}/600", 21, col, 700)
    for s in range(0, 31, 5):
        b += text(X(s), 950, f"{s} s", 20, MUTED, 400, "middle")
    ly = 1010
    items = [(INK, "true target (hidden)", "8 6", 2), (AMBER, "sample controller", None, 2), (TEAL, "ours", None, 4)]
    lx = L
    for col, name, dash, w in items:
        da = f' stroke-dasharray="{dash}"' if dash else ""
        b += f'<line x1="{lx}" y1="{ly - 7}" x2="{lx + 50}" y2="{ly - 7}" stroke="{col}" stroke-width="{w + 1}"{da}/>' + text(lx + 62, ly, name, 21, INK)
        lx += 330
    b += text(lx + 20, ly, "strips: colored = right target · red = wrong target", 21, MUTED)
    return svg_doc(b, "Aim over one hard scenario (real data)",
                   "Scenario hard_1: ours sits on the hidden true target; the sample hops between targets")


DIAGRAMS = [("01_pipeline", d01_pipeline), ("02_kalman_tracking", d02_kalman), ("03_matching_by_position", d03_association),
            ("04_track_lifecycle", d04_lifecycle), ("05_target_selection", d05_selection), ("06_fire_decision", d06_fire),
            ("07_safety_gate", d07_safety), ("08_controller_states", d08_states), ("09_results", d09_results),
            ("10_aim_tracking_real_data", d10_aim)]

if __name__ == "__main__":
    for name, fn in DIAGRAMS:
        save(name, fn())
